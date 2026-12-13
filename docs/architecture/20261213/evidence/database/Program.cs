using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Data.Sqlite;

// Snapshot the independently verified synthetic two-shot case. All writes, including
// statistics generation and restore exercises, are confined to anonymous memory.
if (args.Length != 3) throw new ArgumentException("case, repository source, output JSON required");
var folder = Path.GetFullPath(args[0]);
var evidence = Path.GetFullPath(args[2]);
if (Path.GetFileName(folder) != "shot-workbench-rc4-02" || File.Exists(evidence)) throw new InvalidOperationException();
SQLitePCL.Batteries_V2.Init();
var source = File.ReadAllText(args[1]).Split("ListReadyCaptureLinksAsync(", StringSplitOptions.None)[1];
var sql = source.Split("\"\"\"", StringSplitOptions.None)[1].Trim();
if (!sql.StartsWith("SELECT a.Id, l.LibraryId, l.AssetId") || sql.Count(x => x == ';') != 1 || !sql.EndsWith("'Ready';"))
    throw new InvalidDataException("Unexpected source query");
var snapshot = new List<object>();
var plans = new List<object>();
using var main = CopyAndRestore("runtime/Data/pixel-tart.db", "SchemaInfo", "TetherAssets", 9);
using var library = CopyAndRestore("ShotQA.ptlibrary/database/asset-library-v16.db", "AssetLibrarySchemaInfo", "AssetItems", 7);
var project = (string)Scalar(main, "SELECT Id FROM Projects");
var expected = Query(main, sql, project);
if (expected.Length != 2 || expected.Distinct().Count() != 2 || Query(main, sql, Guid.Empty.ToString()).Length != 0)
    throw new InvalidDataException("Unexpected control set");
foreach (var entry in expected)
{
    var ids = entry.Split('/');
    using var command = library.CreateCommand();
    command.CommandText = "SELECT count(*) FROM BookingAssetLinks WHERE AssetId=$asset";
    command.Parameters.AddWithValue("$asset", ids[2]);
    if ((long)command.ExecuteScalar()! != 1) throw new InvalidDataException("Independent library mapping");
}
Measure("two-shot-control");
// Add only synthetic unrelated projects, sessions, captures, and associated bridge rows.
// IDs and source names are local test values. No additional photos are decoded.
Execute(main, """
    PRAGMA foreign_keys=ON;
    BEGIN;
    CREATE TEMP TABLE Numbers AS WITH RECURSIVE n(i) AS (SELECT 1 UNION ALL SELECT i+1 FROM n WHERE i<30000) SELECT i FROM n;
    INSERT INTO Projects(Id,Name,ProjectType,WorkflowState,CreatedAt,UpdatedAt)
      SELECT printf('02000000-0000-0000-0000-%012d',i),'QA','JpegAndRaw','Draft','2026-01-01','2026-01-01' FROM Numbers WHERE i<=1000;
    INSERT INTO TetherSessions(Id,ProjectId,ProviderType,WatchDirectory,NormalizedWatchDirectory,State,StartedAtUtc,DiscoveryCutoffUtc,CreatedAtUtc,UpdatedAtUtc)
      SELECT printf('03000000-0000-0000-0000-%012d',i),printf('02000000-0000-0000-0000-%012d',i),'WatchFolder','QA','QA','Stopped','2026-01-01','2026-01-01','2026-01-01','2026-01-01' FROM Numbers WHERE i<=1000;
    INSERT INTO TetherAssets(Id,SessionId,ProjectId,SourcePath,NormalizedSourcePath,FileName,Extension,MediaKind,FirstSeenAtUtc,StabilityState,ProcessingState,PreviewState,UpdatedAtUtc)
      SELECT printf('04000000-0000-0000-0000-%012d',i),printf('03000000-0000-0000-0000-%012d',1+(i-1)%1000),printf('02000000-0000-0000-0000-%012d',1+(i-1)%1000),
        'QA-'||i,'QA-'||i,'x.jpg','.jpg','PreviewImage','2026-01-01','Stable','Ready','Ready','2026-01-01' FROM Numbers;
    INSERT INTO TetherAssetLibraryLinks(TetherAssetId,LibraryId,AssetId,State,CreatedAtUtc,UpdatedAtUtc)
      SELECT printf('04000000-0000-0000-0000-%012d',i),'05000000-0000-0000-0000-000000000001',printf('06000000-0000-0000-0000-%012d',i),'Ready','2026-01-01','2026-01-01' FROM Numbers;
    COMMIT;
    """);
if ((long)Scalar(main, "SELECT count(*) FROM pragma_foreign_key_check") != 0 || (string)Scalar(main, "PRAGMA integrity_check") != "ok")
    throw new InvalidDataException("Synthetic rows invalid");
Measure("30000-extra-ready-links");
var timer = Stopwatch.StartNew();
Execute(main,"ANALYZE");
timer.Stop();
Measure("same-database-after-memory-only-analyze");
var report = new { status="PASS", scope="SQL plan and SQLite backup/restore on closed synthetic RC4 case only; no migration, no live database writes or product speed claim.",
    nativeSha256=Sha(Path.Combine(AppContext.BaseDirectory,"e_sqlite3.dll")), sqlite=Scalar(main,"SELECT sqlite_version()"),
    managedSha256=Sha(typeof(SqliteConnection).Assembly.Location), repoSourceSha256=Sha(args[1]), sql, snapshot, plans,
    extraProjects=1000, extraReadyRows=30000, foreignKeyViolationsOnScaledCopy=0, analyzeMs=timer.Elapsed.TotalMilliseconds,
    limit="Only SQL execution, stepping and materialization on one open connection in memory. All extra rows are synthetic. ANALYZE is diagnostic and not run on the product database." };
using var output = new FileStream(evidence,FileMode.CreateNew,FileAccess.Write);
JsonSerializer.Serialize(output,report,new JsonSerializerOptions{WriteIndented=true});
Console.WriteLine(JsonSerializer.Serialize(plans));

static string Sha(string name) => Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(name)));
static object Scalar(SqliteConnection db, string query)
{
    using var command=db.CreateCommand(); command.CommandText=query; return command.ExecuteScalar() ?? throw new InvalidDataException();
}
static void Execute(SqliteConnection db, string query)
{
    using var command=db.CreateCommand(); command.CommandText=query; command.ExecuteNonQuery();
}
static SqliteConnection Memory()
{
    var db=new SqliteConnection("Data Source=:memory:;Pooling=False"); db.Open(); return db;
}
SqliteConnection CopyAndRestore(string name, string versionTable, string countTable, long requiredVersion)
{
    var path=Path.Combine(folder,name); var original=Sha(path);
    using var input=new SqliteConnection(new SqliteConnectionStringBuilder { DataSource=path, Mode=SqliteOpenMode.ReadOnly, Pooling=false }.ToString());
    input.Open(); Execute(input,"PRAGMA query_only=ON");
    using var backup=Memory(); input.BackupDatabase(backup);
    var restore=Memory(); backup.BackupDatabase(restore);
    foreach(var copy in new[]{input,backup,restore})
    {
        if ((string)Scalar(copy,"PRAGMA integrity_check")!="ok" || (long)Scalar(copy,"SELECT count(*) FROM pragma_foreign_key_check")!=0 ||
            (long)Scalar(copy,"SELECT MAX(Version) FROM "+versionTable)!=requiredVersion || (long)Scalar(copy,"SELECT count(*) FROM "+countTable)!=2)
            throw new InvalidDataException("Snapshot mismatch");
    }
    input.Close(); if(Sha(path)!=original)throw new IOException("Input changed");
    snapshot.Add(new {versionTable,requiredVersion,countTable,count=2,mainFileSha256=original,sourceMainFileUnchanged=true,integrityOfSourceBackupRestore="ok",foreignKeyViolations=0});
    return restore;
}
static string[] Query(SqliteConnection db, string query, string project, bool explain=false)
{
    using var command=db.CreateCommand(); command.CommandText=(explain?"EXPLAIN QUERY PLAN ":"")+query;
    command.Parameters.AddWithValue("$project",project);
    var rows=new List<string>();using var reader=command.ExecuteReader();
    while(reader.Read()) rows.Add(explain?reader.GetString(3):$"{reader.GetGuid(0):D}/{reader.GetGuid(1):D}/{reader.GetGuid(2):D}");
    // Query-plan rows are ordered by loop nesting. Only sort the result identities.
    return explain ? rows.ToArray() : rows.Order(StringComparer.Ordinal).ToArray();
}
void Measure(string stage)
{
    var plan=Query(main,sql,project,true); var times=new List<double>();
    for(int i=-2;i<11;i++)
    {
        long start=Stopwatch.GetTimestamp();var actual=Query(main,sql,project);
        var ms=Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        if(!actual.SequenceEqual(expected)) throw new InvalidDataException("Result identity mismatch");
        if(i>=0)times.Add(ms);
    }
    plans.Add(new {stage,plan,rows=expected.Length,allIdentitiesMatch=true,medianMs=times.Order().ElementAt(5),samplesMs=times});
}
