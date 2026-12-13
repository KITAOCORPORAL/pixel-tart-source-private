using System.Security.Cryptography;
using System.Text.Json;
using RAWSelectionAssistant.Core.Models;
using RAWSelectionAssistant.Core.Services.Projects;

namespace RAWSelectionAssistant.Core.Services.OnlineSelection;

/// <summary>Local-only bridge from the frozen selection render to its immutable RAW content identity.</summary>
public static class SelectionRawIdentityResolver
{
    public static async Task<SelectionRawSourceIdentity?> ReadIdentityAsync(SelectionProject project,
        SelectionAsset asset, CancellationToken token = default)
    {
        if (asset.ProjectId != project.Id) throw new InvalidDataException("照片不属于此相册。");
        var sidecar = asset.LocalSourcePath + ".kitao-export.json";
        if (!File.Exists(sidecar))
        {
            if (asset.RawSource is not null) throw new InvalidDataException("冻结送选回执缺失，请恢复送选文件。");
            return null;
        }
        await using var metadata = new FileStream(sidecar, FileMode.Open, FileAccess.Read, FileShare.Read);
        var receipt = await JsonSerializer.DeserializeAsync<StudioExportReceipt>(metadata, cancellationToken: token)
            .ConfigureAwait(false) ?? throw new InvalidDataException("送选回执无效。");
        // Ordinary exported photographs may also have an export receipt. They are valid imports,
        // but cannot establish a frozen selection RAW relationship on their own.
        if (asset.RawSource is null && receipt.SelectionVersion is null &&
            receipt.SelectionWorkflowProjectId is null && receipt.StudioTargetId is null) return null;
        if (project.WorkflowProjectId is not Guid workflow || workflow == Guid.Empty ||
            receipt.SelectionWorkflowProjectId != workflow || receipt.StudioTargetId is not Guid target ||
            receipt.SelectionVersion is not {} version || receipt.CompletionState != "Completed" ||
            receipt.EditVersionId != version.Id || receipt.ProcessingVersion != version.ProcessingVersion ||
            receipt.OutputHash is not { Length: 64 } || !receipt.OutputHash.All(Uri.IsHexDigit))
            throw new InvalidDataException("送选回执与项目或客户版本不一致。");
        new StudioConfirmedVersionBinding(workflow, target, version)
            .ValidateFor(workflow, target, receipt.LibraryId, receipt.AssetId, receipt.SourceHash);
        if (!string.Equals(await HashAsync(asset.LocalSourcePath, token).ConfigureAwait(false),
                receipt.OutputHash, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("送选画面已改变，未关联原片。");
        var identity = new SelectionRawSourceIdentity(workflow, target, receipt.LibraryId, receipt.AssetId,
            receipt.SourceHash!, version.Id, receipt.ProcessingVersion, receipt.OutputHash,
            receipt.SelectionOriginalSourcePath);
        if (asset.RawSource is {} saved)
        {
            if (saved with { ConfirmedPath = null } != identity)
                throw new InvalidDataException("已保存原片身份与冻结送选回执不一致。");
            identity = identity with { ConfirmedPath = saved.ConfirmedPath };
        }
        return identity;
    }

    public static async Task<IReadOnlyList<SelectionRawMatch>> ResolveAsync(SelectionProject project,
        SelectionFinalResult result, IReadOnlyList<SelectionAsset> assets, IEnumerable<string> indexedPaths,
        CancellationToken token = default)
    {
        ValidateResult(project, result);
        var byId = assets.ToDictionary(a => a.Id);
        var paths = indexedPaths.Where(IsRaw).Select(Path.GetFullPath).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        var hashes = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        async Task<bool> IsContent(string path, string expected)
        {
            if (!IsRaw(path)) return false;
            path = Path.GetFullPath(path);
            if (!hashes.TryGetValue(path, out var actual))
            {
                try { actual = await HashAsync(path, token).ConfigureAwait(false); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { actual = null; }
                hashes[path] = actual;
            }
            return string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase);
        }
        var matches = new List<SelectionRawMatch>();
        foreach (var item in result.Items)
        {
            token.ThrowIfCancellationRequested();
            if (!item.Selected) { matches.Add(new(item, SelectionRawMatchStatus.NotSelected, null, [], "客户未选择。")); continue; }
            if (!byId.TryGetValue(item.ImageId, out var asset)) throw new InvalidDataException("确认记录引用了未知照片。");
            var identity = await ReadIdentityAsync(project, asset, token).ConfigureAwait(false);
            if (identity is null)
            {
                matches.Add(new(item, SelectionRawMatchStatus.NotFound, null, [], "缺少可核验的原片身份；请从暗室重新准备独立送选批次。"));
                continue;
            }
            // A photographer's explicit location survives restart, but is rehashed before every operation.
            if (identity.ConfirmedPath is {} chosen && await IsContent(chosen, identity.SourceHash).ConfigureAwait(false))
            { matches.Add(new(item, SelectionRawMatchStatus.Matched, chosen, [chosen], "已核验手动定位的 RAW 摘要。")); continue; }
            var verified = new List<string>();
            foreach (var path in paths.Concat(identity.OriginalPath is {} original ? [original] : [])
                         .Where(IsRaw).Select(Path.GetFullPath).Distinct(StringComparer.OrdinalIgnoreCase))
                if (await IsContent(path, identity.SourceHash).ConfigureAwait(false)) verified.Add(path);
            matches.Add(verified.Count switch
            {
                0 => new(item, SelectionRawMatchStatus.NotFound, null, [], "原片离线、已移动或内容已改变；请选择原始 RAW 核验。"),
                1 => new(item, SelectionRawMatchStatus.Matched, verified[0], verified, "已按项目、冻结版本和原片 SHA-256 核验。"),
                _ => new(item, SelectionRawMatchStatus.Conflict, null, verified, "多份 RAW 内容相同；请明确选择复制来源。")
            });
        }
        return matches;
    }

    public static async Task<SelectionAsset> LocateAsync(SelectionProject project, SelectionAsset asset,
        string rawPath, CancellationToken token = default)
    {
        var identity = await ReadIdentityAsync(project, asset, token).ConfigureAwait(false)
            ?? throw new InvalidDataException("缺少冻结原片身份，不能凭文件名关联。");
        if (!IsRaw(rawPath) || !string.Equals(await HashAsync(rawPath, token).ConfigureAwait(false),
                identity.SourceHash, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("所选文件内容与客户确认的原片不同，未关联。");
        return asset with { RawSource = identity with { ConfirmedPath = Path.GetFullPath(rawPath) } };
    }

    public static async Task<IReadOnlyList<string>> CopySelectedAsync(SelectionProject project,
        SelectionFinalResult result, IReadOnlyList<SelectionAsset> assets, IEnumerable<string> indexedPaths,
        string destination, CancellationToken token = default)
    {
        var matches = await ResolveAsync(project, result, assets, indexedPaths, token).ConfigureAwait(false);
        if (matches.Any(m => m.Selection.Selected && m.Status != SelectionRawMatchStatus.Matched))
            throw new InvalidOperationException("部分已选 RAW 尚未明确定位，本次未开始复制。");
        var outputs = new List<string>();
        var byId = assets.ToDictionary(a => a.Id);
        foreach (var match in matches.Where(m => m.Selection.Selected))
        {
            token.ThrowIfCancellationRequested();
            var identity = (await ReadIdentityAsync(project, byId[match.Selection.ImageId], token).ConfigureAwait(false))!;
            var folder = Path.Combine(Path.GetFullPath(destination), project.Id.ToString("N"),
                $"v{result.SelectionVersion}-r{result.Revision}", match.Selection.ImageId.ToString("N"));
            ManagedExportFiles.RejectLinks(folder);
            Directory.CreateDirectory(folder);
            var output = Path.Combine(folder, Path.GetFileName(match.RawPath!));
            ManagedExportFiles.RejectLinks(output);
            // The same read-only handle is hashed, copied and rehashed while denying writes/deletion on Windows.
            await using var source = new FileStream(match.RawPath!, FileMode.Open, FileAccess.Read, FileShare.Read,
                128 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
            var sourceHash = Convert.ToHexString(await SHA256.HashDataAsync(source, token).ConfigureAwait(false));
            if (!sourceHash.Equals(identity.SourceHash, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("复制前原片已变化，未发布文件。");
            if (File.Exists(output))
            {
                if (!string.Equals(await HashAsync(output, token).ConfigureAwait(false), sourceHash, StringComparison.OrdinalIgnoreCase))
                    throw new IOException("交付位置已有不同内容，未覆盖。");
                outputs.Add(output); continue;
            }
            var temporary = Path.Combine(folder, ".raw-" + Guid.NewGuid().ToString("N") + ".tmp");
            var ownsTemporary = false;
            try
            {
                await using (var target = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                    128 * 1024, FileOptions.Asynchronous))
                {
                    ownsTemporary = true; source.Position = 0;
                    await source.CopyToAsync(target, token).ConfigureAwait(false);
                    await target.FlushAsync(token).ConfigureAwait(false); target.Flush(true);
                }
                if (!string.Equals(await HashAsync(temporary, token).ConfigureAwait(false), sourceHash, StringComparison.OrdinalIgnoreCase))
                    throw new IOException("副本核验失败，未发布文件。");
                token.ThrowIfCancellationRequested();
                File.Move(temporary, output, false); ownsTemporary = false; outputs.Add(output);
            }
            finally { if (ownsTemporary) File.Delete(temporary); }
        }
        return outputs;
    }

    private static void ValidateResult(SelectionProject project, SelectionFinalResult result)
    {
        if (result.SelectionProjectId != project.Id || !result.IsLocked ||
            result.Items.Any(i => i.SelectionProjectId != project.Id) ||
            result.Items.Select(i => i.ImageId).Distinct().Count() != result.Items.Count)
            throw new InvalidDataException("需要属于当前相册且已锁定的唯一客户确认记录。");
    }

    private static bool IsRaw(string? path) => !string.IsNullOrWhiteSpace(path) &&
        MediaExtensionPolicy.DefaultRawExtensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);

    private static async Task<string> HashAsync(string path, CancellationToken token)
    {
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read,
            128 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
        return Convert.ToHexString(await SHA256.HashDataAsync(stream, token).ConfigureAwait(false));
    }
}
