using System.Text.Json;
using RAWSelectionAssistant.Core.Services.Projects;
namespace RAWSelectionAssistant.Tests;
[TestClass]
public sealed class Rc82GraphSelectionTests
{
    static ColorAdjustmentStack Example()
    {
        var a=new ColorAdjustmentStackNode(Guid.NewGuid(),ColorStudioNodeType.BasicTone,"A",NumericParameters:new Dictionary<string,double>{{"exposure",.4}}){CompositeVersion=1,LocalMask=new([new([new(.3,.4)],.2,.3,.8,.9)])};
        var b=new ColorAdjustmentStackNode(Guid.NewGuid(),ColorStudioNodeType.BasicTone,"B"){CompositeVersion=1};
        var c=new ColorAdjustmentStackNode(Guid.NewGuid(),ColorStudioNodeType.BasicTone,"C"){CompositeVersion=1};
        return new ColorAdjustmentStack([a,b,c],ProcessingVersion:2){Graph=StudioNodeGraph.FromSerial([a,b,c])};
    }
    [TestMethod]public void CopyPasteClonesMasksParametersInternalEdgesAndIdsWithoutRewiringOutput()
    {
        var source=Example().Normalize();var ids=source.Nodes.Take(2).Select(n=>n.Id).ToArray();var clip=StudioGraphSelection.Copy(source,ids);var before=JsonSerializer.Serialize(source);var(next,added)=StudioGraphSelection.Paste(source,clip);
        Assert.AreEqual(2,added.Count);Assert.HasCount(5,next.Nodes);Assert.AreEqual(5,next.Nodes.Select(n=>n.Id).Distinct().Count());Assert.IsFalse(added.Intersect(source.Nodes.Select(n=>n.Id)).Any());Assert.AreEqual(1,next.Graph!.Edges.Count(e=>added.Contains(e.From)&&added.Contains(e.To)));Assert.IsTrue(source.Graph!.Edges.All(next.Graph.Edges.Contains));
        var clone=next.Nodes.Single(n=>n.Id==added[0]);Assert.AreEqual(.4,clone.NumericParameters["exposure"]);Assert.AreEqual(JsonSerializer.Serialize(source.Nodes[0].LocalMask),JsonSerializer.Serialize(clone.LocalMask));Assert.AreNotSame(source.Nodes[0].LocalMask,clone.LocalMask);Assert.AreNotSame(source.Nodes[0].NumericParameters,clone.NumericParameters);Assert.AreEqual(before,JsonSerializer.Serialize(source));
        var restored=JsonSerializer.Deserialize<ColorAdjustmentStack>(JsonSerializer.Serialize(next))!.Normalize();Assert.AreEqual(JsonSerializer.Serialize(next),JsonSerializer.Serialize(restored));
    }
    [TestMethod]public void DeletingAdjacentNodesBypassesWholeSelectionAndProtectsLockedNeighbors()
    {
        var stack=Example();var ids=stack.Nodes.Take(2).Select(n=>n.Id).ToArray();var deleted=StudioGraphSelection.Delete(stack,ids);Assert.HasCount(1,deleted.Nodes);Assert.IsTrue(deleted.Graph!.Edges.Any(e=>e.From==StudioNodeGraph.Source&&e.To==stack.Nodes[2].Id));Assert.HasCount(2,deleted.Graph.Edges);
        var locked=stack with{Nodes=stack.Nodes.Select((n,i)=>i==2?n with{UserLocked=true}:n).ToArray()};Assert.ThrowsExactly<InvalidDataException>(()=>StudioGraphSelection.Delete(locked,ids));Assert.ThrowsExactly<InvalidDataException>(()=>StudioGraphSelection.Copy(locked,[stack.Nodes[2].Id]));Assert.ThrowsExactly<InvalidDataException>(()=>StudioGraphSelection.Delete(stack,stack.Nodes.Select(n=>n.Id)));
    }
    [TestMethod]public void MoveSelectionLeavesLockedAndSystemEndpointsUntouchedAndRejectsBadClipboard()
    {
        var stack=Example();var locked=stack with{Nodes=stack.Nodes.Select((n,i)=>i==1?n with{UserLocked=true}:n).ToArray()};var g=StudioGraphSelection.Move(locked,stack.Nodes.Select(n=>n.Id),31,-12);Assert.AreEqual(stack.Graph!.Positions[0],g.Positions[0]);Assert.AreEqual(stack.Graph.Positions[2],g.Positions[2]);Assert.AreEqual(stack.Graph.Positions[1].X+31,g.Positions[1].X);
        var clip=StudioGraphSelection.Copy(stack,[stack.Nodes[0].Id]);Assert.ThrowsExactly<InvalidDataException>(()=>StudioGraphSelection.Paste(stack,clip with{WorkingSpace="Other"}));Assert.ThrowsExactly<InvalidDataException>(()=>StudioGraphSelection.Paste(stack,clip with{Edges=[new(stack.Nodes[0].Id,"rgb",StudioNodeGraph.Output,"rgb")]}));
    }
}
