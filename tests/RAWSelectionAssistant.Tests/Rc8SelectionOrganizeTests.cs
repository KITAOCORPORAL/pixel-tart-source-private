using System.Security.Cryptography;
using RAWSelectionAssistant.Core.Models;
using RAWSelectionAssistant.Core.Services.OnlineSelection;
namespace RAWSelectionAssistant.Tests;

[TestClass]
public sealed class Rc8SelectionOrganizeTests
{
    [TestMethod]
    public async Task SameNamesUseStableIdsAndCopyRetryPreservesForeignOutputs()
    {
        using var root = new TempDirectory(); var now = DateTimeOffset.UtcNow;var album=SelectionProjectFactory.CreateDraft("PSYLOS1","测试客户",2) with {WorkflowProjectId=Guid.NewGuid()};
        var assets=new List<SelectionAsset>();
        foreach(var n in new[]{1,2}) {var path=root.Combine(n.ToString(),"SAME.jpg");Directory.CreateDirectory(Path.GetDirectoryName(path)!);await File.WriteAllBytesAsync(path,Enumerable.Repeat((byte)n,512).ToArray());assets.Add(new(Guid.NewGuid(),album.Id,"SAME.jpg",path,null,SelectionAssetStatus.Ready,n,false,now,now){SourceContentSha256=Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(path)))});}
        var receipt=new SelectionFinalResult(album.Id,now,assets.Select(a=>new SelectionFinalItem(album.Id,a.Id,"SAME.jpg",true,false,null,false)).ToArray()){IsLocked=true,Revision=3};
        var output=root.Combine("selected");var preview=await SelectionOrganizeService.PreviewAsync(album,receipt,assets,output);Assert.IsTrue(preview.CanExecute);Assert.AreEqual(2,preview.Items.Select(i=>i.OutputPath).Distinct().Count());
        var first=await SelectionOrganizeService.CopyAsync(album,receipt,assets,output);var second=await SelectionOrganizeService.CopyAsync(album,receipt,assets,output);CollectionAssert.AreEqual(first.ToArray(),second.ToArray());Assert.AreEqual(2,Directory.GetFiles(output,"*",SearchOption.AllDirectories).Length);
        await File.WriteAllTextAsync(first[0],"foreign");Assert.IsFalse((await SelectionOrganizeService.PreviewAsync(album,receipt,assets,output)).CanExecute);await Assert.ThrowsAsync<InvalidDataException>(()=>SelectionOrganizeService.CopyAsync(album,receipt,assets,output));Assert.AreEqual("foreign",await File.ReadAllTextAsync(first[0]));Assert.AreEqual(512,new FileInfo(assets[0].LocalSourcePath).Length);
    }
    [TestMethod]
    public async Task OldOrOfflineSourcesCannotAcquireCopyAuthorityAndCollectionsDoNotCopy()
    {
        using var root=new TempDirectory();var now=DateTimeOffset.UtcNow;var album=SelectionProjectFactory.CreateDraft("PSYLOS1","测试客户",1) with {WorkflowProjectId=Guid.NewGuid()};var asset=new SelectionAsset(Guid.NewGuid(),album.Id,"SAME.jpg",root.Combine("offline.jpg"),null,SelectionAssetStatus.Ready,0,false,now,now);var receipt=new SelectionFinalResult(album.Id,now,[new(album.Id,asset.Id,"SAME.jpg",true,false,null,false)]){IsLocked=true,Revision=3};
        Assert.IsFalse((await SelectionOrganizeService.PreviewAsync(album,receipt,[asset])).CanExecute);var collection=SelectionOrganizeService.Collection(album,receipt);Assert.AreEqual(asset.Id,collection.ImageIds.Single());Assert.AreEqual(0,Directory.GetFiles(root.Path,"*",SearchOption.AllDirectories).Length);
        await File.WriteAllTextAsync(asset.LocalSourcePath,"new file");var unknown=await SelectionOrganizeService.PreviewAsync(album,receipt,[asset]);Assert.AreEqual("MissingIdentity",unknown.Items.Single().State);
    }
}
