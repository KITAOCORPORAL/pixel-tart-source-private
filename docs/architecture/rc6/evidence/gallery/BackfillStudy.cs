using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using RAWSelectionAssistant.Core.Services.AssetLibrary;

if (args.Length != 1) return 2;
string root = Path.GetFullPath(args[0]);
if (!File.Exists(Path.Combine(root, "qa-backups")) || File.Exists(Path.Combine(root, "backfill.json"))) return 3;
var rows = new List<object>();
using var process = Process.GetCurrentProcess();
long peak = 0;
using var timer = new Timer(_ =>
{
    process.Refresh();
    peak = Math.Max(peak, process.PrivateMemorySize64);
    if (peak >= 2L * 1024 * 1024 * 1024) Environment.Exit(90);
}, null, 0, 20);
foreach (int n in new[] { 100, 500, 1000, 5000 })
{
    var db = Path.Combine(root, n.ToString(), "library.db");
    if (!File.Exists(db)) return 4;
    await using var library = new SqliteAssetLibraryRepository(db);
    await library.InitializeAsync();
    for (int pass = 1; pass <= 2; ++pass)
    {
        var clock = Stopwatch.StartNew();
        var task = library.BackfillMissingDimensionsAsync();
        double beforeReturnMs = clock.Elapsed.TotalMilliseconds;
        bool synchronous = task.IsCompleted;
        var result = await task;
        rows.Add(new { n, pass, beforeReturnMs, synchronous, totalMs = clock.Elapsed.TotalMilliseconds,
            result.Scanned, result.Updated, result.Skipped, result.Failed, result.Cancelled });
        if (result.Cancelled || result.Scanned != result.Updated + result.Skipped + result.Failed) return 5;
    }
}
using var stream = File.OpenRead(typeof(SqliteAssetLibraryRepository).Assembly.Location);
var core = Convert.ToHexString(SHA256.HashData(stream));
await File.WriteAllTextAsync(Path.Combine(root, "backfill.json"),
    JsonSerializer.Serialize(new { core, rows, peak }, new JsonSerializerOptions { WriteIndented = true }));
return 0;
