#if PLANNING_REVIEW_PILOT
using System.IO;
using System.Text.Json;
using RAWSelectionAssistant.Core.Services.FreeCanvas;
using RAWSelectionAssistant.Core.Services.Projects;
using RAWSelectionAssistant.Services.Planning;

namespace RAWSelectionAssistant.WpfTests;

[TestClass]
public sealed class PlanningTeamSharePreflightWpfTests
{
    [TestMethod]
    public async Task SavedEditableCanvasWarnsButFlatPreviewDoesNot()
    {
        // A dedicated testhost process must receive PIXEL_TART_ISOLATED_RUNTIME_ROOT
        // before AppDataPaths is initialized; never stage under the normal user profile.
        var isolated = Environment.GetEnvironmentVariable("PIXEL_TART_ISOLATED_RUNTIME_ROOT");
        Assert.AreEqual("1", Environment.GetEnvironmentVariable("PIXEL_TART_ISOLATED_RUNTIME"));
        Assert.IsTrue(!string.IsNullOrWhiteSpace(isolated) && Path.IsPathFullyQualified(isolated));
        var root = Path.Combine(isolated!, "native-preflight-" + Guid.NewGuid().ToString("N"));
        var planningRoot = Path.Combine(root, "planning");
        var shotRoot = Path.Combine(root, "shots");
        Directory.CreateDirectory(root);

        // 1x1 RGBA PNG, synthetic fixture. Importing through the native store
        // creates the same managed project copy used by ordinary publication.
        var png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVQIHWP4z8DwHwAFgAI/ScLttAAAAABJRU5ErkJggg==");
        var input = Path.Combine(root, "authorized-synthetic.png");
        await File.WriteAllBytesAsync(input, png);
        var project = Guid.NewGuid();
        var doc = new PlanningDocument { Title = "团队预检合成策划" }.EnsureIdentity(project);
        var canvas = new CanvasDocument { ProjectId = project, Name = "可编辑画布", Objects = [new CanvasObject { Text = "衣领" }] };
        var revision = new PlanningCanvasRevision(Guid.NewGuid(), canvas.CanvasId, DateTimeOffset.UtcNow, canvas, Convert.ToBase64String(png));
        doc = doc with { Package = doc.Package! with { CanvasRevisions = [revision] } };
        var link = new PlanningVisualLink(Guid.NewGuid(), PlanningVisualLinkKind.FreeCanvas, canvas.CanvasId, canvas.Name, PlanningCanvasRole.Styling);
        var store = new PlanningProjectStore(planningRoot);
        await store.SaveAsync(new PlanningProjectState(project, VisualLinks: [link]) { Document = doc });
        var reference = new PlanningDocumentReference(new ProjectShotReference(Guid.NewGuid(), ShotReferenceKind.Styling,
            ExternalReference: input, Title: "合成参考图"), IsMoodboard: true);
        await store.ImportProjectCopiesAsync(project, [reference], []);
        var saved = (await store.LoadAsync(project)).Document!;
        Assert.IsNotNull(saved.References.Single().ProjectCopy);
        var original = await File.ReadAllBytesAsync(Path.Combine(planningRoot, $"{project:N}.planning.json"));

        using (var prepared = await PlanningTeamSharePreparation.PrepareAsync(project, doc.Package!.DocumentId, planningRoot, shotRoot))
        {
            Assert.IsFalse(prepared.Issues.Any(i => i.Blocking));
            var warning = prepared.Issues.Single(i => i.Section == "情绪板" && i.Item == "可编辑画布");
            StringAssert.Contains(warning.Message, "不能逐对象编辑");
            Assert.IsTrue(prepared.Files.Any(f => f.RelativePath.EndsWith(".png", StringComparison.OrdinalIgnoreCase)));
            var plan = prepared.Files.Single(f => f.RelativePath.EndsWith(".planning.json", StringComparison.Ordinal));
            using var snapshot = JsonDocument.Parse(await File.ReadAllBytesAsync(plan.LocalPath));
            var document = snapshot.RootElement.GetProperty("Document");
            Assert.AreEqual(0, document.GetProperty("Package").GetProperty("CanvasRevisions")[0]
                .GetProperty("EditableSnapshot").GetProperty("Objects").GetArrayLength());
            Assert.AreEqual(Convert.ToBase64String(png), document.GetProperty("Package").GetProperty("CanvasRevisions")[0].GetProperty("PreviewPngBase64").GetString());
            Assert.IsTrue(document.GetProperty(PlanningShareSectionNotice.Extension).EnumerateArray()
                .Any(n => n.GetProperty("section").GetString() == "情绪板" && n.GetProperty("item").GetString() == "可编辑画布"));
        }
        CollectionAssert.AreEqual(original, await File.ReadAllBytesAsync(Path.Combine(planningRoot, $"{project:N}.planning.json")));
        Assert.HasCount(1, (await store.LoadAsync(project)).Document!.Package!.CanvasRevisions.Single().EditableSnapshot.Objects);

        var emptyCanvas = canvas with { Name = "平面快照", Objects = [] };
        var latest = (await store.LoadAsync(project)).Document!;
        await store.UpdateDocumentAsync(project, latest with { Package = latest.Package! with
        { CanvasRevisions = [revision with { EditableSnapshot = emptyCanvas }] } }, new PlanningSummary());
        using var flat = await PlanningTeamSharePreparation.PrepareAsync(project, doc.Package.DocumentId, planningRoot, shotRoot);
        Assert.IsFalse(flat.Issues.Any(i => i.Message.Contains("不能逐对象编辑", StringComparison.Ordinal)));
        Assert.IsFalse(flat.Issues.Any(i => i.Blocking));
    }
}
#endif
