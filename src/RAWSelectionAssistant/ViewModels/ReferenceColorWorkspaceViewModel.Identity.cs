using RAWSelectionAssistant.Core.Services.AssetLibrary;
using RAWSelectionAssistant.Core.Services.Projects;
using System.Security.Cryptography;
using RAWSelectionAssistant.Services;
namespace RAWSelectionAssistant.ViewModels;
public sealed partial class ReferenceColorWorkspaceViewModel
{
    private async Task<bool> AttachEditedTargetToLibraryAsync(ReferenceTargetItem target, Guid? libraryId, Guid? assetId, string? sourceHash)
    {
        bool Refuse(string reason)
        {
            StatusText = reason + "；原编辑和工作文件保持不变。";
            return false;
        }

        if (assetId is not Guid asset || asset == Guid.Empty || libraryId == Guid.Empty)
            return Refuse("素材库身份不完整，无法关联已有变体");
        if (IsLoading || IsExporting || IsInstantGenerating || _savingEditVersions != 0)
            return Refuse("请等待暗室任务完成后再关联素材");

        var previous = (target.Path, target.LibraryId, target.AssetId, target.SourceHash);
        var expectedHash = previous.SourceHash ?? target.ObservedSourceHash;
        if (expectedHash is null) return Refuse("找不到已有变体的源照片摘要");

        var revision = _activationRevision;
        var prospective = new ReferenceTargetItem(previous.Path)
        {
            LibraryId = libraryId, AssetId = asset, SourceHash = expectedHash
        };
        try
        {
            if ((sourceHash is not null && !string.Equals(sourceHash, expectedHash, StringComparison.OrdinalIgnoreCase)) ||
                !await ValidateTargetIdentityAsync(prospective, CancellationToken.None) ||
                !string.Equals(Path.GetFullPath(previous.Path), Path.GetFullPath(prospective.Path), StringComparison.OrdinalIgnoreCase))
                return Refuse(prospective.Error ?? "素材库未解析为当前编辑的同一源照片");

            var hash = previous.SourceHash ?? prospective.ObservedSourceHash!;
            var oldKey = StudioVersionRepository.Identity(previous.LibraryId, previous.AssetId, hash);
            var newKey = StudioVersionRepository.Identity(libraryId, asset, hash);
            var movesCatalog = newKey != oldKey;
            var catalog = movesCatalog && _versionRepository is not null ? await _versionRepository.LoadAsync(newKey) : target.VersionCatalog;
            if (movesCatalog && catalog is { Versions.Count: > 0 })
                return Refuse("该素材已有独立的编辑版本，请保存当前批次后单独打开素材库版本");
            if (_disposed || IsLoading || IsExporting || IsInstantGenerating || _savingEditVersions != 0 || revision != _activationRevision ||
                !Targets.Contains(target) || previous != (target.Path, target.LibraryId, target.AssetId, target.SourceHash))
                return Refuse("关联期间暗室目标已变化，请重试");

            bool BelongsToPrevious(StudioEditVersion version) => version.LibraryId == previous.LibraryId &&
                version.AssetId == previous.AssetId && (version.SourceHash is null || string.Equals(version.SourceHash, hash, StringComparison.OrdinalIgnoreCase));
            _r53Deleted.TryGetValue(target.Id, out var deleted);
            if (!target.EditVersions.All(BelongsToPrevious) || (deleted is not null && !deleted.All(BelongsToPrevious)))
                return Refuse("已有变体的源身份不一致，无法关联素材");

            // Capture unsaved controls before activation reloads the same target. Keep the
            // variant and target IDs, including the originals stored for delete undo.
            if (ReferenceEquals(target, ActiveTarget))
            {
                Editor.CopyCurrentLookTo([target]);
                CaptureEditVersion(target);
            }
            StudioEditVersion WithLibraryIdentity(StudioEditVersion version) => version with { LibraryId = libraryId, AssetId = asset, SourceHash = hash };
            for (var index = 0; index < target.EditVersions.Count; index++)
                target.EditVersions[index] = WithLibraryIdentity(target.EditVersions[index]);
            if (deleted is not null) _r53Deleted[target.Id] = new(deleted.Reverse().Select(WithLibraryIdentity));
            target.SourceHash = hash;
            target.VersionCatalog = catalog;
            if (movesCatalog) target.LoadedCatalogRevision = catalog?.Revision;
            target.LibraryId = libraryId;
            target.AssetId = asset;
            ScheduleR53Autosave();
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException or System.Text.Json.JsonException or Microsoft.Data.Sqlite.SqliteException)
        {
            return Refuse("暂时无法验证源照片或读取素材的版本目录");
        }
    }

    private async Task<bool> ValidateTargetIdentityAsync(ReferenceTargetItem target, CancellationToken token, bool navigation = false)
    {
        using var identityTiming = RAWSelectionAssistant.Services.StudioPreviewDiagnostics.Measure("SourceIdentityAndHash");
        if (target.LibraryId is Guid libraryId && target.AssetId is Guid assetId)
        {
            await using var repository = OpenMetadataRepository(target);
            if (repository is null) { target.Error = "素材库离线，调整已保留"; return false; }
            try
            {
                var root = Directory.GetParent(Path.GetDirectoryName(repository.DatabasePath)!)?.FullName;
                if (root is null) { target.Error = "素材库身份不可解析"; return false; }
                var library = string.Equals(Path.GetExtension(root), ".ptlibrary", StringComparison.OrdinalIgnoreCase)
                    ? await new AssetLibraryContainerService().OpenAsync(root, token)
                    : new AssetLibraryContainerDescriptor(new Guid(MD5.HashData(System.Text.Encoding.UTF8.GetBytes(Path.GetFullPath(repository.DatabasePath)))[..16]),
                        "Legacy",Path.GetDirectoryName(repository.DatabasePath)!,repository.DatabasePath,DateTimeOffset.UnixEpoch,DateTimeOffset.UnixEpoch,"","","Reference");
                var result = await new AssetLibraryIdentityResolver(library, repository).ResolveAsync(new(libraryId, assetId, target.SourceHash), token);
                if (result.Status != AssetResolutionStatus.Available) { target.Error = result.Message ?? result.Status.ToString(); return false; }
                if (result.ActualContentHash is not {Length:64} verified || result.ResolvedPath is null ||
                    result.AssetId != assetId || result.LibraryId != libraryId || target.LibraryId!=libraryId || target.AssetId!=assetId ||
                    (target.SourceHash is not null && !string.Equals(target.SourceHash.Trim(),verified,StringComparison.OrdinalIgnoreCase)))
                { target.Error="素材身份在核验期间发生变化"; return false; }
                if (!string.Equals(Path.GetFullPath(target.Path), result.ResolvedPath, StringComparison.OrdinalIgnoreCase))
                { target.Path = result.ResolvedPath; target.LinearRawMaster=null;target.RawMaster = null; target.SourceThumbnail = null; target.Thumbnail = null; }
                // The resolver already streamed this exact library object; a second immediate full read adds no identity evidence.
                target.ObservedSourceHash=verified.ToLowerInvariant();
                return true;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException)
            { target.Error = "素材库离线或身份清单无效"; return false; }
        }
        if (target.LibraryId is null && target.AssetId is null && target.RawDefinition is null &&
            RawMatchTiff16ProductPipeline.IsRaw(target.Path))
        {
            var source = (target.Path, target.SourceHash);
            // Only reuse a previous full read to show already decoded pixels. A persisted
            // operation, decode miss, or unverified photo always streams the original.
            var prior = navigation && target.RawProof is { } proof &&
                string.Equals(proof.Sha256, source.SourceHash, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(proof.Sha256, target.ObservedSourceHash, StringComparison.OrdinalIgnoreCase) &&
                (string.Equals(target.RawMaster?.SourceSha256, proof.Sha256, StringComparison.OrdinalIgnoreCase) ||
                    HasPreparedNeighbor(target)) ? proof : null;
            var result = await Task.Run(() => ViewingSourceLease.VerifyRaw(source.Path, prior, token), token);
            token.ThrowIfCancellationRequested();
            if (source != (target.Path, target.SourceHash) || target.LibraryId is not null || target.AssetId is not null ||
                (source.SourceHash is not null && !string.Equals(source.SourceHash.Trim(), result.Hash, StringComparison.OrdinalIgnoreCase)))
            {
                target.RawProof = null;
                target.Error = "源文件内容或身份已变化，未替换历史照片";
                return false;
            }
            target.ObservedSourceHash = result.Hash;
            target.RawProof = result.Proof;
            return true;
        }
        if (!File.Exists(target.Path)) { target.Error = "源文件缺失或离线"; return false; }
        await using var stream = new FileStream(target.Path, FileMode.Open, FileAccess.Read, FileShare.Read, 1024 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
        var hash = Convert.ToHexString(await SHA256.HashDataAsync(stream, token)).ToLowerInvariant();
        if (target.SourceHash is not null && !string.Equals(target.SourceHash.Trim(), hash, StringComparison.OrdinalIgnoreCase))
        { target.Error = "源文件内容已变化，未替换历史照片"; return false; }
        target.ObservedSourceHash = hash;
        return true;
    }
}
