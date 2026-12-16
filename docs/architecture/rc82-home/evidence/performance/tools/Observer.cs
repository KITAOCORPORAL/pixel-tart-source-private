using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

public static class StartupHook
{
    private static string ExposureId => Environment.GetEnvironmentVariable("GUANGJING_INTERACTION_SLIDER") ?? "CompactStudioSlider-BasicTone-exposure";

    public static void Initialize()
    {
        if (Environment.GetEnvironmentVariable("KITAO_EXPOSURE_OBSERVATION") is not { Length: > 0 } directory) return;
        new Thread(() =>
        {
            while (Application.Current is null) Thread.Sleep(20);
            Application.Current.Dispatcher.BeginInvoke(DispatcherPriority.Background, () => Observe(directory));
        }) { IsBackground = true }.Start();
    }

    private static T? Find<T>(DependencyObject? element, Predicate<T> match) where T : DependencyObject
    {
        if (element is null) return null;
        if (element is T typed && match(typed)) return typed;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(element); i++)
            if (Find(VisualTreeHelper.GetChild(element, i), match) is { } child) return child;
        return null;
    }

    private static ImageDrawing? FindImage(Drawing? drawing)
    {
        if (drawing is ImageDrawing { ImageSource: BitmapSource } image) return image;
        if (drawing is DrawingGroup group)
            foreach (var child in group.Children)
                if (FindImage(child) is { } found) return found;
        return null;
    }

    private static object? Property(object? target, string name) => target?.GetType().GetProperty(name)?.GetValue(target);

    private static T? Ancestor<T>(DependencyObject? element) where T : DependencyObject
    {
        while (element is Visual or System.Windows.Media.Media3D.Visual3D)
        {
            if (element is T match) return match;
            element = VisualTreeHelper.GetParent(element);
        }
        return null;
    }

    private static string PixelHash(BitmapSource image)
    {
        var rgb = new FormatConvertedBitmap(image, PixelFormats.Rgb24, null, 0);
        var stride = checked(3 * rgb.PixelWidth);
        var bytes = new byte[checked(stride * rgb.PixelHeight)];
        rgb.CopyPixels(bytes, stride, 0);
        return Convert.ToHexString(SHA256.HashData(bytes));
    }

    private static int[] Colors(BitmapSource image)
    {
        double[][] points = [[.2, .22], [.38, .4], [.47, .54], [.63, .68], [.78, .81]];
        return points.SelectMany(p =>
        {
            var sample = new CroppedBitmap(image, new Int32Rect((int)(image.PixelWidth * p[0]), (int)(image.PixelHeight * p[1]), 1, 1));
            var rgb = new FormatConvertedBitmap(sample, PixelFormats.Rgb24, null, 0);
            var bytes = new byte[3];
            rgb.CopyPixels(bytes, 3, 0);
            return bytes.Select(b => (int)b);
        }).ToArray();
    }

    private static void Observe(string directory)
    {
        FrameworkElement? view = null;
        Slider? slider = null;
        WeakReference<BitmapSource>? previousImage = null;
        object? previousState = null;
        bool? previousSettled = null;
        string? publishedAnchor = null;
        var hooked = false;
        Task? previousFrameCards = null;
        bool previousFrameCardsCompleted = false;
        var strict = Environment.GetEnvironmentVariable("GUANGJING_INTERACTION_STRICT") == "1";
        string? snapshotId = null;
        var enhanced = Environment.GetEnvironmentVariable("GUANGJING_FRAME_EVIDENCE") == "1";
        var journal = new StreamWriter(Path.Combine(directory, "drawing.jsonl")) { AutoFlush = true };
        void Write(string kind, object data, long? ticks = null) =>
            journal.WriteLine(JsonSerializer.Serialize(new { kind, ticks = ticks ?? Stopwatch.GetTimestamp(), data }));

        Write("observer", new { pid = Environment.ProcessId, frequency = Stopwatch.Frequency });
        var timer = new DispatcherTimer(DispatcherPriority.ContextIdle) { Interval = TimeSpan.FromMilliseconds(12) };
        timer.Tick += (_, _) =>
        {
            try
            {
                var window = Application.Current.MainWindow;
                if (window is null) return;
                view = view is { IsVisible: true } ? view : Find<FrameworkElement>(window, e => e.IsVisible && e.Name == "PhotoViewport");
                if (view is null) return;
                if (slider is not { IsVisible: true })
                {
                    slider = Find<Slider>(window, s => s.IsVisible && AutomationProperties.GetAutomationId(s) == ExposureId);
                    if (slider is not null)
                    {
                        var observedSlider = slider;
                        slider.ValueChanged += (sender, e) =>
                        {
                            if (ReferenceEquals(sender, slider)) Write("value", new { previous = e.OldValue, value = e.NewValue });
                        };
                        slider.AddHandler(UIElement.PreviewMouseDownEvent, new MouseButtonEventHandler((_, e) =>
                            Write("mouse-down", new { button = e.ChangedButton.ToString(), value = observedSlider.Value })), true);
                        slider.AddHandler(UIElement.PreviewMouseUpEvent, new MouseButtonEventHandler((_, e) =>
                            Write("mouse-up", new { button = e.ChangedButton.ToString(), value = observedSlider.Value })), true);
                        slider.AddHandler(Thumb.DragStartedEvent, new DragStartedEventHandler((_, _) =>
                            Write("drag-start", new { value = observedSlider.Value })), true);
                        slider.AddHandler(Thumb.DragCompletedEvent, new DragCompletedEventHandler((_, e) =>
                            Write("drag-end", new { value = observedSlider.Value, e.Canceled })), true);
                    }
                }

                var model = view.DataContext;
                var editor = Property(model, "Editor");
                if (model?.GetType().GetProperty("FramePhotoPreviewWork", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)?.GetValue(model) is Task frameCards
                    && (!ReferenceEquals(previousFrameCards, frameCards) || previousFrameCardsCompleted != frameCards.IsCompleted))
                {
                    previousFrameCards = frameCards;
                    previousFrameCardsCompleted = frameCards.IsCompleted;
                    Write("frame-cards", new { task = frameCards.Id, completed = frameCards.IsCompleted, value = slider?.Value,
                        results = Property(Property(model, "FramePhotoPreviews"), "Count") });
                }
                var state = Property(editor, "State")?.ToString();
                var settled = Property(editor, "IsSettled") as bool?;
                if (!Equals(previousState, state) || previousSettled != settled)
                {
                    previousState = state;
                    previousSettled = settled;
                    Write("state", new { state, settled, value = slider?.Value });
                }
                if (FindImage(VisualTreeHelper.GetDrawing(view)) is { ImageSource: BitmapSource image } drawing
                    && (previousImage is null || !previousImage.TryGetTarget(out var prior) || !ReferenceEquals(prior, image)))
                {
                    var observed = Stopwatch.GetTimestamp();
                    previousImage = new(image);
                    var target = Property(model, "ActiveTarget");
                    var probeClock = Stopwatch.StartNew();
                    var fullHash = enhanced ? PixelHash(image) : null;
                    var probeMs = probeClock.Elapsed.TotalMilliseconds;
                    Write("draw", new
                    {
                        width = image.PixelWidth, height = image.PixelHeight, rgb = Colors(image),
                        target = Property(target, "Path"), mode = Property(view, "Mode"), state, value = slider?.Value,
                        matched = ReferenceEquals(image, Property(view, "Matched")),
                        imageRect = new[] { drawing.Rect.Left, drawing.Rect.Top, drawing.Rect.Width, drawing.Rect.Height },
                        evidence = enhanced ? editor?.GetType().GetMethod("FrameEvidenceFor")?.Invoke(editor, new object[]{image}) : null,
                        pixelHash = fullHash, probeReadMs = enhanced ? (double?)probeMs : null
                    }, observed);
                }

                if (slider?.Template?.FindName("PART_Track", slider) is not Track { Thumb: { } thumb }
                    || !thumb.IsVisible || thumb.ActualWidth <= 0 || thumb.ActualHeight <= 0
                    || PresentationSource.FromVisual(window) is not HwndSource source) return;
                if (!hooked)
                {
                    hooked = true;
                    source.AddHook((nint w, int message, nint wp, nint lp, ref bool handled) =>
                    {
                        if (message is 0x201 or 0x202)
                        {
                            var point = source.CompositionTarget.TransformFromDevice.Transform(new Point((short)(lp & 0xFFFF), (short)((lp >> 16) & 0xFFFF)));
                            var hit = window.InputHitTest(point) as FrameworkElement;
                            var hitThumb = Ancestor<Thumb>(hit);
                            Write("native-button", new { message, point = new[] { point.X, point.Y }, hit = hit?.GetType().Name, hitName = hit?.Name,
                                onExpectedThumb = hitThumb is not null && ReferenceEquals(Ancestor<Slider>(hitThumb), slider) });
                        }
                        return 0;
                    });
                }
                var anchor = thumb.PointToScreen(new Point(thumb.ActualWidth / 2, thumb.ActualHeight / 2));
                var left = slider.PointToScreen(new Point(0, 0));
                var right = slider.PointToScreen(new Point(slider.ActualWidth, slider.ActualHeight));
                var local = window.PointFromScreen(new Point(Math.Round(anchor.X), Math.Round(anchor.Y)));
                var onExpectedThumb = ReferenceEquals(Ancestor<Thumb>(window.InputHitTest(local) as DependencyObject), thumb);
                var scroll = Ancestor<ScrollViewer>(slider);
                var viewport = scroll?.Template?.FindName("PART_ScrollContentPresenter", scroll) as FrameworkElement;
                var scrollTop = viewport?.PointToScreen(new Point()).Y;
                var scrollBottom = viewport?.PointToScreen(new Point(0, viewport.ActualHeight)).Y;
                var scrollableHeight = scroll is { ViewportHeight: > 0 } && viewport is not null
                    ? scroll.ScrollableHeight * (scrollBottom - scrollTop) / scroll.ViewportHeight : null;
                var next = JsonSerializer.Serialize(new
                {
                    x = anchor.X, y = anchor.Y, left = left.X, right = right.X, top = left.Y, bottom = right.Y,
                    hwnd = source.Handle.ToInt64(), value = slider.Value, minimum = slider.Minimum, maximum = slider.Maximum,
                    settled, captured = slider.IsMouseCaptureWithin, onExpectedThumb, scrollTop, scrollBottom, scrollableHeight
                });
                if (next != publishedAnchor)
                {
                    WriteAtomic("thumb.json", next);
                    publishedAnchor = next;
                }
                var requestFile = Path.Combine(directory, "frame-request.txt");
                if (strict && settled == true && File.Exists(requestFile)
                    && FindImage(VisualTreeHelper.GetDrawing(view)) is { ImageSource: BitmapSource frame })
                {
                    string requested;
                    using (var request = new FileStream(requestFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    using (var reader = new StreamReader(request)) requested = reader.ReadToEnd();
                    if (requested.Length == 0 || requested == snapshotId) return;
                    var target = Property(model, "ActiveTarget");
                    WriteAtomic("settled-frame.json", JsonSerializer.Serialize(new
                    {
                        id = requested, width = frame.PixelWidth, height = frame.PixelHeight, pixelHash = PixelHash(frame),
                        value = slider.Value, target = Property(target, "Id"), variant = Property(target, "ActiveEditVersionId"),
                        matched = ReferenceEquals(frame, Property(view, "Matched"))
                    }));
                    snapshotId = requested;
                }
            }
            catch (IOException) { }
            catch (Exception error) { Write("error", new { error = error.ToString() }); timer.Stop(); }
        };
        timer.Start();

        void WriteAtomic(string name, string json)
        {
            var file = Path.Combine(directory, name);
            File.WriteAllText(file + ".tmp", json);
            File.Move(file + ".tmp", file, true);
        }
    }
}
