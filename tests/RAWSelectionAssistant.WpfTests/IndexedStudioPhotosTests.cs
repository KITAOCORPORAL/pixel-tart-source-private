using System.IO;
using RAWSelectionAssistant.Core.Models;
using RAWSelectionAssistant.ViewModels;

namespace RAWSelectionAssistant.WpfTests;

[TestClass]
public sealed class IndexedStudioPhotosTests
{
    [TestMethod]
    public void ProjectHandoffKeepsBothSameNamedRawPathsAndExistingJpegsInIndexOrder()
    {
        using var temp = new TemporaryDirectory();
        var source = Path.Combine(temp.DirectoryPath, "shoot");
        var a = temp.Add("shoot/A/FRAME.ARW");
        var b = temp.Add("shoot/B/FRAME.arw");
        var jpeg = temp.Add("shoot/preview.JpEg");
        var sidecar = temp.Add("shoot/B/FRAME.xmp");
        var otherProject = temp.Add("shoot-other/FRAME.ARW");
        var offline = Path.Combine(source, "missing.arw");
        var paths = new[] { b, sidecar, otherProject, jpeg, a, b, offline };
        var index = MediaIndexSnapshot.Create(paths.Select(path => new MediaFileRecord { FullPath = path }));

        CollectionAssert.AreEqual(new[] { b, jpeg, a }, MainViewModel.IndexedStudioPhotos(index, [source]));
    }

    private sealed class TemporaryDirectory : IDisposable
    {
        public string DirectoryPath { get; } = Directory.CreateTempSubdirectory().FullName;

        public string Add(string relative)
        {
            var path = Path.GetFullPath(Path.Combine(DirectoryPath, relative));
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, []);
            return path;
        }

        public void Dispose() => Directory.Delete(DirectoryPath, true);
    }
}
