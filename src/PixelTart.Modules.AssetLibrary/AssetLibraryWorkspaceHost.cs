using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
using RAWSelectionAssistant.Core.Models;
using RAWSelectionAssistant.Core.Services.AssetLibrary;

namespace PixelTart.Modules.AssetLibrary;

/// <summary>
/// Keeps the library switch affordance deliberately small so the image workspace owns the space.
/// The next page is fully validated and initialized, then the current page is drained before activation.
/// </summary>
public sealed class AssetLibraryWorkspaceHost : UserControl, IAsyncDisposable
{
    private readonly Func<string, AssetLibraryPage> _pageFactory;
    private readonly AssetLibraryContainerService _containers = new();
    private readonly AssetLibraryPackageService _packages = new();
    private readonly AssetLibraryMergeService _merger = new();
    private readonly AssetLibraryPortableSettings _settings;
    private readonly Func<Task>? _persistSettings;
    private readonly string _legacyDatabasePath;
    private readonly ContentControl _content = new();
    private readonly TextBlock _state = new();
    private readonly Button _libraryButton = new();
    private readonly ContextMenu _menu = new();
    private readonly SemaphoreSlim _switchGate = new(1, 1);
    private AssetLibraryPage? _page;
    private AssetLibraryContainerDescriptor? _descriptor;
    private AssetLibraryWriteLease? _lease;
    private Task? _startupTask;
    private Task? _disposeTask;
    private readonly object _disposeSync = new();
    private bool _disposeCleanupStarted;
    private int _disposed;
    private Guid? _pendingRefresh;
    private bool _refreshQueued;

    public AssetLibraryWorkspaceHost(
        string initialDatabasePath,
        Func<string, AssetLibraryPage> pageFactory,
        AssetLibraryPortableSettings settings,
        Func<Task>? persistSettings = null)
    {
        _pageFactory = pageFactory ?? throw new ArgumentNullException(nameof(pageFactory));
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _legacyDatabasePath = Path.GetFullPath(initialDatabasePath);
        _settings.Normalize();
        _persistSettings = persistSettings;

        var root = new Grid { Background = Brushes.Transparent };
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1) });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        var bar = new Grid { Margin = new Thickness(10, 4, 10, 3), MinHeight = 30 };
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        _libraryButton.Content = "当前库";
        _libraryButton.ToolTip = "打开素材库菜单（当前库、最近库、新建、打开、信息）";
        _libraryButton.Padding = new Thickness(10, 3, 10, 3);
        _libraryButton.MinHeight = 28;
        _libraryButton.SetResourceReference(StyleProperty, "PixelTart.Button.Ghost");
        _libraryButton.SetResourceReference(BackgroundProperty, "SurfaceSecondaryBrush");
        _libraryButton.SetResourceReference(ForegroundProperty, "TextPrimaryBrush");
        _menu.SetResourceReference(StyleProperty, "PixelTart.Menu.Context");
        _libraryButton.HorizontalContentAlignment = HorizontalAlignment.Left;
        _libraryButton.Click += (_, _) => _menu.IsOpen = true;
        _libraryButton.ContextMenu = _menu;
        Grid.SetColumn(_libraryButton, 0);
        bar.Children.Add(_libraryButton);
        _state.Text = "正在准备素材库…";
        _state.Margin = new Thickness(10, 0, 0, 0);
        _state.VerticalAlignment = VerticalAlignment.Center;
        _state.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
        _state.TextTrimming = TextTrimming.CharacterEllipsis;
        Grid.SetColumn(_state, 1);
        bar.Children.Add(_state);
        Grid.SetRow(bar, 0);
        root.Children.Add(bar);
        var divider = new Border();
        divider.SetResourceReference(Border.BackgroundProperty, "DividerBrush");
        Grid.SetRow(divider, 1);
        root.Children.Add(divider);
        Grid.SetRow(_content, 2);
        root.Children.Add(_content);
        Content = root;

        BuildMenu(initialDatabasePath);
        Loaded += (_, _) => StartStartup(initialDatabasePath);
        IsVisibleChanged += (_, _) => QueueLibraryRefresh();
        Unloaded += async (_, _) =>
        {
            if (Application.Current?.MainWindow?.IsLoaded == true) return;
            await DisposeAsync();
        };
    }

    // Called on the UI thread after a separate repository committed a tethered import.
    // While hidden, keep a single invalidation and leave the visible query and selection alone.
    public void NotifyLibraryChanged(Guid libraryId)
    {
        Dispatcher.VerifyAccess();
        if (_disposeTask is not null || _descriptor?.LibraryId != libraryId) return;
        _pendingRefresh = libraryId;
        QueueLibraryRefresh();
    }

    private void QueueLibraryRefresh()
    {
        if (_refreshQueued || _pendingRefresh is null || !IsVisible || _disposeTask is not null) return;
        _refreshQueued = true;
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, new Action(async () =>
        {
            try
            {
                if (IsVisible) await RefreshPendingChangesAsync();
            }
            finally { _refreshQueued = false; QueueLibraryRefresh(); }
        }));
    }

    internal async Task RefreshPendingChangesAsync()
    {
        if (_pendingRefresh is not Guid libraryId) return;
        _pendingRefresh = null;
        if (_disposeTask is not null || _descriptor?.LibraryId != libraryId || _page is not { } page || page.HasStartedDisposal) return;
        try { await page.RefreshForSessionAsync(); }
        catch (Exception error)
        {
            if (_disposeTask is null && ReferenceEquals(page, _page) && !page.HasStartedDisposal)
                page.ViewModel.SetForegroundError("联机照片已入库，列表刷新失败，请重试。" + error.Message);
        }
    }

    public AssetLibraryPage? CurrentPage => _page;
    public AssetLibraryContainerDescriptor? CurrentDescriptor => _descriptor;
    public Action<AssetLibraryContainerDescriptor?>? ActiveLibraryChanged { get; init; }
    public bool IsOffline => _descriptor is null && !string.IsNullOrWhiteSpace(_settings.CurrentContainerPath);
    public ContextMenu ProductHarnessMenu => _menu;

    public async Task<AssetLibraryPage?> InitializeForProductHarnessAsync()
    {
        StartStartup(_legacyDatabasePath);
        if (_startupTask is not null) await _startupTask;
        return _page;
    }

    public void OpenRecentLibraryMenuForProductHarness()
    {
        RefreshRecentMenu();
        _menu.PlacementTarget = _libraryButton;
        _menu.IsOpen = true;
    }

    public async Task ApplyBookingFilterAsync(Guid bookingId)
    {
        StartStartup(_legacyDatabasePath);
        if (_startupTask is not null) await _startupTask;
        if (_page is not null) await _page.ViewModel.ApplyBookingFilterAsync(bookingId);
    }

    public async Task ApplyProjectFilterAsync(Guid projectId)
    {
        StartStartup(_legacyDatabasePath);
        if (_startupTask is not null) await _startupTask;
        if (_page is not null) await _page.ViewModel.ApplyProjectFilterAsync(projectId);
    }

    private void BuildMenu(string initialDatabasePath)
    {
        _menu.Items.Add(MenuItem("新建素材库…", (_, _) => CreateLibraryAsync()));
        _menu.Items.Add(MenuItem("打开素材库…", (_, _) => OpenLibraryAsync()));
        _menu.Items.Add(MenuItem("迁移本机旧库…", (_, _) => MigrateLegacyLibraryAsync()));
        _menu.Items.Add(MenuItem("导出素材包…", (_, _) => ExportPackageAsync()));
        _menu.Items.Add(MenuItem("从素材包导入新库…", (_, _) => ImportPackageAsync()));
        var mergeMenu = new MenuItem { Header = "合并…" };
        mergeMenu.Items.Add(MenuItem("合并素材库…", (_, _) => MergeLibraryAsync()));
        mergeMenu.Items.Add(MenuItem("合并素材包…", (_, _) => MergePackageAsync()));
        _menu.Items.Add(mergeMenu);
        var focusItem = new MenuItem { Header = "进入素材库时自动专注", IsCheckable = true, IsChecked = _settings.AutoFocusWorkspace };
        focusItem.Click += async (_, _) => { _settings.AutoFocusWorkspace = focusItem.IsChecked; if (_persistSettings is not null) await _persistSettings(); };
        _menu.Items.Add(focusItem);
        _menu.Items.Add(new Separator());
        _menu.Items.Add(MenuItem("重新定位离线库…", (_, _) => RelocateOfflineLibraryAsync()));
        _menu.Items.Add(MenuItem("定位当前库…", (_, _) => LocateCurrentLibrary()));
        _menu.Items.Add(MenuItem("当前库信息", (_, _) => ShowCurrentInfo()));
        _menu.Items.Add(new Separator());
        RefreshRecentMenu();
        _menu.Opened += (_, _) => RefreshRecentMenu();
    }

    private MenuItem MenuItem(string header, RoutedEventHandler handler)
    {
        var item = new MenuItem { Header = header, Padding = new Thickness(10, 5, 24, 5) };
        item.Click += handler;
        return item;
    }

    private void RefreshRecentMenu()
    {
        while (_menu.Items.Count > 12) _menu.Items.RemoveAt(12);
        if (_settings.RecentLibraries.Count == 0)
        {
            _menu.Items.Add(new MenuItem { Header = "暂无最近素材库", IsEnabled = false });
            return;
        }
        foreach (var recent in _settings.RecentLibraries.Take(AssetLibraryPortableSettings.MaximumRecentLibraries))
        {
            var state = Directory.Exists(recent.ContainerPath) ? "可用" : "暂时不可用";
            var item = new MenuItem { Header = recent.DisplayName };
            var header = new FrameworkElementFactory(typeof(TextBlock));
            header.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding());
            header.SetValue(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis);
            header.SetValue(TextBlock.MaxWidthProperty, 160d);
            item.HeaderTemplate = new DataTemplate { VisualTree = header };
            item.Items.Add(MenuItem("打开 / 切换", async (_, _) => await SwitchToContainerAsync(recent.ContainerPath)));
            item.Items.Add(MenuItem("在文件夹中显示", (_, _) => LocateRecentLibrary(recent)));
            item.Items.Add(MenuItem("从最近列表移除", async (_, _) => await RemoveRecentLibraryAsync(recent)));
            item.ToolTip = $"{recent.DisplayName}\n{recent.LastOpenedAt.ToLocalTime():yyyy-MM-dd HH:mm} · {state}\n{recent.ContainerPath}";
            System.Windows.Automation.AutomationProperties.SetAutomationId(item, "AssetLibraryRecent_" + recent.LibraryId.ToString("N"));
            _menu.Items.Add(item);
        }
    }

    private void StartStartup(string initialDatabasePath)
    {
        if (_startupTask is not null) return;
        _startupTask = InitializeStartupAsync(initialDatabasePath);
    }

    private async Task InitializeStartupAsync(string initialDatabasePath)
    {
        try
        {
            var configured = _settings.CurrentContainerPath;
            if (!string.IsNullOrWhiteSpace(configured))
            {
                try
                {
                    var descriptor = await _containers.OpenAsync(configured);
                    await SwitchToDescriptorAsync(descriptor, recordRecent: false);
                    return;
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException)
                {
                    _state.Text = $"离线：当前库不可用（{exception.Message}）。原有数据库未修改。";
                    ShowChoiceState(
                        "当前素材库离线",
                        $"仍保留：{configured}\n请从“当前库”菜单重新打开已移动的库，或选择其他库。",
                        "打开其他库",
                        OpenLibraryAsync);
                    return;
                }
            }
            if (File.Exists(initialDatabasePath))
            {
                _state.Text = "发现本机旧库 · 请选择继续使用或迁移";
                ShowChoiceState(
                    "发现本机旧素材库",
                    "可以继续使用原库，也可以从“当前库”菜单安全迁移为可移动素材库。迁移不会删除或改写原库。",
                    "继续使用旧库",
                    async () => await ShowLegacyPageAsync(initialDatabasePath));
            }
            else
            {
                _state.Text = "尚未选择素材库";
                ShowChoiceState("开始使用素材库", "创建一个可迁移素材库，或打开已有的 .ptlibrary。", "新建素材库", CreateLibraryAsync);
            }
        }
        catch (Exception exception)
        {
            _state.Text = $"素材库启动失败：{exception.Message}";
        }
    }

    private async Task ShowLegacyPageAsync(string databasePath)
    {
        var page = _pageFactory(databasePath);
        await page.InitializeForSessionAsync();
        _page = page;
        _content.Content = page;
        _libraryButton.Content = "当前库 · 本机旧库";
        if (page.ViewModel.HasLoadError) _state.Text = page.ViewModel.LoadErrorMessage;
        else _state.Text = "本机旧库 · 可从当前库菜单创建或打开可迁移素材库";
    }

    private void ShowChoiceState(string title, string message, string actionText, Action action)
    {
        var panel = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, MaxWidth = 560 };
        panel.Children.Add(new TextBlock { Text = title, FontSize = 22, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center });
        panel.Children.Add(new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, Margin = new Thickness(0, 10, 0, 16), Foreground = SystemColors.GrayTextBrush });
        var button = new Button { Content = actionText, MinWidth = 130, MinHeight = 34, Padding = new Thickness(12, 5, 12, 5), HorizontalAlignment = HorizontalAlignment.Center };
        button.SetResourceReference(StyleProperty, "PixelTart.Button.Primary");
        button.Click += (_, _) => action();
        panel.Children.Add(button);
        _content.Content = panel;
    }

    public async Task SwitchToContainerAsync(string containerPath)
    {
        try
        {
            if (_startupTask is not null) await _startupTask;
            var descriptor = await _containers.OpenAsync(containerPath);
            await SwitchToDescriptorAsync(descriptor, recordRecent: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException or InvalidOperationException or ArgumentException)
        {
            _state.Text = $"切换失败：{exception.Message}；仍保留当前库。";
        }
    }

    private async Task SwitchToDescriptorAsync(AssetLibraryContainerDescriptor descriptor, bool recordRecent)
    {
        await _switchGate.WaitAsync();
        AssetLibraryWriteLease? nextLease = null;
        AssetLibraryPage? nextPage = null;
        try
        {
            lock (_disposeSync)
                if (_disposeTask is not null || _disposed != 0)
                    throw new InvalidOperationException("工作区正在退出或已停止，不能切换素材库；请等待退出结果。");
            if (_page is not null && _lease is not null && _descriptor?.LibraryId == descriptor.LibraryId &&
                string.Equals(Path.GetFullPath(_descriptor.ContainerPath), Path.GetFullPath(descriptor.ContainerPath), StringComparison.OrdinalIgnoreCase))
            {
                _state.Text = "当前素材库已打开；继续使用现有画布与未保存内容。";
                return;
            }
            nextLease = await _containers.AcquireWriteLeaseAsync(descriptor);
            nextPage = _pageFactory(descriptor.DatabasePath);
            await nextPage.InitializeForSessionAsync();
            if (nextPage.ViewModel.HasLoadError) throw new InvalidDataException(nextPage.ViewModel.LoadErrorMessage);
            if (nextPage.ViewModel.SelectionCount == 0 && !nextPage.ViewModel.IsInspectorPinned)
                nextPage.ViewModel.IsInspectorPaneCollapsed = true;

            var oldPage = _page;
            var oldLease = _lease;
            _state.Text = "正在安全结束当前库的后台任务…";
            if (oldPage is not null) await oldPage.DisposeAsync();
            if (oldLease is not null) await oldLease.DisposeAsync();
            _pendingRefresh = null;
            _page = nextPage;
            _descriptor = descriptor;
            ActiveLibraryChanged?.Invoke(descriptor);
            _content.Content = nextPage;
            _lease = nextLease;
            nextLease = null;
            nextPage = null;
            if (recordRecent)
            {
                _settings.RecordOpened(descriptor.LibraryId, descriptor.DisplayName, descriptor.ContainerPath, DateTimeOffset.UtcNow);
                if (_persistSettings is not null) await _persistSettings();
            }
            _libraryButton.Content = $"当前库 · {descriptor.DisplayName}";
            _state.Text = $"照片{ContentModeLabel(descriptor.ContentMode)}";
        }
        finally
        {
            try { if (nextPage is not null) await nextPage.DisposeAsync(); }
            finally
            {
                try { if (nextLease is not null) await nextLease.DisposeAsync(); }
                finally { _switchGate.Release(); }
            }
        }
    }

    private async void CreateLibraryAsync()
    {
        var initialParent = _descriptor is null ? null : Path.GetDirectoryName(_descriptor.ContainerPath);
        var dialog = new NewAssetLibraryDialog(initialParent) { Owner = Window.GetWindow(this) };
        if (dialog.ShowDialog() != true || dialog.Request is null) return;
        try
        {
            _state.Text = $"正在创建素材库：{dialog.Request.DisplayName}…";
            var descriptor = await _containers.CreateAsync(dialog.Request.ContainerPath, dialog.Request.DisplayName);
            await SwitchToDescriptorAsync(descriptor, recordRecent: true);
            _state.Text = $"已创建并打开 · {descriptor.DisplayName} · {descriptor.ContainerPath}";
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException or InvalidOperationException or ArgumentException)
        {
            _state.Text = $"新建失败：{exception.Message}；仍保留当前库。";
            MessageBox.Show(Window.GetWindow(this), exception.Message, "无法创建素材库", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void LocateRecentLibrary(AssetLibraryRecentEntry recent)
    {
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", $"/select,\"{recent.ContainerPath}\"") { UseShellExecute = true }); }
        catch (Exception exception) { _state.Text = $"无法定位最近库：{exception.Message}"; }
    }

    private async Task RemoveRecentLibraryAsync(AssetLibraryRecentEntry recent)
    {
        if (!_settings.RemoveRecent(recent.LibraryId)) return;
        if (_persistSettings is not null) await _persistSettings();
        RefreshRecentMenu();
        _state.Text = $"已从最近列表移除：{recent.DisplayName}；素材库文件未删除。";
    }

    private async void OpenLibraryAsync()
    {
        var dialog = new OpenFolderDialog { Title = "打开可迁移素材库", Multiselect = false };
        if (dialog.ShowDialog() != true) return;
        await SwitchToContainerAsync(dialog.FolderName);
    }

    private async void RelocateOfflineLibraryAsync()
    {
        var currentPath = _settings.CurrentContainerPath;
        var expected = _settings.RecentLibraries.FirstOrDefault(entry =>
            string.Equals(entry.ContainerPath, currentPath, StringComparison.OrdinalIgnoreCase));
        if (expected is null) { _state.Text = "当前没有需要重新定位的离线库记录。"; return; }
        var dialog = new OpenFolderDialog { Title = $"重新定位：{expected.DisplayName}", Multiselect = false };
        if (dialog.ShowDialog() != true) return;
        try
        {
            var descriptor = await _containers.OpenAsync(dialog.FolderName);
            if (descriptor.LibraryId != expected.LibraryId) throw new InvalidDataException("所选目录不是原素材库（库 ID 不一致）。");
            await SwitchToDescriptorAsync(descriptor, recordRecent: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException)
        { _state.Text = $"重新定位失败：{exception.Message}"; }
    }

    private async void MigrateLegacyLibraryAsync()
    {
        if (!File.Exists(_legacyDatabasePath)) { _state.Text = "未找到可迁移的本机旧库。"; return; }
        var dialog = new SaveFileDialog { Title = "将本机旧库迁移为可迁移素材库", Filter = "素材库 (*.ptlibrary)|*.ptlibrary", AddExtension = true, OverwritePrompt = true };
        if (dialog.ShowDialog() != true) return;
        try
        {
            var descriptor = await _containers.MigrateLegacyDatabaseAsync(_legacyDatabasePath, dialog.FileName, Path.GetFileNameWithoutExtension(dialog.FileName));
            await SwitchToDescriptorAsync(descriptor, recordRecent: true);
            _state.Text = $"迁移完成 · 旧库仍保留在 {_legacyDatabasePath}";
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException)
        { _state.Text = $"迁移失败：{exception.Message}；旧库未修改。"; }
    }

    private async void ExportPackageAsync()
    {
        if (_descriptor is null) { _state.Text = "请先打开可迁移素材库，再导出素材包。"; return; }
        var dialog = new SaveFileDialog { Title = "导出素材包（包含托管原图）", Filter = "素材包 (*.ptpack)|*.ptpack", AddExtension = true, OverwritePrompt = false, FileName = _descriptor.DisplayName };
        if (dialog.ShowDialog() != true) return;
        try
        {
            _state.Text = "正在创建一致性快照并流式打包…";
            var result = await _packages.ExportAsync(_descriptor, dialog.FileName, AssetLibraryPackageScope.ManagedAssets, includePreviews: true);
            _state.Text = $"素材包完成 · {result.IncludedOriginalCount} 个原图 · {result.PackageBytes / 1024d / 1024d:F1} MB · {result.PackagePath}";
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException)
        { _state.Text = $"打包失败：{exception.Message}；未覆盖既有文件。"; }
    }

    private async void ImportPackageAsync()
    {
        var packageDialog = new OpenFileDialog { Title = "选择素材包", Filter = "素材包 (*.ptpack)|*.ptpack", Multiselect = false };
        if (packageDialog.ShowDialog() != true) return;
        var targetDialog = new SaveFileDialog { Title = "将素材包导入为新素材库", Filter = "素材库 (*.ptlibrary)|*.ptlibrary", AddExtension = true, OverwritePrompt = true, FileName = Path.GetFileNameWithoutExtension(packageDialog.FileName) };
        if (targetDialog.ShowDialog() != true) return;
        try
        {
            _state.Text = "正在验证素材包并安全导入…";
            var descriptor = await _packages.ImportAsync(packageDialog.FileName, targetDialog.FileName, Path.GetFileNameWithoutExtension(targetDialog.FileName));
            await SwitchToDescriptorAsync(descriptor, recordRecent: true);
            _state.Text = $"素材包已导入并打开 · {descriptor.ContainerPath}";
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException)
        { _state.Text = $"素材包导入失败：{exception.Message}；当前库保持不变。"; }
    }

    private async void MergeLibraryAsync()
    {
        if (_descriptor is null) { _state.Text = "请先打开目标可迁移素材库。"; return; }
        var dialog = new OpenFolderDialog { Title = "选择要合并的素材库", Multiselect = false };
        if (dialog.ShowDialog() != true) return;
        try
        {
            var source = await _containers.OpenAsync(dialog.FolderName);
            var preview = await _merger.PreviewLibraryAsync(_descriptor, source);
            if (!ConfirmMerge(source.DisplayName, preview)) return;
            var result = await _merger.MergeLibraryAsync(_descriptor, source);
            await _page!.RefreshForSessionAsync();
            _state.Text = result.AlreadyApplied ? "此来源已合并过，没有重复写入。" : $"合并完成 · 新增 {result.AddedAssets} · 复用重复 {result.ReusedAssets}";
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException or InvalidOperationException or ArgumentException)
        { _state.Text = $"合并失败：{exception.Message}；目标库已回滚。"; }
    }

    private async void MergePackageAsync()
    {
        if (_descriptor is null) { _state.Text = "请先打开目标可迁移素材库。"; return; }
        var dialog = new OpenFileDialog { Title = "选择要合并的素材包", Filter = "素材包 (*.ptpack)|*.ptpack", Multiselect = false };
        if (dialog.ShowDialog() != true) return;
        try
        {
            var preview = await _merger.PreviewPackageAsync(_descriptor, dialog.FileName);
            if (!ConfirmMerge(Path.GetFileName(dialog.FileName), preview)) return;
            var result = await _merger.MergePackageAsync(_descriptor, dialog.FileName);
            await _page!.RefreshForSessionAsync();
            _state.Text = result.AlreadyApplied ? "此素材包已合并过，没有重复写入。" : $"素材包合并完成 · 新增 {result.AddedAssets} · 复用重复 {result.ReusedAssets}";
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException or InvalidOperationException or ArgumentException)
        { _state.Text = $"素材包合并失败：{exception.Message}；目标库已回滚。"; }
    }

    private static bool ConfirmMerge(string sourceName, AssetLibraryMergePreview preview) => MessageBox.Show(
        $"来源：{sourceName}\n新增照片：{preview.NewAssets}\n跳过重复照片：{preview.DuplicateAssets}\n需要另存的同名记录：{preview.IdConflicts}\n文件夹：{preview.NewFolders}\n标签：{preview.NewTags}\n智能文件夹：{preview.NewSmartFolders}\n预计复制：{preview.EstimatedCopyBytes / 1024d / 1024d:F1} MB\n\n合并失败时不会改变当前素材库。",
        "合并预览", MessageBoxButton.OKCancel, MessageBoxImage.Information) == MessageBoxResult.OK;

    private void LocateCurrentLibrary()
    {
        if (_descriptor is null) { _state.Text = "当前仍在使用本机旧库。"; return; }
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", $"/select,\"{_descriptor.ContainerPath}\"") { UseShellExecute = true }); }
        catch (Exception exception) { _state.Text = $"无法定位当前库：{exception.Message}"; }
    }

    private void ShowCurrentInfo()
    {
        if (_descriptor is null) { MessageBox.Show("当前照片保存在本机素材库中。可从菜单新建或打开其他素材库。", "当前素材库", MessageBoxButton.OK, MessageBoxImage.Information); return; }
        var location = ContentModeLabel(_descriptor.ContentMode);
        MessageBox.Show($"{_descriptor.DisplayName}\n\n位置：{_descriptor.ContainerPath}\n照片：{location}", "当前素材库", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private static string ContentModeLabel(string mode) => string.Equals(mode, "Managed", StringComparison.OrdinalIgnoreCase)
        ? "已复制到素材库"
        : "保留在原位置";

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
        catch (Exception exception)
        {
            lock (_disposeSync)
            {
                if (!_disposeCleanupStarted && _page?.HasStartedDisposal != true) _disposeTask = null;
                completion.TrySetException(exception);
            }
        }
    }

    private async Task DisposeCoreAsync()
    {
        if (_startupTask is not null) await _startupTask;
        await _switchGate.WaitAsync();
        try
        {
            if (_page is not null) await _page.DisposeAsync();
            _disposeCleanupStarted = true;
            if (_lease is not null) await _lease.DisposeAsync();
            _page = null;
            _lease = null;
            _descriptor = null;
            ActiveLibraryChanged?.Invoke(null);
            _content.Content = null;
            Volatile.Write(ref _disposed, 1);
        }
        finally { _switchGate.Release(); }
    }
}
