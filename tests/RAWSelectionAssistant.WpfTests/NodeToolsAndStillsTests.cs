using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using RAWSelectionAssistant.Core.Services.Projects;
using RAWSelectionAssistant.Core.Models;
using RAWSelectionAssistant.ViewModels;
using RAWSelectionAssistant.Views;
using RAWSelectionAssistant.Services;
using static RAWSelectionAssistant.WpfTests.RuntimeCorrectionWpfTests;
namespace RAWSelectionAssistant.WpfTests;
[TestClass][DoNotParallelize]
public class NodeToolsAndStillsTests
{
 static async Task Settle(TetherReferenceModeViewModel e){var until=DateTime.UtcNow.AddSeconds(15);while(!e.IsSettled&&DateTime.UtcNow<until)await Task.Delay(15);Assert.IsTrue(e.IsSettled,e.StatusText);}
 static string Synthetic(string root){var p=Path.Combine(root,"photo.png");var bytes=new byte[128*80*3];for(int i=0;i<bytes.Length;i++)bytes[i]=(byte)(i%239);var image=BitmapSource.Create(128,80,96,96,PixelFormats.Rgb24,null,bytes,128*3);var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(image));using var f=File.Create(p);png.Save(f);return p;}
 [TestMethod]
 public Task FirstSkinToneGestureKeepsAllToolsAndExplicitSelectionStillNavigates()=>RunSta(async()=>
 {
  EnsureTestApplication();
  var root=Directory.CreateTempSubdirectory("rc7-skin-tab-").FullName;
  using var vm=new ReferenceColorWorkspaceViewModel(new Dialogs());
  await vm.LoadTargetAsync(Synthetic(root));
  await vm.CreateR53VariantAsync(true);
  var page=new PhotoGradePageView{DataContext=vm};
  try
  {
   void Layout(){page.ApplyR53Layout();page.Measure(new Size(1550,920));page.Arrange(new Rect(0,0,1550,920));page.UpdateLayout();}
   var sections=((StackPanel)((ScrollViewer)page.FindName("AdjustmentScroll")).Content).Children.OfType<Expander>();
   Expander Skin()=>sections.Single(x=>Equals(x.Tag,"AdjustmentScroll.8"));
   var editor=vm.Editor;
   editor.AddAdjustmentNodeCommand.Execute("BasicTone");
   var basic=editor.SelectedAdjustmentNode!.Id;
   var field=ColorStudioToolCatalog.GetParameters(ColorStudioNodeType.SkinTone).Single(x=>x.Key=="hue_uniformity");
   page.SelectClosureNodeTool("全部"); Layout();
   Assert.AreEqual(Visibility.Visible,Skin().Visibility);
   Assert.IsTrue(editor.BeginExposureDrag());
   try
   {
    foreach(var value in new[]{1.5,5,14,32})
    {
     editor.SetToolParameter(field,value); Layout();
     Assert.AreEqual(ColorStudioNodeType.SkinTone,editor.SelectedAdjustmentNode?.Type);
     Assert.AreEqual(Visibility.Visible,Skin().Visibility,"Parameter creation hid the active gesture");
     Assert.AreEqual(value,editor.ToolValue(field));
    }
   }
   finally { editor.EndExposureDrag(); }
   await Settle(editor);
   editor.SelectedAdjustmentNode=editor.AdjustmentNodes.Single(x=>x.Id==basic); Layout();
   Assert.AreEqual(Visibility.Collapsed,Skin().Visibility,"Explicit selection still switches tools");
  }
  finally { page.DataContext=null; }
 });

 [TestMethod]
 public Task ParameterUpdatesDoNotHideTheActiveCurveOrCollapseTheAllToolsPanel()=>RunSta(async()=>
 {
  EnsureTestApplication();
  var root=Directory.CreateTempSubdirectory("rc7-tab-").FullName;
  using var vm=new ReferenceColorWorkspaceViewModel(new Dialogs());
  await vm.LoadTargetAsync(Synthetic(root));
  await vm.CreateR53VariantAsync(true);
  var page=new PhotoGradePageView{DataContext=vm};
  try
  {
   void Layout(){page.ApplyR53Layout();page.Measure(new Size(1550,920));page.Arrange(new Rect(0,0,1550,920));page.UpdateLayout();}
   var sections=((StackPanel)((ScrollViewer)page.FindName("AdjustmentScroll")).Content).Children.OfType<Expander>();
   Expander Section(string id)=>sections.Single(x=>Equals(x.Tag,"AdjustmentScroll."+id));
   foreach(var tab in new[]{"全部","曲线"})
   {
    page.SelectClosureNodeTool(tab); Layout();
    Assert.AreEqual(Visibility.Visible,Section("4").Visibility);
    var selected=vm.Editor.SelectedAdjustmentNode?.Id;
    vm.Editor.BeginEditTransaction();
    try
    {
     foreach(var y in new[]{.51,.59,.67})
     {
      vm.Editor.SetCurvePoints("rgb",[new(0,0),new(.5,y),new(1,1)]); Layout();
      Assert.AreEqual(selected,vm.Editor.SelectedAdjustmentNode?.Id);
      Assert.AreEqual(Visibility.Visible,Section("4").Visibility,"Curve hidden during "+tab);
      Assert.AreEqual(tab=="全部"?Visibility.Visible:Visibility.Collapsed,Section("8").Visibility);
     }
    }
    finally { vm.Editor.CommitEditTransaction(); }
    await Settle(vm.Editor);
   }
   vm.Editor.AddAdjustmentNodeCommand.Execute("BasicTone"); Layout();
   Assert.AreEqual(Visibility.Collapsed,Section("4").Visibility,"Explicit selection still switches tools");
   Assert.AreEqual(Visibility.Visible,Section("1").Visibility);
  }
  finally { page.DataContext=null; }
 });

 [TestMethod]public Task TabsNeverMutateSelectionHistoryRecipeOrDirtyAndExplicitAddOnce()=>RunSta(async()=>
 {
  EnsureTestApplication();var root=Path.Combine(Path.GetTempPath(),"tab-test-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(root);try{using var vm=new ReferenceColorWorkspaceViewModel(new Dialogs());await vm.LoadTargetAsync(Synthetic(root));await vm.CreateR53VariantAsync(true);vm.Editor.AddAdjustmentNodeCommand.Execute("Curve");var first=vm.Editor.SelectedAdjustmentNode!.Id;vm.Editor.AddAdjustmentNodeCommand.Execute("Curve");var second=vm.Editor.SelectedAdjustmentNode!.Id;await Settle(vm.Editor);var page=new PhotoGradePageView{DataContext=vm};page.Measure(new Size(1366,768));page.Arrange(new Rect(0,0,1366,768));vm.R53Professional=true;page.ApplyR53Layout();await vm.SaveSessionAsync(Path.Combine(root,"project.ptstudio.json"));var stack=JsonSerializer.Serialize(vm.Editor.AdjustmentStack);var undo=vm.Editor.NativeUndoCount;var dirty=vm.R53SaveStatus;foreach(var tab in new[]{"基础","曲线","色轮","HSL","范围","曲线"}){page.SelectClosureNodeTool(tab);page.ApplyR53Layout();Assert.AreEqual(second,vm.Editor.SelectedAdjustmentNode!.Id);Assert.AreEqual(stack,JsonSerializer.Serialize(vm.Editor.AdjustmentStack));Assert.AreEqual(undo,vm.Editor.NativeUndoCount);Assert.AreEqual(dirty,vm.R53SaveStatus);}page.SelectClosureNodeTool("基础");page.ApplyR53Layout();page.AddRequestedToolNode();Assert.AreEqual(undo+1,vm.Editor.NativeUndoCount);Assert.AreEqual(3,vm.Editor.AdjustmentNodes.Count);vm.Editor.UndoAdjustmentCommand.Execute(null);Assert.AreEqual(stack,JsonSerializer.Serialize(vm.Editor.AdjustmentStack));page.DataContext=null;}finally{await Task.Delay(200);try{Directory.Delete(root,true);}catch(IOException){/* Keep isolated decoder fixture for diagnostics, never touch source data. */}}
 });
 [TestMethod]public Task StillUsesSharedComparisonFramesViewportSourceAndUndoableApply()=>RunSta(async()=>
 {
  EnsureTestApplication();var root=Environment.GetEnvironmentVariable("KITAO_STILL_WORKFLOW_ROOT")??Path.Combine(Path.GetTempPath(),"still-test-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(root);using var vm=new ReferenceColorWorkspaceViewModel(new Dialogs());await vm.LoadTargetAsync(Synthetic(root));await vm.CreateR53VariantAsync(true);vm.Editor.AddAdjustmentNodeCommand.Execute("BasicTone");var p=ColorStudioToolCatalog.GetParameters(ColorStudioNodeType.BasicTone).Single(p=>p.Key=="exposure");vm.Editor.SetToolParameter(p,.4);await Settle(vm.Editor);Assert.IsTrue(vm.CaptureR54Still());var still=vm.R54Stills.Single();Assert.AreEqual(vm.ActiveTarget!.ActiveEditVersionId,still.SourceVersionId);Assert.AreEqual("EncodedSrgbRasterStack",still.InputDomain);vm.Editor.SetToolParameter(p,-.2);await Settle(vm.Editor);var before=JsonSerializer.Serialize(vm.Editor.AdjustmentStack);var undo=vm.Editor.NativeUndoCount;vm.ApplyR54Still(still);Assert.AreEqual(undo+1,vm.Editor.NativeUndoCount);vm.Editor.UndoAdjustmentCommand.Execute(null);Assert.AreEqual(before,JsonSerializer.Serialize(vm.Editor.AdjustmentStack));await Settle(vm.Editor);var variant=vm.ActiveTarget.ActiveEditVersionId!.Value;await vm.PrepareR53SharedComparisonAsync([variant],still);Assert.AreEqual(2,vm.R53CompareFrames.Count);Assert.AreEqual("Still",vm.R53CompareFrames[0].Kind);Assert.AreEqual(still.SourceVersionId,vm.R53CompareFrames[0].SourceVersionId);Assert.AreEqual(variant,vm.R53CompareFrames[1].SourceVersionId);
  var panel=new StudioSharedComparisonView();panel.SetFrames(vm.R53CompareFrames);panel.Measure(new Size(1000,600));panel.Arrange(new Rect(0,0,1000,600));panel.UpdateLayout();var a=panel.Viewports[0];var b=panel.Viewports[1];a.State.SetZoom(2);a.State.PanBy(new Vector(30,20));Assert.AreEqual(a.State.Zoom,b.State.Zoom,1e-9);Assert.AreEqual(a.State.PanX,b.State.PanX,1e-9);CapturePanel(panel,root,"OFFSCREEN-shared-side-by-side.png");panel.SetWipe(true);panel.Measure(new Size(1000,600));panel.Arrange(new Rect(0,0,1000,600));panel.UpdateLayout();CapturePanel(panel,root,"OFFSCREEN-shared-wipe.png");Assert.AreEqual(1,panel.Viewports.Count);Assert.AreEqual("左右对比",panel.Viewports[0].Mode);Assert.AreEqual(variant,vm.ActiveTarget.ActiveEditVersionId);vm.CloseR53VariantComparison();Assert.AreEqual(0,vm.R53CompareFrames.Count);Assert.AreEqual(before,JsonSerializer.Serialize(vm.Editor.AdjustmentStack));var session=Path.Combine(root,"still-"+Guid.NewGuid().ToString("N")+".ptstudio.json");await vm.SaveSessionAsync(session);using var reopened=new ReferenceColorWorkspaceViewModel(new Dialogs());await reopened.LoadSessionAsync(session);Assert.AreEqual(still.SourceVersionId,reopened.R54Stills.Single().SourceVersionId);var bad=still with{InputDomain="RenderedProfessionalNoTransfer"};var saved=JsonSerializer.Serialize(reopened.Editor.AdjustmentStack);reopened.ApplyR54Still(bad);Assert.AreEqual(saved,JsonSerializer.Serialize(reopened.Editor.AdjustmentStack));await File.WriteAllTextAsync(Path.Combine(root,"STILL_EXPECTED.json"),JsonSerializer.Serialize(new{pid=Environment.ProcessId,stillId=still.Id,still.SourceVersionId,session}));
 });
 [TestMethod]public Task FourFramesShareNormalizedViewportWithoutMutatingActiveVersion()=>RunSta(async()=>
 {
  EnsureTestApplication();var root=Path.Combine(Path.GetTempPath(),"compare-four-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(root);using var vm=new ReferenceColorWorkspaceViewModel(new Dialogs());await vm.LoadTargetAsync(Synthetic(root));await vm.CreateR53VariantAsync(true);await Settle(vm.Editor);Assert.IsTrue(vm.CaptureR54Still());var still=vm.R54Stills.Single();await vm.CreateR53VariantAsync(false);await vm.CreateR53VariantAsync(false);var active=vm.ActiveTarget!.ActiveEditVersionId;var ids=vm.R53Variants.Take(3).Select(v=>v.Id).ToArray();await vm.PrepareR53SharedComparisonAsync(ids,still);Assert.AreEqual(4,vm.R53CompareFrames.Count);var panel=new StudioSharedComparisonView();panel.SetFrames(vm.R53CompareFrames);panel.Measure(new Size(1000,600));panel.Arrange(new Rect(0,0,1000,600));panel.UpdateLayout();Assert.AreEqual(4,panel.Viewports.Count);panel.Viewports[0].State.SetZoom(2);panel.Viewports[0].State.PanBy(new Vector(10,15));foreach(var view in panel.Viewports.Skip(1)){Assert.AreEqual(panel.Viewports[0].State.Zoom,view.State.Zoom,1e-9);Assert.AreEqual(panel.Viewports[0].State.PanX,view.State.PanX,1e-9);}panel.SetWipe(true);panel.SetWipe(false);Assert.AreEqual(4,panel.Viewports.Count);vm.CloseR53VariantComparison();Assert.AreEqual(active,vm.ActiveTarget.ActiveEditVersionId);
 });
 [TestMethod]public Task NodeFastFineRejectStaleAndRiskFallbackWithoutExtraDecode()=>RunSta(async()=>
 {
  EnsureTestApplication();var root=Path.Combine(Path.GetTempPath(),"response-risk-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(root);var path=Path.Combine(root,"test.cr3");await File.WriteAllBytesAsync(path,[2,3,4]);var decoder=new Linear();using var vm=new ReferenceColorWorkspaceViewModel(new Dialogs(),rawDecoder:new Legacy(),professionalRawDecoder:decoder);await vm.LoadTargetAsync(path);await vm.CreateProfessionalRawCommand.ExecuteAsync(null);vm.Editor.AddAdjustmentNodeCommand.Execute("BasicTone");var p=ColorStudioToolCatalog.GetParameters(ColorStudioNodeType.BasicTone).Single(p=>p.Key=="exposure");vm.Editor.SetToolParameter(p,.1);vm.Editor.SetToolParameter(p,.2);vm.Editor.SetToolParameter(p,.3);Assert.IsFalse(vm.CaptureR54Still(),"Do not capture a stale fast/fine result");await vm.RawLocalPreviewWork;Assert.AreEqual(.3,vm.Editor.ToolValue(p),1e-12);Assert.IsFalse(vm.NodePreviewPending);Assert.IsNotNull(vm.LastNodeResponse);Assert.AreEqual(1,decoder.Count);using(var exact=ProfessionalRawPipeline.RenderPreview(vm.ActiveTarget!.LinearRawMaster!,vm.ActiveTarget.RawDefinition!,1600))Assert.AreEqual(Hash(RawDisplayBitmapAdapter.ToBitmap(exact.ToVisualRgb24())),Hash(vm.Editor.MatchedImage!));
  vm.Editor.AddMaskStroke(new([new(.5,.5)],.001,0,1,1));await vm.RawLocalPreviewWork;Assert.IsFalse(vm.LastNodeResponse!.FastAdmitted);Assert.IsNull(vm.LastNodeResponse.FastVisibleMs);Assert.AreEqual("细蒙版",vm.LastNodeResponse.Reason);var other=Path.Combine(root,"other.png");File.Copy(Synthetic(root),other);vm.Editor.SetToolParameter(p,.4);await vm.LoadTargetAsync(other);await vm.RawLocalPreviewWork;Assert.AreEqual("other.png",vm.ActiveTarget!.FileName);Assert.IsFalse(vm.NodePreviewPending);
 });
 static void CapturePanel(FrameworkElement view,string root,string name){var image=new RenderTargetBitmap((int)view.ActualWidth,(int)view.ActualHeight,96,96,PixelFormats.Pbgra32);image.Render(view);var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(image));using var stream=File.Create(Path.Combine(root,name));encoder.Save(stream);}
 static string Hash(BitmapSource b){var f=new FormatConvertedBitmap(b,PixelFormats.Rgb24,null,0);var bytes=new byte[f.PixelWidth*f.PixelHeight*3];f.CopyPixels(bytes,f.PixelWidth*3,0);return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes));}
 sealed class Linear:RAWSelectionAssistant.Core.Services.RawToJpeg.IProfessionalRawDecoder{public int Count;public async Task<ProfessionalRawMaster> DecodeAsync(string p,ProfessionalRawDefinition d,CancellationToken t=default){Count++;var a=new float[320*200*3];for(int y=0;y<200;y++)for(int x=0;x<320;x++)for(int c=0;c<3;c++)a[(y*320+x)*3+c]=.03f+.5f*x/320;return new(new RAWSelectionAssistant.Core.Services.Color.HighBitDepthImageBuffer(320,200,a,"16",ProfessionalRawPipeline.WorkingSpace),new("test","test","test",Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(await File.ReadAllBytesAsync(p,t))),d.DecodeKey,[1,1,1,1],[1,1,1,1],[1,0,0,0,0,1,0,0,0,0,1,0],65535));}}
 sealed class Legacy:RAWSelectionAssistant.Core.Services.RawToJpeg.IRawDecoder{public RawDecoderCapability GetCapability()=>throw new NotSupportedException();public Task<RawDecodedImage> DecodeAsync(string p,RawToJpegOptions o,CancellationToken t=default)=>Task.FromResult(RawDecodedImage.FromRgb48(320,200,1920,Enumerable.Repeat((ushort)20000,320*200*3).ToArray(),new("test","test",null,1,"sRGB")));}
 [TestMethod]public Task IndependentStillMetadataAndSharedComparisonReopen()=>RunSta(async()=>{var root=Environment.GetEnvironmentVariable("KITAO_STILL_WORKFLOW_ROOT");if(root is null||!File.Exists(Path.Combine(root,"STILL_EXPECTED.json"))){Assert.Inconclusive("Prior workflow root required");return;}EnsureTestApplication();using var d=JsonDocument.Parse(File.ReadAllText(Path.Combine(root,"STILL_EXPECTED.json")));Assert.AreNotEqual(d.RootElement.GetProperty("pid").GetInt32(),Environment.ProcessId);using var vm=new ReferenceColorWorkspaceViewModel(new Dialogs());await vm.LoadSessionAsync(d.RootElement.GetProperty("session").GetString()!);var still=vm.R54Stills.Single();await vm.PrepareR53SharedComparisonAsync([vm.ActiveTarget!.ActiveEditVersionId!.Value],still);Assert.AreEqual(2,vm.R53CompareFrames.Count);Assert.AreEqual(d.RootElement.GetProperty("SourceVersionId").GetGuid(),still.SourceVersionId);});
 sealed class Dialogs:IDialogService{public IReadOnlyList<string> ChooseFiles(string a,string b,bool c)=>[];public string? ChooseFolder(string a,string? b=null)=>null;public string? ChooseSaveFile(string a,string b,string c,string? d=null)=>null;public IReadOnlyList<string>? ManageQuickTools(IReadOnlyList<string> i)=>i;public void ShowInfo(string a){}public void ShowError(string a){}public bool Confirm(string a,string b)=>false;public HelpAction ShowHelp()=>HelpAction.None;public void ShowFeedback(){}public RawFileEntry? ChooseRawCandidate(IReadOnlyList<RawFileEntry> x)=>null;public bool ShowMediaDetails(MediaSelectionItem x,bool a)=>false;public void RevealFile(string a){}}
}
