using System.Security.Cryptography;
using RAWSelectionAssistant.Core.Models;
using RAWSelectionAssistant.Core.Services.FileOperations;
using RAWSelectionAssistant.Core.Services.Projects;

namespace RAWSelectionAssistant.Core.Services.OnlineSelection;

public sealed record SelectionOrganizeItem(Guid ImageId, string SourcePath, string? OutputPath, long Bytes, string? SourceSha256, string State, string Message);
public sealed record SelectionOrganizePreview(Guid ProjectId, Guid AlbumId, int SelectionVersion, long Revision,
    IReadOnlyList<SelectionOrganizeItem> Items, long TotalBytes, long? AvailableBytes)
{
    public bool CanExecute => Items.Count > 0 && Items.All(i => i.State is "Ready" or "AlreadyPresent") && (AvailableBytes is null || AvailableBytes >= TotalBytes);
}
public sealed record SelectionCollection(Guid ProjectId, Guid AlbumId, int SelectionVersion, long Revision, IReadOnlyList<Guid> ImageIds, DateTimeOffset CreatedAtUtc);

/// <summary>Copies only explicitly bound selection sources, never a basename-inferred companion.</summary>
public static class SelectionOrganizeService
{
    public static async Task<SelectionOrganizePreview> PreviewAsync(SelectionProject album, SelectionFinalResult receipt,
        IReadOnlyList<SelectionAsset> assets, string? destination = null, CancellationToken ct = default)
    {
        Validate(album, receipt);
        var root = string.IsNullOrWhiteSpace(destination) ? null : Path.GetFullPath(destination);
        if (root is not null) ManagedExportFiles.RejectLinks(root);
        var byId = assets.Where(a => a.ProjectId == album.Id).ToDictionary(a => a.Id);
        var items = new List<SelectionOrganizeItem>();
        foreach (var selection in receipt.Items.Where(i => i.Selected))
        {
            ct.ThrowIfCancellationRequested();
            if (!byId.TryGetValue(selection.ImageId, out var asset)) { items.Add(new(selection.ImageId, "", null, 0, null, "MissingIdentity", "确认照片不在此相册。")); continue; }
            var output = root is null ? null : Path.Combine(root, album.Id.ToString("N"), $"v{receipt.SelectionVersion}-r{receipt.Revision}", asset.Id.ToString("N"), Path.GetFileName(asset.LocalSourcePath));
            ManagedExportFiles.RejectLinks(asset.LocalSourcePath);
            if (!File.Exists(asset.LocalSourcePath)) { items.Add(new(asset.Id, asset.LocalSourcePath, output, 0, asset.SourceContentSha256, "Offline", "源文件离线或已移动。")); continue; }
            if (asset.SourceContentSha256 is not { Length: 64 }) { items.Add(new(asset.Id, asset.LocalSourcePath, output, 0, null, "MissingIdentity", "旧照片没有送选时内容摘要，请重新明确导入。")); continue; }
            await using var source = new FileStream(asset.LocalSourcePath, FileMode.Open, FileAccess.Read, FileShare.Read, 131072, FileOptions.Asynchronous | FileOptions.SequentialScan);
            var hash = Convert.ToHexString(await SHA256.HashDataAsync(source, ct).ConfigureAwait(false));
            var state = hash.Equals(asset.SourceContentSha256, StringComparison.OrdinalIgnoreCase) ? "Ready" : "SourceChanged";
            var message = state == "Ready" ? "来源已核验" : "来源内容与送选时不同。";
            if (output is not null)
            {
                ManagedExportFiles.RejectLinks(output);
                if (File.Exists(output))
                {
                    var existing = await HashAsync(output, ct).ConfigureAwait(false);
                    state = state == "Ready" && existing.Equals(hash, StringComparison.OrdinalIgnoreCase) ? "AlreadyPresent" : "Conflict";
                    message = state == "AlreadyPresent" ? "确定路径副本已核验，可安全重复执行。" : "目标已有不同内容，禁止覆盖。";
                }
            }
            items.Add(new(asset.Id, asset.LocalSourcePath, output, source.Length, asset.SourceContentSha256, state, message));
        }
        long? available = null;
        if (root is not null) try { var drive = new DriveInfo(Path.GetPathRoot(root)!); if (drive.IsReady) available = drive.AvailableFreeSpace; } catch (IOException) { }
        return new(album.WorkflowProjectId!.Value, album.Id, receipt.SelectionVersion, receipt.Revision, items, items.Where(i => i.State != "AlreadyPresent").Sum(i => i.Bytes), available);
    }

    public static async Task<IReadOnlyList<string>> CopyAsync(SelectionProject album, SelectionFinalResult receipt,
        IReadOnlyList<SelectionAsset> assets, string destination, IProgress<int>? progress = null, CancellationToken ct = default)
    {
        var preview = await PreviewAsync(album, receipt, assets, destination, ct).ConfigureAwait(false);
        if (!preview.CanExecute) throw new InvalidDataException("归片预览含离线、来源变化、目标冲突或容量不足，未开始复制。");
        var paths = new List<string>();
        foreach (var item in preview.Items)
        {
            ct.ThrowIfCancellationRequested();
            var output = item.OutputPath!;
            ManagedExportFiles.RejectLinks(output);
            if (File.Exists(output))
            {
                if (!(await HashAsync(item.SourcePath, ct).ConfigureAwait(false)).Equals(item.SourceSha256, StringComparison.OrdinalIgnoreCase)) throw new IOException("来源内容已变化，未接纳已有副本。");
                if (!(await HashAsync(output, ct).ConfigureAwait(false)).Equals(item.SourceSha256, StringComparison.OrdinalIgnoreCase)) throw new IOException("目标内容已变化，未覆盖。");
            }
            else
            {
                Directory.CreateDirectory(Path.GetDirectoryName(output)!);
                await VerifiedFilePublication.CopyAsync(item.SourcePath, output, new FileVerificationService(), true, item.SourceSha256, item.Bytes, null, ct).ConfigureAwait(false);
            }
            paths.Add(output); progress?.Report(paths.Count);
        }
        return paths;
    }

    public static SelectionCollection Collection(SelectionProject album, SelectionFinalResult receipt)
    {
        Validate(album, receipt);
        return new(album.WorkflowProjectId!.Value, album.Id, receipt.SelectionVersion, receipt.Revision, receipt.Items.Where(i => i.Selected).Select(i => i.ImageId).ToArray(), DateTimeOffset.UtcNow);
    }
    private static void Validate(SelectionProject album, SelectionFinalResult receipt)
    {
        if (album.WorkflowProjectId is not Guid workflow || workflow == Guid.Empty || receipt.SelectionProjectId != album.Id || !receipt.IsLocked || receipt.ConfirmedAtUtc == default || receipt.Items.Any(i => i.SelectionProjectId != album.Id || i.ImageId == Guid.Empty) || receipt.Items.Select(i => i.ImageId).Distinct().Count() != receipt.Items.Count)
            throw new InvalidDataException("需要明确摄影项目和属于此相册的锁定客户确认。");
    }
    private static async Task<string> HashAsync(string path, CancellationToken ct) { await using var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 131072, FileOptions.Asynchronous | FileOptions.SequentialScan); return Convert.ToHexString(await SHA256.HashDataAsync(f, ct).ConfigureAwait(false)); }
}
