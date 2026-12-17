using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows;
using System.Windows.Media.Imaging;
using System.Windows.Media;
using RAWSelectionAssistant.Core.Services.Projects;
using RAWSelectionAssistant.Core.Services.Export;
using RAWSelectionAssistant.Core.Services.Presets;
using RAWSelectionAssistant.Core.Services.AssetLibrary.VisualAnalysis;
using RAWSelectionAssistant.Core.Services.Color;
using RAWSelectionAssistant.Core.Utilities;
using RAWSelectionAssistant.Services;
using RAWSelectionAssistant.Utilities;

namespace RAWSelectionAssistant.ViewModels;

public sealed partial class TetherReferenceModeViewModel : ObservableObject, IDisposable
{
    private readonly ReferenceLookStore _store;
    private readonly ColorStudioSchemeStore _schemeStore;
    private readonly IDialogService? _dialogs;
    private readonly IReferenceRenderBackend _preview;
    private readonly CancellationTokenSource _lifetime = new();
    private CancellationTokenSource? _render;
    private BitmapSource? _source;
    private long _sourcePreparationRevision;
    private BitmapSource? _rawProxySource;
    private HighBitDepthImageBuffer? _rawPreviewMaster;
    private HighBitDepthImageBuffer? _interactiveRawMaster;
    private BitmapSource? _interactiveSource;
    private Guid? _assetId;
    private long _revision;
    private int _pendingDebounceWork;
    private long _scheduledEditRevision;
    private long _stoppedEditRevision;
    private Task? _interactivePump;
    private TaskCompletionSource? _interactiveDelayWake;
    private long? _exposureDragStartRevision;
    private long _exposureReleaseRevision;
    private ReferenceLook? _selectedLook;
    private ReferenceLook? _persistedLook;
    private BitmapSource? _matchedImage;
    private readonly LinkedList<(BitmapSource Source, string Key, BitmapSource Result)> _previewCache = new();
    private bool _enabled;
    private bool _applyToFollowing;
    private bool _advancedExpanded;
    private string _viewMode = "仿色结果";
    private double _splitPosition = .5;
    private string _statusText = "选择项目色彩方案后可进行现场监看仿色。";
    private bool _originalHeld;
    private bool _sourcePickerOpen;
    private ReferenceSourceCategory _selectedSourceCategory;
    private Guid? _projectId;
    private Guid? _projectDefaultLookId;
    private Guid? _sessionLookId;
    private readonly bool _allowReferenceManagement;
    private int _busyOperations;
    private bool _refreshingLookChoices;
    private bool _hasError;
    private PixelTartFilmSettings _filmSettings = new();
    private string _workspaceMode = "专业";
    private string _workspaceSection = "仿色";
    private bool _focusView;
    private bool _contextRailOpen = true;
    private ColorAdjustmentStack _adjustmentStack = new(Array.Empty<ColorAdjustmentStackNode>());
    private Guid? _selectedAdjustmentNodeId;
    private bool _showSelection;
    private string _sampleMode = "普通取样";
    private bool _isSampling;
    private readonly Stack<ColorAdjustmentStack> _undoStacks = new();
    private readonly Stack<ColorAdjustmentStack> _redoStacks = new();
    private readonly Stack<Guid?> _undoSelections = new();
    private readonly Stack<Guid?> _redoSelections = new();
    private ColorAdjustmentStack? _persistedStack;
    private ColorStudioSchemeV2? _selectedColorScheme;
    private ColorAdjustmentStack? _editTransactionBefore;
    private ColorAdjustmentStack[] _transactionRedo = [];
    private Guid?[] _transactionRedoSelections = [];
    private Guid? _editTransactionSelection;
    private bool _syncingStack;
    private readonly AdobeXmpPresetStore _xmpStore;
    private readonly AdobeXmpImportService _xmpImportService;
    private AdobeXmpPreset? _selectedAdobeXmpPreset;
    private ColorAdjustmentStackNode? _presetPreviewNode;
    private int _presetStrengthPercent = 100;
    private readonly MatchV4ProductExecutor? _matchV4Executor;
    private FrozenRawMaster? _frozenRawMaster;
    private MatchV4ProductSession? _matchV4Session;
    private string? _matchV4SessionKey;
    private ColorStudioMatchEngine _matchEngine = ColorStudioMatchEngine.Stable;
    private MatchV4ExecutionMode _matchV4ExecutionMode = MatchV4ExecutionMode.Auto;
    public enum ProcessingState { Idle, Preparing, Analyzing, Matching, RenderingPreview, RenderingHighQuality, ApplyingFilm, BatchProcessing, Exporting, Cancelling, Cancelled, Failed }
    private ProcessingState _processingState;
    private long _busyRenderRevision;
    public ProcessingState State { get => _processingState; private set { if (SetProperty(ref _processingState, value)) { OnPropertyChanged(nameof(IsBusy)); OnPropertyChanged(nameof(IsCancelling)); OnPropertyChanged(nameof(IsSettled)); } } }
    public bool IsCancelling => State == ProcessingState.Cancelling;
    public bool HasError { get => _hasError; private set => SetProperty(ref _hasError, value); }
    public bool IsBusy => _busyOperations > 0 || State is not ProcessingState.Idle and not ProcessingState.Cancelled and not ProcessingState.Failed;
    public bool IsSettled => State == ProcessingState.Idle && !IsBusy && Volatile.Read(ref _pendingDebounceWork) == 0;
    public IReadOnlyList<ColorStudioMatchEngine> MatchEngines { get; } = [ColorStudioMatchEngine.Stable, ColorStudioMatchEngine.MatchV4Beta];
    public IReadOnlyList<MatchV4ExecutionMode> MatchV4ExecutionModes { get; } = [MatchV4ExecutionMode.Auto, MatchV4ExecutionMode.Cpu];
    public ColorStudioMatchEngine MatchEngine { get => _matchEngine; set { if (SetProperty(ref _matchEngine, value)) { _render?.Cancel(); Interlocked.Increment(ref _revision); _matchV4Session = null; _matchV4SessionKey = null; OnPropertyChanged(nameof(IsMatchV4Beta)); OnPropertyChanged(nameof(MatchV4Status)); _ = DebouncedRenderAsync(); } } }
    public MatchV4ExecutionMode MatchV4ExecutionMode { get => _matchV4ExecutionMode; set { if (SetProperty(ref _matchV4ExecutionMode, value)) { _render?.Cancel(); Interlocked.Increment(ref _revision); OnPropertyChanged(nameof(MatchV4Status)); _ = DebouncedRenderAsync(); } } }
    public bool IsMatchV4Beta => MatchEngine == ColorStudioMatchEngine.MatchV4Beta;
    public string MatchV4Status => !IsMatchV4Beta ? "稳定引擎 · Match v3" : MatchV4ExecutionMode == MatchV4ExecutionMode.Cpu ? "CPU · V4 Beta" : _matchV4Executor?.Capability.BackendAvailable == true ? $"GPU 可用 · {_matchV4Executor.Capability.AdapterName}" : "GPU 不可用 · 自动使用 CPU";
    internal string[] NativeRenderedOrder { get; private set; } = [];
    internal Exception? LastRenderFailure { get; private set; }
    internal Guid[] NativeRenderedNodeIds { get; private set; } = [];
    internal int NativeUndoCount => _undoStacks.Count;
    internal int NativeRedoCount => _redoStacks.Count;
    private void BeginBusy() { Interlocked.Increment(ref _busyOperations); State = ProcessingState.RenderingHighQuality; OnPropertyChanged(nameof(IsSettled)); OnPropertyChanged(nameof(IsBusy)); }
    private void EndBusy()
    {
        if (Interlocked.Decrement(ref _busyOperations) != 0 || Volatile.Read(ref _busyRenderRevision) != 0) return;
        if (State == ProcessingState.Cancelling) { State = ProcessingState.Cancelled; StatusText = "已停止处理。"; }
        else if (State is not ProcessingState.Failed and not ProcessingState.Cancelled) State = ProcessingState.Idle;
        OnPropertyChanged(nameof(IsSettled)); OnPropertyChanged(nameof(IsBusy));
    }
    private bool independentRawMode;
    public bool IndependentRawMode {get=>independentRawMode;set{if(SetProperty(ref independentRawMode,value))OnPropertyChanged(nameof(LocalCompositeEditingAvailable));}}
    public IReadOnlyList<StudioDetailTile> IndependentDetailTiles {get;private set;}=[];
    public void PresentIndependentTiles(IReadOnlyList<StudioDetailTile> tiles){IndependentDetailTiles=tiles;OnPropertyChanged(nameof(IndependentDetailTiles));}
    public System.Windows.Size IndependentRawSize {get;private set;}
    public BitmapSource? IndependentDetailOriginal {get;private set;}
    public BitmapSource? IndependentDetailMatched {get;private set;}
    public System.Windows.Rect IndependentDetailRegion {get;private set;}=System.Windows.Rect.Empty;
    public void SetIndependentRawSize(System.Windows.Size size){IndependentRawSize=size;ClearIndependentDetail();OnPropertyChanged(nameof(SourcePixelSize));}
    public void ClearIndependentDetail(){IndependentDetailTiles=[];OnPropertyChanged(nameof(IndependentDetailTiles));IndependentDetailOriginal=null;IndependentDetailMatched=null;IndependentDetailRegion=System.Windows.Rect.Empty;OnPropertyChanged(nameof(IndependentDetailOriginal));OnPropertyChanged(nameof(IndependentDetailMatched));OnPropertyChanged(nameof(IndependentDetailRegion));}
    public void PresentIndependentDetail(BitmapSource before,BitmapSource after,System.Windows.Rect region){IndependentDetailOriginal=before;IndependentDetailMatched=after;IndependentDetailRegion=region;OnPropertyChanged(nameof(IndependentDetailOriginal));OnPropertyChanged(nameof(IndependentDetailMatched));OnPropertyChanged(nameof(IndependentDetailRegion));}
    public void PresentIndependentRaw(BitmapSource image){StopProcessing();Enabled=true;ViewMode="仿色";MatchedImage=image;OnPropertyChanged(nameof(EffectiveViewMode));RaiseViewProperties();}
    public void StopProcessing()
    {
        CancelDetailPreviewRequest();
        _stoppedEditRevision = _scheduledEditRevision;
        _interactiveDelayWake?.TrySetResult();
        Interlocked.Increment(ref _revision); RetireBrushRefinedFrame();
        if (!IsBusy) return;
        State = ProcessingState.Cancelling; StatusText = "正在停止…";
        _render?.Cancel();
    }
    private bool rawLocalEditing;
    public bool RawLocalEditing {get=>rawLocalEditing;internal set{if(SetProperty(ref rawLocalEditing,value))OnPropertyChanged(nameof(LocalCompositeEditingAvailable));}}
    private bool linearDocumentEditing;public bool LinearDocumentEditing {get=>linearDocumentEditing;internal set{if(SetProperty(ref linearDocumentEditing,value))OnPropertyChanged(nameof(LocalCompositeEditingAvailable));}}
    public void CopyCurrentLookTo(IEnumerable<ReferenceTargetItem> targets)
    {
        var snapshot = SelectedLook?.Normalize();
        foreach (var target in targets)
        {
            if(target.RawDefinition is{} raw){if(RawLocalEditing&&raw.InstantFilm is null&&(raw.ProcessingVersion==4&&!raw.IsRenderedInput||raw.ProcessingVersion==5&&raw.RenderedInputVersion==2)){var local=AdjustmentStack.Nodes.Count>0?new ProfessionalRawLocalEdits(AdjustmentStack.DeepClone(),raw.IsRenderedInput?2:1).Freeze():null;if(System.Text.Json.JsonSerializer.Serialize(raw.LocalEdits)!=System.Text.Json.JsonSerializer.Serialize(local))target.RawDefinition=raw with{LocalEdits=local};target.ColorAdjustmentStackSnapshot=null;}continue;}
            target.AppliedLookSnapshot = snapshot is null ? null : snapshot with { ReferenceSources = snapshot.ReferenceSources.ToArray() };
            target.FilmSettingsSnapshot = FilmSettings with { };
            target.ColorAdjustmentStackSnapshot = AdjustmentStack.Nodes.Count > 0 ? AdjustmentStack.DeepClone() : null;
            target.EngineSnapshot = MatchEngine;
            target.ExecutionModeSnapshot = MatchV4ExecutionMode;
            target.Status = ReferenceTargetStatus.Synced;
        }
    }
    public void ApplyTargetSnapshot(ReferenceLook? look, PixelTartFilmSettings? film, ColorAdjustmentStack? stack = null, bool render = true, Guid? targetIdentity = null)
    {
        var switchingHistory = targetIdentity is Guid historyId && _historyTarget != historyId;
        if (switchingHistory) BeginTargetHistory(targetIdentity!.Value);
        _presetPreviewNode = null; NotifyPresetPreview();
        if (look is not null)
        {
            _selectedLook = look with { ReferenceSources = look.ReferenceSources.Select(source => source with { }).ToArray() };
            _persistedLook = _selectedLook;
            CopyParameters(_selectedLook.Parameters);
            RefreshReferenceSources();
            OnPropertyChanged(nameof(SelectedLook));
            OnPropertyChanged(nameof(CurrentLookText));
        }
        else
        {
            _selectedLook = null; _persistedLook = null; CopyParameters(new()); RefreshReferenceSources();
            OnPropertyChanged(nameof(SelectedLook)); OnPropertyChanged(nameof(CurrentLookText));
        }
        var loadedFilm = film is not null ? film with { } : look?.Film ?? new PixelTartFilmSettings();
        CopyFilm(loadedFilm);
        var loadedStack = CloneHistoryStack(stack) ?? new ColorAdjustmentStack(Array.Empty<ColorAdjustmentStackNode>());
        // Legacy sessions may carry film next to a stack. Bring that effective operation
        // into the stack once so new controls, history, thumbnails and output agree.
        if(loadedStack.Graph is not null&&loadedFilm.Enabled&&loadedStack.Nodes.All(n=>n.Type!=ColorStudioNodeType.Film))throw new NotSupportedException("图路由不能隐式追加旧胶片，原定义保留。");
        if (loadedFilm.Enabled && loadedStack.Nodes.All(n => n.Type != ColorStudioNodeType.Film))
            loadedStack = loadedStack.Nodes.Count == 0 && look is not null
                ? ColorStudioLegacyMigration.Migrate(look with { Film = loadedFilm }).Stack
                : loadedStack with { Nodes = [.. loadedStack.Nodes, new(Guid.NewGuid(), ColorStudioNodeType.Film, "胶片", FilmSettings: loadedFilm)] };
        AdjustmentStack = loadedStack;
        if (loadedStack.Nodes.Count == 0) CopyFilm(loadedFilm);
        _selectedAdjustmentNodeId = AdjustmentStack.Nodes.FirstOrDefault()?.Id; OnPropertyChanged(nameof(SelectedAdjustmentNode));
        if (switchingHistory) RestoreTargetHistory(targetIdentity!.Value);
        OnPropertyChanged(nameof(EditTargetIdentity));
        if (render) _ = DebouncedRenderAsync();
    }
    internal Guid? EditTargetIdentity => _historyTarget;
    public async Task<BitmapSource> ProcessForExportAsync(string path, ReferenceLook? snapshot, PixelTartFilmSettings? film, CancellationToken token, ColorAdjustmentStack? stack = null, BitmapSource? frozenSource = null)
    {
        if (frozenSource is not null && !frozenSource.IsFrozen) throw new InvalidOperationException("An export source snapshot must be immutable.");
        stack = ColorStudioEffectiveState.Resolve(snapshot, stack, film);
        var source = frozenSource ?? await Task.Run(() => StudioQuickExport.Load(path), token);
        // Batch export is driven by each target's frozen snapshot, never by the
        // currently active editor (which may belong to a different target).
        if (stack is not null) return await Task.Run(() => ColorStudioBitmapRenderer.Render(source, stack, snapshot, token), token);
        var look = snapshot;
        if (look is null) return source;
        var rendered = await _preview.RenderWithResultAsync(source, look, token);
        var output = rendered.Image;
        var settings = film ?? look.Film ?? new PixelTartFilmSettings();
        if (settings.Enabled) output = await _preview.ApplyFilmAsync(output, settings, token);
        if (PostProcessor is not null) output = await PostProcessor(output, token);
        return output;
    }
    public Task<BitmapSource> PreviewColorStudioAsync(BitmapSource source, ColorAdjustmentStack stack, ReferenceLook? reference, CancellationToken token = default) =>
        Task.Run(() => ColorStudioBitmapRenderer.Render(source, stack, reference, token), token);
    internal async Task<BitmapSource> RenderFrozenThumbnailAsync(BitmapSource source, ReferenceLook? look, ColorAdjustmentStack? stack, PixelTartFilmSettings? film, CancellationToken token)
    {
        stack = ColorStudioEffectiveState.Resolve(look, stack, film);
        if (stack is { Nodes.Count: > 0 }) return await Task.Run(() => ColorStudioBitmapRenderer.Render(source, stack, look, token), token);
        if (look is null) return source;
        var result = await _preview.RenderWithResultAsync(source, look, token);
        var settings = film ?? look.Film;
        return settings?.Enabled == true ? await _preview.ApplyFilmAsync(result.Image, settings, token) : result.Image;
    }
    public Task<BitmapSource> PreviewSelectionAsync(BitmapSource source, CancellationToken token = default)
    {
        var node = SelectedAdjustmentNode;
        return node is null || node.Type != ColorStudioNodeType.ColorRange
            ? Task.FromResult(source)
            : Task.Run(() => ColorStudioBitmapRenderer.ShowSelection(source, node, token), token);
    }
    public event EventHandler? FullEditorRequested;
    public Func<BitmapSource, CancellationToken, Task<BitmapSource>>? PostProcessor { get; set; }
    public IReadOnlyList<PixelTartFilmProfile> FilmProfiles => PixelTartFilmProfiles.All;
    public IReadOnlyList<PixelTartFilmTextureOption> FilmTextures => PixelTartFilmTextures.All;
    public PixelTartFilmSettings FilmSettings { get => _filmSettings; private set => SetProperty(ref _filmSettings, value); }
    public bool FilmEnabled { get => FilmSettings.Enabled; set => SetFilm(FilmSettings with { Enabled = value }); }
    public string FilmProfileId { get => FilmSettings.ProfileId; set => SetFilm(FilmSettings with { ProfileId = value }); }
    public double FilmProfileAmount { get => FilmSettings.ProfileAmount; set => SetFilm(FilmSettings with { ProfileAmount = value }); }
    public double FilmGrainAmount { get => FilmSettings.GrainAmount; set => SetFilm(FilmSettings with { GrainAmount = value }); }
    public double FilmGrainSize { get => FilmSettings.GrainSize; set => SetFilm(FilmSettings with { GrainSize = value }); }
    public double FilmHalationAmount { get => FilmSettings.HalationAmount; set => SetFilm(FilmSettings with { HalationAmount = value }); }
    public double FilmBloomAmount { get => FilmSettings.BloomAmount; set => SetFilm(FilmSettings with { BloomAmount = value }); }
    public double FilmVignetteAmount { get => FilmSettings.VignetteAmount; set => SetFilm(FilmSettings with { VignetteAmount = value }); }
    public double FilmSurfaceAmount { get => FilmSettings.SurfaceAmount; set => SetFilm(FilmSettings with { SurfaceAmount = value }); }
    public string FilmTextureId { get => FilmSettings.TextureId; set => SetFilm(FilmSettings with { TextureId = value }); }
    public double FilmTextureAmount { get => FilmSettings.TextureAmount; set => SetFilm(FilmSettings with { TextureAmount = value }); }
    public int FilmSeed { get => FilmSettings.Seed; set => SetFilm(FilmSettings with { Seed = value }); }
    public RelayCommand RegenerateFilmCommand { get; }
    public RelayCommand ToggleFocusViewCommand { get; }
    public RelayCommand ToggleContextRailCommand { get; }
    public RelayCommand AddAdjustmentNodeCommand { get; }
    public RelayCommand DeleteAdjustmentNodeCommand { get; }
    public RelayCommand DuplicateAdjustmentNodeCommand { get; }
    public RelayCommand MoveAdjustmentNodeUpCommand { get; }
    public RelayCommand MoveAdjustmentNodeDownCommand { get; }
    public RelayCommand ResetAdjustmentNodeCommand { get; }
    public RelayCommand ToggleAdjustmentNodeCommand { get; }
    public RelayCommand RenameAdjustmentNodeCommand { get; }
    public RelayCommand UndoAdjustmentCommand { get; }
    public RelayCommand RedoAdjustmentCommand { get; }
    public RelayCommand BeginEditTransactionCommand { get; }
    public RelayCommand CommitEditTransactionCommand { get; }
    public RelayCommand AddSampleCommand { get; }
    public RelayCommand SubtractSampleCommand { get; }
    public RelayCommand ClearSamplesCommand { get; }
    public RelayCommand StartSamplingCommand { get; }
    public RelayCommand CancelSamplingCommand { get; }
    public AsyncRelayCommand SaveColorSchemeCommand { get; }
    public AsyncRelayCommand SaveColorSchemeAsCommand { get; }
    public AsyncRelayCommand DeleteColorSchemeCommand { get; }
    public RelayCommand ApplyColorSchemeCommand { get; }
    public AsyncRelayCommand ImportAdobeXmpCommand { get; }
    public RelayCommand PreviewPresetCommand { get; }
    public RelayCommand CommitPresetCommand { get; }
    public RelayCommand CancelPresetCommand { get; }
    public ObservableCollection<ColorStudioSchemeV2> ColorSchemes { get; } = [];
    public ObservableCollection<AdobeXmpPreset> AdobeXmpPresets { get; } = [];
    public AdobeXmpPreset? SelectedAdobeXmpPreset { get => _selectedAdobeXmpPreset; set { if (SetProperty(ref _selectedAdobeXmpPreset, value)) PreviewSelectedPreset(); } }
    public int PresetStrengthPercent { get => _presetStrengthPercent; set { var bounded = Math.Clamp(value, 0, 100); if (SetProperty(ref _presetStrengthPercent, bounded)) UpdatePresetPreview(); } }
    public bool IsPresetPreviewing => _presetPreviewNode is not null;
    public double SelectedPresetStrength { get => SelectedNumeric("preset_strength", 1) * 100; set { if (SelectedAdjustmentNode?.Type == ColorStudioNodeType.Preset) SetSelectedNumeric("preset_strength", Math.Clamp(value, 0, 100) / 100); } }
    public ColorStudioSchemeV2? SelectedColorScheme { get => _selectedColorScheme; set { if (SetProperty(ref _selectedColorScheme, value)) { if (value is not null) { ColorSchemeName = value.Name; OnPropertyChanged(nameof(ColorSchemeName)); } ApplyColorSchemeCommand?.RaiseCanExecuteChanged(); DeleteColorSchemeCommand?.RaiseCanExecuteChanged(); } } }
    public string ColorSchemeName { get; set; } = "新色彩方案";
    public IReadOnlyList<string> WorkspaceModes { get; } = ["专业"];
    public IReadOnlyList<string> WorkspaceSections { get; } = ["调色", "仿色", "预设", "胶片", "输出"];
    public string WorkspaceSection { get => _workspaceSection; set { if (SetProperty(ref _workspaceSection, value)) OnPropertyChanged(nameof(IsNodeSection)); } }
    // Kept as a compatibility property for persisted sessions and old automation. The
    // product surface is professional-only; legacy "简洁" values migrate in memory.
    public string WorkspaceMode { get => _workspaceMode; set { var changed = SetProperty(ref _workspaceMode, "专业"); EnsureProfessionalStack(); if (changed) { OnPropertyChanged(nameof(IsSimpleMode)); OnPropertyChanged(nameof(IsProMode)); } } }
    public bool IsSimpleMode => false;
    public bool IsProMode => true;
    public bool IsNodeSection => WorkspaceSection is "调色" or "仿色";
    public bool FocusView { get => _focusView; set { if (SetProperty(ref _focusView, value)) { OnPropertyChanged(nameof(IsContextVisible)); OnPropertyChanged(nameof(IsLeftRailVisible)); } } }
    public bool ContextRailOpen { get => _contextRailOpen; set { if (SetProperty(ref _contextRailOpen, value)) OnPropertyChanged(nameof(IsContextVisible)); } }
    public bool IsContextVisible => !FocusView && ContextRailOpen;
    public bool IsLeftRailVisible => !FocusView;
    public ColorAdjustmentStack AdjustmentStack { get => _adjustmentStack; private set { if (SetProperty(ref _adjustmentStack, value)) { OnPropertyChanged(nameof(LocalCompositeEditingAvailable));OnPropertyChanged(nameof(HasProfessionalRouting));OnPropertyChanged(nameof(ProfessionalGroupEnabled));OnPropertyChanged(nameof(ProfessionalGroupAmount));OnPropertyChanged(nameof(AdjustmentNodes)); OnPropertyChanged(nameof(SelectedAdjustmentNode)); OnPropertyChanged(nameof(SelectedLayerOpacity));OnPropertyChanged(nameof(SelectedLayerBlend));OnPropertyChanged(nameof(SelectedNodeEditable));OnPropertyChanged(nameof(SelectedNodeLocked)); RaiseAdjustmentCommands(); SyncSimpleFromStack(); NotifyDevelop(); OnPropertyChanged(nameof(HasSessionAdjustment)); OnPropertyChanged(nameof(SessionAdjustmentText)); RestoreSchemeCommand?.RaiseCanExecuteChanged(); } } }
    public IReadOnlyList<ColorAdjustmentStackNode> AdjustmentNodes => AdjustmentStack.Nodes;
    public ColorAdjustmentStackNode? SelectedAdjustmentNode
    {
        get => AdjustmentStack.Nodes.FirstOrDefault(node => node.Id == _selectedAdjustmentNodeId);
        set
        {
            // ItemsSource replacement transiently clears WPF selection. Keep the canonical ID when it still exists.
            if (value is null && AdjustmentStack.Nodes.Any(node => node.Id == _selectedAdjustmentNodeId)) return;
            _selectedAdjustmentNodeId = value?.Id; OnPropertyChanged();OnPropertyChanged(nameof(LocalCompositeEditingAvailable));OnPropertyChanged(nameof(SelectedNodeEditable));OnPropertyChanged(nameof(SelectedLayerOpacity));OnPropertyChanged(nameof(SelectedLayerBlend)); RaiseAdjustmentCommands();
        }
    }
    public bool SelectedNodeEnabled { get => SelectedAdjustmentNode?.Enabled == true; set { if (SelectedAdjustmentNode is { } selected && value != selected.Enabled) ChangeStack(nodes => nodes.Select(node => node.Id == selected.Id ? node with { Enabled = value } : node).ToArray()); OnPropertyChanged(); } }
    public bool SelectedNodeLocked
    {
        get=>SelectedAdjustmentNode?.IsLocked==true;
        set{if(SelectedAdjustmentNode is {} node && !node.SystemLocked)ChangeStack(nodes=>nodes.Select(n=>n.Id==node.Id?n with{UserLocked=value}:n).ToArray(),render:false);OnPropertyChanged();}
    }
    public bool SelectedNodeEditable=>!ReadOnlyTarget && SelectedAdjustmentNode?.IsLocked!=true;
    public string SelectedNodeName { get => SelectedAdjustmentNode?.Name ?? string.Empty; set { if (!string.Equals(value, SelectedNodeName, StringComparison.Ordinal)) RenameSelectedAdjustmentNode(value); } }
    public bool IsRenamingNode { get; set; }
    public string PendingNodeName { get; set; } = "";
    public RelayCommand StartNodeRenameCommand { get; }
    public RelayCommand CommitNodeRenameCommand { get; }
    public RelayCommand CancelNodeRenameCommand { get; }
    public bool AddAdjustmentOpen { get; set; }
    public RelayCommand ToggleAddAdjustmentCommand { get; }
    public bool KeepOriginalLuminance { get => SelectedAdjustmentNode?.NumericParameters.TryGetValue("keep_original_luminance", out var value) == true && value >= .5; set { if (SelectedAdjustmentNode is { Type: ColorStudioNodeType.ColorRange } selected) SetSelectedNumeric("keep_original_luminance", value ? 1 : 0); OnPropertyChanged(); } }
    public double RangeStrength { get => SelectedNumeric("strength", 100); set => SetSelectedNumeric("strength", value); }
    public double RangeRadius { get => SelectedNumeric("range", .12) * 100; set => SetSelectedNumeric("range", value / 100); }
    public double RangeSoftness { get => SelectedNumeric("softness", .08) * 100; set => SetSelectedNumeric("softness", value / 100); }
    public double RangeHue { get => SelectedNumeric("hue", 0); set => SetSelectedNumeric("hue", value); }
    public double RangeSaturation { get => SelectedNumeric("saturation", 0); set => SetSelectedNumeric("saturation", value); }
    public double RangeChroma { get => SelectedNumeric("chroma", 0); set => SetSelectedNumeric("chroma", value); }
    public double RangeLightness { get => SelectedNumeric("lightness", 0); set => SetSelectedNumeric("lightness", value); }
    public double TransitionAmount { get => SelectedNumeric("amount", .25) * 100; set => SetSelectedNumeric("amount", value / 100); }
    public IReadOnlyList<VisualRgb24> PositiveSamples => SelectedAdjustmentNode?.Samples ?? [];
    public IReadOnlyList<VisualRgb24> NegativeSamples => SelectedAdjustmentNode?.NegativeSamples ?? [];
    public RelayCommand RemovePositiveSampleCommand { get; }
    public RelayCommand RemoveNegativeSampleCommand { get; }
    private double SelectedNumeric(string key, double fallback) => SelectedAdjustmentNode?.NumericParameters.TryGetValue(key, out var value) == true ? value : fallback;
    public bool ShowSelection { get => _showSelection; set => SetProperty(ref _showSelection, value); }
    public IReadOnlyList<string> SampleModes { get; } = ["普通取样", "增加取样", "减少取样"];
    public string SampleMode { get => _sampleMode; set => SetProperty(ref _sampleMode, value); }
    public bool IsSampling { get => _isSampling; private set => SetProperty(ref _isSampling, value); }

    public TetherReferenceModeViewModel(ReferenceLookStore? store = null, IDialogService? dialogs = null, bool allowReferenceManagement = false,
        IReferenceRenderBackend? renderBackend = null, ColorStudioSchemeStore? schemeStore = null,
        MatchV4ProductExecutor? matchV4Executor = null)
    {
        _store = store ?? new(Path.Combine(AppDataPaths.DataDirectory, "ProjectVisuals"));
        PropertyChangedEventManager.AddHandler(StudioLocalizationService.Current, OnLanguageChanged, nameof(StudioLocalizationService.Language));
        _schemeStore = schemeStore ?? new ColorStudioSchemeStore(Path.Combine(AppDataPaths.DataDirectory, "ProjectVisuals"));
        _xmpStore = new(Path.Combine(AppDataPaths.DataDirectory, "ProjectVisuals", "adobe-xmp"));
        _xmpImportService = new(_xmpStore);
        _dialogs = dialogs;
        _preview = renderBackend ?? new ReferenceLookPreviewService();
        _matchV4Executor = matchV4Executor;
        _allowReferenceManagement = allowReferenceManagement;
        ApplyCommand = new AsyncRelayCommand(_ => EnableAndRenderAsync(), _ => (SelectedLook is not null || AdjustmentStack.Nodes.Count > 0) && _source is not null, allowConcurrent: true);
        ReloadCommand = new AsyncRelayCommand(_ => LoadAsync());
        ExportCubeCommand = new AsyncRelayCommand(_ => ExportCubeAsync(), _ => SelectedLook is not null && _source is not null && _dialogs is not null && _allowReferenceManagement);
        SaveCurrentAdjustmentCommand = new AsyncRelayCommand(_ => SaveCurrentAdjustmentAsync(), _ => HasSessionAdjustment && SelectedLook is not null && _dialogs is IReferenceAdjustmentDialogService);
        RestoreSchemeCommand = new RelayCommand(_ => RestoreScheme(), _ => HasSessionAdjustment);
        OpenFullEditorCommand = new RelayCommand(_ => FullEditorRequested?.Invoke(this, EventArgs.Empty));
        ToggleSourcePickerCommand = new RelayCommand(_ => IsSourcePickerOpen = !IsSourcePickerOpen);
        SelectSourceCategoryCommand = new RelayCommand(value => { if (value is ReferenceSourceCategory category) SelectedSourceCategory = category; });
        ImportExternalReferenceCommand = new AsyncRelayCommand(_ => ImportExternalReferenceAsync(), _ => _dialogs is not null && _allowReferenceManagement);
        RemoveReferenceCommand = new AsyncRelayCommand(value => UpdateReferencesAsync(value as ReferenceSourceWeightViewModel, ReferenceEdit.Remove), value => _allowReferenceManagement && value is ReferenceSourceWeightViewModel && ReferenceSources.Count > 1);
        MoveReferenceUpCommand = new AsyncRelayCommand(value => UpdateReferencesAsync(value as ReferenceSourceWeightViewModel, ReferenceEdit.Up), value => _allowReferenceManagement && value is ReferenceSourceWeightViewModel item && ReferenceSources.IndexOf(item) > 0);
        MoveReferenceDownCommand = new AsyncRelayCommand(value => UpdateReferencesAsync(value as ReferenceSourceWeightViewModel, ReferenceEdit.Down), value => _allowReferenceManagement && value is ReferenceSourceWeightViewModel item && ReferenceSources.IndexOf(item) >= 0 && ReferenceSources.IndexOf(item) < ReferenceSources.Count - 1);
        SourceCategories = [new("项目色彩方案", null), new("灵感板", "Board"), new("自由画布", "Canvas"), new("素材库", "Asset"), new("最近使用", "Recent"), new("导入参考图", "External")];
        _selectedSourceCategory = SourceCategories[0];
        RegenerateFilmCommand = new RelayCommand(_ => SetFilm(FilmSettings with { Seed = Random.Shared.Next(0, int.MaxValue) }));
        ToggleFocusViewCommand = new RelayCommand(_ => FocusView = !FocusView);
        ToggleContextRailCommand = new RelayCommand(_ => ContextRailOpen = !ContextRailOpen);
        AddAdjustmentNodeCommand = new RelayCommand(value => AddAdjustmentNode(value as string ?? "ColorRange"));
        ToggleAddAdjustmentCommand = new RelayCommand(_ => { AddAdjustmentOpen = !AddAdjustmentOpen; OnPropertyChanged(nameof(AddAdjustmentOpen)); });
        DeleteAdjustmentNodeCommand = new RelayCommand(_ => DeleteSelectedAdjustmentNode(), _ => SelectedAdjustmentNode is not null && AdjustmentStack.Nodes.Count > 1);
        DuplicateAdjustmentNodeCommand = new RelayCommand(_ => DuplicateSelectedAdjustmentNode(), _ => SelectedAdjustmentNode is { Type: not ColorStudioNodeType.ReferenceMatch and not ColorStudioNodeType.Film and not ColorStudioNodeType.Develop });
        MoveAdjustmentNodeUpCommand = new RelayCommand(_ => MoveSelectedAdjustmentNode(-1), _ => SelectedAdjustmentNode is { } node && AdjustmentStack.Nodes.ToList().IndexOf(node) > 0);
        MoveAdjustmentNodeDownCommand = new RelayCommand(_ => MoveSelectedAdjustmentNode(1), _ => SelectedAdjustmentNode is { } node && AdjustmentStack.Nodes.ToList().IndexOf(node) < AdjustmentStack.Nodes.Count - 1);
        ResetAdjustmentNodeCommand = new RelayCommand(_ => ResetSelectedAdjustmentNode(), _ => SelectedAdjustmentNode is not null);
        ToggleAdjustmentNodeCommand = new RelayCommand(_ => SelectedNodeEnabled = !SelectedNodeEnabled, _ => SelectedAdjustmentNode is not null);
        RenameAdjustmentNodeCommand = new RelayCommand(value => RenameSelectedAdjustmentNode(value as string ?? SelectedNodeName), _ => SelectedAdjustmentNode is not null);
        StartNodeRenameCommand = new RelayCommand(_ => { PendingNodeName = SelectedNodeName; IsRenamingNode = true; OnPropertyChanged(nameof(PendingNodeName)); OnPropertyChanged(nameof(IsRenamingNode)); });
        CommitNodeRenameCommand = new RelayCommand(_ => { RenameSelectedAdjustmentNode(PendingNodeName); IsRenamingNode = false; OnPropertyChanged(nameof(IsRenamingNode)); });
        CancelNodeRenameCommand = new RelayCommand(_ => { IsRenamingNode = false; OnPropertyChanged(nameof(IsRenamingNode)); });
        UndoAdjustmentCommand = new RelayCommand(_ => UndoAdjustment(), _ => _undoStacks.Count > 0);
        RedoAdjustmentCommand = new RelayCommand(_ => RedoAdjustment(), _ => _redoStacks.Count > 0);
        BeginEditTransactionCommand = new RelayCommand(_ => BeginEditTransaction());
        CommitEditTransactionCommand = new RelayCommand(_ => CommitEditTransaction());
        AddSampleCommand = new RelayCommand(value => SampleMode = value as string ?? "增加取样");
        SubtractSampleCommand = new RelayCommand(_ => SampleMode = "减少取样");
        ClearSamplesCommand = new RelayCommand(_ => ClearSamples(), _ => SelectedAdjustmentNode is { } node && (node.Samples.Count > 0 || node.NegativeSamples.Count > 0));
        RemovePositiveSampleCommand = new RelayCommand(value => RemoveSample(value, false));
        RemoveNegativeSampleCommand = new RelayCommand(value => RemoveSample(value, true));
        StartSamplingCommand = new RelayCommand(value => { SampleMode = value as string ?? "普通取样"; IsSampling = true; StatusText = "正在取样；点击照片取色，按 Esc 退出。"; });
        CancelSamplingCommand = new RelayCommand(_ => { IsSampling = false; StatusText = "已退出取样。"; });
        SaveColorSchemeCommand = new AsyncRelayCommand(_ => SaveColorSchemeAsync(false));
        SaveColorSchemeAsCommand = new AsyncRelayCommand(_ => SaveColorSchemeAsync(true));
        DeleteColorSchemeCommand = new AsyncRelayCommand(_ => DeleteColorSchemeAsync(), _ => SelectedColorScheme is not null);
        ApplyColorSchemeCommand = new RelayCommand(_ => ApplyColorScheme(), _ => SelectedColorScheme is not null);
        ImportAdobeXmpCommand = new AsyncRelayCommand(_ => ImportAdobeXmpAsync(), _ => _dialogs is not null);
        PreviewPresetCommand = new RelayCommand(_ => PreviewSelectedPreset(), _ => SelectedAdobeXmpPreset is not null);
        CommitPresetCommand = new RelayCommand(_ => CommitPresetPreview(), _ => IsPresetPreviewing);
        CancelPresetCommand = new RelayCommand(_ => CancelPresetPreview(), _ => IsPresetPreviewing);
        InitializeSchemeInteractions();
    }
    private void EnsureProfessionalStack()
    {
        if (AdjustmentStack.Nodes.Count > 0) return;
        var nodes = new List<ColorAdjustmentStackNode>();
        if (SelectedLook is not null) nodes.Add(ColorStudioLegacyMigration.Migrate(SelectedLook).Stack.Nodes[0]);
        nodes.Add(new(Guid.NewGuid(), ColorStudioNodeType.ColorRange, "颜色范围"));
        nodes.Add(new(Guid.NewGuid(), ColorStudioNodeType.TransitionBlend, "色彩过渡"));
        nodes.Add(new(Guid.NewGuid(), ColorStudioNodeType.Film, "胶片", FilmSettings.Enabled, FilmSettings: FilmSettings));
        AdjustmentStack = new ColorAdjustmentStack(nodes).Normalize(); _selectedAdjustmentNodeId = AdjustmentStack.Nodes[0].Id; OnPropertyChanged(nameof(SelectedAdjustmentNode));
    }
    private async Task SaveColorSchemeAsync(bool saveAs)
    {
        if (AdjustmentStack.Nodes.Count == 0) EnsureProfessionalStack();
        var name = string.IsNullOrWhiteSpace(ColorSchemeName) ? "新色彩方案" : ColorSchemeName.Trim();
        var scheme = new ColorStudioSchemeV2(saveAs || _appliedColorScheme is null ? Guid.NewGuid() : _appliedColorScheme.Id,
            name, AdjustmentStack.DeepClone(), DateTimeOffset.UtcNow);
        try
        {
            await _schemeStore.SaveAsync(scheme, _lifetime.Token);
            var old = ColorSchemes.FirstOrDefault(item => item.Id == scheme.Id); if (old is not null) ColorSchemes.Remove(old);
            ColorSchemes.Insert(0, scheme); SelectedColorScheme = scheme; _persistedStack = scheme.Stack.DeepClone();
            _appliedColorScheme = scheme; HasError = false; NotifySchemeState(); StatusText = "色彩方案已保存。";
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException)
        { HasError = true; StatusText = "色彩方案未能保存；原文件已保留。"; }
    }
    private async Task DeleteColorSchemeAsync()
    {
        if (SelectedColorScheme is not { } scheme) return;
        try
        {
            await _schemeStore.DeleteAsync(scheme.Id, _lifetime.Token);
            var current = ColorSchemes.FirstOrDefault(item => item.Id == scheme.Id);
            if (current is not null) ColorSchemes.Remove(current);
            SelectedColorScheme = null; StatusText = "色彩方案已删除。";
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        { HasError = true; StatusText = "删除失败；原色彩方案已保留。"; }
    }
    private void ApplyColorScheme()
    {
        if(ReadOnlyTarget||AdjustmentStack.Nodes.Any(n=>n.IsLocked)){StatusText="当前变体或图层锁定，未替换方案。";return;}
        if (SelectedColorScheme is not { } scheme) return;
        if (!LinearGraphV8.Compatible(AdjustmentStack,scheme.Stack)) { StatusText="请在同一处理版本与线性空间内应用方案。";return; }
        CommitEditTransaction();
        _undoStacks.Push(CloneHistoryStack(EffectiveEditingStack())!); _undoSelections.Push(_selectedAdjustmentNodeId);
        _redoStacks.Clear(); _redoSelections.Clear();
        AdjustmentStack = scheme.Stack.DeepClone(); _selectedAdjustmentNodeId = AdjustmentStack.Nodes.FirstOrDefault()?.Id;
        _persistedStack = scheme.Stack.DeepClone(); ColorSchemeName = scheme.Name; OnPropertyChanged(nameof(SelectedAdjustmentNode));
        _appliedColorScheme = scheme; NotifySchemeState();
        _ = RenderAsync(); StatusText = "色彩方案已应用。";
    }
    private bool _readOnlyTarget;
    public bool ReadOnlyTarget
    {
        get => _readOnlyTarget;
        set { if (SetProperty(ref _readOnlyTarget, value)) { OnPropertyChanged(nameof(SelectedNodeEditable));OnPropertyChanged(nameof(LocalCompositeEditingAvailable)); } }
    }
    private bool CanEditLegacyReference()
    {
        if (!ReadOnlyTarget && !AdjustmentStack.Nodes.Any(n => n.Type == ColorStudioNodeType.ReferenceMatch && n.IsLocked)) return true;
        StatusText = "原始变体或参考图层已锁定，未修改参数。";
        return false;
    }
    private bool CanReplaceLegacyScheme()
    {
        if (IsLinearGraph) { StatusText="旧版方案不能覆盖线性图。";return false; }
        if (!ReadOnlyTarget && !AdjustmentStack.Nodes.Any(n => n.IsLocked)) return true;
        StatusText = "原始变体或图层已锁定，未替换方案。";
        return false;
    }
    private void ChangeStack(Func<IReadOnlyList<ColorAdjustmentStackNode>, IReadOnlyList<ColorAdjustmentStackNode>> change, bool render = true, int? processingVersion = null)
    {
        if(ReadOnlyTarget){StatusText="原始变体只读，请按F2从原始新建或F3复制当前。";return;}
        _presetPreviewNode = null; NotifyPresetPreview();
        var previous = EffectiveEditingStack(); var nodes = change(previous.Nodes).ToArray();
        if(RawLocalEditing&&nodes.Any(n=>!ProfessionalRawLocalRenderer.Supports(n.Type))){StatusText="当前RAW局部层不支持此工具；原定义保持。";return;} if (nodes.Length == 0) return;
        if(LinearDocumentEditing&&(IsLinearGraph ? nodes.Length>64 || nodes.Any(n=>!LinearGraphV8.Supported(n)) : nodes.Any(n=>!LinearWideToolsV1.Supported(n)))){StatusText="此线性工作域尚未支持该工具或混合模式，原调整保留。";return;}
        // Enforce at the mutation boundary, including tool panels, curves and drag reorder.
        // Visibility and user-lock toggles are allowed; system locks cannot be removed.
        foreach(var locked in previous.Nodes.Where(n=>n.IsLocked))
        {
            var replacement=nodes.FirstOrDefault(n=>n.Id==locked.Id);
            if(replacement is null || Array.FindIndex(nodes,n=>n.Id==locked.Id)!=previous.Nodes.ToList().FindIndex(n=>n.Id==locked.Id) ||
                System.Text.Json.JsonSerializer.Serialize(locked with{Enabled=true,UserLocked=false})!=System.Text.Json.JsonSerializer.Serialize(replacement with{Enabled=true,UserLocked=false}))
            {StatusText="图层已锁定；仅允许切换可见性或解除用户锁定。";return;}
        }
        StudioNodeGraph? reconciled;try{reconciled=previous.Graph?.Reconcile(previous.Nodes,nodes);}catch(InvalidDataException error){StatusText=error.Message;return;}
        if(reconciled is not null&&previous.Nodes.Any(n=>n.IsLocked&& !previous.Graph!.Edges.Where(e=>e.From==n.Id||e.To==n.Id).SequenceEqual(reconciled.Edges.Where(e=>e.From==n.Id||e.To==n.Id)))){StatusText="锁定节点连线保持，未重排。";return;}
        if (previous.Nodes.SequenceEqual(nodes)) return;
        if (_editTransactionBefore is null) { _undoStacks.Push(previous); _undoSelections.Push(_selectedAdjustmentNodeId); }
        _redoStacks.Clear(); _redoSelections.Clear(); AdjustmentStack = (previous with { Nodes = nodes, Graph=reconciled, ProcessingVersion = IsLinearGraph ? LinearGraphV8.Version : processingVersion ?? previous.ProcessingVersion }).Normalize(); if (render) _ = DebouncedRenderAsync();
    }
    public void BeginEditTransaction()
    {
        if (_editTransactionBefore is not null || IsPresetPreviewing) return;
        _editTransactionBefore = CloneHistoryStack(EffectiveEditingStack()); _editTransactionSelection = _selectedAdjustmentNodeId;
        _transactionRedo = _redoStacks.ToArray(); _transactionRedoSelections = _redoSelections.ToArray();
    }
    // All compact parameter sliders share the continuous-edit transaction.
    internal bool IsParameterDragActive => _exposureDragStartRevision is not null;

    internal bool BeginExposureDrag()
    {
        if (IndependentRawMode || ReadOnlyTarget || _editTransactionBefore is not null) return false;
        BeginEditTransaction();
        if (_editTransactionBefore is null) return false;
        _exposureDragStartRevision = _scheduledEditRevision;
        _interactiveDelayWake?.TrySetResult();
        return true;
    }

    internal void EndExposureDrag()
    {
        if (_exposureDragStartRevision is not null) CommitEditTransaction();
    }

    private void CompleteExposureDrag(bool commit)
    {
        if (_exposureDragStartRevision is not { } started) return;
        _exposureDragStartRevision = null;
        if (_scheduledEditRevision > started)
        {
            if (commit && _scheduledEditRevision > _stoppedEditRevision)
            {
                _exposureReleaseRevision = _scheduledEditRevision;
                if (State == ProcessingState.RenderingPreview)
                {
                    Interlocked.Increment(ref _revision);
                    _render?.Cancel();
                }
            }
            else if (!commit) _stoppedEditRevision = _scheduledEditRevision;
        }
        _interactiveDelayWake?.TrySetResult();
    }

    internal bool CancelEditTransaction()
    {
        if (_editTransactionBefore is not { } before) return false;
        CompleteExposureDrag(commit: false);
        _editTransactionBefore = null; _selectedAdjustmentNodeId = _editTransactionSelection; _editTransactionSelection = null;
        _redoStacks.Clear(); foreach (var stack in _transactionRedo.Reverse()) _redoStacks.Push(stack);
        _redoSelections.Clear(); foreach (var selection in _transactionRedoSelections.Reverse()) _redoSelections.Push(selection);
        _transactionRedo = []; _transactionRedoSelections = [];
        AdjustmentStack = before; OnPropertyChanged(nameof(SelectedAdjustmentNode)); RaiseAdjustmentCommands(); _ = RenderAsync(); return true;
    }
    public void CommitEditTransaction()
    {
        if (_editTransactionBefore is not { } before) return;
        CompleteExposureDrag(commit: true);
        _editTransactionBefore = null;
        if (System.Text.Json.JsonSerializer.Serialize(before)!=System.Text.Json.JsonSerializer.Serialize(AdjustmentStack)) { _undoStacks.Push(before); _undoSelections.Push(_editTransactionSelection); }
        _editTransactionSelection = null;
        _transactionRedo = []; _transactionRedoSelections = [];
        RaiseAdjustmentCommands();
    }
    private void AddAdjustmentNode(string type)
    {
        var nodeType = Enum.TryParse<ColorStudioNodeType>(type, true, out var parsed) ? parsed : ColorStudioNodeType.ColorRange;
        AddAdjustmentOpen = false; OnPropertyChanged(nameof(AddAdjustmentOpen));
        if(nodeType==ColorStudioNodeType.GraphMix){StatusText="请通过节点图添加并行/混合节点。";return;}
        if (nodeType is ColorStudioNodeType.ReferenceMatch or ColorStudioNodeType.Film && AdjustmentStack.Nodes.Any(node => node.Type == nodeType)) return;
        if (nodeType == ColorStudioNodeType.ReferenceMatch && SelectedLook is null) return;
        var name = nodeType switch { ColorStudioNodeType.BasicTone => "基础调色", ColorStudioNodeType.ReferenceMatch => "参考仿色", ColorStudioNodeType.Film => "胶片", ColorStudioNodeType.TransitionBlend => "色彩过渡", ColorStudioNodeType.ColorRange => "颜色范围", ColorStudioNodeType.Preset => "预设", ColorStudioNodeType.Develop => "基础显影", _ => ToolName(nodeType) };
        var node = new ColorAdjustmentStackNode(Guid.NewGuid(), nodeType, name, true, FilmSettings: nodeType == ColorStudioNodeType.Film ? FilmSettings : null);
        if(LinearDocumentEditing&&(nodeType is ColorStudioNodeType.WhiteBalance or ColorStudioNodeType.BasicTone))node=node with{WideToolVersion=2};
        if (IsLinearGraph && nodeType == ColorStudioNodeType.Curve)
            node = node with {NumericParameters=new Dictionary<string,double>{{LinearCurveV1.VersionKey,LinearCurveV1.Version}}};
        if (nodeType == ColorStudioNodeType.ColorRange) node = node with { NumericParameters = new Dictionary<string, double> { ["range_version"] = 2 } };
        ChangeStack(nodes => [.. nodes, node], processingVersion: nodeType == ColorStudioNodeType.ColorRange ? 2 : null); if(AdjustmentStack.Nodes.All(n=>n.Id!=node.Id))return;_selectedAdjustmentNodeId = node.Id; OnPropertyChanged(nameof(SelectedAdjustmentNode));
    }
    private void DeleteSelectedAdjustmentNode() { if (SelectedAdjustmentNode is { } selected && AdjustmentStack.Nodes.Count > 1) ChangeStack(nodes => nodes.Where(node => node.Id != selected.Id).ToArray()); }
    private void DuplicateSelectedAdjustmentNode() { if (SelectedAdjustmentNode is { IsLocked:false, Type: not ColorStudioNodeType.ReferenceMatch and not ColorStudioNodeType.Film and not ColorStudioNodeType.Develop } selected) { var copy = selected.Normalize() with { Id = Guid.NewGuid(), Name = selected.Name + " 副本" }; ChangeStack(nodes => nodes.SelectMany(node => node.Id == selected.Id ? new[] { node, copy } : new[] { node }).ToArray()); _selectedAdjustmentNodeId = copy.Id; OnPropertyChanged(nameof(SelectedAdjustmentNode)); } }
    private void MoveSelectedAdjustmentNode(int delta) { if (SelectedAdjustmentNode is not { } selected) return; ChangeStack(nodes => { var list = nodes.ToList(); var index = list.FindIndex(node => node.Id == selected.Id); var next = Math.Clamp(index + delta, 0, list.Count - 1); (list[index], list[next]) = (list[next], list[index]); return list; }); }
    public void MoveAdjustmentNode(Guid sourceId, Guid destinationId)
    {
        if (sourceId == destinationId) return;
        ChangeStack(nodes =>
        {
            var list = nodes.ToList(); var from = list.FindIndex(node => node.Id == sourceId); var to = list.FindIndex(node => node.Id == destinationId);
            if (from < 0 || to < 0) return nodes;
            var moving = list[from]; list.RemoveAt(from); list.Insert(to, moving); return list;
        });
    }
    public void InsertAdjustmentNode(Guid sourceId, Guid destinationId, bool after)
    {
        if (sourceId == destinationId) return;
        ChangeStack(nodes =>
        {
            var list = nodes.ToList(); var source = list.Find(node => node.Id == sourceId);
            if (source is null || list.All(node => node.Id != destinationId)) return nodes;
            list.Remove(source);
            var index = list.FindIndex(node => node.Id == destinationId);
            list.Insert(index + (after ? 1 : 0), source); return list;
        });
    }
    private void ResetSelectedAdjustmentNode()
    {
        if (SelectedAdjustmentNode is not { } selected) return;
        var neutral = new Dictionary<string, double>();
        if (IsLinearGraph && selected.Type == ColorStudioNodeType.Curve) neutral[LinearCurveV1.VersionKey] = LinearCurveV1.Version;
        if (selected.Type == ColorStudioNodeType.ColorRange && selected.NumericParameters.TryGetValue("range_version", out var version))
            neutral["range_version"] = version;
        ChangeStack(nodes => nodes.Select(node => node.Id == selected.Id ? selected with
        {
            NumericParameters = neutral, Samples = Array.Empty<VisualRgb24>(), NegativeSamples = Array.Empty<VisualRgb24>(),
            FilmSettings = selected.Type == ColorStudioNodeType.Film ? new PixelTartFilmSettings() : null
        } : node).ToArray());
    }
    private void ClearSamples() { if (SelectedAdjustmentNode is { Type: ColorStudioNodeType.ColorRange } selected) ChangeStack(nodes => nodes.Select(node => node.Id == selected.Id ? node with { Samples = Array.Empty<VisualRgb24>(), NegativeSamples = Array.Empty<VisualRgb24>() } : node).ToArray()); }
    private void RemoveSample(object? value, bool negative)
    {
        if (SelectedAdjustmentNode is not { Type: ColorStudioNodeType.ColorRange } selected || value is not VisualRgb24 sample) return;
        var samples = negative ? selected.NegativeSamples : selected.Samples;
        var index = Array.FindIndex(samples.ToArray(), item => item.Equals(sample)); if (index < 0) return;
        ChangeStack(nodes => nodes.Select(node => node.Id != selected.Id ? node : negative ? node.RemoveNegativeSampleAt(index) : node.RemoveSampleAt(index)).ToArray());
    }
    public void AddDisplayedSample(VisualRgb24 sample)
    {
        if (SelectedAdjustmentNode is not { Type: ColorStudioNodeType.ColorRange } selected) return;
        ChangeStack(nodes => nodes.Select(node => node.Id == selected.Id ? SampleMode switch
        {
            "减少取样" => node.AddNegativeSample(sample),
            _ => node.AddSample(sample)
        } : node).ToArray());
    }
    public void CompleteDisplayedSample(VisualRgb24 sample)
    {
        if (SelectedAdjustmentNode?.Type == ColorStudioNodeType.SkinTone) { TryCompleteSkinSample(sample); return; }
        AddDisplayedSample(sample);
        IsSampling = SampleMode != "普通取样";
        StatusText = "取样已加入当前颜色范围节点。";
    }
    private void UndoAdjustment() { if(ReadOnlyTarget)return; if (_undoStacks.Count == 0) return; _redoStacks.Push(AdjustmentStack); _redoSelections.Push(_selectedAdjustmentNodeId); _selectedAdjustmentNodeId = _undoSelections.Pop(); AdjustmentStack = _undoStacks.Pop(); OnPropertyChanged(nameof(SelectedAdjustmentNode)); _ = RenderAsync(); }
    private void RedoAdjustment() { if(ReadOnlyTarget)return; if (_redoStacks.Count == 0) return; _undoStacks.Push(AdjustmentStack); _undoSelections.Push(_selectedAdjustmentNodeId); _selectedAdjustmentNodeId = _redoSelections.Pop(); AdjustmentStack = _redoStacks.Pop(); OnPropertyChanged(nameof(SelectedAdjustmentNode)); _ = RenderAsync(); }
    private void SetSelectedNumeric(string key, double value)
    {
        if (SelectedAdjustmentNode is not { } selected) return;
        if (!double.IsFinite(value)) throw new ArgumentException("参数必须为有限数值。");
        value = key switch
        {
            "strength" => Math.Clamp(value, 0, 100),
            "range" or "softness" => Math.Clamp(value, 0, .5),
            "hue" => Math.Clamp(value, -180, 180),
            "saturation" or "chroma" or "lightness" => Math.Clamp(value, -100, 100),
            "amount" or "preset_strength" or "keep_original_luminance" => Math.Clamp(value, 0, 1),
            _ => value
        };
        ChangeStack(nodes => nodes.Select(node => node.Id == selected.Id ? node with { NumericParameters = new Dictionary<string, double>(node.NumericParameters) { [key] = value } } : node).ToArray());
    }
    private void SetNodeNumeric(ColorStudioNodeType type, string key, double value)
    {
        if (_syncingStack || AdjustmentStack.Nodes.Count == 0) return;
        var index = AdjustmentStack.Nodes.ToList().FindIndex(node => node.Type == type);
        if (index < 0) return;
        var node = AdjustmentStack.Nodes[index];
        if (node.NumericParameters.TryGetValue(key, out var existing) && existing == value) return;
        ChangeStack(nodes => nodes.Select((item, position) => position == index ? item with { NumericParameters = new Dictionary<string, double>(item.NumericParameters) { [key] = value } } : item).ToArray());
    }
    private void SyncStackFromSimple()
    {
        if (_syncingStack || SelectedLook is null || AdjustmentStack.Nodes.Count == 0) return;
        var reference = ColorStudioLegacyMigration.Migrate(SelectedLook).Stack.Nodes[0];
        var migrated = reference.NumericParameters;
        var filmSettings = FilmSettings;
        ChangeStack(nodes =>
        {
            var updated = nodes.Select(node => node.Type switch
            {
                ColorStudioNodeType.ReferenceMatch => node with { NumericParameters = new Dictionary<string, double>(migrated) },
                ColorStudioNodeType.Film => node with { FilmSettings = filmSettings, Enabled = filmSettings.Enabled },
                _ => node
            }).ToArray();
            IReadOnlyList<ColorAdjustmentStackNode> result = updated.Any(n => n.Type == ColorStudioNodeType.ReferenceMatch)
                ? updated : InsertToolInDefaultOrder(updated, reference);
            if (filmSettings.Enabled && result.All(n => n.Type != ColorStudioNodeType.Film))
                result = [.. result, new ColorAdjustmentStackNode(Guid.NewGuid(), ColorStudioNodeType.Film, "胶片", FilmSettings: filmSettings)];
            return result;
        }, render: false);
    }
    private void SyncSimpleFromStack()
    {
        if (_syncingStack) return;
        _syncingStack = true;
        try
        {
            var reference = AdjustmentStack.Nodes.FirstOrDefault(node => node.Type == ColorStudioNodeType.ReferenceMatch);
            if (reference is not null && SelectedLook is not null)
            {
                double Get(string key, double fallback) => reference.NumericParameters.TryGetValue(key, out var value) ? value : fallback;
                var old = SelectedLook.Parameters;
                _selectedLook = SelectedLook with { Parameters = old with
                {
                    MatchStrength = Get("match_strength", old.MatchStrength), ToneStrength = Get("tone_strength", old.ToneStrength),
                    ColorStrength = Get("color_strength", old.ColorStrength), ContrastStrength = Get("contrast_strength", old.ContrastStrength),
                    SaturationStrength = Get("saturation_strength", old.SaturationStrength), SkinProtection = Get("skin_protection", old.SkinProtection),
                    HighlightProtection = Get("highlight_protection", old.HighlightProtection), NeutralProtection = Get("neutral_protection", old.NeutralProtection),
                    KeepOriginalTone = Get("keep_original_tone", old.KeepOriginalTone ? 1 : 0) >= .5
                } };
                CopyParameters(_selectedLook.Parameters); OnPropertyChanged(nameof(SelectedLook));
            }
            var film = AdjustmentStack.Nodes.FirstOrDefault(node => node.Type == ColorStudioNodeType.Film);
            var settings = film?.FilmSettings is { } savedFilm ? savedFilm with { Enabled = film.Enabled } : new PixelTartFilmSettings();
            CopyFilm(settings); if (_selectedLook is not null) _selectedLook = _selectedLook with { Film = settings };
        }
        finally { _syncingStack = false; }
    }
    public void RenameSelectedAdjustmentNode(string name)
    {
        if (SelectedAdjustmentNode is not { } selected || string.IsNullOrWhiteSpace(name)) return;
        ChangeStack(nodes => nodes.Select(node => node.Id == selected.Id ? node with { Name = name.Trim() } : node).ToArray());
    }
    private void RaiseAdjustmentCommands() { DeleteAdjustmentNodeCommand?.RaiseCanExecuteChanged(); DuplicateAdjustmentNodeCommand?.RaiseCanExecuteChanged(); MoveAdjustmentNodeUpCommand?.RaiseCanExecuteChanged(); MoveAdjustmentNodeDownCommand?.RaiseCanExecuteChanged(); ResetAdjustmentNodeCommand?.RaiseCanExecuteChanged(); ToggleAdjustmentNodeCommand?.RaiseCanExecuteChanged(); RenameAdjustmentNodeCommand?.RaiseCanExecuteChanged(); ClearSamplesCommand?.RaiseCanExecuteChanged(); UndoAdjustmentCommand?.RaiseCanExecuteChanged(); RedoAdjustmentCommand?.RaiseCanExecuteChanged(); OnPropertyChanged(nameof(SelectedNodeEnabled)); OnPropertyChanged(nameof(SelectedLayerOpacity));OnPropertyChanged(nameof(SelectedLayerBlend));OnPropertyChanged(nameof(SelectedNodeName));OnPropertyChanged(nameof(SelectedNodeTypeLabel)); OnPropertyChanged(nameof(SelectedNodeLocked));OnPropertyChanged(nameof(LayerBlendModes));OnPropertyChanged(nameof(SelectedNodeEditable)); OnPropertyChanged(nameof(KeepOriginalLuminance)); foreach (var name in new[] { nameof(RangeStrength), nameof(RangeRadius), nameof(RangeSoftness), nameof(RangeHue), nameof(RangeSaturation), nameof(RangeChroma), nameof(RangeLightness), nameof(TransitionAmount), nameof(PositiveSamples), nameof(NegativeSamples) }) OnPropertyChanged(name); }
    public ObservableCollection<ReferenceLook> Looks { get; } = [];
    public ObservableCollection<ReferenceLook> SourceChoices { get; } = [];
    public ObservableCollection<ReferenceSourceWeightViewModel> ReferenceSources { get; } = [];
    public string CurrentReferencePath => ReferenceSources.FirstOrDefault()?.Source.SourcePath ?? string.Empty;
    public IReadOnlyList<ReferenceSourceCategory> SourceCategories { get; }
    public IReadOnlyList<string> ViewModes { get; } = ["原片", "仿色结果", "左右对比", "并排对比"];
    public AsyncRelayCommand ApplyCommand { get; }
    public AsyncRelayCommand ReloadCommand { get; }
    public AsyncRelayCommand ExportCubeCommand { get; }
    public AsyncRelayCommand SaveCurrentAdjustmentCommand { get; }
    public RelayCommand RestoreSchemeCommand { get; }
    public RelayCommand OpenFullEditorCommand { get; }
    public bool IsReferenceManagementEnabled => _allowReferenceManagement;
    public RelayCommand ToggleSourcePickerCommand { get; }
    public RelayCommand SelectSourceCategoryCommand { get; }
    public AsyncRelayCommand ImportExternalReferenceCommand { get; }
    public AsyncRelayCommand RemoveReferenceCommand { get; }
    public AsyncRelayCommand MoveReferenceUpCommand { get; }
    public AsyncRelayCommand MoveReferenceDownCommand { get; }
    public bool IsSourcePickerOpen { get => _sourcePickerOpen; set => SetProperty(ref _sourcePickerOpen, value); }
    public ReferenceSourceCategory SelectedSourceCategory { get => _selectedSourceCategory; set { if (SetProperty(ref _selectedSourceCategory, value)) RefreshSourceChoices(); } }
    public ReferenceLook? SelectedLook { get => _selectedLook; set { if(!_refreshingLookChoices&&!CanReplaceLegacyScheme())return; if (_refreshingLookChoices && value is null) return; if (SetProperty(ref _selectedLook, value)) { _persistedLook = value; _sessionLookId = value?.ReferenceLookId; OnPropertyChanged(nameof(CurrentLookText)); CopyParameters(value?.Parameters ?? new()); CopyFilm(value?.Film ?? new()); if (AdjustmentStack.Nodes.Count > 0 && value is not null) SyncStackFromSimple(); RefreshReferenceSources(); ApplyCommand.RaiseCanExecuteChanged(); ExportCubeCommand.RaiseCanExecuteChanged(); SaveCurrentAdjustmentCommand.RaiseCanExecuteChanged(); RestoreSchemeCommand.RaiseCanExecuteChanged(); IsSourcePickerOpen = false; _ = RenderAsync(); } } }
    public string CurrentLookText => SelectedLook?.Name ?? "未选择色彩方案";
    public BitmapSource? MatchedImage { get => _matchedImage; private set { if (SetProperty(ref _matchedImage, value)) OnPropertyChanged(nameof(EffectiveViewMode)); } }
    public BitmapSource? SourceImage => _source;
    public bool HasSessionAdjustment => (_persistedLook is not null && _selectedLook is not null &&
        (!_selectedLook.Parameters.Equals(_persistedLook.Parameters) || !FilmSettings.Equals(_persistedLook.Film ?? new()))) ||
        (AdjustmentStack.Nodes.Count > 0 && (_persistedStack is null ||
            ColorStudioSchemeSerializer.ComputeHash(new ColorStudioSchemeV2(Guid.Empty, "session", AdjustmentStack, DateTimeOffset.UnixEpoch)) !=
            ColorStudioSchemeSerializer.ComputeHash(new ColorStudioSchemeV2(Guid.Empty, "session", _persistedStack, DateTimeOffset.UnixEpoch))));
    public string SessionAdjustmentText => HasSessionAdjustment ? "本次拍摄已调整" : string.Empty;
    public bool Enabled { get => _enabled; set { if (SetProperty(ref _enabled, value)) _ = RenderAsync(); } }
    public bool ApplyToFollowing { get => _applyToFollowing; set => SetProperty(ref _applyToFollowing, value); }
    public bool AdvancedExpanded { get => _advancedExpanded; set => SetProperty(ref _advancedExpanded, value); }
    public string ViewMode { get => _viewMode; set { if (SetProperty(ref _viewMode, value)) RaiseViewProperties(); } }
    public double SplitPosition { get => _splitPosition; set { if (SetProperty(ref _splitPosition, Math.Clamp(value, 0, 1))) { OnPropertyChanged(nameof(SplitLeft)); OnPropertyChanged(nameof(SplitRight)); } } }
    public System.Windows.GridLength SplitLeft => new(SplitPosition, System.Windows.GridUnitType.Star);
    public System.Windows.GridLength SplitRight => new(1 - SplitPosition, System.Windows.GridUnitType.Star);
    private bool _comparisonUnavailable;
    public bool ComparisonUnavailable {get=>_comparisonUnavailable;internal set{if(SetProperty(ref _comparisonUnavailable,value))RaiseViewProperties();}}
    internal void PresentComparisonSource(BitmapSource image)
    {
        // Comparison-only completion: preserve MatchedImage, recipe, mode and undo history.
        _source=image;_rawProxySource=null;_interactiveSource=CreateInteractiveProxy(image,800);ComparisonUnavailable=false;
        OnPropertyChanged(nameof(SourceImage));OnPropertyChanged(nameof(LayerBlendModes));OnPropertyChanged(nameof(SourcePixelSize));RaiseViewProperties();
    }
    public bool ShowOriginal => _originalHeld || !Enabled || MatchedImage is null || ViewMode == "原片";
    public bool ShowMatched => !_originalHeld && Enabled && MatchedImage is not null && (ViewMode == "仿色" || ViewMode == "仿色结果");
    public bool ShowSplit => !_originalHeld && Enabled && MatchedImage is not null && ViewMode == "左右对比";
    public bool ShowSideBySide => !_originalHeld && Enabled && MatchedImage is not null && ViewMode == "并排对比";
    public string EffectiveViewMode => IndependentRawMode&&ComparisonUnavailable&&MatchedImage is not null?"仿色结果":ShowOriginal ? "原片" : ViewMode;
    private (int Imported, int Requested)? _xmpImportCounts;
    public string StatusText { get => _statusText == "XmpImportSummary" && _xmpImportCounts is { } counts
        ? StudioLocalizationService.Current.Format("XmpImportSummary", counts.Imported, counts.Requested) : _statusText;
        private set => SetProperty(ref _statusText, value); }

    public double MatchStrength { get => SelectedLook?.Parameters.MatchStrength ?? _match; set => SetParameter(value, p => p with { MatchStrength = value }, ref _match, "match_strength"); }
    public double ToneStrength { get => SelectedLook?.Parameters.ToneStrength ?? _tone; set => SetParameter(value, p => p with { ToneStrength = value }, ref _tone, "tone_strength"); }
    public double ColorStrength { get => SelectedLook?.Parameters.ColorStrength ?? _color; set => SetParameter(value, p => p with { ColorStrength = value }, ref _color, "color_strength"); }
    public double ContrastStrength { get => SelectedLook?.Parameters.ContrastStrength ?? _contrast; set => SetParameter(value, p => p with { ContrastStrength = value }, ref _contrast, "contrast_strength"); }
    public double SaturationStrength { get => SelectedLook?.Parameters.SaturationStrength ?? _saturation; set => SetParameter(value, p => p with { SaturationStrength = value }, ref _saturation, "saturation_strength"); }
    public double SkinProtection { get => SelectedLook?.Parameters.SkinProtection ?? _skin; set => SetParameter(value, p => p with { SkinProtection = value }, ref _skin, "skin_protection"); }
    public double HighlightProtection { get => SelectedLook?.Parameters.HighlightProtection ?? _highlight; set => SetParameter(value, p => p with { HighlightProtection = value }, ref _highlight, "highlight_protection"); }
    public double NeutralProtection { get => SelectedLook?.Parameters.NeutralProtection ?? _neutral; set => SetParameter(value, p => p with { NeutralProtection = value }, ref _neutral, "neutral_protection"); }
    public bool KeepOriginalTone { get => SelectedLook?.Parameters.KeepOriginalTone ?? _keepOriginalTone; set { if(!CanEditLegacyReference())return; _keepOriginalTone = value; if (SelectedLook is not null) { _selectedLook = SelectedLook with { Parameters = SelectedLook.Parameters with { KeepOriginalTone = value }, UpdatedAt = DateTimeOffset.UtcNow }; OnPropertyChanged(nameof(SelectedLook)); OnPropertyChanged(nameof(HasSessionAdjustment)); OnPropertyChanged(nameof(SessionAdjustmentText)); SaveCurrentAdjustmentCommand.RaiseCanExecuteChanged(); RestoreSchemeCommand.RaiseCanExecuteChanged(); } OnPropertyChanged(); SetNodeNumeric(ColorStudioNodeType.ReferenceMatch, "keep_original_tone", value ? 1 : 0); _ = DebouncedRenderAsync(); } }
    private double _match=100,_tone=50,_color=70,_contrast=50,_saturation=50,_skin=60,_highlight=70,_neutral=65;
    private bool _keepOriginalTone;

    public async Task LoadAsync(CancellationToken token = default)
    {
        try
        {
            var schemes = await _schemeStore.LoadAsync(token);
            ColorSchemes.Clear(); foreach (var scheme in schemes.OrderByDescending(item => item.UpdatedAtUtc)) ColorSchemes.Add(scheme);
            AdobeXmpPresets.Clear(); foreach (var preset in await _xmpStore.LoadAsync(token)) AdobeXmpPresets.Add(preset);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or InvalidDataException)
        { StatusText = "色彩方案未能加载；原文件已保留。"; }
        var selected = SelectedLook?.ReferenceLookId ?? _sessionLookId;
        ReferenceLookCatalog catalog;
        try { catalog = await _store.LoadAsync(token); }
        catch (Exception exception) when (exception is System.Text.Json.JsonException or InvalidDataException or IOException or UnauthorizedAccessException)
        {
            new RAWSelectionAssistant.Core.Services.FileLogService().Error("色彩方案未能加载；保留原文件并恢复空方案列表。", exception);
            StatusText = "部分色彩方案未能加载，原文件已保留。可继续使用其他工作区。";
            Looks.Clear(); SelectedLook = null; RefreshSourceChoices();
            return;
        }
        // ItemsSource reset sends a transient null through SelectedItem's two-way binding.
        // It must not erase the selected scheme or its references during a catalog refresh.
        _refreshingLookChoices = true;
        try { Looks.Clear(); foreach (var look in catalog.Looks.OrderByDescending(item => item.UpdatedAt)) Looks.Add(look); }
        finally { _refreshingLookChoices = false; }
        _projectDefaultLookId = _projectId is Guid project && catalog.ProjectDefaults.TryGetValue(project, out var defaultId) ? defaultId : null;
        var effective = ReferenceLookResolver.Resolve(null, _projectDefaultLookId, selected);
        SelectedLook = Looks.FirstOrDefault(item => item.ReferenceLookId == effective) ?? Looks.FirstOrDefault(); _sessionLookId = SelectedLook?.ReferenceLookId;
        RefreshSourceChoices();
    }
    public async Task SetProjectAsync(Guid? projectId, CancellationToken token = default) { if (_projectId != projectId) { SelectedLook = null; _sessionLookId = null; } _projectId = projectId; await LoadAsync(token); }

    internal bool TryGetRawSourcePreview(FrozenRawMaster master, out HighBitDepthImageBuffer? pixels, out BitmapSource? image)
    {
        if (ReferenceEquals(_frozenRawMaster, master) && _rawPreviewMaster is { } preview && _rawProxySource is { } bitmap)
        {
            pixels = preview;
            image = bitmap;
            return true;
        }
        pixels = null;
        image = null;
        return false;
    }

    public async Task SetSourceAsync(Guid? assetId, BitmapSource? source, CancellationToken token = default, HighBitDepthImageBuffer? rawPreviewMaster = null, FrozenRawMaster? frozenRawMaster = null, bool render = true)
    {
        token.ThrowIfCancellationRequested();
        var preparationRevision = Interlocked.Increment(ref _sourcePreparationRevision);
        var reuseRawPreview = frozenRawMaster is not null && rawPreviewMaster is not null && source is not null
            && ReferenceEquals(_frozenRawMaster, frozenRawMaster) && ReferenceEquals(_rawPreviewMaster, rawPreviewMaster)
            && ReferenceEquals(_rawProxySource, source);
        var (interactiveRaw, interactiveSource) = reuseRawPreview
            ? (_interactiveRawMaster, _interactiveSource)
            : await PrepareInteractiveSourceAsync(source, rawPreviewMaster, token);
        token.ThrowIfCancellationRequested();
        _lifetime.Token.ThrowIfCancellationRequested();
        if (preparationRevision != Volatile.Read(ref _sourcePreparationRevision)) throw new OperationCanceledException("Source preparation superseded", token);
        ComparisonUnavailable=IndependentRawMode&&source is null;
        _rawPreviewMaster = rawPreviewMaster;
        _rawProxySource = rawPreviewMaster is null ? null : source;
        _interactiveRawMaster = interactiveRaw;
        if (!ReferenceEquals(_frozenRawMaster, frozenRawMaster)) { _frozenRawMaster = frozenRawMaster; _matchV4Session = null; _matchV4SessionKey = null; }
        ResetDetailPreview();
        _presetPreviewNode = null; NotifyPresetPreview();
        _render?.Cancel(); Interlocked.Increment(ref _revision); RetireBrushRefinedFrame();
        _assetId = assetId; _source = source; _interactiveSource = interactiveSource; OnPropertyChanged(nameof(SourceImage));OnPropertyChanged(nameof(LayerBlendModes)); OnPropertyChanged(nameof(SourcePixelSize)); MatchedImage = null; ApplyCommand.RaiseCanExecuteChanged(); ExportCubeCommand.RaiseCanExecuteChanged();
        RaiseViewProperties();
        if (render && (_allowReferenceManagement || ApplyToFollowing) && Enabled && source is not null) await RenderAsync(token);
    }

    internal sealed record PreparedSourceState(BitmapSource? Source,BitmapSource? InteractiveSource, BitmapSource? RawProxySource,
        HighBitDepthImageBuffer? Raw,HighBitDepthImageBuffer? InteractiveRaw,FrozenRawMaster? Frozen,
        BitmapSource? Matched,bool Independent,System.Windows.Size IndependentSize,bool Enabled,string View,bool ComparisonUnavailable);
    internal PreparedSourceState CapturePreparedSource() => new(_source,_interactiveSource,_rawProxySource,_rawPreviewMaster,_interactiveRawMaster,
        _frozenRawMaster,MatchedImage,IndependentRawMode,IndependentRawSize,Enabled,ViewMode,ComparisonUnavailable);
    /// <summary>Adopt exact prepared inputs, including the legacy high precision branch.
    /// No decode/proxy/render. A rollback uses the same immutable snapshot contract.</summary>
    internal void RestorePreparedSource(PreparedSourceState prepared,Guid? assetId,CancellationToken token=default)
    {
        token.ThrowIfCancellationRequested();
        Interlocked.Increment(ref _sourcePreparationRevision);
        ResetDetailPreview();_presetPreviewNode=null;NotifyPresetPreview();
        _render?.Cancel();Interlocked.Increment(ref _revision);RetireBrushRefinedFrame();
        _assetId=assetId;_source=prepared.Source;_interactiveSource=prepared.InteractiveSource;_rawProxySource=prepared.RawProxySource;
        _rawPreviewMaster=prepared.Raw;_interactiveRawMaster=prepared.InteractiveRaw;
        _frozenRawMaster=prepared.Frozen;_matchV4Session=null;_matchV4SessionKey=null;
        IndependentRawMode=prepared.Independent;IndependentRawSize=prepared.IndependentSize;ComparisonUnavailable=prepared.ComparisonUnavailable;
        Enabled=prepared.Enabled;ViewMode=prepared.View;MatchedImage=prepared.Matched;
        OnPropertyChanged(nameof(SourceImage));OnPropertyChanged(nameof(LayerBlendModes));OnPropertyChanged(nameof(SourcePixelSize));
        ApplyCommand.RaiseCanExecuteChanged();ExportCubeCommand.RaiseCanExecuteChanged();RaiseViewProperties();
    }
    internal void AdoptPreparedSource(TetherReferenceModeViewModel prepared,Guid? assetId,CancellationToken token)
    {
        RestorePreparedSource(prepared.CapturePreparedSource(),assetId,token);
        AdoptBrushRefinedFrame(prepared,token);
    }

    public void SetResponsiveContext(bool compact)
    {
        if (compact && !FocusView && ContextRailOpen) ContextRailOpen = false;
    }
    public async Task SelectLookAsync(Guid? lookId)
    {
        if (lookId is null) { var fallback = ReferenceLookResolver.Resolve(null, _projectDefaultLookId, _sessionLookId); SelectedLook = Looks.FirstOrDefault(look => look.ReferenceLookId == fallback) ?? SelectedLook; return; }
        if (Looks.Count == 0) await LoadAsync();
        SelectedLook = Looks.FirstOrDefault(look => look.ReferenceLookId == lookId) ?? SelectedLook;
    }
    public void ResetSplit() => SplitPosition = .5;

    private async Task ImportAdobeXmpAsync()
    {
        if (_dialogs is null) return;
        var paths = _dialogs.ChooseFiles(StudioLocalizationService.Current["导入 Adobe XMP 预设"], "Adobe XMP|*.xmp|" + StudioLocalizationService.Current["所有文件"] + "|*.*", true);
        if (paths.Count == 0) return;
        try
        {
            var imported = await _xmpImportService.ImportAsync(paths, token: _lifetime.Token);
            foreach (var preset in imported) { AdobeXmpPresets.Remove(AdobeXmpPresets.FirstOrDefault(item => item.SourceHash == preset.SourceHash)!); AdobeXmpPresets.Insert(0, preset); }
            if (imported.Count > 0) SelectedAdobeXmpPreset = imported[0];
            SetXmpImportSummary(imported.Count, paths.Count);
        }
        catch (OperationCanceledException) { StatusText = "已停止导入预设。"; }
        catch (Exception) { StatusText = "Adobe XMP 导入失败；已有预设保持不变。"; }
    }

    private void PreviewSelectedPreset()
    {
        if (SelectedAdobeXmpPreset is not { } preset) return;
        HoverPreset(preset);
    }

    public void HoverPreset(AdobeXmpPreset preset)
    {
        if(ReadOnlyTarget)return;
        _presetPreviewNode = CreatePresetNode(preset, PresetStrengthPercent / 100d);
        NotifyPresetPreview(); _ = DebouncedRenderAsync();
    }

    private void UpdatePresetPreview()
    {
        if (_presetPreviewNode is not { } node) { PreviewSelectedPreset(); return; }
        _presetPreviewNode = node with { NumericParameters = new Dictionary<string, double>(node.NumericParameters) { ["preset_strength"] = PresetStrengthPercent / 100d } };
        _ = DebouncedRenderAsync();
    }

    private static ColorAdjustmentStackNode CreatePresetNode(AdobeXmpPreset preset, double strength)
    {
        var parameters = preset.NumericParameters.ToDictionary(item => item.Key, item => item.Value, StringComparer.OrdinalIgnoreCase);
        parameters["preset_strength"] = strength;
        return new(Guid.NewGuid(), ColorStudioNodeType.Preset, preset.Name, true, parameters);
    }

    private void CommitPresetPreview()
    {
        if (_presetPreviewNode is not { } node) return;
        ChangeStack(nodes => [.. nodes, node]); SelectedAdjustmentNode = node; Enabled = true;
    }

    public void CancelPresetPreview()
    {
        if (_presetPreviewNode is null) return;
        _presetPreviewNode = null; NotifyPresetPreview(); _ = RenderAsync();
    }
    private void NotifyPresetPreview()
    {
        OnPropertyChanged(nameof(IsPresetPreviewing));
        CommitPresetCommand?.RaiseCanExecuteChanged(); CancelPresetCommand?.RaiseCanExecuteChanged(); PreviewPresetCommand?.RaiseCanExecuteChanged();
    }
    public void HoldOriginal(bool held) { if (_originalHeld == held) return; _originalHeld = held; RaiseViewProperties(); }
    private void SetParameter(double value, Func<ReferenceLookParameters, ReferenceLookParameters> update, ref double fallback, string nodeKey)
    {
        if (!double.IsFinite(value)) throw new ArgumentException("参数必须为有限数值。");
        if (!CanEditLegacyReference()) return;
        value = Math.Clamp(value, 0, 100); fallback = value;
        if (SelectedLook is not null)
        {
            _selectedLook = SelectedLook with { Parameters = update(SelectedLook.Parameters), UpdatedAt = DateTimeOffset.UtcNow };
            OnPropertyChanged(nameof(SelectedLook)); OnPropertyChanged(nameof(CurrentLookText)); CopyParameters(_selectedLook.Parameters);
            OnPropertyChanged(nameof(HasSessionAdjustment)); OnPropertyChanged(nameof(SessionAdjustmentText)); SaveCurrentAdjustmentCommand.RaiseCanExecuteChanged(); RestoreSchemeCommand.RaiseCanExecuteChanged();
        }
        SetNodeNumeric(ColorStudioNodeType.ReferenceMatch, nodeKey, value);
        _ = DebouncedRenderAsync();
    }
    private async Task EnableAndRenderAsync()
    {
        // An explicit Apply owns the final render; older debounce work must not cancel it.
        _stoppedEditRevision = Volatile.Read(ref _scheduledEditRevision);
        Enabled = true;
        await RenderAsync();
    }
    private async Task ImportExternalReferenceAsync()
    {
        if (_dialogs is null) return; var path = _dialogs.ChooseFiles(StudioLocalizationService.Current["导入参考图（仅关联原位置）"], StudioLocalizationService.Current["图片"] + "|*.jpg;*.jpeg;*.png;*.tif;*.tiff;*.bmp", false).FirstOrDefault(); if (path is null) return;
        BeginBusy();
        try
        {
            StatusText = "正在分析参考图…"; var source = await _preview.AnalyzeExternalReferenceAsync(path, _lifetime.Token); var now = DateTimeOffset.UtcNow;
            var look = new ReferenceLook(Guid.NewGuid(), Path.GetFileNameWithoutExtension(path), _projectId, [source], new(), now, now, AlgorithmVersion: source.PixelStatistics is null ? 1 : 2);
            await _store.SaveAsync(look, token: _lifetime.Token); Looks.Insert(0, look); SelectedLook = look; StatusText = "参考图已安全关联；原文件未复制、未修改。";
        }
        catch (OperationCanceledException) { StatusText = "已停止；已恢复最后有效预览。"; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or FileFormatException)
        { StatusText = "参考图无法读取；现有色彩方案保持不变。"; }
        finally { EndBusy(); }
    }

    private void RefreshSourceChoices()
    {
        _refreshingLookChoices = true;
        try
        {
        SourceChoices.Clear(); IEnumerable<ReferenceLook> choices = Looks;
        if (SelectedSourceCategory.Kind == "Recent") choices = choices.OrderByDescending(item => item.UpdatedAt).Take(8);
        else if (SelectedSourceCategory.Kind is { } kind) choices = choices.Where(item => item.ReferenceSources.Any(source => string.Equals(source.Kind, kind, StringComparison.OrdinalIgnoreCase)));
        foreach (var choice in choices) SourceChoices.Add(choice);
        }
        finally { _refreshingLookChoices = false; }
    }

    private void RefreshReferenceSources()
    {
        ReferenceSources.Clear(); OnPropertyChanged(nameof(CurrentReferencePath)); if (SelectedLook is null) return;
        foreach (var source in SelectedLook.Normalize().ReferenceSources)
            ReferenceSources.Add(new(source, source.Weight * 100, UpdateReferenceWeightAsync));
        OnPropertyChanged(nameof(CurrentReferencePath));
        RaiseReferenceCommands();
    }

    private async Task UpdateReferenceWeightAsync(ReferenceSourceWeightViewModel edited, double percent)
    {
        if (!_allowReferenceManagement || !CanEditLegacyReference()) return;
        var look = SelectedLook; if (look is null) return; var sources = look.ReferenceSources.ToArray(); var index = Array.FindIndex(sources, item => item.ContentHash == edited.Source.ContentHash && item.SourcePath == edited.Source.SourcePath); if (index < 0) return;
        // Slider values are percentages; the persisted model stores relative 0..1
        // weights. Normalize only after converting to the same unit as its peers.
        sources[index] = sources[index] with { Weight = Math.Clamp(percent / 100d, .001, 1d) }; await SaveReferencesAsync(look, sources);
    }

    private async Task UpdateReferencesAsync(ReferenceSourceWeightViewModel? edited, ReferenceEdit edit)
    {
        if (!_allowReferenceManagement || !CanEditLegacyReference()) return;
        var look = SelectedLook; if (look is null || edited is null) return; var sources = look.ReferenceSources.ToList(); var index = sources.FindIndex(item => item.ContentHash == edited.Source.ContentHash && item.SourcePath == edited.Source.SourcePath); if (index < 0) return;
        if (edit == ReferenceEdit.Remove && sources.Count > 1) sources.RemoveAt(index);
        else if (edit == ReferenceEdit.Up && index > 0) (sources[index - 1], sources[index]) = (sources[index], sources[index - 1]);
        else if (edit == ReferenceEdit.Down && index < sources.Count - 1) (sources[index + 1], sources[index]) = (sources[index], sources[index + 1]);
        else return;
        await SaveReferencesAsync(look, sources);
    }

    private async Task SaveReferencesAsync(ReferenceLook look, IReadOnlyList<ReferenceLookSource> sources)
    {
        if (!CanEditLegacyReference()) return;
        var updated = (look with { ReferenceSources = sources, UpdatedAt = DateTimeOffset.UtcNow }).Normalize();
        try { await _store.SaveAsync(updated, token: _lifetime.Token); }
        catch (OperationCanceledException) { return; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { HasError = true; StatusText = "参考调整未能保存；原方案已保留，请检查存储位置后重试。"; RefreshReferenceSources(); return; }
        var index = Looks.IndexOf(look); if (index >= 0) Looks[index] = updated; _persistedLook = updated; _selectedLook = updated; OnPropertyChanged(nameof(SelectedLook)); OnPropertyChanged(nameof(HasSessionAdjustment)); OnPropertyChanged(nameof(SessionAdjustmentText)); RefreshReferenceSources(); await DebouncedRenderAsync();
    }
    private async Task SaveCurrentAdjustmentAsync()
    {
        if (_selectedLook is null || _dialogs is not IReferenceAdjustmentDialogService picker) return;
        var choice = picker.ChooseReferenceAdjustmentSave(_persistedLook?.Name ?? _selectedLook.Name); if (choice is null) return;
        var now = DateTimeOffset.UtcNow;
        var updated = (choice.UpdateExisting ? _selectedLook with { Name = choice.Name, UpdatedAt = now } : _selectedLook with { ReferenceLookId = Guid.NewGuid(), Name = choice.Name, CreatedAt = now, UpdatedAt = now }).Normalize();
        await _store.SaveAsync(updated, choice.SetProjectDefault, _lifetime.Token);
        if (choice.UpdateExisting) { var index = Looks.IndexOf(_persistedLook ?? _selectedLook); if (index >= 0) Looks[index] = updated; }
        else Looks.Insert(0, updated);
        _persistedLook = updated; _selectedLook = updated; CopyParameters(updated.Parameters);
        StatusText = choice.UpdateExisting ? "当前色彩方案已按确认更新。" : "当前调整已另存为新色彩方案。"; OnPropertyChanged(nameof(SelectedLook)); OnPropertyChanged(nameof(CurrentLookText)); OnPropertyChanged(nameof(HasSessionAdjustment)); OnPropertyChanged(nameof(SessionAdjustmentText)); SaveCurrentAdjustmentCommand.RaiseCanExecuteChanged(); RestoreSchemeCommand.RaiseCanExecuteChanged();
    }
    private void RestoreScheme()
    {
        if (!CanReplaceLegacyScheme()) return;
        if (_persistedLook is not null) { _selectedLook = _persistedLook; CopyParameters(_persistedLook.Parameters); CopyFilm(_persistedLook.Film ?? new()); OnPropertyChanged(nameof(SelectedLook)); }
        if (_persistedStack is not null) AdjustmentStack = _persistedStack.DeepClone();
        OnPropertyChanged(nameof(HasSessionAdjustment)); OnPropertyChanged(nameof(SessionAdjustmentText)); SaveCurrentAdjustmentCommand.RaiseCanExecuteChanged(); RestoreSchemeCommand.RaiseCanExecuteChanged(); _ = DebouncedRenderAsync();
    }
    private void RaiseReferenceCommands() { RemoveReferenceCommand.RaiseCanExecuteChanged(); MoveReferenceUpCommand.RaiseCanExecuteChanged(); MoveReferenceDownCommand.RaiseCanExecuteChanged(); }
    private async Task ExportCubeAsync()
    {
        var source = _source; var look = SelectedLook; if (source is null || look is null || _dialogs is null) return;
        var safeName = string.Concat(look.Name.Select(character => Path.GetInvalidFileNameChars().Contains(character) ? '_' : character));
        var path = _dialogs.ChooseSaveFile(StudioLocalizationService.Current["导出 3D LUT"], "Cube LUT|*.cube", ".cube", $"{safeName}_65.cube"); if (path is null) return;
        BeginBusy();
        try
        {
            StatusText = "正在生成 65³ 3D LUT…"; var lut = await _preview.BuildExportLutAsync(source, look, _lifetime.Token);
            await ReferenceCubeLutBuilder.ExportAsync(lut, path, look.Name, _lifetime.Token); StatusText = "3D LUT 已独立导出；源照片和色彩方案未修改。";
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        { StatusText = "3D LUT 导出失败；源照片和色彩方案未修改。"; }
        finally { EndBusy(); }
    }
    private void CopyParameters(ReferenceLookParameters value)
    { _match=value.MatchStrength;_tone=value.ToneStrength;_color=value.ColorStrength;_contrast=value.ContrastStrength;_saturation=value.SaturationStrength;_skin=value.SkinProtection;_highlight=value.HighlightProtection;_neutral=value.NeutralProtection;_keepOriginalTone=value.KeepOriginalTone; foreach(var name in new[]{nameof(MatchStrength),nameof(ToneStrength),nameof(ColorStrength),nameof(ContrastStrength),nameof(SaturationStrength),nameof(SkinProtection),nameof(HighlightProtection),nameof(NeutralProtection),nameof(KeepOriginalTone)})OnPropertyChanged(name); }
    private Task DebouncedRenderAsync()
    {
        Interlocked.Increment(ref _scheduledEditRevision);
        // During a pointer transaction serial proxy frames are useful even if
        // another movement has been queued; no newer frame can be overwritten.
        // Discrete edits and high-quality work invalidate/cancel immediately.
        if (_editTransactionBefore is null || State == ProcessingState.RenderingHighQuality)
        { Interlocked.Increment(ref _revision); _render?.Cancel(); }
        RetireBrushRefinedFrame();
        if (_exposureDragStartRevision is not null) _interactiveDelayWake?.TrySetResult();
        // One serial, latest-input pump. Restarting a debounce on every mouse
        // movement starved preview during a continuous curve/slider gesture.
        // Coalesce pending edits while a proxy frame is computing; do not
        // launch a worker for each event or let old workers publish out of order.
        return _interactivePump is { IsCompleted: false } ? _interactivePump :
            _interactivePump = PumpInteractiveEditsAsync();
    }
    private async Task PumpInteractiveEditsAsync()
    {
        Interlocked.Increment(ref _pendingDebounceWork);
        try
        {
            // Yield once so the input handler finishes updating the selected tool and bindings.
            await Task.Yield();
            // A held exposure thumb needs the latest completed proxy. Release skips the
            // quiet-period delay and goes directly to the latest refined recipe.
            long proxyRevision = 0;
            while (!_lifetime.IsCancellationRequested)
            {
                var request = Volatile.Read(ref _scheduledEditRevision);
                if (request <= _stoppedEditRevision) return;
                if (_exposureDragStartRevision is null && request == _exposureReleaseRevision)
                {
                    await RenderAsync(interactive: false);
                    if (request == Volatile.Read(ref _scheduledEditRevision)) return;
                    continue;
                }
                if (_exposureDragStartRevision is not null)
                {
                    if (request != proxyRevision)
                    {
                        proxyRevision = request;
                        await RenderAsync(interactive: true);
                        continue;
                    }
                    await WaitForInteractiveEditAsync();
                    continue;
                }
                await WaitForInteractiveEditAsync(80);
                if (_exposureDragStartRevision is not null || _exposureReleaseRevision == Volatile.Read(ref _scheduledEditRevision)) continue;
                request = Volatile.Read(ref _scheduledEditRevision);
                if (request <= _stoppedEditRevision) return;
                proxyRevision = request;
                await RenderAsync(interactive: true);
                if (request <= _stoppedEditRevision) return;
                if (_exposureDragStartRevision is not null || request != Volatile.Read(ref _scheduledEditRevision)) continue;
                await WaitForInteractiveEditAsync(300);
                if (request <= _stoppedEditRevision) return;
                if (_exposureDragStartRevision is not null || request != Volatile.Read(ref _scheduledEditRevision)) continue;
                await RenderAsync(interactive: false);
                if (request == Volatile.Read(ref _scheduledEditRevision)) return;
            }
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested) { }
        finally { Interlocked.Decrement(ref _pendingDebounceWork); OnPropertyChanged(nameof(IsSettled)); }
    }
    private async Task WaitForInteractiveEditAsync(int milliseconds = Timeout.Infinite)
    {
        var wake = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _interactiveDelayWake = wake;
        try
        {
            if (milliseconds == Timeout.Infinite) await wake.Task.WaitAsync(_lifetime.Token);
            else await Task.WhenAny(wake.Task, Task.Delay(milliseconds, _lifetime.Token));
        }
        finally { _interactiveDelayWake = null; }
    }

    private async Task RenderAsync(CancellationToken outer = default, bool interactive = false)
    {
        if(IndependentRawMode)return;
        var source = interactive ? _interactiveSource ?? _source : _source; var look = SelectedLook; var asset = _assetId;
        var frameStarted = PreviewEvidenceEnabled ? System.Diagnostics.Stopwatch.GetTimestamp() : 0;
        var frameInputRevision = Volatile.Read(ref _scheduledEditRevision);
        var recipe = AdjustmentStack;
        var stack = recipe.Nodes.Count > 0 ? recipe.DeepClone() : recipe;
        if (_presetPreviewNode is { } presetPreview){if(stack.Graph is not null){_presetPreviewNode=null;NotifyPresetPreview();StatusText="图路由不使用旧预设临时追加路径；原图路由保留。";}else stack = stack with { Nodes = [.. stack.Nodes, presetPreview] };}
        var film = FilmSettings with { };
        var frameRecipe = PreviewEvidenceEnabled ? System.Text.Json.JsonSerializer.Serialize(new { stack, look, film, MatchEngine }) : null;
        _render?.Cancel();
        var revision = Interlocked.Increment(ref _revision);
        var brushInput = CaptureBrushRenderInput(revision, interactive, source, recipe, look, film);
        RetireBrushRefinedFrame();
        if (!Enabled || source is null || (look is null && stack.Nodes.Count == 0)) { Interlocked.Exchange(ref _busyRenderRevision, 0); State = ProcessingState.Idle; MatchedImage = null; StatusText = !Enabled ? "现场监看仿色未开启。" : source is null ? "请选择待调色照片。" : "请添加参考图片或选择色彩方案。"; RaiseViewProperties(); return; }
        // Reference bitmap identity plus the complete frozen processing inputs prevents stale reuse.
        // Custom postprocessors and mutable/high-precision masters are deliberately not cached here.
        var cacheKey = PostProcessor is null && !IsMatchV4Beta
            ? System.Text.Json.JsonSerializer.Serialize(new
            {
                look, stack, film, MatchEngine,
                RawGeneration = _frozenRawMaster?.DecodeGenerationId,
                RawWidth = RawRenderInput(interactive)?.Width,
                References = look?.ReferenceSources.Select(reference => new
                {
                    reference.SourcePath,
                    Modified = string.IsNullOrWhiteSpace(reference.SourcePath) ? 0 : File.GetLastWriteTimeUtc(reference.SourcePath).Ticks
                }).ToArray()
            }) : null;
        // RAW display resolution is presentation state. Stable proxy identity plus the
        // existing generation, input width and frozen recipe identify the pixel result.
        // Never retain full original display bitmaps as cache identity-only objects.
        var cacheSource = _rawPreviewMaster is not null ? _rawProxySource ?? source : source;
        var cached = cacheKey is null ? default : _previewCache.FirstOrDefault(item => ReferenceEquals(item.Source, cacheSource) && item.Key == cacheKey);
        if (cached.Result is not null)
        {
            Interlocked.Exchange(ref _busyRenderRevision, 0);
            RecordPreviewPublication(cached.Result, stack, revision, frameInputRevision, asset, interactive, frameStarted, true, serializedRecipe: frameRecipe);
            MatchedImage = cached.Result; PublishBrushRefinedFrame(brushInput, cached.Result, outer);
            HasError = false; State = ProcessingState.Idle; StatusText = "预览已就绪。"; RaiseViewProperties(); return;
        }
        _render?.Dispose(); _render = CancellationTokenSource.CreateLinkedTokenSource(outer, _lifetime.Token);
        var renderToken = _render.Token;
        LastRenderFailure = null;
        HasError = false; StatusText = interactive ? "正在生成快速预览…" : "正在生成高质量预览…";
        Interlocked.Exchange(ref _busyRenderRevision, revision);
        State = interactive ? ProcessingState.RenderingPreview : ProcessingState.RenderingHighQuality;
        var previousFrame = MatchedImage;
        try
        {
            BitmapSource image;
            if (IsMatchV4Beta && (_frozenRawMaster is null || _matchV4Executor is null))
                throw new NotSupportedException("V4 Beta 需要可用的 RAW 高精度源与执行器。");
            if (IsMatchV4Beta && _frozenRawMaster is { } frozen && _matchV4Executor is not null)
            {
                if (!SupportsExperimentalV4Stack(stack, film)) throw new NotSupportedException("V4 Beta 尚不支持完整调整栈，请切换稳定 V3 引擎。");
                var input = RawRenderInput(interactive) ?? frozen.Image;
                var effectiveLook = ResolveExperimentalV4Look(look, stack);
                if (effectiveLook is null) image = RawDisplayBitmapAdapter.ToBitmap(input.ToVisualRgb24());
                else
                {
                    var session = await EnsureMatchV4SessionAsync(frozen, effectiveLook, renderToken);
                    var result = await Task.Run(() => session.PreviewAsync(input, effectiveLook.Parameters.MatchStrength / 100d, effectiveLook.Parameters.KeepOriginalTone, MatchV4ExecutionMode, renderToken), renderToken);
                    using var matchedPixels = result.Pixels;
                    image = RawDisplayBitmapAdapter.ToBitmap(matchedPixels.ToVisualRgb24());
                }
            }
            else if (_rawPreviewMaster is { } raw)
            {
                // The proxy remains float RGB. Both preview and export consume this same frozen look/stack contract.
                var input = RawRenderInput(interactive) ?? raw;
                image = await Task.Run(() =>
                {
                    var pipeline = new RawMatchTiff16ProductPipeline(new RAWSelectionAssistant.Core.Services.RawToJpeg.LibRawDecoder());
                    var result = pipeline.Render(input, look, stack, token: renderToken, film: film);
                    using var processingPixels = result.ProcessingPixels;
                    renderToken.ThrowIfCancellationRequested();
                    return RawDisplayBitmapAdapter.ToBitmap(result.Pixels);
                }, renderToken);
            }
            else if (stack.Nodes.Count > 0)
            {
                StatusText = "正在应用调整节点…";
                image = await Task.Run(() => ColorStudioBitmapRenderer.Render(source, stack, look, renderToken), renderToken);
            }
            else
            {
                var rendered = await _preview.RenderWithResultAsync(source, look!, renderToken); image = rendered.Image;
                if (film.Enabled) { StatusText = "正在应用胶片质感…"; image = await _preview.ApplyFilmAsync(image, film, renderToken); }
            }
            if (PostProcessor is not null) image = await PostProcessor(image, renderToken);
            if (revision != Volatile.Read(ref _revision) || asset != _assetId) return;
            if (cacheKey is not null)
            {
                _previewCache.AddFirst((cacheSource, cacheKey, image));
                var frameBudget = _rawPreviewMaster is null ? 128L * 1024 * 1024 : 256L * 1024 * 1024;
                while (_previewCache.Count > 4 || (_previewCache.Count > 1 && _previewCache.Sum(item => ((long)item.Result.PixelWidth * item.Result.Format.BitsPerPixel + 7) / 8 * item.Result.PixelHeight) > frameBudget))
                    _previewCache.RemoveLast();
            }
            if (ColorStudioAcceptanceFixture.NativeObserverRequested)
            {
                NativeRenderedOrder = stack.Nodes.Select(node => node.Name).ToArray();
                NativeRenderedNodeIds = stack.Nodes.Select(node => node.Id).ToArray();
            }
            RecordPreviewPublication(image, stack, revision, frameInputRevision, asset, interactive, frameStarted, false, serializedRecipe: frameRecipe);
            MatchedImage = image; PublishBrushRefinedFrame(brushInput, image, renderToken);
            StatusText = "现场监看仿色已更新；RAW/JPEG 源文件未修改。"; RaiseViewProperties();
        }
        catch (OperationCanceledException) { if (revision == Volatile.Read(ref _revision)) { State = ProcessingState.Cancelled; StatusText = "已停止处理。"; } }
        catch (NotSupportedException) { if (revision == Volatile.Read(ref _revision)) { State = ProcessingState.Failed; HasError = true; MatchedImage = previousFrame; StatusText = IsMatchV4Beta && !SupportsExperimentalV4Stack(stack, film) ? "V4 Beta 尚不支持完整调整栈，请切换稳定 V3 引擎；已保留上一张有效预览。" : "当前 V4 Beta 需要可用的高精度源与参考图；已保留上一张有效预览。"; RaiseViewProperties(); } }
        catch (Exception error) { if (revision == Volatile.Read(ref _revision)) { LastRenderFailure = error; State = ProcessingState.Failed; HasError = true; MatchedImage = previousFrame; StatusText = "处理失败，请重试。已保留上一张有效预览。"; RaiseViewProperties(); } }
        finally
        {
            // Retired renders may finish after the current image. Only the current job
            // owns its processing indicator; imports/exports retain their own busy count.
            if (Interlocked.CompareExchange(ref _busyRenderRevision, 0, revision) == revision && _busyOperations == 0)
            {
                if (State == ProcessingState.Cancelling) { State = ProcessingState.Cancelled; StatusText = "已停止处理。"; }
                else if (State is not ProcessingState.Failed and not ProcessingState.Cancelled) State = ProcessingState.Idle;
                OnPropertyChanged(nameof(IsBusy)); OnPropertyChanged(nameof(IsSettled));
            }
        }
    }
    private static BitmapSource CreateInteractiveProxy(BitmapSource source, int maximumEdge)
    {
        var edge = Math.Max(source.PixelWidth, source.PixelHeight); if (edge <= maximumEdge) return source;
        var scale = maximumEdge / (double)edge; var transformed = new TransformedBitmap(source, new System.Windows.Media.ScaleTransform(scale, scale)); transformed.Freeze(); return transformed;
    }

    public void SetFrozenRawMaster(FrozenRawMaster? master)
    {
        if (ReferenceEquals(_frozenRawMaster, master)) return;
        _frozenRawMaster = master; _rawProxySource = null; _matchV4Session = null; _matchV4SessionKey = null;
    }

    public async Task<TiffExportResult> ExportRawV4Async(FrozenRawMaster master, string destination, ReferenceLook? look,
        CancellationToken token = default, MatchV4ExecutionMode? frozenExecutionMode = null)
    {
        if (_matchV4Executor is null || look is null) throw new NotSupportedException("Match v4 product executor is not available.");
        var session = await EnsureMatchV4SessionAsync(master, look, token, frozenExecutionMode).ConfigureAwait(false);
        var result = await session.ExportTiff16Async(destination, look.Parameters.MatchStrength / 100d,
            look.Parameters.KeepOriginalTone, frozenExecutionMode ?? MatchV4ExecutionMode, token, StudioQuickExport.SrgbProfileBytes()).ConfigureAwait(false);
        return result.Export;
    }

    internal async Task<BitmapSource> RenderFrozenV4ThumbnailAsync(FrozenRawMaster master, ReferenceLook? look, MatchV4ExecutionMode mode, CancellationToken token)
    {
        var input = new RawMatchTiff16ProductPipeline(new RAWSelectionAssistant.Core.Services.RawToJpeg.LibRawDecoder()).PreviewMaster(master.Image, 320, token);
        if (look is null) return RawDisplayBitmapAdapter.ToBitmap(input.ToVisualRgb24());
        if (_matchV4Executor is null) throw new NotSupportedException("V4 执行器不可用。");
        var session = await EnsureMatchV4SessionAsync(master, look, token, mode);
        var result = await Task.Run(() => session.PreviewAsync(input, look.Parameters.MatchStrength / 100d, look.Parameters.KeepOriginalTone, mode, token), token);
        using var matchedPixels = result.Pixels;
        return RawDisplayBitmapAdapter.ToBitmap(matchedPixels.ToVisualRgb24());
    }
    private async Task<MatchV4ProductSession> EnsureMatchV4SessionAsync(FrozenRawMaster master, ReferenceLook? look, CancellationToken token, MatchV4ExecutionMode? frozenExecutionMode = null)
    {
        if (_matchV4Executor is null || look is null || look.ReferenceSources.Count != 1)
            throw new NotSupportedException("V4 requires a product reference image.");
        var reference = look.Normalize().ReferenceSources.FirstOrDefault(item => File.Exists(item.SourcePath));
        if (reference is null) throw new NotSupportedException("V4 reference image is offline.");
        var key = $"{master.DecodeGenerationId:N}|{look.ReferenceLookId:N}|{reference.ContentHash}|{look.Parameters.SkinProtection:R}|{look.Parameters.HighlightProtection:R}|{look.Parameters.NeutralProtection:R}|{frozenExecutionMode ?? MatchV4ExecutionMode}";
        if (_matchV4Session is not null && string.Equals(_matchV4SessionKey, key, StringComparison.Ordinal)) return _matchV4Session;
        var referenceBuffer = await LoadHighPrecisionReferenceAsync(reference.SourcePath, token).ConfigureAwait(false);
        var settings = new ReferenceMatchV4Settings(MaximumRepresentativeSamples: 256, SinkhornIterations: 24)
        {
            SkinProtection = look.Parameters.SkinProtection / 100d,
            HighlightProtection = look.Parameters.HighlightProtection / 100d,
            NeutralProtection = look.Parameters.NeutralProtection / 100d,
            ComputeQuality = ReferenceMatchV4ComputeQuality.Auto
        };
        var session = await Task.Run(() => _matchV4Executor.CreateSession(master, referenceBuffer, reference.ContentHash,
            settings, frozenExecutionMode ?? MatchV4ExecutionMode, token), token);
        _matchV4Session = session; _matchV4SessionKey = key;
        return session;
    }

    private static async Task<HighBitDepthImageBuffer> LoadHighPrecisionReferenceAsync(string path, CancellationToken token)
    {
        if (RawMatchTiff16ProductPipeline.IsRaw(path))
            return await new RawMatchTiff16ProductPipeline(new RAWSelectionAssistant.Core.Services.RawToJpeg.LibRawDecoder()).DecodeMasterAsync(path, token).ConfigureAwait(false);
        var bitmap = await Task.Run(() =>
        {
            return StudioQuickExport.Load(path);
        }, token).ConfigureAwait(false);
        var converted = new FormatConvertedBitmap(bitmap, PixelFormats.Bgra32, null, 0); converted.Freeze();
        var bytes = new byte[converted.PixelWidth * converted.PixelHeight * 4]; converted.CopyPixels(bytes, converted.PixelWidth * 4, 0);
        var rgb = new float[converted.PixelWidth * converted.PixelHeight * 3];
        for (var i = 0; i < converted.PixelWidth * converted.PixelHeight; i++) { rgb[i * 3] = bytes[i * 4 + 2] / 255f; rgb[i * 3 + 1] = bytes[i * 4 + 1] / 255f; rgb[i * 3 + 2] = bytes[i * 4] / 255f; }
        return new HighBitDepthImageBuffer(converted.PixelWidth, converted.PixelHeight, rgb, "8", "sRGB");
    }
    private void SetFilm(PixelTartFilmSettings value)
    {
        if(!_syncingStack&&(ReadOnlyTarget||AdjustmentStack.Nodes.Any(n=>n.Type==ColorStudioNodeType.Film&&n.IsLocked))){StatusText="当前原始变体或胶片节点已锁定。";return;}
        if (!_syncingStack) value = value with { SpatialVersion = 2 };
        value.Validate();
        if (!_syncingStack)
            ChangeStack(nodes => nodes.Any(node => node.Type == ColorStudioNodeType.Film)
                ? nodes.Select(node => node.Type == ColorStudioNodeType.Film ? node with { FilmSettings = value, Enabled = value.Enabled } : node).ToArray()
                : [.. nodes, new ColorAdjustmentStackNode(Guid.NewGuid(), ColorStudioNodeType.Film, "胶片", Enabled: value.Enabled, FilmSettings: value)], render: false);
        FilmSettings = value;
        if (value.Enabled) Enabled = true;
        if (_selectedLook is not null) _selectedLook = _selectedLook with { Film = value, UpdatedAt = DateTimeOffset.UtcNow };
        foreach (var name in new[] { nameof(FilmEnabled), nameof(FilmProfileId), nameof(FilmProfileAmount), nameof(FilmGrainAmount), nameof(FilmGrainSize), nameof(FilmHalationAmount), nameof(FilmBloomAmount), nameof(FilmVignetteAmount), nameof(FilmSurfaceAmount), nameof(FilmTextureId), nameof(FilmTextureAmount), nameof(FilmSeed), nameof(HasSessionAdjustment), nameof(SessionAdjustmentText) }) OnPropertyChanged(name);
        SaveCurrentAdjustmentCommand.RaiseCanExecuteChanged(); RestoreSchemeCommand.RaiseCanExecuteChanged();
        _ = DebouncedRenderAsync();
    }
    private void CopyFilm(PixelTartFilmSettings value)
    {
        FilmSettings = value;
        foreach (var name in new[] { nameof(FilmEnabled), nameof(FilmProfileId), nameof(FilmProfileAmount), nameof(FilmGrainAmount), nameof(FilmGrainSize), nameof(FilmHalationAmount), nameof(FilmBloomAmount), nameof(FilmVignetteAmount), nameof(FilmSurfaceAmount), nameof(FilmTextureId), nameof(FilmTextureAmount), nameof(FilmSeed) }) OnPropertyChanged(name);
    }
    private void RaiseViewProperties(){foreach(var name in new[]{nameof(ShowOriginal),nameof(ShowMatched),nameof(ShowSplit),nameof(ShowSideBySide),nameof(EffectiveViewMode)})OnPropertyChanged(name);}
    internal void SetXmpImportSummary(int imported, int requested)
    {
        _xmpImportCounts = (imported, requested); StatusText = "XmpImportSummary";
        OnPropertyChanged(nameof(StatusText));
    }
    private void OnLanguageChanged(object? sender, PropertyChangedEventArgs args) => OnPropertyChanged(nameof(StatusText));
    public void Dispose(){PropertyChangedEventManager.RemoveHandler(StudioLocalizationService.Current, OnLanguageChanged, nameof(StudioLocalizationService.Language));Interlocked.Increment(ref _revision);_brushRefinedFrame=null;_lifetime.Cancel();_lifetime.Dispose();_render?.Cancel();_render?.Dispose();_previewCache.Clear();ClearInteractiveSources();_source=null;_interactiveSource=null;_rawProxySource=null;_rawPreviewMaster=null;_interactiveRawMaster=null;_frozenRawMaster=null;_fullRawDisplay=null;_matchV4Session=null;MatchedImage=null;ClearIndependentDetail();}
}

public sealed record ReferenceSourceCategory(string Label, string? Kind);
public sealed class ReferenceSourceWeightViewModel : ObservableObject
{
    private readonly Func<ReferenceSourceWeightViewModel, double, Task> _changed; private double _weightPercent;
    public ReferenceSourceWeightViewModel(ReferenceLookSource source, double weightPercent, Func<ReferenceSourceWeightViewModel, double, Task> changed) { Source=source;_weightPercent=weightPercent;_changed=changed; }
    public ReferenceLookSource Source { get; } public string Name => Source.Name; public string SourceLabel => Source.Kind switch { "Board"=>"灵感板", "Canvas"=>"自由画布", "External"=>"外部参考图", _=>"素材库" };
    public string AvailabilityText => string.IsNullOrWhiteSpace(Source.SourcePath) ? "使用已保存的参考分析" : File.Exists(Source.SourcePath) ? "参考文件可用" : "参考文件离线 · 使用已保存分析";
    public Task WeightUpdateTask { get; private set; } = Task.CompletedTask;
    public double WeightPercent { get=>_weightPercent; set { var bounded=Math.Clamp(value,.1,100); if(SetProperty(ref _weightPercent,bounded)) WeightUpdateTask=_changed(this,bounded); } }
}
internal enum ReferenceEdit { Remove, Up, Down }
