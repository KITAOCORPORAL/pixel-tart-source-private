using RAWSelectionAssistant.Core.Services.FreeCanvas;
using RAWSelectionAssistant.Core.Services.Projects;

namespace RAWSelectionAssistant.Tests;

[TestClass]
public sealed class PlanningWriteRecoveryTests
{
    [TestMethod]
    public async Task LockedStageAtCancellationPreservesDocumentAndDoesNotBlockNextSave()
    {
        if (!OperatingSystem.IsWindows()) Assert.Inconclusive("Requires Windows delete-sharing semantics.");
        using var root = new TempDirectory();
        var store = new PlanningProjectStore(root.Combine("planning"));
        var project = Guid.NewGuid();
        var document = new PlanningDocument { Title = "Original" }.EnsureIdentity(project);
        await store.UpdateDocumentAsync(project, document, new());
        var path = Directory.GetFiles(store.StorageRoot, "*.planning.json").Single();
        var initial = File.ReadAllBytes(path);
        var canvas = new CanvasDocument { ProjectId = project };
        var revision = new PlanningCanvasRevision(Guid.NewGuid(), canvas.CanvasId, DateTimeOffset.UtcNow, canvas);
        using var cancellation = new CancellationTokenSource();
        FileStream? held = null;
        Exception? failure = null;
        try
        {
            await store.AppendCanvasRevisionAsync(project, document.Package!.DocumentId, revision,
                cancellation.Token, beforeCommit: () =>
                {
                    var stage = Directory.GetFiles(store.StorageRoot, "*.tmp").Single();
                    held = new FileStream(stage, FileMode.Open, FileAccess.Read, FileShare.Read);
                    cancellation.Cancel();
                });
        }
        catch (Exception ex) when (ex is IOException or OperationCanceledException or UnauthorizedAccessException)
        {
            failure = ex;
        }
        finally { held?.Dispose(); }

        Assert.IsNotNull(held);
        CollectionAssert.AreEqual(initial, File.ReadAllBytes(path));
        var reopened = new PlanningProjectStore(store.StorageRoot);
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(3));
        await reopened.UpdateDocumentAsync(project, document with { Title = "Retried" }, new(), deadline.Token);
        var result = await store.LoadAsync(project, deadline.Token);
        Assert.AreEqual("Retried", result.Document!.Title);
        Assert.AreEqual(0, result.Document.Package!.CanvasRevisions.Count);
        Assert.AreEqual(2L, (long)result.Revision);
        Assert.IsInstanceOfType<OperationCanceledException>(failure);
    }
}
