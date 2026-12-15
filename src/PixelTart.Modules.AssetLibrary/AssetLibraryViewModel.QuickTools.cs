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
    public Func<AssetResolutionResult, Task>? OpenStudioHandler { get; set; }
    public Func<string, IReadOnlyList<string>, Task>? SelectionToolHandler { get; set; }
    public Func<IReadOnlyList<AssetItem>, Task>? OpenCanvasHandler { get; set; }
    public AsyncCommand<string> SelectionToolCommand { get; private set; } = null!;
    public string QuickCompressLabel => HasMultipleSelection ? "批量压缩" : "压缩";
    public string QuickExportLabel => "复制原文件到…";
    public AssetLibraryWorkspaceSettings InspectorLayoutSettings => _workspaceSettings;

    private void InitializeQuickTools() => SelectionToolCommand = new(ExecuteSelectionToolAsync, CanExecuteSelectionTool);

    public IReadOnlyDictionary<string,string> QuickToolHints => new[] { "Studio", "View", "Canvas", "Export", "RawToJpeg", "Collage", "BatchCompress", "Publishing" }
        .ToDictionary(action=>action, action=>CanExecuteSelectionTool(action) ? action switch { "Export"=>"复制磁盘原文件，不渲染调整", "Publishing"=>"使用发布配方选择格式、尺寸和输出", _=>"对当前选择执行" } :
            CaptureOrderedSelection().Any(item=>!File.Exists(GetDisplaySourcePath(item))) ? "所选源文件不可访问，请先重新定位" : action=="RawToJpeg" ? "需要选择可访问的 RAW 照片" : "此工具不适用于当前选择或当前工作区");

    public bool CanExecuteSelectionTool(string? action)
    {
        if (!IsReady || !HasSelection) return false;
        if(action=="Relocate") return CaptureOrderedSelection().Count==1;
        var selected = CaptureOrderedSelection();
        if (selected.Count == 0 || selected.Any(item => !File.Exists(GetDisplaySourcePath(item)))) return false;
        return action switch
        {
            "Studio" => OpenStudioHandler is not null,
            "View" => selected.Count == 1,
            "Canvas" => OpenCanvasHandler is not null,
            "Export" => true,
            "RawToJpeg" => SelectionToolHandler is not null && selected.All(item =>
                new[] { ".arw", ".cr2", ".cr3", ".nef", ".nrw", ".raf", ".rw2", ".orf", ".pef", ".dng", ".srw" }.Contains(Path.GetExtension(GetDisplaySourcePath(item)), StringComparer.OrdinalIgnoreCase)),
            "Collage" => SelectionToolHandler is not null && selected.Count > 1,
            "BatchCompress" or "Publishing" => SelectionToolHandler is not null,
            _ => false
        };
    }

    public IReadOnlyList<AssetItem> CaptureOrderedSelection() => AssetCards.Where(card => SelectedAssetIds.Contains(card.Asset.AssetId)).Select(card => card.Asset).ToArray();

    private async Task ExecuteSelectionToolAsync(string? action)
    {
        var selected = CaptureOrderedSelection();
        if (selected.Count == 0) return;
        try
        {
            if(action=="Relocate"){await RelocateSelectedAssetAsync();return;}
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
            var paths = selected.Select(GetDisplaySourcePath).Where(File.Exists).ToArray();
            if (paths.Length == 0) { Status = "所选源照片暂不可访问。"; return; }
            if (action is "RawToJpeg" or "BatchCompress" or "Publishing" or "Collage" && SelectionToolHandler is not null)
                await SelectionToolHandler(action, paths);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException)
        { Status = $"无法打开快速工具：{exception.Message}"; }
    }
}
