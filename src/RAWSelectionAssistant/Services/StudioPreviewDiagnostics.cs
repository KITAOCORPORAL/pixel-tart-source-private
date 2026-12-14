using System.Diagnostics;
using System.Threading;
using RAWSelectionAssistant.Core.Services.Projects;
namespace RAWSelectionAssistant.Services;

/// <summary>Opt-in measurements only: no timers, captures or allocations per pixel.</summary>
public static class StudioPreviewDiagnostics
{
    private static readonly AsyncLocal<Capture?> Current = new();
    private static readonly System.Collections.Concurrent.ConcurrentQueue<object> Trace = new();
    private static readonly string? TraceDirectory = Environment.GetEnvironmentVariable("PIXEL_TART_ISOLATED_RUNTIME") == "1"
        ? Environment.GetEnvironmentVariable("GUANGJING_PREVIEW_TRACE") : null;
    static StudioPreviewDiagnostics()
    {
        if (TraceDirectory is null) return;
        AppDomain.CurrentDomain.ProcessExit += (_, _) =>
        {
            try
            {
                Directory.CreateDirectory(TraceDirectory);
                File.WriteAllLines(Path.Combine(TraceDirectory, $"preview-{Environment.ProcessId}.jsonl"), Trace.Select(x => System.Text.Json.JsonSerializer.Serialize(x)));
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException) { }
        };
    }
    public static void Mark(string stage)
    {
        if (TraceDirectory is not null && Trace.Count < 20000)
            Trace.Enqueue(new { stage, ticks = Stopwatch.GetTimestamp(), frequency = Stopwatch.Frequency, thread = Environment.CurrentManagedThreadId });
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
    public static IDisposable Measure(string stage) => Current.Value is {} capture ? new Measurement(capture,stage) : TraceDirectory is not null ? new TraceMeasurement(stage) : Empty.Instance;
    private sealed class TraceMeasurement(string stage) : IDisposable
    {
        private readonly long started = Start(stage);
        private static long Start(string stage) { Mark(stage + ":begin"); return Stopwatch.GetTimestamp(); }
        public void Dispose() => Mark(stage + ":end:" + Stopwatch.GetElapsedTime(started).TotalMilliseconds.ToString("F3", System.Globalization.CultureInfo.InvariantCulture));
    }
    private sealed class Measurement(Capture capture,string stage) : IDisposable
    {
        private readonly Stopwatch watch=Stopwatch.StartNew();
        public void Dispose() { watch.Stop(); capture.Record(stage,watch.Elapsed.TotalMilliseconds); }
    }
    private sealed class Empty : IDisposable { public static readonly Empty Instance=new(); public void Dispose() {} }
}
