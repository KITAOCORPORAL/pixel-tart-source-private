using RAWSelectionAssistant.Core.Models;
using RAWSelectionAssistant.Core.Services;

namespace RAWSelectionAssistant.Tests;

[TestClass]
public sealed class MediaIndexMetadataCacheTests
{
    private sealed class CountingReader : IJpegMetadataService
    {
        public int Reads { get; private set; }
        public JpegQualityInfo Read(string path)
        {
            Reads++;
            var bytes = File.ReadAllBytes(path);
            return new() { PixelWidth = bytes[0], PixelHeight = 32, FileSizeBytes = bytes.Length,
                MetadataReadError = bytes[0] == 0 ? "transient error" : "" };
        }
    }

    [TestMethod]
    public async Task RescanReusesOnlyUnchangedFilesAndIsolatesMutableQualityFields()
    {
        using var temp = new TempDirectory();
        var path = temp.CreateFile("photos/FRAME.jpg", [80, 1]);
        var reader = new CountingReader();
        var index = new MediaIndexService(new FileNameNormalizer(), new TestLogService(),
            cacheFilePath: temp.Combine("index.json"), jpegMetadataService: reader);
        async Task<JpegQualityInfo> Scan() => (await index.ScanAsync([temp.Combine("photos")], [".jpg"], null, default)).Files.Single().JpegQuality!;
        var a = await Scan(); a.PixelWidth = 999; a.QualityWarnings.Add("external mutation");
        var b = await Scan();
        Assert.AreEqual(80, b.PixelWidth);
        Assert.DoesNotContain("external mutation", b.QualityWarnings);
        if (OperatingSystem.IsWindows()) Assert.AreEqual(1, reader.Reads);
        var time = File.GetLastWriteTimeUtc(path);
        var replacement = temp.CreateFile("other.jpg", [55, 1]);
        File.SetLastWriteTimeUtc(replacement, time);
        File.Move(replacement, path, true);
        Assert.AreEqual(55, (await Scan()).PixelWidth);
        await Task.Delay(20);
        File.WriteAllBytes(path, [57, 1]); File.SetLastWriteTimeUtc(path, time);
        Assert.AreEqual(57, (await Scan()).PixelWidth);
        File.WriteAllBytes(path, [0, 1]);
        var before = reader.Reads;
        Assert.AreEqual("transient error", (await Scan()).MetadataReadError);
        Assert.AreEqual("transient error", (await Scan()).MetadataReadError);
        Assert.AreEqual(before + 2, reader.Reads);
    }
}
