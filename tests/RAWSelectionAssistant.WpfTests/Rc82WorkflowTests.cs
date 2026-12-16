using System.IO;
using System.Diagnostics;
using System.Text.Json;
using System.Windows.Media;
using RAWSelectionAssistant.Core.Models;
using RAWSelectionAssistant.Services;
using RAWSelectionAssistant.ViewModels;
using PixelTart.Modules.AssetLibrary;
using static RAWSelectionAssistant.WpfTests.RuntimeCorrectionWpfTests;
namespace RAWSelectionAssistant.WpfTests;

[TestClass, DoNotParallelize]
public sealed class Rc82WorkflowTests
{
    [TestMethod]
    public Task SevenLabelsRetainLegacyValuesAndRoundTripThroughRealSession() => RunSta(async () =>
    {
        EnsureTestApplication(); var root=Directory.CreateTempSubdirectory("rc82-labels-");
        try
        {
            var file=Path.Combine(root.FullName,"source.png");
            StudioQuickExport.Encode(System.Windows.Media.Imaging.BitmapSource.Create(12,8,96,96,PixelFormats.Rgb24,null,new byte[12*8*3],36),file,file,StudioExportFormat.Png);
            using(var vm=new ReferenceColorWorkspaceViewModel(new CompanyViewingMeasurementsTests.Dialogs()))
            {
                await vm.LoadTargetAsync(file); vm.ActiveTarget!.ColorLabel="青"; vm.ColorLabelFilter="青";
                Assert.HasCount(7,PhotoColorLabels.Colors); Assert.HasCount(9,vm.ColorLabelFilters);
                foreach(var label in PhotoColorLabels.Colors)
                {
                    var target=new ReferenceTargetItem("a.png"){ColorLabel=label};
                    Assert.AreNotEqual((byte)0,((SolidColorBrush)target.ColorLabelBrush).Color.A);
                }
                vm.R53VariantColorLabel="青"; Assert.AreEqual("青",vm.R53VariantColorLabel);
                await vm.SaveSessionAsync(Path.Combine(root.FullName,"session.ptstudio.json"));
            }
            using var next=new ReferenceColorWorkspaceViewModel(new CompanyViewingMeasurementsTests.Dialogs());
            await next.LoadSessionAsync(Path.Combine(root.FullName,"session.ptstudio.json"));
            Assert.AreEqual("青",next.ActiveTarget!.ColorLabel); Assert.AreEqual("青",next.ColorLabelFilter); Assert.HasCount(1,next.VisibleTargets);
        }
        finally {root.Delete(true);}
    });

    [TestMethod]
    public Task StrictRawThumbnailUsesCameraJpegAndDoesNotHoldRawMaster() => RunSta(async () =>
    {
        EnsureTestApplication();
        var source=Environment.GetEnvironmentVariable("KITAO_RC82_RAW_SAMPLE");
        if(string.IsNullOrWhiteSpace(source))Assert.Inconclusive("Explicit authorized isolated RAW required.");
        var root=Directory.CreateTempSubdirectory("rc82-raw-thumb-");
        try
        {
            var path=Path.Combine(root.FullName,"source.ARW"); File.Copy(source!,path);
            var hash=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(path)));
            using var vm=new ReferenceColorWorkspaceViewModel(new CompanyViewingMeasurementsTests.Dialogs());
            var item=new ReferenceTargetItem(path){LibraryId=Guid.NewGuid(),AssetId=Guid.NewGuid(),SourceHash=hash}; vm.Targets.Add(item);
            var timer=Stopwatch.StartNew(); vm.ResumeProjectThumbnails(); await vm.ProjectThumbnailWork; timer.Stop();
            Assert.IsNotNull(item.Thumbnail); Assert.IsTrue(item.Thumbnail.IsFrozen); Assert.IsLessThanOrEqualTo(320,Math.Max(item.Thumbnail.PixelWidth,item.Thumbnail.PixelHeight));
            StringAssert.Contains(item.ThumbnailStatus,"非当前调色结果"); Assert.IsNull(item.RawMaster); Assert.IsNull(item.LinearRawMaster); Assert.IsNull(vm.ActiveTarget);
            var original=item.Thumbnail; vm.ResumeProjectThumbnails(); await vm.ProjectThumbnailWork; Assert.AreSame(original,item.Thumbnail);
            var report=Environment.GetEnvironmentVariable("KITAO_RC82_WORKFLOW_REPORT");
            if(report is not null)File.WriteAllText(report,JsonSerializer.Serialize(new{milliseconds=timer.Elapsed.TotalMilliseconds,width=item.Thumbnail.PixelWidth,height=item.Thumbnail.PixelHeight,hash,rawMaster=false,linearMaster=false}));
            item.Thumbnail=null; vm.ResumeProjectThumbnails(); var retired=vm.ProjectThumbnailWork;
            vm.PauseProjectThumbnails(); await retired; Assert.IsNull(item.Thumbnail,"Cancelled requests may not publish cached results.");
            File.AppendAllText(path,"changed"); vm.ResumeProjectThumbnails(); await vm.ProjectThumbnailWork;
            Assert.IsNull(item.Thumbnail,"A changed RAW may not reuse a cache under the old source identity.");
            Assert.IsNull(item.RawMaster); Assert.IsNull(item.LinearRawMaster);
        }
        finally {root.Delete(true);}
    });

    [TestMethod]
    public Task FilmstripScaleKeepsOrderSelectionAndFilters() => RunSta(async () =>
    {
        EnsureTestApplication(); var records=new List<object>();
        foreach(var count in new[]{100,1000,5000})
        {
            using var vm=new ReferenceColorWorkspaceViewModel(new CompanyViewingMeasurementsTests.Dialogs());
            // Bulk source publication follows the real import transaction; metadata identities are absent.
            var field=typeof(ReferenceColorWorkspaceViewModel).GetField("_refreshingFilmstrip",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance)!;
            field.SetValue(vm,true);
            for(var i=0;i<count;i++)vm.Targets.Add(new ReferenceTargetItem($"{i:D5}.jpg"){IsSelected=i%3==0,Rating=i%6,ColorLabel=PhotoColorLabels.Colors[i%7]});
            field.SetValue(vm,false);
            var watch=Stopwatch.StartNew();vm.MinimumRating=3;watch.Stop(); var ratingMs=watch.Elapsed.TotalMilliseconds;
            CollectionAssert.AreEqual(vm.Targets.Where(t=>t.Rating>=3).ToArray(),vm.VisibleTargets.ToArray());
            watch.Restart();vm.ColorLabelFilter="青";watch.Stop(); var colorMs=watch.Elapsed.TotalMilliseconds;
            CollectionAssert.AreEqual(vm.Targets.Where(t=>t.Rating>=3&&t.ColorLabel=="青").ToArray(),vm.VisibleTargets.ToArray());
            var visible=vm.VisibleTargets.ToHashSet();Assert.AreEqual(vm.AllSelectedTargets.Count(t=>!visible.Contains(t)),vm.HiddenSelectedTargetCount);
            watch.Restart();vm.ClearFilmstripFiltersCommand.Execute(null);watch.Stop();
            CollectionAssert.AreEqual(vm.Targets.ToArray(),vm.VisibleTargets.ToArray());
            records.Add(new{count,ratingMs,colorMs,clearMs=watch.Elapsed.TotalMilliseconds,selected=vm.SelectedTargetCount});
            if(count==5000)
            {
                var page=new RAWSelectionAssistant.Views.PhotoGradePageView{DataContext=vm};
                var window=new System.Windows.Window{Content=page,Width=1600,Height=900,ShowInTaskbar=false};window.Show();
                await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.ApplicationIdle);window.UpdateLayout();
                var strip=(System.Windows.Controls.ListBox)page.FindName("PhotoStrip");
                var realized=Enumerable.Range(0,count).Count(i=>strip.ItemContainerGenerator.ContainerFromIndex(i) is not null);
                Assert.IsTrue(realized>0&&realized<50,$"Actual professional filmstrip realized {realized} of {count}.");
                strip.ScrollIntoView(vm.Targets[^1]);await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.ApplicationIdle);window.UpdateLayout();
                Assert.IsNotNull(strip.ItemContainerGenerator.ContainerFromIndex(count-1));
                var output=Environment.GetEnvironmentVariable("KITAO_RC82_WORKFLOW_IMAGE");
                if(output is not null)
                {
                    var bitmap=new System.Windows.Media.Imaging.RenderTargetBitmap(1600,900,96,96,PixelFormats.Pbgra32);bitmap.Render(page);
                    var encoder=new System.Windows.Media.Imaging.PngBitmapEncoder();encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
                    using var file=File.Create(output);encoder.Save(file);
                }
                window.Close();
            }
            await vm.FlushMetadataAsync();
        }
        var report=Environment.GetEnvironmentVariable("KITAO_RC82_SCALE_REPORT");if(report is not null)File.WriteAllText(report,JsonSerializer.Serialize(records));
    });
    [TestMethod]
    public Task IndexedBatchOverHundredStagesOnceAndPreservesProjectContext() => RunSta(async () =>
    {
        EnsureTestApplication();var root=Directory.CreateTempSubdirectory("rc82-indexed-");
        try
        {
            var files=new List<string>();var project=Guid.NewGuid();
            for(int i=0;i<101;i++)
            {
                var path=Path.Combine(root.FullName,$"photo-{i}.png");
                StudioQuickExport.Encode(System.Windows.Media.Imaging.BitmapSource.Create(12,8,96,96,PixelFormats.Rgb24,null,Enumerable.Repeat((byte)i,288).ToArray(),36),path,path,StudioExportFormat.Png);files.Add(path);
            }
            using var vm=new ReferenceColorWorkspaceViewModel(new CompanyViewingMeasurementsTests.Dialogs());
            await Assert.ThrowsAsync<InvalidOperationException>(()=>vm.OpenIndexedProjectPhotosAsync(project,files,()=>false));Assert.IsEmpty(vm.Targets);
            vm.MinimumRating=4;vm.FilterScope="Raw";
            await vm.OpenIndexedProjectPhotosAsync(project,files,()=>true);await vm.ProjectThumbnailWork;
            Assert.HasCount(101,vm.Targets);Assert.AreEqual(files[0],vm.ActiveTarget?.Path);Assert.AreEqual(project,vm.WorkflowProjectId);
            Assert.AreEqual(4,vm.MinimumRating);Assert.AreEqual("Raw",vm.FilterScope);Assert.AreEqual(101,vm.HiddenSelectedTargetCount);
            Assert.IsTrue(vm.Targets.All(t=>t.AssetId is null&&t.LibraryId is null&&t.SourceHash?.Length==64));
            await Assert.ThrowsAsync<InvalidOperationException>(()=>vm.OpenIndexedProjectPhotosAsync(Guid.NewGuid(),files,()=>true));
            Assert.AreEqual(project,vm.WorkflowProjectId);Assert.HasCount(101,vm.Targets);
        }
        finally {root.Delete(true);}
    });
    [TestMethod]
    public Task BackgroundRawItemsAreBoundedAndVisibleRequestsReplaceOldReferences() => RunSta(async () =>
    {
        EnsureTestApplication();var raw=Environment.GetEnvironmentVariable("KITAO_RC82_RAW_SAMPLE");
        if(raw is null)Assert.Inconclusive("Explicit authorized isolated RAW required.");
        using var vm=new ReferenceColorWorkspaceViewModel(new CompanyViewingMeasurementsTests.Dialogs());
        // 66 references to one authorized source measure retention, not 66 independent photographs.
        for(int i=0;i<66;i++)vm.Targets.Add(new ReferenceTargetItem(raw!));
        vm.ResumeProjectThumbnails();await vm.ProjectThumbnailWork;
        Assert.AreEqual(64,vm.Targets.Count(t=>t.Thumbnail is not null));Assert.IsNull(vm.Targets[^1].Thumbnail);
        vm.RequestVisibleProjectThumbnails([vm.Targets[^1]]);await vm.ProjectThumbnailWork;
        Assert.IsNotNull(vm.Targets[^1].Thumbnail);Assert.IsNull(vm.Targets[0].Thumbnail);
        Assert.AreEqual(64,vm.Targets.Count(t=>t.Thumbnail is not null));
        Assert.IsTrue(vm.Targets.All(t=>t.RawMaster is null&&t.LinearRawMaster is null));
    });
    [TestMethod]
    public Task RealRawPageUsesCameraThumbnailWithoutDevelopingItsNeighbor() => Rc82RawProcessFixture.Run<Rc82WorkflowTests>(nameof(RealRawPageUsesCameraThumbnailWithoutDevelopingItsNeighbor),()=>RunSta(async () =>
    {
        EnsureTestApplication();var raw=Environment.GetEnvironmentVariable("KITAO_RC82_RAW_SAMPLE");
        var image=Environment.GetEnvironmentVariable("KITAO_RC82_REAL_IMAGE");
        if(raw is null||image is null)Assert.Inconclusive("Explicit isolated RAW and screenshot output required.");
        var root=Directory.CreateTempSubdirectory("rc82-real-page-");
        try
        {
            var path=Path.Combine(root.FullName,"source.ARW"); File.Copy(raw!,path);
            using var vm=new ReferenceColorWorkspaceViewModel(new CompanyViewingMeasurementsTests.Dialogs());
            await vm.OpenIndexedProjectPhotosAsync(Guid.NewGuid(),new[]{path,raw!},()=>true);await vm.ProjectThumbnailWork;
            vm.ActiveTarget!.ColorLabel="青";vm.ActiveTarget.Rating=4;
            var neighbor=vm.Targets[1];
            Assert.IsNotNull(neighbor.Thumbnail);Assert.IsNull(neighbor.RawMaster);Assert.IsNull(neighbor.LinearRawMaster);
            var page=new RAWSelectionAssistant.Views.PhotoGradePageView{DataContext=vm};
            var window=new System.Windows.Window{Content=page,Width=1600,Height=900,ShowInTaskbar=false};window.Show();
            await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.ApplicationIdle);window.UpdateLayout();
            var bitmap=new System.Windows.Media.Imaging.RenderTargetBitmap(1600,900,96,96,PixelFormats.Pbgra32);bitmap.Render(page);
            var encoder=new System.Windows.Media.Imaging.PngBitmapEncoder();encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
            using(var output=File.Create(image!))encoder.Save(output);
            window.Close();
        }
        finally {root.Delete(true);}
    }));
    [TestMethod]
    public Task LibraryNavigationPreservesRealQuerySelectionAndScroll() => RunSta(async () =>
    {
        EnsureTestApplication(); var root=Directory.CreateTempSubdirectory("rc82-library-return-");
        var page=new PixelTart.Modules.AssetLibrary.AssetLibraryPage(Path.Combine(root.FullName,"library.db"),new RAWSelectionAssistant.Core.Services.Tasks.TaskOperationBridge(),[]);
        System.Windows.Window? window=null;
        try
        {
            await page.InitializeForSessionAsync();
            // Distinct filenames and pixels exercise actual SQLite import and native WPF virtualization.
            for(var i=0;i<100;i++)
            {
                var path=Path.Combine(root.FullName,$"photo-{i:D3}.png");
                StudioQuickExport.Encode(System.Windows.Media.Imaging.BitmapSource.Create(12,8,96,96,PixelFormats.Rgb24,null,Enumerable.Repeat((byte)i,288).ToArray(),36),path,path,StudioExportFormat.Png);
            }
            await page.ViewModel.ImportDemoDirectoryAsync(root.FullName);
            window=new System.Windows.Window{Content=page,Width=1400,Height=900,ShowInTaskbar=false};window.Show();
            await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.ApplicationIdle);window.UpdateLayout();
            var panel=Find<VirtualizingAssetPanel>(page)!; Assert.IsNotNull(panel);
            panel.SetVerticalOffset(500);window.UpdateLayout();
            var offset=panel.VerticalOffset; Assert.IsGreaterThan(0d,offset);
            var selected=page.ViewModel.AssetCards[20].Asset;page.ViewModel.SelectedAsset=selected;
            var ids=page.ViewModel.AssetCards.Select(c=>c.Asset.AssetId).ToArray();
            page.Visibility=System.Windows.Visibility.Collapsed;window.UpdateLayout();
            page.Visibility=System.Windows.Visibility.Visible;
            await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.ApplicationIdle);window.UpdateLayout();
            CollectionAssert.AreEqual(ids,page.ViewModel.AssetCards.Select(c=>c.Asset.AssetId).ToArray());
            Assert.AreEqual(selected.AssetId,page.ViewModel.SelectedAsset?.AssetId);
            Assert.AreEqual(offset,panel.VerticalOffset,.1,"Returning to the retained library must restore its viewport.");
        }
        finally {window?.Close();await page.DisposeAsync();Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();root.Delete(true);}
    });
    private static T? Find<T>(System.Windows.DependencyObject root) where T:System.Windows.DependencyObject
    {
        if(root is T match)return match;
        for(int i=0;i<System.Windows.Media.VisualTreeHelper.GetChildrenCount(root);i++)
            if(Find<T>(System.Windows.Media.VisualTreeHelper.GetChild(root,i)) is{} child)return child;
        return null;
    }
    [TestMethod]
    public async Task StrictRawModeHasNoWicFallbackWhenEmbeddedJpegIsUnavailable()
    {
        var root=Directory.CreateTempSubdirectory("rc82-invalid-raw-");
        try
        {
            var path=Path.Combine(root.FullName,"invalid.ARW"); File.WriteAllBytes(path,[1,2,3,4]);
            var provider=new WpfAssetThumbnailProvider();
            var result=await provider.GetAsync(new AssetThumbnailRequest(path,320,EmbeddedRawOnly:true));
            Assert.IsFalse(result.IsAvailable); Assert.IsNull(result.Bitmap); StringAssert.Contains(result.PlaceholderMessage!,"未展开"); Assert.AreEqual(0,provider.CachedBytes);
        }
        finally {root.Delete(true);}
    }
}
