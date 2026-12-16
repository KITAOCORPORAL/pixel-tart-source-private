using System.Numerics;
using System.Text.Json;
using RAWSelectionAssistant.Core.Services.Projects;
namespace RAWSelectionAssistant.Tests;
[TestClass]
public sealed class LinearQualifierTests
{
    static Dictionary<string,double> Parameters()=>new(){{"keyVersion",1},{"keyHueOn",1},{"keyHue",358},{"keyRadius",12},{"keySoft",10},{"keySOn",1},{"keySLow",.4},{"keySHigh",1},{"keySSoft",.2},{"keyYOn",1},{"keyLow",0},{"keyHigh",4},{"keyFeather",.1}};
    static ColorAdjustmentStackNode Tone(Dictionary<string,double> p)=>new(Guid.NewGuid(),ColorStudioNodeType.BasicTone,"Exposure",NumericParameters:new Dictionary<string,double>(p){{"exposure",1}}){WideToolVersion=2,CompositeVersion=2};
    [TestMethod]
    public void HueWrapSaturationSmoothIntersectionInvertAndVersionAreExplicit()
    {
        var p=Parameters();var q=new LinearQualifierV1(p,Vector3.UnitY);
        Assert.AreEqual(1f,q.Weight(new(1,.02f,0)));Assert.AreEqual(1f,q.Weight(new(1,0,.02f)));Assert.AreEqual(0f,q.Weight(new(0,1,0)));Assert.AreEqual(0f,q.Weight(new(.5f)));
        p["keyHueOn"]=0;p["keyYOn"]=0;p["keySLow"]=.4;p["keySSoft"]=.2;
        q=new(p,Vector3.UnitY);Assert.AreEqual(.15625f,q.Weight(new(1,.75f,.75f)),1e-6); // S=.25, a quarter of the feather.
        p["keyInvert"]=1;var inv=new LinearQualifierV1(p,Vector3.UnitY);Assert.AreEqual(1-q.Weight(new(1,.75f,.75f)),inv.Weight(new(1,.75f,.75f)),1e-7);
        Assert.IsTrue(inv.Weight(new(-.2f,.5f,1.3f)) is >=0 and <=1);Assert.Throws<InvalidDataException>(()=>inv.Weight(new(float.NaN)));
        var noVersion=Tone(Parameters());noVersion=noVersion with{NumericParameters=noVersion.NumericParameters.Where(x=>x.Key!="keyVersion").ToDictionary()};Assert.IsFalse(LinearGraphV8.Supported(noVersion));
    }
    [TestMethod]
    public void OldQualifierKeepsHistoricalLinearFeatherNewIsOptInAndMatteMatchesEffect()
    {
        var p=new Dictionary<string,double>{{"keyYOn",1},{"keyLow",.4},{"keyHigh",.6},{"keyFeather",.2}};
        var node=Tone(p);var stack=new ColorAdjustmentStack([node],WorkingSpace:LinearGraphV8.Romm,ProcessingVersion:8);var old=new LinearGraphV8(stack,1);var input=new Vector3(.25f);var expected=input*1.25f;
        var oldOutput=old.Evaluate(input,.5,.5,new Vector3[old.Slots]);Assert.IsLessThan(1e-7f,Vector3.Distance(oldOutput,expected));
        p["keyVersion"]=1;node=node with{NumericParameters=new Dictionary<string,double>(p){{"exposure",1}}};stack=stack with{Nodes=[node]};var current=new LinearGraphV8(stack,1);
        var w=current.SelectionWeight(node.Id,input,.5,.5,new Vector3[current.Slots]);Assert.AreEqual(.15625f,w,1e-6);
        var output=current.Evaluate(input,.5,.5,new Vector3[current.Slots]);Assert.IsLessThan(1e-7f,Vector3.Distance(output,input*(1+w)));
        var reopened=new LinearGraphV8(JsonSerializer.Deserialize<ColorAdjustmentStack>(JsonSerializer.Serialize(stack))!,1);Assert.AreEqual(output,reopened.Evaluate(input,.5,.5,new Vector3[reopened.Slots]));Assert.IsNull(current.ComputePlan);
        var masked=node with{LocalMask=new([])};var graph=new LinearGraphV8(stack with{Nodes=[masked]},1);Assert.AreEqual(0,graph.SelectionWeight(node.Id,input,.5,.5,new Vector3[graph.Slots]));Assert.AreEqual(input,graph.Evaluate(input,.5,.5,new Vector3[graph.Slots]));
    }
}
