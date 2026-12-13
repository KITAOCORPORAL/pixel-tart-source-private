using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows.Media.Imaging;
using RAWSelectionAssistant.Core.Models;
using RAWSelectionAssistant.Core.Services.Projects;
using RAWSelectionAssistant.Core.Services.RawToJpeg;
using RAWSelectionAssistant.Core.Services.Export;
using RAWSelectionAssistant.Services.RawToJpeg;

if(args.Length!=4)throw new ArgumentException("case-root label raw-A raw-B");
var root=Path.GetFullPath(args[0]);if(Directory.Exists(root))throw new IOException("New export case required");Directory.CreateDirectory(root);
Environment.SetEnvironmentVariable("PIXEL_TART_ISOLATED_RUNTIME","1");Environment.SetEnvironmentVariable("PIXEL_TART_ISOLATED_RUNTIME_ROOT",Path.Combine(root,"runtime"));
var native=new LibRawDecoder();var capability=native.GetCapability();if(!capability.IsAvailable)throw new Exception("Real native decoder not available");
var source=new Dictionary<string,string>{{"A",Path.GetFullPath(args[2])},{"B",Path.GetFullPath(args[3])}};var originals=source.ToDictionary(x=>x.Key,x=>Hash(x.Value));if(originals["A"]==originals["B"])throw new Exception("Need two different authorized RAWs");
var input=Path.Combine(root,"sources");Directory.CreateDirectory(input);var outputs=Path.Combine(root,"outputs");Directory.CreateDirectory(outputs);
var process=Process.GetCurrentProcess();bool monitoring=true;long peakPrivate=0,peakWs=0;var memorySamples=new List<object>();var monitor=new Thread(()=>{while(Volatile.Read(ref monitoring)){process.Refresh();peakPrivate=Math.Max(peakPrivate,process.PrivateMemorySize64);peakWs=Math.Max(peakWs,process.WorkingSet64);lock(memorySamples)memorySamples.Add(new{ms=process.TotalProcessorTime.TotalMilliseconds,privateBytes=process.PrivateMemorySize64,workingSetBytes=process.WorkingSet64});if(peakPrivate>1900L*1024*1024)Environment.Exit(90);Thread.Sleep(50);}}){IsBackground=true};monitor.Start();
var records=new List<object>();var formatResults=new Dictionary<string,List<Output>>();int decodes=0;object? cancellationResult=null;
foreach(var format in new[]{"JPEG","TIFF16"}){
 var entries=new List<Output>();formatResults[format]=entries;var all=Stopwatch.StartNew();var cpu=process.TotalProcessorTime;long allocations=GC.GetTotalAllocatedBytes();var beforeGc=new[]{GC.CollectionCount(0),GC.CollectionCount(1),GC.CollectionCount(2)};var io=ReadIo();
 foreach(var label in new[]{"A","B"})for(int copy=1;copy<=3;copy++){
  var path=Path.Combine(input,$"{format}-{label}_{copy}.ARW");File.Copy(source[label],path,false);if(Hash(path)!=originals[label])throw new Exception("Copy mismatch");var watch=Stopwatch.StartNew();double decodeMs,encodeMs;string pixelHash;int width,height,bitDepth;
  var output=Path.Combine(outputs,$"{label}_{copy}."+(format=="JPEG"?"jpg":"tif"));
  if(format=="JPEG"){
   var options=new RawToJpegOptions(JpegQuality:90,LongestEdge:null,AutoRotate:true,PreserveExif:true,DecodeMode:RawDecodeMode.FastPreview);
   var decoded=await native.DecodeAsync(path,options);decodes++;decodeMs=watch.Elapsed.TotalMilliseconds;watch.Restart();
   await using(var stream=new FileStream(output,FileMode.CreateNew,FileAccess.Write,FileShare.None)){await new WpfJpegEncoder().EncodeAsync(decoded,stream,options);await stream.FlushAsync();}
   encodeMs=watch.Elapsed.TotalMilliseconds;
   using var stream2=File.OpenRead(output);var decoder=BitmapDecoder.Create(stream2,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad);var bitmap=decoder.Frames[0];width=bitmap.PixelWidth;height=bitmap.PixelHeight;bitDepth=bitmap.Format.BitsPerPixel;var bytes=new byte[(width*bitDepth+7)/8*height];bitmap.CopyPixels(bytes,(width*bitDepth+7)/8,0);pixelHash=Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
  }else{
   var pipeline=new RawMatchTiff16ProductPipeline(native);var master=await pipeline.DecodeUprightFrozenMasterAsync(path);decodes++;using var image=master.Image;decodeMs=watch.Elapsed.TotalMilliseconds;watch.Restart();
   var stack=new ColorAdjustmentStack([new(Guid.Parse("26b62a90-26b6-4e00-8000-000000000001"),ColorStudioNodeType.BasicTone,"Exposure",NumericParameters:new Dictionary<string,double>{{"exposure",1.25}})]);
   await pipeline.ExportAsync(master,output,null,stack);encodeMs=watch.Elapsed.TotalMilliseconds;
   using var stream=File.OpenRead(output);var read=TiffReadBack.Read(stream);width=read.Width;height=read.Height;bitDepth=read.BitsPerSample;
   pixelHash=PixelHash(read.Rgb48Samples);
  }
  if(Hash(path)!=originals[label]||Hash(source[label])!=originals[label])throw new Exception("Original modified");
  var record=new Output(label,copy,decodeMs,encodeMs,Hash(output),pixelHash,width,height,bitDepth,new FileInfo(output).Length);entries.Add(record);Console.WriteLine($"{args[1]} {format} {label}{copy}: decode {decodeMs:F1} encode {encodeMs:F1}");
 }
 var after=ReadIo();records.Add(new{format,elapsedMs=all.Elapsed.TotalMilliseconds,cpuMs=(process.TotalProcessorTime-cpu).TotalMilliseconds,allocatedBytes=GC.GetTotalAllocatedBytes()-allocations,gcCollections=new[]{GC.CollectionCount(0)-beforeGc[0],GC.CollectionCount(1)-beforeGc[1],GC.CollectionCount(2)-beforeGc[2]},readBytes=after.Read-io.Read,writeBytes=after.Write-io.Write,outputs=entries});
 Save();
}
// Reuse a single real frozen RAW master for cancelled export, retry, and repeat.
var frozenPipeline=new RawMatchTiff16ProductPipeline(native);var frozen=await frozenPipeline.DecodeUprightFrozenMasterAsync(source["B"]);decodes++;

using(frozen.Image){
 var stack=new ColorAdjustmentStack([new(Guid.Parse("26b62a90-26b6-4e00-8000-000000000001"),ColorStudioNodeType.BasicTone,"Exposure",NumericParameters:new Dictionary<string,double>{{"exposure",1.25}})]);
 var destination=Path.Combine(outputs,"cancelled.tif");using var cancellation=new CancellationTokenSource();var elapsed=Stopwatch.StartNew();long requestedTicks=0;var requestTask=Task.Run(async()=>{await Task.Delay(50);requestedTicks=Stopwatch.GetTimestamp();cancellation.Cancel();});bool wasCancelled=false;
 try{await frozenPipeline.ExportAsync(frozen,destination,null,stack,cancellation.Token);}catch(OperationCanceledException){wasCancelled=true;}
 var returned=Stopwatch.GetTimestamp();await requestTask;var partialExists=File.Exists(destination);var temporaryCount=Directory.GetFiles(outputs,"*.tmp").Length;
 var retry=Path.Combine(outputs,"retry.tif");var retried=Stopwatch.StartNew();await frozenPipeline.ExportAsync(frozen,retry,null,stack);var retryMs=retried.Elapsed.TotalMilliseconds;
 var repeated=Path.Combine(outputs,"repeat.tif");await frozenPipeline.ExportAsync(frozen,repeated,null,stack);
 var reference=formatResults["TIFF16"].First(x=>x.label=="B");var same=Hash(retry)==Hash(repeated)&&Hash(retry)==reference.fileSha256;
 cancellationResult=new{cancelRequestedAfterMs=50,cancelled=wasCancelled,cancelLatencyMs=requestedTicks>0?(returned-requestedTicks)*1000d/Stopwatch.Frequency:(double?)null,elapsedMs=elapsed.Elapsed.TotalMilliseconds,committedOutputAfterCancel=partialExists,remainingTmpFiles=temporaryCount,retryMs,retryRepeatAndBatchBytesEqual=same,retrySha256=Hash(retry),frozenMasterDecodeCalls=1,exportCalls=3};
 if(!wasCancelled||partialExists||!same)throw new Exception("Cancellation/retry invariant failed");
}
Volatile.Write(ref monitoring,false);monitor.Join();Save();
void Save()=>File.WriteAllText(Path.Combine(root,"RESULT.json"),JsonSerializer.Serialize(new{label=args[1],coreSha256=Hash(typeof(LibRawDecoder).Assembly.Location),desktopEncoderSha256=Hash(typeof(WpfJpegEncoder).Assembly.Location),native=capability,distinctAuthorizedOriginals=2,independentCopiesPerFormat=6,sourceSha256=originals,decodeCalls=decodes,formats=records,privatePeakBytes=peakPrivate,workingSetPeakBytes=peakWs,memorySampleCount=memorySamples.Count,limitBytes=2L*1024*1024*1024,scope="Published LibRaw/JPEG encoder and TIFF16 product services; no ordinary UI, no task queue, no customer server.",cancellation=cancellationResult},new JsonSerializerOptions{WriteIndented=true}));
static string Hash(string path){using var stream=File.OpenRead(path);return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();}
static string PixelHash(ReadOnlyMemory<ushort> pixels)=>Convert.ToHexString(SHA256.HashData(MemoryMarshal.AsBytes(pixels.Span))).ToLowerInvariant();
static Io ReadIo(){GetProcessIoCounters(Process.GetCurrentProcess().Handle,out var counters);return counters;}
[DllImport("kernel32")]static extern bool GetProcessIoCounters(nint process,out Io counters);
[StructLayout(LayoutKind.Sequential)]struct Io{public ulong A,B,C,Read,Write,F;}
record Output(string label,int copy,double decodeMs,double encodeMs,string fileSha256,string pixelSha256,int width,int height,int bits,long bytes);
