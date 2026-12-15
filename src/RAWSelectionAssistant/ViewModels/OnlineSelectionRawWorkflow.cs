using System.Collections.ObjectModel;
using System.Windows.Input;
using RAWSelectionAssistant.Core.Models;
using RAWSelectionAssistant.Core.Services.OnlineSelection;
using RAWSelectionAssistant.Utilities;

namespace RAWSelectionAssistant.ViewModels;

public sealed partial class OnlineSelectionProjectViewModel
{
    public Func<Guid?, IReadOnlyList<string>>? RawSourceCandidates { get; set; }
    public Func<SelectionProject, SelectionAsset, string, Task>? RawSourceLocated { get; set; }
    public ObservableCollection<SelectionRawMatch> RawMatches { get; } = [];
    public ICommand VerifyRawSourcesCommand { get; private set; } = null!;
    public ICommand LocateRawSourceCommand { get; private set; } = null!;
    public ICommand CopySelectedRawCommand { get; private set; } = null!;

    private void InitializeRawCommands()
    {
        VerifyRawSourcesCommand = new AsyncRelayCommand(_ => RunRawActionAsync(async () =>
            { await RefreshRawSourcesAsync(); StatusText = "原片核验完成，请检查下方逐张结果。"; }), _ => !IsBusy && FinalResult?.IsLocked == true);
        LocateRawSourceCommand = new AsyncRelayCommand(parameter => RunRawActionAsync(async () =>
        {
            if (parameter is not SelectionRawMatch match || _dialogs is null) return;
            var files = _dialogs.ChooseFiles("选择此照片的原始 RAW（必须通过内容核验）", "RAW|*.arw;*.cr2;*.cr3;*.dng;*.nef;*.nrw;*.orf;*.pef;*.raf;*.rw2;*.srw|所有文件|*.*", false);
            if (files.Count == 1) await LocateRawSourceAsync(match.Selection.ImageId, files[0]);
        }), parameter => !IsBusy && FinalResult?.IsLocked == true && parameter is SelectionRawMatch { Selection.Selected: true });
        CopySelectedRawCommand = new AsyncRelayCommand(_ => RunRawActionAsync(async () =>
        {
            var directory = _dialogs?.ChooseOutputFolder("选择隔离的客户已选 RAW 交付目录");
            if (directory is not null) await CopySelectedRawAsync(directory);
        }), _ => !IsBusy && FinalResult?.IsLocked == true);
    }

    private async Task RunRawActionAsync(Func<Task> action)
    {
        IsBusy = true;
        try { await action(); }
        catch (Exception ex) when (ex is IOException or InvalidDataException or InvalidOperationException or UnauthorizedAccessException or ArgumentException or NotSupportedException or Microsoft.Data.Sqlite.SqliteException or System.Text.Json.JsonException)
        { StatusText = "原片操作未完成，原片和客户确认保留：" + ex.Message; }
        finally { IsBusy = false; }
    }

    public async Task RefreshRawSourcesAsync(CancellationToken token = default)
    {
        var album = Project; var result = FinalResult;
        if (album is null || result is null) return;
        var matches = await SelectionRawIdentityResolver.ResolveAsync(album, result,
            Assets.Select(a => a.ToModel()).ToArray(), RawSourceCandidates?.Invoke(album.WorkflowProjectId) ?? [], token);
        if (!ReferenceEquals(Project, album) || !ReferenceEquals(FinalResult, result)) return;
        RawMatches.Clear(); foreach (var match in matches) RawMatches.Add(match);
    }

    public async Task LocateRawSourceAsync(Guid imageId, string path, CancellationToken token = default)
    {
        var album = Project ?? throw new InvalidOperationException("请打开选片项目。");
        var result = FinalResult ?? throw new InvalidOperationException("尚无客户确认。");
        if (!result.IsLocked || !result.Items.Any(i => i.ImageId == imageId && i.Selected))
            throw new InvalidOperationException("只能定位客户已确认选择的照片。");
        var assets = Assets.Select(a => a.ToModel()).ToArray();
        var index = Array.FindIndex(assets, a => a.Id == imageId);
        if (index < 0) throw new InvalidDataException("确认照片不在相册中。");
        assets[index] = await SelectionRawIdentityResolver.LocateAsync(album, assets[index], path, token);
        await MergeAndSaveAsync(album, Rule!, assets, result, token);
        if (!ReferenceEquals(Project, album) || !ReferenceEquals(FinalResult, result)) return;
        Assets.Single(a => a.Id == imageId).Apply(assets[index]);
        if (RawSourceLocated is {} reconnect) await reconnect(album, assets[index], path);
        await RefreshRawSourcesAsync(token);
        StatusText = "原片内容核验通过，定位已保存；重启后仍会重新核验。";
    }

    public async Task<IReadOnlyList<string>> CopySelectedRawAsync(string directory, CancellationToken token = default)
    {
        var album = Project ?? throw new InvalidOperationException("请打开选片项目。");
        var result = FinalResult ?? throw new InvalidOperationException("尚无客户确认。");
        var outputs = await SelectionRawIdentityResolver.CopySelectedAsync(album, result,
            Assets.Select(a => a.ToModel()).ToArray(), RawSourceCandidates?.Invoke(album.WorkflowProjectId) ?? [], directory, token);
        if (outputs.Count > 0 && album.WorkflowProjectId is Guid workflow)
        {
            // Commit history separately, after the last output and its hash. Never
            // replay stale UI state into a newer confirmation while recording a copy.
            try { await RecordCompletedCopyAsync(SelectionRawCopyReceipt.From(workflow, result), token); }
            catch (Exception ex) when (ex is IOException or InvalidOperationException or UnauthorizedAccessException
                or InvalidDataException or System.Text.Json.JsonException)
            {
                if (ReferenceEquals(Project, album) && ReferenceEquals(FinalResult, result))
                    StatusText = $"已核验并复制 {outputs.Count} 张 RAW，交付记录未保存。请核对当前确认版本和磁盘后重试。";
                return outputs;
            }
        }
        if (ReferenceEquals(Project, album) && ReferenceEquals(FinalResult, result))
            StatusText = $"已核验并复制客户选择的 {outputs.Count} 张 RAW；同名照片按相册照片身份分别保存。";
        return outputs;
    }

    private async Task RecordCompletedCopyAsync(SelectionRawCopyReceipt receipt, CancellationToken token)
    {
        var gate = GetStoreWriteGate(_store);
        await gate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            var snapshot = await _store.LoadAsync(token).ConfigureAwait(false);
            var album = snapshot.Projects.SingleOrDefault(p => p?.Id == receipt.AlbumId);
            var final = snapshot.FinalResults.SingleOrDefault(r => r?.SelectionProjectId == receipt.AlbumId);
            if (album?.WorkflowProjectId != receipt.WorkflowProjectId || final is null ||
                !receipt.Matches(receipt.WorkflowProjectId, final))
                throw new InvalidDataException("相册或确认版本已变化。");
            var copies = snapshot.RawCopies ?? [];
            if (copies.Any(c => c?.Matches(receipt.WorkflowProjectId, final) == true)) return;
            await _store.SaveAsync(snapshot with { RawCopies = [.. copies, receipt] }, token).ConfigureAwait(false);
        }
        finally { gate.Release(); }
    }

    private void RefreshRawCommandStates()
    {
        (VerifyRawSourcesCommand as AsyncRelayCommand)?.RaiseCanExecuteChanged();
        (LocateRawSourceCommand as AsyncRelayCommand)?.RaiseCanExecuteChanged();
        (CopySelectedRawCommand as AsyncRelayCommand)?.RaiseCanExecuteChanged();
    }
}
