using System.Diagnostics;
using System.IO;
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
        FrameworkElement? observedCurve=null; bool curvePrepared=false; long pointGeneration=0; string? priorPoints=null;
        Task? previousFrameCards = null;
        bool previousFrameCardsCompleted = false;
        long latestDrawTicks=0;int latestDrawWidth=0,latestDrawHeight=0;
        var journal = new StreamWriter(Path.Combine(directory, "drawing.jsonl")) { AutoFlush = true };
        void Write(string kind, object data, long? ticks = null) =>
            journal.WriteLine(JsonSerializer.Serialize(new { kind, ticks = ticks ?? Stopwatch.GetTimestamp(), data }));

        Write("observer", new { pid = Environment.ProcessId, frequency = Stopwatch.Frequency });
        // A reader may still hold the previous snapshot when Windows tries to replace it.
        // Leave the last complete file in place, then publish fresh state on the next tick.
        var denied = new Dictionary<string, int>();
        bool Publish(string file, string json)
        {
            var temp = file + ".tmp";
            File.WriteAllText(temp, json);
            try
            {
                File.Move(temp, file, true);
                denied.Remove(file);
                return true;
            }
            catch (UnauthorizedAccessException) when (File.Exists(file) && denied.GetValueOrDefault(file) < 10)
            {
                denied[file] = denied.GetValueOrDefault(file) + 1;
                Write("replace-retry", new { name = Path.GetFileName(file), attempt = denied[file] });
                return false;
            }
        }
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
                        slider.ValueChanged += (_, e) => Write("value", new { previous = e.OldValue, value = e.NewValue });
                        slider.AddHandler(UIElement.PreviewMouseDownEvent, new MouseButtonEventHandler((_, e) =>
                            Write("mouse-down", new { button = e.ChangedButton.ToString(), value = slider.Value })), true);
                        slider.AddHandler(UIElement.PreviewMouseUpEvent, new MouseButtonEventHandler((_, e) =>
                            Write("mouse-up", new { button = e.ChangedButton.ToString(), value = slider.Value })), true);
                        slider.AddHandler(Thumb.DragStartedEvent, new DragStartedEventHandler((_, _) =>
                            Write("drag-start", new { value = slider.Value })), true);
                        slider.AddHandler(Thumb.DragCompletedEvent, new DragCompletedEventHandler((_, e) =>
                            Write("drag-end", new { value = slider.Value, e.Canceled })), true);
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
                    previousImage = new(image);latestDrawTicks=observed;latestDrawWidth=image.PixelWidth;latestDrawHeight=image.PixelHeight;
                    var target = Property(model, "ActiveTarget");
                    Write("draw", new
                    {
                        width = image.PixelWidth, height = image.PixelHeight, rgb = Colors(image),
                        target = Property(target, "Path"), mode = Property(view, "Mode"), state, value = slider?.Value,
                        matched = ReferenceEquals(image, Property(view, "Matched")),
                        imageRect = new[] { drawing.Rect.Left, drawing.Rect.Top, drawing.Rect.Width, drawing.Rect.Height }
                    }, observed);
                }

                var curve = Find<FrameworkElement>(window, e => e.IsVisible && e.GetType().Name == "CurveSurface");
                if (curve is not null && PresentationSource.FromVisual(window) is HwndSource curveSource)
                {
                    if (!ReferenceEquals(observedCurve,curve))
                    {
                        observedCurve=curve;
                        var page=Find<FrameworkElement>(window,x=>x.GetType().Name=="PhotoGradePageView");
                        var scroll=page?.FindName("AdjustmentScroll") as ScrollViewer;
                        var flags2=System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
                        void Layout(string change)
                        {
                            var selection=Property(editor,"SelectedAdjustmentNode");
                            Write("curve-layout",new{change, tab=page?.GetType().GetField("r53ParameterTab",flags2)?.GetValue(page),
                                node=Property(selection,"Type")?.ToString(), curve.IsVisible, curve.IsMouseCaptured,
                                offset=scroll?.VerticalOffset, extent=scroll?.ExtentHeight, width=scroll?.ViewportWidth});
                        }
                        if(scroll!=null) scroll.ScrollChanged+=(_,e)=>{if(e.OriginalSource==scroll) Layout("scroll");};
                        curve.IsVisibleChanged+=(_,_)=>Layout("visibility");
                        if(editor is System.ComponentModel.INotifyPropertyChanged changes)
                            changes.PropertyChanged+=(_,e)=>{if(e.PropertyName is "SelectedAdjustmentNode" or "AdjustmentStack") Layout(e.PropertyName);};
                        Layout("start");
                        void Pointer(object sender,MouseEventArgs e)
                        {
                            var c=(FrameworkElement)sender;
                            var p=e.GetPosition(c); var screen=c.PointToScreen(p);
                            Write("curve-pointer", new { action=e.RoutedEvent.Name, p.X,p.Y,screenX=screen.X,screenY=screen.Y,
                                c.ActualWidth,c.ActualHeight,c.IsMouseCaptured,pressed=e.LeftButton==MouseButtonState.Pressed });
                        }
                        curve.AddHandler(Mouse.PreviewMouseDownEvent,new MouseButtonEventHandler(Pointer),true);
                        curve.AddHandler(Mouse.PreviewMouseUpEvent,new MouseButtonEventHandler(Pointer),true);
                        curve.AddHandler(Mouse.PreviewMouseMoveEvent,new MouseEventHandler(Pointer),true);
                        curve.AddHandler(Mouse.LostMouseCaptureEvent,new MouseEventHandler(Pointer),true);
                    }
                    if(File.Exists(Path.Combine(directory,"curve-prepare.request")) && !curvePrepared){curve.BringIntoView();curve.Focus();curvePrepared=true;return;}
                    var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
                    var plot = (Rect)curve.GetType().GetProperty("Plot", flags)!.GetValue(curve)!;
                    var top = curve.PointToScreen(plot.TopLeft); var bottom = curve.PointToScreen(plot.BottomRight);
                    var points = curve.GetType().GetProperty("Points", flags)!.GetValue(curve);
                    var pointJson=JsonSerializer.Serialize(points);if(pointJson!=priorPoints){priorPoints=pointJson;pointGeneration++;}
                    var middle=curve.TranslatePoint(new Point(plot.Left+plot.Width*.5,plot.Top+plot.Height*.5),window);
                    var hit=window.InputHitTest(middle) as DependencyObject;
                    bool belongs=hit is not null && (ReferenceEquals(hit,curve)||curve.IsAncestorOf(hit));
                    var json = JsonSerializer.Serialize(new { left=top.X,top=top.Y,right=bottom.X,bottom=bottom.Y,hwnd=curveSource.Handle.ToInt64(),points,settled,ticks=Stopwatch.GetTimestamp(),generation=pointGeneration,lastDrawTicks=latestDrawTicks,lastDrawWidth=latestDrawWidth,lastDrawHeight=latestDrawHeight,isVisible=curve.IsVisible,descendant=window.IsAncestorOf(curve),hit=hit?.GetType().Name,hitMatches=belongs,prepared=curvePrepared });
                    Publish(Path.Combine(directory,"curve.json"), json);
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
                            Write("native-button", new { message, point = new[] { point.X, point.Y }, hit = hit?.GetType().Name, hitName = hit?.Name });
                        }
                        return 0;
                    });
                }
                var anchor = thumb.PointToScreen(new Point(thumb.ActualWidth / 2, thumb.ActualHeight / 2));
                var left = slider.PointToScreen(new Point(0, 0));
                var right = slider.PointToScreen(new Point(slider.ActualWidth, slider.ActualHeight));
                var next = JsonSerializer.Serialize(new
                {
                    x = anchor.X, y = anchor.Y, left = left.X, right = right.X, top = left.Y, bottom = right.Y,
                    hwnd = source.Handle.ToInt64(), value = slider.Value, minimum = slider.Minimum, maximum = slider.Maximum,
                    settled, captured = slider.IsMouseCaptureWithin
                });
                if (next == publishedAnchor) return;
                if (Publish(Path.Combine(directory, "thumb.json"), next)) publishedAnchor = next;
            }
            catch (IOException) { }
            catch (Exception error) { Write("error", new { error = error.ToString() }); timer.Stop(); }
        };
        timer.Start();
    }
}
