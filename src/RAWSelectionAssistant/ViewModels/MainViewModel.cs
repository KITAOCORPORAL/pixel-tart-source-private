using System.Collections.ObjectModel;
using System.Diagnostics;
using System.ComponentModel;
using System.Windows.Data;
using RAWSelectionAssistant.Core.Models;
using RAWSelectionAssistant.Core.Services;
using RAWSelectionAssistant.Core.Utilities;
using RAWSelectionAssistant.Core.Services.Tasks;
using RAWSelectionAssistant.Core.Services.Database;
using RAWSelectionAssistant.Core.Services.Projects;
using RAWSelectionAssistant.Services;
using RAWSelectionAssistant.Utilities;

namespace RAWSelectionAssistant.ViewModels;

public sealed partial class MainViewModel : ObservableObject, IShellEscapeService
{
    private const string QuickToolsCapacityShortLabel = "快捷工具已满";
    private const string QuickToolsCapacityMessage = "工作台快捷区已满，请先取消一个已固定工具。";
    private readonly FileNameNormalizer _normalizer;
    private readonly InputParserService _inputParser;
    private readonly MediaIndexService _indexService;
    private readonly MediaMatchService _matchService;
    private readonly MediaCopyService _copyService;
    private readonly MediaReportService _reportService;
    private readonly SettingsService _settingsService;
    private readonly ILogService _logService;
    private readonly IDialogService _dialogService;
    private readonly IClipboardService _clipboardService;
    private readonly OnboardingService _onboardingService;
    private readonly ILicenseService _licenseService;
    private readonly IFeatureGateService _featureGateService;
    private readonly ProjectEntitlementService _projectEntitlementService;
    private readonly ProjectHistoryService _projectHistoryService;
    private readonly OutputPresetService _outputPresetService;
    private readonly BatchProjectService _batchProjectService;
    private readonly IAppearanceService _appearanceService;
    private readonly TaskOperationBridge _taskOperationBridge;
    private readonly IQuickToolsRepository _quickToolsRepository;
    private readonly IMatchDecisionRepository _matchDecisionRepository;
    private readonly WeatherFeatureState? _weatherState;
    private CancellationTokenSource? _operationCancellation;
    private TaskCompletionSource? _operationCompletion;
    private Task? _tutorialCancellationTask;
    private Task? _tutorialActionTask;
    private Task? _tutorialExitCleanupTask;
    private MediaIndexSnapshot _mediaIndex = new();
    private SourceDirectoryEntry? _selectedSource;
    private string _textInput = string.Empty;
    private string _projectName = string.Empty;
    private string _outputBaseDirectory = string.Empty;
    private string _outputFolderName = string.Empty;
    private string _customExtensionsText = string.Empty;
    private string _customExtensionsError = string.Empty;
    private OutputMode _outputMode = OutputMode.ByFileCategory;
    private CollectionCategory _collectionCategory = CollectionCategory.JpegAndRaw;
    private CustomerJpegHandlingMode _customerJpegMode = CustomerJpegHandlingMode.Strict;
    private bool _isBusy;
    private bool _matchCompleted;
    private bool _initialized;
    private string _statusMessage = "准备就绪";
    private string _currentItem = string.Empty;
    private double _progressPercent;
    private long _processedCount;
    private int _totalCount;
    private int _targetFileCount;
    private int _jpegMatchedCount;
    private int _rawMatchedCount;
    private int _completeMatchedCount;
    private int _partialMatchedCount;
    private int _conflictCount;
    private int _notFoundCount;
    private int _copiedCount;
    private int _indexedMediaCount;
    private bool _tutorialCancellationDemoActive;
    private bool _tutorialDetailsViewed;
    private bool _tutorialOutputOpened;
    private string _tutorialOutputDirectoryOverride = string.Empty;
    private NormalWorkspaceSnapshot? _normalWorkspaceSnapshot;
    private string _currentPage = "Workbench";
    private double _shellViewportWidth = 1600d;
    private int _currentWorkflowStep = 1;
    private string _licenseKeyInput = "KQGP-";
    private PhotoProjectRecord _currentProject = new();
    private string _searchQuery = string.Empty;
    private bool _onlyShowAttentionItems;
    private MediaSelectionItem? _selectedSelection;
    private string _toastMessage = string.Empty;
    private bool _isToastVisible;
    private CancellationTokenSource? _toastCancellation;
    private bool _exportReportsForCurrentProject;
    private bool _exportCsvForCurrentProject = true;
    private bool _exportJsonForCurrentProject;
    private bool _exportLogForCurrentProject;
    private bool _isSettingsModalOpen;
    private bool _quickToolsCompact;
    private int _tutorialExpectedReportCount = 3;
    private int _tutorialGeneratedReportCount;
    private IReadOnlyList<string> _tutorialMissingReports = [];
    private bool _tutorialExitInProgress;
    private bool _lastOperationSucceeded;

    private static readonly string[] TutorialReportNames = ["匹配报告.csv", "匹配报告.json", "操作日志.txt"];

    private static readonly HashSet<string> NavigableSurfaces = new(StringComparer.Ordinal)
    {
        "Workbench", "LocalSplit", "Workflow", "History", "WorkCalendar", "Planning", "OnlineSelection", "AssetLibrary", "Tether", "Finance",
        "Activation", "Help", "BatchCompress", "Publishing", "ReferenceColor", "RawToJpeg", "PhotoGrouping", "Collage", "Toolbox"
    };

    private static readonly HashSet<string> ClosableSurfaces = new(StringComparer.Ordinal)
    {
        "LocalSplit", "BatchCompress", "Publishing", "ReferenceColor", "RawToJpeg", "PhotoGrouping", "Collage"
    };

    public event EventHandler<PageChangedEventArgs>? PageChanged;
    public event EventHandler? PlanningNavigationCompleted;
    public event EventHandler<AssetLibraryNavigationRequestEventArgs>? AssetLibraryFilterRequested;

    public MainViewModel(
        FileNameNormalizer normalizer,
        InputParserService inputParser,
        MediaIndexService indexService,
        MediaMatchService matchService,
        MediaCopyService copyService,
        MediaReportService reportService,
        SettingsService settingsService,
        ILogService logService,
        IDialogService dialogService,
        IClipboardService clipboardService,
        OnboardingService onboardingService,
        ILicenseService licenseService,
        IFeatureGateService featureGateService,
        ProjectEntitlementService projectEntitlementService,
        ProjectHistoryService projectHistoryService,
        OutputPresetService outputPresetService,
        BatchProjectService batchProjectService,
        IAppearanceService appearanceService,
        TaskCenterViewModel taskCenter,
        TaskOperationBridge taskOperationBridge,
        IQuickToolsRepository quickToolsRepository,
        IMatchDecisionRepository matchDecisionRepository,
        WorkCalendarViewModel workCalendarPage,
        WorkbenchScheduleViewModel? workbenchSchedule = null,
        ReminderNotificationCenterViewModel? reminderNotifications = null,
        WeatherFeatureState? weatherState = null,
        TetherCaptureViewModel? tetherPage = null,
        FinanceViewModel? financePage = null,
        OnlineSelectionViewModel? onlineSelectionPage = null,
        RawToJpegViewModel? rawToJpegPage = null,
        BatchCompressionViewModel? batchCompressionPage = null,
        PublishingExportViewModel? publishingPage = null,
        MatchV4ProductExecutor? matchV4Executor = null,
        Func<RAWSelectionAssistant.Core.Services.AssetLibrary.IAssetLibraryRepository?>? assetRepositoryFactory = null)
    {
        _normalizer = normalizer;
        _inputParser = inputParser;
        _indexService = indexService;
        _matchService = matchService;
        _copyService = copyService;
        _reportService = reportService;
        _settingsService = settingsService;
        _logService = logService;
        _dialogService = dialogService;
        _clipboardService = clipboardService;
        _onboardingService = onboardingService;
        _licenseService = licenseService;
        _featureGateService = featureGateService;
        _projectEntitlementService = projectEntitlementService;
        _projectHistoryService = projectHistoryService;
        _outputPresetService = outputPresetService;
        _batchProjectService = batchProjectService;
        _appearanceService = appearanceService;
        TaskCenter = taskCenter;
        _taskOperationBridge = taskOperationBridge;
        _quickToolsRepository = quickToolsRepository;
        _matchDecisionRepository = matchDecisionRepository;
        _weatherState = weatherState;
        SurfaceNavigationHost = new SurfaceNavigationHost(_currentPage, IsValidNavigationSurface);
        WorkCalendarPage = workCalendarPage;
        if (dialogService is WpfDialogService picker)
            picker.FolderContext = () => (ActivePhotographyProjectId, Settings.AssetLibraryPortable.CurrentContainerPath);
        ChooseProjectFolderCommand = new RelayCommand(_ =>
        {
            var id = ActivePhotographyProjectId;
            if (id is null) { dialogService.ShowInfo("请先新建或继续一个摄影项目。"); return; }
            var selected = dialogService.ChooseOutputFolder("项目存储位置 · 确认后将记住此目录", PhotographyFolders.ProjectRoot(id));
            if (selected is null || ActivePhotographyProjectId != id) return;
            try { PhotographyFolders.SetProjectRoot(id.Value, selected); StatusMessage = "已设置项目目录 · " + selected; }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or System.Text.Json.JsonException or ArgumentException)
            { dialogService.ShowError("项目目录未保存。" + ex.Message); }
        });
        WorkCalendarPage.CalendarPageRequested += WorkCalendarPage_CalendarPageRequested;
        WorkCalendarPage.AssetLibraryRequested += WorkCalendarPage_AssetLibraryRequested;
        WorkCalendarPage.PlanningRequested += async (_,request)=>await OpenPlanningAsync(request.ProjectId,request.BookingId).ConfigureAwait(true);
        WorkbenchSchedule = workbenchSchedule;
        ReminderNotifications = reminderNotifications;
        TetherPage = tetherPage;
        FinancePage = financePage;
        OnlineSelectionPage = onlineSelectionPage ?? new OnlineSelectionViewModel(
            store: new Core.Services.OnlineSelection.JsonSelectionWorkspaceStore(AppDataPaths.OnlineSelectionWorkspaceFile));
        OnlineSelectionPage.ProjectPage.WorkflowHandoff = AcceptOnlineSelectionWorkflowAsync;
        OnlineSelectionPage.ProjectPage.OpenVerifiedSelection = OpenCustomerPhotosAsync;
        RawToJpegPage = rawToJpegPage;
        BatchCompressionPage = batchCompressionPage;
        PublishingPage = publishingPage;
        ReferenceColorPage = new ReferenceColorWorkspaceViewModel(dialogService, matchV4Executor: matchV4Executor,
            assetRepositoryFactory: assetRepositoryFactory, versionRepository:new Core.Services.Projects.StudioVersionRepository(Path.Combine(AppDataPaths.DataDirectory,"StudioVersions")),filmTaskBridge:taskOperationBridge);
        OnlineSelectionPage.ProjectPage.RawSourceCandidates = workflowId => _mediaIndex.Files.Select(f => f.FullPath)
            .Concat(ReferenceColorPage.WorkflowProjectId == workflowId ? ReferenceColorPage.Targets.Select(t => t.Path) : [])
            .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        OnlineSelectionPage.ProjectPage.RawSourceLocated = ReconnectSelectionRawAsync;
        if (PublishingPage is not null) ReferenceColorPage.OpenPublishing = paths => { PublishingPage.AddFiles(paths); Navigate("Publishing"); };
        EditIndexedProjectCommand=new AsyncRelayCommand(_=>EditIndexedProjectAsync(),_=>!IsBusy&&Sources.Count>0);
        ReferenceColorPage.OpenOnlineSelection=PrepareCurrentProjectSelectionAsync;
        ReferenceColorPage.ValidateLegacyCustomerSelection=ValidateLegacyCustomerSelectionAsync;
        ReferenceColorPage.ValidateOnlineSelection = id => Task.FromResult(ValidateSelectionPreparation(id));
        if (TetherPage is not null) TetherPage.ReferenceMode.FullEditorRequested += async (_, _) =>
        {
            var project = TetherPage.SelectedProject?.Id;
            try { ReferenceColorPage.CheckProjectContext(project); }
            catch (InvalidOperationException ex) { _dialogService.ShowInfo(ex.Message); return; }
            await ReferenceColorPage.AcceptContextAsync(project, null, null).ConfigureAwait(true);
            if (project != TetherPage.SelectedProject?.Id) return;
            if (project is Guid liveId) ReferenceColorPage.BindWorkflowProject(liveId);
            if (TetherPage.SelectedAsset?.Record is { } captured)
            {
                var link = TetherPage.ResolveLibraryLink is null ? null : await TetherPage.ResolveLibraryLink(captured.Id);
                if (project != TetherPage.SelectedProject?.Id || captured.Id != TetherPage.SelectedAsset?.Record.Id || captured.ProjectId!=project) return;
                if (!await ReferenceColorPage.LoadTargetAsync(captured.ProjectCopyPath ?? captured.SourcePath, link?.AssetId, link?.LibraryId, link?.SourceContentHash).ConfigureAwait(true))
                {
                    _dialogService.ShowError(ReferenceColorPage.StatusText);
                    return;
                }
            }
            NavigateToSurface("ReferenceColor");
        };
        WorkCalendarPage.PropertyChanged += ChildPage_PropertyChanged;
        if (WorkbenchSchedule is not null) WorkbenchSchedule.PropertyChanged += ChildPage_PropertyChanged;
        if (TetherPage is not null) TetherPage.PropertyChanged += ChildPage_PropertyChanged;
        if (FinancePage is not null) FinancePage.PropertyChanged += ChildPage_PropertyChanged;
        if (ReminderNotifications is not null)
        {
            ReminderNotifications.OpenBookingRequested += ReminderNotifications_OpenBookingRequested;
            ReminderNotifications.Items.CollectionChanged += (_, _) => OnPropertyChanged(nameof(NotificationStatus));
        }
        if (WorkbenchSchedule is not null) WorkbenchSchedule.OpenBookingRequested += ReminderNotifications_OpenBookingRequested;
        if (WorkbenchSchedule is not null) WorkbenchSchedule.OpenCalendarRequested += WorkbenchSchedule_OpenCalendarRequested;
        OrganizePhotosPage = new OrganizePhotosViewModel(new OrganizeService(logService), dialogService, taskOperationBridge);
        CollagePage = new CollageViewModel(new CollageExportService(), dialogService, taskOperationBridge);
        _licenseService.LicenseChanged += (_, _) => OnLicenseChanged();

        AddSourceCommand = new RelayCommand(_ => AddSource(), _ => !IsBusy && CanTutorial(TutorialAction.AddSourceDirectory));
        RemoveSourceCommand = new RelayCommand(_ => RemoveSource(), _ => !IsBusy && SelectedSource is not null && CanTutorial(TutorialAction.RemoveSourceDirectory));
        ClearSourcesCommand = new RelayCommand(_ => ClearSources(), _ => !IsBusy && Sources.Count > 0);
        MoveSourceUpCommand = new RelayCommand(_ => MoveSource(-1), _ => !IsBusy && SelectedSource is not null && Sources.IndexOf(SelectedSource) > 0);
        MoveSourceDownCommand = new RelayCommand(_ => MoveSource(1), _ => !IsBusy && SelectedSource is not null && Sources.IndexOf(SelectedSource) >= 0 && Sources.IndexOf(SelectedSource) < Sources.Count - 1);
        BrowseOutputCommand = new RelayCommand(_ => BrowseOutput(), _ => !IsBusy && CanTutorial(TutorialAction.SelectOutputDirectory));
        ParseTextCommand = new RelayCommand(_ => ParseText(), _ => !IsBusy && !string.IsNullOrWhiteSpace(TextInput) && CanTutorial(TutorialAction.ParseNumbers));
        PasteCommand = new RelayCommand(_ => PasteText(), _ => !IsBusy && CanTutorial(TutorialAction.PasteNumbers));
        ClearSelectionsCommand = new RelayCommand(_ => ClearSelections(), _ => !IsBusy && Selections.Count > 0 && CanTutorial(TutorialAction.ClearSelections));
        ScanCommand = new AsyncRelayCommand(_ => ScanAsync(), _ => !IsBusy && Sources.Count > 0 && string.IsNullOrEmpty(CustomExtensionsError) && CanTutorial(TutorialAction.ScanSourceFiles));
        MatchCommand = new AsyncRelayCommand(_ => MatchAsync(), _ => !IsBusy && Selections.Count > 0 && IsCategoryConfigurationValid() && CanTutorial(TutorialAction.MatchFiles));
        CopyCommand = new AsyncRelayCommand(_ => CopyAsync(), _ => CanCopy() && CanTutorial(TutorialAction.CopyMatchedFiles));
        ExportReportCommand = new AsyncRelayCommand(_ => ExportReportAsync(), _ => !IsBusy && Selections.Count > 0 && !string.IsNullOrWhiteSpace(OutputBaseDirectory) && CanTutorial(TutorialAction.ExportReports));
        OpenOutputCommand = new RelayCommand(_ => OpenOutput(), _ => !IsBusy && Directory.Exists(OutputDirectory) && CanTutorial(TutorialAction.OpenOutputDirectory));
        CancelCommand = new RelayCommand(_ => CancelCurrentOperation(), _ => IsBusy && (!IsOnboardingActive || CanTutorial(TutorialAction.CancelSimulatedTask)));
        ClearTaskCommand = new RelayCommand(_ => ClearTask(), _ => !IsBusy && (Selections.Count > 0 || !string.IsNullOrWhiteSpace(TextInput)) && CanTutorial(TutorialAction.ClearCurrentTask));
        ShowDetailsCommand = new RelayCommand(ShowDetails, item => !IsBusy && item is MediaSelectionItem media && media.FormatResults.Count > 0 && CanTutorial(TutorialAction.ViewDetails));
        TutorialPrimaryCommand = new AsyncRelayCommand(_ => TutorialPrimaryAsync(), _ => IsOnboardingActive && ShowTutorialPrimaryAction);
        TutorialBackCommand = new AsyncRelayCommand(_ => TutorialBackAsync(), _ => IsOnboardingActive && TutorialCanGoBack);
        TutorialRetryCommand = new AsyncRelayCommand(_ => RetryTutorialStepAsync(), _ => IsOnboardingActive && !string.IsNullOrWhiteSpace(TutorialErrorMessage));
        TutorialRecreateDataCommand = new AsyncRelayCommand(_ => RecreateTutorialDataAsync(), _ => IsOnboardingActive);
        HelpCommand = new AsyncRelayCommand(_ => ShowHelpAsync(), _ => !IsBusy && !IsOnboardingRequired && !_tutorialExitInProgress);
        FeedbackCommand = new RelayCommand(_ => _dialogService.ShowFeedback(), _ => !IsOnboardingRequired);
        NavigateCommand = new RelayCommand(Navigate, _ => !IsBusy && !IsOnboardingRequired);
        OpenSettingsCommand = new RelayCommand(_ => IsSettingsModalOpen = true);
        OpenToolboxPageCommand = new RelayCommand(_ => NavigateToSurface("Toolbox"));
        TogglePinnedToolCommand = new RelayCommand(parameter => TogglePinnedTool(parameter?.ToString()));
        MovePinnedToolLeftCommand = new RelayCommand(parameter => MovePinnedTool(parameter?.ToString(), -1));
        MovePinnedToolRightCommand = new RelayCommand(parameter => MovePinnedTool(parameter?.ToString(), 1));
        RemovePinnedToolCommand = new RelayCommand(parameter => RemovePinnedTool(parameter?.ToString()));
        ResetQuickToolsCommand = new RelayCommand(_ => ResetQuickTools());
        ManageQuickToolsCommand = new RelayCommand(_ => ManageQuickTools());
        GoToWorkflowStepCommand = new RelayCommand(GoToWorkflowStep, _ => !IsBusy);
        NewProjectCommand = new RelayCommand(_ => StartNewProject(), _ => !IsBusy && !IsOnboardingRequired);
        ContinueProjectCommand = new AsyncRelayCommand(ContinueProjectAsync, _ => !IsBusy && ProjectHistory.Count > 0 && !IsOnboardingRequired);
        OpenProjectPlanningCommand = new AsyncRelayCommand(parameter => parameter is PhotoProjectRecord project ? OpenPlanningAsync(project.Id) : Task.CompletedTask, _ => !IsBusy);
        ReturnToPlanningCommand = new AsyncRelayCommand(_ => TetherPage?.SelectedProject?.Id is Guid projectId ? OpenPlanningAsync(projectId, shotId: TetherPage.ShotExecution.Current?.ShotId) : ShowPlanningOverviewAsync());
        RefreshProjectHistoryCommand = new AsyncRelayCommand(_ => ReloadProjectHistoryAsync());
        ActivateLicenseCommand = new AsyncRelayCommand(_ => ActivateLicenseAsync(), _ => !IsBusy && LicenseKeyFormatter.IsComplete(LicenseKeyInput));
        DeactivateLicenseCommand = new AsyncRelayCommand(_ => DeactivateLicenseAsync(), _ => !IsBusy && IsProEdition);
        ValidateLicenseCommand = new AsyncRelayCommand(_ => ValidateLicenseAsync(), _ => !IsBusy && IsProEdition);
        PurchaseCommand = new RelayCommand(_ => OpenPurchasePage(), _ => !string.IsNullOrWhiteSpace(_licenseService.Configuration.PurchaseUrl));
        SaveOutputPresetCommand = new AsyncRelayCommand(_ => SaveCurrentOutputPresetAsync(), _ => !IsBusy);
        SaveProjectCommand = new AsyncRelayCommand(_ => SaveCurrentProjectAsync(), _ => !IsBusy && !IsOnboardingActive);
        RunBatchCommand = new AsyncRelayCommand(_ => RunBatchAsync(), _ => !IsBusy && ProjectHistory.Count > 0);
        ToggleSidebarCommand = new RelayCommand(_ => ToggleSidebar());
        ToggleCompactDensityCommand = new RelayCommand(_ => SelectedDensity = IsCompactDensity ? InterfaceDensity.Comfortable : InterfaceDensity.Compact);
        SetThemeCommand = new RelayCommand(SetTheme);
        ResetAppearanceCommand = new RelayCommand(_ => ResetAppearance());
        ApplyCustomAccentCommand = new RelayCommand(_ => ApplyCustomAccent());
        OpenLogDirectoryCommand = new RelayCommand(_ => OpenLogDirectory());
        DismissToastCommand = new RelayCommand(_ => DismissToast());
        CloseSettingsCommand = new RelayCommand(_ => IsSettingsModalOpen = false);
        CloseCurrentSurfaceCommand = new RelayCommand(_ => _ = CloseCurrentSurfaceAsync());
        ReturnToOriginCommand = new RelayCommand(_ => ReturnToOrigin());
        ReturnToWorkbenchCommand = new RelayCommand(_ => ReturnToWorkbench());
        ExitCommand = new RelayCommand(_ => CloseRequested?.Invoke(this, EventArgs.Empty));

        Sources.CollectionChanged += (_, _) => RefreshCommands();
        SelectionView = CollectionViewSource.GetDefaultView(Selections);
        SelectionView.Filter = FilterSelection;
        Selections.CollectionChanged += (_, _) => { UpdateStatistics(); SelectionView.Refresh(); RefreshCommands(); };
        ProjectHistory.CollectionChanged += (_, _) => NotifyWorkbenchProjectOverview();
        RefreshToolPinState();
        RegenerateOutputFolderName();
    }

    public ObservableCollection<SourceDirectoryEntry> Sources { get; } = [];
    public ObservableCollection<MediaSelectionItem> Selections { get; } = [];
    public ICollectionView SelectionView { get; }
    public ObservableCollection<PhotoProjectRecord> ProjectHistory { get; } = [];
    public TaskCenterViewModel TaskCenter { get; }
    public ObservableCollection<OutputPreset> OutputPresets { get; } = [];
    public bool IsSettingsModalOpen
    {
        get => _isSettingsModalOpen;
        set
        {
            if (!SetProperty(ref _isSettingsModalOpen, value)) return;
            OnPropertyChanged(nameof(IsCurrentSurfaceClosable));
            OnPropertyChanged(nameof(CurrentSurfaceCloseToolTip));
        }
    }
    public AppSettings Settings { get; private set; } = new();
    public OrganizePhotosViewModel OrganizePhotosPage { get; }
    public CollageViewModel CollagePage { get; }
    public WorkCalendarViewModel WorkCalendarPage { get; }
    public PlanningCenterViewModel? PlanningPage { get; private set; }
    public WorkbenchScheduleViewModel? WorkbenchSchedule { get; }
    public ReminderNotificationCenterViewModel? ReminderNotifications { get; }
    public TetherCaptureViewModel? TetherPage { get; }
    public FinanceViewModel? FinancePage { get; }
    public OnlineSelectionViewModel OnlineSelectionPage { get; }
    public RawToJpegViewModel? RawToJpegPage { get; }
    public BatchCompressionViewModel? BatchCompressionPage { get; }
    public PublishingExportViewModel? PublishingPage { get; }
    public ReferenceColorWorkspaceViewModel ReferenceColorPage { get; }
    public ISurfaceNavigationHost SurfaceNavigationHost { get; }
    public IReadOnlyList<CollectionCategoryOption> CollectionCategories { get; } =
    [
        new(CollectionCategory.JpegOnly, "仅 JPG"),
        new(CollectionCategory.RawOnly, "仅 RAW"),
        new(CollectionCategory.JpegAndRaw, "JPG + RAW（默认）"),
        new(CollectionCategory.Custom, "自定义格式")
    ];
    public IReadOnlyList<OutputModeOption> OutputModes { get; } =
    [
        new(OutputMode.ByFileCategory, "按文件类别输出（JPG / RAW / OTHER）"),
        new(OutputMode.Flat, "全部放入同一文件夹"),
        new(OutputMode.PreserveRelativeStructure, "保留来源相对目录结构")
    ];
    public IReadOnlyList<CustomerJpegModeOption> CustomerJpegModes { get; } =
    [
        new(CustomerJpegHandlingMode.Strict, "严格模式（默认）"),
        new(CustomerJpegHandlingMode.SmartBackup, "智能备用模式（需手动确认）"),
        new(CustomerJpegHandlingMode.AllowCustomerFile, "允许客户文件模式")
    ];
    public IReadOnlyList<SourceDirectoryTypeOption> SourceDirectoryTypes { get; } =
    [
        new(SourceDirectoryType.Jpeg, "JPG 来源目录"),
        new(SourceDirectoryType.Raw, "RAW 来源目录"),
        new(SourceDirectoryType.Mixed, "JPG + RAW 混合目录"),
        new(SourceDirectoryType.Other, "其他格式目录")
    ];
    // Theme and accent selectors were removed from the user surface in RC8.
    public IReadOnlyList<DensityOption> DensityOptions { get; } =
    [
        new(InterfaceDensity.Comfortable, "舒适"), new(InterfaceDensity.Compact, "紧凑")
    ];
    public IReadOnlyList<SidebarOption> SidebarOptions { get; } =
    [
        new(SidebarMode.AlwaysExpanded, "始终展开"), new(SidebarMode.AutoCollapse, "窄窗口自动收起"), new(SidebarMode.Remember, "记住上次状态")
    ];
    public IReadOnlyList<MotionOption> MotionOptions { get; } =
    [
        new(MotionPreference.Normal, "标准动效"), new(MotionPreference.Reduced, "减少动效")
    ];
    public IReadOnlyList<FontScaleOption> FontScaleOptions { get; } =
    [
        new(FontScale.Standard, "标准字号"), new(FontScale.Large, "大字号")
    ];

    public SourceDirectoryEntry? SelectedSource
    {
        get => _selectedSource;
        set
        {
            if (!SetProperty(ref _selectedSource, value)) return;
            OnPropertyChanged(nameof(SelectedSourceDirectoryType));
            RefreshCommands();
        }
    }
    public SourceDirectoryType SelectedSourceDirectoryType
    {
        get => SelectedSource?.DirectoryType ?? SourceDirectoryType.Mixed;
        set
        {
            if (SelectedSource is null || SelectedSource.DirectoryType == value) return;
            SelectedSource.DirectoryType = value;
            InvalidateMediaIndex("照片来源目录用途已变化，请重新扫描索引。", clearMatches: true);
            OnPropertyChanged();
        }
    }
    public string TextInput { get => _textInput; set { if (SetProperty(ref _textInput, value)) RefreshCommands(); } }
    public string ProjectName
    {
        get => _projectName;
        set
        {
            if (!SetProperty(ref _projectName, value)) return;
            RegenerateOutputFolderName();
            if (_initialized && IsOnboardingActive && CanTutorial(TutorialAction.EnterProjectName) && value == Branding.TutorialProjectName)
                _ = AdvanceTutorialAsync(TutorialAction.EnterProjectName, CreateTutorialContext());
        }
    }
    public string OutputBaseDirectory { get => _outputBaseDirectory; set { if (SetProperty(ref _outputBaseDirectory, value)) { OnPropertyChanged(nameof(OutputDirectory)); RefreshCommands(); } } }
    public string OutputFolderName { get => _outputFolderName; private set { if (SetProperty(ref _outputFolderName, value)) OnPropertyChanged(nameof(OutputDirectory)); } }
    public string OutputDirectory => IsOnboardingActive && !string.IsNullOrWhiteSpace(_tutorialOutputDirectoryOverride)
        ? _tutorialOutputDirectoryOverride
        : string.IsNullOrWhiteSpace(OutputBaseDirectory) ? string.Empty : Path.Combine(OutputBaseDirectory, OutputFolderName);
    public OutputMode OutputMode
    {
        get => _outputMode;
        set
        {
            if (!SetProperty(ref _outputMode, value)) return;
            if (_initialized && IsOnboardingActive && CanTutorial(TutorialAction.SelectOutputModes))
                _ = AdvanceTutorialAsync(TutorialAction.SelectOutputModes, CreateTutorialContext());
        }
    }

    public CollectionCategory CollectionCategory
    {
        get => _collectionCategory;
        set
        {
            if (_initialized && !IsOnboardingActive && value == CollectionCategory.Custom &&
                !_featureGateService.HasAccess(LicensedFeature.CustomFileFormats))
            {
                ShowUpgradePrompt(_featureGateService.Check(LicensedFeature.CustomFileFormats).Message);
                return;
            }
            if (!SetProperty(ref _collectionCategory, value)) return;
            OnPropertyChanged(nameof(IsCustomCategory));
            RegenerateOutputFolderName();
            if (_initialized && IsOnboardingActive && CanTutorial(TutorialAction.SelectCollectionCategories))
                _ = AdvanceTutorialAsync(TutorialAction.SelectCollectionCategories, CreateTutorialContext());
            else if (_initialized && !IsOnboardingActive) QueueRematch("归片类别已切换，正在更新匹配结果");
        }
    }

    public bool IsCustomCategory => CollectionCategory == CollectionCategory.Custom;

    public string CustomExtensionsText
    {
        get => _customExtensionsText;
        set
        {
            if (!SetProperty(ref _customExtensionsText, value)) return;
            var parsed = MediaExtensionPolicy.ParseCustomExtensions(value);
            CustomExtensionsError = parsed.ErrorMessage;
            if (!parsed.IsValid) return;
            Settings.CustomExtensions = parsed.Extensions.ToList();
            if (_initialized)
            {
                InvalidateMediaIndex("自定义扩展名已变化，请重新扫描照片来源目录。", clearMatches: true);
            }
        }
    }

    public string CustomExtensionsError { get => _customExtensionsError; private set { if (SetProperty(ref _customExtensionsError, value)) RefreshCommands(); } }

    public CustomerJpegHandlingMode CustomerJpegMode
    {
        get => _customerJpegMode;
        set
        {
            if (_initialized && !IsOnboardingActive && value != CustomerJpegHandlingMode.Strict &&
                !_featureGateService.HasAccess(LicensedFeature.AdvancedJpegQualityAssessment))
            {
                ShowUpgradePrompt(_featureGateService.Check(LicensedFeature.AdvancedJpegQualityAssessment).Message);
                return;
            }
            if (!SetProperty(ref _customerJpegMode, value)) return;
            OnPropertyChanged(nameof(AllowCustomerJpegFallback));
            OnPropertyChanged(nameof(ShowCustomerJpegWarning));
            if (_initialized) QueueRematch("客户 JPG 处理模式已更新，正在重新匹配");
        }
    }
    public bool AllowCustomerJpegFallback
    {
        get => CustomerJpegMode == CustomerJpegHandlingMode.AllowCustomerFile;
        set => CustomerJpegMode = value ? CustomerJpegHandlingMode.AllowCustomerFile : CustomerJpegHandlingMode.Strict;
    }
    public bool ShowCustomerJpegWarning => CustomerJpegMode != CustomerJpegHandlingMode.Strict || IsOnboardingActive && TutorialTarget == TutorialTarget.JpegQualityArea;
    public bool NeedsUpgradeTutorialOffer => _onboardingService.NeedsUpgradeOffer;

    public string CurrentPage
    {
        get => _currentPage;
        private set
        {
            var previousPage = _currentPage;
            if (!SetProperty(ref _currentPage, value)) return;
            OnPropertyChanged(nameof(CurrentWorkspaceLabel));
            OnPropertyChanged(nameof(IsWorkbenchPage));
            OnPropertyChanged(nameof(IsProjectCenterPage));
            OnPropertyChanged(nameof(IsLocalSplitPage));
            OnPropertyChanged(nameof(IsWorkflowPage));
            OnPropertyChanged(nameof(IsHistoryPage));
            OnPropertyChanged(nameof(IsWorkCalendarPage));
            OnPropertyChanged(nameof(IsPlanningPage));
            OnPropertyChanged(nameof(IsTetherPage));
            OnPropertyChanged(nameof(IsFinancePage));
            OnPropertyChanged(nameof(IsOnlineSelectionPage));
            OnPropertyChanged(nameof(IsAssetLibraryPage));
            OnPropertyChanged(nameof(IsSidebarCollapsed));
            OnPropertyChanged(nameof(IsSidebarExpanded));
            OnPropertyChanged(nameof(SidebarWidth));
            OnPropertyChanged(nameof(IsRawToJpegPage));
            OnPropertyChanged(nameof(IsActivationPage));
            OnPropertyChanged(nameof(IsSettingsPage));
            OnPropertyChanged(nameof(IsHelpPage));
            OnPropertyChanged(nameof(IsBatchCompressPage));
            OnPropertyChanged(nameof(IsPublishingPage));
            OnPropertyChanged(nameof(IsReferenceColorPage));
            OnPropertyChanged(nameof(IsWatermarkPage));
            OnPropertyChanged(nameof(IsDeleteRejectsPage));
            OnPropertyChanged(nameof(IsFtpToolPage));
            OnPropertyChanged(nameof(IsPhotoOrganizePage));
            OnPropertyChanged(nameof(IsBatchRenamePage));
            OnPropertyChanged(nameof(IsBatchConvertPage));
            OnPropertyChanged(nameof(IsPhotoGroupingPage));
            OnPropertyChanged(nameof(IsCollagePage));
            OnPropertyChanged(nameof(IsToolboxPage));
            OnPropertyChanged(nameof(IsCurrentSurfaceClosable));
            OnPropertyChanged(nameof(CurrentSurfaceCloseToolTip));
            OnPropertyChanged(nameof(CurrentPageStatus));
            OnPropertyChanged(nameof(CurrentPageDetail));
            OnPropertyChanged(nameof(CurrentPageProcessedText));
            OnPropertyChanged(nameof(BackgroundTaskStatus));
            OnPropertyChanged(nameof(NotificationStatus));
            if (string.Equals(previousPage, "Tether", StringComparison.Ordinal)) TetherPage?.OnDeactivated();
            if (IsTetherPage) TetherPage?.OnActivated();
            if (IsFinancePage && FinancePage is not null) _ = FinancePage.RefreshAsync();
            if (_initialized && IsHistoryPage) _ = ReloadProjectHistoryAsync();
            if (IsOnlineSelectionPage) _ = OnlineSelectionPage.RefreshAsync();
            if (IsPlanningPage && PlanningPage is not null) _ = PlanningPage.EnterWorkspaceAsync(Settings.LastPlanningProjectId, Settings.LastPlanningShotId);
            if (IsWorkbenchPage && WorkbenchSchedule is not null) _ = WorkbenchSchedule.RefreshAsync();
            if (IsPublishingPage && PublishingPage is not null) _ = PublishingPage.ActivateProjectAsync(_currentProject.Id);
            if (previousPage=="ReferenceColor") ReferenceColorPage.PauseProjectThumbnails();
            if (IsReferenceColorPage) { _ = ReferenceColorPage.InitializeAsync(); ReferenceColorPage.ResumeProjectThumbnails(); }
            if (_initialized && !IsOnboardingActive && PrimaryNavigationPolicy.IsPrimaryPage(value))
                Settings.LastPrimaryPage = value;
            PageChanged?.Invoke(this, new(previousPage, value));
        }
    }
    public bool IsWorkbenchPage => CurrentPage is "Workbench" or "ProjectCenter";
    public bool IsProjectCenterPage => IsWorkbenchPage;
    public bool IsLocalSplitPage => CurrentPage == "LocalSplit";
    public bool IsWorkflowPage => CurrentPage == "Workflow";
    public bool IsHistoryPage => CurrentPage == "History";
    public bool IsWorkCalendarPage => CurrentPage == "WorkCalendar";
    public bool IsPlanningPage => CurrentPage == "Planning";
    public bool IsTetherPage => CurrentPage == "Tether";
    public bool IsFinancePage => CurrentPage == "Finance";
    public bool IsOnlineSelectionPage => CurrentPage == "OnlineSelection";
    public bool IsAssetLibraryPage => CurrentPage == "AssetLibrary";
    public bool IsRawToJpegPage => CurrentPage == "RawToJpeg";
    public bool IsActivationPage => CurrentPage == "Activation";
    public bool IsSettingsPage => CurrentPage == "Settings";
    public bool IsHelpPage => CurrentPage == "Help";
    public bool IsBatchCompressPage => CurrentPage == "BatchCompress";
    public bool IsPublishingPage => CurrentPage == "Publishing";
    public bool IsReferenceColorPage => CurrentPage == "ReferenceColor";
    public string CurrentWorkspaceLabel => CurrentPage == "ReferenceColor" ? "参考仿色 / Color Studio" : CurrentPage switch
    {
        "Workbench" => "工作台", "AssetLibrary" => "素材库", "Workflow" => "归片工作区",
        "WorkCalendar" => "工作日历", "Planning" => "策划中心", "Tether" => "联机拍摄",
        "OnlineSelection" => "在线选片", "Toolbox" => "工具箱", _ => "工作区"
    };
    public bool IsWatermarkPage => CurrentPage == "Watermark";
    public bool IsDeleteRejectsPage => CurrentPage == "DeleteRejects";
    public bool IsFtpToolPage => CurrentPage == "FtpTool";
    public bool IsPhotoOrganizePage => CurrentPage == "PhotoOrganize";
    public bool IsBatchRenamePage => CurrentPage == "BatchRename";
    public bool IsBatchConvertPage => CurrentPage == "BatchConvert";
    public bool IsPhotoGroupingPage => CurrentPage == "PhotoGrouping";
    public bool IsCollagePage => CurrentPage == "Collage";
    public bool IsToolboxPage => CurrentPage == "Toolbox";
    public bool IsCurrentSurfaceClosable => IsOnboardingActive || IsSettingsModalOpen || ClosableSurfaces.Contains(CurrentPage);
    public string CurrentSurfaceCloseToolTip => IsOnboardingActive ? "退出教程并返回" : "关闭并返回";
    public ObservableCollection<ToolboxItemViewModel> ToolboxItems { get; } =
        new(ProductCatalogForCurrentBuild()
            .Append(ToolRegistry.Get(ToolId.Toolbox))
            .Select(definition => new ToolboxItemViewModel(definition)));
    public IReadOnlyList<ToolboxItemViewModel> ToolCatalogItems =>
        ToolboxItems.Where(item => item.Definition.Id != ToolId.Toolbox && item.Availability == FeatureAvailability.Production).ToList();
    public IReadOnlyList<ToolDefinition> ToolMenuItems => ProductCatalogForCurrentBuild();
    public ToolboxItemViewModel ToolboxEntry => ToolboxItems.Single(item => item.Definition.Id == ToolId.Toolbox);
    public IReadOnlyList<ToolboxItemViewModel> PinnedToolboxItems => CurrentProductQuickTools()
        .Select(id => ToolboxItems.FirstOrDefault(item => string.Equals(item.Id, id, StringComparison.OrdinalIgnoreCase)))
        .Where(item => item is not null && item.IsPinned)
        .Cast<ToolboxItemViewModel>()
        .Take(ProductToolboxPolicy.MaximumPinnedTools)
        .ToList();
    public IReadOnlyList<ToolboxItemViewModel> DisplayedPinnedToolboxItems => _quickToolsCompact ? PinnedToolboxItems.Take(2).ToList() : PinnedToolboxItems;
    public IReadOnlyList<ToolboxItemViewModel> OverflowPinnedToolboxItems => _quickToolsCompact ? PinnedToolboxItems.Skip(2).ToList() : [];
    public bool IsToolPinned(string id) => TryGetProductTool(id, out var definition) &&
        CurrentProductQuickTools().Contains(definition.SettingsId, StringComparer.OrdinalIgnoreCase);
    public bool CanPinTool(string id) => TryGetProductTool(id, out var definition) && definition.CanPin &&
        definition.Availability == FeatureAvailability.Production &&
        (IsToolPinned(id) || CurrentProductQuickTools().Count < ProductToolboxPolicy.MaximumPinnedTools);
    public string LocalSplitHelpText => "导入 TXT、客户选图 JPG 或照片编号，匹配本地 JPG、RAW 及相关文件。";
    public string SearchQuery
    {
        get => _searchQuery;
        set
        {
            if (!SetProperty(ref _searchQuery, value)) return;
            SelectionView.Refresh();
        }
    }
    public bool OnlyShowAttentionItems
    {
        get => _onlyShowAttentionItems;
        set
        {
            if (!SetProperty(ref _onlyShowAttentionItems, value)) return;
            SelectionView.Refresh();
        }
    }
    public MediaSelectionItem? SelectedSelection { get => _selectedSelection; set => SetProperty(ref _selectedSelection, value); }
    public bool IsToastVisible { get => _isToastVisible; private set => SetProperty(ref _isToastVisible, value); }
    public string ToastMessage { get => _toastMessage; private set => SetProperty(ref _toastMessage, value); }
    public bool DefaultExportReports
    {
        get => Settings.ReportSettings.DefaultExportEnabled;
        set
        {
            if (Settings.ReportSettings.DefaultExportEnabled == value) return;
            Settings.ReportSettings.DefaultExportEnabled = value;
            OnPropertyChanged();
            _ = SaveSettingsAsync();
        }
    }
    public bool DefaultExportCsv
    {
        get => Settings.ReportSettings.DefaultExportCsv;
        set
        {
            if (Settings.ReportSettings.DefaultExportCsv == value) return;
            Settings.ReportSettings.DefaultExportCsv = value;
            OnPropertyChanged();
            _ = SaveSettingsAsync();
        }
    }
    public bool DefaultExportJson
    {
        get => Settings.ReportSettings.DefaultExportJson;
        set
        {
            if (Settings.ReportSettings.DefaultExportJson == value) return;
            Settings.ReportSettings.DefaultExportJson = value;
            OnPropertyChanged();
            _ = SaveSettingsAsync();
        }
    }
    public bool DefaultExportLog
    {
        get => Settings.ReportSettings.DefaultExportLog;
        set
        {
            if (Settings.ReportSettings.DefaultExportLog == value) return;
            Settings.ReportSettings.DefaultExportLog = value;
            OnPropertyChanged();
            _ = SaveSettingsAsync();
        }
    }
    public bool ExportReportsForCurrentProject
    {
        get => _exportReportsForCurrentProject;
        set
        {
            if (!SetProperty(ref _exportReportsForCurrentProject, value)) return;
            OnPropertyChanged(nameof(ReportSelectionSummary));
        }
    }
    public bool ExportCsvForCurrentProject
    {
        get => _exportCsvForCurrentProject;
        set { if (SetProperty(ref _exportCsvForCurrentProject, value)) OnPropertyChanged(nameof(ReportSelectionSummary)); }
    }
    public bool ExportJsonForCurrentProject
    {
        get => _exportJsonForCurrentProject;
        set { if (SetProperty(ref _exportJsonForCurrentProject, value)) OnPropertyChanged(nameof(ReportSelectionSummary)); }
    }
    public bool ExportLogForCurrentProject
    {
        get => _exportLogForCurrentProject;
        set { if (SetProperty(ref _exportLogForCurrentProject, value)) OnPropertyChanged(nameof(ReportSelectionSummary)); }
    }
    public bool CanExportAdvancedReports => IsOnboardingActive || _featureGateService.HasAccess(LicensedFeature.AdvancedReports);
    public string ReportSelectionSummary => !ExportReportsForCurrentProject
        ? "复制完成后不自动生成报告，可随时手动导出。"
        : CanExportAdvancedReports
            ? $"将自动导出：{string.Join("、", SelectedReportLabels())}"
            : "免费版将自动导出基础 CSV；JSON 与操作日志需专业版。";

    public ThemeMode SelectedTheme
    {
        get => Settings.Appearance.Theme;
        set
        {
            if (Settings.Appearance.Theme == value) return;
            Settings.Appearance.Theme = ThemeMode.Dark;
            ApplyAppearance("主题已更新");
            OnPropertyChanged();
            OnPropertyChanged(nameof(ThemeSummary));
        }
    }
    public AccentPreset SelectedAccent
    {
        get => Settings.Appearance.Accent;
        set
        {
            if (Settings.Appearance.Accent == value) return;
            Settings.Appearance.Accent = AccentPreset.KitaoBlue;
            ApplyAppearance("强调色已更新");
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsCustomAccent));
            OnPropertyChanged(nameof(AccentPreviewHex));
        }
    }
    public string CustomAccentColor
    {
        get => Settings.Appearance.CustomAccentColor;
        set
        {
            if (Settings.Appearance.CustomAccentColor == value) return;
            Settings.Appearance.CustomAccentColor = value;
            OnPropertyChanged();
        }
    }
    public bool IsCustomAccent => SelectedAccent == AccentPreset.Custom;
    public string AccentPreviewHex => _appearanceService.ResolveAccentHex(Settings.Appearance);
    public InterfaceDensity SelectedDensity
    {
        get => Settings.Appearance.Density;
        set
        {
            if (Settings.Appearance.Density == value) return;
            Settings.Appearance.Density = value;
            OnPropertyChanged(nameof(IsCompactDensity));
            ApplyAppearance("界面密度已更新");
            OnPropertyChanged();
        }
    }
    public bool IsCompactDensity => SelectedDensity == InterfaceDensity.Compact;
    public SidebarMode SelectedSidebarMode
    {
        get => Settings.Appearance.Sidebar;
        set
        {
            if (Settings.Appearance.Sidebar == value) return;
            Settings.Appearance.Sidebar = value;
            if (value == SidebarMode.AlwaysExpanded) Settings.Appearance.SidebarCollapsed = false;
            ApplyAppearance("侧栏行为已更新");
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsSidebarCollapsed));
            OnPropertyChanged(nameof(IsSidebarExpanded));
            OnPropertyChanged(nameof(SidebarWidth));
        }
    }
    public MotionPreference SelectedMotion
    {
        get => Settings.Appearance.Motion;
        set
        {
            if (Settings.Appearance.Motion == value) return;
            Settings.Appearance.Motion = value;
            ApplyAppearance("动效偏好已更新");
            OnPropertyChanged();
        }
    }
    public FontScale SelectedFontScale
    {
        get => Settings.Appearance.FontScale;
        set
        {
            if (Settings.Appearance.FontScale == value) return;
            Settings.Appearance.FontScale = value;
            ApplyAppearance("字号已更新");
            OnPropertyChanged();
        }
    }
    public bool IsSidebarCollapsed => Settings.Appearance.SidebarCollapsed || IsAssetLibraryPage && _shellViewportWidth < 1100d;
    public bool IsSidebarExpanded => !IsSidebarCollapsed;
    public double SidebarWidth => IsSidebarCollapsed
        ? SidebarLayoutMetrics.CollapsedWidth
        : SidebarLayoutMetrics.ExpandedWidth;
    public void RefreshSidebarPresentation()
    {
        OnPropertyChanged(nameof(IsSidebarCollapsed));
        OnPropertyChanged(nameof(IsSidebarExpanded));
        OnPropertyChanged(nameof(SidebarWidth));
    }
    public int PendingTaskCount => IsBusy ? 1 : 0;
    public int AttentionCount => ConflictCount + NotFoundCount + PartialMatchedCount;
    public int WorkbenchInProgressCount => ProjectHistory.Count(project => project.Status != PhotoProjectStatus.Completed);
    public int WorkbenchAttentionCount => AttentionCount;
    public int WorkbenchAwaitingReturnCount => WorkCalendarPage.AwaitingReturnCount;
    public int WorkbenchCompletedCount => ProjectHistory.Count(project => project.Status == PhotoProjectStatus.Completed);
    public string TaskCenterSummary => IsBusy ? $"正在处理：{StatusMessage}" : "暂无待处理任务";
    public string ThemeSummary => "光镜深色主题";
    public int CurrentWorkflowStep
    {
        get => _currentWorkflowStep;
        private set
        {
            if (!SetProperty(ref _currentWorkflowStep, Math.Clamp(value, 1, 4))) return;
            OnPropertyChanged(nameof(IsWorkflowStepOne));
            OnPropertyChanged(nameof(IsWorkflowStepTwo));
            OnPropertyChanged(nameof(IsWorkflowStepThree));
            OnPropertyChanged(nameof(IsWorkflowStepFour));
            OnPropertyChanged(nameof(WorkflowStepTitle));
            OnPropertyChanged(nameof(ShowIndexEmpty));
            OnPropertyChanged(nameof(ShowSelectionEmpty));
            OnPropertyChanged(nameof(ShowIndexWarning));
        }
    }
    public bool IsWorkflowStepOne => CurrentWorkflowStep == 1;
    public bool IsWorkflowStepTwo => CurrentWorkflowStep == 2;
    public bool IsWorkflowStepThree => CurrentWorkflowStep == 3;
    public bool IsWorkflowStepFour => CurrentWorkflowStep == 4;
    public string WorkflowStepTitle => CurrentWorkflowStep switch
    {
        1 => "第 1 步 · 添加照片来源并建立索引",
        2 => "第 2 步 · 导入客户选片编号",
        3 => "第 3 步 · 匹配并检查结果",
        _ => "第 4 步 · 设置输出、复制与报告"
    };
    public bool IsFreeEdition => !_licenseService.Current.IsPro;
    public bool IsProEdition => _licenseService.Current.IsPro;
    public string EditionLabel => IsProEdition ? "专业版" : "免费版";
    public string EditionActionText => IsProEdition ? "已激活" : "升级专业版";
    public string LicenseStatusMessage => _licenseService.Current.Message;
    public string LicenseDeviceText => $"设备：{_licenseService.Current.DeviceName}  ({_licenseService.Current.DeviceCount}/{_licenseService.Current.MaxDevices})";
    public string LicenseKeySuffixText => string.IsNullOrWhiteSpace(_licenseService.Current.LicenseKeySuffix)
        ? "未激活"
        : $"激活码尾号：{_licenseService.Current.LicenseKeySuffix}";
    public string OfflineLicenseText => _licenseService.Current.OfflineExpiresAt is { } expires
        ? $"离线可用至：{expires.LocalDateTime:yyyy-MM-dd HH:mm}"
        : "尚无离线授权凭据";
    public string LicenseActivatedAtText => _licenseService.Current.ActivatedAt is { } activated
        ? $"激活时间：{activated.LocalDateTime:yyyy-MM-dd HH:mm}"
        : "激活时间：—";
    public string LicenseLastValidatedText => _licenseService.Current.LastValidatedAt is { } validated
        ? $"最近验证：{validated.LocalDateTime:yyyy-MM-dd HH:mm}"
        : "最近验证：—";
    public string LicenseOfflineRemainingText => _licenseService.Current.OfflineRemaining(DateTimeOffset.UtcNow) is { } remaining
        ? remaining <= TimeSpan.Zero ? "离线宽限已结束" : $"离线剩余：{Math.Ceiling(remaining.TotalDays):N0} 天"
        : "离线剩余：—";
    public bool IsProductionLicenseConfigured => _licenseService.Configuration.IsCryptolensConfigured;
    public string ProductionLicenseConfigurationText => IsProductionLicenseConfigured
        ? "生产授权服务参数已配置"
        : "生产授权服务尚未配置；免费版可正常使用";
    public string LicenseKeyInput
    {
        get => _licenseKeyInput;
        set
        {
            var formatted = LicenseKeyFormatter.Normalize(value);
            if (SetProperty(ref _licenseKeyInput, formatted)) ActivateLicenseCommand.RaiseCanExecuteChanged();
        }
    }
    public string CurrentProjectStatus => _currentProject.Status switch
    {
        PhotoProjectStatus.Completed => "已完成",
        PhotoProjectStatus.Matching => "匹配中",
        PhotoProjectStatus.Ready => "可继续",
        PhotoProjectStatus.Failed => "需要检查",
        _ => "草稿"
    };
    public bool IsCurrentProjectReadOnly => !IsOnboardingActive && !IsProEdition &&
        (CountUniqueSelections() > ProjectEntitlementService.FreeSelectionLimit ||
         Sources.Count > ProjectEntitlementService.FreeSourceDirectoryLimit ||
         CollectionCategory == CollectionCategory.Custom);
    public string CurrentProjectAccessText => IsCurrentProjectReadOnly
        ? "此项目使用了专业版能力，当前以安全只读方式打开；升级后可立即继续。"
        : IsProEdition ? "专业版权限已生效" : "免费版：30 个唯一编号、1 个来源目录";

    public bool IsOnboardingActive => _onboardingService.State.IsActive;
    public bool IsOnboardingRequired => _onboardingService.State.IsRequired;
    public TutorialTarget TutorialTarget => _onboardingService.CurrentStep.Target;
    public int TutorialStepNumber => _onboardingService.State.CurrentStep;
    public int TutorialStepCount => _onboardingService.Steps.Count;
    public string TutorialStepProgress => $"第 {TutorialStepNumber} 步，共 {TutorialStepCount} 步";
    public string TutorialTitle => _onboardingService.CurrentStep.Title;
    public string TutorialInstruction => _onboardingService.CurrentStep.Instruction;
    public bool TutorialCanGoBack => _onboardingService.CurrentStep.AllowBack;
    public string TutorialErrorMessage { get => _onboardingService.State.ErrorMessage; private set { _onboardingService.State.ErrorMessage = value; OnPropertyChanged(); OnPropertyChanged(nameof(HasTutorialError)); RefreshCommands(); } }
    public bool HasTutorialError => !string.IsNullOrWhiteSpace(TutorialErrorMessage);
    public int TutorialExpectedReportCount => _tutorialExpectedReportCount;
    public int TutorialGeneratedReportCount => _tutorialGeneratedReportCount;
    public IReadOnlyList<string> TutorialMissingReports => _tutorialMissingReports;
    public string TutorialReportStatus => $"报告：已生成 {_tutorialGeneratedReportCount}/{_tutorialExpectedReportCount}";
    public bool ShowTutorialPrimaryAction => _onboardingService.CurrentStep.RequiredAction is TutorialAction.BeginTutorial or TutorialAction.LoadCustomerSelection or TutorialAction.ViewDetails or TutorialAction.AcknowledgeJpegQuality or TutorialAction.AcknowledgeEditions or TutorialAction.FinishTutorial;
    public string TutorialPrimaryActionLabel => _onboardingService.CurrentStep.RequiredAction switch
    {
        TutorialAction.BeginTutorial => "开始教程",
        TutorialAction.LoadCustomerSelection => "加载教程选片",
        TutorialAction.ViewDetails => "打开第一条匹配明细",
        TutorialAction.AcknowledgeJpegQuality => "我知道了",
        TutorialAction.AcknowledgeEditions => "继续免费使用",
        TutorialAction.FinishTutorial => $"开始使用{Branding.ProductName}",
        _ => string.Empty
    };

    public bool IsBusy { get => _isBusy; private set { if (SetProperty(ref _isBusy, value)) { OnPropertyChanged(nameof(PendingTaskCount)); OnPropertyChanged(nameof(TaskCenterSummary)); RefreshCommands(); } } }
    public string StatusMessage { get => _statusMessage; private set { if (SetProperty(ref _statusMessage, value)) OnPropertyChanged(nameof(CurrentPageStatus)); } }
    public string CurrentPageStatus => CurrentPage switch
    {
        "Tether" => TetherPage?.StatusText ?? "看守文件夹监看准备就绪",
        "WorkCalendar" => WorkCalendarPage.StatusText,
        "OnlineSelection" => OnlineSelectionPage.StatusText,
        "AssetLibrary" => "素材库工作区",
        "RawToJpeg" => RawToJpegPage?.StatusText ?? "RAW 转 JPG 准备就绪",
        "Workbench" or "ProjectCenter" => string.IsNullOrWhiteSpace(WorkbenchSchedule?.StatusText) ? "工作台准备就绪" : WorkbenchSchedule.StatusText,
        "Finance" => FinancePage?.StatusText ?? "本月暂无收支记录",
        "LocalSplit" => "请选择本地分片入口",
        "Workflow" => StatusMessage,
        "History" => ProjectHistory.Count == 0 ? "暂无本地项目历史" : $"共 {ProjectHistory.Count} 个本地项目",
        "Toolbox" => "工具箱准备就绪",
        "BatchCompress" => BatchCompressionPage?.StatusText ?? "批量压缩准备就绪",
        "Publishing" => PublishingPage?.StatusText ?? "发布导出准备就绪",
        "Watermark" => "水印工具准备就绪",
        "DeleteRejects" => "快速拒绝准备就绪",
        "FtpTool" => "FTP 工具准备就绪",
        "PhotoOrganize" => "整理图片准备就绪",
        "BatchRename" => "批量重命名准备就绪",
        "BatchConvert" => "批量转档准备就绪",
        "PhotoGrouping" => "照片分组准备就绪",
        "Collage" => "拼图工具准备就绪",
        "Activation" => LicenseStatusMessage,
        "Settings" => "设置更改会即时保存",
        "Help" => "帮助与教程",
        _ => "准备就绪"
    };
    public string BackgroundTaskStatus => TetherPage?.IsRunning == true && !IsTetherPage ? "看守文件夹会话正在后台运行" : string.Empty;
    public string NotificationStatus => ReminderNotifications?.Items.Count > 0 ? $"{ReminderNotifications.Items.Count} 条提醒待处理" : string.Empty;
    public string CurrentPageDetail => CurrentPage switch
    {
        "Tether" => TetherPage?.PreviewStatus ?? string.Empty,
        "WorkCalendar" => WorkCalendarPage.DisplayPeriod,
        "AssetLibrary" => "本地素材、视觉分析与批量任务共享同一工作区",
        "Workbench" or "ProjectCenter" => WorkbenchSchedule?.NextTodayText ?? string.Empty,
        _ => CurrentItem
    };
    public string CurrentPageProcessedText => CurrentPage is "Workflow" or "LocalSplit" ? $"已处理 {ProcessedCount:N0}" : string.Empty;
    public string CurrentItem { get => _currentItem; private set { if (SetProperty(ref _currentItem, value)) OnPropertyChanged(nameof(CurrentPageDetail)); } }
    public double ProgressPercent { get => _progressPercent; private set => SetProperty(ref _progressPercent, value); }
    public long ProcessedCount { get => _processedCount; private set { if (SetProperty(ref _processedCount, value)) OnPropertyChanged(nameof(CurrentPageProcessedText)); } }
    public int TotalCount { get => _totalCount; private set { if (!SetProperty(ref _totalCount, value)) return; OnPropertyChanged(nameof(HasSelections)); OnPropertyChanged(nameof(ShowSelectionEmpty)); OnPropertyChanged(nameof(ShowWorkflowResults)); OnPropertyChanged(nameof(ShowIndexWarning)); } }
    public int TargetFileCount { get => _targetFileCount; private set => SetProperty(ref _targetFileCount, value); }
    public int JpegMatchedCount { get => _jpegMatchedCount; private set => SetProperty(ref _jpegMatchedCount, value); }
    public int RawMatchedCount { get => _rawMatchedCount; private set => SetProperty(ref _rawMatchedCount, value); }
    public int CompleteMatchedCount { get => _completeMatchedCount; private set => SetProperty(ref _completeMatchedCount, value); }
    public int PartialMatchedCount { get => _partialMatchedCount; private set => SetProperty(ref _partialMatchedCount, value); }
    public int ConflictCount { get => _conflictCount; private set => SetProperty(ref _conflictCount, value); }
    public int NotFoundCount { get => _notFoundCount; private set => SetProperty(ref _notFoundCount, value); }
    public int CopiedCount { get => _copiedCount; private set => SetProperty(ref _copiedCount, value); }
    public int IndexedMediaCount { get => _indexedMediaCount; private set { if (!SetProperty(ref _indexedMediaCount, value)) return; OnPropertyChanged(nameof(HasIndexedMedia)); OnPropertyChanged(nameof(ShowIndexEmpty)); OnPropertyChanged(nameof(ShowIndexWarning)); RefreshCommands(); } }
    public bool HasSelections => TotalCount > 0;
    public bool HasIndexedMedia => IndexedMediaCount > 0;
    public bool ShowIndexEmpty => IsWorkflowStepOne && !HasIndexedMedia;
    public bool ShowSelectionEmpty => IsWorkflowStepTwo && !HasSelections;
    public bool ShowWorkflowResults => HasSelections;
    public bool ShowIndexWarning => IsWorkflowStepThree && !HasIndexedMedia && HasSelections;

    public RelayCommand AddSourceCommand { get; }
    public RelayCommand RemoveSourceCommand { get; }
    public RelayCommand ClearSourcesCommand { get; }
    public RelayCommand MoveSourceUpCommand { get; }
    public RelayCommand MoveSourceDownCommand { get; }
    public RelayCommand BrowseOutputCommand { get; }
    public RelayCommand ParseTextCommand { get; }
    public RelayCommand PasteCommand { get; }
    public RelayCommand ClearSelectionsCommand { get; }
    public AsyncRelayCommand ScanCommand { get; }
    public AsyncRelayCommand MatchCommand { get; }
    public AsyncRelayCommand CopyCommand { get; }
    public AsyncRelayCommand ExportReportCommand { get; }
    public RelayCommand OpenOutputCommand { get; }
    public RelayCommand CancelCommand { get; }
    public RelayCommand ClearTaskCommand { get; }
    public RelayCommand ShowDetailsCommand { get; }
    public AsyncRelayCommand TutorialPrimaryCommand { get; }
    public AsyncRelayCommand TutorialBackCommand { get; }
    public AsyncRelayCommand TutorialRetryCommand { get; }
    public AsyncRelayCommand TutorialRecreateDataCommand { get; }
    public AsyncRelayCommand HelpCommand { get; }
    public RelayCommand FeedbackCommand { get; }
    public RelayCommand NavigateCommand { get; }
    public RelayCommand OpenSettingsCommand { get; }
    public RelayCommand OpenToolboxPageCommand { get; }
    public RelayCommand TogglePinnedToolCommand { get; }
    public RelayCommand MovePinnedToolLeftCommand { get; }
    public RelayCommand MovePinnedToolRightCommand { get; }
    public RelayCommand RemovePinnedToolCommand { get; }
    public RelayCommand ResetQuickToolsCommand { get; }
    public RelayCommand ManageQuickToolsCommand { get; }
    public RelayCommand GoToWorkflowStepCommand { get; }
    public RelayCommand NewProjectCommand { get; }
    public AsyncRelayCommand ContinueProjectCommand { get; }
    public AsyncRelayCommand OpenProjectPlanningCommand { get; }
    public AsyncRelayCommand ReturnToPlanningCommand { get; }
    public Guid? ActivePhotographyProjectId => IsPlanningPage && PlanningPage?.ProjectId is Guid plan ? plan :
        IsTetherPage && TetherPage?.SelectedProject?.Id is Guid live ? live :
        CurrentPage == "ReferenceColor" && ReferenceColorPage.WorkflowProjectId is Guid studio ? studio :
        string.IsNullOrWhiteSpace(ProjectName) ? null : _currentProject.Id;
    public RelayCommand ChooseProjectFolderCommand { get; }
    public AsyncRelayCommand RefreshProjectHistoryCommand { get; }
    public AsyncRelayCommand ActivateLicenseCommand { get; }
    public AsyncRelayCommand DeactivateLicenseCommand { get; }
    public AsyncRelayCommand ValidateLicenseCommand { get; }
    public RelayCommand PurchaseCommand { get; }
    public AsyncRelayCommand SaveOutputPresetCommand { get; }
    public AsyncRelayCommand SaveProjectCommand { get; }
    public AsyncRelayCommand EditIndexedProjectCommand { get; }
    public AsyncRelayCommand RunBatchCommand { get; }
    public RelayCommand ToggleSidebarCommand { get; }
    public RelayCommand SetThemeCommand { get; }
    public RelayCommand ResetAppearanceCommand { get; }
    public RelayCommand ApplyCustomAccentCommand { get; }
    public RelayCommand OpenLogDirectoryCommand { get; }
    public RelayCommand DismissToastCommand { get; }
    public RelayCommand CloseSettingsCommand { get; }
    public RelayCommand CloseCurrentSurfaceCommand { get; }
    public RelayCommand ReturnToOriginCommand { get; }
    public RelayCommand ReturnToWorkbenchCommand { get; }
    public RelayCommand ExitCommand { get; }
    public RelayCommand ToggleCompactDensityCommand { get; }
    public event EventHandler? TutorialVisualStateChanged;
    public event EventHandler? CloseRequested;
    public event EventHandler? UpgradeTutorialOfferRequested;

    public async Task InitializeAsync()
    {
        Settings = await _settingsService.LoadAsync();
#if MODULAR_HARNESS_DEV_PREVIEW
        // The modular harness is a deterministic foreground acceptance host. Keep its
        // isolated profile on the Workbench instead of starting the product tutorial.
        Settings.OnboardingLegacyUser = true;
        Settings.OnboardingUpgradeOfferShown = true;
#endif
        _weatherState?.Apply(Settings.Weather);
        Settings.ProductQuickToolLayout ??= new ProductQuickToolLayout();
        Settings.PinnedQuickTools = ProductToolboxPolicy.Normalize(Settings.ProductQuickToolLayout.OrderedToolIds);
        Settings.ProductQuickToolLayout.OrderedToolIds = Settings.PinnedQuickTools.ToList();
        RefreshToolPinState();
        OnPropertyChanged(nameof(PinnedToolboxItems));
        OnPropertyChanged(nameof(DisplayedPinnedToolboxItems));
        OnPropertyChanged(nameof(OverflowPinnedToolboxItems));
        _appearanceService.Initialize(Settings.Appearance);
        // Old tutorial retirement applies to new installs, upgrades and interrupted old steps.
        // No recursive history scan and no demo setup is necessary for product startup.
        await _onboardingService.InitializeAsync(Settings, existingUser: true);
        var savedSources = Settings.SourceDirectories.Count > 0
            ? Settings.SourceDirectories.OrderBy(x => x.Priority)
            : Settings.RecentRawDirectories.Distinct(StringComparer.OrdinalIgnoreCase)
                .Select((path, priority) => new SourceDirectorySetting(path, SourceDirectoryType.Mixed, priority));
        foreach (var source in savedSources)
        {
            Sources.Add(new SourceDirectoryEntry { Path = source.Path, DirectoryType = source.DirectoryType, Priority = source.Priority });
        }

        _collectionCategory = Settings.DefaultCollectionCategory;
        _customerJpegMode = Settings.CustomerJpegMode ?? CustomerJpegHandlingMode.Strict;
        _customExtensionsText = string.Join(' ', Settings.CustomExtensions);
        OnPropertyChanged(nameof(CollectionCategory));
        OnPropertyChanged(nameof(IsCustomCategory));
        OnPropertyChanged(nameof(AllowCustomerJpegFallback));
        OnPropertyChanged(nameof(CustomerJpegMode));
        OnPropertyChanged(nameof(ShowCustomerJpegWarning));
        OnPropertyChanged(nameof(CustomExtensionsText));
        OutputBaseDirectory = Settings.RecentOutputDirectory;
        ProjectName = Settings.RecentProjectName;
        OutputMode = Settings.OutputMode;
        InitializeCurrentReportOptions();

        _mediaIndex = await _indexService.LoadCacheAsync() ?? new MediaIndexSnapshot();
        var configuredRoots = Sources.Select(x => NormalizePathForComparison(x.Path)).OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToArray();
        var cachedRoots = _mediaIndex.Files.Select(x => NormalizePathForComparison(x.SourceRoot)).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToArray();
        if (!configuredRoots.SequenceEqual(cachedRoots, StringComparer.OrdinalIgnoreCase)) _mediaIndex = new MediaIndexSnapshot();
        IndexedMediaCount = _mediaIndex.Files.Count;
        ProjectHistory.Clear();
        foreach (var project in await _projectHistoryService.LoadVisibleAsync()) ProjectHistory.Add(project);
        OutputPresets.Clear();
        foreach (var preset in await _outputPresetService.LoadAsync()) OutputPresets.Add(preset);
        if (WorkCalendarPage is not null) await WorkCalendarPage.InitializeAsync();
        if (WorkbenchSchedule is not null) await WorkbenchSchedule.InitializeAsync();
        if (TetherPage is not null) await TetherPage.InitializeAsync();
        if (ProjectHistory.FirstOrDefault() is { } recent) _currentProject = recent;
        RegenerateOutputFolderName();
        _initialized = true;
#if MODULAR_HARNESS_DEV_PREVIEW
        NavigateToSurface(PrimaryNavigationPolicy.Workbench, recordHistory: false);
#else
        NavigateToSurface(PrimaryNavigationPolicy.Normalize(Settings.LastPrimaryPage), recordHistory: false);
#endif
        StatusMessage = IndexedMediaCount > 0
            ? $"已载入综合索引，共 {IndexedMediaCount:N0} 个文件"
            : "请添加照片来源目录并建立索引";
        NotifyTutorialChanged();
        OnLicenseChanged();
    }

    private void ChildPage_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (ReferenceEquals(sender, WorkCalendarPage) && e.PropertyName == nameof(WorkCalendarViewModel.AwaitingReturnCount))
            OnPropertyChanged(nameof(WorkbenchAwaitingReturnCount));
        if (e.PropertyName is nameof(WorkCalendarViewModel.StatusText) or nameof(WorkCalendarViewModel.DisplayPeriod) or
            nameof(TetherCaptureViewModel.StatusText) or nameof(TetherCaptureViewModel.PreviewStatus) or nameof(TetherCaptureViewModel.IsRunning) or
            nameof(WorkbenchScheduleViewModel.StatusText) or nameof(WorkbenchScheduleViewModel.NextTodayText) or
            nameof(FinanceViewModel.StatusText))
        {
            OnPropertyChanged(nameof(CurrentPageStatus));
            OnPropertyChanged(nameof(CurrentPageDetail));
            OnPropertyChanged(nameof(BackgroundTaskStatus));
        }
    }

    private async void ReminderNotifications_OpenBookingRequested(object? sender, Guid bookingId)
    {
        NavigateToSurface("WorkCalendar");
        await WorkCalendarPage.OpenBookingDetailsAsync(bookingId).ConfigureAwait(true);
    }

    private void WorkbenchSchedule_OpenCalendarRequested(object? sender, EventArgs e) => NavigateToSurface("WorkCalendar");

    private async void WorkCalendarPage_CalendarPageRequested(object? sender, EventArgs e)
    {
        NavigateToSurface("WorkCalendar");
        await WorkCalendarPage.ActivateAsync().ConfigureAwait(true);
    }

    public async Task NavigateToCalendarDetailsAsync(DateTime date)
    {
        WorkCalendarPage.ViewDayDetailsCommand.Execute(date.Date);
        await Task.CompletedTask;
    }

    public async Task NavigateToCalendarBookingAsync(Guid bookingId)
    {
        NavigateToSurface("WorkCalendar");
        await WorkCalendarPage.NavigateToBookingAsync(bookingId).ConfigureAwait(true);
    }

    public async Task OpenPlanningAsync(Guid projectId, Guid? bookingId = null, Guid? shotId = null)
    {
        if (PlanningPage is null) return;
        await PlanningPage.OpenProjectSafelyAsync(projectId, bookingId, shotId).ConfigureAwait(true);
        NavigateToSurface("Planning");
        if (PlanningPage.ProjectId == projectId) PlanningNavigationCompleted?.Invoke(this, EventArgs.Empty);
    }

    private async Task ShowPlanningOverviewAsync()
    {
        NavigateToSurface("Planning");
        if (PlanningPage is not null) await PlanningPage.ShowOverviewAsync();
    }

    public void AttachPlanningPage(PlanningCenterViewModel planningPage)
    {
        PlanningPage = planningPage;
        if (FinancePage is not null) PlanningPage.ReadPlanningExpenses = FinancePage.ReadProjectExpensesAsync;
        PlanningPage.ColorSchemeRequested += async (_, projectId) => { await ReferenceColorPage.AcceptContextAsync(projectId, null, null); NavigateToSurface("ReferenceColor"); };
        PlanningPage.ColorReferenceRequested += async (_, context) => { await ReferenceColorPage.AcceptContextAsync(context.ProjectId, null, null); await ReferenceColorPage.Editor.SelectLookAsync(context.LookId); NavigateToSurface("ReferenceColor"); };
        PlanningPage.CalendarRequested += async (_, bookingId) => await NavigateToCalendarBookingAsync(bookingId);
        PlanningPage.ProjectContextChanged += (_, _) =>
        {
            Settings.LastPlanningProjectId = PlanningPage.ProjectId;
            Settings.LastPlanningShotId = PlanningPage.SelectedShot?.ShotId;
        };
        PlanningPage.EnterTetherRequested += async (_, context) =>
        {
            if (TetherPage is not null) await TetherPage.ApplyExecutionContextAsync(context).ConfigureAwait(true);
            NavigateToSurface("Tether");
        };
        PlanningPage.ViewAssetsRequested += (_,request)=>WorkCalendarPage_AssetLibraryRequested(this,request);
        OnPropertyChanged(nameof(PlanningPage));
    }

    private void WorkCalendarPage_AssetLibraryRequested(object? sender, AssetLibraryNavigationRequestEventArgs request)
    {
        NavigateToSurface("AssetLibrary");
        AssetLibraryFilterRequested?.Invoke(this, request);
    }

    public async Task HandleDropAsync(string[]? paths, string? text)
    {
        var tutorialSession = CaptureTutorialSession();
        if (IsBusy) return;
        if (IsOnboardingActive && !CanTutorial(TutorialAction.LoadCustomerSelection))
        {
            TutorialErrorMessage = "请先完成当前高亮步骤。";
            return;
        }
        if (IsOnboardingActive && paths is { Length: > 0 } && paths.Any(path => !_onboardingService.IsTutorialPath(path)))
        {
            TutorialErrorMessage = "教程模式只接受内置演示文件，不会读取你的真实照片。";
            return;
        }
        if (paths is { Length: > 0 })
        {
            await RunOperationAsync("读取客户选片", async (token, operationSession) =>
            {
                var limited = await _inputParser.ParseDroppedItemsForProjectAsync(paths, Selections.ToList(), _projectEntitlementService, IsOnboardingActive, CreateProgress(operationSession), token);
                EnsureTutorialSessionCurrent(operationSession, token);
                AddInputs(limited.Accepted, applyLimit: false);
                if (limited.LimitReached) ShowUpgradePrompt(limited.Message);
                StatusMessage = limited.LimitReached
                    ? $"已加入 {limited.Accepted.Count:N0} 条记录，另有 {limited.Rejected.Count:N0} 条超过免费版上限"
                    : $"已加入 {limited.Accepted.Count:N0} 条客户选片记录";
            }, tutorialSession);
            if (!IsTutorialSessionCurrent(tutorialSession)) return;
            if (IsOnboardingActive) await AdvanceTutorialAsync(TutorialAction.LoadCustomerSelection, CreateTutorialContext());
        }
        if (!string.IsNullOrWhiteSpace(text)) AddInputs(_inputParser.ParseText(text).Select(x => new ParsedSelectionInput(x)));
    }

    public void CaptureWindowState(double width, double height, double left, double top)
    {
        Settings.WindowWidth = width;
        Settings.WindowHeight = height;
        Settings.WindowLeft = left;
        Settings.WindowTop = top;
    }

    public async Task SaveSettingsAsync()
    {
        var productQuickTools = CurrentProductQuickTools();
        Settings.ProductQuickToolLayout ??= new ProductQuickToolLayout();
        Settings.ProductQuickToolLayout.SchemaVersion = ProductQuickToolLayout.CurrentSchemaVersion;
        Settings.ProductQuickToolLayout.OrderedToolIds = productQuickTools.ToList();
        if (_weatherState is not null) Settings.Weather = _weatherState.Snapshot();
        if (IsOnboardingActive)
        {
            await _settingsService.SaveAsync(Settings);
            Settings.PinnedQuickTools = productQuickTools;
            await _quickToolsRepository.SaveAsync(productQuickTools);
            return;
        }

        Settings.RecentRawDirectories = Sources.Select(x => x.Path).ToList();
        Settings.SourceDirectories = Sources.Select((source, priority) =>
            new SourceDirectorySetting(source.Path, source.DirectoryType, priority)).ToList();
        Settings.RecentOutputDirectory = OutputBaseDirectory;
        Settings.RecentProjectName = ProjectName;
        Settings.OutputMode = OutputMode;
        Settings.DefaultCollectionCategory = CollectionCategory;
        Settings.CustomerJpegMode = CustomerJpegMode;
        Settings.AllowCustomerJpegFallback = CustomerJpegMode == CustomerJpegHandlingMode.AllowCustomerFile;
        var custom = MediaExtensionPolicy.ParseCustomExtensions(CustomExtensionsText);
        if (custom.IsValid) Settings.CustomExtensions = custom.Extensions.ToList();
        await _settingsService.SaveAsync(Settings);
        Settings.PinnedQuickTools = productQuickTools;
        await _quickToolsRepository.SaveAsync(productQuickTools);
    }

    private void AddSource()
    {
        if (IsOnboardingActive)
        {
            var path = _onboardingService.Sandbox.SourceRoot;
            if (!Sources.Any(x => string.Equals(x.Path, path, StringComparison.OrdinalIgnoreCase)))
            {
                Sources.Add(new SourceDirectoryEntry { Path = path, DirectoryType = SourceDirectoryType.Mixed, Priority = 0 });
            }
            SelectedSource = Sources.First(x => string.Equals(x.Path, path, StringComparison.OrdinalIgnoreCase));
            InvalidateMediaIndex("已加入教程照片来源目录，请继续扫描。", false);
            _ = AdvanceTutorialAsync(TutorialAction.AddSourceDirectory, CreateTutorialContext());
            return;
        }
        var sourceAccess = _projectEntitlementService.CanAddSourceDirectory(Sources.Count);
        if (!sourceAccess.Allowed)
        {
            ShowUpgradePrompt(sourceAccess.Message);
            return;
        }
        var folder = _dialogService.ChooseFolder("选择照片来源目录", Sources.LastOrDefault()?.Path);
        if (folder is null || Sources.Any(x => string.Equals(x.Path, folder, StringComparison.OrdinalIgnoreCase))) return;
        Sources.Add(new SourceDirectoryEntry { Path = folder, DirectoryType = SourceDirectoryType.Mixed, Priority = Sources.Count });
        InvalidateMediaIndex("已添加照片来源目录，请扫描或重新建立索引。", clearMatches: false);
    }

    private void RemoveSource()
    {
        if (SelectedSource is null) return;
        if (IsOnboardingActive)
        {
            _dialogService.ShowInfo("这个按钮可以移除搜索目录，但不会删除硬盘中的照片。教程会保留演示目录供后续步骤使用。");
            _ = AdvanceTutorialAsync(TutorialAction.RemoveSourceDirectory, CreateTutorialContext());
            return;
        }
        Sources.Remove(SelectedSource);
        InvalidateMediaIndex("照片来源目录已变化，请重新扫描索引。", clearMatches: true);
    }

    private void ClearSources()
    {
        Sources.Clear();
        InvalidateMediaIndex("已清空照片来源目录和当前索引。", clearMatches: true);
    }

    private void MoveSource(int offset)
    {
        if (SelectedSource is null) return;
        var oldIndex = Sources.IndexOf(SelectedSource);
        var newIndex = oldIndex + offset;
        if (oldIndex < 0 || newIndex < 0 || newIndex >= Sources.Count) return;
        Sources.Move(oldIndex, newIndex);
        for (var index = 0; index < Sources.Count; index++) Sources[index].Priority = index;
        InvalidateMediaIndex("照片来源目录优先级已变化，请重新扫描索引。", clearMatches: true);
        RefreshCommands();
    }

    private void InvalidateMediaIndex(string message, bool clearMatches)
    {
        _mediaIndex = new MediaIndexSnapshot();
        IndexedMediaCount = 0;
        _matchCompleted = false;
        if (clearMatches) ResetMatchResults();
        StatusMessage = message;
        RefreshCommands();
    }

    private void BrowseOutput()
    {
        if (IsOnboardingActive)
        {
            OutputBaseDirectory = _onboardingService.Sandbox.Output;
            StatusMessage = "教程输出目录已设置；所有文件只会写入 Tutorial 沙盒。";
            _ = AdvanceTutorialAsync(TutorialAction.SelectOutputDirectory, CreateTutorialContext());
            return;
        }
        var folder = _dialogService.ChooseOutputFolder("选择输出目录", OutputBaseDirectory);
        if (folder is not null) OutputBaseDirectory = folder;
    }

    private void PasteText()
    {
        if (IsOnboardingActive)
        {
            TextInput = File.ReadAllText(_onboardingService.Sandbox.SelectionText);
            StatusMessage = "教程编号已粘贴到输入框，请点击解析编号。";
            _ = AdvanceTutorialAsync(TutorialAction.PasteNumbers, CreateTutorialContext());
            return;
        }
        var text = _clipboardService.GetText();
        if (string.IsNullOrWhiteSpace(text))
        {
            _dialogService.ShowInfo("剪贴板中没有可解析的文本。");
            return;
        }
        TextInput = text;
        AddInputs(_inputParser.ParseText(text).Select(x => new ParsedSelectionInput(x)));
    }

    private void ParseText()
    {
        var result = _inputParser.ParseTextForProject(TextInput, Selections, _projectEntitlementService, IsOnboardingActive);
        AddInputs(result.Accepted, applyLimit: false);
        if (result.LimitReached) ShowUpgradePrompt(result.Message);
        if (IsOnboardingActive) _ = AdvanceTutorialAsync(TutorialAction.ParseNumbers, CreateTutorialContext());
    }

    private void AddInputs(IEnumerable<ParsedSelectionInput> inputs, bool applyLimit = true)
    {
        var materialized = inputs.Where(x => !string.IsNullOrWhiteSpace(x.OriginalInput)).ToList();
        if (applyLimit)
        {
            var limited = _projectEntitlementService.ApplySelectionLimit(Selections, materialized, IsOnboardingActive);
            materialized = limited.Accepted.ToList();
            if (limited.LimitReached) ShowUpgradePrompt(limited.Message);
        }
        var added = 0;
        foreach (var input in materialized)
        {
            var normalized = _normalizer.Normalize(input.OriginalInput);
            Selections.Add(new MediaSelectionItem
            {
                OriginalInput = input.OriginalInput,
                CustomerInputFilePath = input.CustomerInputFilePath,
                NormalizedName = normalized.ComparisonName,
                NumericId = normalized.NumericId
            });
            added++;
        }
        if (added == 0) return;
        _matchCompleted = false;
        MarkDuplicates();
        StatusMessage = IndexedMediaCount == 0
            ? $"已解析 {added:N0} 条记录；请先建立照片文件索引"
            : $"已解析 {added:N0} 条记录，等待匹配";
        UpdateStatistics();
        OnPropertyChanged(nameof(IsCurrentProjectReadOnly));
        OnPropertyChanged(nameof(CurrentProjectAccessText));
        RefreshCommands();
    }

    private async Task ScanAsync()
    {
        var tutorialSession = CaptureTutorialSession();
        if (!CanModifyCurrentProject()) return;
        await RunOperationAsync("扫描照片文件", async (token, operationSession) =>
        {
            var extensions = Settings.EnabledJpegExtensions
                .Concat(Settings.EnabledRawExtensions)
                .Concat(CollectionCategory == CollectionCategory.Custom ? CurrentCustomExtensions() : [])
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
            var sources = Sources.Select(source => new SourceDirectoryEntry
            {
                Path = source.Path,
                DirectoryType = source.DirectoryType,
                Priority = source.Priority
            }).ToList();
            for (var index = 0; index < sources.Count; index++) sources[index].Priority = index;
            var mediaIndex = await _indexService.ScanAsync(sources, extensions, CreateProgress(operationSession), token);
            EnsureTutorialSessionCurrent(operationSession, token);
            _mediaIndex = mediaIndex;
            IndexedMediaCount = _mediaIndex.Files.Count;
            var jpegCount = _mediaIndex.Files.Count(file => file.Category == FileCategory.Jpeg);
            var rawCount = _mediaIndex.Files.Count(file => file.Category == FileCategory.Raw);
            StatusMessage = $"综合索引已更新：JPG {jpegCount:N0}，RAW {rawCount:N0}，共 {IndexedMediaCount:N0} 个文件；跳过 {_mediaIndex.SkippedDirectoryCount:N0} 个不可访问目录";
            CurrentWorkflowStep = 2;
            await SaveSettingsAsync();
        }, tutorialSession);
        if (!IsTutorialSessionCurrent(tutorialSession)) return;
        if (IsOnboardingActive && CanTutorial(TutorialAction.ScanSourceFiles))
        {
            await AdvanceTutorialAsync(TutorialAction.ScanSourceFiles, CreateTutorialContext());
            if (CanTutorial(TutorialAction.CancelSimulatedTask)) await StartTutorialCancellationDemoAsync();
        }
    }

    private async Task MatchAsync()
    {
        var tutorialSession = CaptureTutorialSession();
        if (!CanModifyCurrentProject()) return;
        await RunOperationAsync("匹配选片文件", async (token, operationSession) =>
        {
            var decisions = await _matchService.MatchAsync(Selections.ToList(), _mediaIndex, CreateMatchOptions(), token);
            EnsureTutorialSessionCurrent(operationSession, token);
            foreach (var decision in decisions)
            {
                Selections.First(x => x.Id == decision.ItemId).ApplyMatch(decision);
            }
            _matchCompleted = true;
            CurrentWorkflowStep = 3;
            SelectedSelection ??= Selections.FirstOrDefault();
            UpdateStatistics();
            StatusMessage = $"匹配完成：完整 {CompleteMatchedCount:N0}，部分 {PartialMatchedCount:N0}，冲突 {ConflictCount:N0}，未找到 {NotFoundCount:N0}";
            if (operationSession is null)
            {
                _currentProject.Status = PhotoProjectStatus.Ready;
                await SaveCurrentProjectAsync();
                await _matchDecisionRepository.SaveAsync(_currentProject.Id, Selections.ToList(), token);
            }
        }, tutorialSession);
        if (!IsTutorialSessionCurrent(tutorialSession)) return;
        if (IsOnboardingActive) await AdvanceTutorialAsync(TutorialAction.MatchFiles, CreateTutorialContext());
    }

    private async Task CopyAsync()
    {
        var tutorialSession = CaptureTutorialSession();
        if (!CanModifyCurrentProject()) return;
        if (string.IsNullOrWhiteSpace(OutputBaseDirectory))
        {
            _dialogService.ShowError("请先选择输出目录。");
            return;
        }
        TaskResultSummary copyResult = TaskResultSummary.Empty;
        await RunOperationAsync("复制已匹配文件", async (token, operationSession) =>
        {
            var summary = await _copyService.CopyAsync(Selections.ToList(), OutputDirectory, OutputMode, CreateProgress(operationSession), token);
            EnsureTutorialSessionCurrent(operationSession, token);
            foreach (var outcome in summary.Outcomes)
            {
                var item = Selections.First(x => x.Id == outcome.ItemId);
                var result = item.FormatResults.First(x => x.Key == outcome.FormatKey);
                result.Status = outcome.Status;
                result.OutputPath = outcome.DestinationPath;
                result.ErrorMessage = outcome.ErrorMessage;
                result.OperationTime = outcome.OperationTime;
                item.RefreshOverallStatus();
                item.Note = BuildItemNote(item);
            }
            copyResult = new TaskResultSummary(summary.Outcomes.Count, summary.CopiedCount, summary.FailedCount, summary.SkippedCount, 0, 0, 0, 0);
            var reportExported = IsOnboardingActive || ExportReportsForCurrentProject;
            if (reportExported)
            {
                await _reportService.ExportAsync(OutputDirectory, CollectionCategory, Selections.ToList(), token, CreateReportExportOptions());
                EnsureTutorialSessionCurrent(operationSession, token);
            }
            UpdateStatistics();
            StatusMessage = $"复制完成：成功 {summary.CopiedCount:N0}，失败 {summary.FailedCount:N0}{(reportExported ? "；报告已导出" : "；未自动导出报告")}";
            if (operationSession is null)
            {
                var completed = summary.CopiedCount > 0 && summary.CopiedCount == summary.Outcomes.Count;
                _currentProject.Status = completed ? PhotoProjectStatus.Completed : PhotoProjectStatus.Failed;
                _currentProject.CompletedAt = completed ? DateTimeOffset.UtcNow : null;
                await SaveCurrentProjectAsync();
                await _matchDecisionRepository.SaveAsync(_currentProject.Id, Selections.ToList(), token);
            }
            OnPropertyChanged(nameof(OutputDirectory));
            RefreshCommands();
        }, tutorialSession, matchedCopyResult: () => copyResult);
        if (!IsTutorialSessionCurrent(tutorialSession)) return;
        if (IsOnboardingActive)
        {
            Settings.OnboardingTutorialOutputDirectory = OutputDirectory;
            _tutorialOutputDirectoryOverride = OutputDirectory;
            await SaveSettingsAsync();
            await AdvanceTutorialAsync(TutorialAction.CopyMatchedFiles, CreateTutorialContext());
        }
    }

    private async Task ExportReportAsync()
    {
        var tutorialSession = CaptureTutorialSession();
        _lastOperationSucceeded = false;
        await RunOperationAsync("导出匹配报告", async (token, operationSession) =>
        {
            var options = IsOnboardingActive ? ReportExportOptions.Pro : CreateReportExportOptions(manualExport: true);
            await _reportService.ExportAsync(OutputDirectory, CollectionCategory, Selections.ToList(), token, options);
            EnsureTutorialSessionCurrent(operationSession, token);
            _lastOperationSucceeded = true;
            StatusMessage = IsOnboardingActive
                ? "教程报告已导出：CSV、JSON、操作日志 TXT"
                : CanExportAdvancedReports ? $"已导出：{string.Join("、", SelectedReportLabels())}" : "免费版基础 CSV 报告已导出";
            RefreshCommands();
        }, tutorialSession);
        if (!IsTutorialSessionCurrent(tutorialSession)) return;
        if (IsOnboardingActive)
        {
            UpdateTutorialReportStatus();
            if (!_lastOperationSucceeded)
            {
                TutorialErrorMessage = $"报告导出未完成（已生成 {_tutorialGeneratedReportCount}/{_tutorialExpectedReportCount}）：{string.Join("、", _tutorialMissingReports)}";
                return;
            }
            var context = CreateTutorialContext();
            await AdvanceTutorialAsync(TutorialAction.ExportReports, context);
            if (!context.ReportsExist)
            {
                TutorialErrorMessage = $"教程报告未完整生成（已生成 {_tutorialGeneratedReportCount}/{_tutorialExpectedReportCount}）：{string.Join("、", _tutorialMissingReports)}";
            }
        }
    }

    private void ShowDetails(object? parameter)
    {
        if (parameter is not MediaSelectionItem item) return;
        SelectedSelection = item;
        var showAdvancedDetails = IsOnboardingActive ||
            _featureGateService.HasAccess(LicensedFeature.AdvancedJpegQualityAssessment) ||
            _featureGateService.HasAccess(LicensedFeature.AdvancedConflictResolution);
        if (_dialogService.ShowMediaDetails(item, showAdvancedDetails))
        {
            item.RefreshOverallStatus();
            item.Note = BuildItemNote(item);
            _matchCompleted = true;
            UpdateStatistics();
            RefreshCommands();
        }
        if (IsOnboardingActive)
        {
            _tutorialDetailsViewed = true;
            _ = AdvanceTutorialAsync(TutorialAction.ViewDetails, CreateTutorialContext());
        }
    }

    private void OpenOutput()
    {
        if (!Directory.Exists(OutputDirectory)) return;
        try
        {
            Process.Start(new ProcessStartInfo(OutputDirectory) { UseShellExecute = true });
            _tutorialOutputOpened = true;
            if (IsOnboardingActive) _ = AdvanceTutorialAsync(TutorialAction.OpenOutputDirectory, CreateTutorialContext());
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            _dialogService.ShowError("无法打开教程输出文件夹，请检查系统策略后重试。");
        }
    }

    private void ClearSelections()
    {
        Selections.Clear();
        _matchCompleted = false;
        StatusMessage = "已清空客户选片记录";
        if (IsOnboardingActive)
        {
            RestoreTutorialSelections();
            _ = AdvanceTutorialAsync(TutorialAction.ClearSelections, CreateTutorialContext());
        }
    }

    private void ClearTask()
    {
        var outputPreserved = !IsOnboardingActive || Directory.Exists(OutputDirectory);
        Selections.Clear();
        TextInput = string.Empty;
        _matchCompleted = false;
        ProgressPercent = 0;
        CurrentItem = string.Empty;
        ProcessedCount = 0;
        InitializeCurrentReportOptions();
        RegenerateOutputFolderName();
        StatusMessage = "已清空当前任务";
        if (IsOnboardingActive) _ = AdvanceTutorialAsync(TutorialAction.ClearCurrentTask, CreateTutorialContext() with { OutputPreserved = outputPreserved });
    }

    public Task RespondToUpgradeOfferAsync(bool startTutorial) => Task.CompletedTask;

    private bool CanTutorial(TutorialAction action) => _onboardingService.CanPerform(action);

    private async Task TutorialPrimaryAsync()
    {
        switch (_onboardingService.CurrentStep.RequiredAction)
        {
            case TutorialAction.BeginTutorial:
                await PrepareTutorialWorkspaceAsync(resetProgress: false);
                await AdvanceTutorialAsync(TutorialAction.BeginTutorial, CreateTutorialContext());
                break;
            case TutorialAction.LoadCustomerSelection:
                await HandleDropAsync([_onboardingService.Sandbox.CustomerJpeg], null);
                break;
            case TutorialAction.ViewDetails:
                if (Selections.FirstOrDefault() is { } firstItem)
                {
                    ShowDetails(firstItem);
                }
                else
                {
                    TutorialErrorMessage = "没有可查看的匹配记录，请返回上一步重新匹配。";
                }
                break;
            case TutorialAction.AcknowledgeJpegQuality:
                await AdvanceTutorialAsync(TutorialAction.AcknowledgeJpegQuality, CreateTutorialContext());
                break;
            case TutorialAction.AcknowledgeEditions:
                await AdvanceTutorialAsync(TutorialAction.AcknowledgeEditions, CreateTutorialContext());
                break;
            case TutorialAction.FinishTutorial:
                var wasReplay = !IsOnboardingRequired;
                await AdvanceTutorialAsync(TutorialAction.FinishTutorial, CreateTutorialContext());
                if (wasReplay)
                {
                    RestoreNormalWorkspace();
                }
                else
                {
                    ClearTutorialWorkspace();
                    StatusMessage = $"欢迎使用{Branding.ProductName}";
                }
                break;
        }
    }

    private async Task TutorialBackAsync()
    {
        await _onboardingService.BackAsync();
        await RestoreTutorialWorkspaceAsync();
        NotifyTutorialChanged();
    }

    public void ForceExitTutorial()
    {
        if (!IsOnboardingActive) return;

        _tutorialExitInProgress = true;
        var operationCancellation = _operationCancellation;
        var operationCompletion = _operationCompletion;
        var pendingTasks = new Task?[]
        {
            _tutorialCancellationTask,
            operationCompletion?.Task,
            _tutorialActionTask
        };
        _tutorialCancellationTask = null;
        _tutorialActionTask = null;

        _onboardingService.DetachForExit();
        operationCancellation?.Cancel();
        _tutorialCancellationDemoActive = false;
        if (ReferenceEquals(_operationCancellation, operationCancellation)) _operationCancellation = null;
        if (ReferenceEquals(_operationCompletion, operationCompletion)) _operationCompletion = null;
        IsBusy = false;
        RestoreNormalWorkspace();
        ReturnToWorkbench();
        StatusMessage = "教程已安全退出；当前工作区和用户文件未被删除。";
        NotifyTutorialChanged();

        _tutorialExitCleanupTask = CompleteTutorialExitAsync(pendingTasks);
    }

    public void RecoverStartupWorkspace()
    {
        ForceExitTutorial();
        NavigateToSurface("Workbench", recordHistory: false);
        StatusMessage = "已恢复到安全启动状态，部分上次会话设置未加载。";
    }

    private async Task CompleteTutorialExitAsync(IEnumerable<Task?> pendingTasks)
    {
        var cleanupTasks = pendingTasks
            .Where(task => task is not null)
            .Cast<Task>()
            .Append(_onboardingService.ExitAsync())
            .Select(ObserveTutorialCleanupAsync)
            .ToArray();

        try
        {
            await Task.WhenAll(cleanupTasks).WaitAsync(TimeSpan.FromMilliseconds(500)).ConfigureAwait(true);
        }
        catch (TimeoutException)
        {
            _logService.Info("Tutorial cleanup timed out; the tutorial UI was already detached.");
        }
        finally
        {
            _tutorialExitInProgress = false;
            RefreshCommands();
        }
    }

    private async Task ObserveTutorialCleanupAsync(Task task)
    {
        try
        {
            await task.ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or ObjectDisposedException)
        {
            _logService.Error("教程后台收尾失败；界面已恢复。", ex);
        }
    }

    private async Task RetryTutorialStepAsync()
    {
        if (!IsOnboardingActive) return;
        TutorialErrorMessage = string.Empty;
        if (_onboardingService.CurrentStep.RequiredAction == TutorialAction.ExportReports)
        {
            await ExportReportAsync();
        }
        else
        {
            NotifyTutorialChanged();
        }
    }

    private async Task RecreateTutorialDataAsync()
    {
        try
        {
            await _onboardingService.ResetTutorialDataAsync();
            await PrepareTutorialWorkspaceAsync(resetProgress: false);
            TutorialErrorMessage = string.Empty;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            TutorialErrorMessage = "教程示例文件创建失败，请检查磁盘空间后重试。";
        }
    }

    private Task ShowHelpAsync()
    {
        // Legacy HelpAction values remain deserializable but cannot restart/delete demo data.
        _dialogService.ShowHelp();
        return Task.CompletedTask;
    }

    private async Task PrepareTutorialWorkspaceAsync(bool resetProgress)
    {
        var tutorialSession = CaptureTutorialSession();
        await _onboardingService.EnsureTutorialDataAsync();
        if (!IsTutorialSessionCurrent(tutorialSession)) return;
        Sources.Clear();
        Selections.Clear();
        TextInput = string.Empty;
        _mediaIndex = new MediaIndexSnapshot();
        IndexedMediaCount = 0;
        CollectionCategory = CollectionCategory.JpegAndRaw;
        OutputMode = OutputMode.ByFileCategory;
        CustomerJpegMode = CustomerJpegHandlingMode.Strict;
        OutputBaseDirectory = _onboardingService.Sandbox.Output;
        ProjectName = string.Empty;
        _tutorialOutputDirectoryOverride = string.Empty;
        _tutorialDetailsViewed = false;
        _tutorialOutputOpened = false;
        _tutorialGeneratedReportCount = 0;
        _tutorialMissingReports = TutorialReportNames.ToArray();
        OnPropertyChanged(nameof(TutorialGeneratedReportCount));
        OnPropertyChanged(nameof(TutorialMissingReports));
        OnPropertyChanged(nameof(TutorialReportStatus));
        if (resetProgress) Settings.OnboardingTutorialOutputDirectory = string.Empty;
        StatusMessage = "教程演示环境已准备好，不会访问你的真实照片。";
        NotifyTutorialChanged();
    }

    private void CaptureNormalWorkspace()
    {
        if (_normalWorkspaceSnapshot is not null) return;
        _normalWorkspaceSnapshot = new NormalWorkspaceSnapshot(
            Sources.ToList(), Selections.ToList(), SelectedSource, _mediaIndex, TextInput,
            ProjectName, OutputBaseDirectory, OutputMode, CollectionCategory, CustomerJpegMode,
            CustomExtensionsText, _matchCompleted, StatusMessage);
    }

    private void RestoreNormalWorkspace()
    {
        var snapshot = _normalWorkspaceSnapshot;
        _normalWorkspaceSnapshot = null;
        if (snapshot is null)
        {
            ClearTutorialWorkspace();
            return;
        }

        Sources.Clear();
        foreach (var source in snapshot.Sources) Sources.Add(source);
        SelectedSource = snapshot.SelectedSource;
        Selections.Clear();
        foreach (var selection in snapshot.Selections) Selections.Add(selection);
        _mediaIndex = snapshot.MediaIndex;
        IndexedMediaCount = _mediaIndex.Files.Count;
        TextInput = snapshot.TextInput;
        OutputBaseDirectory = snapshot.OutputBaseDirectory;
        ProjectName = snapshot.ProjectName;
        OutputMode = snapshot.OutputMode;
        CollectionCategory = snapshot.CollectionCategory;
        CustomerJpegMode = snapshot.CustomerJpegMode;
        CustomExtensionsText = snapshot.CustomExtensionsText;
        _matchCompleted = snapshot.MatchCompleted;
        _tutorialOutputDirectoryOverride = string.Empty;
        StatusMessage = snapshot.StatusMessage;
        UpdateStatistics();
        RefreshCommands();
    }

    private void ClearTutorialWorkspace()
    {
        Sources.Clear();
        Selections.Clear();
        SelectedSource = null;
        TextInput = string.Empty;
        _mediaIndex = new MediaIndexSnapshot();
        IndexedMediaCount = 0;
        OutputBaseDirectory = string.Empty;
        ProjectName = string.Empty;
        _tutorialOutputDirectoryOverride = string.Empty;
        _matchCompleted = false;
        UpdateStatistics();
        RefreshCommands();
    }

    private async Task RestoreTutorialWorkspaceAsync()
    {
        if (!IsOnboardingActive) return;
        var tutorialSession = CaptureTutorialSession();
        await _onboardingService.EnsureTutorialDataAsync();
        if (!IsTutorialSessionCurrent(tutorialSession)) return;
        var step = TutorialStepNumber;
        if (step >= 3)
        {
            Sources.Clear();
            Sources.Add(new SourceDirectoryEntry { Path = _onboardingService.Sandbox.SourceRoot, DirectoryType = SourceDirectoryType.Mixed, Priority = 0 });
            SelectedSource = Sources[0];
        }
        if (step >= 6)
        {
            var extensions = Settings.EnabledJpegExtensions.Concat(Settings.EnabledRawExtensions).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            var mediaIndex = await _indexService.ScanAsync(Sources, extensions, null, CancellationToken.None);
            if (!IsTutorialSessionCurrent(tutorialSession)) return;
            _mediaIndex = mediaIndex;
            IndexedMediaCount = _mediaIndex.Files.Count;
        }
        if (step >= 8) RestoreTutorialSelections(includeAll: step >= 10);
        if (step >= 9)
        {
            var input = await File.ReadAllTextAsync(_onboardingService.Sandbox.SelectionText);
            if (!IsTutorialSessionCurrent(tutorialSession)) return;
            TextInput = input;
        }
        if (step >= 12)
        {
            CollectionCategory = CollectionCategory.JpegAndRaw;
            var decisions = await _matchService.MatchAsync(Selections, _mediaIndex, CreateMatchOptions(), CancellationToken.None);
            if (!IsTutorialSessionCurrent(tutorialSession)) return;
            foreach (var decision in decisions) Selections.First(x => x.Id == decision.ItemId).ApplyMatch(decision);
            _matchCompleted = true;
            SelectedSelection ??= Selections.FirstOrDefault();
            UpdateStatistics();
        }
        if (step >= 15)
        {
            OutputBaseDirectory = _onboardingService.Sandbox.Output;
        }
        if (step >= 16)
        {
            ProjectName = Branding.TutorialProjectName;
        }
        if (step >= 18 && !string.IsNullOrWhiteSpace(Settings.OnboardingTutorialOutputDirectory) && Directory.Exists(Settings.OnboardingTutorialOutputDirectory))
        {
            _tutorialOutputDirectoryOverride = Settings.OnboardingTutorialOutputDirectory;
            OutputBaseDirectory = _onboardingService.Sandbox.Output;
            OnPropertyChanged(nameof(OutputDirectory));
        }
        if (step == 6 && !_tutorialCancellationDemoActive)
        {
            _tutorialCancellationTask = StartTutorialCancellationDemoAsync();
        }
        if (step == 22)
        {
            Selections.Clear();
            TextInput = string.Empty;
            _matchCompleted = false;
            UpdateStatistics();
        }
        NotifyTutorialChanged();
    }

    private void RestoreTutorialSelections(bool includeAll = true)
    {
        Selections.Clear();
        AddInputs([new ParsedSelectionInput("DSC01234.JPG", _onboardingService.Sandbox.CustomerJpeg)]);
        if (includeAll)
        {
            AddInputs(_inputParser.ParseText("1235、DSC01236.JPG").Select(value => new ParsedSelectionInput(value)));
        }
        MarkDuplicates();
    }

    private async Task StartTutorialCancellationDemoAsync()
    {
        var tutorialSession = CaptureTutorialSession();
        var cancellation = new CancellationTokenSource();
        _tutorialCancellationDemoActive = true;
        _operationCancellation = cancellation;
        IsBusy = true;
        StatusMessage = "教程模拟扫描正在运行，请点击“取消当前任务”";
        RefreshCommands();
        try
        {
            await Task.Delay(TimeSpan.FromMinutes(10), cancellation.Token);
        }
        catch (OperationCanceledException)
        {
        }
        finally
        {
            if (IsTutorialSessionCurrent(tutorialSession))
            {
                IsBusy = false;
                _tutorialCancellationDemoActive = false;
            }
            cancellation.Dispose();
            if (ReferenceEquals(_operationCancellation, cancellation)) _operationCancellation = null;
            RefreshCommands();
        }
    }

    private void CancelCurrentOperation()
    {
        _operationCancellation?.Cancel();
        if (_tutorialCancellationDemoActive)
        {
            if (_tutorialActionTask is { IsCompleted: false }) return;
            StatusMessage = "模拟扫描已安全取消，已完成的教程索引保持不变。";
            _tutorialActionTask = AdvanceTutorialAsync(TutorialAction.CancelSimulatedTask, CreateTutorialContext());
        }
    }

    private TutorialActionContext CreateTutorialContext()
    {
        var jpegIndexed = _mediaIndex.Files.Count(file => file.Category == FileCategory.Jpeg);
        var rawIndexed = _mediaIndex.Files.Count(file => file.Category == FileCategory.Raw);
        var copiedJpeg = Selections.SelectMany(item => item.FormatResults).Count(result => result.Category == FileCategory.Jpeg && result.Status == MatchStatus.Copied);
        var copiedRaw = Selections.SelectMany(item => item.FormatResults).Count(result => result.Category == FileCategory.Raw && result.Status == MatchStatus.Copied);
        UpdateTutorialReportStatus();
        var reportsExist = _tutorialGeneratedReportCount == _tutorialExpectedReportCount;
        return new TutorialActionContext(
            Sources.Count, jpegIndexed, rawIndexed, Selections.Count, CompleteMatchedCount,
            copiedJpeg, copiedRaw, _tutorialDetailsViewed, reportsExist, _tutorialOutputOpened,
            false, ProjectName, OutputBaseDirectory, CollectionCategory, OutputMode);
    }

    private void UpdateTutorialReportStatus()
    {
        if (!IsOnboardingActive)
        {
            _tutorialGeneratedReportCount = 0;
            _tutorialMissingReports = [];
            return;
        }

        var reportRoot = Directory.Exists(OutputDirectory) ? OutputDirectory : Settings.OnboardingTutorialOutputDirectory;
        var missing = new List<string>();
        if (string.IsNullOrWhiteSpace(reportRoot) || !Directory.Exists(reportRoot))
        {
            missing.AddRange(TutorialReportNames);
        }
        else
        {
            missing.AddRange(TutorialReportNames.Where(name => !File.Exists(Path.Combine(reportRoot, name))));
        }
        _tutorialMissingReports = missing;
        _tutorialGeneratedReportCount = _tutorialExpectedReportCount - missing.Count;
        OnPropertyChanged(nameof(TutorialExpectedReportCount));
        OnPropertyChanged(nameof(TutorialGeneratedReportCount));
        OnPropertyChanged(nameof(TutorialMissingReports));
        OnPropertyChanged(nameof(TutorialReportStatus));
    }

    private async Task AdvanceTutorialAsync(TutorialAction action, TutorialActionContext context)
    {
        var tutorialSession = CaptureTutorialSession();
        if (tutorialSession is null) return;
        var result = await _onboardingService.PerformForSessionAsync(tutorialSession.Value, action, context);
        if (!IsTutorialSessionCurrent(tutorialSession)) return;
        if (!result.Succeeded) TutorialErrorMessage = result.Message;
        NotifyTutorialChanged();
    }

    private long? CaptureTutorialSession() =>
        IsOnboardingActive ? _onboardingService.SessionVersion : null;

    private bool IsTutorialSessionCurrent(long? sessionVersion) =>
        sessionVersion is null ||
        (IsOnboardingActive && _onboardingService.SessionVersion == sessionVersion.Value);

    private void EnsureTutorialSessionCurrent(long? sessionVersion, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!IsTutorialSessionCurrent(sessionVersion)) throw new OperationCanceledException(cancellationToken);
    }

    private void NotifyTutorialChanged()
    {
        EnsureTutorialPage();
        OnPropertyChanged(nameof(IsOnboardingActive));
        OnPropertyChanged(nameof(IsOnboardingRequired));
        OnPropertyChanged(nameof(TutorialTarget));
        OnPropertyChanged(nameof(TutorialStepNumber));
        OnPropertyChanged(nameof(TutorialStepCount));
        OnPropertyChanged(nameof(TutorialStepProgress));
        OnPropertyChanged(nameof(TutorialTitle));
        OnPropertyChanged(nameof(TutorialInstruction));
        OnPropertyChanged(nameof(TutorialCanGoBack));
        OnPropertyChanged(nameof(TutorialErrorMessage));
        OnPropertyChanged(nameof(HasTutorialError));
        OnPropertyChanged(nameof(ShowTutorialPrimaryAction));
        OnPropertyChanged(nameof(TutorialPrimaryActionLabel));
        OnPropertyChanged(nameof(ShowCustomerJpegWarning));
        OnPropertyChanged(nameof(NeedsUpgradeTutorialOffer));
        OnPropertyChanged(nameof(IsCurrentSurfaceClosable));
        OnPropertyChanged(nameof(CurrentSurfaceCloseToolTip));
        RefreshCommands();
        TutorialVisualStateChanged?.Invoke(this, EventArgs.Empty);
    }

    private void EnsureTutorialPage()
    {
        if (!IsOnboardingActive) return;
        NavigateToSurface("Workflow", recordHistory: false);
        CurrentWorkflowStep = TutorialTarget switch
        {
            TutorialTarget.AddSourceButton or TutorialTarget.RemoveSourceButton or TutorialTarget.CollectionCategorySelector or TutorialTarget.ScanButton or TutorialTarget.CancelButton => 1,
            TutorialTarget.CustomerDropArea or TutorialTarget.PasteButton or TutorialTarget.ParseButton or TutorialTarget.ClearSelectionsButton => 2,
            TutorialTarget.MatchButton or TutorialTarget.ResultsGrid or TutorialTarget.FirstDetailsButton or TutorialTarget.JpegQualityArea => 3,
            TutorialTarget.BrowseOutputButton or TutorialTarget.ProjectNameInput or TutorialTarget.OutputModeSelector or TutorialTarget.CopyButton or TutorialTarget.ExportButton or TutorialTarget.OpenOutputButton or TutorialTarget.ClearTaskButton => 4,
            _ => CurrentWorkflowStep
        };
    }

    public void UpdateSidebarForWidth(double width)
    {
        var wasCompactForAssetLibrary = IsAssetLibraryPage && _shellViewportWidth < 1100d;
        _shellViewportWidth = width;
        var isCompactForAssetLibrary = IsAssetLibraryPage && _shellViewportWidth < 1100d;
        if (wasCompactForAssetLibrary != isCompactForAssetLibrary)
        {
            OnPropertyChanged(nameof(IsSidebarCollapsed));
            OnPropertyChanged(nameof(IsSidebarExpanded));
            OnPropertyChanged(nameof(SidebarWidth));
        }
        if (Settings.Appearance.Sidebar != SidebarMode.AutoCollapse) return;
        var collapsed = width < 1100;
        if (Settings.Appearance.SidebarCollapsed == collapsed) return;
        Settings.Appearance.SidebarCollapsed = collapsed;
        _appearanceService.Apply(Settings.Appearance);
        OnPropertyChanged(nameof(IsSidebarCollapsed));
        OnPropertyChanged(nameof(IsSidebarExpanded));
        OnPropertyChanged(nameof(SidebarWidth));
    }

    private void ToggleSidebar()
    {
        if (Settings.Appearance.Sidebar == SidebarMode.AlwaysExpanded)
        {
            Settings.Appearance.Sidebar = SidebarMode.Remember;
            OnPropertyChanged(nameof(SelectedSidebarMode));
        }
        Settings.Appearance.SidebarCollapsed = !Settings.Appearance.SidebarCollapsed;
        ApplyAppearance(Settings.Appearance.SidebarCollapsed ? "侧栏已收起" : "侧栏已展开");
        OnPropertyChanged(nameof(IsSidebarCollapsed));
        OnPropertyChanged(nameof(IsSidebarExpanded));
        OnPropertyChanged(nameof(SidebarWidth));
    }

    private void SetTheme(object? parameter)
    {
        SelectedTheme = ThemeMode.Dark;
    }

    private void ResetAppearance()
    {
        Settings.Appearance = new AppearanceSettings { Theme = ThemeMode.Dark, Accent = AccentPreset.KitaoBlue, CustomAccentColor = "#18A88C" };
        _appearanceService.Apply(Settings.Appearance);
        OnPropertyChanged(nameof(SelectedTheme));
        OnPropertyChanged(nameof(SelectedAccent));
        OnPropertyChanged(nameof(CustomAccentColor));
        OnPropertyChanged(nameof(IsCustomAccent));
        OnPropertyChanged(nameof(AccentPreviewHex));
        OnPropertyChanged(nameof(SelectedDensity));
        OnPropertyChanged(nameof(SelectedSidebarMode));
        OnPropertyChanged(nameof(SelectedMotion));
        OnPropertyChanged(nameof(SelectedFontScale));
        OnPropertyChanged(nameof(IsSidebarCollapsed));
        OnPropertyChanged(nameof(IsSidebarExpanded));
        OnPropertyChanged(nameof(SidebarWidth));
        OnPropertyChanged(nameof(ThemeSummary));
        _ = SaveSettingsAsync();
        ShowToast("外观设置已恢复默认");
    }

    private void ApplyCustomAccent()
    {
        if (!AccentColorService.TryParse(CustomAccentColor, out _))
        {
            ShowToast("请输入 #RRGGBB 格式的颜色，例如 #C98220");
            return;
        }
        Settings.Appearance.Accent = AccentPreset.KitaoBlue;
        ApplyAppearance("自定义强调色已应用");
        OnPropertyChanged(nameof(SelectedAccent));
        OnPropertyChanged(nameof(IsCustomAccent));
        OnPropertyChanged(nameof(AccentPreviewHex));
    }

    private void ApplyAppearance(string message)
    {
        _appearanceService.Apply(Settings.Appearance);
        _ = SaveSettingsAsync();
        ShowToast(message);
    }

    private bool FilterSelection(object item)
    {
        if (item is not MediaSelectionItem selection) return false;
        if (OnlyShowAttentionItems && selection.OverallStatus is MediaOverallStatus.CompleteMatched or MediaOverallStatus.FullyCopied) return false;
        if (string.IsNullOrWhiteSpace(SearchQuery)) return true;
        var query = SearchQuery.Trim();
        return selection.OriginalInput.Contains(query, StringComparison.OrdinalIgnoreCase) ||
               selection.NormalizedName.Contains(query, StringComparison.OrdinalIgnoreCase) ||
               selection.NumericId.Contains(query, StringComparison.OrdinalIgnoreCase) ||
               selection.Note.Contains(query, StringComparison.OrdinalIgnoreCase);
    }

    private void OpenLogDirectory()
    {
        AppDataPaths.EnsureCreated();
        Process.Start(new ProcessStartInfo("explorer.exe", AppDataPaths.LogDirectory) { UseShellExecute = true });
    }

    private async void ShowToast(string message)
    {
        _toastCancellation?.Cancel();
        _toastCancellation?.Dispose();
        _toastCancellation = new CancellationTokenSource();
        ToastMessage = message;
        IsToastVisible = true;
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(3), _toastCancellation.Token);
            IsToastVisible = false;
        }
        catch (OperationCanceledException)
        {
        }
    }

    private void DismissToast()
    {
        _toastCancellation?.Cancel();
        IsToastVisible = false;
    }

    private void InitializeCurrentReportOptions()
    {
        ExportReportsForCurrentProject = IsOnboardingActive || Settings.ReportSettings.DefaultExportEnabled;
        ExportCsvForCurrentProject = Settings.ReportSettings.DefaultExportCsv;
        ExportJsonForCurrentProject = Settings.ReportSettings.DefaultExportJson;
        ExportLogForCurrentProject = Settings.ReportSettings.DefaultExportLog;
    }

    private ReportExportOptions CreateReportExportOptions(bool manualExport = false)
    {
        if (!CanExportAdvancedReports) return ReportExportOptions.Free;
        var includeCsv = manualExport && !ExportReportsForCurrentProject ? true : ExportCsvForCurrentProject;
        if (!includeCsv && !ExportJsonForCurrentProject && !ExportLogForCurrentProject) includeCsv = true;
        return new ReportExportOptions(includeCsv, ExportJsonForCurrentProject, ExportLogForCurrentProject);
    }

    private IEnumerable<string> SelectedReportLabels()
    {
        if (!CanExportAdvancedReports) return ["CSV"];
        var labels = new List<string>();
        if (ExportCsvForCurrentProject) labels.Add("CSV");
        if (ExportJsonForCurrentProject) labels.Add("JSON");
        if (ExportLogForCurrentProject) labels.Add("操作日志 TXT");
        return labels.Count == 0 ? ["CSV"] : labels;
    }

    private void Navigate(object? parameter)
    {
        var page = NormalizeNavigationSurface(parameter?.ToString() ?? string.Empty);
        if (page == "Settings")
        {
            OpenSettingsCommand.Execute(null);
            return;
        }
        if (!IsValidNavigationSurface(page)) return;
        NavigateToSurface(page);
    }

    public Task CloseCurrentSurfaceAsync()
    {
        ForceCloseCurrentSurface();
        return Task.CompletedTask;
    }

    public void ForceCloseCurrentSurface()
    {
        if (IsOnboardingActive)
        {
            ForceExitTutorial();
            return;
        }

        if (IsSettingsModalOpen)
        {
            IsSettingsModalOpen = false;
            return;
        }

        ReturnToOrigin();
    }

    public void ForceReturnToWorkbench()
    {
        IsSettingsModalOpen = false;
        ReturnToWorkbench();
    }

    public void ReturnToOrigin()
    {
        if (DeferPlanningNavigation(ReturnToOrigin)) return;
        ApplySurfaceNavigation(SurfaceNavigationHost.ReturnToOrigin());
    }

    public void ReturnToWorkbench()
    {
        if (DeferPlanningNavigation(ReturnToWorkbench)) return;
        ApplySurfaceNavigation(SurfaceNavigationHost.ReturnToWorkbench());
    }
    private bool _planningNavigationSaving;
    private bool _planningNavigationApproved;
    internal Task PlanningNavigationWork { get; private set; } = Task.CompletedTask;
    private bool DeferPlanningNavigation(Action continuation)
    {
        if (!IsPlanningPage || PlanningPage is null || _planningNavigationApproved) return false;
        if (!_planningNavigationSaving) PlanningNavigationWork = SavePlanningBeforeNavigationAsync(continuation);
        return true;
    }
    private async Task SavePlanningBeforeNavigationAsync(Action continuation)
    {
        _planningNavigationSaving = true;
        try
        {
            if (PlanningPage is null || !await PlanningPage.FlushAsync()) return;
            _planningNavigationApproved = true;
            continuation();
        }
        catch (Exception error) { _logService.Error("策划离开前保存失败；留在原工作区。", error); }
        finally { _planningNavigationApproved = false; _planningNavigationSaving = false; }
    }

    private void NavigateToSurface(string targetPage, bool recordHistory = true)
    {
        var normalizedTarget = NormalizeNavigationSurface(targetPage);
        if (string.Equals(CurrentPage, normalizedTarget, StringComparison.Ordinal)) return;
        if (DeferPlanningNavigation(() => NavigateToSurface(targetPage, recordHistory))) return;
        var navigationCorrelationId = Guid.NewGuid().ToString("N");
        _logService.Info($"导航请求[{navigationCorrelationId}]：{CurrentPage} -> {normalizedTarget}");
        var target = recordHistory
            ? SurfaceNavigationHost.Navigate(normalizedTarget)
            : ResetSurfaceNavigation(normalizedTarget);
        ApplySurfaceNavigation(target);
    }

    private string ResetSurfaceNavigation(string targetPage)
    {
        SurfaceNavigationHost.ReturnToWorkbench();
        return string.Equals(targetPage, SurfaceNavigationHost.CurrentSurface, StringComparison.Ordinal)
            ? targetPage
            : SurfaceNavigationHost.Navigate(targetPage);
    }

    private void ApplySurfaceNavigation(string targetPage)
    {
        var validTarget = IsValidNavigationSurface(targetPage) ? targetPage : Core.Services.SurfaceNavigationHost.WorkbenchSurface;
        CurrentPage = validTarget;
    }

    private static string NormalizeNavigationSurface(string targetPage) => targetPage switch
    {
        "ProjectCenter" => PrimaryNavigationPolicy.Workbench,
        "asset-library" => PrimaryNavigationPolicy.AssetLibrary,
        "PhotoOrganize" => "PhotoGrouping",
        _ => targetPage
    };

    private static bool IsValidNavigationSurface(string surface) => NavigableSurfaces.Contains(surface);

    private void TogglePinnedTool(string? id)
    {
        if (!TryGetProductTool(id, out var definition)) return;
        if (definition.Id == ToolId.Toolbox)
        {
            ShowToast("工具箱始终可从工作台和侧栏打开，不占快捷位");
            return;
        }
        if (!definition.CanPin || definition.Availability != FeatureAvailability.Production)
        {
            ShowToast("预览或隐藏工具不能固定到工作台");
            return;
        }
        var productQuickTools = CurrentProductQuickTools();
        if (productQuickTools.Contains(definition.SettingsId, StringComparer.OrdinalIgnoreCase))
        {
            productQuickTools.RemoveAll(value => string.Equals(value, definition.SettingsId, StringComparison.OrdinalIgnoreCase));
        }
        else if (productQuickTools.Count >= ProductToolboxPolicy.MaximumPinnedTools)
        {
            _ = QuickToolsCapacityShortLabel;
            ShowToast(QuickToolsCapacityMessage);
            return;
        }
        else
        {
            productQuickTools.Add(definition.SettingsId);
        }
        Settings.ProductQuickToolLayout.OrderedToolIds = ProductToolboxPolicy.Normalize(productQuickTools);
        Settings.PinnedQuickTools = Settings.ProductQuickToolLayout.OrderedToolIds.ToList();
        RefreshToolPinState();
        OnPropertyChanged(nameof(PinnedToolboxItems));
        OnPropertyChanged(nameof(DisplayedPinnedToolboxItems));
        OnPropertyChanged(nameof(OverflowPinnedToolboxItems));
        _ = SaveSettingsAsync();
    }

    public void MovePinnedTool(string? id, int offset)
    {
        if (string.IsNullOrWhiteSpace(id)) return;
        var current = CurrentProductQuickTools();
        var moved = ProductToolboxPolicy.Move(current, id, offset);
        if (moved.SequenceEqual(current, StringComparer.OrdinalIgnoreCase)) return;
        ApplyQuickToolLayout(moved, "快捷工具顺序已保存");
    }

    public void SetQuickToolsCompact(bool compact)
    {
        if (_quickToolsCompact == compact) return;
        _quickToolsCompact = compact;
        OnPropertyChanged(nameof(DisplayedPinnedToolboxItems));
        OnPropertyChanged(nameof(OverflowPinnedToolboxItems));
    }

    public void MovePinnedToolTo(string? sourceId, string? targetId)
    {
        if (string.IsNullOrWhiteSpace(sourceId) || string.IsNullOrWhiteSpace(targetId) || string.Equals(sourceId, targetId, StringComparison.OrdinalIgnoreCase)) return;
        var values = CurrentProductQuickTools();
        var sourceIndex = values.FindIndex(x => string.Equals(x, sourceId, StringComparison.OrdinalIgnoreCase));
        var targetIndex = values.FindIndex(x => string.Equals(x, targetId, StringComparison.OrdinalIgnoreCase));
        if (sourceIndex < 0 || targetIndex < 0) return;
        var value = values[sourceIndex];
        values.RemoveAt(sourceIndex);
        values.Insert(targetIndex, value);
        ApplyQuickToolLayout(values, "快捷工具拖拽顺序已保存");
    }

    private void RemovePinnedTool(string? id)
    {
        if (string.IsNullOrWhiteSpace(id)) return;
        ApplyQuickToolLayout(ProductToolboxPolicy.Remove(CurrentProductQuickTools(), id), "已从快捷工具移除");
    }

    private void ResetQuickTools() => ApplyQuickToolLayout(ProductToolboxPolicy.DefaultPinnedTools, "已恢复默认快捷布局");

    private void ManageQuickTools()
    {
        var result = _dialogService.ManageQuickTools(CurrentProductQuickTools());
        if (result is null) return;
        ApplyQuickToolLayout(result, "快捷工具布局已保存");
    }

    private void ApplyQuickToolLayout(IEnumerable<string> toolIds, string message)
    {
        Settings.PinnedQuickTools = ProductToolboxPolicy.Normalize(toolIds);
        Settings.ProductQuickToolLayout.SchemaVersion = ProductQuickToolLayout.CurrentSchemaVersion;
        Settings.ProductQuickToolLayout.OrderedToolIds = Settings.PinnedQuickTools.ToList();
        RefreshToolPinState();
        OnPropertyChanged(nameof(PinnedToolboxItems));
        OnPropertyChanged(nameof(DisplayedPinnedToolboxItems));
        OnPropertyChanged(nameof(OverflowPinnedToolboxItems));
        ShowToast(message);
        _ = SaveSettingsAsync();
    }

    private void RefreshToolPinState()
    {
        var normalized = CurrentProductQuickTools();
        Settings.PinnedQuickTools = normalized;
        Settings.ProductQuickToolLayout.OrderedToolIds = normalized.ToList();
        foreach (var item in ToolboxItems)
        {
            item.SetPinned(normalized.Contains(item.Id, StringComparer.OrdinalIgnoreCase));
        }
    }

    private List<string> CurrentProductQuickTools()
    {
        var normalized = ProductToolboxPolicy.Normalize(Settings.ProductQuickToolLayout?.OrderedToolIds);
#if MODULAR_HARNESS_DEV_PREVIEW
        normalized.RemoveAll(id => string.Equals(id, ToolId.PhotoOrganize.ToString(), StringComparison.OrdinalIgnoreCase));
#endif
        return normalized;
    }

    private void NotifyWorkbenchProjectOverview()
    {
        OnPropertyChanged(nameof(WorkbenchInProgressCount));
        OnPropertyChanged(nameof(WorkbenchCompletedCount));
    }

    private static bool TryGetProductTool(string? id, out ToolDefinition definition)
    {
#if MODULAR_HARNESS_DEV_PREVIEW
        if (string.Equals(id, ToolId.PhotoOrganize.ToString(), StringComparison.OrdinalIgnoreCase))
        {
            definition = null!;
            return false;
        }
#endif
        if (ProductToolboxPolicy.TryGet(id, out definition)) return true;
        return ToolRegistry.TryGet(id, out definition) && definition.Id == ToolId.Toolbox;
    }

    private static IReadOnlyList<ToolDefinition> ProductCatalogForCurrentBuild()
    {
#if MODULAR_HARNESS_DEV_PREVIEW
        return ProductToolboxPolicy.ProductionCatalog.Where(definition => definition.Id != ToolId.PhotoOrganize).ToArray();
#else
        return ProductToolboxPolicy.ProductionCatalog;
#endif
    }

    private void GoToWorkflowStep(object? parameter)
    {
        if (!int.TryParse(parameter?.ToString(), out var step)) return;
        NavigateToSurface("Workflow");
        CurrentWorkflowStep = step;
    }

    private void StartNewProject()
    {
        Selections.Clear();
        Sources.Clear();
        SelectedSource = null;
        TextInput = string.Empty;
        ProjectName = string.Empty;
        OutputBaseDirectory = Settings.RecentOutputDirectory;
        CollectionCategory = CollectionCategory.JpegAndRaw;
        CustomerJpegMode = CustomerJpegHandlingMode.Strict;
        _mediaIndex = new MediaIndexSnapshot();
        IndexedMediaCount = 0;
        _matchCompleted = false;
        _currentProject = new PhotoProjectRecord();
        InitializeCurrentReportOptions();
        NavigateToSurface("Workflow");
        CurrentWorkflowStep = 1;
        StatusMessage = "新项目已创建，请先添加照片来源目录。";
        UpdateStatistics();
        OnPropertyChanged(nameof(CurrentProjectStatus));
        OnPropertyChanged(nameof(IsCurrentProjectReadOnly));
        OnPropertyChanged(nameof(CurrentProjectAccessText));
    }

    private Task ContinueProjectAsync(object? parameter) => ContinueProjectAsync(parameter, navigate:true);

    private async Task ContinueProjectAsync(object? parameter, bool navigate)
    {
        var project = parameter as PhotoProjectRecord ?? ProjectHistory.FirstOrDefault();
        if (project is null) return;
        _currentProject = project;
        Sources.Clear();
        foreach (var path in project.SourceDirectories)
        {
            Sources.Add(new SourceDirectoryEntry { Path = path, DirectoryType = SourceDirectoryType.Mixed, Priority = Sources.Count });
        }
        Selections.Clear();
        AddInputs(project.SelectionInputs.Select(x => new ParsedSelectionInput(x)), applyLimit: false);
        ProjectName = project.Name;
        OutputBaseDirectory = project.OutputBaseDirectory;
        CollectionCategory = project.Category;
        OutputMode = project.OutputMode;
        CustomExtensionsText = string.Join(' ', project.CustomExtensions);
        ExportReportsForCurrentProject = project.ExportReports;
        ExportCsvForCurrentProject = project.ExportCsvReport;
        ExportJsonForCurrentProject = project.ExportJsonReport;
        ExportLogForCurrentProject = project.ExportLogReport;
        if (navigate) NavigateToSurface("Workflow");
        CurrentWorkflowStep = project.Status == PhotoProjectStatus.Completed ? 4 : 1;
        StatusMessage = IsCurrentProjectReadOnly ? CurrentProjectAccessText : "项目已载入，可继续工作。";
        OnPropertyChanged(nameof(CurrentProjectStatus));
        await Task.CompletedTask;
    }

    private async Task<bool> SaveCurrentProjectAsync()
    {
        if(string.IsNullOrWhiteSpace(ProjectName)){StatusMessage="请填写项目名";return false;}
        _currentProject.Name = ProjectName.Trim();
        _currentProject.Category = CollectionCategory;
        _currentProject.OutputMode = OutputMode;
        _currentProject.OutputBaseDirectory = OutputBaseDirectory;
        _currentProject.OutputDirectory = OutputDirectory;
        _currentProject.SourceDirectories = Sources.Select(x => x.Path).ToList();
        _currentProject.SelectionInputs = Selections.Select(x => x.OriginalInput).ToList();
        _currentProject.CustomExtensions = CurrentCustomExtensions().ToList();
        _currentProject.SelectionCount = CountUniqueSelections();
        _currentProject.MatchedFileCount = Selections.Sum(x => x.MatchedFileCount);
        _currentProject.CopiedFileCount = Selections.Sum(x => x.CopiedFileCount);
        _currentProject.Summary = StatusMessage;
        _currentProject.ExportReports = ExportReportsForCurrentProject;
        _currentProject.ExportCsvReport = ExportCsvForCurrentProject;
        _currentProject.ExportJsonReport = ExportJsonForCurrentProject;
        _currentProject.ExportLogReport = ExportLogForCurrentProject;
        await _projectHistoryService.UpsertAsync(_currentProject);
        await ReloadProjectHistoryAsync();
        OnPropertyChanged(nameof(CurrentProjectStatus));
        return true;
    }

    private int _historyRequest;
    private async Task ReloadProjectHistoryAsync()
    {
        var request = ++_historyRequest;
        var projects = await _projectHistoryService.LoadVisibleAsync();
        if (IsHistoryPage && projects.Any(p => p.SourceOnlineSelectionProjectId.HasValue))
        {
            SelectionWorkspaceSnapshot? workspace = null;
            try { workspace = await OnlineSelectionPage.LoadSelectionProvenanceAsync(); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or System.Text.Json.JsonException)
            { _logService.Error("项目历史暂时无法核对客户交付，保留原选片记录。", error); }
            SelectionRawCopyReceipt.DescribeHistory(projects, workspace);
        }
        if (request != _historyRequest) return;
        ProjectHistory.Clear();
        foreach (var project in projects) ProjectHistory.Add(project);
        ContinueProjectCommand.RaiseCanExecuteChanged();
        RunBatchCommand.RaiseCanExecuteChanged();
    }

    private async Task ActivateLicenseAsync()
    {
        IsBusy = true;
        try
        {
            var result = await _licenseService.ActivateAsync(LicenseKeyInput);
            if (result.Succeeded)
            {
                LicenseKeyInput = "KQGP-";
                _dialogService.ShowInfo("专业版已在本机激活，当前项目无需重新导入即可继续。 ");
            }
            else
            {
                _dialogService.ShowError(result.Message);
            }
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task DeactivateLicenseAsync()
    {
        if (!_dialogService.Confirm("停用后本机将退回免费版，但项目、设置和照片不会被删除。若当前离线，停用失败时会保留现有授权。", "停用本机授权")) return;
        IsBusy = true;
        try
        {
            var result = await _licenseService.DeactivateAsync();
            if (result.Succeeded) _dialogService.ShowInfo(result.Message);
            else _dialogService.ShowError(result.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task ValidateLicenseAsync()
    {
        IsBusy = true;
        try
        {
            var result = await _licenseService.ValidateAsync(true);
            if (result.Succeeded) _dialogService.ShowInfo(result.Message);
            else _dialogService.ShowError(result.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void OpenPurchasePage()
    {
        if (!Uri.TryCreate(_licenseService.Configuration.PurchaseUrl, UriKind.Absolute, out var uri) ||
            uri.Scheme is not ("https" or "http"))
        {
            _dialogService.ShowError("购买页面地址尚未配置。 ");
            return;
        }
        try
        {
            Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            _dialogService.ShowError("无法打开购买页面，请检查系统默认浏览器。 ");
        }
    }

    private async Task SaveCurrentOutputPresetAsync()
    {
        var preset = new OutputPreset
        {
            Name = string.IsNullOrWhiteSpace(ProjectName) ? "常用输出" : $"{ProjectName} 输出",
            OutputMode = OutputMode,
            FolderNameTemplate = "{Project}_{Category}_{Date}_{Time}"
        };
        var access = await _outputPresetService.SaveAsync(preset);
        if (!access.Allowed)
        {
            ShowUpgradePrompt(access.Message);
            return;
        }
        OutputPresets.Add(preset);
        _dialogService.ShowInfo("输出预设已保存。 ");
    }

    private async Task RunBatchAsync()
    {
        var summary = await _batchProjectService.RunSequentialAsync(ProjectHistory,
            (project, _) => Task.FromResult(new BatchProjectOutcome(project.Id, project.Name, true, "已加入批处理队列")));
        if (!summary.Started) ShowUpgradePrompt(summary.Message);
        else _dialogService.ShowInfo(summary.Message);
    }

    private void OnLicenseChanged()
    {
        OnPropertyChanged(nameof(IsFreeEdition));
        OnPropertyChanged(nameof(IsProEdition));
        OnPropertyChanged(nameof(EditionLabel));
        OnPropertyChanged(nameof(EditionActionText));
        OnPropertyChanged(nameof(LicenseStatusMessage));
        OnPropertyChanged(nameof(LicenseDeviceText));
        OnPropertyChanged(nameof(LicenseKeySuffixText));
        OnPropertyChanged(nameof(OfflineLicenseText));
        OnPropertyChanged(nameof(LicenseActivatedAtText));
        OnPropertyChanged(nameof(LicenseLastValidatedText));
        OnPropertyChanged(nameof(LicenseOfflineRemainingText));
        OnPropertyChanged(nameof(IsProductionLicenseConfigured));
        OnPropertyChanged(nameof(ProductionLicenseConfigurationText));
        OnPropertyChanged(nameof(CanExportAdvancedReports));
        OnPropertyChanged(nameof(ReportSelectionSummary));
        OnPropertyChanged(nameof(IsCurrentProjectReadOnly));
        OnPropertyChanged(nameof(CurrentProjectAccessText));
        if (_initialized) _ = ReloadProjectHistoryAsync();
        RefreshCommands();
    }

    private bool CanModifyCurrentProject()
    {
        if (!IsCurrentProjectReadOnly) return true;
        ShowUpgradePrompt(CurrentProjectAccessText);
        return false;
    }

    private int CountUniqueSelections()
    {
        return Selections
            .Select(item => string.IsNullOrWhiteSpace(item.NumericId) ? $"N:{item.NormalizedName}" : $"I:{item.NumericId}")
            .Where(key => key.Length > 2)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Count();
    }

    private void ShowUpgradePrompt(string message)
    {
        StatusMessage = message;
        _dialogService.ShowInfo($"{message}\n\n你可以继续使用免费版基础功能；如需此能力，请在“授权与版本”页查看专业版说明。购买页面只会在你主动点击时打开。");
        NavigateToSurface("Activation");
    }

    private sealed record NormalWorkspaceSnapshot(
        IReadOnlyList<SourceDirectoryEntry> Sources,
        IReadOnlyList<MediaSelectionItem> Selections,
        SourceDirectoryEntry? SelectedSource,
        MediaIndexSnapshot MediaIndex,
        string TextInput,
        string ProjectName,
        string OutputBaseDirectory,
        OutputMode OutputMode,
        CollectionCategory CollectionCategory,
        CustomerJpegHandlingMode CustomerJpegMode,
        string CustomExtensionsText,
        bool MatchCompleted,
        string StatusMessage);

    private void MarkDuplicates()
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in Selections)
        {
            var key = item.NumericId.Length > 0 ? $"N:{item.NumericId}" : $"F:{item.NormalizedName}";
            item.IsDuplicate = !seen.Add(key);
            item.IsSelected = !item.IsDuplicate;
            item.Note = item.IsDuplicate ? "重复输入，实际源文件只复制一次" : string.Empty;
        }
    }

    private void RegenerateOutputFolderName()
    {
        if(string.IsNullOrWhiteSpace(ProjectName)){OutputFolderName=string.Empty;return;}
        var project = ProjectName.Trim();
        foreach (var invalid in Path.GetInvalidFileNameChars()) project = project.Replace(invalid, '_');
        var suffix = CollectionCategory switch
        {
            CollectionCategory.JpegOnly => "精选JPG",
            CollectionCategory.RawOnly => "精选RAW",
            _ => "精选文件"
        };
        OutputFolderName = $"{project}_{suffix}_{DateTime.Now:yyyyMMdd_HHmm}";
    }

    private MediaMatchOptions CreateMatchOptions() => new(
        CollectionCategory,
        Settings.EnabledJpegExtensions,
        Settings.EnabledRawExtensions,
        CurrentCustomExtensions(),
        CustomerJpegMode == CustomerJpegHandlingMode.AllowCustomerFile)
    {
        CustomerJpegMode = CustomerJpegMode
    };

    private IReadOnlyList<string> CurrentCustomExtensions()
    {
        var parsed = MediaExtensionPolicy.ParseCustomExtensions(CustomExtensionsText);
        return parsed.IsValid ? parsed.Extensions : [];
    }

    private int ExpectedTargetCount() => CollectionCategory switch
    {
        CollectionCategory.JpegOnly or CollectionCategory.RawOnly => 1,
        CollectionCategory.JpegAndRaw => 2,
        CollectionCategory.Custom => CurrentCustomExtensions().Count,
        _ => 0
    };

    private bool IsCategoryConfigurationValid() => CollectionCategory != CollectionCategory.Custom ||
                                                   string.IsNullOrEmpty(CustomExtensionsError) && CurrentCustomExtensions().Count > 0;

    private void QueueRematch(string message)
    {
        _matchCompleted = false;
        if (Selections.Count > 0 && IsCategoryConfigurationValid() && !IsBusy)
        {
            StatusMessage = message;
            _ = MatchAsync();
        }
        else
        {
            ResetMatchResults();
            StatusMessage = CollectionCategory == CollectionCategory.Custom && CurrentCustomExtensions().Count == 0
                ? "请输入至少一个自定义扩展名"
                : "归片设置已更新，等待匹配";
        }
    }

    private void ResetMatchResults()
    {
        foreach (var item in Selections)
        {
            item.FormatResults.Clear();
            item.OverallStatus = MediaOverallStatus.Waiting;
            item.RaiseComputedProperties();
        }
        UpdateStatistics();
    }

    private static string BuildItemNote(MediaSelectionItem item)
    {
        var notes = new List<string>();
        if (item.IsDuplicate) notes.Add("重复输入，实际源文件只复制一次");
        foreach (var result in item.FormatResults)
        {
            if (result.Category == FileCategory.Jpeg && result.Status == MatchStatus.WaitingManualConfirmation) notes.Add("未找到来源 JPG；客户 JPG 等待手动确认");
            else if (result.Category == FileCategory.Jpeg && result.Status == MatchStatus.NotFound && result.CandidateCount > 0) notes.Add("未找到来源 JPG；客户返回文件未自动采用");
            else if (result.Status == MatchStatus.NotFound) notes.Add($"{result.DisplayName} 未找到");
            else if (result.Status == MatchStatus.Conflict) notes.Add($"{result.DisplayName} 存在冲突");
            else if (result.Status == MatchStatus.CopyFailed) notes.Add($"{result.DisplayName} 复制失败：{result.ErrorMessage}");
            else if (result.UsedCustomerFile) notes.Add($"{result.DisplayName} 使用客户返回文件；原始质量未经确认");
        }
        return string.Join("；", notes);
    }

    private static string NormalizePathForComparison(string path)
    {
        try { return Path.GetFullPath(path); }
        catch { return path.Trim(); }
    }

    private bool CanCopy() => !IsBusy && _matchCompleted && Selections
        .Where(x => x.IsSelected)
        .SelectMany(x => x.FormatResults)
        .Any(x => x.SelectedFile is not null && x.Status is MatchStatus.Matched or MatchStatus.ManuallyConfirmed);

    private async Task RunOperationAsync(
        string stage,
        Func<CancellationToken, long?, Task> operation,
        long? tutorialSession = null,
        Func<TaskResultSummary>? matchedCopyResult = null)
    {
        if (IsBusy) return;
        tutorialSession ??= CaptureTutorialSession();
        var operationCancellation = new CancellationTokenSource();
        var operationCompletion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _operationCancellation = operationCancellation;
        _operationCompletion = operationCompletion;
        IsBusy = true;
        StatusMessage = stage;
        ProgressPercent = 0;
        try
        {
            var writeRoot = stage.Contains("复制", StringComparison.Ordinal) || stage.Contains("导出", StringComparison.Ordinal)
                ? $"write-root:{OutputDirectory}"
                : string.Empty;
            if (matchedCopyResult is not null && tutorialSession is null)
                writeRoot = MatchedCopyRecovery.Snapshot(OutputDirectory);
            await _taskOperationBridge.RunAsync(stage, async (context, taskToken) =>
            {
                using var linked = CancellationTokenSource.CreateLinkedTokenSource(taskToken, operationCancellation.Token);
                await context.SafeBoundaryAsync("开始", 0, cancellationToken: linked.Token);
                await operation(linked.Token, tutorialSession);
                var succeeded = ProcessedCount > 0 ? (int)Math.Min(int.MaxValue, ProcessedCount) : 1;
                var summary = matchedCopyResult?.Invoke() ?? new TaskResultSummary(succeeded, succeeded, 0, 0, 0, 0, 0, 0);
                if (matchedCopyResult is not null) summary = summary with
                {
                    BytesProcessed = context.RuntimeState.ResultSummary.BytesProcessed,
                    BytesWritten = context.RuntimeState.ResultSummary.BytesWritten
                };
                await context.ReportProgressAsync(100, summary.Failed > 0 ? "有文件未复制" : "完成", CurrentItem, summary, linked.Token);
                return summary;
            }, tutorialSession is null ? CurrentPersistedTaskProjectId() : null, writeRoot, operationCancellation.Token);
        }
        catch (OperationCanceledException)
        {
            if (IsTutorialSessionCurrent(tutorialSession)) StatusMessage = $"{stage}已取消";
            _logService.Info($"用户取消操作：{stage}");
        }
        catch (InvalidOperationException ex)
        {
            if (IsTutorialSessionCurrent(tutorialSession))
            {
                StatusMessage = ex.Message;
                _dialogService.ShowError(ex.Message);
            }
        }
        catch (Exception ex)
        {
            _logService.Error($"{stage}失败。", ex);
            if (IsTutorialSessionCurrent(tutorialSession))
            {
                StatusMessage = $"{stage}失败，请检查路径、文件权限和存储设备。";
                _dialogService.ShowError(StatusMessage);
            }
        }
        finally
        {
            if (ReferenceEquals(_operationCancellation, operationCancellation))
            {
                IsBusy = false;
                _operationCancellation = null;
            }
            operationCancellation.Dispose();
            operationCompletion.TrySetResult();
            if (ReferenceEquals(_operationCompletion, operationCompletion)) _operationCompletion = null;
            RefreshCommands();
        }
    }

    private Guid? CurrentPersistedTaskProjectId()
    {
        if (_currentProject.Id == Guid.Empty) return null;
        return ProjectHistory.Any(project => project.Id == _currentProject.Id) ? _currentProject.Id : null;
    }

    private IProgress<OperationProgress> CreateProgress(long? tutorialSession = null) => new Progress<OperationProgress>(progress =>
    {
        if (!IsTutorialSessionCurrent(tutorialSession)) return;
        StatusMessage = progress.Stage;
        CurrentItem = progress.CurrentItem;
        ProcessedCount = progress.Processed;
        ProgressPercent = progress.Percent;
    });

    private void UpdateStatistics()
    {
        TotalCount = Selections.Count;
        var allResults = Selections.SelectMany(x => x.FormatResults).ToList();
        TargetFileCount = allResults.Count > 0 ? allResults.Count : Selections.Count * ExpectedTargetCount();
        JpegMatchedCount = allResults.Count(x => x.Category == FileCategory.Jpeg && x.SelectedFile is not null);
        RawMatchedCount = allResults.Count(x => x.Category == FileCategory.Raw && x.SelectedFile is not null);
        CompleteMatchedCount = Selections.Count(x => x.OverallStatus is MediaOverallStatus.CompleteMatched or MediaOverallStatus.FullyCopied);
        PartialMatchedCount = Selections.Count(x => x.OverallStatus is MediaOverallStatus.PartialMatched or MediaOverallStatus.PartiallyCopied or MediaOverallStatus.WaitingConfirmation);
        ConflictCount = Selections.Count(x => x.OverallStatus == MediaOverallStatus.Conflict);
        NotFoundCount = Selections.Count(x => x.OverallStatus == MediaOverallStatus.NotFound);
        OnPropertyChanged(nameof(AttentionCount));
        OnPropertyChanged(nameof(WorkbenchAttentionCount));
        OnPropertyChanged(nameof(TaskCenterSummary));
        CopiedCount = allResults.Count(x => x.Status == MatchStatus.Copied);
    }

    private void RefreshCommands()
    {
        AddSourceCommand.RaiseCanExecuteChanged();
        RemoveSourceCommand.RaiseCanExecuteChanged();
        ClearSourcesCommand.RaiseCanExecuteChanged();
        MoveSourceUpCommand.RaiseCanExecuteChanged();
        MoveSourceDownCommand.RaiseCanExecuteChanged();
        BrowseOutputCommand.RaiseCanExecuteChanged();
        ParseTextCommand.RaiseCanExecuteChanged();
        PasteCommand.RaiseCanExecuteChanged();
        ClearSelectionsCommand.RaiseCanExecuteChanged();
        ScanCommand.RaiseCanExecuteChanged();
        MatchCommand.RaiseCanExecuteChanged();
        CopyCommand.RaiseCanExecuteChanged();
        ExportReportCommand.RaiseCanExecuteChanged();
        OpenOutputCommand.RaiseCanExecuteChanged();
        CancelCommand.RaiseCanExecuteChanged();
        ClearTaskCommand.RaiseCanExecuteChanged();
        ShowDetailsCommand.RaiseCanExecuteChanged();
        TutorialPrimaryCommand.RaiseCanExecuteChanged();
        TutorialBackCommand.RaiseCanExecuteChanged();
        TutorialRetryCommand.RaiseCanExecuteChanged();
        TutorialRecreateDataCommand.RaiseCanExecuteChanged();
        HelpCommand.RaiseCanExecuteChanged();
        FeedbackCommand.RaiseCanExecuteChanged();
        NavigateCommand.RaiseCanExecuteChanged();
        GoToWorkflowStepCommand.RaiseCanExecuteChanged();
        NewProjectCommand.RaiseCanExecuteChanged();
        ContinueProjectCommand.RaiseCanExecuteChanged();
        ActivateLicenseCommand.RaiseCanExecuteChanged();
        DeactivateLicenseCommand.RaiseCanExecuteChanged();
        ValidateLicenseCommand.RaiseCanExecuteChanged();
        PurchaseCommand.RaiseCanExecuteChanged();
        SaveOutputPresetCommand.RaiseCanExecuteChanged();
        SaveProjectCommand.RaiseCanExecuteChanged();
        EditIndexedProjectCommand.RaiseCanExecuteChanged();
        RunBatchCommand.RaiseCanExecuteChanged();
    }

    public sealed record CollectionCategoryOption(CollectionCategory Value, string Label);
    public sealed record OutputModeOption(OutputMode Value, string Label);
    public sealed record CustomerJpegModeOption(CustomerJpegHandlingMode Value, string Label);
    public sealed record SourceDirectoryTypeOption(SourceDirectoryType Value, string Label);
    public sealed record ThemeOption(ThemeMode Value, string Label);
    public sealed record AccentOption(AccentPreset Value, string Label);
    public sealed record DensityOption(InterfaceDensity Value, string Label);
    public sealed record SidebarOption(SidebarMode Value, string Label);
    public sealed record MotionOption(MotionPreference Value, string Label);
    public sealed record FontScaleOption(FontScale Value, string Label);
}
