using System.Numerics;
using System.Text.Json;
using RAWSelectionAssistant.Core.Services.Projects;

namespace RAWSelectionAssistant.Tests;

[TestClass]
public sealed class LinearCurveTests
{
    private static ColorAdjustmentStackNode Curve(string channel, params (double x,double y)[] points)
    {
        var values=new Dictionary<string,double>{{"pv8Curve",1},{channel+"_count",points.Length}};
        for(int i=0;i<points.Length;i++) {values[$"{channel}_x{i}"]=points[i].x;values[$"{channel}_y{i}"]=points[i].y;}
        return new(Guid.NewGuid(),ColorStudioNodeType.Curve,"曲线",NumericParameters:values);
    }
    private static LinearGraphV8 Graph(ColorAdjustmentStackNode node,string space=LinearGraphV8.Romm) =>
        new(new([node],WorkingSpace:space,ProcessingVersion:8),1);
    private static Vector3 Render(LinearGraphV8 graph,Vector3 input) => graph.Evaluate(input,.5,.5,new Vector3[graph.Slots]);

    [TestMethod]
    public void IdentityIsExactThroughAllDomainsIncludingHdrAndNegatives()
    {
        var node=Curve("rgb",(0,0),(.21,.21),(.49,.49),(1,1));
        foreach(var domain in new[]{LinearGraphV8.SRgb,LinearGraphV8.Romm,LinearGraphV8.Ap1})
        {
            var graph=Graph(node,domain);
            foreach(var input in new[]{new Vector3(-.2f,.18f,4.2f),new Vector3(1,.01f,.4f),new Vector3(.001f),Vector3.One,Vector3.Zero})
                Assert.AreEqual(input,Render(graph,input));
            Assert.IsNull(graph.ComputePlan,"Never silently elide an unsupported curve on DX12");
        }
    }

    [TestMethod]
    public void SingleChannelChangesOnlyThatChannelAndPreservesEndpointResiduals()
    {
        var graph=Graph(Curve("r",(0,.1),(.5,.4),(1,.9)));
        foreach(var (v,want) in new[]{(-.3f,-.26f),(0f,.04f),(1f,.64f),(4f,3.24f),(6f,5.24f)})
        {
            var actual=Render(graph,new(v,-.2f,2));
            Assert.AreEqual(want,actual.X,1e-6f);Assert.AreEqual(-.2f,actual.Y);Assert.AreEqual(2f,actual.Z);
        }
    }

    [TestMethod]
    public void ApprovedMiddleGrayLumaAndVersionedReopen()
    {
        var node=Curve("y",(0,0),(LinearCurveV1.MiddleGrayPosition,.25),(.5,.47),(1,.95));
        var restored=JsonSerializer.Deserialize<ColorAdjustmentStackNode>(JsonSerializer.Serialize(node))!;
        var graph=Graph(restored);
        Assert.AreEqual(.25f,Render(graph,new(.18f)).X,1e-6f);
        var source=new Vector3(.48f,.25f,.19f);var result=Render(graph,source);
        Assert.AreEqual(source.X-source.Y,result.X-result.Y,1e-6f);
        Assert.AreEqual(source.Y-source.Z,result.Y-result.Z,1e-6f);
        Assert.AreEqual(source,Render(Graph(node with{Enabled=false}),source));
        var half=Render(Graph(node with{CompositeVersion=1,Opacity=.5}),source);
        Assert.IsLessThan(1e-6f,Vector3.Distance((result+source)/2,half));
        Assert.IsFalse(LinearGraphV8.Supported(node with{NumericParameters=new Dictionary<string,double>()}));
        Assert.IsFalse(LinearGraphV8.Supported(Curve("y",(0,0),(.1,.1),(.1,.2),(1,1))));
        Assert.IsFalse(LinearGraphV8.Supported(Curve("cyan",(0,0),(1,1))));
        Assert.IsFalse(LinearGraphV8.Supported(node with{NumericParameters=new Dictionary<string,double>(node.NumericParameters){{"exposure",1}}}));
        Assert.ThrowsExactly<OperationCanceledException>(()=>new LinearGraphV8(new([node],WorkingSpace:LinearGraphV8.Ap1,ProcessingVersion:8),1,new(true)));
    }

    [TestMethod]
    public void SmoothShoulderRetainsMonotonicLuminanceAndNonFlatSpeculars()
    {
        var node=Curve("rgb",(0,0),(.1,.11),(.34,.36),(.5,.49),(.75,.68),(1,.83));
        var graph=Graph(node);var knots=ColorStudioToolProcessor.ReadCurve(node,"rgb");
        float prev=-1;
        for(int i=0;i<=4096;i++)
        {
            float input=i/1024f;
            var actual=Render(graph,new(input));
            var y=ColorStudioToolProcessor.EvaluateCurve(knots,Math.Sqrt(input/4));
            Assert.AreEqual(4*y*y,actual.X,3e-7);
            Assert.IsGreaterThan(prev,actual.X);prev=actual.X;
            Assert.AreEqual(actual.X,actual.Y);Assert.AreEqual(actual.X,actual.Z);
        }
        Assert.IsGreaterThan(1f,prev);
    }
}
