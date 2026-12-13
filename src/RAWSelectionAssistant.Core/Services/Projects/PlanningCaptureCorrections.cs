namespace RAWSelectionAssistant.Core.Services.Projects;

// The original receipt and both historical relations are immutable. Corrections are a separate,
// ordered part of the existing planning file so old project readers can preserve them as extensions.
public sealed record CaptureCorrection(Guid TetherAssetId, Guid ProjectId, Guid? PreviousShotId,
    Guid ShotId, DateTimeOffset UpdatedAtUtc, long Revision);

public sealed partial class PlanningProjectStore
{
    internal Task CorrectCaptureAsync(ProjectShotStore shots, Guid project, Guid tetherId, Guid? original,
        Guid? previous, long expectedRevision, Guid shotId, CancellationToken token) =>
        shots.WithCatalogLockAsync(project, catalog =>
        {
            if (!catalog.Shots.Any(s => s.ShotId == shotId && !s.IsArchived))
                throw new InvalidDataException("分镜已归档或不属于此项目，请重新选择。");
            return UpdateAsync(project, state =>
            {
                var last = state.CaptureCorrections.LastOrDefault(x => x.TetherAssetId == tetherId);
                if ((last?.Revision ?? 0) != expectedRevision || (last?.ShotId ?? original) != previous)
                    throw new InvalidDataException("照片归属已变化，请刷新后再试。");
                if (previous == shotId) return state;
                var correction = new CaptureCorrection(tetherId, project, previous, shotId,
                    DateTimeOffset.UtcNow, checked(state.Revision + 1));
                return state with { CaptureCorrections = state.CaptureCorrections.Append(correction).ToArray() };
            }, token);
        }, token);
}
