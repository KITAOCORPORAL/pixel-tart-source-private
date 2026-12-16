using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using RAWSelectionAssistant.Core.Services.AssetLibrary;
using RAWSelectionAssistant.Core.Services.Projects;
using RAWSelectionAssistant.Core.Models;
using RAWSelectionAssistant.Services;
using RAWSelectionAssistant.ViewModels;
using static RAWSelectionAssistant.WpfTests.RuntimeCorrectionWpfTests;
namespace RAWSelectionAssistant.WpfTests;

[TestClass, DoNotParallelize]
public sealed class Rc8ProjectPhotoWpfTests
{
    [TestMethod]
    public Task GalleryOpensCurrentPhotoAndExactSelectionWithSavedVersionAndNoCrossProjectLeak() => RunSta(async()=>
    {
        EnsureTestApplication();var root=Directory.CreateTempSubdirectory("rc8-project-studio-");
        try
        {
            var descriptor=await new AssetLibraryContainerService().CreateAsync(Path.Combine(root.FullName,"test.ptlibrary"),"Studio");
            await using var repo=new SqliteAssetLibraryRepository(descriptor.DatabasePath);
            var project=Guid.NewGuid();var selected=new List<AssetItem>();
            for(int i=0;i<3;i++)
            {
                var path=Path.Combine(root.CreateSubdirectory($"cam{i}").FullName,"same.png");
                StudioQuickExport.Encode(BitmapSource.Create(24,16,96,96,PixelFormats.Rgb24,null,Enumerable.Repeat((byte)(80+i*40),24*16*3).ToArray(),72),path,path,StudioExportFormat.Png);
                var imported=(await repo.ImportWithIdentitiesAsync([new(path,ComputeContentHash:true)])).Items.Single();
                await repo.SaveProjectAssetLinkAsync(new(project,imported.AssetId,"Capture",DateTimeOffset.UtcNow));
                selected.Add((await repo.GetAssetAsync(imported.AssetId))!);
            }
            var batch=await ProjectPhotoSelection.ResolveAsync(descriptor,repo,selected,project,selected[1].AssetId,default);
            var versions=new StudioVersionRepository(Path.Combine(root.FullName,"edits"));
            ReferenceColorWorkspaceViewModel Open()=>new(new CompanyViewingMeasurementsTests.Dialogs(),assetRepositoryFactory:()=>new SqliteAssetLibraryRepository(descriptor.DatabasePath),versionRepository:versions);
            Guid? changed;
            using(var vm=Open())
            {
                await Assert.ThrowsAsync<InvalidOperationException>(()=>vm.OpenProjectPhotosAsync(batch,()=>false));Assert.IsEmpty(vm.Targets);
                await vm.OpenProjectPhotosAsync(batch,()=>true);
                Assert.AreEqual(project,vm.WorkflowProjectId);Assert.AreEqual(selected[1].AssetId,vm.ActiveTarget?.AssetId);
                Assert.HasCount(3,vm.SelectedTargets.ToArray());
                await vm.CreateR53VariantAsync(false);changed=vm.ActiveTarget!.ActiveEditVersionId;
                await vm.SaveEditVersionsAsync();
                Assert.Throws<InvalidOperationException>(()=>vm.CheckProjectContext(Guid.NewGuid()));
                var subset=batch with { Photos=[batch.Photos[2]],CurrentAssetId=selected[2].AssetId };
                vm.MinimumRating=5; vm.ColorLabelFilter="青"; vm.FilterScope="Png";
                await vm.OpenProjectPhotosAsync(subset,()=>true);
                Assert.AreEqual(5,vm.MinimumRating); Assert.AreEqual("青",vm.ColorLabelFilter); Assert.AreEqual("Png",vm.FilterScope);
                Assert.HasCount(0,vm.VisibleTargets); Assert.AreEqual(1,vm.HiddenSelectedTargetCount);
                Assert.AreEqual(selected[2].AssetId,vm.ActiveTarget?.AssetId);
                vm.ClearFilmstripFiltersCommand.Execute(null);
                Assert.AreEqual(selected[2].AssetId,vm.SelectedTargets.Single().AssetId);Assert.HasCount(3,vm.Targets);
                await vm.ProjectThumbnailWork;await vm.FlushMetadataAsync();
            }
            using var reopened=Open();await reopened.OpenProjectPhotosAsync(batch,()=>true);
            Assert.IsNotNull(changed);Assert.AreEqual(changed,reopened.ActiveTarget?.ActiveEditVersionId);
            Assert.AreEqual(selected[1].AssetId,reopened.ActiveTarget?.AssetId);
            await reopened.ProjectThumbnailWork;await reopened.FlushMetadataAsync();
        }
        finally { Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();root.Delete(true); }
    });
}
