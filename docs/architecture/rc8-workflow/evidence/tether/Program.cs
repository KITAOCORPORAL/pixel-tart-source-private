using System.IO;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using RAWSelectionAssistant.Core.Models;
using RAWSelectionAssistant.Core.Services;
using RAWSelectionAssistant.Core.Services.Database;
using RAWSelectionAssistant.Core.Services.Projects;
using RAWSelectionAssistant.Core.Services.Tethering;
using RAWSelectionAssistant.Core.Services.AssetLibrary;
using RAWSelectionAssistant.Core.Utilities;
using RAWSelectionAssistant.Services;

// A production-service integration study. Files arrive via the real FileSystemWatcher;
// it never pretends that a filesystem event is a camera shutter event.
internal static class Program
{
    static readonly JsonSerializerOptions Json = new(){WriteIndented=true};
    sealed record State(Guid ProjectId,Guid BookingId,Guid LibraryId,Guid[] LookIds,Guid[] ShotIds,string LibraryPath);
    sealed record Arrival(Guid Receipt,Guid Session,Guid Shot,Guid Look,Guid Asset,string Hash,string Source);
    static string Hash(string file){using var s=File.OpenRead(file);return Convert.ToHexString(SHA256.HashData(s)).ToLowerInvariant();}
    static void Check(bool yes,string message){if(!yes)throw new InvalidDataException(message);}
    [STAThread] static int Main(string[] args)
    {
        try{Run(args).GetAwaiter().GetResult();return 0;}
        catch(Exception e){if(args.Length>1)File.WriteAllText(Path.Combine(args[1],$"error-{args[0]}.txt"),e.ToString());Console.Error.WriteLine(e);return 1;}
    }
    static async Task Run(string[] args)
    {
        Check(args.Length==4,"mode, case root, authorized RAW A, authorized RAW B");
        var phase=int.Parse(args[0]);Check(phase is 1 or 2,"Unexpected phase");var root=Path.GetFullPath(args[1]);
        Check(Environment.GetEnvironmentVariable("PIXEL_TART_ISOLATED_RUNTIME")=="1" && Path.GetFullPath(AppDataPaths.Root)==Path.Combine(root,"runtime"),"Explicit standard runtime isolation required");
        Directory.CreateDirectory(root);var phaseResult=Path.Combine(root,$"phase{phase}.json");Check(!File.Exists(phaseResult),"Never overwrite a study result");
        var projectRoot=Path.Combine(root,"PSYLOS1");Directory.CreateDirectory(projectRoot);
        var app=await ApplicationCompositionRoot.CreateAsync();var watch=Path.Combine(projectRoot,$"camera{phase}");Directory.CreateDirectory(watch);
        var plan=new PlanningProjectStore(Path.Combine(AppDataPaths.DataDirectory,"ProjectPlanning"));
        var shots=new ProjectShotStore(Path.Combine(AppDataPaths.DataDirectory,"ProjectShots"));
        var contexts=new TetherCaptureContextStore(Path.Combine(AppDataPaths.DataDirectory,"TetherCaptureContexts"));
        var bridge=new IdentityBridgeRepository(app.Database);State state;
        if(phase==1)
        {
            Check(!(await app.ProjectRepository.ListAsync()).Any(),"Use an empty runtime");
            var project=new PhotoProjectRecord{Name="PSYLOS1 秋冬服装型录"};await app.ProjectRepository.UpsertAsync(project);
            PhotographyFolders.SetProjectRoot(project.Id,projectRoot);
            var result=await app.ShootBookingService.SaveAsync(new(){ProjectId=project.Id,Title=project.Name,ClientDisplayName="隔离验收客户",StartAt=new DateTimeOffset(2026,12,16,9,0,0,TimeSpan.FromHours(1)),EndAt=new DateTimeOffset(2026,12,16,18,0,0,TimeSpan.FromHours(1)),TimeZoneId="W. Europe Standard Time",Location="隔离影棚",TotalAmountMinor=200000,Notes="回放测试；无实体相机或客户"});
            Check(result.Status==BookingSaveStatus.Saved && result.Booking is not null,"Booking creation failed");
            var library=await new AssetLibraryContainerService().CreateAsync(Path.Combine(root,"PSYLOS1.ptlibrary"),"PSYLOS1 隔离素材库");
            state=new(project.Id,result.Booking!.Id,library.LibraryId,Enumerable.Range(0,5).Select(_=>Guid.NewGuid()).ToArray(),Enumerable.Range(0,10).Select(_=>Guid.NewGuid()).ToArray(),library.ContainerPath);
            var now=DateTimeOffset.UtcNow;var refs=Path.Combine(projectRoot,"references");Directory.CreateDirectory(refs);
            var catalog=new List<ProjectShot>();
            for(var i=0;i<10;i++)
            {
                var reference=Path.Combine(refs,$"reference-{i:00}.jpg");Jpeg(reference,i+100);
                catalog.Add(new(state.ShotIds[i],state.ProjectId,i,$"分镜 {i+1:00}",ProjectShotStatus.NotStarted,"服装纹理、全身及细节",null,
                    [new(Guid.NewGuid(),ShotReferenceKind.Styling,ExternalReference:reference,Title:$"造型 {i/2+1}参考")],now,now,EstimatedMinutes:20,Scene:"隔离影棚")
                    {CaptureLookId=state.LookIds[i/2],CaptureLookName=$"造型 {i/2+1}",Lighting="柔光箱与白反光板",Props="服装道具"});
            }
            await shots.SaveCatalogAsync(new(state.ProjectId,catalog));await plan.SaveAsync(new(state.ProjectId,state.BookingId,CurrentShotId:state.ShotIds[0]));
            await File.WriteAllTextAsync(Path.Combine(root,"state.json"),JsonSerializer.Serialize(state,Json));
        }
        else state=JsonSerializer.Deserialize<State>(await File.ReadAllTextAsync(Path.Combine(root,"state.json")))!;
        var mounted=await new AssetLibraryContainerService().OpenAsync(state.LibraryPath);Check(mounted.LibraryId==state.LibraryId,"Library changed");
        var handoff=new TetherLibraryHandoffService(bridge,_=>Task.FromResult<AssetLibraryContainerDescriptor?>(mounted),app.TetherAnnotationRepository,contexts,plan);
        var review=new CaptureReviewService(bridge,app.TetherAssetRepository,handoff,contexts,plan,shots,_=>Task.FromResult<AssetLibraryContainerDescriptor?>(mounted));
        var contextService=new PlanningExecutionContextService(shots,plan,new(Path.Combine(AppDataPaths.DataDirectory,"ProjectVisuals")),new(Path.Combine(AppDataPaths.DataDirectory,"ProjectVisuals")));
        ShootExecutionContext? cursor=null;
        var adapter=new WatchFolderCameraAdapter(app.TetherSessionRepository,app.TetherAssetRepository,new FileStabilityProbe(),new(app.TetherAssetRepository),new TetherProxyCacheService(),app.TetherTransferService,app.AuditLog,app.NotificationCenter,libraryHandoff:handoff)
            {CaptureStore=contexts,DiscoverySnapshot=_=>cursor};
        var sourceHashes=args.Skip(2).Select(Hash).ToArray();var arrivals=new List<Arrival>();var clock=Stopwatch.StartNew();
        await using(var session=await adapter.StartAsync(new(watch,state.ProjectId)))
        {
            var first=(phase-1)*5;
            for(var shotIndex=first;shotIndex<first+5;shotIndex++)
            {
                await plan.SetCurrentShotAsync(state.ProjectId,state.ShotIds[shotIndex]);
                cursor=(await contextService.LoadDiscoveryAsync(state.ProjectId)).Context with {DiscoveryLibraryId=state.LibraryId};
                var paths=new List<string>();
                for(var j=0;j<10;j++)
                {
                    var name=shotIndex%5<2 && j==0?$"FRAME_{shotIndex%5}":$"SHOT_{shotIndex%5}_{j:00}";
                    var path=Path.Combine(watch,name+".jpg");Jpeg(path,shotIndex*10+j);paths.Add(path);
                    if(shotIndex%5<2 && j==0){var raw=Path.Combine(watch,name+".ARW");File.Copy(args[phase==1?2:3],raw,false);paths.Add(raw);}
                }
                // Move UI cursor while writes settle: assignments must still require review.
                cursor=cursor with {CurrentShotId=state.ShotIds[(shotIndex+1)%10],CaptureLookId=state.LookIds[((shotIndex+1)%10)/2]};
                var timeout=Stopwatch.StartNew();IReadOnlyList<TetherAssetRecord> received=[];
                do
                {
                    await Task.Delay(150);received=await app.TetherAssetRepository.ListBySessionAsync(session.Session.Id);
                    if(timeout.Elapsed>TimeSpan.FromSeconds(90))throw new TimeoutException("Production watcher did not settle expected batch");
                }while(paths.Any(p=>!received.Any(x=>x.SourcePath==p && x.StabilityState==TetherStabilityState.Stable && x.ProcessingState is TetherProcessingState.Ready or TetherProcessingState.Copied && x.ReadyAtUtc.HasValue)));
                // Read committed bridge state, not the watcher snapshot alone.
                CaptureReview snapshot;
                do
                {
                    await Task.Delay(100);snapshot=await review.ReadAsync(state.ProjectId);
                    if(timeout.Elapsed>TimeSpan.FromSeconds(90))throw new TimeoutException("Production handoff did not complete");
                }while(paths.Any(p=>!snapshot.Photos.Any(x=>x.Receipt.SourcePath==p && x.Progress==CaptureProgress.Filed)));
                var batch=snapshot.Photos.Where(x=>paths.Contains(x.Receipt.SourcePath)).ToArray();
                Check(batch.Length==paths.Count && batch.All(x=>x.AttributionPending && x.EffectiveShot is null),"Arrival must await operator confirmation");
                await review.AssignBatchAsync(state.ProjectId,batch.Select(p=>(p,(Guid?)state.ShotIds[shotIndex])).ToArray());
                var confirmed=(await review.ReadAsync(state.ProjectId)).Photos.Where(x=>paths.Contains(x.Receipt.SourcePath)).ToArray();
                Check(confirmed.All(x=>x.EffectiveShot==state.ShotIds[shotIndex] && x.CaptureLookId==state.LookIds[shotIndex/2] && !x.AttributionPending),"Confirmed grouping mismatch");
                foreach(var row in confirmed)
                {
                    var receipt=await contexts.LoadAsync(row.Receipt.Id);Check(receipt?.DiscoveryEventKind is not null && receipt.DiscoveryObservedAtUtc.HasValue,"Missing arrival evidence");
                    var link=await bridge.GetLinkAsync(row.Receipt.Id,state.LibraryId);Check(link is {State:IdentityBridgeState.Ready},"Missing stable bridge");
                    arrivals.Add(new(row.Receipt.Id,session.Session.Id,state.ShotIds[shotIndex],state.LookIds[shotIndex/2],link!.AssetId,link.SourceContentHash??throw new InvalidDataException("Missing content digest"),row.Receipt.SourcePath));
                }
                Console.WriteLine($"phase {phase} shot {shotIndex+1} confirmed {confirmed.Length}");
            }
            await session.ReconcileAsync();await session.ReconcileAsync();
            Check((await app.TetherAssetRepository.ListBySessionAsync(session.Session.Id)).Count==52,"Duplicate event/reconcile created receipts");
            await session.StopAsync();
        }
        Check(args.Skip(2).Select(Hash).SequenceEqual(sourceHashes),"Authorized sources changed");
        Check(arrivals.All(a=>Hash(a.Source)==a.Hash),"Watch sources changed");
        var reopened=await new CaptureReviewService(new(app.Database),app.TetherAssetRepository,handoff,new(Path.Combine(AppDataPaths.DataDirectory,"TetherCaptureContexts")),new(Path.Combine(AppDataPaths.DataDirectory,"ProjectPlanning")),new(Path.Combine(AppDataPaths.DataDirectory,"ProjectShots")),_=>Task.FromResult<AssetLibraryContainerDescriptor?>(mounted)).ReadAsync(state.ProjectId);
        Check(reopened.Photos.Count==phase*52 && reopened.Photos.All(x=>x.Progress==CaptureProgress.Filed && x.EffectiveShot.HasValue && !x.AttributionPending),"Reopen lost project or assignments");
        var all=phase==1?arrivals:JsonSerializer.Deserialize<Arrival[]>(await File.ReadAllTextAsync(Path.Combine(root,"phase1-arrivals.json")))!.Concat(arrivals).ToList();
        var keys=all.Select(x=>x.Receipt).ToArray();Check(keys.Distinct().Count()==keys.Length && all.GroupBy(x=>x.Asset).All(g=>g.Select(x=>x.Hash).Distinct().Count()==1),"Identity collision");
        var summary=new {status="PASS",phase,projectId=state.ProjectId,bookingId=state.BookingId,libraryId=state.LibraryId,shotIds=state.ShotIds,lookIds=state.LookIds,
            count=reopened.Photos.Count,filed=reopened.Filed,unassigned=reopened.Unassigned,rawCount=all.Count(x=>x.Source.EndsWith(".ARW",StringComparison.OrdinalIgnoreCase)),
            pairedReceipts=reopened.Photos.Count(x=>x.Receipt.PairedAssetId.HasValue),distinctFileContents=all.Select(x=>x.Hash).Distinct().Count(),watcher="FileSystemWatcherEventSource, production FileStabilityProbe, real proxy and SQLite handoff",scope="Controlled product-service replay, not real camera or ordinary-menu acceptance",sameNamedAcrossSessions=phase==2 && all.GroupBy(x=>Path.GetFileName(x.Source)).Any(g=>g.Select(x=>x.Hash).Distinct().Count()>1),
            originalSourcesUnchanged=true,watchedSourcesUnchanged=true,duplicateReconcilePreserved=true,arrivalEvidencePreserved=true,allAssignmentsConfirmed=true,
            reopenedInNewProcess=phase==2,wallSeconds=clock.Elapsed.TotalSeconds,workingSetPeakBytes=Process.GetCurrentProcess().PeakWorkingSet64,
            coreSha256=Hash(typeof(TetherLibraryHandoffService).Assembly.Location),desktopSha256=Hash(typeof(TetherProxyCacheService).Assembly.Location)};
        await File.WriteAllTextAsync(phaseResult,JsonSerializer.Serialize(summary,Json));
        await File.WriteAllTextAsync(Path.Combine(root,$"phase{phase}-arrivals.json"),JsonSerializer.Serialize(arrivals,Json));
        await File.WriteAllTextAsync(Path.Combine(root,"handoff.json"),JsonSerializer.Serialize(new{state.ProjectId,state.BookingId,state.LibraryId,runtime=AppDataPaths.Root,database=app.Database.DatabasePath,library=mounted,projectRoot,shots=state.ShotIds,looks=state.LookIds,arrivals=all},Json));
        Console.WriteLine($"PASS phase {phase} / {reopened.Photos.Count} files / project {state.ProjectId:D}");
    }
    static void Jpeg(string file,int seed)
    {
        var pixels=new byte[320*240*3];for(var y=0;y<240;y++)for(var x=0;x<320;x++){var i=(y*320+x)*3;pixels[i]=(byte)(x+seed*3);pixels[i+1]=(byte)(y+seed*5);pixels[i+2]=(byte)(x+y+seed*7);}
        var image=BitmapSource.Create(320,240,96,96,PixelFormats.Rgb24,null,pixels,960);image.Freeze();
        var encoder=new JpegBitmapEncoder{QualityLevel=85};encoder.Frames.Add(BitmapFrame.Create(image));using var output=new FileStream(file,FileMode.CreateNew,FileAccess.Write,FileShare.None);encoder.Save(output);output.Flush(true);
    }
}
