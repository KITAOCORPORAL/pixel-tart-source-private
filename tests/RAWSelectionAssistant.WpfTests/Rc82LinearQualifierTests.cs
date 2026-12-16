using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using RAWSelectionAssistant.Core.Services.Projects;
using RAWSelectionAssistant.ViewModels;
using RAWSelectionAssistant.Views;
using static RAWSelectionAssistant.WpfTests.RuntimeCorrectionWpfTests;
namespace RAWSelectionAssistant.WpfTests;
[TestClass,DoNotParallelize]
public sealed class Rc82LinearQualifierTests
{
    static IEnumerable<T> Find<T>(DependencyObject root)where T:DependencyObject{if(root is T own)yield return own;for(int i=0;i<VisualTreeHelper.GetChildrenCount(root);i++)foreach(var child in Find<T>(VisualTreeHelper.GetChild(root,i)))yield return child;}
    static async Task Wait(Func<bool> ready){var until=DateTime.UtcNow.AddSeconds(35);while(!ready()&&DateTime.UtcNow<until)await Task.Delay(50);Assert.IsTrue(ready());}
    static void Press(Button b)=>((IInvokeProvider)new ButtonAutomationPeer(b).GetPattern(PatternInterface.Invoke)!).Invoke();
    [TestMethod]
    public Task ActualQualifierDialogDrawsNodeMatteAppliesOnceAndPreservesLockedAndReloadedRecipe()=>Rc82RawProcessFixture.Run<Rc82LinearQualifierTests>(nameof(ActualQualifierDialogDrawsNodeMatteAppliesOnceAndPreservesLockedAndReloadedRecipe),()=>RunSta(async()=>
    {
        EnsureTestApplication();var root=Environment.GetEnvironmentVariable("KITAO_RC82_QUALIFIER_OUTPUT")??throw new InvalidOperationException("Isolated output required");Directory.CreateDirectory(root);
        var photo=Environment.GetEnvironmentVariable("KITAO_RC82_QUALIFIER_INPUT")??Environment.GetEnvironmentVariable("KITAO_RC7_GRAPH_PHOTO")??throw new InvalidOperationException("Authorized RAW required");var session=Path.Combine(root,"qualifier.ptstudio.json");
        using var vm=new ReferenceColorWorkspaceViewModel(new Rc7LinearDetailTestsDialogs());
        Assert.IsTrue(await vm.LoadTargetAsync(photo),vm.StatusText);Assert.IsTrue(await vm.CreateLinearGraphVariantAsync(LinearGraphV8.SRgb),vm.StatusText);
        var exposure=ColorStudioToolCatalog.GetParameters(ColorStudioNodeType.BasicTone).Single(p=>p.Key=="exposure");vm.Editor.SetToolParameter(exposure,1);await vm.RawLocalPreviewWork;
        var page=new PhotoGradePageView{DataContext=vm};var window=new Window{Content=page,Width=1550,Height=980,ShowActivated=false,ShowInTaskbar=false};window.Show();
        try
        {
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);Press((Button)page.FindName("R53ProMode"));await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            var range=Find<Button>(page).Single(b=>Equals(b.Content,"范围")&&b.IsVisible);Assert.IsTrue(range.IsEnabled);
            var before=JsonSerializer.Serialize(vm.Editor.AdjustmentStack);
            _=Dispatcher.CurrentDispatcher.BeginInvoke(()=>Press(range));await Wait(()=>window.OwnedWindows.Cast<Window>().Any(w=>w.IsVisible));var dialog=window.OwnedWindows.Cast<Window>().Single(w=>w.IsVisible);
            var hue=Find<CheckBox>(dialog).Single(x=>x.Name=="keyHueOn");((IToggleProvider)new CheckBoxAutomationPeer(hue).GetPattern(PatternInterface.Toggle)!).Toggle();
            var slider=Find<Slider>(dialog).Single(x=>x.Name=="keyHue");((IRangeValueProvider)new SliderAutomationPeer(slider).GetPattern(PatternInterface.RangeValue)!).SetValue(358);
            var radius=Find<Slider>(dialog).Single(x=>x.Name=="keyRadius");((IRangeValueProvider)new SliderAutomationPeer(radius).GetPattern(PatternInterface.RangeValue)!).SetValue(80);
            var sat=Find<CheckBox>(dialog).Single(x=>x.Name=="keySOn");((IToggleProvider)new CheckBoxAutomationPeer(sat).GetPattern(PatternInterface.Toggle)!).Toggle();
            var low=Find<Slider>(dialog).Single(x=>x.Name=="keySLow");((IRangeValueProvider)new SliderAutomationPeer(low).GetPattern(PatternInterface.RangeValue)!).SetValue(.2);
            await Wait(()=>Find<Image>(dialog).Single(x=>x.Name=="LinearQualifierMatte").Source is BitmapSource);
            await Task.Delay(350);
            var matte=(BitmapSource)Find<Image>(dialog).Single(x=>x.Name=="LinearQualifierMatte").Source;var bytes=new byte[matte.PixelWidth*matte.PixelHeight];matte.CopyPixels(bytes,matte.PixelWidth,0);Assert.IsTrue(bytes.Any(x=>x>0)&&bytes.Any(x=>x<255));
            Assert.AreEqual(before,JsonSerializer.Serialize(vm.Editor.AdjustmentStack),"Preview must not modify recipe");
            dialog.UpdateLayout();var screenshot=new RenderTargetBitmap((int)dialog.ActualWidth,(int)dialog.ActualHeight,96,96,PixelFormats.Pbgra32);screenshot.Render(dialog);var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(screenshot));using(var stream=File.Create(Path.Combine(root,"qualifier.png")))png.Save(stream);
            Press(Find<Button>(dialog).Single(b=>b.Name=="ApplyLinearRange"));await Wait(()=>!dialog.IsVisible);await vm.RawLocalPreviewWork;
            var node=vm.Editor.SelectedAdjustmentNode!;Assert.AreEqual(1d,node.NumericParameters["keyVersion"]);var after=JsonSerializer.Serialize(vm.Editor.AdjustmentStack);Assert.AreNotEqual(before,after);
            Press((Button)page.FindName("PhotoUndo"));await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);Assert.AreEqual(before,JsonSerializer.Serialize(vm.Editor.AdjustmentStack));Press((Button)page.FindName("PhotoRedo"));await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);Assert.AreEqual(after,JsonSerializer.Serialize(vm.Editor.AdjustmentStack));
            using var cancelled=new CancellationTokenSource();cancelled.Cancel();await Assert.ThrowsAsync<OperationCanceledException>(async()=>await vm.PreviewLinearQualifierAsync(node.Id,node.NumericParameters,cancelled.Token));
            vm.Editor.ReadOnlyTarget=true;Assert.IsFalse(vm.Editor.SetLinearRange(node.Id,new Dictionary<string,double>{{"keyInvert",1}}));Assert.IsNull(await vm.PreviewLinearQualifierAsync(node.Id,node.NumericParameters,default));vm.Editor.ReadOnlyTarget=false;
            vm.Editor.SelectedNodeLocked=true;Assert.IsFalse(vm.Editor.SetLinearRange(node.Id,new Dictionary<string,double>{{"keyInvert",1}}));Assert.IsNull(await vm.PreviewLinearQualifierAsync(node.Id,node.NumericParameters,default));vm.Editor.SelectedNodeLocked=false;
            await vm.SaveSessionAsync(session);using var restored=new ReferenceColorWorkspaceViewModel(new Rc7LinearDetailTestsDialogs());await restored.LoadSessionAsync(session);Assert.AreEqual(after,JsonSerializer.Serialize(restored.Editor.AdjustmentStack));
            File.WriteAllText(Path.Combine(root,"receipt.json"),JsonSerializer.Serialize(new{status="PASS",ProcessingVersion=8,space=LinearGraphV8.SRgb,node.NumericParameters,matteWidth=matte.PixelWidth,matteHeight=matte.PixelHeight,min=bytes.Min(),max=bytes.Max(),previewNoMutation=true,undoRedo=true,readOnly=true,locked=true,cancelled=true,reopen=true,scope="Actual WPF controls and authorized RAW, private desktop; bounded node-input matte, not physical mouse"},new JsonSerializerOptions{WriteIndented=true}));
        }
        finally{window.Close();page.DataContext=null;}
    }));
    [TestMethod]
    public Task BypassedZeroStrengthAndDetachedNodesExplainUnavailableWithoutBlackMatteOrRecipeMutation()=>Rc82RawProcessFixture.Run<Rc82LinearQualifierTests>(nameof(BypassedZeroStrengthAndDetachedNodesExplainUnavailableWithoutBlackMatteOrRecipeMutation),()=>RunSta(async()=>
    {
        EnsureTestApplication();
        var photo=Environment.GetEnvironmentVariable("KITAO_RC82_QUALIFIER_INPUT")??Environment.GetEnvironmentVariable("KITAO_RC7_GRAPH_PHOTO")??throw new InvalidOperationException("Authorized RAW required");
        using var vm=new ReferenceColorWorkspaceViewModel(new Rc7LinearDetailTestsDialogs());
        Assert.IsTrue(await vm.LoadTargetAsync(photo),vm.StatusText);Assert.IsTrue(await vm.CreateLinearGraphVariantAsync(LinearGraphV8.SRgb),vm.StatusText);
        var selected=vm.Editor.SelectedAdjustmentNode!;var original=vm.Editor.GraphView;
        var page=new PhotoGradePageView{DataContext=vm};var window=new Window{Content=page,Width=1550,Height=980,ShowActivated=false,ShowInTaskbar=false};window.Show();
        try
        {
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);Press((Button)page.FindName("R53ProMode"));await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            foreach(var (route,reason) in new[]{(original with{GroupEnabled=false},"整体旁路"),(original with{GroupAmount=0},"强度为 0"),(original with{Edges=original.Edges.Where(e=>e.To!=StudioNodeGraph.Output).ToArray()},"尚未完整接入输出")})
            {
                Assert.IsTrue(vm.Editor.CommitGraph(route),vm.Editor.StatusText);vm.Editor.SelectedAdjustmentNode=vm.Editor.AdjustmentNodes.Single(n=>n.Id==selected.Id);
                var before=JsonSerializer.Serialize(vm.Editor.AdjustmentStack);var definition=vm.ActiveTarget!.RawDefinition!;var master=vm.ActiveTarget.LinearRawMaster!;
                using var pixels=DocumentWorkingRendererV2.Region(master,definition,0,0,2,2,default);var reference=pixels.Rgb32.ToArray();
                StringAssert.Contains(vm.LinearQualifierUnavailableReason(selected.Id),reason);
                Assert.IsNull(await vm.PreviewLinearQualifierAsync(selected.Id,selected.NumericParameters,default),"Unavailable input must not become a black matte");
                Assert.AreEqual(before,JsonSerializer.Serialize(vm.Editor.AdjustmentStack));
                var range=Find<Button>(page).Single(b=>Equals(b.Content,"范围")&&b.IsVisible);
                _=Dispatcher.CurrentDispatcher.BeginInvoke(()=>Press(range));await Wait(()=>window.OwnedWindows.Cast<Window>().Any(w=>w.IsVisible));var dialog=window.OwnedWindows.Cast<Window>().Single(w=>w.IsVisible);
                await Wait(()=>Find<TextBlock>(dialog).Single(x=>x.Name=="LinearQualifierStatus").Text.Contains(reason));
                Assert.IsNull(Find<Image>(dialog).Single(x=>x.Name=="LinearQualifierMatte").Source);
                Press(Find<Button>(dialog).Single(b=>Equals(b.Content,"取消")));await Wait(()=>!dialog.IsVisible);
                Assert.AreEqual(before,JsonSerializer.Serialize(vm.Editor.AdjustmentStack));
                using var again=DocumentWorkingRendererV2.Region(master,definition,0,0,2,2,default);CollectionAssert.AreEqual(reference,again.Rgb32.ToArray());
            }
            Assert.IsTrue(vm.Editor.CommitGraph(original),vm.Editor.StatusText);vm.Editor.SelectedAdjustmentNode=vm.Editor.AdjustmentNodes.Single(n=>n.Id==selected.Id);
            Assert.AreEqual("",vm.LinearQualifierUnavailableReason(selected.Id));Assert.IsNotNull(await vm.PreviewLinearQualifierAsync(selected.Id,selected.NumericParameters,default));
        }
        finally{window.Close();page.DataContext=null;}
    }));

    sealed class Rc7LinearDetailTestsDialogs:RAWSelectionAssistant.Services.IDialogService
    {
        public IReadOnlyList<string> ChooseFiles(string t,string f,bool m)=>[];public string? ChooseFolder(string t,string? initialDirectory=null)=>null;public string? ChooseSaveFile(string t,string f,string e,string? suggestedFileName=null)=>null;public IReadOnlyList<string>? ManageQuickTools(IReadOnlyList<string> ids)=>ids;public void ShowInfo(string message){}public void ShowError(string message){}public bool Confirm(string message,string title)=>false;public RAWSelectionAssistant.Services.HelpAction ShowHelp()=>RAWSelectionAssistant.Services.HelpAction.None;public void ShowFeedback(){}public RAWSelectionAssistant.Core.Models.RawFileEntry? ChooseRawCandidate(IReadOnlyList<RAWSelectionAssistant.Core.Models.RawFileEntry> c)=>null;public bool ShowMediaDetails(RAWSelectionAssistant.Core.Models.MediaSelectionItem i,bool b)=>false;public void RevealFile(string path){}
    }
}
