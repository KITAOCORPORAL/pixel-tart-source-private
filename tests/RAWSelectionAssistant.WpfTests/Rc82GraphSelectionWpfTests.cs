using System.IO;
using System.Security.Cryptography;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Text.Json;
using System.Windows;
using RAWSelectionAssistant.Core.Services.Projects;
using RAWSelectionAssistant.Services;
using RAWSelectionAssistant.ViewModels;
using RAWSelectionAssistant.Views;
using static RAWSelectionAssistant.WpfTests.RuntimeCorrectionWpfTests;
namespace RAWSelectionAssistant.WpfTests;
[TestClass,DoNotParallelize]
public sealed class Rc82GraphSelectionWpfTests
{
    [TestMethod]public Task CtrlSelectionBoxMovePasteDeleteUseOneUndoStepAndPreserveGraph()=>RunSta(async()=>
    {
        EnsureTestApplication();using var vm=new ReferenceColorWorkspaceViewModel(new Dialogs());var e=vm.Editor;
        var nodes=Enumerable.Range(0,3).Select(i=>new ColorAdjustmentStackNode(Guid.NewGuid(),ColorStudioNodeType.BasicTone,"Node "+i,NumericParameters:new Dictionary<string,double>{{"exposure",i*.2}}){CompositeVersion=1}).ToArray();var stack=new ColorAdjustmentStack(nodes,ProcessingVersion:2){Graph=StudioNodeGraph.FromSerial(nodes)};e.ApplyTargetSnapshot(null,null,stack,false,Guid.NewGuid());
        var view=new StudioNodeGraphView(e);view.SelectNode(nodes[0].Id,false);view.SelectNode(nodes[1].Id,true);Assert.AreEqual(2,view.SelectedNodeIds.Count);view.SelectNode(nodes[1].Id,true);Assert.AreEqual(1,view.SelectedNodeIds.Count);view.SelectBox(new Rect(172,0,290,200),false);Assert.AreEqual(2,view.SelectedNodeIds.Count);
        var before=JsonSerializer.Serialize(e.AdjustmentStack);Assert.IsTrue(e.MoveGraphSubgraph(view.SelectedNodeIds,20,40));var moved=JsonSerializer.Serialize(e.AdjustmentStack);e.UndoAdjustmentCommand.Execute(null);Assert.AreEqual(before,JsonSerializer.Serialize(e.AdjustmentStack));e.RedoAdjustmentCommand.Execute(null);Assert.AreEqual(moved,JsonSerializer.Serialize(e.AdjustmentStack));
        var payload=e.CopyGraphSubgraph(view.SelectedNodeIds);Assert.IsNotNull(payload);var added=e.PasteGraphSubgraph(payload);Assert.AreEqual(2,added.Count);Assert.AreEqual(5,e.AdjustmentNodes.Count);var pasted=JsonSerializer.Serialize(e.AdjustmentStack);e.UndoAdjustmentCommand.Execute(null);Assert.AreEqual(moved,JsonSerializer.Serialize(e.AdjustmentStack));e.RedoAdjustmentCommand.Execute(null);Assert.AreEqual(pasted,JsonSerializer.Serialize(e.AdjustmentStack));
        Assert.IsTrue(e.DeleteGraphSubgraph(added));Assert.AreEqual(3,e.AdjustmentNodes.Count);e.UndoAdjustmentCommand.Execute(null);Assert.AreEqual(pasted,JsonSerializer.Serialize(e.AdjustmentStack));
        var frozen=JsonSerializer.Deserialize<ColorAdjustmentStack>(pasted)!;using var other=new ReferenceColorWorkspaceViewModel(new Dialogs());other.Editor.ApplyTargetSnapshot(null,null,frozen,false,Guid.NewGuid());Assert.AreEqual(pasted,JsonSerializer.Serialize(other.Editor.AdjustmentStack));await Task.CompletedTask;
    });
    static string Hash(BitmapSource image){var b=new FormatConvertedBitmap(image,PixelFormats.Bgra32,null,0);var bytes=new byte[b.PixelWidth*b.PixelHeight*4];b.CopyPixels(bytes,b.PixelWidth*4,0);return Convert.ToHexString(SHA256.HashData(bytes));}
    static async Task Settle(TetherReferenceModeViewModel editor){var until=DateTime.UtcNow.AddSeconds(30);while(!editor.IsSettled&&DateTime.UtcNow<until)await Task.Delay(20);Assert.IsTrue(editor.IsSettled);}
    [TestMethod]public Task PrepareCopiedSubgraphForIndependentReopen()=>RunSta(async()=>
    {
        var root=Environment.GetEnvironmentVariable("KITAO_RC82_NODES")??throw new InvalidOperationException("Explicit node evidence root");EnsureTestApplication();Directory.CreateDirectory(root);
        var source=Path.Combine(root,"synthetic.png");var pixels=Enumerable.Range(0,120*80*3).Select(i=>(byte)(i%239)).ToArray();var image=BitmapSource.Create(120,80,96,96,PixelFormats.Rgb24,null,pixels,360);var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(image));using(var f=File.Create(source))encoder.Save(f);
        using var vm=new ReferenceColorWorkspaceViewModel(new Dialogs());await vm.LoadTargetAsync(source);await vm.CreateR53VariantAsync(true);var e=vm.Editor;e.AddGraphSerialNode("BasicTone");e.SelectedNodeName="Copied source";var first=e.SelectedAdjustmentNode!.Id;e.AddMaskStroke(new([new(.4,.5)],.15,.2,.6,.8));e.AddGraphSerialNode("Curve");var second=e.SelectedAdjustmentNode!.Id;var before=JsonSerializer.Serialize(e.AdjustmentStack);
        var payload=e.CopyGraphSubgraph([first,second]);Assert.IsNotNull(payload);var ids=e.PasteGraphSubgraph(payload);Assert.AreEqual(2,ids.Count);var pasted=JsonSerializer.Serialize(e.AdjustmentStack);e.UndoAdjustmentCommand.Execute(null);Assert.AreEqual(before,JsonSerializer.Serialize(e.AdjustmentStack));e.RedoAdjustmentCommand.Execute(null);Assert.AreEqual(pasted,JsonSerializer.Serialize(e.AdjustmentStack));await Settle(e);
        var session=Path.Combine(root,"copied.ptstudio.json");await vm.SaveSessionAsync(session);await File.WriteAllTextAsync(Path.Combine(root,"expected.json"),JsonSerializer.Serialize(new{pid=Environment.ProcessId,session,stack=JsonSerializer.Serialize(e.AdjustmentStack),hash=Hash(e.MatchedImage!),ids}));
    });
    [TestMethod]public Task IndependentReopenPreservesCopiedSubgraphMasksRoutingAndPixels()=>RunSta(async()=>
    {
        var root=Environment.GetEnvironmentVariable("KITAO_RC82_NODES")??throw new InvalidOperationException("Explicit node evidence root");var expected=JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(root,"expected.json"))).RootElement;Assert.AreNotEqual(Environment.ProcessId,expected.GetProperty("pid").GetInt32());EnsureTestApplication();using var vm=new ReferenceColorWorkspaceViewModel(new Dialogs());await vm.LoadSessionAsync(expected.GetProperty("session").GetString()!);await Settle(vm.Editor);Assert.AreEqual(expected.GetProperty("stack").GetString(),JsonSerializer.Serialize(vm.Editor.AdjustmentStack));Assert.AreEqual(expected.GetProperty("hash").GetString(),Hash(vm.Editor.MatchedImage!));Assert.IsTrue(vm.Editor.AdjustmentNodes.Any(n=>n.Name=="Copied source 副本"&&n.LocalMask is not null));
        vm.R53Professional=true;var page=new PhotoGradePageView{DataContext=vm};page.Measure(new Size(1600,1000));page.Arrange(new Rect(0,0,1600,1000));page.UpdateLayout();await vm.LayerThumbnailWork;var id=vm.Editor.AdjustmentNodes.First(n=>n.Name=="Copied source").Id;var recipe=JsonSerializer.Serialize(vm.Editor.AdjustmentStack);var full=Hash(vm.Editor.MatchedImage!);Assert.IsTrue(page.ShowR54NodePreview(id));Assert.AreEqual(id,page.R54PreviewNodeId);Assert.AreEqual(recipe,JsonSerializer.Serialize(vm.Editor.AdjustmentStack));Assert.AreEqual(full,Hash(vm.Editor.MatchedImage!));Capture(page,root,"node-preview-OFFSCREEN.png");page.ClearR54NodePreview();Assert.IsNull(page.R54PreviewNodeId);Assert.IsFalse(page.ShowR54NodePreview(Guid.NewGuid()));Assert.IsTrue(page.ShowR54NodePreview(id));vm.Editor.SelectedAdjustmentNode=vm.Editor.AdjustmentNodes.Last();Assert.IsNull(page.R54PreviewNodeId);
        Capture(page,root,"subgraph-OFFSCREEN.png");page.DataContext=null;
        await File.WriteAllTextAsync(Path.Combine(root,"reopened.json"),JsonSerializer.Serialize(new{pid=Environment.ProcessId,stackExact=true,pixelsExact=true,subgraphMask=true,previewDoesNotEdit=true}));
    });
    static void Capture(FrameworkElement page,string root,string name){page.UpdateLayout();var capture=new RenderTargetBitmap(1600,1000,96,96,PixelFormats.Pbgra32);capture.Render(page);var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(capture));using var f=File.Create(Path.Combine(root,name));png.Save(f);}
    sealed class Dialogs:IDialogService{public IReadOnlyList<string> ChooseFiles(string a,string b,bool c)=>[];public string? ChooseFolder(string a,string? b=null)=>null;public string? ChooseSaveFile(string a,string b,string c,string? d=null)=>null;public bool Confirm(string a,string b)=>false;public void ShowInfo(string a){}public void ShowError(string a){}public IReadOnlyList<string>? ManageQuickTools(IReadOnlyList<string>x)=>x;public HelpAction ShowHelp()=>HelpAction.None;public void ShowFeedback(){}public RAWSelectionAssistant.Core.Models.RawFileEntry? ChooseRawCandidate(IReadOnlyList<RAWSelectionAssistant.Core.Models.RawFileEntry>x)=>null;public bool ShowMediaDetails(RAWSelectionAssistant.Core.Models.MediaSelectionItem x,bool y)=>false;public void RevealFile(string p){}}
}
