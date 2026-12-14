using RAWSelectionAssistant.Core.Services.Projects;
namespace RAWSelectionAssistant.Tests;

[TestClass, DoNotParallelize]
public sealed class StudioResourceBudgetTests
{
    [TestMethod]
    public void SoftRetentionRespondsToHardwareAndPressureWithoutChangingHardGuard()
    {
        Assert.ThrowsExactly<StudioBudgetException>(() => StudioGlobalResources.ReserveWork((2L << 30) + 1));
        Assert.AreEqual(2L << 30, StudioGlobalResources.RetentionTarget(64L << 30, 30, 100));
        Assert.AreEqual(1L << 30, StudioGlobalResources.RetentionTarget(8L << 30, 30, 100));
        Assert.AreEqual(512L << 20, StudioGlobalResources.RetentionTarget(8L << 30, 85, 100));
        Assert.AreEqual(256L << 20, StudioGlobalResources.RetentionTarget(8L << 30, 98, 100));
    }

    [TestMethod]
    public void RecentLeaseWinsOverColdDetailAndClassPressureDoesNotDiscardMaster()
    {
        var ids = Enumerable.Range(0, 4).Select(_ => Guid.NewGuid()).ToArray();
        var evicted = new List<int>();
        var before = StudioGlobalResources.Statistics();
        try
        {
            Assert.IsTrue(StudioGlobalResources.Store(ids[0], "Master", 256, () => evicted.Add(0)));
            Assert.IsTrue(StudioGlobalResources.Store(ids[1], "Detail", 64L << 20, () => evicted.Add(1)));
            Assert.IsTrue(StudioGlobalResources.Store(ids[2], "Detail", 64L << 20, () => evicted.Add(2)));
            using (StudioGlobalResources.Pin(ids[1], "Detail"))
                Assert.IsGreaterThanOrEqualTo(64L << 20, StudioGlobalResources.Statistics().PinnedBytes);
            Assert.IsTrue(StudioGlobalResources.Store(ids[3], "Detail", 80L << 20, () => evicted.Add(3)));
            CollectionAssert.AreEqual(new[] { 2 }, evicted);
            Assert.AreEqual(before.Hits + 1, StudioGlobalResources.Statistics().Hits);
            using var missing = StudioGlobalResources.Pin(ids[2], "Detail");
            Assert.AreEqual(before.Misses + 1, StudioGlobalResources.Statistics().Misses);
        }
        finally
        {
            StudioGlobalResources.Release(ids[0], "Master");
            foreach (var id in ids.Skip(1)) StudioGlobalResources.Release(id, "Detail");
        }
    }
}
