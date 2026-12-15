using RAWSelectionAssistant.Core.Services.AssetLibrary;
using RAWSelectionAssistant.Core.Models;
namespace RAWSelectionAssistant.Tests;

[TestClass]
public sealed class Rc8ProjectPhotoTests
{
    [TestMethod]
    public async Task RejectedLibraryInitializationReleasesItsHandleWithoutWaitingForFinalization()
    {
        var root = Directory.CreateTempSubdirectory("rc8-invalid-library-");
        var file = Path.Combine(root.FullName, "busy.db");
        var database = new AssetLibraryDatabase(file);
        try
        {
            await Assert.ThrowsAsync<OperationCanceledException>(async () =>
            {
                await using var unexpected = await database.OpenConnectionAsync(write: true, cancellationToken: new CancellationToken(true));
            });
            Assert.IsFalse(File.Exists(file));
            // Hold the real database in rollback journal mode while the other connection tries to enable WAL.
            var settings = new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder { DataSource = file, Pooling = false };
            using (var block = new Microsoft.Data.Sqlite.SqliteConnection(settings.ToString()))
            {
                await block.OpenAsync();
                using var owner = block.BeginTransaction();
                using var stop = new CancellationTokenSource(100);
                await Assert.ThrowsAsync<OperationCanceledException>(async () =>
                {
                    await using var unexpected = await database.OpenConnectionAsync(cancellationToken: stop.Token);
                });
            }
            database.ClearConnectionPool();
            using var exclusive = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.None);
            Assert.IsTrue(exclusive.CanRead);
        }
        finally
        {
            database.ClearConnectionPool();
            root.Delete(true);
        }
    }

    [TestMethod]
    public void MembershipRequiresOneCommonProjectOrExplicitVerifiedProject()
    {
        var a=Guid.NewGuid();var b=Guid.NewGuid();var photo=Guid.NewGuid();var other=Guid.NewGuid();
        var links = new List<ProjectAssetLink> { new(a,photo,"Capture",DateTimeOffset.UtcNow),new(b,other,"Capture",DateTimeOffset.UtcNow) };
        Assert.IsNull(ProjectPhotoSelection.CommonProject([Guid.NewGuid()],links,null));
        Assert.Throws<InvalidOperationException>(()=>ProjectPhotoSelection.CommonProject([photo,other],links,null));
        Assert.Throws<InvalidOperationException>(()=>ProjectPhotoSelection.CommonProject([photo,other],links,a));
        links.Add(new(a,other,"Collection",DateTimeOffset.UtcNow));
        Assert.AreEqual(a,ProjectPhotoSelection.CommonProject([photo,other],links,null));
        links.Add(new(b,photo,"Collection",DateTimeOffset.UtcNow));
        Assert.Throws<InvalidOperationException>(()=>ProjectPhotoSelection.CommonProject([photo,other],links,null));
        Assert.AreEqual(b,ProjectPhotoSelection.CommonProject([photo,other],links,b));
    }

    [TestMethod]
    public async Task RealPortableLibraryStopsWholeSelectionOnReplacementOrCancellation()
    {
        var root=Directory.CreateTempSubdirectory("rc8-library-");
        try
        {
            var descriptor=await new AssetLibraryContainerService().CreateAsync(Path.Combine(root.FullName,"set.ptlibrary"),"测试");
            await using var repo=new SqliteAssetLibraryRepository(descriptor.DatabasePath);
            string Write(string camera,byte value)
            {
                var path=Path.Combine(root.CreateSubdirectory(camera).FullName,"shot.jpg");
                File.WriteAllBytes(path,[value,1,2,3]);return path;
            }
            var a=Write("A",4);var b=Write("B",5);var project=Guid.NewGuid();
            var result=await repo.ImportWithIdentitiesAsync([new(a,ComputeContentHash:true),new(b,ComputeContentHash:true)]);
            var selected = new List<AssetItem>();
            foreach(var item in result.Items)
            {
                await repo.SaveProjectAssetLinkAsync(new(project,item.AssetId,"Capture",DateTimeOffset.UtcNow));
                selected.Add((await repo.GetAssetAsync(item.AssetId))!);
            }
            Task<ProjectPhotoSelection> Resolve(CancellationToken token=default)=>ProjectPhotoSelection.ResolveAsync(descriptor,repo,selected,null,selected[1].AssetId,token);
            var verified=await Resolve(); Assert.AreEqual(project,verified.ProjectId); Assert.AreEqual(selected[1].AssetId,verified.CurrentAssetId);
            CollectionAssert.AreEqual(new[]{a,b},verified.Photos.Select(x=>x.ResolvedPath).ToArray());
            await Assert.ThrowsAsync<OperationCanceledException>(()=>Resolve(new CancellationToken(true)));
            File.WriteAllBytes(b,File.ReadAllBytes(a));
            await Assert.ThrowsAsync<IOException>(()=>Resolve());
            File.Delete(b); await Assert.ThrowsAsync<IOException>(()=>Resolve());
        }
        finally { Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();root.Delete(true); }
    }
}
