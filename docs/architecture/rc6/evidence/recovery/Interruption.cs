using System.Security.Cryptography;
using System.Text.Json;
using RAWSelectionAssistant.Core.Models;
using RAWSelectionAssistant.Core.Services;
using RAWSelectionAssistant.Core.Services.Database;
using RAWSelectionAssistant.Core.Services.FileOperations;
using RAWSelectionAssistant.Core.Services.Tasks;

// A standalone test process, using only generated files and the extracted Release assemblies.
// Exit is deliberately limited to this helper. No PID lookup, signals or termination of the app.
if (args.Length != 3 || args[0] is not ("prepare" or "recover" or "recover-crash") || args[1] is not ("before" or "copying" or "staged" or "verified" or "published" or "journaled" or "recorded")) return 2;
var prepare = args[0] == "prepare";
var stage = args[1];
var root = Path.GetFullPath(args[2]);
var identity = Path.Combine(root, "isolated-case.json");
var source = Path.Combine(root, "source");
var output = Path.Combine(root, "delivery");
var receipt = Path.Combine(root, "RESULT.json");
if (prepare)
{
    if (Path.Exists(root)) throw new IOException("A new case is required.");
    Directory.CreateDirectory(source);
    using var marker = new FileStream(identity, FileMode.CreateNew, FileAccess.Write, FileShare.None);
    JsonSerializer.Serialize(marker, new { stage, synthetic = true, pid = Environment.ProcessId });
}
else
{
    if (!File.Exists(identity) || Path.Exists(receipt)) throw new IOException("No fresh recovery case.");
    var marker = JsonDocument.Parse(File.ReadAllText(identity)).RootElement;
    if (!marker.GetProperty("synthetic").GetBoolean() || marker.GetProperty("stage").GetString() != stage ||
        marker.GetProperty("pid").GetInt32() == Environment.ProcessId) throw new InvalidDataException("Fresh process and scenario required.");
}
var actualDatabase = new PixelTartDatabase(Path.Combine(root, "qa.sqlite"));
IPixelTartDatabase database = args[0] == "recover-crash" ? new InterruptedDatabase(actualDatabase, "recorded")
    : prepare && stage is "before" or "copying" or "recorded" ? new InterruptedDatabase(actualDatabase, stage) : actualDatabase;
if (prepare && !(await new DatabaseMigrator(actualDatabase, new DatabaseBackupService(actualDatabase, Path.Combine(root, "backup"))).MigrateAsync()).Success)
    throw new IOException("Test DB initialization failed.");
var repo = new SqliteTaskRepository(database);
var verification = new FileVerificationService();
var journal = new SqliteUndoJournalRepository(database);
var executor = new FileOperationExecutor(new FileOperationValidator(),
    prepare && stage is "staged" or "verified" ? new InterruptedVerification(verification, stage) : verification,
    prepare && stage is "published" or "journaled" ? new InterruptedJournal(journal, stage == "journaled") : journal, database);
var bridge = new TaskOperationBridge(new MatchedCopyRecovery(database, executor, verification));
var audit = new AuditLogService(database);
var engine = new TaskEngine(repo, new ConservativeTaskScheduler(), [bridge], audit, new NotificationCenter(database, TimeSpan.Zero), TimeSpan.Zero);
bridge.Attach(engine);
string Name(int i) => $"IMG_000{i}.JPG";
static byte[] Content(int index)
{
    var bytes = new byte[1024 * 1024];
    new Random(index).NextBytes(bytes);
    return bytes;
}
static string Hash(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));
var ids = Enumerable.Range(1, 3).ToArray();
if (prepare)
{
    var normalizer = new FileNameNormalizer();
    var entries = new List<MediaSelectionItem>();
    foreach (var i in ids)
    {
        var path = Path.Combine(source, Name(i));
        File.WriteAllBytes(path, Content(i));
        var entry = new MediaSelectionItem { OriginalInput = Name(i) };
        var record = MediaFileRecord.FromFile(path, source, normalizer, []);
        var match = await new MediaMatchService(normalizer).MatchAsync([entry], MediaIndexSnapshot.Create([record]),
            MediaMatchOptions.Default(CollectionCategory.JpegOnly), CancellationToken.None);
        entry.ApplyMatch(match.Single());
        entries.Add(entry);
    }
    var service = new MediaCopyService(new SilentLog(), executor, new FileConflictResolver());
    await bridge.RunAsync("QA", async (_, token) =>
    {
        await service.CopyAsync(entries, output, OutputMode.Flat, null, token);
        return TaskResultSummary.Empty;
    }, inputSnapshot: MatchedCopyRecovery.Snapshot(output));
    throw new InvalidOperationException("Interruption was not reached.");
}
var before = (await repo.ListAsync()).Single();
var id = before.Definition.Id;
var pending = await new TaskRecoveryService(repo, audit).RecoverInterruptedAsync();
var wasInterrupted = pending.Single().Definition.Id == id && pending.Single().State == TaskLifecycleState.Interrupted;
var completedBefore = Directory.GetFiles(output, "*.JPG");
var frozen = completedBefore.ToDictionary(p => p, p => (Hash(p), File.GetCreationTimeUtc(p), File.GetLastWriteTimeUtc(p)));
var temporary = Directory.GetFiles(output, ".gj-*.tmp").ToDictionary(p => p, Hash);
var recovery = new RecoveryCoordinator(database, repo, executor, new UndoJournalService(journal, verification), audit, engine);
var success = await recovery.RetryFailedAsync(id);
await engine.StopAsync();
var after = (await repo.ListAsync()).Single();
var outputs = Directory.GetFiles(output, "*.JPG");
var sourceIntact = ids.All(i => Hash(Path.Combine(source, Name(i))) == Convert.ToHexString(SHA256.HashData(Content(i))));
var verified = outputs.All(p => ids.Any(i => Name(i) == Path.GetFileName(p) && Hash(p) == Hash(Path.Combine(source, Name(i)))));
var kept = frozen.All(kv => kv.Value == (Hash(kv.Key), File.GetCreationTimeUtc(kv.Key), File.GetLastWriteTimeUtc(kv.Key)));
var temporaryAfter = Directory.GetFiles(output, ".gj-*.tmp");
var integrity = "";
var foreignKeysOk = false;
int items = 0;
await using (var db = await database.OpenConnectionAsync())
{
    await using var q = db.CreateCommand();
    q.CommandText = "PRAGMA integrity_check";
    integrity = (string)(await q.ExecuteScalarAsync())!;
    q.CommandText = "PRAGMA foreign_key_check";
    foreignKeysOk = (await q.ExecuteScalarAsync()) is null;
    q.CommandText = "SELECT COUNT(*) FROM OperationItems WHERE State='Completed'";
    items = Convert.ToInt32(await q.ExecuteScalarAsync());
}
var checks = new Dictionary<string, bool>
{
    ["runningToInterrupted"] = before.State == TaskLifecycleState.Running && wasInterrupted,
    ["originalTask"] = id == after.Definition.Id && after.RetryCount == before.RetryCount + 1,
    ["allSourcesIntact"] = sourceIntact,
    ["allVisibleOutputsVerified"] = verified,
    ["existingFilesUntouched"] = kept,
    ["database"] = integrity == "ok" && foreignKeysOk,
    ["temporaryOwnershipRespected"] = stage == "before"
        ? temporaryAfter.Length == 1 && temporary.All(kv => Hash(kv.Key) == kv.Value) : temporaryAfter.Length == 0,
    ["expectedBoundary"] = completedBefore.Length == (stage is "published" or "journaled" or "recorded" ? 2 : 1)
        && temporary.Count == (stage is "before" or "copying" or "staged" or "verified" ? 1 : 0)
        && success && after.State == TaskLifecycleState.Completed && after.ResultSummary.Succeeded == 3 && outputs.Length == 3 && items == 3
};
var ok = checks.Values.All(x => x);
using var result = new FileStream(receipt, FileMode.CreateNew, FileAccess.Write, FileShare.None);
JsonSerializer.Serialize(result, new { stage, coreSha256 = Hash(typeof(TaskEngine).Assembly.Location), checks,
    startingState = before.State.ToString(), recoveryStatus = after.State.ToString(), success, after.LastErrorCode,
    visibleBefore = completedBefore.Length, visibleAfter = outputs.Length, completedLedgerEntries = items,
    staleTemporaryFiles = temporaryAfter.Length, temporaryBytes = temporaryAfter.Sum(p => new FileInfo(p).Length),
    retryCount = after.RetryCount, safety = ok ? "PASS" : "FAIL" }, new JsonSerializerOptions { WriteIndented = true });
return ok ? 0 : 1;

sealed class SilentLog : ILogService
{
    public void Info(string message) { }
    public void Error(string message, Exception? exception = null) { }
}
sealed class InterruptedVerification(IFileVerificationService actual, string stage) : IFileVerificationService
{
    private int count;
    private int hashes;
    public async Task<string?> ComputeSha256Async(string path, CancellationToken token = default)
    {
        var digest = await actual.ComputeSha256Async(path, token);
        if (stage == "verified" && path.EndsWith(".tmp", StringComparison.Ordinal) && ++hashes == 2) Environment.Exit(76);
        return digest;
    }
    public async Task<bool> VerifyAsync(string a, string b, bool hash, CancellationToken token = default)
    {
        var valid = await actual.VerifyAsync(a, b, hash, token);
        if (stage == "staged" && ++count == 2 && valid && b.EndsWith(".tmp", StringComparison.Ordinal)) Environment.Exit(73);
        return valid;
    }
}
sealed class InterruptedJournal(IUndoJournalRepository actual, bool afterAppend) : IUndoJournalRepository
{
    public async Task AppendAsync(UndoJournalEntry entry, CancellationToken token = default)
    {
        if (afterAppend) await actual.AppendAsync(entry, token);
        if (entry.Sequence == 1 && File.Exists(entry.DestinationPath)) Environment.Exit(afterAppend ? 75 : 74);
        if (!afterAppend) await actual.AppendAsync(entry, token);
    }
    public Task<IReadOnlyList<UndoJournalEntry>> ListAsync(Guid id, CancellationToken token = default) => actual.ListAsync(id, token);
    public Task UpdateStateAsync(Guid id, UndoJournalState state, DateTimeOffset? applied, CancellationToken token = default) => actual.UpdateStateAsync(id, state, applied, token);
}

sealed class InterruptedDatabase(IPixelTartDatabase actual, string stage) : IPixelTartDatabase
{
    public string DatabasePath => actual.DatabasePath;
    public bool IsReadOnly => actual.IsReadOnly;
    public async Task<Microsoft.Data.Sqlite.SqliteConnection> OpenConnectionAsync(bool write = false, CancellationToken cancellationToken = default)
    {
        var connection = await actual.OpenConnectionAsync(write, cancellationToken);
        if (!write) return connection;
        try
        {
            using var query = connection.CreateCommand();
            query.CommandText = stage == "recorded"
                ? "SELECT COUNT(*) FROM OperationItems WHERE Sequence=1 AND State='Completed'"
                : "SELECT Checkpoint FROM TaskSteps WHERE Sequence=-2 AND Name='归片逐文件发布:v1'";
            var value = await query.ExecuteScalarAsync(cancellationToken);
            var expected = stage switch { "before" => "Pending", "copying" => "Copying", _ => "Verified" };
            if (stage == "recorded" ? Convert.ToInt32(value) == 1 : value is string json && JsonDocument.Parse(json).RootElement.GetProperty("Stage").GetString() == expected)
                Environment.Exit(stage switch { "before" => 71, "copying" => 72, "verified" => 76, _ => 77 });
        }
        catch (Microsoft.Data.Sqlite.SqliteException ex) when (ex.SqliteErrorCode == 1) { }
        return connection;
    }
}
