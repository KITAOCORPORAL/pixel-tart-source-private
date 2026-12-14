using System.Security.Cryptography;
using RAWSelectionAssistant.Core.Models;
using RAWSelectionAssistant.Core.Services.AssetLibrary;

namespace RAWSelectionAssistant.Tests;

[TestClass]
public sealed class AssetLibraryMetadataReuseTests
{
    [TestMethod]
    public async Task ReimportVerifiesDigestOnDemandAndInvalidatesDimensionsAfterSameLengthReplacement()
    {
        using var temp = new TempDirectory();
        // Minimal TIFF IFD with width and height, deliberately equal-sized across revisions.
        static byte[] Frame(byte width) => [0x49, 0x49, 42, 0, 8, 0, 0, 0, 2, 0,
            0, 1, 4, 0, 1, 0, 0, 0, width, 0, 0, 0,
            1, 1, 4, 0, 1, 0, 0, 0, 40, 0, 0, 0, 0, 0, 0, 0];
        var path = temp.CreateFile("capture.tif", Frame(80));
        var time = File.GetLastWriteTimeUtc(path);
        await using var library = new SqliteAssetLibraryRepository(temp.Combine("library.db"));
        async Task<AssetItem> ReadAfterImport(bool hash)
        {
            var import = await library.ImportAsync([new AssetImportRequest(path, ComputeContentHash: hash)]);
            Assert.IsFalse(import.Cancelled);
            return (await library.QueryAsync(new AssetLibraryQuery(PageSize: 10))).Items.Single();
        }
        var first = await ReadAfterImport(false);
        Assert.AreEqual(80, first.Width);
        Assert.AreEqual(40, first.Height);
        var again = await ReadAfterImport(true);
        Assert.AreEqual(first.AssetId, again.AssetId);
        Assert.AreEqual(first.Width, again.Width);
        Assert.IsTrue(string.Equals(Convert.ToHexString(SHA256.HashData(Frame(80))), again.ContentHash, StringComparison.OrdinalIgnoreCase));
        var replacement = temp.CreateFile("new.tif", Frame(90));
        File.SetLastWriteTimeUtc(replacement, time);
        File.Move(replacement, path, true);
        var latest = await ReadAfterImport(true);
        Assert.AreEqual(first.AssetId, latest.AssetId);
        Assert.AreEqual(90, latest.Width);
        Assert.AreEqual(40, latest.Height);
        Assert.IsTrue(string.Equals(Convert.ToHexString(SHA256.HashData(Frame(90))), latest.ContentHash, StringComparison.OrdinalIgnoreCase));
        CollectionAssert.AreEqual(Frame(90), await File.ReadAllBytesAsync(path));
    }
}
