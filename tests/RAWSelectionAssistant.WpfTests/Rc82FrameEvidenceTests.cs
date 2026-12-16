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
            e.SetToolParameter(parameter,20);await Settle(e);var reused=e.FrameEvidenceFor(e.MatchedImage!);Assert.IsNotNull(reused);Assert.IsTrue(reused.CacheHit);Assert.AreEqual(first.RecipeSha256,reused.RecipeSha256);Assert.IsGreaterThan(second.Publication,reused.Publication);Assert.IsGreaterThanOrEqualTo(reused.RenderStartedTicks,reused.PublishedTicks);
            e.FilmProfileAmount=35;await Settle(e);var filmChanged=e.FrameEvidenceFor(e.MatchedImage!);Assert.IsNotNull(filmChanged);Assert.AreNotEqual(reused.RecipeSha256,filmChanged.RecipeSha256,"Film snapshot is part of effective recipe even when film disabled.");
            Environment.SetEnvironmentVariable("GUANGJING_PREVIEW_TRACE",null);e.SetToolParameter(parameter,75);await Settle(e);Assert.IsNull(e.FrameEvidenceFor(e.MatchedImage!),"Disabled diagnostics must not attach evidence to a new frame.");
        }finally{Environment.SetEnvironmentVariable("GUANGJING_PREVIEW_TRACE",priorTrace);Environment.SetEnvironmentVariable("PIXEL_TART_ISOLATED_RUNTIME",priorIsolated);}
    });
    [TestMethod] public async Task AuthorizedRawHighlightProbeCoverageDiagnosis()
    {
        if(await Rc82RawProcessFixture.RunIfParent<Rc82FrameEvidenceTests>(nameof(AuthorizedRawHighlightProbeCoverageDiagnosis)))return;
        var path=Environment.GetEnvironmentVariable("KITAO_RC82_HIGHLIGHT_SOURCE");var output=Environment.GetEnvironmentVariable("KITAO_RC82_HIGHLIGHT_OUTPUT");
        if(string.IsNullOrEmpty(path)||string.IsNullOrEmpty(output)){Assert.Inconclusive("Explicit authorized RAW copy and isolated result required");return;}
        var pipeline=new RawMatchTiff16ProductPipeline(new RAWSelectionAssistant.Core.Services.RawToJpeg.LibRawDecoder());using var master=await pipeline.DecodeMasterAsync(path);using var proxy=pipeline.PreviewMaster(master,800);var reports=new List<object>();byte[]? prior=null;
        foreach(var value in new[]{0d,10,30,50,70})
        {
            var stack=new ColorAdjustmentStack([new(Guid.Parse("772ea650-2e5e-4003-b4fc-00377027bb6a"),ColorStudioNodeType.BasicTone,"Highlight",NumericParameters:new Dictionary<string,double>{{"highlights",value}})],ProcessingVersion:2);
            var watch=System.Diagnostics.Stopwatch.StartNew();var result=pipeline.Render(proxy,null,stack);using var rendered=result.ProcessingPixels;var rgb=result.Pixels.Rgb24.ToArray();int[][] points=[[20,22],[38,40],[47,54],[63,68],[78,81]];var probes=points.SelectMany(p=>rgb.AsSpan(((result.Pixels.Height*p[1]/100)*result.Pixels.Width+result.Pixels.Width*p[0]/100)*3,3).ToArray()).ToArray();
            reports.Add(new{value,elapsedMs=watch.Elapsed.TotalMilliseconds,width=result.Pixels.Width,height=result.Pixels.Height,hash=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(rgb)),legacy15Channels=probes.Select(b=>(int)b).ToArray(),changedChannelsFromPrior=prior is null?0:rgb.Zip(prior,(a,b)=>a!=b?1:0).Sum()});prior=rgb;
        }
        await File.WriteAllTextAsync(output,System.Text.Json.JsonSerializer.Serialize(new{scope="Product CPU render of explicit authorized RAW copy; offscreen, no UI latency claim",rows=reports},new System.Text.Json.JsonSerializerOptions{WriteIndented=true}));Assert.HasCount(5,reports);
    }
    private static async Task Settle(TetherReferenceModeViewModel e){var until=DateTime.UtcNow.AddSeconds(15);do{await Task.Delay(20);}while(!e.IsSettled&&DateTime.UtcNow<until);Assert.IsTrue(e.IsSettled);Assert.IsNotNull(e.MatchedImage);}
}
