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
            await File.WriteAllBytesAsync(raw,[9,8,7]);
            await reopened.RefreshRawSourcesAsync();Assert.AreEqual(SelectionRawMatchStatus.NotFound,reopened.RawMatches.Single().Status);
            await Assert.ThrowsExactlyAsync<InvalidOperationException>(()=>reopened.CopySelectedRawAsync(Path.Combine(root.FullName,"blocked")));
            Assert.AreEqual(version.Id,reopened.Assets.Single().ToModel().RawSource!.EditVersionId);
        }
        finally {root.Delete(true);}
    }

    private static OnlineSelectionProjectViewModel Page(ISelectionWorkspaceStore store)=>
        new(new NoneOnlineSelectionProvider(),store,new SelectionResultSyncService(new FileNameNormalizer()));
}
