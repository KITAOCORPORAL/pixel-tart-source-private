using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows.Media.Imaging;
using PixelTart.Modules.AssetLibrary;

if(args.Length!=2)throw new ArgumentException("case-root 5000-photo-fixture-folder");
var root=Path.GetFullPath(args[0]);if(Directory.Exists(root))throw new IOException("Fresh case required");Directory.CreateDirectory(root);
var paths=Directory.GetFiles(Path.GetFullPath(args[1]),"*.jpg").Order().ToArray();if(paths.Length!=5000)throw new Exception("Need exactly 5000 copies");
var provider=new WpfAssetThumbnailProvider();var process=Process.GetCurrentProcess();var rows=new List<object>();var last=new Queue<(string Path,BitmapSource Image)>();var all=Stopwatch.StartNew();long peak=0,wsPeak=0;bool running=true;
var guard=new Thread(()=>{while(Volatile.Read(ref running)){process.Refresh();peak=Math.Max(peak,process.PrivateMemorySize64);wsPeak=Math.Max(wsPeak,process.WorkingSet64);if(peak>1900L*1024*1024)Environment.Exit(90);Thread.Sleep(10);}}){IsBackground=true};guard.Start();
for(var pass=1;pass<=10;pass++){
 var values=new List<double>();var cpu=process.TotalProcessorTime;long allocations=GC.GetTotalAllocatedBytes();var gc=new[]{GC.CollectionCount(0),GC.CollectionCount(1),GC.CollectionCount(2)};var stage=Stopwatch.StartNew();
 foreach(var path in paths){var watch=Stopwatch.StartNew();var result=await provider.GetAsync(new AssetPreviewRequest(path,AssetPreviewPurpose.GalleryThumbnail,RequestedPixelWidth:320));values.Add(watch.Elapsed.TotalMilliseconds);if(!result.IsAvailable||result.Bitmap!.PixelWidth!=320)throw new Exception("Missing bitmap");last.Enqueue((path,result.Bitmap));if(last.Count>100)last.Dequeue();}
 var hits=0;foreach(var pair in last){var result=await provider.GetAsync(new AssetPreviewRequest(pair.Path,AssetPreviewPurpose.GalleryThumbnail,RequestedPixelWidth:320));if(ReferenceEquals(pair.Image,result.Bitmap))hits++;}
 process.Refresh();values.Sort();rows.Add(new{pass,requests=paths.Length,warmRequests=last.Count,memoryReferenceHits=hits,elapsedMs=stage.Elapsed.TotalMilliseconds,cpuMs=(process.TotalProcessorTime-cpu).TotalMilliseconds,p50Ms=values[values.Count/2],p95Ms=values[(int)Math.Ceiling(values.Count*.95)-1],maxMs=values.Max(),allocatedBytes=GC.GetTotalAllocatedBytes()-allocations,gcCollections=new[]{GC.CollectionCount(0)-gc[0],GC.CollectionCount(1)-gc[1],GC.CollectionCount(2)-gc[2]},privateBytes=process.PrivateMemorySize64,workingSetBytes=process.WorkingSet64,managedBytes=GC.GetTotalMemory(false),cacheBytes=provider.CachedBytes,budgetBytes=provider.MemoryBudgetBytes});
 Console.WriteLine($"Pass {pass}: {stage.Elapsed.TotalSeconds:F2}s private {process.PrivateMemorySize64/1048576d:F1}MiB cache {provider.CachedBytes/1048576d:F1}MiB hits {hits}/100");Save();
}
Volatile.Write(ref running,false);guard.Join();Save();
void Save()=>File.WriteAllText(Path.Combine(root,"RESULT.json"),JsonSerializer.Serialize(new{scope="Real published WPF thumbnail provider; ten sequential cycles over 5000 independent path copies of one synthetic JPEG plus last100 warm access per cycle; no ordinary UI, no RAW, no forced GC, no disk cache.",productAssemblySha256=Hash(typeof(WpfAssetThumbnailProvider).Assembly.Location),distinctOriginalPhotos=0,syntheticContentCount=1,independentPathCount=5000,requestedWidth=320,elapsedMs=all.Elapsed.TotalMilliseconds,privatePeakBytes=peak,workingSetPeakBytes=wsPeak,limitBytes=2L*1024*1024*1024,rows},new JsonSerializerOptions{WriteIndented=true}));
static string Hash(string path){using var stream=File.OpenRead(path);return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();}
