using RAWSelectionAssistant.Core.Services.Projects;

namespace RAWSelectionAssistant.ViewModels;

public sealed partial class PlanningCenterViewModel
{
    public PlanningUiLayout UiLayout => _document.UiLayout.Normalize();
    public async Task<bool> SaveUiLayoutAsync(PlanningUiLayout layout)
    {
        if(ProjectId is null || !await FlushAsync())return false;
        UpdateDocument(_document with{UiLayout=layout.Normalize()});return await FlushAsync();
    }
    public Guid? PlanningDocumentId => _document.Package?.DocumentId;
    public IReadOnlyList<PlanningShotColumn> ShotColumns => _document.ShotColumns.Where(c => !c.Archived).ToArray();
    public IReadOnlyList<PlanningShotColumn> ArchivedShotColumns => _document.ShotColumns.Where(c => c.Archived).ToArray();
    public ProjectShot ShotDraft(Guid id) => _pendingShots.GetValueOrDefault(id) ?? Shots.First(s => s.ShotId == id);
    public void StageShot(ProjectShot shot)
    {
        if (ProjectId != shot.ProjectId || shot.ShotId == Guid.Empty) throw new ArgumentException("镜头不属于当前策划。");
        _pendingShots[shot.ShotId] = shot;
        QueueDocumentSave();
    }
    public async Task<bool> SelectContentSafelyAsync(string page)
    {
        page = page == "自定义" ? "文档内容" : page;
        if (!ContentPages.Contains(page) || !await FlushAsync()) return false;
        if (page == "项目概览" && ProjectId is Guid project)
        {
            var generation = EditorGeneration;
            if (!await RefreshCaptureSummaryAsync(project, generation)) return false;
            if (ContentPage == page) PresentationChanged();
        }
        ContentPage = page; return true;
    }

    internal async Task RefreshCaptureCountAsync()
    {
        if (ProjectId is Guid id && await RefreshCaptureSummaryAsync(id, EditorGeneration)) PresentationChanged();
    }

    private async Task<bool> RefreshCaptureSummaryAsync(Guid project, long generation)
    {
        string summary;
        try
        {
            var state = await _planning.ReadForCaptureAsync(project, CancellationToken.None);
            var captures = state.CapturedAssets ?? [];
            var tether = captures.Where(c => c.SourceKind == "Tether" && c.LibraryId is null)
                .Select(c => c.AssetId).ToHashSet();
            // A manual first assignment adds a photographed item even when discovery had no shot.
            tether.UnionWith(state.CaptureCorrections.GroupBy(row=>row.TetherAssetId).Where(g=>g.Last().ShotId.HasValue).Select(g=>g.Key));
            var library = captures.Where(c => c.SourceKind == "Library" && c.LibraryId.HasValue)
                .Select(c => (c.LibraryId!.Value, c.AssetId)).ToHashSet();
            var uncertain = captures.Any(c => c.SourceKind switch
            {
                "Tether" => c.LibraryId.HasValue,
                "Library" => !c.LibraryId.HasValue,
                _ => true
            });
            if (tether.Count > 0 && library.Count > 0)
            {
                if (_captureBridge is null || ImportedPackageRoot is not null || IsPackageImported) uncertain = true;
                else
                {
                    // Keep both historical relationships. Only a committed bridge can identify
                    // a library copy of a capture, never the file name, time or shot order.
                    foreach (var link in await _captureBridge.ListReadyCaptureLinksAsync(project))
                        if (tether.Contains(link.TetherId)) library.Remove((link.LibraryId, link.AssetId));
                    if (library.Count > 0) uncertain = true;
                }
            }
            summary = uncertain ? $"素材关联 {captures.Count} 条，张数待核对" : $"已拍素材 {tether.Count + library.Count} 张";
        }
        catch (Exception ex) when (IsRecoverableProjectError(ex) || ex is FormatException)
        {
            summary = "已拍素材暂时无法核对，请重新打开概览";
        }
        if (generation != EditorGeneration || ProjectId != project) return false;
        _captureSummary = summary;
        OnPropertyChanged(nameof(CapturedAssetText));
        return true;
    }
    public async Task<bool> AddShotColumnAsync(string name)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > 80) return false;
        if (!await FlushAsync()) return false;
        UpdateDocument(_document with { ShotColumns = _document.ShotColumns.Append(new PlanningShotColumn(Guid.NewGuid(), name.Trim())).ToArray() });
        var saved = await FlushAsync(); OnPropertyChanged(nameof(ShotColumns)); return saved;
    }
    public async Task<bool> SetShotColumnArchivedAsync(Guid id, bool archived)
    {
        if (!_document.ShotColumns.Any(c => c.Id == id) || !await FlushAsync()) return false;
        // Removing a column hides its definition; existing values remain recoverable.
        UpdateDocument(_document with { ShotColumns = _document.ShotColumns.Select(c => c.Id == id ? c with { Archived = archived } : c).ToArray() });
        var saved = await FlushAsync(); OnPropertyChanged(nameof(ShotColumns)); return saved;
    }
}
