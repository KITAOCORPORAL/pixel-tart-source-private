using RAWSelectionAssistant.Core.Models;
using RAWSelectionAssistant.Core.Services.AssetLibrary;
using RAWSelectionAssistant.Core.Services.Database;
using RAWSelectionAssistant.Core.Services.Projects;

namespace RAWSelectionAssistant.Core.Services.Tethering;

public enum CaptureProgress { Processing, Waiting, Filed, Failed }
public sealed record CapturePhoto(TetherAssetRecord Receipt, Guid? OriginalShot, Guid? EffectiveShot,
    long CorrectionRevision, Guid? LibraryId, Guid? AssetId, CaptureProgress Progress, string? Reason);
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
            // Legacy and interrupted captures can lack a planning relation. A missing
            // receipt never inherits today's current shot/booking.
            if (initial is null || destination is null)
            {
                try
                {
                    var frozen = await contexts.LoadAsync(asset.Id, token).ConfigureAwait(false);
                    if (frozen is not null)
                    {
                        if (frozen.ProjectId != project || (initial.HasValue && initial != frozen.CurrentShotId))
                            throw new InvalidDataException();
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
            photos.Add(new(asset, initial, change?.ShotId ?? initial, change?.Revision ?? 0, destination, row.AssetId, progress, reason));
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

    private async Task<TetherAssetRecord> CheckedAssetAsync(Guid project, Guid id, CancellationToken token)
    {
        var asset = await assets.GetAsync(id, token).ConfigureAwait(false);
        if (asset is null || asset.ProjectId != project || !await bridge.IsEditableCaptureAsync(project, id, token).ConfigureAwait(false))
            throw new InvalidDataException("照片尚未就绪、项目已归档或所属项目已改变。");
        return asset;
    }

    public async Task AssignAsync(Guid project, CapturePhoto receipt, Guid shot, CancellationToken token = default)
    {
        var photo = await CheckedAssetAsync(project, receipt.Receipt.Id, token).ConfigureAwait(false);
        var frozen = await contexts.LoadAsync(photo.Id, token).ConfigureAwait(false);
        if (receipt.Reason == "CAPTURE_CONTEXT_CONFLICT" || receipt.Receipt.ProjectId != project ||
            (frozen is not null && (frozen.ProjectId != project || frozen.CurrentShotId != receipt.OriginalShot)))
            throw new InvalidDataException("原始收片记录不一致，请核对后再调整。");
        await planning.CorrectCaptureAsync(shots, project, photo.Id, receipt.OriginalShot,
            receipt.EffectiveShot, receipt.CorrectionRevision, shot, token).ConfigureAwait(false);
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
