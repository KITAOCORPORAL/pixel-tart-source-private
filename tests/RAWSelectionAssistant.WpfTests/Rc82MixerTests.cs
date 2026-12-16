using System.Numerics;
using System.Text.Json;
using RAWSelectionAssistant.Core.Services.Projects;
using RAWSelectionAssistant.ViewModels;
using static RAWSelectionAssistant.WpfTests.RuntimeCorrectionWpfTests;

namespace RAWSelectionAssistant.WpfTests;

[TestClass,DoNotParallelize]
public sealed class Rc82MixerTests
{
    private static ColorAdjustmentStackNode Tone(double ev) => new(Guid.NewGuid(),ColorStudioNodeType.BasicTone,"曝光",
        NumericParameters:new Dictionary<string,double>{{"exposure",ev}}){CompositeVersion=1,WideToolVersion=2};
    private static Vector3 Render(ColorAdjustmentStack stack)
    {
        var graph=new LinearGraphV8(stack,1);
        return graph.Evaluate(new(.125f,.25f,.5f),.5,.5,new Vector3[graph.Slots]);
    }

    [TestMethod]
    public Task TwoThroughEightInputsShareOneUpstreamAndAverageIndependently() => RunSta(() =>
    {
        EnsureTestApplication();
        foreach(int count in Enumerable.Range(2,7))
        {
            using var vm=new ReferenceColorWorkspaceViewModel(new CompanyViewingMeasurementsTests.Dialogs());
            var e=vm.Editor;
            var head=Tone(1);var first=Tone(1);
            e.ApplyTargetSnapshot(null,null,new([head,first],WorkingSpace:LinearGraphV8.Romm,ProcessingVersion:8),false);
            e.SelectedAdjustmentNode=first;
            var original=JsonSerializer.Serialize(e.AdjustmentStack);
            Assert.IsFalse(e.AddParallelInputs(9));
            Assert.AreEqual(original,JsonSerializer.Serialize(e.AdjustmentStack));
            Assert.IsTrue(e.AddParallelInputs(count),e.StatusText);
            var stack=e.AdjustmentStack;var g=stack.Graph!;
            Assert.HasCount(count,g.Edges.Where(edge=>edge.From==head.Id));
            Assert.HasCount(count-1,stack.Nodes.Where(n=>n.Type==ColorStudioNodeType.GraphMix));
            Assert.HasCount(2*count,g.RoutedIds(stack.Nodes));
            var expected=new Vector3(.25f,.5f,1f)*(1+1f/count);
            Assert.IsLessThan(1e-6f,Vector3.Distance(expected,Render(stack)));
            var frozen=JsonSerializer.Serialize(stack);
            Assert.AreEqual(Render(stack),Render(JsonSerializer.Deserialize<ColorAdjustmentStack>(frozen)!));
            e.UndoAdjustmentCommand.Execute(null);Assert.AreEqual(original,JsonSerializer.Serialize(e.AdjustmentStack));
            e.RedoAdjustmentCommand.Execute(null);Assert.AreEqual(frozen,JsonSerializer.Serialize(e.AdjustmentStack));
        }
        return Task.CompletedTask;
    });

    [TestMethod]
    public Task LayerReceivesPriorResultAndMixHasExplicitOpacityAndOrder() => RunSta(() =>
    {
        EnsureTestApplication();
        using var vm=new ReferenceColorWorkspaceViewModel(new CompanyViewingMeasurementsTests.Dialogs());
        var e=vm.Editor;var first=Tone(1);
        e.ApplyTargetSnapshot(null,null,new([first],WorkingSpace:LinearGraphV8.Romm,ProcessingVersion:8),false);
        e.SelectedAdjustmentNode=first;
        Assert.IsTrue(e.AddLayerGraphBranch(),e.StatusText);
        var layer=e.SelectedAdjustmentNode!;var mix=e.AdjustmentNodes.Single(n=>n.Type==ColorStudioNodeType.GraphMix);
        Assert.AreEqual(first.Id,e.GraphView.Edges.Single(edge=>edge.To==layer.Id).From);
        Assert.AreEqual(first.Id,e.GraphView.Edges.Single(edge=>edge.Input=="base").From);
        Assert.AreEqual(1d,mix.Opacity);
        Assert.AreEqual(new Vector3(.25f,.5f,1),Render(e.AdjustmentStack));
        e.SelectedAdjustmentNode=mix;
        e.SelectedLayerOpacity=.25;
        e.SelectedLayerBlend=StudioLayerBlend.Multiply;
        var lower=new Vector3(.25f,.5f,1f);
        Assert.AreEqual(lower*.75f+lower*lower*.25f,Render(e.AdjustmentStack));
        e.SelectedNodeLocked=true;
        Assert.IsFalse(e.AddLayerGraphBranch());
        e.SelectedLayerBlend=StudioLayerBlend.Screen;
        Assert.AreEqual(StudioLayerBlend.Multiply,e.SelectedLayerBlend);
        return Task.CompletedTask;
    });
}
