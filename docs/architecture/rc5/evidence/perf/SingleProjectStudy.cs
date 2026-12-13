using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using RAWSelectionAssistant.Core.Models;
using RAWSelectionAssistant.Core.Services;
using RAWSelectionAssistant.Core.Services.Database;

// One local project per database, not N unrelated history cards.
if (args.Length != 2 || Path.Exists(args[0])) throw new ArgumentException("Fresh output and fixture roots required");
var root = Directory.CreateDirectory(args[0]).FullName;
Environment.SetEnvironmentVariable("PIXEL_TART_ISOLATED_RUNTIME", "1");
Environment.SetEnvironmentVariable("PIXEL_TART_ISOLATED_RUNTIME_ROOT", Path.Combine(root, "runtime"));
var rows = new List<object>();
string Digest(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));
foreach (var n in new[] {100, 500, 1000, 5000})
{
    var photos = Path.GetFullPath(Path.Combine(args[1], n.ToString(), "photos"));
    var files = Directory.GetFiles(photos, "*.jpg").Order(StringComparer.OrdinalIgnoreCase).ToArray();
    if (files.Length != n || files.Any(p => Digest(p) != "C6E4EAFEABC0993E8A7795E39213B4A6D9626BB95DFA870D17D290F376F7F713"))
        throw new InvalidDataException("Synthetic JPEG fixture mismatch");
    var path = Path.Combine(root, $"{n}.db");
    var db = new PixelTartDatabase(path);
    if (!(await new DatabaseMigrator(db, new DatabaseBackupService(db, Path.Combine(root, "backups"))).MigrateAsync()).Success)
        throw new InvalidDataException("Fresh database init failed");
    var inputs = files.Select(p => Path.GetFileName(p)!).ToList();
    var project = new PhotoProjectRecord { Name = "QA", SourceDirectories = [photos], SelectionInputs = inputs, Category = CollectionCategory.JpegOnly };
    var save = Stopwatch.StartNew();
    await new SqliteProjectRepository(db).UpsertAsync(project);
    save.Stop();
    var index = new MediaIndexService(new FileNameNormalizer(), new StrictLog(), jpegMetadataService: new JpegMetadataService(), repository: new SqliteMediaIndexRepository(db));
    var data = await index.ScanAsync([photos], [".JPG"], null, CancellationToken.None);
    if (data.Files.Count != n || data.SkippedDirectoryCount != 0) throw new InvalidDataException("First index incomplete");
    var projectMs = new List<double>();
    var indexMs = new List<double>();
    var combined = new List<double>();
    var process = Process.GetCurrentProcess();
    var cpuBefore = process.TotalProcessorTime;
    var startBytes = GC.GetTotalAllocatedBytes();
    var gc = Enumerable.Range(0, 3).Select(GC.CollectionCount).ToArray();
    int count = 0;
    for (var trial = 0; trial < 10; trial++)
    {
        var stopwatch = Stopwatch.StartNew();
        var reopened = new PixelTartDatabase(path);
        var current = (await new SqliteProjectRepository(reopened).ListAsync()).Single();
        var firstPart = stopwatch.Elapsed.TotalMilliseconds;
        var cache = await new MediaIndexService(new FileNameNormalizer(), new StrictLog(), jpegMetadataService: new JpegMetadataService(),
            repository: new SqliteMediaIndexRepository(reopened)).LoadCacheAsync();
        stopwatch.Stop();
        count = current.SelectionCount;
        if (current.Id != project.Id || !current.SourceDirectories.SequenceEqual(new[]{photos}) || current.SelectionInputs.Count != n ||
            !current.SelectionInputs.Order(StringComparer.OrdinalIgnoreCase).SequenceEqual(inputs) || cache?.Files.Count != n ||
            !cache.Files.Select(f => f.FullPath).Order(StringComparer.OrdinalIgnoreCase).SequenceEqual(files))
            throw new InvalidDataException("Reopen changed identities or content");
        projectMs.Add(firstPart);
        indexMs.Add(stopwatch.Elapsed.TotalMilliseconds - firstPart);
        combined.Add(stopwatch.Elapsed.TotalMilliseconds);
        process.Refresh();
        if (process.PrivateMemorySize64 >= 2L * 1024 * 1024 * 1024) throw new InvalidOperationException("2 GiB limit");
    }
    rows.Add(new { size=n, saveMs = save.Elapsed.TotalMilliseconds, selectionCount=count, verifiedReopens=combined.Count,
        project=Stats(projectMs), index=Stats(indexMs), both=Stats(combined), cpuMs=(process.TotalProcessorTime - cpuBefore).TotalMilliseconds,
        allocatedBytes=GC.GetTotalAllocatedBytes()-startBytes, gcCollections=Enumerable.Range(0, 3).Select(i => GC.CollectionCount(i)-gc[i]).ToArray(),
        privateEnd=process.PrivateMemorySize64, workingSetEnd=process.WorkingSet64 });
}
File.WriteAllText(Path.Combine(root,"RESULT.json"), JsonSerializer.Serialize(new { scope="One project and one matching cached media index per size. 0 distinct camera originals. N copied paths of one synthetic JPEG. Same process, re-created repositories, warm OS caches. Timings exclude validation, aggregate CPU/GC includes it. No UI, decoding, or view model population.",
    coreSha256=Digest(typeof(SqliteProjectRepository).Assembly.Location), rows },new JsonSerializerOptions{WriteIndented=true}));
static object Stats(List<double> values)
{
    var rest = values.Skip(1).Order().ToArray();
    return new { firstMs=values[0], p50Ms=rest[4], p95Ms=rest[8], samples=values };
}
sealed class StrictLog : ILogService
{
    public void Info(string message) { }
    public void Error(string message, Exception? exception = null) => throw new InvalidOperationException("Index error", exception);
}
