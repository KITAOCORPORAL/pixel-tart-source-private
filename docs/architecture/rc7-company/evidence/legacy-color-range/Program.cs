using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.Loader;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Xml.Linq;
using RAWSelectionAssistant.Core.Models;
using RAWSelectionAssistant.Core.Services.Projects;
using RAWSelectionAssistant.Core.Utilities;
using RAWSelectionAssistant.Services;
using RAWSelectionAssistant.ViewModels;
using RAWSelectionAssistant.Views;

internal static class RangeProbe
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };
    private const int Width = 480, Height = 320;
    private static readonly byte[] Warm = [171, 88, 61], Blue = [38, 84, 165];

    [STAThread]
    private static int Main(string[] args)
    {
        var product = args[3];
        AssemblyLoadContext.Default.Resolving += (context, name) =>
        {
            var path = Path.Combine(product, name.Name + ".dll");
            return File.Exists(path) ? context.LoadFromAssemblyPath(path) : null;
        };
        return Start(args[0], args[1], args[2]);
    }

    private static int Start(string root, string appXaml, string mode)
    {
        if (!string.Equals(AppDataPaths.Root, Path.Combine(root, "runtime"), StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Run with an isolated product data root.");
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        foreach (var dictionary in XDocument.Load(appXaml).Descendants().Attributes("Source"))
            app.Resources.MergedDictionaries.Add((ResourceDictionary)Application.LoadComponent(
                new Uri("/KitaoPhotoSelector;component/" + dictionary.Value, UriKind.Relative)));
        var code = 1;
        app.Dispatcher.InvokeAsync(async () =>
        {
            try { await Run(root, mode); code = 0; }
            catch (Exception error) { File.WriteAllText(Path.Combine(root, mode + "-error.log"), error.ToString()); }
            finally { app.Shutdown(); }
        });
        app.Run();
        return code;
    }

    private static async Task Run(string root, string mode)
    {
        var input = Path.Combine(root, "two-colors.png");
        var session = Path.Combine(root, "legacy.ptstudio.json");
        if (mode == "edit") CreatePhoto(input);
        using var workspace = new ReferenceColorWorkspaceViewModel(new Dialogs(input, session));
        var page = new PhotoGradePageView { DataContext = workspace };
        var window = new Window { Content = page, Width = 1550, Height = 920, ShowInTaskbar = false, ShowActivated = false };
        window.Show();
        try
        {
            await Idle();
            var viewport = (ColorStudioImageViewport)page.FindName("PhotoViewport");
            var origin = (Button)page.FindName("PhotoExport");
            var editor = workspace.Editor;
            Task Settled() => Until(() => !workspace.IsLoading && editor.IsSettled && viewport.Matched != null &&
                ReferenceEquals(viewport.Matched, editor.MatchedImage), () => workspace.StatusText + " / " + editor.StatusText);
            var fingerprint = new
            {
                main = Digest(typeof(PhotoGradePageView).Assembly.Location),
                core = Digest(typeof(ColorAdjustmentStack).Assembly.Location),
                input = Digest(input)
            };
            if (mode == "reopen")
            {
                using var previous = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "edit.json")));
                var expected = previous.RootElement;
                await MenuItem(origin, "打开项目…");
                await Until(() => workspace.ActiveTarget?.Path == input && workspace.SessionPath == session, () => workspace.StatusText);
                await Settled();
                var range = editor.AdjustmentNodes.Single(node => node.Type == ColorStudioNodeType.ColorRange);
                var frame = Observe(viewport.Matched!);
                Require(Environment.ProcessId != expected.GetProperty("pid").GetInt32(), "reopen in a separate process");
                Require(workspace.ActiveTarget!.ActiveEditVersionId == expected.GetProperty("variant").GetGuid(), "variant after reopen");
                Require(JsonSerializer.Serialize(range) == expected.GetProperty("range").GetString(), "sample and all recipe values after reopen");
                Require(frame.Hash == expected.GetProperty("final").GetProperty("Hash").GetString(), "all preview RGB codes after reopen");
                Require(frame.Hash == RenderFromCore(editor).Hash, "reopened preview equals Core source render");
                Save(root, mode, new { pid = Environment.ProcessId, fingerprint, frame, version = editor.AdjustmentStack.ProcessingVersion, exact = true });
                return;
            }
            Require(mode == "edit", "known test phase");
            await MenuItem(origin, "导入照片…");
            await Until(() => workspace.ActiveTarget?.Path == input && !workspace.IsLoading, () => workspace.StatusText);
            var previousVariant = workspace.ActiveTarget!.ActiveEditVersionId;
            await Press(Find<Button>(page).Single(button => button.IsVisible && Equals(button.Content, "＋ F2")));
            await Until(() => workspace.ActiveTarget.ActiveEditVersionId != previousVariant && !editor.ReadOnlyTarget, () => editor.StatusText);
            await Press((Button)page.FindName("R53ProMode"));
            var toolbar = (Grid)page.FindName("R54GraphToolbar");
            await Press(Find<Button>(toolbar).Single(button => Equals(button.Content, "适应")));
            var library = Find<Button>(toolbar).Single(button => Equals(button.Content, "＋ 节点库"));
            await Press(library);
            var menu = Menu(library);
            var libraryPanel = (StackPanel)menu.Items.OfType<MenuItem>().Single().Header;
            await Press(Find<Button>(libraryPanel).Single(button => Equals(button.Content, "取样颜色编辑（旧版）")));
            Require(editor.SelectedAdjustmentNode?.Type == ColorStudioNodeType.ColorRange &&
                editor.AdjustmentStack.ProcessingVersion == 2, "legacy PV2 ColorRange selected");
            var panel = Find<Expander>(page).Single(control => Equals(control.Tag, "AdjustmentScroll.ColorRange"));
            editor.ViewMode = "仿色结果";
            await Settled();
            var baseline = Observe(viewport.Matched!);
            Require(baseline.Target.SequenceEqual(Warm.Select(value => (int)value)) &&
                baseline.Control.SequenceEqual(Blue.Select(value => (int)value)), "source patches shown exactly before editing");
            await Press(Find<Button>(panel).Single(button => Equals(button.Content, "取样")));
            Require(editor.IsSampling, "sample button armed");
            // The non-input desktop supplies a viewport point to the page's existing point handler.
            var image = viewport.State.ImageRect(new Rect(viewport.RenderSize));
            var point = new Point(image.Left + image.Width / 4, image.Top + image.Height / 2);
            var sample = typeof(PhotoGradePageView).GetMethod("SampleR54ColorAsync", BindingFlags.Instance | BindingFlags.NonPublic)!;
            await (Task)sample.Invoke(page, [point])!;
            var rangeId = editor.SelectedAdjustmentNode!.Id;
            var sampled = editor.SelectedAdjustmentNode.Samples.Single();
            Require(!editor.IsSampling && new byte[] { sampled.R, sampled.G, sampled.B }.SequenceEqual(Warm), "mapped sample and ordinary sampling released");
            await Settled();
            Require(Observe(viewport.Matched!).Hash == baseline.Hash, "sample alone leaves output intact");
            var gestures = new List<object>();
            Frame? beforeLast = null;
            foreach (var (label, key, values) in new (string, string, double[])[]
            {
                ("色相", "hue", [12, 25, 39, 51, 30]),
                ("饱和度", "saturation", [-9, -17, -29, -41, -52]),
                ("明度", "lightness", [6, 12, 20, 28, 36])
            })
            {
                var slider = Find<Slider>(panel).Single(control => AutomationProperties.GetName(control) == "颜色编辑" + label);
                slider.BringIntoView();
                slider.ApplyTemplate();
                await Idle();
                Require(slider.IsVisible && slider.IsEnabled, "editable WPF slider " + label);
                var thumb = Find<Thumb>(slider).Single();
                var control = (IRangeValueProvider)new SliderAutomationPeer(slider).GetPattern(PatternInterface.RangeValue)!;
                var before = Observe(viewport.Matched!);
                var published = 0;
                var watch = Stopwatch.StartNew();
                void OnFrame(object? sender, System.ComponentModel.PropertyChangedEventArgs change)
                {
                    if (change.PropertyName == nameof(editor.MatchedImage)) published++;
                }
                editor.PropertyChanged += OnFrame;
                thumb.RaiseEvent(new DragStartedEventArgs(0, 0) { RoutedEvent = Thumb.DragStartedEvent });
                for (var index = 0; index < values.Length; index++)
                {
                    if (key == "lightness" && index == values.Length - 1)
                    {
                        await Settled();
                        beforeLast = Observe(viewport.Matched!);
                    }
                    control.SetValue(values[index]);
                    await Idle();
                    Require(editor.SelectedAdjustmentNode?.Id == rangeId && editor.SelectedAdjustmentNode.NumericParameters[key] == values[index], "slider binding and selection " + key);
                    if (index < values.Length - 1) await Task.Delay(55);
                }
                var publishedAtRelease = published;
                var release = watch.Elapsed.TotalMilliseconds;
                thumb.RaiseEvent(new DragCompletedEventArgs(0, 0, false) { RoutedEvent = Thumb.DragCompletedEvent });
                await Settled();
                var releaseMs = watch.Elapsed.TotalMilliseconds - release;
                editor.PropertyChanged -= OnFrame;
                var frame = Observe(viewport.Matched!);
                Require(frame.Hash != before.Hash && !frame.Target.SequenceEqual(before.Target), "selected patch changed for " + key);
                Require(frame.Control.SequenceEqual(baseline.Control), "control patch untouched for " + key);
                Require(frame.Hash == RenderFromCore(editor).Hash, "latest full preview matches Core for " + key);
                gestures.Add(new { key, values, publishedAtRelease, published, releaseMs, frame });
            }
            var final = Observe(viewport.Matched!);
            Require(beforeLast is not null && final.Hash != beforeLast.Hash, "last lightness value changes pixel codes");
            await Press((Button)page.FindName("PhotoUndo"));
            await Until(() => editor.RangeLightness == 28, () => "Undo last value: " + editor.RangeLightness);
            await Settled();
            Require(Observe(viewport.Matched!).Hash == beforeLast!.Hash, "undo restores previous lightness pixels");
            await Press((Button)page.FindName("PhotoRedo"));
            await Until(() => editor.RangeLightness == 36, () => "Redo last value: " + editor.RangeLightness);
            await Settled();
            Require(Observe(viewport.Matched!).Hash == final.Hash, "redo restores final pixels");
            await Task.Delay(300);
            await Settled();
            Require(Observe(viewport.Matched!).Hash == final.Hash, "older render did not overwrite redo");
            await MenuItem(origin, "保存项目 / 重试保存");
            await Until(() => workspace.SessionPath == session && File.Exists(session), () => workspace.StatusText);
            Save(root, mode, new
            {
                pid = Environment.ProcessId, fingerprint, baseline, sampled, gestures, final,
                version = editor.AdjustmentStack.ProcessingVersion, editor.AdjustmentStack.WorkingSpace,
                variant = workspace.ActiveTarget.ActiveEditVersionId,
                range = JsonSerializer.Serialize(editor.SelectedAdjustmentNode), undoRedoExact = true,
                stableAfterRedo = true
            });
        }
        finally
        {
            window.Close();
            page.DataContext = null;
        }
    }

    private static Frame RenderFromCore(TetherReferenceModeViewModel editor) =>
        Observe(ColorStudioBitmapRenderer.Render(editor.SourceImage!, editor.AdjustmentStack, editor.SelectedLook));

    private sealed record Frame(string Hash, int[] Target, int[] Control);

    private static Frame Observe(BitmapSource image)
    {
        var rgb = new FormatConvertedBitmap(image, PixelFormats.Rgb24, null, 0);
        Require(rgb.PixelWidth == Width && rgb.PixelHeight == Height, "full synthetic preview geometry");
        var codes = new byte[Width * Height * 3];
        rgb.CopyPixels(codes, Width * 3, 0);
        int[] Pixel(int x) => codes.AsSpan((Height / 2 * Width + x) * 3, 3).ToArray().Select(code => (int)code).ToArray();
        return new(Convert.ToHexString(SHA256.HashData(codes)), Pixel(Width / 4), Pixel(Width * 3 / 4));
    }

    private static void CreatePhoto(string path)
    {
        var pixels = new byte[Width * Height * 3];
        for (var y = 0; y < Height; y++)
            for (var x = 0; x < Width; x++)
                (x < Width / 2 ? Warm : Blue).CopyTo(pixels, (y * Width + x) * 3);
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(BitmapSource.Create(Width, Height, 96, 96, PixelFormats.Rgb24, null, pixels, Width * 3)));
        using var output = File.Create(path);
        png.Save(output);
    }

    private static IEnumerable<T> Find<T>(DependencyObject root) where T : DependencyObject
    {
        if (root is T match) yield return match;
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            foreach (var child in Find<T>(VisualTreeHelper.GetChild(root, i))) yield return child;
    }

    private static ContextMenu Menu(FrameworkElement owner) => PresentationSource.CurrentSources.OfType<HwndSource>()
        .Where(source => source.Dispatcher == owner.Dispatcher && !source.IsDisposed && source.RootVisual != null)
        .SelectMany(source => Find<ContextMenu>(source.RootVisual))
        .Where(menu => menu.IsOpen && ReferenceEquals(menu.PlacementTarget, owner))
        .OrderByDescending(menu => menu.Items.Count).First();

    private static async Task MenuItem(Button owner, string title)
    {
        await Press(owner);
        var menu = Menu(owner);
        var item = menu.Items.OfType<MenuItem>().Single(candidate => Equals(candidate.Header, title));
        Require(item.IsEnabled, title);
        ((IInvokeProvider)new MenuItemAutomationPeer(item).GetPattern(PatternInterface.Invoke)!).Invoke();
        await Idle();
        menu.IsOpen = false;
    }

    private static async Task Press(Button button)
    {
        Require(button.IsVisible && button.IsEnabled, "available control " + button.Content + " / " + button.ToolTip);
        ((IInvokeProvider)new ButtonAutomationPeer(button).GetPattern(PatternInterface.Invoke)!).Invoke();
        await Idle();
    }

    private static async Task Idle() => await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);

    private static async Task Until(Func<bool> ready, Func<string> detail)
    {
        var watch = Stopwatch.StartNew();
        while (!ready() && watch.Elapsed < TimeSpan.FromSeconds(15)) await Task.Delay(15);
        Require(ready(), detail());
    }

    private static string Digest(string path)
    {
        using var input = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(input)).ToLowerInvariant();
    }

    private static void Save(string root, string mode, object value) =>
        File.WriteAllText(Path.Combine(root, mode + ".json"), JsonSerializer.Serialize(value, Json));

    private static void Require(bool condition, string detail)
    {
        if (!condition) throw new InvalidOperationException(detail);
    }

    private sealed class Dialogs(string input, string session) : IDialogService
    {
        public IReadOnlyList<string> ChooseFiles(string title, string filter, bool multiselect) => [filter.Contains("*.ptstudio.json") ? session : input];
        public string? ChooseFolder(string title, string? initialDirectory = null) => null;
        public string? ChooseSaveFile(string title, string filter, string defaultExtension, string? suggestedFileName = null) => session;
        public IReadOnlyList<string>? ManageQuickTools(IReadOnlyList<string> ids) => ids;
        public void ShowInfo(string message) { }
        public void ShowError(string message) => throw new InvalidOperationException(message);
        public bool Confirm(string message, string title) => false;
        public HelpAction ShowHelp() => HelpAction.None;
        public void ShowFeedback() { }
        public RawFileEntry? ChooseRawCandidate(IReadOnlyList<RawFileEntry> candidates) => null;
        public bool ShowMediaDetails(MediaSelectionItem item, bool showAdvancedDetails) => false;
        public void RevealFile(string path) { }
    }
}
