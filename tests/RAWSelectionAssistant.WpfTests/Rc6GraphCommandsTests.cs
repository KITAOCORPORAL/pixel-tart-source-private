using System.Text.Json;
using RAWSelectionAssistant.Core.Services.Projects;
using RAWSelectionAssistant.Services;
using RAWSelectionAssistant.ViewModels;
using static RAWSelectionAssistant.WpfTests.RuntimeCorrectionWpfTests;
namespace RAWSelectionAssistant.WpfTests;

[TestClass][DoNotParallelize]
public sealed class Rc6GraphCommandsTests
{
    [TestMethod]public Task ActualAutoArrangeUsesSharedUndoAndKeepsComplexGraphAcrossModes()=>RunSta(async()=>
    {
        EnsureTestApplication();using var vm=new ReferenceColorWorkspaceViewModel(new Dialogs());var e=vm.Editor;e.AddAdjustmentNodeCommand.Execute("BasicTone");e.AddAdjustmentNodeCommand.Execute("Curve");Assert.IsTrue(e.AddParallelGraphBranch(),e.StatusText);
        var selected=e.SelectedAdjustmentNode!.Id;var before=JsonSerializer.Serialize(e.AdjustmentStack);var edges=JsonSerializer.Serialize(e.GraphView.Edges);var parameters=JsonSerializer.Serialize(e.AdjustmentStack.Nodes);
        Assert.IsTrue(e.AutoArrangeGraph(),e.StatusText);var arranged=JsonSerializer.Serialize(e.AdjustmentStack);Assert.AreNotEqual(before,arranged);Assert.AreEqual(edges,JsonSerializer.Serialize(e.GraphView.Edges));Assert.AreEqual(parameters,JsonSerializer.Serialize(e.AdjustmentStack.Nodes));Assert.AreEqual(selected,e.SelectedAdjustmentNode!.Id);
        vm.R53Professional=true;vm.R53Professional=false;vm.R53Professional=true;Assert.AreEqual(arranged,JsonSerializer.Serialize(e.AdjustmentStack));Assert.IsTrue(e.HasProfessionalRouting);
        e.UndoAdjustmentCommand.Execute(null);Assert.AreEqual(before,JsonSerializer.Serialize(e.AdjustmentStack));e.RedoAdjustmentCommand.Execute(null);Assert.AreEqual(arranged,JsonSerializer.Serialize(e.AdjustmentStack));
        e.SelectedNodeLocked=true;var locked=e.GraphView.Positions.Single(p=>p.NodeId==selected);Assert.IsTrue(e.AutoArrangeGraph(),e.StatusText);Assert.AreEqual(locked,e.GraphView.Positions.Single(p=>p.NodeId==selected));await Task.CompletedTask;
    });
    sealed class Dialogs:IDialogService
    {
        public IReadOnlyList<string> ChooseFiles(string t,string f,bool m)=>[];public string? ChooseFolder(string t,string? initialDirectory=null)=>null;public string? ChooseSaveFile(string t,string f,string e,string? suggestedFileName=null)=>null;public IReadOnlyList<string>? ManageQuickTools(IReadOnlyList<string> ids)=>ids;public void ShowInfo(string m){}public void ShowError(string m){}public bool Confirm(string m,string t)=>false;public HelpAction ShowHelp()=>HelpAction.None;public void ShowFeedback(){}public RAWSelectionAssistant.Core.Models.RawFileEntry? ChooseRawCandidate(IReadOnlyList<RAWSelectionAssistant.Core.Models.RawFileEntry> c)=>null;public bool ShowMediaDetails(RAWSelectionAssistant.Core.Models.MediaSelectionItem i,bool b)=>false;public void RevealFile(string p){}
    }
}
