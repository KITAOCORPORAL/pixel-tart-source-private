using System.IO;
using System.Text.Json;
using RAWSelectionAssistant.Core.Services.Projects;
using RAWSelectionAssistant.Core.Utilities;
using RAWSelectionAssistant.Core.Models;
namespace RAWSelectionAssistant.ViewModels;
public sealed partial class MainViewModel
{
 public async Task ResumeWorkflowProjectAsync(Guid projectId,string? studioFile=null)
 {
  var project=(await _projectHistoryService.LoadVisibleAsync()).SingleOrDefault(p=>p.Id==projectId)??throw new InvalidOperationException("指定项目不存在，未建立替代项目。");
  await ContinueProjectAsync(project);
  if(studioFile is not null)
  {
   var document=await Core.Services.Projects.ColorStudioSessionStore.LoadAsync(studioFile);
   if(document.WorkflowProjectId!=projectId)throw new InvalidDataException("工作文件不属于指定项目。");
   await ReferenceColorPage.LoadSessionAsync(studioFile);await ReferenceColorPage.AcceptContextAsync(projectId,null,null);NavigateToSurface("ReferenceColor");
  }
 }
 private async Task EditIndexedProjectAsync()
 {
  if(!await SaveCurrentProjectAsync())return;
  var roots=Sources.Select(s=>Path.GetFullPath(s.Path).TrimEnd(Path.DirectorySeparatorChar)+Path.DirectorySeparatorChar).ToArray();
  var photos=_mediaIndex.Files.Where(f=>roots.Any(root=>Path.GetFullPath(f.FullPath).StartsWith(root,StringComparison.OrdinalIgnoreCase))).Select(f=>f.FullPath).Where(p=>new[]{".jpg",".jpeg"}.Contains(Path.GetExtension(p),StringComparer.OrdinalIgnoreCase)).Where(File.Exists).ToArray();
  if(photos.Length==0){StatusMessage="请先扫描来源目录，当前项目没有可编辑的索引 JPEG。";return;}
  if(photos.Length>100){StatusMessage="当前索引超过100张 JPEG，请分批编辑；本次未载入照片。";return;}
  if(ReferenceColorPage.Targets.Count>0&&ReferenceColorPage.WorkflowProjectId!=_currentProject.Id){StatusMessage="暗室已有其他批次，请先保存并关闭该批次后继续。";return;}
  ReferenceColorPage.BindWorkflowProject(_currentProject.Id);
  await ReferenceColorPage.AcceptContextAsync(_currentProject.Id,null,null);
  foreach(var path in photos) await ReferenceColorPage.LoadTargetAsync(path);
  NavigateToSurface("ReferenceColor");
 }
 private string? ValidateSelectionPreparation(Guid? workflowId)
 {
  if(string.IsNullOrWhiteSpace(ProjectName))return "请填写项目名";
  if(workflowId is null||workflowId==Guid.Empty||workflowId!=_currentProject.Id)return "暗室与当前归片项目身份不一致，请打开对应项目后继续。";
  return null;
 }
 private async Task<bool> PrepareCurrentProjectSelectionAsync(IReadOnlyList<string> paths)
 {
  var rejection=ValidateSelectionPreparation(ReferenceColorPage.WorkflowProjectId);
  if(rejection is not null){StatusMessage=rejection;return false;}
  var workflowId=ReferenceColorPage.WorkflowProjectId!.Value;
  var requestedName=ProjectName.Trim();
  if(paths.Count==0){StatusMessage="没有可送选的照片。";return false;}
  if(!await SaveCurrentProjectAsync())return false;
  rejection=ValidateSelectionPreparation(workflowId);
  if(rejection is not null||ProjectName.Trim()!=requestedName){StatusMessage=rejection??"准备期间项目名已改变，请重试";return false;}
  var folder=Path.Combine(AppDataPaths.OnlineSelectionDirectory,"Prepared",workflowId.ToString("N"),Guid.NewGuid().ToString("N"));
  var durable=await CopyPreparedStudioTargetsAsync(paths,folder);
  OnlineSelectionPage.ProjectName=requestedName;OnlineSelectionPage.ClientName="客户";OnlineSelectionPage.TargetCountText=durable.Count.ToString();
  var created=await OnlineSelectionPage.CreateForWorkflowAsync(durable,workflowId);
  if(!created.Succeeded){StatusMessage=created.Message;return false;}
  NavigateToSurface("OnlineSelection");return true;
 }
 internal static async Task<IReadOnlyList<string>> CopyPreparedStudioTargetsAsync(IReadOnlyList<string> paths,string newBatchDirectory)
 {
  var targets=new HashSet<Guid>();
  var plan=new List<(string Source,string Destination)>();
  foreach(var source in paths)
  {
   await using var stream=File.OpenRead(source+".kitao-export.json");
   var receipt=await JsonSerializer.DeserializeAsync<StudioExportReceipt>(stream);
   if(receipt?.StudioTargetId is not Guid id||id==Guid.Empty||!targets.Add(id)||receipt.CompletionState!="Completed"||string.IsNullOrEmpty(receipt.SourceHash))
    throw new InvalidDataException("送选结果身份无效，未创建相册。");
   var name=Path.GetFileName(source);
   if(string.IsNullOrEmpty(name)||name is "." or "..")throw new InvalidDataException("送选文件名无效。");
   plan.Add((source,Path.Combine(newBatchDirectory,id.ToString("N"),name)));
  }
  foreach(var item in plan)
  {
   Directory.CreateDirectory(Path.GetDirectoryName(item.Destination)!);
   File.Copy(item.Source,item.Destination,false);
   File.Copy(item.Source+".kitao-export.json",item.Destination+".kitao-export.json",false);
  }
  return plan.Select(item=>item.Destination).ToArray();
 }
 private async Task<Guid> AcceptOnlineSelectionWorkflowAsync(SelectionProject selection,SelectionFinalResult result,IReadOnlyList<SelectionAsset> assets,string archive)
 {
  if(result.SelectionProjectId!=selection.Id||!result.IsLocked)throw new InvalidDataException("客户确认结果身份无效。");
  var known=assets.Where(a=>a.ProjectId==selection.Id).ToDictionary(a=>a.Id);var selected=result.Items.Where(x=>x.Selected).ToArray();if(selected.Any(x=>!known.ContainsKey(x.ImageId)))throw new InvalidDataException("未知素材，不进入归片。");
  if(Sources.Count>0||Selections.Count>0||!string.IsNullOrWhiteSpace(ProjectName))await SaveCurrentProjectAsync();
  var history=await _projectHistoryService.LoadVisibleAsync();var existing=selection.WorkflowProjectId is Guid knownId?history.FirstOrDefault(p=>p.Id==knownId):history.FirstOrDefault(p=>p.SourceOnlineSelectionProjectId==selection.Id);if(existing is not null&&existing.SourceOnlineSelectionProjectId is Guid priorSelection&&priorSelection!=selection.Id)throw new InvalidDataException("归片项目关联不属于此选片项目，未覆盖。");var id=existing?.Id??selection.WorkflowProjectId??Guid.NewGuid();
  var project=existing??new PhotoProjectRecord{Id=id,SourceOnlineSelectionProjectId=selection.Id,Name=selection.Name,Category=CollectionCategory.JpegAndRaw,OutputMode=OutputMode.Flat,OutputBaseDirectory=archive};
  var preparedRoot=Path.Combine(AppDataPaths.OnlineSelectionDirectory,"Prepared",project.Id.ToString("N"));
  if(ReferenceColorPage.WorkflowProjectId==project.Id)ApplyStudioSelection(ReferenceColorPage.Targets,selected.Select(x=>known[x.ImageId]),preparedRoot);
  project.SourceOnlineSelectionProjectId=selection.Id;
  var selectedDirectories=selected.Select(x=>known[x.ImageId].LocalSourcePath).Where(File.Exists).Select(p=>Path.GetDirectoryName(Path.GetFullPath(p))!);
  project.SourceDirectories=Core.Services.OnlineSelection.SelectionWorkflowSourcePolicy.Resolve(project.SourceDirectories,selectedDirectories,preparedRoot);
  project.SelectionInputs=selected.Select(x=>known[x.ImageId].OriginalFileName).ToList();project.SelectionCount=project.SelectionInputs.Count;project.Summary=$"在线选片 {selection.Id:N}，已确认版本 {result.SelectionVersion}/{result.Revision}；仅导入选择，未执行复制。";
  await _projectHistoryService.UpsertAsync(project);await ReloadProjectHistoryAsync();await ContinueProjectAsync(project);CurrentWorkflowStep=2;StatusMessage="客户确认结果已进入对应归片项目；可继续扫描和匹配，原片未修改。";return id;
 }
 internal static void ApplyStudioSelection(IReadOnlyList<ReferenceTargetItem> targets,IEnumerable<SelectionAsset> selected,string preparedRoot)
 {
  if(targets.Count==0)return;
  var confirmed=new HashSet<Guid>();
  var prepared=Path.TrimEndingDirectorySeparator(Path.GetFullPath(preparedRoot))+Path.DirectorySeparatorChar;
  foreach(var asset in selected)
  {
   var source=Path.GetFullPath(asset.LocalSourcePath);
   var candidates=targets.Where(t=>string.Equals(Path.GetFileNameWithoutExtension(t.Path),Path.GetFileNameWithoutExtension(asset.OriginalFileName),StringComparison.OrdinalIgnoreCase)).ToArray();
   if(candidates.Length==0)throw new InvalidOperationException("暗室未载入客户确认的照片，已保留暗室选择；请打开对应批次。");
   if(source.StartsWith(prepared,StringComparison.OrdinalIgnoreCase)&&File.Exists(source+".kitao-export.json"))
   {
    StudioExportReceipt? receipt;
    try{receipt=JsonSerializer.Deserialize<StudioExportReceipt>(File.ReadAllText(source+".kitao-export.json"));}
    catch(JsonException error){throw new InvalidOperationException("选片来源回执不可读，已保留暗室选择。",error);}
    if(receipt is null||string.IsNullOrWhiteSpace(receipt.SourceHash)||receipt.CompletionState!="Completed")throw new InvalidOperationException("选片来源回执不完整，已保留暗室选择。");
    candidates=candidates.Where(t=>(receipt.StudioTargetId is null||t.Id==receipt.StudioTargetId)&&string.Equals(t.SourceHash,receipt.SourceHash,StringComparison.OrdinalIgnoreCase)
        &&(receipt.AssetId is null||(t.AssetId==receipt.AssetId&&t.LibraryId==receipt.LibraryId))).ToArray();
    if(candidates.Length>1)candidates=candidates.Where(t=>t.EditVersions.Any(v=>v.Id==receipt.EditVersionId)).ToArray();
   }
   else if(!source.StartsWith(prepared,StringComparison.OrdinalIgnoreCase))
   {
    candidates=candidates.Where(t=>string.Equals(Path.GetFullPath(t.Path),source,StringComparison.OrdinalIgnoreCase)).ToArray();
   }
   if(candidates.Length!=1)throw new InvalidOperationException("无法唯一对应客户确认的照片，已保留暗室选择；请核对来源。");
   confirmed.Add(candidates[0].Id);
  }
  foreach(var target in targets)target.IsSelected=confirmed.Contains(target.Id);
 }
}
