using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows.Data;
using RAWSelectionAssistant.Core.Models;
using RAWSelectionAssistant.Core.Services.AssetLibrary;
using RAWSelectionAssistant.Core.Services.Bookings;
using RAWSelectionAssistant.Core.Services.Database;
using RAWSelectionAssistant.Core.Services.FreeCanvas;
using RAWSelectionAssistant.Core.Services.Projects;
using RAWSelectionAssistant.Core.Utilities;
using RAWSelectionAssistant.Services;
using RAWSelectionAssistant.Utilities;

namespace RAWSelectionAssistant.ViewModels;

public sealed partial class PlanningCenterViewModel : ObservableObject
{
    private IProjectRepository _projects;
    private IShootBookingService _bookings;
    private readonly IDialogService _dialogs;
    private ProjectShotStore _shots;
    private PlanningProjectStore _planning;
    private ProjectVisualReferenceStore _visuals;
    private ReferenceLookStore _looks;
    private CanvasDocumentStore _canvases;
    private IInspirationTrayService? _inspiration;
    private PhotoProjectRecord? _project;
    private ShootBooking? _booking;
    private PlanningProjectState? _state;
    private readonly IdentityBridgeRepository? _captureBridge;
    private string? _captureSummary;
    private ProjectShot? _selectedShot;
    private ProjectShotReference? _selectedReference;
    private string _searchText="";
    private ProjectShotStatus? _filter;
    private string _saveStatus="已保存";
    private bool _isQuickPreviewOpen;
    private bool _isSourceDrawerOpen;
    private ShotReferenceKindOption _selectedReferenceKind=ShotReferenceKindOption.All[0];
    private string _shotTitle="";
    private string _shotScene="";
    private string _shotNotes="";
    private string _referenceNote="";
    private int _shotEstimatedMinutes;
    private bool _isInspectorEditing;
    private ShotReferenceKind? _referenceFilter;

    public PlanningCenterViewModel(IProjectRepository projects, IShootBookingService bookings, IDialogService dialogs,
        ProjectShotStore? shots=null, PlanningProjectStore? planning=null, ProjectVisualReferenceStore? visuals=null,
        ReferenceLookStore? looks=null, CanvasDocumentStore? canvases=null, IInspirationTrayService? inspiration=null,
        IdentityBridgeRepository? captureBridge=null)
    {
        _captureBridge = captureBridge;
        _projects=projects;_bookings=bookings;_dialogs=dialogs;
        _shots=shots??new(Path.Combine(AppDataPaths.DataDirectory,"ProjectShots"));
        _planning=planning??new(Path.Combine(AppDataPaths.DataDirectory,"ProjectPlanning"));
        _shots.BindPlanningLifecycle(_planning);
        _visuals=visuals??new(Path.Combine(AppDataPaths.DataDirectory,"ProjectVisuals"));
        _looks=looks??new(Path.Combine(AppDataPaths.DataDirectory,"ProjectVisuals"));
        _canvases=canvases??new(Path.Combine(AppDataPaths.DataDirectory,"FreeCanvas"));_inspiration=inspiration;
        ShotsView=CollectionViewSource.GetDefaultView(Shots);ShotsView.Filter=FilterShot;ReferencesView=CollectionViewSource.GetDefaultView(References);ReferencesView.Filter=FilterReference;
        NewShotCommand=new AsyncRelayCommand(_=>NewShotAsync());DuplicateShotCommand=new AsyncRelayCommand(_=>DuplicateShotAsync(),_=>SelectedShot is not null);
        ArchiveShotCommand=new AsyncRelayCommand(_=>ArchiveShotAsync(),_=>SelectedShot is not null);SetCurrentShotCommand=new AsyncRelayCommand(_=>SetCurrentShotAsync(),_=>SelectedShot is not null);
        MarkShotCompletedCommand=new AsyncRelayCommand(_=>SetStatusAsync(ProjectShotStatus.Completed),_=>SelectedShot is not null);MarkShotSkippedCommand=new AsyncRelayCommand(_=>SetStatusAsync(ProjectShotStatus.Skipped),_=>SelectedShot is not null);
        MoveShotUpCommand=new AsyncRelayCommand(_=>MoveShotAsync(-1),_=>CanMove(-1));MoveShotDownCommand=new AsyncRelayCommand(_=>MoveShotAsync(1),_=>CanMove(1));
        RemoveReferenceCommand=new AsyncRelayCommand(_=>RemoveReferenceAsync(),_=>SelectedShot is not null&&SelectedReference is not null);
        TogglePinCommand=new AsyncRelayCommand(_=>TogglePinAsync(),_=>SelectedShot is not null&&SelectedReference is not null);
        AddLocalReferenceCommand=new AsyncRelayCommand(_=>AddLocalReferenceAsync(),_=>SelectedShot is not null);
        MoveReferenceUpCommand=new AsyncRelayCommand(_=>MoveReferenceAsync(-1),_=>CanMoveReference(-1));
        MoveReferenceDownCommand=new AsyncRelayCommand(_=>MoveReferenceAsync(1),_=>CanMoveReference(1));
        OpenQuickPreviewCommand=new RelayCommand(_=>IsQuickPreviewOpen=SelectedReference is not null,_=>SelectedReference is not null);CloseQuickPreviewCommand=new RelayCommand(_=>IsQuickPreviewOpen=false);
        ToggleSourceDrawerCommand=new RelayCommand(_=>IsSourceDrawerOpen=!IsSourceDrawerOpen);
        ToggleInspectorEditCommand=new RelayCommand(_=>IsInspectorEditing=!IsInspectorEditing);
        ViewCapturedAssetsCommand=new RelayCommand(_=>{if(ProjectId is Guid project)ViewAssetsRequested?.Invoke(this,new(null,project));},_=>ProjectId is not null);
        EnterTetherCommand=new AsyncRelayCommand(_=>EnterTetherAsync(),_=>ProjectId is not null&&SelectedShot is not null);
        InitializeOverview();
        InitializeDocument();
    }

    public event EventHandler<ShootExecutionContext>? EnterTetherRequested;
    public event EventHandler<AssetLibraryNavigationRequestEventArgs>? ViewAssetsRequested;
    public ObservableCollection<ProjectShot> Shots{get;}=[]; public ICollectionView ShotsView{get;}
    public ObservableCollection<ProjectShotReference> References{get;}=[]; public ICollectionView ReferencesView{get;} public ObservableCollection<PlanningVisualLink> VisualLinks{get;}=[];
    public ObservableCollection<CanvasDocument> ProjectCanvases{get;}=[];public ObservableCollection<InspirationCollectionSummary> ProjectBoards{get;}=[];
    public ObservableCollection<ProjectPaletteColorItem> PaletteColors{get;}=[];public ObservableCollection<ReferenceLook> ColorSchemes{get;}=[];
    public ObservableCollection<PlanningToneZoneItem> ToneZones{get;}=[];
    public RelayCommand OpenQuickPreviewCommand{get;} public RelayCommand CloseQuickPreviewCommand{get;} public RelayCommand ToggleSourceDrawerCommand{get;} public RelayCommand ToggleInspectorEditCommand{get;} public RelayCommand ViewCapturedAssetsCommand{get;}
    public AsyncRelayCommand NewShotCommand{get;} public AsyncRelayCommand DuplicateShotCommand{get;} public AsyncRelayCommand ArchiveShotCommand{get;} public AsyncRelayCommand SetCurrentShotCommand{get;}
    public AsyncRelayCommand MarkShotCompletedCommand{get;} public AsyncRelayCommand MarkShotSkippedCommand{get;} public AsyncRelayCommand MoveShotUpCommand{get;} public AsyncRelayCommand MoveShotDownCommand{get;}
    public AsyncRelayCommand RemoveReferenceCommand{get;} public AsyncRelayCommand TogglePinCommand{get;}
    public AsyncRelayCommand AddLocalReferenceCommand{get;} public AsyncRelayCommand MoveReferenceUpCommand{get;} public AsyncRelayCommand MoveReferenceDownCommand{get;}
    public AsyncRelayCommand EnterTetherCommand{get;private set;}=null!;
    public Guid? ProjectId=>_project?.Id;public string ProjectName=>_project?.Name??"未选择项目";public string BookingDate=>_booking?.StartAtUtc.ToLocalTime().ToString("MM月dd日")??"未安排日期";public string Location=>_booking?.Location??"未填写地点";
    public string ProgressText=>$"{Shots.Count(shot=>shot.Status==ProjectShotStatus.Completed)} / {Shots.Count} 已拍";public string EstimatedTimeText=>$"预计 {Shots.Sum(shot=>shot.EstimatedMinutes)} 分钟";
    public string CapturedAssetText => _captureSummary ?? (_state?.CapturedAssets is { Count: > 0 } ? "已拍素材待核对" : "已拍素材 0 张");
    public string SaveStatus{get=>_saveStatus;private set=>SetProperty(ref _saveStatus,value);}public bool HasProject=>ProjectId is not null;public bool HasShots=>Shots.Count>0;
    public ProjectShot? SelectedShot{get=>_selectedShot;set{var current=value is null?null:_pendingShots.GetValueOrDefault(value.ShotId,value);if(SetProperty(ref _selectedShot,current)){LoadShotEditor(current);RefreshReferences();OnPropertyChanged(nameof(ShotHeading));OnPropertyChanged(nameof(InspectorHeading));ProjectContextChanged?.Invoke(this,EventArgs.Empty);}}}
    public ProjectShotReference? SelectedReference{get=>_selectedReference;set{if(SetProperty(ref _selectedReference,value)){_referenceNote=value?.Note??"";OnPropertyChanged(nameof(ReferenceNote));OnPropertyChanged(nameof(InspectorHeading));}}}
    public string ShotHeading=>SelectedShot is null?"尚未建立拍摄清单":$"Shot {SelectedShot.Order+1:00} · {SelectedShot.Name}";public string InspectorHeading=>SelectedReference?.Title??SelectedShot?.Name??ProjectName;
    public string SearchText{get=>_searchText;set{if(SetProperty(ref _searchText,value))ShotsView.Refresh();}}public ProjectShotStatus? SelectedFilter{get=>_filter;set{if(SetProperty(ref _filter,value))ShotsView.Refresh();}}
    public bool IsQuickPreviewOpen{get=>_isQuickPreviewOpen;set=>SetProperty(ref _isQuickPreviewOpen,value);}public bool IsSourceDrawerOpen{get=>_isSourceDrawerOpen;set=>SetProperty(ref _isSourceDrawerOpen,value);}
    public bool IsInspectorEditing{get=>_isInspectorEditing;set{if(SetProperty(ref _isInspectorEditing,value)){OnPropertyChanged(nameof(InspectorEditText));OnPropertyChanged(nameof(InspectorEditTooltip));}}}
    public string InspectorEditText=>IsInspectorEditing?"完成":"编辑";
    public string InspectorEditTooltip=>IsInspectorEditing?"完成编辑":"编辑拍摄信息";
    public ShotReferenceKind? ReferenceFilter{get=>_referenceFilter;set{if(SetProperty(ref _referenceFilter,value))ReferencesView.Refresh();}}
    public IReadOnlyList<ShotReferenceKindOption> ReferenceKinds=>ShotReferenceKindOption.All;
    public ShotReferenceKindOption SelectedReferenceKind{get=>_selectedReferenceKind;set=>SetProperty(ref _selectedReferenceKind,value);}
    public string ShotTitle{get=>_shotTitle;set{if(SetProperty(ref _shotTitle,value))QueueShotAutosave();}}
    private string _shotCaptureLookName = "";
    public string ShotCaptureLookName { get => _shotCaptureLookName; set { if(SetProperty(ref _shotCaptureLookName,value)) QueueShotAutosave(); } }
    public string ShotScene{get=>_shotScene;set{if(SetProperty(ref _shotScene,value))QueueShotAutosave();}}
    public string ShotNotes{get=>_shotNotes;set{if(SetProperty(ref _shotNotes,value))QueueShotAutosave();}}
    public int ShotEstimatedMinutes{get=>_shotEstimatedMinutes;set{if(SetProperty(ref _shotEstimatedMinutes,Math.Clamp(value,0,1440)))QueueShotAutosave();}}
    public string ReferenceNote{get=>_referenceNote;set{if(SetProperty(ref _referenceNote,value))QueueReferenceAutosave();}}
    public string ShootGoal{get=>_state?.Summary?.ShootGoal??"";set=>UpdateSummary(summary=>summary with{ShootGoal=value});}public string Keywords{get=>string.Join(" / ",_state?.Summary?.Keywords??[]);set=>UpdateSummary(summary=>summary with{Keywords=value.Split(['/','，',','],StringSplitOptions.RemoveEmptyEntries)});}
    public string ClientRequirements{get=>_state?.Summary?.ClientRequirements??"";set=>UpdateSummary(summary=>summary with{ClientRequirements=value});}public string MustCapture{get=>_state?.Summary?.MustCapture??"";set=>UpdateSummary(summary=>summary with{MustCapture=value});}
    public string PlanningNotes{get=>_state?.Summary?.Notes??"";set=>UpdateSummary(summary=>summary with{Notes=value});}public string OutputPurpose{get=>_state?.Summary?.OutputPurpose??"";set=>UpdateSummary(summary=>summary with{OutputPurpose=value});}

    private bool _isPlanningLoading;
    public bool IsPlanningLoading{get=>_isPlanningLoading;private set=>SetProperty(ref _isPlanningLoading,value);}
    public async Task LoadAsync(Guid projectId,Guid? bookingId=null,CancellationToken token=default)
    {
        if(IsPlanningLoading)throw new InvalidOperationException("策划正在载入，请等待当前操作完成。");
        CancelCanvasCapture();IsPlanningLoading=true;
        try{await LoadPlanningCoreAsync(projectId,bookingId,token);}
        finally{IsPlanningLoading=false;}
    }
    private async Task LoadPlanningCoreAsync(Guid projectId,Guid? bookingId,CancellationToken token)
    {
        InvalidateReferenceRefresh();
        if (!await FlushAsync()) throw new IOException("请先保存当前策划。");
        EditorGeneration++;ResetPlanningExpenses();
        _captureSummary = null;
        _project=(await _projects.ListAsync(token)).FirstOrDefault(item=>item.Id==projectId);if(_project is null)throw new InvalidOperationException("项目不存在或已归档。");
        _state=await _planning.LoadAsync(projectId,token);_booking=null;if((bookingId??_state.BookingId) is Guid id){_booking=await _bookings.GetAsync(id,false,token);if(_state.BookingId!=id){_state=_state with{BookingId=id};await _planning.SaveAsync(_state,token);_state=await _planning.LoadAsync(projectId,token);}}
        var catalog=await _shots.LoadAsync(projectId,token);Shots.Clear();foreach(var shot in catalog.Shots.Where(item=>!item.IsArchived).OrderBy(item=>item.Order))Shots.Add(shot);SelectedShot=Shots.FirstOrDefault(item=>item.ShotId==_state.CurrentShotId)??Shots.FirstOrDefault();
        VisualLinks.Clear();foreach(var link in _state.VisualLinks??[])VisualLinks.Add(link);ProjectCanvases.Clear();foreach(var canvas in await _canvases.ListAsync(projectId,token))ProjectCanvases.Add(canvas);
        ProjectBoards.Clear();if(_inspiration is not null)foreach(var board in (await _inspiration.ListCollectionsAsync(token)).Where(item=>item.ProjectId==projectId))ProjectBoards.Add(board);
        var visual=await _visuals.LoadAsync(projectId,token);PaletteColors.Clear();if(visual.DefaultPalette is not null)foreach(var color in visual.DefaultPalette.Colors)PaletteColors.Add(new(color.Hex,color.Weight));ToneZones.Clear();if(visual.DefaultToneTarget is not null)foreach(var item in visual.DefaultToneTarget.Zones.Ratios.Select((ratio,index)=>new PlanningToneZoneItem(index,ratio)))ToneZones.Add(item);
        ColorSchemes.Clear();var catalogLooks=await _looks.LoadAsync(token);foreach(var look in catalogLooks.Looks.Where(item=>item.ProjectId==projectId))ColorSchemes.Add(look);
        NotifyAll();EnterTetherCommand.RaiseCanExecuteChanged();
        IsOverview=false; ProjectContextChanged?.Invoke(this,EventArgs.Empty);
        ContentPage="文字"; IsDocumentEditing=false; IsPreviewMode=false;
        await LoadDocumentAsync();
        await RefreshPlanningListAsync(token);
    }

    private async Task NewShotAsync()
    {
        if (ProjectId is not Guid project || !await FlushAsync()) return;
        var now = DateTimeOffset.UtcNow;
        var shot = new ProjectShot(Guid.NewGuid(), project, Shots.Count, "未命名拍摄", ProjectShotStatus.NotStarted, null, null, [], now, now, EstimatedMinutes: 10).Normalize();
        StageShot(shot); if (await FlushAsync()) { SelectedShot = shot; NotifyAll(); }
    }
    private async Task DuplicateShotAsync()
    {
        if (!await FlushAsync() || SelectedShot is not { } source) return;
        var now = DateTimeOffset.UtcNow;
        var copy = source with { ShotId = Guid.NewGuid(), Order = Shots.Count, Name = source.Name + " 副本", Status = ProjectShotStatus.NotStarted,
            CapturedAt = null, CreatedAt = now, UpdatedAt = now, CustomValues = new(source.CustomValues),
            References = source.References.Select(r => r with { ReferenceId = Guid.NewGuid(), PoseStatus = PoseExecutionStatus.NotShot }).ToArray() };
        StageShot(copy); if (await FlushAsync()) { SelectedShot = copy; NotifyAll(); }
    }
    private async Task ArchiveShotAsync()
    {
        if (!await FlushAsync() || SelectedShot is not { } shot || !_dialogs.Confirm("归档此镜头？原始照片与参考文件不会删除。", "归档镜头")) return;
        StageShot(shot with { IsArchived = true, UpdatedAt = DateTimeOffset.UtcNow });
        if (await FlushAsync()) { SelectedShot = Shots.FirstOrDefault(); NotifyAll(); }
    }
    private async Task SetCurrentShotAsync(){if(!await FlushAsync() || ProjectId is not Guid project||SelectedShot is null)return;await _planning.SetCurrentShotAsync(project,SelectedShot.ShotId);_state=await _planning.LoadAsync(project);await SetStatusAsync(ProjectShotStatus.InProgress);}
    private async Task SetStatusAsync(ProjectShotStatus status)
    {
        if (!await FlushAsync() || SelectedShot is not { } shot) return;
        StageShot(shot with { Status = status, CapturedAt = status == ProjectShotStatus.Completed ? DateTimeOffset.UtcNow : shot.CapturedAt, UpdatedAt = DateTimeOffset.UtcNow });
        await FlushAsync(); NotifyAll();
    }
    private bool CanMove(int delta)=>SelectedShot is not null&&Shots.IndexOf(SelectedShot)+delta>=0&&Shots.IndexOf(SelectedShot)+delta<Shots.Count;
    private async Task MoveShotAsync(int delta)
    {
        if (SelectedShot is not { } selected) return;
        var index = Shots.ToList().FindIndex(s => s.ShotId == selected.ShotId); var target = index + delta;
        if (index < 0 || target < 0 || target >= Shots.Count) return;
        await ReorderShotAsync(selected, Shots[target]);
    }
    public async Task ReorderShotAsync(ProjectShot source, ProjectShot target)
    {
        if (!await FlushAsync() || ProjectId is null || source.ShotId == target.ShotId) return;
        var ordered = Shots.ToList(); var from = ordered.FindIndex(s => s.ShotId == source.ShotId); var to = ordered.FindIndex(s => s.ShotId == target.ShotId);
        if (from < 0 || to < 0) return;
        var moved = ordered[from]; ordered.RemoveAt(from); ordered.Insert(to, moved);
        for (var i = 0; i < ordered.Count; i++) StageShot(ordered[i] with { Order = i });
        if (await FlushAsync())
        {
            var selected = SelectedShot?.ShotId; var sorted = Shots.OrderBy(s => s.Order).ToArray();
            Shots.Clear(); foreach (var shot in sorted) Shots.Add(shot);
            SelectedShot = Shots.FirstOrDefault(s => s.ShotId == selected); NotifyAll();
        }
    }
    private async Task RemoveReferenceAsync(){if(!await FlushAsync() || SelectedShot is not{} shot||SelectedReference is not{} reference)return;var updated=shot with{References=shot.References.Where(item=>item.ReferenceId!=reference.ReferenceId).ToArray(),UpdatedAt=DateTimeOffset.UtcNow};await _shots.SaveAsync(updated);await RefreshShotLinkReceiptsAsync();ReplaceShot(updated);}
    private async Task TogglePinAsync(){if(!await FlushAsync() || SelectedShot is not{} shot||SelectedReference is not{} reference)return;var updated=shot with{References=shot.References.Select(item=>item.ReferenceId==reference.ReferenceId?item with{IsPinned=!item.IsPinned}:item).ToArray(),UpdatedAt=DateTimeOffset.UtcNow};await _shots.SaveAsync(updated);ReplaceShot(updated);}
    private async Task AddLocalReferenceAsync()
    {
        if(!await FlushAsync() || SelectedShot is not{} shot)return;
        var paths=_dialogs.ChooseFiles("选择拍摄参考（随后选择副本或外链）","图片|*.jpg;*.jpeg;*.png;*.tif;*.tiff;*.bmp;*.webp|所有文件|*.*",true);
        if(paths.Count==0 || ChooseProjectCopy() is not bool owned)return;
        var additions=paths.Select(path=>new ProjectShotReference(Guid.NewGuid(),SelectedReferenceKind.Kind,ExternalReference:Path.GetFullPath(path),Title:Path.GetFileNameWithoutExtension(path))).ToArray();
        if(owned)
        {
            if(!await ImportProjectCopiesAsync(additions.Select(r=>new PlanningDocumentReference(r)).ToArray(),[]))return;
            additions=additions.Select(r=>AllProjectReferences.First(a=>a.Link.ProjectCopy is not null && string.Equals(a.Link.Source.ExternalReference,r.ExternalReference,StringComparison.OrdinalIgnoreCase)).Link.Source with{Kind=r.Kind}).ToArray();
        }
        var updated=shot with{References=shot.References.Concat(additions).DistinctBy(r=>r.ReferenceId).ToArray(),UpdatedAt=DateTimeOffset.UtcNow};
        await _shots.SaveAsync(updated);ReplaceShot(updated);SelectedReference=References.FirstOrDefault(item=>item.ReferenceId==additions[0].ReferenceId);await RefreshDocumentReferencesAsync();
    }
    private bool CanMoveReference(int delta)=>SelectedReference is not null&&References.IndexOf(SelectedReference)+delta>=0&&References.IndexOf(SelectedReference)+delta<References.Count;
    private async Task MoveReferenceAsync(int delta)
    {
        if(!await FlushAsync() || SelectedShot is not{} shot||SelectedReference is not{} reference)return;
        var references=shot.References.ToList();var index=references.FindIndex(item=>item.ReferenceId==reference.ReferenceId);var target=index+delta;if(index<0||target<0||target>=references.Count)return;
        (references[index],references[target])=(references[target],references[index]);var updated=shot with{References=references,UpdatedAt=DateTimeOffset.UtcNow};await _shots.SaveAsync(updated);ReplaceShot(updated);SelectedReference=References.First(item=>item.ReferenceId==reference.ReferenceId);
    }
    private void LoadShotEditor(ProjectShot? shot){_shotTitle=shot?.Name??"";_shotCaptureLookName=shot?.CaptureLookName??"";_shotScene=shot?.Scene??"";_shotNotes=shot?.Notes??"";_shotEstimatedMinutes=shot?.EstimatedMinutes??0;foreach(var name in new[]{nameof(ShotTitle),nameof(ShotCaptureLookName),nameof(ShotScene),nameof(ShotNotes),nameof(ShotEstimatedMinutes)})OnPropertyChanged(name);}
    private void QueueShotAutosave() => CaptureShotSave();
    private void QueueReferenceAutosave(){if(SelectedShot is not{} shot||SelectedReference is not{} reference)return;var basis=_pendingShots.GetValueOrDefault(shot.ShotId,shot);_pendingShots[shot.ShotId]=basis with{References=basis.References.Select(item=>item.ReferenceId==reference.ReferenceId?item with{Note=_referenceNote}:item).ToArray(),UpdatedAt=DateTimeOffset.UtcNow};QueueDocumentSave();}
    private async Task EnterTetherAsync(){if(ProjectId is not Guid project || !await FlushAsync())return;await SetCurrentShotAsync();var context=await new PlanningExecutionContextService(_shots,_planning,_visuals,_looks).BuildAsync(project);EnterTetherRequested?.Invoke(this,context);}
    private void UpdateSummary(Func<PlanningSummary,PlanningSummary> update){if(_state is null)return;_state=_state with{Summary=update(_state.Summary??new())};foreach(var name in new[]{nameof(ShootGoal),nameof(Keywords),nameof(ClientRequirements),nameof(MustCapture),nameof(PlanningNotes),nameof(OutputPurpose)})OnPropertyChanged(name);QueueAutosave();}
    private void QueueAutosave() => QueueDocumentSave();
    private bool FilterShot(object value)=>value is ProjectShot shot&&(_filter is null||shot.Status==_filter)&&(string.IsNullOrWhiteSpace(_searchText)||shot.Name.Contains(_searchText,StringComparison.CurrentCultureIgnoreCase)||(shot.Notes?.Contains(_searchText,StringComparison.CurrentCultureIgnoreCase)??false));
    private bool FilterReference(object value)=>value is ProjectShotReference reference&&(_referenceFilter is null||reference.Kind==_referenceFilter);
    private void ReplaceShot(ProjectShot shot){var index=Shots.ToList().FindIndex(item=>item.ShotId==shot.ShotId);if(index>=0)Shots[index]=shot;_selectedShot=shot;OnPropertyChanged(nameof(SelectedShot));RefreshReferences();NotifyAll();}
    private void RefreshReferences(){References.Clear();if(SelectedShot is not null)foreach(var reference in SelectedShot.References)References.Add(reference);SelectedReference=References.FirstOrDefault();}
    private void NotifyAll(){foreach(var name in new[]{nameof(ProjectId),nameof(ProjectName),nameof(BookingDate),nameof(Location),nameof(ProgressText),nameof(EstimatedTimeText),nameof(CapturedAssetText),nameof(HasProject),nameof(HasShots),nameof(ShotHeading),nameof(InspectorHeading)})OnPropertyChanged(name);ShotsView.Refresh();OpenCalendarCommand?.RaiseCanExecuteChanged();}
}

public sealed record ProjectPaletteColorItem(string Hex,double Weight);
public sealed record PlanningToneZoneItem(int Zone,double Ratio){public double BarHeight=>Math.Max(2,Math.Min(64,Ratio*64));}
public sealed record ShotReferenceKindOption(ShotReferenceKind Kind,string Label)
{
    public static IReadOnlyList<ShotReferenceKindOption> All { get; } =
    [new(ShotReferenceKind.Lighting,"灯位"),new(ShotReferenceKind.Pose,"姿势"),new(ShotReferenceKind.Storyboard,"分镜"),new(ShotReferenceKind.Styling,"造型"),new(ShotReferenceKind.General,"普通参考")];
}
