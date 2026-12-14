using System.Text.Json;
using RAWSelectionAssistant.Core.Services.Color;
using RAWSelectionAssistant.Core.Services.Projects;
namespace RAWSelectionAssistant.Tests;

[TestClass][DoNotParallelize]
public sealed class Rc6GraphIncrementalTests
{
    static ColorAdjustmentStackNode Node(string name,double ev=0)=>new(Guid.NewGuid(),ColorStudioNodeType.BasicTone,name,NumericParameters:new Dictionary<string,double>{{"exposure",ev}});
    static HighBitDepthImageBuffer Input()=>new(8,4,Enumerable.Range(0,96).Select(i=>(i%37)/50f).ToArray());
    static ColorAdjustmentStack Parallel()
    {
        var a=Node("shared",.1);var b=Node("left",.2);var c=Node("right",-.3);var mix=new ColorAdjustmentStackNode(Guid.NewGuid(),ColorStudioNodeType.GraphMix,"mix"){CompositeVersion=1,Opacity=.35};var end=Node("end",.05);var nodes=new[]{a,b,c,mix,end};
        return new(nodes,ProcessingVersion:2){Graph=StudioNodeGraph.FromSerial(nodes) with{Version=2,Edges=[new(StudioNodeGraph.Source,"rgb",a.Id,"rgb"),new(a.Id,"rgb",b.Id,"rgb"),new(a.Id,"rgb",c.Id,"rgb"),new(b.Id,"rgb",mix.Id,"base"),new(c.Id,"rgb",mix.Id,"layer"),new(mix.Id,"rgb",end.Id,"rgb"),new(end.Id,"rgb",StudioNodeGraph.Output,"rgb")]}};
    }
    [TestMethod]public void EditingMiddleBranchKeepsSharedAndSiblingPixelsAndInvalidatesOnlyDownstream()
    {
        var s=Parallel();using var source=Input();using var cache=new GraphInteractiveCache();var calls=new Dictionary<Guid,int>();
        HighBitDepthImageBuffer Run(ColorAdjustmentStack stack)=>StudioGraphRenderer.Render(source,stack,(i,n)=>{calls[n.Id]=calls.GetValueOrDefault(n.Id)+1;return ColorStudioRenderPipeline.ApplyPointEffect(i,n);},interactiveCache:cache,interactiveContext:"owned-source/profile/geometry/v1");
        using var first=Run(s);var changed=s with{Nodes=s.Nodes.Select((n,i)=>i==1?n with{NumericParameters=new Dictionary<string,double>{{"exposure",.7}}}:n).ToArray()};
        using var next=Run(changed);using var oracle=StudioGraphRenderer.Render(source,changed,(i,n)=>ColorStudioRenderPipeline.ApplyPointEffect(i,n));CollectionAssert.AreEqual(oracle.Rgb32.ToArray(),next.Rgb32.ToArray());
        Assert.AreEqual(1,calls[s.Nodes[0].Id]);Assert.AreEqual(2,calls[s.Nodes[1].Id]);Assert.AreEqual(1,calls[s.Nodes[2].Id]);Assert.AreEqual(2,calls[s.Nodes[4].Id]);Assert.AreEqual(2L,cache.Hits);
        var endChanged=changed with{Nodes=changed.Nodes.Select((n,i)=>i==4?n with{NumericParameters=new Dictionary<string,double>{{"exposure",-.4}}}:n).ToArray()};using var final=Run(endChanged);Assert.AreEqual(2,calls[s.Nodes[1].Id]);Assert.AreEqual(3,calls[s.Nodes[4].Id]);
    }
    [TestMethod]public void ProcessingVersionInvalidatesOtherwiseIdenticalDependencies()
    {
        var s=Parallel();using var source=Input();using var cache=new GraphInteractiveCache();int calls=0;
        HighBitDepthImageBuffer Run(ColorAdjustmentStack stack)=>StudioGraphRenderer.Render(source,stack,(i,n)=>{calls++;return i.Clone();},interactiveCache:cache,interactiveContext:"same");
        using var first=Run(s);int initial=calls;using var changed=Run(s with{ProcessingVersion=1});Assert.AreEqual(initial*2,calls,"A processing contract change cannot reuse old node outputs");
    }
    [TestMethod]public void UnknownCompiledMaskOrCoordinateDelegatesCannotReusePixels()
    {
        var a=Node("mask",1) with{CompositeVersion=1,Opacity=.5};var end=Node("end");var nodes=new[]{a,end};var s=new ColorAdjustmentStack(nodes,ProcessingVersion:2){Graph=StudioNodeGraph.FromSerial(nodes) with{Version=2}};using var source=Input();using var cache=new GraphInteractiveCache();int calls=0;
        HighBitDepthImageBuffer Run(double mask,string? dependencies=null)=>StudioGraphRenderer.Render(source,s,(i,n)=>{calls++;return ColorStudioRenderPipeline.ApplyPointEffect(i,n);},sourceCoordinate:(x,y)=>(x/8d,y/4d),masks:new Dictionary<Guid,Func<double,double,double>>{{a.Id,(_,_)=>mask}},interactiveCache:cache,interactiveContext:"same",interactiveDependencies:dependencies);
        using var none=Run(0);using var full=Run(1);Assert.AreEqual(4,calls);Assert.IsTrue(none.Rgb32.Span.ToArray().Zip(full.Rgb32.Span.ToArray()).Any(p=>p.First!=p.Second));Assert.AreEqual(0L,cache.Hits);
        using var knownNone=Run(0,"mask0/geometry1");using var knownFull=Run(1,"mask1/geometry1");CollectionAssert.AreEqual(full.Rgb32.ToArray(),knownFull.Rgb32.ToArray());using var reused=Run(1,"mask1/geometry1");Assert.AreEqual(9,calls);Assert.AreEqual(1L,cache.Hits);
    }
    [TestMethod]public void LabelsNamesLocksAndParameterInsertionOrderDoNotInvalidatePixelKey()
    {
        var a=Node("name") with{NumericParameters=new Dictionary<string,double>{{"exposure",.2},{"contrast",5}}};var key=GraphInteractiveCache.Key("source",a,["base:p"]);
        var ui=a with{Name="renamed",GraphLabel=4,UserLocked=true,SystemLocked=true,NumericParameters=new Dictionary<string,double>{{"contrast",5},{"exposure",.2}}};Assert.AreEqual(key,GraphInteractiveCache.Key("source",ui,["base:p"]));
        Assert.AreNotEqual(key,GraphInteractiveCache.Key("source",a with{Enabled=false},["base:p"]));Assert.AreNotEqual(key,GraphInteractiveCache.Key("source",a,["layer:p"]));
    }
    [TestMethod]public void LruRetainsRecentlyViewedSourceAndBorrowerSurvivesEvictionAndClear()
    {
        var before=StudioGlobalResources.AccountedBytes;
        using(var cache=new LeasedPreviewBufferCache(2))
        {
            using(var a=cache.StoreAndAcquire("a",Input())){}using(var b=cache.StoreAndAcquire("b",Input())){}
            using(var a=cache.Acquire("a")){Assert.IsNotNull(a);}using(var c=cache.StoreAndAcquire("c",Input())){}
            Assert.IsNull(cache.Acquire("b"));using var kept=cache.Acquire("a");Assert.IsNotNull(kept);var pixel=kept.Buffer.Rgb32.Span[1];cache.Clear();Assert.AreEqual(pixel,kept.Buffer.Rgb32.Span[1]);Assert.IsNull(cache.Acquire("a"));
        }
        Assert.AreEqual(before,StudioGlobalResources.AccountedBytes);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(()=>new LeasedPreviewBufferCache(0));
    }
    [TestMethod]public void AutoArrangementPreservesParallelRouteLocksPixelsAndSerializedReopen()
    {
        var s=Parallel();s=s with{Nodes=s.Nodes.Select((n,i)=>i==2?n with{UserLocked=true}:n).ToArray()};var g=s.Graph!;var locked=g.Positions.Single(p=>p.NodeId==s.Nodes[2].Id);var arranged=g.AutoArrange(s.Nodes);
        CollectionAssert.AreEqual(g.Edges.ToArray(),arranged.Edges.ToArray());CollectionAssert.AreEqual(g.RoutedIds(s.Nodes).ToArray(),arranged.RoutedIds(s.Nodes).ToArray());Assert.AreEqual(locked,arranged.Positions.Single(p=>p.NodeId==locked.NodeId));Assert.AreEqual(JsonSerializer.Serialize(arranged),JsonSerializer.Serialize(arranged.AutoArrange(s.Nodes)),"Arrangement must be stable");
        using var input=Input();using var before=StudioGraphRenderer.Render(input,s,(i,n)=>ColorStudioRenderPipeline.ApplyPointEffect(i,n));var schema=new ColorStudioSchemeV2(Guid.NewGuid(),"arranged",s with{Graph=arranged},DateTimeOffset.UnixEpoch);var reopened=ColorStudioSchemeSerializer.Deserialize(ColorStudioSchemeSerializer.Serialize(schema));using var after=StudioGraphRenderer.Render(input,reopened.Stack,(i,n)=>ColorStudioRenderPipeline.ApplyPointEffect(i,n));CollectionAssert.AreEqual(before.Rgb32.ToArray(),after.Rgb32.ToArray());
    }
}
