using RAWSelectionAssistant.Core.Models;

namespace RAWSelectionAssistant.Core.Services.Database;

public sealed record CaptureProject(Guid Id, string Name, bool Archived)
{
    public string Label => Archived ? Name + "（已归档）" : Name;
}

internal sealed record CaptureEntry(TetherAssetRecord Photo, bool Running, Guid? LibraryId, Guid? AssetId,
    string? LinkState, string? Operation, string? Error, bool Ambiguous, bool StoppedWithoutCopy);

public sealed partial class IdentityBridgeRepository
{
    public async Task<IReadOnlyList<CaptureProject>> ListCaptureProjectsAsync(CancellationToken token)
    {
        await using var connection = await database.OpenConnectionAsync(cancellationToken: token).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT p.Id, p.Name, p.IsArchived FROM Projects p
            WHERE p.IsArchived=0 OR EXISTS(SELECT 1 FROM TetherAssets a WHERE a.ProjectId=p.Id)
            ORDER BY p.IsArchived, p.LastOpenedAt DESC, p.Id;
            """;
        await using var reader = await command.ExecuteReaderAsync(token).ConfigureAwait(false);
        var projects = new List<CaptureProject>();
        while (await reader.ReadAsync(token).ConfigureAwait(false))
            projects.Add(new(reader.GetGuid(0), reader.GetString(1), reader.GetBoolean(2)));
        return projects;
    }

    internal async Task<(bool Archived, string? Booking, List<CaptureEntry> Rows)> ReadCapturesAsync(
        Guid project, Guid? booking, CancellationToken token)
    {
        ValidateIdentity(project, nameof(project));
        await using var connection = await database.OpenConnectionAsync(cancellationToken: token).ConfigureAwait(false);
        await using var snapshot = connection.BeginTransaction(deferred: true);
        await using var command = connection.CreateCommand();
        command.Transaction = snapshot;
        command.CommandText = """
            SELECT p.IsArchived, b.Title, b.StartAtUtc FROM Projects p LEFT JOIN ShootBookings b
              ON b.Id=$booking AND (b.ProjectId=p.Id OR b.ProjectId IS NULL) WHERE p.Id=$id;
            """;
        command.Parameters.AddWithValue("$id", project.ToString("D"));
        command.Parameters.AddWithValue("$booking", (object?)booking?.ToString("D") ?? DBNull.Value);
        bool archived;
        string? title = null;
        await using (var info = await command.ExecuteReaderAsync(token).ConfigureAwait(false))
        {
            if (!await info.ReadAsync(token).ConfigureAwait(false)) throw new InvalidDataException("拍摄项目不存在。");
            archived = info.GetBoolean(0);
            if (!info.IsDBNull(1)) title = $"{DateTimeOffset.Parse(info.GetString(2)).ToLocalTime():MM-dd HH:mm} {info.GetString(1)}";
        }
        // One snapshot of receipts, attempts and committed links. Multiple target identities
        // for the same receipt are surfaced as conflicts instead of inflating the photo count.
        command.CommandText = $"""
            SELECT a.*, s.State, COALESCE(o.LibraryId,l.LibraryId), l.AssetId, l.State, o.State,
                   COALESCE(o.LastErrorCode,l.LastErrorCode), o.AssetId, l.LibraryId, s.CopyToProject, s.CopyToBackup
            FROM ({SqliteTetherAssetRepository.SelectColumns} WHERE ProjectId=$id) a
            JOIN TetherSessions s ON s.Id=a.SessionId
            LEFT JOIN CrossModuleOperations o ON o.SourceKind='TetherAsset' AND o.SourceId=a.Id AND o.OperationType='TetherToLibrary'
            LEFT JOIN TetherAssetLibraryLinks l ON l.TetherAssetId=a.Id
            ORDER BY a.FirstSeenAtUtc DESC, a.Id DESC;
            """;
        await using var reader = await command.ExecuteReaderAsync(token).ConfigureAwait(false);
        var rows = new List<CaptureEntry>();
        Guid? Id(int i) => reader.IsDBNull(i) ? null : reader.GetGuid(i);
        string? Text(int i) => reader.IsDBNull(i) ? null : reader.GetString(i);
        while (await reader.ReadAsync(token).ConfigureAwait(false))
        {
            var asset = SqliteTetherAssetRepository.Read(reader);
            if (rows.Count > 0 && rows[^1].Photo.Id == asset.Id)
            {
                rows[^1] = rows[^1] with { Ambiguous = true };
                continue;
            }
            rows.Add(new(asset, Text(24) == "Running", Id(25), Id(26), Text(27), Text(28), Text(29),
                (Id(30) is Guid published && published != Id(26)) || (Id(31) is Guid linked && linked != Id(25)),
                Text(24) == "Stopped" && !reader.GetBoolean(32) && !reader.GetBoolean(33)));
        }
        return (archived, title, rows);
    }

    internal async Task<bool> IsEditableCaptureAsync(Guid project, Guid id, CancellationToken token)
    {
        await using var connection = await database.OpenConnectionAsync(cancellationToken: token).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT EXISTS (SELECT 1 FROM TetherAssets a JOIN Projects p ON p.Id=a.ProjectId
              WHERE a.Id=$id AND a.ProjectId=$project AND p.IsArchived=0 AND a.StabilityState='Stable');
            """;
        command.Parameters.AddWithValue("$id", id.ToString("D"));
        command.Parameters.AddWithValue("$project", project.ToString("D"));
        return Convert.ToInt64(await command.ExecuteScalarAsync(token).ConfigureAwait(false)) == 1;
    }

    internal async Task<bool> FinishInterruptedProbeAsync(TetherAssetRecord asset, FileStabilityResult stable,
        DateTimeOffset ready, CancellationToken token)
    {
        // Never skip an unfinished copy job or publish over a live worker, archived
        // project, later attempt, or an import already owned by another receipt.
        await using var connection = await database.OpenConnectionAsync(write: true, cancellationToken: token).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            UPDATE TetherAssets SET FileSize=$size, ModifiedAtUtc=$modified, ReadyAtUtc=$now,
                StabilityState='Stable', ProcessingState='Ready', UpdatedAtUtc=$now, LastErrorCode=NULL
            WHERE Id=$id AND SessionId=$session AND ProjectId=$project AND UpdatedAtUtc=$seen
              AND NormalizedSourcePath=$path AND ReadyAtUtc IS NULL AND StabilityState IN ('Pending','Probing','TimedOut')
              AND EXISTS(SELECT 1 FROM TetherSessions s JOIN Projects p ON p.Id=s.ProjectId
                  WHERE s.Id=$session AND s.ProjectId=$project AND p.IsArchived=0 AND s.State='Stopped'
                    AND s.CopyToProject=0 AND s.CopyToBackup=0)
              AND NOT EXISTS(SELECT 1 FROM CrossModuleOperations WHERE SourceKind='TetherAsset' AND SourceId=$id)
              AND NOT EXISTS(SELECT 1 FROM TetherAssetLibraryLinks WHERE TetherAssetId=$id)
              AND NOT EXISTS(SELECT 1 FROM TetherAssets other WHERE other.ProjectId=$project AND other.Id<>$id
                  AND other.NormalizedSourcePath=$path);
            """;
        command.Parameters.AddWithValue("$id", asset.Id.ToString("D"));
        command.Parameters.AddWithValue("$session", asset.SessionId.ToString("D"));
        command.Parameters.AddWithValue("$project", asset.ProjectId!.Value.ToString("D"));
        command.Parameters.AddWithValue("$seen", asset.UpdatedAtUtc.ToString("O"));
        command.Parameters.AddWithValue("$path", asset.NormalizedSourcePath);
        command.Parameters.AddWithValue("$size", stable.Length!.Value);
        command.Parameters.AddWithValue("$modified", stable.ModifiedAtUtc!.Value.ToString("O"));
        command.Parameters.AddWithValue("$now", ready.ToString("O"));
        return await command.ExecuteNonQueryAsync(token).ConfigureAwait(false) == 1;
    }

    internal async Task RecordRetryAsync(TetherAssetRecord photo, string? error, CancellationToken token)
    {
        await using var connection = await database.OpenConnectionAsync(write: true, cancellationToken: token).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            UPDATE TetherAssets SET ProcessingState=$state, LastErrorCode=$error, UpdatedAtUtc=$utc
            WHERE Id=$id AND SessionId=$session AND ProjectId=$project AND UpdatedAtUtc=$seen AND StabilityState='Stable';
            """;
        command.Parameters.AddWithValue("$id", photo.Id.ToString("D"));
        command.Parameters.AddWithValue("$session", photo.SessionId.ToString("D"));
        command.Parameters.AddWithValue("$project", photo.ProjectId!.Value.ToString("D"));
        command.Parameters.AddWithValue("$seen", photo.UpdatedAtUtc.ToString("O"));
        command.Parameters.AddWithValue("$utc", DateTimeOffset.UtcNow.ToString("O"));
        command.Parameters.AddWithValue("$state", error is not null ? "PartiallyCompleted" : photo.ProjectCopyPath is null ? "Ready" : "Copied");
        command.Parameters.AddWithValue("$error", (object?)error ?? DBNull.Value);
        await command.ExecuteNonQueryAsync(token).ConfigureAwait(false);
    }
}
