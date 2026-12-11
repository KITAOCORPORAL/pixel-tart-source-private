using System.Security.Cryptography;
using System.Runtime.InteropServices;
using System.Text.Json;
using RAWSelectionAssistant.Core.Services.Color;
using RAWSelectionAssistant.Core.Services.Projects;
using RAWSelectionAssistant.Core.Services.RawToJpeg;
using RAWSelectionAssistant.Services;

if (args.Length != 3) throw new ArgumentException("Supply an original ARW, a distinct reference ARW and an output receipt.");
var pipeline = new RawMatchTiff16ProductPipeline(new LibRawDecoder());
var master = await pipeline.DecodeFrozenMasterAsync(args[0]);
using var full = master.Image;
using var reference = await pipeline.DecodeViewingProxyAsync(args[1], 320);
using var proxy = pipeline.PreviewMaster(full, 320);
var resolver = new MatchV4BackendResolver();
var settings = new ReferenceMatchV4Settings(MaximumRepresentativeSamples: 256, SinkhornIterations: 24);
using var file = File.OpenRead(args[1]);
var refHash = Convert.ToHexString(SHA256.HashData(file));
if (refHash == master.SourceSha256) throw new InvalidDataException("Need two different RAW inputs.");
var analysis = resolver.Executor.Resolve(master, reference, refHash, settings);
var session = new MatchV4ProductSession(resolver.Executor, master, analysis);
var cpuSession = resolver.Executor.CreateSession(master, reference, refHash, settings, MatchV4ExecutionMode.Cpu);
const double strength = .72;
var baseline = await session.PreviewAsync(proxy, strength, false, MatchV4ExecutionMode.Cpu);
using var baselinePixels = baseline.Pixels;
var allCpu = await cpuSession.PreviewAsync(proxy, strength, false, MatchV4ExecutionMode.Cpu);
using var allCpuPixels = allCpu.Pixels;
var auto = await session.PreviewAsync(proxy, strength, false, MatchV4ExecutionMode.Auto);
using var autoPixels = auto.Pixels;
var rows = new List<object>();
void Compare(string route, ReferenceMatchV4HighPrecisionResult actual, HighBitDepthImageBuffer expected, bool exact)
{
    var metrics = ClosureMetrics.Compare(expected, actual.Pixels);
    if (!metrics.Pass || (exact && metrics.Max != 0) || actual.ProcessingGenerationId != master.ProcessingGenerationId ||
        actual.Pixels.WorkingColorSpace != expected.WorkingColorSpace || actual.Pixels.Orientation != expected.Orientation)
        throw new InvalidDataException($"{route} diverged from CPU or source metadata: {JsonSerializer.Serialize(metrics)}");
    static string Hash(HighBitDepthImageBuffer b) => Convert.ToHexString(SHA256.HashData(MemoryMarshal.AsBytes(b.Rgb32.Span)));
    rows.Add(new { route, backend=actual.Backend.ToString(), actual.UsedCpuFallback, failure=actual.GpuFailure?.ToString(),
        stage=actual.FallbackStage.ToString(), actual.TransformHash, actual.ProcessingGenerationId, cpuSHA256=Hash(expected),
        actualSHA256=Hash(actual.Pixels), metrics });
}
Compare("Auto vs CPU pixel execution, same resolved transform",auto,baselinePixels,false);
Compare("Auto vs independent CPU analysis and CPU pixels",auto,allCpuPixels,false);
foreach (var failure in new[] {"unavailable", "dispatch", "allocation"})
{
    var gpu = new FaultAtPixelStage(failure);
    var executor = new MatchV4ProductExecutor(pixelExecutor:new MatchV4PixelExecutor(new MatchV4CpuPixelBackend(),gpu));
    var replay = new MatchV4ProductSession(executor,master,analysis);
    var fallback = await replay.PreviewAsync(proxy,strength,false,MatchV4ExecutionMode.Auto);
    using var fallbackPixels = fallback.Pixels;
    var reason = failure switch { "unavailable" => GpuFailureReason.BackendUnavailable, "dispatch" => GpuFailureReason.ExecutionFailure, _=>GpuFailureReason.OutOfMemory };
    if (fallback.Backend!=ReferenceMatchV4BackendKind.Cpu || !fallback.UsedCpuFallback || fallback.GpuFailure!=reason ||
        fallback.TransformHash!=baseline.TransformHash || gpu.Calls != (failure == "unavailable" ? 0 : 1)) throw new InvalidDataException("CPU fallback reason, transform or GPU dispatch mismatch");
    Compare("Injected GPU " + failure,fallback,baselinePixels,true);
}
var rejected = new List<string>();
foreach (var space in new[]{"Linear sRGB","Linear ProPhoto D50","ACEScg","scRGB","Rec.2100 PQ"})
{
    using var mismatch = new HighBitDepthImageBuffer(proxy.Width,proxy.Height,proxy.Rgb32,"16",space,proxy.Orientation);
    try { await session.PreviewAsync(mismatch,strength,false,MatchV4ExecutionMode.Auto); }
    catch (InvalidDataException e) when (e.Message.Contains("color space and orientation")) {rejected.Add(space);continue;}
    throw new InvalidDataException("Foreign input bypassed the product session colour-space contract: " + space);
}
var report = new {sourceSHA256=master.SourceSha256,referenceSHA256=refHash,master.Width,master.Height,master.Orientation,
    proxyWidth=proxy.Width,proxyHeight=proxy.Height,proxy.SourceBitDepth,proxy.WorkingColorSpace,adapter=resolver.Capability,
    analysisBackend=analysis.Backend.ToString(),analysis.UsedCpuFallback, rows, rejectedInputDomainLabels=rejected };
File.WriteAllText(args[2],JsonSerializer.Serialize(report,new JsonSerializerOptions{WriteIndented=true})+"\n");

// A deterministic fault at the existing IMatchV4PixelBackend seam. No image processing here.
sealed class FaultAtPixelStage(string failure) : IMatchV4PixelBackend
{
    public int Calls { get; private set; }
    public ReferenceMatchV4BackendKind Kind => ReferenceMatchV4BackendKind.Gpu;
    public bool IsAvailable => failure != "unavailable";
    public Task<MatchV4PixelExecutionResult> ExecuteAsync(HighBitDepthImageBuffer source,MatchV4ResolvedTransform transform,CancellationToken token=default)
    {
        Calls++;
        if (failure=="allocation") throw new OutOfMemoryException("Simulated allocation failure");
        throw new InvalidOperationException("Simulated dispatch failure");
    }
}
