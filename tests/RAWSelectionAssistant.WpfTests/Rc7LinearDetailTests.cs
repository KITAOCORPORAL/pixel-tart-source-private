using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using RAWSelectionAssistant.Core.Services.Color;
using RAWSelectionAssistant.Core.Services.Color.ControlledIcc;
using RAWSelectionAssistant.Core.Services.Export;
using RAWSelectionAssistant.Core.Services.Projects;
using RAWSelectionAssistant.Services;
using RAWSelectionAssistant.ViewModels;
using RAWSelectionAssistant.Views;
using static RAWSelectionAssistant.WpfTests.RuntimeCorrectionWpfTests;
namespace RAWSelectionAssistant.WpfTests;

[TestClass,DoNotParallelize]
public sealed class Rc7LinearDetailTests
{
    static byte[] Rgb(BitmapSource source)
    {
        var converted=new FormatConvertedBitmap(source,PixelFormats.Rgb24,null,0);
        var data=new byte[converted.PixelWidth*converted.PixelHeight*3];
        converted.CopyPixels(data,converted.PixelWidth*3,0);return data;
    }
    [TestMethod]
    public Task LocalExposureHasDifferentBeforeAndAfterInPhotoPageTilesAfterReopening() => RunSta(async ()=>
    {
        EnsureTestApplication();
        using var root=new TestDirectory();
        var path=Path.Combine(root.Path,"rgb.tif");var project=Path.Combine(root.Path,"detail.ptstudio.json");
        using var cms=new LcmsRgbEngine();
        var samples=Enumerable.Range(0,128*96*3).Select(i=>.2f+.002f*(i%80)).ToArray();
        using var pixels=new HighBitDepthImageBuffer(128,96,samples);
        await AtomicTiffWriter.WriteRgb48Async(path,pixels,new(IccProfile:cms.StandardProfile("sRGB").Bytes()));
        string saved;
        using(var model=new ReferenceColorWorkspaceViewModel(new CompanyViewingMeasurementsTests.Dialogs()))
        {
            Assert.IsTrue(await model.LoadTargetAsync(path),model.StatusText);
            Assert.IsTrue(await model.CreateLinearGraphVariantAsync(LinearGraphV8.Ap1),model.StatusText);
            var exposure=ColorStudioToolCatalog.GetParameters(ColorStudioNodeType.BasicTone).Single(p=>p.Key=="exposure");
            model.Editor.SetToolParameter(exposure,1);
            Assert.IsTrue(model.Editor.AddParallelGraphBranch(),model.Editor.StatusText);
            model.Editor.SetToolParameter(exposure,.5);
            await model.RawLocalPreviewWork;
            saved=JsonSerializer.Serialize(model.ActiveTarget!.RawDefinition);
            Assert.AreEqual(8,model.ActiveTarget.RawDefinition!.LocalEdits!.Stack.ProcessingVersion);
            await model.SaveSessionAsync(project);
        }
        using var restored=new ReferenceColorWorkspaceViewModel(new CompanyViewingMeasurementsTests.Dialogs());
        await restored.LoadSessionAsync(project);
        Assert.AreEqual(saved,JsonSerializer.Serialize(restored.ActiveTarget!.RawDefinition));
        var page=new PhotoGradePageView{DataContext=restored};
        var viewport=(ColorStudioImageViewport)page.FindName("PhotoViewport");
        await restored.UpdateProfessionalViewportAsync(new Rect(0,0,128,96),20,1);
        var tile=restored.Editor.IndependentDetailTiles.Single();
        Assert.IsFalse(Rgb(tile.Before).SequenceEqual(Rgb(tile.After)),"Local exposure was incorrectly reused on the before side.");
        Assert.AreSame(restored.Editor.IndependentDetailTiles,viewport.Tiles,"Visible page needs the actual native tiles.");
        var d=restored.ActiveTarget.RawDefinition!;var master=restored.ActiveTarget.LinearRawMaster!;
        using var before=DocumentWorkingRendererV2.Preview(master,d with{LocalEdits=null},0,default);
        using var after=DocumentWorkingRendererV2.Preview(master,d,0,default);
        CollectionAssert.AreEqual(before.ToVisualRgb24().Rgb24.ToArray(),Rgb(tile.Before));
        CollectionAssert.AreEqual(after.ToVisualRgb24().Rgb24.ToArray(),Rgb(tile.After));
        foreach(var format in new[]{StudioExportFormat.Tiff,StudioExportFormat.Jpeg})
        {
            var output=Path.Combine(root.Path,format==StudioExportFormat.Tiff?"full.tif":"full.jpg");
            await ProfessionalRawExport.WriteAsync(master,d,output,format,default);
            var report=DocumentColorWorkflowV1.Inspect(output,master,d,format);
            Assert.AreEqual(128,report.Width);Assert.AreEqual(96,report.Height);
        }
        restored.Editor.ProfessionalGroupEnabled=false;
        Assert.IsEmpty(restored.Editor.IndependentDetailTiles,"Old output tile survived an edit");
        await restored.RawLocalPreviewWork;
        page.DataContext=null;
    });
    private sealed class TestDirectory : IDisposable
    {
        public string Path {get;}=Directory.CreateTempSubdirectory("pv8-tile-").FullName;
        public void Dispose()=>Directory.Delete(Path,true);
    }
}
