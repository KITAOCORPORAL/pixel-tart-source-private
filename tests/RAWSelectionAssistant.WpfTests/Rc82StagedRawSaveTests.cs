using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using RAWSelectionAssistant.Core.Models;
using RAWSelectionAssistant.Core.Services.Color;
using RAWSelectionAssistant.Core.Services.Projects;
using RAWSelectionAssistant.Core.Services.RawToJpeg;
using RAWSelectionAssistant.Services;
using RAWSelectionAssistant.ViewModels;
using static RAWSelectionAssistant.WpfTests.RuntimeCorrectionWpfTests;

namespace RAWSelectionAssistant.WpfTests;

// Synthetic decoder ownership/identity regressions through real commands and persisted sessions.
// This does not claim camera, LibRaw, GPU or physical Windows interaction validation.
[TestClass, DoNotParallelize]
public sealed class Rc82StagedRawSaveTests
{
    [TestMethod]
    public Task StagedRawImportPv8MustSaveAndReopenEveryExactVariantIdentity() => RunSta(async () =>
    {
        EnsureTestApplication();
        using var files = new Sources();
        var repository = new StudioVersionRepository(files.File("catalog"));
        Guid targetId, activeId;
        Guid[] versionIds;
        string? identity;
        using (var vm = Workspace(files, repository))
        {
            await vm.ChooseTargetCommand.ExecuteAsync(null);
            await vm.ProjectThumbnailWork;
            var target = vm.ActiveTarget!;
            Assert.IsNotNull(target, vm.StatusText);
            identity = target.SourceHash;
            Assert.AreEqual(files.Hash.ToLowerInvariant(), identity, "New staged identities use canonical lowercase SHA256.");
            Assert.IsNotEmpty(target.EditVersions, "Staging must include pre-existing variants before PV8 is created.");
            var previousIds = target.EditVersions.Select(v => v.Id).ToArray();
            Assert.IsTrue(await vm.CreateLinearGraphVariantAsync(LinearGraphV8.Romm), vm.StatusText);
            await vm.RawLocalPreviewWork;
            Assert.IsFalse(vm.SceneExposureAvailable, "PV8 must not acquire an incompatible scene stage.");
            var frozenPv8 = JsonSerializer.Serialize(target.RawDefinition);
            vm.SceneExposureLocked = true;
            vm.SceneLocalExposureEv = -1;
            vm.BindSceneExposureMask();
            vm.ClearSceneExposureMask();
            Assert.AreEqual(frozenPv8, JsonSerializer.Serialize(target.RawDefinition));
            Assert.AreEqual(identity, target.SourceHash, "Presentation must not rewrite a bound identity.");
            Assert.IsTrue(previousIds.All(id => target.EditVersions.Any(v => v.Id == id)));
            Assert.IsTrue(target.EditVersions.All(v => v.SourceHash == identity));
            targetId = target.Id; activeId = target.ActiveEditVersionId!.Value;
            versionIds = target.EditVersions.Select(v => v.Id).ToArray();
            await vm.SaveSessionCommand.ExecuteAsync(null);
            Assert.IsTrue(System.IO.File.Exists(files.Session), vm.StatusText);
            Assert.AreEqual(Path.GetFullPath(files.Session), vm.SessionPath);
            var saved = await ColorStudioSessionStore.LoadAsync(files.Session);
            AssertIdentity(saved.Targets.Single(), targetId, activeId, versionIds, identity);
            await Drain(vm);
        }
        using (var reopened = Workspace(files, repository))
        {
            await reopened.LoadSessionAsync(files.Session);
            Assert.IsNotNull(reopened.ActiveTarget, reopened.StatusText);
            Assert.AreEqual(targetId, reopened.ActiveTarget.Id);
            Assert.AreEqual(activeId, reopened.ActiveTarget.ActiveEditVersionId);
            Assert.AreEqual(identity, reopened.ActiveTarget.SourceHash);
            CollectionAssert.AreEquivalent(versionIds, reopened.ActiveTarget.EditVersions.Select(v => v.Id).ToArray());
            Assert.AreEqual(LinearGraphV8.Version, reopened.ActiveTarget.EditVersions.Single(v => v.Id == activeId).ProcessingVersion);
            await Drain(reopened);
        }
        files.AssertOriginalUnchanged();
    });

    [TestMethod]
    public Task LegacyUppercaseSessionKeepsFrozenCustomerSnapshotAndRejectsDifferentDecoderSource() => RunSta(async () =>
    {
        EnsureTestApplication();
        using var files = new Sources();
        using (var seed = Workspace(files))
        {
            await seed.ChooseTargetCommand.ExecuteAsync(null);
            await seed.SaveSessionAsync(files.Session);
            await Drain(seed);
        }
        var document = await ColorStudioSessionStore.LoadAsync(files.Session);
        var source = document.Targets.Single();
        var versions = source.EditVersions!.Select(v => v with { SourceHash = files.Hash }).ToArray();
        var frozen = versions.Single(v => v.IsOriginal);
        var project = Guid.NewGuid();
        var binding = new StudioConfirmedVersionBinding(project, source.Id, frozen);
        var frozenJson = JsonSerializer.Serialize(binding);
        var uppercase = document with
        {
            WorkflowProjectId = project,
            ConfirmedCustomerAlbumId = Guid.NewGuid(),
            ConfirmedCustomerTargetIds = [source.Id],
            Targets = [source with { SourceHash = files.Hash, EditVersions = versions, ConfirmedCustomerVersion = binding }]
        };
        var legacy = files.File("uppercase.ptstudio.json");
        await ColorStudioSessionStore.SaveAsync(legacy, uppercase);

        using (var vm = Workspace(files))
        {
            await vm.LoadSessionAsync(legacy);
            var target = vm.ActiveTarget!;
            Assert.IsNotNull(target, vm.StatusText);
            Assert.AreEqual(files.Hash, target.SourceHash);
            Assert.IsTrue(await vm.CreateLinearGraphVariantAsync(LinearGraphV8.Romm), vm.StatusText);
            Assert.AreEqual(files.Hash, target.SourceHash, "Existing uppercase identity text is part of historical version contracts.");
            Assert.AreEqual(frozenJson, JsonSerializer.Serialize(target.ConfirmedCustomerVersion));
            var output = files.File("uppercase-edited.ptstudio.json");
            await vm.SaveSessionAsync(output);
            var saved = await ColorStudioSessionStore.LoadAsync(output);
            Assert.AreEqual(files.Hash, saved.Targets.Single().SourceHash);
            Assert.IsTrue(saved.Targets.Single().EditVersions!.All(v => v.SourceHash == files.Hash));
            Assert.AreEqual(frozenJson, JsonSerializer.Serialize(saved.Targets.Single().ConfirmedCustomerVersion));
            Assert.AreEqual(frozen.Id, saved.Targets.Single().EditVersions!.Single(v => v.IsOriginal).Id);
            await Drain(vm);
        }
        var wrongSourceFixture = files.File("uppercase-wrong-source.ptstudio.json");
        await ColorStudioSessionStore.SaveAsync(wrongSourceFixture, uppercase);
        using (var wrongSource = Workspace(files, linear: new Linear { WrongSource = true }))
        {
            await wrongSource.LoadSessionAsync(wrongSourceFixture);
            var target = wrongSource.ActiveTarget!;
            var originalIds = target.EditVersions.Select(v => v.Id).ToArray();
            var previous = target.ActiveEditVersionId;
            Assert.IsFalse(await wrongSource.CreateLinearGraphVariantAsync(LinearGraphV8.Romm), "Different decoded content cannot be accepted as a casing-only mismatch.");
            Assert.AreEqual(files.Hash, target.SourceHash);
            Assert.AreEqual(previous, target.ActiveEditVersionId);
            CollectionAssert.AreEquivalent(originalIds, target.EditVersions.Select(v => v.Id).ToArray());
            Assert.AreEqual(frozenJson, JsonSerializer.Serialize(target.ConfirmedCustomerVersion));
            await Drain(wrongSource);
        }

        files.AssertOriginalUnchanged();
    });

    [TestMethod]
    public Task StagedRawPv6FrozenInputAndVariantsMustSurviveSaveAndReopen() => RunSta(async () =>
    {
        EnsureTestApplication();
        using var files = new Sources();
        var repository = new StudioVersionRepository(files.File("catalog"));
        Guid activeId;
        string definitionJson;
        string? identity;
        Guid[] versionIds;
        using (var vm = Workspace(files, repository))
        {
            await vm.ChooseTargetCommand.ExecuteAsync(null);
            vm.InstantCameraAnimation = false;
            vm.InstantLayout = "LegacyFree";
            vm.InstantPaperFrame = false;
            vm.InstantImageEffectsDisabled = true;
            await vm.GenerateInstantFilmAsync(false);
            var target = vm.ActiveTarget!;
            Assert.AreEqual("LegacyRawEditsSrgbFloatV1", target.RawDefinition?.InputConfiguration, vm.StatusText);
            identity = target.SourceHash;
            Assert.AreEqual(files.Hash.ToLowerInvariant(), identity);
            activeId = target.ActiveEditVersionId!.Value;
            definitionJson = JsonSerializer.Serialize(target.RawDefinition);
            versionIds = target.EditVersions.Select(v => v.Id).ToArray();
            await vm.SaveSessionCommand.ExecuteAsync(null);
            Assert.IsTrue(System.IO.File.Exists(files.Session), vm.StatusText);
            var saved = await ColorStudioSessionStore.LoadAsync(files.Session);
            AssertIdentity(saved.Targets.Single(), target.Id, activeId, versionIds, identity);
            Assert.AreEqual(definitionJson, JsonSerializer.Serialize(saved.Targets.Single().RawDefinition));
            await Drain(vm);
        }
        using (var reopened = Workspace(files, repository))
        {
            await reopened.LoadSessionAsync(files.Session);
            var target = reopened.ActiveTarget!;
            Assert.IsNotNull(target, reopened.StatusText);
            Assert.AreEqual(activeId, target.ActiveEditVersionId);
            Assert.AreEqual(identity, target.SourceHash);
            Assert.AreEqual(definitionJson, JsonSerializer.Serialize(target.RawDefinition), "Frozen PV6 input is not reinterpreted during persistence.");
            CollectionAssert.AreEquivalent(versionIds, target.EditVersions.Select(v => v.Id).ToArray());
            Assert.IsTrue(target.EditVersions.All(v => v.SourceHash == identity));
            await Drain(reopened);
        }
        files.AssertOriginalUnchanged();
    });

    [TestMethod]
    public Task RejectedVersionIdentityReportsSaveFailureAndLeavesPreviousSessionIntact() => RunSta(async () =>
    {
        EnsureTestApplication();
        using var files = new Sources();
        using var vm = Workspace(files);
        await vm.ChooseTargetCommand.ExecuteAsync(null);
        await vm.SaveSessionCommand.ExecuteAsync(null);
        Assert.IsTrue(File.Exists(files.Session), vm.StatusText);
        var before = File.ReadAllBytes(files.Session);
        var target = vm.ActiveTarget!;
        var original = target.EditVersions.Single(v => v.IsOriginal);
        var index = target.EditVersions.IndexOf(original);
        target.EditVersions[index] = original with { SourceHash = new string('0', 64) };
        await vm.SaveSessionCommand.ExecuteAsync(null);
        StringAssert.Contains(vm.R53SaveStatus, "保存失败");
        StringAssert.Contains(vm.StatusText, "编辑版本身份无效");
        Assert.IsFalse(await vm.FlushR53BeforeCloseAsync());
        CollectionAssert.AreEqual(before, File.ReadAllBytes(files.Session));
        target.EditVersions[index] = original;
        await vm.SaveSessionCommand.ExecuteAsync(null);
        Assert.AreEqual("已保存", vm.R53SaveStatus);
        Assert.IsTrue(await vm.FlushR53BeforeCloseAsync());
        var saved = await ColorStudioSessionStore.LoadAsync(files.Session);
        Assert.AreEqual(original.SourceHash, saved.Targets.Single().EditVersions!.Single(v => v.IsOriginal).SourceHash);
        await Drain(vm);
        files.AssertOriginalUnchanged();
    });

    private static void AssertIdentity(ColorStudioSessionTarget saved, Guid targetId, Guid activeId, Guid[] versions, string? hash)
    {
        Assert.AreEqual(targetId, saved.Id);
        Assert.AreEqual(activeId, saved.ActiveEditVersionId);
        Assert.AreEqual(hash, saved.SourceHash);
        Assert.IsNotNull(saved.EditVersions);
        CollectionAssert.AreEquivalent(versions, saved.EditVersions.Select(v => v.Id).ToArray());
        Assert.IsTrue(saved.EditVersions.All(v => v.SourceHash == hash));
    }

    private static ReferenceColorWorkspaceViewModel Workspace(Sources files, StudioVersionRepository? repository = null, Linear? linear = null) =>
        new(new Dialogs(files), rawDecoder: new Legacy(), versionRepository: repository, professionalRawDecoder: linear ?? new Linear());

    private static async Task Drain(ReferenceColorWorkspaceViewModel vm)
    {
        vm.PauseProjectThumbnails();
        await vm.ProjectThumbnailWork;
        await vm.NeighborPreparation;
        await vm.FlushThumbnailsAsync();
        await vm.AnalysisWork;
        await vm.RawLocalPreviewWork;
        await vm.LayerThumbnailWork;
        await vm.RawBaseWarmWork;
    }

    private sealed class Legacy : IRawDecoder
    {
        public RawDecoderCapability GetCapability() => new(true, "RC82 staged identity synthetic", "1", [".ARW"], [".ARW"]);
        public Task<RawDecodedImage> DecodeAsync(string path, RawToJpegOptions options, CancellationToken token = default) =>
            Task.FromResult(RawDecodedImage.FromRgb48(8, 8, 48,
                Enumerable.Range(0, 8 * 8 * 3).Select(i => (ushort)(8000 + i * 17)).ToArray(), new("RC82", "Synthetic", null, 1, "sRGB")));
    }

    private sealed class Linear : IProfessionalRawDecoder
    {
        public bool WrongSource { get; init; }
        public async Task<ProfessionalRawMaster> DecodeAsync(string path, ProfessionalRawDefinition definition, CancellationToken token = default) =>
            new(new HighBitDepthImageBuffer(60, 40,
                Enumerable.Range(0, 60 * 40 * 3).Select(i => .05f + (i % 97) * .006f).ToArray(), "16", ProfessionalRawPipeline.WorkingSpace),
                new("synthetic", "test", "test", WrongSource ? new string('0', 64) : Convert.ToHexString(SHA256.HashData(await System.IO.File.ReadAllBytesAsync(path, token))),
                    definition.DecodeKey, [1, 1, 1, 1], [1, 1, 1, 1], [1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0], 65535));
    }

    private sealed class Sources : IDisposable
    {
        public string Root { get; } = Path.Combine(Path.GetTempPath(), "rc82-staged-save-" + Guid.NewGuid().ToString("N"));
        public string Raw => File("camera.ARW");
        public string Session => File("staged.ptstudio.json");
        public string Hash { get; }
        public Sources()
        {
            Directory.CreateDirectory(Root);
            System.IO.File.WriteAllBytes(Raw, [1, 2, 3, 4, 5, 6, 7, 8]);
            Hash = Convert.ToHexString(SHA256.HashData(System.IO.File.ReadAllBytes(Raw)));
        }
        public string File(string name) => Path.Combine(Root, name);
        public void AssertOriginalUnchanged() => Assert.AreEqual(Hash, Convert.ToHexString(SHA256.HashData(System.IO.File.ReadAllBytes(Raw))));
        public void Dispose() => Directory.Delete(Root, true);
    }

    private sealed class Dialogs(Sources files) : IDialogService
    {
        public string? ChooseFolder(string title, string? initialDirectory = null) => files.Root;
        public IReadOnlyList<string> ChooseFiles(string title, string filter, bool multiselect = true) => [files.Raw];
        public string? ChooseSaveFile(string title, string filter, string defaultExtension, string? suggestedFileName = null) => files.Session;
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
