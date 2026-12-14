using RAWSelectionAssistant.Core.Models;
using RAWSelectionAssistant.Core.Services;
using RAWSelectionAssistant.Core.Services.AssetLibrary;

namespace RAWSelectionAssistant.Tests;

[TestClass]
public sealed class AssetLibraryXmpTests
{
    [TestMethod]
    [DataRow(0)]
    [DataRow(4)]
    [DataRow(8)]
    public async Task EmptyOrAllNulXmp_ReportsMetadataFailureAndKeepsImportBatchIntact(int count)
    {
        using var temp = new TempDirectory();
        // Little-endian TIFF, one BYTE entry for tag 700. Up to four bytes are inline.
        byte[] bytes = [0x49, 0x49, 42, 0, 8, 0, 0, 0, 1, 0, 0xbc, 2, 1, 0, (byte)count, 0, 0, 0,
            (byte)(count > 4 ? 26 : 0), 0, 0, 0, 0, 0, 0, 0, .. new byte[count > 4 ? count : 0]];
        var path = temp.CreateFile("empty-xmp.dng", bytes);
        var next = temp.CreateFile("next.jpg", [1, 2, 3]);
        var metadata = new JpegMetadataService().Read(path);
        Assert.IsFalse(string.IsNullOrWhiteSpace(metadata.MetadataReadError));
        Assert.AreEqual((long)bytes.Length, metadata.FileSizeBytes);
        Assert.IsNull(metadata.PixelWidth);
        var library = await new AssetLibraryContainerService().CreateAsync(temp.Combine("test.ptlibrary"), "test");
        await using var repository = new SqliteAssetLibraryRepository(new AssetLibraryDatabase(library.DatabasePath));
        await repository.InitializeAsync();
        await repository.ImportAsync([new AssetImportRequest(path, ComputeContentHash: true), new AssetImportRequest(next)]);
        var page = await repository.QueryAsync(new AssetLibraryQuery(PageSize: 10));
        Assert.AreEqual(2, page.TotalCount);
        var item = page.Items.Single(row => row.SourcePath == path);
        Assert.IsTrue(string.Equals(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes)), item.ContentHash, StringComparison.OrdinalIgnoreCase));
        CollectionAssert.AreEqual(bytes, await File.ReadAllBytesAsync(path));
    }
}
