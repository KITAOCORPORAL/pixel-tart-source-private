using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Threading;
using RAWSelectionAssistant.Core.Services.Projects;
using RAWSelectionAssistant.Core.Utilities;
namespace RAWSelectionAssistant.Services;

/// <summary>Opt-in measurements only: no timers, captures or allocations per pixel.</summary>
public static class StudioPreviewDiagnostics
{
    private static readonly AsyncLocal<Capture?> Current = new();
    private static readonly object TraceGate = new();
    private static readonly string? TracePath =
        Environment.GetEnvironmentVariable("KITAO_DARKROOM_MEMORY_TRACE") == "1" &&
        Environment.GetEnvironmentVariable("PIXEL_TART_ISOLATED_RUNTIME") == "1" &&
        Path.IsPathFullyQualified(Environment.GetEnvironmentVariable("PIXEL_TART_ISOLATED_RUNTIME_ROOT") ?? "")
            ? Path.Combine(AppDataPaths.Root, "darkroom-memory.jsonl") : null;
    internal static bool TraceEnabled => TracePath is not null;

    internal static void Checkpoint(string stage, long imageBytes = 0)
    {
        if (TracePath is not { } path) return;
        lock (TraceGate)
        {
            try
            {
                using var process = Process.GetCurrentProcess();
                var memory = GC.GetGCMemoryInfo();
                File.AppendAllText(path, JsonSerializer.Serialize(new
                {
                    stage, imageBytes, atUtc = DateTimeOffset.UtcNow, privateBytes = process.PrivateMemorySize64,
                    osPeakWorkingSetBytes = process.PeakWorkingSet64, managedBytes = GC.GetTotalMemory(false),
                    gcCommittedBytes = memory.TotalCommittedBytes, gen2 = GC.CollectionCount(2)
                }) + "\n");
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }
    public sealed record Observation(string Stage, double ElapsedMs, long PrivateBytes, long WorkingSet, long AccountedBytes,double SinceCaptureMs);
    public sealed class Capture : IDisposable
    {
        private readonly Stopwatch clock=Stopwatch.StartNew();
        private readonly Capture? previous;
        private readonly List<Observation> observations = [];
        internal Capture() { previous = Current.Value; }
        public Observation[] Observations { get { lock(observations) return observations.ToArray(); } }
        public void Mark(string name) => Record(name, 0);
        internal void Record(string name, double elapsed)
        {
            using var process=Process.GetCurrentProcess(); process.Refresh();
            lock(observations) observations.Add(new(name,elapsed,process.PrivateMemorySize64,process.WorkingSet64,StudioGlobalResources.AccountedBytes,clock.Elapsed.TotalMilliseconds));
        }
        public void Dispose() { Current.Value=previous; }
    }
    public static Capture Begin() { var capture=new Capture(); Current.Value=capture; return capture; }
    public static IDisposable Measure(string stage) => Current.Value is {} capture ? new Measurement(capture,stage) : Empty.Instance;
    private sealed class Measurement(Capture capture,string stage) : IDisposable
    {
        private readonly Stopwatch watch=Stopwatch.StartNew();
        public void Dispose() { watch.Stop(); capture.Record(stage,watch.Elapsed.TotalMilliseconds); }
    }
    private sealed class Empty : IDisposable { public static readonly Empty Instance=new(); public void Dispose() {} }
}
