using System.IO;
using RAWSelectionAssistant.Core.Services.Projects;
using RAWSelectionAssistant.ViewModels;
using static RAWSelectionAssistant.WpfTests.RuntimeCorrectionWpfTests;
namespace RAWSelectionAssistant.WpfTests;

[TestClass]
public sealed class Rc8TetherWorkflowTests
{
    [TestMethod]
    public Task FiveShootingLooksAndTenShotsRoundTripIntoExecutionWithoutColorLookConfusion() => RunSta(async()=>
    {
        using var f=await PlanningFoundationWpfTests.Fixture.Create();var vm=f.Vm;await vm.LoadAsync(f.Id);
        var identities=new Dictionary<string,Guid>();
        for(var i=0;i<10;i++)
        {
            await vm.NewShotCommand.ExecuteAsync(null);vm.ShotTitle=$"分镜 {i+1:00}";vm.ShotCaptureLookName=$"造型 {i/2+1}";
            Assert.IsTrue(await vm.FlushAsync());
            var shot=vm.Shots.Single(s=>s.ShotId==vm.SelectedShot!.ShotId);
            Assert.IsNotNull(shot.CaptureLookId);Assert.IsNull(shot.ReferenceLookId);
            if(identities.TryGetValue(shot.CaptureLookName!,out var previous))Assert.AreEqual(previous,shot.CaptureLookId);
            else identities.Add(shot.CaptureLookName!,shot.CaptureLookId.Value);
        }
        await vm.LoadAsync(f.Id);Assert.HasCount(10,vm.Shots);Assert.HasCount(5,identities);
        var first=vm.Shots[0];await f.Planning.SetCurrentShotAsync(f.Id,first.ShotId);
        var execute=new TetherShotExecutionViewModel(f.Shots,f.Planning,new(f.Shots,f.Planning,new(Path.Combine(f.Root,"visuals")),new(Path.Combine(f.Root,"looks"))));
        await execute.LoadAsync(f.Id);Assert.HasCount(5,execute.ShootingLooks);
        Assert.AreEqual(first.CaptureLookId,execute.CaptureContext!.CaptureLookId);
        Assert.AreEqual(first.CaptureLookName,execute.CaptureContext.CaptureLookName);
        var assigned=new Dictionary<Guid,Guid?> { [Guid.NewGuid()]=first.ShotId,[Guid.NewGuid()]=vm.Shots[1].ShotId,[Guid.NewGuid()]=null };
        execute.SetCaptureAssignments(assigned);StringAssert.Contains(execute.CaptureCountText,"本镜已确认 1");StringAssert.Contains(execute.CaptureCountText,"本造型已确认 2");StringAssert.Contains(execute.CaptureCountText,"待确认 1");
        await execute.SelectAsync(vm.Shots[4].ShotId);Assert.AreEqual(vm.Shots[4].CaptureLookId,execute.SelectedLook?.Id);
        await execute.MarkShotCompletedCommand.ExecuteAsync(null);Assert.AreEqual(ProjectShotStatus.Completed,(await f.Shots.LoadAsync(f.Id)).Shots.Single(s=>s.ShotId==execute.Current!.ShotId).Status);
        Assert.HasCount(5,(await f.Shots.LoadAsync(f.Id)).Shots.Select(s=>s.CaptureLookId).Distinct().ToArray());
    });

    [TestMethod]
    public Task BatchReviewNativeControlsKeepVirtualizationAndExtendedSelection() => RunSta(async()=>
    {
        EnsureTestApplication();var view=new RAWSelectionAssistant.Views.CaptureReviewView();
        // AutomationId is not an x:Name. Inspect descendants through the production visual tree.
        view.Measure(new System.Windows.Size(1100,720));view.Arrange(new System.Windows.Rect(0,0,1100,720));view.UpdateLayout();
        var content=(System.Windows.Controls.Border)view.Content;
        System.Collections.Generic.IEnumerable<System.Windows.DependencyObject> Desc(System.Windows.DependencyObject root)
        {for(var i=0;i<System.Windows.Media.VisualTreeHelper.GetChildrenCount(root);i++){var c=System.Windows.Media.VisualTreeHelper.GetChild(root,i);yield return c;foreach(var n in Desc(c))yield return n;}}
        var photos=Desc(content).OfType<System.Windows.Controls.ListBox>().Single();
        Assert.AreEqual(System.Windows.Controls.SelectionMode.Extended,photos.SelectionMode);
        Assert.IsTrue(System.Windows.Controls.VirtualizingPanel.GetIsVirtualizing(photos));
        await Task.CompletedTask;
    });
    [TestMethod]
    public Task NativeReviewBatchConfirmationUndoAndRedoPreserveSameNamedReceipts() => RunSta(async()=>
    {
        using var root=new TempRoot();var db=new RAWSelectionAssistant.Core.Services.Database.PixelTartDatabase(Path.Combine(root.Path,"db.sqlite"));
        Assert.IsTrue((await new RAWSelectionAssistant.Core.Services.Database.DatabaseMigrator(db,new RAWSelectionAssistant.Core.Services.Database.DatabaseBackupService(db,Path.Combine(root.Path,"backup"))).MigrateAsync()).Success);
        var project=new RAWSelectionAssistant.Core.Models.PhotoProjectRecord{Name="同名归属"};await new RAWSelectionAssistant.Core.Services.Database.SqliteProjectRepository(db).UpsertAsync(project);
        var assets=new RAWSelectionAssistant.Core.Services.Database.SqliteTetherAssetRepository(db);var session=Guid.NewGuid();var now=DateTimeOffset.UtcNow;
        await new RAWSelectionAssistant.Core.Services.Database.SqliteTetherSessionRepository(db).AddAsync(new(session,project.Id,RAWSelectionAssistant.Core.Models.CameraProviderType.WatchFolder,root.Path,root.Path,RAWSelectionAssistant.Core.Models.TetherSessionState.Stopped,now,now,true,false,null,false,null,now));
        var contexts=new TetherCaptureContextStore(Path.Combine(root.Path,"contexts"));var plans=new PlanningProjectStore(Path.Combine(root.Path,"plans"));var shots=new ProjectShotStore(Path.Combine(root.Path,"shots"));var a=Guid.NewGuid();var b=Guid.NewGuid();
        await shots.SaveCatalogAsync(new(project.Id,[new(a,project.Id,0,"A",ProjectShotStatus.NotStarted,null,null,[],now,now),new(b,project.Id,1,"B",ProjectShotStatus.NotStarted,null,null,[],now,now)]));
        for(var i=0;i<2;i++)
        {
            var folder=Path.Combine(root.Path,i.ToString());Directory.CreateDirectory(folder);var path=Path.Combine(folder,"FRAME.jpg");File.WriteAllBytes(path,[(byte)i,2,3]);
            var record=await assets.UpsertDiscoveredAsync(new(Guid.NewGuid(),session,project.Id,path,path.ToUpperInvariant(),"FRAME.jpg",".jpg",RAWSelectionAssistant.Core.Models.TetherMediaKind.PreviewImage,3,File.GetLastWriteTimeUtc(path),now,RAWSelectionAssistant.Core.Models.TetherStabilityState.Stable,RAWSelectionAssistant.Core.Models.TetherProcessingState.Ready,RAWSelectionAssistant.Core.Models.TetherPreviewState.Ready,now,now));
            await contexts.FreezeAsync(record.Id,new(project.Id,null,a,[a,b],[],null,null,null,[],null,1){AttributionRequiresConfirmation=true,DiscoveryEventKind="Created",DiscoveryObservedAtUtc=now});
        }
        var bridge=new RAWSelectionAssistant.Core.Services.Database.IdentityBridgeRepository(db);
        Task<RAWSelectionAssistant.Core.Services.AssetLibrary.AssetLibraryContainerDescriptor?> Library(CancellationToken _) => Task.FromResult<RAWSelectionAssistant.Core.Services.AssetLibrary.AssetLibraryContainerDescriptor?>(null);
        var service=new RAWSelectionAssistant.Core.Services.Tethering.CaptureReviewService(bridge,assets,new(bridge,Library),contexts,plans,shots,Library);
        await using var vm=new CaptureReviewViewModel(service,()=>project.Id,_=>Task.CompletedTask);
        await vm.Open.ExecuteAsync(null);Assert.HasCount(2,vm.Items);Assert.IsTrue(vm.Items.All(x=>x.Photo.AttributionPending));
        vm.SetSelectedPhotos(vm.Items);vm.Shot=vm.Shots.Single(x=>x.Id==b);await vm.Assign.ExecuteAsync(null);
        Assert.IsTrue((await service.ReadAsync(project.Id)).Photos.All(x=>x.EffectiveShot==b));
        Assert.IsTrue(vm.UndoAssignment.CanExecute(null));await vm.UndoAssignment.ExecuteAsync(null);
        Assert.IsTrue((await service.ReadAsync(project.Id)).Photos.All(x=>x.EffectiveShot is null && x.AttributionPending));
        Assert.IsTrue(vm.RedoAssignment.CanExecute(null));await vm.RedoAssignment.ExecuteAsync(null);
        Assert.IsTrue((await service.ReadAsync(project.Id)).Photos.All(x=>x.EffectiveShot==b));
        Assert.HasCount(6,(await plans.LoadAsync(project.Id)).CaptureCorrections);
    });
    private sealed class TempRoot : IDisposable
    {
        public string Path {get;}=Directory.CreateTempSubdirectory("rc8-review-").FullName;
        public void Dispose(){Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();Directory.Delete(Path,true);}
    }

}
