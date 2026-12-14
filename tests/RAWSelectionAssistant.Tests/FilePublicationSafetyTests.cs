using RAWSelectionAssistant.Core.Models;
using RAWSelectionAssistant.Core.Services.Database;
using RAWSelectionAssistant.Core.Services.FileOperations;

namespace RAWSelectionAssistant.Tests;

[TestClass]
public sealed class FilePublicationSafetyTests
{
    private readonly TempDirectory _temp = new();
    private PixelTartDatabase _db = null!;
    private readonly FileVerificationService _verification = new();
    private SqliteUndoJournalRepository _journal = null!;
    private static readonly byte[] Content = [11, 52, 97, 0, 18];

    [TestInitialize]
    public async Task Initialize()
    {
        _db = new PixelTartDatabase(_temp.Combine("db.sqlite"));
        Assert.IsTrue((await new DatabaseMigrator(_db, new DatabaseBackupService(_db, _temp.Combine("backups"))).MigrateAsync()).Success);
        _journal = new SqliteUndoJournalRepository(_db);
    }

    [TestCleanup]
    public void Cleanup()
    {
        SqliteTestIsolation.ClearPool(_db);
        _temp.Dispose();
    }

    private Task<FileOperationPlan> Plan(FileOperationType type) => new FileOperationPlanner(new FileConflictResolver())
        .CreateAsync(Guid.NewGuid(), null, type, _temp.Combine("source"), _temp.Combine("out"),
            [_temp.CreateFile("source/first.raw", Content), _temp.CreateFile("source/next.raw", [99])]);

    [TestMethod]
    [DataRow(FileOperationType.Move)]
    [DataRow(FileOperationType.Copy)]
    public async Task CancellationDuringJournalPreservesCommittedFileAndStopsBeforeNext(FileOperationType type)
    {
        var plan = await Plan(type);
        using var cancel = new CancellationTokenSource();
        var journal = new OnAppendJournal(_journal, cancel.Cancel);
        var executor = new FileOperationExecutor(new FileOperationValidator(), _verification, journal, _db);
        await Assert.ThrowsAsync<OperationCanceledException>(() => executor.ExecuteAsync(plan, cancellationToken: cancel.Token));
        var item = plan.Items[0];
        Assert.IsTrue(File.Exists(item.DestinationPath), "Committed output must survive a late cancellation, especially after move.");
        CollectionAssert.AreEqual(Content, File.ReadAllBytes(item.DestinationPath));
        Assert.AreEqual(type == FileOperationType.Copy, File.Exists(item.SourcePath));
        Assert.IsTrue(File.Exists(plan.Items[1].SourcePath));
        Assert.IsFalse(File.Exists(plan.Items[1].DestinationPath));
        var entry = (await _journal.ListAsync(plan.TaskId)).Single();
        Assert.AreEqual(entry.ExpectedCurrentHash, await _verification.ComputeSha256Async(item.DestinationPath));
        var undo = await new UndoJournalService(_journal, _verification).UndoAsync(plan.TaskId);
        Assert.AreEqual(1, undo.Succeeded);
        CollectionAssert.AreEqual(Content, File.ReadAllBytes(item.SourcePath));
    }

    [TestMethod]
    public async Task JournalFailureLeavesBothVerifiedCopiesAndNeverDeletesOriginal()
    {
        var plan = await Plan(FileOperationType.Move);
        var journal = new OnAppendJournal(_journal, () => throw new IOException("Simulated journal failure"));
        var executor = new FileOperationExecutor(new FileOperationValidator(), _verification, journal, _db);
        var result = await executor.ExecuteAsync(plan);
        Assert.AreEqual(0, result.Summary.Succeeded);
        foreach (var item in plan.Items)
        {
            Assert.IsTrue(File.Exists(item.SourcePath));
            CollectionAssert.AreEqual(File.ReadAllBytes(item.SourcePath), File.ReadAllBytes(item.DestinationPath));
        }
    }

    [TestMethod]
    public async Task CancelDuringVerificationNeverExposesTheFinalNameAndLeavesNoTemporaryFile()
    {
        var plan = await Plan(FileOperationType.Copy);
        var item = plan.Items[0];
        using var cancel = new CancellationTokenSource();
        bool visible = false;
        var probe = new OnVerify(_verification, () => { visible = File.Exists(item.DestinationPath); cancel.Cancel(); });
        var executor = new FileOperationExecutor(new FileOperationValidator(), probe, _journal, _db);
        await Assert.ThrowsAsync<OperationCanceledException>(() => executor.ExecuteAsync(plan, cancellationToken: cancel.Token));
        Assert.IsTrue(cancel.IsCancellationRequested);
        Assert.IsFalse(visible);
        Assert.IsEmpty(Directory.GetFiles(plan.DestinationRoot));
        CollectionAssert.AreEqual(Content, File.ReadAllBytes(item.SourcePath));
        Assert.IsEmpty(await _journal.ListAsync(plan.TaskId));
        Assert.AreEqual(2, (await VerifiedExecutor().ExecuteAsync(plan)).Summary.Succeeded);
    }

    [TestMethod]
    public async Task CompetingDestinationCreatedDuringVerificationIsNotRemovedOrOverwritten()
    {
        var plan = await Plan(FileOperationType.Move);
        var item = plan.Items[0];
        bool injected = false;
        byte[] other = [82, 85, 79];
        var probe = new OnVerify(_verification, () =>
        {
            if (injected || File.Exists(item.DestinationPath)) return;
            using var competitor = new FileStream(item.DestinationPath, FileMode.CreateNew, FileAccess.Write);
            competitor.Write(other);
            injected = true;
        });
        var executor = new FileOperationExecutor(new FileOperationValidator(), probe, _journal, _db);
        var result = await executor.ExecuteAsync(plan with { Items = [item] });
        Assert.IsTrue(injected);
        Assert.AreEqual(1, result.Summary.Failed);
        CollectionAssert.AreEqual(other, File.ReadAllBytes(item.DestinationPath));
        CollectionAssert.AreEqual(Content, File.ReadAllBytes(item.SourcePath));
        Assert.HasCount(1, Directory.GetFiles(plan.DestinationRoot));
        Assert.IsEmpty(await _journal.ListAsync(plan.TaskId));
    }

    [TestMethod]
    public async Task DiskFullDuringVerifiedCopy_KeepsSourcesAndDoesNotPublish()
    {
        var plan = await Plan(FileOperationType.Copy);
        var original = plan.Items[0];
        var item = original with { OptionalSourceHash = await _verification.ComputeSha256Async(original.SourcePath) };
        var probe = new OnVerify(_verification, () => throw new IOException("Isolated simulated disk full", unchecked((int)0x80070070)));
        var execution = await new FileOperationExecutor(new FileOperationValidator(), probe, _journal, _db).ExecuteAsync(plan with { Items = [item] });
        Assert.AreEqual(0, execution.Summary.Succeeded);
        Assert.AreEqual(1, execution.Summary.Failed);
        CollectionAssert.AreEqual(Content, File.ReadAllBytes(item.SourcePath));
        Assert.IsEmpty(Directory.GetFiles(plan.DestinationRoot));
        Assert.IsEmpty(await _journal.ListAsync(plan.TaskId));
        Assert.AreEqual(1, (await VerifiedExecutor().ExecuteAsync(plan with { Items = [item] })).Summary.Succeeded);
    }

    [TestMethod]
    public async Task ReplacedTemporaryPath_IsNeverDeletedByOwnedCleanup()
    {
        var plan = await Plan(FileOperationType.Copy);
        var original = plan.Items[0];
        var item = original with { OptionalSourceHash = await _verification.ComputeSha256Async(original.SourcePath) };
        string? temporary = null;
        var probe = new OnVerify(_verification, () =>
        {
            temporary = Directory.GetFiles(plan.DestinationRoot, ".gj-*.tmp").Single();
            File.Move(temporary, temporary + ".original");
            File.WriteAllBytes(temporary, [21, 22, 23]);
            throw new InvalidDataException("Isolated temporary path replaced");
        });
        var result = await new FileOperationExecutor(new FileOperationValidator(), probe, _journal, _db).ExecuteAsync(plan with { Items = [item] });
        Assert.AreEqual(1, result.Summary.Failed);
        Assert.IsNotNull(temporary);
        CollectionAssert.AreEqual(new byte[] { 21, 22, 23 }, File.ReadAllBytes(temporary));
        CollectionAssert.AreEqual(Content, File.ReadAllBytes(temporary + ".original"));
        Assert.IsFalse(File.Exists(item.DestinationPath));
        CollectionAssert.AreEqual(Content, File.ReadAllBytes(item.SourcePath));
        Assert.IsEmpty(await _journal.ListAsync(plan.TaskId));
    }

    [TestMethod]
    [DataRow("identical-foreign")]
    [DataRow("different-foreign")]
    [DataRow("in-place")]
    [DataRow("same-bytes-in-place")]
    public async Task MutationAfterFinalPathHash_NeverPublishesOrCreatesUndo(string mutation)
    {
        var plan = await Plan(FileOperationType.Copy);
        var item = plan.Items[0] with { OptionalSourceHash = await _verification.ComputeSha256Async(plan.Items[0].SourcePath) };
        string? temporary = null;
        var probe = new OnHash(_verification, path =>
        {
            if (!path.EndsWith(".tmp", StringComparison.Ordinal)) return;
            temporary = path;
            if (mutation.EndsWith("foreign", StringComparison.Ordinal))
            {
                File.Move(path, path + ".original");
                File.WriteAllBytes(path, mutation == "identical-foreign" ? Content : [1, 2, 3, 4, 5]);
            }
            else
            {
                var previous = File.GetLastWriteTimeUtc(path);
                File.WriteAllBytes(path, mutation == "same-bytes-in-place" ? Content : [1, 2, 3, 4, 5]);
                File.SetLastWriteTimeUtc(path, previous.AddSeconds(2));
            }
        });
        var result = await new FileOperationExecutor(new FileOperationValidator(), probe, _journal, _db).ExecuteAsync(plan with { Items = [item] });
        Assert.IsNotNull(temporary);
        Assert.AreEqual(0, result.Summary.Succeeded);
        Assert.AreEqual(1, result.Summary.Failed);
        Assert.IsFalse(File.Exists(item.DestinationPath));
        Assert.IsEmpty(await _journal.ListAsync(plan.TaskId));
        CollectionAssert.AreEqual(Content, File.ReadAllBytes(item.SourcePath));
        if (mutation.EndsWith("foreign", StringComparison.Ordinal))
        {
            CollectionAssert.AreEqual(mutation == "identical-foreign" ? Content : new byte[] { 1, 2, 3, 4, 5 }, File.ReadAllBytes(temporary));
            CollectionAssert.AreEqual(Content, File.ReadAllBytes(temporary + ".original"));
        }
    }

    [TestMethod]
    public async Task RemovedRequiredOwnershipStamp_AfterHashFailsClosed()
    {
        var plan = await Plan(FileOperationType.Copy);
        var item = plan.Items[0] with { OptionalSourceHash = await _verification.ComputeSha256Async(plan.Items[0].SourcePath) };
        var probe = new OnHash(_verification, path =>
        {
            if (!path.EndsWith(".tmp", StringComparison.Ordinal)) return;
            File.Delete(path + ":guangjing-publication-v1");
        });
        // A removed required stamp must fail closed rather than pretending the
        // volume did not support it. Genuine unsupported-ADS stamps are optional.
        var result = await new FileOperationExecutor(new FileOperationValidator(), probe, _journal, _db).ExecuteAsync(plan with { Items = [item] });
        Assert.AreEqual(0, result.Summary.Succeeded);
        Assert.IsFalse(File.Exists(item.DestinationPath));
        Assert.IsEmpty(await _journal.ListAsync(plan.TaskId));
    }

    [TestMethod]
    public async Task UnsupportedAdsCapability_LiveHandlePublicationStillWorksWithoutClaimingRecoveryOwnership()
    {
        var plan = await Plan(FileOperationType.Copy);
        var item = plan.Items[0] with { OptionalSourceHash = await _verification.ComputeSha256Async(plan.Items[0].SourcePath) };
        string? temporary = null;
        // Keep the stamped file away from cleanup without modifying product hooks.
        var retained = _temp.Combine("out/retained.tmp");
        var capture = new OnHash(_verification, path =>
        {
            if (!path.EndsWith(".tmp", StringComparison.Ordinal)) return;
            temporary = path;
            File.Move(path, retained);
            throw new InvalidDataException("Isolated capability fixture");
        });
        await new FileOperationExecutor(new FileOperationValidator(), capture, _journal, _db).ExecuteAsync(plan with { Items = [item] });
        Assert.IsNotNull(temporary);
        File.Move(retained, temporary);
        File.Delete(temporary + ":guangjing-publication-v1");
        string json;
        await using (var connection = await _db.OpenConnectionAsync())
        {
            await using var query = connection.CreateCommand();
            query.CommandText = "SELECT Checkpoint FROM TaskSteps WHERE Sequence=-1";
            json = (string)(await query.ExecuteScalarAsync())!;
        }
        var payload = System.Text.Json.Nodes.JsonNode.Parse(json)!;
        payload["HasOwnership"] = false;
        var type = typeof(FileOperationExecutor).Assembly.GetType("RAWSelectionAssistant.Core.Services.FileOperations.FilePublicationEvidence")!;
        var evidence = System.Text.Json.JsonSerializer.Deserialize(payload.ToJsonString(), type)!;
        var method = type.GetMethod("PublishAsync", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
        await (Task)method.Invoke(evidence, [item.DestinationPath, item.OptionalSourceHash!, File.GetLastWriteTimeUtc(temporary), CancellationToken.None])!;
        CollectionAssert.AreEqual(Content, File.ReadAllBytes(item.DestinationPath));
        Assert.IsFalse(File.Exists(temporary));
        Assert.IsEmpty(await _journal.ListAsync(plan.TaskId));
    }

    [TestMethod]
    public async Task MalformedOwnedUndoJson_IsRejectedAndOtherEntriesStillUndo()
    {
        var plan = await Plan(FileOperationType.Copy);
        var items = new List<FileOperationItem>();
        foreach (var item in plan.Items) items.Add(item with { OptionalSourceHash = await _verification.ComputeSha256Async(item.SourcePath) });
        var execution = await VerifiedExecutor().ExecuteAsync(plan with { Items = items });
        Assert.AreEqual(2, execution.Summary.Succeeded, System.Text.Json.JsonSerializer.Serialize(execution.Items));
        await using (var connection = await _db.OpenConnectionAsync(write: true))
        {
            await using var command = connection.CreateCommand();
            command.CommandText = "UPDATE UndoJournals SET Preconditions='publication-owner:v1:{broken' WHERE Sequence=1";
            await command.ExecuteNonQueryAsync();
        }
        var result = await new UndoJournalService(_journal, _verification).UndoAsync(plan.TaskId);
        Assert.AreEqual(1, result.Succeeded, System.Text.Json.JsonSerializer.Serialize(result));
        Assert.AreEqual(1, result.WaitingForAttention);
        Assert.IsTrue(File.Exists(items[1].DestinationPath));
        Assert.IsFalse(File.Exists(items[0].DestinationPath));
        CollectionAssert.AreEqual(new byte[] { 99 }, File.ReadAllBytes(items[1].SourcePath));
    }

    [TestMethod]
    public async Task CancelRestoringMoveCanRetryWithoutAConflictOrPartialOriginal()
    {
        var plan = await Plan(FileOperationType.Move);
        var item = plan.Items[0];
        var execution = await VerifiedExecutor().ExecuteAsync(plan with { Items = [item] });
        Assert.AreEqual(1, execution.Summary.Succeeded);
        using var cancel = new CancellationTokenSource();
        var probe = new OnVerify(_verification, cancel.Cancel);
        await Assert.ThrowsAsync<OperationCanceledException>(() => new UndoJournalService(_journal, probe).UndoAsync(plan.TaskId, cancel.Token));
        Assert.IsTrue(cancel.IsCancellationRequested);
        Assert.IsFalse(File.Exists(item.SourcePath));
        Assert.HasCount(1, Directory.GetFiles(plan.SourceRoot));
        CollectionAssert.AreEqual(Content, File.ReadAllBytes(item.DestinationPath));
        var retry = await new UndoJournalService(_journal, _verification).UndoAsync(plan.TaskId);
        Assert.AreEqual(1, retry.Succeeded);
        CollectionAssert.AreEqual(Content, File.ReadAllBytes(item.SourcePath));
    }

    private FileOperationExecutor VerifiedExecutor() => new(new FileOperationValidator(), _verification, _journal, _db);

    private sealed class OnHash(IFileVerificationService inner, Action<string> afterHash) : IFileVerificationService
    {
        public async Task<string?> ComputeSha256Async(string path, CancellationToken token = default)
        {
            var result = await inner.ComputeSha256Async(path, token);
            afterHash(path);
            return result;
        }
        public Task<bool> VerifyAsync(string a, string b, bool hash, CancellationToken token = default) => inner.VerifyAsync(a, b, hash, token);
    }

    private sealed class OnVerify(IFileVerificationService inner, Action onVerify) : IFileVerificationService
    {
        public Task<string?> ComputeSha256Async(string path, CancellationToken cancellationToken = default) =>
            inner.ComputeSha256Async(path, cancellationToken);
        public Task<bool> VerifyAsync(string sourcePath, string destinationPath, bool verifyHash, CancellationToken cancellationToken = default)
        {
            onVerify();
            cancellationToken.ThrowIfCancellationRequested();
            return inner.VerifyAsync(sourcePath, destinationPath, verifyHash, cancellationToken);
        }
    }

    private sealed class OnAppendJournal(IUndoJournalRepository inner, Action onAppend) : IUndoJournalRepository
    {
        public Task AppendAsync(UndoJournalEntry entry, CancellationToken cancellationToken = default)
        {
            onAppend();
            cancellationToken.ThrowIfCancellationRequested();
            return inner.AppendAsync(entry, cancellationToken);
        }
        public Task<IReadOnlyList<UndoJournalEntry>> ListAsync(Guid taskId, CancellationToken cancellationToken = default) =>
            inner.ListAsync(taskId, cancellationToken);
        public Task UpdateStateAsync(Guid id, UndoJournalState state, DateTimeOffset? appliedAt, CancellationToken cancellationToken = default) =>
            inner.UpdateStateAsync(id, state, appliedAt, cancellationToken);
    }
}
