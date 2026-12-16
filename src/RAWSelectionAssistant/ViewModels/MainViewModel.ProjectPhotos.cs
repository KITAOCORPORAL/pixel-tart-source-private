using System.IO;
using RAWSelectionAssistant.Core.Services.AssetLibrary;
using RAWSelectionAssistant.Core.Services.OnlineSelection;
using RAWSelectionAssistant.Core.Utilities;

namespace RAWSelectionAssistant.ViewModels;

public sealed partial class MainViewModel
{
    private (string Surface, Guid? Project)? _studioReturn;
    internal bool CanReturnFromStudio => _studioReturn is not null;
    internal void ReturnFromStudio()
    {
        if (_studioReturn is not { } target) { NavigateToSurface("Workbench"); return; }
        if (target.Project != ReferenceColorPage.WorkflowProjectId)
        { _dialogService.ShowInfo("暗室项目已改变，请使用模块导航选择目的位置。"); return; }
        NavigateToSurface(target.Surface);
    }

    private async Task OpenCustomerPhotosAsync(SelectionOrganizePreview preview, bool compress, Func<bool> current)
    {
        bool Valid()=>current() && IsOnlineSelectionPage && !IsBusy;
        if (!Valid())return;
        if (compress)
        {
            AcceptCompressionBatch(preview.ProjectId,preview.Items.Select(i=>i.SourcePath).ToArray());
            return;
        }
        var studio=ReferenceColorPage;
        studio.CheckProjectContext(preview.ProjectId);
        var prepared=Path.Combine(AppDataPaths.OnlineSelectionDirectory,"Prepared");
        if(preview.Items.Any(i=>IsPreparedSource(i.SourcePath,prepared)))
        {
            if (studio.WorkflowProjectId!=preview.ProjectId || studio.ConfirmedCustomerAlbumId!=preview.AlbumId ||
                !preview.Items.All(i=>IsPreparedSource(i.SourcePath,Path.Combine(prepared,preview.ProjectId.ToString("N")))))
                throw new InvalidOperationException("请先重开送选工作文件，并同步此批客户确认。");
            var choices=OnlineSelectionPage.ProjectPage.Assets.Select(a=>a.ToModel()).Where(a=>preview.Items.Any(x=>x.ImageId==a.Id)).ToArray();
            var targets=studio.Targets.ToArray();
            var frozen=await Task.Run(()=>PlanStudioSelection(targets,choices,prepared,preview.ProjectId));
            if (!Valid() || !targets.SequenceEqual(studio.Targets) || frozen.Count!=preview.Items.Count ||
                targets.Count(t=>t.HasConfirmedCustomerVersion)!=frozen.Count || targets.Where(t=>t.HasConfirmedCustomerVersion).Any(t=>
                    !frozen.TryGetValue(t.Id,out var binding) || binding is null || System.Text.Json.JsonSerializer.Serialize(binding)!=System.Text.Json.JsonSerializer.Serialize(t.ConfirmedCustomerVersion)))
                throw new InvalidOperationException("已同步的客户版本不一致，请重新同步后打开。");
            _studioReturn=(CurrentPage,preview.ProjectId);
            NavigateToSurface("ReferenceColor");await studio.SelectConfirmedPhotosAsync();return;
        }
        var path=Settings.AssetLibraryPortable.CurrentContainerPath;
        if (string.IsNullOrWhiteSpace(path))throw new InvalidOperationException("请先打开这些照片所属的项目素材库。");
        var batch=await Task.Run(async()=>
        {
            var library=await new AssetLibraryContainerService().OpenAsync(path);
            await using var catalog=new SqliteAssetLibraryRepository(library.DatabasePath);
            return await catalog.ResolveSelectedSourcesAsync(library,preview);
        });
        if (Valid() && Settings.AssetLibraryPortable.CurrentContainerPath==path)
            await OpenProjectBatchAsync(batch,"Studio",()=>Valid() && Settings.AssetLibraryPortable.CurrentContainerPath==path);
    }

    public Task OpenLibraryPhotosAsync(ProjectPhotoSelection batch, string action, Func<bool> current) =>
        OpenProjectBatchAsync(batch,action,()=>IsAssetLibraryPage && current());

    private async Task OpenProjectBatchAsync(ProjectPhotoSelection batch, string action, Func<bool> current)
    {
        if (IsBusy || !current()) throw new InvalidOperationException("图库或当前选择已改变，请重新选择。");
        if (action == "BatchCompress")
        {
            AcceptCompressionBatch(batch.ProjectId,batch.Photos.Select(x=>x.ResolvedPath!).ToArray());
            return;
        }
        if (action=="ClientSelection" && batch.ProjectId is null)
            throw new InvalidOperationException("照片还没有关联摄影项目。请先打开项目并关联素材，再发送客户选片。");
        var studio = ReferenceColorPage;
        studio.CheckProjectContext(batch.ProjectId);
        if (batch.ProjectId is Guid id)
        {
            var project = (await _projectHistoryService.LoadVisibleAsync()).SingleOrDefault(p=>p.Id==id)
                ?? throw new InvalidOperationException("摄影项目已归档或不可用，未载入其他项目。");
            if (!current() || IsBusy) return;
            if (id!=_currentProject.Id || string.IsNullOrWhiteSpace(ProjectName))
            {
                if (Sources.Count>0 || Selections.Count>0 || !string.IsNullOrWhiteSpace(ProjectName))
                {
                    if (string.IsNullOrWhiteSpace(ProjectName) || !_dialogService.Confirm($"将保存当前归片项目并打开“{project.Name}”。继续吗？","切换摄影项目"))
                        throw new InvalidOperationException("请先保存当前项目，再切换项目。");
                    if (!await SaveCurrentProjectAsync()) throw new InvalidOperationException(StatusMessage);
                }
                if (!current() || IsBusy) return;
                await ContinueProjectAsync(project, navigate:false);
            }
        }
        bool Valid() => current() && !IsBusy && (batch.ProjectId is null || _currentProject.Id==batch.ProjectId);
        if (!Valid()) return;
        await studio.OpenProjectPhotosAsync(batch,Valid);
        if (!Valid() || batch.ProjectId!=studio.WorkflowProjectId) return;
        _studioReturn=(CurrentPage,batch.ProjectId);
        NavigateToSurface("ReferenceColor");
        if (action!="ClientSelection") return;
        if (studio.HiddenSelectedTargetCount > 0) throw new InvalidOperationException("暗室筛选隐藏了部分本次照片。请清除筛选并核对所选照片后发送客户选片。");
        if (!studio.PrepareOnlineSelectionCommand.CanExecute(null)) throw new InvalidOperationException("暗室正在准备照片，请稍后点击发送客户选片。");
        await studio.PrepareOnlineSelectionCommand.ExecuteAsync(null);
    }

    internal void ShowProjectPhotos()
    {
        if (ActivePhotographyProjectId is not Guid project) { _dialogService.ShowInfo("请先保存或打开摄影项目。");return; }
        WorkCalendarPage_AssetLibraryRequested(this,new(null,project));
    }

    internal async Task SendStudioOutputsAsync()
    {
        try
        {
            var project=ReferenceColorPage.WorkflowProjectId;
            var paths=await ReferenceColorPage.VerifiedOutputsAsync();
            if (project==ReferenceColorPage.WorkflowProjectId && IsReferenceColorPage)AcceptCompressionBatch(project,paths);
        }
        catch(Exception ex) when(ex is IOException or InvalidOperationException or InvalidDataException or UnauthorizedAccessException or ArgumentException or NotSupportedException or System.Text.Json.JsonException)
        { _dialogService.ShowInfo(ex.Message); }
    }

    private void AcceptCompressionBatch(Guid? project,IReadOnlyList<string> paths)
    {
        if (IsBusy || BatchCompressionPage is null) throw new InvalidOperationException("请等待当前任务完成。");
        if (!BatchCompressionPage.AcceptWorkflowSelection(project,paths)) throw new InvalidOperationException(BatchCompressionPage.StatusText);
        NavigateToSurface("BatchCompress");
    }
}
