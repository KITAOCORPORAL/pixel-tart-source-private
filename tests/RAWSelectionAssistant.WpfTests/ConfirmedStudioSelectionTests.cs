using System.IO;
using System.Text.Json;
using RAWSelectionAssistant.Core.Models;
using RAWSelectionAssistant.Core.Services.Projects;
using RAWSelectionAssistant.ViewModels;

namespace RAWSelectionAssistant.WpfTests;

[TestClass]
public sealed class ConfirmedStudioSelectionTests
{
    private sealed class TestDirectory : IDisposable
    {
        private readonly DirectoryInfo root = Directory.CreateTempSubdirectory("selection-identity-");
        public string Combine(params string[] parts) => Path.Combine([root.FullName, .. parts]);
        public void Dispose() => root.Delete(true);
    }

    [TestMethod]
    public void OnlyTheConfirmedOriginalIsSelectedAcrossSameNamedCameraFolders()
    {
        using var temp = new TestDirectory();
        var prepared = temp.Combine("Prepared", "batch", "FRAME.png");
        Directory.CreateDirectory(Path.GetDirectoryName(prepared)!);
        var first = new ReferenceTargetItem(temp.Combine("camera-a", "FRAME.jpg")) { SourceHash = new string('a', 64), IsSelected = true };
        var second = new ReferenceTargetItem(temp.Combine("camera-b", "FRAME.jpg")) { SourceHash = new string('b', 64) };
        var version = Guid.NewGuid();
        second.EditVersions.Add(new(version, "main", default, null, null, second.SourceHash, null, null, null, default, default));
        var receipt = new StudioExportReceipt(Guid.NewGuid(), null, null, second.SourceHash, version, 1, "", prepared, "", default);
        File.WriteAllText(prepared + ".kitao-export.json", JsonSerializer.Serialize(receipt));
        var asset = new SelectionAsset(Guid.NewGuid(), Guid.NewGuid(), "FRAME.png", prepared, null, default, 0, false, default, default);

        MainViewModel.ApplyStudioSelection([first, second], [asset], temp.Combine("Prepared"));
        Assert.IsFalse(first.IsSelected, "The unconfirmed same-name target was selected");
        Assert.IsTrue(second.IsSelected);

        first.SourceHash = second.SourceHash;
        first.EditVersions.Add(second.EditVersions.Single());
        File.WriteAllText(prepared + ".kitao-export.json", JsonSerializer.Serialize(receipt with { StudioTargetId = second.Id }));
        MainViewModel.ApplyStudioSelection([first, second], [asset], temp.Combine("Prepared"));
        Assert.IsFalse(first.IsSelected, "Identical copies must still honor the published target ID");
        Assert.IsTrue(second.IsSelected);

        File.Delete(prepared + ".kitao-export.json");
        Assert.ThrowsExactly<InvalidOperationException>(() => MainViewModel.ApplyStudioSelection([first, second], [asset], temp.Combine("Prepared")));
        Assert.IsFalse(first.IsSelected);
        Assert.IsTrue(second.IsSelected, "An ambiguous legacy result changed the previous selection");
    }

    [TestMethod]
    public void DistinctNamesStillSelectOnlyBAndDirectImportsUseTheExactSource()
    {
        using var temp = new TestDirectory();
        var first = new ReferenceTargetItem(temp.Combine("a", "A.jpg")) { IsSelected = true };
        var second = new ReferenceTargetItem(temp.Combine("b", "B.jpg"));
        var root = temp.Combine("Prepared");
        var asset = new SelectionAsset(Guid.NewGuid(), Guid.NewGuid(), "B.png", Path.Combine(root, "batch", "B.png"), null, default, 0, false, default, default);
        MainViewModel.ApplyStudioSelection([first, second], [asset], root);
        Assert.IsFalse(first.IsSelected);
        Assert.IsTrue(second.IsSelected);
        var duplicate = new ReferenceTargetItem(temp.Combine("other", "B.jpg"));
        var direct = asset with { OriginalFileName = "B.jpg", LocalSourcePath = duplicate.Path };
        MainViewModel.ApplyStudioSelection([first, second, duplicate], [direct], root);
        Assert.IsFalse(second.IsSelected);
        Assert.IsTrue(duplicate.IsSelected);
        var missing = direct with { OriginalFileName = "out-of-batch.jpg", LocalSourcePath = temp.Combine("missing", "out-of-batch.jpg") };
        Assert.ThrowsExactly<InvalidOperationException>(() => MainViewModel.ApplyStudioSelection([first, second, duplicate], [direct, missing], root));
        Assert.IsTrue(duplicate.IsSelected);
    }
}
