using System.IO.Compression;
using RAWSelectionAssistant.Core.Models;
using System.Security.Cryptography;
using RAWSelectionAssistant.Core.Services.BatchCompression;
namespace RAWSelectionAssistant.Tests;
[TestClass]
public sealed class Rc8DeliveryTests
{
    [TestMethod]
    public async Task CheckpointKeepsOriginalBytesAfterRelocationAndRejectsSameLengthOutputReplacement()
    {
        using var root = new TempDirectory();
        var input = root.CreateFile("before/a.jpg", [4, 5, 6]);
        var processed = root.CreateFile("after/a.jpg", [7, 8, 9]);
        static string Hash(string path) => Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(path)));
        var task = Guid.NewGuid(); var project = Guid.NewGuid();
        var item = new BatchCompressionItemResult(3, BatchCompressionItemState.Completed, input, processed, 3, null, null)
            { SourceSha256 = Hash(input), SourceBytes = 3, PublishedSha256 = Hash(processed) };
        File.Move(input, input + ".moved"); File.WriteAllBytes(input, [0, 0, 0]);
        var receipt = await BatchCompressionOutputStore.CaptureAsync(task, project, [item], default);
        Assert.AreEqual(Hash(input + ".moved"), receipt.Files.Single().SourceSha256);
        Assert.AreNotEqual(Hash(input), receipt.Files.Single().SourceSha256);
        var old = await BatchCompressionOutputStore.CaptureAsync(task, project,
            [item with { SourceSha256 = null, SourceBytes = null, PublishedSha256 = null }], default);
        Assert.IsFalse(old.Files.Single().HasBoundSource);
        await Assert.ThrowsAsync<InvalidDataException>(() => BatchCompressionOutputStore.CaptureAsync(task, project,
            [item with { SourceBytes = null }], default));
        File.WriteAllBytes(processed, [9, 8, 7]);
        await Assert.ThrowsAsync<InvalidDataException>(() => BatchCompressionOutputStore.CaptureAsync(task, project, [item], default));
    }

    [TestMethod]
    public async Task MimeBudgetKeepsZipWithoutWritingOversizedDraftAndRejectsChangedOutput()
    {
        using var root=new TempDirectory();var folder=root.Combine("delivery");Directory.CreateDirectory(folder);
        var image=root.CreateFile("compressed/test.jpg",new byte[16*1024*1024]);
        string Hash(string path){using var s=File.OpenRead(path);return Convert.ToHexString(SHA256.HashData(s)).ToLowerInvariant();}
        var task=Guid.NewGuid();var project=Guid.NewGuid();var digest=Hash(image);var outputs=new BatchCompressedOutputs(task,project,[new(0,root.Combine("original/test.tif"),image,new FileInfo(image).Length,digest)]);
        var receipt=await new PhotographyDeliveryService(root.Combine("history")).CreateAsync(outputs,folder,"隔离草稿");
        Assert.AreEqual("AttachmentTooLarge",receipt.MailStatus);Assert.IsNull(receipt.MailDraftPath);Assert.IsTrue(File.Exists(receipt.ZipPath));
        using(var z=ZipFile.OpenRead(receipt.ZipPath)){Assert.HasCount(1,z.Entries);using var s=z.Entries[0].Open();Assert.AreEqual(digest,Convert.ToHexString(SHA256.HashData(s)).ToLowerInvariant());}
        Assert.AreEqual(digest,Hash(image));Assert.HasCount(1,Directory.GetFiles(root.Combine("history"),"*.json"));
        await Assert.ThrowsAsync<InvalidDataException>(()=>new PhotographyDeliveryService(root.Combine("history")).CreateAsync(outputs with{Files=[outputs.Files[0] with{Sha256=new string('0',64)}]},folder,"wrong"));
    }
}
