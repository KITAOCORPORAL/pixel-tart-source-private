using System.IO;
using System.Text.Json;
using RAWSelectionAssistant.Core.Models;
using RAWSelectionAssistant.Core.Services.Projects;
using RAWSelectionAssistant.ViewModels;

namespace RAWSelectionAssistant.WpfTests;

[TestClass]
public sealed class ConfirmedStudioSelectionTests
{
    private sealed class TestDirectory : IDisposable
    {
        private readonly DirectoryInfo root = Directory.CreateTempSubdirectory("selection-identity-");
        public string Combine(params string[] parts) => Path.Combine([root.FullName, .. parts]);
        public void Dispose() => root.Delete(true);
    }

    private static StudioEditVersion Version(ReferenceTargetItem target) =>
        new(Guid.NewGuid(), "sent", DateTimeOffset.UtcNow, target.LibraryId, target.AssetId, target.SourceHash, null, null, null, default, default);

    private static async Task ReceiptAsync(string path,Guid workflowId,ReferenceTargetItem target,StudioEditVersion version)
    {
        var receipt=new StudioExportReceipt(Guid.NewGuid(),target.LibraryId,target.AssetId,target.SourceHash,version.Id,version.ProcessingVersion,"Publishing intermediate",path,"",DateTimeOffset.UtcNow)
            {StudioTargetId=target.Id,SelectionVersion=version,SelectionWorkflowProjectId=workflowId};
        File.Delete(path+".kitao-export.json"); // Replace only this isolated fixture between independent cases.
        await StudioExportReceiptStore.WriteAsync(path,receipt);
    }

    [TestMethod]
    public async Task SameNamedPublishedTargetsSurviveNewBatchesAndReturnOneCustomerChoice()
    {
        using var temp = new TestDirectory();
        var first = new ReferenceTargetItem(temp.Combine("cam-a", "FRAME.jpg")) { SourceHash = new string('a',64), IsSelected = true };
        var second = new ReferenceTargetItem(temp.Combine("cam-b", "FRAME.jpg")) { SourceHash = new string('b',64), IsSelected = true };
        var project=Guid.NewGuid();var sent=new Dictionary<Guid,StudioEditVersion>();
        var source = new List<string>();
        foreach (var target in new[]{first, second})
        {
            var file=temp.Combine(target.Id.ToString("N"),"FRAME.png");
            Directory.CreateDirectory(Path.GetDirectoryName(file)!); File.WriteAllText(file,target.SourceHash);
            sent[target.Id]=Version(target); await ReceiptAsync(file,project,target,sent[target.Id]);source.Add(file);
        }
        var root=temp.Combine("Prepared");var published=await MainViewModel.CopyPreparedStudioTargetsAsync(source,Path.Combine(root,"first"),project);
        var republished=await MainViewModel.CopyPreparedStudioTargetsAsync(source,Path.Combine(root,"second"),project);
        Assert.AreEqual(2,published.Distinct().Count());Assert.IsFalse(published.Intersect(republished).Any());
        Assert.IsTrue(published.All(path=>Path.GetFileName(path)=="FRAME.png"));
        var chosen=new SelectionAsset(Guid.NewGuid(),Guid.NewGuid(),"FRAME.png",published[1],null,default,1,false,default,default);
        MainViewModel.ApplyStudioSelection([first,second],[chosen],root,project);
        Assert.IsNull(first.ConfirmedCustomerVersion);Assert.AreEqual(sent[second.Id].Id,second.ConfirmedCustomerVersion?.Version.Id);
        second.Path=temp.Combine("moved","RENAMED.jpg");
        MainViewModel.ApplyStudioSelection([second,first],[chosen],root,project);
        Assert.AreEqual(sent[second.Id].Id,second.ConfirmedCustomerVersion?.Version.Id,"移动改名和倒序不改变冻结目标");
        Assert.IsTrue(second.IsSelected);Assert.IsTrue(first.IsSelected,"客户同步保留摄影师勾选");Assert.AreEqual(second.SourceHash,File.ReadAllText(published[1]));
        var rejected=Path.Combine(root,"rejected");
        await Assert.ThrowsExactlyAsync<InvalidDataException>(()=>MainViewModel.CopyPreparedStudioTargetsAsync([source[0],source[0]],rejected,project));
        Assert.IsFalse(Directory.Exists(rejected));
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(()=>MainViewModel.CopyPreparedStudioTargetsAsync(source,rejected,Guid.NewGuid()));
        await File.WriteAllTextAsync(source[1],"changed");
        await Assert.ThrowsExactlyAsync<InvalidDataException>(()=>MainViewModel.CopyPreparedStudioTargetsAsync(source,rejected,project));
        Assert.IsFalse(Directory.Exists(rejected),"No partial batch may be copied before all receipts and rendered bytes validate");
    }

    [TestMethod]
    public async Task RejectedPreparedHandoffIsAtomicForMissingSnapshotsWrongProjectsAndChangedPixels()
    {
        using var temp=new TestDirectory();var workflow=Guid.NewGuid();var root=temp.Combine("Prepared");var album=Guid.NewGuid();
        var first=new ReferenceTargetItem(temp.Combine("cam-a","FRAME.jpg")){SourceHash=new string('a',64),IsSelected=true};
        var second=new ReferenceTargetItem(temp.Combine("cam-b","FRAME.jpg")){SourceHash=first.SourceHash};
        var old=new StudioConfirmedVersionBinding(workflow,first.Id,Version(first));first.ConfirmedCustomerVersion=old;
        var path=Path.Combine(root,"batch","FRAME.png");Directory.CreateDirectory(Path.GetDirectoryName(path)!);await File.WriteAllTextAsync(path,"shareable");
        var asset=new SelectionAsset(Guid.NewGuid(),album,"FRAME.png",path,null,default,0,false,default,default);var sent=Version(second);
        var raw=new StudioExportReceipt(Guid.NewGuid(),null,null,second.SourceHash,sent.Id,1,"",path,"",default){StudioTargetId=second.Id};
        void Apply()=>MainViewModel.ApplyStudioSelection([first,second],[asset],root,workflow);
        void OldSelection(){Assert.IsTrue(first.IsSelected);Assert.AreSame(old,first.ConfirmedCustomerVersion);Assert.IsFalse(second.IsSelected);Assert.IsNull(second.ConfirmedCustomerVersion);}
        Assert.ThrowsExactly<InvalidOperationException>(Apply);OldSelection();
        await StudioExportReceiptStore.WriteAsync(path,raw);Assert.ThrowsExactly<InvalidOperationException>(Apply);OldSelection();
        await ReceiptAsync(path,Guid.NewGuid(),second,sent);Assert.ThrowsExactly<InvalidOperationException>(Apply);OldSelection();
        await ReceiptAsync(path,workflow,second,sent);await File.WriteAllTextAsync(path,"different");Assert.ThrowsExactly<InvalidOperationException>(Apply);OldSelection();
        await ReceiptAsync(path,workflow,second,sent);Apply();Assert.IsTrue(first.IsSelected,"客户同步保留摄影师勾选");Assert.IsNull(first.ConfirmedCustomerVersion);Assert.AreEqual(sent.Id,second.ConfirmedCustomerVersion!.Version.Id);
    }

    [TestMethod]
    public async Task WorkFilePreservesSeparateConfirmedSnapshotAndRejectsCrossProjectOrSourceBindings()
    {
        using var temp=new TestDirectory();var workflow=Guid.NewGuid();var album=Guid.NewGuid();var b=new ReferenceTargetItem(temp.Combine("cam-b","FRAME.jpg")){SourceHash=new string('b',64),AssetId=Guid.NewGuid(),LibraryId=Guid.NewGuid()};var frozen=Version(b);var live=frozen with { Name="later edit on same ID" };
        var binding=new StudioConfirmedVersionBinding(workflow,b.Id,frozen);
        var target=new ColorStudioSessionTarget(b.Id,b.Path,b.AssetId,true,null,null,null,LibraryId:b.LibraryId,SourceHash:b.SourceHash,EditVersions:[live],ActiveEditVersionId:live.Id){ConfirmedCustomerVersion=binding};
        var document=new ColorStudioSessionDocument([target],b.Id){WorkflowProjectId=workflow,ConfirmedCustomerAlbumId=album,ConfirmedCustomerTargetIds=[b.Id],CustomerSelectionExportBlockReason="重新同步"};
        var path=temp.Combine("project.ptstudio.json");await ColorStudioSessionStore.SaveAsync(path,document);var reopened=await ColorStudioSessionStore.LoadAsync(path);
        Assert.AreEqual(album,reopened.ConfirmedCustomerAlbumId);CollectionAssert.AreEqual(new[]{b.Id},reopened.ConfirmedCustomerTargetIds!);Assert.AreEqual("重新同步",reopened.CustomerSelectionExportBlockReason);Assert.AreEqual("sent",reopened.Targets.Single().ConfirmedCustomerVersion!.Version.Name);Assert.AreEqual("later edit on same ID",reopened.Targets.Single().EditVersions!.Single().Name);
        Assert.ThrowsExactly<InvalidDataException>(()=>(document with{WorkflowProjectId=Guid.NewGuid()}).Normalize());
        Assert.ThrowsExactly<InvalidDataException>(()=>(document with{ConfirmedCustomerAlbumId=null}).Normalize());
        foreach(var bad in new[]{binding with{StudioTargetId=Guid.NewGuid()},binding with{Version=frozen with{SourceHash=new string('0',64)}},binding with{Version=frozen with{AssetId=Guid.NewGuid()}},binding with{Version=frozen with{LibraryId=Guid.NewGuid()}}})
            Assert.ThrowsExactly<InvalidDataException>(()=>(document with {Targets=[target with {ConfirmedCustomerVersion=bad}]}).Normalize());
    }

    [TestMethod]
    public void SyncedOldWorkFileInspectsItsExactAlbumBeforePermittingUntypedExport()
    {
        using var temp=new TestDirectory();var workflow=Guid.NewGuid();var albumId=Guid.NewGuid();var source=temp.Combine("Prepared");
        var album=new SelectionProject(albumId,"local","album","client",default,1,null,null,default,default){WorkflowProjectId=workflow};
        var direct=new SelectionAsset(Guid.NewGuid(),albumId,"B.jpg",temp.Combine("original","B.jpg"),null,default,0,false,default,default);
        var selected=new SelectionFinalItem(albumId,direct.Id,"B.jpg",true,false,null,false);
        var locked=new SelectionFinalResult(albumId,default,[selected]){IsLocked=true};
        var snapshot=new SelectionWorkspaceSnapshot([album],[direct],[],[locked]);
        Assert.IsNull(MainViewModel.CheckLegacyCustomerSelection(workflow,albumId,snapshot,source));
        var prepared=direct with{LocalSourcePath=Path.Combine(source,workflow.ToString("N"),"batch","B.png")};
        Assert.IsNotNull(MainViewModel.CheckLegacyCustomerSelection(workflow,albumId,snapshot with{Assets=[prepared]},source));
        Assert.IsNotNull(MainViewModel.CheckLegacyCustomerSelection(workflow,albumId,snapshot with{Assets=[]},source));
        Assert.IsNotNull(MainViewModel.CheckLegacyCustomerSelection(workflow,albumId,snapshot with{FinalResults=[]},source));
        Assert.IsNotNull(MainViewModel.CheckLegacyCustomerSelection(Guid.NewGuid(),albumId,snapshot,source));
    }

    [TestMethod]
    public void DistinctNamesStillSelectOnlyBAndDirectImportsUseTheExactSource()
    {
        using var temp = new TestDirectory();
        var first = new ReferenceTargetItem(temp.Combine("a", "A.jpg")) { IsSelected = true };
        var second = new ReferenceTargetItem(temp.Combine("b", "B.jpg"));
        var root = temp.Combine("Prepared");
        var asset = new SelectionAsset(Guid.NewGuid(), Guid.NewGuid(), "B.png", Path.Combine(root, "batch", "B.png"), null, default, 0, false, default, default);
        Assert.ThrowsExactly<InvalidOperationException>(()=>MainViewModel.ApplyStudioSelection([first,second],[asset],root));
        Assert.IsTrue(first.IsSelected,"A missing prepared receipt must not change earlier selections");
        var duplicate = new ReferenceTargetItem(temp.Combine("other", "B.jpg"));
        var direct = asset with { OriginalFileName = "B.jpg", LocalSourcePath = duplicate.Path };
        MainViewModel.ApplyStudioSelection([first, second, duplicate], [direct], root);
        Assert.IsFalse(second.IsSelected);
        Assert.IsFalse(duplicate.IsSelected,"客户同步不添加摄影师勾选");
        var missing = direct with { OriginalFileName = "out-of-batch.jpg", LocalSourcePath = temp.Combine("missing", "out-of-batch.jpg") };
        Assert.ThrowsExactly<InvalidOperationException>(() => MainViewModel.ApplyStudioSelection([first, second, duplicate], [direct, missing], root));
        Assert.IsFalse(duplicate.IsSelected,"客户同步不添加摄影师勾选");
    }
}
