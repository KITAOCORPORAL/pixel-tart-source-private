using System.Collections.ObjectModel;
using System.Windows.Media.Imaging;
using RAWSelectionAssistant.Core.Services.Projects;
using RAWSelectionAssistant.Core.Utilities;
using RAWSelectionAssistant.Services;
using RAWSelectionAssistant.Utilities;

namespace RAWSelectionAssistant.ViewModels;

public sealed record TetherShootingLook(Guid? Id, string Name);

public sealed class TetherShotExecutionViewModel : ObservableObject
{
    private readonly ProjectShotStore _store;
    private readonly PlanningProjectStore _planning;
    private readonly ProjectShotExecution _execution = new();
    private readonly PlanningExecutionContextService _contexts;
    private readonly SemaphoreSlim _transition = new(1, 1);
    private volatile ShootExecutionContext? _captureContext;
    internal ShootExecutionContext? DiscoveryContext => _captureContext;
    internal ShootExecutionContext? CaptureContext => _captureContext is { CurrentShotId: not null } active ? active : null;
    private Guid? _projectId;
    private IReadOnlyDictionary<Guid,Guid?> _captureAssignments = new Dictionary<Guid,Guid?>();
    private TetherShootingLook? _selectedLook;
    public ObservableCollection<TetherShootingLook> ShootingLooks { get; } = [];
    public TetherShootingLook? SelectedLook { get => _selectedLook; set {
        if(SetProperty(ref _selectedLook,value) && value is not null && Current?.CaptureLookId != value.Id && Shots.FirstOrDefault(s=>s.CaptureLookId==value.Id) is {} shot)
            _ = SelectAsync(shot.ShotId);
    } }
    public string CaptureCountText => $"本镜已确认 {_captureAssignments.Count(x=>x.Value==Current?.ShotId && x.Value.HasValue)} 张 · 本造型已确认 {_captureAssignments.Count(x=>x.Value.HasValue && Shots.Any(s=>s.ShotId==x.Value && s.CaptureLookId==Current?.CaptureLookId))} 张 · 待确认 {_captureAssignments.Count(x=>!x.Value.HasValue)} 张";
    public void SetCaptureAssignments(IReadOnlyDictionary<Guid,Guid?> assignments) { _captureAssignments=assignments; OnPropertyChanged(nameof(CaptureCountText)); }

    private ProjectShot? _current;
    private ShotReferenceKind _selectedKind = ShotReferenceKind.Lighting;
    private ProjectShotReference? _selectedReference;
    private string _statusText = "当前项目还没有可执行的拍摄参考。";
    private BitmapSource? _quickPreviewImage;
    private BitmapSource? _pinnedReferenceImage;
    private bool _quickPreviewOpen;
    public Func<Guid?, Task>? EffectiveLookChanged { get; set; }

    public TetherShotExecutionViewModel(ProjectShotStore? store = null, PlanningProjectStore? planning = null,
        PlanningExecutionContextService? contexts = null)
    {
        _store = store ?? new(Path.Combine(AppDataPaths.DataDirectory, "ProjectShots"));
        _planning = planning ?? new(Path.Combine(AppDataPaths.DataDirectory, "ProjectPlanning"));
        var visuals = Path.Combine(AppDataPaths.DataDirectory, "ProjectVisuals");
        _contexts = contexts ?? new(_store, _planning, new(visuals), new(visuals));
        PreviousShotCommand = new AsyncRelayCommand(_ => MoveAsync(-1), _ => Current is not null && CurrentIndex > 0);
        NextShotCommand = new AsyncRelayCommand(_ => MoveAsync(1), _ => Current is not null && CurrentIndex < Shots.Count - 1);
        MarkInProgressCommand = new AsyncRelayCommand(_ => SetShotStatusAsync(ProjectShotStatus.InProgress), _ => Current is not null);
        MarkShotCompletedCommand = new AsyncRelayCommand(_ => SetShotStatusAsync(ProjectShotStatus.Completed), _ => Current is not null);
        MarkPoseCompletedCommand = new AsyncRelayCommand(value => SetPoseCompletedAsync(value as ProjectShotReference), value => value is ProjectShotReference { Kind: ShotReferenceKind.Pose });
        TogglePinCommand = new AsyncRelayCommand(value => TogglePinAsync(value as ProjectShotReference), value => value is ProjectShotReference);
        OpenQuickPreviewCommand = new AsyncRelayCommand(value => OpenQuickPreviewAsync(value as ProjectShotReference), value => value is ProjectShotReference);
        CloseQuickPreviewCommand = new RelayCommand(_ => { IsQuickPreviewOpen=false; QuickPreviewImage=null; });
        SelectReferenceKindCommand = new RelayCommand(value => { if (value is ShotReferenceKind kind) SelectedKind = kind; });
    }

    public ObservableCollection<ProjectShot> Shots { get; } = [];
    public ObservableCollection<ProjectShotReference> VisibleReferences { get; } = [];
    public IReadOnlyList<ShotReferenceKind> ReferenceKinds { get; } = [ShotReferenceKind.Lighting, ShotReferenceKind.Pose, ShotReferenceKind.Storyboard, ShotReferenceKind.Styling];
    public ProjectShot? Current { get => _current; private set { if (SetProperty(ref _current, value)) { OnPropertyChanged(nameof(ShotPositionText)); OnPropertyChanged(nameof(Notes)); RefreshReferences(); OnPropertyChanged(nameof(CaptureCountText)); RaiseCommands(); } } }
    public ProjectShotReference? SelectedReference { get => _selectedReference; set { if(SetProperty(ref _selectedReference,value)) _=LoadSelectedPinnedAsync(); } }
    public ShotReferenceKind SelectedKind { get => _selectedKind; set { if (SetProperty(ref _selectedKind, value)) RefreshReferences(); } }
    public string ShotPositionText => Current is null ? "无拍摄 Shot" : $"Shot {CurrentIndex + 1:00} / {Shots.Count:00} · {Current.Name}";
    public string? Notes => Current?.Notes;
    public string StatusText { get => _statusText; private set => SetProperty(ref _statusText, value); }
    public BitmapSource? QuickPreviewImage { get=>_quickPreviewImage; private set=>SetProperty(ref _quickPreviewImage,value); }
    public BitmapSource? PinnedReferenceImage { get=>_pinnedReferenceImage; private set=>SetProperty(ref _pinnedReferenceImage,value); }
    public bool IsQuickPreviewOpen { get=>_quickPreviewOpen; private set=>SetProperty(ref _quickPreviewOpen,value); }
    public bool HasPinnedReference => Current?.References.Any(item=>item.IsPinned) == true;
    public ProjectShotReference? PinnedReference => Current?.References.FirstOrDefault(item=>item.IsPinned);
    public int CurrentIndex => Current is null ? -1 : Shots.ToList().FindIndex(shot => shot.ShotId == Current.ShotId);
    public AsyncRelayCommand PreviousShotCommand { get; }
    public AsyncRelayCommand NextShotCommand { get; }
    public AsyncRelayCommand MarkInProgressCommand { get; }
    public AsyncRelayCommand MarkShotCompletedCommand { get; }
    public AsyncRelayCommand MarkPoseCompletedCommand { get; }
    public AsyncRelayCommand TogglePinCommand { get; }
    public AsyncRelayCommand OpenQuickPreviewCommand { get; }
    public RelayCommand CloseQuickPreviewCommand { get; }
    public RelayCommand SelectReferenceKindCommand { get; }

    public async Task LoadAsync(Guid? projectId, CancellationToken token = default)
    {
        await _transition.WaitAsync(token);
        try
        {
            if (projectId is not Guid project)
            {
                Publish(null, [], null);
                return;
            }
            var (active, context) = await _contexts.LoadDiscoveryAsync(project, token);
            token.ThrowIfCancellationRequested();
            Publish(project, active, context);
            await NotifyLookAsync();
        }
        catch (Exception ex) when (IsStorageFailure(ex))
        {
            Publish(projectId, [], null);
            StatusText = "当前分镜读取失败。新照片暂不关联分镜，请检查策划文件后重新载入。";
        }
        finally { _transition.Release(); }
    }

    private static bool IsStorageFailure(Exception ex) => ex is IOException or UnauthorizedAccessException
        or InvalidDataException or System.Text.Json.JsonException or ArgumentException;

    private void Publish(Guid? project, ProjectShot[] shots, ShootExecutionContext? context)
    {
        _projectId = project;
        _execution.Load(shots, context?.CurrentShotId);
        // Discovery runs off the UI thread. Only publish a complete immutable snapshot,
        // never the mutable cursor used while a different shot is being saved.
        _captureContext = context;
        Shots.Clear();
        foreach (var shot in shots) Shots.Add(shot);
        ShootingLooks.Clear();
        foreach(var group in shots.GroupBy(s=>s.CaptureLookId)) ShootingLooks.Add(new(group.Key,group.First().CaptureLookName??"未指定造型"));
        Current = _execution.Current;
        _selectedLook = ShootingLooks.FirstOrDefault(x=>x.Id==Current?.CaptureLookId);
        OnPropertyChanged(nameof(SelectedLook));
        StatusText = project is null ? "当前文件夹监看没有关联项目，拍摄参考不可用。"
            : Current is null ? "当前项目还没有可执行的拍摄参考。"
            : context?.CurrentShotId is null ? "仅预览参考，未指定当前分镜。新照片暂不关联分镜。"
            : "拍摄参考只读取引用，不复制或修改原图。";
    }

    public Task SelectAsync(Guid shotId) => EditAsync(cursor =>
        cursor.Shots.Any(s => s.ShotId == shotId) ? BeginShot(cursor, cursor.Select(shotId)) : null, changeLook: true);

    private static ProjectShot BeginShot(ProjectShotExecution cursor, ProjectShot shot) =>
        shot.Status == ProjectShotStatus.NotStarted ? cursor.SetStatus(ProjectShotStatus.InProgress) : shot;

    private Task MoveAsync(int delta) => EditAsync(cursor =>
        cursor.Move(delta) is { } shot ? BeginShot(cursor, shot) : null, changeLook: true);

    private Task SetShotStatusAsync(ProjectShotStatus status) => EditAsync(cursor => cursor.SetStatus(status));
    private Task SetPoseCompletedAsync(ProjectShotReference? reference) => EditAsync(cursor =>
        reference is null ? null : cursor.SetPoseStatus(reference.ReferenceId, PoseExecutionStatus.Completed, advance: true));
    private async Task TogglePinAsync(ProjectShotReference? reference)
    {
        if (reference is null) return;
        await EditAsync(cursor => cursor.SetPinned(reference.ReferenceId, !reference.IsPinned), selectShot: false);
        await LoadSelectedPinnedAsync();
    }

    private async Task EditAsync(Func<ProjectShotExecution, ProjectShot?> edit, bool changeLook = false, bool selectShot = true)
    {
        var original = Current;
        if (original is null) return;
        await _transition.WaitAsync();
        try
        {
            if (!ReferenceEquals(Current, original) || _projectId != original.ProjectId) return;
            var shot = edit(_execution);
            if (shot is null) return;
            await _store.SaveAsync(shot);
            if (selectShot) await _planning.SetCurrentShotAsync(shot.ProjectId, shot.ShotId);
            var (active, context) = await _contexts.LoadDiscoveryAsync(shot.ProjectId);
            Publish(shot.ProjectId, active, context);
            if (changeLook) await NotifyLookAsync();
        }
        catch (Exception ex) when (IsStorageFailure(ex))
        {
            // Do not continue assigning files to the old shot if only part of the save completed.
            _captureContext = null;
            _execution.Load(Shots, Current?.ShotId);
            StatusText = "分镜保存或读取失败。新照片暂不关联分镜，请重新载入策划。";
        }
        finally { _transition.Release(); }
    }

    private async Task OpenQuickPreviewAsync(ProjectShotReference? reference)
    {
        if(reference is null)return; SelectedReference=reference;var path=ResolvePath(reference);if(path is null){StatusText="该参考当前只有素材标识，需在素材库可用时加载。";return;}
        try{QuickPreviewImage=await BitmapFileLoader.LoadAsync(path,2048,CancellationToken.None);IsQuickPreviewOpen=true;StatusText="快速预览不会调用系统图片查看器。";}
        catch(Exception ex)when(ex is IOException or UnauthorizedAccessException or FileFormatException or NotSupportedException){StatusText="拍摄参考暂时不可读取，引用保持不变。";}
    }
    private async Task LoadSelectedPinnedAsync(){var path=ResolvePath(PinnedReference);if(path is null){PinnedReferenceImage=null;return;}try{PinnedReferenceImage=await BitmapFileLoader.LoadAsync(path,1024,CancellationToken.None);}catch{PinnedReferenceImage=null;}}
    private static string? ResolvePath(ProjectShotReference? reference)=>reference?.ExternalReference is { Length:>0 } value && File.Exists(value)?value:null;
    private Task NotifyLookAsync() => EffectiveLookChanged?.Invoke(Current?.ReferenceLookId) ?? Task.CompletedTask;
    private void RefreshReferences() { VisibleReferences.Clear(); if (Current is not null) foreach (var reference in Current.References.Where(item => item.Kind == SelectedKind)) VisibleReferences.Add(reference); SelectedReference = VisibleReferences.FirstOrDefault(item => item.PoseStatus == PoseExecutionStatus.Current) ?? VisibleReferences.FirstOrDefault(); OnPropertyChanged(nameof(HasPinnedReference));OnPropertyChanged(nameof(PinnedReference)); }
    private void RaiseCommands() { PreviousShotCommand.RaiseCanExecuteChanged(); NextShotCommand.RaiseCanExecuteChanged(); MarkInProgressCommand.RaiseCanExecuteChanged(); MarkShotCompletedCommand.RaiseCanExecuteChanged(); }
}
