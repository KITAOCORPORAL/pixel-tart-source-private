using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using RAWSelectionAssistant.Core.Models;
using RAWSelectionAssistant.Core.Services;
using RAWSelectionAssistant.Core.Services.Database;
using RAWSelectionAssistant.Core.Services.AssetLibrary;

if(args.Length!=3)throw new ArgumentException("case-root label synthetic-jpeg");
var root=Path.GetFullPath(args[0]);if(Directory.Exists(root))throw new IOException("New case required");Directory.CreateDirectory(root);
Environment.SetEnvironmentVariable("PIXEL_TART_ISOLATED_RUNTIME","1");Environment.SetEnvironmentVariable("PIXEL_TART_ISOLATED_RUNTIME_ROOT",Path.Combine(root,"runtime"));
var image=Path.GetFullPath(args[2]);var originalHash=Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(image)));var rows=new List<object>();
var process=Process.GetCurrentProcess();bool monitoring=true;long peak=0;var monitor=new Thread(()=>{while(Volatile.Read(ref monitoring)){process.Refresh();peak=Math.Max(peak,process.PrivateMemorySize64);if(peak>1900L*1024*1024)Environment.Exit(90);Thread.Sleep(10);}}){IsBackground=true};monitor.Start();
foreach(var n in new[]{100,500,1000,5000}){
 var dir=Path.Combine(root,n.ToString());Directory.CreateDirectory(dir);var db=new PixelTartDatabase(Path.Combine(dir,"workflow.db"));
 var migration=await new DatabaseMigrator(db,new DatabaseBackupService(db,Path.Combine(dir,"backups"))).MigrateAsync();if(!migration.Success)throw new Exception("Migration failed");
 await using(var con=await db.OpenConnectionAsync(write:true)){
  await using var tx=con.BeginTransaction();await using var cmd=con.CreateCommand();cmd.Transaction=tx;
  cmd.CommandText="INSERT INTO Projects(Id,Name,ProjectType,WorkflowState,RootPath,CreatedAt,UpdatedAt,IsArchived) VALUES($id,$name,'JpegAndRaw','Draft','',$at,$at,0); INSERT INTO ProjectSources(Id,ProjectId,Path,Purpose,Priority,IsAvailable)VALUES($s,$id,$path,'Mixed',0,1); INSERT INTO SelectionInputs(Id,ProjectId,OriginalInput,NormalizedName,SourceType,CreatedAt)VALUES($i,$id,$file,$file,'CurrentProject',$at);";
  foreach(var key in new[]{"$id","$name","$at","$s","$path","$i","$file"})cmd.Parameters.AddWithValue(key,"");cmd.Prepare();
  for(int i=0;i<n;i++){cmd.Parameters["$id"].Value=new Guid(i+1,0,0,new byte[8]).ToString("D");cmd.Parameters["$name"].Value="Synthetic project "+i;cmd.Parameters["$at"].Value=DateTimeOffset.UnixEpoch.AddSeconds(i).ToString("O");cmd.Parameters["$s"].Value=Guid.NewGuid().ToString("D");cmd.Parameters["$i"].Value=Guid.NewGuid().ToString("D");cmd.Parameters["$path"].Value="synthetic/source/"+i;cmd.Parameters["$file"].Value="PHOTO_"+i+".JPG";await cmd.ExecuteNonQueryAsync();}await tx.CommitAsync();
 }
 var repo=new SqliteProjectRepository(db);async Task ValidateHistory(){var projects=await repo.ListAsync();if(projects.Count!=n||projects[0].Name!="Synthetic project "+(n-1)||projects.Any(p=>p.SourceDirectories.Count!=1||p.SelectionInputs.Count!=1))throw new Exception("History semantic mismatch");}
 var first=await Measure(ValidateHistory,1);await ValidateHistory();var warm=await Measure(ValidateHistory,9);
 var photos=Path.Combine(dir,"photos");Directory.CreateDirectory(photos);for(int i=0;i<n;i++)File.Copy(image,Path.Combine(photos,$"PHOTO_{i:D5}.jpg"),false);
 var mediaRepo=new SqliteMediaIndexRepository(db);var index=new MediaIndexService(new FileNameNormalizer(),new QuietLog(),repository:mediaRepo);
 async Task Scan(){var result=await index.ScanAsync(new[]{photos},new[]{".JPG"},null,CancellationToken.None);if(result.Files.Count!=n)throw new Exception("Index count mismatch");}
 var scan=await Measure(Scan,3);var reopen=await Measure(async()=>{var cached=await index.LoadCacheAsync();if(cached?.Files.Count!=n)throw new Exception("Cache mismatch");},9);
 var preparedMedia=await mediaRepo.LoadAsync();var replace=await Measure(()=>mediaRepo.ReplaceAsync(preparedMedia),9);
 await using var library=new SqliteAssetLibraryRepository(Path.Combine(dir,"library.db"));await library.InitializeAsync();
 var import=await Measure(async()=>{var imported=await library.ImportAsync(Directory.GetFiles(photos).Select(p=>new AssetImportRequest(p)));if(imported.ImportedCount!=n)throw new Exception("Library import count mismatch");},1);
 await using(var con=await new AssetLibraryDatabase(library.DatabasePath).OpenConnectionAsync(write:true))await using(var cmd=con.CreateCommand()){cmd.CommandText="UPDATE AssetItems SET Rating=CASE WHEN FileSize>0 THEN 4 ELSE 0 END; INSERT INTO AssetPresentationMetadata(AssetId,Color) SELECT AssetId,'蓝' FROM AssetItems;";await cmd.ExecuteNonQueryAsync();}
 var ratingQuery=await Measure(async()=>{var page=await library.QueryAsync(new(MinimumRating:4,PageSize:100));if(page.Items.Count!=100)throw new Exception("Rating result mismatch");},9);
 var colorDocument=new AssetQueryDocument{Scope=AssetQueryScope.AllAssets,RootGroup=AssetQueryNode.Group(AssetQueryLogic.All,[AssetQueryNode.Rule(AssetQueryField.ColorLabel,AssetQueryOperator.Equals,["蓝"])])};
 var colorQuery=await Measure(async()=>{var page=await library.QueryAsync(new AssetLibraryQuery(PageSize:100){Document=colorDocument});if(page.Items.Count!=100)throw new Exception("Color result mismatch");},9);
 var cancellation=new CancellationTokenSource();cancellation.Cancel();var cancel=Stopwatch.StartNew();bool cancelled=false;try{await index.ScanAsync(new[]{photos},new[]{".JPG"},null,cancellation.Token);}catch(OperationCanceledException){cancelled=true;}
 rows.Add(new{size=n,historyProjectCount=n,photographyProjectPhotoCount=n,realDifferentOriginals=0,distinctSyntheticImages=1,repeatedCopies=n,historyFirst=first,historyRepeated=warm,indexFullRescans=scan,indexPersistedReopen=reopen,indexReplaceOnly=replace,libraryImport=import,libraryRatingFirst100=ratingQuery,libraryColorFirst100=colorQuery,cancelAlreadyRequestedMs=cancel.Elapsed.TotalMilliseconds,cancelObserved=cancelled,historySqlSelectCountFormula="RC4=1+2*projectCount; candidate inspect source",cachedPhotoCount=n});
 File.WriteAllText(Path.Combine(root,"RESULT.json"),JsonSerializer.Serialize(new{label=args[1],coreSha256=Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(typeof(PixelTartDatabase).Assembly.Location))).ToLowerInvariant(),originalHash,rows,privatePeakBytes=peak,limitBytes=2L*1024*1024*1024,scope="Actual compiled Core services, synthetic JPEG copies and synthetic project-history records. No ordinary window, RAW decode or export."},new JsonSerializerOptions{WriteIndented=true}));
 Console.WriteLine($"{args[1]} {n}: history {warm.p50Ms:F2}ms index {scan.p50Ms:F2}ms");
}
Volatile.Write(ref monitoring,false);monitor.Join();if(originalHash!=Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(image))))throw new Exception("Original changed");
static async Task<Metric> Measure(Func<Task> action,int count){var samples=new List<double>();var cpu=Process.GetCurrentProcess().TotalProcessorTime;long allocated=GC.GetTotalAllocatedBytes();var gc=new[]{GC.CollectionCount(0),GC.CollectionCount(1),GC.CollectionCount(2)};var io=ReadIo();var memory=GC.GetTotalMemory(false);for(int i=0;i<count;i++){var watch=Stopwatch.StartNew();await action();samples.Add(watch.Elapsed.TotalMilliseconds);}var after=ReadIo();samples.Sort();return new(samples,samples[samples.Count/2],samples[(int)Math.Ceiling(samples.Count*.95)-1],(Process.GetCurrentProcess().TotalProcessorTime-cpu).TotalMilliseconds,GC.GetTotalAllocatedBytes()-allocated,new[]{GC.CollectionCount(0)-gc[0],GC.CollectionCount(1)-gc[1],GC.CollectionCount(2)-gc[2]},GC.GetTotalMemory(false)-memory,after.Read-io.Read,after.Write-io.Write);}
static Io ReadIo(){GetProcessIoCounters(Process.GetCurrentProcess().Handle,out var counters);return counters;}
[DllImport("kernel32")]static extern bool GetProcessIoCounters(nint handle,out Io counters);
[StructLayout(LayoutKind.Sequential)]struct Io{public ulong A,B,C,Read,Write,F;}
record Metric(List<double> samplesMs,double p50Ms,double p95Ms,double cpuMs,long allocatedBytes,int[] gcCollections,long managedRetainedDeltaBytes,ulong processReadBytes,ulong processWriteBytes);
sealed class QuietLog:ILogService{public void Info(string m){}public void Error(string m,Exception? e=null){}}
