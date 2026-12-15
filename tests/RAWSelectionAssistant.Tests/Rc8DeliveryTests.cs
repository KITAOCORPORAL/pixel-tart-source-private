using System.IO.Compression;
using System.Security.Cryptography;
using RAWSelectionAssistant.Core.Services.BatchCompression;
namespace RAWSelectionAssistant.Tests;
[TestClass]
public sealed class Rc8DeliveryTests
{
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
