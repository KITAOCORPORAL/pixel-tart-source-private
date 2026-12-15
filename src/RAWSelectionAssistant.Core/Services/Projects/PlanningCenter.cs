using System.Collections.Concurrent;
using System.Text.Json;
using RAWSelectionAssistant.Core.Services.AssetLibrary.VisualAnalysis;

namespace RAWSelectionAssistant.Core.Services.Projects;

public sealed record PlanningSummary(
    string ShootGoal = "",
    IReadOnlyList<string>? Keywords = null,
    string ClientRequirements = "",
    string MustCapture = "",
    string Notes = "",
    string OutputPurpose = "")
{
    [System.Text.Json.Serialization.JsonExtensionData]
    public Dictionary<string, JsonElement>? Extensions { get; init; }
    public PlanningSummary Normalize() => this with
    {
        ShootGoal = ShootGoal.Trim(),
        Keywords = (Keywords ?? []).Select(value => value.Trim()).Where(value => value.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).Take(30).ToArray(),
        ClientRequirements = ClientRequirements.Trim(), MustCapture = MustCapture.Trim(), Notes = Notes.Trim(), OutputPurpose = OutputPurpose.Trim()
    };
}

public enum PlanningVisualLinkKind { InspirationBoard, FreeCanvas }
public enum PlanningCanvasRole { Overview, Scene, Styling, Lighting, Pose, Storyboard, Scratch }

public sealed record PlanningVisualLink(Guid LinkId, PlanningVisualLinkKind Kind, Guid TargetId, string Title,
    PlanningCanvasRole Role = PlanningCanvasRole.Overview, DateTimeOffset? LinkedAt = null)
{
    [System.Text.Json.Serialization.JsonExtensionData]
    public Dictionary<string, JsonElement>? Extensions { get; init; }
    public PlanningVisualLink Normalize()
    {
        if (LinkId == Guid.Empty || TargetId == Guid.Empty || string.IsNullOrWhiteSpace(Title)) throw new ArgumentException("A visual link requires stable identities and a title.");
        return this with { Title = Title.Trim(), LinkedAt = LinkedAt ?? DateTimeOffset.UtcNow };
    }
}

/// <summary>Non-owning relationship. It never owns, moves, renames or deletes an asset source.</summary>
public sealed record ShotCaptureRelation(Guid? LibraryId, Guid AssetId, Guid ShotId, Guid ProjectId, Guid? BookingId,
    DateTimeOffset CapturedAt, long ExecutionRevision, string SourceKind = "Library")
{
    [System.Text.Json.Serialization.JsonExtensionData]
    public Dictionary<string, JsonElement>? Extensions { get; init; }
    public string StableKey => $"{SourceKind}:{LibraryId?.ToString("N")??"none"}:{AssetId:N}:{ShotId:N}";
    public ShotCaptureRelation Validate()
    {
        if (LibraryId == Guid.Empty || AssetId == Guid.Empty || ShotId == Guid.Empty || ProjectId == Guid.Empty || ExecutionRevision < 0 || string.IsNullOrWhiteSpace(SourceKind))
            throw new ArgumentException("A capture relation requires stable asset, project and shot identities.");
        return this;
    }
}

public sealed record PlanningProjectState(Guid ProjectId, Guid? BookingId = null, PlanningSummary? Summary = null,
    Guid? CurrentShotId = null, IReadOnlyList<PlanningVisualLink>? VisualLinks = null,
    IReadOnlyList<ShotCaptureRelation>? CapturedAssets = null, long Revision = 0,
    DateTimeOffset? UpdatedAt = null, int Version = 1)
{
    // Optional additive extension: existing version-1 plans and execution relations stay intact.
    [System.Text.Json.Serialization.JsonExtensionData]
    public Dictionary<string, JsonElement>? Extensions { get; init; }
    public PlanningDocument? Document { get; init; }
    public IReadOnlyList<CaptureCorrection> CaptureCorrections { get; init; } = [];
    public IReadOnlyList<PlanningReferenceOutcome> ReferenceOutcomes { get; init; } = [];
    public PlanningProjectState Normalize()
    {
        if (ProjectId == Guid.Empty || Revision < 0 || Version != 1) throw new ArgumentException("Planning state identity, revision or version is invalid.");
        if (Document?.Package is { } package) { package.Validate(); if (package.ProjectId != ProjectId) throw new InvalidDataException("文档包项目身份不匹配。"); }
        var links = (VisualLinks ?? []).Select(link => link.Normalize()).GroupBy(link => link.LinkId).Select(group => group.First()).ToArray();
        if (CaptureCorrections is null || CaptureCorrections.Any(row => row.ProjectId != ProjectId || row.TetherAssetId == Guid.Empty ||
            row.ShotId == Guid.Empty || row.PreviousShotId == Guid.Empty || row.Revision <= 0))
            throw new InvalidDataException("分镜归属调整记录不完整。");
        var captures = (CapturedAssets ?? []).Select(item => item.Validate()).ToArray();
        if (captures.Any(item => item.ProjectId != ProjectId)) throw new ArgumentException("Captured assets must belong to the planning project.");
        return this with { Document = Document?.EnsureIdentity(ProjectId), Summary = (Summary ?? new()).Normalize(), VisualLinks = links, CapturedAssets = captures.GroupBy(item => item.StableKey, StringComparer.Ordinal).Select(group => group.First()).ToArray(), UpdatedAt = UpdatedAt ?? DateTimeOffset.UtcNow };
    }
}

public sealed partial class PlanningProjectStore(string directory)
{
    public IReadOnlyList<PlanningRecoveryItem> LastRecovery {get;private set;}=[];
    public string StorageRoot => Path.GetFullPath(directory);
    public bool Exists(Guid projectId) => File.Exists(FilePath(projectId));
    public Task UpdateDocumentAsync(Guid projectId, PlanningDocument document, PlanningSummary summary, CancellationToken token = default) =>
        UpdateAsync(projectId, state => state with { Document = PrepareDocument(document, state.Document?.Package, projectId), Summary = summary }, token);
    /// <summary>Append only after rendering, without journaling a not-yet-committed revision or replacing concurrent text edits.</summary>
    public Task AppendCanvasRevisionAsync(Guid projectId,Guid documentId,PlanningCanvasRevision revision,CancellationToken token=default,Action? beforeCommit=null)=>
        UpdateAsync(projectId,state=>{
            var document=(state.Document??throw new InvalidDataException("策划文档尚未保存。")).EnsureIdentity(projectId);
            if(document.Package!.DocumentId!=documentId||revision.EditableSnapshot.ProjectId!=projectId)throw new InvalidDataException("策划/画布项目或文档身份已改变。");
            revision.Validate();RAWSelectionAssistant.Core.Services.FreeCanvas.CanvasDocumentStore.Validate(revision.EditableSnapshot);
            if(document.Package.CanvasRevisions.Any(r=>r.RevisionId==revision.RevisionId))return Task.FromResult(state);
            return Task.FromResult(state with{Document=document with{Package=document.Package with{CanvasRevisions=document.Package.CanvasRevisions.Append(revision).ToArray()}}});
        },token,beforeCommit:beforeCommit);
    private PlanningDocument PrepareDocument(PlanningDocument document, PlanningDocumentPackage? existing, Guid projectId)
    {
        var migrated = (document with { Package = document.Package ?? existing }).EnsureIdentity(projectId);
        return PlanningProjectCopyStorage.Bind(PlanningImageStorage.BindDocument(migrated with { Package = migrated.Package! with { Body = document.Body } },StorageRoot,saving:true),StorageRoot);
    }
    public Task LinkBookingAsync(Guid projectId, Guid bookingId, CancellationToken token = default) =>
        UpdateAsync(projectId, state => state with { BookingId = bookingId }, token);
    public string DraftPath(Guid projectId) => FilePath(projectId) + ".draft";
    public async Task WriteDraftAsync(Guid projectId, PlanningDocument document, PlanningSummary summary, CancellationToken token = default, IReadOnlyList<ProjectShot>? shots = null)
    {
        document=PlanningProjectCopyStorage.Bind(PlanningImageStorage.BindDocument(document,StorageRoot,saving:true),StorageRoot);
        var path = DraftPath(projectId);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            await using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            { await JsonSerializer.SerializeAsync(stream, new PlanningDocumentDraft(projectId, document, summary, shots), cancellationToken: token).ConfigureAwait(false); await stream.FlushAsync(token).ConfigureAwait(false); stream.Flush(true); }
            token.ThrowIfCancellationRequested(); File.Move(temporary, path, true);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }
    public async Task<PlanningDocumentDraft?> LoadDraftAsync(Guid projectId, CancellationToken token = default)
    {
        var path = DraftPath(projectId);
        if (!File.Exists(path)) return null;
        await using var stream = File.OpenRead(path);
        var draft = await JsonSerializer.DeserializeAsync<PlanningDocumentDraft>(stream, cancellationToken: token).ConfigureAwait(false);
        if (draft?.ProjectId != projectId) throw new InvalidDataException("Draft project identity mismatch.");
        if (draft.Shots?.Any(shot => shot.ProjectId != projectId) == true) throw new InvalidDataException("Draft shot project identity mismatch.");
        return draft with{Document=PlanningProjectCopyStorage.Bind(PlanningImageStorage.BindDocument(draft.Document,StorageRoot),StorageRoot)};
    }
    public void ClearDraft(Guid projectId) { var path = DraftPath(projectId); if (File.Exists(path)) File.Delete(path); }
    private static readonly ConcurrentDictionary<string, SemaphoreSlim> Gates = new(StringComparer.OrdinalIgnoreCase);
    private string FilePath(Guid projectId) => Path.Combine(Path.GetFullPath(directory), $"{projectId:N}.planning.json");

    public Task<PlanningProjectState> LoadAsync(Guid projectId, CancellationToken token = default) =>
        LoadCoreAsync(projectId, recoverCopies: true, token);

    public Task<PlanningProjectState> ReadForCaptureAsync(Guid projectId, CancellationToken token) =>
        LoadCoreAsync(projectId, recoverCopies: false, token);

    private async Task<PlanningProjectState> LoadCoreAsync(Guid projectId, bool recoverCopies, CancellationToken token)
    {
        if (projectId == Guid.Empty) throw new ArgumentException("A project is required.", nameof(projectId));
        var path = FilePath(projectId); var gate = Gates.GetOrAdd(path, _ => new(1, 1)); await gate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            var state = await ReadAsync(projectId, path, token).ConfigureAwait(false);
            if (recoverCopies && state.Document is { } doc) LastRecovery = PlanningCopyRecovery.Recover(StorageRoot, projectId, doc);
            return state;
        }
        finally { gate.Release(); }
    }

    public Task SaveAsync(PlanningProjectState value, CancellationToken token = default) => UpdateAsync(value.ProjectId, _ => value, token);
    public Task UpdateSummaryAsync(Guid projectId, PlanningSummary summary, CancellationToken token = default) => UpdateAsync(projectId, state => state with { Summary = summary }, token);
    public Task SetCurrentShotAsync(Guid projectId, Guid? shotId, CancellationToken token = default) => UpdateAsync(projectId, state => state with { CurrentShotId = shotId }, token);
    public Task AddVisualLinkAsync(Guid projectId, PlanningVisualLink link, CancellationToken token = default) => UpdateAsync(projectId, state => state with { VisualLinks = state.VisualLinks!.Where(item => item.LinkId != link.LinkId).Append(link).ToArray() }, token);
    public Task RemoveVisualLinkAsync(Guid projectId, Guid linkId, CancellationToken token = default) => UpdateAsync(projectId, state => state with { VisualLinks = state.VisualLinks!.Where(item => item.LinkId != linkId).ToArray() }, token);
    public Task LinkReferenceOutcomeAsync(Guid projectId, PlanningReferenceOutcome relation, CancellationToken token = default) =>
        UpdateAsync(projectId, state => state with { ReferenceOutcomes = state.ReferenceOutcomes.Where(x => x.ReferenceId != relation.ReferenceId || x.LibraryId != relation.LibraryId || x.AssetId != relation.AssetId).Append(relation.Validate()).ToArray() }, token);
    public Task AddCaptureRelationAsync(ShotCaptureRelation relation, CancellationToken token = default) => UpdateAsync(relation.ProjectId, state =>
        state.CapturedAssets!.Any(r => r.StableKey == relation.StableKey) ? state : state with { CapturedAssets = state.CapturedAssets!.Append(relation).ToArray() }, token);

    private async Task<PlanningProjectState> ReadAsync(Guid projectId, string path, CancellationToken token)
    {
        if (!File.Exists(path)) return new PlanningProjectState(projectId).Normalize();
        await using var stream = File.OpenRead(path);
        var value = await JsonSerializer.DeserializeAsync<PlanningProjectState>(stream, cancellationToken: token).ConfigureAwait(false) ?? throw new InvalidDataException("Planning state is empty.");
        if (value.ProjectId != projectId) throw new InvalidDataException("Planning project identity does not match the file.");
        var normalized=value.Normalize();
        return normalized.Document is null?normalized:normalized with{Document=PlanningProjectCopyStorage.Bind(PlanningImageStorage.BindDocument(normalized.Document,StorageRoot),StorageRoot)};
    }

    private Task UpdateAsync(Guid projectId, Func<PlanningProjectState, PlanningProjectState> update, CancellationToken token) =>
        UpdateAsync(projectId, state => Task.FromResult(update(state)), token);
    private async Task UpdateAsync(Guid projectId, Func<PlanningProjectState, Task<PlanningProjectState>> update, CancellationToken token, Action? rollback = null,Action? beforeCommit=null)
    {
        if (projectId == Guid.Empty) throw new ArgumentException("A project is required.", nameof(projectId));
        var path = FilePath(projectId); var gate = Gates.GetOrAdd(path, _ => new(1, 1)); await gate.WaitAsync(token).ConfigureAwait(false);
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            var current = await ReadAsync(projectId, path, token).ConfigureAwait(false);
            var edited = await update(current).ConfigureAwait(false);
            if (ReferenceEquals(edited, current)) return;
            var next = edited with { Revision = current.Revision + 1, UpdatedAt = DateTimeOffset.UtcNow };
            next = next.Normalize();if(next.Document is {} doc)next=next with{Document=PlanningProjectCopyStorage.Bind(PlanningImageStorage.BindDocument(doc,StorageRoot,saving:true),StorageRoot)}; Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            await using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            { await JsonSerializer.SerializeAsync(stream, next, cancellationToken: token).ConfigureAwait(false); await stream.FlushAsync(token).ConfigureAwait(false); stream.Flush(true); }
            token.ThrowIfCancellationRequested(); PlanningMigrationBackup.PreserveLegacy(path, shots: false);
            beforeCommit?.Invoke();token.ThrowIfCancellationRequested(); File.Move(temporary, path, true);
        }
        catch { rollback?.Invoke(); throw; }
        finally { StagedWriteCleanup.ReleaseWriter(temporary, gate); }
    }
}

public sealed record ShootExecutionContext(Guid ProjectId, Guid? BookingId, Guid? CurrentShotId,
    IReadOnlyList<Guid> ShotSequence, IReadOnlyList<ProjectShotReference> ShotReferences,
    Guid? EffectiveReferenceLookId, ProjectPaletteReference? ProjectPalette, ProjectToneTarget? ToneTarget,
    IReadOnlyList<Guid> PinnedReferenceIds, string? ShootNotes, long Revision)
{
    // Optional on RC4 receipts. An explicitly empty destination requires an operator retry.
    public Guid? DiscoveryLibraryId { get; init; }
    public Guid? CaptureLookId { get; init; }
    public string? CaptureLookName { get; init; }
    // A folder event is evidence of arrival, never proof of shutter-time grouping.
    // Absent on legacy receipts; historical assignments keep their original interpretation.
    public bool AttributionRequiresConfirmation { get; init; }
    public string? DiscoveryEventKind { get; init; }
    public DateTimeOffset? DiscoveryObservedAtUtc { get; init; }
    public bool DiscoveredWithoutLibrary { get; init; }
    // Optional source guard for explicit recovery of an interrupted first write.
    public string? DiscoveryFileId { get; init; }

    public ShotCaptureRelation BindCapture(Guid libraryId, Guid assetId, DateTimeOffset capturedAt)
    {
        if (CurrentShotId is not Guid shotId) throw new InvalidOperationException("No current shot was frozen for this capture.");
        if (AttributionRequiresConfirmation) throw new InvalidOperationException("Folder arrival requires an explicit shot assignment.");
        return new ShotCaptureRelation(libraryId, assetId, shotId, ProjectId, BookingId, capturedAt, Revision).Validate();
    }
    public ShotCaptureRelation BindTetherCapture(Guid tetherAssetId, DateTimeOffset capturedAt)
    {
        if (CurrentShotId is not Guid shotId) throw new InvalidOperationException("No current shot was frozen for this capture.");
        if (AttributionRequiresConfirmation) throw new InvalidOperationException("Folder arrival requires an explicit shot assignment.");
        return new ShotCaptureRelation(null, tetherAssetId, shotId, ProjectId, BookingId, capturedAt, Revision, "Tether").Validate();
    }
}

public sealed class PlanningExecutionContextService(ProjectShotStore shots, PlanningProjectStore planning,
    ProjectVisualReferenceStore visuals, ReferenceLookStore looks)
{
    public async Task<ShootExecutionContext> BuildAsync(Guid projectId, Guid? sessionLookId = null, CancellationToken token = default)
    {
        var state = await planning.LoadAsync(projectId, token).ConfigureAwait(false);
        var active = await ActiveShotsAsync(projectId, token).ConfigureAwait(false);
        var current = active.FirstOrDefault(shot => shot.ShotId == state.CurrentShotId) ?? active.FirstOrDefault();
        return await CreateAsync(state, active, current, sessionLookId, token).ConfigureAwait(false);
    }

    // A reference shown by default is not permission to assign incoming files to that shot.
    public async Task<(ProjectShot[] Active, ShootExecutionContext? Context)> LoadForCaptureAsync(
        Guid projectId, CancellationToken token = default)
    {
        var (active, receipt) = await LoadDiscoveryAsync(projectId, token).ConfigureAwait(false);
        return (active, receipt.CurrentShotId.HasValue ? receipt : null);
    }

    public async Task<(ProjectShot[] Active, ShootExecutionContext Context)> LoadDiscoveryAsync(
        Guid projectId, CancellationToken token = default)
    {
        var active = await ActiveShotsAsync(projectId, token).ConfigureAwait(false);
        var state = await planning.ReadForCaptureAsync(projectId, token).ConfigureAwait(false);
        var current = active.FirstOrDefault(shot => shot.ShotId == state.CurrentShotId);
        return (active, current is null
            ? new(projectId, state.BookingId, null, active.Select(s => s.ShotId).ToArray(), [], null, null, null, [], null, state.Revision)
            : await CreateAsync(state, active, current, null, token).ConfigureAwait(false));
    }

    private async Task<ProjectShot[]> ActiveShotsAsync(Guid projectId, CancellationToken token)
    {
        var catalog = await shots.LoadAsync(projectId, token).ConfigureAwait(false);
        return catalog.Shots.Where(shot => !shot.IsArchived).OrderBy(shot => shot.Order).ToArray();
    }

    private async Task<ShootExecutionContext> CreateAsync(PlanningProjectState state, ProjectShot[] active,
        ProjectShot? current, Guid? sessionLookId, CancellationToken token)
    {
        var projectId = state.ProjectId;
        var visual = await visuals.LoadAsync(projectId, token).ConfigureAwait(false);
        var lookCatalog = await looks.LoadAsync(token).ConfigureAwait(false);
        lookCatalog.ProjectDefaults.TryGetValue(projectId, out var projectDefaultLookId);
        var effective = ReferenceLookResolver.Resolve(current?.ReferenceLookId, projectDefaultLookId == Guid.Empty ? null : projectDefaultLookId, sessionLookId);
        return new(projectId, state.BookingId, current?.ShotId, active.Select(shot => shot.ShotId).ToArray(), current?.References ?? [], effective,
            visual.DefaultPalette, visual.DefaultToneTarget, current?.References.Where(reference => reference.IsPinned).Select(reference => reference.ReferenceId).ToArray() ?? [], current?.Notes, state.Revision)
            { CaptureLookId = current?.CaptureLookId, CaptureLookName = current?.CaptureLookName };
    }
}
