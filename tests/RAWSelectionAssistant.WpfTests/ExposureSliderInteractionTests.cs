using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using RAWSelectionAssistant.Core.Services.Projects;
using RAWSelectionAssistant.Services;
using RAWSelectionAssistant.ViewModels;
using RAWSelectionAssistant.Views;
using static RAWSelectionAssistant.WpfTests.RuntimeCorrectionWpfTests;

namespace RAWSelectionAssistant.WpfTests;

[TestClass, DoNotParallelize]
public sealed class ExposureSliderInteractionTests
{
    [TestMethod]
    public Task CompactExposureThumbCoalescesDuringDragAndRefinesLatestRecipeOnRelease() => RunSta(async () =>
    {
        EnsureTestApplication();
        var exposure = ColorStudioToolCatalog.GetParameters(ColorStudioNodeType.BasicTone).Single(p => p.Key == "exposure");
        using var editor = new TetherReferenceModeViewModel(allowReferenceManagement: true);
        const int width = 960;
        var source = BitmapSource.Create(width, 64, 96, 96, PixelFormats.Rgb24, null,
            Enumerable.Repeat((byte)64, width * 64 * 3).ToArray(), width * 3);
        source.Freeze();
        await editor.SetSourceAsync(Guid.NewGuid(), source, render: false);
        editor.SetToolParameter(exposure, .25);
        await Until(() => editor.IsSettled);
        var undoCount = editor.NativeUndoCount;
        var panel = new StudioToolPanel { CompactRows = true, NodeTypes = "BasicTone", ParameterKeys = "exposure", DataContext = editor };
        var window = new Window { Content = panel, Width = 480, Height = 200, ShowInTaskbar = false, ShowActivated = false };
        var releaseIntermediate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseObsoleteFinal = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            window.Show();
            window.UpdateLayout();
            var slider = Descendants(panel).OfType<Slider>().Single(s => AutomationProperties.GetAutomationId(s) == "CompactStudioSlider-BasicTone-exposure");
            var thumb = ((Track)slider.Template.FindName("PART_Track", slider)).Thumb;
            void Start() => thumb.RaiseEvent(new DragStartedEventArgs(0, 0) { RoutedEvent = Thumb.DragStartedEvent });
            void Finish() => thumb.RaiseEvent(new DragCompletedEventArgs(0, 0, false) { RoutedEvent = Thumb.DragCompletedEvent });
            var started = new List<int>();
            var finalAttempts = 0;
            var firstPublished = editor.MatchedImage;
            editor.PostProcessor = async (frame, _) =>
            {
                started.Add(frame.PixelWidth);
                if (started.Count == 1) await releaseIntermediate.Task;
                if (frame.PixelWidth == width && ++finalAttempts == 1) await releaseObsoleteFinal.Task;
                return frame;
            };

            Start();
            slider.Value = .65;
            await Until(() => started.Count == 1);
            slider.Value = .90;
            slider.Value = 1.10;
            releaseIntermediate.SetResult();
            await Until(() => started.Count >= 2 && editor.MatchedImage is { PixelWidth: 800 } current && !ReferenceEquals(current, firstPublished));
            await Task.Delay(375);
            CollectionAssert.AreEqual(new[] { 800, 800 }, started);
            Assert.AreEqual(undoCount, editor.NativeUndoCount);

            Finish();
            await Until(() => finalAttempts == 1);
            Start();
            slider.Value = -.40;
            releaseObsoleteFinal.SetResult();
            await Until(() => started.Count == 4);
            Assert.AreEqual(800, editor.MatchedImage!.PixelWidth, "Obsolete full-resolution work must not publish after new input.");
            Finish();
            await Until(() => finalAttempts == 2 && editor.IsSettled);
            CollectionAssert.AreEqual(new[] { 800, 800, width, 800, width }, started);
            Assert.AreEqual(-.40, editor.ToolValue(exposure), 1e-10);
            Assert.AreEqual(undoCount + 2, editor.NativeUndoCount);
            var expected = ColorStudioBitmapRenderer.Render(source, editor.AdjustmentStack, null);
            CollectionAssert.AreEqual(Pixels(expected), Pixels(editor.MatchedImage!));
            editor.UndoAdjustmentCommand.Execute(null);
            Assert.AreEqual(1.10, editor.ToolValue(exposure), 1e-10);
        }
        finally
        {
            releaseIntermediate.TrySetResult();
            releaseObsoleteFinal.TrySetResult();
            editor.PostProcessor = null;
            window.Close();
            panel.DataContext = null;
        }
    });

    [TestMethod]
    public Task DarkroomChangesRenderFrameCardsOnlyWhileTheFilmPaneIsVisible() => RunSta(async () =>
    {
        EnsureTestApplication();
        var root = Directory.CreateTempSubdirectory("frame-visibility-");
        using var workspace = new ReferenceColorWorkspaceViewModel(new CompanyViewingMeasurementsTests.Dialogs());
        try
        {
            workspace.SetLightPrintPreviewVisible(false);
            var darkroomWork = workspace.FramePhotoPreviewWork;
            const int width = 64;
            var file = Path.Combine(root.FullName, "photo.png");
            var image = BitmapSource.Create(width, width, 96, 96, PixelFormats.Rgb24, null,
                Enumerable.Repeat((byte)64, width * width * 3).ToArray(), width * 3);
            StudioQuickExport.Encode(image, file, file, StudioExportFormat.Png);
            await workspace.LoadTargetAsync(file);
            var exposure = ColorStudioToolCatalog.GetParameters(ColorStudioNodeType.BasicTone).Single(p => p.Key == "exposure");
            workspace.Editor.SetToolParameter(exposure, .75);
            await Until(() => workspace.Editor.IsSettled);
            Assert.AreSame(darkroomWork, workspace.FramePhotoPreviewWork);
            Assert.IsEmpty(workspace.FramePhotoPreviews);

            workspace.SetLightPrintPreviewVisible(true);
            var filmWork = workspace.FramePhotoPreviewWork;
            Assert.AreNotSame(darkroomWork, filmWork);
            workspace.SetLightPrintPreviewVisible(false);
            await filmWork;
            Assert.IsEmpty(workspace.FramePhotoPreviews, "An unopened frame render must not publish after leaving the film pane.");

            workspace.SetLightPrintPreviewVisible(true);
            await workspace.FramePhotoPreviewWork;
            Assert.HasCount(LightPrintFrames.Available.Count, workspace.FramePhotoPreviews);
        }
        finally { workspace.SetLightPrintPreviewVisible(false); root.Delete(true); }
    });

    private static IEnumerable<DependencyObject> Descendants(DependencyObject parent)
    {
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(parent); index++)
        {
            var child = VisualTreeHelper.GetChild(parent, index);
            yield return child;
            foreach (var descendant in Descendants(child)) yield return descendant;
        }
    }

    private static async Task Until(Func<bool> condition)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        while (!condition()) await Task.Delay(10, timeout.Token);
    }

    private static byte[] Pixels(BitmapSource source)
    {
        var rgb = new FormatConvertedBitmap(source, PixelFormats.Rgb24, null, 0);
        var pixels = new byte[source.PixelWidth * source.PixelHeight * 3];
        rgb.CopyPixels(pixels, source.PixelWidth * 3, 0);
        return pixels;
    }
}
