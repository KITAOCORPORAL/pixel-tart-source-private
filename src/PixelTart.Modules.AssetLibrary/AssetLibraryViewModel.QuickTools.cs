using System.IO;
using Microsoft.Win32;
using RAWSelectionAssistant.Core.Models;
using RAWSelectionAssistant.Core.Services.AssetLibrary;

namespace PixelTart.Modules.AssetLibrary;

public sealed partial class AssetLibraryViewModel
{
    public Func<string, bool, string?>? ChoosePhotographyFolder { get; set; }
    public async Task ImportPhotographyFolderAsync()
    {
        if (!IsReady || ChoosePhotographyFolder?.Invoke("选择照片文件夹 · 仅索引本层文件",false) is not { } folder) return;
        var token = _lifetimeCancellation.Token;
        try
        {
            var files = await Task.Run(() => Directory.EnumerateFiles(folder)
                .Where(path => { token.ThrowIfCancellationRequested(); return IsSupportedReferencePath(path) &&
                    !File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint); }).ToArray(), token);
            token.ThrowIfCancellationRequested();
            await ImportDroppedFilesAsync(files);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Status = "无法读取目录。" + ex.Message; }
    }
    public Func<ProjectPhotoSelection,string,Func<bool>,Task>? OpenProjectBatch { get; set; }
    public Func<AssetResolutionResult, Task>? OpenStudioHandler { get; set; }
    public Func<string, IReadOnlyList<string>, Task>? SelectionToolHandler { get; set; }
    public Func<IReadOnlyList<AssetItem>, Task>? OpenCanvasHandler { get; set; }
    public AsyncCommand<string> SelectionToolCommand { get; private set; } = null!;
    public string QuickCompressLabel => HasMultipleSelection ? "批量压缩" : "压缩";
    public string QuickExportLabel => "复制原文件到…";
    public AssetLibraryWorkspaceSettings InspectorLayoutSettings => _workspaceSettings;

    private void InitializeQuickTools() => SelectionToolCommand = new(ExecuteSelectionToolAsync, CanExecuteSelectionTool);

    public IReadOnlyDictionary<string,string> QuickToolHints => new[] { "Studio", "ClientSelection", "View", "Canvas", "Export", "RawToJpeg", "Collage", "BatchCompress", "Publishing" }
        .ToDictionary(action=>action, action=>action switch { "Export"=>"复制磁盘原文件，不渲染调整", "Publishing"=>"使用发布配方选择格式、尺寸和输出", "RawToJpeg"=>"需要选择 RAW 照片", _=>"执行前将检查所选源文件" });

    public bool CanExecuteSelectionTool(string? action)
    {
        if (!IsReady || !HasSelection) return false;
        if(action=="Relocate") return SelectedAssetIds.Count==1;
        var selected = CaptureOrderedSelection();
        if (selected.Count == 0) return false;
        return action switch
        {
            "Studio" => OpenProjectBatch is not null || OpenStudioHandler is not null,
            "ClientSelection" => OpenProjectBatch is not null,
            "View" => selected.Count == 1,
            "Canvas" => OpenCanvasHandler is not null,
            "Export" => true,
            "RawToJpeg" => SelectionToolHandler is not null && selected.All(item =>
                new[] { ".arw", ".cr2", ".cr3", ".nef", ".nrw", ".raf", ".rw2", ".orf", ".pef", ".dng", ".srw" }.Contains(item.Extension.StartsWith('.') ? item.Extension : "."+item.Extension, StringComparer.OrdinalIgnoreCase)),
            "Collage" => SelectionToolHandler is not null && selected.Count > 1,
            "BatchCompress" => OpenProjectBatch is not null || SelectionToolHandler is not null,
            "Publishing" => SelectionToolHandler is not null,
            _ => false
        };
    }

    public IReadOnlyList<AssetItem> CaptureOrderedSelection()
    {
        var ids = SelectedAssetIds.ToHashSet();
        return AssetCards.Where(card => ids.Contains(card.Asset.AssetId)).Select(card => card.Asset).ToArray();
    }

    private async Task OpenVerifiedBatchAsync(IReadOnlyList<AssetItem> selected,string action)
    {
        var library = CanvasLibraryId; var project = _filteredProject; var current = SelectedAsset?.AssetId;
        var ids = selected.Select(x=>x.AssetId).ToArray(); var token = _lifetimeCancellation.Token;
        bool SameSelection() => !token.IsCancellationRequested && library == CanvasLibraryId && project == _filteredProject &&
            current == SelectedAsset?.AssetId && ids.SequenceEqual(CaptureOrderedSelection().Select(x=>x.AssetId));
        if (ids.Length != SelectedAssetIds.Count) throw new InvalidOperationException("存在隐藏或已移除的选择，请重新选择可见照片。");
        Status = $"正在核对 {ids.Length} 张照片及所属项目…";
        var batch = await Task.Run(async () =>
        {
            var root = Directory.GetParent(Path.GetDirectoryName(_databasePath)!)?.FullName;
            if (root is null || !File.Exists(_databasePath)) throw new IOException("素材库离线。");
            var descriptor = string.Equals(Path.GetExtension(root), ".ptlibrary", StringComparison.OrdinalIgnoreCase)
                ? await new AssetLibraryContainerService().OpenAsync(root,token)
                : new AssetLibraryContainerDescriptor(library,"Legacy",Path.GetDirectoryName(_databasePath)!,_databasePath,DateTimeOffset.UnixEpoch,DateTimeOffset.UnixEpoch,"","","Reference");
            if (descriptor.LibraryId != library) throw new IOException("素材库身份已改变。");
            return await ProjectPhotoSelection.ResolveAsync(descriptor, _repository, selected, project, current, token);
        },token);
        if (!SameSelection()) { Status="选择已改变，未打开旧批次。"; return; }
        if (OpenProjectBatch is not null) await OpenProjectBatch(batch, action, SameSelection);
        if (SameSelection()) Status = $"已核对 {ids.Length} 张照片。";
    }

    private async Task ExecuteSelectionToolAsync(string? action)
    {
        var selected = CaptureOrderedSelection();
        if (selected.Count == 0) return;
        try
        {
            if(action=="Relocate"){await RelocateSelectedAssetAsync();return;}
            if (OpenProjectBatch is not null && action is "Studio" or "ClientSelection" or "BatchCompress")
            {
                await OpenVerifiedBatchAsync(selected,action);
                return;
            }
            if (action == "Studio")
            {
                foreach (var asset in selected)
                {
                    var resolved = await ResolveStableAssetAsync(CanvasLibraryId, asset.AssetId, asset.ContentHash);
                    if (resolved.Status != AssetResolutionStatus.Available) { Status = resolved.Message ?? resolved.Status.ToString(); return; }
                    if (OpenStudioHandler is not null) await OpenStudioHandler(resolved);
                }
                return;
            }
            if (action == "Canvas")
            {
                if (OpenCanvasHandler is not null) await OpenCanvasHandler(selected);
                return;
            }
            if (action == "View")
            {
                await OpenContextViewerAsync(new(selected[0]) { Owner = this });
                return;
            }
            if (action == "Export")
            {
                string? destination;
                if (ChoosePhotographyFolder is not null) destination = ChoosePhotographyFolder("导出所选照片副本",true);
                else
                {
                    var dialog = new OpenFolderDialog { Title = "导出所选照片副本" };
                    destination = dialog.ShowDialog() == true ? dialog.FolderName : null;
                }
                if (destination is null) return;
                var result = await new AssetSelectionExportService().ExportFilesAsync(selected, destination, false, _lifetimeCancellation.Token);
                Status = $"已导出 {result.ExportedCount} 张；源照片未改变。";
                return;
            }
            var paths = await Task.Run(() => selected.Select(GetDisplaySourcePath).Where(File.Exists).ToArray(),_lifetimeCancellation.Token);
            if (paths.Length != selected.Count || !selected.SequenceEqual(CaptureOrderedSelection())) { Status = "所选源照片暂不可访问。"; return; }
            if (action is "RawToJpeg" or "BatchCompress" or "Publishing" or "Collage" && SelectionToolHandler is not null)
                await SelectionToolHandler(action, paths);
        }
        catch (OperationCanceledException) when (_lifetimeCancellation.IsCancellationRequested) { }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException or InvalidDataException or ArgumentException or NotSupportedException or Microsoft.Data.Sqlite.SqliteException or System.Text.Json.JsonException)
        { Status = $"无法打开快速工具：{exception.Message}"; }
    }
}
