using System.Text.Json;
using PixelTart.SelectionApi.Contracts;
using PixelTart.SelectionApi.Server;

[assembly: DoNotParallelize]

namespace PixelTart.SelectionApi.Tests;

[TestClass]
public sealed class Rc8SelectionConfirmationTests
{
    private static readonly CancellationToken Ct = CancellationToken.None;
    private static string NewRoot() { var path = Path.Combine(Path.GetTempPath(), "RC8-selection-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(path); return path; }
    private static UpsertSelectionRuleRequest Rule(int count = 1) => new(count, 0, count, false, 0, true, true, false, true, false, DateTimeOffset.UtcNow.AddDays(1), false, true);
    private static async Task<(LocalDevCreateProjectResponse Owner, PublishedLinkResponse Link, Guid Asset)> Album(LocalDevSelectionRepository repo, string root, Guid? item = null)
    {
        var id = Guid.NewGuid(); var owner = await repo.Create(new("PSYLOS1 合成批次", "验收客户", 1, DateTimeOffset.UtcNow.AddDays(1)) { ClientProjectId = id }, "project:" + id.ToString("N"), Ct);
        var asset = item ?? Guid.NewGuid();
        var bytes = new byte[] { 0xff, 0xd8, 1, 2, 0xff, 0xd9 }; // Repository fixture; decoder is covered by the existing JPEG service tests.
        await repo.Upload(id, asset, owner.DevAccessToken, "same.jpg", "fixture-content", new(bytes, bytes, bytes), new LocalSelectionObjectStorage(Path.Combine(root, "objects")), Ct);
        var link = await repo.Publish(id, owner.DevAccessToken, new(Rule(), DateTimeOffset.UtcNow.AddDays(2)), "https://photos.example", Ct);
        return (owner, link, asset);
    }
    private static string Token(PublishedLinkResponse link) => link.ProtectedUrl[(link.ProtectedUrl.IndexOf("#token=", StringComparison.Ordinal) + 7)..];

    [TestMethod]
    public async Task CommentsAreBoundedVersionedIdempotentAndCannotCrossAlbums()
    {
        var root = NewRoot();
        try
        {
            using var repo = new LocalDevSelectionRepository(root);
            var a = await Album(repo, root); var b = await Album(repo, root);
            var request = new SelectionCommentRequest("保留肤色与衣料细节") { ExpectedRevision = a.Link.Revision, OperationId = "note-1" };
            var receipt = await repo.Comment(a.Link.PublicId, a.Asset, Token(a.Link), request, Ct);
            var retry = await repo.Comment(a.Link.PublicId, a.Asset, Token(a.Link), request, Ct);
            Assert.AreEqual(receipt.Revision, retry.Revision);
            Assert.AreEqual(1, (await repo.Progress(a.Owner.Project.Id, a.Owner.DevAccessToken, Ct)).Comments);
            var conflict = await Assert.ThrowsAsync<SelectionApiException>(() => repo.Comment(a.Link.PublicId, a.Asset, Token(a.Link), request with { CustomerNote = "不同内容" }, Ct));
            Assert.AreEqual("IdempotencyConflict", conflict.Code);
            var forbidden = await Assert.ThrowsAsync<SelectionApiException>(() => repo.Comment(b.Link.PublicId, b.Asset, Token(a.Link), request, Ct));
            Assert.AreEqual(401, forbidden.StatusCode);
            var bad = await Assert.ThrowsAsync<SelectionApiException>(() => repo.Comment(a.Link.PublicId, a.Asset, Token(a.Link), request with { OperationId = "long", ExpectedRevision = receipt.Revision, CustomerNote = new string('x', 2001) }, Ct));
            Assert.AreEqual("CommentInvalid", bad.Code);
            var page = await repo.Assets(a.Link.PublicId, Token(a.Link), Ct);
            Assert.AreEqual("保留肤色与衣料细节", page.Items.Single().CustomerNote);
            Assert.IsFalse(JsonSerializer.Serialize(page).Contains(root, StringComparison.OrdinalIgnoreCase));
        }
        finally { Directory.Delete(root, true); }
    }

    [TestMethod]
    public async Task OwnerAuthorizesAnotherVersionAndBothConfirmedReceiptsSurviveRestart()
    {
        var root = NewRoot();
        Guid id; string ownerToken; string pub; string token; Guid asset; FinalSelectionSnapshotResponse first;
        try
        {
            using (var repo = new LocalDevSelectionRepository(root))
            {
                var album = await Album(repo, root); id = album.Owner.Project.Id; ownerToken = album.Owner.DevAccessToken; pub = album.Link.PublicId; token = Token(album.Link); asset = album.Asset;
                var chosen = await repo.Choose(pub, asset, token, new(true, false) { ExpectedRevision = album.Link.Revision, OperationId = "select-v1" }, Ct);
                first = await repo.Confirm(pub, token, new(true, "confirm-v1") { ExpectedRevision = chosen.Revision }, Ct);
                var forbidden = await Assert.ThrowsAsync<SelectionApiException>(() => repo.Reopen(id, token, new(1, first.Revision, "open-v2"), Ct));
                Assert.AreEqual(401, forbidden.StatusCode);
                var reopen = new ReopenSelectionRequest(1, first.Revision, "open-v2");
                var reopened = await repo.Reopen(id, ownerToken, reopen, Ct); var retry = await repo.Reopen(id, ownerToken, reopen, Ct);
                Assert.AreEqual(reopened, retry); Assert.AreEqual(2, reopened.SelectionVersion); Assert.AreEqual(1, reopened.SnapshotCount);
                var changed = await repo.Choose(pub, asset, token, new(false, false) { ExpectedSelectionVersion = 2, ExpectedRevision = reopened.Revision, OperationId = "select-v2" }, Ct);
                var final = await repo.Confirm(pub, token, new(true, "confirm-v2") { ExpectedSelectionVersion = 2, ExpectedRevision = changed.Revision }, Ct);
                Assert.IsFalse(final.Items.Single().Selected); Assert.IsTrue(first.Items.Single().Selected);
            }
            using (var restored = new LocalDevSelectionRepository(root))
            {
                var history = await restored.History(id, ownerToken, Ct);
                Assert.HasCount(2, history); Assert.AreEqual(first, history[0] with { Items = first.Items });
                Assert.IsTrue(history[0].Items.Single().Selected); Assert.IsFalse(history[1].Items.Single().Selected);
                Assert.AreEqual(2, (await restored.Final(id, ownerToken, Ct)).SelectionVersion);
                Assert.IsTrue(history.All(x => x.IsLocked));
            }
        }
        finally { Directory.Delete(root, true); }
    }

    [TestMethod]
    public async Task AcknowledgedOperationCannotPretendToRestoreAnOvertakenValue()
    {
        var root=NewRoot();try
        {
            using var repo=new LocalDevSelectionRepository(root);var album=await Album(repo,root);var pub=album.Link.PublicId;var token=Token(album.Link);
            var original=new SelectionChoiceRequest(true,false){ExpectedRevision=album.Link.Revision,OperationId="old"};
            var first=await repo.Choose(pub,album.Asset,token,original,Ct);
            var latest=await repo.Choose(pub,album.Asset,token,new(false,false){ExpectedRevision=first.Revision,OperationId="new"},Ct);
            var choice=await Assert.ThrowsAsync<SelectionApiException>(()=>repo.Choose(pub,album.Asset,token,original,Ct));Assert.AreEqual("IdempotencyConflict",choice.Code);
            var note=new SelectionCommentRequest("first"){ExpectedRevision=latest.Revision,OperationId="note-old"};
            var initial=await repo.Comment(pub,album.Asset,token,note,Ct);
            await repo.Comment(pub,album.Asset,token,new("last"){ExpectedRevision=initial.Revision,OperationId="note-new"},Ct);
            var comment=await Assert.ThrowsAsync<SelectionApiException>(()=>repo.Comment(pub,album.Asset,token,note,Ct));Assert.AreEqual("IdempotencyConflict",comment.Code);
            var page=await repo.Assets(pub,token,Ct);Assert.IsFalse(page.Items.Single().Selected);Assert.AreEqual("last",page.Items.Single().CustomerNote);
        }finally{Directory.Delete(root,true);}
    }

    [TestMethod]
    public async Task ChoiceOperationCannotBeReusedForDifferentAssetOrComment()
    {
        var root = NewRoot();
        try
        {
            using var repo = new LocalDevSelectionRepository(root); var album = await Album(repo, root);
            var note = await repo.Comment(album.Link.PublicId, album.Asset, Token(album.Link), new("备注") { ExpectedRevision = album.Link.Revision, OperationId = "same-operation" }, Ct);
            var error = await Assert.ThrowsAsync<SelectionApiException>(() => repo.Choose(album.Link.PublicId, album.Asset, Token(album.Link), new(true, false) { ExpectedRevision = note.Revision, OperationId = "same-operation" }, Ct));
            Assert.AreEqual("IdempotencyConflict", error.Code);
        }
        finally { Directory.Delete(root, true); }
    }
}
