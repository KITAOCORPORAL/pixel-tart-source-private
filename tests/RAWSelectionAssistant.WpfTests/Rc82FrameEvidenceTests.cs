using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using RAWSelectionAssistant.Core.Services.Projects;
using RAWSelectionAssistant.ViewModels;
using static RAWSelectionAssistant.WpfTests.RuntimeCorrectionWpfTests;
namespace RAWSelectionAssistant.WpfTests;
[TestClass,DoNotParallelize]
public sealed class Rc82FrameEvidenceTests
{
    [TestMethod] public Task PublishedBitmapEvidenceTracksActualRecipeAndCacheReuse()=>RunSta(async()=>
    {
        EnsureTestApplication();var root=Path.Combine(Path.GetTempPath(),"rc82-frame-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(root);
        var priorTrace=Environment.GetEnvironmentVariable("GUANGJING_PREVIEW_TRACE");var priorIsolated=Environment.GetEnvironmentVariable("PIXEL_TART_ISOLATED_RUNTIME");
        Environment.SetEnvironmentVariable("PIXEL_TART_ISOLATED_RUNTIME","1");Environment.SetEnvironmentVariable("GUANGJING_PREVIEW_TRACE",root);
        try{
            using var e=new TetherReferenceModeViewModel(new ReferenceLookStore(root));var bytes=Enumerable.Repeat((byte)225,90*60*3).ToArray();var source=BitmapSource.Create(90,60,96,96,PixelFormats.Rgb24,null,bytes,270);source.Freeze();
            await e.SetSourceAsync(Guid.NewGuid(),source,render:false);e.Enabled=true;e.AddGraphSerialNode("BasicTone");await Settle(e);
            var parameter=ColorStudioToolCatalog.Parameters.Single(p=>p.NodeType==ColorStudioNodeType.BasicTone&&p.Key=="highlights");
            e.SetToolParameter(parameter,20);await Settle(e);var first=e.FrameEvidenceFor(e.MatchedImage!);Assert.IsNotNull(first);Assert.IsFalse(first.Interactive);Assert.AreEqual(first.InputRevision,first.LatestInputAtPublication);
            e.SetToolParameter(parameter,60);await Settle(e);var second=e.FrameEvidenceFor(e.MatchedImage!);Assert.IsNotNull(second);Assert.IsGreaterThan(first.Publication,second.Publication);Assert.AreNotEqual(first.RecipeSha256,second.RecipeSha256);
            e.SetToolParameter(parameter,20);await Settle(e);var reused=e.FrameEvidenceFor(e.MatchedImage!);Assert.IsNotNull(reused);Assert.IsTrue(reused.CacheHit);Assert.AreEqual(first.RecipeSha256,reused.RecipeSha256);Assert.IsGreaterThan(second.Publication,reused.Publication);Assert.IsTrue(reused.PublishedTicks>=reused.RenderStartedTicks);
        }finally{Environment.SetEnvironmentVariable("GUANGJING_PREVIEW_TRACE",priorTrace);Environment.SetEnvironmentVariable("PIXEL_TART_ISOLATED_RUNTIME",priorIsolated);}
    });
    private static async Task Settle(TetherReferenceModeViewModel e){var until=DateTime.UtcNow.AddSeconds(15);do{await Task.Delay(20);}while(!e.IsSettled&&DateTime.UtcNow<until);Assert.IsTrue(e.IsSettled);Assert.IsNotNull(e.MatchedImage);}
}
