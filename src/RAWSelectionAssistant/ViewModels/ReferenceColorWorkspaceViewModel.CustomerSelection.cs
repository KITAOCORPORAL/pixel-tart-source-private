using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using RAWSelectionAssistant.Core.Services.Projects;

namespace RAWSelectionAssistant.ViewModels;

public sealed partial class ReferenceColorWorkspaceViewModel
{
    // Retry keeps the exact confirmed recipes from the original output request. IDs alone
    // do not distinguish two snapshots when an edit has been changed in place.
    private IReadOnlyDictionary<Guid, StudioConfirmedVersionBinding>? _lastCustomerExport;
    private Guid? _lastCustomerExportAlbum;

    private static StudioEditVersion FreezeVersion(StudioEditVersion version) =>
        JsonSerializer.Deserialize<StudioEditVersion>(JsonSerializer.SerializeToUtf8Bytes(version))!;

    private static bool MatchesVersionSource(ReferenceTargetItem target, StudioEditVersion version) =>
        target.SourceHash is { Length: 64 } && string.Equals(target.SourceHash, version.SourceHash, StringComparison.OrdinalIgnoreCase) &&
        target.LibraryId == version.LibraryId && target.AssetId == version.AssetId;

    private void RejectCustomerExport(string reason)
    {
        StatusText = reason;
        ExportFailureSummary = reason;
        _dialogs.ShowInfo(reason);
    }

    internal Func<Guid,Task<string?>>? ValidateLegacyCustomerSelection {get;set;}

    private async Task ExportUntypedCustomerSelectionAsync()
    {
        var selected=SelectedTargets.ToArray();
        if(ValidateLegacyCustomerSelection is not null && WorkflowProjectId is null)
        { RejectCustomerExport("工作文件尚未关联客户选片项目。请先同步，或使用普通所选照片导出。"); return; }
        if(WorkflowProjectId is Guid project && ValidateLegacyCustomerSelection is {} validate)
        {
            var file=SessionPath;var edit=CloseEditRevision;
            string? rejection;
            try { rejection=await validate(project); }
            catch(Exception e) when(e is IOException or InvalidDataException or UnauthorizedAccessException or InvalidOperationException or ArgumentException or JsonException or System.Data.Common.DbException)
            { rejection="无法核对项目已同步的客户选片来源，未导出。请恢复选片工作区后重试。"; }
            if(WorkflowProjectId!=project || file!=SessionPath || edit!=CloseEditRevision || !selected.SequenceEqual(SelectedTargets) ||
               IsLoading || IsExporting || IsInstantGenerating || ConfirmedCustomerAlbumId.HasValue || CustomerSelectionExportBlockReason is not null || Targets.Any(t=>t.ConfirmedCustomerVersion is not null))
            { RejectCustomerExport("核对客户选择期间工作区已改变，请重新导出。"); return; }
            if(rejection is not null){RejectCustomerExport(rejection);return;}
        }
        await ExportAsync(selected);
    }

    private Task ExportCustomerSelectionAsync()
    {
        if (CustomerSelectionExportBlockReason is { } reason)
        {
            RejectCustomerExport(reason);
            return Task.CompletedTask;
        }
        var confirmed = Targets.Where(t => t.ConfirmedCustomerVersion is not null).ToArray();
        if (ConfirmedCustomerAlbumId is not null &&
            !ConfirmedCustomerTargetIds.ToHashSet().SetEquals(confirmed.Select(t => t.Id)))
        {
            RejectCustomerExport("已确认的照片未全部载入，未导出。请打开完整批次并重新同步客户结果。");
            return Task.CompletedTask;
        }
        if (confirmed.Length == 0)
        {
            if (ConfirmedCustomerAlbumId is null) return ExportUntypedCustomerSelectionAsync();
            RejectCustomerExport("当前相册没有已确认的照片可导出。");
            return Task.CompletedTask;
        }
        var snapshots = confirmed.ToDictionary(t => t.Id, t =>
        {
            var binding = t.ConfirmedCustomerVersion!;
            return binding with { Version = FreezeVersion(binding.Version) };
        });
        return ExportAsync(confirmed, confirmed: snapshots, confirmedAlbum: ConfirmedCustomerAlbumId);
    }

    private async Task<bool> ValidateConfirmedExportAsync(IReadOnlyList<ReferenceTargetItem> items,
        IReadOnlyDictionary<Guid, StudioConfirmedVersionBinding> expected, Guid? albumId)
    {
        bool IsCurrent() => CustomerSelectionExportBlockReason is null && albumId is not null && ConfirmedCustomerAlbumId == albumId &&
            ConfirmedCustomerTargetIds.ToHashSet().SetEquals(expected.Keys) &&
            Targets.Count(t => t.ConfirmedCustomerVersion is not null) == expected.Count &&
            Targets.Where(t => t.ConfirmedCustomerVersion is not null).All(t => expected.TryGetValue(t.Id, out var frozen) &&
                JsonSerializer.Serialize(t.ConfirmedCustomerVersion) == JsonSerializer.Serialize(frozen));
        try
        {
            if (!IsCurrent()) throw new InvalidDataException("客户确认结果已变化，请重新导出。");
            foreach (var target in items)
            {
                if (!Targets.Contains(target) || !expected.TryGetValue(target.Id, out var binding))
                    throw new InvalidDataException("客户确认的照片已不在当前暗室批次中。");
                binding.ValidateFor(WorkflowProjectId, target.Id, target.LibraryId, target.AssetId, target.SourceHash);
                if (!await ValidateTargetIdentityAsync(target, CancellationToken.None))
                    throw new InvalidDataException(target.Error ?? "客户确认的原片身份无效。");
            }
            if (!IsCurrent()) throw new InvalidDataException("核对原片期间客户确认结果已变化，请重新导出。");
            return true;
        }
        catch (Exception e) when (e is IOException or InvalidDataException or ArgumentException or UnauthorizedAccessException or InvalidOperationException)
        {
            RejectCustomerExport(e.Message);
            return false;
        }
    }

    // Ordinary export receipts retain their historical fingerprint. Confirmed deliveries
    // include the whole bound version, including engine, RAW contract and color settings.
    internal static string ConfirmedFingerprint(StudioEditVersion version) =>
        Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(version)));
}
