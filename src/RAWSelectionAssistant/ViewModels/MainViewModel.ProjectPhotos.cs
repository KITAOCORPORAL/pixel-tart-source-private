using System.IO;
using RAWSelectionAssistant.Core.Services.AssetLibrary;

namespace RAWSelectionAssistant.ViewModels;

public sealed partial class MainViewModel
{
    public async Task OpenLibraryPhotosAsync(ProjectPhotoSelection batch, string action, Func<bool> current)
    {
        if (IsBusy || !current() || !IsAssetLibraryPage) throw new InvalidOperationException("图库或当前选择已改变，请重新选择。");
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
            if (!current() || !IsAssetLibraryPage || IsBusy) return;
            if (id!=_currentProject.Id || string.IsNullOrWhiteSpace(ProjectName))
            {
                if (Sources.Count>0 || Selections.Count>0 || !string.IsNullOrWhiteSpace(ProjectName))
                {
                    if (string.IsNullOrWhiteSpace(ProjectName) || !_dialogService.Confirm($"将保存当前归片项目并打开“{project.Name}”。继续吗？","切换摄影项目"))
                        throw new InvalidOperationException("请先保存当前项目，再切换项目。");
                    if (!await SaveCurrentProjectAsync()) throw new InvalidOperationException(StatusMessage);
                }
                if (!current() || !IsAssetLibraryPage || IsBusy) return;
                await ContinueProjectAsync(project, navigate:false);
            }
        }
        bool Valid() => current() && IsAssetLibraryPage && !IsBusy && (batch.ProjectId is null || _currentProject.Id==batch.ProjectId);
        if (!Valid()) return;
        await studio.OpenProjectPhotosAsync(batch,Valid);
        if (!Valid() || batch.ProjectId!=studio.WorkflowProjectId) return;
        NavigateToSurface("ReferenceColor");
        if (action!="ClientSelection") return;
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
