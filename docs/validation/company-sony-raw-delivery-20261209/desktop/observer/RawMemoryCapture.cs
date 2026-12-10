using System.Collections;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

internal static class RawMemoryCapture
{
    private static readonly Stopwatch Clock = Stopwatch.StartNew();
    private static readonly ConditionalWeakTable<object, BufferIdentity> Identities = new();
    private static int nextBufferId;
    private static string? previousHolders;

    private sealed record BufferIdentity(int Id);
    private sealed record Buffer(string Owner, int Id, int Width, int Height, int? Orientation, long PixelBytes, string Layout);

    internal static void Start(string root)
    {
        if (Environment.GetEnvironmentVariable("SONY_MEMORY_PROFILE") != "1") return;
        var pid = Environment.ProcessId;
        new Thread(() => SampleProcess(root, pid)) { IsBackground = true }.Start();
        new Thread(() =>
        {
            while (Application.Current is null) Thread.Sleep(20);
            var dispatcher = Application.Current.Dispatcher;
            dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
            {
                var timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(100) };
                timer.Tick += (_, _) => CaptureHolders(root, pid);
                timer.Start();
            });
        }) { IsBackground = true }.Start();
    }

    private static void SampleProcess(string root, int pid)
    {
        using var process = Process.GetCurrentProcess();
        using var log = File.CreateText(Path.Combine(root, $"memory-process-{pid}.jsonl"));
        while (true)
        {
            var utc = DateTimeOffset.UtcNow;
            process.Refresh();
            var gc = GC.GetGCMemoryInfo();
            log.WriteLine(JsonSerializer.Serialize(new
            {
                utc, elapsedMs = Clock.Elapsed.TotalMilliseconds, pid,
                privateBytes = process.PrivateMemorySize64, workingSetBytes = process.WorkingSet64,
                peakWorkingSetBytes = process.PeakWorkingSet64, managedEstimatedLiveBytes = GC.GetTotalMemory(false),
                managedCommittedAtLastGc = gc.TotalCommittedBytes, managedHeapAtLastGc = gc.HeapSizeBytes,
                managedFragmentedAtLastGc = gc.FragmentedBytes, totalAllocatedBytes = GC.GetTotalAllocatedBytes(),
                gen0 = GC.CollectionCount(0), gen1 = GC.CollectionCount(1), gen2 = GC.CollectionCount(2)
            }));
            log.Flush();
            Thread.Sleep(85);
        }
    }

    private static object? Property(object? instance, string name) => instance?.GetType().GetProperty(name)?.GetValue(instance);
    private static object? Field(object? instance, string name) => instance?.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(instance);

    private static void CaptureHolders(string root, int pid)
    {
        var view = Application.Current.MainWindow;
        var shell = view?.DataContext;
        var workspace = Property(shell, "ReferenceColorPage");
        if (workspace is null) return;

        var buffers = new List<Buffer>();
        var masters = new List<(string Source, Guid? Generation, int? FloatBufferId)>();
        void Describe(string owner, object? item)
        {
            if (item is BitmapSource bitmap)
            {
                var bits = bitmap.Format.BitsPerPixel;
                buffers.Add(new(owner, Identity(bitmap), bitmap.PixelWidth, bitmap.PixelHeight, null,
                    ((long)bitmap.PixelWidth * bits + 7) / 8 * bitmap.PixelHeight, bitmap.Format.ToString()));
                return;
            }
            if (Property(item, "Image") is { } pixels)
            {
                if (Property(item, "SourcePath") is string path)
                    masters.Add((Path.GetRelativePath(root, path), Property(item, "DecodeGenerationId") as Guid?, Identity(pixels)));
                item = pixels;
            }
            if (Property(item, "Rgb32") is ReadOnlyMemory<float> samples && samples.Length > 0)
                buffers.Add(new(owner, Identity(item!), (int)Property(item, "Width")!, (int)Property(item, "Height")!,
                    Convert.ToInt32(Property(item, "Orientation")), (long)samples.Length * sizeof(float), "RGB float32"));
        }

        if (Property(workspace, "Targets") is IEnumerable targets)
        {
            foreach (var target in targets)
            {
                var path = Path.GetRelativePath(root, (string)Property(target, "Path")!);
                Describe(path + ".RawMaster", Property(target, "RawMaster"));
                Describe(path + ".LinearRawMaster", Property(target, "LinearRawMaster"));
            }
        }

        var editor = Property(workspace, "Editor");
        foreach (var field in new[] { "_source", "_interactiveSource", "_matchedImage", "_rawPreviewMaster", "_interactiveRawMaster", "_frozenRawMaster", "_fullRawDisplay" })
            Describe("Editor." + field, Field(editor, field));
        Describe("Workspace.TargetImage", Property(workspace, "TargetImage"));
        var page = Property(shell, "CurrentPage");
        var activePath = Property(Property(workspace, "ActiveTarget"), "Path") is string active ? Path.GetRelativePath(root, active) : null;
        var state = new { page, activePath, rawMasters = masters.Distinct().Select(m => new { m.Source, m.Generation, m.FloatBufferId }), buffers };
        var fingerprint = JsonSerializer.Serialize(state);
        if (fingerprint == previousHolders) return;
        previousHolders = fingerprint;
        File.AppendAllText(Path.Combine(root, $"memory-images-{pid}.jsonl"), JsonSerializer.Serialize(new
        {
            utc = DateTimeOffset.UtcNow, elapsedMs = Clock.Elapsed.TotalMilliseconds, pid, state
        }) + "\n");
    }

    private static int Identity(object item) => Identities.GetValue(item, _ => new(Interlocked.Increment(ref nextBufferId))).Id;
}
