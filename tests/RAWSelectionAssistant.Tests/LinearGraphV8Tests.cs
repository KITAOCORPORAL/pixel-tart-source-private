using System.Numerics;
using RAWSelectionAssistant.Core.Services.Color.ControlledIcc;
using System.Text.Json;
using RAWSelectionAssistant.Core.Services.Color;
using RAWSelectionAssistant.Core.Services.Projects;
namespace RAWSelectionAssistant.Tests;

[TestClass]
public sealed class LinearGraphV8Tests
{
    private static ColorAdjustmentStackNode Tone(double ev) => new(Guid.NewGuid(),ColorStudioNodeType.BasicTone,"EV",
        NumericParameters:new Dictionary<string,double>{{"exposure",ev}}) { CompositeVersion=1,WideToolVersion=2 };
    private static ColorAdjustmentStack Stack(string space,params ColorAdjustmentStackNode[] nodes) => new(nodes,WorkingSpace:space,ProcessingVersion:8);
    private static Vector3 Run(ColorAdjustmentStack stack,Vector3 input,double x=.5)
    {
        var plan=new LinearGraphV8(stack,1);
        return plan.Evaluate(input,x,.5,new Vector3[plan.Slots]);
    }
    private static void Close(Vector3 expected,Vector3 actual,float tolerance=.000004f) =>
        Assert.IsTrue(Vector3.Distance(expected,actual)<tolerance,$"Expected {expected}, got {actual}");
    private static ColorAdjustmentStack Pair(string space, StudioLayerBlend blend=StudioLayerBlend.Normal)
    {
        var common=Tone(1);var left=Tone(-1);var right=Tone(1);
        var mix=new ColorAdjustmentStackNode(Guid.NewGuid(),ColorStudioNodeType.GraphMix,"合流"){CompositeVersion=2,Blend=blend,Opacity=.25};
        var stack=Stack(space,common,right,mix,left);
        var graph=StudioNodeGraph.FromSerial(stack.Nodes) with{Version=2,Edges=[
            new(StudioNodeGraph.Source,"rgb",common.Id,"rgb"),new(common.Id,"rgb",left.Id,"rgb"),
            new(common.Id,"rgb",right.Id,"rgb"),new(right.Id,"rgb",mix.Id,"layer"),
            new(left.Id,"rgb",mix.Id,"base"),new(mix.Id,"rgb",StudioNodeGraph.Output,"rgb")]};
        return stack with{Graph=graph};
    }
    [TestMethod,DataRow(LinearGraphV8.Romm),DataRow(LinearGraphV8.SRgb),DataRow(LinearGraphV8.Ap1)]
    public void ExtendedValuesSurviveSerializationAndSingleApplicationOfExposure(string id)
    {
        Vector3 input=new(-.2f,.18f,1.25f);
        Close(input*2,Run(Stack(id,Tone(1)),input));
        var pair=Pair(id);var saved=JsonSerializer.Deserialize<ColorAdjustmentStack>(JsonSerializer.Serialize(pair))!;
        Close(input*1.75f,Run(saved,input));
        Close(input*1.375f,Run(pair with{Graph=pair.Graph! with{GroupAmount=.5}},input));
        Close(input,Run(pair with{Graph=pair.Graph! with{GroupEnabled=false}},input));
        Close(input,Run(pair with{Graph=pair.Graph! with{Edges=pair.Graph.Edges.Skip(1).ToArray()}},input));
        Close(input,Run(pair with{Nodes=pair.Nodes.Select(n=>n.Type==ColorStudioNodeType.GraphMix?n with{Enabled=false}:n).ToArray()},input));
    }
    [TestMethod,DataRow(StudioLayerBlend.Multiply,.16f),DataRow(StudioLayerBlend.Screen,.84f),
     DataRow(StudioLayerBlend.Darken,.2f),DataRow(StudioLayerBlend.Lighten,.8f),DataRow(StudioLayerBlend.Normal,.8f)]
    public void TwoPortMathUsesExtendedLinearRgb(StudioLayerBlend mode,float mixed)
    {
        foreach(var space in new[]{LinearGraphV8.Romm,LinearGraphV8.Ap1,LinearGraphV8.SRgb})
            Close(new(.15f+.25f*mixed),Run(Pair(space,mode),new(.2f)));
    }
    [TestMethod]
    public void MixedColorsReallyUseSpacePrimariesAndBradford()
    {
        // Independent Colour 0.4.6 reference (see evidence/linear/results.json).
        Vector3 input=new(.84f,.14f,.02f);
        foreach(var (id,expected) in new (string,Vector3)[]{(LinearGraphV8.Ap1,new(1.443304008f,0.163851669f,0.008828840f)),
            (LinearGraphV8.SRgb,new(1.986557613f,0.357434169f,0.058319197f)),
            (LinearGraphV8.Romm,new(1.335600000f,0.124600000f,0.015400000f))})
            Close(expected,Run(Pair(id,StudioLayerBlend.Multiply),input));
        var wb=new ColorAdjustmentStackNode(Guid.NewGuid(),ColorStudioNodeType.WhiteBalance,"相对冷暖",NumericParameters:new Dictionary<string,double>{{"temperature",20},{"tint",10}}){WideToolVersion=2};
        foreach(var (id,expected) in new (string,Vector3)[]{(LinearGraphV8.Ap1,new(0.857438606f,0.140740484f,0.019754244f)),
            (LinearGraphV8.SRgb,new(0.858102625f,0.140785162f,0.019761322f)),
            (LinearGraphV8.Romm,new(0.855953233f,0.140634756f,0.019729798f))}) Close(expected,Run(Stack(id,wb),input));
    }
    [TestMethod]
    public void IndependentMaskHueAndLinearYIntersectBeforeMix()
    {
        var tone=Tone(1) with{Opacity=.5,LocalMask=new([new([new(.5,.5)],.15,.5,1,1)]),NumericParameters=new Dictionary<string,double>{
            {"keyHueOn",1},{"keyHue",358},{"keyRadius",10},{"keyLow",.1},{"keyHigh",.4},{"keyYOn",1},{"exposure",1}}};
        var stack=Stack(LinearGraphV8.Romm,tone);
        Close(new(1.5f,0,0),Run(stack,new(1,0,0)));
        Close(Vector3.UnitX,Run(stack,Vector3.UnitX,.95));
        Close(new(.2f),Run(stack,new(.2f))); Close(new(.25f,.2501f,.25f),Run(stack,new(.25f,.2501f,.25f)));
        Close(new(.02f,0,0),Run(stack,new(.02f,0,0)));Close(new(0,.35f,0),Run(stack,new(0,.35f,0)));
    }
    [TestMethod]
    public void AllSupportedToneControlsAreLiveAndSingleGainMaintainsChannelRatios()
    {
        foreach(var key in new[]{"contrast","shadows","highlights","blacks","whites","saturation"})
        {
            var n=Tone(0) with{NumericParameters=new Dictionary<string,double>{{key,70}}};
            Vector3 input=new(.65f,.4f,.12f);var output=Run(Stack(LinearGraphV8.Ap1,n),input);
            Assert.IsGreaterThan(.0001f,Vector3.Distance(input,output),key);
            if(key!="saturation")Assert.AreEqual(input.X/input.Z,output.X/output.Z,.00002,key);
            else Close(new(.25f),Run(Stack(LinearGraphV8.Ap1,n),new(.25f)));
        }
    }
    [TestMethod]
    public void RejectsWrongDomainsVersionsNonfiniteAndLegacyCallbacks()
    {
        var stack=Pair(LinearGraphV8.Ap1);
        Assert.Throws<ArgumentException>(()=>(stack with{WorkingSpace="sRGB"}).Normalize());
        Assert.Throws<ArgumentException>(()=>(stack with{ProcessingVersion=2}).Normalize());
        Assert.Throws<InvalidDataException>(()=>Run(Stack(LinearGraphV8.SRgb,Tone(14)),Vector3.One));
        Assert.Throws<InvalidDataException>(()=>Run(stack,new(float.NaN)));
        Assert.Throws<InvalidDataException>(()=>new ProfessionalRawDefinition{LocalEdits=new(stack)}.Validate());
        Assert.Throws<InvalidDataException>(()=>(RawWideOutputTests.Definition() with{ExposureEv=1,LocalEdits=new(stack)}).Validate());
        Assert.Throws<NotSupportedException>(()=>Stack(LinearGraphV8.SRgb,Tone(0)).SyncSelectedFrom(stack,new HashSet<Guid>()));
        using var display=new HighBitDepthImageBuffer(1,1,new float[3]);
        Assert.Throws<NotSupportedException>(()=>StudioGraphRenderer.Render(display,stack,(_,_)=>throw new AssertFailedException()));
        Assert.Throws<OperationCanceledException>(()=>new LinearGraphV8(stack,1,new(true)));
    }
    [TestMethod]
    public void ProxyReusesOnlyUnchangedParentsAndMatchesFrozenFullBands()
    {
        var stack=Pair(LinearGraphV8.Ap1);var d=RawWideOutputTests.Definition() with{LocalEdits=new(stack)};
        var raw=RawWideOutputTests.Master(RawWideOutputV1.BaseDefinition(d));using var original=raw.Image;
        var m=RawWideOutputV1.ConvertMaster(raw,d);using var owner=m.Image;using var cache=new GraphInteractiveCache();
        float[] Render(ProfessionalRawDefinition recipe,GraphInteractiveCache? use)
        {
            using var view=DocumentWorkingRendererV2.Preview(m,recipe,800,default,use);return view.Rgb32.ToArray();
        }
        var first=Render(d,cache);Assert.AreEqual(3L,cache.Misses);Assert.AreEqual(0L,cache.Hits);
        CollectionAssert.AreEqual(Render(d,null),first);
        var changed=d with{LocalEdits=new(stack with{Nodes=stack.Nodes.Select(n=>n.Type==ColorStudioNodeType.GraphMix?n with{Opacity=.8}:n).ToArray()})};
        var second=Render(changed,cache);Assert.AreEqual(3L,cache.Hits);Assert.IsFalse(first.SequenceEqual(second));
        CollectionAssert.AreEqual(Render(JsonSerializer.Deserialize<ProfessionalRawDefinition>(JsonSerializer.Serialize(changed))!,null),second);
        var branch=d with{LocalEdits=new(stack with{Nodes=stack.Nodes.Select(n=>n.Id==stack.Nodes[1].Id?n with{Enabled=false}:n).ToArray()})};
        CollectionAssert.AreEqual(Render(branch,null),Render(branch,cache));Assert.AreEqual(5L,cache.Hits);Assert.AreEqual(4L,cache.Misses);
        var other=d with{LocalEdits=new(stack with{WorkingSpace=LinearGraphV8.SRgb})};
        CollectionAssert.AreEqual(Render(other,null),Render(other,cache));Assert.AreEqual(7L,cache.Misses);
        var flip=d with{Geometry=new(FlipHorizontal:true)};
        CollectionAssert.AreEqual(Render(flip,null),Render(flip,cache));Assert.AreEqual(10L,cache.Misses);
        using var roi=DocumentWorkingRendererV2.Region(m,d,1,2,3,2,default);
        using var all=DocumentWorkingRendererV2.Region(m,d,0,0,12,8,default);
        CollectionAssert.AreEqual(roi.Rgb32.Span[..9].ToArray(),all.Rgb32.Span.Slice(75,9).ToArray());
    }
    [TestMethod,DataRow(91,53,17),DataRow(53,91,17),DataRow(71,43,1),DataRow(63,31,63)]
    public void ReusedPreviewRowsMatchAreaIntegralOfFullLinearDag(int width,int height,int edge)
    {
        var d=RawWideOutputTests.Definition() with{LocalEdits=new(Pair(LinearGraphV8.Ap1,StudioLayerBlend.Screen)),Geometry=new(FlipHorizontal:true)};
        var raw=RawWideOutputTests.Master(RawWideOutputV1.BaseDefinition(d),width,height);using var input=raw.Image;
        var m=RawWideOutputV1.ConvertMaster(raw,d);using var owner=m.Image;
        using var all=DocumentWorkingRendererV2.Region(m,d,0,0,width,height,default);
        using var preview=DocumentWorkingRendererV2.Preview(m,d,edge,default);
        int w=preview.Width,h=preview.Height;
        double rx=(double)width/w,ry=(double)height/h;
        var expected=new float[w*h*3];
        for(int y=0;y<h;y++)for(int x=0;x<w;x++)for(int c=0;c<3;c++)
        {
            double sum=0;
            for(int sy=(int)(y*ry);sy<Math.Min(height,Math.Ceiling((y+1)*ry));sy++)
            for(int sx=(int)(x*rx);sx<Math.Min(width,Math.Ceiling((x+1)*rx));sx++)
            {
                double wx=Math.Min(sx+1,(x+1)*rx)-Math.Max(sx,x*rx);
                double wy=Math.Min(sy+1,(y+1)*ry)-Math.Max(sy,y*ry);
                sum+=all.Rgb32.Span[(sy*width+sx)*3+c]*wx*wy;
            }
            expected[(y*w+x)*3+c]=(float)(sum/(rx*ry));
        }
        using var cms=new LcmsRgbEngine();using var display=cms.CreateTransform(d.ColorState!.Working,cms.StandardProfile("sRGB"));
        CollectionAssert.AreEqual(display.Convert(expected),preview.Rgb32.ToArray());
        Assert.Throws<OperationCanceledException>(()=>DocumentWorkingRendererV2.Preview(m,d,edge,new(true)));
    }
}
