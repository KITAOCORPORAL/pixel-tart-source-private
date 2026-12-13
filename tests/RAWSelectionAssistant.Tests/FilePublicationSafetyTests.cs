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
        Assert.AreEqual(await _verification.ComputeSha256Async(item.DestinationPath), entry.ExpectedCurrentHash);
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
