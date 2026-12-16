using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using RAWSelectionAssistant.Core.Services.Projects;
using RAWSelectionAssistant.Views;
using RAWSelectionAssistant.ViewModels;
using static RAWSelectionAssistant.WpfTests.RuntimeCorrectionWpfTests;
namespace RAWSelectionAssistant.WpfTests;
[TestClass,DoNotParallelize]
public sealed class Rc82SkinSafetyTests
{
    static IEnumerable<T> Find<T>(DependencyObject root)where T:DependencyObject{if(root is T own)yield return own;for(int i=0;i<VisualTreeHelper.GetChildrenCount(root);i++)foreach(var child in Find<T>(VisualTreeHelper.GetChild(root,i)))yield return child;}
    [TestMethod]
    public Task RiskHintChangesAtFiftyWithoutLayoutOrRecipeSideEffectsAndResetsAcrossNodes()=>RunSta(async()=>
    {
        EnsureTestApplication();using var vm=new ReferenceColorWorkspaceViewModel(new Rc82LinearQualifierTestsDialogs());
        var skin=new ColorAdjustmentStackNode(Guid.NewGuid(),ColorStudioNodeType.SkinTone,"skin",NumericParameters:new Dictionary<string,double>{{"lightness_uniformity",30}});var other=new ColorAdjustmentStackNode(Guid.NewGuid(),ColorStudioNodeType.BasicTone,"tone");
        vm.Editor.ApplyTargetSnapshot(null,null,new([skin,other],ProcessingVersion:2),false,Guid.NewGuid());
        var bitmap=BitmapSource.Create(2,2,96,96,PixelFormats.Rgb24,null,new byte[]{170,110,80,170,110,80,170,110,80,170,110,80},6);bitmap.Freeze();await vm.Editor.SetSourceAsync(Guid.NewGuid(),bitmap);vm.Editor.SelectedAdjustmentNode=vm.Editor.AdjustmentNodes[0];
        var panel=new StudioToolPanel{NodeTypes="SkinTone",CompactRows=true,DataContext=vm};var window=new Window{Content=panel,Width=320,SizeToContent=SizeToContent.Height,ShowActivated=false,ShowInTaskbar=false};window.Show();
        try
        {
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);window.UpdateLayout();var button=Find<Button>(panel).Single(b=>AutomationProperties.GetAutomationId(b)=="SampleSkinToneTarget");double height=panel.ActualHeight;var snapshot=JsonSerializer.Serialize(vm.Editor.AdjustmentStack);
            Assert.AreEqual("从照片取样肤色目标",AutomationProperties.GetName(button));StringAssert.Contains(button.ToolTip.ToString(),"同色衣物");Assert.IsFalse(button.Content.ToString()!.Contains("⚠"));Assert.AreEqual(snapshot,JsonSerializer.Serialize(vm.Editor.AdjustmentStack));
            var parameter=ColorStudioToolCatalog.GetParameters(ColorStudioNodeType.SkinTone).Single(p=>p.Key=="lightness_uniformity");
            foreach(var value in new[]{50d,70d}){vm.Editor.SetToolParameter(parameter,value);await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);window.UpdateLayout();Assert.IsTrue(button.Content.ToString()!.Contains("⚠"));StringAssert.Contains(button.ToolTip.ToString(),"明度均匀≥50");StringAssert.Contains(button.ToolTip.ToString(),"蒙版");Assert.AreEqual(height,panel.ActualHeight,.1);Assert.AreEqual(value,vm.Editor.SelectedAdjustmentNode!.NumericParameters["lightness_uniformity"]);}
            var language=RAWSelectionAssistant.Services.StudioLocalizationService.Current;language.SetLanguage("en-US",false);StringAssert.Contains(button.ToolTip.ToString(),"Lightness uniformity >=50");language.SetLanguage("zh-CN",false);StringAssert.Contains(button.ToolTip.ToString(),"明度均匀≥50");
            vm.Editor.SelectedAdjustmentNode=vm.Editor.AdjustmentNodes[1];await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);Assert.IsFalse(button.Content.ToString()!.Contains("⚠"));
            vm.Editor.SelectedAdjustmentNode=vm.Editor.AdjustmentNodes[0];await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);Assert.IsTrue(button.Content.ToString()!.Contains("⚠"));
            vm.Editor.ReadOnlyTarget=true;Assert.IsFalse(button.IsEnabled);Assert.Throws<ElementNotEnabledException>(()=>((IInvokeProvider)new ButtonAutomationPeer(button).GetPattern(PatternInterface.Invoke)!).Invoke());await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);Assert.IsFalse(vm.Editor.IsSampling);vm.Editor.ReadOnlyTarget=false;
            vm.Editor.SetToolParameter(parameter,30);await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);Assert.IsFalse(button.Content.ToString()!.Contains("⚠"));Assert.AreEqual("从照片取样肤色目标",AutomationProperties.GetName(button));
        }
        finally{window.Close();}
    });
    sealed class Rc82LinearQualifierTestsDialogs:RAWSelectionAssistant.Services.IDialogService
    {public IReadOnlyList<string> ChooseFiles(string t,string f,bool m)=>[];public string? ChooseFolder(string t,string? initialDirectory=null)=>null;public string? ChooseSaveFile(string t,string f,string e,string? suggestedFileName=null)=>null;public IReadOnlyList<string>? ManageQuickTools(IReadOnlyList<string> ids)=>ids;public void ShowInfo(string message){}public void ShowError(string message){}public bool Confirm(string message,string title)=>false;public RAWSelectionAssistant.Services.HelpAction ShowHelp()=>RAWSelectionAssistant.Services.HelpAction.None;public void ShowFeedback(){}public RAWSelectionAssistant.Core.Models.RawFileEntry? ChooseRawCandidate(IReadOnlyList<RAWSelectionAssistant.Core.Models.RawFileEntry> c)=>null;public bool ShowMediaDetails(RAWSelectionAssistant.Core.Models.MediaSelectionItem i,bool b)=>false;public void RevealFile(string path){}}
}
