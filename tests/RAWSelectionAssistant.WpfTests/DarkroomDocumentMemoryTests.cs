using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using RAWSelectionAssistant.Core.Models;
using RAWSelectionAssistant.Core.Services.Color;
using RAWSelectionAssistant.Core.Services.Projects;
using RAWSelectionAssistant.Core.Services.RawToJpeg;
using RAWSelectionAssistant.Services;
using RAWSelectionAssistant.ViewModels;
using static RAWSelectionAssistant.WpfTests.RuntimeCorrectionWpfTests;

namespace RAWSelectionAssistant.WpfTests;

[TestClass]
public sealed class DarkroomDocumentMemoryTests
{
    [TestMethod]
    public Task VisibleRgb24KeepsOriginalPixelCoordinatesAcrossPanAndSplit() => RunSta(() =>
    {
        const int width = 2061, height = 2041;
        var viewport = new Views.ColorStudioImageViewport();
        var original = Make(0); var processed = Make(31);
        foreach (var image in new[] { original, processed })
        foreach (var extent in new[] { new Rect(-12.5,-25.25,width,height), new Rect(-1930,-1970,width,height),new Rect(-754.5,-641.25,width*1.25,height*1.25) })
        foreach (var clip in new[] { new Rect(0,0,180,120),new Rect(23.5,4,91,62) })
        {
            Assert.IsTrue(viewport.TryGetVisibleRgb24(image,extent,clip,out var tile,out var dest));
            Assert.IsTrue(tile!.IsFrozen); Assert.AreEqual(PixelFormats.Rgb24,tile.Format);
            Assert.AreEqual(image.DpiX,tile.DpiX); Assert.AreEqual(image.DpiY,tile.DpiY);
            var x=(int)Math.Round((dest.Left-extent.Left)*width/extent.Width);
            var y=(int)Math.Round((dest.Top-extent.Top)*height/extent.Height);
            Assert.IsTrue(dest.Contains(Rect.Intersect(extent,clip)));
            for(int iy=0;iy<tile.PixelHeight;iy++)
            {
                var row=new byte[tile.PixelWidth*3];var expected=new byte[row.Length];
                tile.CopyPixels(new Int32Rect(0,iy,tile.PixelWidth,1),row,row.Length,0);
                image.CopyPixels(new Int32Rect(x,y+iy,tile.PixelWidth,1),expected,expected.Length,0);
                CollectionAssert.AreEqual(expected,row);
            }
        }
        Assert.IsFalse(viewport.TryGetVisibleRgb24(original,new Rect(0,0,200,150),new Rect(0,0,200,150),out _,out _));
        viewport.Measure(new Size(190,130));viewport.Arrange(new Rect(0,0,190,130));
        viewport.Original=original;viewport.Matched=processed;
        foreach(var mode in new[]{"原片","仿色结果","左右对比","并排对比"})
        {
            viewport.Mode=mode;viewport.Split=.5;viewport.State.SetZoom(1);viewport.State.PanBy(new Vector(7,-3));
            viewport.Measure(new Size(190,130));viewport.Arrange(new Rect(0,0,190,130));viewport.UpdateLayout();
            var actual=new RenderTargetBitmap(190,130,96,96,PixelFormats.Pbgra32); actual.Render(viewport);
            var all=new byte[190*130*4];actual.CopyPixels(all,190*4,0);
            foreach(int px in new[]{39,147})
            {
                const int py=49; bool first=mode=="原片"||(mode is "左右对比" or "并排对比" && px<95);
                var pane=Views.ColorStudioSampleMapping.Viewport(new Size(190,130),mode=="并排对比",px>=95);
                var rect=viewport.State.ImageRect(pane);var source=first?original:processed;
                // Use the ordinary WPF full-image draw as the oracle, including its half-pixel filtering.
                var old=new DrawingVisual();using(var dc=old.RenderOpen()){dc.PushClip(new RectangleGeometry(pane));dc.DrawImage(source,rect);dc.Pop();}
                var reference=new RenderTargetBitmap(190,130,96,96,PixelFormats.Pbgra32);reference.Render(old);
                var expected=new byte[4];reference.CopyPixels(new Int32Rect(px,py,1,1),expected,4,0);
                var sample=all.Skip((py*190+px)*4).Take(4).ToArray();
                CollectionAssert.AreEqual(expected,sample,$"{mode} {px},{py} renderer={string.Join(',',sample)} ref={string.Join(',',expected)} viewport={viewport.RenderSize} extent={rect}");
            }
        }
        return Task.CompletedTask;
        BitmapSource Make(int bias)
        {
            var bytes=new byte[width*height*3];
            for(int y=0;y<height;y++)for(int x=0;x<width;x++)for(int c=0;c<3;c++)bytes[(y*width+x)*3+c]=(byte)(x*3+y*17+c*53+bias);
            var image=BitmapSource.Create(width,height,96,96,PixelFormats.Rgb24,null,bytes,width*3);image.Freeze();return image;
        }
    });

    private static ColorAdjustmentStack ExposureStack() => new([
        new(Guid.NewGuid(), ColorStudioNodeType.BasicTone, "Exposure", NumericParameters: new Dictionary<string, double> { ["exposure"] = .1 })
    ], ProcessingVersion: 2);

    [TestMethod]
    public Task LargeExposurePreservesEverySampleAcrossBlockBoundaries() => RunSta(async () =>
    {
        const int width = 2101, height = 1999, stride = width * 8; // > 4 Mi pixels, partial final block
        var source = new WriteableBitmap(width, height, 123, 117, PixelFormats.Rgba64, null);
        var row = new ushort[width * 4];
        for (var y = 0; y < height; y++)
        {
            Fill(row, y);
            source.WritePixels(new Int32Rect(0, 0, width, 1), row, stride, 0, y);
        }
        source.Freeze();
        var stack = ExposureStack();
        var frame = await Task.Run(() => ColorStudioBitmapRenderer.Render(source, stack, null));
        Assert.IsTrue(frame.IsFrozen);
        Assert.AreEqual(PixelFormats.Rgba64, frame.Format);
        Assert.AreEqual((width, height, source.DpiX, source.DpiY), (frame.PixelWidth, frame.PixelHeight, frame.DpiX, frame.DpiY));
        var path = Path.Combine(Path.GetTempPath(), "kitao-exposure-rows-" + Guid.NewGuid().ToString("N") + ".tif");
        try
        {
            await Task.Run(() => ProfessionalWicRowEncoder.WriteExposureTiff(path, source, stack, CancellationToken.None));
            using var input = File.OpenRead(path);
            var exported = BitmapDecoder.Create(input, BitmapCreateOptions.PreservePixelFormat | BitmapCreateOptions.IgnoreColorProfile,
                BitmapCacheOption.OnDemand).Frames[0];
            Assert.AreEqual(PixelFormats.Rgba64, exported.Format);
            Assert.AreEqual((width, height, source.DpiX, source.DpiY), (exported.PixelWidth, exported.PixelHeight, exported.DpiX, exported.DpiY));
            Assert.AreEqual((ushort)1, ((BitmapMetadata)exported.Metadata).GetQuery("/ifd/{ushort=274}"));
            using var profile = exported.ColorContexts!.Single().OpenProfileStream();
            using var profileBytes = new MemoryStream();
            profile.CopyTo(profileBytes);
            CollectionAssert.AreEqual(StudioQuickExport.SrgbProfileBytes(), profileBytes.ToArray());
            var rgb = new float[width * 3];
            var actual = new ushort[row.Length];
            var exportedRow = new ushort[row.Length];
            for (var y = 0; y < height; y++)
            {
                Fill(row, y);
                for (var x = 0; x < width; x++) for (var c = 0; c < 3; c++) rgb[x * 3 + c] = row[x * 4 + c] / 65535f;
                using var master = new HighBitDepthImageBuffer(width, 1, rgb, "16", "sRGB");
                using var expected = ColorStudioRenderPipeline.ApplyPointEffect(master, stack.Nodes[0]);
                frame.CopyPixels(new Int32Rect(0, y, width, 1), actual, stride, 0);
                exported.CopyPixels(new Int32Rect(0, y, width, 1), exportedRow, stride, 0);
                CollectionAssert.AreEqual(actual, exportedRow, $"Encoded row {y} differed from the full-resolution preview.");
                var values = expected.Rgb32.ToArray();
                for (var x = 0; x < width; x++)
                {
                    if (row[x * 4 + 3] != actual[x * 4 + 3]) Assert.Fail($"Alpha differs at ({x},{y}).");
                    for (var c = 0; c < 3; c++)
                        if (actual[x * 4 + c] != (ushort)Math.Clamp(Math.Round(values[x * 3 + c] * 65535), 0, 65535))
                            Assert.Fail($"RGB differs at ({x},{y}), channel {c}.");
                }
            }
        }
        finally { File.Delete(path); }

        static void Fill(ushort[] values, int y)
        {
            for (var i = 0; i < values.Length; i++) values[i] = (ushort)((i * 4177 + y * 18211) & 65535);
        }
    });

    [TestMethod]
    public Task LegacyRowsKeepOriginalAndProcessedRgb24AcrossPaddedBoundaries() => RunSta(async () =>
    {
        const int width = 97, height = 37, stride = width * 3;
        var decoded = Enumerable.Range(0, stride * height).Select(i => (ushort)((i * 61991 + i / stride * 3037) & 65535)).ToArray();
        using var source = new HighBitDepthImageBuffer(width, height, decoded);
        var pipeline = new RawMatchTiff16ProductPipeline(new LibRawDecoder());
        var stack = ExposureStack();
        var expectedOriginal = source.ToVisualRgb24();
        var expectedProcessed = pipeline.RenderDisplay(source, null, stack);
        var (original, processed) = await Task.Run(() =>
        {
            var original = RawDisplayBitmapAdapter.FromRows(width, height,
                (y, row) => source.CopyVisualRgb24(y * stride, row.Span), CancellationToken.None);
            using var rows = pipeline.TryCreateDisplayRows(source, null, stack, null, CancellationToken.None);
            Assert.IsNotNull(rows);
            using var scratch = GraphPixelAllocation.Enter();
            var processed = RawDisplayBitmapAdapter.FromRows(width, height, rows.FillDisplayRow, CancellationToken.None);
            return (original, processed);
        });
        foreach (var (bitmap, expected) in new[] { (original, expectedOriginal), (processed, expectedProcessed) })
        {
            Assert.IsTrue(bitmap.IsFrozen);
            Assert.AreEqual(PixelFormats.Rgb24, bitmap.Format);
            Assert.AreEqual(96, bitmap.DpiX);
            Assert.AreEqual(96, bitmap.DpiY);
            var rgb = new byte[stride * height];
            bitmap.CopyPixels(rgb, stride, 0);
            CollectionAssert.AreEqual(expected.Rgb24.ToArray(), rgb);
        }
        var graphOrSpatial = stack with { Nodes = [new(Guid.NewGuid(), ColorStudioNodeType.Details, "Spatial", NumericParameters: new Dictionary<string, double> { ["clarity"] = .3 })] };
        Assert.IsNull(pipeline.TryCreateDisplayRows(source, null, graphOrSpatial, null, CancellationToken.None));
    });

    [TestMethod]
    public Task CancelledLegacyRowSourceCannotPublishPartialBitmap() => RunSta(async () =>
    {
        using var cancellation = new CancellationTokenSource();
        var calls = 0;
        await Assert.ThrowsExactlyAsync<OperationCanceledException>(() => Task.Run(() =>
            RawDisplayBitmapAdapter.FromRows(101, 40, (y, row) =>
            {
                row.Span.Fill((byte)y);
                if (Interlocked.Increment(ref calls) == 3) cancellation.Cancel();
            }, cancellation.Token)));
        Assert.AreEqual(3, calls);
    });

    [TestMethod]
    public Task CloseWaitsForRetiredRenderAndReopensSavedDocument() => RunSta(async () =>
    {
        var root = Path.Combine(Path.GetTempPath(), "kitao-darkroom-close-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        var source = Path.Combine(root, "fixture.tif");
        var session = Path.Combine(root, "fixture.ptstudio.json");
        var dialog = new CloseDialogs();
        try
        {
            var bitmap = BitmapSource.Create(4, 3, 96, 96, PixelFormats.Rgb48, null,
                Enumerable.Range(0, 36).Select(i => (ushort)(1000 * i)).ToArray(), 24);
            bitmap.Freeze();
            StudioQuickExport.Encode(bitmap, source, source);
            using var workspace = new ReferenceColorWorkspaceViewModel(dialog);
            await workspace.LoadTargetAsync(source);
            var id = workspace.ActiveTarget!.Id;
            bool? closeWhileGalleryRunning = null;
            void ObserveGallery(object? sender, System.ComponentModel.PropertyChangedEventArgs change)
            {
                if (change.PropertyName != nameof(workspace.PaperPreviewStatus) || closeWhileGalleryRunning.HasValue) return;
                closeWhileGalleryRunning = workspace.CloseSessionCommand.CanExecute(null);
                workspace.InvalidatePaperGallery();
            }
            workspace.PropertyChanged += ObserveGallery;
            await workspace.PreviewPhotographerPapersCommand.ExecuteAsync(null);
            workspace.PropertyChanged -= ObserveGallery;
            Assert.AreEqual(false, closeWhileGalleryRunning, "Do not release the document while the gallery still owns its input.");
            Assert.IsTrue(workspace.CloseSessionCommand.CanExecute(null));
            var stack = ExposureStack();
            workspace.Editor.ApplyTargetSnapshot(null, null, stack, render: false);
            await workspace.SaveSessionAsync(session);

            var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var cancelled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var resume = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            workspace.Editor.PostProcessor = async (frame, token) =>
            {
                using var registration = token.Register(() => cancelled.TrySetResult());
                entered.TrySetResult();
                await resume.Task; // Simulate a worker that cannot immediately observe the cancellation.
                return frame;
            };
            var render = workspace.Editor.ApplyCommand.ExecuteAsync(null);
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(10));
            var close = workspace.CloseSessionCommand.ExecuteAsync(null);
            try
            {
                await cancelled.Task.WaitAsync(TimeSpan.FromSeconds(10));
                Assert.IsFalse(close.IsCompleted, "Close returned while the old render could still hold the source.");
                Assert.IsEmpty(workspace.Targets);
                Assert.IsFalse(await workspace.FlushR53BeforeCloseAsync(), "Shell exit must wait for document release even after targets are unpublished.");
                Assert.IsFalse(workspace.OpenSessionCommand.CanExecute(null));
            }
            finally { resume.TrySetResult(); }
            await close.WaitAsync(TimeSpan.FromSeconds(10));
            await render;
            workspace.Editor.PostProcessor = null;
            Assert.IsNull(workspace.SessionPath);
            Assert.IsEmpty(workspace.Targets);
            Assert.IsNull(workspace.TargetImage);
            Assert.IsNull(workspace.Editor.SourceImage);
            Assert.IsNull(workspace.Editor.MatchedImage);
            Assert.IsTrue(await workspace.FlushR53BeforeCloseAsync());

            await workspace.LoadSessionAsync(session);
            Assert.AreEqual(id, workspace.ActiveTarget?.Id);
            Assert.AreEqual(.1, workspace.Editor.AdjustmentStack.Nodes.Single().NumericParameters["exposure"]);
            Assert.IsNotNull(workspace.Editor.MatchedImage);

            // A cancelled Save As / discard prompt must leave an unsaved document in place.
            using var unsaved = new ReferenceColorWorkspaceViewModel(dialog);
            await unsaved.LoadTargetAsync(source);
            await unsaved.CloseSessionCommand.ExecuteAsync(null);
            Assert.IsNotNull(unsaved.ActiveTarget);
            Assert.IsNotNull(unsaved.Editor.SourceImage);
        }
        finally
        {
            File.Delete(source);
            File.Delete(session);
            File.Delete(session + ".session.lock");
            Directory.Delete(root);
        }
    });

    [TestMethod]
    public Task StillSelectionAndCompareResolveOnlyTheCurrentDocument() => RunSta(async () =>
    {
        using var workspace = new ReferenceColorWorkspaceViewModel(new CloseDialogs());
        static string Pixel(byte gray)
        {
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(BitmapSource.Create(1, 1, 96, 96, PixelFormats.Gray8, null, new[]{gray}, 1)));
            using var bytes = new MemoryStream(); encoder.Save(bytes); return Convert.ToBase64String(bytes.ToArray());
        }
        var old = new StudioStillSnapshot(Guid.NewGuid(), "A", Pixel(16), null);
        var other = new StudioStillSnapshot(Guid.NewGuid(), "B", Pixel(240), null);
        workspace.Layout = workspace.Layout with { R54Stills = [old] };
        workspace.SelectedStillId = old.Id;
        Assert.AreEqual(old, workspace.SelectedDocumentStill);
        workspace.Layout = workspace.Layout with { R54Stills = [other] };
        Assert.IsNull(workspace.SelectedDocumentStill);
        var rejected = await Assert.ThrowsExactlyAsync<ArgumentException>(() => workspace.PrepareR53SharedComparisonAsync([], old));
        Assert.AreEqual("still", rejected.ParamName);
        Assert.IsEmpty(workspace.R53CompareFrames);
        var current = old with { Name = "Current project copy", PngBase64 = other.PngBase64 };
        workspace.Layout = workspace.Layout with { R54Stills = [current] };
        Assert.AreEqual(current, workspace.SelectedDocumentStill, "If a copied project shares a still ID, resolve its own snapshot.");
    });

    private sealed class CloseDialogs : IDialogService
    {
        public bool Confirm(string text, string title) => false;
        public string? ChooseSaveFile(string title, string filter, string extension, string? suggestedFileName = null) => null;
        public string? ChooseFolder(string title, string? initialDirectory = null) => null;
        public IReadOnlyList<string> ChooseFiles(string title, string filter, bool multiselect = true) => [];
        public IReadOnlyList<string>? ManageQuickTools(IReadOnlyList<string> ids) => null;
        public void ShowInfo(string text) { }
        public void ShowError(string text) => Assert.Fail(text);
        public HelpAction ShowHelp() => HelpAction.None;
        public void ShowFeedback() { }
        public RawFileEntry? ChooseRawCandidate(IReadOnlyList<RawFileEntry> candidates) => null;
        public bool ShowMediaDetails(MediaSelectionItem item, bool advanced) => false;
        public void RevealFile(string path) { }
    }
}
