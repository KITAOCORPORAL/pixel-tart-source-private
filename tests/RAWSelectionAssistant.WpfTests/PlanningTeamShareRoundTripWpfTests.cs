#if PLANNING_REVIEW_PILOT
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using PlanningReview;
using RAWSelectionAssistant.Core.Services.Projects;
using RAWSelectionAssistant.Core.Utilities;
using RAWSelectionAssistant.Services.Planning;

namespace RAWSelectionAssistant.WpfTests;

[TestClass]
public sealed class PlanningTeamShareRoundTripWpfTests
{
    [TestMethod]
    public async Task SavedDesktopSourceBecomesASeparateTeamCopyWithStableChangesAndAnchors()
    {
        var isolated = Environment.GetEnvironmentVariable("PIXEL_TART_ISOLATED_RUNTIME_ROOT");
        Assert.AreEqual("1", Environment.GetEnvironmentVariable("PIXEL_TART_ISOLATED_RUNTIME"));
        Assert.IsTrue(Path.IsPathFullyQualified(isolated ?? ""));
        Assert.AreEqual(Path.GetFullPath(isolated!), AppDataPaths.Root);
        string root = Path.Combine(isolated!, "native-roundtrip-" + Guid.NewGuid().ToString("N"));
        string planningRoot = Path.Combine(root, "desktop", "ProjectPlanning"), shotRoot = Path.Combine(root, "desktop", "ProjectShots");
        Directory.CreateDirectory(planningRoot);
        var plans = new PlanningProjectStore(planningRoot);
        var shots = new ProjectShotStore(shotRoot);
        var project = Guid.NewGuid();
        const string title = "秋冬服装型录 · 公司往返验证";
        const string originalText = "本次拍摄保留衣领织纹，使用北窗侧逆光。";
        const string prefix = "协作者更新：先拍北窗近景。";
        var rtf = await OnStaAsync(() => {
            var p = new Paragraph();
            p.Inlines.Add(new Run("本次拍摄保留"));
            p.Inlines.Add(new Run("衣领织纹") { FontWeight = FontWeights.Bold, Foreground = Brushes.DarkGreen });
            p.Inlines.Add(new Run("，使用北窗侧逆光。"));
            var textRange = new TextRange(p.ContentStart, p.ContentEnd);
            using var bytes = new MemoryStream();
            textRange.Save(bytes, DataFormats.Rtf);
            return Convert.ToBase64String(bytes.ToArray());
        });
        var samples = Path.Combine(TestResources.Root, "tools", "PlanningShareFixture", "ApprovedSamples");
        string[] names = ["01_Fashion_model.jpg", "02_Autumn_fashion.jpg", "03_Hair_in_wind.jpg"];
        var refs = names.Select((n, i) => new PlanningDocumentReference(new ProjectShotReference(Guid.NewGuid(), ShotReferenceKind.Styling,
            ExternalReference: Path.Combine(samples, n), Title: i == 1 ? "北窗衣领" : $"许可样图 {i + 1}"), IsHero: i == 1, IsMoodboard: true)).ToArray();
        var collar = refs[1].Source.ReferenceId;
        var now = DateTimeOffset.UtcNow;
        var catalog = Enumerable.Range(0, 3).Select(i => new ProjectShot(Guid.NewGuid(), project, i, i == 2 ? "细节 · 衣领纹理" : $"合成镜头 {i + 1}",
            ProjectShotStatus.NotStarted, null, null, i == 2 ? [refs[1].Source] : [], now, now) { Action = "保留织纹", PlanningFieldsVersion = 1 }).ToArray();
        var collarShot = catalog[2].ShotId;
        var timeline = new PlanningScheduleSlot { Name = "衣领近景", StartLocal = "10:00", EndLocal = "10:45", ShotIds = [collarShot] };
        var document = new PlanningDocument { Title = title, Subtitle = "桌面已保存", Body = originalText }.EnsureIdentity(project);
        document = document with {
            Package = document.Package! with { Body = originalText, RichTextPackageBase64 = rtf, ShotIds = catalog.Select(x => x.ShotId).ToArray() },
            Resources = new() { Items = [timeline] }
        };
        var documentId = document.Package!.DocumentId;
        await plans.SaveAsync(new PlanningProjectState(project, Summary: new("型录衣领演示")) { Document = document });
        await plans.ImportProjectCopiesAsync(project, refs, []);
        await shots.SaveCatalogAsync(new(project, catalog));
        string projectFile = Path.Combine(planningRoot, $"{project:N}.planning.json"), shotFile = Path.Combine(shotRoot, $"{project:N}.shots.json");
        var nativePlan = await File.ReadAllBytesAsync(projectFile);
        var nativeShots = await File.ReadAllBytesAsync(shotFile);

        string roomPath = Path.Combine(root, "team"), sealedCopy = Path.Combine(roomPath, "isolated");
        using (var preparation = await PlanningTeamSharePreparation.PrepareAsync(project, documentId, planningRoot, shotRoot))
        {
            Assert.IsFalse(preparation.Issues.Any(i => i.Blocking));
            foreach (var resource in preparation.Files)
            {
                var into = Path.Combine(sealedCopy, resource.RelativePath);
                Directory.CreateDirectory(Path.GetDirectoryName(into)!);
                File.Copy(resource.LocalPath, into);
                Assert.AreEqual(resource.Sha256, Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(into))));
            }
        }
        // Room is the actual publication projection and persistence implementation.
        // This intentionally does not start Kestrel, a browser, or a desktop window.
        var room = await Room.Load(roomPath, project, workbench: true, publishedDocument: documentId);
        var owner = await SignInOwner(room);
        var invite = await EditAs(room, owner, new Edit { Project = project, Id = Guid.NewGuid(), Action = "invite", Text = "造型 B · 合成验收" });
        Saved(invite);
        var view = await View(room, owner);
        var inviteCode = view.GetProperty("invitations")[0].GetProperty("code").GetString()!;
        var member = Enc(await room.Join(inviteCode, published: true)).GetProperty("token").GetString()!;
        var initial = await View(room, member);
        Assert.AreEqual(project, initial.GetProperty("project").GetGuid());
        Assert.AreEqual(documentId, initial.GetProperty("document").GetGuid());
        Assert.IsFalse(initial.GetProperty("me").GetProperty("owner").GetBoolean());
        Assert.HasCount(15, initial.GetProperty("workbench").GetProperty("pages").EnumerateArray().ToArray());
        var originalBrief = Page(initial, "brief");
        var briefData = JsonNode.Parse(originalBrief.GetProperty("data").GetRawText())!;
        var paragraph = briefData["paragraphs"]!.AsArray().Single(p => p!["text"]!.GetValue<string>().Contains("衣领织纹", StringComparison.Ordinal))!;
        Assert.AreEqual(originalText, paragraph["text"]!.GetValue<string>().Trim());
        var marks = paragraph["marks"]!.AsArray();
        var collarMark = marks.Single(m => m?["bold"]?.GetValue<bool>() == true)!;
        var oldStart = collarMark["start"]!.GetValue<int>();
        Assert.AreEqual("衣领织纹", originalText.Substring(oldStart, collarMark["end"]!.GetValue<int>() - oldStart));
        var oldColor = collarMark["color"]!.GetValue<string>();
        paragraph["text"] = prefix + paragraph["text"]!.GetValue<string>();
        foreach (var mark in marks) foreach (var key in new[] { "start", "end" }) mark![key] = mark[key]!.GetValue<int>() + prefix.Length;
        var memberText = new Edit { Project = project, Id = Guid.NewGuid(), Action = "wbPageSet", Target = Id(originalBrief),
            Base = Version(originalBrief), Data = Enc(briefData) };
        var textReceipt = await EditAs(room, member, memberText);
        Saved(textReceipt);
        Assert.IsTrue((await EditAs(room, member, memberText)).GetProperty("replay").GetBoolean());

        var originalTimeline = Page(initial, "timeline");
        var timelineData = JsonNode.Parse(originalTimeline.GetProperty("data").GetRawText())!;
        timelineData["rows"]![0]!["cells"]!["start"] = "10:40";
        Saved(await EditAs(room, member, new Edit { Project = project, Id = Guid.NewGuid(), Action = "wbPageSet", Target = Id(originalTimeline),
            Base = Version(originalTimeline), Data = Enc(timelineData) }));

        var assetHashes = new Dictionary<Guid, string>();
        for (int i = 0; i < refs.Length; i++)
        {
            var id = refs[i].Source.ReferenceId;
            var expected = Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(Path.Combine(samples, names[i]))));
            var photo = await room.Image(member, id);
            await using var photoStream = photo.stream;
            Assert.AreEqual("image/jpeg", photo.mime);
            var actual = Convert.ToHexString(await SHA256.HashDataAsync(photoStream));
            Assert.AreEqual(expected, actual);
            assetHashes.Add(id, actual);
        }
        var shotPage = Page(initial, "shots");
        Assert.AreEqual(collar, initial.GetProperty("workbench").GetProperty("shotDetails").EnumerateArray().Single(s => Id(s) == collarShot).GetProperty("assetId").GetGuid());
        var rectangle = new[] {.43, .64, .24, .15};
        var topic = Guid.NewGuid();
        Saved(await EditAs(room, member, new Edit { Project = project, Id = topic, Action = "comment", Base = Version(shotPage),
            Text = "请复核衣领内折线。", Anchor = new Anchor { PageId = Id(shotPage), ObjectId = collarShot, Target = collar, Hash = assetHashes[collar], Rect = rectangle } }));
        var latest = await View(room, owner);
        Assert.AreEqual(topic, Id(latest.GetProperty("threads")[0]));
        Assert.AreEqual("10:40", Page(latest, "timeline").GetProperty("data").GetProperty("rows")[0].GetProperty("cells").GetProperty("start").GetString());
        Saved(await EditAs(room, owner, new Edit { Project = project, Id = Guid.NewGuid(), Action = "reply", Target = topic, Text = "确认，按新通告拍摄。" }));
        Saved(await EditAs(room, owner, new Edit { Project = project, Id = Guid.NewGuid(), Action = "wbShotMove", Target = collarShot,
            Base = latest.GetProperty("orderVersion").GetInt32(), After = Guid.Empty }));
        var afterOwner = await View(room, owner);

        // Reopen persisted source and team state separately. Owner identity is reissued;
        // the member uses only their own credential. No live object is reused for the reads.
        var restoredNative = await new PlanningProjectStore(planningRoot).LoadAsync(project);
        Assert.AreEqual(documentId, restoredNative.Document!.Package!.DocumentId);
        Assert.IsFalse(restoredNative.Document.Body.Contains(prefix, StringComparison.Ordinal));
        Assert.AreEqual("10:00", restoredNative.Document.Resources.Items.OfType<PlanningScheduleSlot>().Single().StartLocal);
        CollectionAssert.AreEqual(nativePlan, await File.ReadAllBytesAsync(projectFile));
        CollectionAssert.AreEqual(nativeShots, await File.ReadAllBytesAsync(shotFile));
        var reopened = await Room.Load(roomPath, project, workbench: true, publishedDocument: documentId, existingOnly: true);
        var reopenedOwner = await SignInOwner(reopened);
        var resumed = await View(reopened, reopenedOwner);
        var memberResumed = await View(reopened, member);
        Assert.AreEqual(afterOwner.GetProperty("revision").GetInt64(), resumed.GetProperty("revision").GetInt64());
        Assert.AreEqual(resumed.GetProperty("revision").GetInt64(), memberResumed.GetProperty("revision").GetInt64());
        Assert.AreEqual(documentId, resumed.GetProperty("document").GetGuid());
        Assert.AreEqual(collarShot, resumed.GetProperty("order")[0].GetGuid());
        var finalBrief = Page(resumed, "brief");
        Assert.AreEqual(Id(originalBrief), Id(finalBrief));
        Assert.AreEqual(Version(originalBrief) + 1, Version(finalBrief));
        var finalParagraph = finalBrief.GetProperty("data").GetProperty("paragraphs").EnumerateArray().Single(p => p.GetProperty("text").GetString()!.StartsWith(prefix, StringComparison.Ordinal));
        var finalMark = finalParagraph.GetProperty("marks").EnumerateArray().Single(m => m.TryGetProperty("bold", out var bold) && bold.GetBoolean());
        Assert.AreEqual(oldStart + prefix.Length, finalMark.GetProperty("start").GetInt32());
        Assert.AreEqual(oldColor, finalMark.GetProperty("color").GetString());
        var discussion = memberResumed.GetProperty("threads").EnumerateArray().Single(t => Id(t) == topic);
        var anchor = discussion.GetProperty("anchor");
        Assert.IsFalse(anchor.GetProperty("detached").GetBoolean());
        Assert.AreEqual(Id(shotPage), anchor.GetProperty("pageId").GetGuid());
        Assert.AreEqual(collarShot, anchor.GetProperty("objectId").GetGuid());
        Assert.AreEqual(collar, anchor.GetProperty("target").GetGuid());
        Assert.AreEqual(assetHashes[collar], anchor.GetProperty("hash").GetString());
        CollectionAssert.AreEqual(rectangle, anchor.GetProperty("rect").EnumerateArray().Select(x => x.GetDouble()).ToArray());
        Assert.AreEqual("造型 B · 合成验收", discussion.GetProperty("notes")[0].GetProperty("name").GetString());
        Assert.AreEqual("确认，按新通告拍摄。", discussion.GetProperty("notes")[1].GetProperty("text").GetString());

        using (var docx = new ZipArchive(new MemoryStream(await reopened.Office(reopenedOwner))))
        using (var docXml = new StreamReader(docx.GetEntry("word/document.xml")!.Open()))
            StringAssert.Contains(await docXml.ReadToEndAsync(), "协作者更新");

        var report = new { scope = "service-domain and native storage; no desktop or browser window", projectId = project, documentId,
            title, briefPage = Id(finalBrief), briefVersionBefore = Version(originalBrief), briefVersionAfter = Version(finalBrief),
            timelinePage = Id(originalTimeline), timelineVersionAfter = Version(Page(resumed, "timeline")), startBefore = "10:00", startAfter = "10:40",
            teamRevisionBefore = initial.GetProperty("revision").GetInt64(), teamRevisionAfter = resumed.GetProperty("revision").GetInt64(),
            retainedAssetHashes = assetHashes, topicId = topic, anchor = anchor.Clone(), desktopFilesUnchanged = true, ownerReplyReadByMember = true };
        await File.WriteAllTextAsync(Path.Combine(root, "roundtrip.json"), JsonSerializer.Serialize(report, new JsonSerializerOptions(JsonSerializerDefaults.Web) { WriteIndented = true }));
    }

    private static JsonElement Enc(object value) => JsonSerializer.SerializeToElement(value, Rules.Json);
    private static async Task<JsonElement> View(Room room, string token) => Enc(await room.View(token));
    private static async Task<JsonElement> EditAs(Room room, string token, Edit edit) => Enc(await room.Apply(token, edit));
    private static void Saved(JsonElement receipt) => Assert.AreEqual("saved", receipt.GetProperty("outcome").GetString());
    private static Guid Id(JsonElement x) => x.GetProperty("id").GetGuid();
    private static int Version(JsonElement x) => x.GetProperty("version").GetInt32();
    private static JsonElement Page(JsonElement view, string section) => view.GetProperty("workbench").GetProperty("pages").EnumerateArray().Single(x => x.GetProperty("section").GetString() == section);

    private static async Task<string> SignInOwner(Room room)
    {
        // Integration fixture invokes the same internal trusted-control step that the
        // already authenticated ShareRegistry uses, without promoting a public action.
        var method = typeof(Room).GetMethod("IssueOwnerTicket", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
        var ticket = await (Task<string>)method.Invoke(room, null)!;
        var owner = Enc(await room.Join(ticket, published: true, loopback: true));
        return owner.GetProperty("token").GetString()!;
    }

    private static Task<T> OnStaAsync<T>(Func<T> create)
    {
        var result = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        var sta = new Thread(() => { try { result.SetResult(create()); } catch (Exception ex) { result.SetException(ex); } });
        sta.SetApartmentState(ApartmentState.STA);
        sta.IsBackground = true;
        sta.Start();
        return result.Task;
    }
}
#endif
