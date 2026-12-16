using System.IO;
using System.Security.Cryptography;
using RAWSelectionAssistant.Core.Services.Projects;
using RAWSelectionAssistant.ViewModels;
using static RAWSelectionAssistant.WpfTests.RuntimeCorrectionWpfTests;

namespace RAWSelectionAssistant.WpfTests;

[TestClass, DoNotParallelize]
public sealed class Rc82RestoredNavigationTests
{
    [TestMethod]
    public Task VerifiedNeighborIsPreparedOnceAndCannotOverrideNewSelectionOrChangedFile() =>
        Rc82RawProcessFixture.Run<Rc82RestoredNavigationTests>(nameof(VerifiedNeighborIsPreparedOnceAndCannotOverrideNewSelectionOrChangedFile),()=>RunSta(async () =>
        {
            EnsureTestApplication();
            var sample = Environment.GetEnvironmentVariable("KITAO_RC82_RAW_SAMPLE");
            if (string.IsNullOrEmpty(sample)) Assert.Inconclusive("Explicit isolated RAW required.");
            var root = Directory.CreateTempSubdirectory("rc82-navigation-");
            try
            {
                var hash = Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(sample!)));
                var entries = Enumerable.Range(0,3).Select(i =>
                {
                    var copy = Path.Combine(root.FullName,$"shot-{i}.ARW");
                    File.Copy(sample!,copy);
                    return new ColorStudioSessionTarget(Guid.NewGuid(),copy,null,false,null,null,null,SourceHash:hash);
                }).ToArray();
                var session = Path.Combine(root.FullName,"proof.ptstudio.json");
                await ColorStudioSessionStore.SaveAsync(session,new(entries,entries[0].Id));
                using var vm = new ReferenceColorWorkspaceViewModel(new CompanyViewingMeasurementsTests.Dialogs());
                await vm.LoadSessionAsync(session);
                var first = vm.Targets[0]; var next = vm.Targets[1]; var last = vm.Targets[2];
                var work = vm.NeighborPreparation;
                await work;
                Assert.AreSame(first,vm.ActiveTarget);
                Assert.IsNull(next.RawMaster,"Speculative work cannot publish an edit master to an inactive item.");
                Assert.IsNull(last.RawMaster);
                Assert.IsTrue(vm.HasPreparedNeighbor(next));
                Assert.IsFalse(vm.HasPreparedNeighbor(last));
                var hits = vm.NavigationPreviewHits;
                await vm.MoveVisibleTargetAsync(1);
                Assert.IsGreaterThan(hits,vm.NavigationPreviewHits);
                Assert.AreSame(next,vm.ActiveTarget);
                var master=next.RawMaster;
                Assert.IsNotNull(master);
                Assert.AreEqual(hash,master.SourceSha256);
                await vm.MoveVisibleTargetAsync(-1);
                await vm.NeighborPreparation;
                Assert.AreSame(first,vm.ActiveTarget);
                Assert.IsFalse(vm.HasPreparedNeighbor(last));
                await vm.MoveVisibleTargetAsync(1);
                Assert.AreSame(master,next.RawMaster);
                await vm.NeighborPreparation;
                Assert.IsTrue(vm.HasPreparedNeighbor(last));
                await File.AppendAllTextAsync(last.Path,"replaced");
                hits = vm.NavigationPreviewHits;
                await vm.MoveVisibleTargetAsync(1);
                Assert.AreEqual(hits,vm.NavigationPreviewHits);
                Assert.AreSame(next,vm.ActiveTarget);
                Assert.AreSame(last,vm.FailedTarget);
                Assert.IsNull(last.RawMaster);
                vm.PauseProjectThumbnails();
                Assert.IsFalse(vm.HasPreparedNeighbor(last));
                Assert.AreEqual(hash,Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(sample!))));
            }
            finally { root.Delete(true); }
        }));
}
