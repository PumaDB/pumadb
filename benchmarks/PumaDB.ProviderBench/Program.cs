using System.Data.Common;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using PumaDB.Api;
using PumaDB.Core;
using Managed = PumaDB.Data.Sqlite;
using Reference = Microsoft.Data.Sqlite;

if (args.Length is < 2 or > 5 || args[0] is not ("reference" or "provider" or "direct") || args.Skip(2).Any(a => a is not ("--steady" or "--features" or "--async-only")))
{ Console.Error.WriteLine("Usage: PumaDB.ProviderBench reference|provider|direct OUTPUT.json [--steady] [--features]"); return 2; }
string engine = args[0], output = args[1];
bool steady = args.Contains("--steady");
bool asyncOnly = args.Contains("--async-only");
string? matchedLibrary = Environment.GetEnvironmentVariable("PUMADB_PROVIDER_MATCHED_SQLITE");
if (engine == "reference" && !string.IsNullOrEmpty(matchedLibrary))
{
    nint library = NativeLibrary.Load(Path.GetFullPath(matchedLibrary));
    NativeLibrary.SetDllImportResolver(typeof(SQLitePCL.SQLite3Provider_e_sqlite3).Assembly,
        (name, _, _) => name == "e_sqlite3" ? library : 0);
}
string directory = Path.Combine(Path.GetTempPath(), "pumadb-provider-bench-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(directory);
var results = new List<object>();
bool direct = engine == "direct";
DbConnection NewConnection(string source, bool pooling = false) => engine == "reference"
    ? new Reference.SqliteConnection($"Data Source={source};Pooling={pooling}")
    : new Managed.SqliteConnection($"Data Source={source};Pooling={pooling}");
Database OpenDirect(string source) => Database.Open(source, new DatabaseOptions { ForeignKeys = true });
void Exec(DbConnection connection, string sql)
{ using var command = connection.CreateCommand(); command.CommandText = sql; command.ExecuteNonQuery(); }
void Measure(string name, int iterations, Func<long> action)
{
    long check = 0;
    for (int i = 0; i < Math.Min(iterations, 300); i++) check ^= action();
    if (steady)
    {
        long warmStart = Stopwatch.GetTimestamp();
        while (Stopwatch.GetElapsedTime(warmStart).TotalMilliseconds < 750)
            for (int i = 0; i < 100; i++) check ^= action();
        // Give background tier promotion time to install code before sampling.
        Thread.Sleep(100);
        for (int i = 0; i < 300; i++) check ^= action();
    }
    long retainedBefore = GC.GetTotalMemory(true);
    int Handles()
    {
        if (!OperatingSystem.IsWindows()) return Directory.GetFileSystemEntries("/dev/fd").Length;
        using var process = Process.GetCurrentProcess();
        return process.HandleCount;
    }
    int handlesBefore = Handles();
    double[] timings = new double[7], allocations = new double[7];
    int[][] collections = new int[7][];
    for (int sample = 0; sample < 7; sample++)
    {
        int g0 = GC.CollectionCount(0), g1 = GC.CollectionCount(1), g2 = GC.CollectionCount(2);
        long allocated = GC.GetAllocatedBytesForCurrentThread();
        long begin = Stopwatch.GetTimestamp();
        for (int i = 0; i < iterations; i++) check ^= action();
        timings[sample] = Stopwatch.GetElapsedTime(begin).TotalNanoseconds / iterations;
        allocations[sample] = (double)(GC.GetAllocatedBytesForCurrentThread() - allocated) / iterations;
        collections[sample] = [GC.CollectionCount(0) - g0, GC.CollectionCount(1) - g1, GC.CollectionCount(2) - g2];
    }
    results.Add(new { Scenario = name, Iterations = iterations, Nanoseconds = timings.Order().ElementAt(3), AllocatedBytes = allocations.Order().ElementAt(3), Samples = timings, AllocationSamples = allocations,
        GcCollections = collections, RetainedManagedBytes = GC.GetTotalMemory(true) - retainedBefore,
        HandlesBefore = handlesBefore, HandlesAfter = Handles(), Checksum = check });
    Console.WriteLine($"{engine} {name}: {timings.Order().ElementAt(3):F1} ns/op, {allocations.Order().ElementAt(3):F1} B/op");
}

try
{
    string path = Path.Combine(directory, "fixture.db");
    const string seedSql = "CREATE TABLE t(id INTEGER PRIMARY KEY,v TEXT,k INTEGER); CREATE INDEX ix_t_k ON t(k); WITH RECURSIVE n(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<1000) INSERT INTO t SELECT x,'value-'||x,x FROM n;";
    long firstStart = Stopwatch.GetTimestamp();
    if (direct) { using var db = OpenDirect(":memory:"); db.Execute("SELECT 1"); }
    else { using var db = NewConnection(":memory:"); db.Open(); Exec(db, "SELECT 1"); }
    var firstOpen = Stopwatch.GetElapsedTime(firstStart).TotalMilliseconds;
    if (direct) { using var db = OpenDirect(path); db.Execute("PRAGMA journal_mode=WAL;" + seedSql); }
    else { using var db = NewConnection(path); db.Open(); Exec(db, "PRAGMA journal_mode=WAL;" + seedSql); }

    if (!asyncOnly)
    {
    Measure("open-memory", 250, () =>
    { if (direct) { using var db = OpenDirect(":memory:"); return 1; } using var connection = NewConnection(":memory:"); connection.Open(); return 1; });
    Measure("open-file-unpooled", 100, () =>
    { if (direct) { using var db = OpenDirect(path); return 1; } using var connection = NewConnection(path); connection.Open(); return 1; });
    // Direct has no ADO.NET pool, so this scenario has no direct denominator.
    // Never represent closing and reopening the engine as a pooled rental.
    if (!direct) Measure("open-file-pooled", 2000, () => { using var connection = NewConnection(path, true); connection.Open(); return 1; });

    using var managedDb = direct ? OpenDirect(path) : null;
    using var providerDb = direct ? null : NewConnection(path);
    providerDb?.Open();
    if (direct) managedDb!.Execute("PRAGMA synchronous=NORMAL"); else Exec(providerDb!, "PRAGMA synchronous=NORMAL");
    Measure("prepare-and-first-point", 1000, () =>
    {
        const string sql = "SELECT v FROM t WHERE id=500";
        if (direct) { using var statement = managedDb!.Prepare(sql).Statement!; if (statement.Step() != ResultCode.Row) throw new Exception("missing row"); return statement.GetText(0).Length; }
        using var command = providerDb!.CreateCommand(); command.CommandText = sql; return ((string)command.ExecuteScalar()!).Length;
    });
    foreach (var (name, sql) in new[] { ("point-read-reused", "SELECT v FROM t WHERE id=$id"), ("indexed-read-reused", "SELECT v FROM t WHERE k=$id") })
    {
        using var statement = direct ? managedDb!.Prepare(sql).Statement : null;
        using var command = direct ? null : providerDb!.CreateCommand();
        DbParameter? parameter = null;
        if (command is not null) { command.CommandText = sql; parameter = command.CreateParameter(); parameter.ParameterName = "$id"; parameter.Value = 500L; command.Parameters.Add(parameter); command.Prepare(); }
        int id = 0;
        Measure(name, 5000, () =>
        {
            long key = ++id % 1000 + 1;
            if (direct) { statement!.Bind(1, key); if (statement.Step() != ResultCode.Row) throw new Exception("missing row"); int count = statement.GetText(0).Length; statement.Reset(); return count; }
            parameter!.Value = key; return ((string)command!.ExecuteScalar()!).Length;
        });
    }
    foreach (var (name, sql) in new[] { ("point-update-reused", "UPDATE t SET v=$value WHERE id=$id"), ("indexed-update-reused", "UPDATE t SET k=$value WHERE id=$id") })
    {
        using var transaction = direct ? null : providerDb!.BeginTransaction();
        if (direct) managedDb!.Execute("BEGIN IMMEDIATE");
        using var statement = direct ? managedDb!.Prepare(sql).Statement : null;
        using var command = direct ? null : providerDb!.CreateCommand();
        DbParameter? value = null, key = null;
        if (command is not null)
        {
            command.Transaction = transaction; command.CommandText = sql;
            value = command.CreateParameter(); value.ParameterName = "$value"; value.Value = 1L; command.Parameters.Add(value);
            key = command.CreateParameter(); key.ParameterName = "$id"; key.Value = 1L; command.Parameters.Add(key); command.Prepare();
        }
        long sequence = 0;
        Measure(name, 1000, () =>
        {
            long id = ++sequence % 1000 + 1, next = sequence + 1000;
            if (direct) { statement!.Bind(1, next); statement.Bind(2, id); if (statement.Step() != ResultCode.Done) throw new Exception("update failed"); statement.Reset(); return managedDb!.Changes; }
            value!.Value = next; key!.Value = id; return command!.ExecuteNonQuery();
        });
        if (direct) managedDb!.Execute("ROLLBACK"); else transaction!.Rollback();
    }
    const string mixedSql = "SELECT v FROM t WHERE id=1; UPDATE t SET v='changed' WHERE id=1; SELECT id FROM t WHERE id=2;";
    using (var transaction = direct ? null : providerDb!.BeginTransaction())
    {
        if (direct) managedDb!.Execute("BEGIN IMMEDIATE");
        using var first = direct ? managedDb!.Prepare("SELECT v FROM t WHERE id=1").Statement : null;
        using var update = direct ? managedDb!.Prepare("UPDATE t SET v='changed' WHERE id=1").Statement : null;
        using var last = direct ? managedDb!.Prepare("SELECT id FROM t WHERE id=2").Statement : null;
        using var command = direct ? null : providerDb!.CreateCommand();
        if (command is not null) { command.CommandText = mixedSql; command.Transaction = transaction; command.Prepare(); }
        Measure("mixed-result-batch-reused", 1000, () =>
        {
            if (direct)
            {
                if (first!.Step() != ResultCode.Row) throw new Exception(); _ = first.GetText(0); first.Reset();
                if (update!.Step() != ResultCode.Done) throw new Exception(); update.Reset();
                if (last!.Step() != ResultCode.Row) throw new Exception(); long result = last.GetInt64(0); last.Reset(); return result;
            }
            using var reader = command!.ExecuteReader(); if (!reader.Read()) throw new Exception(); _ = reader.GetString(0);
            if (!reader.NextResult() || !reader.Read()) throw new Exception(); return reader.GetInt64(0);
        });
        if (direct) managedDb!.Execute("ROLLBACK"); else transaction!.Rollback();
    }
    foreach (string durability in new[] { "NORMAL", "FULL" })
    {
        if (direct) managedDb!.Execute("PRAGMA synchronous=" + durability); else Exec(providerDb!, "PRAGMA synchronous=" + durability);
        foreach (int size in new[] { 1, 50 })
        {
            using var statement = direct ? managedDb!.Prepare("UPDATE t SET k=k+1 WHERE id=1").Statement : null;
            using var command = direct ? null : providerDb!.CreateCommand();
            if (command is not null) { command.CommandText = "UPDATE t SET k=k+1 WHERE id=1"; command.Prepare(); }
            Measure($"write-transaction-{size}-{durability.ToLowerInvariant()}", durability == "FULL" ? 5 : 20, () =>
            {
                using var transaction = direct ? null : providerDb!.BeginTransaction();
                if (direct) managedDb!.Execute("BEGIN IMMEDIATE"); else command!.Transaction = transaction;
                long changed = 0;
                for (int i = 0; i < size; i++)
                {
                    if (direct) { if (statement!.Step() != ResultCode.Done) throw new Exception(); changed += managedDb!.Changes; statement.Reset(); }
                    else changed += command!.ExecuteNonQuery();
                }
                if (direct) managedDb!.Execute("COMMIT"); else transaction!.Commit();
                if (changed != size) throw new Exception("incorrect change count"); return changed;
            });
        }
    }
    if (args.Contains("--features"))
    {
        FeatureWorkloads.Run(engine, managedDb, providerDb, Measure);
        if (!direct) ConsumerWorkloads.Run(providerDb!, Measure);
    }
    }
    else ConsumerWorkloads.RunAsync(engine, Measure);
    var assembly = direct ? typeof(Database).Assembly : engine == "reference" ? typeof(Reference.SqliteConnection).Assembly : typeof(Managed.SqliteConnection).Assembly;
    var report = new
    {
        Engine = engine, Population = asyncOnly ? "separate async-shaped checks" : "synchronous provider fixtures",
        NativeBackend = matchedLibrary is null ? "shipping Microsoft bundle" : "matched SQLite engine build",
        MatchedLibrarySha256 = matchedLibrary is null ? null : Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(matchedLibrary))).ToLowerInvariant(),
        Runtime = RuntimeInformation.FrameworkDescription, Platform = RuntimeInformation.OSDescription,
        TieredCompilation = Environment.GetEnvironmentVariable("DOTNET_TieredCompilation") ?? "default",
        Warmup = steady ? "min(iterations,300), 750ms repeated work, 100ms tier-promotion pause, 300 calls" : "min(iterations,300) calls",
        Assembly = assembly.FullName, AssemblySha256 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(assembly.Location))).ToLowerInvariant(),
        ManagedEngineSha256 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(typeof(Database).Assembly.Location))).ToLowerInvariant(),
        NativeReferenceVersion = typeof(Reference.SqliteConnection).Assembly.GetName().Version!.ToString(),
        FirstOpenAndSelectMilliseconds = firstOpen, Results = results
    };
    Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(output))!);
    File.WriteAllText(output, JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }) + "\n");
}
finally
{
    Managed.SqliteConnection.ClearAllPools(); Reference.SqliteConnection.ClearAllPools(); Directory.Delete(directory, true);
}
return 0;
