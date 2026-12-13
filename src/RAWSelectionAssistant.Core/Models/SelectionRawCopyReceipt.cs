namespace RAWSelectionAssistant.Core.Models;

// A historical fact about one fully verified copy operation. Never a source of
// authority for selecting, locating or exporting an image. No paths or client data.
public sealed record SelectionRawCopyReceipt(Guid WorkflowProjectId, Guid AlbumId, int SelectionVersion,
    long Revision, DateTimeOffset ConfirmedAtUtc, IReadOnlyList<Guid> ImageIds)
{
    public static SelectionRawCopyReceipt From(Guid workflow, SelectionFinalResult result) => new(
        workflow, result.SelectionProjectId, result.SelectionVersion, result.Revision, result.ConfirmedAtUtc,
        result.Items.Where(i => i.Selected).Select(i => i.ImageId).Order().ToArray());

    public bool Matches(Guid workflow, SelectionFinalResult result) =>
        WorkflowProjectId == workflow && AlbumId == result.SelectionProjectId && result.IsLocked &&
        SelectionVersion == result.SelectionVersion && Revision == result.Revision &&
        ConfirmedAtUtc == result.ConfirmedAtUtc && ImageIds is { Count: > 0 } &&
        result.Items is not null && result.Items.All(i => i is not null && i.SelectionProjectId == AlbumId) &&
        ImageIds.SequenceEqual(result.Items.Where(i => i.Selected).Select(i => i.ImageId).Order());

    public static void DescribeHistory(IReadOnlyList<PhotoProjectRecord> rows, SelectionWorkspaceSnapshot? workspace)
    {
        var albums = workspace?.Projects.Where(p => p is not null).ToLookup(p => p.Id);
        var results = workspace?.FinalResults.Where(r => r is not null).ToLookup(r => r.SelectionProjectId);
        var copies = workspace?.RawCopies?.Where(c => c is not null).ToLookup(c => c.AlbumId);
        foreach (var row in rows)
        {
            if (row.SourceOnlineSelectionProjectId is not Guid id) continue;
            row.CustomerDelivery = "请核对在线选片";
            if (albums is null || results is null || albums[id].Count() != 1 ||
                albums[id].Single().WorkflowProjectId != row.Id || results[id].Count() != 1) continue;
            var result = results[id].Single();
            if (!result.IsLocked || result.Items is null || result.Items.Any(i => i is null || i.SelectionProjectId != id || i.ImageId == Guid.Empty) ||
                result.Items.Select(i => i.ImageId).Distinct().Count() != result.Items.Count) continue;
            int selected = result.Items.Count(i => i.Selected);
            var copied = copies?[id].Any(c => c.Matches(row.Id, result)) == true;
            row.CustomerDelivery = copied ? $"已选 {selected} · RAW 已复制 {selected}" : $"已选 {selected} · 无复制记录";
        }
    }
}
