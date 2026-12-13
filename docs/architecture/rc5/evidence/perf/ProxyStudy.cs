using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows.Media.Imaging;
using RAWSelectionAssistant.Core.Models;
using RAWSelectionAssistant.Core.Services.OnlineSelection;
using RAWSelectionAssistant.Core.Services.RawToJpeg;
using RAWSelectionAssistant.Services.OnlineSelection;

if(args.Length!=5)throw new ArgumentException("case-root label existing-tiff-outputs raw-A raw-B");
var root=Path.GetFullPath(args[0]);if(Directory.Exists(root))throw new IOException("Fresh case required");Directory.CreateDirectory(root);
Environment.SetEnvironmentVariable("PIXEL_TART_ISOLATED_RUNTIME","1");Environment.SetEnvironmentVariable("PIXEL_TART_ISOLATED_RUNTIME_ROOT",Path.Combine(root,"runtime"));
var decoder=new CountingDecoder(new LibRawDecoder());if(!decoder.GetCapability().IsAvailable)throw new Exception("Native decoder missing");
var service=new SelectionProxyJpegService(new WpfSelectionProxyRenderer(decoder));var rows=new List<object>();
var process=Process.GetCurrentProcess();bool monitoring=true;long peak=0,wsPeak=0;var monitor=new Thread(()=>{while(Volatile.Read(ref monitoring)){process.Refresh();peak=Math.Max(peak,process.PrivateMemorySize64);wsPeak=Math.Max(wsPeak,process.WorkingSet64);if(peak>1900L*1024*1024)Environment.Exit(90);Thread.Sleep(10);}}){IsBackground=true};monitor.Start();
var sources=new List<string>();foreach(var label in new[]{"A","B"})for(var copy=1;copy<=3;copy++)sources.Add(Path.Combine(Path.GetFullPath(args[2]),$"{label}_{copy}.tif"));sources.Add(Path.GetFullPath(args[3]));sources.Add(Path.GetFullPath(args[4]));
var cpu=process.TotalProcessorTime;long allocations=GC.GetTotalAllocatedBytes();var gc=new[]{GC.CollectionCount(0),GC.CollectionCount(1),GC.CollectionCount(2)};var all=Stopwatch.StartNew();
foreach(var source in sources){var sourceHash=Hash(source);var calls=decoder.Calls;var output=Path.Combine(root,"proxies");var watch=Stopwatch.StartNew();var result=await service.GenerateAsync(source,output);var ms=watch.Elapsed.TotalMilliseconds;
 if(result.State!=SelectionProxyState.Ready||result.OutputPath is null)throw new Exception("Proxy not ready: "+result.Message);
 var info=Inspect(result.OutputPath);if(Math.Max(info.width,info.height)>2560||info.bits!=24)throw new Exception("Invalid proxy dimensions/format");if(Hash(source)!=sourceHash)throw new Exception("Source modified");
 rows.Add(new{kind=Path.GetExtension(source).ToLowerInvariant(),input=Path.GetFileName(source),sourceSha256=sourceHash,elapsedMs=ms,rawDecodeCalls=decoder.Calls-calls,output=info});Console.WriteLine($"{args[1]} {Path.GetFileName(source)} {ms:F1}ms {info.width}x{info.height}");
}
var batchMs=all.Elapsed.TotalMilliseconds;var batchCpu=(process.TotalProcessorTime-cpu).TotalMilliseconds;var batchAlloc=GC.GetTotalAllocatedBytes()-allocations;
var cancelSource=sources[3];var cancelHash=Hash(cancelSource);var cancelDir=Path.Combine(root,"cancel");using var cancellation=new CancellationTokenSource();long requested=0;var started=Stopwatch.StartNew();var request=new Thread(()=>{Thread.Sleep(10);Interlocked.Exchange(ref requested,Stopwatch.GetTimestamp());cancellation.Cancel();});request.Start();bool cancelled=false;SelectionProxyResult? cancellationReturn=null;
try{cancellationReturn=await service.GenerateAsync(cancelSource,cancelDir,cancellationToken:cancellation.Token);}catch(OperationCanceledException){cancelled=true;}
var returned=Stopwatch.GetTimestamp();var cancelOperationMs=started.Elapsed.TotalMilliseconds;request.Join();var committed=Directory.Exists(cancelDir)?Directory.GetFiles(cancelDir,"*.jpg").Length:0;var tmp=Directory.Exists(cancelDir)?Directory.GetFiles(cancelDir,"*.tmp").Length:0;
var retryWatch=Stopwatch.StartNew();var retry=await service.GenerateAsync(cancelSource,cancelDir);var retryMs=retryWatch.Elapsed.TotalMilliseconds;
if(!cancelled||committed!=0||tmp!=0||retry.State!=SelectionProxyState.Ready||Hash(cancelSource)!=cancelHash)throw new Exception("Cancellation/retry invariant failed");
var retryInfo=Inspect(retry.OutputPath!);Volatile.Write(ref monitoring,false);monitor.Join();
File.WriteAllText(Path.Combine(root,"RESULT.json"),JsonSerializer.Serialize(new{label=args[1],coreSha256=Hash(typeof(LibRawDecoder).Assembly.Location),desktopRendererSha256=Hash(typeof(WpfSelectionProxyRenderer).Assembly.Location),scope="Real SelectionProxyJpegService and WPF renderer; six full TIFF16 files from two authorized RAW originals plus two RAW files; no ordinary UI or server publication.",distinctOriginalPhotos=2,tiffCopies=6,rawFiles=2,options=SelectionProxyOptions.OnlineDefault,rows,batchMs,batchCpuMs=batchCpu,batchAllocatedBytes=batchAlloc,gcCollections=new[]{GC.CollectionCount(0)-gc[0],GC.CollectionCount(1)-gc[1],GC.CollectionCount(2)-gc[2]},rawDecodeCalls=decoder.Calls,privatePeakBytes=peak,workingSetPeakBytes=wsPeak,cancellation=new{requestedDelayMs=10,cancelled,cancelOperationMs,cancelLatencyMs=(returned-requested)*1000d/Stopwatch.Frequency,committedOutputAfterCancel=committed,remainingTmpFiles=tmp,retryMs,retryOutput=retryInfo}},new JsonSerializerOptions{WriteIndented=true}));
static string Hash(string path){using var stream=File.OpenRead(path);return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();}
static ImageInfo Inspect(string path){using var stream=File.OpenRead(path);var decoder=BitmapDecoder.Create(stream,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad);var bitmap=decoder.Frames[0];var stride=(bitmap.PixelWidth*bitmap.Format.BitsPerPixel+7)/8;var pixels=new byte[stride*bitmap.PixelHeight];bitmap.CopyPixels(pixels,stride,0);return new(bitmap.PixelWidth,bitmap.PixelHeight,bitmap.Format.BitsPerPixel,new FileInfo(path).Length,Hash(path),Convert.ToHexString(SHA256.HashData(pixels)).ToLowerInvariant());}
record ImageInfo(int width,int height,int bits,long bytes,string fileSha256,string pixelSha256);
sealed class CountingDecoder(IRawDecoder inner):IRawDecoder{public int Calls;public RawDecoderCapability GetCapability()=>inner.GetCapability();public Task<RawDecodedImage> DecodeAsync(string path,RawToJpegOptions options,CancellationToken token=default){Calls++;return inner.DecodeAsync(path,options,token);}}
