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
public sealed class Rc7Rgb48EntryTests
{
    [TestMethod]
    public Task CanImportOurEmbeddedProfileTiffWithoutLosingRgb16Precision()=>RunSta(async ()=>
    {
        EnsureTestApplication();
        var path=Path.Combine(Path.GetTempPath(),"rgb48-"+Guid.NewGuid().ToString("N")+".tif");
        try
        {
            using var cms=new LcmsRgbEngine();
            var samples=Enumerable.Range(0,128*96*3).Select(i=>.2f+.0001f*(i%80)).ToArray();
            using var pixels=new HighBitDepthImageBuffer(128,96,samples);
            await AtomicTiffWriter.WriteRgb48Async(path,pixels,new(IccProfile:cms.StandardProfile("sRGB").Bytes()));
            var loaded=StudioQuickExport.LoadPreviewSource(path);
            Assert.IsGreaterThan(32,loaded.Format.BitsPerPixel);
            var rgba=new FormatConvertedBitmap(loaded,PixelFormats.Rgba64,null,0);
            var words=new ushort[128*96*4]; rgba.CopyPixels(words,128*8,0);
            Assert.IsGreaterThan(60,Enumerable.Range(0,80).Select(i=>words[i*4]).Distinct().Count());
            Assert.IsTrue(Enumerable.Range(0,128*96).All(i=>words[i*4+3]==65535));
            using var model=new ReferenceColorWorkspaceViewModel(new CompanyViewingMeasurementsTests.Dialogs());
            Assert.IsTrue(await model.LoadTargetAsync(path),model.StatusText);
        }
        finally { File.Delete(path); }
    });
}
