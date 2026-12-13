using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using RAWSelectionAssistant.Core.Models;
using RAWSelectionAssistant.Core.Services;
using RAWSelectionAssistant.Core.Services.Database;

// Read the paired study's synthetic inputs. Each database starts without a media index.
if (args.Length != 2 || Directory.Exists(args[0])) throw new ArgumentException("Fresh output and fixture roots required");
var root = Directory.CreateDirectory(args[0]).FullName;
Environment.SetEnvironmentVariable("PIXEL_TART_ISOLATED_RUNTIME", "1");
Environment.SetEnvironmentVariable("PIXEL_TART_ISOLATED_RUNTIME_ROOT", Path.Combine(root, "runtime"));
var result = new List<object>();
foreach (var n in new[] {100, 500, 1000, 5000})
{
    var photos = Path.Combine(args[1], n.ToString(), "photos");
    var files = Directory.GetFiles(photos, "*.jpg");
    if (files.Length != n || files.Any(path => Hash(path) != "C6E4EAFEABC0993E8A7795E39213B4A6D9626BB95DFA870D17D290F376F7F713"))
        throw new InvalidDataException("Different fixture");
    var db = new PixelTartDatabase(Path.Combine(root, $"{n}.db"));
    if (!(await new DatabaseMigrator(db, new DatabaseBackupService(db, Path.Combine(root, "backups"))).MigrateAsync()).Success)
        throw new InvalidDataException("Migration failed");
    var store = new StoreProbe(new SqliteMediaIndexRepository(db));
    var meta = new MetadataProbe(new JpegMetadataService());
    var service = new MediaIndexService(new FileNameNormalizer(), new StrictLog(), jpegMetadataService:meta, repository:store);
    if (await service.LoadCacheAsync() != null) throw new InvalidDataException("Index not empty");
    for (int pass = 1; pass <= 4; pass++)
    {
        var calls = meta.Calls;
        var ticks = meta.Ticks;
        var start = Stopwatch.GetTimestamp();
        var data = await service.ScanAsync([photos], [".JPG"], null, CancellationToken.None);
        var total = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        var metadata = (meta.Ticks - ticks) * 1000d / Stopwatch.Frequency;
        var cached = await service.LoadCacheAsync();
        if (cached?.Files.Count != n || data.Files.Count != n || data.SkippedDirectoryCount != 0 || meta.Calls - calls != n || store.Calls != pass)
            throw new InvalidDataException("Missing input or cache");
        result.Add(new { size=n, pass, totalMs=total, metadataCalls=meta.Calls-calls, metadataMs=metadata,
            replaceMs=store.LastMs, otherMs=total-metadata-store.LastMs, reopened=cached.Files.Count });
    }
}
File.WriteAllText(Path.Combine(root, "RESULT.json"), JsonSerializer.Serialize(new {
    scope="Synthetic copies, SHA checked before timing (warm OS cache). First scan into empty SQLite index then three full rescans; actual product delegates with timers. Reopen excluded.",
    coreSha256=Hash(typeof(PixelTartDatabase).Assembly.Location).ToLowerInvariant(), rows=result
},new JsonSerializerOptions{WriteIndented=true}));
static string Hash(string path) { using var f=File.OpenRead(path); return Convert.ToHexString(SHA256.HashData(f)); }
sealed class MetadataProbe(IJpegMetadataService real) : IJpegMetadataService
{
    public long Ticks { get; private set; }
    public int Calls { get; private set; }
    public JpegQualityInfo Read(string file)
    {
        var start = Stopwatch.GetTimestamp();
        var info = real.Read(file);
        Ticks += Stopwatch.GetTimestamp() - start;
        Calls++;
        if (!string.IsNullOrEmpty(info.MetadataReadError)) throw new InvalidDataException("JPEG metadata unavailable");
        return info;
    }
}
sealed class StoreProbe(IMediaIndexRepository real) : IMediaIndexRepository
{
    public int Calls { get; private set; }
    public double LastMs { get; private set; }
    public Task<IReadOnlyList<MediaFileRecord>> LoadAsync(CancellationToken token=default) => real.LoadAsync(token);
    public async Task ReplaceAsync(IReadOnlyList<MediaFileRecord> files,CancellationToken token=default)
    {
        var start=Stopwatch.GetTimestamp();
        await real.ReplaceAsync(files,token);
        LastMs=Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        Calls++;
    }
}
sealed class StrictLog : ILogService
{
    public void Info(string message) { }
    public void Error(string message,Exception? e=null) => throw new InvalidDataException(message,e);
}
