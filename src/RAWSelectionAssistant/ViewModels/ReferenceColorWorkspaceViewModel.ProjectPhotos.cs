using System.IO;
using RAWSelectionAssistant.Core.Services.AssetLibrary;
using RAWSelectionAssistant.Core.Services.Projects;

namespace RAWSelectionAssistant.ViewModels;

public sealed partial class ReferenceColorWorkspaceViewModel
{
    private bool _acceptingProjectPhotos;
    public void CheckProjectContext(Guid? project)
    {
        if (_disposed || _acceptingProjectPhotos || IsLoading || IsExporting || IsInstantGenerating)
            throw new InvalidOperationException("暗室正在处理照片，请稍后重试。");
        if ((Targets.Count != 0 || SessionPath is not null) && WorkflowProjectId != project)
            throw new InvalidOperationException("暗室已有另一项目或独立批次。请先保存并关闭该批次。");
    }

    private static bool SupportsPhoto(string file) => RawMatchTiff16ProductPipeline.IsRaw(file) ||
        Path.GetExtension(file).ToLowerInvariant() is ".jpg" or ".jpeg" or ".tif" or ".tiff" or ".png" or ".bmp";

    // Stage identity and saved recipes separately from decoding. Never activate every full RAW in a batch.
    public async Task OpenProjectPhotosAsync(ProjectPhotoSelection batch, Func<bool> current)
    {
        CheckProjectContext(batch.ProjectId);
        if (batch.Photos.Count==0 || batch.Photos.Select(x=>x.AssetId).Distinct().Count()!=batch.Photos.Count ||
            !batch.Photos.Any(x=>x.AssetId==batch.CurrentAssetId) || batch.Photos.Select(x=>x.ResolvedPath).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=batch.Photos.Count)
            throw new InvalidDataException("批次内的照片身份不完整或重复。");
        var staged = new List<ReferenceTargetItem>();
        var before = Targets.ToArray(); var previous = WorkflowProjectId;
        void EnsureCurrent()
        {
            if (_disposed || !current() || previous!=WorkflowProjectId || !before.SequenceEqual(Targets))
                throw new InvalidOperationException("准备期间选择或项目改变，未打开旧批次。");
        }
        _acceptingProjectPhotos=true;
        try
        {
            foreach(var photo in batch.Photos)
            {
                if (photo.Status!=AssetResolutionStatus.Available || photo.ResolvedPath is not string path || !SupportsPhoto(path) ||
                    photo.LibraryId==Guid.Empty || photo.AssetId==Guid.Empty || photo.ActualContentHash is not {Length:64} hash || !hash.All(Uri.IsHexDigit))
                    throw new InvalidDataException("包含不可用的照片、格式或素材身份。");
                var existing = before.SingleOrDefault(t=>t.LibraryId==photo.LibraryId && t.AssetId==photo.AssetId);
                if (before.Any(t=> !ReferenceEquals(t,existing) && string.Equals(t.Path,path,StringComparison.OrdinalIgnoreCase)) ||
                    existing is not null && !string.Equals(existing.SourceHash,hash,StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("已有照片路径或内容与本次素材身份不一致，请先重新定位。");
                var target = existing ?? new ReferenceTargetItem(path){LibraryId=photo.LibraryId,AssetId=photo.AssetId,SourceHash=hash};
                if (existing is null) await LoadPersistentVersionsAsync(target,CancellationToken.None);
                staged.Add(target);
            }
            EnsureCurrent();
            await AcceptContextAsync(batch.ProjectId,null,null);
            EnsureCurrent();
            WorkflowProjectId=batch.ProjectId;
            SelectProjectBatch(staged);
            var active=staged.Single(t=>t.AssetId==batch.CurrentAssetId);
            if (!await LoadTargetAsync(active.Path,active.AssetId,active.LibraryId,active.SourceHash)) throw new IOException(StatusText);
            if (!current() || !ReferenceEquals(active,ActiveTarget) || !SelectedTargets.ToHashSet().SetEquals(staged))
                throw new InvalidOperationException("照片选择已改变，未送选。");
            ProjectThumbnailWork = LoadProjectThumbnailsAsync(staged.Where(x=>!ReferenceEquals(x,active)).ToArray());
        }
        finally { _acceptingProjectPhotos=false; }
    }

    private void SelectProjectBatch(IReadOnlyCollection<ReferenceTargetItem> batch)
    {
        var selected=batch.ToHashSet();
        _refreshingFilmstrip=true;
        try
        {
            FilterScope="All"; ColorLabelFilter="All"; MinimumRating=0;
            var existing=Targets.ToHashSet();
            foreach(var item in batch) if (existing.Add(item)) Targets.Add(item);
            foreach(var target in Targets) target.IsSelected=selected.Contains(target);
        }
        finally { _refreshingFilmstrip=false; RefreshFilmstrip(); }
    }

    internal Task ProjectThumbnailWork { get; private set; } = Task.CompletedTask;
    internal void PauseProjectThumbnails() => _projectThumbnails?.Cancel();
    internal void ResumeProjectThumbnails()
    {
        if (_disposed || _acceptingProjectPhotos || IsExporting || _projectThumbnails is { IsCancellationRequested:false }) return;
        var pending=Targets.Where(x=>x.Thumbnail is null && x.LibraryId.HasValue && !RawMatchTiff16ProductPipeline.IsRaw(x.Path)).ToArray();
        if (pending.Length>0) ProjectThumbnailWork=LoadProjectThumbnailsAsync(pending);
    }
    private CancellationTokenSource? _projectThumbnails;
    private async Task LoadProjectThumbnailsAsync(ReferenceTargetItem[] items)
    {
        _projectThumbnails?.Cancel();
        using var request=new CancellationTokenSource(); _projectThumbnails=request;
        try
        {
            foreach (var target in items)
            {
                if (request.IsCancellationRequested || _disposed || !Targets.Contains(target)) return;
                if (target.Thumbnail is not null || ReferenceEquals(target,ActiveTarget)) continue;
                if (!RawMatchTiff16ProductPipeline.IsRaw(target.Path)) await LoadThumbnailAsync(target,request.Token);
            }
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested) { }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or UnauthorizedAccessException or NotSupportedException)
        { if (!_disposed) StatusText="部分缩略图未能载入。"+ex.Message; }
        finally { if (ReferenceEquals(_projectThumbnails,request)) _projectThumbnails=null; }
    }

    internal async Task ImportFolderAsync()
    {
        if (IsLoading || IsExporting || IsInstantGenerating || _acceptingProjectPhotos) return;
        if (_dialogs.ChooseFolder("从本地文件夹打开 · 仅引用本层照片",PhotographyFolders.ProjectRoot(WorkflowProjectId)) is not { } folder) return;
        var project=WorkflowProjectId;
        try
        {
            var files = await Task.Run(()=>Directory.EnumerateFiles(folder).Where(SupportsPhoto).Order(StringComparer.OrdinalIgnoreCase).ToArray());
            if (files.Length==0) throw new IOException("这个文件夹中没有可打开的照片。");
            if (project!=WorkflowProjectId || _disposed || IsLoading || IsExporting || IsInstantGenerating) return;
            var existing=Targets.ToDictionary(t=>t.Path,StringComparer.OrdinalIgnoreCase);
            var items=files.Select(p=>existing.GetValueOrDefault(p)??new ReferenceTargetItem(p)).ToArray();
            SelectProjectBatch(items);
            if (await LoadTargetAsync(items[0].Path)) ProjectThumbnailWork = LoadProjectThumbnailsAsync(items[1..]);
        }
        catch(Exception ex) when (ex is IOException or InvalidOperationException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        { StatusText="文件夹导入未完成。"+ex.Message;_dialogs.ShowError(StatusText); }
    }

    internal async Task SelectConfirmedPhotosAsync()
    {
        var confirmed=Targets.Where(x=>x.ConfirmedCustomerVersion is not null).ToArray();
        if (confirmed.Length==0) { _dialogs.ShowInfo("尚未同步客户确认版本，请先在在线选片中同步结果。");return; }
        if (IsLoading || IsExporting || IsInstantGenerating || _acceptingProjectPhotos) return;
        SelectProjectBatch(confirmed); await ActivateTargetAsync(confirmed[0]);
        if (ReferenceEquals(confirmed[0],ActiveTarget)) StatusText=$"已选择 {confirmed.Length} 张客户照片。编辑器显示当前版本，请使用“导出客户所选照片”输出确认快照。";
    }
}
