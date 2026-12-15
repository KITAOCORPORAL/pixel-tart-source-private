using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Win32.SafeHandles;
using RAWSelectionAssistant.Core.Services.AssetLibrary;
using RAWSelectionAssistant.Core.Services.Projects;

namespace RAWSelectionAssistant.Views;

public partial class PhotographyFolderDialog : Window
{
    public sealed record Place(string Group, string Name, string Path);
    private readonly Guid? _project;
    private readonly string? _library;
    private readonly bool _writing;
    private string? _current;
    private string[] _children = [];
    private int _revision;
    private bool _closed;
    private bool _mutating;
    private CancellationTokenSource? _browse;
    public string? SelectedPath { get; private set; }

    public PhotographyFolderDialog(string title, string? initial, Guid? projectId, string? library, bool writing = false)
    {
        InitializeComponent();
        Title = title;
        _project = projectId;
        _library = library;
        _writing = writing;
        UseForProject.Visibility = projectId.HasValue ? Visibility.Visible : Visibility.Collapsed;
        Accept.IsEnabled = false;
        Loaded += async (_, _) =>
        {
            await RefreshPlacesAsync();
            if (_closed || _revision != 0) return;
            var fallback = (Places.ItemsSource as List<Place>)?.FirstOrDefault(p => p.Group == "当前摄影项目")?.Path;
            await BrowseAsync(!string.IsNullOrWhiteSpace(initial) ? initial : fallback ?? Environment.GetFolderPath(Environment.SpecialFolder.MyPictures));
        };
        Closing += (_, e) => { if (_mutating) e.Cancel = true; };
        Closed += (_, _) => { _closed = true; ++_revision; _browse?.Cancel(); };
    }

    private static bool Recoverable(Exception ex) => ex is IOException or InvalidDataException or ArgumentException or
        UnauthorizedAccessException or NotSupportedException or System.Text.Json.JsonException or System.Security.SecurityException;

    private async Task RefreshPlacesAsync()
    {
        var list = await Task.Run(async () =>
        {
            var places = new List<Place>();
            if (PhotographyFolders.ProjectRoot(_project) is { } project) places.Add(new("当前摄影项目", Label(project), project));
            if (!string.IsNullOrWhiteSpace(_library))
            {
                try
                {
                    var library = await new AssetLibraryContainerService().OpenAsync(_library);
                    places.Add(new("光镜素材库 · 实体存储", library.DisplayName, library.ManagedAssetsPath));
                }
                catch (Exception ex) when (Recoverable(ex) || ex is Microsoft.Data.Sqlite.SqliteException)
                { places.Add(new("光镜素材库 · 离线或无法核验", Label(_library), "")); }
            }
            try
            {
                var settings = PhotographyFolders.Load();
                foreach (var path in settings.Favorites) places.Add(new("收藏位置", Label(path), path));
                foreach (var path in settings.Recent) places.Add(new("最近使用", Label(path), path));
            }
            catch (Exception ex) when (Recoverable(ex)) { places.Add(new("本机偏好", "读取失败，原记录已保留", "")); }
            foreach (var special in new[] { Environment.SpecialFolder.DesktopDirectory, Environment.SpecialFolder.MyPictures, Environment.SpecialFolder.MyDocuments })
            {
                var path = Environment.GetFolderPath(special);
                if (path.Length > 0) places.Add(new("本地电脑", Label(path), path));
            }
            try { foreach (var drive in Environment.GetLogicalDrives()) places.Add(new("磁盘", drive, drive)); }
            catch (Exception ex) when (Recoverable(ex)) { places.Add(new("磁盘", "暂时无法枚举磁盘", "")); }
            return places;
        });
        if (!_closed) Places.ItemsSource = list;
    }
    private static string Label(string path) => Path.GetFileName(Path.TrimEndingDirectorySeparator(path)) is { Length: >0 } s ? s : path;

    // Request directory rights only. Inspecting a location never creates a probe file in a source library.
    [DllImport("kernel32.dll", EntryPoint = "CreateFileW", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    private static extern SafeFileHandle OpenDirectory(string name, uint access, uint share, IntPtr security, uint mode, uint flags, IntPtr template);
    internal static bool CanAddFile(string path)
    {
        using var handle = OpenDirectory(path, 2, 7, IntPtr.Zero, 3, 0x02000000, IntPtr.Zero);
        return !handle.IsInvalid;
    }
    private async Task BrowseAsync(string path)
    {
        if (_closed || _mutating) return;
        var revision = ++_revision;
        _browse?.Cancel();
        using var request = new CancellationTokenSource();
        _browse = request;
        _current = null; Accept.IsEnabled = false; Storage.Text = "";
        _children = []; ChildrenList.ItemsSource = null; Address.Text = path; Search.Clear();
        Info.Text = "正在读取目录…";
        try
        {
            var snapshot = await Task.Run(() =>
            {
                var full = PhotographyFolders.Existing(path);
                var entries = Directory.EnumerateDirectories(full, "*", new EnumerationOptions { IgnoreInaccessible = false, AttributesToSkip = FileAttributes.Hidden | FileAttributes.System | FileAttributes.ReparsePoint })
                    .Select(child => { request.Token.ThrowIfCancellationRequested(); return Path.GetFileName(child); }).Order(StringComparer.CurrentCultureIgnoreCase).ToArray();
                var free = "容量未知";
                try { free = $"可用 {new DriveInfo(Path.GetPathRoot(full)!).AvailableFreeSpace / 1073741824d:N1} GiB"; }
                catch (Exception ex) when (Recoverable(ex)) { }
                return (full, entries, free, writable: CanAddFile(full));
            }, request.Token);
            if (_closed || revision != _revision || Address.Text != path) return;
            _current = snapshot.full; Address.Text = _current; _children = snapshot.entries; ApplyFilter();
            Info.Text = $"{snapshot.entries.Length} 个子目录    ·    {snapshot.free}    ·    {(snapshot.writable ? "可添加文件" : "只读或无法确认写入权限")}    ·    素材库分类仅为逻辑集合";
            Storage.Text = "实际位置    " + _current;
            Accept.IsEnabled = !_writing || snapshot.writable;
            UpdateStar();
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested) { }
        catch (Exception ex) when (Recoverable(ex)) { if (!_closed && revision == _revision) Info.Text = ex.Message; }
        finally { if (ReferenceEquals(_browse, request)) _browse = null; }
    }
    private void UpdateStar() => Favorite.Content = (Places.ItemsSource as List<Place>)?.Any(p => p.Group == "收藏位置" && string.Equals(p.Path,_current,StringComparison.OrdinalIgnoreCase)) == true ? "取消收藏" : "收藏";
    private void ApplyFilter() => ChildrenList.ItemsSource = _children.Where(n => n.Contains(Search.Text.Trim(), StringComparison.CurrentCultureIgnoreCase)).ToArray();
    private void Filter(object sender, TextChangedEventArgs e) { if (IsLoaded) ApplyFilter(); }
    private async void ChoosePlace(object sender, SelectionChangedEventArgs e)
    {
        if (Places.SelectedItem is not Place place) return;
        Places.SelectedIndex = -1;
        if (place.Path.Length == 0)
        {
            ++_revision; _browse?.Cancel(); _current = null; Accept.IsEnabled = false;
            _children = []; ChildrenList.ItemsSource = null; Address.Clear(); Storage.Text = "";
            Info.Text = "位置不可用，请先重新连接并核验。"; return;
        }
        await BrowseAsync(place.Path);
    }
    private async void Up(object sender, RoutedEventArgs e) { if (_current is { } path && Path.GetDirectoryName(path) is { } parent) await BrowseAsync(parent); }
    private async void EnterChild(object sender, RoutedEventArgs e) { if (_current is { } path && ChildrenList.SelectedItem is string name) await BrowseAsync(Path.Combine(path,name)); }
    private void ChildKey(object sender, KeyEventArgs e) { if (e.Key == Key.Enter) { e.Handled = true; EnterChild(sender, e); } }
    private async void AddressKey(object sender, KeyEventArgs e) { if (e.Key == Key.Enter) { e.Handled = true; await BrowseAsync(Address.Text.Trim()); } }
    private void NewKey(object sender, KeyEventArgs e) { if (e.Key == Key.Enter) { e.Handled = true; Create(sender,e); } }
    private void Shortcut(object sender, KeyEventArgs e)
    {
        if (TemplatePanel.IsVisible) { if (e.Key == Key.Escape) { e.Handled = true; Back(sender,e); } return; }
        if (e.Key == Key.L && Keyboard.Modifiers == ModifierKeys.Control) { e.Handled = true; Address.Focus(); Address.SelectAll(); }
        if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control) { e.Handled = true; Search.Focus(); }
        if (e.SystemKey == Key.Up && Keyboard.Modifiers == ModifierKeys.Alt) { e.Handled = true; Up(sender,e); }
        if (e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.Control && Accept.IsEnabled) { e.Handled = true; Confirm(sender,e); }
    }
    private async Task<bool> ChangeAsync(Action action)
    {
        if (_closed || _mutating) return false;
        _mutating = true; IsEnabled = false;
        try { await Task.Run(action); return true; }
        catch (Exception ex) when (Recoverable(ex)) { Info.Text = TemplateStatus.Text = ex.Message; return false; }
        finally { _mutating = false; IsEnabled = true; }
    }
    private bool HasCurrent() => _current is not null && _current == Address.Text;
    private async void ToggleFavorite(object sender,RoutedEventArgs e)
    {
        if (!HasCurrent()) return;
        var root = _current!;
        if (await ChangeAsync(() => PhotographyFolders.ToggleFavorite(root))) { await RefreshPlacesAsync(); UpdateStar(); }
    }
    private async void Create(object sender,RoutedEventArgs e)
    {
        if (!HasCurrent() || string.IsNullOrWhiteSpace(NewName.Text)) { Info.Text = "请先进入父目录，再填写子目录名称。"; return; }
        var root = _current!; var name = NewName.Text;
        if (await ChangeAsync(() => PhotographyFolders.CreateChildren(root,[name]))) { NewName.Clear(); await BrowseAsync(Path.Combine(root,name)); NewName.Focus(); }
    }
    private async void Confirm(object sender,RoutedEventArgs e)
    {
        if (TemplatePanel.IsVisible) return;
        if (!HasCurrent()) { await BrowseAsync(Address.Text.Trim()); return; }
        var root = _current!; bool bind = UseForProject.IsChecked == true;
        if (!await ChangeAsync(() =>
        {
            PhotographyFolders.Existing(root);
            if (_writing && !CanAddFile(root)) throw new IOException("目标只读或已经离线。");
            if (bind && _project is Guid id) PhotographyFolders.SetProjectRoot(id, root);
            try { PhotographyFolders.Remember(root); } catch (Exception ex) when (Recoverable(ex)) { /* Preferences are optional. */ }
        })) return;
        SelectedPath = root; DialogResult = true;
    }
    private async void EditTemplate(object sender, RoutedEventArgs e)
    {
        if (!HasCurrent()) { Info.Text = "请先进入项目所在目录。"; return; }
        string[] lines = [];
        if (!await ChangeAsync(() => lines = PhotographyFolders.Load().Template)) return;
        TemplateLines.Text = string.Join(Environment.NewLine, lines); TemplateStatus.Text = _current;
        TemplatePanel.Visibility = Visibility.Visible; TemplateLines.Focus();
    }
    private void Defaults(object sender, RoutedEventArgs e) => TemplateLines.Text = string.Join(Environment.NewLine, PhotographyFolders.DefaultTemplate);
    private void Back(object sender, RoutedEventArgs e) { TemplatePanel.Visibility = Visibility.Collapsed; Address.Focus(); }
    private void SaveTemplate(object sender, RoutedEventArgs e) => Save(false);
    private void ApplyTemplate(object sender, RoutedEventArgs e) => Save(true);
    private async void Save(bool create)
    {
        if (!HasCurrent()) return;
        string[] lines = TemplateLines.Text.Split(["\r\n","\n"], StringSplitOptions.RemoveEmptyEntries);
        var root = _current!;
        if (!await ChangeAsync(() =>
        {
            var template = PhotographyFolders.ValidateTemplate(lines);
            if (create) PhotographyFolders.CreateChildren(root,template);
            PhotographyFolders.SaveTemplate(template);
        })) return;
        TemplatePanel.Visibility = Visibility.Collapsed;
        await BrowseAsync(root);
    }
}
