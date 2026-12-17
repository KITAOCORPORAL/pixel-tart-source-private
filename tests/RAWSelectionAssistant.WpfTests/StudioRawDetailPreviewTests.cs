using System.Windows;
using System.Windows.Media.Imaging;
using RAWSelectionAssistant.Core.Services.Color;
using RAWSelectionAssistant.Core.Services.Projects;
using RAWSelectionAssistant.Services;
using RAWSelectionAssistant.ViewModels;
using RAWSelectionAssistant.Views;
using static RAWSelectionAssistant.WpfTests.RuntimeCorrectionWpfTests;
namespace RAWSelectionAssistant.WpfTests;
[TestClass]
public sealed class StudioRawDetailPreviewTests
{
    [TestMethod]
    public Task ReusingTheSameFrozenMasterKeepsRawProxiesAndDisplayBitmap() => RunSta(async () =>
    {
        const int width = 1800, height = 1200;
        var values = Enumerable.Repeat(.4f, width * height * 3).ToArray();
        using var full = new HighBitDepthImageBuffer(width, height, values, "16");
        var master = new FrozenRawMaster("reuse.raw", "source", Guid.NewGuid(), full);
        var pipeline = new RawMatchTiff16ProductPipeline(new RAWSelectionAssistant.Core.Services.RawToJpeg.LibRawDecoder());
        using var proxy = pipeline.PreviewMaster(full, 1600);
        var proxyBitmap = RawDisplayBitmapAdapter.ToBitmap(proxy.ToVisualRgb24());
        using var editor = new TetherReferenceModeViewModel(allowReferenceManagement: true);
        await editor.SetSourceAsync(Guid.NewGuid(), proxyBitmap, rawPreviewMaster: proxy, frozenRawMaster: master, render: false);
        var source = editor.SourceImage;
        var old = editor.CapturePreparedSource();

        await editor.SetSourceAsync(Guid.NewGuid(), proxyBitmap, rawPreviewMaster: proxy, frozenRawMaster: master, render: false);

        Assert.AreSame(source, editor.SourceImage);
        var current = editor.CapturePreparedSource();
        Assert.AreSame(old.InteractiveSource, current.InteractiveSource);
        Assert.AreSame(old.InteractiveRaw, current.InteractiveRaw);
        Assert.IsTrue(editor.TryGetRawSourcePreview(master, out var retainedProxy, out var retainedBitmap));
        Assert.AreSame(proxy, retainedProxy);
        Assert.AreSame(proxyBitmap, retainedBitmap);

        await editor.SetPreviewZoomAsync(1);
        Assert.AreEqual(width, editor.SourceImage!.PixelWidth);
        Assert.IsTrue(editor.TryGetRawSourcePreview(master, out _, out retainedBitmap));
        Assert.AreSame(proxyBitmap, retainedBitmap, "The full-resolution comparison source must not replace the fit proxy.");
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        await Assert.ThrowsExactlyAsync<OperationCanceledException>(() => editor.SetSourceAsync(Guid.NewGuid(), null, cancelled.Token));
        Assert.AreEqual(width, editor.SourceImage!.PixelWidth, "Cancellation must preserve the currently presented source.");
    });

    [TestMethod]
    public Task AChangedFrozenMasterCannotReuseThePreviousProxy() => RunSta(async () =>
    {
        const int width = 1800, height = 1200;
        using var first = new HighBitDepthImageBuffer(width, height, Enumerable.Repeat(.4f, width * height * 3).ToArray(), "16");
        using var second = new HighBitDepthImageBuffer(width, height, Enumerable.Repeat(.6f, width * height * 3).ToArray(), "16");
        var firstMaster = new FrozenRawMaster("first.raw", "first", Guid.NewGuid(), first);
        var secondMaster = new FrozenRawMaster("second.raw", "second", Guid.NewGuid(), second);
        var pipeline = new RawMatchTiff16ProductPipeline(new RAWSelectionAssistant.Core.Services.RawToJpeg.LibRawDecoder());
        using var firstProxy = pipeline.PreviewMaster(first, 1600);
        using var secondProxy = pipeline.PreviewMaster(second, 1600);
        var firstBitmap = RawDisplayBitmapAdapter.ToBitmap(firstProxy.ToVisualRgb24());
        var secondBitmap = RawDisplayBitmapAdapter.ToBitmap(secondProxy.ToVisualRgb24());
        using var editor = new TetherReferenceModeViewModel(allowReferenceManagement: true);
        await editor.SetSourceAsync(Guid.NewGuid(), firstBitmap, rawPreviewMaster: firstProxy, frozenRawMaster: firstMaster, render: false);
        await editor.SetSourceAsync(Guid.NewGuid(), secondBitmap, rawPreviewMaster: secondProxy, frozenRawMaster: secondMaster, render: false);
        Assert.IsTrue(editor.TryGetRawSourcePreview(secondMaster, out var retainedProxy, out var retainedBitmap));
        Assert.AreSame(secondProxy, retainedProxy);
        Assert.AreSame(secondBitmap, retainedBitmap);
        Assert.IsFalse(editor.TryGetRawSourcePreview(firstMaster, out _, out _));
    });

    [TestMethod]
    public Task RawActualSizeUsesFullPixelGeometryAndRenderedSamplesWithReusableCache() => RunSta(async()=>
    {
        const int width=2400,height=1200;var values=new float[width*height*3];
        for(var y=0;y<height;y++)for(var x=0;x<width;x++){var p=(y*width+x)*3;values[p]=(x%7)/8f;values[p+1]=(y%7)/8f;values[p+2]=.4f;}
        var full=new HighBitDepthImageBuffer(width,height,values,"16");
        var master=new FrozenRawMaster(System.IO.Path.Combine(System.IO.Path.GetTempPath(),"synthetic.raw"),"fixture",Guid.NewGuid(),full);
        var pipeline=new RawMatchTiff16ProductPipeline(new RAWSelectionAssistant.Core.Services.RawToJpeg.LibRawDecoder());var proxy=pipeline.PreviewMaster(full,1600);
        using var editor=new TetherReferenceModeViewModel(allowReferenceManagement:true);editor.Enabled=true;
        var stack=new ColorAdjustmentStack([new(Guid.NewGuid(),ColorStudioNodeType.WhiteBalance,"WB",NumericParameters:new Dictionary<string,double>{{"temperature",10}})],ProcessingVersion:2);
        editor.ApplyTargetSnapshot(null,null,stack,false);await editor.SetSourceAsync(Guid.NewGuid(),RawDisplayBitmapAdapter.ToBitmap(proxy.ToVisualRgb24()),rawPreviewMaster:proxy,frozenRawMaster:master);
        Assert.AreEqual(1600,editor.MatchedImage!.PixelWidth);Assert.AreEqual(new Size(width,height),editor.SourcePixelSize);
        var viewport=new ColorStudioImageViewport { Original=editor.SourceImage,Matched=editor.MatchedImage,SourcePixelSize=editor.SourcePixelSize };
        viewport.Measure(new Size(800,600));viewport.Arrange(new Rect(0,0,800,600));viewport.State.SetZoom(1);
        Assert.AreEqual(width,viewport.State.ImageRect(new Rect(0,0,800,600)).Width,"100% geometry must represent original pixels, never proxy dimensions.");
        await editor.SetPreviewZoomAsync(1);
        Assert.AreEqual(width,editor.SourceImage!.PixelWidth);Assert.AreEqual(width,editor.MatchedImage!.PixelWidth);
        var detail=editor.MatchedImage;var expected=pipeline.Render(full,null,stack).Pixels;
        var actual=new FormatConvertedBitmap(detail,System.Windows.Media.PixelFormats.Rgb24,null,0);var bytes=new byte[width*height*3];actual.CopyPixels(bytes,width*3,0);
        CollectionAssert.AreEqual(expected.Rgb24.ToArray(),bytes,"100% must actually render full samples.");
        await editor.SetPreviewZoomAsync(1);Assert.AreSame(detail,editor.MatchedImage);
        var oldFullSource=editor.SourceImage;
        await editor.SetPreviewZoomAsync(.2);Assert.AreEqual(1600,editor.MatchedImage!.PixelWidth);
        Assert.AreEqual(1600,editor.SourceImage!.PixelWidth,"Downgrade restores the actual fit source bitmap, not only the processing input.");
        Assert.IsFalse(editor.IsDetailPreviewRequested);
        Assert.IsNull(typeof(TetherReferenceModeViewModel).GetField("_fullRawDisplay",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic)!.GetValue(editor));
        await editor.SetPreviewZoomAsync(1);Assert.AreSame(detail,editor.MatchedImage,"Returning to 100% reuses the complete-state cached full frame.");
        Assert.AreEqual(width,editor.SourceImage!.PixelWidth);Assert.AreNotSame(oldFullSource,editor.SourceImage,"A released full original display is rebuilt while the matched pixel cache is reused.");
        var pending=editor.SetPreviewZoomAsync(.2);await editor.SetSourceAsync(null,null);await pending;
        Assert.IsNull(editor.SourceImage);Assert.IsNull(editor.MatchedImage);
    });
    [TestMethod]
    public Task StopCancelsPendingActualSizeBeforeItCanStartAnotherRender() => RunSta(async()=>
    {
        var full=new HighBitDepthImageBuffer(1800,2,Enumerable.Repeat(.4f,1800*2*3).ToArray(),"16");
        var master=new FrozenRawMaster(System.IO.Path.Combine(System.IO.Path.GetTempPath(),"synthetic.raw"),"fixture",Guid.NewGuid(),full);
        var pipeline=new RawMatchTiff16ProductPipeline(new RAWSelectionAssistant.Core.Services.RawToJpeg.LibRawDecoder());var proxy=pipeline.PreviewMaster(full,1600);
        using var editor=new TetherReferenceModeViewModel(allowReferenceManagement:true);editor.Enabled=true;
        editor.ApplyTargetSnapshot(null,null,new([new(Guid.NewGuid(),ColorStudioNodeType.WhiteBalance,"WB")],ProcessingVersion:2),false);
        await editor.SetSourceAsync(Guid.NewGuid(),RawDisplayBitmapAdapter.ToBitmap(proxy.ToVisualRgb24()),rawPreviewMaster:proxy,frozenRawMaster:master);
        var before=editor.MatchedImage;var pending=editor.SetPreviewZoomAsync(1);editor.StopProcessing();await pending;
        Assert.AreSame(before,editor.MatchedImage);Assert.AreEqual(1600,editor.SourceImage!.PixelWidth);Assert.IsFalse(editor.IsDetailPreviewRequested);
        await editor.SetPreviewZoomAsync(1);Assert.AreEqual(1800,editor.MatchedImage!.PixelWidth,"A later explicit 100% can retry.");
    });
    [TestMethod]
    public Task DowngradeRejectsLateFullRenderEvenWhenProviderIgnoresCancellation() => RunSta(async()=>
    {
        using var full=new HighBitDepthImageBuffer(1800,2,Enumerable.Repeat(.4f,1800*2*3).ToArray(),"16");
        var master=new FrozenRawMaster("synthetic.raw","fixture",Guid.NewGuid(),full);
        var pipeline=new RawMatchTiff16ProductPipeline(new RAWSelectionAssistant.Core.Services.RawToJpeg.LibRawDecoder());using var proxy=pipeline.PreviewMaster(full,1600);
        var proxyBitmap=RawDisplayBitmapAdapter.ToBitmap(proxy.ToVisualRgb24());using var editor=new TetherReferenceModeViewModel(allowReferenceManagement:true);editor.Enabled=true;
        editor.ApplyTargetSnapshot(null,null,new([new(Guid.NewGuid(),ColorStudioNodeType.WhiteBalance,"WB")],ProcessingVersion:2),false);
        await editor.SetSourceAsync(Guid.NewGuid(),proxyBitmap,rawPreviewMaster:proxy,frozenRawMaster:master);
        var started=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);var release=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        editor.PostProcessor=async(image,_)=>{if(image.PixelWidth==1800){started.TrySetResult();await release.Task;}return image;};
        var fullWork=editor.SetPreviewZoomAsync(1);await started.Task.WaitAsync(TimeSpan.FromSeconds(10));
        var proxyWork=editor.SetPreviewZoomAsync(.2);Assert.AreSame(proxyBitmap,editor.SourceImage,"Proxy is restored before debounce while the retired provider is still in flight.");
        await proxyWork;var current=editor.MatchedImage;Assert.AreEqual(1600,current!.PixelWidth);
        release.TrySetResult();await fullWork;
        Assert.AreSame(current,editor.MatchedImage,"Late retired full result cannot replace current proxy result.");Assert.AreSame(proxyBitmap,editor.SourceImage);Assert.IsFalse(editor.IsDetailPreviewRequested);
        editor.PostProcessor=null;await editor.SetPreviewZoomAsync(1);Assert.AreEqual(1800,editor.SourceImage!.PixelWidth);Assert.AreEqual(1800,editor.MatchedImage!.PixelWidth);
    });
    [TestMethod]
    public Task PhysicalSamplingThresholdAndNonRawSourceRemainUnchanged() => RunSta(async()=>
    {
        using var full=new HighBitDepthImageBuffer(1800,2,Enumerable.Repeat(.4f,1800*2*3).ToArray(),"16");var master=new FrozenRawMaster("synthetic.raw","fixture",Guid.NewGuid(),full);
        var pipeline=new RawMatchTiff16ProductPipeline(new RAWSelectionAssistant.Core.Services.RawToJpeg.LibRawDecoder());using var proxy=pipeline.PreviewMaster(full,1600);var bitmap=RawDisplayBitmapAdapter.ToBitmap(proxy.ToVisualRgb24());
        using var editor=new TetherReferenceModeViewModel(allowReferenceManagement:true);await editor.SetSourceAsync(null,bitmap,rawPreviewMaster:proxy,frozenRawMaster:master,render:false);
        await editor.SetPreviewZoomAsync(.6,1);Assert.IsFalse(editor.IsDetailPreviewRequested);Assert.AreSame(bitmap,editor.SourceImage);
        await editor.SetPreviewZoomAsync(.6,1.5);Assert.IsTrue(editor.IsDetailPreviewRequested);Assert.AreEqual(1800,editor.SourceImage!.PixelWidth);
        await editor.SetPreviewZoomAsync(.2,1.5);Assert.IsFalse(editor.IsDetailPreviewRequested);Assert.AreSame(bitmap,editor.SourceImage);
        await editor.SetSourceAsync(null,bitmap,render:false);await editor.SetPreviewZoomAsync(1);Assert.AreSame(bitmap,editor.SourceImage,"Non-RAW source is not replaced by the detail adapter.");
    });

}
