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
            if (!current() || !ReferenceEquals(active,ActiveTarget) || !AllSelectedTargets.ToHashSet().SetEquals(staged))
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
            // Keep the project filter. An explicitly opened photograph may be outside it.
            var existing=Targets.ToHashSet();
            foreach(var item in batch) if (existing.Add(item)) Targets.Add(item);
            foreach(var target in Targets) target.IsSelected=selected.Contains(target);
        }
        finally { _refreshingFilmstrip=false; RefreshFilmstrip(); }
    }

    internal Task ProjectThumbnailWork { get; private set; } = Task.CompletedTask;
    internal void PauseProjectThumbnails()
    {
        _navigationPaused=true;
        RetireNeighbor();
        _projectThumbnails?.Cancel();
    }
    internal void ResumeProjectThumbnails()
    {
        var wasPaused=_navigationPaused;
        _navigationPaused=false;
        if (wasPaused && !IsLoading && ActiveTarget is {} current) PredictRestoredNeighbor(current);
        if (_disposed || _acceptingProjectPhotos || IsExporting || _projectThumbnails is { IsCancellationRequested:false }) return;
        var pending=Targets.Where(x=>x.Thumbnail is null).ToArray();
        if (pending.Length>0) ProjectThumbnailWork=LoadProjectThumbnailsAsync(pending);
    }
    private CancellationTokenSource? _projectThumbnails;
    private async Task LoadProjectThumbnailsAsync(ReferenceTargetItem[] items)
    {
        _projectThumbnails?.Cancel();
        using var request=new CancellationTokenSource(); _projectThumbnails=request;
        try
        {
            var rawCount=0;
            foreach (var target in items)
            {
                if (request.IsCancellationRequested || _disposed || !Targets.Contains(target)) return;
                if (target.Thumbnail is not null || ReferenceEquals(target,ActiveTarget)) continue;
                if(RawMatchTiff16ProductPipeline.IsRaw(target.Path)&&rawCount++>=64)continue;
                try
                {
                    if (RawMatchTiff16ProductPipeline.IsRaw(target.Path)) await LoadProjectRawThumbnailAsync(target,request.Token);
                    else await LoadThumbnailAsync(target,request.Token);
                }
                catch (Exception ex) when (ex is IOException or InvalidOperationException or UnauthorizedAccessException or NotSupportedException)
                { if (!_disposed && !request.IsCancellationRequested) target.ThumbnailStatus="缩略预览未能载入。"+ex.Message; }
            }
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested) { }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or UnauthorizedAccessException or NotSupportedException)
        { if (!_disposed) StatusText="部分缩略图未能载入。"+ex.Message; }
        finally { if (ReferenceEquals(_projectThumbnails,request)) _projectThumbnails=null; }
    }

    // Camera JPEG is a browsing aid, never an edited render or a RAW master.
    // Share the library LRU and decode queue; strict mode forbids WIC full-raster fallback.
    private async Task LoadProjectRawThumbnailAsync(ReferenceTargetItem target, CancellationToken token)
    {
        var path = target.Path; var hash = target.SourceHash; var project = WorkflowProjectId;
        var library = target.LibraryId; var asset = target.AssetId;
        var preview = await Task.Run(async () =>
        {
            var before = new FileInfo(path);
            var stamp = before.LastWriteTimeUtc; var length = before.Length;
            if (hash is not null)
            {
                await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read,
                    FileShare.Read | FileShare.Delete, 65536, FileOptions.Asynchronous | FileOptions.SequentialScan);
                var actual = Convert.ToHexString(await System.Security.Cryptography.SHA256.HashDataAsync(stream, token));
                if (!actual.Equals(hash, StringComparison.OrdinalIgnoreCase)) throw new IOException("RAW 缩略图源内容已改变。");
            }
            var result = await PixelTart.Modules.AssetLibrary.WpfAssetThumbnailProvider.Shared.GetAsync(
                new PixelTart.Modules.AssetLibrary.AssetThumbnailRequest(path, 320, AssetId: asset,
                    ContentHash: hash, SourceModifiedUtc: stamp, EmbeddedRawOnly: true), token);
            var after = new FileInfo(path);
            if (after.Length != length || after.LastWriteTimeUtc != stamp) throw new IOException("读取缩略图期间原片已改变。");
            return result;
        }, token);
        if (_disposed || token.IsCancellationRequested || project != WorkflowProjectId || target.Path != path ||
            target.SourceHash != hash || target.LibraryId != library || target.AssetId != asset ||
            !Targets.Contains(target) || ReferenceEquals(target, ActiveTarget) || target.Thumbnail is not null) return;
        // Item references must not bypass the shared LRU budget in a 5000-RAW project.
        if (preview.IsAvailable)
        {
            var retained=Targets.Where(x=>!ReferenceEquals(x,ActiveTarget)&&!ReferenceEquals(x,target)&&
                x.ThumbnailStatus.StartsWith("相机内嵌 JPEG",StringComparison.Ordinal)&&x.Thumbnail is not null).ToArray();
            foreach(var old in retained.Take(Math.Max(0,retained.Length-63))) old.Thumbnail=null;
        }
        target.Thumbnail = preview.Bitmap;
        target.ThumbnailStatus = preview.IsAvailable ? "相机内嵌 JPEG 缩略预览（相机风格，非当前调色结果）" : preview.PlaceholderMessage!;
    }

    internal void RequestVisibleProjectThumbnails(IReadOnlyCollection<ReferenceTargetItem> visible)
    {
        if(_disposed||_acceptingProjectPhotos||IsExporting||IsLoading)return;
        var pending=visible.Where(t=>Targets.Contains(t)&&t.Thumbnail is null&&RawMatchTiff16ProductPipeline.IsRaw(t.Path)).Take(32).ToArray();
        if(pending.Length>0)ProjectThumbnailWork=LoadProjectThumbnailsAsync(pending);
    }

    // Bind unopened RAW files before committing the collection. Embedded JPEG is not
    // source identity and is never substituted for a frozen editor or export master.
    private async Task<ReferenceTargetItem[]> StagePhotoReferencesAsync(string[] files,
        ReferenceTargetItem[] before, bool hashAll, CancellationToken token)
    {
        var known = before.ToDictionary(t => Path.GetFullPath(t.Path), StringComparer.OrdinalIgnoreCase);
        var identity = before.Select(t => (t.Path, t.AssetId, t.LibraryId, t.SourceHash)).ToArray();
        var unbound = new List<(ReferenceTargetItem Item, string Hash)>();
        var hashes = await Task.Run(async () =>
        {
            var results = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var file in files)
            {
                token.ThrowIfCancellationRequested();
                if (!hashAll && !RawMatchTiff16ProductPipeline.IsRaw(file)) continue;
                await using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read,
                    1024 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
                results.Add(file, Convert.ToHexStringLower(await System.Security.Cryptography.SHA256.HashDataAsync(stream, token)));
            }
            return results;
        }, token);
        var staged = new List<ReferenceTargetItem>(files.Length);
        foreach (var file in files)
        {
            token.ThrowIfCancellationRequested();
            var hash = hashes.GetValueOrDefault(file);
            if (known.TryGetValue(file, out var item))
            {
                if (hash is not null && (item.SourceHash ?? item.ObservedSourceHash) is {} prior &&
                    !prior.Equals(hash, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("已有照片内容已改变，未复用其编辑记录。");
                if (hash is not null && item.SourceHash is null) unbound.Add((item, hash));
            }
            else
            {
                item = new ReferenceTargetItem(file) { SourceHash = hash };
                if (hash is not null) await LoadPersistentVersionsAsync(item, token);
            }
            staged.Add(item);
        }
        token.ThrowIfCancellationRequested();
        if (_disposed || !before.SequenceEqual(Targets) ||
            !identity.SequenceEqual(before.Select(t => (t.Path, t.AssetId, t.LibraryId, t.SourceHash))) ||
            !files.SequenceEqual(staged.Select(t => Path.GetFullPath(t.Path)), StringComparer.OrdinalIgnoreCase))
            throw new InvalidOperationException("准备照片时批次或路径已变化，请重新选择。");
        if (unbound.Any(pair => (pair.Item.SourceHash ?? pair.Item.ObservedSourceHash) is {} prior &&
            !prior.Equals(pair.Hash, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidDataException("准备照片时原片身份已改变，未关联旧记录。");
        foreach (var (item, hash) in unbound) item.SourceHash ??= hash;
        return staged.ToArray();
    }

    internal async Task OpenIndexedProjectPhotosAsync(Guid project, IReadOnlyList<string> paths, Func<bool> current)
    {
        CheckProjectContext(project);
        if(project==Guid.Empty||paths.Count==0||paths.Any(p=>!SupportsPhoto(p)))throw new InvalidDataException("归片照片批次无效。");
        var files=paths.Select(Path.GetFullPath).ToArray();
        if(files.Distinct(StringComparer.OrdinalIgnoreCase).Count()!=files.Length)throw new InvalidDataException("归片批次路径重复。");
        var before=Targets.ToArray();var prior=WorkflowProjectId;
        void EnsureCurrent()
        {
            if(_disposed||!current()||WorkflowProjectId!=prior||!before.SequenceEqual(Targets))
                throw new InvalidOperationException("准备期间归片项目或暗室批次已改变，未打开旧索引。");
        }
        _acceptingProjectPhotos=true;
        try
        {
            var staged = await StagePhotoReferencesAsync(files, before, true, CancellationToken.None);
            EnsureCurrent();await AcceptContextAsync(project,null,null);EnsureCurrent();
            WorkflowProjectId=project;SelectProjectBatch(staged);
            if(!await LoadTargetAsync(staged[0].Path))throw new IOException(StatusText);
            if(!current()||WorkflowProjectId!=project||!AllSelectedTargets.ToHashSet().SetEquals(staged))
                throw new InvalidOperationException("打开期间归片项目或照片选择已改变。");
            ProjectThumbnailWork=LoadProjectThumbnailsAsync(staged.Skip(1).ToArray());
        }
        finally {_acceptingProjectPhotos=false;}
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
            var revision = _activationRevision;
            var items = await StagePhotoReferencesAsync(files, Targets.ToArray(), false, CancellationToken.None);
            if (project!=WorkflowProjectId || _disposed || IsLoading || IsExporting || IsInstantGenerating || revision != _activationRevision) return;
            SelectProjectBatch(items);
            if (await LoadTargetAsync(items[0].Path)) ProjectThumbnailWork = LoadProjectThumbnailsAsync(items[1..]);
        }
        catch(Exception ex) when (ex is IOException or InvalidDataException or InvalidOperationException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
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
