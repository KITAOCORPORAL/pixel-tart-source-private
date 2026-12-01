using System.IO;
using RAWSelectionAssistant.Core.Models;
using RAWSelectionAssistant.Core.Services.AssetLibrary;
using RAWSelectionAssistant.Core.Services.Projects;
using RAWSelectionAssistant.Services;
using RAWSelectionAssistant.ViewModels;
using static RAWSelectionAssistant.WpfTests.RuntimeCorrectionWpfTests;

namespace RAWSelectionAssistant.WpfTests;

[TestClass, DoNotParallelize]
public sealed class DarkroomLibraryIdentityTests
{
    private static ColorStudioToolParameter Exposure => ColorStudioToolCatalog.GetParameters(ColorStudioNodeType.BasicTone).Single(p => p.Key == "exposure");

    [TestMethod]
    public Task AttachLibraryIdentityPreservesAllPathEditsAndDeleteUndoOnPortableReopen() => WithLibrary(async f =>
    {
        using var vm = f.Workspace();
        await vm.LoadTargetAsync(f.Image);
        var target = vm.ActiveTarget!;
        Assert.IsNull(target.AssetId);
        var original = vm.R53Variants.Single(v => v.IsOriginal).Id;
        var first = target.ActiveEditVersionId!.Value;
        vm.Editor.SetToolParameter(Exposure, .3);
        vm.R53VariantRating = 2;
        await vm.CreateR53VariantAsync(false);
        var deleted = target.ActiveEditVersionId!.Value;
        vm.Editor.SetToolParameter(Exposure, .8);
        vm.R53VariantRating = 4;
        await vm.DeleteR53VariantAsync();
        await vm.CreateR53VariantAsync(true);
        var current = target.ActiveEditVersionId!.Value;
        vm.Editor.SetToolParameter(Exposure, .5);
        vm.R53VariantRating = 3;
        await vm.SaveEditVersionsAsync();
        var before = await f.Versions.LoadAsync(f.ExternalKey);
        vm.Editor.SetToolParameter(Exposure, .65);

        Assert.IsTrue(await vm.LoadTargetAsync(f.Image, f.Asset, f.Library, f.Hash), vm.StatusText);
        Assert.AreSame(target, vm.ActiveTarget);
        Assert.AreEqual(current, target.ActiveEditVersionId);
        Assert.AreEqual(.65, vm.Editor.ToolValue(Exposure));
        Assert.IsTrue(target.EditVersions.Single(v => v.Id == deleted).Archived);
        AssertBound(target);
        await vm.UndoR53VariantDeleteAsync();
        Assert.AreEqual(deleted, target.ActiveEditVersionId);
        Assert.AreEqual(.8, vm.Editor.ToolValue(Exposure));
        Assert.AreEqual(4, vm.R53VariantRating);
        AssertBound(target);
        await vm.SaveEditVersionsAsync();
        await vm.SaveSessionAsync(f.Session);

        using var reopened = f.Workspace();
        await reopened.LoadSessionAsync(f.Session);
        var restored = reopened.ActiveTarget!;
        AssertBound(restored);
        Assert.AreEqual(deleted, restored.ActiveEditVersionId);
        Assert.IsFalse(restored.EditVersions.Single(v => v.Id == deleted).Archived);
        Assert.IsTrue(restored.EditVersions.Single(v => v.Id == original).IsOriginal);
        foreach (var (id, exposure, rating) in new[] { (first, .3, 2), (current, .65, 3), (deleted, .8, 4) })
        {
            await reopened.SwitchEditVersionAsync(id);
            Assert.AreEqual(exposure, reopened.Editor.ToolValue(Exposure));
            Assert.AreEqual(rating, reopened.R53VariantRating);
        }
        var after = await f.Versions.LoadAsync(f.ExternalKey);
        Assert.AreEqual(before.Revision, after.Revision);
        Assert.IsTrue(StudioVersionRepository.SameContent(before, after.Versions, after.SelectedId));

        void AssertBound(ReferenceTargetItem item)
        {
            CollectionAssert.AreEquivalent(new[] { original, first, deleted, current }, item.EditVersions.Select(v => v.Id).ToArray());
            foreach (var v in item.EditVersions)
            {
                Assert.AreEqual(f.Library, v.LibraryId);
                Assert.AreEqual(f.Asset, v.AssetId);
                Assert.IsTrue(string.Equals(f.Hash, v.SourceHash, StringComparison.OrdinalIgnoreCase));
            }
        }
    });

    [TestMethod]
    public Task OccupiedLibraryCatalogLeavesPathWorkspaceEditableAndBothCatalogsIntact() => WithLibrary(async f =>
    {
        using (var libraryWorkspace = f.Workspace())
        {
            await libraryWorkspace.LoadTargetAsync(f.Image, f.Asset, f.Library, f.Hash);
            libraryWorkspace.Editor.SetToolParameter(Exposure, .9);
            await libraryWorkspace.SaveEditVersionsAsync();
        }
        var key = StudioVersionRepository.Identity(f.Library, f.Asset, f.Hash);
        var before = await f.Versions.LoadAsync(key);
        Assert.IsNotEmpty(before.Versions);
        using var vm = f.Workspace();
        await vm.LoadTargetAsync(f.Image);
        vm.Editor.SetToolParameter(Exposure, .4);
        await vm.SaveEditVersionsAsync();
        var pathBefore = await f.Versions.LoadAsync(f.ExternalKey);
        var target = vm.ActiveTarget!;
        var selected = target.ActiveEditVersionId;
        Assert.IsFalse(await vm.LoadTargetAsync(f.Image, f.Asset, f.Library, f.Hash));
        StringAssert.Contains(vm.StatusText, "该素材已有独立的编辑版本");
        Assert.AreSame(target, vm.ActiveTarget);
        Assert.IsNull(target.LibraryId);
        Assert.IsNull(target.AssetId);
        Assert.AreEqual(selected, target.ActiveEditVersionId);
        Assert.AreEqual(.4, vm.Editor.ToolValue(Exposure));
        Assert.IsTrue(target.EditVersions.All(v => v.LibraryId is null && v.AssetId is null));
        await vm.SaveSessionAsync(f.Session);
        using var reopened = f.Workspace();
        await reopened.LoadSessionAsync(f.Session);
        Assert.AreEqual(selected, reopened.ActiveTarget!.ActiveEditVersionId);
        Assert.AreEqual(.4, reopened.Editor.ToolValue(Exposure));
        var after = await f.Versions.LoadAsync(key);
        var pathAfter = await f.Versions.LoadAsync(f.ExternalKey);
        Assert.AreEqual(before.Revision, after.Revision);
        Assert.IsTrue(StudioVersionRepository.SameContent(before, after.Versions, after.SelectedId));
        Assert.AreEqual(pathBefore.Revision, pathAfter.Revision);
        Assert.IsTrue(StudioVersionRepository.SameContent(pathBefore, pathAfter.Versions, pathAfter.SelectedId));
    });

    [TestMethod]
    [DataRow("direct-reopen")]
    [DataRow("save-while-inactive")]
    [DataRow("legacy-missing-revision")]
    public Task InactiveSameNameAssetCannotOverwriteAnotherWorkspacesSharedVersion(string scenario) => WithLibrary(async f =>
    {
        var sibling = Directory.CreateDirectory(Path.Combine(f.Root, "B"));
        var pathB = Path.Combine(sibling.FullName, Path.GetFileName(f.Image));
        await File.WriteAllBytesAsync(pathB, PlanningRichFlowFixture.ReferencePng(2));
        await using var library = new SqliteAssetLibraryRepository(f.Database);
        var assetB = (await library.ImportWithIdentitiesAsync([new(pathB, ComputeContentHash: true)])).Items.Single();
        Assert.AreNotEqual(f.Asset, assetB.AssetId);
        Assert.AreNotEqual(f.Hash, assetB.ContentHash);
        var keyB = StudioVersionRepository.Identity(f.Library, assetB.AssetId, assetB.ContentHash!);

        using (var seed = f.Workspace())
        {
            Assert.IsTrue(await seed.LoadTargetAsync(f.Image, f.Asset, f.Library, f.Hash));
            Assert.IsTrue(await seed.LoadTargetAsync(pathB, assetB.AssetId, f.Library, assetB.ContentHash));
            Rename(seed, "B before external change");
            Assert.IsTrue(await seed.LoadTargetAsync(f.Image, f.Asset, f.Library, f.Hash));
            await seed.SaveEditVersionsAsync();
            await seed.SaveSessionAsync(f.Session);
        }

        var original = await ColorStudioSessionStore.LoadAsync(f.Session);
        var storedB = original.Targets.Single(t => t.AssetId == assetB.AssetId);
        var earlierB = await f.Versions.LoadAsync(keyB);
        Assert.IsTrue(earlierB.Revision > 0);
        Assert.AreEqual(earlierB.Revision, storedB.CatalogRevision);
        var selectedB = earlierB.SelectedId;
        Assert.AreEqual("B before external change", earlierB.Versions.Single(v => v.Id == selectedB).Name);

        var path = f.Session;
        if (scenario == "legacy-missing-revision")
        {
            path = Path.Combine(f.Root, "legacy.ptstudio.json");
            await ColorStudioSessionStore.SaveAsync(path, original with
            {
                Targets = original.Targets.Select(t => t.AssetId == assetB.AssetId ? t with { CatalogRevision = null } : t).ToArray()
            });
        }

        StudioVersionCatalog externalB;
        using (var first = f.Workspace())
        {
            await first.LoadSessionAsync(path);
            Assert.AreEqual(f.Asset, first.ActiveTarget!.AssetId);
            Assert.IsNull(first.Targets.Single(t => t.AssetId == assetB.AssetId).VersionCatalog);

            using (var other = f.Workspace())
            {
                Assert.IsTrue(await other.LoadTargetAsync(pathB, assetB.AssetId, f.Library, assetB.ContentHash));
                Rename(other, "B saved by the other workspace");
                other.Editor.SetToolParameter(Exposure, .85);
                await other.SaveEditVersionsAsync();
            }
            externalB = await f.Versions.LoadAsync(keyB);
            Assert.IsTrue(externalB.Revision > earlierB.Revision);
            Assert.AreEqual(selectedB, externalB.SelectedId);
            Assert.AreEqual("B saved by the other workspace", externalB.Versions.Single(v => v.Id == selectedB).Name);

            if (scenario == "save-while-inactive") await first.SaveSessionAsync(path);
            AssertSharedB(await f.Versions.LoadAsync(keyB), externalB);
        }

        using var reopened = f.Workspace();
        await reopened.LoadSessionAsync(path);
        Assert.AreEqual(f.Asset, reopened.ActiveTarget!.AssetId);
        var inactiveB = reopened.Targets.Single(t => t.AssetId == assetB.AssetId);
        Assert.AreEqual(storedB.Id, inactiveB.Id);
        Assert.IsNull(inactiveB.VersionCatalog);
        Assert.AreEqual("B before external change", inactiveB.EditVersions.Single(v => v.Id == selectedB).Name);
        AssertSharedB(await f.Versions.LoadAsync(keyB), externalB);

        StudioVersionConflict? conflict = null;
        reopened.ResolveVersionConflict = pending =>
        {
            Assert.IsNull(conflict, "Only B should require conflict resolution.");
            conflict = pending;
            return Task.FromResult("Cancel");
        };
        await reopened.SaveEditVersionsCommand.ExecuteAsync(null);
        var after = await f.Versions.LoadAsync(keyB);
        AssertSharedB(after, externalB);
        Assert.IsNotNull(conflict, "Saving shared versions must report B's stale embedded edit.");
        Assert.AreEqual(keyB, conflict.Repository.Identity);
        Assert.AreEqual(externalB.Revision, conflict.Repository.Revision);
        StringAssert.Contains(reopened.StatusText, "版本保存未完成");
        Assert.AreEqual("B before external change", inactiveB.EditVersions.Single(v => v.Id == selectedB).Name);
        Assert.HasCount(1, Directory.EnumerateFiles(Path.Combine(f.Root, "versions"), "*.recovery-*.json"));
        if (scenario == "save-while-inactive")
        {
            var saved = await ColorStudioSessionStore.LoadAsync(path);
            Assert.AreEqual(earlierB.Revision, saved.Targets.Single(t => t.AssetId == assetB.AssetId).CatalogRevision);
        }

        static void Rename(ReferenceColorWorkspaceViewModel workspace, string name)
        {
            workspace.EditVersionName = name;
            workspace.RenameEditVersionCommand.Execute(null);
        }

        static void AssertSharedB(StudioVersionCatalog actual, StudioVersionCatalog expected)
        {
            Assert.IsTrue(StudioVersionRepository.SameContent(expected, actual.Versions, actual.SelectedId),
                $"B's shared edit was replaced: '{actual.Versions.Single(v => v.Id == actual.SelectedId).Name}'.");
            Assert.AreEqual(expected.Revision, actual.Revision, "These actions must not write B's shared catalog.");
        }
    });

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public Task KeepingLocalRestoresTheSelectedEditEvenWhenItIsNotTheLastVariant(bool multipleLocalDifferences) => WithLibrary(async f =>
    {
        Guid selected;
        StudioEditVersion? additional = null;
        using (var seed = f.Workspace())
        {
            Assert.IsTrue(await seed.LoadTargetAsync(f.Image, f.Asset, f.Library, f.Hash));
            selected = seed.ActiveTarget!.ActiveEditVersionId!.Value;
            await seed.SaveEditVersionsAsync();
            if (multipleLocalDifferences)
            {
                seed.Editor.SetToolParameter(Exposure, .65);
                seed.R53VariantRating = 4;
                await seed.CreateR53VariantAsync(false);
                additional = seed.ActiveTarget.EditVersions.Single(v => v.Id == seed.ActiveTarget.ActiveEditVersionId);
                await seed.SwitchEditVersionAsync(selected);
            }
            await seed.SaveSessionAsync(f.Session);
        }

        var key = StudioVersionRepository.Identity(f.Library, f.Asset, f.Hash);
        using (var other = f.Workspace())
        {
            Assert.IsTrue(await other.LoadTargetAsync(f.Image, f.Asset, f.Library, f.Hash));
            await other.CreateR53VariantAsync(false);
            await other.SaveEditVersionsAsync();
        }
        var sharedBefore = await f.Versions.LoadAsync(key);
        Assert.AreNotEqual(selected, sharedBefore.SelectedId);
        Assert.HasCount(3, sharedBefore.Versions);

        using var vm = f.Workspace();
        await vm.LoadSessionAsync(f.Session);
        StudioVersionConflict? conflict = null;
        vm.ResolveVersionConflict = pending =>
        {
            conflict = pending;
            return Task.FromResult("KeepLocal");
        };
        await vm.SaveEditVersionsAsync();
        Assert.IsNotNull(conflict);
        Assert.AreEqual(selected, conflict.LocalSelected);
        var saved = await f.Versions.LoadAsync(key);
        Assert.IsTrue(StudioVersionRepository.SameContent(sharedBefore, saved.Versions.Take(3).ToArray(), sharedBefore.SelectedId));

        var expected = selected;
        if (multipleLocalDifferences)
        {
            Assert.HasCount(5, saved.Versions);
            Assert.IsTrue(saved.Versions.Any(v => v.OriginIdentity == key && v.OriginVersionId == additional!.Id));
            var copy = saved.Versions.Single(v => v.OriginIdentity == key && v.OriginVersionId == selected);
            Assert.AreEqual(4, copy.Rating);
            Assert.AreEqual(.65, vm.Editor.ToolValue(Exposure));
            expected = copy.Id;
        }
        else
        {
            Assert.IsTrue(StudioVersionRepository.SameContent(sharedBefore, conflict.Local.Append(sharedBefore.Versions[^1]).ToArray(), sharedBefore.SelectedId),
                "Both local variants must already exist unchanged in the shared catalog.");
            Assert.HasCount(3, saved.Versions, "An exact match should not create a duplicate.");
        }
        Assert.AreEqual(expected, saved.SelectedId);
        Assert.AreEqual(expected, vm.ActiveTarget!.ActiveEditVersionId);
        Assert.IsTrue(await vm.FlushR53BeforeCloseAsync());

        using var reopened = f.Workspace();
        await reopened.LoadSessionAsync(f.Session);
        Assert.AreEqual(expected, reopened.ActiveTarget!.ActiveEditVersionId);
        Assert.AreEqual(expected, (await ColorStudioSessionStore.LoadAsync(f.Session)).Targets.Single().ActiveEditVersionId);
    });

    private sealed record Fixture(string Root, string Image, string Database, Guid Library, Guid Asset, string Hash, StudioVersionRepository Versions)
    {
        public string Session => Path.Combine(Root, "edits.ptstudio.json");
        public string ExternalKey => StudioVersionRepository.Identity(null, null, Hash);
        public ReferenceColorWorkspaceViewModel Workspace() => new(new Dialogs(),
            assetRepositoryFactory: () => new SqliteAssetLibraryRepository(Database), versionRepository: Versions);
    }

    private static Task WithLibrary(Func<Fixture, Task> test) => RunSta(async () =>
    {
        EnsureTestApplication();
        var root = Directory.CreateTempSubdirectory("darkroom-library-").FullName;
        try
        {
            var library = await new AssetLibraryContainerService().CreateAsync(Path.Combine(root, "test.ptlibrary"), "Test");
            var image = Path.Combine(root, "source.png");
            await File.WriteAllBytesAsync(image, PlanningRichFlowFixture.ReferencePng(1));
            await using var repo = new SqliteAssetLibraryRepository(library.DatabasePath);
            var asset = (await repo.ImportWithIdentitiesAsync([new(image, ComputeContentHash: true)])).Items.Single();
            await test(new(root, image, library.DatabasePath, library.LibraryId, asset.AssetId, asset.ContentHash!,
                new StudioVersionRepository(Path.Combine(root, "versions"))));
        }
        finally { Directory.Delete(root, true); }
    });

    private sealed class Dialogs : IDialogService
    {
        public IReadOnlyList<string> ChooseFiles(string t, string f, bool m) => [];
        public string? ChooseFolder(string t, string? p = null) => null;
        public string? ChooseSaveFile(string t, string f, string e, string? n = null) => null;
        public bool Confirm(string m, string t) => true;
        public void ShowInfo(string m) { }
        public void ShowError(string m) => Assert.Fail(m);
        public IReadOnlyList<string>? ManageQuickTools(IReadOnlyList<string> x) => x;
        public HelpAction ShowHelp() => HelpAction.None;
        public void ShowFeedback() { }
        public RawFileEntry? ChooseRawCandidate(IReadOnlyList<RawFileEntry> x) => null;
        public bool ShowMediaDetails(MediaSelectionItem i, bool b) => false;
        public void RevealFile(string p) { }
    }
}
