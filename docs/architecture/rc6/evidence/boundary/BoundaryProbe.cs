using System.Security.Cryptography;
using System.Text.Json;
using RAWSelectionAssistant.Core.Models;
using RAWSelectionAssistant.Core.Services.OnlineSelection;
using RAWSelectionAssistant.Core.Services.Projects;
using RAWSelectionAssistant.Core.Services.RawToJpeg;
using RAWSelectionAssistant.Core.Services.Export;

if(args.Length!=2)return 2;
var sourceCase=Path.GetFullPath(args[0]);var probe=Path.GetFullPath(args[1]);
if(Directory.Exists(probe))throw new IOException("Use a new isolated boundary probe directory");
Directory.CreateDirectory(probe);
var sourceWorkspace=Path.Combine(sourceCase,"runtime","OnlineSelection","workspace.json");
var sourceSession=Path.Combine(sourceCase,"project.ptstudio.json");
string Hash(string p)=>Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(p)));
var originals=new[]{sourceWorkspace,sourceSession,Path.Combine(sourceCase,"sources","A","FRAME.ARW"),Path.Combine(sourceCase,"sources","B","FRAME.ARW")}.ToDictionary(p=>p,Hash);
var workspace=JsonSerializer.Deserialize<SelectionWorkspaceSnapshot>(File.ReadAllText(sourceWorkspace))!;
var album=workspace.Projects.Single();var result=workspace.FinalResults.Single();
var selected=result.Items.Single(i=>i.Selected);var oldAsset=workspace.Assets.Single(a=>a.Id==selected.ImageId);
var originalB=Path.Combine(sourceCase,"sources","B","FRAME.ARW");
var originalA=Path.Combine(sourceCase,"sources","A","FRAME.ARW");
var copiedRaw=Path.Combine(probe,"FRAME.ARW");File.Copy(originalB,copiedRaw,false);
var prepared=Path.Combine(probe,"FRAME.tif");File.Copy(oldAsset.LocalSourcePath,prepared,false);
var receipt=JsonSerializer.Deserialize<StudioExportReceipt>(File.ReadAllText(oldAsset.LocalSourcePath+".kitao-export.json"))!;
receipt=receipt with{SelectionOriginalSourcePath=copiedRaw};
await File.WriteAllTextAsync(prepared+".kitao-export.json",JsonSerializer.Serialize(receipt));
var asset=oldAsset with{LocalSourcePath=prepared,RawSource=null};
asset=asset with{RawSource=await SelectionRawIdentityResolver.ReadIdentityAsync(album,asset)};
var assets=workspace.Assets.Select(a=>a.Id==asset.Id?asset:a).ToArray();
void Require(bool ok,string message){if(!ok)throw new InvalidDataException(message);}
async Task<SelectionRawMatch> Resolve(params string[] paths)=>(await SelectionRawIdentityResolver.ResolveAsync(album,result,assets,paths)).Single(m=>m.Selection.Selected);
Require((await Resolve(copiedRaw)).Status==SelectionRawMatchStatus.Matched,"Initial isolated original not matched");
File.Copy(originalA,copiedRaw,true);
Require((await Resolve(copiedRaw)).Status==SelectionRawMatchStatus.NotFound,"Replaced path associated different bytes");
var replacementRejected=false;try{await SelectionRawIdentityResolver.LocateAsync(album,asset,copiedRaw);}catch(InvalidDataException){replacementRejected=true;}
Require(replacementRejected,"Replacement location accepted");
File.Copy(originalB,copiedRaw,true);var renamed=Path.Combine(probe,"RENAMED.ARW");File.Move(copiedRaw,renamed,false);
Require((await Resolve(renamed)).Status==SelectionRawMatchStatus.Matched,"Renamed content not resolved");
var offline=Path.Combine(probe,"offline.bin");File.Move(renamed,offline,false);
Require((await Resolve(renamed)).Status==SelectionRawMatchStatus.NotFound,"Offline original matched");
File.Move(offline,renamed,false);
Require((await Resolve(renamed)).Status==SelectionRawMatchStatus.Matched,"Restored original not matched");
var session=await ColorStudioSessionStore.LoadAsync(sourceSession);
var target=session.Targets.Single(t=>t.ConfirmedCustomerVersion is not null);
var frozen=target.ConfirmedCustomerVersion!;var frozenJson=JsonSerializer.Serialize(frozen);
// Remove the ordinary catalog entry that was frozen for the customer, while retaining the later active main.
var remaining=target.EditVersions!.Where(v=>v.Id!=frozen.Version.Id).ToArray();
Require(remaining.Any(v=>v.Id==target.ActiveEditVersionId),"Current photographer version unexpectedly is the frozen version");
var changed=target with{Path=renamed,EditVersions=remaining};
var document=session with{Targets=session.Targets.Select(t=>t.Id==target.Id?changed:t).ToArray()};
var copySession=Path.Combine(probe,"deleted-ordinary-variant.ptstudio.json");
await ColorStudioSessionStore.SaveAsync(copySession,document);
var reopened=await ColorStudioSessionStore.LoadAsync(copySession);
var after=reopened.Targets.Single(t=>t.Id==target.Id);
Require(after.EditVersions!.All(v=>v.Id!=frozen.Version.Id)&&JsonSerializer.Serialize(after.ConfirmedCustomerVersion)==frozenJson,
    "Removing ordinary variant changed confirmed snapshot");
Require(after.ActiveEditVersionId==target.ActiveEditVersionId&&after.Selected==target.Selected,"Photographer version/selection changed");
Require(originals.All(pair=>Hash(pair.Key)==pair.Value),"Locked original workflow artifacts changed");
var oldWorkspace=JsonSerializer.Deserialize<SelectionWorkspaceSnapshot>(File.ReadAllText(sourceWorkspace))!;
SelectionWorkspaceSnapshot WithoutCopies()=>JsonSerializer.Deserialize<SelectionWorkspaceSnapshot>(
    JsonSerializer.Serialize(new{oldWorkspace.Projects,oldWorkspace.Assets,oldWorkspace.Rules,oldWorkspace.FinalResults}))!;
var old=WithoutCopies();Require(old.RawCopies.Count==0,"Legacy workspace invented RAW copy records");
var oldRow=new PhotoProjectRecord{Id=album.WorkflowProjectId!.Value,Name="历史只读核对",SourceOnlineSelectionProjectId=album.Id};
SelectionRawCopyReceipt.DescribeHistory([oldRow],old);
Require(oldRow.CustomerDelivery=="已选 1 · 无复制记录","Legacy project incorrectly claims completed RAW copy");
var liveRow=new PhotoProjectRecord{Id=oldRow.Id,Name=oldRow.Name,SourceOnlineSelectionProjectId=album.Id};
SelectionRawCopyReceipt.DescribeHistory([liveRow],oldWorkspace);
Require(liveRow.CustomerDelivery=="已选 1 · RAW 已复制 1","Recorded copy missing from current history calculation");
// Re-export the retained confirmed snapshot after deleting the ordinary variant, from the isolated renamed RAW.
// A continuous intake keeps the original watch filename through customer delivery.
var control=Path.Combine(sourceCase,"approved-control",File.Exists(Path.Combine(sourceCase,"rc6-intake.ptstudio.json")) &&
    Path.GetFileName(target.Path).Equals("SHOT_B.ARW",StringComparison.OrdinalIgnoreCase) ? "SHOT_B_仿色.tif" : "FRAME_仿色.tif");
var controlHash=Hash(control);
var version=after.ConfirmedCustomerVersion!.Version;after.ConfirmedCustomerVersion.ValidateFor(reopened.WorkflowProjectId,after.Id,after.LibraryId,after.AssetId,after.SourceHash);
Require(version.RawDefinition is null&&version.Engine==ColorStudioMatchEngine.Stable,"Boundary probe only claims existing stable legacy RAW snapshot");
using var controlStream=File.OpenRead(control);var controlInfo=TiffStreamValidator.Validate(controlStream);
var pipeline=new RawMatchTiff16ProductPipeline(new LibRawDecoder());var master=await pipeline.DecodeFrozenMasterAsync(renamed);using var masterPixels=master.Image;
Require(master.SourceSha256.Equals(version.SourceHash,StringComparison.OrdinalIgnoreCase),"Isolated RAW differs from frozen version");
var confirmedOutput=Path.Combine(probe,"confirmed-after-variant-delete.tif");await pipeline.ExportAsync(master,confirmedOutput,version.Look,version.Stack,film:version.Film,outputIcc:controlInfo.IccProfile);
var matchedAfterDeletion=await CompareTiff(control,confirmedOutput);Require(matchedAfterDeletion,"Deleted ordinary variant changed confirmed TIFF pixels or metadata");
// A different photographer main still produces different pixels, without mutating the customer snapshot.
var main=after.EditVersions!.Single(v=>v.Id==after.ActiveEditVersionId);var mainOutput=Path.Combine(probe,"photographer-current-main.tif");await pipeline.ExportAsync(master,mainOutput,main.Look,main.Stack,film:main.Film,outputIcc:controlInfo.IccProfile);
using(var mainStream=File.OpenRead(mainOutput)){var mainInfo=TiffStreamValidator.Validate(mainStream);Require(mainInfo.PixelSha256!=controlInfo.PixelSha256,"Current photographer main unexpectedly equals the confirmed picture");}
var offlinePath=Path.Combine(probe,"offline-again.bin");File.Move(renamed,offlinePath,false);bool offlineExportRejected=false;try{await pipeline.ExportAsync(master,Path.Combine(probe,"must-not-exist-offline.tif"),version.Look,version.Stack,film:version.Film);}catch(FileNotFoundException){offlineExportRejected=true;}
Require(offlineExportRejected&&!File.Exists(Path.Combine(probe,"must-not-exist-offline.tif")),"Frozen master exported without available original identity");File.Move(offlinePath,renamed,false);
var restoredOutput=Path.Combine(probe,"confirmed-after-offline-restore.tif");await pipeline.ExportAsync(master,restoredOutput,version.Look,version.Stack,film:version.Film,outputIcc:controlInfo.IccProfile);Require(await CompareTiff(control,restoredOutput),"Offline restore changed confirmed output");
File.Copy(originalA,renamed,true);bool replacedExportRejected=false;try{await pipeline.ExportAsync(master,Path.Combine(probe,"must-not-exist-replaced.tif"),version.Look,version.Stack,film:version.Film);}catch(IOException){replacedExportRejected=true;}Require(replacedExportRejected&&!File.Exists(Path.Combine(probe,"must-not-exist-replaced.tif")),"Frozen master ignored replaced original");File.Copy(originalB,renamed,true);
Require(originals.All(pair=>Hash(pair.Key)==pair.Value)&&Hash(control)==controlHash,"Original workflow artifacts or control changed");
async Task<bool> CompareTiff(string expected,string actual)
{
    await using var a=File.OpenRead(expected);await using var b=File.OpenRead(actual);var aa=TiffStreamValidator.Validate(a);var bb=TiffStreamValidator.Validate(b);
    if(aa.Width!=bb.Width||aa.Height!=bb.Height||aa.BitsPerSample!=16||bb.BitsPerSample!=16||aa.Orientation!=bb.Orientation||!aa.IccProfile.AsSpan().SequenceEqual(bb.IccProfile))return false;
    b.Position=b.Length-bb.PixelBytes;var row=new byte[aa.Width*6];bool equal=true;TiffStreamValidator.Validate(a,inspectRow:(_,bytes)=>{b.ReadExactly(row);equal&=bytes.Span.SequenceEqual(row);});return equal&&aa.PixelSha256==bb.PixelSha256;
}
using var confirmedFile=File.OpenRead(confirmedOutput);var confirmedInfo=TiffStreamValidator.Validate(confirmedFile);
var report=new{status="PASS",scope="Packaged Core API on real-source isolated copies; no ordinary Windows UI for boundary scenarios",
    workflowProjectId=album.WorkflowProjectId,coreSha256=Hash(typeof(SelectionRawIdentityResolver).Assembly.Location),
    checks=new{samePathReplacementRejected=true,renameResolvedByContent=true,offlineNotFound=true,onlineRestoredMatched=true,
        frozenOrdinaryVariantRemovedFromIndependentSession=true,confirmedSnapshotSurvivesReopen=true,
        photographerActiveAndManualPreserved=true,originalWorkflowFilesUnchanged=true,
        legacyMissingRawCopiesDefaultsEmpty=true,legacyHistoryDoesNotInventCopy=true,currentHistoryUsesMatchingReceipt=true,confirmedPixelsAfterOrdinaryVariantDeletionExact=true,photographerMainPixelsRemainDifferent=true,offlineExportRejected=true,replacedSourceExportRejected=true,confirmedPixelsAfterRestoreExact=true},
    realWindowForTheseScenarios=false,customerPixelReexportAfterVariantDeletion=true,actualTiff=new{confirmedInfo.Width,confirmedInfo.Height,confirmedInfo.BitsPerSample,confirmedInfo.Orientation,iccBytes=confirmedInfo.IccProfile.Length,confirmedInfo.PixelSha256},controlTiffSha256=controlHash,confirmedTiffSha256=Hash(confirmedOutput)};
await File.WriteAllTextAsync(Path.Combine(probe,"BOUNDARY.json"),JsonSerializer.Serialize(report,new JsonSerializerOptions{WriteIndented=true}));
Console.WriteLine("Packaged Core isolated real-RAW boundary verification: PASS");return 0;
