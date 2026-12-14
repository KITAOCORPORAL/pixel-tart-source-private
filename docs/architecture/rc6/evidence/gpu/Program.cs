using System.IO;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using PixelTart.MatchV4.Dx12;
using RAWSelectionAssistant.Core.Services.Color;
using RAWSelectionAssistant.Core.Services.Export;
using RAWSelectionAssistant.Core.Services.Projects;
using RAWSelectionAssistant.Core.Services.RawToJpeg;
using RAWSelectionAssistant.Services;

if(args.Length is not(3 or 4))throw new ArgumentException("Target ARW, distinct reference ARW, fresh output JSON required");
if(File.Exists(args[2]))throw new IOException("Do not overwrite evidence");
var rows=new List<object>();var sessionRows=new List<object>();var fallbackRows=new List<object>();var cancelRows=new List<object>();
var process=Process.GetCurrentProcess();var cpuStart=process.TotalProcessorTime;long peakPrivate=0,peakWorking=0;
using var memorySampler=new Timer(_=>{try{process.Refresh();InterlockedExtensions.Max(ref peakPrivate,process.PrivateMemorySize64);InterlockedExtensions.Max(ref peakWorking,process.WorkingSet64);}catch{}},null,0,20);
var clock=Stopwatch.StartNew();var backend=new Dx12ColorMatchComputeBackend();var capability=backend.Capability;var deviceMs=clock.Elapsed.TotalMilliseconds;
if(!backend.IsAvailable)throw new InvalidOperationException("Real DX12 hardware required: "+capability.FailureReason);
Console.WriteLine("PROBE_PID="+Environment.ProcessId);Console.WriteLine("Adapter "+capability.AdapterName);
var decoder=new RawMatchTiff16ProductPipeline(new LibRawDecoder());clock.Restart();var master=await decoder.DecodeFrozenMasterAsync(args[0]);using var masterPixels=master.Image;var decodeMs=clock.Elapsed.TotalMilliseconds;
clock.Restart();using var reference=await decoder.DecodeViewingProxyAsync(args[1],320);var referenceDecodeMs=clock.Elapsed.TotalMilliseconds;var referenceHash=Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(args[1])));if(referenceHash==master.SourceSha256)throw new InvalidDataException("Distinct source required");
var settings=new ReferenceMatchV4Settings(MaximumRepresentativeSamples:256,SinkhornIterations:24,TileSize:512);
var resolver=new MatchV4BackendResolver();clock.Restart();var analysis=resolver.Executor.Resolve(master,reference,referenceHash,settings);var analysisMs=clock.Elapsed.TotalMilliseconds;
var session=new MatchV4ProductSession(resolver.Executor,master,analysis);var transform=analysis.Transform.WithExecution(.72,false);var cpuBackend=new MatchV4CpuPixelBackend();
if(args.Length==4&&args[3] is "full" or "stream")
{
    var bounded=args[3]=="stream";var fullRows=new List<object>();var outputRoot=Path.GetDirectoryName(Path.GetFullPath(args[2]))!;
    for(int repeat=0;repeat<(bounded?1:2);repeat++)
    {
        clock.Restart();var cpu=await session.ProcessFullResolutionAsync(.72,false,MatchV4ExecutionMode.Cpu);double cpuMs=clock.Elapsed.TotalMilliseconds;
        using var c=cpu.Pixels;clock.Restart();var gpu=await session.ProcessFullResolutionAsync(.72,false,MatchV4ExecutionMode.Auto);double gpuMs=clock.Elapsed.TotalMilliseconds;using var g=gpu.Pixels;
        var metrics=bounded?CompareBanded(c,g):ClosureMetrics.Compare(c,g);if(!metrics.Pass||gpu.Backend!=ReferenceMatchV4BackendKind.Gpu||cpu.TransformHash!=gpu.TransformHash)throw new InvalidDataException("Full resolution parity failed");
        var cpuPixelHash=Hash(c);var gpuPixelHash=Hash(g);object? tiff=null;
        if(repeat==0)
        {
            var cp=Path.Combine(outputRoot,(bounded?"stream":"full")+"-cpu.tif");var gp=Path.Combine(outputRoot,(bounded?"stream":"full")+"-gpu.tif");clock.Restart();await AtomicTiffWriter.WriteRgb48Async(cp,c,new(TiffBitDepth.Sixteen,Software:"Guangjing RC6 GPU probe",Orientation:c.Orientation),overwrite:false);var cpuEncodeMs=clock.Elapsed.TotalMilliseconds;clock.Restart();await AtomicTiffWriter.WriteRgb48Async(gp,g,new(TiffBitDepth.Sixteen,Software:"Guangjing RC6 GPU probe",Orientation:g.Orientation),overwrite:false);var gpuEncodeMs=clock.Elapsed.TotalMilliseconds;
            using var cs=File.OpenRead(cp);using var gs=File.OpenRead(gp);object readback;if(bounded){c.Dispose();g.Dispose();readback=CompareTiffStreams(cs,gs);}else{var cr=TiffReadBack.Read(cs);var gr=TiffReadBack.Read(gs);readback=ClosureMetrics.Tiff(cr,gr);}var result=JsonSerializer.SerializeToElement(readback);if(!result.GetProperty("pass").GetBoolean()||!result.GetProperty("orientationEqual").GetBoolean()||!result.GetProperty("iccEqual").GetBoolean())throw new InvalidDataException("TIFF16 existing gate failed");tiff=new{cpuEncodeMs,gpuEncodeMs,readback,cpuHash=FileHash(cp),gpuHash=FileHash(gp)};
        }
        fullRows.Add(new{repeat,cpuMs,gpuMs,metrics,tiff,cpuHash=cpuPixelHash,gpuHash=gpuPixelHash,cpu.TransformHash,gpu.ProcessingGenerationId});Console.WriteLine($"Full repeat={repeat} cpu={cpuMs:F1} gpu={gpuMs:F1} max={metrics.Max:R}");
    }
    await master.ValidateSourceAsync();process.Refresh();await File.WriteAllTextAsync(args[2],JsonSerializer.Serialize(new{date="2026-12-14",status=peakPrivate<2L*1024*1024*1024?"PASS":"PARTIAL_RESOURCE_LIMIT_EXCEEDED",scope="Full product-session pixel execution then existing TIFF16 encoder/readback; ICC bytes empty on both probe exports, not general ICC proof",capability,deviceMs,decodeMs,analysisMs,source=new{master.SourceSha256,master.Width,master.Height,master.Orientation,master.Image.WorkingColorSpace},referenceHash,settings,fullRows,resources=new{peakPrivateBytes=Interlocked.Read(ref peakPrivate),peakWorkingSetBytes=Interlocked.Read(ref peakWorking),process.PeakWorkingSet64,cpuSeconds=(process.TotalProcessorTime-cpuStart).TotalSeconds,twoGiBGuardRespected=peakPrivate<2L*1024*1024*1024}},new JsonSerializerOptions{WriteIndented=true}));Console.WriteLine("GPU_FULL_PASS");return;
}
foreach(int edge in new[]{320,800,1600})
{
    using var proxy=decoder.PreviewMaster(master.Image,edge);using var oracle=(await cpuBackend.ExecuteAsync(proxy,transform)).Pixels;
    for(int repeat=0;repeat<6;repeat++)
    {
        double cpuMs=0,gpuMs=0;MatchV4PixelExecutionResult? cpu=null,gpu=null;
        async Task Cpu(){clock.Restart();cpu=await cpuBackend.ExecuteAsync(proxy,transform);cpuMs=clock.Elapsed.TotalMilliseconds;}
        async Task Gpu(){clock.Restart();gpu=await ((IMatchV4PixelBackend)backend).ExecuteAsync(proxy,transform);gpuMs=clock.Elapsed.TotalMilliseconds;}
        if(repeat%2==0){await Cpu();await Gpu();}else{await Gpu();await Cpu();}
        using var c=cpu!.Pixels;using var g=gpu!.Pixels;var metrics=ClosureMetrics.Compare(c,g);if(!metrics.Pass)throw new InvalidDataException("CPU/GPU numerical gate failed");
        rows.Add(new{edge,repeat,cold=repeat==0,proxy.Width,proxy.Height,cpuMs,gpuMs,uploadMs=gpu.UploadTime.TotalMilliseconds,computeMs=gpu.ComputeTime.TotalMilliseconds,readbackMs=gpu.ReadbackTime.TotalMilliseconds,classificationMs=gpu.ClassificationTime.TotalMilliseconds,gpu.TileCount,metrics,cpuHash=Hash(c),gpuHash=Hash(g),sourceBitDepth=proxy.SourceBitDepth,proxy.WorkingColorSpace,proxy.Orientation});
        Console.WriteLine($"edge={edge} repeat={repeat} cpu={cpuMs:F2} gpu={gpuMs:F2} max={metrics.Max:R}");
    }
    foreach(var mode in new[]{MatchV4ExecutionMode.Cpu,MatchV4ExecutionMode.Auto})for(int repeat=0;repeat<4;repeat++)
    {
        clock.Restart();var result=await session.PreviewAsync(proxy,.72,false,mode);var kernelAndSourceValidationMs=clock.Elapsed.TotalMilliseconds;using var pixels=result.Pixels;
        clock.Restart();var bitmap=RawDisplayBitmapAdapter.ToBitmap(pixels.ToVisualRgb24());var bitmapMs=clock.Elapsed.TotalMilliseconds;
        var metrics=ClosureMetrics.Compare(oracle,pixels);if(!metrics.Pass||result.TransformHash!=transform.TransformHash||result.ProcessingGenerationId!=master.ProcessingGenerationId||mode==MatchV4ExecutionMode.Auto&&result.Backend!=ReferenceMatchV4BackendKind.Gpu)throw new InvalidDataException("Session identity/parity failed");
        sessionRows.Add(new{edge,repeat,mode=mode.ToString(),backend=result.Backend.ToString(),result.UsedCpuFallback,failure=result.GpuFailure?.ToString(),kernelAndSourceValidationMs,bitmapMs,throughBitmapMs=kernelAndSourceValidationMs+bitmapMs,bitmap.IsFrozen,bitmap.PixelWidth,bitmap.PixelHeight,metrics,result.TransformHash,result.ProcessingGenerationId});
    }
    if(edge==800)
    {
        foreach(var failure in new[]{"unavailable","dispatch","allocation"})
        {
            var fault=new FaultAtPixelStage(failure);var executor=new MatchV4ProductExecutor(pixelExecutor:new MatchV4PixelExecutor(cpuBackend,fault));var fallbackSession=new MatchV4ProductSession(executor,master,analysis);var result=await fallbackSession.PreviewAsync(proxy,.72,false,MatchV4ExecutionMode.Auto);using var p=result.Pixels;var metrics=ClosureMetrics.Compare(oracle,p);var reason=failure switch{"unavailable"=>GpuFailureReason.BackendUnavailable,"dispatch"=>GpuFailureReason.ExecutionFailure,_=>GpuFailureReason.OutOfMemory};if(metrics.Max!=0||!result.UsedCpuFallback||result.Backend!=ReferenceMatchV4BackendKind.Cpu||result.GpuFailure!=reason||result.TransformHash!=transform.TransformHash)throw new InvalidDataException("Fallback contract failed");fallbackRows.Add(new{failure,actualReason=result.GpuFailure.ToString(),result.UsedCpuFallback,backend=result.Backend.ToString(),fault.Calls,metrics,exact=true});
        }
        foreach(var mode in new[]{MatchV4ExecutionMode.Cpu,MatchV4ExecutionMode.Auto})
        {
            using var cancel=new CancellationTokenSource();cancel.Cancel();bool cancelled=false;clock.Restart();try{var r=await session.PreviewAsync(proxy,.72,false,mode,cancel.Token);r.Pixels.Dispose();}catch(OperationCanceledException){cancelled=true;}cancelRows.Add(new{kind="pre-cancelled product session",mode=mode.ToString(),cancelled,latencyMs=clock.Elapsed.TotalMilliseconds});if(!cancelled)throw new InvalidDataException("Cancellation not propagated");
        }
    }
    await Save(false);
}
using(var cancel=new CancellationTokenSource())
{
    var started=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);var task=Task.Run(async()=>{started.SetResult();var r=await ((IMatchV4PixelBackend)backend).ExecuteAsync(master.Image,transform,cancel.Token);r.Pixels.Dispose();});await started.Task;await Task.Delay(2);var watch=Stopwatch.StartNew();cancel.Cancel();bool cancelled=false;try{await task;}catch(OperationCanceledException){cancelled=true;}cancelRows.Add(new{kind="in-flight real GPU full-image tiled dispatch",cancelled,latencyMs=watch.Elapsed.TotalMilliseconds,limitation="Cancellation observed between host tiles; no kernel preemption claim"});if(!cancelled)throw new InvalidDataException("In-flight cancel did not interrupt work");
}
var rejected=new List<string>();using(var p=decoder.PreviewMaster(master.Image,320))foreach(var space in new[]{"Linear sRGB","Linear ProPhoto D50","ACEScg","scRGB","Rec.2100 PQ"})
{
    using var mismatch=new HighBitDepthImageBuffer(p.Width,p.Height,p.Rgb32,"16",space,p.Orientation);try{var r=await session.PreviewAsync(mismatch,.72,false,MatchV4ExecutionMode.Auto);r.Pixels.Dispose();}catch(InvalidDataException e)when(e.Message.Contains("color space and orientation")){rejected.Add(space);continue;}throw new InvalidDataException("Foreign input accepted");
}
await master.ValidateSourceAsync();if(referenceHash!=Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(args[1]))))throw new InvalidDataException("Reference changed");await Save(true,rejected);Console.WriteLine("GPU_PROBE_PASS");
async Task Save(bool complete,IReadOnlyList<string>? rejected=null)
{
    process.Refresh();var report=new{date="2026-12-14",status=complete?"PASS":"IN_PROGRESS",pid=Environment.ProcessId,capability,deviceMs,decodeMs,referenceDecodeMs,analysisMs,source=new{master.SourceSha256,master.Width,master.Height,master.Orientation,master.Image.WorkingColorSpace,master.Image.SourceBitDepth,bytes=master.Image.Rgb32.Length*4L},referenceHash,settings,analysisBackend=analysis.Backend.ToString(),analysis.UsedCpuFallback,transformHash=transform.TransformHash,rows,sessionRows,fallbackRows,cancelRows,rejected,resources=new{peakPrivateBytes=Interlocked.Read(ref peakPrivate),peakWorkingSetBytes=Interlocked.Read(ref peakWorking),process.PeakWorkingSet64,cpuSeconds=(process.TotalProcessorTime-cpuStart).TotalSeconds,twoGiBGuardRespected=peakPrivate<2L*1024*1024*1024},scope="Actual RTX DX12 compute and WPF frozen BitmapSource creation; no Dispatcher, screen draw or monitor photon measurement. Raw source SHA validated before each product session invocation."};await File.WriteAllTextAsync(args[2],JsonSerializer.Serialize(report,new JsonSerializerOptions{WriteIndented=true}));
}
static PixelMetrics CompareBanded(HighBitDepthImageBuffer a,HighBitDepthImageBuffer b)
{
    double sum=0,max=-1,p95=0,p99=0;long[] counts=new long[5];int nonFinite=0,x=0,y=0;bool pass=true;
    for(int top=0;top<a.Height;top+=32){int h=Math.Min(32,a.Height-top);using var aa=new HighBitDepthImageBuffer(a.Width,h,a.Rgb32.Slice(top*a.Width*3,h*a.Width*3));using var bb=new HighBitDepthImageBuffer(b.Width,h,b.Rgb32.Slice(top*b.Width*3,h*b.Width*3));var m=ClosureMetrics.Compare(aa,bb);sum+=m.Mean*aa.Rgb32.Length;p95=Math.Max(p95,m.P95);p99=Math.Max(p99,m.P99);if(m.Max>max){max=m.Max;x=m.MaxX;y=m.MaxY+top;}for(int i=0;i<5;i++)counts[i]+=m.Counts[i];nonFinite+=m.NonFinite;pass&=m.Pass;}
    return new(pass,sum/a.Rgb32.Length,p95,p99,max,counts,x,y,nonFinite);
}
static object CompareTiffStreams(Stream a,Stream b)
{
    var ca=TiffStreamValidator.Validate(a);var cb=TiffStreamValidator.Validate(b);if(ca.Width!=cb.Width||ca.Height!=cb.Height||ca.BitsPerSample!=16||cb.BitsPerSample!=16)throw new InvalidDataException("TIFF dimensions/precision");b.Position=b.Length-cb.PixelBytes;var other=new byte[ca.Width*6];long equal=0,one=0;int max=0;double sum=0,deSum=0,deMax=0;
    TiffStreamValidator.Validate(a,inspectRow:(_,row)=>{b.ReadExactly(other);var aa=MemoryMarshal.Cast<byte,ushort>(row.Span);var bb=MemoryMarshal.Cast<byte,ushort>(other.AsSpan());for(int p=0;p<ca.Width;p++){int pm=0;for(int c=0;c<3;c++){int i=p*3+c,d=Math.Abs(aa[i]-bb[i]);pm=Math.Max(pm,d);sum+=d;}if(pm==0)equal++;if(pm<=1)one++;max=Math.Max(max,pm);int o=p*3;var x=OklabColorSpace.FromSrgb(aa[o]/65535f,aa[o+1]/65535f,aa[o+2]/65535f);var y=OklabColorSpace.FromSrgb(bb[o]/65535f,bb[o+1]/65535f,bb[o+2]/65535f);double de=Math.Sqrt(Math.Pow(x.L-y.L,2)+Math.Pow(x.A-y.A,2)+Math.Pow(x.B-y.B,2));deSum+=de;deMax=Math.Max(deMax,de);}});
    return new{pass=max<=1,gate="max code delta <= 1; orientation and ICC identical",exactPixelRatio=equal/(double)(ca.Width*ca.Height),withinOneCodeRatio=one/(double)(ca.Width*ca.Height),maxCodeDelta=max,meanRgbCodeDelta=sum/(ca.Width*ca.Height*3),meanOklabDeltaE=deSum/(ca.Width*ca.Height),maxOklabDeltaE=deMax,orientationEqual=ca.Orientation==cb.Orientation,iccEqual=ca.IccProfile.AsSpan().SequenceEqual(cb.IccProfile),BitsPerSample=ca.BitsPerSample,SamplesPerPixel=3,scope="Streamed full rows; same RGB16 error gate; no full-image readback buffers"};
}
static string FileHash(string path){using var stream=File.OpenRead(path);return Convert.ToHexString(SHA256.HashData(stream));}
static string Hash(HighBitDepthImageBuffer b)=>Convert.ToHexString(SHA256.HashData(MemoryMarshal.AsBytes(b.Rgb32.Span)));
sealed class FaultAtPixelStage(string failure):IMatchV4PixelBackend
{
    public int Calls{get;private set;}public ReferenceMatchV4BackendKind Kind=>ReferenceMatchV4BackendKind.Gpu;public bool IsAvailable=>failure!="unavailable";
    public Task<MatchV4PixelExecutionResult> ExecuteAsync(HighBitDepthImageBuffer source,MatchV4ResolvedTransform transform,CancellationToken token=default){Calls++;if(failure=="allocation")throw new OutOfMemoryException("Isolated injection");throw new InvalidOperationException("Isolated injection");}
}
static class InterlockedExtensions{public static void Max(ref long location,long value){long old;do{old=Interlocked.Read(ref location);if(old>=value)return;}while(Interlocked.CompareExchange(ref location,value,old)!=old);}}
