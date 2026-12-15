using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using RAWSelectionAssistant.Core.Models;
using RAWSelectionAssistant.Core.Services.Color.ControlledIcc;
using RAWSelectionAssistant.Core.Services.Projects;
using RAWSelectionAssistant.Services;
using RAWSelectionAssistant.ViewModels;
using RAWSelectionAssistant.Views;
using static RAWSelectionAssistant.WpfTests.RuntimeCorrectionWpfTests;

namespace RAWSelectionAssistant.WpfTests;

[TestClass, DoNotParallelize]
public sealed class Rc7LinearGraphControlsTests
{
    [TestMethod]
    public Task PhotographerCanCreateParallelLinearGraphAndRecoverItFromLockedGroup() => RunSta(async () =>
    {
        EnsureTestApplication();
        var root = Environment.GetEnvironmentVariable("KITAO_RC7_GRAPH_OUTPUT") ?? Path.Combine(Path.GetTempPath(), "rc7-graph-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        var photo = Environment.GetEnvironmentVariable("KITAO_RC7_GRAPH_PHOTO") ?? Path.Combine(root, "input.jpg");
        if (!File.Exists(photo))
        {
            Assert.AreEqual(Path.Combine(root, "input.jpg"),photo,"Supplied photo must exist.");
            using var cms = new LcmsRgbEngine();
            var icc = Path.Combine(root,"test-srgb.icc");
            File.WriteAllBytes(icc,cms.StandardProfile("sRGB").Bytes());
            var sample = Enumerable.Range(0, 96 * 64 * 3).Select(i => (byte)(i % 160 + 30)).ToArray();
            var bitmap = BitmapSource.Create(96,64,96,96,PixelFormats.Rgb24,null,sample,96*3);
            var writer = new JpegBitmapEncoder { QualityLevel=95 };
            writer.Frames.Add(BitmapFrame.Create(bitmap,null,null,new(new[]{new ColorContext(new Uri(icc))})));
            using var stream=File.Create(photo);
            writer.Save(stream);
        }
        using var vm = new ReferenceColorWorkspaceViewModel(new Dialogs(photo,Path.Combine(root,"candidate.ptstudio.json")));
        var page = new PhotoGradePageView { DataContext = vm };
        var window = new Window { Content = page, Width = 1550, Height = 920, ShowInTaskbar = false, ShowActivated = false };
        window.Show();
        try
        {
            await Idle();
            var fileButton = (Button)page.FindName("PhotoExport");
            await Press(fileButton);
            var files = Menu(fileButton);
            var import = files.Items.OfType<MenuItem>().Single(x => Equals(x.Header,"导入照片…"));
            Invoke(import);
            await Until(() => vm.ActiveTarget?.Path == photo && !vm.IsLoading, () => "Import: " + vm.StatusText+" / "+vm.FailedTarget?.Error);
            files.IsOpen=false;
            var originalId = vm.ActiveTarget!.ActiveEditVersionId;
            var more=Find<Button>(page).Single(b => b.IsVisible && Equals(b.ToolTip,"文件与编辑操作"));
            await Press(more);
            var editMenu=Menu(more);
            var open=editMenu.Items.OfType<MenuItem>().Single(x=>Equals(x.Header,"新建线性变体 · PV8…"));
            Invoke(open);
            await Until(()=>window.OwnedWindows.Cast<Window>().Any(x=>x.IsVisible),()=>"Color dialog did not open");
            var dialog=window.OwnedWindows.Cast<Window>().Single(x=>x.IsVisible);
            await Press(Find<Button>(dialog).Single(x=>x.Name=="CreateLinearGraphVariant"));
            await Until(()=>!dialog.IsVisible,()=>"Create PV8: "+vm.StatusText);
            Assert.AreEqual(LinearGraphV8.Romm, vm.Editor.AdjustmentStack.WorkingSpace);
            Assert.AreEqual(8, vm.Editor.AdjustmentStack.ProcessingVersion);
            Assert.AreNotEqual(originalId,vm.ActiveTarget.ActiveEditVersionId);
            await Press((Button)page.FindName("R53ProMode"));
            var toolbar=(Grid)page.FindName("R54GraphToolbar");
            var fit=Find<Button>(toolbar).Single(x=>Equals(x.Content,"适应"));
            await Press(fit);
            var library=Find<Button>(toolbar).Single(x=>Equals(x.Content,"＋ 节点库"));
            async Task Add(string title)
            {
                await Press(library);
                var menu=Menu(library);
                var header=(StackPanel)menu.Items.OfType<MenuItem>().Single().Header;
                await Press(Find<Button>(header).Single(x=>Equals(x.Content,title)));
                await Until(()=>!menu.IsOpen,()=>"Node menu: "+vm.Editor.StatusText);
            }
            await Add("基础 / 曝光");
            Assert.HasCount(2,vm.Editor.AdjustmentNodes,vm.Editor.StatusText);
            await Add("并行 / 图层混合");
            Assert.HasCount(4,vm.Editor.AdjustmentNodes,vm.Editor.StatusText);
            var route=vm.Editor.GraphView;
            var mix=vm.Editor.AdjustmentNodes.Single(n=>n.Type==ColorStudioNodeType.GraphMix).Id;
            var branch=route.Edges.Single(e=>e.To==mix && e.Input=="layer").From;
            var inputBefore=route.Edges.Single(e=>e.To==branch);
            Assert.AreNotEqual(StudioNodeGraph.Source,inputBefore.From);
            await Press(fit);
            var surface=Find<StudioNodeGraphView>(page).Single();
            Assert.IsTrue(surface.IsVisible);
            Assert.IsTrue(route.Edges.Any(e=>e.To==mix && e.Input=="base"));
            Assert.AreEqual(6,route.Edges.Count);
            await vm.RawLocalPreviewWork;
            var before=DisplayMean(vm.Editor.MatchedImage!);
            var exposure=Find<Slider>(page).Single(x=>x.IsVisible && System.Windows.Automation.AutomationProperties.GetAutomationId(x)=="CompactStudioSlider-BasicTone-exposure");
            var exposureControl=(IRangeValueProvider)new SliderAutomationPeer(exposure).GetPattern(PatternInterface.RangeValue)!;
            exposureControl.SetValue(1);
            await vm.RawLocalPreviewWork;
            Assert.AreEqual(1d,vm.Editor.AdjustmentNodes.Single(x=>x.Id==branch).NumericParameters["exposure"]);
            var after=DisplayMean(vm.Editor.MatchedImage!);
            Assert.IsGreaterThan(before+1,after,"A positive EV in the half-strength branch must brighten the rendered photo.");
            var routeBeforeRewire=JsonSerializer.Serialize(vm.Editor.GraphView);
            var connect=(Button)page.FindName("R7ConnectInput");
            await Press(connect);
            var chooseParent=Menu(connect);
            var sourceItem=chooseParent.Items.OfType<MenuItem>().Single(x=>Equals(x.Header,"源图"));
            Invoke(sourceItem);
            await Until(()=>vm.Editor.GraphView.Edges.Any(e=>e.To==branch&&e.From==StudioNodeGraph.Source),()=>vm.Editor.StatusText);
            var serialized=JsonSerializer.Serialize(vm.Editor.GraphView);
            await Press((Button)page.FindName("PhotoUndo"));
            Assert.AreEqual(routeBeforeRewire,JsonSerializer.Serialize(vm.Editor.GraphView),"Undo connection");
            await Press((Button)page.FindName("PhotoRedo"));
            Assert.AreEqual(serialized,JsonSerializer.Serialize(vm.Editor.GraphView),"Redo connection");
            await vm.RawLocalPreviewWork;
            await vm.LayerThumbnailWork;
            Assert.IsNotNull(vm.LayerThumbnailContext, vm.LayerThumbnailFailure);
            Assert.IsTrue(vm.Editor.AdjustmentNodes.All(n=>vm.LayerThumbnailContext.Outputs.ContainsKey(n.Id)), vm.LayerThumbnailFailure);
            var boundSurface=Find<StudioNodeGraphView>(page).Single();
            Assert.IsTrue(vm.Editor.AdjustmentNodes.All(n=>boundSurface.Thumbnail?.Invoke(n.Id) is not null), "Visible graph must bind actual thumbnail output");
            await Idle();window.UpdateLayout();boundSurface.InvalidateVisual();await Dispatcher.Yield(DispatcherPriority.Render);await Idle();
            Capture(page,root,"professional");
            await Press((Button)page.FindName("R53SimpleMode"));
            var group=Find<TextBlock>(page).Single(x=>x.IsVisible&&x.Text=="▣ 专业组 🔒");
            var row=(Border)VisualTreeHelper.GetParent(VisualTreeHelper.GetParent(group));
            Assert.AreEqual(38d,row.ActualHeight);
            Assert.IsFalse(((ListBox)page.FindName("R53SimpleLayerList")).IsVisible);
            double groupDips=row.ActualHeight;
            Capture(page,root,"simple");
            await Press(Find<Button>(row).Single());
            Assert.AreEqual(serialized,JsonSerializer.Serialize(vm.Editor.GraphView));
            Assert.IsTrue(surface.IsVisible);
            Assert.AreEqual(8,vm.Editor.AdjustmentStack.ProcessingVersion);
            await Press(fileButton);
            Invoke(Menu(fileButton).Items.OfType<MenuItem>().Single(x=>Equals(x.Header,"保存项目 / 重试保存")));
            await Until(()=>vm.SessionPath!=null && File.Exists(vm.SessionPath),()=>vm.StatusText);
            var savedId=vm.ActiveTarget.ActiveEditVersionId;
            var priorTarget=vm.ActiveTarget;
            await Press(fileButton);
            Invoke(Menu(fileButton).Items.OfType<MenuItem>().Single(x=>Equals(x.Header,"打开项目…")));
            await Until(()=>vm.ActiveTarget!=null && !ReferenceEquals(vm.ActiveTarget,priorTarget) && !vm.IsLoading,()=>vm.StatusText);
            Assert.AreEqual(savedId,vm.ActiveTarget!.ActiveEditVersionId);
            Assert.AreEqual(serialized,JsonSerializer.Serialize(vm.Editor.GraphView),"Reload connection");
            File.WriteAllText(Path.Combine(root,"receipt.json"),JsonSerializer.Serialize(new{frontend="WPF product page hosted in test window",sourceSha256=Convert.ToHexString(HashFile(photo)),vm.Editor.AdjustmentStack.WorkingSpace,vm.Editor.AdjustmentStack.ProcessingVersion,interaction="WPF automation peers",groupDips,meanSrgbCodeBefore=before,meanSrgbCodeAfter=after,branchExposureEv=1,connectedSourceMenu=true,undoRedo=true,sessionReload=true,route=vm.Editor.GraphView,stableAfterSwitch=true}));
        }
        finally { foreach(Window child in window.OwnedWindows.Cast<Window>().ToArray()) child.Close(); window.Close(); page.DataContext=null; }
    });

    static IEnumerable<T> Find<T>(DependencyObject root) where T:DependencyObject
    {
        if(root is T match) yield return match;
        for(int i=0;i<VisualTreeHelper.GetChildrenCount(root);i++)
            foreach(var child in Find<T>(VisualTreeHelper.GetChild(root,i))) yield return child;
    }
    static ContextMenu Menu(FrameworkElement owner) => PresentationSource.CurrentSources.OfType<HwndSource>()
        // CurrentSources also includes HWNDs owned by other STA fixtures in a full test run.
        .Where(x=>x.Dispatcher==owner.Dispatcher && !x.IsDisposed && x.RootVisual!=null)
        .SelectMany(x=>Find<ContextMenu>(x.RootVisual))
        .Where(x=>x.IsOpen && ReferenceEquals(x.PlacementTarget,owner))
        .OrderByDescending(x=>x.Items.Count)
        .First();
    static async Task Idle()=>await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
    static void Invoke(MenuItem item)
    {
        Assert.IsTrue(item.IsEnabled,item.Header?.ToString());
        ((IInvokeProvider)new MenuItemAutomationPeer(item).GetPattern(PatternInterface.Invoke)!).Invoke();
    }
    static async Task Press(Button button)
    {
        Assert.IsTrue(button.IsVisible && button.IsEnabled,"Button unavailable: "+button.Content+" / "+button.ToolTip);
        ((IInvokeProvider)new ButtonAutomationPeer(button).GetPattern(PatternInterface.Invoke)!).Invoke();
        await Idle();
    }
    static async Task Until(Func<bool> ready,Func<string> error)
    {
        var watch=Stopwatch.StartNew();
        while(!ready() && watch.Elapsed<TimeSpan.FromSeconds(25)) await Task.Delay(50);
        Assert.IsTrue(ready(),error());
    }
    static double DisplayMean(BitmapSource image)
    {
        var rgb=new FormatConvertedBitmap(image,PixelFormats.Rgb24,null,0);
        var codes=new byte[rgb.PixelWidth*rgb.PixelHeight*3];
        rgb.CopyPixels(codes,rgb.PixelWidth*3,0);
        return codes.Average(x=>(double)x);
    }

    static byte[] HashFile(string path)
    {
        using var file=File.OpenRead(path);
        return SHA256.HashData(file);
    }

    static void Capture(FrameworkElement view,string directory,string name)
    {
        if(Environment.GetEnvironmentVariable("KITAO_RC7_GRAPH_OUTPUT")==null)return;
        var target=new RenderTargetBitmap((int)view.ActualWidth,(int)view.ActualHeight,96,96,PixelFormats.Pbgra32);
        target.Render(view);
        var writer=new PngBitmapEncoder();writer.Frames.Add(BitmapFrame.Create(target));
        using var stream=File.Create(Path.Combine(directory,name+".png"));writer.Save(stream);
    }
    sealed class Dialogs(string input,string session):IDialogService
    {
        public IReadOnlyList<string> ChooseFiles(string t,string f,bool m)=>[f.Contains("*.ptstudio.json")?session:input];
        public string? ChooseFolder(string t,string? initialDirectory=null)=>null;
        public string? ChooseSaveFile(string t,string f,string e,string? suggestedFileName=null)=>session;
        public IReadOnlyList<string>? ManageQuickTools(IReadOnlyList<string> ids)=>ids;
        public void ShowInfo(string message){} public void ShowError(string message){}
        public bool Confirm(string message,string title)=>File.Exists(session) && title==StudioLocalizationService.Current["SessionOpenTitle"];
        public HelpAction ShowHelp()=>HelpAction.None; public void ShowFeedback(){}
        public RawFileEntry? ChooseRawCandidate(IReadOnlyList<RawFileEntry> c)=>null;
        public bool ShowMediaDetails(MediaSelectionItem i,bool b)=>false; public void RevealFile(string path){}
    }
}
