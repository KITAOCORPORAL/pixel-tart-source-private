using RAWSelectionAssistant.Core.Services.Projects;
using RAWSelectionAssistant.Core.Utilities;
namespace RAWSelectionAssistant.Tests;

[TestClass, DoNotParallelize]
public sealed class Rc8PhotographyFoldersTests
{
    [TestMethod]
    public void TemplateValidatesEverySegmentBeforeWritingAndNeverReplacesFiles()
    {
        var root = Directory.CreateTempSubdirectory("rc8-folders-");
        try
        {
            var existing = Path.Combine(root.FullName, "原片");
            File.WriteAllText(existing, "keep");
            foreach (var bad in new[] {"../outside", "a/../b", "X:/root", "/share", "a//b", "a/.", "LPT3.txt", "NUL", " a", "a.", "a|b", "x:y", "AUX /child"})
                Assert.Throws<ArgumentException>(() => PhotographyFolders.CreateChildren(root.FullName, ["before", bad]));
            Assert.Throws<ArgumentException>(() => PhotographyFolders.ValidateTemplate(["A/b", @"a\B"]));
            Assert.Throws<IOException>(() => PhotographyFolders.CreateChildren(root.FullName, ["before", "原片/child"]));
            Assert.IsFalse(Directory.Exists(Path.Combine(root.FullName,"before")));
            Assert.Throws<DirectoryNotFoundException>(() => PhotographyFolders.Existing(Path.Combine(root.FullName, "offline")));
            PhotographyFolders.CreateChildren(root.FullName, []);
            for (int i=0; i<2; ++i) PhotographyFolders.CreateChildren(root.FullName, ["造型 01/外景", "造型 02", "造型 01"]);
            Assert.IsTrue(Directory.Exists(Path.Combine(root.FullName,"造型 01", "外景")));
            Assert.AreEqual("keep", File.ReadAllText(existing));
        }
        finally { root.Delete(true); }
    }

    [TestMethod]
    public void TwoProjectIdsRoundTripIndependentlyAndOfflineRootsAreNeverRecreated()
    {
        var isolated = Environment.GetEnvironmentVariable("PIXEL_TART_ISOLATED_RUNTIME_ROOT");
        if (Environment.GetEnvironmentVariable("PIXEL_TART_ISOLATED_RUNTIME") != "1" || string.IsNullOrEmpty(isolated) || !Path.GetFullPath(isolated).Equals(AppDataPaths.Root, StringComparison.OrdinalIgnoreCase))
            Assert.Inconclusive("此测试只在显式隔离运行目录执行。");
        var root = Directory.CreateTempSubdirectory("rc8-project-");
        var a = Guid.NewGuid(); var b = Guid.NewGuid();
        try
        {
            var other = root.CreateSubdirectory("B").FullName;
            PhotographyFolders.SetProjectRoot(a, root.FullName);
            PhotographyFolders.SetProjectRoot(b, other);
            PhotographyFolders.Remember(other); PhotographyFolders.Remember(other);
            Assert.AreEqual(1, PhotographyFolders.Load().Recent.Count(p=>p==other));
            Directory.Delete(other);
            Assert.AreEqual(root.FullName, PhotographyFolders.ProjectRoot(a));
            Assert.AreEqual(other, PhotographyFolders.ProjectRoot(b));
            Assert.IsFalse(Directory.Exists(other));
            Assert.Throws<ArgumentException>(()=>PhotographyFolders.SetProjectRoot(Guid.Empty, root.FullName));
        }
        finally { root.Delete(true); }
    }
}
