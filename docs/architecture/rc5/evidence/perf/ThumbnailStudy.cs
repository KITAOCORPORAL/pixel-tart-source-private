using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using PixelTart.Modules.AssetLibrary;

if(args.Length!=2)throw new ArgumentException("case-root photo-fixture-root");
var root=Path.GetFullPath(args[0]);if(Directory.Exists(root))throw new IOException("Fresh case required");Directory.CreateDirectory(root);var fixture=Path.GetFullPath(args[1]);
var result=new List<object>();var process=Process.GetCurrentProcess();long peak=0;bool running=true;var guard=new Thread(()=>{while(Volatile.Read(ref running)){process.Refresh();peak=Math.Max(peak,process.PrivateMemorySize64);if(peak>1900L*1024*1024)Environment.Exit(90);Thread.Sleep(10);}}){IsBackground=true};guard.Start();
foreach(var n in new[]{100,500,1000,5000}){
 var paths=Directory.GetFiles(Path.Combine(fixture,n.ToString(),"photos"),"*.jpg").Order().ToArray();if(paths.Length!=n)throw new Exception("Fixture count mismatch");
 var provider=new WpfAssetThumbnailProvider();var samples=new List<double>();var cpu=process.TotalProcessorTime;long allocations=GC.GetTotalAllocatedBytes();var gc0=GC.CollectionCount(0);var same=0;var last=new Queue<(string Path,System.Windows.Media.Imaging.BitmapSource Bitmap)>();
 foreach(var path in paths){var sw=Stopwatch.StartNew();var frame=await provider.GetAsync(new AssetPreviewRequest(path,AssetPreviewPurpose.GalleryThumbnail,RequestedPixelWidth:320));samples.Add(sw.Elapsed.TotalMilliseconds);if(!frame.IsAvailable||frame.Bitmap!.PixelWidth!=320)throw new Exception("Actual decode missing");last.Enqueue((path,frame.Bitmap));if(last.Count>100)last.Dequeue();}
 var first=P(samples);var warm=new List<double>();foreach(var pair in last){var sw=Stopwatch.StartNew();var frame=await provider.GetAsync(new AssetPreviewRequest(pair.Path,AssetPreviewPurpose.GalleryThumbnail,RequestedPixelWidth:320));warm.Add(sw.Elapsed.TotalMilliseconds);if(ReferenceEquals(pair.Bitmap,frame.Bitmap))same++;}
 using var cancelled=new CancellationTokenSource();cancelled.Cancel();var cancel=Stopwatch.StartNew();bool observed=false;try{await provider.GetAsync(new AssetPreviewRequest(paths[0],AssetPreviewPurpose.GalleryThumbnail),cancelled.Token);}catch(OperationCanceledException){observed=true;}
 result.Add(new{size=n,productAssemblySha256=Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(typeof(WpfAssetThumbnailProvider).Assembly.Location))).ToLowerInvariant(),actualJpegDecodes=n,distinctOriginalPhotos=0,syntheticContentCount=1,firstThumbnail=first,last100Warm=P(warm),memoryReferenceHits=same,warmRequests=last.Count,cacheBytes=provider.CachedBytes,memoryBudgetBytes=provider.MemoryBudgetBytes,cpuMs=(process.TotalProcessorTime-cpu).TotalMilliseconds,allocatedBytes=GC.GetTotalAllocatedBytes()-allocations,gen0Collections=GC.CollectionCount(0)-gc0,alreadyCancelledMs=cancel.Elapsed.TotalMilliseconds,cancelObserved=observed});Console.WriteLine($"Thumbnail {n}: first p50 {first.p50Ms:F3}, p95 {first.p95Ms:F3}; warm hits {same}/{last.Count}");
 File.WriteAllText(Path.Combine(root,"RESULT.json"),JsonSerializer.Serialize(new{scope="Real published WPF thumbnail provider; actual JPEG decode then last100 memory cache hits, no UI window, no disk cache, synthetic copies not camera originals",rows=result,privatePeakBytes=peak,limitBytes=2L*1024*1024*1024},new JsonSerializerOptions{WriteIndented=true}));
}
Volatile.Write(ref running,false);guard.Join();
static Stats P(List<double> v){v.Sort();return new(v.Count,v[v.Count/2],v[(int)Math.Ceiling(v.Count*.95)-1],v.Max());}
record Stats(int count,double p50Ms,double p95Ms,double maxMs);
