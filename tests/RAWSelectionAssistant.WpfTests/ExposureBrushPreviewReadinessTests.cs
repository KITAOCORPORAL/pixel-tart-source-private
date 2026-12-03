using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using RAWSelectionAssistant.Core.Services.Projects;
using RAWSelectionAssistant.Services;
using RAWSelectionAssistant.ViewModels;
using RAWSelectionAssistant.Views;
using static RAWSelectionAssistant.WpfTests.RuntimeCorrectionWpfTests;

namespace RAWSelectionAssistant.WpfTests;

[TestClass, DoNotParallelize]
public sealed class ExposureBrushPreviewReadinessTests
{
    [TestMethod]
    public Task ChangedExposureRejectsPointerOnOldOrInteractiveFrameUntilRefinedImageIsDrawn() => RunSta(async () =>
    {
        EnsureTestApplication();
        var root = Directory.CreateTempSubdirectory("brush-frame-");
        using var vm = new ReferenceColorWorkspaceViewModel(new CompanyViewingMeasurementsTests.Dialogs());
        var editor = vm.Editor;
        var view = new PhotoGradePageView { DataContext = vm };
        var window = new Window { Content = view, Width = 1366, Height = 820, ShowInTaskbar = false, ShowActivated = false };
        var proxyStarted = Signal(); var releaseProxy = Signal();
        var refinedStarted = Signal(); var releaseRefined = Signal();
        try
        {
            var path = Path.Combine(root.FullName, "exposure.jpg");
            const int width = 960, height = 640;
            var image = BitmapSource.Create(width, height, 96, 96, PixelFormats.Rgb24, null,
                Enumerable.Repeat((byte)77, width * height * 3).ToArray(), width * 3);
            StudioQuickExport.Encode(image, path, path, StudioExportFormat.Jpeg);
            await vm.LoadTargetAsync(path);
            var exposure = ColorStudioToolCatalog.GetParameters(ColorStudioNodeType.BasicTone).Single(x => x.Key == "exposure");
            editor.SetToolParameter(exposure, .5);
            editor.ViewMode = "仿色结果";
            window.Show();
            var viewport = (ColorStudioImageViewport)view.FindName("PhotoViewport");
            var feedback = (TextBlock)view.FindName("BrushFeedbackText");
            await Until(() => editor.IsSettled && viewport.Matched?.PixelWidth == width, "initial full-sized exposure frame");

            void PressB()
            {
                var key = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(viewport)!, 0, Key.B)
                    { RoutedEvent = Keyboard.PreviewKeyDownEvent };
                viewport.RaiseEvent(key);
                Assert.IsTrue(key.Handled);
            }
            void AssertRefusedPress()
            {
                var down = new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left)
                    { RoutedEvent = UIElement.MouseLeftButtonDownEvent };
                viewport.RaiseEvent(down);
                Assert.IsTrue(down.Handled, "The brush must consume the rejected down instead of starting a pan.");
                StringAssert.Contains(feedback.Text, "本笔未应用");
                Assert.IsFalse(viewport.IsMouseCaptured);
                Assert.IsNull(editor.SelectedAdjustmentNode!.LocalMask);
            }
            bool Ready() => feedback.Text.Contains("松手应用局部曝光", StringComparison.Ordinal);
            const string pending = "请等当前调整的精细预览显示后";

            PressB();
            if (!TetherReferenceModeViewModel.ExposureBrushCandidateAvailable)
            {
                if (!editor.LocalCompositeEditingAvailable) StringAssert.Contains(feedback.Text, "此版本不能新画局部蒙版");
                return;
            }
            await Until(Ready, "initial rendered frame enables brush");
            var oldFrame = viewport.Matched;
            editor.PostProcessor = async (frame, token) =>
            {
                var isFull = frame.PixelWidth == width;
                (isFull ? refinedStarted : proxyStarted).TrySetResult();
                await (isFull ? releaseRefined : releaseProxy).Task.WaitAsync(token);
                return frame;
            };

            editor.SetToolParameter(exposure, 1.25);
            Assert.AreSame(oldFrame, viewport.Matched, "The old frame still occupies the target after a new edit.");
            StringAssert.Contains(feedback.Text, pending, "The synchronous edit must retire the old ready message.");
            AssertRefusedPress();
            await proxyStarted.Task.WaitAsync(TimeSpan.FromSeconds(15));
            Assert.AreSame(oldFrame, viewport.Matched);
            releaseProxy.TrySetResult();
            await refinedStarted.Task.WaitAsync(TimeSpan.FromSeconds(15));
            await Until(() => viewport.Matched?.PixelWidth == 800, "new proxy actually bound to viewport");
            PressB();
            StringAssert.Contains(feedback.Text, pending, "A displayed proxy has current edits but is not the final frame.");
            AssertRefusedPress();
            releaseRefined.TrySetResult();
            await Until(() => editor.IsSettled && viewport.Matched?.PixelWidth == width && Ready(), "current full frame restores ready feedback");
            Assert.AreNotSame(oldFrame, viewport.Matched);
            Assert.IsNull(editor.SelectedAdjustmentNode!.LocalMask, "Neither rejected gesture may acquire a stroke later.");

            // Undo returns to the cached original recipe; a valid cache hit must become brush-ready again.
            editor.PostProcessor = null;
            editor.UndoAdjustmentCommand.Execute(null);
            await Until(() => ReferenceEquals(oldFrame, viewport.Matched) && Ready(), "cached refined frame presented after undo");
            Assert.AreEqual(.5, editor.ToolValue(exposure));
        }
        finally
        {
            releaseProxy.TrySetResult(); releaseRefined.TrySetResult(); editor.PostProcessor = null;
            window.Close(); view.DataContext = null; root.Delete(true);
        }
    });

    private static TaskCompletionSource Signal() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    private static async Task Until(Func<bool> condition, string description)
    {
        var elapsed = Stopwatch.StartNew();
        while (!condition() && elapsed.Elapsed < TimeSpan.FromSeconds(15)) await Task.Delay(20);
        Assert.IsTrue(condition(), description);
    }
}
