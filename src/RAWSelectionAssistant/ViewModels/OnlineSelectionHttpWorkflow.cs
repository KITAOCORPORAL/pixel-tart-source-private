using RAWSelectionAssistant.Utilities;
using System.Windows;
using System.Windows.Input;
using RAWSelectionAssistant.Core.Models;
using RAWSelectionAssistant.Core.Services.OnlineSelection;
using RAWSelectionAssistant.Core.Utilities;
namespace RAWSelectionAssistant.ViewModels;
public sealed partial class OnlineSelectionProjectViewModel
{
 public ICommand ReopenCustomerSelectionCommand{get;private set;}=null!;
 public ICommand UploadProxiesCommand{get;private set;}=null!;public ICommand RefreshCustomerResultsCommand{get;private set;}=null!;public ICommand CopyPublishedLinkCommand{get;private set;}=null!;public ICommand UnpublishCommand{get;private set;}=null!;
 public Func<SelectionProject,SelectionFinalResult,IReadOnlyList<SelectionAsset>,string,Task<Guid>>? WorkflowHandoff{get;set;}
 public int CloudConfirmedCount=>Assets.Count(a=>a.Status==SelectionAssetStatus.Ready&&!string.IsNullOrWhiteSpace(a.CloudAssetId));
 public bool CanEditLocalSelection=>_provider is not IHttpOnlineSelectionWorkflow;
 public string ConfirmationReceiptText=>FinalResult is {IsLocked:true} result?$"服务器确认回执：v{result.SelectionVersion} / r{result.Revision} · {result.ConfirmedAtUtc:yyyy-MM-dd HH:mm:ss zzz}":"尚未收到有效的服务器确认回执。";
 public string UploadSummary=>$"本地代理 {Assets.Count(a=>!string.IsNullOrWhiteSpace(a.ProxyJpegPath))} 张 · 服务确认 {CloudConfirmedCount} 张";
 public string? PublishedLink=>(_provider as IHttpOnlineSelectionWorkflow)?.PublishedLink(Project?.Id??Guid.Empty);
 private void InitializeHttpCommands(){ReopenCustomerSelectionCommand=new AsyncRelayCommand(_=>ReopenCustomerSelectionAsync(),_=>!IsBusy&&FinalResult?.IsLocked==true&&_provider is RAWSelectionAssistant.Services.OnlineSelection.HttpOnlineSelectionProvider);UploadProxiesCommand=new AsyncRelayCommand(_=>UploadProxiesAsync(),_=>!IsBusy&&IsProjectOpen&&FinalResult?.IsLocked!=true&&_provider is IHttpOnlineSelectionWorkflow);RefreshCustomerResultsCommand=new AsyncRelayCommand(_=>RefreshCustomerResultsAsync(),_=>!IsBusy&&IsProjectOpen&&_provider is IHttpOnlineSelectionWorkflow);CopyPublishedLinkCommand=new RelayCommand(_=>{if(PublishedLink is not string link){StatusText="没有有效的服务签发链接。";return;}try{Clipboard.SetText(link);StatusText="服务签发的受保护链接已复制。";}catch(System.Runtime.InteropServices.ExternalException){StatusText="复制未完成，请重试。";}},_=>!IsBusy&&PublishedLink is not null);UnpublishCommand=new AsyncRelayCommand(_=>UnpublishHttpAsync(),_=>!IsBusy&&IsProjectOpen&&_provider is IHttpOnlineSelectionWorkflow&&PublishedLink is not null);}
 private void RefreshHttpCommandStates(){(ReopenCustomerSelectionCommand as AsyncRelayCommand)?.RaiseCanExecuteChanged();OnPropertyChanged(nameof(ConfirmationReceiptText));OnPropertyChanged(nameof(UploadSummary));OnPropertyChanged(nameof(CloudConfirmedCount));OnPropertyChanged(nameof(PublishedLink));(UploadProxiesCommand as AsyncRelayCommand)?.RaiseCanExecuteChanged();(RefreshCustomerResultsCommand as AsyncRelayCommand)?.RaiseCanExecuteChanged();(CopyPublishedLinkCommand as RelayCommand)?.RaiseCanExecuteChanged();(UnpublishCommand as AsyncRelayCommand)?.RaiseCanExecuteChanged();}
 public async Task<bool> EnsureRemoteProjectAsync(CancellationToken ct=default){if(Project is null||_provider is not IHttpOnlineSelectionWorkflow)return false;await SaveAsync(ct);var local=Project;var result=await _provider.CreateProjectAsync(local,ct);if(Project?.Id!=local.Id)return false;if(!result.Success||result.Value is null){StatusText=result.Message;await SaveAsync(ct);return false;}if(result.Value.Id!=local.Id){StatusText="远端项目身份不匹配，未替换本地项目。";return false;}Project=result.Value with{LocalSourceDirectory=local.LocalSourceDirectory,WorkflowProjectId=local.WorkflowProjectId};await SaveAsync(ct);return true;}
 public async Task UploadProxiesAsync(CancellationToken ct=default)
 {
  if(Project is null||Rule is null||_provider is not IHttpOnlineSelectionWorkflow)return;IsBusy=true;
  try{if(!await EnsureRemoteProjectAsync(ct))return;var project=Project;var rule=Rule;var final=FinalResult;var originalAssets=Assets.Select(x=>x.ToModel()).ToArray();var queue=new SelectionUploadQueue(_provider);foreach(var asset in originalAssets.Where(a=>!string.IsNullOrWhiteSpace(a.ProxyJpegPath)&&string.IsNullOrWhiteSpace(a.CloudAssetId)))queue.Enqueue(asset);await queue.RunAsync(ct);var results=queue.Items.ToDictionary(x=>x.AssetId,x=>x.Asset);var snapshot=originalAssets.Select(x=>results.GetValueOrDefault(x.Id,x)).ToArray();await MergeAndSaveAsync(project,rule,snapshot,final,ct);if(Project?.Id!=project.Id)return;foreach(var item in Assets)if(results.TryGetValue(item.Id,out var updated))item.Apply(updated);StatusText=queue.Items.Any(x=>x.State==SelectionAssetStatus.Failed)?"上传未全部确认，可用同一素材身份重试上传。":"服务已确认上传，可按当前规则发布。";RaiseSummaries();}
  finally{IsBusy=false;}
 }
 public async Task RefreshCustomerResultsAsync(CancellationToken ct = default)
 {
     var album = Project;
     var rule = Rule;
     var previous = FinalResult;
     if (album is null || rule is null || _provider is not IHttpOnlineSelectionWorkflow http) return;
     bool IsCurrent() => ReferenceEquals(Project, album) && ReferenceEquals(FinalResult, previous);
     IsBusy = true;
     try
     {
         // Only the concrete HTTP adapter needs to refresh its persisted version cursor.
         // The base workflow contract also permits result-only providers; do not make
         // unrelated metadata availability a prerequisite for validating their receipt.
         if (_provider is RAWSelectionAssistant.Services.OnlineSelection.HttpOnlineSelectionProvider)
         {
             var state = await _provider.GetProjectAsync(album.Id, ct);
             if (!IsCurrent()) return;
             if (!state.Success || state.Value?.Id != album.Id) { StatusText = state.Message; return; }
         }
         var result = await _provider.GetFinalSelectionAsync(album.Id, ct);
         if (!IsCurrent()) return;
         if (!result.Success || result.Value is null) { StatusText = result.Message; return; }
         var value = result.Value;
         if (value.SelectionProjectId != album.Id || value.ConfirmedAtUtc == default || !value.IsLocked ||
             value.SelectionVersion != http.ExpectedSelectionVersion(album.Id) || value.Revision < (previous?.Revision ?? 0) ||
             !TryBindLocalNames(album.Id, value.Items, out var bound))
         {
             StatusText = "客户结果项目、素材或版本无效，未保存。";
             return;
         }
         var confirmed = album with { Status = SelectionProjectStatus.ClientConfirmed };
         value = value with { Items = bound };
         await MergeAndSaveAsync(confirmed, rule, Assets.Select(a => a.ToModel()).ToArray(), value, ct);
         if (!IsCurrent()) return;
         Project = confirmed;
         ApplyFinalResult(value);
         StatusText = $"客户已确认 {value.Items.Count(x => x.Selected)} 张，结果已校验并保存，可同步归片。";
     }
     catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException)
     {
         if (IsCurrent()) StatusText = "客户结果读取或保存失败，未替换当前选择，请重试。";
     }
     finally { IsBusy = false; }
 }

 public async Task ReopenCustomerSelectionAsync(CancellationToken ct=default)
 {
  var album=Project;var previous=FinalResult;
  if(album is null||previous is not {IsLocked:true}||_provider is not RAWSelectionAssistant.Services.OnlineSelection.HttpOnlineSelectionProvider provider)return;
  IsBusy=true;
  try{
   var result=await provider.ReopenCustomerSelectionAsync(album.Id,previous.SelectionVersion,previous.Revision,ct);
   if(Project?.Id!=album.Id||!ReferenceEquals(FinalResult,previous))return;
   if(!result.Success){StatusText=result.Message;return;}
   // Save the old immutable receipt before clearing only the active view. Existing RAW copies stay intact.
   await SaveAsync(ct);
   var gate=GetStoreWriteGate(_store);await gate.WaitAsync(ct);
   try{var snapshot=await _store.LoadAsync(ct);await _store.SaveAsync(snapshot with{
     Projects=snapshot.Projects.Select(p=>p.Id==album.Id?p with{Status=SelectionProjectStatus.Published}:p).ToArray(),
     FinalResults=snapshot.FinalResults.Where(r=>r.SelectionProjectId!=album.Id).ToArray()},ct);}
   finally{gate.Release();}
   Project=album with{Status=SelectionProjectStatus.Published};FinalResult=null;StatusText="已授权客户重新提交；上次确认及归片结果保留。请让客户刷新原链接。";
  }finally{IsBusy=false;}
 }

 private bool TryBindLocalNames(Guid albumId, IReadOnlyList<SelectionFinalItem> items, out SelectionFinalItem[] bound)
 {
     bound = [];
     if (items is null || items.Count != Assets.Count) return false;
     var remaining = new Dictionary<Guid, string>(Assets.Count);
     foreach (var asset in Assets)
         if (asset.ProjectId != albumId || asset.Id == Guid.Empty || !remaining.TryAdd(asset.Id, asset.OriginalFileName))
             return false;

     // Consume each local ID exactly once. The server may reorder photos or use different names.
     bound = new SelectionFinalItem[items.Count];
     for (var i = 0; i < items.Count; i++)
     {
         var item = items[i];
         if (item is null || item.SelectionProjectId != albumId || !remaining.Remove(item.ImageId, out var localName))
             return false;
         bound[i] = item with { OriginalFileName = localName };
     }
     return true;
 }
 private async Task UnpublishHttpAsync(){if(Project is null)return;IsBusy=true;try{var id=Project.Id;var r=await _provider.UnpublishAsync(id);if(Project?.Id!=id)return;if(r.Success){Project=Project with{Status=SelectionProjectStatus.Closed};await SaveAsync();}StatusText=r.Success?"发布已撤销，客户链接立即失效。":r.Message;}finally{IsBusy=false;}}
}
