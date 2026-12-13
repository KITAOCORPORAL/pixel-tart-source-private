using System.IO;
using RAWSelectionAssistant.Core.Models;
using RAWSelectionAssistant.Core.Services.Database;
using RAWSelectionAssistant.ViewModels;
using static RAWSelectionAssistant.WpfTests.RuntimeCorrectionWpfTests;

namespace RAWSelectionAssistant.WpfTests;

[TestClass]
[DoNotParallelize]
public sealed class PlanningCapturedCountTests
{
    [TestMethod]
    public Task OverviewCountsEachCommittedCaptureOnceAndKeepsBothRelationships() => RunSta(async () =>
    {
        using var f = await PlanningFoundationWpfTests.Fixture.Create();
        var db = new PixelTartDatabase(Path.Combine(f.Root, "synthetic.db"));
        var bridge = new IdentityBridgeRepository(db);
        var now = DateTimeOffset.UtcNow;
        var session = Guid.NewGuid();
        var library = Guid.NewGuid();
        await new SqliteTetherSessionRepository(db).AddAsync(new(session, f.Id, CameraProviderType.WatchFolder,
            f.Root, f.Root.ToUpperInvariant(), TetherSessionState.Stopped, now, now, false, false, null, false, null, now));
        var vm = new PlanningCenterViewModel(f.Projects, f.Bookings, f.Dialogs, f.Shots, f.Planning,
            new(Path.Combine(f.Root, "visuals")), new(Path.Combine(f.Root, "looks")), new(Path.Combine(f.Root, "canvas")),
            captureBridge: bridge);
        await vm.LoadAsync(f.Id);
        foreach (var name in new[] { "A.jpg", "B.jpg" })
        {
            var capture = Guid.NewGuid();
            var asset = Guid.NewGuid();
            var shot = Guid.NewGuid();
            var path = Path.Combine(f.Root, name);
            await new SqliteTetherAssetRepository(db).UpsertDiscoveredAsync(new(capture, session, f.Id, path,
                path.ToUpperInvariant(), name, ".jpg", TetherMediaKind.PreviewImage, 1, now, now,
                TetherStabilityState.Stable, TetherProcessingState.Ready, TetherPreviewState.Ready, now, now));
            await f.Planning.AddCaptureRelationAsync(new(null, capture, shot, f.Id, null, now, 1, "Tether"));
            await f.Planning.AddCaptureRelationAsync(new(library, asset, shot, f.Id, null, now, 1));
            await bridge.SaveLinkAsync(capture, library, asset, null, IdentityBridgeState.Ready);
        }
        await vm.LoadAsync(f.Id);
        Assert.IsTrue(await vm.SelectContentSafelyAsync("项目概览"));
        Assert.AreEqual("已拍素材 2 张", vm.CapturedAssetText);
        Assert.HasCount(2, vm.CapturedLibraryAssets.ToList());
        var relations = (await f.Planning.LoadAsync(f.Id)).CapturedAssets!;
        Assert.HasCount(4, relations);
        Assert.IsEmpty(await bridge.ListReadyCaptureLinksAsync(Guid.NewGuid()));
        Assert.HasCount(2, await bridge.ListReadyCaptureLinksAsync(f.Id));
        var first = relations.First(r => r.SourceKind == "Tether");
        var otherLibrary = Guid.NewGuid();
        var otherAsset = Guid.NewGuid();
        await f.Planning.AddCaptureRelationAsync(first with { SourceKind = "Library", LibraryId = otherLibrary, AssetId = otherAsset });
        await bridge.SaveLinkAsync(first.AssetId, otherLibrary, otherAsset, null, IdentityBridgeState.Pending);
        Assert.IsTrue(await vm.SelectContentSafelyAsync("项目概览"));
        StringAssert.Contains(vm.CapturedAssetText, "张数待核对");
        await bridge.SaveLinkAsync(first.AssetId, otherLibrary, otherAsset, null, IdentityBridgeState.Ready);
        Assert.IsTrue(await vm.SelectContentSafelyAsync("项目概览"));
        Assert.AreEqual("已拍素材 2 张", vm.CapturedAssetText);
        await bridge.SaveLinkAsync(first.AssetId, otherLibrary, Guid.NewGuid(), null, IdentityBridgeState.Ready);
        Assert.IsTrue(await vm.SelectContentSafelyAsync("项目概览"));
        StringAssert.Contains(vm.CapturedAssetText, "张数待核对");
        Assert.HasCount(5, (await f.Planning.LoadAsync(f.Id)).CapturedAssets!);
    });
}
