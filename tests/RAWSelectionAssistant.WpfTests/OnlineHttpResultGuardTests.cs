using System.IO;
using RAWSelectionAssistant.Core.Models;
using RAWSelectionAssistant.Core.Services.OnlineSelection;
using RAWSelectionAssistant.Core.Services;
using RAWSelectionAssistant.Core.Utilities;
using RAWSelectionAssistant.ViewModels;
using static RAWSelectionAssistant.WpfTests.RuntimeCorrectionWpfTests;
namespace RAWSelectionAssistant.WpfTests;
[TestClass][DoNotParallelize]
public sealed class OnlineHttpResultGuardTests
{
 [TestMethod][DataRow("project")][DataRow("asset")][DataRow("version")][DataRow("revision")][DataRow("lock")][DataRow("time")]
 public Task InvalidRemoteResultDoesNotReplaceSavedConfirmation(string bad)=>RunSta(async()=>
 {
  var project=SelectionProjectFactory.CreateDraft("guard","synthetic",1);var asset=new SelectionAsset(Guid.NewGuid(),project.Id,"synthetic.jpg","",null,SelectionAssetStatus.Ready,0,false,DateTimeOffset.UtcNow,DateTimeOffset.UtcNow,CloudAssetId:"confirmed");var rule=SelectionRule.Default(project.Id,1);var good=new SelectionFinalItem(project.Id,asset.Id,asset.OriginalFileName,true,false,null,false);var previous=new SelectionFinalResult(project.Id,DateTimeOffset.UtcNow,[good]){SelectionVersion=1,Revision=8,IsLocked=true};
  var malformed=previous with{Revision=9};if(bad=="project")malformed=malformed with{SelectionProjectId=Guid.NewGuid()};if(bad=="asset")malformed=malformed with{Items=[good with{ImageId=Guid.NewGuid()}]};if(bad=="version")malformed=malformed with{SelectionVersion=2};if(bad=="revision")malformed=malformed with{Revision=7};if(bad=="lock")malformed=malformed with{IsLocked=false};if(bad=="time")malformed=malformed with{ConfirmedAtUtc=default};
  var store=new InMemorySelectionWorkspaceStore(new([project],[asset],[rule],[previous]));var page=new OnlineSelectionProjectViewModel(new GuardOnlyProvider(malformed),store,new SelectionResultSyncService(new FileNameNormalizer()));await page.OpenProjectAsync(project,rule,[asset],previous);await page.RefreshCustomerResultsAsync();Assert.AreSame(previous,page.FinalResult);Assert.AreEqual(8L,(await store.LoadAsync()).FinalResults.Single().Revision);Assert.IsTrue(page.StatusText.Contains("无效"));
 });
 [TestMethod]public Task ValidConfirmedKnownIdsPersistAfterValidation()=>RunSta(async()=>
 {
  var p=SelectionProjectFactory.CreateDraft("guard","synthetic",1);var a=new SelectionAsset(Guid.NewGuid(),p.Id,"local-name.jpg","",null,SelectionAssetStatus.Ready,0,false,DateTimeOffset.UtcNow,DateTimeOffset.UtcNow,CloudAssetId:"confirmed");var r=SelectionRule.Default(p.Id,1);var remote=new SelectionFinalResult(p.Id,DateTimeOffset.UtcNow,[new(p.Id,a.Id,"remote-name-not-used-for-matching",true,false,null,false)]){SelectionVersion=1,Revision=9,IsLocked=true};var store=new InMemorySelectionWorkspaceStore(new([p],[a],[r],[]));var page=new OnlineSelectionProjectViewModel(new GuardOnlyProvider(remote),store,new SelectionResultSyncService(new FileNameNormalizer()));await page.OpenProjectAsync(p,r,[a]);await page.RefreshCustomerResultsAsync();var saved=(await store.LoadAsync()).FinalResults.Single();Assert.AreEqual(9L,saved.Revision);Assert.AreEqual("local-name.jpg",saved.Items.Single().OriginalFileName);Assert.AreEqual(1,page.SelectedCount);
 });
 [TestMethod]
 public Task AmbiguousLocalIdentityCannotReplaceLockedReceipt() => RunSta(async () =>
 {
     var project = SelectionProjectFactory.CreateDraft("guard", "synthetic", 1);
     var time = DateTimeOffset.UtcNow;
     var asset = new SelectionAsset(Guid.NewGuid(), project.Id, "FRAME.JPG", "", null, SelectionAssetStatus.Ready, 0, false, time, time);
     var item = new SelectionFinalItem(project.Id, asset.Id, asset.OriginalFileName, true, false, null, false);
     var original = new SelectionFinalResult(project.Id, time, [item]) { Revision = 8, IsLocked = true };
     var remote = original with { Revision = 9 };
     var rule = SelectionRule.Default(project.Id, 1);
     var store = new InMemorySelectionWorkspaceStore(new([project], [asset], [rule], [original]));
     var page = new OnlineSelectionProjectViewModel(new GuardOnlyProvider(remote), store, new SelectionResultSyncService(new FileNameNormalizer()));
     await page.OpenProjectAsync(project, rule, [asset, asset with { OriginalFileName = "OTHER.JPG" }], original);
     await page.RefreshCustomerResultsAsync();
     Assert.AreSame(original, page.FinalResult);
     Assert.AreSame(original, (await store.LoadAsync()).FinalResults.Single());
     Assert.IsFalse(page.IsBusy);
     StringAssert.Contains(page.StatusText, "无效");
 });

 [TestMethod]
 public Task ReverseOrderSameNameAndDuplicateRemoteItemsKeepTheirIdentity() => RunSta(async () =>
 {
     var project = SelectionProjectFactory.CreateDraft("guard", "synthetic", 1);
     var time = DateTimeOffset.UtcNow;
     var first = new SelectionAsset(Guid.NewGuid(), project.Id, "FRAME.JPG", "", null, SelectionAssetStatus.Ready, 0, false, time, time);
     var other = first with { Id = Guid.NewGuid() };
     var item = new SelectionFinalItem(project.Id, first.Id, "remote", false, true, "A", false);
     var chosen = item with { ImageId = other.Id, Selected = true, Favorite = false, CustomerNote = "B" };
     var good = new SelectionFinalResult(project.Id, time, [chosen,item]) { Revision = 9, IsLocked = true };
     var store = new InMemorySelectionWorkspaceStore();
     var page = new OnlineSelectionProjectViewModel(new GuardOnlyProvider(good), store, new SelectionResultSyncService(new FileNameNormalizer()));
     await page.OpenProjectAsync(project, assets: [first,other]);
     await page.RefreshCustomerResultsAsync();
     var saved = (await store.LoadAsync()).FinalResults.Single();
     Assert.AreEqual(other.Id, saved.Items[0].ImageId);
     Assert.IsTrue(saved.Items.All(i => i.OriginalFileName == first.OriginalFileName));
     Assert.IsTrue(page.Assets[0].IsFavorite);
     Assert.IsFalse(page.Assets[0].IsSelected);
     Assert.AreEqual("A", page.Assets[0].CustomerNote);
     Assert.IsTrue(page.Assets[1].IsSelected);
     Assert.AreEqual("B", page.Assets[1].CustomerNote);
     var invalid = good with { Items = [item,item], Revision = 10 };
     var reloaded = new OnlineSelectionProjectViewModel(new GuardOnlyProvider(invalid), store, new SelectionResultSyncService(new FileNameNormalizer()));
     await reloaded.OpenProjectAsync(project, assets: [first,other], finalResult: saved);
     await reloaded.RefreshCustomerResultsAsync();
     Assert.AreSame(saved, (await store.LoadAsync()).FinalResults.Single());
     Assert.AreSame(saved, reloaded.FinalResult);
 });

 [TestMethod]
 public Task FailedWriteDoesNotPublishUnpersistedResultAndSamePageCanRetry() => RunSta(async () =>
 {
     var time = DateTimeOffset.UtcNow;
     var project = SelectionProjectFactory.CreateDraft("guard", "synthetic", 1);
     var photo = new SelectionAsset(Guid.NewGuid(), project.Id, "FRAME.JPG", "", null, SelectionAssetStatus.Ready, 0, false, time, time);
     var previous = new SelectionFinalResult(project.Id, time, [new(project.Id, photo.Id, "FRAME.JPG", false, false, null, false)]) { IsLocked = true, Revision = 8 };
     var remote = previous with { Revision = 9, Items = [previous.Items.Single() with { Selected = true }] };
     var rule = SelectionRule.Default(project.Id, 1);
     var root = Directory.CreateTempSubdirectory("selection-write-");
     try
     {
         var store = new JsonSelectionWorkspaceStore(Path.Combine(root.FullName, "albums.json"));
         await store.SaveAsync(new([project], [photo], [rule], [previous]));
         var page = new OnlineSelectionProjectViewModel(new GuardOnlyProvider(remote), store, new SelectionResultSyncService(new FileNameNormalizer()));
         await page.OpenProjectAsync(project, rule, [photo], previous);
         using (File.Open(store.FilePath, FileMode.Open, FileAccess.Read, FileShare.Read))
         {
             await page.RefreshCustomerResultsAsync();
             StringAssert.Contains(page.StatusText, "失败");
             Assert.AreSame(previous, page.FinalResult);
             Assert.AreEqual(0, page.SelectedCount);
             Assert.AreEqual(8L, (await store.LoadAsync()).FinalResults.Single().Revision);
             Assert.HasCount(1, root.GetFiles());
         }
         await page.RefreshCustomerResultsAsync();
         Assert.AreEqual(9L, (await store.LoadAsync()).FinalResults.Single().Revision);
         Assert.AreEqual(1, page.SelectedCount);
     }
     finally { root.Delete(recursive: true); }
 });

 [TestMethod]
 public Task ReceiptOnlyWorkflowDoesNotRequireIndependentMetadataSupport() => RunSta(async () =>
 {
     var project=SelectionProjectFactory.CreateDraft("result-only", "synthetic", 1);
     var now=DateTimeOffset.UtcNow;var asset=new SelectionAsset(Guid.NewGuid(),project.Id,"same.jpg","",null,SelectionAssetStatus.Ready,0,false,now,now);
     var receipt=new SelectionFinalResult(project.Id,now,[new(project.Id,asset.Id,"remote.jpg",true,false,"note",false)]){Revision=4,IsLocked=true};
     var provider=new GuardOnlyProvider(receipt);var metadata=await provider.GetProjectAsync(project.Id);Assert.IsFalse(metadata.Success);
     var store=new InMemorySelectionWorkspaceStore();var page=new OnlineSelectionProjectViewModel(provider,store,new SelectionResultSyncService(new FileNameNormalizer()));
     await page.OpenProjectAsync(project,assets:[asset]);await page.RefreshCustomerResultsAsync();
     Assert.AreEqual(4L,page.FinalResult!.Revision);Assert.AreEqual("same.jpg",page.FinalResult.Items.Single().OriginalFileName);Assert.AreEqual("note",page.Assets.Single().CustomerNote);
     Assert.AreEqual(4L,(await store.LoadAsync()).FinalResults.Single().Revision);
 });

 // This fake is only for malformed-response guards; real HTTP acceptance uses the running service separately.
 private sealed class GuardOnlyProvider(SelectionFinalResult result):IHttpOnlineSelectionWorkflow
 {
  private readonly NoneOnlineSelectionProvider none=new();public OnlineSelectionProviderKind Kind=>OnlineSelectionProviderKind.LocalDev;public bool IsConfigured=>true;public string DisplayName=>"guard unit fake";public string? PublishedLink(Guid id)=>null;public int? ExpectedSelectionVersion(Guid id)=>1;
  public Task<OnlineSelectionProviderResult<SelectionFinalResult>> GetFinalSelectionAsync(Guid id,CancellationToken ct=default)=>Task.FromResult(OnlineSelectionProviderResult<SelectionFinalResult>.Completed(result));
  public Task<OnlineSelectionProviderResult<SelectionProject>> CreateProjectAsync(SelectionProject p,CancellationToken ct=default)=>none.CreateProjectAsync(p,ct);public Task<OnlineSelectionProviderResult<SelectionProject>> UpdateProjectAsync(SelectionProject p,CancellationToken ct=default)=>none.UpdateProjectAsync(p,ct);public Task<OnlineSelectionProviderResult<SelectionProject>> GetProjectAsync(Guid id,CancellationToken ct=default)=>none.GetProjectAsync(id,ct);
  public Task<OnlineSelectionProviderResult<SelectionAsset>> UploadAssetAsync(Guid id,SelectionAsset a,Stream s,IProgress<SelectionUploadProgress>? progress=null,CancellationToken ct=default)=>none.UploadAssetAsync(id,a,s,progress,ct);public Task<OnlineSelectionProviderResult<SelectionPublish>> PublishProjectAsync(Guid id,SelectionPublish p,CancellationToken ct=default)=>none.PublishProjectAsync(id,p,ct);public Task<OnlineSelectionProviderResult<SelectionPublish>> PublishWithRuleAsync(Guid id,SelectionPublish p,SelectionRule r,CancellationToken ct=default)=>none.PublishProjectAsync(id,p,ct);public Task<OnlineSelectionProviderResult<SelectionProgress>> GetSelectionProgressAsync(Guid id,CancellationToken ct=default)=>none.GetSelectionProgressAsync(id,ct);public Task<OnlineSelectionProviderResult<bool>> UnpublishAsync(Guid id,CancellationToken ct=default)=>none.UnpublishAsync(id,ct);public Task<OnlineSelectionProviderResult<bool>> DeleteCloudAssetAsync(Guid id,Guid a,CancellationToken ct=default)=>none.DeleteCloudAssetAsync(id,a,ct);
 }
}
