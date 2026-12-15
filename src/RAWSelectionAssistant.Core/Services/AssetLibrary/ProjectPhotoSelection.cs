using System.Text.Json;
using RAWSelectionAssistant.Core.Models;

namespace RAWSelectionAssistant.Core.Services.AssetLibrary;

/// <summary>One verified selection, in gallery order. Project membership never follows a name or a digest.</summary>
public sealed record ProjectPhotoSelection(Guid? ProjectId, IReadOnlyList<AssetResolutionResult> Photos, Guid CurrentAssetId)
{
    public static Guid? CommonProject(IEnumerable<Guid> assetIds, IEnumerable<ProjectAssetLink> links, Guid? filter)
    {
        var ids = assetIds.ToHashSet();
        if (ids.Count == 0 || ids.Contains(Guid.Empty) || filter == Guid.Empty) throw new InvalidDataException("请选择有效的照片。");
        var relevant = links.Where(x => ids.Contains(x.AssetId) && x.ProjectId != Guid.Empty).ToArray();
        if (relevant.Length == 0 && filter is null) return null;
        var common = relevant.GroupBy(x => x.ProjectId).Where(g => g.Select(x=>x.AssetId).Distinct().Count() == ids.Count)
            .Select(g => g.Key).Where(id => filter is null || id == filter).ToArray();
        return common.Length == 1 ? common[0] : throw new InvalidOperationException("所选照片没有唯一的共同摄影项目，请从日历或项目素材进入后重新选择。");
    }

    public static async Task<ProjectPhotoSelection> ResolveAsync(AssetLibraryContainerDescriptor library,
        IAssetLibraryRepository repository, IReadOnlyList<AssetItem> selected, Guid? filter, Guid? current, CancellationToken token)
    {
        var ids = selected.Select(x => x.AssetId).ToHashSet();
        if (ids.Count != selected.Count || library.LibraryId == Guid.Empty || !string.Equals(Path.GetFullPath(library.DatabasePath),
            Path.GetFullPath(repository.DatabasePath), StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("素材库或选择身份异常。");
        var links = repository is SqliteAssetLibraryRepository sqlite
            ? await sqlite.ListSelectedProjectLinksAsync(ids, token).ConfigureAwait(false)
            : await repository.ListProjectAssetLinksAsync(projectId:filter, cancellationToken:token).ConfigureAwait(false);
        var project = CommonProject(ids,links,filter);
        var resolver = new AssetLibraryIdentityResolver(library,repository);
        var photos = new List<AssetResolutionResult>(selected.Count);
        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var asset in selected)
        {
            token.ThrowIfCancellationRequested();
            var photo = await resolver.ResolveAsync(new(library.LibraryId,asset.AssetId,asset.ContentHash),token).ConfigureAwait(false);
            if (photo.Status != AssetResolutionStatus.Available || photo.ResolvedPath is null || photo.ActualContentHash is null)
                throw new IOException(photo.Message ?? "部分照片离线或内容有变化，本次没有打开任何照片。");
            if (!paths.Add(Path.GetFullPath(photo.ResolvedPath))) throw new InvalidDataException("不同素材指向同一文件，请先核对素材身份。");
            photos.Add(photo);
        }
        return new(project,photos,current is Guid id && ids.Contains(id) ? id : photos[0].AssetId);
    }
}

public sealed partial class SqliteAssetLibraryRepository
{
    internal async Task<IReadOnlyList<ProjectAssetLink>> ListSelectedProjectLinksAsync(IReadOnlySet<Guid> assets, CancellationToken token)
    {
        await InitializeAsync(token).ConfigureAwait(false);
        await using var connection = await _database.OpenConnectionAsync(cancellationToken:token).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT ProjectId, AssetId, Role, AddedAtUtc FROM ProjectAssetLinks WHERE AssetId IN (SELECT value FROM json_each($ids))";
        command.Parameters.AddWithValue("$ids", JsonSerializer.Serialize(assets));
        await using var rows = await command.ExecuteReaderAsync(token).ConfigureAwait(false);
        var result = new List<ProjectAssetLink>();
        while(await rows.ReadAsync(token).ConfigureAwait(false)) result.Add(new(rows.GetGuid(0),rows.GetGuid(1),rows.GetString(2),DateTimeOffset.Parse(rows.GetString(3),System.Globalization.CultureInfo.InvariantCulture)));
        return result;
    }
}
