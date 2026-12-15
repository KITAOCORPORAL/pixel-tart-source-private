using System.Text.Json;
using System.IO;
using System.Security.Cryptography;
using System.Reflection;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using RAWSelectionAssistant.Core.Services.AssetLibrary.VisualAnalysis;
using RAWSelectionAssistant.Core.Services.Projects;
using RAWSelectionAssistant.Services;
using RAWSelectionAssistant.ViewModels;
using RAWSelectionAssistant.Views;
using static RAWSelectionAssistant.WpfTests.RuntimeCorrectionWpfTests;

namespace RAWSelectionAssistant.WpfTests;

[TestClass,DoNotParallelize]
public sealed class Rc8SkinSamplingAndGraphTests
{
    static BitmapSource Image(byte r,byte g,byte b)
    {
        var result=BitmapSource.Create(2,2,96,96,PixelFormats.Rgb24,null,Enumerable.Repeat(new[]{r,g,b},4).SelectMany(x=>x).ToArray(),6);
        result.Freeze();return result;
    }
    [TestMethod]
    public Task SkinSampleReadsTheNodeInputAndChangesTargetsInOneUndoStep()=>RunSta(async()=>
    {
        EnsureTestApplication();using var vm=new ReferenceColorWorkspaceViewModel(new Dialogs());
        var tone=new ColorAdjustmentStackNode(Guid.NewGuid(),ColorStudioNodeType.BasicTone,"Exposure",NumericParameters:new Dictionary<string,double>{{"exposure",.5}});
        var skin=new ColorAdjustmentStackNode(Guid.NewGuid(),ColorStudioNodeType.SkinTone,"Skin",NumericParameters:new Dictionary<string,double>{{"hue_uniformity",30},{"chroma_uniformity",20},{"lightness_uniformity",0}});
        var stack=new ColorAdjustmentStack([tone,skin],ProcessingVersion:2);
        vm.Editor.ApplyTargetSnapshot(null,null,stack,false,Guid.NewGuid());await vm.Editor.SetSourceAsync(Guid.NewGuid(),Image(170,110,80));
        vm.Editor.SelectedAdjustmentNode=vm.Editor.AdjustmentNodes[1];
        var source=new VisualPixelBuffer(2,2,Enumerable.Repeat(new byte[]{170,110,80},4).SelectMany(x=>x).ToArray());
        var prefix=stack with{Nodes=[tone]};var rendered=new ColorStudioRenderPipeline().Render(source,ColorStudioProcessingAnalysis.Create(source,prefix,null),null,prefix);
        using var owner=rendered.ProcessingPixels;
        var rgb=rendered.Pixels.Rgb24.ToArray();var expected=OklabColorSpace.FromSrgb(new VisualRgb24(rgb[0],rgb[1],rgb[2]));
        var before=JsonSerializer.Serialize(vm.Editor.AdjustmentStack);
        vm.Editor.StartSamplingCommand.Execute("肤色目标");Assert.IsTrue(await vm.CompleteRangeSampleAsync(.25,.25));
        var sampled=vm.Editor.SelectedAdjustmentNode!;var values=sampled.NumericParameters;
        Assert.AreEqual((Math.Atan2(expected.B,expected.A)*180/Math.PI+360)%360,values["target_hue"],1e-9);
        Assert.AreEqual(expected.Chroma,values["target_chroma"],1e-9);Assert.AreEqual(expected.L,values["target_lightness"],1e-9);
        Assert.AreEqual(values["target_hue"],values["center_hue"]);Assert.AreEqual(30,values["hue_uniformity"]);Assert.AreEqual(20,values["chroma_uniformity"]);Assert.AreEqual(0,values["lightness_uniformity"]);
        Assert.IsFalse(vm.Editor.IsSampling);var after=JsonSerializer.Serialize(vm.Editor.AdjustmentStack);
        vm.Editor.UndoAdjustmentCommand.Execute(null);Assert.AreEqual(before,JsonSerializer.Serialize(vm.Editor.AdjustmentStack));
        vm.Editor.RedoAdjustmentCommand.Execute(null);Assert.AreEqual(after,JsonSerializer.Serialize(vm.Editor.AdjustmentStack));
        var loaded=JsonSerializer.Deserialize<ColorAdjustmentStack>(after)!.Normalize();Assert.AreEqual(after,JsonSerializer.Serialize(loaded));
        var panel=new StudioToolPanel{NodeTypes="SkinTone",DataContext=vm.Editor};panel.Measure(new Size(400,800));panel.Arrange(new Rect(0,0,400,800));
        Assert.IsTrue(Find<Button>(panel).Any(x=>System.Windows.Automation.AutomationProperties.GetAutomationId(x)=="SampleSkinToneTarget"));
    });
    [TestMethod]
    public Task PendingSkinSampleCannotModifyEscapedLockedReadOnlyOrDifferentTargets()=>RunSta(async()=>
    {
        EnsureTestApplication();using var vm=new ReferenceColorWorkspaceViewModel(new Dialogs());var e=vm.Editor;
        var skin=new ColorAdjustmentStackNode(Guid.NewGuid(),ColorStudioNodeType.SkinTone,"Skin");var stack=new ColorAdjustmentStack([skin],ProcessingVersion:2);
        e.ApplyTargetSnapshot(null,null,stack,false,Guid.NewGuid());await e.SetSourceAsync(Guid.NewGuid(),Image(170,110,80));e.SelectedAdjustmentNode=e.AdjustmentNodes[0];
        var before=JsonSerializer.Serialize(e.AdjustmentStack);e.StartSamplingCommand.Execute("肤色目标");var pending=vm.CompleteRangeSampleAsync(.25,.25);e.CancelSamplingCommand.Execute(null);Assert.IsFalse(await pending);Assert.AreEqual(before,JsonSerializer.Serialize(e.AdjustmentStack));
        pending=vm.CompleteRangeSampleAsync(.25,.25);e.SampleMode="different";Assert.IsFalse(await pending);Assert.AreEqual(before,JsonSerializer.Serialize(e.AdjustmentStack));
        using(var cancel=new CancellationTokenSource()){cancel.Cancel();Assert.IsFalse(await vm.CompleteRangeSampleAsync(.25,.25,cancel.Token));}
        pending=vm.CompleteRangeSampleAsync(.25,.25);e.ApplyTargetSnapshot(null,null,stack,false,Guid.NewGuid());Assert.IsFalse(await pending);Assert.AreEqual(before,JsonSerializer.Serialize(e.AdjustmentStack));
        e.SelectedNodeLocked=true;Assert.IsFalse(await vm.CompleteRangeSampleAsync(.25,.25));e.SelectedNodeLocked=false;
        e.ReadOnlyTarget=true;Assert.IsFalse(await vm.CompleteRangeSampleAsync(.25,.25));e.ReadOnlyTarget=false;
        e.LinearDocumentEditing=true;Assert.IsFalse(await vm.CompleteRangeSampleAsync(.25,.25));e.LinearDocumentEditing=false;
        Assert.IsFalse(e.TryCompleteSkinSample(new(128,128,128)));Assert.IsFalse(e.TryCompleteSkinSample(new(0,0,0)));Assert.IsFalse(e.TryCompleteSkinSample(new(255,255,255)));
        Assert.AreEqual(before,JsonSerializer.Serialize(e.AdjustmentStack));
    });
    [TestMethod]
    public Task GraphZoomPreservesThePointerAnchorIncludingTheDevelopedStageLane()=>RunSta(async()=>
    {
        EnsureTestApplication();using var vm=new ReferenceColorWorkspaceViewModel(new Dialogs());var view=new StudioNodeGraphView(vm.Editor);
        view.DevelopedStage=()=>new(2,Guid.NewGuid(),null,3,3,"hash","frame","{}");view.RefreshDevelopedStage();Assert.IsNotNull(view.Stage);
        view.Restore(new(16,23),.8);var point=new Point(430,157);var world=new Point((point.X-view.Pan.X)/view.Zoom,(point.Y-view.Pan.Y)/view.Zoom);
        view.ZoomAt(point,120);Assert.AreEqual(point.X,world.X*view.Zoom+view.Pan.X,1e-9);Assert.AreEqual(point.Y,world.Y*view.Zoom+view.Pan.Y,1e-9);
        view.ZoomAt(point,-120);Assert.AreEqual(.8,view.Zoom,1e-12);Assert.AreEqual(16,view.Pan.X,1e-9);Assert.AreEqual(23,view.Pan.Y,1e-9);
        view.Restore(new(double.NaN,0),double.NaN);Assert.AreEqual(.8,view.Zoom,1e-12);Assert.AreEqual(16,view.Pan.X,1e-9);
        view.ZoomAt(new(double.PositiveInfinity,0),120);Assert.AreEqual(.8,view.Zoom,1e-12);await Task.CompletedTask;
    });
    [TestMethod]
    public Task ActualSkinButtonAndPhotoPickPersistThroughProjectReopenAndRender()=>RunSta(async()=>
    {
        EnsureTestApplication();
        var root=Environment.GetEnvironmentVariable("KITAO_RC8_SKIN_OUTPUT")??Path.Combine(Path.GetTempPath(),"rc8-skin-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(root);
        var input=Path.Combine(root,"skin.png");var project=Path.Combine(root,"skin.ptstudio.json");
        var bitmap=BitmapSource.Create(96,64,96,96,PixelFormats.Rgb24,null,Enumerable.Repeat(new byte[]{170,110,80},96*64).SelectMany(x=>x).ToArray(),96*3);
        var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bitmap));using(var stream=File.Create(input))png.Save(stream);
        var original=SHA256.HashData(File.ReadAllBytes(input));
        using var vm=new ReferenceColorWorkspaceViewModel(new Dialogs(input));
        var page=new PhotoGradePageView{DataContext=vm};var window=new Window{Content=page,Width=1550,Height=920,ShowActivated=false,ShowInTaskbar=false};window.Show();
        try
        {
            await vm.ChooseTargetCommand.ExecuteAsync(null);await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            Assert.IsNotNull(vm.ActiveTarget);Assert.IsFalse(vm.Editor.ReadOnlyTarget);
            vm.Editor.AddAdjustmentNodeCommand.Execute("SkinTone");var skin=vm.Editor.SelectedAdjustmentNode!;Assert.AreEqual(ColorStudioNodeType.SkinTone,skin.Type);
            vm.R53Professional=true;page.ApplyR53Layout();typeof(PhotoGradePageView).GetMethod("OpenR53Panel",BindingFlags.Instance|BindingFlags.NonPublic)!.Invoke(page,null);
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);window.UpdateLayout();
            var button=Find<Button>(page).Single(b=>b.IsVisible&&System.Windows.Automation.AutomationProperties.GetAutomationId(b)=="SampleSkinToneTarget");
            ((IInvokeProvider)new ButtonAutomationPeer(button).GetPattern(PatternInterface.Invoke)!).Invoke();await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);Assert.IsTrue(vm.Editor.IsSampling);
            var viewport=(FrameworkElement)page.FindName("PhotoViewport");Assert.IsGreaterThan(1d,viewport.ActualWidth);
            var point=new Point(viewport.ActualWidth*.5,viewport.ActualHeight*.5);
            var sampleTask=(Task)typeof(PhotoGradePageView).GetMethod("SampleR54ColorAsync",BindingFlags.Instance|BindingFlags.NonPublic)!.Invoke(page,[point])!;await sampleTask;
            Assert.IsFalse(vm.Editor.IsSampling,vm.Editor.StatusText);Assert.IsTrue(vm.Editor.SelectedAdjustmentNode!.NumericParameters.ContainsKey("target_hue"));
            var parameter=ColorStudioToolCatalog.GetParameters(ColorStudioNodeType.SkinTone).Single(p=>p.Key=="hue_uniformity");vm.Editor.SetToolParameter(parameter,35);
            vm.Editor.CopyCurrentLookTo([vm.ActiveTarget!]);var serialized=JsonSerializer.Serialize(vm.Editor.AdjustmentStack);
            var rendered=ColorStudioBitmapRenderer.Render(bitmap,vm.Editor.AdjustmentStack,null);byte[] Bytes(BitmapSource b){var f=new FormatConvertedBitmap(b,PixelFormats.Rgb24,null,0);var bytes=new byte[f.PixelWidth*f.PixelHeight*3];f.CopyPixels(bytes,f.PixelWidth*3,0);return bytes;}
            var before=Bytes(rendered);await vm.SaveSessionAsync(project);var variant=vm.ActiveTarget!.ActiveEditVersionId;
            await vm.LoadSessionAsync(project);Assert.AreEqual(variant,vm.ActiveTarget!.ActiveEditVersionId);Assert.AreEqual(serialized,JsonSerializer.Serialize(vm.Editor.AdjustmentStack));
            var after=ColorStudioBitmapRenderer.Render(bitmap,vm.Editor.AdjustmentStack,null);CollectionAssert.AreEqual(before,Bytes(after));CollectionAssert.AreEqual(original,SHA256.HashData(File.ReadAllBytes(input)));
            var capture=new RenderTargetBitmap((int)page.ActualWidth,(int)page.ActualHeight,96,96,PixelFormats.Pbgra32);capture.Render(page);var writer=new PngBitmapEncoder();writer.Frames.Add(BitmapFrame.Create(capture));using(var stream=File.Create(Path.Combine(root,"skin-target.png")))writer.Save(stream);
            File.WriteAllText(Path.Combine(root,"result.json"),JsonSerializer.Serialize(new{scope="Real product page hosted in WPF test window; button automation and viewport sampling handler",sampled=true,variantStable=true,saveReopen=true,sourceUnchanged=true,renderSha256=Convert.ToHexString(SHA256.HashData(before)),parameters=vm.Editor.AdjustmentStack.Nodes.Single(n=>n.Type==ColorStudioNodeType.SkinTone).NumericParameters}));
        }
        finally{window.Close();page.DataContext=null;}
    });
    [TestMethod]
    public Task OrdinaryExposureNodeMaskLockUndoVariantReopenAndThumbnailRemainAvailable()=>RunSta(async()=>
    {
        EnsureTestApplication();var root=Path.Combine(Path.GetTempPath(),"rc8-node-mask-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(root);
        var input=Path.Combine(root,"input.png");var frame=Image(170,110,80);var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(frame));using(var stream=File.Create(input))encoder.Save(stream);
        var hash=SHA256.HashData(File.ReadAllBytes(input));
        using var vm=new ReferenceColorWorkspaceViewModel(new Dialogs(input));await vm.ChooseTargetCommand.ExecuteAsync(null);
        var parameter=ColorStudioToolCatalog.GetParameters(ColorStudioNodeType.BasicTone).Single(p=>p.Key=="exposure");vm.Editor.SetToolParameter(parameter,.3);
        vm.Editor.AddMaskStroke(new([new(.25,.5)],.2,.5,.8,1));var target=vm.ActiveTarget!;
        Assert.IsNotNull(vm.Editor.SelectedAdjustmentNode!.LocalMask);Assert.HasCount(1,vm.Editor.SelectedAdjustmentNode.LocalMask.Strokes);
        var before=JsonSerializer.Serialize(vm.Editor.AdjustmentStack);
        vm.Editor.SelectedNodeLocked=true;var locked=JsonSerializer.Serialize(vm.Editor.AdjustmentStack);vm.Editor.SetToolParameter(parameter,2);vm.Editor.AddMaskStroke(new([new(.7,.5)],.2,.5,.8,1));Assert.AreEqual(locked,JsonSerializer.Serialize(vm.Editor.AdjustmentStack));vm.Editor.SelectedNodeLocked=false;
        vm.Editor.InvertLocalMask();Assert.AreNotEqual(before,JsonSerializer.Serialize(vm.Editor.AdjustmentStack));await vm.PhotoGradeUndoCommand.ExecuteAsync(null);Assert.AreEqual(before,JsonSerializer.Serialize(vm.Editor.AdjustmentStack));await vm.PhotoGradeRedoCommand.ExecuteAsync(null);
        var frozen=JsonSerializer.Serialize(vm.Editor.AdjustmentStack);await vm.LayerThumbnailWork;Assert.IsNotNull(vm.LayerThumbnailContext,vm.LayerThumbnailFailure);Assert.IsTrue(vm.LayerThumbnailContext.Outputs.ContainsKey(vm.Editor.SelectedAdjustmentNode.Id));Assert.IsTrue(vm.LayerThumbnailContext.Masks.ContainsKey(vm.Editor.SelectedAdjustmentNode.Id));
        var original=target.ActiveEditVersionId!.Value;await vm.CreateR53VariantAsync(false);vm.Editor.SetToolParameter(parameter,-.5);await vm.SwitchEditVersionAsync(original);Assert.AreEqual(frozen,JsonSerializer.Serialize(vm.Editor.AdjustmentStack));
        var project=Path.Combine(root,"project.ptstudio.json");await vm.SaveSessionAsync(project);using var reopened=new ReferenceColorWorkspaceViewModel(new Dialogs(input));await reopened.LoadSessionAsync(project);Assert.AreEqual(original,reopened.ActiveTarget!.ActiveEditVersionId);Assert.AreEqual(frozen,JsonSerializer.Serialize(reopened.Editor.AdjustmentStack));CollectionAssert.AreEqual(hash,SHA256.HashData(File.ReadAllBytes(input)));
    });
    static IEnumerable<T> Find<T>(DependencyObject root)where T:DependencyObject{if(root is T t)yield return t;for(int i=0;i<VisualTreeHelper.GetChildrenCount(root);i++)foreach(var child in Find<T>(VisualTreeHelper.GetChild(root,i)))yield return child;}
    sealed class Dialogs(string? input=null):IDialogService
    {
        public IReadOnlyList<string> ChooseFiles(string t,string f,bool m)=>input is null?[]:[input];public string? ChooseFolder(string t,string? initialDirectory=null)=>null;public string? ChooseSaveFile(string t,string f,string e,string? suggestedFileName=null)=>null;public IReadOnlyList<string>? ManageQuickTools(IReadOnlyList<string> ids)=>ids;public void ShowInfo(string m){}public void ShowError(string m){}public bool Confirm(string m,string t)=>false;public HelpAction ShowHelp()=>HelpAction.None;public void ShowFeedback(){}public RAWSelectionAssistant.Core.Models.RawFileEntry? ChooseRawCandidate(IReadOnlyList<RAWSelectionAssistant.Core.Models.RawFileEntry> c)=>null;public bool ShowMediaDetails(RAWSelectionAssistant.Core.Models.MediaSelectionItem i,bool b)=>false;public void RevealFile(string p){}
    }
}
