using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Text.Json;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using RAWSelectionAssistant.Core.Models;
using RAWSelectionAssistant.Core.Services;
using RAWSelectionAssistant.Core.Services.Projects;
using RAWSelectionAssistant.Services;
using RAWSelectionAssistant.ViewModels;
using RAWSelectionAssistant.Views;
using static RAWSelectionAssistant.WpfTests.RuntimeCorrectionWpfTests;

namespace RAWSelectionAssistant.WpfTests;

[TestClass, DoNotParallelize]
public sealed class CustomerConfirmedRenderTests
{
    [TestMethod]
    public Task CustomerSeesActiveEditAndReceivesThosePixelsAfterSameIdEditAndReopen() => RunSta(async () =>
    {
        EnsureTestApplication();
        var root = Directory.CreateTempSubdirectory("studio-confirmed-render-").FullName;
        try
        {
            var dialogs = new Dialogs(root);
            using var vm = new ReferenceColorWorkspaceViewModel(dialogs);
            var project = Guid.NewGuid(); vm.BindWorkflowProject(project);
            var source = Path.Combine(root,"test.png");
            StudioQuickExport.Encode(BitmapSource.Create(24,16,96,96,PixelFormats.Rgb24,null,
                Enumerable.Repeat((byte)96,24*16*3).ToArray(),24*3),source,source,StudioExportFormat.Png);
            await vm.LoadTargetAsync(source);
            var target = vm.ActiveTarget!;
            var exposure = ColorStudioToolCatalog.GetParameters(ColorStudioNodeType.BasicTone).Single(p => p.Key == "exposure");
            async Task Develop(double ev) { vm.Editor.SetToolParameter(exposure,ev); await vm.Editor.ApplyCommand.ExecuteAsync(null); await vm.AnalysisWork; }
            await Develop(-1); vm.SetR53MainVariant(); var main = target.ActiveEditVersionId;
            await vm.CreateR53VariantAsync(false); await Develop(1); var active = target.ActiveEditVersionId;
            Assert.AreNotEqual(main,active); target.IsSelected = true;
            StudioExportReceipt? sent = null; byte[]? sentPixels = null;
            vm.ValidateOnlineSelection = _ => Task.FromResult<string?>(null);
            vm.OpenOnlineSelection = async paths =>
            {
                var path = paths.Single(); sentPixels=Pixels(path);
                sent=JsonSerializer.Deserialize<StudioExportReceipt>(await File.ReadAllTextAsync(path+".kitao-export.json")); return true;
            };
            await vm.PrepareOnlineSelectionCommand.ExecuteAsync(null);
            Assert.IsNotNull(sent,vm.StatusText); Assert.IsNotNull(sent.SelectionVersion); Assert.AreEqual(project,sent.SelectionWorkflowProjectId);
            Assert.AreEqual(active,sent.EditVersionId); Assert.AreEqual(target.Id,sent.StudioTargetId);
            Assert.AreEqual(1d,sent.SelectionVersion.Stack!.Nodes.Single(n => n.Type==ColorStudioNodeType.BasicTone).NumericParameters["exposure"]);
            await Develop(-1.5); Assert.AreEqual(active,target.ActiveEditVersionId,"same edit ID now renders a different recipe");
            target.ConfirmedCustomerVersion = new(project,target.Id,sent.SelectionVersion);
            vm.UpdateCustomerSelectionState(Guid.NewGuid(),null);
            var session = Path.Combine(root,"work.ptstudio.json"); await vm.SaveSessionAsync(session);
            using var reopened = new ReferenceColorWorkspaceViewModel(dialogs); await reopened.LoadSessionAsync(session);
            var retained = reopened.ActiveTarget!; retained.IsSelected = false; reopened.QuickExportFormat=StudioExportFormat.Png;
            await reopened.ExportCustomerSelectionCommand.ExecuteAsync(null);
            var output=Directory.GetFiles(root,"*_仿色.png").Single();
            CollectionAssert.AreEqual(sentPixels!,Pixels(output));
            var receipt=JsonSerializer.Deserialize<StudioExportReceipt>(await File.ReadAllTextAsync(output+".kitao-export.json"))!;
            Assert.AreEqual(active,receipt.EditVersionId); Assert.AreEqual(target.Id,receipt.StudioTargetId);
            Assert.AreEqual(-1.5,reopened.Editor.ToolValue(exposure)); Assert.AreEqual(main,retained.EditVersions.Single(v=>v.IsMain).Id);
            dialogs.Folder = Directory.CreateDirectory(Path.Combine(root,"generic")).FullName; retained.IsSelected=true;
            await reopened.ExportSelectedCommand.ExecuteAsync(null); var generic=Directory.GetFiles(dialogs.Folder,"*_仿色.png").Single();
            Assert.AreEqual(main,JsonSerializer.Deserialize<StudioExportReceipt>(await File.ReadAllTextAsync(generic+".kitao-export.json"))!.EditVersionId);
            Assert.IsFalse(Pixels(generic).SequenceEqual(sentPixels!),"ordinary export must keep its explicit main");
        }
        finally { Directory.Delete(root,true); }
    });

    [TestMethod]
    public Task FilmstripAndPhotoDetailsIdentifyTheFrozenEditIndependentlyOfManualChecks() => RunSta(async () =>
    {
        EnsureTestApplication();
        var root = Directory.CreateTempSubdirectory("studio-confirmed-display-").FullName;
        try
        {
            using var vm = new ReferenceColorWorkspaceViewModel(new Dialogs(root));
            foreach (var (folder, shade) in new[] { ("A", (byte)80), ("B", (byte)170) })
            {
                var path = Path.Combine(Directory.CreateDirectory(Path.Combine(root, folder)).FullName, "same.png");
                StudioQuickExport.Encode(BitmapSource.Create(8, 8, 96, 96, PixelFormats.Rgb24, null,
                    Enumerable.Repeat(shade, 8 * 8 * 3).ToArray(), 24), path, path, StudioExportFormat.Png);
                await vm.LoadTargetAsync(path);
            }
            var photoA = vm.Targets.First();
            var photoB = vm.ActiveTarget!;
            var view = new PhotoGradePageView { DataContext = vm };
            var strip = (ListBox)view.FindName("PhotoStrip");
            view.Measure(new Size(1600, 900));
            view.Arrange(new Rect(0, 0, 1600, 900));
            view.UpdateLayout();
            await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            static TextBlock Badge(DependencyObject item)
            {
                foreach (var child in Descendants(item))
                    if (child is TextBlock text && AutomationProperties.GetAutomationId(text) == "PhotoCustomerConfirmedBadge") return text;
                throw new AssertFailedException("PhotoCustomerConfirmedBadge missing from the rendered filmstrip item.");
            }
            static IEnumerable<DependencyObject> Descendants(DependencyObject parent)
            {
                for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
                {
                    var child = VisualTreeHelper.GetChild(parent, i);
                    yield return child;
                    foreach (var nested in Descendants(child)) yield return nested;
                }
            }
            var badgeA = (Border)Badge(strip.ItemContainerGenerator.ContainerFromItem(photoA)).Parent;
            var badgeB = (Border)Badge(strip.ItemContainerGenerator.ContainerFromItem(photoB)).Parent;
            var details = (TextBlock)view.FindName("PhotoCustomerConfirmedDetails");
            Assert.AreEqual(Visibility.Collapsed, badgeB.Visibility);
            var published = photoB.EditVersions.Single(v => v.Id == photoB.ActiveEditVersionId) with
            {
                Name = "客户暖版",
                Stack = new([new(Guid.NewGuid(), ColorStudioNodeType.BasicTone, "基础调整",
                    NumericParameters: new Dictionary<string, double> { ["exposure"] = 1.25 })])
            };
            photoB.ConfirmedCustomerVersion = new(Guid.NewGuid(), photoB.Id, published);
            photoA.IsSelected = true; photoB.IsSelected = false;
            Assert.AreEqual(Visibility.Collapsed, badgeA.Visibility);
            Assert.AreEqual(Visibility.Visible, badgeB.Visibility);
            Assert.AreEqual(Visibility.Visible, details.Visibility);
            StringAssert.Contains(details.Text, photoB.Path);
            StringAssert.Contains(details.Text, "确认变体 · 客户暖版");
            StringAssert.Contains(details.Text, $"曝光 {1.25:+0.00} EV");
            StringAssert.Contains((string)details.ToolTip, published.Id.ToString());
            await vm.ActivateTargetCommand.ExecuteAsync(photoA);
            Assert.AreEqual(Visibility.Collapsed, details.Visibility);
            Assert.IsTrue(string.IsNullOrEmpty(details.Text));
            photoB.ConfirmedCustomerVersion = null;
            Assert.AreEqual(Visibility.Collapsed, badgeB.Visibility);
            view.DataContext = null;
        }
        finally { Directory.Delete(root, true); }
    });

    [TestMethod]
    public Task FailedCustomerExportRetriesOriginalConfirmationButRejectsChangedSnapshotWithSameId() => RunSta(async () =>
    {
        EnsureTestApplication();
        var root=Directory.CreateTempSubdirectory("studio-customer-retry-").FullName;
        try
        {
            var dialogs=new Dialogs(root); using var vm=new ReferenceColorWorkspaceViewModel(dialogs);
            var workflow=Guid.NewGuid();var album=Guid.NewGuid();vm.BindWorkflowProject(workflow);
            var source=Path.Combine(root,"retry.png");
            StudioQuickExport.Encode(BitmapSource.Create(8,8,96,96,PixelFormats.Rgb24,null,
                Enumerable.Repeat((byte)80,8*8*3).ToArray(),8*3),source,source,StudioExportFormat.Png);
            await vm.LoadTargetAsync(source); await vm.SaveSessionAsync(Path.Combine(root,"project.ptstudio.json"));
            var target=vm.ActiveTarget!;var version=target.EditVersions.Single(v=>v.Id==target.ActiveEditVersionId);
            var binding=new StudioConfirmedVersionBinding(workflow,target.Id,version);
            target.ConfirmedCustomerVersion=binding;vm.UpdateCustomerSelectionState(album,null);vm.QuickExportFormat=StudioExportFormat.Png;
            var existing=Path.Combine(root,"retry_仿色.png");await File.WriteAllTextAsync(existing,"Existing photographer file");
            await vm.ExportCustomerSelectionCommand.ExecuteAsync(null);
            Assert.AreEqual("Existing photographer file",await File.ReadAllTextAsync(existing));Assert.IsTrue(vm.CanRetryFailedExport);
            File.Delete(existing);
            var stack=new ColorAdjustmentStack([new(Guid.NewGuid(),ColorStudioNodeType.BasicTone,"Exposure",NumericParameters:new Dictionary<string,double>{{"exposure",1.5}})]);
            target.ConfirmedCustomerVersion=binding with {Version=version with {Stack=stack}};
            await vm.RetryFailedExportCommand.ExecuteAsync(null);Assert.IsFalse(File.Exists(existing));StringAssert.Contains(vm.StatusText,"确认结果已变化");
            target.ConfirmedCustomerVersion=binding;
            await vm.RetryFailedExportCommand.ExecuteAsync(null); Assert.IsTrue(File.Exists(existing));
            var receipt=JsonSerializer.Deserialize<StudioExportReceipt>(await File.ReadAllTextAsync(existing+".kitao-export.json"))!;
            Assert.AreEqual(version.Id,receipt.EditVersionId); Assert.AreEqual(target.Id,receipt.StudioTargetId);
        }
        finally { Directory.Delete(root,true); }
    });

    [TestMethod]
    public Task CustomerExportRejectsMissingConfirmedPhotoAndDoesNotUseManualSelectionForEmptyResult() => RunSta(async () =>
    {
        EnsureTestApplication();
        var root=Directory.CreateTempSubdirectory("studio-customer-incomplete-").FullName;
        try
        {
            var dialogs=new Dialogs(root); using var vm=new ReferenceColorWorkspaceViewModel(dialogs);
            var workflow=Guid.NewGuid();var album=Guid.NewGuid();vm.BindWorkflowProject(workflow);
            foreach(var name in new[]{"A","B"})
            {
                var path=Path.Combine(root,name+".png");
                StudioQuickExport.Encode(BitmapSource.Create(8,8,96,96,PixelFormats.Rgb24,null,
                    Enumerable.Repeat((byte)(name=="A"?80:100),8*8*3).ToArray(),24),path,path,StudioExportFormat.Png);
                await vm.LoadTargetAsync(path);
            }
            await vm.SaveSessionAsync(Path.Combine(root,"photos.ptstudio.json"));
            foreach(var t in vm.Targets) t.ConfirmedCustomerVersion=new(workflow,t.Id,t.EditVersions.Single(v=>v.Id==t.ActiveEditVersionId));
            vm.UpdateCustomerSelectionState(album,null); var missing=vm.Targets.Last(); vm.Targets.Remove(missing);
            await vm.ExportCustomerSelectionCommand.ExecuteAsync(null);
            Assert.IsEmpty(Directory.GetFiles(root,"*_仿色.png"));StringAssert.Contains(vm.StatusText,"未全部载入");
            vm.Targets[0].ConfirmedCustomerVersion=null; vm.Targets[0].IsSelected=true; vm.UpdateCustomerSelectionState(Guid.NewGuid(),null);
            await vm.ExportCustomerSelectionCommand.ExecuteAsync(null);
            Assert.IsEmpty(Directory.GetFiles(root,"*_仿色.png")); StringAssert.Contains(vm.StatusText,"没有已确认");
        }
        finally { Directory.Delete(root,true); }
    });

    private static byte[] Pixels(string path)
    {
        using var stream=File.OpenRead(path); var frame=BitmapDecoder.Create(stream,BitmapCreateOptions.None,BitmapCacheOption.OnLoad).Frames[0];
        var rgb=new FormatConvertedBitmap(frame,PixelFormats.Rgb24,null,0); var data=new byte[rgb.PixelWidth*rgb.PixelHeight*3]; rgb.CopyPixels(data,rgb.PixelWidth*3,0); return data;
    }

    private sealed class Dialogs(string root) : IDialogService
    {
        public string Folder {get;set;}=root;
        public string? ChooseFolder(string t,string? d=null)=>Folder;
        public IReadOnlyList<string> ChooseFiles(string t,string f,bool m=true)=>[];
        public string? ChooseSaveFile(string t,string f,string e,string? n=null)=>null;
        public IReadOnlyList<string>? ManageQuickTools(IReadOnlyList<string> ids)=>null;
        public bool Confirm(string m,string t)=>false; public void ShowInfo(string m){} public void ShowError(string m)=>Assert.Fail(m);
        public HelpAction ShowHelp()=>HelpAction.None; public void ShowFeedback(){} public RawFileEntry? ChooseRawCandidate(IReadOnlyList<RawFileEntry> c)=>null;
        public bool ShowMediaDetails(MediaSelectionItem i,bool a)=>false; public void RevealFile(string p){}
    }
}
