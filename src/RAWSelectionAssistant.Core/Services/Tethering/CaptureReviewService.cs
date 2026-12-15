using RAWSelectionAssistant.Core.Models;
using RAWSelectionAssistant.Core.Services.AssetLibrary;
using RAWSelectionAssistant.Core.Services.Database;
using RAWSelectionAssistant.Core.Services.Projects;

namespace RAWSelectionAssistant.Core.Services.Tethering;

public enum CaptureProgress { Processing, Waiting, Filed, Failed }
public sealed record CapturePhoto(TetherAssetRecord Receipt, Guid? OriginalShot, Guid? EffectiveShot,
    long CorrectionRevision, Guid? LibraryId, Guid? AssetId, CaptureProgress Progress, string? Reason, bool CanRecheckWrite = false,
    bool AttributionPending = false, string? DiscoveryEvidence = null, Guid? CaptureLookId = null);
public sealed record CaptureReview(Guid ProjectId, bool Archived, Guid? BookingId, string? Booking,
    Guid? CurrentShot, IReadOnlyList<ProjectShot> Shots, Guid? LibraryId, string? LibraryName,
    IReadOnlyList<CapturePhoto> Photos)
{
    public int Filed => Photos.Count(p => p.Progress == CaptureProgress.Filed);
    public int Processing => Photos.Count(p => p.Progress == CaptureProgress.Processing);
    public int Waiting => Photos.Count(p => p.Progress == CaptureProgress.Waiting);
    public int Failed => Photos.Count(p => p.Progress == CaptureProgress.Failed);
    public int Unassigned => Photos.Count(p => p.EffectiveShot is null);
}

/// <summary>Reads existing receipt identities. Does not rescan directories or implicitly import photos.</summary>
public sealed class CaptureReviewService(IdentityBridgeRepository bridge, ITetherAssetRepository assets,
    TetherLibraryHandoffService handoff, TetherCaptureContextStore contexts, PlanningProjectStore planning,
    ProjectShotStore shots, Func<CancellationToken, Task<AssetLibraryContainerDescriptor?>> currentLibrary)
{
    public Task<IReadOnlyList<CaptureProject>> ProjectsAsync(CancellationToken token) => bridge.ListCaptureProjectsAsync(token);

    public async Task<CaptureReview> ReadAsync(Guid project, CancellationToken token = default)
    {
        var plan = await planning.ReadForCaptureAsync(project, token).ConfigureAwait(false);
        var catalog = await shots.LoadAsync(project, token).ConfigureAwait(false);
        var library = await currentLibrary(token).ConfigureAwait(false);
        var (archived, booking, rows) = await bridge.ReadCapturesAsync(project, plan.BookingId, token).ConfigureAwait(false);
        var changes = plan.CaptureCorrections.GroupBy(x => x.TetherAssetId).ToDictionary(g => g.Key, g => g.Last());
        var original = (plan.CapturedAssets ?? []).Where(x => x.SourceKind == "Tether" && x.LibraryId is null)
            .GroupBy(x => x.AssetId).ToDictionary(g => g.Key, g => g.Select(x => x.ShotId).Distinct().ToArray());
        var photos = new List<CapturePhoto>(rows.Count);
        foreach (var row in rows)
        {
            token.ThrowIfCancellationRequested();
            var asset = row.Photo;
            var ids = original.GetValueOrDefault(asset.Id);
            Guid? initial = ids is { Length: 1 } ? ids[0] : null;
            var destination = row.LibraryId;
            var change = changes.GetValueOrDefault(asset.Id);
            var (progress, reason) = Status(row);
            bool recoverable = false;
            ShootExecutionContext? frozenReceipt = null;
            // Legacy and interrupted captures can lack a planning relation. A missing
            // receipt never inherits today's current shot/booking.
            // Always read arrival evidence, including already-filed photos.
            {
                try
                {
                    var frozen = frozenReceipt = await contexts.LoadAsync(asset.Id, token).ConfigureAwait(false);
                    if (frozen is not null)
                    {
                        if (frozen.ProjectId != project || (initial.HasValue && initial != frozen.CurrentShotId))
                            throw new InvalidDataException();
                        recoverable = !archived && row.StoppedWithoutCopy && !row.Ambiguous &&
                            row.Operation is null && row.LinkState is null && asset.ReadyAtUtc is null &&
                            !string.IsNullOrEmpty(frozen.DiscoveryFileId) &&
                            asset.StabilityState is TetherStabilityState.Pending or TetherStabilityState.Probing or TetherStabilityState.TimedOut;
                        initial = frozen.CurrentShotId;
                        destination ??= frozen.DiscoveryLibraryId;
                    }
                }
                catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or System.Text.Json.JsonException)
                { (progress, reason) = (CaptureProgress.Failed, "CAPTURE_CONTEXT_CONFLICT"); }
            }
            if (ids is { Length: > 1 }) (progress, reason) = (CaptureProgress.Failed, "CAPTURE_CONTEXT_CONFLICT");
            if (progress == CaptureProgress.Waiting && destination.HasValue && destination != library?.LibraryId)
                reason = library is null ? "LIBRARY_OFFLINE" : "LIBRARY_CHANGED";
            var pending = frozenReceipt?.AttributionRequiresConfirmation == true && (change is null || change.ShotId is null);
            var effective = change is not null ? change.ShotId : pending ? null : initial;
            var look = effective.HasValue ? catalog.Shots.FirstOrDefault(s => s.ShotId == effective)?.CaptureLookId : null;
            var evidence = frozenReceipt?.DiscoveryEventKind is string kind
                ? $"目录事件 {kind} · {frozenReceipt.DiscoveryObservedAtUtc:O} · 到达时分镜仅供核对，不代表快门时刻" : null;
            photos.Add(new(asset, initial, effective, change?.Revision ?? 0, destination, row.AssetId, progress, reason,
                recoverable && reason != "CAPTURE_CONTEXT_CONFLICT", pending, evidence, look));
        }
        return new(project, archived, plan.BookingId, booking, plan.CurrentShotId, catalog.Shots, library?.LibraryId,
            library?.DisplayName, photos);
    }

    private static (CaptureProgress, string?) Status(CaptureEntry row)
    {
        var photo = row.Photo;
        if (row.Ambiguous || row.Operation == "Conflict" || row.LinkState == "Conflict")
            return (CaptureProgress.Failed, "IDENTITY_CONFLICT");
        if (row.Operation == "Failed" || row.LinkState == "Failed")
            return (CaptureProgress.Failed, row.Error ?? "HANDOFF_IO_FAILED");
        if (row.LinkState == "Ready" && row.Operation is "Ready" or null && row.AssetId.HasValue)
            return (CaptureProgress.Filed, photo.LastErrorCode);
        if (row.Operation == "Ready") return (CaptureProgress.Failed, "IDENTITY_CONFLICT");
        if (photo.StabilityState is TetherStabilityState.Probing or TetherStabilityState.Pending)
            return row.Running ? (CaptureProgress.Processing, null) : (CaptureProgress.Failed, "SOURCE_NOT_STABLE");
        if (photo.StabilityState != TetherStabilityState.Stable)
            return (CaptureProgress.Failed, photo.LastErrorCode ?? "SOURCE_NOT_STABLE");
        if (photo.LastErrorCode is "LIBRARY_OFFLINE" or "LIBRARY_CHANGED") return (CaptureProgress.Waiting, photo.LastErrorCode);
        if (row.Operation is "Pending" or "Running" || photo.LastErrorCode == "HANDOFF_RUNNING")
            return row.Running ? (CaptureProgress.Processing, "HANDOFF_RUNNING") : (CaptureProgress.Waiting, "HANDOFF_INTERRUPTED");
        if (photo.LastErrorCode is not null) return (CaptureProgress.Failed, photo.LastErrorCode);
        return (CaptureProgress.Waiting, null);
    }

    public async Task<string?> RecheckWriteAsync(Guid project, CapturePhoto receipt, CancellationToken token = default)
    {
        var observed = receipt.Receipt;
        if (observed.ProjectId != project || observed.ReadyAtUtc.HasValue || receipt.Progress != CaptureProgress.Failed ||
            observed.StabilityState is not (TetherStabilityState.Pending or TetherStabilityState.Probing or TetherStabilityState.TimedOut))
            return "CAPTURE_STALE";
        using var guard = bridge.TryAcquireExecutionLock($"capture:{observed.Id:D}");
        if (guard is null) return "HANDOFF_RUNNING";
        var photo = await assets.GetAsync(observed.Id, token).ConfigureAwait(false);
        if (photo != observed || photo.ProjectId != project) return "CAPTURE_STALE";
        var frozen = await contexts.LoadAsync(photo.Id, token).ConfigureAwait(false);
        if (frozen is null || frozen.ProjectId != project || frozen.CurrentShotId != receipt.OriginalShot ||
            string.IsNullOrEmpty(frozen.DiscoveryFileId)) return "CAPTURE_CONTEXT_CONFLICT";
        var path = photo.SourcePath;
        if (!File.Exists(path)) return "SOURCE_MISSING";
        if (WatchFolderPathPolicy.NormalizePath(path) != photo.NormalizedSourcePath ||
            File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint)) return "SOURCE_CHANGED";
        var stable = await new FileStabilityProbe().WaitForStableAsync(path, token).ConfigureAwait(false);
        if (stable.State != TetherStabilityState.Stable || stable.Length is not > 0 || !stable.ModifiedAtUtc.HasValue)
            return "SOURCE_NOT_STABLE";
        // Keep the verified file handle open through the compare-and-set. Do not
        // accept a different file which reused the original name while offline.
        await using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (CaptureFileIdentity.Read(input.SafeFileHandle) != frozen.DiscoveryFileId || input.Length != stable.Length ||
            File.GetLastWriteTimeUtc(input.SafeFileHandle) != stable.ModifiedAtUtc.Value.UtcDateTime) return "SOURCE_CHANGED";
        token.ThrowIfCancellationRequested();
        var ready = DateTimeOffset.UtcNow;
        if (!await bridge.FinishInterruptedProbeAsync(photo, stable, ready, token).ConfigureAwait(false)) return "CAPTURE_STALE";
        if (frozen.CurrentShotId.HasValue && !frozen.AttributionRequiresConfirmation)
            await planning.AddCaptureRelationAsync(frozen.BindTetherCapture(photo.Id, ready), CancellationToken.None).ConfigureAwait(false);
        return null;
    }

    private async Task<TetherAssetRecord> CheckedAssetAsync(Guid project, Guid id, CancellationToken token)
    {
        var asset = await assets.GetAsync(id, token).ConfigureAwait(false);
        if (asset is null || asset.ProjectId != project || !await bridge.IsEditableCaptureAsync(project, id, token).ConfigureAwait(false))
            throw new InvalidDataException("照片尚未就绪、项目已归档或所属项目已改变。");
        return asset;
    }

    // A row on screen may predate a library switch, archive or a retry. Resolve the
    // committed link afresh, never substitute a file with the same name or another library.
    public async Task<AssetResolutionResult> ResolveForStudioAsync(Guid project, CapturePhoto row, CancellationToken token = default)
    {
        if (row.Receipt.ProjectId != project || row.Progress != CaptureProgress.Filed ||
            row.LibraryId is not Guid libraryId || row.AssetId is not Guid assetId)
            throw new InvalidDataException("请在当前项目选择已入库的照片。");
        var receipt = await CheckedAssetAsync(project, row.Receipt.Id, token).ConfigureAwait(false);
        var library = await currentLibrary(token).ConfigureAwait(false);
        if (library is null || library.LibraryId != libraryId || !File.Exists(library.DatabasePath))
            throw new InvalidDataException("请重新打开收片时的图库。");
        var link = await bridge.GetLinkAsync(receipt.Id, libraryId, token).ConfigureAwait(false);
        if (receipt.SessionId != row.Receipt.SessionId || link is not { State: IdentityBridgeState.Ready, SourceContentHash.Length: 64 } ||
            link.AssetId != assetId || await bridge.IsBoundElsewhereAsync(receipt.Id, libraryId, token).ConfigureAwait(false))
            throw new InvalidDataException("入库记录与当前照片不一致，请刷新后核对来源。");
        await using var repository = new SqliteAssetLibraryRepository(library.DatabasePath);
        var result = await new AssetLibraryIdentityResolver(library, repository)
            .ResolveLocalAsync(new(libraryId, assetId, link.SourceContentHash), token).ConfigureAwait(false);
        if (result.Status != AssetResolutionStatus.Available || result.ResolvedPath is null ||
            !string.Equals(result.ActualContentHash, link.SourceContentHash, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException(result.Message ?? "原片不可用或内容已经改变。");
        if (await handoff.ResolveLinkAsync(receipt.Id, token).ConfigureAwait(false) != link ||
            !await bridge.IsEditableCaptureAsync(project, receipt.Id, token).ConfigureAwait(false))
            throw new InvalidDataException("核验期间图库、收片或项目已改变，请刷新后重试。");
        return result;
    }

    public async Task AssignAsync(Guid project, CapturePhoto receipt, Guid shot, CancellationToken token = default)
    {
        var photo = await CheckedAssetAsync(project, receipt.Receipt.Id, token).ConfigureAwait(false);
        var frozen = await contexts.LoadAsync(photo.Id, token).ConfigureAwait(false);
        if (receipt.Reason == "CAPTURE_CONTEXT_CONFLICT" || receipt.Receipt.ProjectId != project ||
            (frozen is not null && (frozen.ProjectId != project || frozen.CurrentShotId != receipt.OriginalShot)))
            throw new InvalidDataException("原始收片记录不一致，请核对后再调整。");
        await planning.CorrectCaptureAsync(shots, project, photo.Id, frozen?.AttributionRequiresConfirmation == true ? null : receipt.OriginalShot,
            receipt.EffectiveShot, receipt.CorrectionRevision, shot, token).ConfigureAwait(false);
    }

    public async Task AssignBatchAsync(Guid project, IReadOnlyList<(CapturePhoto Photo, Guid? Shot)> edits, CancellationToken token=default)
    {
        var changes=new List<CaptureAssignmentChange>();
        foreach(var (receipt,shot) in edits)
        {
            var photo=await CheckedAssetAsync(project,receipt.Receipt.Id,token).ConfigureAwait(false);
            var frozen=await contexts.LoadAsync(photo.Id,token).ConfigureAwait(false);
            if(receipt.Reason=="CAPTURE_CONTEXT_CONFLICT" || receipt.Receipt.ProjectId!=project ||
                (frozen is not null && (frozen.ProjectId!=project || frozen.CurrentShotId!=receipt.OriginalShot)))
                throw new InvalidDataException("原始收片记录不一致，请核对后再调整。");
            changes.Add(new(photo.Id,frozen?.AttributionRequiresConfirmation==true?null:receipt.OriginalShot,
                receipt.EffectiveShot,receipt.CorrectionRevision,shot));
        }
        await planning.CorrectCaptureBatchAsync(shots,project,changes,token).ConfigureAwait(false);
    }

    public async Task<string?> RetryAsync(Guid project, Guid id, Guid library, CancellationToken token = default)
    {
        var photo = await CheckedAssetAsync(project, id, token).ConfigureAwait(false);
        var error = await handoff.RetryCaptureAsync(photo, library, token).ConfigureAwait(false);
        // Never replace a concurrent watcher, copy error, or a more recent retry's result.
        if (error is not ("HANDOFF_RUNNING" or "LIBRARY_CHANGED" or "LIBRARY_OFFLINE") &&
            (photo.LastErrorCode is null || photo.LastErrorCode.StartsWith("HANDOFF_", StringComparison.Ordinal) ||
             photo.LastErrorCode.StartsWith("LIBRARY_", StringComparison.Ordinal) || photo.LastErrorCode is "SOURCE_MISSING" or "ANNOTATION_CONFLICT"))
            await bridge.RecordRetryAsync(photo, error, token).ConfigureAwait(false);
        return error;
    }
}
