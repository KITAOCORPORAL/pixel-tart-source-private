using System.Text.Json;
using RAWSelectionAssistant.Core.Models;
using RAWSelectionAssistant.Core.Services.Database;
using RAWSelectionAssistant.Core.Services.FileOperations;
using RAWSelectionAssistant.Core.Services.Projects;

namespace RAWSelectionAssistant.Core.Services.Tasks;

/// <summary>Replays only explicitly marked matched copies. Never replays UI delegates or moves.</summary>
public sealed class MatchedCopyRecovery(IPixelTartDatabase database, IFileOperationExecutor executor, IFileVerificationService verification)
{
    private const string Marker = "\nmatched-copy:v1";
    private const string StepName = "归片复制清单";
    // File checkpoints occupy the zero-based item positions. The plan must survive them all.
    private const int PlanSequence = int.MaxValue;
    public static string Snapshot(string directory) => $"write-root:{Path.GetFullPath(directory)}{Marker}";
    internal static bool IsMarked(TaskDefinition task) => task.Type == "ExistingOperation" && task.InputSnapshot.EndsWith(Marker, StringComparison.Ordinal);

    internal static async Task<FileOperationPlan> FreezeAsync(FileOperationPlan plan, TaskExecutionContext context,
        IProgress<OperationProgress>? progress, CancellationToken token)
    {
        var hash = new FileVerificationService();
        var items = new List<FileOperationItem>(plan.Items.Count);
        foreach (var item in plan.Items)
        {
            token.ThrowIfCancellationRequested();
            progress?.Report(new OperationProgress("核对归片原件", Path.GetFileName(item.SourcePath), items.Count, plan.Items.Count, 0));
            using var source = File.OpenHandle(item.SourcePath, FileMode.Open, FileAccess.Read, FileShare.Read);
            var digest = await hash.ComputeSha256Async(item.SourcePath, token).ConfigureAwait(false);
            items.Add(item with { OptionalSourceHash = digest, OptionalSourceIdentity = FilePublicationEvidence.Identity(source) });
        }
        plan = plan with { Items = items, ProjectId = context.Definition.ProjectId };
        ValidatePlan(plan, context.Definition);
        await context.SafeBoundaryAsync(StepName, PlanSequence, JsonSerializer.Serialize(plan), token).ConfigureAwait(false);
        return plan;
    }

    internal async Task<TaskExecutionResult> RetryAsync(TaskExecutionContext context, CancellationToken token)
    {
        // SQLite async methods can complete synchronously. Do not run a large manifest
        // or filesystem preflight on the Dispatcher that invoked the retry command.
        await Task.CompletedTask.ConfigureAwait(ConfigureAwaitOptions.ForceYielding);
        token.ThrowIfCancellationRequested();
        FileOperationPlan plan;
        IReadOnlyList<FileOperationItem> remaining;
        try
        {
            (plan, remaining) = await CheckAsync(context.Definition, token).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or JsonException or ArgumentException or NotSupportedException or FormatException or OverflowException)
        {
            return new(TaskLifecycleState.Failed, TaskResultSummary.Empty, ErrorCodeCatalog.CheckpointInvalid,
                ex is InvalidDataException ? ex.Message : "无法核验归片清单或文件，请确认原片及输出盘在线，再重试。");
        }

        var done = plan.Items.Count - remaining.Count;
        var bytes = plan.EstimatedBytes - remaining.Sum(x => x.ExpectedSourceSize!.Value);
        TaskResultSummary Combine(TaskResultSummary s) => s with
        {
            Total = plan.Items.Count, Succeeded = done + s.Succeeded,
            BytesProcessed = bytes + s.BytesProcessed, BytesWritten = bytes + s.BytesWritten
        };
        var summary = Combine(TaskResultSummary.Empty);
        if (remaining.Count > 0)
        {
            var progress = new AwaitableProgress<(double Progress, string CurrentFile, TaskResultSummary Summary)>(value =>
                context.ReportProgressAsync((done + value.Progress * remaining.Count / 100) * 100 / plan.Items.Count,
                    "继续归片", value.CurrentFile, Combine(value.Summary), token));
            try
            {
                var result = await executor.ExecuteAsync(plan with { Items = remaining, EstimatedBytes = plan.EstimatedBytes - bytes },
                    context.SafeBoundaryAsync, progress, token).ConfigureAwait(false);
                summary = Combine(result.Summary);
            }
            finally { await progress.DrainAsync().ConfigureAwait(false); }
        }
        if (summary.Succeeded != plan.Items.Count)
            return new(summary.Succeeded > 0 ? TaskLifecycleState.PartiallyCompleted : TaskLifecycleState.Failed,
                summary, ErrorCodeCatalog.DestinationNotWritable, "仍有文件未完成归片，请核对文件与输出目录。");
        await context.ReportProgressAsync(100, "归片文件已核对", null, summary, token).ConfigureAwait(false);
        return TaskExecutionResult.Completed(summary);
    }

    private async Task<(FileOperationPlan, IReadOnlyList<FileOperationItem>)> CheckAsync(TaskDefinition task, CancellationToken token)
    {
        FileOperationPlan plan;
        var completed = new HashSet<int>();
        var observed = new HashSet<int>();
        await using (var connection = await database.OpenConnectionAsync(cancellationToken: token).ConfigureAwait(false))
        {
            await using var command = connection.CreateCommand();
            command.CommandText = "SELECT Checkpoint FROM TaskSteps WHERE TaskId=$task AND Sequence=$sequence AND Name=$name AND State='Completed'";
            command.Parameters.AddWithValue("$task", task.Id.ToString("D"));
            command.Parameters.AddWithValue("$sequence", PlanSequence);
            command.Parameters.AddWithValue("$name", StepName);
            if (await command.ExecuteScalarAsync(token).ConfigureAwait(false) is not string json || JsonSerializer.Deserialize<FileOperationPlan>(json) is not { } parsed)
                throw InvalidPlan();
            plan = parsed;
            ValidatePlan(plan, task);
            command.CommandText = """
                SELECT Sequence,Id,SourcePath,DestinationPath,OperationType,OptionalSourceHash,State,ActualOutputSize,OptionalOutputHash
                FROM OperationItems WHERE TaskId=$task
                """;
            await using var reader = await command.ExecuteReaderAsync(token).ConfigureAwait(false);
            while (await reader.ReadAsync(token).ConfigureAwait(false))
            {
                var n = reader.GetInt32(0);
                if ((uint)n >= (uint)plan.Items.Count || !observed.Add(n)) throw InvalidPlan();
                var item = plan.Items[n];
                if (reader.GetString(1) != item.Id.ToString("D") || reader.GetString(2) != item.SourcePath ||
                    reader.GetString(3) != item.DestinationPath || reader.GetString(4) != nameof(FileOperationType.Copy) ||
                    reader.IsDBNull(5) || reader.GetString(5) != item.OptionalSourceHash) throw InvalidPlan();
                if (reader.GetString(6) != nameof(FileOperationItemState.Completed)) continue;
                if (reader.IsDBNull(7) || reader.GetInt64(7) != item.ExpectedSourceSize || reader.IsDBNull(8) ||
                    reader.GetString(8) != item.OptionalSourceHash || !completed.Add(n)) throw InvalidPlan();
            }
        }

        // Finish preflight for the entire manifest before publishing any more files.
        var remaining = new List<FileOperationItem>();
        var adopt = new List<(FileOperationItem Item, FilePublicationEvidence Evidence)>();
        var discard = new List<(FileOperationItem Item, FilePublicationEvidence Evidence)>();
        foreach (var item in plan.Items)
        {
            token.ThrowIfCancellationRequested();
            var done = completed.Contains(item.Sequence);
            var evidence = await FilePublicationEvidence.LoadAsync(database, task.Id, item.Sequence, token).ConfigureAwait(false);
            if (evidence is not null && (evidence.TaskId != task.Id || evidence.PlanId != plan.PlanId || evidence.ItemId != item.Id ||
                evidence.Sequence != item.Sequence || evidence.Source != item.SourcePath || evidence.Destination != item.DestinationPath ||
                (item.OptionalSourceIdentity is not null && evidence.SourceId != item.OptionalSourceIdentity) ||
                evidence.Nonce is not { Length: 64 } || !evidence.Nonce.All(char.IsAsciiHexDigit) ||
                string.IsNullOrWhiteSpace(evidence.Temporary) || !Path.IsPathFullyQualified(evidence.Temporary) ||
                evidence.Size != item.ExpectedSourceSize || Path.GetDirectoryName(evidence.Temporary) != Path.GetDirectoryName(item.DestinationPath) ||
                !Path.GetFileName(evidence.Temporary).StartsWith(".gj-", StringComparison.Ordinal) || !evidence.Temporary.EndsWith(".tmp", StringComparison.Ordinal))) throw InvalidPlan();
            if (done && evidence is { HasOwnership: true })
            {
                using var lease = File.OpenHandle(item.DestinationPath, FileMode.Open, FileAccess.Read, FileShare.Read);
                if (!evidence.Owns(item.DestinationPath, lease)) throw new InvalidDataException($"{Path.GetFileName(item.DestinationPath)} 已复制文件身份有变化，请人工核对。");
            }
            if (!done && Path.Exists(item.DestinationPath) && evidence is not null && evidence.Hash == item.OptionalSourceHash)
            {
                if (!observed.Contains(item.Sequence)) throw InvalidPlan();
                using var lease = File.OpenHandle(item.DestinationPath, FileMode.Open, FileAccess.Read, FileShare.Read);
                if (!evidence.Owns(item.DestinationPath, lease)) throw new InvalidDataException($"{Path.GetFileName(item.DestinationPath)} 的任务归属无法证明，请人工核对。");
                adopt.Add((item, evidence));
                done = true;
            }
            var file = new FileInfo(done ? item.DestinationPath : item.SourcePath);
            if (!done && item.OptionalSourceIdentity is not null)
            {
                using var source = File.OpenHandle(item.SourcePath, FileMode.Open, FileAccess.Read, FileShare.Read);
                if (FilePublicationEvidence.Identity(source) != item.OptionalSourceIdentity) throw new InvalidDataException($"{file.Name} 原片身份已变化，请人工核对。");
            }
            if (!done && Path.Exists(item.DestinationPath))
                throw new InvalidDataException($"{Path.GetFileName(item.DestinationPath)} 已被占用，请先核对现有文件。不会覆盖或另外编号。");
            if (!file.Exists || file.Length != item.ExpectedSourceSize || (!done && file.LastWriteTimeUtc != item.ExpectedSourceModifiedAt!.Value.UtcDateTime) ||
                await verification.ComputeSha256Async(file.FullName, token).ConfigureAwait(false) != item.OptionalSourceHash)
                throw new InvalidDataException($"{file.Name} {(done ? "已复制文件" : "原片")}缺失或有变化，请核对后重试。");
            if (!done) remaining.Add(item);
            if (!done && evidence is not null && Path.Exists(evidence.Temporary))
            {
                using var lease = File.OpenHandle(evidence.Temporary, FileMode.Open, FileAccess.Read, FileShare.Read);
                if (evidence.Owns(evidence.Temporary, lease)) discard.Add((item, evidence));
                // Foreign or unproven temporary files are deliberately left in place.
            }
        }
        // Only after every item passed preflight, repair the missing records.
        foreach (var (item, evidence) in adopt)
        {
            using var lease = File.OpenHandle(item.DestinationPath, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (!evidence.Owns(item.DestinationPath, lease) || await verification.ComputeSha256Async(item.DestinationPath, token).ConfigureAwait(false) != item.OptionalSourceHash)
                throw InvalidPlan();
            await RepairRecordsAsync(task.Id, item, evidence, token).ConfigureAwait(false);
        }
        foreach (var (item, evidence) in discard)
        {
            // Same handle ownership check as undo. Partial bytes are disposable only
            // when the original random ownership stream and file ID both survived.
            FilePublicationEvidence.DeleteTemporary(evidence);
        }
        return (plan, remaining);
    }

    private async Task RepairRecordsAsync(Guid taskId, FileOperationItem item, FilePublicationEvidence evidence, CancellationToken token)
    {
        await using var connection = await database.OpenConnectionAsync(write: true, token).ConfigureAwait(false);
        await using var transaction = await connection.BeginTransactionAsync(token).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.Transaction = (Microsoft.Data.Sqlite.SqliteTransaction)transaction;
        command.CommandText = """
            SELECT COUNT(*) FROM UndoJournals WHERE TaskId=$task AND Sequence=$sequence
            AND (Id IS NOT $id OR ReverseOperation IS NOT 'DeleteCreatedOutput' OR SourcePath IS NOT $source OR DestinationPath IS NOT $destination
            OR ExpectedCurrentSize IS NOT $size OR ExpectedCurrentHash IS NOT $hash OR Preconditions IS NOT $precondition OR State IS NOT 'Pending');
            """;
        command.Parameters.AddWithValue("$task", taskId.ToString("D"));
        command.Parameters.AddWithValue("$sequence", item.Sequence);
        command.Parameters.AddWithValue("$id", item.Id.ToString("D"));
        command.Parameters.AddWithValue("$source", item.SourcePath);
        command.Parameters.AddWithValue("$destination", item.DestinationPath);
        command.Parameters.AddWithValue("$size", evidence.Size);
        command.Parameters.AddWithValue("$hash", evidence.Hash!);
        command.Parameters.AddWithValue("$precondition", evidence.UndoPrecondition);
        command.Parameters.AddWithValue("$at", DateTimeOffset.UtcNow.ToString("O"));
        if (Convert.ToInt32(await command.ExecuteScalarAsync(token).ConfigureAwait(false)) != 0) throw InvalidPlan();
        command.CommandText = """
            INSERT OR IGNORE INTO UndoJournals(Id,TaskId,Sequence,ReverseOperation,SourcePath,DestinationPath,ExpectedCurrentSize,ExpectedCurrentHash,Preconditions,State,CreatedAt)
            VALUES($id,$task,$sequence,'DeleteCreatedOutput',$source,$destination,$size,$hash,$precondition,'Pending',$at);
            UPDATE OperationItems SET ActualOutputSize=$size,OptionalOutputHash=$hash,State='Completed',ErrorCode=NULL,CompletedAt=$at
            WHERE TaskId=$task AND Sequence=$sequence AND Id=$id;
            """;
        await command.ExecuteNonQueryAsync(token).ConfigureAwait(false);
        await transaction.CommitAsync(token).ConfigureAwait(false);
        await evidence.SaveAsync(database, "Recorded", token).ConfigureAwait(false);
    }

    private static void ValidatePlan(FileOperationPlan plan, TaskDefinition task)
    {
        if (plan.SchemaVersion != 1 || plan.TaskId != task.Id || plan.ProjectId != task.ProjectId || plan.PlanId == Guid.Empty ||
            plan.OperationType != FileOperationType.Copy || plan.AllowSourceAndDestinationRootSame || plan.Items is not { Count: > 0 } ||
            !Path.IsPathFullyQualified(plan.DestinationRoot) || !Path.IsPathFullyQualified(plan.SourceRoot) ||
            !Snapshot(plan.DestinationRoot).Equals(task.InputSnapshot, StringComparison.OrdinalIgnoreCase)) throw InvalidPlan();
        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(plan.DestinationRoot));
        if (!Path.EndsInDirectorySeparator(root)) root += Path.DirectorySeparatorChar;
        var ids = new HashSet<Guid>();
        var sources = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var destinations = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        long total = 0;
        foreach (var item in plan.Items)
        {
            if (item is null || item.Id == Guid.Empty || item.Sequence != ids.Count || !ids.Add(item.Id) ||
                item.OperationType != FileOperationType.Copy || item.ExpectedSourceSize is null or < 0 || item.ExpectedSourceModifiedAt is null ||
                item.OptionalSourceHash is not { Length: 64 } digest || !digest.All(char.IsAsciiHexDigit) ||
                !Path.IsPathFullyQualified(item.SourcePath) || !Path.IsPathFullyQualified(item.DestinationPath) ||
                !Path.GetFullPath(item.DestinationPath).StartsWith(root, StringComparison.OrdinalIgnoreCase) ||
                !sources.Add(Path.GetFullPath(item.SourcePath)) || !destinations.Add(Path.GetFullPath(item.DestinationPath))) throw InvalidPlan();
            ManagedExportFiles.RejectLinks(item.SourcePath);
            ManagedExportFiles.RejectLinks(item.DestinationPath);
            total = checked(total + item.ExpectedSourceSize.Value);
        }
        if (total != plan.EstimatedBytes || sources.Overlaps(destinations)) throw InvalidPlan();
    }

    private static InvalidDataException InvalidPlan() => new("归片清单缺失或不一致，请核对原件和已有输出后重新匹配。");
}
