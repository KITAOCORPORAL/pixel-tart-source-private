using RAWSelectionAssistant.Core.Models;
using RAWSelectionAssistant.Core.Services.AssetLibrary;
using RAWSelectionAssistant.Core.Services.Database;
using RAWSelectionAssistant.Core.Services.Projects;
using RAWSelectionAssistant.Core.Services.Tethering;

namespace RAWSelectionAssistant.Tests;

[TestClass]
public sealed class CaptureReviewTests
{
    private sealed class Scene : IDisposable
    {
        public TempDirectory Files { get; } = new();
        public PhotoProjectRecord Project { get; } = new() { Name = "Receipt scene" };
        public Guid A { get; } = Guid.NewGuid();
        public Guid B { get; } = Guid.NewGuid();
        public Guid Hidden { get; } = Guid.NewGuid();
        public Guid Session { get; } = Guid.NewGuid();
        public PixelTartDatabase Db => new(Files.Combine("main.db"));
        public SqliteTetherAssetRepository Assets => new(Db);
        public TetherCaptureContextStore Contexts => new(Files.Combine("contexts"));
        public PlanningProjectStore Plans => new(Files.Combine("planning"));
        public ProjectShotStore Shots => new(Files.Combine("shots"));
        public AssetLibraryContainerDescriptor? Library;
        public IdentityBridgeRepository Bridge => new(Db);
        public Task<AssetLibraryContainerDescriptor?> Resolve(CancellationToken _) => Task.FromResult(Library);
        public TetherLibraryHandoffService Handoff => new(Bridge, Resolve, contexts: Contexts, planning: Plans);
        public CaptureReviewService Review => new(Bridge, Assets, Handoff, Contexts, Plans, Shots, Resolve);
        public Task<CaptureReview> Read() => Review.ReadAsync(Project.Id);
        public async Task Initialize()
        {
            var db = Db;
            Assert.IsTrue((await new DatabaseMigrator(db, new DatabaseBackupService(db, Files.Combine("backups"))).MigrateAsync()).Success);
            await new SqliteProjectRepository(db).UpsertAsync(Project);
            var now = DateTimeOffset.UtcNow;
            await new SqliteTetherSessionRepository(db).AddAsync(new(Session, Project.Id, CameraProviderType.WatchFolder,
                Files.Path, Files.Path, TetherSessionState.Stopped, now, now, true, false, null, false, null, now));
            await Shots.SaveCatalogAsync(new(Project.Id, [new(A, Project.Id, 0, "A", ProjectShotStatus.NotStarted, null, null, [], now, now),
                new(B, Project.Id, 1, "B", ProjectShotStatus.NotStarted, null, null, [], now, now),
                new(Hidden, Project.Id, 2, "Archived", ProjectShotStatus.NotStarted, null, null, [], now, now, IsArchived: true)]));
            await Plans.SetCurrentShotAsync(Project.Id, A);
        }
        public async Task<TetherAssetRecord> Add(string path, Guid? original = null)
        {
            var file = Path.GetFullPath(Files.CreateFile(path, [1, 2, 3]));
            var now = DateTimeOffset.UtcNow;
            var asset = await Assets.UpsertDiscoveredAsync(new(Guid.NewGuid(), Session, Project.Id, file, file.ToUpperInvariant(),
                Path.GetFileName(file), ".jpg", TetherMediaKind.PreviewImage, 3, File.GetLastWriteTimeUtc(file), now,
                TetherStabilityState.Stable, TetherProcessingState.PartiallyCompleted, TetherPreviewState.Ready, now, now,
                LastErrorCode: Library is null ? "LIBRARY_OFFLINE" : null));
            var context = new ShootExecutionContext(Project.Id, null, original, [A,B], [], null, null, null, [], null, 1)
                { DiscoveryLibraryId = Library?.LibraryId, DiscoveredWithoutLibrary = Library is null };
            await Contexts.FreezeAsync(asset.Id, context);
            if (original.HasValue) await Plans.AddCaptureRelationAsync(context.BindTetherCapture(asset.Id, now));
            return asset;
        }
        public void Dispose() { SqliteTestIsolation.ClearPool(Db); Files.Dispose(); }
    }

    [TestMethod]
    public async Task StudioHandoffRequiresTheSameProjectMountedLibraryAssetAndOriginalBytes()
    {
        using var s = new Scene(); await s.Initialize();
        var photo = await s.Add("A/FRAME.jpg");
        var waiting = (await s.Read()).Photos.Single();
        await Assert.ThrowsAsync<InvalidDataException>(() => s.Review.ResolveForStudioAsync(s.Project.Id, waiting));
        var live = s.Library = await new AssetLibraryContainerService().CreateAsync(s.Files.Combine("live.ptlibrary"), "Live");
        Assert.IsNull(await s.Review.RetryAsync(s.Project.Id, photo.Id, live.LibraryId));
        var row = (await s.Read()).Photos.Single();
        var resolved = await s.Review.ResolveForStudioAsync(s.Project.Id, row);
        Assert.AreEqual(row.AssetId, resolved.AssetId);
        Assert.AreEqual(live.LibraryId, resolved.LibraryId);
        Assert.AreEqual(photo.SourcePath, resolved.ResolvedPath);
        Assert.AreEqual((await s.Bridge.GetLinkAsync(photo.Id, live.LibraryId))!.SourceContentHash, resolved.ActualContentHash);
        await Assert.ThrowsAsync<InvalidDataException>(() => s.Review.ResolveForStudioAsync(Guid.NewGuid(), row));
        await Assert.ThrowsAsync<InvalidDataException>(() => s.Review.ResolveForStudioAsync(s.Project.Id, row with { AssetId = Guid.NewGuid() }));
        s.Library = null;
        await Assert.ThrowsAsync<InvalidDataException>(() => s.Review.ResolveForStudioAsync(s.Project.Id, row));
        s.Library = await new AssetLibraryContainerService().CreateAsync(s.Files.Combine("other.ptlibrary"), "Other");
        await Assert.ThrowsAsync<InvalidDataException>(() => s.Review.ResolveForStudioAsync(s.Project.Id, row));
        s.Library = live;
        File.WriteAllBytes(photo.SourcePath, [3, 2, 1]);
        await Assert.ThrowsAsync<InvalidDataException>(() => s.Review.ResolveForStudioAsync(s.Project.Id, row));
        File.WriteAllBytes(photo.SourcePath, [1, 2, 3]);
        Assert.AreEqual(resolved, await s.Review.ResolveForStudioAsync(s.Project.Id, row));
        Assert.AreEqual(1, (await s.Read()).Filed);
    }

    [TestMethod]
    public async Task ReconciliationRetriesOnlyThisSessionAndMountedLibraryOnce()
    {
        using var s = new Scene(); await s.Initialize();
        var mounted = await new AssetLibraryContainerService().CreateAsync(s.Files.Combine("live.ptlibrary"), "Live");
        var first = await s.Add("first.jpg");
        var other = await s.Add("second.jpg");
        var anotherSession = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        await new SqliteTetherSessionRepository(s.Db).AddAsync(new(anotherSession, s.Project.Id, CameraProviderType.WatchFolder,
            s.Files.Path, s.Files.Path, TetherSessionState.Stopped, now, now, true, false, null, false, null, now));
        var older = await s.Assets.UpsertDiscoveredAsync(first with { Id = Guid.NewGuid(), SessionId = anotherSession });
        async Task<Guid> Fail(Guid source, Guid library)
        {
            var operation = await s.Bridge.BeginOperationAsync($"tether:{source:D}:{library:D}", "TetherToLibrary", "TetherAsset", source, library);
            var claim = await s.Bridge.TryClaimOperationAsync(operation.OperationId);
            Assert.IsNotNull(claim);
            Assert.IsTrue(await s.Bridge.FailClaimAsync(claim, "HANDOFF_IO_FAILED"));
            return operation.OperationId;
        }
        var current = await Fail(first.Id, mounted.LibraryId);
        var wrongLibrary = await Fail(other.Id, Guid.NewGuid());
        var otherSession = await Fail(older.Id, mounted.LibraryId);
        Assert.AreEqual(0, await s.Handoff.RetryFailedAsync(s.Session));
        s.Library = mounted;
        Assert.AreEqual(1, await s.Handoff.RetryFailedAsync(s.Session));
        Assert.AreEqual(0, await s.Handoff.RetryFailedAsync(s.Session));
        Assert.AreEqual(CrossModuleOperationState.Pending, (await s.Bridge.GetOperationAsync(current))!.State);
        foreach (var id in new[] { wrongLibrary, otherSession })
            Assert.AreEqual(CrossModuleOperationState.Failed, (await s.Bridge.GetOperationAsync(id))!.State);
    }

    [TestMethod]
    public async Task OfflineBeforeStartRequiresAnExplicitTargetAndRetrySurvivesReopening()
    {
        using var s = new Scene(); await s.Initialize();
        var asset = await s.Add("offline.jpg");
        var before = await s.Read();
        Assert.AreEqual(1, before.Waiting); Assert.AreEqual(1, before.Unassigned); Assert.IsNull(before.LibraryId);
        s.Library = await new AssetLibraryContainerService().CreateAsync(s.Files.Combine("live.ptlibrary"), "Live");
        Assert.AreEqual("LIBRARY_OFFLINE", await s.Handoff.HandoffAsync(asset));
        Assert.IsNull(await s.Bridge.GetLinkAsync(asset.Id, s.Library.LibraryId));
        Assert.IsNull(await s.Review.RetryAsync(s.Project.Id, asset.Id, s.Library.LibraryId));
        var after = await s.Read();
        Assert.AreEqual(1, after.Filed); Assert.AreEqual(0, after.Waiting);
        Assert.IsNull((await s.Assets.GetAsync(asset.Id))!.LastErrorCode);
        var id = after.Photos.Single().AssetId;
        Assert.IsNotNull(id);
        Assert.IsNull(await s.Review.RetryAsync(s.Project.Id, asset.Id, s.Library.LibraryId));
        Assert.AreEqual(id, (await s.Read()).Photos.Single().AssetId);
        s.Library = null;
        Assert.AreEqual(1, (await s.Read()).Filed);
        Assert.AreEqual("LIBRARY_OFFLINE", await s.Review.RetryAsync(s.Project.Id, asset.Id, after.LibraryId!.Value));
        Assert.IsTrue(File.Exists(asset.SourcePath));
    }

    [TestMethod]
    public async Task ReassignmentAndFirstAssignmentPreserveOriginalShotAndRejectStaleOrForeignEdits()
    {
        using var s = new Scene(); await s.Initialize();
        var a = await s.Add("one/FRAME.jpg", s.A);
        var b = await s.Add("two/FRAME.jpg");
        var initial = await s.Read();
        Assert.HasCount(2, initial.Photos); Assert.AreEqual(1, initial.Unassigned);
        var original = initial.Photos.Single(x => x.Receipt.Id == a.Id);
        var unassigned = initial.Photos.Single(x => x.Receipt.Id == b.Id);
        await s.Review.AssignAsync(s.Project.Id, original, s.B);
        await s.Review.AssignAsync(s.Project.Id, unassigned, s.A);
        var reopened = await s.Read();
        Assert.AreEqual(0, reopened.Unassigned); Assert.AreEqual(s.A, reopened.CurrentShot);
        var changed = reopened.Photos.Single(x => x.Receipt.Id == a.Id);
        Assert.AreEqual(s.A, changed.OriginalShot); Assert.AreEqual(s.B, changed.EffectiveShot);
        await Assert.ThrowsAsync<InvalidDataException>(() => s.Review.AssignAsync(s.Project.Id, original, s.B));
        await Assert.ThrowsAsync<InvalidDataException>(() => s.Review.AssignAsync(s.Project.Id, changed, s.Hidden));
        await Assert.ThrowsAsync<InvalidDataException>(() => s.Review.AssignAsync(Guid.NewGuid(), changed, s.A));
        await s.Review.AssignAsync(s.Project.Id, changed, s.B);
        await s.Review.AssignAsync(s.Project.Id, changed, s.A);
        var plan = await s.Plans.LoadAsync(s.Project.Id);
        Assert.HasCount(3, plan.CaptureCorrections);
        Assert.HasCount(1, plan.CapturedAssets!);
        Assert.AreEqual(s.A, (await s.Contexts.LoadAsync(a.Id))!.CurrentShotId);
        Assert.IsNull((await s.Contexts.LoadAsync(b.Id))!.CurrentShotId);
        Assert.AreEqual(s.A, (await s.Read()).Photos.Single(x => x.Receipt.Id == a.Id).EffectiveShot);
        await using var connection = await s.Db.OpenConnectionAsync(write: true);
        await using var cmd = connection.CreateCommand(); cmd.CommandText = "UPDATE Projects SET IsArchived=1;"; await cmd.ExecuteNonQueryAsync();
        Assert.IsTrue((await s.Review.ProjectsAsync(default)).Single().Archived);
        Assert.IsTrue((await s.Read()).Archived);
        await Assert.ThrowsAsync<InvalidDataException>(() => s.Review.AssignAsync(s.Project.Id, changed, s.B));
    }

    [TestMethod]
    public async Task WrongLibraryDuringProbeAndAnInterruptedClaimCannotRedirectTheReceipt()
    {
        using var s = new Scene(); await s.Initialize();
        var containers = new AssetLibraryContainerService();
        var first = s.Library = await containers.CreateAsync(s.Files.Combine("one.ptlibrary"), "First");
        var a = await s.Add("one.jpg", s.B);
        s.Library = await containers.CreateAsync(s.Files.Combine("two.ptlibrary"), "Second");
        Assert.AreEqual("LIBRARY_CHANGED", await s.Handoff.HandoffAsync(a));
        Assert.AreEqual("LIBRARY_CHANGED", await s.Review.RetryAsync(s.Project.Id, a.Id, s.Library.LibraryId));
        Assert.IsNull(await s.Bridge.GetLinkAsync(a.Id, s.Library.LibraryId));
        s.Library = first;
        var hash = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(a.SourcePath)));
        var op = await s.Bridge.BeginOperationAsync($"tether:{a.Id:D}:{first.LibraryId:D}", "TetherToLibrary", "TetherAsset", a.Id, first.LibraryId, hash);
        var claim = await s.Bridge.TryClaimOperationAsync(op.OperationId);
        Assert.IsNotNull(claim);
        Assert.AreEqual(1, (await s.Read()).Waiting);
        Assert.IsNull(await s.Review.RetryAsync(s.Project.Id, a.Id, first.LibraryId));
        Assert.IsFalse(await s.Bridge.CompleteClaimAsync(claim, Guid.NewGuid()));
        var ready = await s.Read();
        Assert.AreEqual(1, ready.Filed); Assert.AreEqual(first.LibraryId, ready.Photos.Single().LibraryId);
        Assert.HasCount(2, (await s.Plans.LoadAsync(s.Project.Id)).CapturedAssets!);
        File.WriteAllBytes(a.SourcePath, [9, 8, 7]);
        Assert.AreEqual("IDENTITY_CONFLICT", await s.Review.RetryAsync(s.Project.Id, a.Id, first.LibraryId));
        Assert.AreEqual(1, (await s.Read()).Failed);
        Assert.AreEqual(ready.Photos.Single().AssetId, (await s.Read()).Photos.Single().AssetId);
    }
    [TestMethod]
    public async Task ArrivalCandidateIsNotConfirmedByFileCompletionOrAutomaticLibraryImport()
    {
        using var s=new Scene();await s.Initialize();
        s.Library=await new AssetLibraryContainerService().CreateAsync(s.Files.Combine("live.ptlibrary"),"Live");
        var now=DateTimeOffset.UtcNow;var file=s.Files.CreateFile("arrival.jpg",[1,2,3]);
        var asset=await s.Assets.UpsertDiscoveredAsync(new(Guid.NewGuid(),s.Session,s.Project.Id,file,file.ToUpperInvariant(),"arrival.jpg",".jpg",TetherMediaKind.PreviewImage,
            3,File.GetLastWriteTimeUtc(file),now,TetherStabilityState.Stable,TetherProcessingState.Ready,TetherPreviewState.Ready,now,now));
        var context=new ShootExecutionContext(s.Project.Id,null,s.A,[s.A,s.B],[],null,null,null,[],null,1)
            {AttributionRequiresConfirmation=true,DiscoveryEventKind="Created",DiscoveryObservedAtUtc=now,DiscoveryLibraryId=s.Library.LibraryId};
        await s.Contexts.FreezeAsync(asset.Id,context);
        Assert.Throws<InvalidOperationException>(()=>context.BindTetherCapture(asset.Id,now));
        Assert.IsNull(await s.Handoff.HandoffAsync(asset));
        var row=(await s.Read()).Photos.Single();
        Assert.AreEqual(CaptureProgress.Filed,row.Progress);Assert.IsTrue(row.AttributionPending);
        Assert.AreEqual(s.A,row.OriginalShot);Assert.IsNull(row.EffectiveShot);
        StringAssert.Contains(row.DiscoveryEvidence!,"Created");
        Assert.HasCount(0,(await s.Plans.LoadAsync(s.Project.Id)).CapturedAssets!);
        await s.Review.AssignBatchAsync(s.Project.Id,[(row,s.B)]);
        row=(await s.Read()).Photos.Single();Assert.AreEqual(s.B,row.EffectiveShot);Assert.IsFalse(row.AttributionPending);
        await s.Review.AssignBatchAsync(s.Project.Id,[(row,null)]);
        row=(await s.Read()).Photos.Single();Assert.IsNull(row.EffectiveShot);Assert.IsTrue(row.AttributionPending);
        await s.Review.AssignBatchAsync(s.Project.Id,[(row,s.B)]);
        Assert.AreEqual(s.B,(await s.Read()).Photos.Single().EffectiveShot);
        Assert.AreEqual(System.Text.Json.JsonSerializer.Serialize(context),System.Text.Json.JsonSerializer.Serialize(await s.Contexts.LoadAsync(asset.Id)));
        Assert.HasCount(3,(await s.Plans.LoadAsync(s.Project.Id)).CaptureCorrections);
    }

    [TestMethod]
    public async Task BatchCorrectionIsAtomicAndStaleRowsCannotPartiallyReassignSameNamedFiles()
    {
        using var s=new Scene();await s.Initialize();
        var one=await s.Add("one/FRAME.jpg",s.A);var two=await s.Add("two/FRAME.jpg");
        var rows=(await s.Read()).Photos.ToDictionary(x=>x.Receipt.Id);
        await s.Review.AssignBatchAsync(s.Project.Id,[(rows[one.Id],s.B),(rows[two.Id],s.A)]);
        var after=(await s.Read()).Photos.ToDictionary(x=>x.Receipt.Id);
        await Assert.ThrowsAsync<InvalidDataException>(()=>s.Review.AssignBatchAsync(s.Project.Id,[(after[one.Id],s.A),(rows[two.Id],s.B)]));
        var unchanged=(await s.Read()).Photos.ToDictionary(x=>x.Receipt.Id);
        Assert.AreEqual(s.B,unchanged[one.Id].EffectiveShot);Assert.AreEqual(s.A,unchanged[two.Id].EffectiveShot);
        await s.Review.AssignBatchAsync(s.Project.Id,[(after[one.Id],s.A),(after[two.Id],null)]);
        var undo=(await s.Read()).Photos.ToDictionary(x=>x.Receipt.Id);
        Assert.AreEqual(s.A,undo[one.Id].EffectiveShot);Assert.IsNull(undo[two.Id].EffectiveShot);
        await s.Review.AssignBatchAsync(s.Project.Id,[(undo[one.Id],s.B),(undo[two.Id],s.A)]);
        Assert.HasCount(6,(await s.Plans.LoadAsync(s.Project.Id)).CaptureCorrections);
        Assert.AreEqual(one.Id,(await s.Read()).Photos.Single(x=>x.Receipt.SourcePath==one.SourcePath).Receipt.Id);
        CollectionAssert.AreEqual(new byte[]{1,2,3},File.ReadAllBytes(one.SourcePath));
        CollectionAssert.AreEqual(new byte[]{1,2,3},File.ReadAllBytes(two.SourcePath));
    }

}
