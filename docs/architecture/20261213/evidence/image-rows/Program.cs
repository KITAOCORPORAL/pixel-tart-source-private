using System.Diagnostics;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using RAWSelectionAssistant.Core.Services.Color;
using RAWSelectionAssistant.Core.Services.Projects;

internal static class Program
{
 static int Main(string[] args)
 {
  if(args.Length!=4)throw new ArgumentException("width height stack output");
  int w=int.Parse(args[0]),h=int.Parse(args[1]);string kind=args[2],output=args[3];
  if((long)w*h>24_000_000)throw new ArgumentOutOfRangeException("24MP maximum");
  using var process=Process.GetCurrentProcess();bool monitoring=true;long peakPrivate=0,peakWs=0;
  var guard=new Thread(()=>{while(Volatile.Read(ref monitoring)){process.Refresh();peakPrivate=Math.Max(peakPrivate,process.PrivateMemorySize64);peakWs=Math.Max(peakWs,process.WorkingSet64);if(Math.Max(peakPrivate,peakWs)>1700L*1024*1024){File.WriteAllText(output+".guard","Owned RowStudy exceeded 1700MiB");Environment.Exit(90);}Thread.Sleep(10);}}){IsBackground=true};guard.Start();
  try
  {
   var data=new float[checked(w*h*3)];for(int i=0;i<data.Length;i++)data[i]=((i*197L+17)&65535)/65535f;
   using var image=new HighBitDepthImageBuffer(w,h,data,"16","sRGB",8);
   ColorAdjustmentStackNode Node(double ev,bool rich=false)=>new(Guid.NewGuid(),ColorStudioNodeType.BasicTone,"study",NumericParameters:rich?new Dictionary<string,double>{{"exposure",ev},{"highlights",-30},{"shadows",20},{"contrast",15},{"saturation",12},{"vibrance",10}}:new Dictionary<string,double>{{"exposure",ev}});
   var stack=kind switch{"tone"=>new ColorAdjustmentStack([Node(1.25)]),"rich"=>new([Node(1.25,true)]),"double"=>new([Node(1.25),Node(-.5)]),"preset"=>new([new(Guid.NewGuid(),ColorStudioNodeType.Preset,"identity")]),_=>throw new ArgumentException("stack")};
   var beforeAccounting=StudioGlobalResources.AccountedBytes;
   var measurements=new List<object>();string? expected=null;int workers=0;
   // Warm each path on the same small immutable image; no forced GC or full-size output.
   using(var warm=new HighBitDepthImageBuffer(w,Math.Min(16,h),data.AsMemory(0,w*Math.Min(16,h)*3),"16"))
    foreach(var mode in new[]{"before","current"})Run(mode,warm,false);
   for(int repeat=0;repeat<3;repeat++)foreach(var mode in repeat%2==0?new[]{"before","current"}:new[]{"current","before"})measurements.Add(Run(mode,image,true));
   if(StudioGlobalResources.AccountedBytes!=beforeAccounting)throw new InvalidOperationException("work reservations leaked");
   Volatile.Write(ref monitoring,false);guard.Join();process.Refresh();
   var result=new{schema=1,width=w,height=h,stack=kind,logicalProcessors=Environment.ProcessorCount,currentWorkers=workers,outputPixelSha256=expected,allOutputsEqual=true,accountedBefore=beforeAccounting,accountedAfter=StudioGlobalResources.AccountedBytes,peakPrivateBytes=peakPrivate,peakWorkingSetBytes=peakWs,osPeakWorkingSetBytes=process.PeakWorkingSet64,runtime=Environment.Version.ToString(),core=typeof(HighBitDepthImageBuffer).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion,measurements};
   File.WriteAllText(output,JsonSerializer.Serialize(result,new JsonSerializerOptions{WriteIndented=true}));return 0;
   object Run(string mode,HighBitDepthImageBuffer input,bool record)
   {
    long initial=GC.GetTotalAllocatedBytes(false),baseAccounting=StudioGlobalResources.AccountedBytes,peakAccounting=baseAccounting;
    var stopwatch=Stopwatch.StartNew();string digest;
    using(var sha=IncrementalHash.CreateHash(HashAlgorithmName.SHA256))
    {
     using var scope=GraphPixelAllocation.Enter();
     IDisposable owned;Action<int,Memory<byte>> fill;
     if(mode=="before"){var r=RowsBefore.TryCreate(input,stack,CancellationToken.None)!;owned=r;fill=r.FillRow;}
     else{var t=typeof(HighBitDepthImageBuffer).Assembly.GetType("RAWSelectionAssistant.Core.Services.Projects.HighPrecisionExportRows",true)!;var r=t.GetMethod("TryCreate",BindingFlags.Static|BindingFlags.Public)!.Invoke(null,[input,stack,CancellationToken.None])!;owned=(IDisposable)r;fill=t.GetMethod("FillRow")!.CreateDelegate<Action<int,Memory<byte>>>(r);workers=((Array)t.GetField("strips",BindingFlags.Instance|BindingFlags.NonPublic)!.GetValue(r)!).Length;}
     using(owned){var row=new byte[w*6];for(int y=0;y<input.Height;y++){fill(y,row);peakAccounting=Math.Max(peakAccounting,StudioGlobalResources.AccountedBytes);sha.AppendData(row);}}
     digest=Convert.ToHexString(sha.GetHashAndReset());
    }
    stopwatch.Stop();if(record){if(expected is null)expected=digest;else if(expected!=digest)throw new InvalidDataException("pixel mismatch");}
    if(StudioGlobalResources.AccountedBytes!=baseAccounting)throw new InvalidOperationException("work reservations leaked after "+mode);
    return new{mode,elapsedMs=stopwatch.Elapsed.TotalMilliseconds,totalAllocatedBytes=GC.GetTotalAllocatedBytes(false)-initial,peakScratchAccountedBytes=peakAccounting-baseAccounting,pixelSha256=digest};
   }
  }
  finally{Volatile.Write(ref monitoring,false);guard.Join();}
 }
}
