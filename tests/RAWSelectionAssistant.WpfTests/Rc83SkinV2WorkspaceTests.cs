using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using RAWSelectionAssistant.Core.Services.Projects;
using RAWSelectionAssistant.Services;
using RAWSelectionAssistant.ViewModels;
using RAWSelectionAssistant.Views;
using static RAWSelectionAssistant.WpfTests.RuntimeCorrectionWpfTests;
namespace RAWSelectionAssistant.WpfTests;
[TestClass,DoNotParallelize]
public sealed class Rc83SkinV2WorkspaceTests
{
 static IEnumerable<T> Find<T>(DependencyObject o)where T:DependencyObject{if(o is T t)yield return t;for(int i=0;i<VisualTreeHelper.GetChildrenCount(o);i++)foreach(var c in Find<T>(VisualTreeHelper.GetChild(o,i)))yield return c;}
 [TestMethod] public Task VersionMenuKeepsLegacyUntilExplicitChoiceAndPersistsUndoReopenAndPngExport()=>Rc82RawProcessFixture.Run<Rc83SkinV2WorkspaceTests>(nameof(VersionMenuKeepsLegacyUntilExplicitChoiceAndPersistsUndoReopenAndPngExport),()=>ExerciseMenu(false));
 [TestMethod] public Task ProtectedBoundarySurvivesUndoIndependentEditorReopenAndPngExport()=>Rc82RawProcessFixture.Run<Rc83SkinV2WorkspaceTests>(nameof(ProtectedBoundarySurvivesUndoIndependentEditorReopenAndPngExport),()=>ExerciseMenu(true));
 private static Task ExerciseMenu(bool protect)=>RunSta(async()=>
 {
  EnsureTestApplication();var root=Path.Combine(Path.GetTempPath(),"rc83-skin-v2-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(root);
  try{
   var input=Path.Combine(root,"source.png");var bytes=Enumerable.Range(0,128*80).SelectMany(i=>new[]{(byte)(155+i%15),(byte)(100+i%7),(byte)(80+i%5)}).ToArray();var bitmap=BitmapSource.Create(128,80,96,96,PixelFormats.Rgb24,null,bytes,384);var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(bitmap));using(var f=File.Create(input))enc.Save(f);
   using var vm=new ReferenceColorWorkspaceViewModel(new Dialogs(root));await vm.LoadTargetAsync(input);vm.Editor.AddAdjustmentNodeCommand.Execute("SkinTone");var node=vm.Editor.SelectedAdjustmentNode!;Assert.IsFalse(node.NumericParameters.ContainsKey("skin_version"));
   var panel=new StudioToolPanel{NodeTypes="SkinTone",DataContext=vm};panel.Measure(new Size(400,800));panel.Arrange(new Rect(0,0,400,800));
   var button=Find<Button>(panel).Single(b=>System.Windows.Automation.AutomationProperties.GetAutomationId(b)=="SampleSkinToneTarget");
   var item=button.ContextMenu!.Items.OfType<MenuItem>().Single(m=>System.Windows.Automation.AutomationProperties.GetAutomationId(m)=="SkinAlgorithmV2");
   vm.Editor.SelectedNodeLocked=true;item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));Assert.IsFalse(vm.Editor.SelectedAdjustmentNode!.NumericParameters.ContainsKey("skin_version"));vm.Editor.SelectedNodeLocked=false;
   item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));Assert.AreEqual(2,vm.Editor.SelectedAdjustmentNode!.NumericParameters["skin_version"]);vm.Editor.UndoAdjustmentCommand.Execute(null);Assert.IsFalse(vm.Editor.SelectedAdjustmentNode!.NumericParameters.ContainsKey("skin_version"));vm.Editor.RedoAdjustmentCommand.Execute(null);Assert.AreEqual(2,vm.Editor.SelectedAdjustmentNode!.NumericParameters["skin_version"]);
   if (protect)
   {
       var edge=button.ContextMenu.Items.OfType<MenuItem>().Single(m=>System.Windows.Automation.AutomationProperties.GetAutomationId(m)=="SkinAlgorithmV201");
       edge.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
       Assert.AreEqual(201d,vm.Editor.SelectedAdjustmentNode!.NumericParameters["skin_version"]);
       vm.Editor.UndoAdjustmentCommand.Execute(null);
       Assert.AreEqual(2d,vm.Editor.SelectedAdjustmentNode!.NumericParameters["skin_version"]);
       vm.Editor.RedoAdjustmentCommand.Execute(null);
       Assert.AreEqual(201d,vm.Editor.SelectedAdjustmentNode!.NumericParameters["skin_version"]);
   }
   vm.Editor.SetToolParameter(ColorStudioToolCatalog.GetParameters(ColorStudioNodeType.SkinTone).Single(p=>p.Key=="lightness_uniformity"),70);var recipe=JsonSerializer.Serialize(vm.Editor.AdjustmentStack);
   var session=Path.Combine(root,"skin.ptstudio.json");await vm.SaveSessionAsync(session);using var reopened=new ReferenceColorWorkspaceViewModel(new Dialogs(root));await reopened.LoadSessionAsync(session);Assert.AreEqual(recipe,JsonSerializer.Serialize(reopened.Editor.AdjustmentStack));
   byte[] Pixels(BitmapSource b){var f=new FormatConvertedBitmap(b,PixelFormats.Rgb24,null,0);var p=new byte[f.PixelWidth*f.PixelHeight*3];f.CopyPixels(p,f.PixelWidth*3,0);return p;}
   var before=ColorStudioBitmapRenderer.Render(bitmap,vm.Editor.AdjustmentStack,null);var after=ColorStudioBitmapRenderer.Render(bitmap,reopened.Editor.AdjustmentStack,null);CollectionAssert.AreEqual(Pixels(before),Pixels(after));
   reopened.ActiveTarget!.IsSelected=true;reopened.QuickExportFormat=StudioExportFormat.Png;await reopened.ExportSelectedCommand.ExecuteAsync(null);Assert.AreEqual(ReferenceExportStatus.Succeeded,reopened.ActiveTarget.ExportStatus,reopened.ActiveTarget.Error);Assert.IsGreaterThanOrEqualTo(2,Directory.GetFiles(root,"*.png",SearchOption.AllDirectories).Length);CollectionAssert.AreEqual(bytes,Pixels(StudioQuickExport.Load(input)));
   reopened.PauseProjectThumbnails();await reopened.ProjectThumbnailWork;await reopened.AnalysisWork;await reopened.LayerThumbnailWork;vm.PauseProjectThumbnails();await vm.ProjectThumbnailWork;await vm.AnalysisWork;await vm.LayerThumbnailWork;
  }finally{Directory.Delete(root,true);}
 });
 sealed class Dialogs(string root):IDialogService{public IReadOnlyList<string> ChooseFiles(string t,string f,bool m=true)=>[];public string? ChooseFolder(string t,string? initialDirectory=null)=>root;public string? ChooseSaveFile(string t,string f,string e,string? suggestedFileName=null)=>null;public IReadOnlyList<string>? ManageQuickTools(IReadOnlyList<string> ids)=>null;public void ShowInfo(string m){}public void ShowError(string m){}public bool Confirm(string m,string t)=>true;public HelpAction ShowHelp()=>HelpAction.None;public void ShowFeedback(){}public RAWSelectionAssistant.Core.Models.RawFileEntry? ChooseRawCandidate(IReadOnlyList<RAWSelectionAssistant.Core.Models.RawFileEntry> c)=>null;public bool ShowMediaDetails(RAWSelectionAssistant.Core.Models.MediaSelectionItem i,bool a)=>false;public void RevealFile(string p){}}
}
