using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using RAWSelectionAssistant.Core.Models;
using RAWSelectionAssistant.Core.Services;
using RAWSelectionAssistant.Core.Services.OnlineSelection;
using RAWSelectionAssistant.Core.Services.Projects;
using RAWSelectionAssistant.ViewModels;

namespace RAWSelectionAssistant.WpfTests;

[TestClass]
public sealed class OnlineSelectionRawWorkflowTests
{
    [TestMethod]
    public async Task PublicLocateSaveReopenCopy_RehashesAfterPathReplacement()
    {
        var root=Directory.CreateTempSubdirectory("gj-raw-wpf-");
        try
        {
            var raw=Path.Combine(root.FullName,"FRAME.ARW"); await File.WriteAllBytesAsync(raw,[1,2,3]);
            var prepared=Path.Combine(root.FullName,"FRAME.tif"); await File.WriteAllBytesAsync(prepared,[4,5]);
            var workflow=Guid.NewGuid();var project=SelectionProjectFactory.CreateDraft("隔离回归","客户",1) with{WorkflowProjectId=workflow};
            var sourceHash=Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(raw)));
            var version=new StudioEditVersion(Guid.NewGuid(),"客户固定版本",default,null,null,sourceHash,null,null,null,default,default);
            var receipt=new StudioExportReceipt(Guid.NewGuid(),null,null,sourceHash,version.Id,1,"",prepared,Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(prepared))),default)
                {SelectionWorkflowProjectId=workflow,StudioTargetId=Guid.NewGuid(),SelectionVersion=version,SelectionOriginalSourcePath=raw};
            await File.WriteAllTextAsync(prepared+".kitao-export.json",JsonSerializer.Serialize(receipt));
            var asset=new SelectionAsset(Guid.NewGuid(),project.Id,"FRAME.tif",prepared,null,SelectionAssetStatus.Ready,0,false,default,default);
            var final=new SelectionFinalResult(project.Id,default,[new(project.Id,asset.Id,"FRAME.tif",true,false,null,false)]){IsLocked=true,Revision=3};
            var store=new JsonSelectionWorkspaceStore(Path.Combine(root.FullName,"workspace.json"));
            var page=Page(store);await page.OpenProjectAsync(project,assets:[asset],finalResult:final);
            var selectedMatch=new SelectionRawMatch(final.Items.Single(),SelectionRawMatchStatus.Matched,raw,[raw],"");
            Assert.IsTrue(page.LocateRawSourceCommand.CanExecute(selectedMatch));
            Assert.IsFalse(page.LocateRawSourceCommand.CanExecute(selectedMatch with{Selection=selectedMatch.Selection with{Selected=false}}));
            await page.LocateRawSourceAsync(asset.Id,raw);
            var snapshot=await new JsonSelectionWorkspaceStore(store.FilePath).LoadAsync();
            var reopened=Page(store);await reopened.OpenProjectAsync(snapshot.Projects.Single(),snapshot.Rules.Single(),snapshot.Assets,snapshot.FinalResults.Single());
            await reopened.RefreshRawSourcesAsync();Assert.AreEqual(SelectionRawMatchStatus.Matched,reopened.RawMatches.Single().Status);
            var copies=await reopened.CopySelectedRawAsync(Path.Combine(root.FullName,"delivery"));
            CollectionAssert.AreEqual(new byte[]{1,2,3},await File.ReadAllBytesAsync(copies.Single()));
            await reopened.CopySelectedRawAsync(Path.Combine(root.FullName,"delivery"));
            await reopened.LocateRawSourceAsync(asset.Id,raw);
            var saved = await new JsonSelectionWorkspaceStore(store.FilePath).LoadAsync();
            Assert.HasCount(1, saved.RawCopies);
            var row = new PhotoProjectRecord { Id=workflow, SourceOnlineSelectionProjectId=project.Id };
            SelectionRawCopyReceipt.DescribeHistory([row], saved);
            Assert.AreEqual("已选 1 · RAW 已复制 1", row.CustomerDelivery);
            Assert.AreEqual("—", row.HistoryMatched);
            Assert.AreEqual("—", row.HistoryCopied);
            var next = saved with { FinalResults = [final with { Revision=4 }] };
            await store.SaveAsync(next);
            await reopened.CopySelectedRawAsync(Path.Combine(root.FullName,"delivery"));
            StringAssert.Contains(reopened.StatusText, "记录未保存");
            Assert.AreEqual(4L, (await store.LoadAsync()).FinalResults.Single().Revision);
            SelectionRawCopyReceipt.DescribeHistory([row], next);
            Assert.AreEqual("已选 1 · 无复制记录", row.CustomerDelivery);
            await File.WriteAllBytesAsync(raw,[9,8,7]);
            await reopened.RefreshRawSourcesAsync();Assert.AreEqual(SelectionRawMatchStatus.NotFound,reopened.RawMatches.Single().Status);
            await Assert.ThrowsExactlyAsync<InvalidOperationException>(()=>reopened.CopySelectedRawAsync(Path.Combine(root.FullName,"blocked")));
            Assert.AreEqual(version.Id,reopened.Assets.Single().ToModel().RawSource!.EditVersionId);
        }
        finally {root.Delete(true);}
    }

    [TestMethod]
    public void DeliveryHistoryRequiresBothProjectLinksLockedRevisionAndExactImageSet()
    {
        var row = new PhotoProjectRecord();
        var album = SelectionProjectFactory.CreateDraft("同名项目", "客户", 2) with { WorkflowProjectId=row.Id };
        row.SourceOnlineSelectionProjectId=album.Id;
        var one = new SelectionFinalItem(album.Id,Guid.NewGuid(),"FRAME.tif",true,false,null,false);
        var two = one with {ImageId=Guid.NewGuid()};
        var result = new SelectionFinalResult(album.Id,DateTimeOffset.UtcNow,[one,two]){IsLocked=true,Revision=8};
        var receipt=SelectionRawCopyReceipt.From(row.Id,result);
        var old = new SelectionWorkspaceSnapshot([album],[],[],[result]);
        SelectionRawCopyReceipt.DescribeHistory([row],old);
        Assert.AreEqual("已选 2 · 无复制记录",row.CustomerDelivery);
        var saved=old with {RawCopies=[receipt]};
        SelectionRawCopyReceipt.DescribeHistory([row],saved);
        Assert.AreEqual("已选 2 · RAW 已复制 2",row.CustomerDelivery);
        Assert.IsFalse(receipt.Matches(row.Id,result with {Items=[one,two with {ImageId=Guid.NewGuid()}]}));
        Assert.IsFalse(receipt.Matches(row.Id,result with {IsLocked=false}));
        Assert.IsFalse(receipt.Matches(row.Id,result with {SelectionVersion=2}));
        Assert.IsFalse(receipt.Matches(row.Id,result with {ConfirmedAtUtc=result.ConfirmedAtUtc.AddSeconds(1)}));
        SelectionRawCopyReceipt.DescribeHistory([row],saved with {Projects=[album with {WorkflowProjectId=Guid.NewGuid()}]});
        Assert.AreEqual("请核对在线选片",row.CustomerDelivery);
        SelectionRawCopyReceipt.DescribeHistory([row],saved with {FinalResults=[result with {Items=[one,one]}]});
        Assert.AreEqual("请核对在线选片",row.CustomerDelivery);
    }

    private static OnlineSelectionProjectViewModel Page(ISelectionWorkspaceStore store)=>
        new(new NoneOnlineSelectionProvider(),store,new SelectionResultSyncService(new FileNameNormalizer()));
}
