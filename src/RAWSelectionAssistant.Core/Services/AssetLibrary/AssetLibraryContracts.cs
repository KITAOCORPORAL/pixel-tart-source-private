using RAWSelectionAssistant.Core.Models;

namespace RAWSelectionAssistant.Core.Services.AssetLibrary;

/// <summary>
/// Durable cross-feature identity for referring to an asset without depending on a library path.
/// P4 consumers must resolve the library and asset identities and verify the content hash before use.
/// </summary>
public sealed record AssetLibraryStableReference
{
    public AssetLibraryStableReference(Guid libraryId, Guid assetId, string contentHash)
    {
        if (libraryId == Guid.Empty) throw new ArgumentException("素材库身份不能为空。", nameof(libraryId));
        if (assetId == Guid.Empty) throw new ArgumentException("素材身份不能为空。", nameof(assetId));
        if (string.IsNullOrWhiteSpace(contentHash) || contentHash.Length != 64 || !contentHash.All(Uri.IsHexDigit))
            throw new ArgumentException("素材内容 hash 必须是完整的 SHA-256。", nameof(contentHash));

        LibraryId = libraryId;
        AssetId = assetId;
        ContentHash = contentHash.ToLowerInvariant();
    }

    public Guid LibraryId { get; }
    public Guid AssetId { get; }
    public string ContentHash { get; }
}

public enum AssetResolutionStatus
{
    Available,
    Offline,
    Changed,
    Ambiguous,
    Missing
}

public sealed record AssetResolutionRequest(Guid LibraryId, Guid AssetId, string? ExpectedContentHash = null)
{
    public string? NormalizedExpectedContentHash => string.IsNullOrWhiteSpace(ExpectedContentHash)
        ? null
        : ExpectedContentHash.Trim().ToLowerInvariant();
}

public sealed record AssetResolutionResult(
    AssetResolutionStatus Status,
    Guid LibraryId,
    Guid AssetId,
    string? ResolvedPath = null,
    string? ActualContentHash = null,
    string? Message = null);

public sealed record AssetDimensionBackfillResult(int Scanned, int Updated, int Skipped, int Failed, bool Cancelled,
    IReadOnlyList<string> Warnings);

public interface IAssetLibraryRepository : IAsyncDisposable
{
    string DatabasePath { get; }
    Task InitializeAsync(CancellationToken cancellationToken = default);

    Task<AssetLibraryMetadataIndexResult> ImportAsync(
        IEnumerable<AssetImportRequest> requests,
        CancellationToken cancellationToken = default,
        IProgress<int>? progress = null);

    Task<AssetImportIdentityResult> ImportWithIdentitiesAsync(
        IEnumerable<AssetImportRequest> requests,
        CancellationToken cancellationToken = default,
        IProgress<int>? progress = null) =>
        throw new NotSupportedException("此素材库仓储尚未提供带身份的导入结果。");

    Task<AssetItem?> GetAssetAsync(Guid assetId, CancellationToken cancellationToken = default);
    async Task<long> QueryTotalBytesAsync(AssetLibraryQuery query,CancellationToken cancellationToken=default)
    {
        long bytes=0;string? cursor=null;do{var page=await QueryAsync(query with{Cursor=cursor,PageSize=500},cancellationToken);bytes+=page.Items.Sum(x=>x.FileSize);cursor=page.NextCursor;}while(cursor is not null);return bytes;
    }
    Task<AssetDimensionBackfillResult> BackfillMissingDimensionsAsync(CancellationToken cancellationToken = default, IProgress<int>? progress = null);
    Task<AssetLibraryPage> QueryAsync(AssetLibraryQuery query, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<AssetQueryValidationIssue>> ValidateQueryReferencesAsync(AssetQueryDocument document, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<AssetQuerySuggestion>> GetQuerySuggestionsAsync(string text, int limit = 20, CancellationToken cancellationToken = default);
    Task UpdateAssetAsync(Guid assetId, int? rating = null, string? comment = null, CancellationToken cancellationToken = default);
    Task<AssetLibraryBatchResult> UpdateAssetMetadataAsync(Guid assetId, int? rating = null, string? comment = null, CancellationToken cancellationToken = default);
    Task<AssetLibraryBatchResult> UpdateAssetsMetadataAsync(IEnumerable<Guid> assetIds, int? rating = null, string? comment = null, CancellationToken cancellationToken = default);
    Task<AssetLibraryBatchResult> SetAssetsArchivedAsync(IEnumerable<Guid> assetIds, bool isArchived, CancellationToken cancellationToken = default);
    Task<AssetLibraryBatchResult> SetAssetsTrashedAsync(IEnumerable<Guid> assetIds, bool isTrashed, CancellationToken cancellationToken = default);
    Task<int> DeleteFolderDefinitionAsync(Guid folderId, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    Task<int> DeleteTrashedAssetRecordsAsync(IEnumerable<Guid> assetIds, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    Task<IReadOnlyList<AssetTrashEntry>> ListTrashEntriesAsync(CancellationToken cancellationToken = default);
    Task SaveProjectAssetLinkAsync(ProjectAssetLink link, CancellationToken cancellationToken = default);
    Task<int> RemoveProjectAssetLinkAsync(Guid projectId, Guid assetId, CancellationToken cancellationToken = default);
    Task SaveBookingAssetLinkAsync(BookingAssetLink link, CancellationToken cancellationToken = default);
    Task<int> RemoveBookingAssetLinkAsync(Guid bookingId, Guid assetId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<ProjectAssetLink>> ListProjectAssetLinksAsync(Guid? assetId = null, Guid? projectId = null, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<BookingAssetLink>> ListBookingAssetLinksAsync(Guid? assetId = null, Guid? bookingId = null, CancellationToken cancellationToken = default);
    Task SaveAssetWorkflowMetadataAsync(AssetWorkflowMetadata metadata, CancellationToken cancellationToken = default);
    Task<AssetWorkflowMetadata?> GetAssetWorkflowMetadataAsync(Guid assetId, CancellationToken cancellationToken = default);
    Task<AssetLibraryBatchResult> SetAssetsMissingAsync(IEnumerable<Guid> assetIds, bool isMissing, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<AssetFolder>> ListFoldersAsync(bool includeArchived = false, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<AssetFolderTreeItem>> GetFolderTreeAsync(bool includeArchived = false, CancellationToken cancellationToken = default);
    Task<AssetFolder> SaveFolderAsync(AssetFolder folder, CancellationToken cancellationToken = default);
    Task<AssetLibraryBatchResult> RenameFolderAsync(Guid folderId, string name, CancellationToken cancellationToken = default);
    Task<AssetLibraryBatchResult> MoveFolderAsync(AssetFolderMoveRequest request, CancellationToken cancellationToken = default);
    Task<AssetLibraryBatchResult> ReorderFoldersAsync(Guid? parentFolderId, IEnumerable<Guid> orderedFolderIds, CancellationToken cancellationToken = default);
    Task<AssetFolderBatchCreateResult> BatchCreateFoldersAsync(string paths, Guid? parentFolderId = null, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<AssetFolder>> CopyFolderStructureAsync(Guid sourceFolderId, Guid? targetParentFolderId, string? rootName = null, CancellationToken cancellationToken = default);
    Task ArchiveFolderAsync(Guid folderId, CancellationToken cancellationToken = default);
    Task<AssetLibraryBatchResult> SetFolderArchivedAsync(Guid folderId, bool isArchived, CancellationToken cancellationToken = default);
    Task<AssetLibraryBatchResult> RestoreFolderAsync(Guid folderId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<AssetFolderMembership>> ListFolderMembershipsAsync(Guid? folderId = null, Guid? assetId = null, CancellationToken cancellationToken = default);
    Task<AssetLibraryBatchResult> AddToFolderAsync(IEnumerable<Guid> assetIds, Guid folderId, CancellationToken cancellationToken = default);
    Task<AssetLibraryBatchResult> AddToFoldersAsync(IEnumerable<Guid> assetIds, IEnumerable<Guid> folderIds, CancellationToken cancellationToken = default);
    Task<AssetLibraryBatchResult> RemoveFromFolderAsync(IEnumerable<Guid> assetIds, Guid folderId, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<TagGroup>> ListTagGroupsAsync(bool includeArchived = false, CancellationToken cancellationToken = default);
    Task<TagGroup> SaveTagGroupAsync(TagGroup group, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<AssetTag>> ListTagsAsync(Guid? tagGroupId = null, bool includeArchived = false, CancellationToken cancellationToken = default);
    Task<AssetTag> SaveTagAsync(AssetTag tag, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<AssetTag>> BatchCreateTagsAsync(string values, Guid? tagGroupId = null, CancellationToken cancellationToken = default);
    Task<AssetLibraryBatchResult> RenameTagAsync(Guid tagId, string name, CancellationToken cancellationToken = default);
    Task<AssetLibraryBatchResult> MoveTagsToGroupAsync(IEnumerable<Guid> tagIds, Guid? tagGroupId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<AssetTag>> SearchTagsAsync(string searchText, int limit = 30, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<AssetTagUsageSummary>> GetTagUsageSummaryAsync(IEnumerable<Guid> assetIds, CancellationToken cancellationToken = default);
    Task ArchiveTagAsync(Guid tagId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<AssetTagMembership>> ListTagMembershipsAsync(Guid? tagId = null, Guid? assetId = null, CancellationToken cancellationToken = default);
    Task<AssetLibraryBatchResult> AddTagsAsync(IEnumerable<Guid> assetIds, IEnumerable<Guid> tagIds, CancellationToken cancellationToken = default);
    Task<AssetLibraryBatchResult> RemoveTagsAsync(IEnumerable<Guid> assetIds, IEnumerable<Guid> tagIds, CancellationToken cancellationToken = default);
    Task<AssetLibraryBatchResult> MergeTagsAsync(Guid sourceTagId, Guid targetTagId, CancellationToken cancellationToken = default);
    Task<AssetLibraryBatchResult> MergeTagsAsync(IEnumerable<Guid> sourceTagIds, Guid targetTagId, CancellationToken cancellationToken = default);
    Task<AssetLibraryBatchResult> SetTagArchivedAsync(Guid tagId, bool isArchived, CancellationToken cancellationToken = default);
    Task<AssetLibraryBatchResult> SetTagGroupArchivedAsync(Guid tagGroupId, bool isArchived, CancellationToken cancellationToken = default);
    Task<AssetLibraryBatchResult> ReorderTagGroupsAsync(IEnumerable<Guid> orderedTagGroupIds, CancellationToken cancellationToken = default);
    Task<AssetLibraryBatchResult> ReorderTagsAsync(Guid? tagGroupId, IEnumerable<Guid> orderedTagIds, CancellationToken cancellationToken = default);

    Task<int> DeleteSmartFolderDefinitionAsync(Guid smartFolderId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<SmartFolder>> ListSmartFoldersAsync(bool includeArchived = false, CancellationToken cancellationToken = default);
    Task<SmartFolder> SaveSmartFolderAsync(SmartFolder folder, IEnumerable<SmartFolderRule> rules, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<SmartFolderRule>> ListSmartFolderRulesAsync(Guid smartFolderId, CancellationToken cancellationToken = default);
    Task<SmartFolderQueryDocument?> GetSmartFolderQueryDocumentAsync(Guid smartFolderId, CancellationToken cancellationToken = default);
    Task<SmartFolder> SaveSmartFolderQueryDocumentAsync(SmartFolder folder, AssetQueryDocument document, CancellationToken cancellationToken = default);
    Task<SmartFolder> CopySmartFolderAsync(Guid smartFolderId, string? copyName = null, CancellationToken cancellationToken = default);
    Task<AssetLibraryBatchResult> SetSmartFolderArchivedAsync(Guid smartFolderId, bool isArchived, CancellationToken cancellationToken = default);

    Task<AssetBatchMetadataPreview> PreviewBatchMetadataAsync(AssetBatchMetadataRequest request, CancellationToken cancellationToken = default);
    Task<AssetLibraryBatchResult> ApplyBatchMetadataAsync(AssetBatchMetadataRequest request, AssetBatchMetadataPreview previewContract, CancellationToken cancellationToken = default);

    Task<AssetRelinkResult> RelinkMissingAssetsAsync(AssetRelinkRequest request, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<AssetUndoJournalEntry>> ListUndoJournalAsync(int limit = 100, CancellationToken cancellationToken = default);

    Task<bool> UndoAsync(AssetLibraryUndoToken token, CancellationToken cancellationToken = default);
    Task<bool> RedoAsync(AssetLibraryUndoToken token, CancellationToken cancellationToken = default);
}
public sealed class AssetLibraryDatabase
{
    public AssetLibraryDatabase(string databasePath)
    {
        DatabasePath = Path.GetFullPath(databasePath);
    }

    public string DatabasePath { get; }

    public void ClearConnectionPool()
    {
        using var connection = new Microsoft.Data.Sqlite.SqliteConnection(CreateConnectionString(write: true));
        Microsoft.Data.Sqlite.SqliteConnection.ClearPool(connection);
    }

    public async Task<Microsoft.Data.Sqlite.SqliteConnection> OpenConnectionAsync(bool write = false, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var directory = Path.GetDirectoryName(DatabasePath);
        if (write && !string.IsNullOrWhiteSpace(directory)) Directory.CreateDirectory(directory);
        var connection = new Microsoft.Data.Sqlite.SqliteConnection(CreateConnectionString(write));
        try
        {
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
            connection.CreateFunction<string, string, bool>("regexp", (pattern, input) =>
            {
                if (string.IsNullOrEmpty(pattern) || input is null) return false;
                try
                {
                    return System.Text.RegularExpressions.Regex.IsMatch(
                        input,
                        pattern,
                        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant,
                        TimeSpan.FromSeconds(1));
                }
                catch (ArgumentException)
                {
                    return false;
                }
            });
            connection.CreateFunction<string, string, bool>("regexp_cs", (pattern, input) =>
            {
                if (string.IsNullOrEmpty(pattern) || input is null) return false;
                try { return System.Text.RegularExpressions.Regex.IsMatch(input, pattern, System.Text.RegularExpressions.RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1)); }
                catch (ArgumentException) { return false; }
            });
            await using var pragma = connection.CreateCommand();
            pragma.CommandText = "PRAGMA foreign_keys=ON; PRAGMA busy_timeout=5000; PRAGMA journal_mode=WAL; PRAGMA synchronous=NORMAL;";
            await pragma.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            // The provider can finish a synchronous PRAGMA after cancellation was requested.
            cancellationToken.ThrowIfCancellationRequested();
            return connection;
        }
        catch
        {
            // Ownership transfers only after initialization succeeds. The caller cannot
            // dispose a handle that never made it out of this method.
            await connection.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    private string CreateConnectionString(bool write)
    {
        var builder = new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder
        {
            DataSource = DatabasePath,
            Mode = write ? Microsoft.Data.Sqlite.SqliteOpenMode.ReadWriteCreate : Microsoft.Data.Sqlite.SqliteOpenMode.ReadWriteCreate,
            Cache = Microsoft.Data.Sqlite.SqliteCacheMode.Shared,
            Pooling = true,
            DefaultTimeout = 5
        };
        return builder.ToString();
    }
}
