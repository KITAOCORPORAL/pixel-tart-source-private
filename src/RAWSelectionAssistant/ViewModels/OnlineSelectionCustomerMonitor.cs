using System.Security.Cryptography;
using System.Text;
using System.Windows.Threading;
using RAWSelectionAssistant.Core.Models;
using RAWSelectionAssistant.Core.Services;
using RAWSelectionAssistant.Core.Services.OnlineSelection;

namespace RAWSelectionAssistant.ViewModels;

public sealed partial class OnlineSelectionViewModel
{
    private CancellationTokenSource? _customerMonitorCancellation;
    private Task? _customerMonitor;
    private Dispatcher? _customerMonitorDispatcher;
    private INotificationCenter? _selectionNotifications;
    private string _customerSyncStatus = "自动同步尚未启动";
    public string CustomerSyncStatus { get => _customerSyncStatus; private set => SetProperty(ref _customerSyncStatus, value); }

    public void StartCustomerResultMonitoring(INotificationCenter notifications, TimeSpan? interval = null)
    {
        ArgumentNullException.ThrowIfNull(notifications);
        if (_customerMonitor is not null || !_provider.IsConfigured || _provider is not IHttpOnlineSelectionWorkflow) return;
        _selectionNotifications = notifications;
        _customerMonitorDispatcher = Dispatcher.CurrentDispatcher;
        _customerMonitorCancellation = new CancellationTokenSource();
        var period = interval ?? TimeSpan.FromSeconds(15);
        if (period < TimeSpan.FromSeconds(1)) throw new ArgumentOutOfRangeException(nameof(interval));
        _customerMonitor = MonitorCustomerResultsAsync(period, _customerMonitorCancellation.Token);
    }

    private async Task MonitorCustomerResultsAsync(TimeSpan interval, CancellationToken ct)
    {
        try
        {
            using var timer = new PeriodicTimer(interval);
            while (await timer.WaitForNextTickAsync(ct).ConfigureAwait(false))
                await SynchronizeCustomerConfirmationsAsync(ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
    }

    public async Task SynchronizeCustomerConfirmationsAsync(CancellationToken ct = default)
    {
        if (_selectionNotifications is null || _provider is not IHttpOnlineSelectionWorkflow) return;
        try
        {
            var snapshot = await _store.LoadAsync(ct).ConfigureAwait(false);
            var changed = false;
            foreach (var album in snapshot.Projects.Where(p => p.Status is SelectionProjectStatus.Published or SelectionProjectStatus.Selecting or SelectionProjectStatus.ClientConfirmed))
            {
                ct.ThrowIfCancellationRequested();
                var remote = await _provider.GetProjectAsync(album.Id, ct).ConfigureAwait(false);
                if (!remote.Success || remote.Value?.Id != album.Id || remote.Value.Status != SelectionProjectStatus.ClientConfirmed) continue;
                var response = await _provider.GetFinalSelectionAsync(album.Id, ct).ConfigureAwait(false);
                if (!response.Success || response.Value is not { IsLocked: true } result || result.SelectionProjectId != album.Id || result.ConfirmedAtUtc == default) continue;
                var assets = snapshot.Assets.Where(a => a.ProjectId == album.Id).ToArray();
                var byId = assets.ToDictionary(a => a.Id);
                if (result.Items.Count != assets.Length || result.Items.Select(x => x.ImageId).Distinct().Count() != assets.Length ||
                    result.Items.Any(x => x.SelectionProjectId != album.Id || !byId.ContainsKey(x.ImageId))) continue;
                result = result with { Items = result.Items.Select(x => x with { OriginalFileName = byId[x.ImageId].OriginalFileName }).ToArray() };
                var gate = OnlineSelectionProjectViewModel.GetStoreWriteGate(_store);
                await gate.WaitAsync(ct).ConfigureAwait(false);
                try
                {
                    var current = await _store.LoadAsync(ct).ConfigureAwait(false);
                    if (!current.Projects.Any(p => p.Id == album.Id) || (_provider as IHttpOnlineSelectionWorkflow)?.ExpectedSelectionVersion(album.Id) != result.SelectionVersion) continue;
                    var prior = current.FinalResults.FirstOrDefault(r => r.SelectionProjectId == album.Id);
                    if (prior is not null && (prior.SelectionVersion > result.SelectionVersion || prior.SelectionVersion == result.SelectionVersion && prior.Revision > result.Revision)) continue;
                    var history = current.ConfirmationHistory.ToList();
                    foreach (var receipt in new[] { prior, result }.OfType<SelectionFinalResult>())
                        if (receipt.IsLocked && !history.Any(r => r.SelectionProjectId == album.Id && r.SelectionVersion == receipt.SelectionVersion)) history.Add(receipt);
                    if (prior?.SelectionVersion != result.SelectionVersion || prior.Revision != result.Revision)
                    {
                        await _store.SaveAsync(current with {
                            Projects = current.Projects.Select(p => p.Id == album.Id ? p with { Status = SelectionProjectStatus.ClientConfirmed } : p).ToArray(),
                            FinalResults = current.FinalResults.Where(r => r.SelectionProjectId != album.Id).Append(result).ToArray(),
                            ConfirmationHistory = history
                        }, ct).ConfigureAwait(false);
                        changed = true;
                    }
                }
                finally { gate.Release(); }
                var key = $"selection-confirmed/{album.Id:N}/{result.SelectionVersion}";
                var id = new Guid(SHA256.HashData(Encoding.UTF8.GetBytes(key)).AsSpan(0, 16));
                var existing = await _selectionNotifications.GetHistoryAsync(1000, ct).ConfigureAwait(false);
                if (!existing.Any(n => n.Id == id))
                    await _selectionNotifications.PublishAsync(new(id, NotificationType.TaskNotification, NotificationSeverity.Success,
                        "客户已提交选片", $"{album.Name} · 客户已选 {result.Items.Count(i => i.Selected)} 张，备注 {result.Items.Count(i => !string.IsNullOrWhiteSpace(i.CustomerNote))} 条。可进入在线选片核对并同步归片。",
                        null, album.WorkflowProjectId ?? album.Id, [], false, result.ConfirmedAtUtc, DeduplicationKey: key), ct).ConfigureAwait(false);
            }
            await OnCustomerDispatcherAsync(async () => { if (changed) await RefreshAsync(ct); CustomerSyncStatus = "客户结果已同步 · " + DateTime.Now.ToString("HH:mm:ss"); }, ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or System.Text.Json.JsonException)
        {
            await OnCustomerDispatcherAsync(() => { CustomerSyncStatus = "客户结果暂未同步，将在连接恢复后重试"; return Task.CompletedTask; }, ct).ConfigureAwait(false);
        }
    }

    private Task OnCustomerDispatcherAsync(Func<Task> action, CancellationToken ct) => _customerMonitorDispatcher is { } dispatcher
        ? dispatcher.InvokeAsync(action, DispatcherPriority.Background, ct).Task.Unwrap() : action();

    public async Task StopCustomerResultMonitoringAsync()
    {
        var cancellation = _customerMonitorCancellation;
        var running = _customerMonitor;
        cancellation?.Cancel();
        if (running is not null) await running.ConfigureAwait(false);
        cancellation?.Dispose();
        _customerMonitorCancellation = null; _customerMonitor = null;
    }
}
