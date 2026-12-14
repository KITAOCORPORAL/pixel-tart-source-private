using System.Windows.Media;
using System.Windows.Media.Imaging;
using RAWSelectionAssistant.Core.Services.Projects;
using RAWSelectionAssistant.ViewModels;
using static RAWSelectionAssistant.WpfTests.RuntimeCorrectionWpfTests;

namespace RAWSelectionAssistant.WpfTests;

[TestClass]
public sealed class StudioInteractiveSchedulingTests
{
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
    [DataTestMethod]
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
        Assert.IsTrue(frames.Contains(800));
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
        Assert.IsTrue(frames.Contains(800), "Interactive work must use the existing lightweight proxy.");
        editor.CommitEditTransaction();
        for (var i = 0; i < 100 && !editor.IsSettled; i++) await Task.Delay(20);
        Assert.IsTrue(editor.IsSettled); Assert.AreEqual(1200, editor.MatchedImage!.PixelWidth);
        Assert.AreEqual(.67, ColorStudioToolProcessor.ReadCurve(editor.ToolNode(ColorStudioNodeType.Curve)!, "rgb")[1].Y, .00001);
        Assert.HasCount(1, Enumerable.Range(0, editor.NativeUndoCount).ToArray());
        editor.UndoAdjustmentCommand.Execute(null); Assert.IsNull(editor.ToolNode(ColorStudioNodeType.Curve));
    });
}
