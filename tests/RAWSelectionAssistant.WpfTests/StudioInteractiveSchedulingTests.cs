using System.Windows.Media;
using System.Windows.Media.Imaging;
using RAWSelectionAssistant.Core.Services.Projects;
using RAWSelectionAssistant.ViewModels;
using static RAWSelectionAssistant.WpfTests.RuntimeCorrectionWpfTests;

namespace RAWSelectionAssistant.WpfTests;

[TestClass]
public sealed class StudioInteractiveSchedulingTests
{
    private static Task<(RAWSelectionAssistant.Core.Services.Color.HighBitDepthImageBuffer? Raw, BitmapSource? Image)> Prepare(
        TetherReferenceModeViewModel editor, BitmapSource? source, RAWSelectionAssistant.Core.Services.Color.HighBitDepthImageBuffer? raw = null) =>
        (Task<(RAWSelectionAssistant.Core.Services.Color.HighBitDepthImageBuffer?, BitmapSource?)>)typeof(TetherReferenceModeViewModel)
            .GetMethod("PrepareInteractiveSourceAsync", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
            .Invoke(editor, [source, raw, CancellationToken.None])!;

    private static object[] CacheEntries(TetherReferenceModeViewModel editor) =>
        ((System.Collections.IEnumerable)typeof(TetherReferenceModeViewModel)
            .GetField("_interactiveSources", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
            .GetValue(editor)!).Cast<object>().ToArray();

    private static BitmapSource Source(int width, int height)
    {
        var values = Enumerable.Range(0, width * height * 4).Select(i => (byte)(i % 251)).ToArray();
        var image = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, values, width * 4);
        image.Freeze(); return image;
    }

    private static byte[] PixelBytes(BitmapSource image)
    {
        var stride = (image.PixelWidth * image.Format.BitsPerPixel + 7) / 8;
        var pixels = new byte[stride * image.PixelHeight]; image.CopyPixels(pixels, stride, 0); return pixels;
    }

    [TestMethod]
    public Task InteractiveCacheWeakKeysAndDetachedProxyKeepExactExistingPixels() => RunSta(async () =>
    {
        using var editor = new TetherReferenceModeViewModel();
        var source = Source(1600, 40);
        var raw = new RAWSelectionAssistant.Core.Services.Color.HighBitDepthImageBuffer(1600, 40,
            Enumerable.Range(0, 1600 * 40 * 3).Select(i => i % 251 / 250f).ToArray(), "16", "sRGB");
        var first = await Prepare(editor, source, raw);
        var same = await Prepare(editor, source, raw);
        Assert.AreSame(first.Image, same.Image); Assert.AreSame(first.Raw, same.Raw);
        Assert.AreEqual(800, first.Image!.PixelWidth);
        Assert.IsNotInstanceOfType<TransformedBitmap>(first.Image, "The cached output must not retain TransformedBitmap.Source.");
        var expected = new TransformedBitmap(source, new ScaleTransform(.5, .5)); expected.Freeze();
        Assert.AreEqual(expected.Format, first.Image.Format);
        CollectionAssert.AreEqual(PixelBytes(expected), PixelBytes(first.Image), "Detachment must preserve exact existing WPF sampling and alpha.");
        var expectedRaw = new RawMatchTiff16ProductPipeline(new RAWSelectionAssistant.Core.Services.RawToJpeg.LibRawDecoder()).PreviewMaster(raw, 800);
        CollectionAssert.AreEqual(expectedRaw.Rgb32.ToArray(), first.Raw!.Rgb32.ToArray());
        var entry = CacheEntries(editor).Single();
        Assert.IsInstanceOfType<WeakReference<BitmapSource>>(entry.GetType().GetField("Source")!.GetValue(entry));
        Assert.IsInstanceOfType<WeakReference<RAWSelectionAssistant.Core.Services.Color.HighBitDepthImageBuffer>>(entry.GetType().GetField("RawSource")!.GetValue(entry));
        Assert.AreEqual(800L * 20 * (12 + 4), (long)entry.GetType().GetProperty("Bytes")!.GetValue(entry)!);
        var replacement = Source(1600, 40);
        var different = await Prepare(editor, replacement, raw);
        Assert.AreNotSame(first.Image, different.Image, "Equal pixels do not substitute for input object identity.");
    });

    [TestMethod]
    public Task SmallSourceAliasesAreWeakAndStillCountAgainstTheBudget() => RunSta(async () =>
    {
        using var editor = new TetherReferenceModeViewModel();
        var source = Source(40, 20);
        var raw = new RAWSelectionAssistant.Core.Services.Color.HighBitDepthImageBuffer(40, 20, new float[40 * 20 * 3]);
        var result = await Prepare(editor, source, raw);
        Assert.AreSame(source, result.Image); Assert.AreSame(raw, result.Raw);
        var entry = CacheEntries(editor).Single();
        Assert.IsNull(entry.GetType().GetField("ownedImage", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(entry));
        Assert.IsNull(entry.GetType().GetField("ownedRaw", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(entry));
        Assert.AreEqual(40L * 20 * (12 + 4), (long)entry.GetType().GetProperty("Bytes")!.GetValue(entry)!);
        // Deterministically retire the weak identity; do not force GC or infer reachability from timing.
        ((WeakReference<BitmapSource>)entry.GetType().GetField("Source")!.GetValue(entry)!).SetTarget(null!);
        await Prepare(editor, null);
        Assert.IsEmpty(CacheEntries(editor), "A source retirement must prune the retained proxy without GC.");
        Assert.HasCount(40 * 20 * 3, raw.Rgb32.ToArray(), "Pruning never disposes a caller-owned source alias.");
    });

    [TestMethod]
    public Task InteractiveCachePrunesRetiredRawKeysAndCoalescesConcurrentInsertions() => RunSta(async () =>
    {
        using var editor = new TetherReferenceModeViewModel();
        var source = Source(1600, 40);
        var raw = new RAWSelectionAssistant.Core.Services.Color.HighBitDepthImageBuffer(1600, 40, new float[1600 * 40 * 3]);
        var requests = Enumerable.Range(0, 8).Select(_ => Prepare(editor, source, raw)).ToArray();
        var results = await Task.WhenAll(requests);
        Assert.HasCount(1, CacheEntries(editor));
        Assert.IsTrue(results.All(x => ReferenceEquals(results[0].Image, x.Image) && ReferenceEquals(results[0].Raw, x.Raw)), "Concurrent waiters share one published cache entry.");
        var entry = CacheEntries(editor).Single();
        ((WeakReference<RAWSelectionAssistant.Core.Services.Color.HighBitDepthImageBuffer>)entry.GetType().GetField("RawSource")!.GetValue(entry)!).SetTarget(null!);
        await Prepare(editor, null);
        Assert.IsEmpty(CacheEntries(editor));
        var retired = Prepare(editor, source, raw);
        typeof(TetherReferenceModeViewModel).GetMethod("ClearInteractiveSources", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(editor, null);
        try { await retired; Assert.Fail("A retired preparation must not repopulate the cache."); } catch (OperationCanceledException) { }
        Assert.IsEmpty(CacheEntries(editor));
    });
    [TestMethod]
    public Task InteractiveCacheRetainedOutputsRespectTwentyFourMiBWithoutDisposingCallers() => RunSta(async () =>
    {
        using var editor = new TetherReferenceModeViewModel();
        var inputs = Enumerable.Range(0, 4).Select(_ => (
            Image: Source(900, 900),
            Raw: new RAWSelectionAssistant.Core.Services.Color.HighBitDepthImageBuffer(900, 900, new float[900 * 900 * 3]))).ToArray();
        foreach (var input in inputs) await Prepare(editor, input.Image, input.Raw);
        var entries = CacheEntries(editor);
        Assert.HasCount(2, entries, "Three 800-square RGBf32+BGRA proxies exceed the unchanged 24MiB budget.");
        var bytes = entries.Sum(entry => (long)entry.GetType().GetProperty("Bytes")!.GetValue(entry)!);
        Assert.IsLessThanOrEqualTo(24L * 1024 * 1024, bytes);
        foreach (var input in inputs) Assert.HasCount(900 * 900 * 3, input.Raw.Rgb32.ToArray(), "Evicting a cache entry does not dispose caller input.");
    });
    [TestMethod]
    public Task NewSourceCommitRejectsAnOlderAsynchronousPreparationWithoutCallerCancellation() => RunSta(async () =>
    {
        using var editor = new TetherReferenceModeViewModel(allowReferenceManagement: true);
        var image = BitmapSource.Create(1200, 100, 96, 96, PixelFormats.Rgb24, null, new byte[1200 * 100 * 3], 3600); image.Freeze();
        var retired = editor.SetSourceAsync(Guid.NewGuid(), image, render: false);
        // A null source commits synchronously while the older worker is preparing its proxy.
        await editor.SetSourceAsync(Guid.NewGuid(), null, render: false);
        try { await retired; Assert.Fail("Superseded source preparation must not overwrite the new source"); }
        catch (OperationCanceledException) { }
        Assert.IsNull(editor.SourceImage);
    });
    [TestMethod]
    [DataRow("WhiteBalance", "temperature")]
    [DataRow("BasicTone", "highlights")]
    [DataRow("BasicTone", "shadows")]
    public Task ActualToolSliderDragPublishesBeforeReleaseAndCreatesOneUndo(string type, string key) => RunSta(async () =>
    {
        RuntimeCorrectionWpfTests.EnsureTestApplication();
        using var editor = new TetherReferenceModeViewModel(allowReferenceManagement: true);
        var image = BitmapSource.Create(1200, 20, 96, 96, PixelFormats.Rgb24, null, Enumerable.Repeat((byte)120, 1200 * 20 * 3).ToArray(), 3600); image.Freeze();
        editor.Enabled = true; await editor.SetSourceAsync(Guid.NewGuid(), image);
        var panel = new RAWSelectionAssistant.Views.StudioToolPanel { CompactRows = true, NodeTypes = type, DataContext = editor };
        System.Windows.DependencyObject? Find(System.Windows.DependencyObject item)
        {
            if (item is System.Windows.Controls.Slider slider && slider.Tag?.ToString() == key) return item;
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(item); i++) if (Find(VisualTreeHelper.GetChild(item, i)) is { } hit) return hit;
            return null;
        }
        panel.Measure(new System.Windows.Size(500, 1000)); panel.Arrange(new System.Windows.Rect(0, 0, 500, 1000)); panel.UpdateLayout();
        var slider = (System.Windows.Controls.Slider)Find(panel)!; Assert.IsNotNull(slider);
        var frames = new List<int>();
        editor.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(editor.MatchedImage) && editor.MatchedImage is { } frame) frames.Add(frame.PixelWidth); };
        slider.RaiseEvent(new System.Windows.Controls.Primitives.DragStartedEventArgs(0, 0) { RoutedEvent = System.Windows.Controls.Primitives.Thumb.DragStartedEvent });
        for (int i = 1; i <= 25; i++) { slider.Value = i; await Task.Delay(20); }
        Assert.IsGreaterThan(1, frames.Count, "The actual tool slider must publish during a continuous drag.");
        Assert.Contains(800, frames);
        slider.RaiseEvent(new System.Windows.Controls.Primitives.DragCompletedEventArgs(0, 0, false) { RoutedEvent = System.Windows.Controls.Primitives.Thumb.DragCompletedEvent });
        for (int i = 0; i < 100 && !editor.IsSettled; i++) await Task.Delay(20);
        Assert.IsTrue(editor.IsSettled); Assert.AreEqual(1200, editor.MatchedImage!.PixelWidth);
        Assert.AreEqual(1, editor.NativeUndoCount, "One pointer gesture must create exactly one undo entry.");
        editor.UndoAdjustmentCommand.Execute(null); Assert.IsNull(editor.ToolNode(Enum.Parse<ColorStudioNodeType>(type)));
    });
    [TestMethod]
    public Task ContinuousCurveGesturePublishesProxyFramesBeforeReleaseAndSettlesAtLatestFullFrame() => RunSta(async () =>
    {
        using var editor = new TetherReferenceModeViewModel(allowReferenceManagement: true);
        var pixels = Enumerable.Repeat((byte)120, 1200 * 20 * 3).ToArray();
        var image = BitmapSource.Create(1200, 20, 96, 96, PixelFormats.Rgb24, null, pixels, 3600); image.Freeze();
        editor.Enabled = true; await editor.SetSourceAsync(Guid.NewGuid(), image);
        var frames = new List<int>();
        editor.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(editor.MatchedImage) && editor.MatchedImage is { } frame) frames.Add(frame.PixelWidth); };
        editor.BeginEditTransaction();
        for (var i = 0; i < 35; i++)
        {
            editor.SetCurvePoints("rgb", [new(0, 0), new(.5, .5 + i / 200d), new(1, 1)]);
            await Task.Delay(20);
        }
        Assert.IsGreaterThan(1, frames.Count, "Dragging must not starve preview until all mouse movement stops.");
        Assert.Contains(800, frames, "Interactive work must use the existing lightweight proxy.");
        editor.CommitEditTransaction();
        for (var i = 0; i < 100 && !editor.IsSettled; i++) await Task.Delay(20);
        Assert.IsTrue(editor.IsSettled); Assert.AreEqual(1200, editor.MatchedImage!.PixelWidth);
        Assert.AreEqual(.67, ColorStudioToolProcessor.ReadCurve(editor.ToolNode(ColorStudioNodeType.Curve)!, "rgb")[1].Y, .00001);
        Assert.HasCount(1, Enumerable.Range(0, editor.NativeUndoCount).ToArray());
        editor.UndoAdjustmentCommand.Execute(null); Assert.IsNull(editor.ToolNode(ColorStudioNodeType.Curve));
    });
}
