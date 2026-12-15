using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using RAWSelectionAssistant.Core.Models;
using RAWSelectionAssistant.Core.Services.AssetLibrary;

if (args.Length != 4 || args[0] is not ("import" or "backfill"))
    throw new ArgumentException("import|backfill <isolated-db> <fixture-tree> <new-result.json>");
var (mode, database, sources, resultPath) = (args[0], args[1], args[2], args[3]);
if (File.Exists(resultPath) || File.Exists(database) != (mode == "backfill"))
    throw new IOException("Import requires a new DB. Backfill requires a private copy. Use a new result path.");
var process = Process.GetCurrentProcess();
long peakPrivate = 0, peakWorkingSet = 0;
using var guard = new Timer(_ =>
{
    lock (process)
    {
        process.Refresh();
        peakPrivate = Math.Max(peakPrivate, process.PrivateMemorySize64);
        peakWorkingSet = Math.Max(peakWorkingSet, process.PeakWorkingSet64);
        if (Math.Max(peakPrivate, peakWorkingSet) >= 2L << 30) Environment.Exit(90);
    }
}, null, 0, 25);
await using var library = new SqliteAssetLibraryRepository(database);
await library.InitializeAsync();
var timer = Stopwatch.StartNew();
int? imported = null;
if (mode == "import")
{
    var files = Directory.GetFiles(sources, "*", SearchOption.AllDirectories);
    var ingest = await library.ImportAsync(files.Select(path => new AssetImportRequest(path)));
    if (files.Length != ingest.ImportedCount || ingest.MissingCount != 0 || ingest.Cancelled)
        throw new InvalidDataException("Fixture import incomplete");
    imported = ingest.ImportedCount;
}
var before = await Dimensions();
var fill = await library.BackfillMissingDimensionsAsync();
var after = await Dimensions();
if (before.Length != after.Length || before.Count(i => i.Width == null) - after.Count(i => i.Width == null) != fill.Updated)
    throw new InvalidDataException("Backfill counters disagree with persisted results");
var rows = after.GroupBy(r => new { r.Extension, State = r.Width is > 0 && r.Height is > 0 ? "known" : "missing" })
    .Select(group => new { group.Key.Extension, group.Key.State, Count = group.Count() }).OrderBy(r => r.Extension).ThenBy(r => r.State);
using var assembly = File.OpenRead(typeof(SqliteAssetLibraryRepository).Assembly.Location);
var result = new { mode, coreSha256 = Convert.ToHexString(SHA256.HashData(assembly)), imported, rows = after.Length,
    missingBefore = before.Count(i => i.Width == null), fill.Updated, fill.Skipped, fill.Failed,
    missingAfter = after.Count(i => i.Width == null), byExtension = rows, warnings = fill.Warnings.Take(10).ToArray(), peakPrivate, peakWorkingSet, elapsedMs = timer.ElapsedMilliseconds };
var json = JsonSerializer.Serialize(result, new JsonSerializerOptions { WriteIndented = true });
await File.WriteAllTextAsync(resultPath, json);
Console.WriteLine(json);

async Task<(string Extension, int? Width, int? Height)[]> Dimensions()
{
    using var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = database, Mode = SqliteOpenMode.ReadOnly }.ToString());
    await connection.OpenAsync();
    using var command = connection.CreateCommand();
    command.CommandText = "SELECT SourcePath,Width,Height FROM AssetItems ORDER BY AssetId";
    var rows = new List<(string, int?, int?)>();
    using var reader = await command.ExecuteReaderAsync();
    while (await reader.ReadAsync())
        rows.Add((Path.GetExtension(reader.GetString(0)).ToLowerInvariant(), reader.IsDBNull(1) ? null : reader.GetInt32(1), reader.IsDBNull(2) ? null : reader.GetInt32(2)));
    return rows.ToArray();
}
