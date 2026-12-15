using System.Windows.Threading;
using RAWSelectionAssistant.Core.Models;
using RAWSelectionAssistant.Core.Services.Database;
using RAWSelectionAssistant.Core.Services.AssetLibrary;
using RAWSelectionAssistant.Core.Services.Tethering;
using RAWSelectionAssistant.Core.Utilities;
using RAWSelectionAssistant.Utilities;

namespace RAWSelectionAssistant.ViewModels;

public sealed partial class MainViewModel
{
    public CaptureReviewViewModel? CaptureReview { get; private set; }
    internal void AttachCaptureReview(CaptureReviewService service)
    {
        CaptureReview = new(service, () => IsPlanningPage && PlanningPage?.ProjectId is Guid plan ? plan :
            (IsTetherPage || TetherPage?.IsRunning == true || IsAssetLibraryPage) && TetherPage?.SelectedProject?.Id is Guid live
                ? live : _currentProject.Id, async id =>
            {
                if (PlanningPage?.ProjectId == id) await PlanningPage.RefreshCaptureCountAsync();
                if (TetherPage?.SelectedProject?.Id == id) await TetherPage.RefreshReceiptStatusAsync();
            }, OpenReviewedPhotoAsync);
        if (TetherPage is { } tether) tether.ReceiptsChanged = CaptureReview.Invalidate;
        OnPropertyChanged(nameof(CaptureReview));
    }

    private async Task<string?> OpenReviewedPhotoAsync(Guid project, AssetResolutionResult source, Func<bool> current, CancellationToken token)
    {
        var studio = ReferenceColorPage;
        if (project != _currentProject.Id) return "请先在工作台继续此摄影项目，避免混入其他项目的选片。";
        if (IsBusy || studio.IsLoading || studio.IsExporting || studio.IsInstantGenerating) return "暗室或项目正在处理照片，请稍后重试。";
        if ((studio.Targets.Count > 0 || studio.SessionPath is not null) && studio.WorkflowProjectId != project)
            return "暗室已打开另一批照片，请先保存并关闭该批次。";
        if (source.ResolvedPath is null || source.ActualContentHash is null) return "未能确认原片，请核对来源。";
        await studio.AcceptContextAsync(project, null, null, token);
        if (!current() || project != _currentProject.Id) return "摄影项目已改变，请重新选择照片。";
        studio.BindWorkflowProject(project);
        if (!await studio.LoadTargetAsync(source.ResolvedPath, source.AssetId, source.LibraryId, source.ActualContentHash))
            return studio.StatusText;
        if (!current() || project != _currentProject.Id || studio.WorkflowProjectId != project ||
            studio.ActiveTarget is not { } target || target.AssetId != source.AssetId || target.LibraryId != source.LibraryId ||
            !string.Equals(target.SourceHash, source.ActualContentHash, StringComparison.OrdinalIgnoreCase))
            return "核验期间目标发生变化，已停止跳转。";
        NavigateToSurface("ReferenceColor");
        return null;
    }
}

public sealed record ReviewShot(Guid Id, string Label);
public sealed record ReviewItem(CapturePhoto Photo, string State, string Initial, string Effective, string Note)
{
    public string Name => Photo.Receipt.FileName;
    public string Time => Photo.Receipt.FirstSeenAtUtc.ToLocalTime().ToString("MM-dd HH:mm:ss");
    public string Source => Photo.Receipt.SourcePath;
    public string Saved => Photo.Receipt.ProjectCopyPath ?? "沿用原片位置";
    public string History => $"到达时参考 {Initial}　 · 　当前归属 {Effective}" + (Photo.CorrectionRevision > 0 ? "（已手动调整）" : "");
    public string Trace => $"{Photo.DiscoveryEvidence}\n收片 {Photo.Receipt.Id:D}\n会话 {Photo.Receipt.SessionId:D}\n图库 {Photo.LibraryId?.ToString("D") ?? "未关联"}\n素材 {Photo.AssetId?.ToString("D") ?? "待入库"}";
}

public sealed class CaptureReviewViewModel : ObservableObject, IAsyncDisposable
{
    private readonly CaptureReviewService _service;
    private readonly Func<Guid?> _suggest;
    private readonly Func<Guid, Task> _afterEdit;
    private readonly Func<Guid, AssetResolutionResult, Func<bool>, CancellationToken, Task<string?>>? _openPhoto;
    private readonly CancellationTokenSource _lifetime = new();
    private readonly DispatcherTimer _debounce = new(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(350) };
    private readonly HashSet<Task> _active = [];
    private CaptureReview? _snapshot;
    private CaptureProject? _project;
    private ReviewItem? _selected;
    private ReviewShot? _shot;
    private bool _visible, _busy, _exceptions, _stopped, _dirty;
    private string _message = "";
    private IReadOnlyList<ReviewItem> _all = [];
    private IReadOnlyList<ReviewItem> _batchSelection = [];
    private sealed record AssignmentEdit(Guid Project, IReadOnlyDictionary<Guid,Guid?> Before, IReadOnlyDictionary<Guid,Guid?> After);
    private readonly Stack<AssignmentEdit> _undoAssignments = new(), _redoAssignments = new();
    public void SetSelectedPhotos(IReadOnlyList<ReviewItem> rows) { _batchSelection=rows; Commands(); }
    public AsyncRelayCommand UndoAssignment { get; }
    public AsyncRelayCommand RedoAssignment { get; }

    private int _epoch;

    public CaptureReviewViewModel(CaptureReviewService service, Func<Guid?> suggest, Func<Guid, Task> afterEdit,
        Func<Guid, AssetResolutionResult, Func<bool>, CancellationToken, Task<string?>>? openPhoto = null)
    {
        _service = service; _suggest = suggest; _afterEdit = afterEdit; _openPhoto = openPhoto;
        OpenStudio = new(_ => RunAsync(OpenStudioAsync), _ => _openPhoto is not null && Editable &&
            Selected!.Photo is { Progress: CaptureProgress.Filed, AssetId: not null, LibraryId: Guid library } && library == _snapshot!.LibraryId);
        Open = new(_ => RunAsync(OpenAsync), _ => !_stopped && !Busy);
        Close = new(_ => Dismiss());
        Refresh = new(_ => RunAsync(LoadAsync), _ => Available);
        Assign = new(_ => RunAsync(AssignAsync), _ => Editable && Shot is not null && (_batchSelection.Count>1 || Selected!.Photo.EffectiveShot != Shot.Id));
        UndoAssignment = new(_=>RunAsync(e=>RestoreAssignmentAsync(false,e)), _=>Available && _undoAssignments.TryPeek(out var x) && x.Project==Project!.Id);
        RedoAssignment = new(_=>RunAsync(e=>RestoreAssignmentAsync(true,e)), _=>Available && _redoAssignments.TryPeek(out var x) && x.Project==Project!.Id);
        Recheck = new(_ => RunAsync(RecheckAsync), _ => Available && Selected?.Photo.CanRecheckWrite == true);
        Retry = new(_ => RunAsync(RetryAsync), _ => Editable && _snapshot!.LibraryId.HasValue &&
            (Selected!.Photo.LibraryId is null || Selected.Photo.LibraryId == _snapshot.LibraryId) &&
            Selected.Photo.Progress is CaptureProgress.Waiting or CaptureProgress.Failed && Selected.Photo.Reason != "IDENTITY_CONFLICT");
        _debounce.Tick += OnRefreshTick;
    }
    public AsyncRelayCommand Open { get; }
    public AsyncRelayCommand OpenStudio { get; }
    public RelayCommand Close { get; }
    public AsyncRelayCommand Refresh { get; }
    public AsyncRelayCommand Assign { get; }
    public AsyncRelayCommand Retry { get; }
    public AsyncRelayCommand Recheck { get; }
    public bool Visible { get => _visible; private set => SetProperty(ref _visible,value); }
    public bool Busy { get => _busy; private set { SetProperty(ref _busy, value); OnPropertyChanged(nameof(CanChoose)); Commands(); } }
    public bool CanChoose => !Busy && !_stopped;
    public string Message { get => _message; private set => SetProperty(ref _message, value); }
    public IReadOnlyList<CaptureProject> Projects { get; private set; } = [];
    public IReadOnlyList<ReviewItem> Items { get; private set; } = [];
    public IReadOnlyList<ReviewShot> Shots { get; private set; } = [];
    public string Counts => _snapshot is not { } s ? "尚无收片记录" :
        $"收到 {s.Photos.Count} 张　已入库 {s.Filed}　处理中 {s.Processing}　待入库 {s.Waiting}　失败 {s.Failed}　未分配 {s.Unassigned}";
    public string Context => _snapshot is not { } s ? "请选择拍摄项目" :
        $"档期　{s.Booking ?? (s.BookingId.HasValue ? "待核对" : "未关联")}　　当前分镜　{ShotName(s.CurrentShot)}";
    public string Library => _snapshot?.LibraryName is string name ? $"图库在线 · {name}" : "图库离线或尚未打开";
    public CaptureProject? Project
    {
        get => _project;
        set
        {
            if (!CanChoose || value is null || !SetProperty(ref _project, value)) return;
            ClearSelection();
            _ = RunAsync(LoadAsync);
        }
    }
    public ReviewItem? Selected
    {
        get => _selected;
        set
        {
            if (!SetProperty(ref _selected, value)) return;
            Shot = Shots.FirstOrDefault(x => x.Id == value?.Photo.EffectiveShot);
            Commands();
        }
    }
    public ReviewShot? Shot { get => _shot; set { if (SetProperty(ref _shot, value)) Commands(); } }
    public bool ExceptionsOnly { get => _exceptions; set { if (SetProperty(ref _exceptions, value)) Filter(Selected?.Photo.Receipt.Id); } }
    private bool Available => Visible && !Busy && !_stopped && Project is not null;
    private bool Editable => Available && _snapshot is { Archived: false } s && s.ProjectId == Project?.Id &&
        Selected is { } item && item.Photo.Receipt.ProjectId == s.ProjectId && item.Photo.Receipt.StabilityState == TetherStabilityState.Stable &&
        item.Photo.Reason != "CAPTURE_CONTEXT_CONFLICT";
    private void Commands()
    {
        UndoAssignment.RaiseCanExecuteChanged(); RedoAssignment.RaiseCanExecuteChanged(); OpenStudio.RaiseCanExecuteChanged(); Open.RaiseCanExecuteChanged(); Refresh.RaiseCanExecuteChanged(); Assign.RaiseCanExecuteChanged(); Retry.RaiseCanExecuteChanged(); Recheck.RaiseCanExecuteChanged();
    }
    private string ShotName(Guid? id) => id is null ? "未分配" : Shots.FirstOrDefault(x => x.Id == id)?.Label ??
        _snapshot?.Shots.FirstOrDefault(x => x.ShotId == id)?.Name + "（历史分镜）";
    private static string Explain(string? error) => error switch
    {
        "DERIVED_EXPORT_NOT_CAPTURE" => "这是已有导出成片，不作为新拍摄原片入库。",
        null => "", "LIBRARY_OFFLINE" => "收片时未开库或图库离线。请先打开目标图库，再重试此张。",
        "LIBRARY_CHANGED" => "当前图库与收片目标不一致。请重新打开原图库。",
        "HANDOFF_INTERRUPTED" => "上次入库被中断，可重试此张。", "HANDOFF_RUNNING" => "入库核验中，请稍后刷新。",
        "SOURCE_MISSING" => "原片或项目副本不在线，请重新接入原盘。",
        "CAPTURE_STALE" => "收片状态已改变、同路径有其他记录或还有复制任务，请刷新并核对会话。",
        "SOURCE_NOT_STABLE" => "文件尚未写完或未能读取，请恢复看守后重新核对。",
        "ANNOTATION_CONFLICT" or "ANNOTATION_CONCURRENT_CONFLICT" => "标注有冲突，请在联机拍摄中核对两份标注。",
        "IDENTITY_CONFLICT" or "CAPTURE_CONTEXT_CONFLICT" or "SOURCE_CHANGED" => "来源身份不一致，已保留原记录，请核对文件与图库。",
        _ => $"请检查文件占用、磁盘和图库权限。原因 {error}"
    };
    private void Filter(Guid? keep)
    {
        Items = ExceptionsOnly ? _all.Where(x => x.Photo.Progress is CaptureProgress.Waiting or CaptureProgress.Failed ||
            x.Photo.EffectiveShot is null || x.Note.Length != 0).ToArray() : _all;
        OnPropertyChanged(nameof(Items));
        Selected = Items.FirstOrDefault(x => x.Photo.Receipt.Id == keep) ?? Items.FirstOrDefault();
        OnPropertyChanged(nameof(Selected));
    }
    private void ClearSelection()
    {
        _snapshot = null; _all = []; _batchSelection=[]; Shots = []; Selected = null; Shot = null;
        Filter(null); NotifySummary();
    }
    private void NotifySummary()
    {
        foreach (var name in new[] { nameof(Counts), nameof(Context), nameof(Library), nameof(Shots) }) OnPropertyChanged(name);
    }
    private Task RunAsync(Func<int, Task> operation)
    {
        if (_stopped || Busy) return Task.CompletedTask;
        Busy = true;
        var task = GuardAsync(operation, ++_epoch);
        _active.Add(task);
        return ObserveAsync(task);
    }
    private async Task ObserveAsync(Task task)
    {
        try { await task; } finally { _active.Remove(task); }
    }
    private async Task GuardAsync(Func<int, Task> operation, int epoch)
    {
        try { await operation(epoch); }
        catch (OperationCanceledException) when (_stopped) { }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or InvalidOperationException
            or ArgumentException or FormatException or System.Text.Json.JsonException or Microsoft.Data.Sqlite.SqliteException)
        {
            if (epoch == _epoch)
            {
                ClearSelection();
                Message = ex is InvalidDataException ? ex.Message : "收片核验未完成。请检查项目与磁盘，刷新后再试。";
            }
        }
        finally { Busy = false; if (_dirty) Invalidate(); }
    }
    private async Task OpenAsync(int epoch)
    {
        Visible = true; Message = "正在读取收片记录…"; ClearSelection();
        var id = _suggest();
        var choices = await Task.Run(() => _service.ProjectsAsync(_lifetime.Token));
        if (epoch != _epoch) return;
        Projects = choices;
        _project = Projects.FirstOrDefault(x => x.Id == id) ?? Projects.FirstOrDefault(x => x.Id == _project?.Id) ?? Projects.FirstOrDefault();
        OnPropertyChanged(nameof(Projects)); OnPropertyChanged(nameof(Project));
        if (_project is null) { Message = "尚无摄影项目。请先在工作台创建项目，再启动看守。"; return; }
        await LoadAsync(epoch);
    }
    private async Task LoadAsync(int epoch)
    {
        if (Project is not { } project) return;
        var keep = Selected?.Photo.Receipt.Id;
        var result = await Task.Run(() => _service.ReadAsync(project.Id, _lifetime.Token));
        if (epoch != _epoch || !Visible) return;
        _snapshot = result;
        Shots = result.Shots.Where(x => !x.IsArchived).Select((s,i) => new ReviewShot(s.ShotId, $"{i + 1:00} · {s.Name}")).ToArray();
        var names = Shots.ToDictionary(x => x.Id, x => x.Label);
        string Name(Guid? id) => !id.HasValue ? "未分配" : names.GetValueOrDefault(id.Value) ?? ShotName(id);
        _all = result.Photos.Select(p => new ReviewItem(p, p.Progress switch
        {
            CaptureProgress.Filed => p.AttributionPending ? "已入库 · 待确认分镜" : "已入库", CaptureProgress.Waiting => "待入库", CaptureProgress.Processing => "处理中", _ => "失败"
        }, Name(p.OriginalShot), Name(p.EffectiveShot), p.AttributionPending ? "目录监看无法确定快门时刻。请选择正确分镜并保存归属，原始观察证据保留。" : p.CanRecheckWrite
            ? "上次未确认写入完成。请先确认相机已传完此文件，再重新核对写入。" : Explain(p.Reason))).ToArray();
        NotifySummary(); Filter(keep);
        Shot = Shots.FirstOrDefault(x => x.Id == Selected?.Photo.EffectiveShot);
        OnPropertyChanged(nameof(Shot));
        Message = result.Archived ? "已归档项目，只读查看。" : _all.Count == 0 ? "此项目尚未收到照片。" : "";
    }
    private async Task OpenStudioAsync(int epoch)
    {
        var project = Project!.Id;
        var selected = Selected!.Photo;
        bool Current() => !_stopped && epoch == _epoch && Visible && Project?.Id == project && Selected?.Photo == selected;
        Message = "正在核验图库和原片…";
        try
        {
            var source = await Task.Run(() => _service.ResolveForStudioAsync(project, selected, _lifetime.Token));
            if (!Current()) return;
            var error = await _openPhoto!(project, source, Current, _lifetime.Token);
            if (!Current()) return;
            if (error is null) Dismiss();
            else Message = error;
        }
        catch (InvalidDataException ex) { if (Current()) Message = ex.Message; }
    }

    private async Task AssignAsync(int epoch)
    {
        var project=Project!.Id;var shot=Shot!.Id;
        var selected=(_batchSelection.Count>1?_batchSelection:[Selected!]).Select(x=>x.Photo).ToArray();
        var before=selected.ToDictionary(x=>x.Receipt.Id,x=>x.EffectiveShot);
        await Task.Run(()=>_service.AssignBatchAsync(project,selected.Select(x=>(x,(Guid?)shot)).ToArray(),_lifetime.Token));
        _undoAssignments.Push(new(project,before,selected.ToDictionary(x=>x.Receipt.Id,x=>(Guid?)shot)));_redoAssignments.Clear();
        if (_stopped) return;
        await _afterEdit(project);
        await LoadAsync(epoch);
        if (epoch == _epoch) Message = "已保存归属，原始收片记录保持不变。";
    }
    private async Task RestoreAssignmentAsync(bool redo,int epoch)
    {
        var from=redo?_redoAssignments:_undoAssignments;var to=redo?_undoAssignments:_redoAssignments;
        if(!from.TryPeek(out var edit) || Project?.Id!=edit.Project)return;
        var current=await Task.Run(()=>_service.ReadAsync(edit.Project,_lifetime.Token));
        var expected=redo?edit.Before:edit.After;var desired=redo?edit.After:edit.Before;
        var rows=desired.Select(x=>(current.Photos.Single(p=>p.Receipt.Id==x.Key),x.Value)).ToArray();
        if(rows.Any(x=>x.Item1.EffectiveShot!=expected[x.Item1.Receipt.Id]))throw new InvalidDataException("照片已由其他操作调整，请刷新后核对。");
        await Task.Run(()=>_service.AssignBatchAsync(edit.Project,rows,_lifetime.Token));
        from.Pop();to.Push(edit);await _afterEdit(edit.Project);await LoadAsync(epoch);
        Message=redo?"已重做归属，历史记录保留。":"已撤销归属，历史记录保留。";
    }

    private async Task RecheckAsync(int epoch)
    {
        var project = Project!.Id; var selected = Selected!.Photo;
        Message = "正在核对原文件及写入状态…";
        var error = await Task.Run(() => _service.RecheckWriteAsync(project, selected, _lifetime.Token));
        if (_stopped) return;
        if (error is null) await _afterEdit(project);
        await LoadAsync(epoch);
        if (epoch == _epoch) Message = error is null ? "原文件已写稳。请打开目标图库，点“重试此张入库”。" : Explain(error);
    }
    private async Task RetryAsync(int epoch)
    {
        var project = Project!.Id; var id = Selected!.Photo.Receipt.Id; var library = _snapshot!.LibraryId!.Value;
        var error = await Task.Run(() => _service.RetryAsync(project, id, library, _lifetime.Token));
        if (_stopped) return;
        if (error is null) await _afterEdit(project);
        await LoadAsync(epoch);
        if (epoch == _epoch) Message = error is null ? "已核对入库记录。" : Explain(error);
    }
    internal void Invalidate()
    {
        if (!Visible || _stopped) return;
        _dirty = true;
        if (!_debounce.IsEnabled) _debounce.Start();
    }
    private void OnRefreshTick(object? sender, EventArgs e)
    {
        _debounce.Stop();
        if (!Available) return;
        _dirty = false;
        _ = RunAsync(LoadAsync);
    }
    public void Dismiss()
    {
        ++_epoch; Visible = false; _dirty = false; _debounce.Stop(); ClearSelection();
    }
    public async ValueTask DisposeAsync()
    {
        if (_stopped) return;
        _stopped = true; Dismiss(); _debounce.Tick -= OnRefreshTick;
        _lifetime.Cancel();
        await Task.WhenAll(_active.ToArray());
        _lifetime.Dispose();
    }
}
