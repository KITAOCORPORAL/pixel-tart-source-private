using System.Collections.ObjectModel;
using System.Windows.Input;
using RAWSelectionAssistant.Core.Models;
using RAWSelectionAssistant.Core.Services.OnlineSelection;
using RAWSelectionAssistant.Utilities;

namespace RAWSelectionAssistant.ViewModels;

public sealed partial class OnlineSelectionProjectViewModel
{
    public ObservableCollection<SelectionOrganizeItem> OrganizeItems { get; } = [];
    public ICommand PreviewSelectedSourcesCommand { get; private set; } = null!;
    public ICommand CreateSelectedCollectionCommand { get; private set; } = null!;
    public ICommand CopySelectedSourcesCommand { get; private set; } = null!;
    private void InitializeOrganizeCommands()
    {
        PreviewSelectedSourcesCommand = new AsyncRelayCommand(_ => RunRawActionAsync(async () => await PreviewSelectedSourcesAsync()), _ => !IsBusy && FinalResult?.IsLocked == true);
        CreateSelectedCollectionCommand = new AsyncRelayCommand(_ => RunRawActionAsync(async () => await CreateSelectedCollectionAsync()), _ => !IsBusy && FinalResult?.IsLocked == true);
        CopySelectedSourcesCommand = new AsyncRelayCommand(_ => RunRawActionAsync(async () =>
        {
            var folder = _dialogs?.ChooseFolder("选择客户已选源文件归片目录");
            if (folder is null) return;
            var preview = await PreviewSelectedSourcesAsync(folder);
            if (!preview.CanExecute) { StatusText = "请先处理离线、来源变化、目标冲突或容量不足；原片未修改。"; return; }
            // Deliberate two-step native flow: preview is always populated before the copy prompt.
            if (_dialogs?.Confirm($"将复制 {preview.Items.Count} 张客户已选源文件，共 {preview.TotalBytes:N0} 字节。使用相册/确认版本/照片身份子目录，原片不移动，已有不同内容不覆盖。", "确认安全归片") != true) return;
            await CopySelectedSourcesAsync(folder);
        }), _ => !IsBusy && FinalResult?.IsLocked == true);
    }
    private void RefreshOrganizeCommands()
    {
        (PreviewSelectedSourcesCommand as AsyncRelayCommand)?.RaiseCanExecuteChanged();
        (CreateSelectedCollectionCommand as AsyncRelayCommand)?.RaiseCanExecuteChanged();
        (CopySelectedSourcesCommand as AsyncRelayCommand)?.RaiseCanExecuteChanged();
    }
    public async Task<SelectionOrganizePreview> PreviewSelectedSourcesAsync(string? folder = null, CancellationToken ct = default)
    {
        var album = Project ?? throw new InvalidOperationException("请选择相册。"); var receipt = FinalResult ?? throw new InvalidOperationException("尚无确认。");
        var preview = await SelectionOrganizeService.PreviewAsync(album, receipt, Assets.Select(a => a.ToModel()).ToArray(), folder, ct);
        if (ReferenceEquals(Project, album) && ReferenceEquals(FinalResult, receipt)) { OrganizeItems.Clear(); foreach (var item in preview.Items) OrganizeItems.Add(item); StatusText = $"归片预览：{preview.Items.Count} 张 · {preview.TotalBytes:N0} 字节 · 需处理 {preview.Items.Count(i => i.State is not ("Ready" or "AlreadyPresent"))} 项。"; }
        return preview;
    }
    public async Task CreateSelectedCollectionAsync(CancellationToken ct = default)
    {
        var album = Project ?? throw new InvalidOperationException("请选择相册。"); var receipt = FinalResult ?? throw new InvalidOperationException("尚无确认。");
        var collection = SelectionOrganizeService.Collection(album, receipt); var gate = GetStoreWriteGate(_store); await gate.WaitAsync(ct);
        try
        {
            var snapshot = await _store.LoadAsync(ct);
            if (snapshot.Projects.SingleOrDefault(p => p.Id == album.Id)?.WorkflowProjectId != collection.ProjectId || !snapshot.FinalResults.Any(r => r.SelectionProjectId == album.Id && r.SelectionVersion == receipt.SelectionVersion && r.Revision == receipt.Revision)) throw new InvalidDataException("确认版本已变化。");
            if (!snapshot.SelectedCollections.Any(c => c.AlbumId == collection.AlbumId && c.SelectionVersion == collection.SelectionVersion && c.Revision == collection.Revision))
                await _store.SaveAsync(snapshot with { SelectedCollections = [.. snapshot.SelectedCollections, collection] }, ct);
        }
        finally { gate.Release(); }
        if (ReferenceEquals(Project, album) && ReferenceEquals(FinalResult, receipt)) StatusText = $"已建立 {collection.ImageIds.Count} 张客户已选逻辑集合，未复制文件。";
    }
    public async Task<IReadOnlyList<string>> CopySelectedSourcesAsync(string folder, CancellationToken ct = default)
    {
        var album = Project ?? throw new InvalidOperationException("请选择相册。"); var receipt = FinalResult ?? throw new InvalidOperationException("尚无确认。");
        var paths = await SelectionOrganizeService.CopyAsync(album, receipt, Assets.Select(a => a.ToModel()).ToArray(), folder, ct: ct);
        if (ReferenceEquals(Project, album) && ReferenceEquals(FinalResult, receipt)) StatusText = $"客户已选 {paths.Count} 张源文件核验归片完成；原片、旧版本和已有文件保留。";
        return paths;
    }
}
