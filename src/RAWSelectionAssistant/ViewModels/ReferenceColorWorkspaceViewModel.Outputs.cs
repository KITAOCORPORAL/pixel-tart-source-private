using System.IO;
using RAWSelectionAssistant.Core.Services.AssetLibrary;
using RAWSelectionAssistant.Core.Services.Projects;
using RAWSelectionAssistant.Services;
namespace RAWSelectionAssistant.ViewModels;

public sealed partial class ReferenceColorWorkspaceViewModel
{
    private Dictionary<Guid,string> _exportNames = [];
    private static Dictionary<Guid,string> OutputNames(IEnumerable<ReferenceTargetItem> items, StudioExportFormat format)
    {
        var names=new Dictionary<Guid,string>();
        var groups=items.GroupBy(t=>Path.GetFileNameWithoutExtension(t.FileName)+"_仿色"+StudioQuickExport.Extension(t.Path,format),StringComparer.OrdinalIgnoreCase);
        foreach(var group in groups)
        {
            var duplicate=group.Count()>1;
            foreach(var item in group)
            {
                var suffix = (item.AssetId ?? item.Id).ToString("N");
                names.Add(item.Id,duplicate ? Path.GetFileNameWithoutExtension(group.Key)+"_"+suffix+Path.GetExtension(group.Key) : group.Key);
            }
        }
        if(names.Values.Distinct(StringComparer.OrdinalIgnoreCase).Count()!=names.Count) throw new InvalidDataException("同批成片路径重复，未写入文件。");
        return names;
    }

    public int LastRegisteredCount {get;private set;}
    public string? LastRegistrationError {get;private set;}
    public async Task RegisterOutputsAsync(IReadOnlyCollection<ReferenceTargetItem> items,CancellationToken token=default)
    {
        LastRegisteredCount=0; LastRegistrationError=null;
        if(WorkflowProjectId is not Guid project) return;
        var requested=items.Where(t=>t is { ExportStatus:ReferenceExportStatus.Succeeded, OutputPath:not null, LibraryId:not null, AssetId:not null }).ToArray();
        if(requested.Length==0)return;
        try
        {
            await using var catalog=_assetRepositoryFactory?.Invoke();
            if(catalog is not SqliteAssetLibraryRepository repository || !File.Exists(repository.DatabasePath))throw new IOException("请重新连接原素材库。");
            var database=repository.DatabasePath;
            var root=Directory.GetParent(Path.GetDirectoryName(database)!)?.FullName;
            if (root is null || !Path.GetExtension(root).Equals(".ptlibrary",StringComparison.OrdinalIgnoreCase))throw new IOException("仅支持已核验的便携素材库。");
            var descriptor=await Task.Run(()=>new AssetLibraryContainerService().OpenAsync(root,token),token);
            foreach(var target in requested)
            {
                if (descriptor.LibraryId!=target.LibraryId || project!=WorkflowProjectId || target.SourceHash is not {Length:64} hash ||
                    target.LastExportId is not Guid exportId || target.LastExportVersion is not Guid version || target.OutputPath is not string path || target.AssetId is not Guid assetId)
                    throw new InvalidDataException("请在导出时的项目与素材库中重试。");
                await Task.Run(()=>repository.RegisterStudioOutputAsync(descriptor,project,assetId,exportId,version,hash,path,token),token);
                LastRegisteredCount++;
            }
            if (AssetMetadataSaved is { } refresh) await refresh(database);
        }
        catch(Exception ex) when (ex is IOException or InvalidOperationException or UnauthorizedAccessException or InvalidDataException or ArgumentException or NotSupportedException or Microsoft.Data.Sqlite.SqliteException or System.Text.Json.JsonException)
        { LastRegistrationError=ex.Message; }
        StatusText+=LastRegistrationError is null ? $" · 已登记 {LastRegisteredCount} 张成片" : $" · 成片已保留，回库 {LastRegisteredCount}/{requested.Length}。{LastRegistrationError} 可在项目菜单重试。";
    }

    public async Task<string[]> VerifiedOutputsAsync()
    {
        var project=WorkflowProjectId; var targets=SelectedTargets.ToArray();
        if (targets.Length==0 || IsExporting || IsLoading)throw new InvalidOperationException("请选择已成功导出的照片。");
        var paths=new List<string>();
        foreach(var target in targets)
        {
            if (target.ExportStatus!=ReferenceExportStatus.Succeeded || target.OutputPath is not string output)
                throw new IOException("部分照片没有成功导出的成片，未送入工具箱。");
            var receipt=await Task.Run(()=>SqliteAssetLibraryRepository.ReadVerifiedStudioOutputAsync(output));
            if (receipt.ExportProjectId!=project || receipt.StudioTargetId!=target.Id || receipt.EditVersionId!=target.LastExportVersion ||
                receipt.LibraryId!=target.LibraryId || receipt.AssetId!=target.AssetId || receipt.ExportId!=target.LastExportId ||
                !string.Equals(receipt.SourceHash,target.SourceHash,StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("成片与此批次的导出版本不一致。");
            paths.Add(output);
        }
        if(project!=WorkflowProjectId || !targets.SequenceEqual(SelectedTargets) || IsExporting || !paths.SequenceEqual(targets.Select(t=>t.OutputPath)))
            throw new InvalidOperationException("核验时照片或导出批次已改变，请重试。");
        return paths.ToArray();
    }
}
