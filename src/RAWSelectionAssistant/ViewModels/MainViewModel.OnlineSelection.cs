using System.IO;
using System.Text.Json;
using RAWSelectionAssistant.Core.Services;
using RAWSelectionAssistant.Core.Services.Projects;
using RAWSelectionAssistant.Core.Utilities;
using RAWSelectionAssistant.Core.Models;
namespace RAWSelectionAssistant.ViewModels;
public sealed partial class MainViewModel
{
 private async Task ReconnectSelectionRawAsync(SelectionProject album,SelectionAsset asset,string path)
 {
  if(asset.RawSource is not {} identity || ReferenceColorPage.WorkflowProjectId!=album.WorkflowProjectId)return;
  if(ReferenceColorPage.IsLoading || ReferenceColorPage.IsExporting)throw new InvalidOperationException("RAW定位已保存；暗室正在处理，请处理结束后再次定位以更新工作文件。");
  var targets=ReferenceColorPage.Targets.Where(t=>t.Id==identity.StudioTargetId).ToArray();
  if(targets.Length!=1)return;
  var target=targets[0];
  if(target.LibraryId!=identity.LibraryId || target.AssetId!=identity.AssetId || !string.Equals(target.SourceHash,identity.SourceHash,StringComparison.OrdinalIgnoreCase))
   throw new InvalidDataException("RAW定位已保存；当前暗室照片身份不一致，未改变工作文件。");
  var prior=target.Path;var session=ReferenceColorPage.SessionPath;
  target.Path=Path.GetFullPath(path);
  try { if(session is not null)await ReferenceColorPage.SaveSessionAsync(session); }
  catch { if(ReferenceColorPage.Targets.Contains(target))target.Path=prior;throw; }
 }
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
  var project=_currentProject.Id;var origin=CurrentPage;
  try
  {
   ReferenceColorPage.CheckProjectContext(project);
   if(!await SaveCurrentProjectAsync()||_currentProject.Id!=project)return;
   var roots=Sources.Select(source=>source.Path).ToArray();var index=_mediaIndex;
   var photos=await Task.Run(()=>IndexedStudioPhotos(index,roots));
   if(photos.Length==0){StatusMessage="请先扫描来源目录，当前项目没有可编辑的 JPEG 或 RAW 照片。";return;}
   bool Current()=>_currentProject.Id==project&&CurrentPage==origin&&ReferenceEquals(_mediaIndex,index)&&
       roots.SequenceEqual(Sources.Select(source=>source.Path));
   if(!Current())return;
   await ReferenceColorPage.OpenIndexedProjectPhotosAsync(project,photos,Current);
   if(!Current()||ReferenceColorPage.WorkflowProjectId!=project)return;
   _studioReturn=(origin,project);NavigateToSurface("ReferenceColor");
  }
  catch(Exception ex) when(ex is IOException or InvalidOperationException or UnauthorizedAccessException or ArgumentException)
  {StatusMessage="打开归片照片未完成。"+ex.Message;}
 }
 internal static string[] IndexedStudioPhotos(MediaIndexSnapshot index, IEnumerable<string> sourceDirectories)
 {
  var roots = sourceDirectories.Select(path => Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar).ToArray();
  return index.Files.Select(file => file.FullPath)
      .Where(path => MediaExtensionPolicy.DefaultJpegExtensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase) || RawMatchTiff16ProductPipeline.IsRaw(path))
      .Select(Path.GetFullPath)
      .Where(path => roots.Any(root => path.StartsWith(root, StringComparison.OrdinalIgnoreCase)) && File.Exists(path))
      .Distinct(StringComparer.OrdinalIgnoreCase)
      .ToArray();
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
  var durable=await CopyPreparedStudioTargetsAsync(paths,folder,workflowId);
  rejection=ValidateSelectionPreparation(ReferenceColorPage.WorkflowProjectId);
  if(rejection is not null||ReferenceColorPage.WorkflowProjectId!=workflowId||ProjectName.Trim()!=requestedName)
  {StatusMessage=rejection??"复制送选图期间归片项目已改变，请重试。";return false;}
  OnlineSelectionPage.ProjectName=requestedName;OnlineSelectionPage.ClientName="客户";OnlineSelectionPage.TargetCountText=durable.Count.ToString();
  var created=await OnlineSelectionPage.CreateForWorkflowAsync(durable,workflowId);
  if(!created.Succeeded){StatusMessage=created.Message;return false;}
  NavigateToSurface("OnlineSelection");return true;
 }
 internal static async Task<IReadOnlyList<string>> CopyPreparedStudioTargetsAsync(IReadOnlyList<string> paths,string newBatchDirectory,Guid workflowId)
 {
  var targets=new HashSet<Guid>();
  var plan=new List<(string Source,string Destination,StudioExportReceipt Receipt)>();
  foreach(var source in paths)
  {
   await using var stream=File.OpenRead(source+".kitao-export.json");
   var receipt=await JsonSerializer.DeserializeAsync<StudioExportReceipt>(stream);
   if(receipt?.StudioTargetId is not Guid id||id==Guid.Empty||!targets.Add(id)||receipt.CompletionState!="Completed"||string.IsNullOrEmpty(receipt.SourceHash))
    throw new InvalidDataException("送选结果身份无效，未创建相册。");
   VerifyPreparedReceipt(receipt,workflowId);
   await using var raster=File.OpenRead(source);
   var digest=Convert.ToHexString(await System.Security.Cryptography.SHA256.HashDataAsync(raster));
   if(!string.Equals(digest,receipt.OutputHash,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("送选画面与冻结回执不一致，未创建相册。");
   var name=Path.GetFileName(source);
   if(string.IsNullOrEmpty(name)||name is "." or "..")throw new InvalidDataException("送选文件名无效。");
   plan.Add((source,Path.Combine(newBatchDirectory,id.ToString("N"),name),receipt));
  }
  foreach(var item in plan)
  {
   Directory.CreateDirectory(Path.GetDirectoryName(item.Destination)!);
   File.Copy(item.Source,item.Destination,false);
   await using var raster=File.OpenRead(item.Destination);
   if(!string.Equals(Convert.ToHexString(await System.Security.Cryptography.SHA256.HashDataAsync(raster)),item.Receipt.OutputHash,StringComparison.OrdinalIgnoreCase))
    throw new InvalidDataException("复制期间送选画面已改变，未创建相册。");
   await using var sidecar=new FileStream(item.Destination+".kitao-export.json",FileMode.CreateNew,FileAccess.Write,FileShare.None);
   await JsonSerializer.SerializeAsync(sidecar,item.Receipt);
  }
  return plan.Select(item=>item.Destination).ToArray();
 }
 private async Task<Guid> AcceptOnlineSelectionWorkflowAsync(SelectionProject selection,SelectionFinalResult result,IReadOnlyList<SelectionAsset> assets,string archive)
 {
  if(result.SelectionProjectId!=selection.Id||!result.IsLocked)throw new InvalidDataException("客户确认结果身份无效。");
  var known=assets.Where(a=>a.ProjectId==selection.Id).ToDictionary(a=>a.Id);var selected=result.Items.Where(x=>x.Selected).ToArray();
  if((Sources.Count>0||Selections.Count>0||!string.IsNullOrWhiteSpace(ProjectName))&&!await SaveCurrentProjectAsync())throw new InvalidOperationException("当前归片项目未保存，未应用客户确认。");
  var history=await _projectHistoryService.LoadVisibleAsync();var existing=selection.WorkflowProjectId is Guid knownId?history.FirstOrDefault(p=>p.Id==knownId):history.FirstOrDefault(p=>p.SourceOnlineSelectionProjectId==selection.Id);if(existing is not null&&existing.SourceOnlineSelectionProjectId is Guid priorSelection&&priorSelection!=selection.Id)
  {
   const string reason="归片项目关联不属于此选片项目，未覆盖。请核对相册后重新同步。";
   if(ReferenceColorPage.WorkflowProjectId==existing.Id)await BlockCustomerExportAsync(reason);
   throw new InvalidDataException(reason);
  }
  var id=existing?.Id??selection.WorkflowProjectId??Guid.NewGuid();
  var project=existing??new PhotoProjectRecord{Id=id,SourceOnlineSelectionProjectId=selection.Id,Name=selection.Name,Category=CollectionCategory.JpegAndRaw,OutputMode=OutputMode.Flat,OutputBaseDirectory=archive};
  var preparedRoot=Path.Combine(AppDataPaths.OnlineSelectionDirectory,"Prepared",project.Id.ToString("N"));
  var allPreparedRoot=Path.GetDirectoryName(preparedRoot)!;
  if(known.Values.Any(a=>IsPreparedSource(a.LocalSourcePath,allPreparedRoot)&&!IsPreparedSource(a.LocalSourcePath,preparedRoot)))
  {
   const string mismatch="送选画面来自另一归片项目，未修改客户选择。";
   if(ReferenceColorPage.WorkflowProjectId==project.Id)await BlockCustomerExportAsync(mismatch);
   throw new InvalidDataException(mismatch);
  }
  if(selected.Any(x=>!known.ContainsKey(x.ImageId)))
  {
   const string mismatch="客户确认包含未知素材，未替换已有交付。";
   if(ReferenceColorPage.WorkflowProjectId==project.Id)await BlockCustomerExportAsync(mismatch);
   throw new InvalidDataException(mismatch);
  }
  var picked = selected.Select(x=>known[x.ImageId]).ToArray();
  var fromStudio=known.Values.Any(asset=>IsPreparedSource(asset.LocalSourcePath,preparedRoot));
  if(fromStudio && (ReferenceColorPage.WorkflowProjectId!=project.Id||ReferenceColorPage.Targets.Count==0))
   throw new InvalidOperationException("请先打开对应归片项目的暗室工作文件，再同步已确认的编辑版本。原相册保持锁定。");
  // Validate all selected assets before applying any checkbox or render snapshot.
  var studioHere=ReferenceColorPage.WorkflowProjectId==project.Id && ReferenceColorPage.Targets.Count>0;
  var originalTargets=ReferenceColorPage.Targets.ToArray();var originalFile=ReferenceColorPage.SessionPath;
  bool SameDocument()=>studioHere && ReferenceColorPage.WorkflowProjectId==project.Id && originalFile==ReferenceColorPage.SessionPath && originalTargets.SequenceEqual(ReferenceColorPage.Targets);
  Dictionary<Guid,StudioConfirmedVersionBinding?>? plan=null;
  if(studioHere)
  {
   try
   {
    if(fromStudio && picked.Any(asset=>!IsPreparedSource(asset.LocalSourcePath,preparedRoot)))
     throw new InvalidOperationException("客户选择混合了暗室冻结版本与外部导入，未替换已有交付。");
    plan=PlanStudioSelection(originalTargets,picked,preparedRoot,project.Id);
    if(fromStudio)ReferenceColorPage.UpdateCustomerSelectionState(ReferenceColorPage.ConfirmedCustomerAlbumId,"客户确认正在保存，完成前不能导出。");
   }
   catch(Exception error) when(error is IOException or InvalidDataException or InvalidOperationException or UnauthorizedAccessException or ArgumentException or JsonException)
   {
    if(fromStudio)await BlockCustomerExportAsync("客户确认未能安全同步，请重新核对相册和暗室工作文件："+error.Message);
    throw;
   }
  }
  project.SourceOnlineSelectionProjectId=selection.Id;
  var selectedDirectories=selected.Select(x=>known[x.ImageId].LocalSourcePath).Where(File.Exists).Select(p=>Path.GetDirectoryName(Path.GetFullPath(p))!);
  project.SourceDirectories=Core.Services.OnlineSelection.SelectionWorkflowSourcePolicy.Resolve(project.SourceDirectories,selectedDirectories,preparedRoot);
  project.SelectionInputs=selected.Select(x=>known[x.ImageId].OriginalFileName).ToList();project.SelectionCount=project.SelectionInputs.Count;project.Summary=$"在线选片 {selection.Id:N}，已确认版本 {result.SelectionVersion}/{result.Revision}；仅导入选择，未执行复制。";
  try { await _projectHistoryService.UpsertAsync(project); }
  catch(Exception) when(SameDocument()&&fromStudio)
  {
   await BlockCustomerExportAsync("归片项目的客户确认尚未保存，重新同步后才能导出。");
   throw;
  }
  if(plan is not null)
  {
   if(!SameDocument())throw new InvalidOperationException("同步期间暗室工作文件已改变。请打开原工作文件后重新同步，未更改新工作区。");
   CommitStudioSelection(originalTargets,plan);
   ReferenceColorPage.UpdateCustomerSelectionState(fromStudio?selection.Id:null,null);
   if(originalFile is not null)
   {
    try { await ReferenceColorPage.SaveSessionAsync(originalFile); }
    catch (Exception) when(fromStudio && SameDocument())
    {
     ReferenceColorPage.UpdateCustomerSelectionState(selection.Id,"客户确认尚未写入暗室工作文件。请解决保存问题后重新同步。");
     throw;
    }
   }
  }
  await ReloadProjectHistoryAsync();await ContinueProjectAsync(project);CurrentWorkflowStep=2;StatusMessage="客户确认结果已进入对应归片项目；可继续扫描和匹配，原片未修改。";return id;
 }
 private async Task BlockCustomerExportAsync(string reason)
 {
  ReferenceColorPage.UpdateCustomerSelectionState(ReferenceColorPage.ConfirmedCustomerAlbumId,reason);
  if(ReferenceColorPage.SessionPath is {} file)await ReferenceColorPage.SaveSessionAsync(file);
 }

 private static StudioConfirmedVersionBinding VerifyPreparedReceipt(StudioExportReceipt? receipt,Guid? workflowId)
 {
  if(receipt?.SelectionVersion is not {} version)throw new InvalidOperationException("历史送选回执缺少冻结编辑版本，无法验证客户看到的画面。已保留原暗室选择，原相册保持锁定。");
  if(workflowId is not Guid projectId || projectId==Guid.Empty || receipt.SelectionWorkflowProjectId!=projectId || receipt.StudioTargetId is not Guid targetId || targetId==Guid.Empty ||
      receipt.CompletionState!="Completed"||receipt.EditVersionId!=version.Id||receipt.ProcessingVersion!=version.ProcessingVersion||
      receipt.OutputHash is not {Length:64} || !receipt.OutputHash.All(Uri.IsHexDigit))
   throw new InvalidOperationException("送选版本回执与客户画面不匹配，未修改暗室选择。");
  var binding=new StudioConfirmedVersionBinding(projectId,targetId,version);
  binding.ValidateFor(projectId,targetId,receipt.LibraryId,receipt.AssetId,receipt.SourceHash);
  return binding;
 }

 private async Task<string?> ValidateLegacyCustomerSelectionAsync(Guid workflowId)
 {
  var record=(await _projectHistoryService.LoadAllAsync()).SingleOrDefault(p=>p.Id==workflowId);
  // Album creation/confirmation alone is not a handoff. This link is set only when the result reaches the workflow project.
  if(record?.SourceOnlineSelectionProjectId is not Guid albumId)return "此归片项目尚未同步客户选片。请先同步，或使用普通所选照片导出。";
  var snapshot=await OnlineSelectionPage.LoadSelectionProvenanceAsync();
  return CheckLegacyCustomerSelection(workflowId,albumId,snapshot,Path.Combine(AppDataPaths.OnlineSelectionDirectory,"Prepared"));
 }

 internal static string? CheckLegacyCustomerSelection(Guid workflowId,Guid albumId,SelectionWorkspaceSnapshot snapshot,string allPreparedRoot)
 {
  const string unknown="此项目已同步过客户选片，但无法核对历史相册来源。请打开对应相册并重新同步后导出。";
  var album=snapshot.Projects.SingleOrDefault(p=>p.Id==albumId);
  var confirmed=snapshot.FinalResults.SingleOrDefault(r=>r.SelectionProjectId==albumId && r.IsLocked);
  if(album is null || album.WorkflowProjectId is Guid id && id!=workflowId || confirmed is null)return unknown;
  var assets=snapshot.Assets.Where(a=>a.ProjectId==albumId).ToArray();
  if(assets.Length==0 || assets.Any(a=>string.IsNullOrWhiteSpace(a.LocalSourcePath) || !Path.IsPathFullyQualified(a.LocalSourcePath)) ||
     confirmed.Items.Any(i=>i.Selected && (i.SelectionProjectId!=albumId || !assets.Any(a=>a.Id==i.ImageId))))return unknown;
  return assets.Any(a=>IsPreparedSource(a.LocalSourcePath,allPreparedRoot))
   ? "此工作文件尚无客户确认的冻结版本。请打开对应锁定相册，重新同步后再导出；旧送选回执无法验证时不会改用当前主变体。"
   : null;
 }

 private static bool IsPreparedSource(string source,string preparedRoot) =>
  Path.GetFullPath(source).StartsWith(Path.TrimEndingDirectorySeparator(Path.GetFullPath(preparedRoot))+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase);

 internal static void ApplyStudioSelection(IReadOnlyList<ReferenceTargetItem> targets,IEnumerable<SelectionAsset> selected,string preparedRoot,Guid? workflowId=null) =>
  CommitStudioSelection(targets,PlanStudioSelection(targets,selected,preparedRoot,workflowId));

 private static Dictionary<Guid,StudioConfirmedVersionBinding?> PlanStudioSelection(IReadOnlyList<ReferenceTargetItem> targets,IEnumerable<SelectionAsset> selected,string preparedRoot,Guid? workflowId)
 {
  var confirmed=new Dictionary<Guid,StudioConfirmedVersionBinding?>();
  foreach(var asset in selected)
  {
   var source=Path.GetFullPath(asset.LocalSourcePath);
   var candidates=targets.Where(t=>string.Equals(Path.GetFileNameWithoutExtension(t.Path),Path.GetFileNameWithoutExtension(asset.OriginalFileName),StringComparison.OrdinalIgnoreCase));
   StudioConfirmedVersionBinding? binding=null;
   if(IsPreparedSource(source,preparedRoot))
   {
    if(!File.Exists(source+".kitao-export.json"))throw new InvalidOperationException("找不到送选版本回执，无法验证客户看到的画面。已保留原暗室选择，原相册保持锁定。");
    StudioExportReceipt? receipt;
    try{receipt=JsonSerializer.Deserialize<StudioExportReceipt>(File.ReadAllText(source+".kitao-export.json"));}
    catch(JsonException error){throw new InvalidOperationException("选片来源回执不可读，已保留暗室选择。",error);}
    binding=VerifyPreparedReceipt(receipt,workflowId);
    if(!File.Exists(source))throw new InvalidOperationException("送选画面缺失，未修改暗室选择。");
    using var input=File.OpenRead(source);
    if(!string.Equals(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(input)),receipt!.OutputHash,StringComparison.OrdinalIgnoreCase))throw new InvalidOperationException("送选画面与冻结回执不一致，未修改暗室选择。");
    var targetId=binding.StudioTargetId;
    candidates=targets.Where(t=>t.Id==targetId);
   }
   else candidates=candidates.Where(t=>string.Equals(Path.GetFullPath(t.Path),source,StringComparison.OrdinalIgnoreCase));
   var matches=candidates.ToArray();
   if(matches.Length!=1)throw new InvalidOperationException("无法唯一对应客户确认的照片，已保留暗室选择；请核对来源。");
   var target=matches[0];
   binding?.ValidateFor(workflowId,target.Id,target.LibraryId,target.AssetId,target.SourceHash);
   if(!confirmed.TryAdd(target.Id,binding))throw new InvalidOperationException("多条客户确认记录指向同一张暗室照片，未修改暗室选择。");
  }
  return confirmed;
 }

 private static void CommitStudioSelection(IReadOnlyList<ReferenceTargetItem> targets,IReadOnlyDictionary<Guid,StudioConfirmedVersionBinding?> confirmed)
 {
  foreach(var target in targets)
  {
   confirmed.TryGetValue(target.Id,out var binding);
   target.ConfirmedCustomerVersion=binding;
  }
 }
}
