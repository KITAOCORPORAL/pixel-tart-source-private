using RAWSelectionAssistant.Core.Models;
using RAWSelectionAssistant.Core.Services.Projects;

namespace RAWSelectionAssistant.ViewModels;

internal sealed record PlanningLocalDeliveryTarget(Guid ProjectId, Guid DocumentId, long EditorGeneration,
    string PlanningRoot);

internal sealed record PlanningLocalDeliveryStamp(PlanningLocalDeliveryTarget Target, long EditRevision,
    PlanningDocument Document, PlanningSummary? Summary, ProjectShot[] Shots, ShootBooking? Booking,
    IReadOnlyList<PlanningVisualLink>? VisualLinks);

public sealed partial class PlanningCenterViewModel
{
    internal PlanningLocalDeliveryTarget? GetLocalDeliveryTarget() =>
        !IsOverview && !IsPlanningLoading && ProjectId is Guid project && PlanningDocumentId is Guid document
            ? new(project, document, EditorGeneration, _planning.StorageRoot)
            : null;

    internal PlanningLocalDeliveryStamp CaptureLocalDeliveryStamp(PlanningLocalDeliveryTarget target) =>
        new(target, _editRevision, _document, _state?.Summary, Shots.Select(shot => ShotDraft(shot.ShotId)).ToArray(),
            _booking, _state?.VisualLinks);

    internal bool IsLocalDeliveryCurrent(PlanningLocalDeliveryStamp stamp) =>
        GetLocalDeliveryTarget() == stamp.Target && _editRevision == stamp.EditRevision &&
        _document == stamp.Document && _state?.Summary == stamp.Summary && _booking == stamp.Booking &&
        (_state?.VisualLinks ?? []).SequenceEqual(stamp.VisualLinks ?? []) &&
        Shots.Select(shot => ShotDraft(shot.ShotId)).SequenceEqual(stamp.Shots);
}
