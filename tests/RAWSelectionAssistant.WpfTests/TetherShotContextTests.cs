using System.IO;
using RAWSelectionAssistant.Core.Services.Projects;
using RAWSelectionAssistant.ViewModels;
using static RAWSelectionAssistant.WpfTests.RuntimeCorrectionWpfTests;

namespace RAWSelectionAssistant.WpfTests;

[TestClass]
public sealed class TetherShotContextTests
{
    private sealed class Scene : IDisposable
    {
        private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("tether-shot-");
        public string Folder(string name) => Path.Combine(_root.FullName, name);
        public Guid Project { get; } = Guid.NewGuid();
        public Guid Booking { get; } = Guid.NewGuid();
        public Guid A { get; } = Guid.NewGuid();
        public Guid B { get; } = Guid.NewGuid();
        public Guid Look { get; } = Guid.NewGuid();
        public Guid Pin { get; } = Guid.NewGuid();
        public ProjectShotStore Shots => new(Folder("shots"));
        public PlanningProjectStore Plan => new(Folder("planning"));
        public async Task SetUpAsync(Guid? active)
        {
            var now = DateTimeOffset.UtcNow;
            var pin = new ProjectShotReference(Pin, ShotReferenceKind.Pose, Guid.NewGuid(), Guid.NewGuid(), IsPinned: true);
            await Shots.SaveCatalogAsync(new(Project, [
                new(A, Project, 0, "A", ProjectShotStatus.InProgress, "first", null, [], now, now),
                new(Guid.NewGuid(), Project, 1, "archived", ProjectShotStatus.Completed, null, null, [], now, now, IsArchived: true),
                new(B, Project, 2, "B", ProjectShotStatus.NotStarted, "second", Look, [pin], now, now)]));
            await Plan.SaveAsync(new(Project, Booking, CurrentShotId: active));
        }
        public TetherShotExecutionViewModel Open() => new(Shots, Plan, new(Shots, Plan, new(Folder("visuals")), new(Folder("visuals"))));
        public void Dispose() => _root.Delete(true);
    }

    [TestMethod]
    public Task StartingWatchPreservesExplicitShotAndExcludesArchivedShots() => RunSta(async () =>
    {
        using var s = new Scene();
        await s.SetUpAsync(s.B);
        var vm = s.Open();
        await vm.LoadAsync(s.Project);
        Assert.AreEqual(s.B, vm.Current?.ShotId);
        Assert.HasCount(2, vm.Shots);
        await vm.PreviousShotCommand.ExecuteAsync(null);
        Assert.AreEqual(s.A, vm.Current?.ShotId);
        Assert.AreEqual(s.A, (await s.Plan.LoadAsync(s.Project)).CurrentShotId);
    });

    [TestMethod]
    public Task SwitchingPublishesNewShotAndReferencesWithoutChangingFrozenAssets() => RunSta(async () =>
    {
        using var s = new Scene();
        await s.SetUpAsync(s.A);
        var vm = s.Open();
        await vm.LoadAsync(s.Project);
        var frozen = new TetherCaptureContextStore(s.Folder("captures"));
        var assetA = Guid.NewGuid();
        var assetB = Guid.NewGuid();
        var before = vm.CaptureContext!;
        await frozen.FreezeAsync(assetA, before);
        await vm.NextShotCommand.ExecuteAsync(null);
        var after = vm.CaptureContext!;
        Assert.AreEqual(s.B, after.CurrentShotId);
        Assert.AreEqual(s.B, vm.Current!.ShotId);
        Assert.AreEqual(s.Booking, after.BookingId);
        Assert.AreEqual(s.Pin, after.PinnedReferenceIds.Single());
        Assert.AreEqual(s.Pin, after.ShotReferences.Single().ReferenceId);
        Assert.AreEqual(s.Look, after.EffectiveReferenceLookId);
        Assert.AreEqual("second", after.ShootNotes);
        Assert.AreEqual((await s.Plan.LoadAsync(s.Project)).Revision, after.Revision);
        Assert.IsGreaterThan(before.Revision, after.Revision);
        await frozen.FreezeAsync(assetA, after);
        await frozen.FreezeAsync(assetB, after);
        await vm.PreviousShotCommand.ExecuteAsync(null);
        Assert.AreEqual(s.A, vm.CaptureContext?.CurrentShotId);
        Assert.AreEqual(s.A, (await frozen.LoadAsync(assetA))!.CurrentShotId);
        Assert.AreEqual(s.B, (await frozen.LoadAsync(assetB))!.CurrentShotId);
        Assert.AreEqual(s.A, before.CurrentShotId);
    });

    [TestMethod]
    public Task MissingArchivedOrUnassignedShotNeverBorrowsTheFirstDisplayedReference() => RunSta(async () =>
    {
        using var s = new Scene();
        await s.SetUpAsync(null);
        var vm = s.Open();
        var archived = (await s.Shots.LoadAsync(s.Project)).Shots.Single(x => x.IsArchived);
        foreach (var id in new Guid?[] { null, archived.ShotId, Guid.NewGuid() })
        {
            await s.Plan.SetCurrentShotAsync(s.Project, id);
            await vm.LoadAsync(s.Project);
            Assert.AreEqual(s.A, vm.Current?.ShotId);
            Assert.IsNull(vm.CaptureContext);
            Assert.AreEqual(s.Booking, vm.DiscoveryContext?.BookingId);
            Assert.IsNull(vm.DiscoveryContext?.CurrentShotId);
            await vm.SelectAsync(archived.ShotId);
            Assert.IsNull(vm.CaptureContext);
            Assert.AreEqual(id, (await s.Plan.LoadAsync(s.Project)).CurrentShotId);
        }
        await vm.SelectAsync(s.B);
        Assert.AreEqual(s.B, vm.CaptureContext?.CurrentShotId);
        await vm.LoadAsync(Guid.NewGuid());
        Assert.IsNull(vm.CaptureContext);
        Assert.IsNull(vm.Current);
        await vm.LoadAsync(null);
        Assert.IsNull(vm.CaptureContext);
    });

    [TestMethod]
    public Task LockedPlanDoesNotFreezeStaleShotAndTheSameButtonCanRetry() => RunSta(async () =>
    {
        using var s = new Scene();
        await s.SetUpAsync(s.A);
        var vm = s.Open();
        await vm.LoadAsync(s.Project);
        var file = Directory.GetFiles(s.Folder("planning"), "*.planning.json").Single();
        using (File.Open(file, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            await vm.NextShotCommand.ExecuteAsync(null);
            Assert.IsNull(vm.CaptureContext);
            Assert.AreEqual(s.A, vm.Current?.ShotId);
            StringAssert.Contains(vm.StatusText, "暂不关联");
        }
        Assert.AreEqual(s.A, (await s.Plan.LoadAsync(s.Project)).CurrentShotId);
        await vm.NextShotCommand.ExecuteAsync(null);
        Assert.AreEqual(s.B, vm.CaptureContext?.CurrentShotId);
        File.WriteAllText(file, "{");
        await vm.LoadAsync(s.Project);
        Assert.IsNull(vm.Current);
        Assert.IsNull(vm.CaptureContext);
        StringAssert.Contains(vm.StatusText, "读取失败");
    });
}
