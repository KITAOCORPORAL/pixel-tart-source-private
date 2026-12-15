using RAWSelectionAssistant.Core.Services.Projects;
using RAWSelectionAssistant.Core.Models;
using RAWSelectionAssistant.Core.Services;
using RAWSelectionAssistant.Core.Services.Database;
using RAWSelectionAssistant.Core.Services.Tethering;

namespace RAWSelectionAssistant.Tests;

[TestClass]
public sealed class Version230WatchFolderSessionTests
{
    [TestMethod]
    public async Task ProductionStablePipelineImportsPairedFilesAndReconcilesWithoutDuplicateAssets()
    {
        using var setup=await SetupAsync();
        var container=await new RAWSelectionAssistant.Core.Services.AssetLibrary.AssetLibraryContainerService().CreateAsync(setup.Temp.Combine("ready.ptlibrary"),"Synthetic");
        var bridge=new IdentityBridgeRepository(setup.Database);
        var handoff=new TetherLibraryHandoffService(bridge,_=>Task.FromResult<RAWSelectionAssistant.Core.Services.AssetLibrary.AssetLibraryContainerDescriptor?>(container));
        var source=new FakeEventSource(setup.WatchDirectory);
        var adapter=new WatchFolderCameraAdapter(setup.Sessions,setup.Assets,new StableProbe(),new TetherPairingService(setup.Assets),new FakeProxyCache(),new RecordingTransfer(),new NullAudit(),new NullNotifications(),_=>source,handoff);
        var frozen=new List<Guid>(); adapter.CaptureDiscovered=(asset,_)=>{lock(frozen)frozen.Add(asset.Id);return Task.CompletedTask;};
        setup.Temp.CreateFile("watch/pair.jpg",[1,2,3]); setup.Temp.CreateFile("watch/pair.arw",[4,5,6]);
        await using var session=await adapter.StartAsync(new(setup.WatchDirectory,ImportExisting:true));
        await session.ReconcileAsync(); await session.ReconcileAsync();
        var assets=await setup.Assets.ListBySessionAsync(session.Session.Id); Assert.HasCount(2,assets);
        var ids=new List<Guid>(); foreach(var asset in assets){var link=await bridge.GetLinkAsync(asset.Id,container.LibraryId);Assert.IsNotNull(link);ids.Add(link.AssetId);}
        Assert.AreNotEqual(ids[0],ids[1]); Assert.HasCount(2,frozen.Distinct().ToArray());
        await using var repository=new RAWSelectionAssistant.Core.Services.AssetLibrary.SqliteAssetLibraryRepository(container.DatabasePath);
        Assert.IsNotNull(await repository.GetAssetAsync(ids[0])); Assert.IsNotNull(await repository.GetAssetAsync(ids[1]));
    }    [TestMethod]
    public async Task DefaultStart_DoesNotImportExistingTopLevelFile()
    {
        using var setup = await SetupAsync();
        var existing = setup.Temp.CreateFile("watch/existing.jpg", [1, 2, 3]);
        var (adapter, _) = setup.Adapter(new StableProbe());
        var session = await adapter.StartAsync(new(setup.WatchDirectory));
        await session.ReconcileAsync();
        Assert.HasCount(0, await setup.Assets.ListBySessionAsync(session.Session.Id));
        Assert.IsTrue(File.Exists(existing));
        await session.DisposeAsync();
    }

    [TestMethod]
    public async Task ImportExisting_ProcessesOnlyTopLevelCandidates()
    {
        using var setup = await SetupAsync();
        setup.Temp.CreateFile("watch/existing.jpg", [1, 2, 3]);
        setup.Temp.CreateFile("watch/child/nested.jpg", [1, 2, 3]);
        var (adapter, _) = setup.Adapter(new StableProbe());
        var session = await adapter.StartAsync(new(setup.WatchDirectory, ImportExisting: true));
        await session.ReconcileAsync();
        var assets = await setup.Assets.ListBySessionAsync(session.Session.Id);
        Assert.HasCount(1, assets);
        Assert.AreEqual("existing.jpg", assets[0].FileName);
        await session.DisposeAsync();
    }

    [TestMethod]
    public async Task CreatedEvent_WaitsForStableAndPublishesReadySnapshot()
    {
        using var setup = await SetupAsync();
        var (adapter, source) = setup.Adapter(new StableProbe());
        var session = await adapter.StartAsync(new(setup.WatchDirectory));
        var ready = SnapshotWhen(session, snapshot => snapshot.Assets.Any(asset => asset.ProcessingState == TetherProcessingState.Ready));
        var path = setup.Temp.CreateFile("watch/new.jpg", [1, 2, 3]);
        source.Publish(WatchFolderEventKind.Created, path);
        var snapshot = await ready.WaitAsync(TimeSpan.FromSeconds(3));
        Assert.HasCount(1, snapshot.Assets);
        Assert.AreEqual(TetherStabilityState.Stable, snapshot.Assets[0].StabilityState);
        Assert.IsTrue(File.Exists(path));
        await session.DisposeAsync();
    }

    [TestMethod]
    public async Task DuplicateCreatedAndChangedEvents_CreateOneAsset()
    {
        using var setup = await SetupAsync();
        var (adapter, source) = setup.Adapter(new StableProbe());
        var session = await adapter.StartAsync(new(setup.WatchDirectory));
        var path = setup.Temp.CreateFile("watch/one.jpg", [1, 2, 3]);
        var ready = SnapshotWhen(session, snapshot => snapshot.Assets.Any(asset => asset.ProcessingState == TetherProcessingState.Ready));
        source.Publish(WatchFolderEventKind.Created, path);
        source.Publish(WatchFolderEventKind.Changed, path);
        await ready.WaitAsync(TimeSpan.FromSeconds(3));
        Assert.HasCount(1, await setup.Assets.ListBySessionAsync(session.Session.Id));
        await session.DisposeAsync();
    }

    [TestMethod]
    public async Task ChangedEvent_RetriesTimedOutAsset()
    {
        using var setup = await SetupAsync();
        var probe = new SequenceProbe(new(TetherStabilityState.TimedOut, 3, DateTimeOffset.UtcNow, ErrorCodeCatalog.FileLocked), new(TetherStabilityState.Stable, 3, DateTimeOffset.UtcNow));
        var (adapter, source) = setup.Adapter(probe); var session = await adapter.StartAsync(new(setup.WatchDirectory)); var path = setup.Temp.CreateFile("watch/changed.jpg", [1, 2, 3]);
        var attention = SnapshotWhen(session, snapshot => snapshot.Assets.Any(asset => asset.ProcessingState == TetherProcessingState.NeedsAttention));
        source.Publish(WatchFolderEventKind.Created, path); await attention.WaitAsync(TimeSpan.FromSeconds(3));
        source.Publish(WatchFolderEventKind.Changed, path);
        await session.ReconcileAsync();
        Assert.AreEqual(TetherStabilityState.Stable, (await setup.Assets.ListBySessionAsync(session.Session.Id)).Single().StabilityState);
        await session.DisposeAsync();
    }

    [TestMethod]
    public async Task TemporaryFile_RenamedToSupportedName_IsDiscoveredOnce()
    {
        using var setup = await SetupAsync(); var (adapter, source) = setup.Adapter(new StableProbe()); var session = await adapter.StartAsync(new(setup.WatchDirectory, ImportExisting: true));
        var temporary = setup.Temp.CreateFile("watch/capture.tmp", [1, 2, 3]); source.Publish(WatchFolderEventKind.Created, temporary);
        var final = Path.Combine(setup.WatchDirectory, "capture.jpg"); File.Move(temporary, final);
        var ready = SnapshotWhen(session, snapshot => snapshot.Assets.Any(asset => asset.FileName == "capture.jpg" && asset.StabilityState == TetherStabilityState.Stable));
        source.Publish(WatchFolderEventKind.Renamed, final); await ready.WaitAsync(TimeSpan.FromSeconds(3));
        Assert.HasCount(1, await setup.Assets.ListBySessionAsync(session.Session.Id));
        Assert.IsTrue(File.Exists(final));
        await session.DisposeAsync();
    }

    [TestMethod]
    public async Task WatcherError_TriggersRestrictedTopLevelReconciliation()
    {
        using var setup = await SetupAsync(); var (adapter, source) = setup.Adapter(new StableProbe()); var session = await adapter.StartAsync(new(setup.WatchDirectory, ImportExisting: true));
        setup.Temp.CreateFile("watch/missed.jpg", [1, 2, 3]);
        var ready = SnapshotWhen(session, snapshot => snapshot.Assets.Any(asset => asset.FileName == "missed.jpg"));
        source.Publish(WatchFolderEventKind.Error); await ready.WaitAsync(TimeSpan.FromSeconds(3));
        Assert.IsNotNull(session.Session.LastReconciledAtUtc);
        await session.DisposeAsync();
    }

    [TestMethod]
    public async Task HundredFileBurst_IsRecoveredWithoutDuplicates()
    {
        using var setup = await SetupAsync(); var (adapter, source) = setup.Adapter(new StableProbe()); var session = await adapter.StartAsync(new(setup.WatchDirectory));
        for (var index = 0; index < 100; index++)
        {
            var path = setup.Temp.CreateFile($"watch/burst {index:D3}.jpg", [(byte)index, 1, 2]);
            source.Publish(WatchFolderEventKind.Created, path);
        }
        await session.ReconcileAsync();
        Assert.HasCount(100, await setup.Assets.ListBySessionAsync(session.Session.Id));
        await session.DisposeAsync();
    }

    [TestMethod]
    public async Task QueuedCreatedEvents_WithCoarseOlderCreationTime_AreNotDroppedByReconciliation()
    {
        using var setup = await SetupAsync();
        var (adapter, source) = setup.Adapter(new StableProbe());
        var session = await adapter.StartAsync(new(setup.WatchDirectory));
        for (var index = 0; index < 100; index++)
        {
            var path = setup.Temp.CreateFile($"watch/coarse-time-{index:D3}.jpg", [(byte)index, 1, 2]);
            File.SetCreationTimeUtc(path, DateTime.UtcNow.AddMinutes(-5));
            source.Publish(WatchFolderEventKind.Created, path);
        }

        await session.ReconcileAsync();

        Assert.HasCount(100, await setup.Assets.ListBySessionAsync(session.Session.Id));
        await session.DisposeAsync();
    }

    [TestMethod]
    public async Task MixedBurstEvents_DeduplicateToOneHundredReadyAssets()
    {
        using var setup = await SetupAsync();
        var (adapter, source) = setup.Adapter(new StableProbe());
        var session = await adapter.StartAsync(new(setup.WatchDirectory, ImportExisting: true));
        var paths = Enumerable.Range(0, 100)
            .Select(index => setup.Temp.CreateFile($"watch/mixed-{index:D3}{(index % 2 == 0 ? ".jpg" : ".nef")}", [(byte)index, 1, 2, 3]))
            .ToArray();
        foreach (var path in paths)
        {
            source.Publish(WatchFolderEventKind.Created, path);
            source.Publish(WatchFolderEventKind.Changed, path);
            source.Publish(WatchFolderEventKind.Renamed, path);
        }

        await session.ReconcileAsync();

        var assets = await setup.Assets.ListBySessionAsync(session.Session.Id);
        Assert.HasCount(100, assets);
        Assert.AreEqual(100, assets.Count(asset => asset.StabilityState == TetherStabilityState.Stable));
        Assert.HasCount(100, assets.Select(asset => asset.NormalizedSourcePath).Distinct(StringComparer.OrdinalIgnoreCase).ToArray());
        Assert.IsTrue(paths.All(File.Exists));
        await session.DisposeAsync();
    }

    [TestMethod]
    [Timeout(120000, CooperativeCancellation = true)]
    public async Task BatchOfOneThousandSyntheticFiles_CompletesWithoutDuplicatesOrSourceChanges()
    {
        using var setup = await SetupAsync();
        var paths = Enumerable.Range(0, 1000)
            .Select(index => setup.Temp.CreateFile($"watch/batch-{index:D4}{(index % 2 == 0 ? ".jpg" : ".nef")}", [(byte)(index % 251), 2, 3, 4]))
            .ToArray();
        var before = paths.ToDictionary(path => path, path => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(path))), StringComparer.OrdinalIgnoreCase);
        var (adapter, _) = setup.Adapter(new StableProbe());
        var session = await adapter.StartAsync(new(setup.WatchDirectory, ImportExisting: true));

        await session.ReconcileAsync();

        var assets = await setup.Assets.ListBySessionAsync(session.Session.Id);
        Assert.HasCount(1000, assets);
        Assert.AreEqual(1000, assets.Count(asset => asset.StabilityState == TetherStabilityState.Stable));
        Assert.HasCount(1000, assets.Select(asset => asset.NormalizedSourcePath).Distinct(StringComparer.OrdinalIgnoreCase).ToArray());
        foreach (var path in paths)
        {
            Assert.IsTrue(File.Exists(path));
            Assert.AreEqual(before[path], Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(path))));
        }
        await session.DisposeAsync();
    }

    [TestMethod]
    public async Task RawCandidate_UsesPlaceholderAndKeepsRawFile()
    {
        using var setup = await SetupAsync();
        var (adapter, source) = setup.Adapter(new StableProbe());
        var session = await adapter.StartAsync(new(setup.WatchDirectory));
        var path = setup.Temp.CreateFile("watch/capture.nef", [1, 2, 3]);
        var ready = SnapshotWhen(session, snapshot => snapshot.Assets.Any(asset => asset.PreviewState == TetherPreviewState.Placeholder));
        source.Publish(WatchFolderEventKind.Created, path);
        var snapshot = await ready.WaitAsync(TimeSpan.FromSeconds(3));
        Assert.AreEqual(TetherMediaKind.Raw, snapshot.Assets[0].MediaKind);
        Assert.IsTrue(File.Exists(path));
        await session.DisposeAsync();
    }

    [TestMethod]
    public async Task TimedOutCandidate_RetriesDuringReconciliationWithoutDeletingFile()
    {
        using var setup = await SetupAsync();
        var probe = new SequenceProbe(new(TetherStabilityState.TimedOut, 3, DateTimeOffset.UtcNow, ErrorCodeCatalog.FileLocked), new(TetherStabilityState.Stable, 3, DateTimeOffset.UtcNow));
        var (adapter, source) = setup.Adapter(probe);
        var session = await adapter.StartAsync(new(setup.WatchDirectory));
        var path = setup.Temp.CreateFile("watch/retry.jpg", [1, 2, 3]);
        var attention = SnapshotWhen(session, snapshot => snapshot.Assets.Any(asset => asset.ProcessingState == TetherProcessingState.NeedsAttention));
        source.Publish(WatchFolderEventKind.Created, path);
        await attention.WaitAsync(TimeSpan.FromSeconds(3));
        await session.ReconcileAsync();
        var loaded = (await setup.Assets.ListBySessionAsync(session.Session.Id)).Single();
        Assert.AreEqual(TetherStabilityState.Stable, loaded.StabilityState);
        Assert.IsTrue(File.Exists(path));
        await session.DisposeAsync();
    }

    [TestMethod]
    public async Task OneBadCandidate_DoesNotTerminateSessionWorker()
    {
        using var setup = await SetupAsync();
        var probe = new ThrowThenStableProbe();
        var (adapter, source) = setup.Adapter(probe);
        var session = await adapter.StartAsync(new(setup.WatchDirectory));
        var first = setup.Temp.CreateFile("watch/bad.jpg", [1]);
        var firstHandled = SnapshotWhen(session, snapshot => snapshot.Assets.Any(asset => asset.FileName == "bad.jpg" && asset.StabilityState == TetherStabilityState.Probing));
        source.Publish(WatchFolderEventKind.Created, first);
        await firstHandled.WaitAsync(TimeSpan.FromSeconds(3));
        var second = setup.Temp.CreateFile("watch/good.jpg", [1, 2]);
        source.Publish(WatchFolderEventKind.Created, second);
        await session.ReconcileAsync();
        Assert.IsTrue((await setup.Assets.ListBySessionAsync(session.Session.Id)).Any(asset => asset.FileName == "good.jpg" && asset.StabilityState == TetherStabilityState.Stable));
        Assert.AreEqual(TetherSessionState.Running, session.Session.State);
        Assert.IsTrue(File.Exists(first));
        Assert.IsTrue(File.Exists(second));
        await session.DisposeAsync();
    }

    [TestMethod]
    public async Task DiscoveryFreezesBackloggedShotLibraryAndUnassignedBeforeAnyProbeCompletes()
    {
        using var setup = await SetupAsync();
        var probe = new DelayedProbe();
        var contexts = new TetherCaptureContextStore(setup.Temp.Combine("contexts"));
        var project = new PhotoProjectRecord { Name = "Capture" };
        await new SqliteProjectRepository(setup.Database).UpsertAsync(project);
        var source = new FakeEventSource(setup.WatchDirectory);
        var adapter = new WatchFolderCameraAdapter(setup.Sessions, setup.Assets, probe, new TetherPairingService(setup.Assets),
            new FakeProxyCache(), new RecordingTransfer(), new NullAudit(), new NullNotifications(), _ => source) { CaptureStore = contexts };
        var shotA = Guid.NewGuid(); var shotB = Guid.NewGuid(); var booking = Guid.NewGuid(); var library = Guid.NewGuid();
        var cursor = new ShootExecutionContext(project.Id, booking, shotA, [shotA, shotB], [], null, null, null, [], null, 1)
            { DiscoveryLibraryId = library };
        adapter.DiscoverySnapshot = _ => cursor;
        await using var session = await adapter.StartAsync(new(setup.WatchDirectory, project.Id));
        var paths = Enumerable.Range(0, 7).Select(i => setup.Temp.CreateFile($"watch/capture{i}.jpg", [(byte)i])).ToArray();
        for (var i = 0; i < paths.Length; ++i)
        {
            cursor = cursor with { CurrentShotId = i == 6 ? null : i % 2 == 0 ? shotA : shotB, Revision = i + 1 };
            source.Publish(WatchFolderEventKind.Created, paths[i]);
        }
        await probe.Entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        cursor = cursor with { CurrentShotId = shotB, DiscoveryLibraryId = Guid.NewGuid() };
        foreach (var path in paths) source.Publish(WatchFolderEventKind.Changed, path);
        probe.Release.TrySetResult();
        await session.ReconcileAsync();
        var photos = await setup.Assets.ListBySessionAsync(session.Session.Id);
        Assert.HasCount(7, photos);
        for (var i = 0; i < paths.Length; ++i)
        {
            var photo = photos.Single(p => p.SourcePath == Path.GetFullPath(paths[i]));
            var receipt = await contexts.LoadAsync(photo.Id);
            Assert.IsNotNull(receipt);
            Assert.AreEqual(i == 6 ? (Guid?)null : i % 2 == 0 ? shotA : shotB, receipt.CurrentShotId);
            Assert.AreEqual(booking, receipt.BookingId);
            Assert.AreEqual(library, receipt.DiscoveryLibraryId);
            Assert.AreEqual(i + 1, receipt.Revision);
            Assert.IsTrue(receipt.AttributionRequiresConfirmation);
            Assert.AreEqual("Created",receipt.DiscoveryEventKind);
            Assert.AreEqual(photo.FirstSeenAtUtc,receipt.DiscoveryObservedAtUtc);
        }
    }

    [TestMethod]
    [DataRow("finish")]
    [DataRow("replace")]
    [DataRow("archive")]
    [DataRow("cancel")]
    public async Task RecheckInterruptedWriteUsesFrozenSourceAndOriginalReceipt(string action)
    {
        using var setup = await SetupAsync();
        var probe = new DelayedProbe();
        var contexts = new TetherCaptureContextStore(setup.Temp.Combine("contexts"));
        var plans = new PlanningProjectStore(setup.Temp.Combine("plans"));
        var project = new PhotoProjectRecord { Name = "Interrupted" };
        var catalog = new SqliteProjectRepository(setup.Database);
        await catalog.UpsertAsync(project);
        var source = new FakeEventSource(setup.WatchDirectory);
        var bridge = new IdentityBridgeRepository(setup.Database);
        var a = Guid.NewGuid(); var b = Guid.NewGuid();
        var adapter = new WatchFolderCameraAdapter(setup.Sessions, setup.Assets, probe, new TetherPairingService(setup.Assets),
            new FakeProxyCache(), new RecordingTransfer(), new NullAudit(), new NullNotifications(), _ => source)
        {
            CaptureStore = contexts,
            DiscoverySnapshot = _ => new ShootExecutionContext(project.Id, null, a, [a,b], [], null, null, null, [], null, 1)
                { DiscoveredWithoutLibrary = true }
        };
        await using var session = await adapter.StartAsync(new(setup.WatchDirectory, project.Id));
        var path = setup.Temp.Combine("watch", "slow.jpg");
        await using (var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read))
        {
            output.WriteByte(1); output.Flush(true);
            source.Publish(WatchFolderEventKind.Created, path);
            await probe.Entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
            var stopping = session.StopAsync();
            await probe.Cancelled.Task.WaitAsync(TimeSpan.FromSeconds(5));
            probe.Release.TrySetResult();
            await stopping.WaitAsync(TimeSpan.FromSeconds(5));
            output.WriteByte(2); output.Flush(true);
        }
        var handoff = new TetherLibraryHandoffService(bridge, _ => Task.FromResult<RAWSelectionAssistant.Core.Services.AssetLibrary.AssetLibraryContainerDescriptor?>(null));
        var service = new CaptureReviewService(bridge, setup.Assets, handoff, contexts, plans,
            new(setup.Temp.Combine("shots")), _ => Task.FromResult<RAWSelectionAssistant.Core.Services.AssetLibrary.AssetLibraryContainerDescriptor?>(null));
        var receipt = (await service.ReadAsync(project.Id)).Photos.Single();
        Assert.AreEqual(CaptureProgress.Failed, receipt.Progress);
        Assert.IsTrue(receipt.CanRecheckWrite);
        Assert.AreEqual(a, receipt.OriginalShot);
        await plans.SetCurrentShotAsync(project.Id, b);
        if (action == "replace")
        {
            File.Move(path, path + ".original");
            await File.WriteAllBytesAsync(path, [1,2]);
        }
        if (action == "archive")
        {
            await using var db = await setup.Database.OpenConnectionAsync(write: true);
            await using var cmd = db.CreateCommand();
            cmd.CommandText = "UPDATE Projects SET IsArchived=1 WHERE Id=$id;";
            cmd.Parameters.AddWithValue("$id", project.Id.ToString("D"));
            Assert.AreEqual(1, await cmd.ExecuteNonQueryAsync());
        }
        if (action == "cancel")
        {
            using var cancel = new CancellationTokenSource(80);
            await Assert.ThrowsAsync<OperationCanceledException>(() => service.RecheckWriteAsync(project.Id, receipt, cancel.Token));
        }
        else
        {
            var error = await service.RecheckWriteAsync(project.Id, receipt);
            Assert.AreEqual(action switch { "finish" => null, "replace" => "SOURCE_CHANGED", _ => "CAPTURE_STALE" }, error);
        }
        var after = (await service.ReadAsync(project.Id)).Photos.Single();
        Assert.AreEqual(receipt.Receipt.Id, after.Receipt.Id);
        Assert.AreEqual(a, after.OriginalShot);
        Assert.AreEqual(action == "finish" ? CaptureProgress.Waiting : CaptureProgress.Failed, after.Progress);
        if (action == "finish")
        {
            Assert.IsFalse(after.CanRecheckWrite);
            Assert.AreEqual(2L, after.Receipt.FileSize);
            Assert.AreEqual("CAPTURE_STALE", await service.RecheckWriteAsync(project.Id, receipt));
            Assert.IsTrue(after.AttributionPending);
            Assert.IsNull(after.EffectiveShot);
            Assert.HasCount(0,(await plans.LoadAsync(project.Id)).CapturedAssets!);
            var now=DateTimeOffset.UtcNow;
            await new ProjectShotStore(setup.Temp.Combine("shots")).SaveAsync(new(a,project.Id,0,"A",ProjectShotStatus.NotStarted,null,null,[],now,now));
            await service.AssignAsync(project.Id,after,a);
            var confirmed=(await service.ReadAsync(project.Id)).Photos.Single();
            Assert.IsFalse(confirmed.AttributionPending);
            Assert.AreEqual(a,confirmed.EffectiveShot);
            Assert.AreEqual(a,(await plans.LoadAsync(project.Id)).CaptureCorrections.Single().ShotId);
        }
    }

    private sealed class DelayedProbe : IFileStabilityProbe
    {
        public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Cancelled { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public async Task<FileStabilityResult> WaitForStableAsync(string path, CancellationToken token = default)
        {
            using var registration = token.Register(() => Cancelled.TrySetResult());
            Entered.TrySetResult();
            // Some I/O providers only observe cancellation when an OS call returns.
            await Release.Task.WaitAsync(TimeSpan.FromSeconds(15));
            token.ThrowIfCancellationRequested();
            return await new StableProbe().WaitForStableAsync(path, token);
        }
    }

    [TestMethod]
    public async Task ConcurrentStopAndDisposeWaitForManualScanEvenIfFirstWaiterCancels()
    {
        using var setup = await SetupAsync();
        var probe = new DelayedProbe();
        var (adapter, _) = setup.Adapter(probe);
        // This lifecycle test deliberately invokes a manual scan, not a Created event.
        // Opt into existing files so coarse filesystem timestamps cannot skip the probe.
        var session = await adapter.StartAsync(new(setup.WatchDirectory, ImportExisting: true));
        var path = setup.Temp.CreateFile("watch/inflight.jpg", [1, 2, 3]);
        var scan = session.ReconcileAsync();
        await probe.Entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        using var caller = new CancellationTokenSource();
        var first = session.StopAsync(caller.Token);
        caller.Cancel();
        var second = session.StopAsync();
        var dispose = session.DisposeAsync().AsTask();
        var premature = second.IsCompleted || dispose.IsCompleted;
        probe.Release.TrySetResult();
        try { await scan; } catch (OperationCanceledException) { }
        try { await first; } catch (OperationCanceledException) { }
        await Task.WhenAll(second, dispose).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.IsFalse(premature);
        Assert.AreEqual(TetherSessionState.Stopped, (await setup.Sessions.GetAsync(session.Session.Id))!.State);
        Assert.IsFalse(adapter.IsConnected);
        CollectionAssert.AreEqual(new byte[] { 1, 2, 3 }, File.ReadAllBytes(path));
        await Assert.ThrowsAsync<ObjectDisposedException>(() => session.ReconcileAsync());
        await session.DisposeAsync();
    }

    [TestMethod]
    public async Task Stop_PersistsTerminalStateAndNeverDeletesDiscoveredFile()
    {
        using var setup = await SetupAsync();
        var (adapter, source) = setup.Adapter(new StableProbe());
        var session = await adapter.StartAsync(new(setup.WatchDirectory));
        var path = setup.Temp.CreateFile("watch/keep.jpg", [1]);
        var ready = SnapshotWhen(session, snapshot => snapshot.Assets.Count == 1);
        source.Publish(WatchFolderEventKind.Created, path); await ready.WaitAsync(TimeSpan.FromSeconds(3));
        await session.StopAsync();
        Assert.AreEqual(TetherSessionState.Stopped, (await setup.Sessions.GetAsync(session.Session.Id))!.State);
        Assert.IsTrue(File.Exists(path));
        await session.DisposeAsync();
    }

    [TestMethod]
    public async Task RecoveryWaitsForCaptureContextBeforeDiscoveringExistingFiles()
    {
        using var setup = await SetupAsync();
        var record = RunningRecord(setup, DateTimeOffset.UtcNow, copyToProject: false);
        await setup.Sessions.AddAsync(record);
        setup.Temp.CreateFile("watch/recovered.jpg", [1, 2, 3]);
        var (adapter, _) = setup.Adapter(new StableProbe());
        var entered = new TaskCompletionSource<Guid?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var discovered = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        adapter.PrepareCaptureContext = (project, token) =>
        {
            entered.SetResult(project);
            return ready.Task.WaitAsync(token);
        };
        adapter.CaptureDiscovered = (_, _) =>
        {
            discovered.TrySetResult(ready.Task.IsCompletedSuccessfully);
            return Task.CompletedTask;
        };
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var recovery = adapter.RecoverLatestAsync(deadline.Token);
        Assert.AreEqual(record.ProjectId, await entered.Task.WaitAsync(deadline.Token));
        Assert.IsFalse(recovery.IsCompleted);
        Assert.IsFalse(discovered.Task.IsCompleted);
        ready.SetResult();
        await using var session = await recovery;
        Assert.IsNotNull(session);
        await session.ReconcileAsync(deadline.Token);
        Assert.IsTrue(await discovered.Task.WaitAsync(deadline.Token));
    }

    [TestMethod]
    public async Task RecoverLatest_RestartsPersistedRunningSession()
    {
        using var setup = await SetupAsync();
        var now = DateTimeOffset.UtcNow;
        var record = new TetherSessionRecord(Guid.NewGuid(), null, CameraProviderType.WatchFolder, setup.WatchDirectory, WatchFolderPathPolicy.NormalizeDirectory(setup.WatchDirectory),
            TetherSessionState.Running, now.AddMinutes(-2), now.AddMinutes(-2), false, false, null, false, null, now.AddMinutes(-1));
        await setup.Sessions.AddAsync(record);
        var (adapter, _) = setup.Adapter(new StableProbe());
        var recovered = await adapter.RecoverLatestAsync();
        Assert.IsNotNull(recovered);
        Assert.AreEqual(record.Id, recovered.Session.Id);
        Assert.AreEqual(CameraProviderType.WatchFolder, adapter.ActiveProvider);
        await recovered.DisposeAsync();
    }

    [TestMethod]
    public async Task RecoveredReadyAsset_DoesNotRegenerateProxy()
    {
        using var setup = await SetupAsync(); var now = DateTimeOffset.UtcNow; var sessionRecord = RunningRecord(setup, now, copyToProject: false); await setup.Sessions.AddAsync(sessionRecord);
        var path = setup.Temp.CreateFile("watch/ready.jpg", [1, 2, 3]); var info = new FileInfo(path);
        await setup.Assets.UpsertDiscoveredAsync(new(Guid.NewGuid(), sessionRecord.Id, null, path, WatchFolderPathPolicy.NormalizePath(path), info.Name, info.Extension, TetherMediaKind.PreviewImage,
            info.Length, new DateTimeOffset(info.LastWriteTimeUtc, TimeSpan.Zero), now, TetherStabilityState.Stable, TetherProcessingState.Ready, TetherPreviewState.Ready, now, now, "existing-proxy"));
        var cache = new CountingProxyCache(); var (adapter, _) = setup.Adapter(new StableProbe(), proxy: cache); var recovered = await adapter.RecoverLatestAsync(); Assert.IsNotNull(recovered);
        await recovered.ReconcileAsync(); Assert.AreEqual(0, cache.CreateCalls); await recovered.DisposeAsync();
    }

    [TestMethod]
    public async Task RecoveredCopiedAsset_DoesNotCopyAgain()
    {
        using var setup = await SetupAsync(); var now = DateTimeOffset.UtcNow; var sessionRecord = RunningRecord(setup, now, copyToProject: true); await setup.Sessions.AddAsync(sessionRecord);
        var path = setup.Temp.CreateFile("watch/copied.jpg", [1, 2, 3]); var copy = setup.Temp.CreateFile("project/copied.jpg", [1, 2, 3]); var info = new FileInfo(path);
        await setup.Assets.UpsertDiscoveredAsync(new(Guid.NewGuid(), sessionRecord.Id, null, path, WatchFolderPathPolicy.NormalizePath(path), info.Name, info.Extension, TetherMediaKind.PreviewImage,
            info.Length, new DateTimeOffset(info.LastWriteTimeUtc, TimeSpan.Zero), now, TetherStabilityState.Stable, TetherProcessingState.Copied, TetherPreviewState.Ready, now, now, "existing-proxy", ProjectCopyPath: copy));
        var transfer = new RecordingTransfer(); var (adapter, _) = setup.Adapter(new StableProbe(), transfer); var recovered = await adapter.RecoverLatestAsync(); Assert.IsNotNull(recovered);
        await recovered.ReconcileAsync(); Assert.AreEqual(0, transfer.ProjectCalls); await recovered.DisposeAsync();
    }

    [TestMethod]
    public async Task DeletedWatchDirectory_EntersNeedsAttentionWithoutTouchingFilesElsewhere()
    {
        using var setup = await SetupAsync(); var safe = setup.Temp.CreateFile("outside-safe.jpg", [1]); var (adapter, _) = setup.Adapter(new StableProbe()); var session = await adapter.StartAsync(new(setup.WatchDirectory));
        Directory.Delete(setup.WatchDirectory, true); await session.ReconcileAsync();
        Assert.AreEqual(TetherSessionState.NeedsAttention, session.Session.State);
        Assert.AreEqual(ErrorCodeCatalog.SourceNotFound, session.Session.LastErrorCode);
        Assert.IsTrue(File.Exists(safe));
        await session.DisposeAsync();
    }

    [TestMethod]
    public async Task RestoredWatchDirectory_ReconcileReturnsSessionToRunningWithoutDuplicateAssets()
    {
        using var setup = await SetupAsync();
        var safe = setup.Temp.CreateFile("outside-safe.jpg", [1, 2, 3]);
        var (adapter, _) = setup.Adapter(new StableProbe());
        var session = await adapter.StartAsync(new(setup.WatchDirectory, ImportExisting: true));
        Directory.Delete(setup.WatchDirectory, true);
        await session.ReconcileAsync();
        Assert.AreEqual(TetherSessionState.NeedsAttention, session.Session.State);

        Directory.CreateDirectory(setup.WatchDirectory);
        var restored = setup.Temp.CreateFile("watch/restored.jpg", [4, 5, 6]);
        await session.ReconcileAsync();
        await session.ReconcileAsync();

        Assert.AreEqual(TetherSessionState.Running, session.Session.State);
        Assert.IsNull(session.Session.LastErrorCode);
        Assert.HasCount(1, await setup.Assets.ListBySessionAsync(session.Session.Id));
        Assert.IsTrue(File.Exists(restored));
        Assert.IsTrue(File.Exists(safe));
        await session.DisposeAsync();
    }

    [TestMethod]
    public async Task PermissionFailure_UsesNeedsAttentionAndKeepsCandidate()
    {
        using var setup = await SetupAsync(); var probe = new SequenceProbe(new FileStabilityResult(TetherStabilityState.TimedOut, 1, DateTimeOffset.UtcNow, ErrorCodeCatalog.PermissionDenied));
        var (adapter, source) = setup.Adapter(probe); var session = await adapter.StartAsync(new(setup.WatchDirectory)); var path = setup.Temp.CreateFile("watch/permission.jpg", [1]);
        var attention = SnapshotWhen(session, snapshot => snapshot.Assets.Any(asset => asset.LastErrorCode == ErrorCodeCatalog.PermissionDenied));
        source.Publish(WatchFolderEventKind.Created, path); await attention.WaitAsync(TimeSpan.FromSeconds(3));
        Assert.IsTrue(File.Exists(path)); await session.DisposeAsync();
    }

    [TestMethod]
    public async Task ChineseSpacesAndLongTopLevelName_AreHandled()
    {
        using var setup = await SetupAsync(); var (adapter, source) = setup.Adapter(new StableProbe()); var session = await adapter.StartAsync(new(setup.WatchDirectory));
        var name = "中文 空格 " + new string('长', 80) + ".jpg"; var path = setup.Temp.CreateFile(Path.Combine("watch", name), [1, 2, 3]);
        var ready = SnapshotWhen(session, snapshot => snapshot.Assets.Any(asset => asset.FileName == name)); source.Publish(WatchFolderEventKind.Created, path); await ready.WaitAsync(TimeSpan.FromSeconds(3));
        Assert.IsTrue(File.Exists(path)); await session.DisposeAsync();
    }

    [TestMethod]
    public async Task OptionalProjectAndBackupCopies_AreIndependentAndDefaultOff()
    {
        using var setup = await SetupAsync();
        var transfer = new RecordingTransfer();
        var (adapter, source) = setup.Adapter(new StableProbe(), transfer);
        var session = await adapter.StartAsync(new(setup.WatchDirectory, CopyToProject: true, ProjectDestination: setup.Temp.Combine("project"), CopyToBackup: true, BackupDestination: setup.Temp.Combine("backup")));
        var path = setup.Temp.CreateFile("watch/copy.jpg", [1]);
        var copied = SnapshotWhen(session, snapshot => snapshot.Assets.Any(asset => asset.ProcessingState == TetherProcessingState.Copied));
        source.Publish(WatchFolderEventKind.Created, path); await copied.WaitAsync(TimeSpan.FromSeconds(3));
        Assert.AreEqual(1, transfer.ProjectCalls);
        Assert.AreEqual(1, transfer.BackupCalls);
        Assert.IsTrue(File.Exists(path));
        await session.DisposeAsync();

        var (defaultAdapter, _) = setup.Adapter(new StableProbe());
        var defaultSession = await defaultAdapter.StartAsync(new(setup.WatchDirectory));
        Assert.IsFalse(defaultSession.Session.CopyToProject);
        Assert.IsFalse(defaultSession.Session.CopyToBackup);
        await defaultSession.DisposeAsync();
    }

    [TestMethod]
    public async Task ExportMarkersExcludeDerivedImagesFromDiscoveryAndReconciliation()
    {
        using var setup=await SetupAsync();var (adapter,source)=setup.Adapter(new StableProbe());
        await using var session=await adapter.StartAsync(new(setup.WatchDirectory,ImportExisting:true));
        // Match the production export protocol: marker is durable before image publication.
        setup.Temp.CreateFile("watch/final.jpg.kitao-export.json",[1]);
        var ready=setup.Temp.CreateFile("watch/final.jpg",[1,2,3]);
        setup.Temp.CreateFile("watch/pending.tif.kitao-export.pending.json",[1]);
        var pending=setup.Temp.CreateFile("watch/pending.tif",[3,2,1]);
        source.Publish(WatchFolderEventKind.Created,ready);source.Publish(WatchFolderEventKind.Created,pending);
        await session.ReconcileAsync();await session.ReconcileAsync();
        Assert.IsFalse(WatchFolderPathPolicy.IsCandidate(setup.WatchDirectory,ready));
        Assert.IsFalse(WatchFolderPathPolicy.IsCandidate(setup.WatchDirectory,pending));
        Assert.HasCount(0,await setup.Assets.ListBySessionAsync(session.Session.Id));
        CollectionAssert.AreEqual(new byte[]{1,2,3},File.ReadAllBytes(ready));
        CollectionAssert.AreEqual(new byte[]{3,2,1},File.ReadAllBytes(pending));
    }

    private static Task<TetherSessionSnapshot> SnapshotWhen(ICameraSession session, Func<TetherSessionSnapshot, bool> predicate)
    {
        var completion = new TaskCompletionSource<TetherSessionSnapshot>(TaskCreationOptions.RunContinuationsAsynchronously);
        EventHandler<TetherSessionSnapshot>? handler = null;
        handler = (_, snapshot) => { if (!predicate(snapshot)) return; session.SnapshotChanged -= handler; completion.TrySetResult(snapshot); };
        session.SnapshotChanged += handler;
        return completion.Task;
    }

    private static async Task<Setup> SetupAsync()
    {
        var temp = new TempDirectory(); var watch = temp.Combine("watch"); Directory.CreateDirectory(watch);
        var database = new PixelTartDatabase(temp.Combine("data", "pixel-tart.db"));
        Assert.IsTrue((await new DatabaseMigrator(database, new DatabaseBackupService(database, temp.Combine("backups"))).MigrateAsync()).Success);
        return new(temp, watch, database, new SqliteTetherSessionRepository(database), new SqliteTetherAssetRepository(database));
    }

    private sealed class Setup(TempDirectory temp, string watchDirectory, PixelTartDatabase database, SqliteTetherSessionRepository sessions, SqliteTetherAssetRepository assets) : IDisposable
    {
        public TempDirectory Temp { get; } = temp; public string WatchDirectory { get; } = watchDirectory; public PixelTartDatabase Database { get; } = database;
        public SqliteTetherSessionRepository Sessions { get; } = sessions; public SqliteTetherAssetRepository Assets { get; } = assets;
        public (WatchFolderCameraAdapter Adapter, FakeEventSource Source) Adapter(IFileStabilityProbe probe, ICameraTransferService? transfer = null, ITetherProxyCache? proxy = null)
        {
            var source = new FakeEventSource(WatchDirectory);
            var adapter = new WatchFolderCameraAdapter(Sessions, Assets, probe, new TetherPairingService(Assets), proxy ?? new FakeProxyCache(), transfer ?? new RecordingTransfer(), new NullAudit(), new NullNotifications(), _ => source);
            return (adapter, source);
        }
        public void Dispose() { SqliteTestIsolation.ClearPool(Database); Temp.Dispose(); }
    }

    private static TetherSessionRecord RunningRecord(Setup setup, DateTimeOffset now, bool copyToProject) => new(Guid.NewGuid(), null, CameraProviderType.WatchFolder, setup.WatchDirectory,
        WatchFolderPathPolicy.NormalizeDirectory(setup.WatchDirectory), TetherSessionState.Running, now.AddMinutes(-1), now.AddMinutes(-1), true, copyToProject,
        copyToProject ? setup.Temp.Combine("project") : null, false, null, now, CreatedAtUtc: now.AddMinutes(-1));

    private sealed class FakeEventSource(string directory) : IWatchFolderEventSource
    {
        public event EventHandler<WatchFolderEvent>? EventReceived; public string Directory { get; } = directory; public bool IncludeSubdirectories => false;
        public void Start() { } public void Stop() { } public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        public void Publish(WatchFolderEventKind kind, string? path = null) => EventReceived?.Invoke(this, new(kind, path, null, DateTimeOffset.UtcNow));
    }

    private sealed class StableProbe : IFileStabilityProbe
    {
        public Task<FileStabilityResult> WaitForStableAsync(string path, CancellationToken cancellationToken = default)
        {
            var info = new FileInfo(path); return Task.FromResult(new FileStabilityResult(TetherStabilityState.Stable, info.Length, new DateTimeOffset(info.LastWriteTimeUtc, TimeSpan.Zero)));
        }
    }

    private sealed class SequenceProbe(params FileStabilityResult[] results) : IFileStabilityProbe
    {
        private readonly Queue<FileStabilityResult> _results = new(results);
        public Task<FileStabilityResult> WaitForStableAsync(string path, CancellationToken cancellationToken = default) => Task.FromResult(_results.Dequeue());
    }

    private sealed class ThrowThenStableProbe : IFileStabilityProbe
    {
        private int _calls;
        public Task<FileStabilityResult> WaitForStableAsync(string path, CancellationToken cancellationToken = default)
        {
            if (Interlocked.Increment(ref _calls) == 1) throw new IOException("simulated candidate failure");
            var info = new FileInfo(path); return Task.FromResult(new FileStabilityResult(TetherStabilityState.Stable, info.Length, new DateTimeOffset(info.LastWriteTimeUtc, TimeSpan.Zero)));
        }
    }

    private sealed class FakeProxyCache : ITetherProxyCache
    {
        public Task<string?> GetOrCreateAsync(TetherAssetRecord asset, CancellationToken cancellationToken = default) => Task.FromResult<string?>(asset.MediaKind == TetherMediaKind.Raw ? null : "proxy-key");
        public string? ResolvePath(string? cacheKey) => null;
        public Task ClearAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    private sealed class CountingProxyCache : ITetherProxyCache
    {
        public int CreateCalls { get; private set; }
        public Task<string?> GetOrCreateAsync(TetherAssetRecord asset, CancellationToken cancellationToken = default) { CreateCalls++; return Task.FromResult<string?>("new-proxy"); }
        public string? ResolvePath(string? cacheKey) => null;
        public Task ClearAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    private sealed class RecordingTransfer : ICameraTransferService
    {
        public int ProjectCalls { get; private set; } public int BackupCalls { get; private set; }
        public Task<TetherCopyResult> CopyToProjectAsync(TetherAssetRecord asset, string destinationRoot, bool verifySha256, CancellationToken cancellationToken = default) { ProjectCalls++; return Task.FromResult(new TetherCopyResult(asset.Id, Guid.NewGuid(), Path.Combine(destinationRoot, asset.FileName), TetherProcessingState.Copied)); }
        public Task<TetherCopyResult> CopyToBackupAsync(TetherAssetRecord asset, string destinationRoot, bool verifySha256, CancellationToken cancellationToken = default) { BackupCalls++; return Task.FromResult(new TetherCopyResult(asset.Id, Guid.NewGuid(), Path.Combine(destinationRoot, asset.FileName), TetherProcessingState.Copied)); }
    }

    private sealed class NullAudit : IAuditLogService
    {
        public Task WriteAsync(string category, string eventType, string severity, string message, Guid? taskId = null, Guid? projectId = null, string? errorCode = null, string? correlationId = null, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    private sealed class NullNotifications : INotificationCenter
    {
        public event EventHandler<NotificationMessage>? Published { add { } remove { } }
        public Task PublishAsync(NotificationMessage message, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public void NotifyPersisted(NotificationMessage message) { }
        public Task<IReadOnlyList<NotificationMessage>> GetHistoryAsync(int limit = 100, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<NotificationMessage>>([]);
        public Task MarkReadAsync(Guid id, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }
}
