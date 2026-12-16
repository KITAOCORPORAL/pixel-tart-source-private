using System.Windows;
using System.Windows.Threading;
using System.Net.Http;
using RAWSelectionAssistant.Core.Models;
using RAWSelectionAssistant.Core.Services;
using RAWSelectionAssistant.Core.Services.AssetLibrary;
using RAWSelectionAssistant.Core.Services.Bookings;
using RAWSelectionAssistant.Core.Services.Database;
using RAWSelectionAssistant.Core.Utilities;
using RAWSelectionAssistant.Core.Services.FileOperations;
using RAWSelectionAssistant.Core.Services.Tethering;
using RAWSelectionAssistant.Core.Services.OnlineSelection;
using RAWSelectionAssistant.Core.Services.Tasks;
using RAWSelectionAssistant.Services;
using RAWSelectionAssistant.Utilities;
using RAWSelectionAssistant.ViewModels;
using RAWSelectionAssistant.Views;
using PixelTart.Kernel;
using PixelTart.Modules.AssetLibrary;
using PixelTart.Modules.RawTool;
using PixelTart.Modules.OnlineSelection;

namespace RAWSelectionAssistant;

public partial class App : Application
{
    private IDisposable? _linearGraphComputeOwner;
    private SingleInstanceManager? _singleInstance;
    private FileLogService? _logService;
    private MainViewModel? _mainViewModel;
    private volatile AssetLibraryContainerDescriptor? _captureLibrary;
    private IAppearanceService? _appearanceService;
    private ApplicationCompositionRoot? _compositionRoot;
    private HttpClient? _weatherHttpClient;
    private WeatherFeatureState? _weatherState;
    private PixelTartModuleRegistry? _moduleRegistry;
    private StudioStartupWindow? _startupWindow;
    private string _startupStage = "01 Bootstrap";

    private void StartupStage(string stage)
    {
        _startupStage = stage;
        _startupWindow?.Report(stage);
        _logService?.Info("STARTUP_STAGE=" + stage);
    }
#if ASSET_LIBRARY_P1_STATE_ACCEPTANCE
    private AssetLibraryP1AcceptanceStateController? _assetLibraryP1StateController;
#endif
#if ASSET_LIBRARY_P1_AUTOMATED_ACCEPTANCE
    private AssetLibraryP1AutomatedAcceptanceController? _assetLibraryP1AutomatedController;
#endif
#if ASSET_LIBRARY_P2_AUTOMATED_ACCEPTANCE
    private AssetLibraryP2AutomatedAcceptanceController? _assetLibraryP2AutomatedController;
#endif
#if ASSET_LIBRARY_P3_AUTOMATED_ACCEPTANCE
    private AssetLibraryP3AutomatedAcceptanceController? _assetLibraryP3AutomatedController;
    private Task? _assetLibraryP3ShutdownPreparation;
    private readonly object _assetLibraryP3ShutdownSync = new();
    private int _assetLibraryP3ShutdownPrepared;
#endif

    public PixelTartModuleRegistry? ModuleRegistry => _moduleRegistry;

    protected override async void OnStartup(StartupEventArgs e)
    {
#if PHOTOGRAPHER_TRIAL
        if(Environment.GetEnvironmentVariable("PIXEL_TART_ISOLATED_RUNTIME")!="1")
        {
            Environment.SetEnvironmentVariable("PIXEL_TART_ISOLATED_RUNTIME","1");
            Environment.SetEnvironmentVariable("PIXEL_TART_ISOLATED_RUNTIME_ROOT",Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"PixelTart.DarkroomR3.HomeTrial"));
        }
#endif
#if WHOLE_APP_DIAGNOSTIC
        // Diagnostic packages must fail closed before migration, logging, or database initialization.
        if(Environment.GetEnvironmentVariable("PIXEL_TART_ISOLATED_RUNTIME")!="1" ||
           !Path.IsPathFullyQualified(Environment.GetEnvironmentVariable("PIXEL_TART_ISOLATED_RUNTIME_ROOT")??""))
        {
            ThemedMessageDialog.Show(null,"光镜 · 不能发行","完整范围诊断预览必须通过 Start-Guangjing-Diagnostic.cmd 启动；缺少隔离数据目录，程序未访问日常数据。",ThemedMessageKind.Warning);
            Shutdown(2);return;
        }
#endif
        base.OnStartup(e);
        _linearGraphComputeOwner=MatchV4BackendResolver.RegisterLinearGraphCompute();
        ColorStudioAcceptanceFixture.ValidateIsolation();
#if ASSET_LIBRARY_P1_STATE_ACCEPTANCE
        if (!TryAcquireSingleInstance())
        {
            Shutdown();
            return;
        }
        _assetLibraryP1StateController = AssetLibraryP1AcceptanceStateController.TryCreate(AppDataPaths.Root, logService: null);
#endif
#if ASSET_LIBRARY_P1_AUTOMATED_ACCEPTANCE
        if (!TryAcquireSingleInstance())
        {
            Shutdown();
            return;
        }
        _assetLibraryP1AutomatedController = AssetLibraryP1AutomatedAcceptanceController.TryCreate(AppDataPaths.Root, logService: null);
#endif
#if ASSET_LIBRARY_P2_AUTOMATED_ACCEPTANCE
        if (!TryAcquireSingleInstance())
        {
            Shutdown();
            return;
        }
        _assetLibraryP2AutomatedController = AssetLibraryP2AutomatedAcceptanceController.TryCreate(AppDataPaths.Root, logService: null);
#endif
#if ASSET_LIBRARY_P3_AUTOMATED_ACCEPTANCE
        if (!TryAcquireSingleInstance())
        {
            Shutdown();
            return;
        }
        _assetLibraryP3AutomatedController = AssetLibraryP3AutomatedAcceptanceController.TryCreate(AppDataPaths.Root, logService: null);
#endif
        new AppDataMigrationService().MigrateLegacyData();
        _logService = new FileLogService();

        StartupStage("02 Logging");
        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += OnUnhandledException;
        TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;
#if !ASSET_LIBRARY_P1_STATE_ACCEPTANCE && !ASSET_LIBRARY_P1_AUTOMATED_ACCEPTANCE && !ASSET_LIBRARY_P2_AUTOMATED_ACCEPTANCE && !ASSET_LIBRARY_P3_AUTOMATED_ACCEPTANCE
        if (!TryAcquireSingleInstance())
        {
            Shutdown();
            return;
        }
#endif

        try
        {
            if(Environment.GetEnvironmentVariable("PIXEL_TART_ACCEPTANCE")!="1"){_startupWindow=new StudioStartupWindow();_startupWindow.Show();}
            StartupStage("04 Database and composition");
            _compositionRoot = await ApplicationCompositionRoot.CreateAsync();
            StartupStage("05 Services and modules");
            _moduleRegistry = CreateModuleRegistry(_compositionRoot.OperationBridge);
            await _moduleRegistry.InitializeAsync();
            await _moduleRegistry.ActivateAllAsync();
            var normalizer = new FileNameNormalizer();
            var inputParser = new InputParserService(_logService);
            var licenseConfiguration = new LicenseConfigurationService().Load();
            var licenseProvider = LicenseProviderFactory.Create(
                licenseConfiguration,
                new HttpClient { Timeout = TimeSpan.FromSeconds(20) },
                _logService,
                allowMockProvider: false);
            var licenseService = new LicenseService(
                licenseConfiguration,
                licenseProvider,
                new DpapiLicenseStorageService(_logService),
                new DeviceFingerprintService(),
                _logService);
            await licenseService.InitializeAsync();
            var featureGateService = new FeatureGateService(licenseService);
            var projectEntitlementService = new ProjectEntitlementService(normalizer, featureGateService);
            var projectHistoryService = new ProjectHistoryService(featureGateService, _logService, repository: _compositionRoot.ProjectRepository);
            var outputPresetService = new OutputPresetService(featureGateService, _logService);
            var batchProjectService = new BatchProjectService(featureGateService);
            var jpegMetadataService = new JpegMetadataService(_logService);
            var jpegAssessmentService = new JpegQualityAssessmentService();
            var legacyIndex = Path.Combine(AppDataPaths.LegacyRoot, "Indexes", "media-index.json");
            var indexPath = File.Exists(Path.Combine(AppDataPaths.IndexDirectory, "media-index.json"))
                ? Path.Combine(AppDataPaths.IndexDirectory, "media-index.json")
                : File.Exists(legacyIndex) ? legacyIndex : null;
            var indexService = new MediaIndexService(normalizer, _logService, cacheFilePath: indexPath, jpegMetadataService: jpegMetadataService, featureGateService: featureGateService, repository: _compositionRoot.MediaIndexRepository);
            var matchService = new MediaMatchService(normalizer, jpegMetadataService, jpegAssessmentService, featureGateService);
            var copyService = new MediaCopyService(_logService, _compositionRoot.FileOperationExecutor, new FileConflictResolver());
            var reportService = new MediaReportService(_logService);
            var legacySettings = Path.Combine(AppDataPaths.LegacyRoot, "settings.json");
            var settingsPath = File.Exists(AppDataPaths.SettingsFile)
                ? AppDataPaths.SettingsFile
                : File.Exists(legacySettings) ? legacySettings : null;
            var settingsService = new SettingsService(_logService, settingsPath);
            StartupStage("03 Settings");
            var startupSettings = await settingsService.LoadAsync();
#if PHOTOGRAPHER_TRIAL
            // This focused trial opens the photographer editor, not unrelated onboarding.
            startupSettings.OnboardingLegacyUser=true;startupSettings.OnboardingUpgradeOfferShown=true;
            await settingsService.SaveAsync(startupSettings);
#endif
            if (ColorStudioAcceptanceFixture.Requested)
            {
                startupSettings.OnboardingLegacyUser = true;
                startupSettings.OnboardingUpgradeOfferShown = true;
                await settingsService.SaveAsync(startupSettings);
            }
#if PLANNING_HUMAN_ACCEPTANCE
            if (Environment.GetEnvironmentVariable("PIXEL_TART_HUMAN_ACCEPTANCE") == "1")
                await PlanningHumanAcceptanceDemoSeeder.SeedAsync(settingsService);
#endif
#if UI_REVIEW_BUILD
            if (string.Equals(Environment.GetEnvironmentVariable("PIXEL_TART_RC12_PRODUCT_HARNESS"), "1", StringComparison.Ordinal))
                await ConfigureRc12ProductHarnessAsync(startupSettings, settingsService);
#endif
            _weatherState = new WeatherFeatureState();
            _weatherState.Apply(startupSettings.Weather);
            _weatherHttpClient = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
            var weatherOptions = new OpenMeteoOptions(
                startupSettings.Weather.WeatherApiBaseUrl,
                startupSettings.Weather.GeocodingApiBaseUrl,
                string.IsNullOrWhiteSpace(startupSettings.Weather.ApiKey) ? null : startupSettings.Weather.ApiKey);
            var weatherService = new WeatherForecastService(
                new OpenMeteoWeatherProvider(_weatherHttpClient, weatherOptions),
                new OpenMeteoGeocodingProvider(_weatherHttpClient, weatherOptions),
                new JsonWeatherCacheStore(), _weatherState,
                _compositionRoot.NotificationCenter, _compositionRoot.AuditLog);
            var currentLocationService = new WindowsCurrentLocationService();
            var tutorialDataService = new TutorialDataService();
            var onboardingService = new OnboardingService(settingsService, tutorialDataService, _logService);
            var feedbackService = new FeedbackService(
                new FeedbackRequestBuilder().Build(),
                new WpfFeedbackClipboard(),
                new ShellFeedbackMailLauncher(),
                _logService);
            var dialogService = new WpfDialogService(feedbackService);
            var clipboardService = new WpfClipboardService();
            StartupStage("06 Theme");
            _appearanceService = new AppearanceService();

            var calendarAssetDatabasePath = Path.Combine(AppDataPaths.DataDirectory, "asset-library-v16.db");
            IAssetLibraryRepository? CreateCurrentAssetRepository()
            {
                var portable = _mainViewModel?.Settings.AssetLibraryPortable ?? startupSettings.AssetLibraryPortable;
                if (AssetLibraryContainerService.TryResolveStartupDatabasePath(portable, out var currentDatabasePath))
                    return new SqliteAssetLibraryRepository(currentDatabasePath);
                return File.Exists(calendarAssetDatabasePath) ? new SqliteAssetLibraryRepository(calendarAssetDatabasePath) : null;
            }
            IAssetThumbnailProvider? CreateCurrentAssetThumbnailProvider()
            {
                var portable = _mainViewModel?.Settings.AssetLibraryPortable ?? startupSettings.AssetLibraryPortable;
                if (AssetLibraryContainerService.TryResolveStartupDatabasePath(portable, out var currentDatabasePath))
                {
                    var databaseDirectory = Path.GetDirectoryName(currentDatabasePath)!;
                    var containerDirectory = Directory.GetParent(databaseDirectory)?.FullName;
                    return new WpfAssetThumbnailProvider(containerDirectory is null ? null : Path.Combine(containerDirectory, "previews"));
                }
                return new WpfAssetThumbnailProvider(Path.Combine(AppDataPaths.DataDirectory, "previews"));
            }
            var calendarViewModel = new WorkCalendarViewModel(
                _compositionRoot.ShootBookingService,
                _compositionRoot.ProjectRepository,
                _compositionRoot.BookingDocumentWorkflowService,
                dialogService,
                _compositionRoot.BookingReminderService,
                _compositionRoot.BookingReminderScheduler,
                weatherService,
                _weatherState,
                new JsonCalendarAvailabilityStore(),
                _compositionRoot.BookingPeopleService,
                _compositionRoot.FinanceService,
                currentLocationService,
                _compositionRoot.BookingWorkflowService,
                assetRepository: null,
                thumbnailProvider: new WpfAssetThumbnailProvider(Path.Combine(AppDataPaths.Root, "AssetLibrary", "previews")),
                assetDatabasePath: calendarAssetDatabasePath,
                assetRepositoryFactory: CreateCurrentAssetRepository,
                thumbnailProviderFactory: CreateCurrentAssetThumbnailProvider);
            var workbenchSchedule = new WorkbenchCalendarSummaryViewModel(_compositionRoot.WorkbenchScheduleService, _compositionRoot.ShootBookingService as IBookingChangeNotifier, weatherService: weatherService);
            var reminderNotifications = new ReminderNotificationCenterViewModel(
                _compositionRoot.BookingReminderNotificationService,
                _compositionRoot.NotificationCenter,
                _compositionRoot.BookingReminderService);
            var tetherProxyCache = new TetherProxyCacheService();
            var tetherPairing = new TetherPairingService(_compositionRoot.TetherAssetRepository);
            async Task<AssetLibraryContainerDescriptor?> ResolveTetherLibrary(CancellationToken token)
            {
                var expected = _captureLibrary;
                if (expected is null) return null;
                try
                {
                    var current = await new AssetLibraryContainerService().OpenAsync(expected.ContainerPath, token).ConfigureAwait(false);
                    return ReferenceEquals(_captureLibrary, expected) && current.LibraryId == expected.LibraryId ? current : null;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException
                    or System.Text.Json.JsonException or Microsoft.Data.Sqlite.SqliteException) { return null; }
            }
            var captureContexts = new RAWSelectionAssistant.Core.Services.Projects.TetherCaptureContextStore(Path.Combine(AppDataPaths.DataDirectory, "TetherCaptureContexts"));
            var capturePlans = new RAWSelectionAssistant.Core.Services.Projects.PlanningProjectStore(Path.Combine(AppDataPaths.DataDirectory, "ProjectPlanning"));
            var captureBridge = new IdentityBridgeRepository(_compositionRoot.Database);
            var libraryHandoff = new TetherLibraryHandoffService(captureBridge, ResolveTetherLibrary, _compositionRoot.TetherAnnotationRepository, captureContexts, capturePlans)
            {
                // Progress posts back to the startup dispatcher. Do not retain a window or a library page.
                LibraryChanges = new Progress<Guid>(libraryId =>
                {
                    if (MainWindow is MainWindow { IsLoaded: true, ClosePhase: "Open" } shell &&
                        shell.AssetLibraryWorkspace.Content is AssetLibraryWorkspaceHost host)
                        host.NotifyLibraryChanged(libraryId);
                })
            };
            var watchFolderAdapter = new WatchFolderCameraAdapter(
                _compositionRoot.TetherSessionRepository,
                _compositionRoot.TetherAssetRepository,
                new FileStabilityProbe(),
                tetherPairing,
                tetherProxyCache,
                _compositionRoot.TetherTransferService,
                _compositionRoot.AuditLog,
                _compositionRoot.NotificationCenter, libraryHandoff: libraryHandoff) { CaptureStore = captureContexts };
            var tetherPage = new TetherCaptureViewModel(
                watchFolderAdapter,
                _compositionRoot.TetherSessionRepository,
                _compositionRoot.TetherAssetRepository,
                tetherProxyCache,
                dialogService,
                new LinkedTetherAnnotationService(new TetherAnnotationService(
                    _compositionRoot.TetherAnnotationRepository,
                    _compositionRoot.AuditLog,
                    _compositionRoot.NotificationCenter), libraryHandoff, ResolveTetherLibrary),
                projectRepository: _compositionRoot.ProjectRepository);
            watchFolderAdapter.DiscoverySnapshot = project =>
            {
                if (project is not Guid projectId) return null;
                var context = tetherPage.ShotExecution.DiscoveryContext;
                if (context?.ProjectId != projectId)
                    context = new(projectId, null, null, [], [], null, null, null, [], null, 0);
                var library = _captureLibrary;
                return context with { DiscoveryLibraryId = library?.LibraryId, DiscoveredWithoutLibrary = library is null };
            };
            tetherPage.DescribeLibraryHandoffs = libraryHandoff.DescribePendingAsync;
            tetherPage.RetryLibraryHandoffs = libraryHandoff.RetryFailedAsync;
            tetherPage.ResolveLibraryLink = id => libraryHandoff.ResolveLinkAsync(id);
            tetherPage.ResolveAnnotationConflict = (id, choice) => libraryHandoff.ResolveAnnotationAsync(id, choice);
            var financePage = new FinanceViewModel(
                _compositionRoot.FinanceService,
                dialogService,
                _compositionRoot.ProjectRepository,
                _compositionRoot.ShootBookingService);
            var onlineSelectionPage = new OnlineSelectionViewModel(
                RAWSelectionAssistant.Services.OnlineSelection.OnlineSelectionProviderConfiguration.Create(AppDataPaths.OnlineSelectionDirectory),
                new JsonSelectionWorkspaceStore(AppDataPaths.OnlineSelectionWorkspaceFile),
                new SelectionResultSyncService(normalizer),
                _compositionRoot.SelectionProxyJpegService,
                Path.Combine(AppDataPaths.OnlineSelectionDirectory, "Proxies"),
                dialogService);
            _onlineSelectionMonitor = onlineSelectionPage;
            onlineSelectionPage.StartCustomerResultMonitoring(_compositionRoot.NotificationCenter);

            _mainViewModel = new MainViewModel(
                normalizer,
                inputParser,
                indexService,
                matchService,
                copyService,
                reportService,
                settingsService,
                _logService,
                dialogService,
                clipboardService,
                onboardingService,
                licenseService,
                featureGateService,
                projectEntitlementService,
                projectHistoryService,
                outputPresetService,
                batchProjectService,
                _appearanceService,
                _compositionRoot.TaskCenter,
                _compositionRoot.OperationBridge,
                _compositionRoot.QuickToolsRepository,
                _compositionRoot.MatchDecisionRepository,
                calendarViewModel,
                workbenchSchedule,
                reminderNotifications,
                _weatherState,
                tetherPage,
                financePage,
                onlineSelectionPage: onlineSelectionPage,
                rawToJpegPage: new RawToJpegViewModel(_compositionRoot.RawToJpegCoordinator, dialogService),
                batchCompressionPage: new BatchCompressionViewModel(_compositionRoot.BatchCompressionCoordinator, dialogService),
                publishingPage: new PublishingExportViewModel(_compositionRoot.PublishingCoordinator, new Services.Publishing.WpfPublishingRenderer(), dialogService),
                matchV4Executor: new MatchV4BackendResolver().Executor,
                assetRepositoryFactory: CreateCurrentAssetRepository);
            var planningPage = new PlanningCenterViewModel(
                _compositionRoot.ProjectRepository,
                _compositionRoot.ShootBookingService,
                dialogService,
                inspiration: new SqliteInspirationTrayService(Path.Combine(AppDataPaths.Root,"InspirationTray","tray.sqlite")),
                captureBridge: captureBridge);
            _mainViewModel.AttachPlanningPage(planningPage);
            _mainViewModel.AttachCaptureReview(new(captureBridge, _compositionRoot.TetherAssetRepository,
                libraryHandoff, captureContexts, capturePlans, new(Path.Combine(AppDataPaths.DataDirectory, "ProjectShots")), ResolveTetherLibrary));

            calendarViewModel.FinanceRequested += async (_, request) =>
            {
                _mainViewModel.NavigateCommand.Execute("Finance");
                await financePage.OpenForBookingAsync(request.BookingId, request.Kind);
            };

            StartupStage("08 Workspace");
            await _mainViewModel.InitializeAsync();
            var workflowArgument=e.Args.FirstOrDefault(a=>a.StartsWith("--workflow-project=",StringComparison.Ordinal));
            if(Guid.TryParse(workflowArgument?["--workflow-project=".Length..],out var workflowProject))
            {
                var studioArgument=e.Args.FirstOrDefault(a=>a.StartsWith("--studio-resume=",StringComparison.Ordinal));
                await _mainViewModel.ResumeWorkflowProjectAsync(workflowProject,studioArgument?["--studio-resume=".Length..]);
            }
            if(e.Args.Contains("--mobile-schedule",StringComparer.Ordinal))
            {
                _mainViewModel.NavigateCommand.Execute("WorkCalendar");
                await calendarViewModel.RefreshAsync();
                var idArg=e.Args.FirstOrDefault(a=>a.StartsWith("--booking-id=",StringComparison.Ordinal));
                if(Guid.TryParse(idArg?["--booking-id=".Length..],out var bookingId)) await calendarViewModel.OpenBookingAsync(bookingId);
            }
            StartupStage("09 Restore Session");
#if PHOTOGRAPHER_TRIAL
            _mainViewModel.NavigateCommand.Execute("ReferenceColor");
#endif
#if ASSET_LIBRARY_P1_STATE_ACCEPTANCE
            _assetLibraryP1StateController?.ApplyAcceptanceStartRoute(_mainViewModel);
#endif
#if ASSET_LIBRARY_P1_AUTOMATED_ACCEPTANCE
            _assetLibraryP1AutomatedController?.ApplyStartRoute(_mainViewModel);
#endif
#if ASSET_LIBRARY_P2_AUTOMATED_ACCEPTANCE
            _assetLibraryP2AutomatedController?.ApplyStartRoute(_mainViewModel);
#endif
#if ASSET_LIBRARY_P3_AUTOMATED_ACCEPTANCE
            _assetLibraryP3AutomatedController?.ApplyStartRoute(_mainViewModel);
#endif
            await reminderNotifications.InitializeAsync();
            StartupStage("07 MainWindow");
            var window = new MainWindow { DataContext = _mainViewModel };
#if PLANNING_HUMAN_ACCEPTANCE
            window.Title += " · 开发预览版 " + StartupDiagnostics.BuildId;
#endif
            window.ApplySavedBounds(_mainViewModel.Settings);
#if WHOLE_APP_DIAGNOSTIC
            window.Title="光镜 · 完整范围诊断预览 · 未完成验证 / 不能发行";
#endif
#if PHOTOGRAPHER_TRIAL
            // The focused trial is the R3 workspace itself, not a second editor nested in the legacy shell.
            var trialWorkspace=_mainViewModel.ReferenceColorPage;
            var trialHost=new System.Windows.Controls.ContentControl();
            void ShowTrialWorkspace()=>trialHost.Content=trialWorkspace.UsePhotoGradePage
                ?new PhotoGradePageView{DataContext=trialWorkspace}
                :new ReferenceColorWorkspaceView{DataContext=trialWorkspace};
            System.ComponentModel.PropertyChangedEventHandler trialPageChanged=(_,args)=>
            {if(args.PropertyName==nameof(trialWorkspace.UsePhotoGradePage))ShowTrialWorkspace();};
            trialWorkspace.PropertyChanged+=trialPageChanged;
            window.Closed+=(_,_)=>trialWorkspace.PropertyChanged-=trialPageChanged;
            ShowTrialWorkspace();window.Content=trialHost;
            window.Title="光镜 · 暗室 R3 未完成 · 视觉修复预览";window.Width=1366;window.Height=768;window.MinWidth=1100;window.MinHeight=650;
#endif
            MainWindow = window;
#if ASSET_LIBRARY_P1_AUTOMATED_ACCEPTANCE
            if (_assetLibraryP1AutomatedController is not null)
            {
                _assetLibraryP1AutomatedController.BindWindow(window);
                window.ConfigureAssetLibraryP1AutomatedAcceptance(_assetLibraryP1AutomatedController);
            }
#endif
#if ASSET_LIBRARY_P2_AUTOMATED_ACCEPTANCE
            if (_assetLibraryP2AutomatedController is not null)
            {
                _assetLibraryP2AutomatedController.BindWindow(window);
                window.ConfigureAssetLibraryP2AutomatedAcceptance(_assetLibraryP2AutomatedController);
            }
#endif
#if ASSET_LIBRARY_P3_AUTOMATED_ACCEPTANCE
            if (_assetLibraryP3AutomatedController is not null)
            {
                _assetLibraryP3AutomatedController.BindWindow(window);
                window.ConfigureAssetLibraryP3AutomatedAcceptance(_assetLibraryP3AutomatedController);
            }
#endif
            window.ContentRendered+=(_,_)=>{_startupWindow?.Complete();_startupWindow=null;};
            window.Show();
            StartBrowserCaptureBridge();
            await ColorStudioAcceptanceFixture.LoadAsync(_mainViewModel, window);
            await _compositionRoot.BookingReminderScheduler.StartAsync();
            _logService.Info($"{Branding.ProductName}已启动。");
            _logService.Info($"STARTUP_OK BuildId={StartupDiagnostics.BuildId} ProductSourceSha={StartupDiagnostics.ProductSourceSha} Windows={Environment.OSVersion.VersionString} DataRoot=AppData-or-explicit-override LibraryRoot=user-managed LastWorkspace={_mainViewModel.Settings.LastPrimaryPage}");
        }
        catch (Exception ex)
        {
            _startupWindow?.Close();_startupWindow=null;
            _logService.Error($"应用程序启动失败。 FAILED_AT_STAGE={_startupStage} ErrorCode={StartupDiagnostics.ErrorCode(_startupStage)}", ex);
#if ASSET_LIBRARY_P1_AUTOMATED_ACCEPTANCE
            _assetLibraryP1AutomatedController?.Fail(ex);
#elif ASSET_LIBRARY_P2_AUTOMATED_ACCEPTANCE
            _assetLibraryP2AutomatedController?.Fail(ex);
#elif ASSET_LIBRARY_P3_AUTOMATED_ACCEPTANCE
            _assetLibraryP3AutomatedController?.Fail(ex);
#else
            ThemedMessageDialog.ShowStartupFailure(StartupDiagnostics.ErrorSummary(_startupStage), Path.Combine(AppDataPaths.Root, "Logs"));
#endif
            _singleInstance?.Dispose();
            Shutdown(-1);
        }
    }

    internal Task StopNormalTasksAsync() => _compositionRoot?.TaskEngine.StopAsync() ?? Task.CompletedTask;

    private OnlineSelectionViewModel? _onlineSelectionMonitor;
    private Task? _normalShutdown;
    internal Task PrepareNormalShutdownAsync() => _normalShutdown ??= PrepareNormalShutdownCoreAsync();
    private async Task PrepareNormalShutdownCoreAsync()
    {
        if (_onlineSelectionMonitor is not null) await _onlineSelectionMonitor.StopCustomerResultMonitoringAsync();
        if (_compositionRoot is not null)
        {
            await _compositionRoot.BookingReminderScheduler.StopAsync();
            await _compositionRoot.BookingReminderScheduler.DisposeAsync();
        }
        if (_moduleRegistry is not null)
        {
            await _moduleRegistry.ShutdownAsync();
            var failures=_moduleRegistry.Diagnostics.Where(item=>item.State==ModuleLifecycleState.Failed).ToArray();
            if(failures.Length>0)throw new InvalidOperationException("模块关闭失败："+string.Join("；",failures.Select(item=>item.ModuleId)));
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _linearGraphComputeOwner?.Dispose();
        _linearGraphComputeOwner=null;
        _capturePipe?.Dispose();
        // Cancellation is immediate; normal shutdown has already awaited monitor completion.
        if (_normalShutdown?.IsCompletedSuccessfully != true && _onlineSelectionMonitor is not null)
            _ = _onlineSelectionMonitor.StopCustomerResultMonitoringAsync();
#if ASSET_LIBRARY_P3_AUTOMATED_ACCEPTANCE
        CompleteP3AutomatedExit(e);
#else
        var prepared = _normalShutdown?.IsCompletedSuccessfully == true;
        try
        {
            // Startup failures and automated hosts may bypass the ordinary window.
            if (!prepared)
            {
                _compositionRoot?.BookingReminderScheduler.StopAsync().GetAwaiter().GetResult();
                _mainViewModel?.SaveSettingsAsync().GetAwaiter().GetResult();
                if (_mainViewModel?.TetherPage is not null) _mainViewModel.TetherPage.DisposeAsync().AsTask().GetAwaiter().GetResult();
            }
        }
        catch (Exception ex)
        {
            _logService?.Error("退出时保存设置失败。", ex);
#if ASSET_LIBRARY_P1_AUTOMATED_ACCEPTANCE
            _assetLibraryP1AutomatedController?.Fail(ex);
#endif
#if ASSET_LIBRARY_P2_AUTOMATED_ACCEPTANCE
            _assetLibraryP2AutomatedController?.Fail(ex);
#endif
        }

        _singleInstance?.Dispose();
        _mainViewModel?.WorkbenchSchedule?.Dispose();
        _mainViewModel?.ReminderNotifications?.Dispose();
        if (!prepared && _compositionRoot is not null) _compositionRoot.BookingReminderScheduler.DisposeAsync().AsTask().GetAwaiter().GetResult();
        _weatherHttpClient?.Dispose();
        _appearanceService?.Dispose();
#if ASSET_LIBRARY_P1_AUTOMATED_ACCEPTANCE
        try
        {
            if (MainWindow is RAWSelectionAssistant.MainWindow automatedWindow)
                automatedWindow.TeardownAssetLibraryP1AutomatedAcceptanceAsync().GetAwaiter().GetResult();
            _moduleRegistry?.ShutdownAsync().GetAwaiter().GetResult();
        }
        catch (Exception ex)
        {
            _logService?.Error("自动验收退出时关闭模块失败。", ex);
            _assetLibraryP1AutomatedController?.Fail(ex);
        }
        _assetLibraryP1AutomatedController?.FinalizeOnApplicationExit(e.ApplicationExitCode);
#elif ASSET_LIBRARY_P2_AUTOMATED_ACCEPTANCE
        try
        {
            if (MainWindow is RAWSelectionAssistant.MainWindow automatedWindow)
                automatedWindow.TeardownAssetLibraryP2AutomatedAcceptanceAsync().GetAwaiter().GetResult();
            _moduleRegistry?.ShutdownAsync().GetAwaiter().GetResult();
        }
        catch (Exception ex)
        {
            _logService?.Error("P2 自动验收退出时关闭模块失败。", ex);
            _assetLibraryP2AutomatedController?.Fail(ex);
        }
        _assetLibraryP2AutomatedController?.FinalizeOnApplicationExit(e.ApplicationExitCode);
#else
        if (!prepared) _moduleRegistry?.ShutdownAsync().GetAwaiter().GetResult();
#endif
        _logService?.Info("应用程序已退出。");
        base.OnExit(e);
#endif
    }

#if ASSET_LIBRARY_P3_AUTOMATED_ACCEPTANCE
    private void CompleteP3AutomatedExit(ExitEventArgs e)
    {
        var baseExitInvoked = false;
        try
        {
            _assetLibraryP3AutomatedController?.RecordLifecycle(
                "application-on-exit-enter",
                Volatile.Read(ref _assetLibraryP3ShutdownPrepared) == 1 ? "prepared" : "not-prepared",
                pending: Volatile.Read(ref _assetLibraryP3ShutdownPrepared) != 1);
            if (Volatile.Read(ref _assetLibraryP3ShutdownPrepared) != 1 ||
                _assetLibraryP3ShutdownPreparation is not { IsCompletedSuccessfully: true })
                throw new InvalidOperationException("P3 asynchronous shutdown preparation was not completed before OnExit.");
            _singleInstance?.Dispose();
            _mainViewModel?.WorkbenchSchedule?.Dispose();
            _mainViewModel?.ReminderNotifications?.Dispose();
            _weatherHttpClient?.Dispose();
            _appearanceService?.Dispose();
            _logService?.Info("应用程序已退出。");
            _assetLibraryP3AutomatedController?.FinalizeOnApplicationExit(e.ApplicationExitCode);
            baseExitInvoked = true;
            base.OnExit(e);
            _assetLibraryP3AutomatedController?.RecordLifecycle(
                "application-on-exit-completed", "completed", pending: false);
        }
        catch (Exception exception)
        {
            var failedExitCode = ResolveFailedP3ExitCode(e.ApplicationExitCode);
            Environment.ExitCode = failedExitCode;
            _logService?.Error("P3 自动验收退出失败。", exception);
            _assetLibraryP3AutomatedController?.Fail(exception);
            try { _assetLibraryP3AutomatedController?.FinalizeIncompleteApplicationExit(failedExitCode); }
            catch (Exception finalizationException) { _logService?.Error("P3 自动验收失败摘要写入失败。", finalizationException); }
            if (!baseExitInvoked)
            {
                try
                {
                    baseExitInvoked = true;
                    base.OnExit(e);
                }
                catch (Exception baseExitException)
                {
                    _logService?.Error("P3 自动验收基础退出钩子失败。", baseExitException);
                    _assetLibraryP3AutomatedController?.Fail(baseExitException);
                }
            }
        }
    }

    public static int ResolveFailedP3ExitCode(int requestedExitCode) =>
        requestedExitCode == 0 ? -1 : requestedExitCode;
#endif

#if ASSET_LIBRARY_P3_AUTOMATED_ACCEPTANCE
    internal Task PrepareP3AutomatedShutdownAsync(AssetLibraryP3AutomatedAcceptanceController controller)
    {
        ArgumentNullException.ThrowIfNull(controller);
        if (!Dispatcher.CheckAccess())
            return Dispatcher.InvokeAsync(() => PrepareP3AutomatedShutdownAsync(controller)).Task.Unwrap();
        lock (_assetLibraryP3ShutdownSync)
        {
            _assetLibraryP3ShutdownPreparation ??= PrepareP3AutomatedShutdownCoreAsync(controller);
            return _assetLibraryP3ShutdownPreparation;
        }
    }

    private async Task PrepareP3AutomatedShutdownCoreAsync(AssetLibraryP3AutomatedAcceptanceController controller)
    {
        try
        {
            controller.RecordLifecycle("application-async-dispose-start", "started", pending: true);
            if (_compositionRoot is not null)
                await _compositionRoot.BookingReminderScheduler.StopAsync();
            if (_mainViewModel is not null)
            {
                await _mainViewModel.SaveSettingsAsync();
                if (_mainViewModel.TetherPage is not null)
                    await _mainViewModel.TetherPage.DisposeAsync();
            }
            if (_moduleRegistry is not null)
                await _moduleRegistry.ShutdownAsync();
            if (_compositionRoot is not null)
                await _compositionRoot.BookingReminderScheduler.DisposeAsync();
            controller.RecordLifecycle("application-async-dispose-completed", "completed", pending: false);
            await controller.PrepareForApplicationExitAsync();
            Volatile.Write(ref _assetLibraryP3ShutdownPrepared, 1);
            controller.RecordLifecycle("shutdown-preparation-complete", "completed", pending: false);
        }
        catch (Exception exception)
        {
            controller.Fail(exception);
            throw;
        }
    }
#endif

    private bool TryAcquireSingleInstance()
    {
        var assemblyName = typeof(App).Assembly.GetName().Name ?? "RAWSelectionAssistant";
        if (ColorStudioAcceptanceFixture.Requested ||
            (Environment.GetEnvironmentVariable("PIXEL_TART_ISOLATED_RUNTIME") == "1" &&
             Path.IsPathFullyQualified(Environment.GetEnvironmentVariable("PIXEL_TART_ISOLATED_RUNTIME_ROOT") ?? "")))
            assemblyName += "-ColorStudio-" + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(AppDataPaths.Root)))[..16];
#if PLANNING_HUMAN_ACCEPTANCE
        // Explicit isolated acceptance runs must never activate or close a user's running app.
        if (Environment.GetEnvironmentVariable("PIXEL_TART_HUMAN_ACCEPTANCE") == "1")
            assemblyName += "-Acceptance-" + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(AppDataPaths.Root)))[..16];
#endif
        _singleInstance = new SingleInstanceManager($"{assemblyName}-96AFD8F1-7EF9-4D10-AFA9-18C6BE383E17");
        if (!_singleInstance.TryAcquire())
        {
            if (_singleInstance.LastAcquisition == InstanceAcquisition.ExistingInstanceUnresponsive)
                MessageBox.Show("此数据目录的光镜实例仍在运行，但尚未响应激活。它可能正在启动、保存或关闭；已保留该进程和未保存内容，请稍候重试。", "光镜正在处理", MessageBoxButton.OK, MessageBoxImage.Information);
            return false;
        }
        _singleInstance.ActivationRequested += ActivateMainWindow;
        return true;
    }

    private PixelTartModuleRegistry CreateModuleRegistry(TaskOperationBridge taskOperationBridge)
    {
        var registry = new PixelTartModuleRegistry();
        registry.Capabilities.Register(new("core.navigation", "pixel-tart.kernel", "kernel/v1"));
        registry.Capabilities.Register(new("core.task-center", "pixel-tart.kernel", "kernel/v1"));
        registry.Capabilities.Register(new("core.settings", "pixel-tart.kernel", "kernel/v1"));
        registry.Capabilities.Register(new("core.file-safety", "pixel-tart.kernel", "kernel/v1"));
#if MODULAR_HARNESS_DEV_PREVIEW || UI_REVIEW_BUILD
        var enableAssetLibraryPreview = true;
        var assetLibraryDemoDirectory = Environment.GetEnvironmentVariable("PIXEL_TART_ASSET_LIBRARY_DEMO_DIR");
#else
        const bool enableAssetLibraryPreview = false;
        string? assetLibraryDemoDirectory = null;
#endif
        IAssetLibraryLoadStateController? assetLibraryP1StateController = null;
#if ASSET_LIBRARY_P1_STATE_ACCEPTANCE
        assetLibraryP1StateController = _assetLibraryP1StateController?.HasStateScenario == true
            ? _assetLibraryP1StateController
            : null;
        if (assetLibraryP1StateController is not null)
        {
            enableAssetLibraryPreview = false;
            assetLibraryDemoDirectory = null;
        }
#endif
#if ASSET_LIBRARY_P1_AUTOMATED_ACCEPTANCE
        assetLibraryP1StateController = _assetLibraryP1AutomatedController;
        if (assetLibraryP1StateController is not null)
        {
            enableAssetLibraryPreview = false;
            assetLibraryDemoDirectory = null;
        }
#endif
#if ASSET_LIBRARY_P2_AUTOMATED_ACCEPTANCE
        assetLibraryP1StateController = _assetLibraryP2AutomatedController;
        if (assetLibraryP1StateController is not null)
        {
            enableAssetLibraryPreview = false;
            assetLibraryDemoDirectory = null;
        }
#endif
#if ASSET_LIBRARY_P3_AUTOMATED_ACCEPTANCE
        assetLibraryP1StateController = _assetLibraryP3AutomatedController;
        if (assetLibraryP1StateController is not null)
        {
            enableAssetLibraryPreview = false;
            assetLibraryDemoDirectory = null;
        }
#endif
        registry.Register(new AssetLibraryModule(() =>
        {
            var productVisualHarness =
#if UI_REVIEW_BUILD
                string.Equals(Environment.GetEnvironmentVariable("PIXEL_TART_RC12_PRODUCT_HARNESS"), "1", StringComparison.Ordinal);
#else
                false;
#endif
            IReadOnlyList<AssetLibraryModuleDiagnostic> diagnostics = enableAssetLibraryPreview && !productVisualHarness
                ? BuildModuleDiagnostics(registry)
                : [];
            var workspaceSettings = _mainViewModel?.Settings.AssetLibraryWorkspace ?? new AssetLibraryWorkspaceSettings();
            var legacyDatabasePath = Path.Combine(AppDataPaths.DataDirectory, "asset-library-v16.db");
            var portableSettings = _mainViewModel?.Settings.AssetLibraryPortable ?? new AssetLibraryPortableSettings();
#if ASSET_LIBRARY_P1_STATE_ACCEPTANCE || ASSET_LIBRARY_P1_AUTOMATED_ACCEPTANCE || ASSET_LIBRARY_P2_AUTOMATED_ACCEPTANCE || ASSET_LIBRARY_P3_AUTOMATED_ACCEPTANCE
            return new PixelTart.Modules.AssetLibrary.AssetLibraryPage(
                legacyDatabasePath, taskOperationBridge, diagnostics, enableAssetLibraryPreview,
                assetLibraryDemoDirectory, workspaceSettings, _logService, assetLibraryP1StateController);
#else
            return new PixelTart.Modules.AssetLibrary.AssetLibraryWorkspaceHost(
                legacyDatabasePath,
                path => new PixelTart.Modules.AssetLibrary.AssetLibraryPage(
                    path,
                    taskOperationBridge,
                    diagnostics,
                    enableAssetLibraryPreview,
                    assetLibraryDemoDirectory,
                    workspaceSettings,
                    _logService,
                    assetLibraryP1StateController,
                    focusedChrome: true,
                    chooseFolder: (title, writing) => _mainViewModel?.ChooseLibraryLocation(title, writing),
                    projectBatch: (batch, action, current) => _mainViewModel?.OpenLibraryPhotosAsync(batch,action,current) ?? Task.CompletedTask,
                    openCalendarBooking: bookingId => _mainViewModel?.NavigateToCalendarBookingAsync(bookingId) ?? Task.CompletedTask,
                    selectionToolHandler: (tool, paths) => _mainViewModel?.OpenSelectionToolAsync(tool, paths) ?? Task.CompletedTask,
                    studioHandler: async resolved =>
                    {
                        if (_mainViewModel is null || resolved.ResolvedPath is null) return;
                        var studio = _mainViewModel.ReferenceColorPage;
                        if (!await studio.LoadTargetAsync(resolved.ResolvedPath, resolved.AssetId, resolved.LibraryId, resolved.ActualContentHash))
                            throw new IOException(studio.StatusText);
                        _mainViewModel.NavigateCommand.Execute("ReferenceColor");
                    }),
                portableSettings,
                _mainViewModel is null ? null : () => _mainViewModel.SaveSettingsAsync())
            {
                ActiveLibraryChanged = library =>
                {
                    _captureLibrary = library;
                    _mainViewModel?.CaptureReview?.Invalidate();
                }
            };
#endif
        }));
        registry.Register(new RawToolModule());
        registry.Register(new OnlineSelectionModule());
        return registry;
    }

    private static IReadOnlyList<AssetLibraryModuleDiagnostic> BuildModuleDiagnostics(PixelTartModuleRegistry registry) =>
        registry.Modules
            .OrderBy(module => module.Manifest.NavigationOrder)
            .Select(module =>
            {
                var manifest = module.Manifest;
                var state = registry.Diagnostics.FirstOrDefault(item => item.ModuleId.Equals(manifest.ModuleId, StringComparison.OrdinalIgnoreCase))?.State;
                var automationId = manifest.ModuleId switch
                {
                    AssetLibraryModule.ModuleId => "AssetLibraryModuleDiagnostic",
                    RawToolModule.ModuleId => "RawToolModuleDiagnostic",
                    OnlineSelectionModule.ModuleId => "OnlineSelectionModuleDiagnostic",
                    _ => "ModuleDiagnostic"
                };
                var text = $"{manifest.DisplayName} · {manifest.ModuleType} · route={manifest.Route ?? "-"} · state={state} · provides={string.Join(", ", manifest.Provides)}";
                return new AssetLibraryModuleDiagnostic(automationId, text);
            })
            .ToArray();

#if UI_REVIEW_BUILD
    private static async Task ConfigureRc12ProductHarnessAsync(AppSettings settings, SettingsService settingsService)
    {
        var demoSource = Environment.GetEnvironmentVariable("PIXEL_TART_ASSET_LIBRARY_DEMO_DIR");
        var harnessDemoImages = Path.Combine(AppDataPaths.Root, "DemoImages");
        Directory.CreateDirectory(harnessDemoImages);
        if (!string.IsNullOrWhiteSpace(demoSource) && Directory.Exists(demoSource))
        {
            foreach (var source in Directory.EnumerateFiles(demoSource))
            {
                var destination = Path.Combine(harnessDemoImages, Path.GetFileName(source));
                File.Copy(source, destination, overwrite: true);
            }
        }
        var librariesRoot = Path.Combine(AppDataPaths.Root, "ProductHarnessLibraries");
        Directory.CreateDirectory(librariesRoot);
        var containers = new AssetLibraryContainerService();
        var primaryPath = Path.Combine(librariesRoot, "RC12 Product Library.ptlibrary");
        var secondaryPath = Path.Combine(librariesRoot, "Recent Studio Library.ptlibrary");
        var primary = Directory.Exists(primaryPath)
            ? await containers.OpenAsync(primaryPath)
            : await containers.CreateAsync(primaryPath, "RC12 Product Library");
        var secondary = Directory.Exists(secondaryPath)
            ? await containers.OpenAsync(secondaryPath)
            : await containers.CreateAsync(secondaryPath, "Recent Studio Library");
        var now = DateTimeOffset.UtcNow;
        settings.AssetLibraryPortable.RecordOpened(secondary.LibraryId, secondary.DisplayName, secondary.ContainerPath, now.AddHours(-3));
        settings.AssetLibraryPortable.RecordOpened(primary.LibraryId, primary.DisplayName, primary.ContainerPath, now);
        settings.AssetLibraryPortable.RecentLibraries.Add(new AssetLibraryRecentEntry
        {
            LibraryId = Guid.Parse("7d70a428-e3f0-4cb9-a280-7593324a2b26"),
            DisplayName = "Archive Library (Offline)",
            ContainerPath = Path.Combine(librariesRoot, "Archive Library Offline.ptlibrary"),
            LastOpenedAt = now.AddDays(-2)
        });
        settings.AssetLibraryPortable.Normalize();
        settings.AssetLibraryPortable.AutoFocusWorkspace = false;
        settings.AssetLibraryWorkspace.InspectorPaneCollapsed = false;
        settings.Appearance.Theme = RAWSelectionAssistant.Core.Models.ThemeMode.Dark;
        settings.OnboardingLegacyUser = true;
        settings.OnboardingUpgradeOfferShown = true;
        await settingsService.SaveAsync(settings);

        var database = new PixelTartDatabase(AppDataPaths.DatabaseFile);
        var projectId = Guid.Parse("9b338f05-bc81-4d68-88b6-7f68e2722a8b");
        await new SqliteProjectRepository(database).UpsertAsync(new PhotoProjectRecord
        {
            Id = projectId,
            Name = "Lumen Atelier · Autumn Campaign",
            Status = PhotoProjectStatus.Ready,
            CreatedAt = now.AddDays(-21),
            UpdatedAt = now.AddHours(-1),
            Summary = "RC12 synthetic product-visual fixture"
        });
        var bookingId = Guid.Parse("683cc235-d659-4b07-bc39-d923155e7c79");
        await new SqliteShootBookingRepository(database).SaveAsync(new ShootBooking
        {
            Id = bookingId,
            ProjectId = projectId,
            Title = "Autumn Editorial Session",
            ClientDisplayName = "Lumen Atelier / 陈知夏",
            StartAtUtc = now.Date.AddDays(3).AddHours(2),
            EndAtUtc = now.Date.AddDays(3).AddHours(6),
            Status = ShootBookingStatus.Confirmed,
            Location = "Studio 07 · Shanghai",
            ShootingType = "Editorial",
            CreatedAtUtc = now.AddDays(-14),
            UpdatedAtUtc = now
        }, []);
    }
#endif

    private void ActivateMainWindow()
    {
        Dispatcher.BeginInvoke(() =>
        {
            if (MainWindow is null)
            {
                return;
            }

            if (MainWindow.WindowState == WindowState.Minimized)
            {
                MainWindow.WindowState = WindowState.Normal;
            }

            MainWindow.Show();
            MainWindow.Activate();
            MainWindow.Topmost = true;
            MainWindow.Topmost = false;
            MainWindow.Focus();
            _singleInstance?.AcknowledgeActivation();
        });
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        _logService?.Error("发生未处理的界面异常。", e.Exception);
#if ASSET_LIBRARY_P1_AUTOMATED_ACCEPTANCE
        _assetLibraryP1AutomatedController?.Fail(e.Exception);
        e.Handled = true;
        Shutdown(-1);
#elif ASSET_LIBRARY_P2_AUTOMATED_ACCEPTANCE
        _assetLibraryP2AutomatedController?.Fail(e.Exception);
        e.Handled = true;
        Shutdown(-1);
#elif ASSET_LIBRARY_P3_AUTOMATED_ACCEPTANCE
        _assetLibraryP3AutomatedController?.Fail(e.Exception);
        e.Handled = true;
        Shutdown(-1);
#else
        ThemedMessageDialog.Show(Current?.MainWindow, Branding.ProductName, "程序遇到问题，但已记录详细信息。请重试当前操作。", ThemedMessageKind.Error);
        e.Handled = true;
        if (MainWindow is null || !MainWindow.IsVisible)
        {
            _singleInstance?.Dispose();
            Shutdown(-1);
        }
#endif
    }

    private void OnUnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        var exception = e.ExceptionObject as Exception
            ?? new InvalidOperationException("The automated process raised a non-Exception AppDomain failure.");
        _logService?.Error("发生未处理的程序异常。", exception);
#if ASSET_LIBRARY_P1_AUTOMATED_ACCEPTANCE
        _assetLibraryP1AutomatedController?.Fail(exception);
#endif
#if ASSET_LIBRARY_P2_AUTOMATED_ACCEPTANCE
        _assetLibraryP2AutomatedController?.Fail(exception);
#endif
#if ASSET_LIBRARY_P3_AUTOMATED_ACCEPTANCE
        _assetLibraryP3AutomatedController?.Fail(exception);
#endif
    }

    private void OnUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
    {
        _logService?.Error("发生未观察到的后台任务异常。", e.Exception);
#if ASSET_LIBRARY_P1_AUTOMATED_ACCEPTANCE
        _assetLibraryP1AutomatedController?.Fail(e.Exception);
        e.SetObserved();
        Shutdown(-1);
#elif ASSET_LIBRARY_P2_AUTOMATED_ACCEPTANCE
        _assetLibraryP2AutomatedController?.Fail(e.Exception);
        e.SetObserved();
        Shutdown(-1);
#elif ASSET_LIBRARY_P3_AUTOMATED_ACCEPTANCE
        _assetLibraryP3AutomatedController?.Fail(e.Exception);
        e.SetObserved();
        Shutdown(-1);
#else
        e.SetObserved();
#endif
    }
}
