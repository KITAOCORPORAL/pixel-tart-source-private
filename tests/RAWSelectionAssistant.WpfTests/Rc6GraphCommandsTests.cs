using System.Text.Json;
using RAWSelectionAssistant.Core.Services.Projects;
using RAWSelectionAssistant.Services;
using RAWSelectionAssistant.ViewModels;
using RAWSelectionAssistant.Views;
using static RAWSelectionAssistant.WpfTests.RuntimeCorrectionWpfTests;
namespace RAWSelectionAssistant.WpfTests;

[TestClass][DoNotParallelize]
public sealed class Rc6GraphCommandsTests
{
    [TestMethod]public Task LongNodeNamesKeepBlendAndStrengthOnTheirOwnRows()=>RunSta(async()=>
    {
        EnsureTestApplication();
        foreach(var dpi in new[]{1.0,1.25,1.5,1.75,2.0})
        {
            var blend=StudioNodeGraphView.CardLabel("正片叠底",56,dpi);
            var strength=StudioNodeGraphView.CardLabel(1d.ToString("P0"),45,dpi);
            var name=StudioNodeGraphView.CardLabel("基础与 HDR 影调 · 很长的自定义名称及局部蒙版",116-blend.Width,dpi);
            Assert.IsTrue(name.Height<=19 && blend.Height<=19 && strength.Height<=19);
            Assert.IsLessThanOrEqualTo(116.01,name.Width+blend.Width);
            Assert.IsTrue(strength.Width<=45 && strength.Width>0);
            Assert.AreEqual(1,name.MaxLineCount);
            Assert.AreEqual(System.Windows.TextTrimming.CharacterEllipsis,name.Trimming);
        }
        await Task.CompletedTask;
    });
    [TestMethod]public Task ActualAutoArrangeUsesSharedUndoAndKeepsComplexGraphAcrossModes()=>RunSta(async()=>
    {
        EnsureTestApplication();using var vm=new ReferenceColorWorkspaceViewModel(new Dialogs());var e=vm.Editor;e.AddAdjustmentNodeCommand.Execute("BasicTone");e.AddAdjustmentNodeCommand.Execute("Curve");Assert.IsTrue(e.AddParallelGraphBranch(),e.StatusText);
        var selected=e.SelectedAdjustmentNode!.Id;var before=JsonSerializer.Serialize(e.AdjustmentStack);var edges=JsonSerializer.Serialize(e.GraphView.Edges);var parameters=JsonSerializer.Serialize(e.AdjustmentStack.Nodes);
        Assert.IsTrue(e.AutoArrangeGraph(),e.StatusText);var arranged=JsonSerializer.Serialize(e.AdjustmentStack);Assert.AreNotEqual(before,arranged);Assert.AreEqual(edges,JsonSerializer.Serialize(e.GraphView.Edges));Assert.AreEqual(parameters,JsonSerializer.Serialize(e.AdjustmentStack.Nodes));Assert.AreEqual(selected,e.SelectedAdjustmentNode!.Id);
        vm.R53Professional=true;vm.R53Professional=false;vm.R53Professional=true;Assert.AreEqual(arranged,JsonSerializer.Serialize(e.AdjustmentStack));Assert.IsTrue(e.HasProfessionalRouting);
        e.UndoAdjustmentCommand.Execute(null);Assert.AreEqual(before,JsonSerializer.Serialize(e.AdjustmentStack));e.RedoAdjustmentCommand.Execute(null);Assert.AreEqual(arranged,JsonSerializer.Serialize(e.AdjustmentStack));
        e.SelectedNodeLocked=true;var locked=e.GraphView.Positions.Single(p=>p.NodeId==selected);Assert.IsTrue(e.AutoArrangeGraph(),e.StatusText);Assert.AreEqual(locked,e.GraphView.Positions.Single(p=>p.NodeId==selected));await Task.CompletedTask;
    });
    [TestMethod]public Task OrdinarySrgbCompositeEditsApplyButUnsupportedDomainsAndLocksStayProtected()=>RunSta(async()=>
    {
        EnsureTestApplication();using var vm=new ReferenceColorWorkspaceViewModel(new Dialogs());var e=vm.Editor;e.AddAdjustmentNodeCommand.Execute("BasicTone");Assert.IsTrue(e.LocalCompositeEditingAvailable);
        var baseline=JsonSerializer.Serialize(e.AdjustmentStack);e.SelectedLayerOpacity=.35;Assert.AreEqual(.35,e.SelectedLayerOpacity);e.SelectedLayerBlend=StudioLayerBlend.Screen;Assert.AreEqual(StudioLayerBlend.Screen,e.SelectedLayerBlend);e.AddMaskStroke(new([new(.5,.5)],.2,.5,.7,1));Assert.IsNotNull(e.SelectedAdjustmentNode!.LocalMask);Assert.HasCount(1,e.SelectedAdjustmentNode.LocalMask.Strokes);
        e.SelectedNodeLocked=true;var locked=JsonSerializer.Serialize(e.AdjustmentStack);e.SelectedLayerOpacity=.9;e.AddMaskStroke(new([new(.6,.5)],.2,.5,.7,1));Assert.AreEqual(locked,JsonSerializer.Serialize(e.AdjustmentStack));e.SelectedNodeLocked=false;
        CollectionAssert.AreEqual(new[]{StudioLayerBlend.Normal,StudioLayerBlend.Multiply,StudioLayerBlend.Screen,StudioLayerBlend.Darken,StudioLayerBlend.Lighten},e.LayerBlendModes.ToArray());var supported=JsonSerializer.Serialize(e.AdjustmentStack);e.SelectedLayerBlend=StudioLayerBlend.Overlay;Assert.AreEqual(supported,JsonSerializer.Serialize(e.AdjustmentStack));
        e.LinearDocumentEditing=true;Assert.IsFalse(e.LocalCompositeEditingAvailable);e.SelectedLayerOpacity=.8;e.InvertLocalMask();Assert.AreEqual(supported,JsonSerializer.Serialize(e.AdjustmentStack));e.LinearDocumentEditing=false;e.IndependentRawMode=true;Assert.IsFalse(e.LocalCompositeEditingAvailable);e.AddMaskStroke(new([new(.6,.5)],.2,.5,.7,1));Assert.AreEqual(supported,JsonSerializer.Serialize(e.AdjustmentStack));e.RawLocalEditing=true;Assert.IsTrue(e.LocalCompositeEditingAvailable);e.RawLocalEditing=false;e.IndependentRawMode=false;e.AddAdjustmentNodeCommand.Execute("ColorRange");Assert.IsFalse(e.LocalCompositeEditingAvailable);var range=JsonSerializer.Serialize(e.AdjustmentStack);e.AddMaskStroke(new([new(.6,.5)],.2,.5,.7,1));Assert.AreEqual(range,JsonSerializer.Serialize(e.AdjustmentStack));e.SelectedAdjustmentNode=e.AdjustmentNodes.First(n=>n.Type==ColorStudioNodeType.BasicTone);supported=JsonSerializer.Serialize(e.AdjustmentStack);e.ReadOnlyTarget=true;Assert.IsFalse(e.LocalCompositeEditingAvailable);e.SelectedLayerOpacity=.7;Assert.AreEqual(supported,JsonSerializer.Serialize(e.AdjustmentStack));await Task.CompletedTask;
    });
    sealed class Dialogs:IDialogService
    {
        public IReadOnlyList<string> ChooseFiles(string t,string f,bool m)=>[];public string? ChooseFolder(string t,string? initialDirectory=null)=>null;public string? ChooseSaveFile(string t,string f,string e,string? suggestedFileName=null)=>null;public IReadOnlyList<string>? ManageQuickTools(IReadOnlyList<string> ids)=>ids;public void ShowInfo(string m){}public void ShowError(string m){}public bool Confirm(string m,string t)=>false;public HelpAction ShowHelp()=>HelpAction.None;public void ShowFeedback(){}public RAWSelectionAssistant.Core.Models.RawFileEntry? ChooseRawCandidate(IReadOnlyList<RAWSelectionAssistant.Core.Models.RawFileEntry> c)=>null;public bool ShowMediaDetails(RAWSelectionAssistant.Core.Models.MediaSelectionItem i,bool b)=>false;public void RevealFile(string p){}
    }
}
