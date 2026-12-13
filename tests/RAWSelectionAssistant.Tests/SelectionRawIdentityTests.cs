using System.Security.Cryptography;
using System.Text.Json;
using RAWSelectionAssistant.Core.Models;
using RAWSelectionAssistant.Core.Services;
using RAWSelectionAssistant.Core.Services.OnlineSelection;
using RAWSelectionAssistant.Core.Services.Projects;

namespace RAWSelectionAssistant.Tests;

[TestClass]
public sealed class SelectionRawIdentityTests
{
    [TestMethod]
    public async Task OrdinaryExportReceipt_AllowsImportWithoutInventingRawIdentity()
    {
        using var f=new Fixture();var path=await f.FileAsync("ordinary.tif",[8]);
        var receipt=new StudioExportReceipt(Guid.NewGuid(),null,null,new string('a',64),Guid.NewGuid(),1,"ordinary",path,new string('b',64),default);
        await File.WriteAllTextAsync(path+".kitao-export.json",JsonSerializer.Serialize(receipt));
        var asset=new SelectionAsset(Guid.NewGuid(),f.Project.Id,"ordinary.tif",path,null,default,0,false,default,default);
        Assert.IsNull(await SelectionRawIdentityResolver.ReadIdentityAsync(f.Project,asset));
        var matches=await SelectionRawIdentityResolver.ResolveAsync(f.Project,f.Result(asset),[asset],[]);
        Assert.AreEqual(SelectionRawMatchStatus.NotFound,matches.Single().Status);
    }

    [TestMethod]
    public async Task SameNameReverseOrder_UsesFrozenContent_ArchiveContainsNoPaths()
    {
        using var f = new Fixture();
        var a = await f.FileAsync("a/FRAME.ARW", [1,2,3]);
        var b = await f.FileAsync("b/FRAME.ARW", [4,5,6]);
        var asset = await f.AssetAsync(b);
        var sync = await new SelectionResultSyncService(new FileNameNormalizer()).SynchronizeAsync(f.Project,
            f.Result(asset), [asset], [a,b], Path.Combine(f.Root,"archive"));
        Assert.AreEqual(b,sync.Matches.Single().RawPath);
        var reversed = await SelectionRawIdentityResolver.ResolveAsync(f.Project,f.Result(asset),[asset],[b,a]);
        Assert.AreEqual(b,reversed.Single().RawPath);
        Assert.DoesNotContain(f.Root,await File.ReadAllTextAsync(sync.ArchivePath!),StringComparison.OrdinalIgnoreCase);
    }

    [TestMethod]
    public async Task MovedRenamed_ReplacedOfflineAndReconnected_RequireSameHash()
    {
        using var f = new Fixture();
        var original=await f.FileAsync("old/FRAME.ARW",[11,22]);
        var asset=await f.AssetAsync(original);
        var moved=Path.Combine(f.Root,"renamed.ARW"); File.Move(original,moved);
        Assert.AreEqual(moved,(await SelectionRawIdentityResolver.ResolveAsync(f.Project,f.Result(asset),[asset],[moved])).Single().RawPath);
        await File.WriteAllBytesAsync(original,[33,44]);
        var offline=Path.Combine(f.Root,"offline.tmp"); File.Move(moved,offline);
        Assert.AreEqual(SelectionRawMatchStatus.NotFound,(await SelectionRawIdentityResolver.ResolveAsync(f.Project,f.Result(asset),[asset],[original,moved])).Single().Status);
        await Assert.ThrowsExactlyAsync<InvalidDataException>(()=>SelectionRawIdentityResolver.LocateAsync(f.Project,asset,original));
        File.Move(offline,moved);
        Assert.AreEqual(moved,(await SelectionRawIdentityResolver.ResolveAsync(f.Project,f.Result(asset),[asset],[original,moved])).Single().RawPath);
    }

    [TestMethod]
    public async Task DuplicateContent_ExplicitChoicePersistsAcrossJsonRestart_CopyIsIdempotentAndNoOverwrite()
    {
        using var f = new Fixture();
        var first=await f.FileAsync("first/FRAME.ARW",[7,8,9]);
        var second=await f.FileAsync("second/FRAME.ARW",[7,8,9]);
        var asset=await f.AssetAsync(first);
        Assert.AreEqual(SelectionRawMatchStatus.Conflict,(await SelectionRawIdentityResolver.ResolveAsync(f.Project,f.Result(asset),[asset],[first,second])).Single().Status);
        asset=await SelectionRawIdentityResolver.LocateAsync(f.Project,asset,second);
        var store=new JsonSelectionWorkspaceStore(Path.Combine(f.Root,"workspace.json"));
        await store.SaveAsync(new([f.Project],[asset],[SelectionRule.Default(f.Project.Id,1)],[f.Result(asset)]));
        var reopened=await new JsonSelectionWorkspaceStore(store.FilePath).LoadAsync();
        var result=reopened.FinalResults.Single();
        var outputs=await SelectionRawIdentityResolver.CopySelectedAsync(reopened.Projects.Single(),result,reopened.Assets,[first,second],Path.Combine(f.Root,"delivery"));
        CollectionAssert.AreEqual(new byte[]{7,8,9},await File.ReadAllBytesAsync(outputs.Single()));
        var retry=await SelectionRawIdentityResolver.CopySelectedAsync(f.Project,result,reopened.Assets,[second,first],Path.Combine(f.Root,"delivery"));
        Assert.AreEqual(outputs.Single(),retry.Single());
        await File.WriteAllBytesAsync(outputs.Single(),[99]);
        await Assert.ThrowsExactlyAsync<IOException>(()=>SelectionRawIdentityResolver.CopySelectedAsync(f.Project,result,reopened.Assets,[first,second],Path.Combine(f.Root,"delivery")));
        CollectionAssert.AreEqual(new byte[]{7,8,9},await File.ReadAllBytesAsync(second));
    }

    [TestMethod]
    public async Task ChangedReceiptAndRasterOrWrongProject_AreRejected()
    {
        using var f=new Fixture(); var raw=await f.FileAsync("FRAME.ARW",[8]); var asset=await f.AssetAsync(raw);
        var identity=await SelectionRawIdentityResolver.ReadIdentityAsync(f.Project,asset); asset=asset with{RawSource=identity};
        await Assert.ThrowsExactlyAsync<InvalidDataException>(()=>SelectionRawIdentityResolver.ReadIdentityAsync(f.Project with{WorkflowProjectId=Guid.NewGuid()},asset));
        await File.WriteAllBytesAsync(asset.LocalSourcePath,[42]);
        await Assert.ThrowsExactlyAsync<InvalidDataException>(()=>SelectionRawIdentityResolver.ReadIdentityAsync(f.Project,asset));
    }

    [TestMethod]
    public async Task CancellationAndNotSelected_PublishNoRaw()
    {
        using var f=new Fixture(); var raw=await f.FileAsync("FRAME.ARW",[8]); var asset=await f.AssetAsync(raw);
        var result=f.Result(asset); result=result with{Items=[result.Items.Single() with{Selected=false}]};
        Assert.AreEqual(SelectionRawMatchStatus.NotSelected,(await SelectionRawIdentityResolver.ResolveAsync(f.Project,result,[asset],[raw])).Single().Status);
        using var cancel=new CancellationTokenSource();cancel.Cancel();
        await Assert.ThrowsExactlyAsync<OperationCanceledException>(()=>SelectionRawIdentityResolver.CopySelectedAsync(f.Project,f.Result(asset),[asset],[raw],Path.Combine(f.Root,"delivery"),cancel.Token));
        Assert.IsFalse(Directory.Exists(Path.Combine(f.Root,"delivery")));
    }

    private sealed class Fixture : IDisposable
    {
        public string Root {get;}=Path.Combine(Path.GetTempPath(),"gj-raw-"+Guid.NewGuid().ToString("N"));
        public SelectionProject Project {get;}=SelectionProjectFactory.CreateDraft("隔离回归","测试",1) with{WorkflowProjectId=Guid.NewGuid()};
        public async Task<string> FileAsync(string relative,byte[] bytes){var path=Path.GetFullPath(Path.Combine(Root,relative));Directory.CreateDirectory(Path.GetDirectoryName(path)!);await File.WriteAllBytesAsync(path,bytes);return path;}
        public async Task<SelectionAsset> AssetAsync(string raw)
        {
            var path=await FileAsync(Guid.NewGuid().ToString("N")+"/FRAME.tif",[21,22,23]);
            var hash=Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(raw)));
            var version=new StudioEditVersion(Guid.NewGuid(),"客户冻结版本",DateTimeOffset.UtcNow,null,null,hash,null,null,null,ColorStudioMatchEngine.Stable,MatchV4ExecutionMode.Auto);
            var receipt=new StudioExportReceipt(Guid.NewGuid(),null,null,hash,version.Id,version.ProcessingVersion,"test",path,Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(path))),DateTimeOffset.UtcNow)
                {SelectionWorkflowProjectId=Project.WorkflowProjectId,StudioTargetId=Guid.NewGuid(),SelectionVersion=version,SelectionOriginalSourcePath=raw};
            await File.WriteAllTextAsync(path+".kitao-export.json",JsonSerializer.Serialize(receipt));
            return new(Guid.NewGuid(),Project.Id,"FRAME.tif",path,null,SelectionAssetStatus.Ready,0,false,DateTimeOffset.UtcNow,DateTimeOffset.UtcNow);
        }
        public SelectionFinalResult Result(SelectionAsset a)=>new(Project.Id,DateTimeOffset.UtcNow,[new(Project.Id,a.Id,a.OriginalFileName,true,false,null,false)]){IsLocked=true,Revision=8};
        public void Dispose(){if(Directory.Exists(Root))Directory.Delete(Root,true);}
    }
}
