using PixelTart.SelectionApi.Contracts;
using System.Text.Json;

namespace PixelTart.SelectionApi.Server;

public sealed partial class LocalDevSelectionRepository
{
    public Task<SelectionMutationResponse> Comment(string publicId, Guid asset, string token,
        SelectionCommentRequest request, CancellationToken ct) => State(db =>
    {
        var owner = db.Values.FirstOrDefault(p => p.PublicId == publicId)
            ?? throw Fail(404, "ProjectNotFound", "Album not found.");
        var project = Auth(db, owner.Id, token, true);
        if (project.Locked) throw Fail(409, "SelectionLocked", "Confirmed result is locked.");
        if (!project.Rule.AllowComments) throw Fail(403, "CommentsDisabled", "Comments are disabled.");
        if (project.Rule.DeadlineUtc <= DateTimeOffset.UtcNow)
            throw Fail(409, "SelectionDeadlineExpired", "Selection deadline has passed.");
        if (string.IsNullOrWhiteSpace(request.OperationId) || request.OperationId.Length > 128)
            throw Fail(400, "InvalidOperationId", "Operation identity required.");
        var note = (request.CustomerNote ?? string.Empty).Trim();
        if (note.Length > 2000 || note.Any(c => char.IsControl(c) && c is not '\n' and not '\r' and not '\t'))
            throw Fail(400, "CommentInvalid", "A comment must contain at most 2000 text characters.");
        if (!project.Assets.TryGetValue(asset, out var item))
            throw Fail(404, "AssetNotFound", "Asset is not in this album.");
        var fingerprint = Hash(JsonSerializer.Serialize(new { kind = "comment", asset, note, request.ExpectedSelectionVersion }, Json));
        if (project.Operations.Contains(request.OperationId))
        {
            if (!project.MutationFingerprints.TryGetValue(request.OperationId, out var prior) || prior != fingerprint || (item.CustomerNote ?? string.Empty) != note)
                throw Fail(409, "IdempotencyConflict", "Comment retry changed or a newer comment is already stored.");
            return Task.FromResult(Mutation(project, asset));
        }
        if (request.ExpectedSelectionVersion != project.Version || request.ExpectedRevision != project.Revision)
            throw Fail(409, "SelectionConflict", "Refresh current selection before editing.");
        project.Assets[asset] = item with { CustomerNote = note.Length == 0 ? null : note };
        project.Operations.Add(request.OperationId);
        project.MutationFingerprints[request.OperationId] = fingerprint;
        project.Revision++;
        return Task.FromResult(Mutation(project, asset));
    }, true, ct);

    public Task<ReopenSelectionResponse> Reopen(Guid id, string token, ReopenSelectionRequest request,
        CancellationToken ct) => State(db =>
    {
        var project = Auth(db, id, token);
        if (string.IsNullOrWhiteSpace(request.OperationId) || request.OperationId.Length > 128)
            throw Fail(400, "InvalidOperationId", "Operation identity required.");
        var key = "reopen/" + request.OperationId;
        var fingerprint = Hash(JsonSerializer.Serialize(request, Json));
        if (project.MutationFingerprints.TryGetValue(key, out var prior))
        {
            if (prior != fingerprint) throw Fail(409, "IdempotencyConflict", "Reopen retry changed.");
            return Task.FromResult(new ReopenSelectionResponse(id, project.Version, project.Revision, project.Locked, project.ConfirmationHistory.Count));
        }
        if (!project.Locked || request.ExpectedSelectionVersion != project.Version || request.ExpectedRevision != project.Revision)
            throw Fail(409, "SelectionConflict", "Only the current confirmed revision can be reopened.");
        if (project.Expires <= DateTimeOffset.UtcNow || project.Rule.DeadlineUtc <= DateTimeOffset.UtcNow)
            throw Fail(409, "SelectionDeadlineExpired", "Extend access before allowing another submission.");
        // Pre-RC8 albums acquire their immutable receipt before clearing the current lock.
        if (!project.ConfirmationHistory.Any(s => s.SelectionVersion == project.Version))
            project.ConfirmationHistory.Add(Snapshot(project));
        project.Version++;
        project.Revision++;
        project.Locked = false;
        project.ConfirmedAt = null;
        project.ConfirmedRevision = null;
        project.Status = "Published";
        project.Operations.Clear();
        project.MutationFingerprints[key] = fingerprint;
        return Task.FromResult(new ReopenSelectionResponse(id, project.Version, project.Revision, false, project.ConfirmationHistory.Count));
    }, true, ct);

    public Task<IReadOnlyList<FinalSelectionSnapshotResponse>> History(Guid id, string token, CancellationToken ct) => State(db =>
    {
        var project = Auth(db, id, token);
        IReadOnlyList<FinalSelectionSnapshotResponse> history = project.ConfirmationHistory.ToArray();
        if (project.Locked && !history.Any(s => s.SelectionVersion == project.Version))
            history = [.. history, Snapshot(project)];
        return Task.FromResult(history);
    }, ct: ct);
}
