using System.IO;
using RAWSelectionAssistant.Core.Services.Color;
using RAWSelectionAssistant.Core.Services.Color.ControlledIcc;
using RAWSelectionAssistant.Core.Services.Export;
using RAWSelectionAssistant.Core.Services.Projects;
using RAWSelectionAssistant.Services;
using static RAWSelectionAssistant.WpfTests.RuntimeCorrectionWpfTests;

namespace RAWSelectionAssistant.WpfTests;

[TestClass,DoNotParallelize]
public sealed class Rc7ManagedTiffTests
{
    [TestMethod]
    public Task StreamedReadbackRejectsWrongOrientationAndIccAndTruncation()=>RunSta(async()=>
    {
        var root=Directory.CreateTempSubdirectory("rc7-tiff-check-").FullName;
        using var cms=new LcmsRgbEngine();
        var srgb=cms.StandardProfile("sRGB");
        var d=InstantFilmJpegInput.Definition with{RenderedInputVersion=2,ColorState=new(srgb,srgb,srgb)};
        using var pixels=new HighBitDepthImageBuffer(11,7,new float[11*7*3]);
        string PathFor(string name)=>Path.Combine(root,name+".tif");
        await AtomicTiffWriter.WriteRgb48Async(PathFor("wrongRotation"),pixels,new(IccProfile:srgb.Bytes(),Orientation:8));
        await AtomicTiffWriter.WriteRgb48Async(PathFor("wrongIcc"),pixels,new(IccProfile:cms.StandardProfile("DisplayP3").Bytes()));
        await AtomicTiffWriter.WriteRgb48Async(PathFor("truncated"),pixels,new(IccProfile:srgb.Bytes()));
        using(var file=File.OpenWrite(PathFor("truncated")))file.SetLength(file.Length-1);
        foreach(var format in new[]{StudioExportFormat.Tiff,StudioExportFormat.Source})
            foreach(var name in new[]{"wrongRotation","wrongIcc","truncated"})
                Assert.Throws<InvalidDataException>(()=>DocumentColorWorkflowV1.InspectStructure(PathFor(name),d,11,7,format),name);
    });

    [TestMethod]
    public Task ManagedLinearTiffRoundTripsThroughIndependentWicAndCancellationNeverPublishes()=>RunSta(async()=>
    {
        var root=Directory.CreateTempSubdirectory("rc7-tiff-read-").FullName;
        using var cms=new LcmsRgbEngine();
        var srgb=cms.StandardProfile("sRGB");
        var d=InstantFilmJpegInput.Definition with{RenderedInputVersion=2,ColorState=new(srgb,cms.StandardProfile(LinearGraphV8.Romm),srgb,Version:2)};
        var source=Path.Combine(root,"input.tif");
        using var pixels=new HighBitDepthImageBuffer(117,53,Enumerable.Range(0,117*53*3).Select(i=>(i%111)/111f).ToArray());
        await AtomicTiffWriter.WriteRgb48Async(source,pixels,new(IccProfile:srgb.Bytes()));
        var m=await DocumentColorWorkflowV1.ReadAsync(source,d,default);using var owner=m.Image;
        foreach(var format in new[]{StudioExportFormat.Tiff,StudioExportFormat.Source})
        {
            var file=Path.Combine(root,format+".tif");
            var result=await DocumentColorWorkflowV1.WriteAsync(m,d,file,format,default);
            Assert.AreEqual(16,result.BitDepth);Assert.AreEqual(1,result.Orientation);Assert.IsFalse(result.PixelComparisonPerformed);
            Assert.AreEqual(0,DocumentColorWorkflowV1.Inspect(file,m,d,format).MaximumError);
            using var cancel=new CancellationTokenSource();var stopped=file+".stopped";
            await Assert.ThrowsAsync<OperationCanceledException>(()=>DocumentColorWorkflowV1.WriteAsync(m,d,stopped,format,cancel.Token,s=>{if(s=="Encoded")cancel.Cancel();}));
            Assert.IsFalse(File.Exists(stopped));Assert.HasCount(0,Directory.GetFiles(root,"*.cms-*"));
        }
    });
}
