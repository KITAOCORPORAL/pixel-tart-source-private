namespace RAWSelectionAssistant.Core.Services.Projects;

// The original receipt and both historical relations are immutable. Corrections are a separate,
// ordered part of the existing planning file so old project readers can preserve them as extensions.
public sealed record CaptureCorrection(Guid TetherAssetId, Guid ProjectId, Guid? PreviousShotId,
    Guid? ShotId, DateTimeOffset UpdatedAtUtc, long Revision);

public sealed record CaptureAssignmentChange(Guid TetherAssetId, Guid? OriginalShotId, Guid? ExpectedShotId,
    long ExpectedRevision, Guid? ShotId);

public sealed partial class PlanningProjectStore
{
    internal Task CorrectCaptureAsync(ProjectShotStore shots, Guid project, Guid tetherId, Guid? original,
        Guid? previous, long expectedRevision, Guid shotId, CancellationToken token) =>
        CorrectCaptureBatchAsync(shots, project, [new(tetherId, original, previous, expectedRevision, shotId)], token);

    internal Task CorrectCaptureBatchAsync(ProjectShotStore shots, Guid project,
        IReadOnlyList<CaptureAssignmentChange> changes, CancellationToken token) =>
        shots.WithCatalogLockAsync(project, catalog =>
        {
            if(changes.Count == 0 || changes.Select(x=>x.TetherAssetId).Distinct().Count()!=changes.Count ||
                changes.Any(x=>x.TetherAssetId==Guid.Empty || x.ShotId==Guid.Empty || x.ExpectedRevision<0))
                throw new InvalidDataException("请选择有效且不重复的收片记录。");
            if (changes.Any(x=>x.ShotId.HasValue && !catalog.Shots.Any(s => s.ShotId == x.ShotId && !s.IsArchived)))
                throw new InvalidDataException("分镜已归档或不属于此项目，请重新选择。");
            return UpdateAsync(project, state =>
            {
                foreach(var change in changes)
                {
                    var last=state.CaptureCorrections.LastOrDefault(x=>x.TetherAssetId==change.TetherAssetId);
                    if((last?.Revision??0)!=change.ExpectedRevision || (last is null?change.OriginalShotId:last.ShotId)!=change.ExpectedShotId)
                        throw new InvalidDataException("照片归属已变化，请刷新后再试。");
                }
                var appended=changes.Where(x=>x.ExpectedShotId!=x.ShotId).Select(x=>new CaptureCorrection(x.TetherAssetId,
                    project,x.ExpectedShotId,x.ShotId,DateTimeOffset.UtcNow,checked(state.Revision+1))).ToArray();
                return appended.Length==0?state:state with {CaptureCorrections=state.CaptureCorrections.Concat(appended).ToArray()};
            },token);
        },token);
}
