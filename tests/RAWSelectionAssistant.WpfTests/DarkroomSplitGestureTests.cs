using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using RAWSelectionAssistant.Services;
using RAWSelectionAssistant.ViewModels;
using RAWSelectionAssistant.Views;
using static RAWSelectionAssistant.WpfTests.RuntimeCorrectionWpfTests;

namespace RAWSelectionAssistant.WpfTests;

[TestClass, DoNotParallelize]
public sealed class DarkroomSplitGestureTests
{
    // Covers the ordinary page's pointer decision and its bound rendering, not OS mouse delivery.
    [TestMethod]
    public Task DefaultPageDragsOnlyTheDividerAndReleasesIt() => RunSta(async () =>
    {
        EnsureTestApplication();
        var root = Directory.CreateTempSubdirectory("DarkroomSplit-");
        try
        {
            var path = Path.Combine(root.FullName, "original.png");
            StudioQuickExport.Encode(Solid(220, 30, 20), path, path, StudioExportFormat.Png);
            using var vm = new ReferenceColorWorkspaceViewModel(new CompanyViewingMeasurementsTests.Dialogs());
            await vm.LoadTargetAsync(path);
            var page = new PhotoGradePageView { DataContext = vm };
            try
            {
                page.Measure(new Size(1600, 1000));
                page.Arrange(new Rect(0, 0, 1600, 1000));
                page.UpdateLayout();
                var view = (ColorStudioImageViewport)page.FindName("PhotoViewport");
                var editor = vm.Editor;
                editor.PresentIndependentRaw(Solid(20, 40, 220));
                editor.ViewMode = "左右对比";
                editor.SplitPosition = .5;
                view.UpdateLayout();
                view.State.Fit();
                Assert.IsNotNull(view.Original);
                Assert.IsNotNull(view.Matched);
                Assert.AreEqual("左右对比", view.Mode);
                var size = view.RenderSize;
                Assert.IsTrue(size.Width > 200 && size.Height > 100);
                Point At(double x) => new(size.Width * x, size.Height / 2);
                var original = editor.SourceImage; var matched = editor.MatchedImage;
                var variant = vm.ActiveTarget!.ActiveEditVersionId;
                var versions = vm.ActiveTarget.EditVersions.Count; var undo = editor.NativeUndoCount;
                view.State.SetZoom(8);
                view.State.PanBy(new Vector(30, -10));
                var camera = (view.State.IsFit, view.State.Zoom, view.State.PanX, view.State.PanY);
                var seen = Sample(view);
                Assert.IsTrue(seen[2] > seen[0], "Left of the initial divider must show the red original");

                int captures = 0;
                page.BeginPhotoPointerDrag(At(.5), () => { captures++; return true; });
                Assert.IsTrue(page.MovePhotoSplitDrag(At(.2), true, true), "A near-line press must own the drag, rather than pan");
                Assert.AreEqual(1, captures);
                Assert.AreEqual(.2, editor.SplitPosition, 1e-8);
                Assert.AreEqual(.2, view.Split, 1e-8, "The original WPF binding must still drive the viewport");
                seen = Sample(view);
                Assert.IsTrue(seen[0] > seen[2], "Same pixel must now show the blue result");
                // Each new press starts inside the visible edge handle, then releases independently.
                foreach (var (press, destination, expected) in new[] { (.2, -.1, 0d), (2 / size.Width, 1.1, 1d), (1 - 2 / size.Width, .5, .5) })
                {
                    page.ClearPhotoPointerDrag();
                    Assert.IsFalse(page.MovePhotoSplitDrag(At(.85), false, false), "Empty movement must leave the released seam alone");
                    page.BeginPhotoPointerDrag(At(press), () => true);
                    Assert.IsTrue(page.MovePhotoSplitDrag(At(destination), true, true), "Edge regrab did not acquire the seam");
                    Assert.AreEqual(expected, editor.SplitPosition, 1e-8);
                    var left = Sample(view, -20); var right = Sample(view, 20);
                    // Pbgra32 byte order is blue/green/red/alpha.
                    CollectionAssert.AreEqual(expected == 0 ? new byte[]{220,40,20,255} : new byte[]{20,30,220,255}, left);
                    CollectionAssert.AreEqual(expected == 1 ? new byte[]{20,30,220,255} : new byte[]{220,40,20,255}, right);
                    Assert.AreEqual(camera, (view.State.IsFit, view.State.Zoom, view.State.PanX, view.State.PanY));
                }
                page.ClearPhotoPointerDrag();
                Assert.IsFalse(page.MovePhotoSplitDrag(At(.9), true, true));
                foreach (var (button, ownsCapture) in new[] { (false, true), (true, false) })
                {
                    page.BeginPhotoPointerDrag(At(.5), () => true);
                    page.MovePhotoSplitDrag(At(.9), button, ownsCapture);
                    Assert.AreEqual(.5, editor.SplitPosition, 1e-8);
                    Assert.IsFalse(page.MovePhotoSplitDrag(At(.9), true, true), "Lost button/capture must end the gesture");
                    page.ClearPhotoPointerDrag();
                }
                foreach (var (where, captured) in new[] { (.2, true), (.5, false) })
                {
                    page.BeginPhotoPointerDrag(At(where), () => captured);
                    Assert.IsFalse(page.MovePhotoSplitDrag(At(.9), true, captured));
                    page.ClearPhotoPointerDrag();
                }
                page.BeginPhotoPointerDrag(At(.5), () => true);
                editor.ViewMode = "并排对比";
                Assert.IsFalse(page.MovePhotoSplitDrag(At(.9), true, true));
                editor.ViewMode = "左右对比";
                Assert.IsFalse(page.MovePhotoSplitDrag(At(.9), true, true), "A mode change must end the old drag");
                Assert.IsTrue(page.ExecuteR53PointerShortcut(Key.H));
                page.BeginPhotoPointerDrag(At(.5), () => true);
                Assert.IsFalse(page.MovePhotoSplitDrag(At(.9), true, true), "Hand tool retains the pan path even over the line");
                page.ClearPhotoPointerDrag();
                Assert.AreEqual(.5, editor.SplitPosition, 1e-8);
                Assert.AreEqual(camera, (view.State.IsFit, view.State.Zoom, view.State.PanX, view.State.PanY));
                Assert.AreSame(original, editor.SourceImage); Assert.AreSame(matched, editor.MatchedImage);
                Assert.AreEqual(variant, vm.ActiveTarget.ActiveEditVersionId);
                Assert.AreEqual(versions, vm.ActiveTarget.EditVersions.Count); Assert.AreEqual(undo, editor.NativeUndoCount);
            }
            finally { page.DataContext = null; }
        }
        finally { root.Delete(true); }
    });

    private static BitmapSource Solid(byte r, byte g, byte b)
    {
        const int width = 240, height = 180;
        var pixels = new byte[width * height * 3];
        for (int i = 0; i < pixels.Length; i += 3) { pixels[i] = r; pixels[i + 1] = g; pixels[i + 2] = b; }
        var src = BitmapSource.Create(width, height, 96, 96, PixelFormats.Rgb24, null, pixels, width * 3);
        src.Freeze(); return src;
    }

    private static byte[] Sample(ColorStudioImageViewport view, int offset = -20)
    {
        int w = (int)Math.Ceiling(view.ActualWidth), h = (int)Math.Ceiling(view.ActualHeight);
        var bitmap = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        view.UpdateLayout();
        bitmap.Render(view);
        var pixel = new byte[4];
        bitmap.CopyPixels(new Int32Rect(w / 2 + offset, h / 2, 1, 1), pixel, 4, 0);
        return pixel;
    }
}
