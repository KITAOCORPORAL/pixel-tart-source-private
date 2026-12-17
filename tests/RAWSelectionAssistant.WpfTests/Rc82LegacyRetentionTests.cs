using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using RAWSelectionAssistant.Core.Models;
using RAWSelectionAssistant.Core.Services.Color;
using RAWSelectionAssistant.Core.Services.Export;
using RAWSelectionAssistant.Core.Services.Projects;
using RAWSelectionAssistant.Core.Services.RawToJpeg;
using RAWSelectionAssistant.Services;
using RAWSelectionAssistant.ViewModels;
using static RAWSelectionAssistant.WpfTests.RuntimeCorrectionWpfTests;

namespace RAWSelectionAssistant.WpfTests;

// Synthetic bytes and a programmable decoder exercise the real WPF workspace/commands.
// This is an ownership/identity regression, not camera, native LibRaw or throughput evidence.
[TestClass, DoNotParallelize]
public sealed class Rc82LegacyRetentionTests
{
    private const int Edge = 8;
    private const long MasterBytes = Edge * Edge * 3 * sizeof(float);
    private const long Budget = 2 * MasterBytes;

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public Task LocalNavigationReusesOnlyVerifiedPixelsAndRejectsSameSizeRestampedRaw(bool replace) => RunSta(async () =>
    {
        EnsureTestApplication();
        using var files = new Sources(2);
        var decoder = new ProgrammableDecoder();
        using var vm = Workspace(new Dialogs(files.Output) { Files = files.Paths }, decoder);
        await vm.ChooseTargetCommand.ExecuteAsync(null);
        await vm.ProjectThumbnailWork;
        var a = vm.Targets[0]; var b = vm.Targets[1];
        await Activate(vm, b);
        await Activate(vm, a);
        var proof = b.RawProof;
        using (var trace = StudioPreviewDiagnostics.Begin())
        {
            await Activate(vm, b);
            string expected = proof is null ? "RawIdentityFullRead" : "RawNavigationProofHit";
            Assert.IsTrue(trace.Observations.Any(x => x.Stage == expected), expected);
        }
        Assert.AreEqual(2, decoder.TotalCalls);
        await Activate(vm, a);
        var activeImage = vm.Editor.SourceImage;
        using (var locked = File.Open(b.Path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            await vm.ActivateTargetCommand.ExecuteAsync(b);
            Assert.AreSame(b, vm.FailedTarget);
            Assert.AreSame(a, vm.ActiveTarget);
        }
        var original = File.GetLastWriteTimeUtc(b.Path);
        var changed = await File.ReadAllBytesAsync(b.Path);
        changed[^1] ^= 0x80;
        var path = replace ? files.File("replacement.ARW") : b.Path;
        await File.WriteAllBytesAsync(path, changed);
        File.SetLastWriteTimeUtc(path, original);
        if (replace) File.Move(path, b.Path, overwrite: true);
        Assert.AreEqual(original, File.GetLastWriteTimeUtc(b.Path));
        using (var trace = StudioPreviewDiagnostics.Begin())
        {
            await vm.ActivateTargetCommand.ExecuteAsync(b);
            Assert.IsTrue(trace.Observations.Any(x => x.Stage == "RawIdentityFullRead"));
            Assert.IsFalse(trace.Observations.Any(x => x.Stage == "RawNavigationProofHit"));
        }
        Assert.AreSame(b, vm.FailedTarget);
        Assert.IsNull(b.RawProof);
        Assert.AreSame(a, vm.ActiveTarget);
        Assert.AreSame(activeImage, vm.Editor.SourceImage);
        foreach (var target in vm.Targets) target.IsSelected = ReferenceEquals(target, b);
        vm.QuickExportFormat = StudioExportFormat.Tiff;
        await vm.ExportSelectedCommand.ExecuteAsync(null);
        Assert.AreEqual(ReferenceExportStatus.Failed, b.ExportStatus);
        Assert.IsEmpty(Directory.GetFiles(files.Output, "*.tif", SearchOption.AllDirectories));
        Assert.AreEqual(2, decoder.TotalCalls);
        await Drain(vm);
        files.AssertOriginalsUnchanged(except: b.Path);
    });

    [TestMethod]
    public Task MissingProofForcesFullReadAndExportNeverUsesTheNavigationShortcut() => RunSta(async () =>
    {
        EnsureTestApplication();
        using var files = new Sources(2);
        using var vm = Workspace(new Dialogs(files.Output) { Files = files.Paths }, new ProgrammableDecoder());
        await vm.ChooseTargetCommand.ExecuteAsync(null);
        await vm.ProjectThumbnailWork;
        var a = vm.Targets[0]; var b = vm.Targets[1];
        await Activate(vm, b);
        a.RawProof = null;
        using (var trace = StudioPreviewDiagnostics.Begin())
        {
            await Activate(vm, a);
            Assert.IsTrue(trace.Observations.Any(x => x.Stage == "RawIdentityFullRead"));
        }
        using (var trace = StudioPreviewDiagnostics.Begin())
        {
            vm.QuickExportFormat = StudioExportFormat.Tiff;
            await vm.ExportSelectedCommand.ExecuteAsync(null);
            Assert.AreEqual(ReferenceExportStatus.Succeeded, a.ExportStatus, vm.ExportFailureSummary);
            Assert.IsTrue(trace.Observations.Any(x => x.Stage == "RawIdentityFullRead"));
            Assert.IsFalse(trace.Observations.Any(x => x.Stage == "RawNavigationProofHit"));
        }
        await Drain(vm);
        files.AssertOriginalsUnchanged();
    });

    [TestMethod]
    public Task ManualRawBatchDecodesOnlyFirstDeduplicatesAndBindsUnopenedSourceIdentity() => RunSta(async () =>
    {
        EnsureTestApplication();
        using var files = new Sources(3);
        var decoder = new ProgrammableDecoder();
        var dialogs = new Dialogs(files.Output) { Files = [files.Paths[0], files.Paths[1], files.Paths[0], files.Paths[2]] };
        using var vm = Workspace(dialogs, decoder);
        await vm.ChooseTargetCommand.ExecuteAsync(null);
        await vm.ProjectThumbnailWork;
        Assert.HasCount(3, vm.Targets, vm.StatusText);
        Assert.AreEqual(1, decoder.TotalCalls, "An unopened RAW thumbnail must not invoke the full-frame decoder.");
        var first = vm.Targets[0]; var second = vm.Targets[1];
        Assert.AreSame(first, vm.ActiveTarget);
        Assert.IsNotNull(first.RawMaster);
        Assert.IsTrue(vm.Targets.Skip(1).All(t => t.RawMaster is null));
        Assert.AreEqual(3, vm.Targets.Select(t => t.Id).Distinct().Count());
        foreach (var target in vm.Targets)
        {
            Assert.AreEqual(files.Hash(target.Path), target.SourceHash, true, "Every batch member needs a bound original identity.");
            Assert.IsNull(target.AssetId); Assert.IsNull(target.LibraryId);
        }
        var ids = vm.Targets.Select(t => t.Id).ToArray();
        var session = files.File("before-replacement.ptstudio.json");
        await vm.SaveSessionAsync(session);
        var saved = await ColorStudioSessionStore.LoadAsync(session);
        CollectionAssert.AreEqual(ids, saved.Targets.Select(t => t.Id).ToArray());
        foreach (var target in saved.Targets) Assert.AreEqual(files.Hash(target.Path), target.SourceHash, true);

        // Same length and restored mtime defeat a size/stamp-only identity shortcut.
        var stamp = File.GetLastWriteTimeUtc(second.Path);
        var changed = await File.ReadAllBytesAsync(second.Path); changed[0] ^= 0x40;
        await File.WriteAllBytesAsync(second.Path, changed); File.SetLastWriteTimeUtc(second.Path, stamp);
        var before = decoder.TotalCalls;
        await vm.ActivateTargetCommand.ExecuteAsync(second);
        Assert.AreSame(first, vm.ActiveTarget);
        Assert.AreSame(second, vm.FailedTarget);
        Assert.AreEqual(ReferenceTargetStatus.Failed, second.Status);
        Assert.IsNull(second.RawMaster);
        Assert.AreEqual(before, decoder.TotalCalls, "Changed unopened bytes must be refused before development.");
        foreach (var target in vm.Targets) target.IsSelected = ReferenceEquals(target, second);
        vm.QuickExportFormat = StudioExportFormat.Tiff;
        await vm.ExportSelectedCommand.ExecuteAsync(null);
        Assert.AreEqual(ReferenceExportStatus.Failed, second.ExportStatus, vm.ExportFailureSummary);
        Assert.AreEqual(before, decoder.TotalCalls, "Export must independently recheck source identity before decoding.");
        Assert.IsEmpty(Directory.GetFiles(files.Output, "*.tif", SearchOption.AllDirectories));
        Assert.AreSame(first, vm.ActiveTarget);
        CollectionAssert.AreEqual(ids, vm.Targets.Select(t => t.Id).ToArray());
        AssertBounded(vm);
        await Drain(vm);
        files.AssertOriginalsUnchanged(except: second.Path);
    });

    [TestMethod]
    public Task LegacyLruEvictsOldestWithoutDisposingBorrowedPixelsAndRevisitPreservesVariant() => RunSta(async () =>
    {
        EnsureTestApplication();
        using var files = new Sources(4);
        var decoder = new ProgrammableDecoder();
        using var vm = Workspace(new Dialogs(files.Output) { Files = files.Paths }, decoder);
        await vm.ChooseTargetCommand.ExecuteAsync(null);
        var a = vm.Targets[0]; var b = vm.Targets[1]; var c = vm.Targets[2]; var d = vm.Targets[3];
        await vm.CreateR53VariantAsync(false);
        var edited = Exposure(.5);
        vm.Editor.ApplyTargetSnapshot(null, null, edited, render: false);
        vm.SetR53MainVariant();
        var version = a.ActiveEditVersionId;
        var versionJson = JsonSerializer.Serialize(a.EditVersions.Single(v => v.Id == version));
        var borrowed = a.RawMaster!;
        var originalPixels = borrowed.Image.Rgb32.ToArray();
        var releaseConsumer = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var inFlightRead = ReadCapturedMasterAfterReleaseAsync(borrowed, releaseConsumer.Task);
        Assert.IsFalse(inFlightRead.IsCompleted);
        await Activate(vm, b);
        await Activate(vm, a); // A hit becomes more recent than B.
        await Activate(vm, c);
        Assert.IsNull(b.RawMaster, "The older B master, not the recently revisited A, should retire.");
        Assert.IsNotNull(a.RawMaster);
        await Activate(vm, d);
        Assert.IsNull(a.RawMaster, "The inactive A target must no longer retain a third full master.");
        releaseConsumer.SetResult();
        CollectionAssert.AreEqual(originalPixels, await inFlightRead, "A consumer already in flight must retain valid full pixels after target eviction.");
        CollectionAssert.AreEqual(originalPixels, borrowed.Image.Rgb32.ToArray(), "A consumer that already captured the frozen source must remain readable after target eviction.");
        await Activate(vm, a);
        Assert.IsGreaterThanOrEqualTo(2, decoder.Calls(a.Path), "Revisit must exercise an actual re-decode rather than a hidden unbounded master cache.");
        CollectionAssert.AreEqual(originalPixels, a.RawMaster!.Image.Rgb32.ToArray());
        Assert.AreEqual(version, a.ActiveEditVersionId);
        Assert.AreEqual(versionJson, JsonSerializer.Serialize(a.EditVersions.Single(v => v.Id == version)));
        Assert.AreEqual(JsonSerializer.Serialize(edited.Normalize()), JsonSerializer.Serialize(vm.Editor.AdjustmentStack));
        Assert.AreEqual(version, vm.R53MainVariantId);
        AssertBounded(vm);
        await Drain(vm);
        files.AssertOriginalsUnchanged();
    });

    [TestMethod]
    public Task SameSourceNondeterministicRedecodeCannotReplacePreviewOrProduceExport() => RunSta(async () =>
    {
        EnsureTestApplication();
        using var files = new Sources(3);
        var decoder = new ProgrammableDecoder { ChangedAfterFirstPath = files.Paths[0] };
        using var vm = Workspace(new Dialogs(files.Output) { Files = files.Paths }, decoder);
        await vm.ChooseTargetCommand.ExecuteAsync(null);
        var a = vm.Targets[0];
        var borrowed = a.RawMaster!;
        var valid = borrowed.Image.Rgb32.ToArray();
        var sourceHash = a.SourceHash;
        await Activate(vm, vm.Targets[1]);
        await Activate(vm, vm.Targets[2]);
        Assert.IsNull(a.RawMaster);
        var current = vm.ActiveTarget;
        var image = vm.Editor.SourceImage;
        var versions = JsonSerializer.Serialize(a.EditVersions.ToArray());
        await vm.ActivateTargetCommand.ExecuteAsync(a);
        Assert.IsGreaterThanOrEqualTo(2, decoder.Calls(a.Path));
        Assert.AreSame(current, vm.ActiveTarget, "A different decode of unchanged source bytes must not replace the valid current photo.");
        Assert.AreSame(image, vm.Editor.SourceImage);
        Assert.AreSame(a, vm.FailedTarget);
        Assert.AreEqual(ReferenceTargetStatus.Failed, a.Status);
        Assert.IsNull(a.RawMaster);
        Assert.AreEqual(sourceHash, a.SourceHash);
        Assert.AreEqual(versions, JsonSerializer.Serialize(a.EditVersions.ToArray()));
        CollectionAssert.AreEqual(valid, borrowed.Image.Rgb32.ToArray());
        foreach (var target in vm.Targets) target.IsSelected = ReferenceEquals(target, a);
        vm.QuickExportFormat = StudioExportFormat.Tiff;
        await vm.ExportSelectedCommand.ExecuteAsync(null);
        Assert.AreEqual(ReferenceExportStatus.Failed, a.ExportStatus, vm.ExportFailureSummary);
        Assert.IsEmpty(Directory.GetFiles(files.Output, "*.tif", SearchOption.AllDirectories));
        Assert.IsEmpty(Directory.GetFiles(files.Output, "*.kitao-export.json", SearchOption.AllDirectories));
        var published = false;
        vm.OpenPublishing = _ => published = true;
        await vm.PreparePublishingCommand.ExecuteAsync(null);
        Assert.IsFalse(published, "A rejected re-decode must not hand an intermediate to publishing.");
        var sent = false; var project = Guid.NewGuid(); vm.BindWorkflowProject(project);
        vm.ValidateOnlineSelection = p => Task.FromResult<string?>(p == project ? null : "wrong project");
        vm.OpenOnlineSelection = _ => { sent = true; return Task.FromResult(true); };
        await vm.PrepareOnlineSelectionCommand.ExecuteAsync(null);
        Assert.IsFalse(sent, "A rejected re-decode must not be reported as a successful customer album.");
        Assert.AreSame(current, vm.ActiveTarget);
        Assert.AreSame(image, vm.Editor.SourceImage);
        Assert.IsNull(a.RawMaster);
        CollectionAssert.AreEqual(valid, borrowed.Image.Rgb32.ToArray());
        AssertBounded(vm);
        await Drain(vm);
        files.AssertOriginalsUnchanged();
    });

    [TestMethod]
    public Task EvictedBatchReopensWithSameIdentityVariantAndVerifiedFullPrecisionOutputs() => RunSta(async () =>
    {
        EnsureTestApplication();
        using var files = new Sources(4);
        var decoder = new ProgrammableDecoder();
        var project = Guid.NewGuid();
        var session = files.File("retained.ptstudio.json");
        Guid[] ids; Guid? editedId;
        using (var vm = Workspace(new Dialogs(files.Output) { Files = files.Paths }, decoder))
        {
            vm.BindWorkflowProject(project);
            await vm.ChooseTargetCommand.ExecuteAsync(null);
            var a = vm.Targets[0];
            await vm.CreateR53VariantAsync(false);
            vm.Editor.ApplyTargetSnapshot(null, null, Exposure(.5), render: false);
            vm.SetR53MainVariant(); editedId = a.ActiveEditVersionId;
            foreach (var target in vm.Targets.Skip(1).ToArray()) await Activate(vm, target);
            Assert.IsNull(a.RawMaster);
            await Activate(vm, a);
            ids = vm.Targets.Select(t => t.Id).ToArray();
            foreach (var target in vm.Targets) target.IsSelected = true;
            vm.QuickExportFormat = StudioExportFormat.Tiff;
            await vm.ExportSelectedCommand.ExecuteAsync(null);
            Assert.AreEqual(4, vm.Targets.Count(t => t.ExportStatus == ReferenceExportStatus.Succeeded), vm.ExportFailureSummary);
            foreach (var target in vm.Targets)
            {
                var receipt = await ExportRecovery.ReadAsync(target.OutputPath! + ".kitao-export.json");
                Assert.AreEqual(project, receipt.ExportProjectId);
                Assert.AreEqual(target.Id, receipt.StudioTargetId);
                Assert.AreEqual(target.LastExportVersion, receipt.EditVersionId);
                Assert.AreEqual(files.Hash(target.Path), receipt.SourceHash, true);
                using var output = File.OpenRead(target.OutputPath!);
                var read = TiffReadBack.Read(output);
                Assert.AreEqual(Edge, read.Width); Assert.AreEqual(Edge, read.Height);
                using var expectedMaster = new HighBitDepthImageBuffer(Edge, Edge, ProgrammableDecoder.Pixels(target.Path), "16", "sRGB");
                var pipeline = new RawMatchTiff16ProductPipeline(decoder);
                var version = target.EditVersions.Single(v => v.Id == receipt.EditVersionId);
                using var expected = pipeline.Render(expectedMaster, version.Look, version.Stack, film: version.Film).ProcessingPixels!;
                CollectionAssert.AreEqual(expected.ToRgb48(), read.Rgb48Samples.ToArray());
            }
            AssertBounded(vm);
            var sent = 0;
            vm.ValidateOnlineSelection = p => Task.FromResult<string?>(p == project ? null : "wrong project");
            vm.OpenOnlineSelection = async paths =>
            {
                Assert.HasCount(4, paths);
                foreach (var path in paths)
                {
                    var receipt = await ExportRecovery.ReadAsync(path + ".kitao-export.json");
                    Assert.AreEqual(project, receipt.SelectionWorkflowProjectId);
                    Assert.IsNotNull(receipt.SelectionVersion);
                    Assert.IsTrue(ids.Contains(receipt.StudioTargetId!.Value));
                    Assert.AreEqual(files.Hash(receipt.SelectionOriginalSourcePath!), receipt.SourceHash, true);
                    using var stream = File.OpenRead(path);
                    Assert.AreEqual(Edge, TiffReadBack.Read(stream).Width);
                }
                sent += paths.Count;
                return true;
            };
            await vm.PrepareOnlineSelectionCommand.ExecuteAsync(null);
            Assert.AreEqual(4, sent, vm.ExportFailureSummary);
            AssertBounded(vm);
            await vm.SaveSessionAsync(session);
            await Drain(vm);
        }
        using (var reopened = Workspace(new Dialogs(files.Output), decoder))
        {
            await reopened.LoadSessionAsync(session);
            await reopened.NeighborPreparation;
            CollectionAssert.AreEqual(ids, reopened.Targets.Select(t => t.Id).ToArray());
            Assert.AreEqual(project, reopened.WorkflowProjectId);
            Assert.AreEqual(editedId, reopened.ActiveTarget!.ActiveEditVersionId);
            Assert.AreEqual(editedId, reopened.R53MainVariantId);
            Assert.AreEqual(.5, reopened.Editor.AdjustmentStack.Nodes.Single(n => n.Type == ColorStudioNodeType.BasicTone).NumericParameters["exposure"]);
            foreach (var target in reopened.Targets) Assert.AreEqual(files.Hash(target.Path), target.SourceHash, true);
            AssertBounded(reopened);
            await Drain(reopened);
        }
        files.AssertOriginalsUnchanged();
    });

    [TestMethod]
    public Task CancelQueuedDecodeKeepsThePreviousMasterAndReturnsItsBudgetOnClose() => RunSta(async () =>
    {
        EnsureTestApplication();
        using var files = new Sources(2);
        var decoder = new ProgrammableDecoder();
        var baseline = StudioGlobalResources.AccountedBytes;
        using (var vm = Workspace(new Dialogs(files.Output) { Files = files.Paths }, decoder))
        {
            await vm.ChooseTargetCommand.ExecuteAsync(null);
            var first = vm.ActiveTarget!;
            var master = first.RawMaster;
            await ProfessionalRawResourcePolicy.HeavyWork.WaitAsync();
            try
            {
                var pending = vm.ActivateTargetCommand.ExecuteAsync(vm.Targets[1]);
                await Task.Yield();
                Assert.IsTrue(vm.IsLoading);
                vm.StopProcessingCommand.Execute(null);
                await pending.WaitAsync(TimeSpan.FromSeconds(5));
                Assert.AreSame(first, vm.ActiveTarget);
                Assert.AreSame(master, vm.Editor.CapturePreparedSource().Frozen);
                Assert.IsNull(vm.Targets[1].RawMaster);
                Assert.AreEqual(1, decoder.TotalCalls);
            }
            finally { ProfessionalRawResourcePolicy.HeavyWork.Release(); }
            await Activate(vm, vm.Targets[1]);
            await Drain(vm);
        }
        Assert.AreEqual(baseline, StudioGlobalResources.AccountedBytes);
        files.AssertOriginalsUnchanged();
    });

    [TestMethod]
    public Task RebuiltLegacyFilmMustVerifyTheSameFrozenPixelsBeforeExport() => RunSta(async () =>
    {
        EnsureTestApplication();
        using var files = new Sources(2);
        var decoder = new ProgrammableDecoder { ChangedAfterFirstPath = files.Paths[0] };
        using var vm = Workspace(new Dialogs(files.Output) { Files = files.Paths }, decoder);
        await vm.ChooseTargetCommand.ExecuteAsync(null);
        var first = vm.ActiveTarget!;
        vm.InstantCameraAnimation = false;
        vm.InstantLayout = "LegacyFree";
        vm.InstantPaperFrame = false;
        vm.InstantImageEffectsDisabled = true;
        await vm.GenerateInstantFilmAsync(false);
        Assert.AreEqual("LegacyRawEditsSrgbFloatV1", first.RawDefinition?.InputConfiguration, vm.StatusText);
        Assert.AreEqual(1, decoder.Calls(first.Path));
        vm.SetR53MainVariant();
        await Activate(vm, vm.Targets[1]);
        Assert.IsNull(first.RawMaster);
        Assert.IsNull(first.LinearRawMaster);
        foreach (var t in vm.Targets) t.IsSelected = ReferenceEquals(t, first);
        vm.QuickExportFormat = StudioExportFormat.Tiff;
        await vm.ExportSelectedCommand.ExecuteAsync(null);
        Assert.IsGreaterThanOrEqualTo(2, decoder.Calls(first.Path));
        Assert.AreEqual(ReferenceExportStatus.Failed, first.ExportStatus);
        Assert.IsEmpty(Directory.GetFiles(files.Output, "*.tif", SearchOption.AllDirectories));
        Assert.IsEmpty(Directory.GetFiles(files.Output, "*.kitao-export.json", SearchOption.AllDirectories));
        await Drain(vm);
        files.AssertOriginalsUnchanged();
    });

    private static ReferenceColorWorkspaceViewModel Workspace(Dialogs dialogs, ProgrammableDecoder decoder) =>
        new(dialogs, rawDecoder: decoder) { LegacyMasterBudgetBytes = Budget };

    private static ColorAdjustmentStack Exposure(double value) => new([
        new(Guid.NewGuid(), ColorStudioNodeType.BasicTone, "retention exposure",
            NumericParameters: new Dictionary<string, double> { ["exposure"] = value })], ProcessingVersion: 2);

    private static async Task Activate(ReferenceColorWorkspaceViewModel vm, ReferenceTargetItem target)
    {
        foreach (var item in vm.Targets) item.IsSelected = ReferenceEquals(item, target);
        await vm.ActivateTargetCommand.ExecuteAsync(target);
        Assert.AreSame(target, vm.ActiveTarget, vm.StatusText);
        Assert.IsNotNull(target.RawMaster);
        AssertBounded(vm);
    }

    private static void AssertBounded(ReferenceColorWorkspaceViewModel vm)
    {
        var bytes = vm.Targets.Sum(t => (t.RawMaster?.Image.PixelCount ?? 0) * 12L);
        Assert.IsLessThanOrEqualTo(Budget, bytes, $"Target-owned full masters {bytes} exceed {Budget}; borrowed in-flight buffers are deliberately separate.");
        if (vm.ActiveTarget is { RawDefinition: null } active) Assert.IsNotNull(active.RawMaster, "The current source must remain available.");
    }

    private static async Task<float[]> ReadCapturedMasterAfterReleaseAsync(FrozenRawMaster master, Task release)
    {
        // Deliberately keep this exact immutable source across another asynchronous operation.
        await release;
        return master.Image.Rgb32.ToArray();
    }

    private static async Task Drain(ReferenceColorWorkspaceViewModel vm)
    {
        vm.PauseProjectThumbnails();
        await vm.ProjectThumbnailWork;
        await vm.NeighborPreparation;
        await vm.FlushThumbnailsAsync();
        await vm.AnalysisWork;
    }

    private sealed class ProgrammableDecoder : IRawDecoder
    {
        private readonly Dictionary<string, int> counts = new(StringComparer.OrdinalIgnoreCase);
        public string? ChangedAfterFirstPath { get; init; }
        public int TotalCalls { get { lock (counts) return counts.Values.Sum(); } }
        public int Calls(string path) { lock (counts) return counts.GetValueOrDefault(path); }
        public RawDecoderCapability GetCapability() => new(true, "RC82 synthetic retention", "1", [".ARW"], [".ARW"]);
        public Task<RawDecodedImage> DecodeAsync(string path, RawToJpegOptions options, CancellationToken token = default)
        {
            token.ThrowIfCancellationRequested();
            int call; lock (counts) { call = counts.GetValueOrDefault(path) + 1; counts[path] = call; }
            var pixels = Pixels(path);
            if (call > 1 && string.Equals(path, ChangedAfterFirstPath, StringComparison.OrdinalIgnoreCase))
                for (int i = 0; i < pixels.Length; i++) pixels[i] = (ushort)(pixels[i] + 2048);
            return Task.FromResult(RawDecodedImage.FromRgb48(Edge, Edge, Edge * 6, pixels,
                new("RC82", "Synthetic programmable source", null, 1, "sRGB")));
        }
        public static ushort[] Pixels(string path)
        {
            var seed = SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(System.IO.Path.GetFullPath(path)))[0];
            return Enumerable.Range(0, Edge * Edge * 3).Select(i => (ushort)(8000 + seed * 32 + i * 17)).ToArray();
        }
    }

    private sealed class Sources : IDisposable
    {
        public string Root { get; } = Path.Combine(Path.GetTempPath(), "rc82-legacy-retention-" + Guid.NewGuid().ToString("N"));
        public string Output { get; }
        public string[] Paths { get; }
        private readonly Dictionary<string, string> originals;
        public Sources(int count)
        {
            Directory.CreateDirectory(Root); Output = Directory.CreateDirectory(File("outputs")).FullName;
            Paths = Enumerable.Range(0, count).Select(i =>
            {
                var path = File($"camera-{i}.ARW");
                System.IO.File.WriteAllBytes(path, [(byte)(i + 1), 2, 3, 4, 5, 6, 7, 8]);
                return path;
            }).ToArray();
            originals = Paths.ToDictionary(p => p, Hash);
        }
        public string File(string name) => Path.Combine(Root, name);
        public string Hash(string path) => Convert.ToHexString(SHA256.HashData(System.IO.File.ReadAllBytes(path)));
        public void AssertOriginalsUnchanged(string? except = null)
        {
            foreach (var (path, hash) in originals)
                if (!string.Equals(path, except, StringComparison.OrdinalIgnoreCase)) Assert.AreEqual(hash, Hash(path));
        }
        public void Dispose() => Directory.Delete(Root, true);
    }

    private sealed class Dialogs(string output) : IDialogService
    {
        public string[] Files { get; init; } = [];
        public string? ChooseFolder(string title, string? initialDirectory = null) => output;
        public IReadOnlyList<string> ChooseFiles(string title, string filter, bool multiselect = true) => Files;
        public string? ChooseSaveFile(string title, string filter, string defaultExtension, string? suggestedFileName = null) => null;
        public IReadOnlyList<string>? ManageQuickTools(IReadOnlyList<string> currentToolIds) => null;
        public void ShowInfo(string message) { }
        public void ShowError(string message) { }
        public bool Confirm(string message, string title) => true;
        public HelpAction ShowHelp() => HelpAction.None;
        public void ShowFeedback() { }
        public RawFileEntry? ChooseRawCandidate(IReadOnlyList<RawFileEntry> candidates) => null;
        public bool ShowMediaDetails(MediaSelectionItem item, bool showAdvancedDetails) => false;
        public void RevealFile(string path) { }
    }
}
