using Microsoft.Data.Sqlite;
using RAWSelectionAssistant.Core.Models;
using RAWSelectionAssistant.Core.Services.Database;

namespace RAWSelectionAssistant.Core.Services.FileOperations;

public sealed class FileOperationExecutor(
    IFileOperationValidator validator,
    IFileVerificationService verification,
    IUndoJournalRepository undoRepository,
    IPixelTartDatabase database) : IFileOperationExecutor
{
    public async Task<FileOperationExecutionResult> ExecuteAsync(FileOperationPlan plan, Func<string, int, string?, CancellationToken, Task>? safeBoundary = null, IProgress<(double Progress, string CurrentFile, TaskResultSummary Summary)>? progress = null, CancellationToken cancellationToken = default)
    {
        await EnsureTaskRecordAsync(plan, cancellationToken).ConfigureAwait(false);
        var validation = await validator.ValidateAsync(plan, cancellationToken).ConfigureAwait(false);
        var planIssues = validation.Issues.Where(x => x.ItemId is null).ToArray();
        if (planIssues.Length > 0)
        {
            var issues = planIssues.Select(issue => new FileOperationItemResult(Guid.Empty, issue.RequiresAttention ? FileOperationItemState.NeedsAttention : FileOperationItemState.Failed, null, 0, null, issue.ErrorCode, issue.Message)).ToArray();
            var summary = new TaskResultSummary(plan.Items.Count, 0, issues.Count(x => x.State == FileOperationItemState.Failed), 0, 0, issues.Count(x => x.State == FileOperationItemState.NeedsAttention), 0, 0);
            return new(summary, issues);
        }

        var itemIssues = validation.Issues.Where(x => x.ItemId is not null).GroupBy(x => x.ItemId!.Value).ToDictionary(x => x.Key, x => x.First());
        var results = itemIssues.Select(pair => new FileOperationItemResult(pair.Key, pair.Value.RequiresAttention ? FileOperationItemState.NeedsAttention : FileOperationItemState.Failed, null, 0, null, pair.Value.ErrorCode, pair.Value.Message)).ToList();
        long processed = 0;
        long written = 0;
        foreach (var item in plan.Items.OrderBy(x => x.Sequence))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (itemIssues.ContainsKey(item.Id)) continue;
            if (safeBoundary is not null)
                await safeBoundary("文件操作", item.Sequence, item.Id.ToString("D"), cancellationToken).ConfigureAwait(false);
            var result = await ExecuteItemAsync(plan, item, cancellationToken).ConfigureAwait(false);
            results.Add(result);
            processed += item.ExpectedSourceSize ?? 0;
            written += result.BytesWritten;
            var summary = BuildSummary(plan.Items.Count, results, processed, written);
            progress?.Report((plan.Items.Count == 0 ? 100 : results.Count * 100d / plan.Items.Count, Path.GetFileName(item.SourcePath), summary));
        }
        return new(BuildSummary(plan.Items.Count, results, processed, written), results);
    }

    private async Task<FileOperationItemResult> ExecuteItemAsync(FileOperationPlan plan, FileOperationItem item, CancellationToken cancellationToken)
    {
        var taskId = plan.TaskId;
        var destination = item.DestinationPath;
        var committed = false;
        try
        {
            await SaveItemStateAsync(taskId, item, FileOperationItemState.Running, null, null, cancellationToken).ConfigureAwait(false);
            var sourceInfo = new FileInfo(item.SourcePath);
            if (!sourceInfo.Exists) throw new FileNotFoundException("Source file not found.", item.SourcePath);
            var originalSize = sourceInfo.Length;
            var originalModified = sourceInfo.LastWriteTimeUtc;
            var sourceHash = item.OptionalSourceHash;
            var verifyHash = item.OperationType == FileOperationType.Move || !string.IsNullOrWhiteSpace(sourceHash);
            if (verifyHash && string.IsNullOrWhiteSpace(sourceHash)) sourceHash = await verification.ComputeSha256Async(item.SourcePath, cancellationToken).ConfigureAwait(false);
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            var move = item.OperationType == FileOperationType.Move;
            FilePublicationEvidence? evidence = null;
            async Task Observe(string temporary, string? sourceId, string? fileId, string? hash, string stage)
            {
                if (sourceId is not null && item.OptionalSourceIdentity is not null && sourceId != item.OptionalSourceIdentity)
                    throw new IOException(ErrorCodeCatalog.SourceChanged);
                evidence ??= new(taskId, plan.PlanId, item.Id, item.Sequence, item.SourcePath, destination,
                    temporary, sourceId, fileId, Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32)), originalSize, null, stage);
                evidence = evidence with { SourceId = sourceId ?? evidence.SourceId, FileId = fileId ?? evidence.FileId, Hash = hash ?? evidence.Hash };
                if (stage == "Copying") evidence = evidence with { HasOwnership = evidence.Stamp() };
                await evidence.SaveAsync(database, stage, cancellationToken).ConfigureAwait(false);
            }
            var destinationHash = await VerifiedFilePublication.CopyAsync(item.SourcePath, destination,
                verification, verifyHash, sourceHash, originalSize, originalModified, cancellationToken,
                !move && !string.IsNullOrEmpty(item.OptionalSourceHash) ? Observe : null,
                () => evidence).ConfigureAwait(false);
            // Commit one verified output at a time. A late cancellation must never
            // delete the last copy, or interrupt its undo and completion records.
            committed = true;
            if (evidence is not null) await evidence.SaveAsync(database, "Published", CancellationToken.None).ConfigureAwait(false);
            var entry = new UndoJournalEntry(evidence is null ? Guid.NewGuid() : item.Id, taskId, item.Sequence,
                move ? FileOperationType.Move : FileOperationType.DeleteCreatedOutput,
                move ? destination : item.SourcePath, move ? item.SourcePath : destination,
                originalSize, destinationHash,
                evidence?.UndoPrecondition ?? (move ? "destination unchanged; original path absent" : "output created by task and unchanged"),
                UndoJournalState.Pending, DateTimeOffset.UtcNow);
            await undoRepository.AppendAsync(entry, CancellationToken.None).ConfigureAwait(false);
            if (evidence is not null) await evidence.SaveAsync(database, "Journaled", CancellationToken.None).ConfigureAwait(false);
            if (move)
                await VerifiedFilePublication.RemoveSourceAsync(item.SourcePath, destination, destinationHash, verification).ConfigureAwait(false);
            await SaveItemStateAsync(taskId, item, FileOperationItemState.Completed, destinationHash, null, CancellationToken.None).ConfigureAwait(false);
            if (evidence is not null) await evidence.SaveAsync(database, "Recorded", CancellationToken.None).ConfigureAwait(false);
            return new(item.Id, FileOperationItemState.Completed, destination, originalSize, destinationHash, null, null);
        }
        catch (OperationCanceledException)
        {
            var state = committed ? FileOperationItemState.NeedsAttention : FileOperationItemState.Cancelled;
            await SaveItemStateAsync(taskId, item, state, null, ErrorCodeCatalog.CancelledByUser, CancellationToken.None).ConfigureAwait(false);
            throw;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            var code = Map(ex);
            var state = committed ? FileOperationItemState.NeedsAttention : FileOperationItemState.Failed;
            await SaveItemStateAsync(taskId, item, state, null, code, CancellationToken.None).ConfigureAwait(false);
            return new(item.Id, state, committed ? destination : null, 0, null, code, ex.Message);
        }
    }

    private async Task SaveItemStateAsync(Guid taskId, FileOperationItem item, FileOperationItemState state, string? outputHash, string? errorCode, CancellationToken cancellationToken)
    {
        await using var connection = await database.OpenConnectionAsync(write: true, cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO OperationItems(Id,TaskId,Sequence,SourcePath,DestinationPath,OperationType,ConflictPolicy,ExpectedSourceSize,ExpectedSourceModifiedAt,OptionalSourceHash,ActualOutputSize,OptionalOutputHash,State,ErrorCode,StartedAt,CompletedAt)
            VALUES($id,$task,$sequence,$source,$destination,$operation,$policy,$expectedSize,$expectedModified,$sourceHash,$actualSize,$outputHash,$state,$error,$started,$completed)
            ON CONFLICT(TaskId,Sequence) DO UPDATE SET DestinationPath=excluded.DestinationPath,ActualOutputSize=excluded.ActualOutputSize,OptionalOutputHash=excluded.OptionalOutputHash,State=excluded.State,ErrorCode=excluded.ErrorCode,CompletedAt=excluded.CompletedAt;
            """;
        command.Parameters.AddWithValue("$id", item.Id.ToString("D"));
        command.Parameters.AddWithValue("$task", taskId.ToString("D"));
        command.Parameters.AddWithValue("$sequence", item.Sequence);
        command.Parameters.AddWithValue("$source", item.SourcePath);
        command.Parameters.AddWithValue("$destination", item.DestinationPath);
        command.Parameters.AddWithValue("$operation", item.OperationType.ToString());
        command.Parameters.AddWithValue("$policy", item.ConflictPolicy.ToString());
        command.Parameters.AddWithValue("$expectedSize", (object?)item.ExpectedSourceSize ?? DBNull.Value);
        command.Parameters.AddWithValue("$expectedModified", (object?)item.ExpectedSourceModifiedAt?.ToString("O") ?? DBNull.Value);
        command.Parameters.AddWithValue("$sourceHash", (object?)item.OptionalSourceHash ?? DBNull.Value);
        command.Parameters.AddWithValue("$actualSize", state == FileOperationItemState.Completed && File.Exists(item.DestinationPath) ? new FileInfo(item.DestinationPath).Length : DBNull.Value);
        command.Parameters.AddWithValue("$outputHash", (object?)outputHash ?? DBNull.Value);
        command.Parameters.AddWithValue("$state", state.ToString());
        command.Parameters.AddWithValue("$error", (object?)errorCode ?? DBNull.Value);
        command.Parameters.AddWithValue("$started", DateTimeOffset.UtcNow.ToString("O"));
        command.Parameters.AddWithValue("$completed", state is FileOperationItemState.Completed or FileOperationItemState.Failed or FileOperationItemState.Cancelled ? DateTimeOffset.UtcNow.ToString("O") : DBNull.Value);
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    private async Task EnsureTaskRecordAsync(FileOperationPlan plan, CancellationToken cancellationToken)
    {
        await using var connection = await database.OpenConnectionAsync(write: true, cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT OR IGNORE INTO Tasks(Id,ProjectId,Type,DisplayName,State,Progress,CurrentStep,CreatedAt,StartedAt,CompletedAt,LastUpdatedAt,LastErrorCode,LastErrorMessage,RetryCount,InputSnapshot,ResultSummary,Priority,MaximumRetryCount,OperationPlanId)
            VALUES($id,$project,'FileOperation','文件操作','Running',0,'准备文件',$created,$created,NULL,$created,NULL,NULL,0,$input,NULL,1,3,$plan);
            """;
        command.Parameters.AddWithValue("$id", plan.TaskId.ToString("D"));
        command.Parameters.AddWithValue("$project", (object?)plan.ProjectId?.ToString("D") ?? DBNull.Value);
        command.Parameters.AddWithValue("$created", plan.CreatedAt.ToString("O"));
        command.Parameters.AddWithValue("$input", $"write-root:{plan.DestinationRoot}");
        command.Parameters.AddWithValue("$plan", plan.PlanId.ToString("D"));
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    private static TaskResultSummary BuildSummary(int total, IReadOnlyList<FileOperationItemResult> results, long processed, long written) => new(total,
        results.Count(x => x.State == FileOperationItemState.Completed), results.Count(x => x.State == FileOperationItemState.Failed), results.Count(x => x.State == FileOperationItemState.Skipped), results.Count(x => x.State == FileOperationItemState.Cancelled), results.Count(x => x.State == FileOperationItemState.NeedsAttention), processed, written);
    private static string Map(Exception ex) => ex switch
    {
        UnauthorizedAccessException => ErrorCodeCatalog.PermissionDenied,
        FileNotFoundException or DirectoryNotFoundException => ErrorCodeCatalog.SourceNotFound,
        InvalidDataException => ErrorCodeCatalog.HashMismatch,
        IOException io when io.Message.Contains(ErrorCodeCatalog.SourceChanged, StringComparison.Ordinal) => ErrorCodeCatalog.SourceChanged,
        IOException io when io.HResult == unchecked((int)0x80070020) => ErrorCodeCatalog.FileLocked,
        IOException => ErrorCodeCatalog.DestinationNotWritable,
        _ => ErrorCodeCatalog.DestinationNotWritable
    };
}

public sealed class UndoJournalService(IUndoJournalRepository repository, IFileVerificationService verification) : IUndoJournalService
{
    public async Task<TaskResultSummary> UndoAsync(Guid taskId, CancellationToken cancellationToken = default)
    {
        var entries = await repository.ListAsync(taskId, cancellationToken).ConfigureAwait(false);
        var succeeded = 0;
        var failed = 0;
        var attention = 0;
        long bytes = 0;
        foreach (var entry in entries.Where(x => x.State == UndoJournalState.Pending))
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                var currentPath = entry.ReverseOperation == FileOperationType.DeleteCreatedOutput ? entry.DestinationPath : entry.SourcePath;
                if (!File.Exists(currentPath) || entry.ExpectedCurrentSize is long size && new FileInfo(currentPath).Length != size ||
                    !string.IsNullOrWhiteSpace(entry.ExpectedCurrentHash) && !string.Equals(entry.ExpectedCurrentHash, await verification.ComputeSha256Async(currentPath, cancellationToken).ConfigureAwait(false), StringComparison.OrdinalIgnoreCase))
                {
                    attention++;
                    await repository.UpdateStateAsync(entry.Id, UndoJournalState.Rejected, null, cancellationToken).ConfigureAwait(false);
                    continue;
                }
                bytes += new FileInfo(currentPath).Length;
                if (entry.ReverseOperation == FileOperationType.DeleteCreatedOutput)
                {
                    if (FilePublicationEvidence.IsOwnedUndo(entry.Preconditions) && !FilePublicationEvidence.DeleteOwned(entry))
                    {
                        attention++;
                        await repository.UpdateStateAsync(entry.Id, UndoJournalState.Rejected, null, cancellationToken).ConfigureAwait(false);
                        continue;
                    }
                    if (!FilePublicationEvidence.IsOwnedUndo(entry.Preconditions)) File.Delete(currentPath);
                }
                else if (entry.ReverseOperation is FileOperationType.Move or FileOperationType.Rename)
                {
                    if (File.Exists(entry.DestinationPath) || Directory.Exists(entry.DestinationPath))
                    {
                        attention++;
                        await repository.UpdateStateAsync(entry.Id, UndoJournalState.Rejected, null, cancellationToken).ConfigureAwait(false);
                        continue;
                    }
                    Directory.CreateDirectory(Path.GetDirectoryName(entry.DestinationPath)!);
                    var restoredHash = await VerifiedFilePublication.CopyAsync(entry.SourcePath, entry.DestinationPath,
                        verification, true, entry.ExpectedCurrentHash, entry.ExpectedCurrentSize, null, cancellationToken).ConfigureAwait(false);
                    await VerifiedFilePublication.RemoveSourceAsync(entry.SourcePath, entry.DestinationPath, restoredHash, verification).ConfigureAwait(false);
                }
                succeeded++;
                await repository.UpdateStateAsync(entry.Id, UndoJournalState.Applied, DateTimeOffset.UtcNow, CancellationToken.None).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
            {
                failed++;
                await repository.UpdateStateAsync(entry.Id, UndoJournalState.Failed, null, cancellationToken).ConfigureAwait(false);
            }
        }
        return new(entries.Count, succeeded, failed, 0, 0, attention, bytes, 0);
    }

    public async Task<TaskResultSummary> UndoFileAsync(Guid taskId, string destinationPath, CancellationToken cancellationToken = default)
    {
        var fullDestination = Path.GetFullPath(destinationPath);
        var entries = await repository.ListAsync(taskId, cancellationToken).ConfigureAwait(false);
        var entry = entries.FirstOrDefault(item => item.State == UndoJournalState.Pending && item.ReverseOperation == FileOperationType.DeleteCreatedOutput &&
            string.Equals(Path.GetFullPath(item.DestinationPath), fullDestination, StringComparison.OrdinalIgnoreCase));
        if (entry is null) return new(1, 0, 0, 0, 0, 1, 0, 0);
        try
        {
            if (!File.Exists(fullDestination) || entry.ExpectedCurrentSize is long size && new FileInfo(fullDestination).Length != size ||
                !string.IsNullOrWhiteSpace(entry.ExpectedCurrentHash) && !string.Equals(entry.ExpectedCurrentHash, await verification.ComputeSha256Async(fullDestination, cancellationToken).ConfigureAwait(false), StringComparison.OrdinalIgnoreCase))
            {
                await repository.UpdateStateAsync(entry.Id, UndoJournalState.Rejected, null, cancellationToken).ConfigureAwait(false);
                return new(1, 0, 0, 0, 0, 1, 0, 0);
            }
            var bytes = new FileInfo(fullDestination).Length;
            if (FilePublicationEvidence.IsOwnedUndo(entry.Preconditions) && !FilePublicationEvidence.DeleteOwned(entry))
            {
                await repository.UpdateStateAsync(entry.Id, UndoJournalState.Rejected, null, cancellationToken).ConfigureAwait(false);
                return new(1, 0, 0, 0, 0, 1, 0, 0);
            }
            if (!FilePublicationEvidence.IsOwnedUndo(entry.Preconditions)) File.Delete(fullDestination);
            await repository.UpdateStateAsync(entry.Id, UndoJournalState.Applied, DateTimeOffset.UtcNow, CancellationToken.None).ConfigureAwait(false);
            return new(1, 1, 0, 0, 0, 0, bytes, 0);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            await repository.UpdateStateAsync(entry.Id, UndoJournalState.Failed, null, cancellationToken).ConfigureAwait(false);
            return new(1, 0, 1, 0, 0, 0, 0, 0);
        }
    }

    public async Task<bool> AbandonFileAsync(Guid taskId, string destinationPath, CancellationToken cancellationToken = default)
    {
        var fullDestination = Path.GetFullPath(destinationPath);
        var entries = await repository.ListAsync(taskId, cancellationToken).ConfigureAwait(false);
        var entry = entries.FirstOrDefault(item => item.State == UndoJournalState.Pending && item.ReverseOperation == FileOperationType.DeleteCreatedOutput &&
            string.Equals(Path.GetFullPath(item.DestinationPath), fullDestination, StringComparison.OrdinalIgnoreCase));
        if (entry is null) return false;
        await repository.UpdateStateAsync(entry.Id, UndoJournalState.Rejected, DateTimeOffset.UtcNow, cancellationToken).ConfigureAwait(false);
        return true;
    }
}

// A reader of the destination must never see a partially written photograph.
// Share the same no-overwrite publication boundary with reverse moves.
internal static class VerifiedFilePublication
{
    public static async Task<string> CopyAsync(string sourcePath, string destinationPath,
        IFileVerificationService verification, bool verifyHash, string? expectedHash,
        long? expectedSize, DateTime? expectedModifiedUtc, CancellationToken token,
        Func<string, string?, string?, string?, string, Task>? observe = null,
        Func<FilePublicationEvidence?>? ownership = null)
    {
        var directory = Path.GetDirectoryName(Path.GetFullPath(destinationPath))!;
        var temporary = Path.Combine(directory, $".gj-{Guid.NewGuid():N}.tmp");
        var owned = false;
        const int buffer = 262144;
        await using var source = new FileStream(sourcePath, FileMode.Open, FileAccess.Read, FileShare.Read,
            buffer, FileOptions.Asynchronous | FileOptions.SequentialScan);
        if ((expectedSize is long size && source.Length != size) ||
            (expectedModifiedUtc is DateTime modified && Math.Abs((File.GetLastWriteTimeUtc(source.SafeFileHandle) - modified).TotalSeconds) > 1))
            throw new IOException(ErrorCodeCatalog.SourceChanged);
        try
        {
            if (observe is not null) await observe(temporary, FilePublicationEvidence.Identity(source.SafeFileHandle), null, null, "Pending").ConfigureAwait(false);
            await using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                buffer, FileOptions.Asynchronous | FileOptions.SequentialScan | FileOptions.WriteThrough))
            {
                owned = true;
                if (observe is not null) await observe(temporary, null, FilePublicationEvidence.Identity(output.SafeFileHandle), null, "Copying").ConfigureAwait(false);
                await source.CopyToAsync(output, buffer, token).ConfigureAwait(false);
                await output.FlushAsync(token).ConfigureAwait(false);
                output.Flush(true);
            }
            if (observe is not null) await observe(temporary, null, null, null, "TemporaryWritten").ConfigureAwait(false);
            if (!await verification.VerifyAsync(sourcePath, temporary, verifyHash, token).ConfigureAwait(false))
                throw new InvalidDataException(ErrorCodeCatalog.HashMismatch);
            var verifiedModifiedUtc = File.GetLastWriteTimeUtc(temporary);
            var hash = await verification.ComputeSha256Async(temporary, token).ConfigureAwait(false);
            if (string.IsNullOrEmpty(hash)) throw new InvalidDataException(ErrorCodeCatalog.HashMismatch);
            if (!string.IsNullOrEmpty(expectedHash) && !string.Equals(hash, expectedHash, StringComparison.OrdinalIgnoreCase))
                throw new IOException(ErrorCodeCatalog.SourceChanged);
            if (observe is not null) await observe(temporary, null, null, hash, "Verified").ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            if (ownership?.Invoke() is { } evidence)
                await evidence.PublishAsync(destinationPath, hash, verifiedModifiedUtc, token).ConfigureAwait(false);
            else File.Move(temporary, destinationPath, overwrite: false);
            owned = false;
            return hash;
        }
        finally
        {
            if (owned)
            {
                if (ownership?.Invoke() is { } evidence)
                {
                    if (evidence.HasOwnership) FilePublicationEvidence.DeleteTemporary(evidence);
                    // A tracked temporary without ownership proof remains for review.
                }
                else File.Delete(temporary);
            }
        }
    }

    public static async Task RemoveSourceAsync(string source, string destination, string committedHash,
        IFileVerificationService verification)
    {
        // The journal write can yield to another process. Keep a read lease on the
        // published copy and revalidate both paths before removing a move source.
        using var target = File.OpenHandle(destination, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (!string.Equals(committedHash, await verification.ComputeSha256Async(destination).ConfigureAwait(false), StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(committedHash, await verification.ComputeSha256Async(source).ConfigureAwait(false), StringComparison.OrdinalIgnoreCase))
            throw new IOException(ErrorCodeCatalog.SourceChanged);
        File.Delete(source);
    }
}
