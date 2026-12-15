using System.Collections.ObjectModel;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Win32;
using RAWSelectionAssistant.Core.Models;
using RAWSelectionAssistant.Core.Services;
using RAWSelectionAssistant.Core.Services.AssetLibrary;
using RAWSelectionAssistant.Core.Services.AssetLibrary.VisualAnalysis;
using RAWSelectionAssistant.Core.Services.AssetLibrary.Duplicates;
using RAWSelectionAssistant.Core.Services.Tasks;
using RAWSelectionAssistant.Core.Utilities;
using AssetLibraryPageResult = RAWSelectionAssistant.Core.Models.AssetLibraryPage;

namespace PixelTart.Modules.AssetLibrary;

public sealed partial class AssetLibraryViewModel : ObservableObject, IAsyncDisposable
{
    private const double MinimumCollectionPaneWidth = 360d;
    private const double PaneSplitterWidth = 6d;
    private readonly IAssetLibraryRepository _repository;
    private readonly AssetLibraryDatabase _database;
    private readonly IVisualAssetQueryService _visualQuery;
    private readonly IAssetVisualFeatureStore _featureStore;
    private readonly AssetVisualAnalysisService _visualAnalysis;
    private readonly AssetVisualAnalysisBatchProcessor _batchProcessor;
    private readonly TaskOperationBridge _taskOperationBridge;
    private readonly ILogService? _logService;
    private readonly bool _enablePreviewFeatures;
    private readonly IAssetLibraryLoadStateController? _loadStateController;
    private readonly Func<Guid, Task>? _openCalendarBooking;
    private readonly IInspirationTrayService _inspirationTray;
    private readonly IAssetPreviewProvider _previewProvider;
    private readonly string _databasePath;
    private readonly string _productDatabasePath;
    private readonly string _onlineSelectionWorkspaceFile;
    private readonly string _inspirationTrayDatabasePath;
    private readonly AssetVisualAnalysisSelectionCoordinator _analysisCoordinator = new();
    private readonly PreviewImportDiagnosticsWriter _importDiagnostics;
    private readonly SemaphoreSlim _initializationGate = new(1, 1);
    private readonly CancellationTokenSource _lifetimeCancellation = new();
    private readonly object _loadMoreSync = new();
    private readonly object _p3OperationSync = new();
    private readonly object _disposeSync = new();
    private readonly HashSet<Task> _p3Operations = [];
    private Task? _disposeTask;
    private CancellationTokenSource? _analysisCancellation;
    private CancellationTokenSource? _queryCancellation;
    private CancellationTokenSource? _loadMoreCancellation;
    private CancellationTokenSource? _batchCancellation;
    private long _queryGeneration;
    private long _loadMoreGeneration;
    private long _analysisGeneration;
    private DispatcherTimer? _searchDebounce;
    private long _searchDebounceGeneration;
    private DispatcherTimer? _colorFilterDebounce;
    private long _colorFilterDebounceGeneration;
    private bool _updatingColorPicker;
    private string _searchText = string.Empty;
    private string _status = "正在准备素材库";
    private string _tagInput = string.Empty;
    private string _folderSearch = string.Empty;
    private string _newFolderName = string.Empty;
    private string _smartFolderName = "精选参考";
    private string _smartRuleValue = "4";
    private string _smartTagValue = "人体";
    private string _smartToneKey = nameof(ToneKeyTendency.Low);
    private string _smartAverageSaturationMaximum = ".30";
    private string _smartDominantHueRange = "80..150";
    private string _smartDominantColor = "";
    private string _smartAnalysisStatus = "Analyzed";
    private string? _nextCursor;
    private AssetItem? _selectedAsset;
    private AssetFolder? _selectedFolder;
    private AssetTag? _selectedTag;
    private SmartFolder? _selectedSmartFolder;
    private AssetVisualAnalysisResult? _analysis;
    private bool _isAnalyzing;
    private int _paletteSize = 5;
    private double _thumbnailWidth = 180;
    private IReadOnlyList<Guid> _lastFolderIds = [];
    private VisualAssetFilter? _visualFilter;
    private VisualResultMode _visualResultMode;
    private bool _isBatchAnalyzing;
    private string _batchStatus = string.Empty;
    private string _batchScope = nameof(VisualBatchScope.Current);
    private string _minimumRatingFilterText = string.Empty;
    private string _addedFromFilterText = string.Empty;
    private string _addedToFilterText = string.Empty;
    private string _visualModeLabel = string.Empty;
    private AssetVisualFeatureSummary? _selectedFeatures;
    private VisualSimilarityQuery? _similarityQuery;
    private VisualAssetQuery? _colorQuery;
    private string _targetColor = "#D75A45";
    private double _colorTolerance = 20;
    private double _colorHue = 9;
    private double _colorSaturation = .68;
    private double _colorBrightness = .84;
    private double _minimumVisualValue;
    private double _maximumVisualValue = 1;
    private readonly ObservableCollection<VisualAssetFilter> _visualFilterStack = [];
    private readonly Dictionary<Guid, AssetVisualMatchView> _visualMatchByAsset = [];
    private readonly AssetLibraryWorkspaceSettings _workspaceSettings;
    private bool _isLoading = true;
    private bool _isLoadingMore;
    private bool _isReady;
    private string _loadErrorMessage = string.Empty;
    private string _loadMoreErrorMessage = string.Empty;
    private double _viewportWidth = 1280d;
    private bool _isRestoringWorkspace;
    private int _loadAttempt;
    private string? _repositorySource;
    private string? _repositoryImplementation;
    private int? _repositorySchemaVersion;
    private int? _repositoryAssetCount;
    private string? _loadExceptionType;
    private string? _loadInjectionId;
    private int _disposeStarted;
    private int _p3ShutdownStarted;
    private int _p3RepositoryDisposeStarted;

    internal bool P3ShutdownStarted => Volatile.Read(ref _p3ShutdownStarted) != 0;
    internal int P3TrackedOperationCount { get { lock (_p3OperationSync) return _p3Operations.Count; } }
    public int P3PendingOperationCount => P3TrackedOperationCount;
    internal bool P3RepositoryDisposeStarted => Volatile.Read(ref _p3RepositoryDisposeStarted) != 0;

    internal Task RunTrackedP3OperationAsync(Func<Task> operation, Action? rejected = null)
    {
        ArgumentNullException.ThrowIfNull(operation);
        Task task;
        lock (_p3OperationSync)
        {
            if (Volatile.Read(ref _p3ShutdownStarted) != 0)
            {
                rejected?.Invoke();
                return Task.CompletedTask;
            }
            task = operation();
            _p3Operations.Add(task);
        }
        return ObserveP3OperationAsync(task);
    }

    private async Task ObserveP3OperationAsync(Task task)
    {
        try { await task; }
        finally { lock (_p3OperationSync) _p3Operations.Remove(task); }
    }

    private async Task DrainP3OperationsAsync()
    {
        Task[] pending;
        lock (_p3OperationSync)
        {
            Volatile.Write(ref _p3ShutdownStarted, 1);
            pending = _p3Operations.ToArray();
        }
        if (pending.Length == 0) return;
        try { await Task.WhenAll(pending); }
        catch (OperationCanceledException) when (_lifetimeCancellation.IsCancellationRequested) { }
    }

    public AssetLibraryViewModel(
        string databasePath,
        TaskOperationBridge taskOperationBridge,
        IReadOnlyList<AssetLibraryModuleDiagnostic>? moduleDiagnostics = null,
        bool enablePreviewFeatures = false,
        AssetLibraryWorkspaceSettings? workspaceSettings = null,
        ILogService? logService = null,
        IAssetLibraryLoadStateController? loadStateController = null,
        Func<Guid, Task>? openCalendarBooking = null,
        string? productDatabasePath = null,
        string? onlineSelectionWorkspaceFile = null,
        string? inspirationTrayDatabasePath = null,
        IAssetPreviewProvider? previewProvider = null)
    {
        _database = new AssetLibraryDatabase(databasePath);
        _databasePath = _database.DatabasePath;
        _productDatabasePath = productDatabasePath ?? AppDataPaths.DatabaseFile;
        _onlineSelectionWorkspaceFile = onlineSelectionWorkspaceFile ?? AppDataPaths.OnlineSelectionWorkspaceFile;
        _inspirationTrayDatabasePath = inspirationTrayDatabasePath ?? Path.Combine(AppDataPaths.Root, "InspirationTray", "tray.sqlite");
        _inspirationTray = new SqliteInspirationTrayService(_inspirationTrayDatabasePath);
        _previewProvider = previewProvider ?? AsyncThumbnail.Provider as IAssetPreviewProvider ?? new WpfAssetThumbnailProvider();
        _taskOperationBridge = taskOperationBridge ?? throw new ArgumentNullException(nameof(taskOperationBridge));
        _loadStateController = loadStateController;
        _enablePreviewFeatures = enablePreviewFeatures && loadStateController?.DisablePreviewFixtures != true;
        _logService = logService;
        _openCalendarBooking = openCalendarBooking;
        _workspaceSettings = workspaceSettings ?? new AssetLibraryWorkspaceSettings();
        if (_workspaceSettings.SelectedAssetId is Guid legacySelectedAssetId &&
            (_workspaceSettings.SelectedAssetIds.Count != 1 || _workspaceSettings.SelectedAssetIds[0] != legacySelectedAssetId))
            _workspaceSettings.SelectedAssetIds = [legacySelectedAssetId];
        _workspaceSettings.Normalize();
        _thumbnailWidth = _workspaceSettings.ThumbnailWidth;
        ModuleDiagnostics = _enablePreviewFeatures ? moduleDiagnostics ?? [] : [];
        _importDiagnostics = new(Environment.GetEnvironmentVariable("PIXEL_TART_ASSET_LIBRARY_ACCEPTANCE_ROOT")
            ?? Environment.GetEnvironmentVariable("PIXEL_TART_ACCEPTANCE_ROOT"));
        _repository = new SqliteAssetLibraryRepository(_database);
        _featureStore = new SqliteAssetVisualAnalysisCache(_database);
        _visualAnalysis = new(_featureStore);
        _visualQuery = new SqliteVisualAssetQueryService(_database, _featureStore);
        _batchProcessor = new(_visualAnalysis, _featureStore);
        AssetCards.CollectionChanged += (_, _) => _importDiagnostics.RecordCollectionChanged();
        RefreshCommand = new(RefreshAsync, () => IsReady); RetryLoadCommand = new(RetryLoadAsync, () => !IsLoading); ImportCommand = new(ImportAsync, () => IsReady); LoadMoreCommand = new(LoadMoreAsync, () => CanLoadMore);
        NewFolderCommand = new(NewFolderAsync, () => IsReady); NewSubfolderCommand = new(NewSubfolderAsync, () => IsReady && SelectedFolder is not null); BatchFolderCommand = new(BatchFolderAsync, () => IsReady);
        NewTagCommand = new(NewTagAsync, () => IsReady); ApplyTagsCommand = new(ApplyTagsAsync, () => IsReady && SelectedAssets.Count > 0 && !string.IsNullOrWhiteSpace(TagInput));
        AddFolderCommand = new(AddFolderAsync, () => IsReady && SelectedAssets.Count > 0 && SelectedFolder is not null); UndoCommand = new(UndoAsync, () => IsReady && LastUndoToken is not null);
        SaveSmartFolderCommand = new(SaveSmartFolderAsync, () => IsReady && !IsSmartFolderEditorLoading); RelinkCommand = new(RelinkAsync, () => IsReady); RateCommand = new AsyncCommand<int>(value => RateSelectedAsync(value), _ => IsReady && SelectedAssets.Count > 0);
        VisualChipCommand = new AsyncCommand<string>(ApplyVisualChipAsync, _ => IsReady); ClearVisualModeCommand = new(ClearVisualModeAsync, () => IsReady && IsTemporaryVisualMode);
        FindSimilarCommand = new(FindSimilarAsync, () => IsReady && SelectedAssets.Count == 1 && SelectedFeatures?.State == AssetVisualFeatureState.Valid);
        AnalyzeSelectionCommand = new(AnalyzeSelectionCanonicalAsync, () => IsReady && SelectedAssets.Count == 1);
        AnalyzeVisibleCommand = new(AnalyzeVisibleAsync, () => IsReady && CanAnalyzeVisible());
        CancelBatchCommand = new(CancelBatchAsync, () => IsReady && IsBatchAnalyzing);
        SearchColorCommand = new(SearchColorAsync, () => IsReady && IsVisualQueryScopeSupported); SearchPaletteColorCommand = new(SearchPaletteColorAsync, _ => IsReady && IsVisualQueryScopeSupported); FindPaletteSimilarCommand = new(FindPaletteSimilarAsync, () => IsReady && SelectedAssets.Count == 1 && Analysis is not null && IsVisualQueryScopeSupported);
        ApplyAdvancedVisualFilterCommand = new(ApplyAdvancedVisualFilterAsync, () => IsReady); RemoveVisualChipCommand = new(RemoveVisualChipAsync, _ => IsReady);
        ToggleOrganizationPaneCommand = new(
            () => IsOrganizationPaneCollapsed = !IsOrganizationPaneCollapsed,
            () => IsOrganizationPaneVisible || IsOrganizationPaneCollapsed && CanShowOrganizationPaneWhenExpanded);
        ToggleInspectorPaneCommand = new(
            () => IsInspectorPaneCollapsed = !IsInspectorPaneCollapsed,
            () => !IsInspectorPinned);
        ToggleInspectorPinCommand = new(() => IsInspectorPinned = !IsInspectorPinned);
        InitializeP2Browser();
        InitializeP3QueryComposer();
        InitializeP3SmartFolderEditor();
        InitializeP3TagManager();
        InitializeInspirationTray();
        InitializeDuplicateFinder();
    }

    private async void OnSearchDebounceTick(DispatcherTimer timer, long generation)
    {
        timer.Stop();
        if (!ReferenceEquals(_searchDebounce, timer) || generation != Volatile.Read(ref _searchDebounceGeneration)) return;
        _searchDebounce = null;
        if (IsReady) await RefreshAsync();
    }

    private void StopSearchDebounce()
    {
        Interlocked.Increment(ref _searchDebounceGeneration);
        var timer = _searchDebounce;
        _searchDebounce = null;
        timer?.Stop();
    }

    private void StartSearchDebounce()
    {
        StopSearchDebounce();
        var generation = Volatile.Read(ref _searchDebounceGeneration);
        var timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(180) };
        timer.Tick += (_, _) => OnSearchDebounceTick(timer, generation);
        _searchDebounce = timer;
        timer.Start();
    }

    private void ScheduleColorSearch()
    {
        Interlocked.Increment(ref _colorFilterDebounceGeneration);
        _colorFilterDebounce?.Stop();
        _colorFilterDebounce = null;
        if (!IsReady || !IsVisualQueryScopeSupported || !TryParseRgb(TargetColor, out _)) return;
        var generation = Volatile.Read(ref _colorFilterDebounceGeneration);
        var timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(80) };
        timer.Tick += async (_, _) =>
        {
            timer.Stop();
            if (!ReferenceEquals(_colorFilterDebounce, timer) || generation != Volatile.Read(ref _colorFilterDebounceGeneration)) return;
            _colorFilterDebounce = null;
            await SearchColorAsync();
        };
        _colorFilterDebounce = timer;
        timer.Start();
    }

    private void StopColorSearchDebounce()
    {
        Interlocked.Increment(ref _colorFilterDebounceGeneration);
        _colorFilterDebounce?.Stop();
        _colorFilterDebounce = null;
    }

    private void UpdateTargetColorFromPicker()
    {
        if (_updatingColorPicker) return;
        var rgb = HsvToRgb(ColorHue, ColorSaturation, ColorBrightness);
        _updatingColorPicker = true;
        try { TargetColor = $"#{rgb.R:X2}{rgb.G:X2}{rgb.B:X2}"; }
        finally { _updatingColorPicker = false; }
        ScheduleColorSearch();
    }

    private void UpdatePickerFromRgb(VisualRgb24 rgb)
    {
        var (hue, saturation, brightness) = RgbToHsv(rgb);
        _updatingColorPicker = true;
        try
        {
            ColorHue = hue;
            ColorSaturation = saturation;
            ColorBrightness = brightness;
        }
        finally { _updatingColorPicker = false; }
    }

    private static VisualRgb24 HsvToRgb(double hue, double saturation, double value)
    {
        hue = hue >= 360 ? 0 : hue;
        var chroma = value * saturation;
        var x = chroma * (1 - Math.Abs(hue / 60 % 2 - 1));
        var m = value - chroma;
        var (r, g, b) = hue switch
        {
            < 60 => (chroma, x, 0d),
            < 120 => (x, chroma, 0d),
            < 180 => (0d, chroma, x),
            < 240 => (0d, x, chroma),
            < 300 => (x, 0d, chroma),
            _ => (chroma, 0d, x)
        };
        return new((byte)Math.Round((r + m) * 255), (byte)Math.Round((g + m) * 255), (byte)Math.Round((b + m) * 255));
    }

    private static (double Hue, double Saturation, double Brightness) RgbToHsv(VisualRgb24 rgb)
    {
        var r = rgb.R / 255d; var g = rgb.G / 255d; var b = rgb.B / 255d;
        var max = Math.Max(r, Math.Max(g, b)); var min = Math.Min(r, Math.Min(g, b)); var delta = max - min;
        var hue = delta == 0 ? 0 : max == r ? 60 * (((g - b) / delta) % 6) : max == g ? 60 * ((b - r) / delta + 2) : 60 * ((r - g) / delta + 4);
        if (hue < 0) hue += 360;
        return (hue, max == 0 ? 0 : delta / max, max);
    }

    public BulkObservableCollection<AssetVisualMatchView> AssetCards { get; } = [];
    public IReadOnlyList<AssetLibraryModuleDiagnostic> ModuleDiagnostics { get; }
    public bool IsPreviewDiagnosticsEnabled => _enablePreviewFeatures && ModuleDiagnostics.Count > 0;
    public bool IsVisualSmartFolderSurfaceVisible => P3SmartFolderOpen || IsPreviewDiagnosticsEnabled;
    public int LoadAttempt => Volatile.Read(ref _loadAttempt);
    public bool IsReady { get => _isReady; private set { if (SetProperty(ref _isReady, value)) RaiseWorkspaceCommandStates(); } }
    public bool IsLoading
    {
        get => _isLoading;
        private set
        {
            if (!SetProperty(ref _isLoading, value)) return;
            NotifyContentState();
            NotifyLoadMoreState();
            RetryLoadCommand.RaiseCanExecuteChanged();
        }
    }
    /// <summary>True while the current page cursor is being fetched.</summary>
    public bool IsLoadingMore
    {
        get => _isLoadingMore;
        private set
        {
            if (!SetProperty(ref _isLoadingMore, value)) return;
            NotifyLoadMoreState();
        }
    }
    public string LoadErrorMessage { get => _loadErrorMessage; private set { if (SetProperty(ref _loadErrorMessage, value)) NotifyContentState(); } }
    public bool HasLoadError => !string.IsNullOrWhiteSpace(LoadErrorMessage);
    public string LoadMoreErrorMessage { get => _loadMoreErrorMessage; private set { if (SetProperty(ref _loadMoreErrorMessage, value)) NotifyLoadMoreState(); } }
    public bool HasLoadMoreError => !string.IsNullOrWhiteSpace(LoadMoreErrorMessage);
    public bool HasMore => !string.IsNullOrWhiteSpace(_nextCursor);
    public bool CanLoadMore => IsReady && !IsLoading && !IsLoadingMore && HasMore;
    public bool IsLoadMoreVisible => IsReady && !IsLoading && (HasMore || IsLoadingMore || HasLoadMoreError);
    public string LoadMoreStatus => IsLoadingMore
        ? "正在加载更多素材…"
        : HasLoadMoreError ? LoadMoreErrorMessage
        : HasMore ? "还有更多素材可加载"
        : "已加载全部素材";
    public bool HasAssetCards => AssetCards.Count > 0;
    public bool IsEmptyStateVisible => !IsLoading && !HasLoadError && !HasAssetCards;
    public bool HasActiveQuery => P3QueryChips.Count > 0 || SelectedFolder is not null || SelectedTag is not null || SelectedSmartFolder is not null || IsTemporaryVisualMode;
    public string EmptyStateTitle => HasActiveQuery ? "没有找到符合条件的照片" : "这里还没有照片";
    public string EmptyStateDescription => HasActiveQuery ? "尝试减少筛选条件。现有照片不会被修改。" : "拖入照片，或点击“导入照片”开始。源照片不会被移动、改名或删除。";
    public double OrganizationPaneWidth => _workspaceSettings.OrganizationPaneWidth;
    public double InspectorPaneWidth => _workspaceSettings.InspectorPaneWidth;
    public bool IsOrganizationPaneCollapsed
    {
        get => _workspaceSettings.OrganizationPaneCollapsed;
        set
        {
            if (_workspaceSettings.OrganizationPaneCollapsed == value) return;
            _workspaceSettings.OrganizationPaneCollapsed = value;
            NotifyWorkspaceLayout();
        }
    }
    public bool IsInspectorPaneCollapsed
    {
        get => _workspaceSettings.InspectorPaneCollapsed;
        set
        {
            if (_workspaceSettings.InspectorPaneCollapsed == value) return;
            _workspaceSettings.InspectorPaneCollapsed = value;
            NotifyWorkspaceLayout();
        }
    }
    public bool IsInspectorPinned
    {
        get => _workspaceSettings.InspectorPinned;
        set
        {
            if (_workspaceSettings.InspectorPinned == value) return;
            _workspaceSettings.InspectorPinned = value;
            if (value) _workspaceSettings.InspectorPaneCollapsed = false;
            NotifyWorkspaceLayout();
            ToggleInspectorPaneCommand.RaiseCanExecuteChanged();
        }
    }
    private bool CanFitOrganizationPane => _viewportWidth >= MinimumCollectionPaneWidth + PaneSplitterWidth + OrganizationPaneWidth;
    private bool CanFitInspectorPane => _viewportWidth >= MinimumCollectionPaneWidth + PaneSplitterWidth + InspectorPaneWidth;
    private bool CanFitBothPanes => _viewportWidth >= MinimumCollectionPaneWidth + (2d * PaneSplitterWidth) + OrganizationPaneWidth + InspectorPaneWidth;
    private bool CanShowOrganizationPaneWhenExpanded =>
        IsInspectorPaneCollapsed || !IsInspectorPinned ? CanFitOrganizationPane : CanFitBothPanes;
    private bool CanShowInspectorPaneWhenExpanded =>
        IsOrganizationPaneCollapsed || IsInspectorPinned ? CanFitInspectorPane : CanFitBothPanes;
    public bool IsOrganizationPaneVisible => !IsOrganizationPaneCollapsed && CanShowOrganizationPaneWhenExpanded;
    public bool IsInspectorPaneVisible => !IsInspectorPaneCollapsed && CanShowInspectorPaneWhenExpanded;
    public GridLength OrganizationPaneColumnWidth => IsOrganizationPaneVisible ? new(OrganizationPaneWidth) : new(0);
    public double OrganizationPaneMinimumWidth => IsOrganizationPaneVisible ? 180d : 0d;
    public double OrganizationPaneMaximumWidth => IsOrganizationPaneVisible ? 420d : 0d;
    public GridLength OrganizationSplitterColumnWidth => IsOrganizationPaneVisible ? new(6) : new(0);
    public GridLength InspectorPaneColumnWidth => IsInspectorPaneVisible ? new(InspectorPaneWidth) : new(0);
    public double InspectorPaneMinimumWidth => IsInspectorPaneVisible ? 260d : 0d;
    public double InspectorPaneMaximumWidth => IsInspectorPaneVisible ? 520d : 0d;
    public GridLength InspectorSplitterColumnWidth => IsInspectorPaneVisible ? new(6) : new(0);
    public string OrganizationPaneToggleLabel => IsOrganizationPaneVisible
        ? "收起组织栏"
        : IsOrganizationPaneCollapsed ? "展开组织栏" : "组织栏（窗口过窄）";
    public string InspectorPaneToggleLabel => IsInspectorPaneVisible
        ? "收起检查器"
        : IsInspectorPaneCollapsed ? "展开检查器" : "检查器（窗口过窄）";
    public string InspectorPinLabel => IsInspectorPinned ? "取消固定检查器" : "固定检查器";
    public PreviewImportDiagnostics ImportDiagnostics => _importDiagnostics.Snapshot;
    public void UpdateAssetGridDiagnostics(int itemCount, string itemsSourceInstance, bool itemsSourceIsViewModelCollection, string dataContextType) =>
        _importDiagnostics.SetBindingState(itemCount, itemsSourceInstance, itemsSourceIsViewModelCollection, dataContextType, CurrentCollectionDiagnostic);
    public IEnumerable<AssetItem> Assets => AssetCards.Select(card => card.Asset);
    public string GetDisplaySourcePath(AssetItem? asset) => asset is not null && !string.IsNullOrWhiteSpace(asset.ManagedCopyPath) && File.Exists(asset.ManagedCopyPath) ? asset.ManagedCopyPath : asset?.SourcePath ?? string.Empty;
    public string SelectedAssetThumbnailPath => GetDisplaySourcePath(SelectedAsset);
    public ObservableCollection<VisualFilterChipView> ActiveVisualChips { get; } = [];
    public ObservableCollection<VisualSearchHistoryEntry> VisualSearchHistory { get; } = [];
    public ObservableCollection<AssetItem> SelectedAssets { get; } = [];
    private Task _selectionSummaryTask = Task.CompletedTask;
    private long _selectionSummaryGeneration;
    public IReadOnlyList<Guid> SelectedAssetIds => _workspaceSettings.SelectedAssetIds;
    public event EventHandler? SelectionRestoreRequested;
    public ObservableCollection<AssetFolderTreeItem> FolderTree { get; } = [];
    public ObservableCollection<AssetFolder> Folders { get; } = [];
    public ObservableCollection<AssetFolder> ClassifierFolders { get; } = [];
    public ObservableCollection<AssetFolder> RecentFolders { get; } = [];
    public ObservableCollection<AssetFolder> FavoriteFolders { get; } = [];
    public ObservableCollection<AssetTag> Tags { get; } = [];
    public ObservableCollection<TagGroup> TagGroups { get; } = [];
    public ObservableCollection<SmartFolder> SmartFolders { get; } = [];
    public ObservableCollection<AssetTagUsageSummary> SelectedTagSummary { get; } = [];
    public string SearchText
    {
        get => _searchText;
        set
        {
            if (!SetProperty(ref _searchText, value)) return;
            _workspaceSettings.SearchText = value;
            OnPropertyChanged(nameof(HasSearchText));
            NotifyContentState();
            OnP3SearchTextChanged();
        }
    }
    public bool HasSearchText => !string.IsNullOrWhiteSpace(SearchText);
    public string TagInput { get => _tagInput; set { if (SetProperty(ref _tagInput, value)) ApplyTagsCommand.RaiseCanExecuteChanged(); } }
    public string FolderSearch { get => _folderSearch; set { if (SetProperty(ref _folderSearch, value)) RefreshClassifierFolders(); } }
    public string NewFolderName { get => _newFolderName; set => SetProperty(ref _newFolderName, value); }
    public string SmartFolderName { get => _smartFolderName; set => SetProperty(ref _smartFolderName, value); }
    public string SmartRuleValue { get => _smartRuleValue; set => SetProperty(ref _smartRuleValue, value); }
    public string SmartTagValue { get => _smartTagValue; set { if (SetProperty(ref _smartTagValue, value)) NotifySmartBuilderChanged(); } }
    public string SmartToneKey { get => _smartToneKey; set { if (SetProperty(ref _smartToneKey, value)) NotifySmartBuilderChanged(); } }
    public string SmartAverageSaturationMaximum { get => _smartAverageSaturationMaximum; set { if (SetProperty(ref _smartAverageSaturationMaximum, value)) NotifySmartBuilderChanged(); } }
    public string SmartDominantHueRange { get => _smartDominantHueRange; set { if (SetProperty(ref _smartDominantHueRange, value)) NotifySmartBuilderChanged(); } }
    public string SmartDominantColor { get => _smartDominantColor; set { if (SetProperty(ref _smartDominantColor, value)) NotifySmartBuilderChanged(); } }
    public string SmartAnalysisStatus { get => _smartAnalysisStatus; set { if (SetProperty(ref _smartAnalysisStatus, value)) NotifySmartBuilderChanged(); } }
    public IReadOnlyList<string> SmartAnalysisStatusOptions { get; } = ["Analyzed", "NotAnalyzed", "Stale", "Failed"];
    public string SmartBuilderExplanation => string.Join(" AND ", new[]
    {
        string.IsNullOrWhiteSpace(SmartBasicBuilderExplanation) ? null : SmartBasicBuilderExplanation,
        string.IsNullOrWhiteSpace(SmartToneKey) ? null : $"影调={SmartToneKey}",
        string.IsNullOrWhiteSpace(SmartAverageSaturationMaximum) ? null : $"平均饱和度≤{SmartAverageSaturationMaximum}",
        string.IsNullOrWhiteSpace(SmartDominantHueRange) ? null : $"主色Hue={SmartDominantHueRange}",
        string.IsNullOrWhiteSpace(SmartDominantColor) ? null : $"主色={SmartDominantColor}",
        string.IsNullOrWhiteSpace(SmartRuleValue) ? null : $"评分≥{SmartRuleValue}",
        string.IsNullOrWhiteSpace(SmartAnalysisStatus) ? null : $"视觉状态={SmartAnalysisStatus}"
    }.Where(value => value is not null)!);
    public string Status { get => _status; private set => SetProperty(ref _status, value); }
    public void SetForegroundError(string message)
    {
        IsLoading = false;
        LoadErrorMessage = message;
        Status = message;
        RecordLoadState("foreground-error", LoadAttempt);
    }
    public void SetStatusMessage(string message) => Status = message;
    public int VisibleCount => AssetCards.Count;
    public int SelectionCount => _workspaceSettings.SelectedAssetIds.Count;
    public bool HasSelection => SelectionCount > 0;
    public bool IsSelectionEmpty => SelectionCount == 0;
    public bool HasMultipleSelection => SelectionCount > 1;
    public bool HasSingleSelection => SelectionCount == 1;
    public double ThumbnailWidth
    {
        get => _thumbnailWidth;
        set
        {
            var normalized = Math.Clamp(double.IsFinite(value) ? value : 180, 120, ThumbnailMaximumWidth);
            if (!SetProperty(ref _thumbnailWidth, normalized)) return;
            _workspaceSettings.ThumbnailWidth = normalized;
            OnPropertyChanged(nameof(ThumbnailItemWidth));
            OnPropertyChanged(nameof(ThumbnailItemHeight));
            OnPropertyChanged(nameof(ThumbnailCardHeight));
        }
    }
    private double _thumbnailMaximumWidth = 4096;
    public double ThumbnailMaximumWidth => _thumbnailMaximumWidth;
    public void UpdateThumbnailViewport(double width)
    {
        if (!double.IsFinite(width) || width <= 0) return;
        var followMaximum = Math.Abs(ThumbnailWidth - ThumbnailMaximumWidth) < 1;
        _thumbnailMaximumWidth = Math.Max(120, Math.Min(4096, width - 24));
        OnPropertyChanged(nameof(ThumbnailMaximumWidth));
        ThumbnailWidth = followMaximum ? ThumbnailMaximumWidth : Math.Min(ThumbnailWidth, ThumbnailMaximumWidth);
    }
    public double ThumbnailItemWidth => ThumbnailWidth + 8d;
    public double ThumbnailItemHeight => ThumbnailWidth + 44d;
    public double ThumbnailCardHeight => ThumbnailWidth + 36d;
    public int PaletteSize { get => _paletteSize; set { if (SetProperty(ref _paletteSize, value) && SelectedAsset is not null) _ = AnalyzeSelectionCanonicalAsync(); } }
    public AssetVisualAnalysisResult? Analysis { get => _analysis; private set { if (SetProperty(ref _analysis, value)) { OnPropertyChanged(nameof(AnalysisStatus)); FindPaletteSimilarCommand.RaiseCanExecuteChanged(); } } }
    public bool IsAnalyzing { get => _isAnalyzing; private set { if (SetProperty(ref _isAnalyzing, value)) OnPropertyChanged(nameof(AnalysisStatus)); } }
    public string AnalysisStatus => HasMultipleSelection ? $"已选择 {SelectionCount} 张图片；不会用首张分析冒充整组。" : IsAnalyzing ? "正在分析视觉数据…" : Analysis is null ? "选择一张图片查看本地视觉统计" : Analysis.CacheHit ? "视觉分析已从缓存读取" : "视觉分析完成并缓存";
    public AssetVisualFeatureSummary? SelectedFeatures { get => _selectedFeatures; private set { if (SetProperty(ref _selectedFeatures, value)) { OnPropertyChanged(nameof(FeatureStatus)); FindSimilarCommand.RaiseCanExecuteChanged(); } } }
    public string FeatureStatus => SelectedFeatures is null ? "未分析" : SelectedFeatures.State switch { AssetVisualFeatureState.Valid => "已分析 · 当前", AssetVisualFeatureState.Stale => "分析已过期 · 需要重新分析", AssetVisualFeatureState.Failed => $"分析失败 · {SelectedFeatures.FailureReason}", _ => "未分析" };
    public bool IsTemporaryVisualMode => _visualResultMode != VisualResultMode.None;
    public string VisualModeLabel { get => _visualModeLabel; private set => SetProperty(ref _visualModeLabel, value); }
    public bool IsBatchAnalyzing { get => _isBatchAnalyzing; private set { if (SetProperty(ref _isBatchAnalyzing, value)) RaiseVisualActions(); } }
    public string BatchStatus { get => _batchStatus; private set => SetProperty(ref _batchStatus, value); }
    public string BatchScope { get => _batchScope; set { if (SetProperty(ref _batchScope, value)) RefreshBatchScopeAvailability(); } }
    public IReadOnlyList<string> BatchScopeOptions { get; } = [nameof(VisualBatchScope.Current), nameof(VisualBatchScope.Selected), nameof(VisualBatchScope.Folder), nameof(VisualBatchScope.Filter)];
    public string BatchTaskState => IsBatchAnalyzing ? "分析中" : string.IsNullOrWhiteSpace(BatchStatus) ? "等待" : BatchStatus.Contains("取消", StringComparison.Ordinal) ? "取消" : BatchStatus.Contains("失败", StringComparison.Ordinal) ? "失败" : BatchStatus.Contains("完成", StringComparison.Ordinal) ? "完成" : BatchStatus;
    public string MinimumRatingFilterText { get => _minimumRatingFilterText; set => SetProperty(ref _minimumRatingFilterText, value); }
    public string AddedFromFilterText { get => _addedFromFilterText; set => SetProperty(ref _addedFromFilterText, value); }
    public string AddedToFilterText { get => _addedToFilterText; set => SetProperty(ref _addedToFilterText, value); }
    public bool IsVisualQueryScopeSupported => SelectedSmartFolder is null && string.IsNullOrWhiteSpace(FileNameRegexFilterText);
    public string VisualQueryScopeStatus => IsVisualQueryScopeSupported ? "视觉查找会在当前搜索、文件夹、标签与评分范围内进行。" : "当前照片范围不支持视觉查找；请先清除已保存条件。";
    public string FileNameRegexFilterText { get; set; } = string.Empty;
    public string TargetColor
    {
        get => _targetColor;
        set
        {
            if (!SetProperty(ref _targetColor, value)) return;
            if (!_updatingColorPicker && TryParseRgb(value, out var rgb)) UpdatePickerFromRgb(rgb);
            ScheduleColorSearch();
        }
    }
    public double ColorTolerance
    {
        get => _colorTolerance;
        set { if (SetProperty(ref _colorTolerance, Math.Clamp(value, 1, 100))) ScheduleColorSearch(); }
    }
    public double ColorHue
    {
        get => _colorHue;
        set { if (SetProperty(ref _colorHue, Math.Clamp(value, 0, 360))) UpdateTargetColorFromPicker(); }
    }
    public double ColorSaturation
    {
        get => _colorSaturation;
        set { if (SetProperty(ref _colorSaturation, Math.Clamp(value, 0, 1))) UpdateTargetColorFromPicker(); }
    }
    public double ColorBrightness
    {
        get => _colorBrightness;
        set { if (SetProperty(ref _colorBrightness, Math.Clamp(value, 0, 1))) UpdateTargetColorFromPicker(); }
    }
    public double MinimumVisualValue { get => _minimumVisualValue; set => SetProperty(ref _minimumVisualValue, Math.Clamp(value, 0, 1)); }
    public double MaximumVisualValue { get => _maximumVisualValue; set => SetProperty(ref _maximumVisualValue, Math.Clamp(value, 0, 1)); }
    public AssetLibraryUndoToken? LastUndoToken { get; private set; }
    public AssetItem? SelectedAsset { get => _selectedAsset; set { if (SetProperty(ref _selectedAsset, value)) SyncSelection(value is null ? [] : [value]); } }
    /// <summary>Canonical active photo; selection remains independently persisted in SelectedAssetIds.</summary>
    public AssetItem? ActiveAsset => SelectedAssets.Count == 1 ? SelectedAssets[0] : null;
    public IReadOnlySet<Guid> SelectedAssetSet => _workspaceSettings.SelectedAssetIds.ToHashSet();
    public string BatchTargetSummary => SelectionCount == 0 ? "未选择批处理目标" : $"将应用到 {SelectionCount} 张照片";
    private string _inspectorAssetOrigin = "未指定";
    private string _inspectorWorkflowStatus = "未处理";
    private string _inspectorProject = "未关联";
    private string _inspectorBooking = "未关联";
    private string _inspectorClient = "未关联";
    private JpegQualityInfo? _inspectorMetadata;
    public string InspectorAssetOrigin { get => _inspectorAssetOrigin; private set => SetProperty(ref _inspectorAssetOrigin, value); }
    public string InspectorStorageMode => SelectedAsset?.ImportMode == AssetImportMode.ManagedCopy ? "已复制到素材库" : "保留在原位置";
    public string InspectorFormat => SelectedAsset is null ? "未识别" : Path.GetExtension(SelectedAsset.SourcePath).ToLowerInvariant() switch
    {
        ".jpg" or ".jpeg" => "JPEG",
        ".png" => "PNG",
        ".tif" or ".tiff" => "TIFF",
        ".heic" or ".heif" => "HEIF",
        ".arw" or ".cr2" or ".cr3" or ".dng" or ".nef" or ".nrw" or ".orf" or ".raf" or ".raw" or ".rw2" => "RAW",
        var extension when extension.Length > 1 => extension[1..].ToUpperInvariant(),
        _ => "未识别"
    };
    public string InspectorFileSize => SelectedAsset is null || SelectedAsset.FileSize <= 0
        ? "未记录"
        : SelectedAsset.FileSize >= 1024L * 1024L * 1024L
            ? $"{SelectedAsset.FileSize / 1024d / 1024d / 1024d:F1} GB"
            : SelectedAsset.FileSize >= 1024L * 1024L
                ? $"{SelectedAsset.FileSize / 1024d / 1024d:F1} MB"
                : $"{SelectedAsset.FileSize / 1024d:F0} KB";
    public bool InspectorFileUnavailable => SelectedAsset?.IsMissing == true;
    public string InspectorShootDate => SelectedAsset?.CaptureTime?.ToString("yyyy-MM-dd HH:mm") ?? "未记录";
    public string InspectorCamera => _inspectorMetadata is null ? "未记录" : string.Join(' ', new[] { _inspectorMetadata.CameraMake, _inspectorMetadata.CameraModel }.Where(x => !string.IsNullOrWhiteSpace(x))).Trim() is { Length: > 0 } camera ? camera : "未记录";
    public string InspectorLens => string.IsNullOrWhiteSpace(_inspectorMetadata?.Lens) ? "未记录" : _inspectorMetadata!.Lens;
    public string InspectorIso => ValueOrMissing(_inspectorMetadata?.Iso);
    public string InspectorShutter => ValueOrMissing(_inspectorMetadata?.ExposureTime);
    public string InspectorAperture => ValueOrMissing(_inspectorMetadata?.Aperture);
    public string InspectorFocalLength => ValueOrMissing(_inspectorMetadata?.FocalLength);
    public string InspectorExposure => _inspectorMetadata is null ? "ISO / 快门 / 光圈 / 焦距：未记录" : $"ISO {ValueOrMissing(_inspectorMetadata.Iso)} / 快门 {ValueOrMissing(_inspectorMetadata.ExposureTime)} / 光圈 {ValueOrMissing(_inspectorMetadata.Aperture)} / 焦距 {ValueOrMissing(_inspectorMetadata.FocalLength)}";
    public string InspectorWorkflowStatus { get => _inspectorWorkflowStatus; private set => SetProperty(ref _inspectorWorkflowStatus, value); }
    public string InspectorProject { get => _inspectorProject; private set => SetProperty(ref _inspectorProject, value); }
    public string InspectorBooking { get => _inspectorBooking; private set => SetProperty(ref _inspectorBooking, value); }
    public string InspectorClient { get => _inspectorClient; private set => SetProperty(ref _inspectorClient, value); }
    public AssetFolder? SelectedFolder
    {
        get => _selectedFolder;
        set
        {
            if (!SetProperty(ref _selectedFolder, value)) return;
            SelectP2QuerySource(folder: value);
            _workspaceSettings.SelectedFolderId = value?.FolderId;
            NotifyContentState(); RaiseActions(); RefreshBatchScopeAvailability();
            if (!_isRestoringWorkspace) _ = RefreshAsync();
        }
    }
    public AssetTag? SelectedTag
    {
        get => _selectedTag;
        set
        {
            if (!SetProperty(ref _selectedTag, value)) return;
            SelectP2QuerySource(tag: value);
            _workspaceSettings.SelectedTagId = value?.TagId;
            NotifyContentState();
            if (!_isRestoringWorkspace) _ = RefreshAsync();
        }
    }
    public SmartFolder? SelectedSmartFolder
    {
        get => _selectedSmartFolder;
        set
        {
            if (!SetProperty(ref _selectedSmartFolder, value)) return;
            BeginSmartFolderEditorLoad(value);
            SelectP2QuerySource(smartFolder: value);
            _workspaceSettings.SelectedSmartFolderId = value?.SmartFolderId;
            NotifyContentState(); OnPropertyChanged(nameof(IsVisualQueryScopeSupported)); OnPropertyChanged(nameof(VisualQueryScopeStatus));
            SearchColorCommand.RaiseCanExecuteChanged(); SearchPaletteColorCommand.RaiseCanExecuteChanged(); FindPaletteSimilarCommand.RaiseCanExecuteChanged();
            if (!_isRestoringWorkspace) _ = RefreshAsync();
        }
    }
    public AsyncCommand RefreshCommand { get; } public AsyncCommand RetryLoadCommand { get; } public AsyncCommand ImportCommand { get; } public AsyncCommand LoadMoreCommand { get; }
    public AsyncCommand NewFolderCommand { get; } public AsyncCommand NewSubfolderCommand { get; } public AsyncCommand BatchFolderCommand { get; }
    public AsyncCommand NewTagCommand { get; } public AsyncCommand ApplyTagsCommand { get; } public AsyncCommand AddFolderCommand { get; }
    public AsyncCommand UndoCommand { get; } public AsyncCommand SaveSmartFolderCommand { get; } public AsyncCommand RelinkCommand { get; } public AsyncCommand<int> RateCommand { get; }
    public AsyncCommand<string> VisualChipCommand { get; } public AsyncCommand ClearVisualModeCommand { get; } public AsyncCommand FindSimilarCommand { get; }
    public AsyncCommand AnalyzeSelectionCommand { get; } public AsyncCommand AnalyzeVisibleCommand { get; } public AsyncCommand CancelBatchCommand { get; }
    public AsyncCommand SearchColorCommand { get; } public AsyncCommand<string> SearchPaletteColorCommand { get; } public AsyncCommand FindPaletteSimilarCommand { get; }
    public AsyncCommand ApplyAdvancedVisualFilterCommand { get; } public AsyncCommand<string> RemoveVisualChipCommand { get; }
    public AssetCommand ToggleOrganizationPaneCommand { get; }
    public AssetCommand ToggleInspectorPaneCommand { get; }
    public AssetCommand ToggleInspectorPinCommand { get; }

    public void UpdateViewportWidth(double width)
    {
        var normalized = double.IsFinite(width) ? Math.Max(0d, width) : 0d;
        if (Math.Abs(_viewportWidth - normalized) < 0.5d) return;
        _viewportWidth = normalized;
        NotifyWorkspaceLayout();
    }

    public void UpdatePaneWidths(double organizationPaneWidth, double inspectorPaneWidth)
    {
        if (IsOrganizationPaneVisible && double.IsFinite(organizationPaneWidth) && organizationPaneWidth > 0)
            _workspaceSettings.OrganizationPaneWidth = Math.Clamp(organizationPaneWidth, 180d, 420d);
        if (IsInspectorPaneVisible && double.IsFinite(inspectorPaneWidth) && inspectorPaneWidth > 0)
            _workspaceSettings.InspectorPaneWidth = Math.Clamp(inspectorPaneWidth, 260d, 520d);
        NotifyWorkspaceLayout();
    }

    private void NotifyWorkspaceLayout()
    {
        OnPropertyChanged(nameof(OrganizationPaneWidth));
        OnPropertyChanged(nameof(InspectorPaneWidth));
        OnPropertyChanged(nameof(IsOrganizationPaneCollapsed));
        OnPropertyChanged(nameof(IsInspectorPaneCollapsed));
        OnPropertyChanged(nameof(IsInspectorPinned));
        OnPropertyChanged(nameof(IsOrganizationPaneVisible));
        OnPropertyChanged(nameof(IsInspectorPaneVisible));
        OnPropertyChanged(nameof(OrganizationPaneColumnWidth));
        OnPropertyChanged(nameof(OrganizationPaneMinimumWidth));
        OnPropertyChanged(nameof(OrganizationPaneMaximumWidth));
        OnPropertyChanged(nameof(OrganizationSplitterColumnWidth));
        OnPropertyChanged(nameof(InspectorPaneColumnWidth));
        OnPropertyChanged(nameof(InspectorPaneMinimumWidth));
        OnPropertyChanged(nameof(InspectorPaneMaximumWidth));
        OnPropertyChanged(nameof(InspectorSplitterColumnWidth));
        OnPropertyChanged(nameof(OrganizationPaneToggleLabel));
        OnPropertyChanged(nameof(InspectorPaneToggleLabel));
        OnPropertyChanged(nameof(InspectorPinLabel));
        ToggleOrganizationPaneCommand.RaiseCanExecuteChanged();
        ToggleInspectorPaneCommand.RaiseCanExecuteChanged();
    }

    private void NotifyContentState()
    {
        OnPropertyChanged(nameof(HasLoadError));
        OnPropertyChanged(nameof(HasAssetCards));
        OnPropertyChanged(nameof(IsEmptyStateVisible));
        OnPropertyChanged(nameof(HasActiveQuery));
        OnPropertyChanged(nameof(EmptyStateTitle));
        OnPropertyChanged(nameof(EmptyStateDescription));
    }

    private void NotifyLoadMoreState()
    {
        OnPropertyChanged(nameof(HasLoadMoreError));
        OnPropertyChanged(nameof(HasMore));
        OnPropertyChanged(nameof(CanLoadMore));
        OnPropertyChanged(nameof(IsLoadMoreVisible));
        OnPropertyChanged(nameof(LoadMoreStatus));
        LoadMoreCommand.RaiseCanExecuteChanged();
    }

    private void SetNextCursor(string? cursor)
    {
        var normalized = string.IsNullOrWhiteSpace(cursor) ? null : cursor;
        if (string.Equals(_nextCursor, normalized, StringComparison.Ordinal)) return;
        _nextCursor = normalized;
        NotifyLoadMoreState();
    }

    private void RecordLoadState(string stage, int attempt)
    {
        if (_loadStateController is null) return;
        try
        {
            _loadStateController.RecordState(new(
                _databasePath,
                _repositorySource,
                _repositoryImplementation,
                _repositorySchemaVersion,
                _repositoryAssetCount,
                attempt,
                stage,
                IsLoading,
                IsReady,
                HasLoadError,
                _loadExceptionType,
                _loadInjectionId,
                AssetCards.Count,
                DateTimeOffset.UtcNow));
        }
        catch (Exception exception)
        {
            _logService?.Error("Unable to record the Asset Library load-state acceptance snapshot.", exception);
        }
    }

    private async Task CaptureRepositoryIdentityAndSchemaAsync(CancellationToken cancellationToken)
    {
        if (_repository is not SqliteAssetLibraryRepository)
            throw new InvalidOperationException("The Asset Library P1 state proof requires the real SQLite repository.");
        _repositorySource = "real-repository";
        _repositoryImplementation = _repository.GetType().Name;
        await using var connection = await _database.OpenConnectionAsync(cancellationToken: cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT MAX(Version) FROM AssetLibrarySchemaInfo;";
        var value = await command.ExecuteScalarAsync(cancellationToken);
        _repositorySchemaVersion = Convert.ToInt32(value);
    }

    private async Task CaptureReadyRepositoryProofAsync(CancellationToken cancellationToken)
    {
        await CaptureRepositoryIdentityAndSchemaAsync(cancellationToken);
        await using var connection = await _database.OpenConnectionAsync(cancellationToken: cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM AssetItems;";
        var value = await command.ExecuteScalarAsync(cancellationToken);
        _repositoryAssetCount = Convert.ToInt32(value);
    }

    public async Task ExecuteVisualContextActionAsync(AssetItem asset, VisualContextAction action)
    {
        SyncSelection([asset]);
        await RefreshSelectedFeaturesAsync(asset);
        if (action == VisualContextAction.Analyze || SelectedFeatures?.State != AssetVisualFeatureState.Valid || Analysis is null)
            await AnalyzeSelectionCanonicalAsync();
        if (action == VisualContextAction.Palette)
            await FindPaletteSimilarAsync();
        else if (action == VisualContextAction.Similarity)
            await FindSimilarAsync();
    }

    public async Task InitializeAsync()
    {
        if (Volatile.Read(ref _disposeStarted) != 0) return;
        var lifetimeToken = _lifetimeCancellation.Token;
        var gateEntered = false;
        var attempt = 0;
        try
        {
            await _initializationGate.WaitAsync(lifetimeToken);
            gateEntered = true;
            lifetimeToken.ThrowIfCancellationRequested();
            if (IsReady) return;
            attempt = Interlocked.Increment(ref _loadAttempt);
            OnPropertyChanged(nameof(LoadAttempt));
            StopSearchDebounce();
            CancelLoadMoreRequest();
            _queryCancellation?.Cancel();
            IsLoading = true;
            LoadErrorMessage = string.Empty;
            _loadExceptionType = null;
            _loadInjectionId = null;
            _repositoryAssetCount = null;
            RecordLoadState("loading-entered", attempt);
            if (_loadStateController is not null)
                await _loadStateController.BeforeRepositoryInitializationAsync(attempt, lifetimeToken);
            lifetimeToken.ThrowIfCancellationRequested();
            RecordLoadState("repository-initialization-entered", attempt);
            await _repository.InitializeAsync(lifetimeToken);
            await _inspirationTray.InitializeAsync(lifetimeToken);
            if (_loadStateController is not null)
                await CaptureRepositoryIdentityAndSchemaAsync(lifetimeToken);
            RecordLoadState("repository-initialized", attempt);
            await RefreshFilterListsAsync(lifetimeToken);
            if (_enablePreviewFeatures && Folders.Count == 0) await SeedPreviewStructureAsync();
            lifetimeToken.ThrowIfCancellationRequested();
            RestoreWorkspaceQuery();
            var refreshOutcome = await RefreshAsync(attempt, lifetimeToken);
            if (refreshOutcome != AssetLibraryRefreshOutcome.Completed)
            {
                RecordLoadState(refreshOutcome == AssetLibraryRefreshOutcome.Failed ? "initial-query-failed" : "initial-query-not-completed", attempt);
                return;
            }
            await _browserCommands.RestoreFromJournalAsync(lifetimeToken);
            LastUndoToken = _browserCommands.UndoToken;
            RaiseP2CommandStates();
            if (_loadStateController is not null)
                await CaptureReadyRepositoryProofAsync(lifetimeToken);
            lifetimeToken.ThrowIfCancellationRequested();
            IsReady = true;
            RaiseActions();
            RecordLoadState("ready", attempt);
            _ = RunTrackedP3OperationAsync(() => RunDimensionBackfillAsync(lifetimeToken));
        }
        catch (OperationCanceledException) when (_lifetimeCancellation.IsCancellationRequested)
        {
            IsReady = false;
            IsLoading = false;
            if (attempt > 0) RecordLoadState("initialization-canceled", attempt);
        }
        catch (Exception exception)
        {
            IsReady = false;
            _loadExceptionType = exception.GetType().FullName ?? exception.GetType().Name;
            _loadInjectionId = exception.Data[AssetLibraryLoadStateExceptionMetadata.InjectionIdDataKey] as string;
            _logService?.Error("素材库初始化失败。", exception);
            SetForegroundError("素材库加载失败。请检查数据目录权限后重试。");
        }
        finally
        {
            if (gateEntered) _initializationGate.Release();
            RaiseWorkspaceCommandStates();
        }
    }

    private async Task RunDimensionBackfillAsync(CancellationToken token)
    {
        var query = Volatile.Read(ref _queryGeneration);
        var paging = Volatile.Read(ref _loadMoreGeneration);
        var status = Status;
        bool IsCurrent() => !token.IsCancellationRequested && IsReady && !IsLoading && !IsLoadingMore &&
            !P3ShutdownStarted && query == Volatile.Read(ref _queryGeneration) &&
            paging == Volatile.Read(ref _loadMoreGeneration) && status == Status && SelectionCount == 0;
        try
        {
            // SQLite may finish every await synchronously. A metadata scan must not run
            // on the dispatcher or delay the first page. Dispose drains this tracked task.
            var result = await Task.Run(() => _repository.BackfillMissingDimensionsAsync(token), token);
            if (result.Cancelled || !IsCurrent()) return;
            // Never replace a newer query or discard pages loaded while the scan ran.
            // The next user-initiated refresh will read any new dimensions in that case.
            if (result.Failed > 0) Status = $"尺寸回填完成：成功 {result.Updated}，失败 {result.Failed}";
            if (result.Updated > 0) await RefreshAsync();
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception exception)
        {
            _logService?.Error("素材尺寸回填失败。", exception);
            if (IsCurrent()) Status = "尺寸回填失败，素材仍可浏览。";
        }
    }

    private Task RetryLoadAsync() => IsReady ? RefreshAsync() : InitializeAsync();

    private void RestoreWorkspaceQuery()
    {
        _isRestoringWorkspace = true;
        try
        {
            _searchText = _workspaceSettings.SearchText;
            _selectedFolder = Folders.FirstOrDefault(item => item.FolderId == _workspaceSettings.SelectedFolderId);
            _selectedTag = Tags.FirstOrDefault(item => item.TagId == _workspaceSettings.SelectedTagId);
            _selectedSmartFolder = SmartFolders.FirstOrDefault(item => item.SmartFolderId == _workspaceSettings.SelectedSmartFolderId);
            if (_selectedSmartFolder is not null) BeginSmartFolderEditorLoad(_selectedSmartFolder);
            _workspaceSettings.SelectedFolderId = _selectedFolder?.FolderId;
            _workspaceSettings.SelectedTagId = _selectedTag?.TagId;
            _workspaceSettings.SelectedSmartFolderId = _selectedSmartFolder?.SmartFolderId;
            OnPropertyChanged(nameof(SearchText));
            OnPropertyChanged(nameof(SelectedFolder));
            OnPropertyChanged(nameof(SelectedTag));
            OnPropertyChanged(nameof(SelectedSmartFolder));
            OnPropertyChanged(nameof(IsVisualQueryScopeSupported));
            OnPropertyChanged(nameof(VisualQueryScopeStatus));
            SearchColorCommand.RaiseCanExecuteChanged();
            SearchPaletteColorCommand.RaiseCanExecuteChanged();
            FindPaletteSimilarCommand.RaiseCanExecuteChanged();
            NotifyContentState();
            RaiseActions();
            RefreshBatchScopeAvailability();
            RestoreP2QuerySourceAfterLists();
        }
        finally
        {
            _isRestoringWorkspace = false;
        }
    }

    public void SyncSelection(IEnumerable<AssetItem> items)
    {
        var selected = items.DistinctBy(x => x.AssetId).ToArray();
        ApplySelectionState(selected, selected.Select(item => item.AssetId).ToArray(), replacePersistedIds: true);
        // Programmatic product commands (for example Analyze from a context
        // menu) must also cancel an older queued grid-selection reconciliation.
        SelectionRestoreRequested?.Invoke(this, EventArgs.Empty);
    }

    public void SyncVisibleSelection(IEnumerable<AssetItem> selectedVisibleItems, IEnumerable<Guid> visibleAssetIds)
    {
        var selectedVisible = selectedVisibleItems.DistinctBy(item => item.AssetId).ToArray();
        var visibleIds = visibleAssetIds.ToHashSet();
        var desiredIds = _workspaceSettings.SelectedAssetIds.Where(id => !visibleIds.Contains(id)).ToList();
        desiredIds.AddRange(selectedVisible.Select(item => item.AssetId).Where(id => !desiredIds.Contains(id)));
        var previousById = SelectedAssets.ToDictionary(item => item.AssetId);
        var materialized = desiredIds
            .Select(id => selectedVisible.FirstOrDefault(item => item.AssetId == id) ?? previousById.GetValueOrDefault(id))
            .Where(item => item is not null)
            .Cast<AssetItem>()
            .ToArray();
        ApplySelectionState(materialized, desiredIds, replacePersistedIds: true);
    }

    private void ApplySelectionState(IReadOnlyList<AssetItem> materialized, IReadOnlyList<Guid> desiredIds, bool replacePersistedIds)
    {
        using var timing = AssetLibraryOperationTiming.Measure("viewmodel.selection-publication");
        var previousSingleAssetId = SelectionCount == 1 ? _workspaceSettings.SelectedAssetIds[0] : (Guid?)null;
        var nextSingleAssetId = desiredIds.Count == 1 ? desiredIds[0] : (Guid?)null;
        if (previousSingleAssetId != nextSingleAssetId)
        {
            Interlocked.Increment(ref _analysisGeneration);
            _analysisCancellation?.Cancel();
            _analysisCoordinator.ClearSelection();
            Analysis = null;
            SelectedFeatures = null;
            IsAnalyzing = false;
        }
        SelectedAssets.Clear(); foreach (var item in materialized) SelectedAssets.Add(item);
        if (replacePersistedIds) _workspaceSettings.SelectedAssetIds = desiredIds.Distinct().ToList();
        _workspaceSettings.SelectedAssetId = nextSingleAssetId;
        var singleMaterialized = nextSingleAssetId is Guid singleId ? materialized.FirstOrDefault(item => item.AssetId == singleId) : null;
        if (singleMaterialized is null) { _selectedAsset = null; OnPropertyChanged(nameof(SelectedAsset)); _analysisCoordinator.ClearSelection(); Analysis = null; SelectedFeatures = null; IsAnalyzing = false; }
        else if (_selectedAsset != singleMaterialized) { _selectedAsset = singleMaterialized; OnPropertyChanged(nameof(SelectedAsset)); }
        _inspectorMetadata = null;
        InspectorClient = "未关联";
        OnPropertyChanged(nameof(SelectedAssetThumbnailPath));
        foreach (var property in new[] { nameof(InspectorAssetOrigin), nameof(InspectorStorageMode), nameof(InspectorFormat), nameof(InspectorFileSize), nameof(InspectorFileUnavailable), nameof(InspectorShootDate), nameof(InspectorCamera), nameof(InspectorLens), nameof(InspectorIso), nameof(InspectorShutter), nameof(InspectorAperture), nameof(InspectorFocalLength), nameof(InspectorExposure), nameof(InspectorWorkflowStatus), nameof(InspectorProject), nameof(InspectorBooking), nameof(InspectorClient) })
            OnPropertyChanged(property);
        OnPropertyChanged(nameof(SelectedAssetIds)); OnPropertyChanged(nameof(SelectionCount)); OnPropertyChanged(nameof(HasSelection)); OnPropertyChanged(nameof(IsSelectionEmpty)); OnPropertyChanged(nameof(HasMultipleSelection)); OnPropertyChanged(nameof(HasSingleSelection)); OnPropertyChanged(nameof(AnalysisStatus));
        // Record the user's intent immediately, even when the page is still at its
        // zero-width initialization pass. Responsive visibility remains governed by
        // IsInspectorPaneVisible and will expose the pane as soon as the host fits it.
        if (singleMaterialized is not null && IsInspectorPaneCollapsed)
            IsInspectorPaneCollapsed = false;
        NotifyWorkspaceLayout();
        _selectionSummaryTask = RunTrackedP3OperationAsync(RefreshSelectionSummaryAsync);
        if (singleMaterialized is not null)
        {
            _ = RefreshSelectedFeaturesAsync(singleMaterialized);
            _ = AnalyzeSelectionCanonicalAsync();
        }
        OnP2SelectionChanged(materialized);
        OnP3SelectionChanged(materialized);
        RaiseActions(); RaiseVisualActions();
        CopySelectedPathCommand.RaiseCanExecuteChanged();
        ExportSelectedOriginalCommand.RaiseCanExecuteChanged();
        if (singleMaterialized is not null)
            _ = RunTrackedP3OperationAsync(() => LoadInspectorMetadataAsync(singleMaterialized, Volatile.Read(ref _inspectorGeneration)));
    }

    private async Task LoadInspectorMetadataAsync(AssetItem asset, long generation)
    {
        var token = _lifetimeCancellation.Token;
        try
        {
            // Return to the owning selection context. Application.Current may belong to another window.
            var metadata = await Task.Run(() => new JpegMetadataService(_logService).Read(asset.SourcePath), token);
            if (token.IsCancellationRequested || generation != Volatile.Read(ref _inspectorGeneration) ||
                SelectedAsset?.AssetId != asset.AssetId) return;
            _inspectorMetadata = metadata;
            OnPropertyChanged(nameof(InspectorCamera)); OnPropertyChanged(nameof(InspectorLens)); OnPropertyChanged(nameof(InspectorIso));
            OnPropertyChanged(nameof(InspectorShutter)); OnPropertyChanged(nameof(InspectorAperture)); OnPropertyChanged(nameof(InspectorFocalLength));
            OnPropertyChanged(nameof(InspectorExposure));
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception exception) { _logService?.Error("读取照片元数据失败。", exception); }
    }

    private static string ValueOrMissing(string? value) => string.IsNullOrWhiteSpace(value) ? "未记录" : value;

    private async Task RefreshAsync()
    {
        await RunTrackedP3OperationAsync(async () =>
            _ = await RefreshAsync(initializationAttempt: null, _lifetimeCancellation.Token));
    }

    private async Task RefreshScopeAsync()
    {
        // Scope changes alter only the visible query, not library-wide collection
        // membership. Counts were established at load and are refreshed on mutations.
        await RunTrackedP3OperationAsync(async()=>_ = await RefreshAsync(null,_lifetimeCancellation.Token,refreshSystemCounts:false));
    }

    private async Task<AssetLibraryRefreshOutcome> RefreshAsync(int? initializationAttempt, CancellationToken cancellationToken, bool refreshSystemCounts=true)
    {
        using var timing = AssetLibraryOperationTiming.Measure("viewmodel.refresh");
        CancelLoadMoreRequest();
        _queryCancellation?.Cancel();
        _queryCancellation?.Dispose();
        _queryCancellation = CancellationTokenSource.CreateLinkedTokenSource(_lifetimeCancellation.Token, cancellationToken);
        var token = _queryCancellation.Token;
        var generation = Interlocked.Increment(ref _queryGeneration);
#if ASSET_LIBRARY_P3_AUTOMATED_ACCEPTANCE
        var acceptanceQueryBarrier = Interlocked.Exchange(ref _p3AcceptanceQueryBarrier, null);
#endif
        var outcome = AssetLibraryRefreshOutcome.Completed;
        IsLoading = true;
        LoadErrorMessage = string.Empty;
        LoadMoreErrorMessage = string.Empty;
        if (initializationAttempt is int loadingAttempt) RecordLoadState("initial-query-entered", loadingAttempt);
        try
        {
            if (_visualResultMode == VisualResultMode.Filter && _visualFilter is not null)
            {
                var visual = await _visualQuery.QueryAsync(new(BuildQuery(), _visualFilter, 120), token);
                if (generation != Volatile.Read(ref _queryGeneration)) return AssetLibraryRefreshOutcome.Superseded;
                SetAssetCards(visual.Items.Select(item => item.Asset)); SetNextCursor(visual.NextCursor);
                _importDiagnostics.SetViewState(visual.TotalCount, AssetCards.Count, 0);
                Status = $"临时视觉结果 · 共 {visual.TotalCount:N0} 个，当前显示 {AssetCards.Count:N0} 个";
                UpdateP2QuerySummary(visual.TotalCount);
            }
            else if (_visualResultMode == VisualResultMode.Similarity && _similarityQuery is not null)
            {
                var matches = await _visualQuery.FindSimilarAsync(_similarityQuery with { Scope = BuildQuery() }, token);
                if (generation != Volatile.Read(ref _queryGeneration)) return AssetLibraryRefreshOutcome.Superseded;
                SetSimilarityMatches(matches); Status = $"临时相似结果 · {matches.Count} 项"; SetNextCursor(null); UpdateP2QuerySummary(matches.Count);
            }
            else if (_visualResultMode == VisualResultMode.Color && _colorQuery is not null)
            {
                var matches = await _visualQuery.SearchByColorAsync(_colorQuery with { Scope = BuildQuery() }, token);
                if (generation != Volatile.Read(ref _queryGeneration)) return AssetLibraryRefreshOutcome.Superseded;
                SetColorMatches(matches); Status = $"颜色筛选 · {matches.Count} 项"; SetNextCursor(null); UpdateP2QuerySummary(matches.Count);
            }
            else
            {
                var query = BuildQuery();
#if ASSET_LIBRARY_P3_AUTOMATED_ACCEPTANCE
                if (acceptanceQueryBarrier is not null)
                {
                    acceptanceQueryBarrier.Entered.TrySetResult(true);
                    await acceptanceQueryBarrier.Release.Task.WaitAsync(token);
                }
#endif
                var page = initializationAttempt is int attempt && _loadStateController is not null
                    ? await _loadStateController.ExecuteInitialQueryAsync(attempt, ct => _repository.QueryAsync(query, ct), token)
                    : await Task.Run(() => _repository.QueryAsync(query, token), token);
                if (generation != Volatile.Read(ref _queryGeneration)) return AssetLibraryRefreshOutcome.Superseded;
                if (initializationAttempt is not null && _loadStateController is not null)
                    _repositoryAssetCount = page.TotalCount;
                SetAssetCards(page.Items); SetNextCursor(page.NextCursor);
                _importDiagnostics.SetViewState(page.TotalCount, AssetCards.Count, 0);
                Status = page.RegexError is null ? $"共 {page.TotalCount:N0} 个素材，当前显示 {AssetCards.Count:N0} 个" : $"筛选错误：{page.RegexError}";
                UpdateP2QuerySummary(page.TotalCount);
            }
            await ReconcilePersistedSelectionAsync(token);
            if (generation != Volatile.Read(ref _queryGeneration)) return AssetLibraryRefreshOutcome.Superseded;
            if(refreshSystemCounts)await RefreshSystemCollectionCountsAsync(token);
            if (generation != Volatile.Read(ref _queryGeneration)) return AssetLibraryRefreshOutcome.Superseded;
            OnPropertyChanged(nameof(VisibleCount)); NotifyLoadMoreState();
#if ASSET_LIBRARY_P3_AUTOMATED_ACCEPTANCE
            Volatile.Write(ref _p3AcceptancePublishedQueryGeneration, generation);
#endif
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
#if ASSET_LIBRARY_P3_AUTOMATED_ACCEPTANCE
            if (acceptanceQueryBarrier is not null) acceptanceQueryBarrier.CancellationObserved = true;
#endif
            outcome = AssetLibraryRefreshOutcome.Canceled;
        }
        catch (Exception exception)
        {
            if (generation != Volatile.Read(ref _queryGeneration))
            {
                outcome = AssetLibraryRefreshOutcome.Superseded;
            }
            else
            {
                outcome = AssetLibraryRefreshOutcome.Failed;
                _loadExceptionType = exception.GetType().FullName ?? exception.GetType().Name;
                _loadInjectionId = exception.Data[AssetLibraryLoadStateExceptionMetadata.InjectionIdDataKey] as string;
                _logService?.Error("素材库查询失败。", exception);
                LoadErrorMessage = "无法加载当前素材集合。请检查数据目录权限或稍后重试。";
                Status = LoadErrorMessage;
                if (initializationAttempt is int attempt) RecordLoadState("query-error", attempt);
            }
        }
        finally
        {
            if (generation == Volatile.Read(ref _queryGeneration))
            {
                IsLoading = false;
                NotifyContentState();
                if (initializationAttempt is int attempt)
                    RecordLoadState(outcome switch
                    {
                        AssetLibraryRefreshOutcome.Completed => "query-completed",
                        AssetLibraryRefreshOutcome.Failed => "error-visible",
                        AssetLibraryRefreshOutcome.Canceled => "query-canceled",
                        _ => "query-superseded"
                    }, attempt);
            }
        }
        return outcome;
    }

    private async Task LoadMoreAsync()
    {
        var statusBefore = Status;
        if (!TryBeginLoadMore(out var requestGeneration, out var queryGeneration, out var cursor, out var cancellation)) return;
        try
        {
            if (_visualResultMode == VisualResultMode.Filter && _visualFilter is not null)
            {
                var visual = await _visualQuery.QueryAsync(new(BuildQuery() with { Cursor = null }, _visualFilter, 120, cursor), cancellation.Token);
                EnsureCurrentLoadMore(requestGeneration, queryGeneration, cursor, cancellation.Token);
                if (string.Equals(visual.NextCursor, cursor, StringComparison.Ordinal))
                    throw new InvalidOperationException("分页游标未前进。");
                AddLoadMoreCards(visual.Items.Select(item => item.Asset));
                SetNextCursor(visual.NextCursor);
            }
            else
            {
                var page = await _repository.QueryAsync(BuildQuery(cursor), cancellation.Token);
                EnsureCurrentLoadMore(requestGeneration, queryGeneration, cursor, cancellation.Token);
                if (!string.IsNullOrWhiteSpace(page.RegexError)) throw new InvalidOperationException(page.RegexError);
                if (string.Equals(page.NextCursor, cursor, StringComparison.Ordinal))
                    throw new InvalidOperationException("分页游标未前进。");
                AddLoadMoreCards(page.Items);
                SetNextCursor(page.NextCursor);
            }
            EnsureCurrentLoadMoreGeneration(requestGeneration, queryGeneration, cancellation.Token);
            Status = $"已加载 {AssetCards.Count:N0} 个素材";
            OnPropertyChanged(nameof(VisibleCount));
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            if (IsCurrentLoadMore(requestGeneration, queryGeneration, cursor)) Status = statusBefore;
        }
        catch (Exception exception)
        {
            if (!IsCurrentLoadMore(requestGeneration, queryGeneration, cursor)) return;
            _logService?.Error("加载更多素材失败。", exception);
            LoadMoreErrorMessage = "无法加载更多素材，请重试。";
            Status = LoadMoreErrorMessage;
        }
        finally
        {
            FinishLoadMore(cancellation);
        }
    }

    private bool TryBeginLoadMore(out long requestGeneration, out long queryGeneration, out string cursor, out CancellationTokenSource cancellation)
    {
        lock (_loadMoreSync)
        {
            requestGeneration = 0;
            queryGeneration = 0;
            cursor = string.Empty;
            cancellation = null!;
            if (!CanLoadMore || _loadMoreCancellation is not null) return false;
            cursor = _nextCursor!;
            queryGeneration = Volatile.Read(ref _queryGeneration);
            requestGeneration = Interlocked.Increment(ref _loadMoreGeneration);
            cancellation = CancellationTokenSource.CreateLinkedTokenSource(_lifetimeCancellation.Token);
            _loadMoreCancellation = cancellation;
        }
        LoadMoreErrorMessage = string.Empty;
        IsLoadingMore = true;
        Status = "正在加载更多素材…";
        return true;
    }

    private void CancelLoadMoreRequest()
    {
        CancellationTokenSource? cancellation;
        lock (_loadMoreSync)
        {
            Interlocked.Increment(ref _loadMoreGeneration);
            cancellation = _loadMoreCancellation;
        }
        cancellation?.Cancel();
    }

    private bool IsCurrentLoadMoreGeneration(long requestGeneration, long queryGeneration) =>
        requestGeneration == Volatile.Read(ref _loadMoreGeneration) &&
        queryGeneration == Volatile.Read(ref _queryGeneration);

    private bool IsCurrentLoadMore(long requestGeneration, long queryGeneration, string cursor) =>
        IsCurrentLoadMoreGeneration(requestGeneration, queryGeneration) &&
        string.Equals(cursor, _nextCursor, StringComparison.Ordinal);

    private void EnsureCurrentLoadMore(long requestGeneration, long queryGeneration, string cursor, CancellationToken cancellationToken)
    {
        if (!IsCurrentLoadMore(requestGeneration, queryGeneration, cursor))
            throw new OperationCanceledException("分页请求已过期。", cancellationToken);
    }

    private void EnsureCurrentLoadMoreGeneration(long requestGeneration, long queryGeneration, CancellationToken cancellationToken)
    {
        if (!IsCurrentLoadMoreGeneration(requestGeneration, queryGeneration))
            throw new OperationCanceledException("分页请求已过期。", cancellationToken);
    }

    private void AddLoadMoreCards(IEnumerable<AssetItem> assets)
    {
        var existing = AssetCards.Select(card => card.Asset.AssetId).ToHashSet();
        foreach (var asset in assets)
            if (existing.Add(asset.AssetId))
                AssetCards.Add(new(asset) { Owner = this, TagSummary = GetP2TagSummary(asset.AssetId) });
        NotifyContentState();
    }

    private void FinishLoadMore(CancellationTokenSource cancellation)
    {
        var ownsRequest = false;
        lock (_loadMoreSync)
        {
            if (ReferenceEquals(_loadMoreCancellation, cancellation))
            {
                _loadMoreCancellation = null;
                ownsRequest = true;
            }
        }
        if (!ownsRequest) return;
        cancellation.Dispose();
        IsLoadingMore = false;
        NotifyLoadMoreState();
    }

    private async Task ImportAsync()
    {
        _importDiagnostics.Snapshot.ImportCommandEntered = true;
        _importDiagnostics.Save();
        string[] selected = [];
        try
        {
            var dialog = new OpenFileDialog { Multiselect = true, Filter = "Images|*.jpg;*.jpeg;*.png;*.webp;*.tif;*.tiff;*.arw;*.cr2;*.cr3;*.nef;*.raf;*.dng|All files|*.*" };
            if (dialog.ShowDialog() != true) return;
            selected = dialog.FileNames.Where(IsSupportedReferencePath).ToArray();
            _importDiagnostics.Snapshot.PickerAccepted = true;
            _importDiagnostics.SetSource("file-picker", selected.Length, CountExtensions(selected));
            _importDiagnostics.Snapshot.RepositoryAssetCountBefore = (await _repository.QueryAsync(new(PageSize: 1))).TotalCount;
            _importDiagnostics.Snapshot.ImportServiceEntered = true;
            _importDiagnostics.Save();
            var result = await ImportWithDecisionsAsync(selected);
            _importDiagnostics.Snapshot.ImportedCount = result.ImportedCount;
            _importDiagnostics.Snapshot.SkippedCount = result.SkippedCount;
            _importDiagnostics.Snapshot.FailedCount = result.MissingCount;
            _importDiagnostics.Snapshot.RepositoryAssetCountAfter = (await _repository.QueryAsync(new(PageSize: 1))).TotalCount;
            _importDiagnostics.Save();
            Status = result.Cancelled ? "导入已取消" : $"已索引 {result.ImportedCount:N0} 项，跳过重复 {result.SkippedCount:N0} 项；未修改源文件。";
            await RefreshAsync();
        }
        catch (Exception exception)
        {
            _importDiagnostics.Snapshot.FailedCount = Math.Max(1, selected.Length);
            _importDiagnostics.Save();
            Status = $"导入失败（{exception.GetType().Name}）；未修改源文件。";
        }
    }

    public async Task ImportDroppedFilesAsync(IEnumerable<string> paths)
    {
        var selected = paths.Where(IsSupportedReferencePath).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        if (selected.Length == 0) { Status = "拖入内容中没有可索引的摄影素材。"; return; }
        try
        {
            var result = await ImportWithDecisionsAsync(selected);
            Status = $"已从资源管理器索引 {result.ImportedCount:N0} 项，跳过重复 {result.SkippedCount:N0} 项；未移动或修改源文件。";
            await RefreshAsync();
        }
        catch (Exception exception) { Status = $"拖入索引失败（{exception.GetType().Name}）；未修改源文件。"; }
    }

    public async Task ImportDemoDirectoryAsync(string directory)
    {
        _importDiagnostics.Snapshot.ImportCommandEntered = true;
        string[] files = [];
        try
        {
            files = Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories).Where(IsSupportedReferencePath).ToArray();
            _importDiagnostics.Snapshot.PickerAccepted = files.Length > 0;
            _importDiagnostics.SetSource("synthetic-directory-recursive", files.Length, CountExtensions(files));
            if (files.Length == 0) { _importDiagnostics.Snapshot.FailedCount++; _importDiagnostics.Save(); return; }
            _importDiagnostics.Snapshot.RepositoryAssetCountBefore = (await _repository.QueryAsync(new(PageSize: 1))).TotalCount;
            _importDiagnostics.Snapshot.ImportServiceEntered = true;
            _importDiagnostics.Save();
            var result = await _repository.ImportAsync(files.Select(path => new AssetImportRequest(path, ComputeContentHash: true)));
            _importDiagnostics.Snapshot.ImportedCount = result.ImportedCount;
            _importDiagnostics.Snapshot.SkippedCount = result.SkippedCount;
            _importDiagnostics.Snapshot.FailedCount = result.MissingCount;
            _importDiagnostics.Snapshot.RepositoryAssetCountAfter = (await _repository.QueryAsync(new(PageSize: 1))).TotalCount;
            _importDiagnostics.Save();
            Status = $"合成测试图库：新索引 {result.ImportedCount}，已存在 {result.SkippedCount}；未修改源文件。";
            await RefreshAsync();
        }
        catch (Exception exception)
        {
            _importDiagnostics.Snapshot.FailedCount = Math.Max(1, files.Length);
            _importDiagnostics.Save();
            Status = $"合成图库导入失败（{exception.GetType().Name}）；未修改源文件。";
        }
    }

    private static bool IsSupportedReferencePath(string path)
    {
        var extension = Path.GetExtension(path);
        return extension.Equals(".jpg", StringComparison.OrdinalIgnoreCase)
            || extension.Equals(".jpeg", StringComparison.OrdinalIgnoreCase)
            || extension.Equals(".png", StringComparison.OrdinalIgnoreCase)
            || extension.Equals(".tif", StringComparison.OrdinalIgnoreCase)
            || extension.Equals(".tiff", StringComparison.OrdinalIgnoreCase)
            || extension.Equals(".webp", StringComparison.OrdinalIgnoreCase)
            || extension.Equals(".arw", StringComparison.OrdinalIgnoreCase)
            || extension.Equals(".cr2", StringComparison.OrdinalIgnoreCase)
            || extension.Equals(".cr3", StringComparison.OrdinalIgnoreCase)
            || extension.Equals(".nef", StringComparison.OrdinalIgnoreCase)
            || extension.Equals(".raf", StringComparison.OrdinalIgnoreCase)
            || extension.Equals(".dng", StringComparison.OrdinalIgnoreCase);
    }

    private static Dictionary<string, int> CountExtensions(IEnumerable<string> paths) => paths
        .GroupBy(path => Path.GetExtension(path).ToLowerInvariant())
        .ToDictionary(group => group.Key, group => group.Count(), StringComparer.OrdinalIgnoreCase);

    private async Task NewFolderAsync()
    {
        var name = UniqueName(string.IsNullOrWhiteSpace(NewFolderName) ? "新建文件夹" : NewFolderName.Trim(), Folders.Where(x => x.ParentFolderId is null).Select(x => x.Name));
        var id = Guid.NewGuid();
        await _repository.SaveFolderAsync(new(id, null, name));
        NewFolderName = string.Empty; OrganizationFolderSearch = string.Empty;
        await RefreshFilterListsAsync(); SelectedFolder = Folders.First(folder => folder.FolderId == id);
        await RefreshAsync(); Status = $"已创建并选中文件夹：{name}；右键可重命名、移动或删除。";
    }
    private async Task NewSubfolderAsync()
    {
        if (SelectedFolder is not { } parent) return;
        var name = UniqueName(string.IsNullOrWhiteSpace(NewFolderName) ? "子文件夹" : NewFolderName.Trim(), Folders.Where(x => x.ParentFolderId == parent.FolderId).Select(x => x.Name));
        var id = Guid.NewGuid();
        await _repository.SaveFolderAsync(new(id, parent.FolderId, name));
        RememberFolderExpanded(parent.FolderId, true);
        NewFolderName = string.Empty; OrganizationFolderSearch = string.Empty;
        await RefreshFilterListsAsync(); SelectedFolder = Folders.First(folder => folder.FolderId == id);
        await RefreshAsync(); Status = $"已创建并选中子文件夹：{parent.Name} / {name}";
    }
    private async Task BatchFolderAsync() { var result = await _repository.BatchCreateFoldersAsync("人体/身体\n人体/宗教\n参考/白棚\n参考/黑色\n灯光/硬光"); await RefreshFilterListsAsync(); Status = $"批量创建 {result.Created.Count} 个层级文件夹"; }
    private async Task NewTagAsync() { var tags = await _repository.BatchCreateTagsAsync(string.IsNullOrWhiteSpace(TagInput) ? "新标签" : TagInput); TagInput = string.Empty; await RefreshFilterListsAsync(); Status = $"已创建/找到 {tags.Count} 个标签"; }
    private async Task ApplyTagsAsync() { var tags = await _repository.BatchCreateTagsAsync(TagInput); var result = await _repository.AddTagsAsync(SelectedAssets.Select(x => x.AssetId), tags.Select(x => x.TagId)); RememberBrowserMutationResult(result); Status = $"已为 {SelectionCount} 项添加 {tags.Count} 个标签"; TagInput = string.Empty; await RefreshFilterListsAsync(); await RefreshSelectionSummaryAsync(); RaiseActions(); }
    private async Task AddFolderAsync() { await ApplyFoldersAsync([SelectedFolder!.FolderId]); }

    public async Task ApplyFoldersAsync(IEnumerable<Guid> folderIds)
    {
        var ids = folderIds.Distinct().ToArray(); if (ids.Length == 0 || SelectedAssets.Count == 0) return;
        var result = await _repository.AddToFoldersAsync(SelectedAssets.Select(x => x.AssetId), ids);
        foreach (var folderId in ids) { var folder = Folders.FirstOrDefault(x => x.FolderId == folderId); if (folder is not null) { RecentFolders.Remove(folder); RecentFolders.Insert(0, folder); while (RecentFolders.Count > 6) RecentFolders.RemoveAt(RecentFolders.Count - 1); } }
        _lastFolderIds = ids; RememberBrowserMutationResult(result); Status = $"已添加 {result.ChangedCount} 项 membership 到 {ids.Length} 个文件夹"; RaiseActions();
    }

    public async Task RepeatLastFolderMembershipAsync() { if (_lastFolderIds.Count == 0) { Status = "Shift+D：尚无上一次文件夹分类"; return; } await ApplyFoldersAsync(_lastFolderIds); Status = $"已重复上次分类：{_lastFolderIds.Count} 个文件夹"; }
    public async Task RateSelectedAsync(int rating)
    {
        rating = Math.Clamp(rating, 0, 5);
        if (SelectedAssets.Count == 1 && SelectedAssets[0].Rating == rating) rating = 0;
        await ApplyUserAnnotationsAsync(SelectedAssets.ToArray(),rating:rating);
        RaiseActions();
    }
    private async Task UndoAsync()
    {
        if (!_browserCommands.CanUndo) return;
        Status = await _browserCommands.UndoAsync(_lifetimeCancellation.Token) ? "已撤销上一项素材库操作" : "撤销记录已失效";
        LastUndoToken = _browserCommands.UndoToken;
        await RefreshFilterListsAsync();
        RaiseActions();
        RaiseP2CommandStates();
    }

    private async Task SaveSmartFolderAsync()
    {
        if (!TryBuildSmartFolderEditorSave(out var folder, out var rules, out var validationError))
        {
            Status = validationError;
            return;
        }
        var savedFolder = await _repository.SaveSmartFolderAsync(folder, rules);
        var persistedRules = await _repository.ListSmartFolderRulesAsync(savedFolder.SmartFolderId);
        _smartFolderEditorId = savedFolder.SmartFolderId;
        _smartFolderEditorSnapshot = savedFolder;
        _smartFolderEditorRules = persistedRules;
        OnPropertyChanged(nameof(IsSmartFolderEditing));
        OnPropertyChanged(nameof(SmartFolderEditorStatus));
        await RefreshFilterListsAsync();
        Status = $"已保存智能文件夹：{folder.Name} · {SmartBuilderExplanation}";
        OnPropertyChanged(nameof(SmartBuilderExplanation));
    }

    private async Task RelinkAsync() { var dialog = new OpenFolderDialog { Title = "选择素材新的根目录", Multiselect = false }; if (dialog.ShowDialog() != true) return; var result = await _repository.RelinkMissingAssetsAsync(new(dialog.FolderName)); Status = $"已重新连接 {result.RelinkedCount} 项，仍缺失 {result.StillMissingCount} 项"; await RefreshAsync(); }

    private Task AnalyzeSelectionCanonicalAsync() => RunTrackedP3OperationAsync(AnalyzeCurrentSelectionAsync);

    private async Task AnalyzeCurrentSelectionAsync()
    {
        var asset = SelectedAssets.Count == 1 ? SelectedAssets[0] : null; if (asset is null) return;
        var generation = Interlocked.Increment(ref _analysisGeneration);
        using var owner = CancellationTokenSource.CreateLinkedTokenSource(_lifetimeCancellation.Token);
        var token = owner.Token;
        Interlocked.Exchange(ref _analysisCancellation, owner)?.Cancel();
        IsAnalyzing = true;
        try
        {
            var result = await _batchProcessor.AnalyzeInteractiveAsync(asset.AssetId, ct => WpfVisualAnalysisDecoder.DecodeAsync(asset, AssetVisualFeatureContract.PaletteSize, ct, AssetVisualFeatureContract.PaletteSort), token);
            if (!IsCurrentAnalysis(asset, generation)) return;
            var features = (await _featureStore.GetFeaturesAsync(asset.AssetId, token)).Summary;
            if (!IsCurrentAnalysis(asset, generation)) return;
            Analysis = result;
            SelectedFeatures = features;
            Status = "已重新分析当前照片的视觉特征";
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception exception)
        {
            if (IsCurrentAnalysis(asset, generation)) Status = $"视觉分析失败：{exception.Message}";
        }
        finally
        {
            Interlocked.CompareExchange(ref _analysisCancellation, null, owner);
            if (IsCurrentAnalysis(asset, generation)) { IsAnalyzing = false; RaiseVisualActions(); }
        }
    }

    private async Task ApplyVisualChipAsync(string? chip)
    {
        _visualResultMode = VisualResultMode.Filter;
        (VisualAssetFilter Filter, string Label) selected = chip switch
        {
            "Valid" => (new(State: AssetVisualFeatureState.Valid), "已分析"),
            "NotAnalyzed" => (new(State: AssetVisualFeatureState.NotAnalyzed), "未分析"),
            "Stale" => (new(State: AssetVisualFeatureState.Stale), "分析已过期"),
            "Red" => (new(DominantHue: new VisualHueRange(345, 15)), "主色：红"),
            "Green" => (new(DominantHue: new VisualHueRange(80, 160)), "主色：绿"),
            "Blue" => (new(DominantHue: new VisualHueRange(200, 260)), "主色：蓝"),
            "Neutral" => (new(Harmony: ColorHarmonyTendency.LowSaturationNeutral), "主色：中性色"),
            "LowSaturation" => (new(Saturation: SaturationTendency.Low), "低饱和"),
            "MediumSaturation" => (new(Saturation: SaturationTendency.Medium), "中饱和"),
            "LowKey" => (new(ToneKey: ToneKeyTendency.Low), "低调"),
            "MidKey" => (new(ToneKey: ToneKeyTendency.Mid), "中间调"),
            "HighKey" => (new(ToneKey: ToneKeyTendency.High), "高调"),
            "LowContrast" => (new(Contrast: ContrastTendency.Low), "低对比"),
            "MediumContrast" => (new(Contrast: ContrastTendency.Medium), "中对比"),
            "HighContrast" => (new(Contrast: ContrastTendency.High), "高对比"),
            "HighSaturation" => (new(Saturation: SaturationTendency.High), "高饱和"),
            "Warm" => (new(WarmCool: WarmCoolTendency.Warm), "暖色倾向"),
            "NeutralWarmCool" => (new(WarmCool: WarmCoolTendency.Neutral), "中性冷暖"),
            "Cool" => (new(WarmCool: WarmCoolTendency.Cool), "冷色倾向"),
            "NarrowSpan" => (new(MaximumLumaSpread: VisualClassificationThresholds.NarrowLuminanceSpanMaximum), "窄亮度跨度"),
            "MediumSpan" => (new(MinimumLumaSpread: VisualClassificationThresholds.NarrowLuminanceSpanMaximum, MaximumLumaSpread: VisualClassificationThresholds.MediumLuminanceSpanMaximum), "中亮度跨度"),
            "WideSpan" => (new(MinimumLumaSpread: VisualClassificationThresholds.MediumLuminanceSpanMaximum), "宽亮度跨度"),
            "LowBlackClip" => (new(MaximumBlackClipRatio: .02), "暗部剪切少"),
            "LowWhiteClip" => (new(MaximumWhiteClipRatio: .02), "高光剪切少"),
            _ => (new(State: AssetVisualFeatureState.Valid), "已分析")
        };
        var key = chip ?? "Valid";
        var exclusiveGroup = GetVisualChipGroup(key);
        if (exclusiveGroup is not null)
        {
            foreach (var peer in ActiveVisualChips.Where(item => GetVisualChipGroup(item.Key) == exclusiveGroup).ToArray())
            {
                ActiveVisualChips.Remove(peer);
                _visualFilterStack.Remove(peer.Filter);
            }
        }
        var existing = ActiveVisualChips.FirstOrDefault(item => item.Key == key);
        if (existing is not null) { ActiveVisualChips.Remove(existing); _visualFilterStack.Remove(existing.Filter); }
        ActiveVisualChips.Add(new(key, selected.Label, selected.Filter)); _visualFilterStack.Add(selected.Filter); _visualFilter = CombineVisualFilters(_visualFilterStack);
        UpdateActiveVisualLabel(); AddVisualSearchHistory(VisualSearchKind.Filter, selected.Label, key);
        NotifyVisualMode(); await RefreshAsync();
    }

    private static string? GetVisualChipGroup(string key) => key switch
    {
        "Valid" or "NotAnalyzed" or "Stale" => "state",
        "Red" or "Green" or "Blue" or "Neutral" => "hue",
        "LowSaturation" or "MediumSaturation" or "HighSaturation" => "saturation",
        "LowKey" or "MidKey" or "HighKey" => "tone",
        "LowContrast" or "MediumContrast" or "HighContrast" => "contrast",
        "Warm" or "NeutralWarmCool" or "Cool" => "warm-cool",
        "NarrowSpan" or "MediumSpan" or "WideSpan" => "luma-span",
        _ => null
    };

    private async Task RemoveVisualChipAsync(string? key)
    {
        var chip = ActiveVisualChips.FirstOrDefault(item => item.Key == key); if (chip is null) return;
        ActiveVisualChips.Remove(chip); _visualFilterStack.Remove(chip.Filter);
        _visualFilter = _visualFilterStack.Count == 0 ? null : CombineVisualFilters(_visualFilterStack);
        _visualResultMode = _visualFilter is null ? VisualResultMode.None : VisualResultMode.Filter;
        UpdateActiveVisualLabel(); NotifyVisualMode(); await RefreshAsync();
    }

    private async Task ClearVisualModeAsync()
    {
        ResetVisualModeState();
        await RefreshAsync();
    }

    private void ResetVisualModeState()
    {
        _visualResultMode = VisualResultMode.None;
        _visualFilter = null;
        _visualFilterStack.Clear();
        ActiveVisualChips.Clear();
        _similarityQuery = null;
        _colorQuery = null;
        _visualMatchByAsset.Clear();
        VisualModeLabel = string.Empty;
        NotifyVisualMode();
    }

    private async Task FindSimilarAsync()
    {
        var asset = SelectedAssets.Count == 1 ? SelectedAssets[0] : null; if (asset is null) return;
        CancelLoadMoreRequest(); _queryCancellation?.Cancel(); _queryCancellation?.Dispose(); _queryCancellation = new(); var token = _queryCancellation.Token; var generation = Interlocked.Increment(ref _queryGeneration);
        try
        {
            _similarityQuery = new(asset.AssetId, BuildQuery(), 100);
            var matches = await _visualQuery.FindSimilarAsync(_similarityQuery, token);
            if (generation != Volatile.Read(ref _queryGeneration)) return;
            _visualResultMode = VisualResultMode.Similarity; VisualModeLabel = $"与 {asset.DisplayName} 相似"; _visualFilter = null;
            SetSimilarityMatches(matches); SetNextCursor(null); Status = $"临时相似结果 · {matches.Count} 项 · {matches.FirstOrDefault()?.Scores.Explanation}"; NotifyVisualMode(); OnPropertyChanged(nameof(VisibleCount));
            AddVisualSearchHistory(VisualSearchKind.Similarity, VisualModeLabel, asset.AssetId.ToString("D"));
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (NotSupportedException exception) { Status = $"当前范围不能用于视觉相似查询：{exception.Message}"; }
    }

    private async Task SearchColorAsync()
    {
        if (!TryParseRgb(TargetColor, out var color)) { Status = "目标颜色格式错误，请输入 #RRGGBB"; return; }
        CancelLoadMoreRequest(); _queryCancellation?.Cancel(); _queryCancellation?.Dispose(); _queryCancellation = new(); var token = _queryCancellation.Token; var generation = Interlocked.Increment(ref _queryGeneration);
        try
        {
            var filter = new VisualAssetFilter(PaletteColor: VisualAnalysisEngine.ToLab(color), MaximumDeltaE: ColorTolerance);
            _colorQuery = new(BuildQuery(), filter, 100);
            var matches = await _visualQuery.SearchByColorAsync(_colorQuery, token);
            if (generation != Volatile.Read(ref _queryGeneration)) return;
            _visualResultMode = VisualResultMode.Color; _visualFilter = null; VisualModeLabel = $"颜色 {TargetColor} · 范围 {ColorTolerance:F0}";
            SetColorMatches(matches); SetNextCursor(null); Status = $"颜色筛选 · {matches.Count} 项"; NotifyVisualMode(); OnPropertyChanged(nameof(VisibleCount));
            AddVisualSearchHistory(VisualSearchKind.Color, VisualModeLabel, $"{TargetColor}|{ColorTolerance:F2}");
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (NotSupportedException exception) { Status = $"当前范围不能用于颜色查询：{exception.Message}"; }
    }

    private Task SearchPaletteColorAsync(string? hex)
    {
        if (string.IsNullOrWhiteSpace(hex)) return Task.CompletedTask;
        TargetColor = hex; return Task.CompletedTask;
    }

    private async Task FindPaletteSimilarAsync()
    {
        var asset = SelectedAssets.Count == 1 ? SelectedAssets[0] : null;
        if (asset is null || Analysis is null) return;
        CancelLoadMoreRequest(); _queryCancellation?.Cancel(); _queryCancellation?.Dispose(); _queryCancellation = new(); var token = _queryCancellation.Token; var generation = Interlocked.Increment(ref _queryGeneration);
        try
        {
            _similarityQuery = new(asset.AssetId, BuildQuery(), 100, VisualSimilarityMode.Palette);
            var matches = await _visualQuery.FindSimilarAsync(_similarityQuery, token);
            if (generation != Volatile.Read(ref _queryGeneration)) return;
            _visualResultMode = VisualResultMode.Similarity; _visualFilter = null; VisualModeLabel = $"与 {asset.DisplayName} 配色相近";
            SetSimilarityMatches(matches); SetNextCursor(null); Status = $"临时配色相似结果 · {matches.Count} 项 · Top 5 Palette + Weight"; NotifyVisualMode(); OnPropertyChanged(nameof(VisibleCount));
            AddVisualSearchHistory(VisualSearchKind.Palette, VisualModeLabel, asset.AssetId.ToString("D"));
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (NotSupportedException exception) { Status = $"当前范围不能用于配色查询：{exception.Message}"; }
    }

    private async Task ApplyAdvancedVisualFilterAsync()
    {
        _visualResultMode = VisualResultMode.Filter;
        var filter = new VisualAssetFilter(MinimumContrast: MinimumVisualValue, MaximumContrast: MaximumVisualValue);
        var existing = ActiveVisualChips.FirstOrDefault(item => item.Key == "AdvancedContrast");
        if (existing is not null) { ActiveVisualChips.Remove(existing); _visualFilterStack.Remove(existing.Filter); }
        var label = $"对比 {MinimumVisualValue:F2}–{MaximumVisualValue:F2}";
        ActiveVisualChips.Add(new("AdvancedContrast", label, filter)); _visualFilterStack.Add(filter); _visualFilter = CombineVisualFilters(_visualFilterStack);
        UpdateActiveVisualLabel(); AddVisualSearchHistory(VisualSearchKind.Filter, label, $"contrast:{MinimumVisualValue:F3}..{MaximumVisualValue:F3}"); NotifyVisualMode(); await RefreshAsync();
    }

    private static bool TryParseRgb(string value, out VisualRgb24 color)
    {
        color = default; var text = value.Trim().TrimStart('#');
        if (text.Length != 6 || !byte.TryParse(text[..2], System.Globalization.NumberStyles.HexNumber, null, out var red) || !byte.TryParse(text[2..4], System.Globalization.NumberStyles.HexNumber, null, out var green) || !byte.TryParse(text[4..], System.Globalization.NumberStyles.HexNumber, null, out var blue)) return false;
        color = new(red, green, blue); return true;
    }

    private static VisualAssetFilter CombineVisualFilters(IEnumerable<VisualAssetFilter> filters)
    {
        var items = filters.ToArray();
        return new(
            State: items.Select(item => item.State).LastOrDefault(value => value is not null),
            DominantHue: items.Select(item => item.DominantHue).LastOrDefault(value => value is not null),
            Harmony: items.Select(item => item.Harmony).LastOrDefault(value => value is not null),
            ToneKey: items.Select(item => item.ToneKey).LastOrDefault(value => value is not null),
            Contrast: items.Select(item => item.Contrast).LastOrDefault(value => value is not null),
            Saturation: items.Select(item => item.Saturation).LastOrDefault(value => value is not null),
            WarmCool: items.Select(item => item.WarmCool).LastOrDefault(value => value is not null),
            MinimumAverageLuma: items.Max(item => item.MinimumAverageLuma), MaximumAverageLuma: items.Min(item => item.MaximumAverageLuma),
            MinimumContrast: items.Max(item => item.MinimumContrast), MaximumContrast: items.Min(item => item.MaximumContrast),
            MinimumAverageSaturation: items.Max(item => item.MinimumAverageSaturation), MaximumAverageSaturation: items.Min(item => item.MaximumAverageSaturation),
            MinimumMedianSaturation: items.Max(item => item.MinimumMedianSaturation), MaximumMedianSaturation: items.Min(item => item.MaximumMedianSaturation),
            MinimumLumaSpread: items.Max(item => item.MinimumLumaSpread), MaximumLumaSpread: items.Min(item => item.MaximumLumaSpread),
            MinimumShadowRatio: items.Max(item => item.MinimumShadowRatio), MinimumHighlightRatio: items.Max(item => item.MinimumHighlightRatio),
            MaximumBlackClipRatio: items.Min(item => item.MaximumBlackClipRatio), MaximumWhiteClipRatio: items.Min(item => item.MaximumWhiteClipRatio),
            MinimumWarmCoolMetric: items.Max(item => item.MinimumWarmCoolMetric), MaximumWarmCoolMetric: items.Min(item => item.MaximumWarmCoolMetric));
    }

    private async Task AnalyzeVisibleAsync()
    {
        _batchCancellation?.Cancel(); _batchCancellation?.Dispose(); _batchCancellation = new(); var token = _batchCancellation.Token;
        var assets = await ResolveBatchAssetsAsync(token);
        if (assets.Count == 0) { BatchStatus = "没有可分析的素材"; return; }
        IsBatchAnalyzing = true;
        try
        {
            await _taskOperationBridge.RunAsync(
                "素材库 · 批量视觉分析",
                async (context, engineToken) =>
                {
                    using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, engineToken);
                    var operationToken = linked.Token;
                    var selectedIds = SelectedAssets.Select(asset => asset.AssetId).ToHashSet();
                    var interactive = assets.Where(asset => selectedIds.Contains(asset.AssetId)).ToArray();
                    var background = assets.Where(asset => !selectedIds.Contains(asset.AssetId)).ToArray();
                    var succeeded = 0; var failed = 0; var cancelled = 0;

                    await context.ReportProgressAsync(0, "视觉分析排队", null,
                        new TaskResultSummary(assets.Count, 0, 0, 0, 0, 0, 0, 0), operationToken);

                    foreach (var asset in interactive)
                    {
                        operationToken.ThrowIfCancellationRequested();
                        try
                        {
                            await _batchProcessor.AnalyzeInteractiveAsync(asset.AssetId,
                                ct => WpfVisualAnalysisDecoder.DecodeAsync(asset, AssetVisualFeatureContract.PaletteSize, ct, AssetVisualFeatureContract.PaletteSort), operationToken);
                            succeeded++;
                        }
                        catch (OperationCanceledException) when (operationToken.IsCancellationRequested) { cancelled++; throw; }
                        catch { failed++; }

                        var completed = succeeded + failed + cancelled;
                        var summary = new TaskResultSummary(assets.Count, succeeded, failed, 0, cancelled, 0, 0, 0);
                        BatchStatus = $"Interactive {completed}/{assets.Count} · 成功 {succeeded} · 失败 {failed}";
                        await context.ReportProgressAsync(completed * 100d / assets.Count, "优先分析当前选择", asset.DisplayName, summary, operationToken);
                    }

                    if (background.Length > 0)
                    {
                        var progress = new Progress<VisualAnalysisBatchProgress>(value =>
                        {
                            var completed = interactive.Length + value.Completed;
                            var currentSucceeded = succeeded + value.Succeeded;
                            var currentFailed = failed + value.Failed;
                            var currentCancelled = cancelled + value.Cancelled;
                            BatchStatus = $"视觉批量分析 {completed}/{assets.Count} · 成功 {currentSucceeded} · 失败 {currentFailed} · 取消 {currentCancelled}";
                            var summary = new TaskResultSummary(assets.Count, currentSucceeded, currentFailed, 0, currentCancelled, 0, 0, 0);
                            _ = context.ReportProgressAsync(completed * 100d / assets.Count, "本地视觉分析", null, summary, CancellationToken.None);
                        });
                        var result = await _batchProcessor.ProcessAsync(background.Select(asset =>
                            new VisualAnalysisBatchItem(asset.AssetId, asset.ContentHash, VisualAnalysisPriority.Background,
                                ct => WpfVisualAnalysisDecoder.DecodeAsync(asset, AssetVisualFeatureContract.PaletteSize, ct, AssetVisualFeatureContract.PaletteSort))), progress, operationToken);
                        succeeded += result.Succeeded; failed += result.Failed; cancelled += result.CancelledCount;
                    }

                    var finalSummary = new TaskResultSummary(assets.Count, succeeded, failed, 0, cancelled, 0, 0, 0);
                    BatchStatus = $"批量完成：{assets.Count} 项 · 成功 {succeeded} · 失败 {failed} · 取消 {cancelled}";
                    await context.ReportProgressAsync(100, "视觉分析完成", null, finalSummary, CancellationToken.None);
                    return finalSummary;
                },
                inputSnapshot: $"asset-library scope={BatchScope}; count={assets.Count}",
                cancellationToken: CancellationToken.None);

            await RefreshAsync();
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            BatchStatus = "批量分析已取消";
        }
        catch (Exception exception)
        {
            BatchStatus = $"批量分析失败：{exception.Message}";
        }
        finally
        {
            IsBatchAnalyzing = false;
        }
    }

    private async Task<IReadOnlyList<AssetItem>> ResolveBatchAssetsAsync(CancellationToken cancellationToken)
    {
        if (!HasBatchScopePrerequisites(out var scope, out var error))
        {
            BatchStatus = error!;
            return [];
        }
        if (scope == VisualBatchScope.Selected) return SelectedAssets.ToArray();
        if (scope == VisualBatchScope.Current) return AssetCards.Select(card => card.Asset).ToArray();
        if (scope == VisualBatchScope.Filter && _visualResultMode is VisualResultMode.Similarity or VisualResultMode.Color)
            return AssetCards.Select(card => card.Asset).DistinctBy(asset => asset.AssetId).ToArray();
        if (scope == VisualBatchScope.Filter && _visualResultMode == VisualResultMode.Filter && _visualFilter is not null)
        {
            var filtered = new List<AssetItem>();
            string? visualCursor = null;
            do
            {
                cancellationToken.ThrowIfCancellationRequested();
                var page = await _visualQuery.QueryAsync(new VisualAssetQuery(BuildQuery() with { Cursor = null }, _visualFilter, 200, visualCursor), cancellationToken);
                filtered.AddRange(page.Items.Select(item => item.Asset));
                visualCursor = page.NextCursor;
            } while (visualCursor is not null);
            return filtered.DistinctBy(asset => asset.AssetId).ToArray();
        }
        var query = BuildQuery() with
        {
            PageSize = 500,
            FolderId = scope == VisualBatchScope.Folder ? SelectedFolder!.FolderId : BuildQuery().FolderId
        };
        var result = new List<AssetItem>(); string? cursor = null;
        do
        {
            cancellationToken.ThrowIfCancellationRequested();
            var page = await _repository.QueryAsync(query with { Cursor = cursor }, cancellationToken);
            result.AddRange(page.Items); cursor = page.NextCursor;
        } while (cursor is not null);
        return result.DistinctBy(asset => asset.AssetId).ToArray();
    }

    private Task CancelBatchAsync() { _batchCancellation?.Cancel(); BatchStatus = "正在取消批量视觉分析…"; return Task.CompletedTask; }

    private void SetSimilarityMatches(IEnumerable<VisualSimilarityMatch> matches)
    {
        var cards = matches.Select(match => new AssetVisualMatchView(match.Asset, match.Scores, null)
        {
            Owner = this,
            TagSummary = GetP2TagSummary(match.Asset.AssetId),
        }).ToArray();
        _visualMatchByAsset.Clear();
        foreach (var card in cards) _visualMatchByAsset[card.Asset.AssetId] = card;
        AssetCards.ReplaceAll(cards);
        ReconcileSelectionWithVisibleCards();
        NotifyContentState();
    }

    private void SetColorMatches(IEnumerable<VisualAssetMatch> matches)
    {
        var cards = matches.Select(match => new AssetVisualMatchView(match.Asset, null, match.ColorDeltaE)
        {
            Owner = this,
            TagSummary = GetP2TagSummary(match.Asset.AssetId),
        }).ToArray();
        _visualMatchByAsset.Clear();
        foreach (var card in cards) _visualMatchByAsset[card.Asset.AssetId] = card;
        AssetCards.ReplaceAll(cards);
        ReconcileSelectionWithVisibleCards();
        NotifyContentState();
    }

    private void SetAssetCards(IEnumerable<AssetItem> assets)
    {
        using var timing = AssetLibraryOperationTiming.Measure("viewmodel.cards");
        AssetCards.ReplaceAll(assets.Select(asset => new AssetVisualMatchView(asset)
        {
            Owner = this,
            TagSummary = GetP2TagSummary(asset.AssetId),
        }));
        _visualMatchByAsset.Clear();
        ReconcileSelectionWithVisibleCards();
        NotifyContentState();
        RefreshBatchScopeAvailability();
    }

    private void ReconcileSelectionWithVisibleCards()
    {
        var desiredIds = (_workspaceSettings.SelectedAssetIds.Count > 0
                ? _workspaceSettings.SelectedAssetIds
                : SelectedAssets.Select(asset => asset.AssetId))
            .ToHashSet();
        var previousById = SelectedAssets.ToDictionary(asset => asset.AssetId);
        var visibleById = AssetCards.ToDictionary(card => card.Asset.AssetId, card => card.Asset);
        var visibleSelection = desiredIds
            .Select(id => visibleById.GetValueOrDefault(id) ?? previousById.GetValueOrDefault(id))
            .Where(asset => asset is not null)
            .Cast<AssetItem>()
            .ToArray();

        if (!SelectedAssets.Select(asset => asset.AssetId).SequenceEqual(visibleSelection.Select(asset => asset.AssetId)))
            ApplySelectionState(visibleSelection, _workspaceSettings.SelectedAssetIds, replacePersistedIds: false);

        SelectionRestoreRequested?.Invoke(this, EventArgs.Empty);
    }

    private async Task ReconcilePersistedSelectionAsync(CancellationToken cancellationToken)
    {
        using var timing = AssetLibraryOperationTiming.Measure("viewmodel.selection-reconcile");
        var snapshot = _workspaceSettings.SelectedAssetIds.Distinct().ToArray();
        if (snapshot.Length == 0) return;
        // Only freshly queried cards prove membership. Cached selected records
        // can be stale or outside the current folder/tag/smart-folder result.
        var current = AssetCards.ToDictionary(card => card.Asset.AssetId, card => card.Asset);
        var missingIds = snapshot.Where(id => !current.ContainsKey(id)).ToArray();
        var query = BuildQuery() with { Cursor = null, PageSize = 500 };
        foreach (var chunk in missingIds.Chunk(500))
        {
            var restricted = query with { CandidateAssetIds = chunk };
            if (_visualResultMode == VisualResultMode.Filter && _visualFilter is not null)
            {
                string? cursor = null;
                do
                {
                    var page = await _visualQuery.QueryAsync(new(restricted, _visualFilter, 500, cursor), cancellationToken);
                    foreach (var match in page.Items) current[match.Asset.AssetId] = match.Asset;
                    cursor = page.NextCursor;
                } while (cursor is not null);
            }
            else if (_visualResultMode == VisualResultMode.None)
            {
                var page = await Task.Run(() => _repository.QueryAsync(restricted, cancellationToken), cancellationToken);
                foreach (var asset in page.Items) current[asset.AssetId] = asset;
            }
            // Similarity/color results are bounded, fully materialized lists.
        }
        cancellationToken.ThrowIfCancellationRequested();
        var resolved = snapshot.Where(current.ContainsKey).Select(id => current[id]).ToArray();
        if (!_workspaceSettings.SelectedAssetIds.SequenceEqual(snapshot)) return;
        ApplySelectionState(resolved, resolved.Select(asset => asset.AssetId).ToArray(), replacePersistedIds: true);
        SelectionRestoreRequested?.Invoke(this, EventArgs.Empty);
        await Task.WhenAll(_selectionSummaryTask, _p2InspectorTask);
    }

    private void UpdateActiveVisualLabel() => VisualModeLabel = string.Join(" + ", ActiveVisualChips.Select(chip => chip.Label));

    private void AddVisualSearchHistory(VisualSearchKind kind, string label, string parameters)
    {
        VisualSearchHistory.Insert(0, new(kind, label, parameters, DateTimeOffset.UtcNow));
        while (VisualSearchHistory.Count > 10) VisualSearchHistory.RemoveAt(VisualSearchHistory.Count - 1);
    }

    private void NotifyVisualMode() { OnPropertyChanged(nameof(IsTemporaryVisualMode)); NotifyContentState(); ClearVisualModeCommand.RaiseCanExecuteChanged(); UpdateP2QuerySummary(AssetCards.Count); }
    private void RaiseVisualActions() { AnalyzeSelectionCommand.RaiseCanExecuteChanged(); RefreshBatchScopeAvailability(); CancelBatchCommand.RaiseCanExecuteChanged(); FindSimilarCommand.RaiseCanExecuteChanged(); }

    private void RaiseWorkspaceCommandStates()
    {
        RefreshCommand.RaiseCanExecuteChanged();
        RetryLoadCommand.RaiseCanExecuteChanged();
        ImportCommand.RaiseCanExecuteChanged();
        LoadMoreCommand.RaiseCanExecuteChanged();
        NewFolderCommand.RaiseCanExecuteChanged();
        NewSubfolderCommand.RaiseCanExecuteChanged();
        BatchFolderCommand.RaiseCanExecuteChanged();
        NewTagCommand.RaiseCanExecuteChanged();
        ApplyTagsCommand.RaiseCanExecuteChanged();
        AddFolderCommand.RaiseCanExecuteChanged();
        UndoCommand.RaiseCanExecuteChanged();
        SaveSmartFolderCommand.RaiseCanExecuteChanged();
        RelinkCommand.RaiseCanExecuteChanged();
        RateCommand.RaiseCanExecuteChanged();
        VisualChipCommand.RaiseCanExecuteChanged();
        ClearVisualModeCommand.RaiseCanExecuteChanged();
        FindSimilarCommand.RaiseCanExecuteChanged();
        AnalyzeSelectionCommand.RaiseCanExecuteChanged();
        AnalyzeVisibleCommand.RaiseCanExecuteChanged();
        CancelBatchCommand.RaiseCanExecuteChanged();
        SearchColorCommand.RaiseCanExecuteChanged();
        SearchPaletteColorCommand.RaiseCanExecuteChanged();
        FindPaletteSimilarCommand.RaiseCanExecuteChanged();
        ApplyAdvancedVisualFilterCommand.RaiseCanExecuteChanged();
        RemoveVisualChipCommand.RaiseCanExecuteChanged();
        RaiseP3SmartFolderCommands();
        RaiseP3TagCommands();
        PreviewP3BatchMetadataCommand?.RaiseCanExecuteChanged();
        OpenProjectPickerCommand?.RaiseCanExecuteChanged(); OpenBookingPickerCommand?.RaiseCanExecuteChanged();
        SelectionToolCommand?.RaiseCanExecuteChanged(); OnPropertyChanged(nameof(QuickToolHints)); SaveInspectorDetailsCommand?.RaiseCanExecuteChanged();
        ApplyInspectorColorCommand?.RaiseCanExecuteChanged(); AddInspectorFolderCommand?.RaiseCanExecuteChanged(); AddInspectorTagsCommand?.RaiseCanExecuteChanged();
    }

    private bool IsCurrentAnalysis(AssetItem asset, long generation) =>
        !P3ShutdownStarted && generation == Volatile.Read(ref _analysisGeneration) &&
        SelectedAssets.Count == 1 &&
        SelectedAssets[0].AssetId == asset.AssetId;

    private bool CanAnalyzeVisible() => AssetCards.Count > 0 && !IsBatchAnalyzing && HasBatchScopePrerequisites(out _, out _);

    private bool HasBatchScopePrerequisites(out VisualBatchScope scope, out string? error)
    {
        if (!Enum.TryParse(BatchScope, true, out scope))
        {
            error = "批量分析未开始：未知分析范围";
            return false;
        }
        if (scope == VisualBatchScope.Selected && SelectedAssets.Count == 0)
        {
            error = "批量分析未开始：请先选择素材";
            return false;
        }
        if (scope == VisualBatchScope.Folder && SelectedFolder is null)
        {
            error = "批量分析未开始：请先选择文件夹";
            return false;
        }
        error = null;
        return true;
    }

    private void RefreshBatchScopeAvailability()
    {
        AnalyzeVisibleCommand.RaiseCanExecuteChanged();
        if (!HasBatchScopePrerequisites(out _, out var error)) BatchStatus = error!;
        else if (BatchStatus.StartsWith("批量分析未开始：", StringComparison.Ordinal)) BatchStatus = string.Empty;
    }

    private async Task RefreshSelectionSummaryAsync()
    {
        using var timing = AssetLibraryOperationTiming.Measure("viewmodel.tag-summary");
        var generation = ++_selectionSummaryGeneration;
        var ids = SelectedAssets.Select(x => x.AssetId).ToArray();
        SelectedTagSummary.Clear();
        if (ids.Length == 0) return;
        try
        {
            var items = await Task.Run(() => _repository.GetTagUsageSummaryAsync(ids, _lifetimeCancellation.Token), _lifetimeCancellation.Token);
            if (generation != _selectionSummaryGeneration || !SelectedAssets.Select(x => x.AssetId).SequenceEqual(ids)) return;
            foreach (var item in items) SelectedTagSummary.Add(item);
        }
        catch (OperationCanceledException) when (_lifetimeCancellation.IsCancellationRequested) { }
    }
    private Task RefreshSelectedFeaturesAsync(AssetItem asset) => RunTrackedP3OperationAsync(async () =>
    {
        var token = _lifetimeCancellation.Token;
        var generation = Volatile.Read(ref _analysisGeneration);
        try
        {
            var features = await _featureStore.GetFeaturesAsync(asset.AssetId, token);
            if (IsCurrentAnalysis(asset, generation)) SelectedFeatures = features.Summary;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (KeyNotFoundException) { if (IsCurrentAnalysis(asset, generation)) SelectedFeatures = null; }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or Microsoft.Data.Sqlite.SqliteException)
        {
            if (IsCurrentAnalysis(asset, generation)) SelectedFeatures = null;
            _logService?.Error("无法读取已保存的照片特征。", exception);
        }
    });
    private async Task RefreshFilterListsAsync(
        CancellationToken cancellationToken = default,
        bool refreshTagSummaryCache = true)
    {
        using var timing = AssetLibraryOperationTiming.Measure("viewmodel.organizations");
        var data = await Task.Run(async () => (
            Folders: await _repository.ListFoldersAsync(cancellationToken: cancellationToken),
            Tree: await _repository.GetFolderTreeAsync(cancellationToken: cancellationToken),
            Tags: await _repository.ListTagsAsync(cancellationToken: cancellationToken),
            Groups: await _repository.ListTagGroupsAsync(cancellationToken: cancellationToken),
            Smart: await _repository.ListSmartFoldersAsync(cancellationToken: cancellationToken)), cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        Folders.Clear(); foreach (var folder in data.Folders) Folders.Add(folder); RefreshClassifierFolders();
        FolderTree.Clear(); foreach (var node in data.Tree) FolderTree.Add(node);
        Tags.Clear(); foreach (var tag in data.Tags) Tags.Add(tag); TagGroups.Clear(); foreach (var group in data.Groups) TagGroups.Add(group);
        OnPropertyChanged(nameof(P3FolderReferenceOptions)); OnPropertyChanged(nameof(P3TagReferenceOptions));
        SmartFolders.Clear(); foreach (var folder in data.Smart) SmartFolders.Add(folder);
        FavoriteFolders.Clear(); foreach (var folder in Folders.Where(x => !string.IsNullOrWhiteSpace(x.Color)).Take(6)) FavoriteFolders.Add(folder);
        await RefreshP2OrganizationAsync(cancellationToken, data.Tree, refreshTagSummaryCache);
    }
    private void RefreshClassifierFolders() { ClassifierFolders.Clear(); foreach (var folder in Folders.Where(x => string.IsNullOrWhiteSpace(FolderSearch) || x.Name.Contains(FolderSearch, StringComparison.OrdinalIgnoreCase))) ClassifierFolders.Add(folder); }
    private async Task SeedPreviewStructureAsync() { await _repository.BatchCreateFoldersAsync("人体/身体\n人体/宗教\n参考/白棚\n参考/黑色\n灯光/硬光\n灯光/柔光"); var groups = new[] { new TagGroup(Guid.NewGuid(), "人物"), new TagGroup(Guid.NewGuid(), "视觉"), new TagGroup(Guid.NewGuid(), "概念") }; foreach (var group in groups) await _repository.SaveTagGroupAsync(group); await _repository.BatchCreateTagsAsync("人体,身体,宗教,凝视", groups[2].TagGroupId); await _repository.BatchCreateTagsAsync("红,蓝,绿色", groups[1].TagGroupId); await RefreshFilterListsAsync(); }

    public void ClearFilters()
    {
        StopSearchDebounce();
        ResetVisualModeState();
        SetActiveCollectionWithoutRefresh(AssetLibrarySystemCollection.AllAssets);
        _selectedFolder = null;
        _selectedTag = null;
        ClearSmartFolderSelectionState();
        _searchText = string.Empty;
        _workspaceSettings.SelectedFolderId = null;
        _workspaceSettings.SelectedTagId = null;
        _workspaceSettings.SelectedSmartFolderId = null;
        _workspaceSettings.SearchText = string.Empty;
        _filteredProject = null;
        _relationshipFilterAssetIds = null;
        _relationshipFilterDescription = null;
        OnPropertyChanged(nameof(SearchText));
        OnPropertyChanged(nameof(SelectedFolder));
        OnPropertyChanged(nameof(SelectedTag));
        OnPropertyChanged(nameof(SelectedSmartFolder));
        OnPropertyChanged(nameof(IsVisualQueryScopeSupported));
        OnPropertyChanged(nameof(VisualQueryScopeStatus));
        NotifyContentState();
        RaiseActions();
        RefreshBatchScopeAvailability();
        ClearP3QueryState();
        _ = RefreshAsync();
    }
    public void FocusFolderClassifier() => Status = "F：快速分类器已打开；↑↓选择、Space多选、Enter确认、Esc关闭";
    private AssetLibraryQuery BuildQuery(string? cursor = null)
    {
        int? minimumRating = int.TryParse(MinimumRatingFilterText, out var rating) ? Math.Clamp(rating, 0, 5) : null;
        DateTimeOffset? addedFrom = DateTimeOffset.TryParse(AddedFromFilterText, out var from) ? from : null;
        DateTimeOffset? addedTo = DateTimeOffset.TryParse(AddedToFilterText, out var to) ? to : null;
        var source = AssetLibrarySystemCollections.CreateQuery(ActiveCollection);
        return source with
        {
            SearchText = SearchText,
            FolderId = SelectedFolder?.FolderId,
            TagId = SelectedTag?.TagId,
            MinimumRating = minimumRating ?? source.MinimumRating,
            FileNameRegex = string.IsNullOrWhiteSpace(FileNameRegexFilterText) ? null : FileNameRegexFilterText,
            SmartFolderId = SelectedSmartFolder?.SmartFolderId,
            PageSize = 500,
            Cursor = cursor,
            AddedFrom = addedFrom,
            AddedTo = addedTo,
            SortField = SortField,
            SortDirection = SortDirection,
            Document = GetP3QueryDocumentForExecution(),
            CandidateAssetIds = _relationshipFilterAssetIds
        };
    }
#if ASSET_LIBRARY_P3_AUTOMATED_ACCEPTANCE
    private P3AcceptanceQueryBarrier? _p3AcceptanceQueryBarrier;
    private P3AcceptanceQueryBarrier? _p3AcceptanceLastQueryBarrier;
    private long _p3AcceptancePublishedQueryGeneration;
    internal long P3AcceptanceQueryGeneration => Volatile.Read(ref _queryGeneration);
    internal long P3AcceptancePublishedQueryGeneration => Volatile.Read(ref _p3AcceptancePublishedQueryGeneration);
    internal IReadOnlyList<Guid> P3AcceptancePublishedAssetIds => AssetCards.Select(card => card.Asset.AssetId).ToArray();
    internal AssetLibraryQuery CaptureP3AcceptanceQuery() => BuildQuery();
    internal void ArmP3AcceptanceQueryCancellationBarrier()
    {
        var barrier = new P3AcceptanceQueryBarrier();
        if (Interlocked.CompareExchange(ref _p3AcceptanceQueryBarrier, barrier, null) is not null)
            throw new InvalidOperationException("A P3 acceptance query barrier is already armed.");
        _p3AcceptanceLastQueryBarrier = barrier;
    }
    internal Task WaitForP3AcceptanceBlockedQueryAsync() =>
        (_p3AcceptanceLastQueryBarrier ?? throw new InvalidOperationException("No P3 acceptance query barrier is armed.")).Entered.Task;
    internal void ReleaseP3AcceptanceQueryBarrier() => _p3AcceptanceLastQueryBarrier?.Release.TrySetResult(true);
    internal bool P3AcceptanceBlockedQueryCancellationObserved => _p3AcceptanceLastQueryBarrier?.CancellationObserved == true;
    private sealed class P3AcceptanceQueryBarrier
    {
        internal TaskCompletionSource<bool> Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal TaskCompletionSource<bool> Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal bool CancellationObserved { get; set; }
    }
#endif
    private string CurrentCollectionDiagnostic => _visualResultMode switch
    {
        VisualResultMode.Filter => "VisualFilter",
        VisualResultMode.Similarity => "VisualSimilarity",
        VisualResultMode.Color => "ColorSearch",
        _ when SelectedSmartFolder is not null => "SmartFolder",
        _ when SelectedFolder is not null => "Folder",
        _ when SelectedTag is not null => "Tag",
        _ => "AllAssets"
    };
    private static string UniqueName(string seed, IEnumerable<string> names) { var set = names.ToHashSet(StringComparer.OrdinalIgnoreCase); if (!set.Contains(seed)) return seed; for (var i = 2; ; i++) if (!set.Contains($"{seed} {i}")) return $"{seed} {i}"; }
    private void RaiseActions() { AddFolderCommand.RaiseCanExecuteChanged(); ApplyTagsCommand.RaiseCanExecuteChanged(); NewSubfolderCommand.RaiseCanExecuteChanged(); UndoCommand.RaiseCanExecuteChanged(); RateCommand.RaiseCanExecuteChanged(); }
    public ValueTask DisposeAsync()
    {
        TaskCompletionSource? starter = null;
        Task task;
        lock (_disposeSync)
        {
            if (_disposeTask is null)
            {
                starter = new(TaskCreationOptions.RunContinuationsAsynchronously);
                _disposeTask = starter.Task;
            }
            task = _disposeTask;
        }
        if (starter is not null) _ = CompleteDisposeAsync(starter);
        return new ValueTask(task);
    }

    private async Task CompleteDisposeAsync(TaskCompletionSource completion)
    {
        try { await DisposeCoreAsync(); completion.TrySetResult(); }
        catch (Exception exception) { completion.TrySetException(exception); }
    }

    private async Task DisposeCoreAsync()
    {
        Interlocked.Exchange(ref _disposeStarted, 1);
        Volatile.Write(ref _p3ShutdownStarted, 1);
        IsReady = false;
        _lifetimeCancellation.Cancel();
        StopSearchDebounce();
        StopColorSearchDebounce();
        DisposeP3QueryComposer();
        DisposeP3SmartFolderEditor();
        DisposeP3TagManager();
        IsAnalyzing = false;
        CancelLoadMoreRequest();
        _queryCancellation?.Cancel();
        _batchCancellation?.Cancel();
        _smartFolderEditorCancellation?.Cancel();
        _analysisCoordinator.ClearSelection();
        await DrainP3OperationsAsync();
        await _initializationGate.WaitAsync();
        try
        {
            IsReady = false;
            IsLoading = false;
            _queryCancellation?.Dispose();
            _batchCancellation?.Dispose();
            Volatile.Write(ref _p3RepositoryDisposeStarted, 1);
            await _repository.DisposeAsync();
            await _inspirationTray.DisposeAsync();
        }
        finally
        {
            _initializationGate.Release();
            _lifetimeCancellation.Dispose();
        }
    }

    private enum AssetLibraryRefreshOutcome { Completed, Failed, Canceled, Superseded }
    private enum VisualResultMode { None, Filter, Similarity, Color }
}

public interface IAssetLibraryLoadStateController
{
    bool DisablePreviewFixtures { get; }
    Task BeforeRepositoryInitializationAsync(int attempt, CancellationToken cancellationToken);
    Task<AssetLibraryPageResult> ExecuteInitialQueryAsync(
        int attempt,
        Func<CancellationToken, Task<AssetLibraryPageResult>> realQuery,
        CancellationToken cancellationToken);
    void RecordState(AssetLibraryLoadStateSnapshot snapshot);
}

public sealed record AssetLibraryLoadStateSnapshot(
    string DatabasePath,
    string? RepositorySource,
    string? RepositoryImplementation,
    int? RepositorySchemaVersion,
    int? RepositoryAssetCount,
    int Attempt,
    string Stage,
    bool IsLoading,
    bool IsReady,
    bool HasLoadError,
    string? ExceptionType,
    string? InjectionId,
    int VisibleAssetCount,
    DateTimeOffset RecordedAt);

public static class AssetLibraryLoadStateExceptionMetadata
{
    public const string InjectionIdDataKey = "PixelTart.AssetLibrary.LoadStateInjectionId";
}

public enum VisualBatchScope { Current, Selected, Folder, Filter }
public enum VisualContextAction { Analyze, Palette, Similarity }

public sealed record AssetVisualMatchView(AssetItem Asset, VisualSimilarityScores? Scores, double? ColorDeltaE)
{
    public AssetVisualMatchView(AssetItem asset) : this(asset, null, null) { }
    public AssetLibraryViewModel? Owner { get; init; }
    public string TagSummary { get; init; } = "—";
    public string ThumbnailPath => !string.IsNullOrWhiteSpace(Asset.ManagedCopyPath) && File.Exists(Asset.ManagedCopyPath) ? Asset.ManagedCopyPath : Asset.SourcePath;
    public string AutomationId => $"AssetCard_{Asset.AssetId:N}";
    public string AccessibleName => $"素材 {Asset.DisplayName}，评分 {Asset.Rating}{(Asset.IsMissing ? "，文件缺失" : string.Empty)}{(Asset.IsArchived ? "，已归档" : string.Empty)}";
    public double AspectRatio => Asset.Width is > 0 && Asset.Height is > 0 ? Math.Clamp((double)Asset.Width.Value / Asset.Height.Value, 0.2d, 5d) : 1.5d;
    public string DimensionsText => Asset.Width is > 0 && Asset.Height is > 0 ? $"{Asset.Width} × {Asset.Height}" : "未知";
    public string CaptureTimeText => Asset.CaptureTime?.ToLocalTime().ToString("yyyy-MM-dd HH:mm") ?? "—";
    public string AddedTimeText => Asset.AddedAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm");
    public string FileSizeText => Asset.FileSize <= 0 ? "—" : Asset.FileSize >= 1024L * 1024 ? $"{Asset.FileSize / 1024d / 1024d:F1} MB" : $"{Asset.FileSize / 1024d:F0} KB";
    public string MissingText => Asset.IsMissing ? "缺失" : string.Empty;
    public bool HasRating => Asset.Rating > 0;
    public bool HasDetail => Scores is not null || ColorDeltaE is not null;
    public string Detail => Scores is not null ? $"相似度 {Scores.Overall:F0}%" : ColorDeltaE is not null ? "颜色匹配" : string.Empty;
}

public sealed record VisualFilterChipView(string Key, string Label, VisualAssetFilter Filter);
public enum VisualSearchKind { Filter, Color, Palette, Similarity }
public sealed record VisualSearchHistoryEntry(VisualSearchKind Kind, string Label, string Parameters, DateTimeOffset CreatedAt);
