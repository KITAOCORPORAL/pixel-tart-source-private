using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;
using RAWSelectionAssistant.Core.Models;

namespace RAWSelectionAssistant.Core.Services.AssetLibrary;

/// <summary>
/// SQLite metadata repository for the virtual Asset Library.  It deliberately
/// uses a separate database file from the existing Pixel Tart workflow database;
/// this keeps the feature branch migration-safe while the schema proposal is
/// reviewed.
/// </summary>
public sealed partial class SqliteAssetLibraryRepository : IAssetLibraryRepository
{
    private readonly AssetLibraryDatabase _database;
    // Per library lifetime. Reuse parsing only. Deduplication, file hashes, managed
    // copies, annotations and transaction checks still run for every request.
    private readonly MediaIndexMetadataCache _captureMetadata = new(new AssetFileMetadataReader(), requireDimensions: false);
    private readonly ConcurrentDictionary<Guid, Func<CancellationToken, Task>> _undo = new();
    private readonly ConcurrentDictionary<Guid,AssetItem> _observedMetadata=new();
    private int _initialized;

    public SqliteAssetLibraryRepository(string databasePath) : this(new AssetLibraryDatabase(databasePath)) { }

    public SqliteAssetLibraryRepository(AssetLibraryDatabase database) => _database = database;

    public string DatabasePath => _database.DatabasePath;

    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        if (Volatile.Read(ref _initialized) != 0) return;
        await using var connection = await _database.OpenConnectionAsync(write: true, cancellationToken).ConfigureAwait(false);
        await CreateSchemaV6BackupIfNeededAsync(connection, cancellationToken).ConfigureAwait(false);
        await AssetLibrarySchema.EnsureAsync(connection, cancellationToken).ConfigureAwait(false);
        await PhotographerAnnotationStore.EnsureAsync(connection,cancellationToken);
        Volatile.Write(ref _initialized, 1);
    }

    private async Task CreateSchemaV6BackupIfNeededAsync(SqliteConnection connection, CancellationToken cancellationToken)
    {
        await using var exists = connection.CreateCommand();
        exists.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name='AssetLibrarySchemaInfo';";
        if (Convert.ToInt32(await exists.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false)) == 0) return;
        await using var read = connection.CreateCommand();
        read.CommandText = "SELECT COALESCE(MAX(Version),0) FROM AssetLibrarySchemaInfo;";
        if (Convert.ToInt32(await read.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false)) != 6) return;
        var primaryBackupPath = DatabasePath + ".schema-v6-backup.sqlite";
        var backupPath = File.Exists(primaryBackupPath)
            ? DatabasePath + $".schema-v6-backup-{DateTimeOffset.UtcNow:yyyyMMddTHHmmssfff}-{Guid.NewGuid():N}.sqlite"
            : primaryBackupPath;
        var partialPath = backupPath + $".partial-{Guid.NewGuid():N}";
        var builder = new SqliteConnectionStringBuilder
        {
            DataSource = partialPath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Pooling = false
        };
        try
        {
            await using (var destination = new SqliteConnection(builder.ToString()))
            {
                await destination.OpenAsync(cancellationToken).ConfigureAwait(false);
                connection.BackupDatabase(destination);
                await using var integrity = destination.CreateCommand();
                integrity.CommandText = "PRAGMA quick_check;";
                if (!string.Equals(Convert.ToString(await integrity.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false)), "ok", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("v6 迁移备份未通过 SQLite 完整性检查。");
                await using var version = destination.CreateCommand();
                version.CommandText = "SELECT COALESCE(MAX(Version),0) FROM AssetLibrarySchemaInfo;";
                if (Convert.ToInt32(await version.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false)) != 6)
                    throw new InvalidDataException("v6 迁移备份的 schema 版本不匹配。");
            }
            File.Move(partialPath, backupPath, overwrite: false);
        }
        catch
        {
            try { if (File.Exists(partialPath)) File.Delete(partialPath); }
            catch { /* Preserve the original backup failure as the actionable error. */ }
            throw;
        }
    }

    public async Task<AssetLibraryMetadataIndexResult> ImportAsync(
        IEnumerable<AssetImportRequest> requests,
        CancellationToken cancellationToken = default,
        IProgress<int>? progress = null)
    {
        var result = await ImportWithIdentitiesAsync(requests, cancellationToken, progress).ConfigureAwait(false);
        if (result.Cancelled)
            return new(0, 0, 0, true, result.Elapsed, result.Warnings);
        var imported = result.Items.Count(item => item.Disposition is AssetImportIdentityDisposition.Imported or AssetImportIdentityDisposition.Missing);
        var skipped = result.Items.Count(item => item.Disposition is AssetImportIdentityDisposition.ExistingPath or AssetImportIdentityDisposition.ExistingContent or AssetImportIdentityDisposition.Ambiguous);
        var missing = result.Items.Count(item => item.IsMissing);
        return new(imported, skipped, missing, false, result.Elapsed, result.Warnings);
    }

    public async Task<AssetImportIdentityResult> ImportWithIdentitiesAsync(
        IEnumerable<AssetImportRequest> requests,
        CancellationToken cancellationToken = default,
        IProgress<int>? progress = null)
    {
        var started = DateTimeOffset.UtcNow;
        var warnings = new List<string>();
        var identities = new List<AssetImportIdentity>();
        var createdManagedCopies = new List<string>();
        var materialized = requests.Where(x => !string.IsNullOrWhiteSpace(x.SourcePath)).ToArray();
        try
        {
            await InitializeAsync(cancellationToken).ConfigureAwait(false);
            await using var connection = await _database.OpenConnectionAsync(write: true, cancellationToken).ConfigureAwait(false);
            await using var transaction = (SqliteTransaction)await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
            for (var index = 0; index < materialized.Length; index++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var request = materialized[index];
                var sourcePath = Path.GetFullPath(request.SourcePath);
                var normalized = NormalizePath(sourcePath);
                var duplicateDiscriminator = request.DuplicateBehavior == AssetDuplicateBehavior.ImportIndependentRecord ? Guid.NewGuid().ToString("N") : string.Empty;
                var existingId = request.DuplicateBehavior == AssetDuplicateBehavior.Skip ? await FindAssetIdAsync(connection, transaction, normalized, cancellationToken).ConfigureAwait(false) : null;
                var info = new FileInfo(sourcePath);
                if (!info.Exists)
                {
                    warnings.Add($"Missing source: {Path.GetFileName(sourcePath)}");
                    var missingAssetId = existingId ?? Guid.NewGuid();
                    await UpsertAssetAsync(connection, transaction, missingAssetId, sourcePath, normalized, duplicateDiscriminator, info, request, managedCopyPath: null, precomputedContentHash: null, cancellationToken).ConfigureAwait(false);
                    identities.Add(new(missingAssetId, sourcePath, null, AssetImportIdentityDisposition.Missing, true));
                    progress?.Report(index + 1);
                    continue;
                }

                var contentHash = request.ComputeContentHash ? await ComputeHashAsync(sourcePath, cancellationToken).ConfigureAwait(false) : null;
                if (request.DuplicateBehavior == AssetDuplicateBehavior.Skip && contentHash is not null)
                {
                    var hashMatches = await FindAssetIdsByContentHashAsync(connection, transaction, contentHash, cancellationToken).ConfigureAwait(false);
                    if (hashMatches.Count > 1 && (existingId is null || !hashMatches.Contains(existingId.Value)))
                    {
                        warnings.Add($"Ambiguous content identity: {Path.GetFileName(sourcePath)}");
                        identities.Add(new(Guid.Empty, sourcePath, contentHash, AssetImportIdentityDisposition.Ambiguous, false));
                        progress?.Report(index + 1);
                        continue;
                    }
                    var hashMatch = hashMatches.Count == 1 ? hashMatches[0] : existingId;
                    if (hashMatch is not null && hashMatch != existingId)
                    {
                        identities.Add(new(hashMatch.Value, sourcePath, contentHash, AssetImportIdentityDisposition.ExistingContent, false));
                        progress?.Report(index + 1);
                        continue;
                    }
                }
                var assetId = existingId ?? Guid.NewGuid();
                string? managedCopyPath = null;
                if (request.Mode == AssetImportMode.ManagedCopy)
                {
                    if (string.IsNullOrWhiteSpace(request.ManagedLibraryRoot))
                        throw new ArgumentException("Managed copy imports require a library root.", nameof(requests));
                    var managedCopy = await EnsureManagedCopyAsync(sourcePath, request.ManagedLibraryRoot!, assetId, cancellationToken).ConfigureAwait(false);
                    managedCopyPath = managedCopy.Path;
                    if (managedCopy.Created) createdManagedCopies.Add(managedCopy.Path);
                }

                await UpsertAssetAsync(connection, transaction, assetId, sourcePath, normalized, duplicateDiscriminator, info, request, managedCopyPath, contentHash, cancellationToken).ConfigureAwait(false);
                identities.Add(new(assetId, sourcePath, contentHash,
                    existingId is null ? AssetImportIdentityDisposition.Imported : AssetImportIdentityDisposition.ExistingPath, false));
                progress?.Report(index + 1);
            }
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            DeleteManagedCopies(createdManagedCopies);
            return new([], true, DateTimeOffset.UtcNow - started, warnings);
        }
        catch
        {
            DeleteManagedCopies(createdManagedCopies);
            throw;
        }

        return new(identities, false, DateTimeOffset.UtcNow - started, warnings);
    }

    public async Task<AssetItem?> GetAssetAsync(Guid assetId, CancellationToken cancellationToken = default)
    {
        await InitializeAsync(cancellationToken).ConfigureAwait(false);
        await using var connection = await _database.OpenConnectionAsync(cancellationToken: cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = SelectAssetSql + " WHERE AssetId=$id LIMIT 1;";
        command.Parameters.AddWithValue("$id", assetId.ToString("D"));
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        return await reader.ReadAsync(cancellationToken).ConfigureAwait(false) ? ReadAsset(reader) : null;
    }

    public async Task<AssetDimensionBackfillResult> BackfillMissingDimensionsAsync(CancellationToken cancellationToken = default, IProgress<int>? progress = null)
    {
        await InitializeAsync(cancellationToken).ConfigureAwait(false);
        var warnings = new List<string>();
        var candidates = new List<(Guid Id, string Path, string Modified)>();
        await using (var connection = await _database.OpenConnectionAsync(cancellationToken: cancellationToken).ConfigureAwait(false))
        await using (var command = connection.CreateCommand())
        {
            command.CommandText = "SELECT AssetId,SourcePath,ModifiedAt FROM AssetItems WHERE (Width IS NULL OR Width<=0 OR Height IS NULL OR Height<=0) AND IsArchived=0;";
            await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false)) candidates.Add((Guid.Parse(reader.GetString(0)), reader.GetString(1), reader.GetString(2)));
        }

        var updated = 0; var skipped = 0; var failed = 0;
        for (var index = 0; index < candidates.Count; index++)
        {
            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                var (id, sourcePath, modified) = candidates[index];
                if (!File.Exists(sourcePath)) { skipped++; warnings.Add($"Missing source: {Path.GetFileName(sourcePath)}"); continue; }
                var metadata = _captureMetadata.Read(sourcePath);
                cancellationToken.ThrowIfCancellationRequested();
                if (metadata.PixelWidth is not > 0 || metadata.PixelHeight is not > 0) { failed++; warnings.Add($"Dimensions unavailable: {Path.GetFileName(sourcePath)}"); continue; }
                await using var connection = await _database.OpenConnectionAsync(write: true, cancellationToken).ConfigureAwait(false);
                await using var update = connection.CreateCommand();
                update.CommandText = "UPDATE AssetItems SET Width=$width,Height=$height,Orientation=COALESCE($orientation,Orientation),ModifiedAt=$modified WHERE AssetId=$id AND SourcePath=$source AND ModifiedAt=$observed AND IsArchived=0 AND (Width IS NULL OR Width<=0 OR Height IS NULL OR Height<=0);";
                update.Parameters.AddWithValue("$width", metadata.PixelWidth.Value); update.Parameters.AddWithValue("$height", metadata.PixelHeight.Value);
                update.Parameters.AddWithValue("$orientation", string.IsNullOrEmpty(metadata.Orientation) ? DBNull.Value : metadata.Orientation);
                update.Parameters.AddWithValue("$modified", DateTimeOffset.UtcNow.ToString("O")); update.Parameters.AddWithValue("$id", id.ToString("D"));
                update.Parameters.AddWithValue("$source", sourcePath);
                update.Parameters.AddWithValue("$observed", modified);
                if (await update.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false) == 1) updated++;
                else skipped++; // Moved, edited, archived or already filled by another reader.
            }
            catch (OperationCanceledException) { return new(candidates.Count, updated, skipped, failed, true, warnings); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            { failed++; warnings.Add($"{Path.GetFileName(candidates[index].Path)}: {ex.Message}"); }
            finally { progress?.Report(index + 1); }
        }
        return new(candidates.Count, updated, skipped, failed, false, warnings);
    }

    public async Task<AssetLibraryPage> QueryAsync(AssetLibraryQuery query, CancellationToken cancellationToken = default)
    {
        await InitializeAsync(cancellationToken).ConfigureAwait(false);
        if (query.SmartFolderId is Guid smartFolderId &&
            (query.Document is null || query.Document.Scope == AssetQueryScope.Current))
        {
            var savedDocument = await GetSmartFolderQueryDocumentAsync(smartFolderId, cancellationToken).ConfigureAwait(false);
            if (savedDocument is null)
                return new([], null, 0, "智能文件夹缺少有效的查询文档。");

            var savedNormalization = AssetQueryDocumentCodec.Normalize(savedDocument.Document);
            if (!savedNormalization.IsValid || savedNormalization.Document is null)
                return new([], null, 0, savedNormalization.ErrorMessage);
            AssetQueryDocument? transientDocument = null;
            if (query.Document is not null)
            {
                var transientNormalization = AssetQueryDocumentCodec.Normalize(query.Document);
                if (!transientNormalization.IsValid || transientNormalization.Document is null)
                    return new([], null, 0, transientNormalization.ErrorMessage);
                transientDocument = transientNormalization.Document;
            }

            query = ComposeCurrentSmartFolderQuery(query, savedNormalization.Document, transientDocument);
        }
        if (query.Document is not null)
        {
            var normalized = AssetQueryDocumentCodec.Normalize(query.Document);
            if (!normalized.IsValid || normalized.Document is null)
                return new([], null, 0, normalized.ErrorMessage);
            query = MergeLegacyFileNameRegexIntoP3Document(query, normalized.Document);
            normalized = AssetQueryDocumentCodec.Normalize(query.Document!);
            if (!normalized.IsValid || normalized.Document is null)
                return new([], null, 0, normalized.ErrorMessage);
            query = ApplyP3DocumentBaseQuery(query, normalized.Document);
        }
        if (!TryReadQueryCursor(query, out var cursor, out var cursorError))
            return new([], null, 0, cursorError);
        Regex? regex = null;
        if (!string.IsNullOrWhiteSpace(query.FileNameRegex))
        {
            try { regex = new Regex(query.FileNameRegex, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1)); }
            catch (ArgumentException ex) { return new([], null, 0, ex.Message); }
        }
        var smartFolderHasRegex = false;
        if (query.SmartFolderId is not null && query.Document is null)
        {
            try
            {
                foreach (var rule in await ListSmartFolderRulesAsync(query.SmartFolderId.Value, cancellationToken).ConfigureAwait(false))
                    if (rule.Operator == SmartFolderOperator.Regex)
                    {
                        smartFolderHasRegex = true;
                        if (rule.Field is not (SmartFolderField.FileName or SmartFolderField.Comment)) return new([], null, 0, "正则表达式仅支持文件名和备注。");
                        _ = new Regex(rule.Value, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
                    }
            }
            catch (ArgumentException ex) { return new([], null, 0, ex.Message); }
        }

        var pageSize = query.EffectivePageSize;
        if (query.Document is not null)
            return await QueryP3DocumentPageAsync(query, pageSize, cursor, cancellationToken).ConfigureAwait(false);
        if (regex is null && query.SmartFolderId is null)
            return await QueryIndexedPageAsync(query, pageSize, cursor, cancellationToken).ConfigureAwait(false);
        if (query.SmartFolderId is not null && regex is null && !smartFolderHasRegex)
            return await QuerySmartFolderPageAsync(query, pageSize, cursor, cancellationToken).ConfigureAwait(false);
        var candidates = await LoadCandidatesAsync(query with { Cursor = null }, needsPostFilter: true, cancellationToken).ConfigureAwait(false);
        var matches = new List<AssetItem>();
        foreach (var item in candidates)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (regex is not null && !regex.IsMatch(item.DisplayName)) continue;
            if (query.SmartFolderId is not null)
            {
                try
                {
                    if (!await MatchesSmartFolderAsync(item, query.SmartFolderId.Value, cancellationToken).ConfigureAwait(false)) continue;
                }
                catch (ArgumentException ex)
                {
                    return new([], null, 0, ex.Message);
                }
            }
            matches.Add(item);
        }

        var startIndex = 0;
        if (cursor is not null)
        {
            var anchorIndex = matches.FindIndex(item => item.AssetId == cursor.AssetId);
            if (anchorIndex < 0) return new([], null, matches.Count, "分页游标锚点已不在当前查询结果中。");
            startIndex = anchorIndex + 1;
        }
        var pageItems = matches.Skip(startIndex).Take(pageSize + 1).ToList();
        var hasMore = pageItems.Count > pageSize;
        if (hasMore) pageItems.RemoveAt(pageItems.Count - 1);
        var next = hasMore && pageItems.Count > 0 ? await CreateQueryCursorAsync(query, pageItems[^1], cancellationToken).ConfigureAwait(false) : null;
        return new(pageItems, next, matches.Count);
    }

    public async Task UpdateAssetAsync(Guid assetId, int? rating = null, string? comment = null, CancellationToken cancellationToken = default)
        => _ = await UpdateAssetMetadataAsync(assetId, rating, comment, cancellationToken).ConfigureAwait(false);

    /// <summary>Compatibility API: uses an existing read snapshot; without one only untouched empty fields may be populated by background work.</summary>
    public async Task<AssetLibraryBatchResult> UpdateAssetMetadataAsync(Guid assetId, int? rating = null, string? comment = null, CancellationToken cancellationToken = default)
    {
        var hasSnapshot=_observedMetadata.TryGetValue(assetId,out var observed);
        var previous = hasSnapshot?observed!:await GetAssetAsync(assetId, cancellationToken).ConfigureAwait(false) ?? throw new KeyNotFoundException($"Asset {assetId} was not found.");
        if(!hasSnapshot){_observedMetadata.TryRemove(assetId,out _);if(previous.AnnotationRevision>0)return new(0,null,["BackgroundProtected:"+assetId.ToString("D")]);rating=previous.Rating==0?rating:previous.Rating;comment=string.IsNullOrEmpty(previous.Comment)?comment:previous.Comment;}
        var nextRating = rating ?? previous.Rating;
        if (nextRating is < 0 or > 5) throw new ArgumentOutOfRangeException(nameof(rating));
        var nextComment = comment ?? previous.Comment;
        if (nextRating == previous.Rating && string.Equals(nextComment, previous.Comment, StringComparison.Ordinal)) return new(0, null, []);
        await InitializeAsync(cancellationToken).ConfigureAwait(false);
        await using var connection = await _database.OpenConnectionAsync(write: true, cancellationToken).ConfigureAwait(false);
        await using var transaction = (SqliteTransaction)await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand(); command.Transaction = transaction;
        command.CommandText = "UPDATE AssetItems SET Rating=$rating,Comment=$comment WHERE AssetId=$id AND Rating=$oldRating AND Comment=$oldComment AND COALESCE((SELECT Revision FROM PhotographerAnnotationVersions WHERE AssetId=$id),0)=$expectedRevision;";
        command.Parameters.AddWithValue("$expectedRevision",previous.AnnotationRevision);
        command.Parameters.AddWithValue("$oldRating", previous.Rating); command.Parameters.AddWithValue("$oldComment", previous.Comment);
        command.Parameters.AddWithValue("$rating", nextRating); command.Parameters.AddWithValue("$comment", nextComment); command.Parameters.AddWithValue("$id", assetId.ToString("D"));
        if (await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false) != 1) throw new InvalidOperationException("标注已被另一操作更新，请重新读取。");
        var payload = new AssetMetadataChange(
            [new(assetId, previous.Rating, previous.Comment)],
            [new(assetId, nextRating, nextComment)]);
        var token = CreateUndoToken("Update asset metadata");
        await WriteUndoJournalAsync(connection, transaction, token, "asset-metadata-v2", payload, cancellationToken, journalVersion: 2).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        _observedMetadata.TryRemove(assetId,out _);
        return new(1, token, []);
    }

    public async Task<IReadOnlyList<AssetFolder>> ListFoldersAsync(bool includeArchived = false, CancellationToken cancellationToken = default)
    {
        await InitializeAsync(cancellationToken).ConfigureAwait(false);
        var result = new List<AssetFolder>();
        await using var connection = await _database.OpenConnectionAsync(cancellationToken: cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT FolderId,ParentFolderId,Name,Description,Icon,Color,SortOrder,CreatedAt,UpdatedAt,IsArchived,IsSystem,AutoTagIdsJson FROM AssetFolders WHERE ($include=1 OR IsArchived=0) ORDER BY SortOrder,Name COLLATE NOCASE;";
        command.Parameters.AddWithValue("$include", includeArchived ? 1 : 0);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false)) result.Add(ReadFolder(reader));
        await reader.DisposeAsync().ConfigureAwait(false);
        await using var tags = connection.CreateCommand(); tags.CommandText = "SELECT FolderId,TagId FROM AssetFolderAutoTags ORDER BY FolderId,TagId;";
        var byFolder = new Dictionary<Guid, List<Guid>>();
        await using var tagReader = await tags.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await tagReader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            var folderId = Guid.Parse(tagReader.GetString(0));
            if (!byFolder.TryGetValue(folderId, out var list)) byFolder[folderId] = list = [];
            list.Add(Guid.Parse(tagReader.GetString(1)));
        }
        return result.Select(x => x with { AutoTagIds = byFolder.TryGetValue(x.FolderId, out var ids) ? ids : [] }).ToArray();
    }

    public async Task<AssetFolder> SaveFolderAsync(AssetFolder folder, CancellationToken cancellationToken = default)
    {
        await InitializeAsync(cancellationToken).ConfigureAwait(false);
        if (folder.FolderId == folder.ParentFolderId) throw new InvalidOperationException("不能将文件夹设为自身的子文件夹。");
        if (string.IsNullOrWhiteSpace(folder.Name)) throw new ArgumentException("Folder name is required.", nameof(folder));
        var existingFolder = await ReadFolderByIdAsync(folder.FolderId, cancellationToken).ConfigureAwait(false);
        if (existingFolder?.IsSystem == true && folder.IsArchived) throw new InvalidOperationException("系统集合不能归档。");
        if (folder.ParentFolderId is not null)
        {
            var folders = await ListFoldersAsync(includeArchived: true, cancellationToken).ConfigureAwait(false);
            var parentById = folders.ToDictionary(x => x.FolderId, x => x.ParentFolderId);
            for (var cursor = folder.ParentFolderId; cursor is not null; cursor = parentById.GetValueOrDefault(cursor.Value))
                if (cursor == folder.FolderId) throw new InvalidOperationException("不能形成循环父子关系。");
        }
        var now = DateTimeOffset.UtcNow;
        var created = folder.CreatedAt ?? now;
        var updated = now;
        var parent = folder.ParentFolderId?.ToString("D");
        var normalizedName = NormalizeEntityName(folder.Name, nameof(folder));
        await using var connection = await _database.OpenConnectionAsync(write: true, cancellationToken).ConfigureAwait(false);
        await using var transaction = (SqliteTransaction)await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        if (existingFolder is not null &&
            (!string.Equals(existingFolder.Name, normalizedName, StringComparison.Ordinal) || (!existingFolder.IsArchived && folder.IsArchived)))
            await ResolveP3NameReferencesInAllDocumentsAsync(connection, transaction, cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand(); command.Transaction = transaction;
        command.CommandText = """
            INSERT INTO AssetFolders(FolderId,ParentFolderId,Name,Description,Icon,Color,SortOrder,CreatedAt,UpdatedAt,IsArchived,IsSystem,AutoTagIdsJson)
            VALUES($id,$parent,$name,$description,$icon,$color,$sort,$created,$updated,$archived,$system,$tags)
            ON CONFLICT(FolderId) DO UPDATE SET ParentFolderId=excluded.ParentFolderId,Name=excluded.Name,Description=excluded.Description,Icon=excluded.Icon,Color=excluded.Color,SortOrder=excluded.SortOrder,UpdatedAt=excluded.UpdatedAt,IsArchived=excluded.IsArchived,IsSystem=excluded.IsSystem,AutoTagIdsJson=excluded.AutoTagIdsJson;
            """;
        command.Parameters.AddWithValue("$id", folder.FolderId.ToString("D")); command.Parameters.AddWithValue("$parent", (object?)parent ?? DBNull.Value); command.Parameters.AddWithValue("$name", normalizedName); command.Parameters.AddWithValue("$description", folder.Description ?? string.Empty); command.Parameters.AddWithValue("$icon", (object?)folder.Icon ?? DBNull.Value); command.Parameters.AddWithValue("$color", (object?)folder.Color ?? DBNull.Value); command.Parameters.AddWithValue("$sort", folder.SortOrder); command.Parameters.AddWithValue("$created", created.ToString("O")); command.Parameters.AddWithValue("$updated", updated.ToString("O")); command.Parameters.AddWithValue("$archived", folder.IsArchived ? 1 : 0); command.Parameters.AddWithValue("$system", folder.IsSystem ? 1 : 0); command.Parameters.AddWithValue("$tags", "[]");
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        await using (var clearTags = connection.CreateCommand()) { clearTags.Transaction = transaction; clearTags.CommandText = "DELETE FROM AssetFolderAutoTags WHERE FolderId=$folder;"; clearTags.Parameters.AddWithValue("$folder", folder.FolderId.ToString("D")); await clearTags.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false); }
        foreach (var tagId in (folder.AutoTagIds ?? []).Distinct())
        {
            await using var addTag = connection.CreateCommand(); addTag.Transaction = transaction; addTag.CommandText = "INSERT INTO AssetFolderAutoTags(FolderId,TagId) VALUES($folder,$tag);"; addTag.Parameters.AddWithValue("$folder", folder.FolderId.ToString("D")); addTag.Parameters.AddWithValue("$tag", tagId.ToString("D")); await addTag.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return folder with { Name = normalizedName, CreatedAt = created, UpdatedAt = updated, AutoTagIds = folder.AutoTagIds ?? [] };
    }

    public async Task ArchiveFolderAsync(Guid folderId, CancellationToken cancellationToken = default)
    {
        _ = await SetFolderArchivedAsync(folderId, isArchived: true, cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<AssetFolderMembership>> ListFolderMembershipsAsync(Guid? folderId = null, Guid? assetId = null, CancellationToken cancellationToken = default)
    {
        await InitializeAsync(cancellationToken).ConfigureAwait(false);
        var result = new List<AssetFolderMembership>();
        await using var connection = await _database.OpenConnectionAsync(cancellationToken: cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT AssetId,FolderId,AddedAt FROM AssetFolderMemberships WHERE ($folder IS NULL OR FolderId=$folder) AND ($asset IS NULL OR AssetId=$asset) ORDER BY AddedAt;";
        command.Parameters.AddWithValue("$folder", (object?)folderId?.ToString("D") ?? DBNull.Value); command.Parameters.AddWithValue("$asset", (object?)assetId?.ToString("D") ?? DBNull.Value);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false)) result.Add(new(Guid.Parse(reader.GetString(0)), Guid.Parse(reader.GetString(1)), DateTimeOffset.Parse(reader.GetString(2))));
        return result;
    }

    public Task<AssetLibraryBatchResult> AddToFolderAsync(IEnumerable<Guid> assetIds, Guid folderId, CancellationToken cancellationToken = default)
        => ChangeFolderMembershipAsync(assetIds, folderId, add: true, cancellationToken);

    public Task<AssetLibraryBatchResult> RemoveFromFolderAsync(IEnumerable<Guid> assetIds, Guid folderId, CancellationToken cancellationToken = default)
        => ChangeFolderMembershipAsync(assetIds, folderId, add: false, cancellationToken);

    public async Task<IReadOnlyList<TagGroup>> ListTagGroupsAsync(bool includeArchived = false, CancellationToken cancellationToken = default)
    {
        await InitializeAsync(cancellationToken).ConfigureAwait(false);
        var result = new List<TagGroup>();
        await using var connection = await _database.OpenConnectionAsync(cancellationToken: cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand(); command.CommandText = "SELECT TagGroupId,Name,SortOrder,CreatedAt,IsArchived FROM TagGroups WHERE ($include=1 OR IsArchived=0) ORDER BY SortOrder,Name COLLATE NOCASE;"; command.Parameters.AddWithValue("$include", includeArchived ? 1 : 0);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false); while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false)) result.Add(new(Guid.Parse(reader.GetString(0)), reader.GetString(1), reader.GetInt32(2), DateTimeOffset.Parse(reader.GetString(3)), reader.GetInt32(4) != 0));
        return result;
    }

    public async Task<TagGroup> SaveTagGroupAsync(TagGroup group, CancellationToken cancellationToken = default)
    {
        await InitializeAsync(cancellationToken).ConfigureAwait(false);
        var name = NormalizeEntityName(group.Name, nameof(group));
        var created = group.CreatedAt ?? DateTimeOffset.UtcNow;
        await using var connection = await _database.OpenConnectionAsync(write: true, cancellationToken).ConfigureAwait(false);
        await using var transaction = (SqliteTransaction)await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await EnsureUniqueEntityNameAsync(connection, transaction, "TagGroups", "TagGroupId", group.TagGroupId, null, name, cancellationToken).ConfigureAwait(false);
        await ExecuteAsync(connection, transaction, "INSERT INTO TagGroups(TagGroupId,Name,SortOrder,CreatedAt,IsArchived) VALUES($id,$name,$sort,$created,$archived) ON CONFLICT(TagGroupId) DO UPDATE SET Name=excluded.Name,SortOrder=excluded.SortOrder,IsArchived=excluded.IsArchived;", cancellationToken, ("$id", group.TagGroupId.ToString("D")), ("$name", name), ("$sort", group.SortOrder), ("$created", created.ToString("O")), ("$archived", group.IsArchived ? 1 : 0)).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return group with { Name = name, CreatedAt = created };
    }

    public async Task<IReadOnlyList<AssetTag>> ListTagsAsync(Guid? tagGroupId = null, bool includeArchived = false, CancellationToken cancellationToken = default)
    {
        await InitializeAsync(cancellationToken).ConfigureAwait(false);
        var result = new List<AssetTag>();
        await using var connection = await _database.OpenConnectionAsync(cancellationToken: cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand(); command.CommandText = """
            SELECT t.TagId,t.Name,t.TagGroupId,t.SortOrder,
                   (SELECT COUNT(*) FROM AssetTagMemberships m WHERE m.TagId=t.TagId),t.CreatedAt,t.IsArchived
            FROM AssetTags t
            LEFT JOIN TagGroups g ON g.TagGroupId=t.TagGroupId
            WHERE ($group IS NULL OR t.TagGroupId=$group)
              AND ($include=1 OR (t.IsArchived=0 AND (t.TagGroupId IS NULL OR g.IsArchived=0)))
            ORDER BY t.SortOrder,t.Name COLLATE NOCASE;
            """; command.Parameters.AddWithValue("$group", (object?)tagGroupId?.ToString("D") ?? DBNull.Value); command.Parameters.AddWithValue("$include", includeArchived ? 1 : 0);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false); while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false)) result.Add(new(Guid.Parse(reader.GetString(0)), reader.GetString(1), reader.IsDBNull(2) ? null : Guid.Parse(reader.GetString(2)), reader.GetInt32(3), reader.GetInt32(4), DateTimeOffset.Parse(reader.GetString(5)), reader.GetInt32(6) != 0));
        return result;
    }

    public async Task<AssetTag> SaveTagAsync(AssetTag tag, CancellationToken cancellationToken = default)
    {
        await InitializeAsync(cancellationToken).ConfigureAwait(false);
        var name = NormalizeEntityName(tag.Name, nameof(tag));
        var created = tag.CreatedAt ?? DateTimeOffset.UtcNow;
        await using var connection = await _database.OpenConnectionAsync(write: true, cancellationToken).ConfigureAwait(false);
        await using var transaction = (SqliteTransaction)await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await EnsureTagSaveAllowedAsync(connection, transaction, tag with { Name = name }, cancellationToken).ConfigureAwait(false);
        await EnsureUniqueEntityNameAsync(connection, transaction, "AssetTags", "TagId", tag.TagId, tag.TagGroupId, name, cancellationToken).ConfigureAwait(false);
        await ExecuteAsync(connection, transaction, "INSERT INTO AssetTags(TagId,Name,TagGroupId,SortOrder,UsageCount,CreatedAt,IsArchived) VALUES($id,$name,$group,$sort,0,$created,$archived) ON CONFLICT(TagId) DO UPDATE SET Name=excluded.Name,TagGroupId=excluded.TagGroupId,SortOrder=excluded.SortOrder,IsArchived=excluded.IsArchived;", cancellationToken, ("$id", tag.TagId.ToString("D")), ("$name", name), ("$group", (object?)tag.TagGroupId?.ToString("D") ?? DBNull.Value), ("$sort", tag.SortOrder), ("$created", created.ToString("O")), ("$archived", tag.IsArchived ? 1 : 0)).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return tag with { Name = name, CreatedAt = created };
    }

    public async Task ArchiveTagAsync(Guid tagId, CancellationToken cancellationToken = default)
    {
        _ = await SetTagArchivedAsync(tagId, isArchived: true, cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<AssetTagMembership>> ListTagMembershipsAsync(Guid? tagId = null, Guid? assetId = null, CancellationToken cancellationToken = default)
    {
        await InitializeAsync(cancellationToken).ConfigureAwait(false);
        var result = new List<AssetTagMembership>();
        await using var connection = await _database.OpenConnectionAsync(cancellationToken: cancellationToken).ConfigureAwait(false); await using var command = connection.CreateCommand(); command.CommandText = "SELECT AssetId,TagId,AddedAt FROM AssetTagMemberships WHERE ($tag IS NULL OR TagId=$tag) AND ($asset IS NULL OR AssetId=$asset) ORDER BY AddedAt;"; command.Parameters.AddWithValue("$tag", (object?)tagId?.ToString("D") ?? DBNull.Value); command.Parameters.AddWithValue("$asset", (object?)assetId?.ToString("D") ?? DBNull.Value); await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false); while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false)) result.Add(new(Guid.Parse(reader.GetString(0)), Guid.Parse(reader.GetString(1)), DateTimeOffset.Parse(reader.GetString(2))));
        return result;
    }

    public Task<AssetLibraryBatchResult> AddTagsAsync(IEnumerable<Guid> assetIds, IEnumerable<Guid> tagIds, CancellationToken cancellationToken = default)
        => ChangeTagMembershipAsync(assetIds, tagIds, add: true, cancellationToken);

    public Task<AssetLibraryBatchResult> RemoveTagsAsync(IEnumerable<Guid> assetIds, IEnumerable<Guid> tagIds, CancellationToken cancellationToken = default)
        => ChangeTagMembershipAsync(assetIds, tagIds, add: false, cancellationToken);

    public async Task<AssetLibraryBatchResult> MergeTagsAsync(Guid sourceTagId, Guid targetTagId, CancellationToken cancellationToken = default)
    {
        return await MergeTagsP3Async(sourceTagId, targetTagId, cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<SmartFolder>> ListSmartFoldersAsync(bool includeArchived = false, CancellationToken cancellationToken = default)
    {
        await InitializeAsync(cancellationToken).ConfigureAwait(false); var result = new List<SmartFolder>(); await using var connection = await _database.OpenConnectionAsync(cancellationToken: cancellationToken).ConfigureAwait(false); await using var command = connection.CreateCommand(); command.CommandText = "SELECT SmartFolderId,Name,Logic,Description,CreatedAt,UpdatedAt,IsArchived FROM SmartFolders WHERE ($include=1 OR IsArchived=0) ORDER BY Name COLLATE NOCASE;"; command.Parameters.AddWithValue("$include", includeArchived ? 1 : 0); await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false); while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false)) result.Add(new(Guid.Parse(reader.GetString(0)), reader.GetString(1), ParseP3SmartFolderLogic(reader.GetString(2)), reader.GetString(3), DateTimeOffset.Parse(reader.GetString(4)), DateTimeOffset.Parse(reader.GetString(5)), reader.GetInt32(6) != 0)); return result;
    }

    public async Task<SmartFolder> SaveSmartFolderAsync(SmartFolder folder, IEnumerable<SmartFolderRule> rules, CancellationToken cancellationToken = default)
    {
        await InitializeAsync(cancellationToken).ConfigureAwait(false); var now = DateTimeOffset.UtcNow; var created = folder.CreatedAt ?? now; var materializedRules = rules.OrderBy(x => x.SortOrder).ToArray(); var name = NormalizeEntityName(folder.Name, nameof(folder));
        await using var connection = await _database.OpenConnectionAsync(write: true, cancellationToken).ConfigureAwait(false); await using var transaction = (SqliteTransaction)await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        var preserveCanonicalDocument = false;
        await using (var readDocument = connection.CreateCommand())
        {
            readDocument.Transaction = transaction;
            readDocument.CommandText = "SELECT QueryJson,QueryHash FROM SmartFolderQueryDocuments WHERE SmartFolderId=$id;";
            readDocument.Parameters.AddWithValue("$id", folder.SmartFolderId.ToString("D"));
            string? currentJson = null;
            string? currentHash = null;
            await using (var reader = await readDocument.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false))
            {
                if (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                {
                    currentJson = reader.GetString(0);
                    currentHash = reader.GetString(1);
                }
            }
            if (currentJson is not null && currentHash is not null)
            {
                var parsed = AssetQueryDocumentCodec.Parse(currentJson);
                if (!parsed.IsValid || parsed.Document is null) throw new InvalidDataException(parsed.ErrorMessage);
                if (!string.Equals(currentHash, AssetQueryDocumentCodec.ComputeHash(parsed.Document), StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("智能文件夹查询文档哈希不匹配。");
                var currentProjection = await LegacySmartFolderAdapter.ProjectAsync(
                    connection, transaction, folder.SmartFolderId, parsed.Document, currentHash, cancellationToken).ConfigureAwait(false);
                LegacySmartFolderAdapter.RejectStaleProjection(materializedRules, currentProjection);
                var currentLogic = parsed.Document.RootGroup.Logic == AssetQueryLogic.Any ? SmartFolderLogic.Or : SmartFolderLogic.And;
                preserveCanonicalDocument = folder.Logic == currentLogic &&
                    LegacySmartFolderAdapter.IsUnchangedProjection(materializedRules, currentProjection);
            }
        }
        await EnsureUniqueEntityNameAsync(connection, transaction, "SmartFolders", "SmartFolderId", folder.SmartFolderId, null, name, cancellationToken).ConfigureAwait(false);
        await using (var command = connection.CreateCommand()) { command.Transaction = transaction; command.CommandText = "INSERT INTO SmartFolders(SmartFolderId,Name,Logic,Description,CreatedAt,UpdatedAt,IsArchived) VALUES($id,$name,$logic,$description,$created,$updated,$archived) ON CONFLICT(SmartFolderId) DO UPDATE SET Name=excluded.Name,Logic=excluded.Logic,Description=excluded.Description,UpdatedAt=excluded.UpdatedAt,IsArchived=excluded.IsArchived;"; command.Parameters.AddWithValue("$id", folder.SmartFolderId.ToString("D")); command.Parameters.AddWithValue("$name", name); command.Parameters.AddWithValue("$logic", folder.Logic.ToString()); command.Parameters.AddWithValue("$description", folder.Description ?? string.Empty); command.Parameters.AddWithValue("$created", created.ToString("O")); command.Parameters.AddWithValue("$updated", now.ToString("O")); command.Parameters.AddWithValue("$archived", folder.IsArchived ? 1 : 0); await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false); }
        await using (var clear = connection.CreateCommand()) { clear.Transaction = transaction; clear.CommandText = "DELETE FROM SmartFolderRules WHERE SmartFolderId=$id;"; clear.Parameters.AddWithValue("$id", folder.SmartFolderId.ToString("D")); await clear.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false); }
        foreach (var rule in materializedRules) { await using var command = connection.CreateCommand(); command.Transaction = transaction; command.CommandText = "INSERT INTO SmartFolderRules(RuleId,SmartFolderId,Field,Operator,Value,Negated,SortOrder,GroupId,GroupLogic) VALUES($id,$folder,$field,$operator,$value,$negated,$sort,$group,$groupLogic);"; command.Parameters.AddWithValue("$id", rule.RuleId == Guid.Empty ? Guid.NewGuid().ToString("D") : rule.RuleId.ToString("D")); command.Parameters.AddWithValue("$folder", folder.SmartFolderId.ToString("D")); command.Parameters.AddWithValue("$field", rule.Field.ToString()); command.Parameters.AddWithValue("$operator", rule.Operator.ToString()); command.Parameters.AddWithValue("$value", rule.Value ?? string.Empty); command.Parameters.AddWithValue("$negated", rule.Negated ? 1 : 0); command.Parameters.AddWithValue("$sort", rule.SortOrder); command.Parameters.AddWithValue("$group", (object?)rule.GroupId?.ToString("D") ?? DBNull.Value); command.Parameters.AddWithValue("$groupLogic", rule.GroupLogic.ToString()); await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false); }
        if (!preserveCanonicalDocument)
            await UpsertLegacySmartFolderDocumentAsync(connection, transaction, folder, materializedRules, now, cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false); return folder with { Name = name, CreatedAt = created, UpdatedAt = now };
    }

    public async Task<IReadOnlyList<SmartFolderRule>> ListSmartFolderRulesAsync(Guid smartFolderId, CancellationToken cancellationToken = default)
    {
        await InitializeAsync(cancellationToken).ConfigureAwait(false);
        await using var connection = await _database.OpenConnectionAsync(cancellationToken: cancellationToken).ConfigureAwait(false);
        await using (var document = connection.CreateCommand())
        {
            document.CommandText = "SELECT QueryJson,QueryHash FROM SmartFolderQueryDocuments WHERE SmartFolderId=$id;";
            document.Parameters.AddWithValue("$id", smartFolderId.ToString("D"));
            string? queryJson = null;
            string? queryHash = null;
            await using (var reader = await document.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false))
            {
                if (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                {
                    queryJson = reader.GetString(0);
                    queryHash = reader.GetString(1);
                }
            }
            if (queryJson is not null && queryHash is not null)
            {
                var parsed = AssetQueryDocumentCodec.Parse(queryJson);
                if (!parsed.IsValid || parsed.Document is null) throw new InvalidDataException(parsed.ErrorMessage);
                if (!string.Equals(queryHash, AssetQueryDocumentCodec.ComputeHash(parsed.Document), StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("智能文件夹查询文档哈希不匹配。");
                return await LegacySmartFolderAdapter.ProjectAsync(
                    connection, null, smartFolderId, parsed.Document, queryHash, cancellationToken).ConfigureAwait(false);
            }
        }

        var result = new List<SmartFolderRule>();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT RuleId,SmartFolderId,Field,Operator,Value,Negated,SortOrder,GroupId,GroupLogic FROM SmartFolderRules WHERE SmartFolderId=$id ORDER BY SortOrder,RuleId;";
        command.Parameters.AddWithValue("$id", smartFolderId.ToString("D"));
        await using var legacyReader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await legacyReader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            if (!Enum.TryParse<SmartFolderField>(legacyReader.GetString(2), true, out var field) ||
                !Enum.TryParse<SmartFolderOperator>(legacyReader.GetString(3), true, out var op) ||
                !Enum.TryParse<SmartFolderLogic>(legacyReader.GetString(8), true, out var groupLogic))
                throw new InvalidDataException("智能文件夹包含未知字段、操作符或逻辑，已拒绝执行。");
            result.Add(new(
                Guid.Parse(legacyReader.GetString(0)), Guid.Parse(legacyReader.GetString(1)), field, op,
                legacyReader.GetString(4), legacyReader.GetInt32(5) != 0, legacyReader.GetInt32(6),
                legacyReader.IsDBNull(7) ? null : Guid.Parse(legacyReader.GetString(7)), groupLogic));
        }
        return result;
    }

    public async Task<bool> UndoAsync(AssetLibraryUndoToken token, CancellationToken cancellationToken = default)
    {
        _undo.TryRemove(token.OperationId, out _);
        return await ApplyPersistedUndoAtomicallyAsync(token.OperationId, cancellationToken).ConfigureAwait(false);
    }

    public Task<bool> RedoAsync(AssetLibraryUndoToken token, CancellationToken cancellationToken = default) =>
        ApplyPersistedRedoAtomicallyAsync(token.OperationId, cancellationToken);

    public ValueTask DisposeAsync()
    {
        _captureMetadata.Clear();
        _database.ClearConnectionPool();
        return ValueTask.CompletedTask;
    }

    private async Task<AssetLibraryBatchResult> ChangeFolderMembershipAsync(IEnumerable<Guid> assetIds, Guid folderId, bool add, CancellationToken cancellationToken)
    {
        await InitializeAsync(cancellationToken).ConfigureAwait(false); var ids = assetIds.Distinct().ToArray(); if (ids.Length == 0) return new(0, null, []);
        var previous = (await ListFolderMembershipsAsync(folderId: folderId, cancellationToken: cancellationToken).ConfigureAwait(false)).Where(x => ids.Contains(x.AssetId)).ToArray();
        var autoTags = await ReadFolderAutoTagsAsync(folderId, cancellationToken).ConfigureAwait(false);
        var previousTagPairs = autoTags.Count == 0
            ? new HashSet<(Guid AssetId, Guid TagId)>()
            : (await ListTagMembershipsAsync(cancellationToken: cancellationToken).ConfigureAwait(false)).Where(x => ids.Contains(x.AssetId) && autoTags.Contains(x.TagId)).Select(x => (x.AssetId, x.TagId)).ToHashSet();
        await using var connection = await _database.OpenConnectionAsync(write: true, cancellationToken).ConfigureAwait(false); await using var transaction = (SqliteTransaction)await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        var changed = 0;
        var changedMemberships = new List<AssetFolderMembership>();
        var introducedAutoTags = new List<AssetTagMembership>();
        var changedAt = DateTimeOffset.UtcNow;
        foreach (var id in ids)
        {
            await using var command = connection.CreateCommand(); command.Transaction = transaction;
            if (add) { command.CommandText = "INSERT OR IGNORE INTO AssetFolderMemberships(AssetId,FolderId,AddedAt) VALUES($asset,$folder,$at);"; command.Parameters.AddWithValue("$at", changedAt.ToString("O")); }
            else command.CommandText = "DELETE FROM AssetFolderMemberships WHERE AssetId=$asset AND FolderId=$folder;";
            command.Parameters.AddWithValue("$asset", id.ToString("D")); command.Parameters.AddWithValue("$folder", folderId.ToString("D"));
            if (await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false) != 0)
            {
                changed++;
                changedMemberships.Add(add ? new(id, folderId, changedAt) : previous.Single(x => x.AssetId == id));
                if (add)
                {
                    foreach (var tagId in autoTags)
                    {
                        await using var tag = connection.CreateCommand(); tag.Transaction = transaction; tag.CommandText = "INSERT OR IGNORE INTO AssetTagMemberships(AssetId,TagId,AddedAt) VALUES($asset,$tag,$at);"; tag.Parameters.AddWithValue("$asset", id.ToString("D")); tag.Parameters.AddWithValue("$tag", tagId.ToString("D")); tag.Parameters.AddWithValue("$at", changedAt.ToString("O"));
                        if (await tag.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false) != 0 && !previousTagPairs.Contains((id, tagId))) introducedAutoTags.Add(new(id, tagId, changedAt));
                    }
                }
            }
        }
        if (changed == 0) { await transaction.CommitAsync(cancellationToken).ConfigureAwait(false); return new(0, null, []); }
        var payload = new FolderMembershipChange(
            BeforePresent: !add,
            AfterPresent: add,
            changedMemberships.ToArray(),
            introducedAutoTags.ToArray());
        var token = CreateUndoToken(add ? "Add assets to folder" : "Remove assets from folder");
        await WriteUndoJournalAsync(connection, transaction, token, "folder-membership-v2", payload, cancellationToken, journalVersion: 2).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return new(changed, token, []);
    }

    private async Task<AssetLibraryBatchResult> ChangeTagMembershipAsync(IEnumerable<Guid> assetIds, IEnumerable<Guid> tagIds, bool add, CancellationToken cancellationToken)
    {
        await InitializeAsync(cancellationToken).ConfigureAwait(false); var assets = assetIds.Distinct().ToArray(); var tags = tagIds.Distinct().ToArray(); if (assets.Length == 0 || tags.Length == 0) return new(0, null, []);
        var previous = (await ListTagMembershipsAsync(cancellationToken: cancellationToken).ConfigureAwait(false)).Where(x => assets.Contains(x.AssetId) && tags.Contains(x.TagId)).ToArray();
        var previousPairs = previous.ToDictionary(x => (x.AssetId, x.TagId));
        await using var connection = await _database.OpenConnectionAsync(write: true, cancellationToken).ConfigureAwait(false); await using var transaction = (SqliteTransaction)await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        if (add)
            await ValidateActiveIdsAsync(connection, transaction, "AssetTags", "TagId", tags, cancellationToken).ConfigureAwait(false);
        var affected = new List<AssetTagMembership>(); var changedAt = DateTimeOffset.UtcNow;
        foreach (var asset in assets) foreach (var tagId in tags)
        {
            await using var command = connection.CreateCommand(); command.Transaction = transaction; command.Parameters.AddWithValue("$asset", asset.ToString("D")); command.Parameters.AddWithValue("$tag", tagId.ToString("D"));
            if (add) { command.CommandText = "INSERT OR IGNORE INTO AssetTagMemberships(AssetId,TagId,AddedAt) VALUES($asset,$tag,$at);"; command.Parameters.AddWithValue("$at", changedAt.ToString("O")); }
            else command.CommandText = "DELETE FROM AssetTagMemberships WHERE AssetId=$asset AND TagId=$tag;";
            if (await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false) != 0) affected.Add(add ? new(asset, tagId, changedAt) : previousPairs[(asset, tagId)]);
        }
        if (affected.Count == 0) { await transaction.CommitAsync(cancellationToken).ConfigureAwait(false); return new(0, null, []); }
        var payload = new TagMembershipChange(BeforePresent: !add, AfterPresent: add, affected.ToArray());
        var token = CreateUndoToken(add ? "Add tags" : "Remove tags");
        await WriteUndoJournalAsync(connection, transaction, token, "tag-membership-v2", payload, cancellationToken, journalVersion: 2).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return new(affected.Count, token, []);
    }

    private async Task<int> ChangeTagMembershipInternalAsync(IReadOnlyList<Guid> assets, IReadOnlyList<Guid> tags, bool add, CancellationToken cancellationToken)
    {
        await using var connection = await _database.OpenConnectionAsync(write: true, cancellationToken).ConfigureAwait(false); await using var transaction = (SqliteTransaction)await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false); var changed = 0;
        foreach (var asset in assets) foreach (var tag in tags)
        {
            await using var command = connection.CreateCommand(); command.Transaction = transaction; command.Parameters.AddWithValue("$asset", asset.ToString("D")); command.Parameters.AddWithValue("$tag", tag.ToString("D"));
            if (add) { command.CommandText = "INSERT OR IGNORE INTO AssetTagMemberships(AssetId,TagId,AddedAt) VALUES($asset,$tag,$at);"; command.Parameters.AddWithValue("$at", DateTimeOffset.UtcNow.ToString("O")); }
            else command.CommandText = "DELETE FROM AssetTagMemberships WHERE AssetId=$asset AND TagId=$tag;";
            changed += await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false); return changed;
    }

    private async Task<IReadOnlyList<AssetItem>> LoadCandidatesAsync(AssetLibraryQuery query, bool needsPostFilter, CancellationToken cancellationToken)
    {
        await using var connection = await _database.OpenConnectionAsync(cancellationToken: cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        var where = BuildIndexedWhere(query, command);
        command.CommandText = SelectAssetSql + " WHERE " + where + " ORDER BY " + BuildQueryOrderBy(query) + ";";
        var result = new List<AssetItem>(); await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false); while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false)) result.Add(ReadAsset(reader)); return result;
    }

    private async Task<bool> MatchesSmartFolderAsync(AssetItem item, Guid smartFolderId, CancellationToken cancellationToken)
    {
        var folder = await ReadSmartFolderAsync(smartFolderId, cancellationToken).ConfigureAwait(false); if (folder is null) return false;
        var rules = await ListSmartFolderRulesAsync(smartFolderId, cancellationToken).ConfigureAwait(false); if (rules.Count == 0) return true;
        var values = new List<bool>();
        foreach (var rule in rules.Where(x => x.GroupId is null))
        {
            var match = await EvaluateRuleAsync(item, rule, cancellationToken).ConfigureAwait(false);
            values.Add(rule.Negated ? !match : match);
        }
        foreach (var group in rules.Where(x => x.GroupId is not null).GroupBy(x => x.GroupId))
        {
            var groupValues = new List<bool>();
            foreach (var rule in group)
            {
                var match = await EvaluateRuleAsync(item, rule, cancellationToken).ConfigureAwait(false);
                groupValues.Add(rule.Negated ? !match : match);
            }
            values.Add(group.First().GroupLogic == SmartFolderLogic.Or ? groupValues.Any(x => x) : groupValues.All(x => x));
        }
        return folder.Logic == SmartFolderLogic.Or ? values.Any(x => x) : values.All(x => x);
    }

    private async Task<bool> EvaluateRuleAsync(AssetItem item, SmartFolderRule rule, CancellationToken cancellationToken)
    {
        if (rule.Field is SmartFolderField.Folder or SmartFolderField.Tag)
        {
            var names = await GetNamesAsync(rule.Field == SmartFolderField.Folder ? "AssetFolders" : "AssetTags", rule.Field == SmartFolderField.Folder ? "AssetFolderMemberships" : "AssetTagMemberships", rule.Field == SmartFolderField.Folder ? "FolderId" : "TagId", item.AssetId, cancellationToken).ConfigureAwait(false);
            if (rule.Operator == SmartFolderOperator.NotEquals) return names.All(name => !EvaluateText(name, SmartFolderOperator.Equals, rule.Value));
            return names.Any(name => EvaluateText(name, rule.Operator, rule.Value));
        }
        if (rule.Field == SmartFolderField.Rating) return EvaluateNumber(item.Rating, rule.Operator, rule.Value);
        if (rule.Field == SmartFolderField.FileSize) return EvaluateNumber(item.FileSize, rule.Operator, rule.Value);
        if (rule.Field == SmartFolderField.Width) return EvaluateNumber(item.Width ?? 0, rule.Operator, rule.Value);
        if (rule.Field == SmartFolderField.Height) return EvaluateNumber(item.Height ?? 0, rule.Operator, rule.Value);
        if (rule.Field == SmartFolderField.AspectRatio) return EvaluateNumber(item.Width is > 0 && item.Height is > 0 ? (double)item.Width.Value / item.Height.Value : 0, rule.Operator, rule.Value);
        if (rule.Field == SmartFolderField.AddedAt) return EvaluateDate(item.AddedAt, rule.Operator, rule.Value);
        if (rule.Field == SmartFolderField.CaptureTime) return item.CaptureTime is not null && EvaluateDate(item.CaptureTime.Value, rule.Operator, rule.Value);
        if (rule.Field == SmartFolderField.IsMissing) return EvaluateBoolean(item.IsMissing, rule.Operator);
        if (rule.Field == SmartFolderField.IsUncategorized) return EvaluateBoolean(!await ExistsMembershipAsync("AssetFolderMemberships", item.AssetId, cancellationToken).ConfigureAwait(false), rule.Operator);
        if (rule.Field == SmartFolderField.IsUntagged) return EvaluateBoolean(!await ExistsMembershipAsync("AssetTagMemberships", item.AssetId, cancellationToken).ConfigureAwait(false), rule.Operator);
        var text = rule.Field switch
        {
            SmartFolderField.FileName => item.DisplayName,
            SmartFolderField.Extension => item.Extension,
            SmartFolderField.MediaType => item.MediaType,
            SmartFolderField.Comment => item.Comment,
            SmartFolderField.Orientation => item.Orientation ?? string.Empty,
            _ => string.Empty
        };
        return EvaluateText(text ?? string.Empty, rule.Operator, rule.Value);
    }

    private async Task<IReadOnlyList<string>> GetNamesAsync(string entityTable, string membershipTable, string idColumn, Guid assetId, CancellationToken cancellationToken)
    {
        await using var connection = await _database.OpenConnectionAsync(cancellationToken: cancellationToken).ConfigureAwait(false); await using var command = connection.CreateCommand(); command.CommandText = $"SELECT e.Name FROM {membershipTable} m JOIN {entityTable} e ON e.{idColumn}=m.{idColumn} WHERE m.AssetId=$asset ORDER BY e.Name;"; command.Parameters.AddWithValue("$asset", assetId.ToString("D")); var result = new List<string>(); await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false); while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false)) result.Add(reader.GetString(0)); return result;
    }

    private async Task<bool> ExistsMembershipAsync(string table, Guid assetId, CancellationToken cancellationToken)
    {
        await using var connection = await _database.OpenConnectionAsync(cancellationToken: cancellationToken).ConfigureAwait(false); await using var command = connection.CreateCommand(); command.CommandText = $"SELECT EXISTS(SELECT 1 FROM {table} WHERE AssetId=$asset);"; command.Parameters.AddWithValue("$asset", assetId.ToString("D")); return Convert.ToInt32(await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false)) != 0;
    }

    private async Task<AssetTag?> ReadTagByIdAsync(Guid id, CancellationToken cancellationToken)
    {
        await using var connection = await _database.OpenConnectionAsync(cancellationToken: cancellationToken).ConfigureAwait(false); await using var command = connection.CreateCommand(); command.CommandText = "SELECT TagId,Name,TagGroupId,SortOrder,UsageCount,CreatedAt,IsArchived FROM AssetTags WHERE TagId=$id;"; command.Parameters.AddWithValue("$id", id.ToString("D")); await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false); return await reader.ReadAsync(cancellationToken).ConfigureAwait(false) ? new(Guid.Parse(reader.GetString(0)), reader.GetString(1), reader.IsDBNull(2) ? null : Guid.Parse(reader.GetString(2)), reader.GetInt32(3), reader.GetInt32(4), DateTimeOffset.Parse(reader.GetString(5)), reader.GetInt32(6) != 0) : null;
    }

    private async Task<SmartFolder?> ReadSmartFolderAsync(Guid id, CancellationToken cancellationToken)
    {
        var folders = await ListSmartFoldersAsync(includeArchived: true, cancellationToken).ConfigureAwait(false); return folders.FirstOrDefault(x => x.SmartFolderId == id);
    }

    private async Task<IReadOnlyList<Guid>> ReadFolderAutoTagsAsync(Guid folderId, CancellationToken cancellationToken)
    {
        await using var connection = await _database.OpenConnectionAsync(cancellationToken: cancellationToken).ConfigureAwait(false); await using var command = connection.CreateCommand(); command.CommandText = "SELECT TagId FROM AssetFolderAutoTags WHERE FolderId=$id ORDER BY TagId;"; command.Parameters.AddWithValue("$id", folderId.ToString("D")); var result = new List<Guid>(); await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false); while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false)) result.Add(Guid.Parse(reader.GetString(0))); return result;
    }

    private async Task RestoreMergedTagsAsync(AssetTag source, AssetTag target, IReadOnlyList<AssetTagMembership> sourceMembers, IReadOnlySet<Guid> targetMembers, CancellationToken cancellationToken)
    {
        await SaveTagAsync(source with { IsArchived = false }, cancellationToken).ConfigureAwait(false);
        var moved = sourceMembers.Where(x => !targetMembers.Contains(x.AssetId)).Select(x => x.AssetId).ToArray(); if (moved.Length > 0) await ChangeTagMembershipInternalAsync(moved, [target.TagId], add: false, cancellationToken).ConfigureAwait(false);
        if (sourceMembers.Count > 0) await ChangeTagMembershipInternalAsync(sourceMembers.Select(x => x.AssetId).ToArray(), [source.TagId], add: true, cancellationToken).ConfigureAwait(false);
    }

    private async Task RestoreFolderMembershipsAsync(IReadOnlyList<AssetFolderMembership> memberships, CancellationToken cancellationToken)
    {
        if (memberships.Count == 0) return; await using var connection = await _database.OpenConnectionAsync(write: true, cancellationToken).ConfigureAwait(false); await using var transaction = (SqliteTransaction)await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false); foreach (var item in memberships) { await using var command = connection.CreateCommand(); command.Transaction = transaction; command.CommandText = "INSERT OR IGNORE INTO AssetFolderMemberships(AssetId,FolderId,AddedAt) VALUES($asset,$folder,$at);"; command.Parameters.AddWithValue("$asset", item.AssetId.ToString("D")); command.Parameters.AddWithValue("$folder", item.FolderId.ToString("D")); command.Parameters.AddWithValue("$at", item.AddedAt.ToString("O")); await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false); } await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
    }

    private async Task RestoreTagMembershipsAsync(IReadOnlyList<AssetTagMembership> memberships, CancellationToken cancellationToken)
    {
        if (memberships.Count == 0) return; await using var connection = await _database.OpenConnectionAsync(write: true, cancellationToken).ConfigureAwait(false); await using var transaction = (SqliteTransaction)await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false); foreach (var item in memberships) { await using var command = connection.CreateCommand(); command.Transaction = transaction; command.CommandText = "INSERT OR IGNORE INTO AssetTagMemberships(AssetId,TagId,AddedAt) VALUES($asset,$tag,$at);"; command.Parameters.AddWithValue("$asset", item.AssetId.ToString("D")); command.Parameters.AddWithValue("$tag", item.TagId.ToString("D")); command.Parameters.AddWithValue("$at", item.AddedAt.ToString("O")); await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false); } await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
    }

    private async Task ChangeFolderMembershipInternalAsync(IEnumerable<Guid> assetIds, Guid folderId, bool add, CancellationToken cancellationToken)
    {
        await using var connection = await _database.OpenConnectionAsync(write: true, cancellationToken).ConfigureAwait(false); await using var transaction = (SqliteTransaction)await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false); foreach (var asset in assetIds) { await using var command = connection.CreateCommand(); command.Transaction = transaction; command.Parameters.AddWithValue("$asset", asset.ToString("D")); command.Parameters.AddWithValue("$folder", folderId.ToString("D")); if (add) { command.CommandText = "INSERT OR IGNORE INTO AssetFolderMemberships(AssetId,FolderId,AddedAt) VALUES($asset,$folder,$at);"; command.Parameters.AddWithValue("$at", DateTimeOffset.UtcNow.ToString("O")); } else command.CommandText = "DELETE FROM AssetFolderMemberships WHERE AssetId=$asset AND FolderId=$folder;"; await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false); } await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
    }

    private async Task UpdateAssetMetadataInternalAsync(Guid assetId, int rating, string comment, CancellationToken cancellationToken)
    {
        await using var connection = await _database.OpenConnectionAsync(write: true, cancellationToken).ConfigureAwait(false); await using var command = connection.CreateCommand(); command.CommandText = "UPDATE AssetItems SET Rating=$rating,Comment=$comment WHERE AssetId=$id;"; command.Parameters.AddWithValue("$rating", rating); command.Parameters.AddWithValue("$comment", comment); command.Parameters.AddWithValue("$id", assetId.ToString("D")); await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    private static async Task<Guid?> FindAssetIdAsync(SqliteConnection connection, SqliteTransaction transaction, string normalized, CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand(); command.Transaction = transaction; command.CommandText = "SELECT AssetId FROM AssetItems WHERE NormalizedSourcePath=$path AND DuplicateDiscriminator='' LIMIT 1;"; command.Parameters.AddWithValue("$path", normalized); var value = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false); return value is string id && Guid.TryParse(id, out var parsed) ? parsed : null;
    }

    private static async Task<IReadOnlyList<Guid>> FindAssetIdsByContentHashAsync(SqliteConnection connection, SqliteTransaction transaction, string contentHash, CancellationToken cancellationToken)
    {
        var result = new List<Guid>();
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "SELECT AssetId FROM AssetItems WHERE ContentHash=$hash ORDER BY AssetId;";
        command.Parameters.AddWithValue("$hash", contentHash);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            if (Guid.TryParse(reader.GetString(0), out var parsed)) result.Add(parsed);
        return result;
    }

    private async Task UpsertAssetAsync(SqliteConnection connection, SqliteTransaction transaction, Guid assetId, string sourcePath, string normalized, string duplicateDiscriminator, FileInfo info, AssetImportRequest request, string? managedCopyPath, string? precomputedContentHash, CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow; var displayName = info.Name; var extension = NormalizeExtension(info.Extension); var mediaType = ClassifyMediaType(extension); var contentHash = precomputedContentHash ?? (request.ComputeContentHash && info.Exists ? await ComputeHashAsync(sourcePath, cancellationToken).ConfigureAwait(false) : null); var modified = info.Exists ? new DateTimeOffset(info.LastWriteTimeUtc, TimeSpan.Zero) : now;
        var captureMetadata = info.Exists ? _captureMetadata.Read(sourcePath) : null;
        var camera = captureMetadata is null ? null : string.Join(' ', new[] { captureMetadata.CameraMake, captureMetadata.CameraModel }.Where(value => !string.IsNullOrWhiteSpace(value))).Trim();
        await using var command = connection.CreateCommand(); command.Transaction = transaction; command.CommandText = """
            INSERT INTO AssetItems(AssetId,SourcePath,NormalizedSourcePath,DuplicateDiscriminator,DisplayName,Extension,MediaType,FileSize,ContentHash,Width,Height,Orientation,CaptureTime,Camera,Lens,AddedAt,ModifiedAt,Rating,Comment,IsMissing,IsArchived,ImportMode,ManagedCopyPath)
            VALUES($id,$source,$normalized,$discriminator,$name,$extension,$media,$size,$hash,$width,$height,$orientation,$capture,$camera,$lens,$added,$modified,0,'',$missing,0,$mode,$managed)
            ON CONFLICT(NormalizedSourcePath,DuplicateDiscriminator) DO UPDATE SET SourcePath=excluded.SourcePath,DisplayName=excluded.DisplayName,Extension=excluded.Extension,MediaType=excluded.MediaType,FileSize=excluded.FileSize,ContentHash=COALESCE(excluded.ContentHash,AssetItems.ContentHash),Width=COALESCE(excluded.Width,AssetItems.Width),Height=COALESCE(excluded.Height,AssetItems.Height),Orientation=COALESCE(excluded.Orientation,AssetItems.Orientation),CaptureTime=COALESCE(excluded.CaptureTime,AssetItems.CaptureTime),Camera=COALESCE(excluded.Camera,AssetItems.Camera),Lens=COALESCE(excluded.Lens,AssetItems.Lens),ModifiedAt=excluded.ModifiedAt,IsMissing=excluded.IsMissing,ImportMode=excluded.ImportMode,ManagedCopyPath=COALESCE(excluded.ManagedCopyPath,AssetItems.ManagedCopyPath);
            """;
        command.Parameters.AddWithValue("$id", assetId.ToString("D")); command.Parameters.AddWithValue("$source", sourcePath); command.Parameters.AddWithValue("$normalized", normalized); command.Parameters.AddWithValue("$discriminator", duplicateDiscriminator); command.Parameters.AddWithValue("$name", displayName); command.Parameters.AddWithValue("$extension", extension); command.Parameters.AddWithValue("$media", mediaType); command.Parameters.AddWithValue("$size", info.Exists ? info.Length : 0); command.Parameters.AddWithValue("$hash", (object?)contentHash ?? DBNull.Value); command.Parameters.AddWithValue("$width", (object?)captureMetadata?.PixelWidth ?? DBNull.Value); command.Parameters.AddWithValue("$height", (object?)captureMetadata?.PixelHeight ?? DBNull.Value); command.Parameters.AddWithValue("$orientation", string.IsNullOrEmpty(captureMetadata?.Orientation) ? DBNull.Value : captureMetadata.Orientation); command.Parameters.AddWithValue("$capture", (object?)captureMetadata?.DateTimeOriginal?.ToString("O") ?? DBNull.Value); command.Parameters.AddWithValue("$camera", string.IsNullOrWhiteSpace(camera) ? DBNull.Value : camera); command.Parameters.AddWithValue("$lens", string.IsNullOrWhiteSpace(captureMetadata?.Lens) ? DBNull.Value : captureMetadata.Lens); command.Parameters.AddWithValue("$added", now.ToString("O")); command.Parameters.AddWithValue("$modified", modified.ToString("O")); command.Parameters.AddWithValue("$missing", info.Exists ? 0 : 1); command.Parameters.AddWithValue("$mode", request.Mode.ToString()); command.Parameters.AddWithValue("$managed", (object?)managedCopyPath ?? DBNull.Value); await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    private static async Task<(string Path, bool Created)> EnsureManagedCopyAsync(string sourcePath, string root, Guid assetId, CancellationToken cancellationToken)
    {
        var destinationRoot = Path.GetFullPath(root);
        Directory.CreateDirectory(destinationRoot);
        var resolvedRoot = Path.TrimEndingDirectorySeparator(destinationRoot) + Path.DirectorySeparatorChar;
        var destination = Path.GetFullPath(Path.Combine(destinationRoot, $"{assetId:N}_{Path.GetFileName(sourcePath)}"));
        if (!destination.StartsWith(resolvedRoot, StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("Managed copy destination escaped the configured library root.");
        if (File.Exists(destination)) return (destination, false);
        try
        {
            await using var input = new FileStream(sourcePath, FileMode.Open, FileAccess.Read, FileShare.Read, 131072, true);
            await using var output = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None, 131072, true);
            await input.CopyToAsync(output, cancellationToken).ConfigureAwait(false);
            return (destination, true);
        }
        catch
        {
            try { File.Delete(destination); } catch { }
            throw;
        }
    }

    private static void DeleteManagedCopies(IEnumerable<string> paths)
    {
        foreach (var path in paths) try { File.Delete(path); } catch { }
    }

    private static async Task<string> ComputeHashAsync(string path, CancellationToken cancellationToken)
    {
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 131072, true); var hash = await SHA256.HashDataAsync(stream, cancellationToken).ConfigureAwait(false); return Convert.ToHexString(hash);
    }

    private AssetItem ReadAsset(SqliteDataReader reader)
    {
        var item = new AssetItem(Guid.Parse(reader.GetString(0)), reader.GetString(1), reader.GetString(2), reader.GetString(3), reader.GetString(4), reader.GetInt64(5), reader.IsDBNull(6) ? null : reader.GetString(6), reader.IsDBNull(7) ? null : reader.GetInt32(7), reader.IsDBNull(8) ? null : reader.GetInt32(8), reader.IsDBNull(9) ? null : reader.GetString(9), reader.IsDBNull(10) ? null : DateTimeOffset.Parse(reader.GetString(10)), DateTimeOffset.Parse(reader.GetString(11)), DateTimeOffset.Parse(reader.GetString(12)), reader.GetInt32(13), reader.GetString(14), reader.GetInt32(15) != 0, reader.GetInt32(16) != 0, Enum.TryParse<AssetImportMode>(reader.GetString(17), true, out var mode) ? mode : AssetImportMode.Reference, reader.IsDBNull(18) ? null : reader.GetString(18)) { ColorLabel = reader.GetString(19), AnnotationRevision = reader.GetInt64(20) };
        _observedMetadata[item.AssetId]=item;return item;
    }

    private static AssetFolder ReadFolder(SqliteDataReader reader)
    {
        return new(Guid.Parse(reader.GetString(0)), reader.IsDBNull(1) ? null : Guid.Parse(reader.GetString(1)), reader.GetString(2), reader.GetString(3), reader.IsDBNull(4) ? null : reader.GetString(4), reader.IsDBNull(5) ? null : reader.GetString(5), reader.GetInt32(6), DateTimeOffset.Parse(reader.GetString(7)), DateTimeOffset.Parse(reader.GetString(8)), reader.GetInt32(9) != 0, reader.GetInt32(10) != 0, []);
    }

    private const string SelectAssetSql = "SELECT a.AssetId,a.SourcePath,a.DisplayName,a.Extension,a.MediaType,a.FileSize,a.ContentHash,a.Width,a.Height,a.Orientation,a.CaptureTime,a.AddedAt,a.ModifiedAt,a.Rating,a.Comment,a.IsMissing,a.IsArchived,a.ImportMode,a.ManagedCopyPath,COALESCE((SELECT pm.Color FROM AssetPresentationMetadata pm WHERE pm.AssetId=a.AssetId),''),COALESCE((SELECT v.Revision FROM PhotographerAnnotationVersions v WHERE v.AssetId=a.AssetId),0) FROM AssetItems a";

    private static string NormalizePath(string path) => OperatingSystem.IsWindows() ? path.ToUpperInvariant() : path;
    private static string NormalizeExtension(string extension) => string.IsNullOrWhiteSpace(extension) ? string.Empty : (extension.StartsWith('.') ? extension : "." + extension).ToUpperInvariant();
    private static string ClassifyMediaType(string extension) => extension switch { ".JPG" or ".JPEG" or ".PNG" or ".WEBP" or ".TIFF" or ".TIF" => "Image", ".ARW" or ".CR2" or ".CR3" or ".NEF" or ".RAF" or ".DNG" or ".ORF" or ".RW2" => "Raw", ".PSD" or ".PSB" => "Document", ".MP4" or ".MOV" or ".AVI" => "Video", _ => "Other" };
    private static bool EvaluateText(string actual, SmartFolderOperator op, string expected) => op switch { SmartFolderOperator.Contains => actual.Contains(expected, StringComparison.OrdinalIgnoreCase), SmartFolderOperator.Equals => string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase), SmartFolderOperator.NotEquals => !string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase), SmartFolderOperator.StartsWith => actual.StartsWith(expected, StringComparison.OrdinalIgnoreCase), SmartFolderOperator.EndsWith => actual.EndsWith(expected, StringComparison.OrdinalIgnoreCase), SmartFolderOperator.Regex => Regex.IsMatch(actual, expected, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1)), SmartFolderOperator.IsTrue => !string.IsNullOrWhiteSpace(actual), SmartFolderOperator.IsFalse => string.IsNullOrWhiteSpace(actual), _ => false };
    private static bool EvaluateNumber(double actual, SmartFolderOperator op, string expected) => double.TryParse(expected, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var value) && op switch { SmartFolderOperator.Equals => Math.Abs(actual - value) < 0.0001, SmartFolderOperator.NotEquals => Math.Abs(actual - value) >= 0.0001, SmartFolderOperator.GreaterThan => actual > value, SmartFolderOperator.GreaterThanOrEqual => actual >= value, SmartFolderOperator.LessThan => actual < value, SmartFolderOperator.LessThanOrEqual => actual <= value, _ => false };
    private static bool EvaluateBoolean(bool actual, SmartFolderOperator op) => op switch { SmartFolderOperator.IsTrue => actual, SmartFolderOperator.IsFalse => !actual, SmartFolderOperator.Equals => actual, SmartFolderOperator.NotEquals => !actual, _ => false };
    private static bool EvaluateDate(DateTimeOffset actual, SmartFolderOperator op, string expected) => DateTimeOffset.TryParse(expected, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeUniversal, out var value) && op switch { SmartFolderOperator.Equals => actual.Date == value.Date, SmartFolderOperator.NotEquals => actual.Date != value.Date, SmartFolderOperator.GreaterThan => actual > value, SmartFolderOperator.GreaterThanOrEqual => actual >= value, SmartFolderOperator.LessThan => actual < value, SmartFolderOperator.LessThanOrEqual => actual <= value, _ => false };
}
