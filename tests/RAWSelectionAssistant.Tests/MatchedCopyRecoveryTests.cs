using System.Text.Json;
using RAWSelectionAssistant.Core.Models;
using RAWSelectionAssistant.Core.Services;
using RAWSelectionAssistant.Core.Services.Database;
using RAWSelectionAssistant.Core.Services.FileOperations;
using RAWSelectionAssistant.Core.Services.Tasks;

namespace RAWSelectionAssistant.Tests;

[TestClass]
public sealed class MatchedCopyRecoveryTests
{
    private readonly TempDirectory _temp = new();
    private readonly FileVerificationService _verification = new();
    private PixelTartDatabase _db = null!;
    private SqliteTaskRepository _tasks = null!;
    private SqliteUndoJournalRepository _journal = null!;
    private FileOperationExecutor _executor = null!;
    private TaskEngine _originalEngine = null!;
    private string Output => _temp.Combine("delivery");

    [TestInitialize]
    public async Task Initialize()
    {
        _db = new PixelTartDatabase(_temp.Combine("db.sqlite"));
        Assert.IsTrue((await new DatabaseMigrator(_db, new DatabaseBackupService(_db, _temp.Combine("backups"))).MigrateAsync()).Success);
        _tasks = new SqliteTaskRepository(_db);
        _journal = new SqliteUndoJournalRepository(_db);
        _executor = new FileOperationExecutor(new FileOperationValidator(), _verification, _journal, _db);
    }

    [TestCleanup]
    public void Cleanup()
    {
        SqliteTestIsolation.ClearPool(_db);
        _temp.Dispose();
    }

    private (TaskOperationBridge Bridge, TaskEngine Engine) OpenEngine()
    {
        var bridge = new TaskOperationBridge(new MatchedCopyRecovery(_db, _executor, _verification));
        var engine = new TaskEngine(_tasks, new ConservativeTaskScheduler(), [bridge], new AuditLogService(_db), new NotificationCenter(_db, TimeSpan.Zero), TimeSpan.Zero);
        bridge.Attach(engine);
        return (bridge, engine);
    }

    private async Task<Guid> StopAfterAsync(int count)
    {
        var normalizer = new FileNameNormalizer();
        var items = new List<MediaSelectionItem>();
        for (byte i = 1; i <= 3; i++)
        {
            var name = $"IMG_000{i}.JPG";
            var file = MediaFileRecord.FromFile(_temp.CreateFile("camera/" + name, [i, 42]), _temp.Combine("camera"), normalizer, []);
            var item = new MediaSelectionItem { OriginalInput = name };
            var match = await new MediaMatchService(normalizer).MatchAsync([item], MediaIndexSnapshot.Create([file]), MediaMatchOptions.Default(CollectionCategory.JpegOnly), CancellationToken.None);
            item.ApplyMatch(match.Single());
            items.Add(item);
        }
        var (bridge, original) = OpenEngine();
        _originalEngine = original;
        var copy = new MediaCopyService(new TestLogService(), new StopAfter(_executor, count), new FileConflictResolver());
        await Assert.ThrowsAsync<OperationCanceledException>(() => bridge.RunAsync("test", async (_, token) =>
        {
            await copy.CopyAsync(items, Output, OutputMode.Flat, null, token);
            return TaskResultSummary.Empty;
        }, inputSnapshot: MatchedCopyRecovery.Snapshot(Output)));
        Assert.HasCount(count, Directory.GetFiles(Output));
        return (await _tasks.ListAsync()).Single().Definition.Id;
    }

    [TestMethod]
    [DataRow(1, false)]
    [DataRow(1, true)]
    [DataRow(3, false)]
    public async Task Reopen_OnlyFillsMissingFiles_WithoutOriginalDelegate(int copied, bool interrupted)
    {
        var id = await StopAfterAsync(copied);
        var first = Path.Combine(Output, "IMG_0001.JPG");
        var when = File.GetLastWriteTimeUtc(first);
        File.Delete(_temp.Combine("camera/IMG_0001.JPG")); // already published, source can be offline
        var (_, engine) = OpenEngine();
        if (interrupted)
        {
            var state = (await _tasks.GetAsync(id))!;
            state.State = TaskLifecycleState.Running;
            await _tasks.SaveAsync(state);
            var audit = new AuditLogService(_db);
            await new TaskRecoveryService(_tasks, audit).RecoverInterruptedAsync();
            var recovery = new RecoveryCoordinator(_db, _tasks, _executor, new UndoJournalService(_journal, _verification), audit, engine);
            await recovery.RetryFailedAsync(id);
        }
        else
        {
            await engine.RetryAsync(id);
            await engine.WaitForCompletionAsync(id);
        }
        var result = (await _tasks.GetAsync(id))!;
        Assert.AreEqual(TaskLifecycleState.Completed, result.State, result.LastErrorMessage);
        Assert.AreEqual(3, result.ResultSummary.Total);
        Assert.AreEqual(3, result.ResultSummary.Succeeded);
        Assert.AreEqual(when, File.GetLastWriteTimeUtc(first));
        Assert.HasCount(3, Directory.GetFiles(Output));
        Assert.HasCount(3, await _journal.ListAsync(id));
        for (byte i = 1; i <= 3; i++) CollectionAssert.AreEqual(new byte[] { i, 42 }, File.ReadAllBytes(Path.Combine(Output, $"IMG_000{i}.JPG")));
    }

    [TestMethod]
    [DataRow("completed")]
    [DataRow("source")]
    [DataRow("foreign")]
    [DataRow("broken")]
    [DataRow("escape")]
    [DataRow("move")]
    public async Task Retry_RejectsConflictsBeforeAnyAdditionalWrite(string change)
    {
        var id = await StopAfterAsync(1);
        if (change == "broken") await _tasks.SaveCheckpointAsync(id, new TaskCheckpoint("归片复制清单", int.MaxValue, "{}", DateTimeOffset.UtcNow));
        else if (change is "escape" or "move")
        {
            await using var connection = await _db.OpenConnectionAsync();
            await using var query = connection.CreateCommand();
            query.CommandText = "SELECT Checkpoint FROM TaskSteps WHERE Sequence=2147483647";
            var plan = JsonSerializer.Deserialize<FileOperationPlan>((string)(await query.ExecuteScalarAsync())!)!;
            var items = plan.Items.ToArray();
            items[2] = change == "escape" ? items[2] with { DestinationPath = Path.Combine(Output, "..", "outside.JPG") }
                : items[2] with { OperationType = FileOperationType.Move };
            await _tasks.SaveCheckpointAsync(id, new TaskCheckpoint("归片复制清单", int.MaxValue, JsonSerializer.Serialize(plan with { Items = items }), DateTimeOffset.UtcNow));
        }
        else
        {
            var path = change switch
            {
                "completed" => Path.Combine(Output, "IMG_0001.JPG"),
                "source" => _temp.Combine("camera/IMG_0003.JPG"),
                _ => Path.Combine(Output, "IMG_0003.JPG")
            };
            var when = File.GetLastWriteTimeUtc(path);
            File.WriteAllBytes(path, [9, 42]);
            if (change != "foreign") File.SetLastWriteTimeUtc(path, when);
        }
        var (_, engine) = OpenEngine();
        await engine.RetryAsync(id);
        await engine.WaitForCompletionAsync(id);
        var result = (await _tasks.GetAsync(id))!;
        Assert.AreEqual(TaskLifecycleState.Failed, result.State);
        Assert.AreEqual(ErrorCodeCatalog.CheckpointInvalid, result.LastErrorCode);
        Assert.IsFalse(File.Exists(Path.Combine(Output, "IMG_0002.JPG")));
        Assert.IsFalse(File.Exists(_temp.Combine("outside.JPG")));
        Assert.IsTrue(File.Exists(_temp.Combine("camera/IMG_0003.JPG")));
        Assert.HasCount(1, await _journal.ListAsync(id));
        Assert.HasCount(change == "foreign" ? 2 : 1, Directory.GetFiles(Output));
        Assert.AreEqual(change == "completed" ? 9 : 1, File.ReadAllBytes(Path.Combine(Output, "IMG_0001.JPG"))[0]);
        if (change == "foreign") Assert.AreEqual(9, File.ReadAllBytes(Path.Combine(Output, "IMG_0003.JPG"))[0]);
    }

    [TestMethod]
    public async Task SameSession_RetryUsesOriginalNumberingAndNeverInvokesCancelledCallback()
    {
        var id = await StopAfterAsync(1);
        await _originalEngine.RetryAsync(id);
        await _originalEngine.WaitForCompletionAsync(id);
        var result = (await _tasks.GetAsync(id))!;
        Assert.AreEqual(TaskLifecycleState.Completed, result.State, result.LastErrorMessage);
        Assert.AreEqual(3, result.ResultSummary.Succeeded);
        Assert.HasCount(3, Directory.GetFiles(Output));
        Assert.HasCount(3, await _journal.ListAsync(id));
    }

    private sealed class StopAfter(IFileOperationExecutor inner, int count) : IFileOperationExecutor
    {
        public async Task<FileOperationExecutionResult> ExecuteAsync(FileOperationPlan plan, Func<string, int, string?, CancellationToken, Task>? safeBoundary = null,
            IProgress<(double Progress, string CurrentFile, TaskResultSummary Summary)>? progress = null, CancellationToken cancellationToken = default)
        {
            await inner.ExecuteAsync(plan with { Items = plan.Items.Take(count).ToArray() }, safeBoundary, progress, cancellationToken);
            throw new OperationCanceledException();
        }
    }
}
