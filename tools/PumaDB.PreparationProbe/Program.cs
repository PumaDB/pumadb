using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using PumaDB.Api;
using PumaDB.Core;

// Companion measurements only: no fixture, budget or timing changes to the 448.
// Forced collections belong to the memory snapshots, outside throughput timing.
if (args.Length is not (3 or 4) || File.Exists(args[0])) throw new ArgumentException("new-output managed|native repository-root [--topology]");
bool managed = args[1] == "managed";
NativeLibrary.SetDllImportResolver(typeof(Native).Assembly, (name, _, _) => name == "sqlite_probe"
    ? NativeLibrary.Load(Path.Combine(args[2], "artifacts/native/m16-diagnostics/libpumadb_m16_diagnostics.dylib")) : 0);
if (args.Length == 4)
{
    if (args[3] != "--topology") throw new ArgumentException("Unknown companion mode");
    List<object> topology = [];
    foreach (int connections in new[] { 1, 8, 64 })
    foreach (int active in new[] { 1, 4, 32 })
    {
        List<Connection> databases = [];
        List<Cursor> cursors = [];
        List<object> snapshots = [];
        void Sample(string stage)
        {
            long heap = GC.GetTotalMemory(true), rss = Process.GetCurrentProcess().WorkingSet64;
            if (rss >= 2L * 1024 * 1024 * 1024) throw new Exception("2 GiB companion RSS stop condition");
            snapshots.Add(new { stage, managedHeap = heap, nativeHeap = Native.sqlite3_memory_used(), rss });
        }
        long checksum = 0;
        Sample("before-open");
        try
        {
            for (int c = 0; c < connections; c++)
            {
                var db = new Connection(managed); databases.Add(db);
                for (int t = 0; t < 32; t++)
                    db.Exec($"CREATE TABLE t{t}(id INTEGER PRIMARY KEY,k INT,v TEXT);CREATE INDEX i{t} ON t{t}(k,v);INSERT INTO t{t} VALUES(1,1,'one');");
            }
            Sample("schema-ready");
            foreach (var db in databases)
            for (int s = 0; s < active; s++)
                cursors.Add(db.Prepare($"SELECT v AS c{s} FROM t{s} WHERE k=?1 ORDER BY v"));
            Sample("distinct-prepared");
            foreach (var cursor in cursors) { cursor.Bind(1); checksum += cursor.Drain(); cursor.Reset(); }
            if (checksum != connections * active) throw new Exception("Topology result mismatch");
            Sample("executed-reset");
            foreach (var cursor in cursors) cursor.Dispose();
            cursors.Clear();
            Sample("statements-disposed");
            foreach (var db in databases)
            for (int i = 0; i < 4; i++)
            {
                try { using var invalid = db.Prepare("SELECT absent FROM t0"); throw new Exception("Invalid prepare accepted"); }
                catch (InvalidOperationException) { }
            }
            Sample("failed-prepares");
        }
        finally
        {
            foreach (var cursor in cursors) cursor.Dispose();
            cursors.Clear();
            foreach (var db in databases) db.Dispose();
            databases.Clear();
        }
        Sample("connections-disposed");
        topology.Add(new { connections, activeStatementsPerConnection = active, tablesPerConnection = 32, checksum, snapshots });
    }
    File.WriteAllText(args[0], JsonSerializer.Serialize(new { backend = args[1],
        engineSha256 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(typeof(Database).Assembly.Location))).ToLowerInvariant(),
        results = topology, caveat = "Separate 1/8/64-connection, 1/4/32-statement memory companion. API defaults unchanged; forced GC outside timed work. RSS is sampled, with a 2 GiB stop condition." },
        new JsonSerializerOptions { WriteIndented = true }));
    return;
}
List<object> results = [];
List<object> shortCrud = [];
foreach (int tables in new[] { 1, 32, 128 })
{
    using var db = new Connection(managed);
    for (int i = 0; i < tables; i++)
        db.Exec($"CREATE TABLE t{i}(id INTEGER PRIMARY KEY,k INT,v TEXT);CREATE INDEX i{i} ON t{i}(k,v);" +
            $"INSERT INTO t{i} VALUES(1,1,'one'),(2,2,'two');");
    string query = "SELECT v FROM t0 WHERE k=?1 ORDER BY v";
    long firstBytes = GC.GetAllocatedBytesForCurrentThread(), firstStart = Stopwatch.GetTimestamp();
    using (db.Prepare(query)) { }
    double firstPrepareMs = Stopwatch.GetElapsedTime(firstStart).TotalMilliseconds;
    long firstPrepareBytes = GC.GetAllocatedBytesForCurrentThread() - firstBytes;
    for (int i = 0; i < 250; i++) using (db.Prepare(query)) { }
    List<double> milliseconds = [], allocations = [];
    for (int pass = 0; pass < 7; pass++)
    {
        long bytes = GC.GetAllocatedBytesForCurrentThread(); long start = Stopwatch.GetTimestamp();
        for (int i = 0; i < 1000; i++) using (db.Prepare(query)) { }
        milliseconds.Add(Stopwatch.GetElapsedTime(start).TotalMilliseconds);
        allocations.Add((GC.GetAllocatedBytesForCurrentThread() - bytes) / 1000.0);
    }
    List<object> snapshots = [];
    void Sample(string stage) => snapshots.Add(new { stage, managedHeap = GC.GetTotalMemory(true),
        nativeHeap = Native.sqlite3_memory_used(), rss = Process.GetCurrentProcess().WorkingSet64,
        gc = new[] { GC.CollectionCount(0), GC.CollectionCount(1), GC.CollectionCount(2) } });
    Sample("before-distinct-statements");
    List<Cursor> held = [];
    long distinctStart = Stopwatch.GetTimestamp();
    for (int i = 0; i < 256; i++) held.Add(db.Prepare($"SELECT v AS c{i} FROM t{i % tables} WHERE k=?1 ORDER BY v"));
    double distinctPrepareMs = Stopwatch.GetElapsedTime(distinctStart).TotalMilliseconds;
    Sample("256-distinct-prepared");
    long checksum = 0;
    long executeStart = Stopwatch.GetTimestamp();
    foreach (var cursor in held) { cursor.Bind(1); checksum += cursor.Drain(); cursor.Reset(); }
    double firstExecutionMs = Stopwatch.GetElapsedTime(executeStart).TotalMilliseconds;
    if (checksum != 256) throw new Exception("Distinct statement result mismatch");
    Sample("256-reset");
    foreach (var cursor in held) cursor.Dispose();
    held.Clear();
    Sample("disposed-statements");
    // Rejection must not leave a published statement or retained preparation owner.
    for (int i = 0; i < 128; i++)
    {
        try { using var invalid = db.Prepare("SELECT absent FROM t0"); throw new Exception("Invalid prepare accepted"); }
        catch (InvalidOperationException) { }
    }
    Sample("after-failed-prepares");
    results.Add(new { tables, statements = 256, operations = 1000, firstPrepareMs, firstPrepareBytes,
        distinctPrepareMs, firstExecutionMs, milliseconds, allocations, checksum, snapshots });
}
using (var db = new Connection(managed))
{
    db.Exec("CREATE TABLE t(id INTEGER PRIMARY KEY,k INT,v TEXT);CREATE INDEX ix ON t(k);INSERT INTO t VALUES(1,1,'one'),(2,2,'two');");
    foreach (var (name, sql, value, rows) in new[] {
        ("point-select", "SELECT v FROM t WHERE id=?1", 1, 1),
        ("point-insert", "INSERT INTO t VALUES(?1,3,'three')", 3, 0),
        ("point-update", "UPDATE t SET v='changed' WHERE id=?1", 1, 0),
        ("point-delete", "DELETE FROM t WHERE id=?1", 2, 0) })
    {
        long start = Stopwatch.GetTimestamp();
        using var first = db.Prepare(sql);
        double firstPrepareMs = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        first.Bind(value); start = Stopwatch.GetTimestamp();
        int seen = first.Drain(); first.Reset();
        double firstExecutionMs = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        if (seen != rows) throw new Exception("Short CRUD result count mismatch");
        for (int i = 0; i < 250; i++) using (db.Prepare(sql)) { }
        List<double> milliseconds = [], allocations = [];
        for (int pass = 0; pass < 7; pass++)
        {
            long bytes = GC.GetAllocatedBytesForCurrentThread(); start = Stopwatch.GetTimestamp();
            for (int i = 0; i < 1000; i++) using (db.Prepare(sql)) { }
            milliseconds.Add(Stopwatch.GetElapsedTime(start).TotalMilliseconds);
            allocations.Add((GC.GetAllocatedBytesForCurrentThread() - bytes) / 1000.0);
        }
        shortCrud.Add(new { name, sql, operations = 1000, firstPrepareMs, firstExecutionMs, milliseconds, allocations, seen });
    }
}
File.WriteAllText(args[0], JsonSerializer.Serialize(new { backend = args[1],
    engineSha256 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(typeof(Database).Assembly.Location))).ToLowerInvariant(),
    runtime = Environment.GetEnvironmentVariable("DOTNET_TieredCompilation"), results, shortCrud,
    caveat = "Separate macOS companion; same SQL and each engine's unchanged API defaults. Native prepare/finalize is called through P/Invoke. Forced GC snapshots are outside timed loops; RSS includes runtime/pools and is not an exact peak." }, new JsonSerializerOptions { WriteIndented = true }));

sealed class Connection : IDisposable
{
    private readonly Database? db;
    private readonly nint native;
    internal Connection(bool managed)
    {
        if (managed) db = Database.Open(":memory:");
        else if (Native.sqlite3_open(":memory:", out native) != 0) throw new Exception("native open failed");
    }
    internal void Exec(string sql)
    {
        if (db is not null) db.Execute(sql);
        else if (Native.sqlite3_exec(native, sql, 0, 0, 0) != 0) throw new Exception("native setup failed");
    }
    internal Cursor Prepare(string sql)
    {
        if (db is not null)
        {
            var result = db.Prepare(sql);
            if (result.Statement is null) throw new InvalidOperationException(db.LastError?.Message);
            return new(result.Statement, 0);
        }
        int code = Native.sqlite3_prepare_v2(native, sql, -1, out var statement, 0);
        if (code != 0) { if (statement != 0) Native.sqlite3_finalize(statement); throw new InvalidOperationException("native prepare failed"); }
        return new(null, statement);
    }
    public void Dispose() { if (db is not null) db.Dispose(); else if (Native.sqlite3_close(native) != 0) throw new Exception("native close busy"); }
}

sealed class Cursor(Statement? statement, nint native) : IDisposable
{
    internal void Bind(int value)
    {
        if (statement is not null) statement.Bind(1, value);
        else if (Native.sqlite3_bind_int64(native, 1, value) != 0) throw new Exception("native bind failed");
    }
    internal int Drain()
    {
        int rows = 0, code;
        while ((code = statement is not null ? (int)statement.Step() : Native.sqlite3_step(native)) == 100) rows++;
        if (code != 101) throw new Exception("step failed: " + code);
        return rows;
    }
    internal void Reset() { if (statement is not null) statement.Reset(); else Native.sqlite3_reset(native); }
    public void Dispose() { if (statement is not null) statement.Dispose(); else Native.sqlite3_finalize(native); }
}

static partial class Native
{
    [LibraryImport("sqlite_probe", StringMarshalling = StringMarshalling.Utf8)] internal static partial int sqlite3_open(string name, out nint db);
    [LibraryImport("sqlite_probe", StringMarshalling = StringMarshalling.Utf8)] internal static partial int sqlite3_exec(nint db, string sql, nint callback, nint state, nint error);
    [LibraryImport("sqlite_probe", StringMarshalling = StringMarshalling.Utf8)] internal static partial int sqlite3_prepare_v2(nint db, string sql, int bytes, out nint statement, nint tail);
    [LibraryImport("sqlite_probe")] internal static partial int sqlite3_close(nint db);
    [LibraryImport("sqlite_probe")] internal static partial int sqlite3_step(nint statement);
    [LibraryImport("sqlite_probe")] internal static partial int sqlite3_reset(nint statement);
    [LibraryImport("sqlite_probe")] internal static partial int sqlite3_finalize(nint statement);
    [LibraryImport("sqlite_probe")] internal static partial int sqlite3_bind_int64(nint statement, int index, long value);
    [LibraryImport("sqlite_probe")] internal static partial long sqlite3_memory_used();
}
