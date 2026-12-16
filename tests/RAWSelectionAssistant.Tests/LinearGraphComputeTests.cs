using System.Numerics;
using RAWSelectionAssistant.Core.Services.Projects;
namespace RAWSelectionAssistant.Tests;
[TestClass,DoNotParallelize]
public sealed class LinearGraphComputeTests
{
    static ColorAdjustmentStackNode Tone()=>new(Guid.NewGuid(),ColorStudioNodeType.BasicTone,"Exposure",NumericParameters:new Dictionary<string,double>{{"exposure",1}}){WideToolVersion=2,CompositeVersion=2};
    static LinearGraphV8 Plan(ColorAdjustmentStackNode? node=null)=>new(new([node??Tone()],WorkingSpace:LinearGraphV8.Ap1,ProcessingVersion:8),1);
    sealed class Backend(bool fail=false,bool cancel=false):ILinearGraphComputeBackend
    {
        public int Calls;
        public float[] Execute(LinearGraphComputePlan plan,ReadOnlyMemory<float> input,CancellationToken token,out LinearGraphComputeTiming timing)
        {
            Calls++;timing=new("test",1,0,0,0,0,0);
            if(cancel)throw new OperationCanceledException(token);
            if(fail)throw new OutOfMemoryException("Simulated allocation failure");
            return input.ToArray();
        }
    }
    [TestMethod]
    public void RegistrationIsOwnedRetiredAndCancellationNeverFallsBack()
    {
        var graph=Plan();var data=Enumerable.Repeat(.2f,65536*3).ToArray();var backend=new Backend();
        Assert.IsFalse(LinearGraphCompute.TryExecute(graph,data,default,out _));
        var first=LinearGraphCompute.Register(backend);Assert.Throws<InvalidOperationException>(()=>LinearGraphCompute.Register(new Backend()));
        Assert.IsTrue(LinearGraphCompute.TryExecute(graph,data,default,out var output));CollectionAssert.AreEqual(data,output);
        first.Dispose();Assert.IsFalse(LinearGraphCompute.TryExecute(graph,data,default,out _));
        using(var second=LinearGraphCompute.Register(new Backend(fail:true))){first.Dispose();Assert.IsFalse(LinearGraphCompute.TryExecute(graph,data,default,out _));}
        using(var third=LinearGraphCompute.Register(new Backend(cancel:true)))Assert.Throws<OperationCanceledException>(()=>LinearGraphCompute.TryExecute(graph,data,default,out _));
        CollectionAssert.AreEqual(Enumerable.Repeat(.2f,data.Length).ToArray(),data);
    }
    [TestMethod]
    public void UnsupportedControlsMaskAndRangeDoNotReachBackend()
    {
        var backend=new Backend();using var owner=LinearGraphCompute.Register(backend);var data=new float[65536*3];
        foreach(var node in new[]{Tone() with{LocalMask=new([])},Tone() with{NumericParameters=new Dictionary<string,double>{{"saturation",30}}},Tone() with{NumericParameters=new Dictionary<string,double>{{"keyYOn",1},{"keyLow",0},{"keyHigh",1}}}})
        {var graph=Plan(node);Assert.IsNull(graph.ComputePlan);Assert.IsFalse(LinearGraphCompute.TryExecute(graph,data,default,out _));}
        Assert.AreEqual(0,backend.Calls);
        Assert.IsFalse(LinearGraphCompute.TryExecute(Plan(),new float[30],default,out _));Assert.AreEqual(0,backend.Calls);
        var graphCpu=Plan();var value=graphCpu.Evaluate(new(-.2f,.18f,1.3f),.5,.5,new Vector3[graphCpu.Slots]);Assert.IsLessThan(.000005f,Vector3.Distance(value,new(-.4f,.36f,2.6f)));
    }
}
