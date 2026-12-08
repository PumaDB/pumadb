using System.Collections;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Storage;
using PumaDB.Values;

// This is an isolated ownership probe, not another throughput benchmark. Full
// collections and reflection are deliberately absent from the original 448.
internal static partial class M21MemoryProbe
{
    private static string NativePath(string root) => Path.Combine(root, "artifacts/native/m16-diagnostics",
        OperatingSystem.IsWindows() ? "pumadb_m16_diagnostics.dll" :
        OperatingSystem.IsLinux() ? "libpumadb_m16_diagnostics.so" : "libpumadb_m16_diagnostics.dylib");

    internal static void Run(string[] args)
    {
        if (args.Length != 5 || File.Exists(args[0]))
            throw new ArgumentException("output backend connections profile repository-root");
        string output = args[0], backend = args[1], profile = args[3];
        int connections = int.Parse(args[2]);
        if (backend is not ("managed" or "native") || connections is not (1 or 8 or 64))
            throw new ArgumentException("Invalid probe configuration");
        string nativePath = NativePath(args[4]);
        NativeLibrary.SetDllImportResolver(typeof(M21MemoryProbe).Assembly,
            (name, _, _) => name == "m21_sqlite" ? NativeLibrary.Load(nativePath) : 0);
        bool capacity = profile is not ("owners" or "pressure");
        int rows = capacity ? 8192 : 512;
        int cachePages = profile switch { "pressure" => 1, "pager2" => 966, "pager4" => 1932, _ => 483 };
        long queryBytes = profile switch { "pressure" => 4096, "query2" => 4L << 20, "query4" => 8L << 20, _ => 2L << 20 };
        long undoBytes = profile switch { "pressure" => 4096, "undo2" => 2L << 20, "undo4" => 4L << 20, _ => 1L << 20 };
        if (profile is not ("owners" or "pressure" or "capacity-base" or "pager2" or "pager4" or "query2" or "query4" or "undo2" or "undo4"))
            throw new ArgumentException("Unknown memory profile");
        if (capacity && connections != 1) throw new ArgumentException("Capacity sweeps use one connection");

        List<Connection> databases = [];
        List<object> vfsOwners = [], samples = [], checks = [];
        using var monitor = new PeakSampler();
        long initialAllocated = GC.GetTotalAllocatedBytes(true);
        long sampledNativePeak = 0;
        Snapshot("process-start");
        try
        {
            for (int i = 0; i < connections; i++)
            {
                var db = new Connection(backend, cachePages, queryBytes, undoBytes);
                databases.Add(db);
                db.Exec($"PRAGMA cache_size={cachePages};CREATE TABLE t(id INTEGER PRIMARY KEY,v INTEGER,body TEXT);" +
                    $"WITH RECURSIVE s(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM s WHERE x<{rows}) " +
                    "INSERT INTO t SELECT x,x,printf('%08d',x)||replace(hex(zeroblob(256)),'0','x') FROM s;" +
                    "CREATE VIRTUAL TABLE f USING fts5(body,prefix='3');" +
                    "INSERT INTO f(rowid,body) SELECT id,'common database token'||id||' group'||(id%16) FROM t WHERE id<=512;" +
                    "CREATE VIRTUAL TABLE r USING rtree(id,x0,x1);INSERT INTO r SELECT id,id,id+1 FROM t;" +
                    "CREATE TABLE j AS SELECT id,json_object('n',id%16,'text',body,'a',json_array(id,2,3)) AS doc FROM t;");
                if (db.Managed is { } managed)
                    foreach (object pager in Pagers(managed))
                        if (Member(pager, "_ownedMemoryVfs") is { } owner) vfsOwners.Add(owner);
            }
            Snapshot("fixtures-open");
            foreach (var db in databases)
                foreach (string sql in new[] {
                    "SELECT id,body FROM t ORDER BY body DESC,id",
                    "SELECT rowid FROM f WHERE f MATCH 'common' ORDER BY rowid",
                    "SELECT json_extract(doc,'$.n'),json_extract(doc,'$.text') FROM j",
                    "SELECT id FROM r WHERE x0>=0 AND x1<=10000 ORDER BY id" })
                {
                    var cursor = db.Prepare(sql);
                    db.Held.Add(cursor);
                    for (int i = 0; i < 8; i++) if (!cursor.Step()) throw new Exception("Missing initial rows");
                }
            Snapshot("four-active-statements");
            foreach (var db in databases)
            {
                foreach (var cursor in db.Held) cursor.Drain();
                if (db.Held[0].Rows != rows || db.Held[1].Rows != 512 || db.Held[2].Rows != rows || db.Held[3].Rows != rows)
                    throw new Exception("Complete-consumption row count mismatch");
                checks.Add(new { stage = "read-results", rows, sortSum = db.Held[0].Sum, ftsSum = db.Held[1].Sum,
                    jsonSum = db.Held[2].Sum, rtreeSum = db.Held[3].Sum });
                if (db.Held[0].Sum != rows * (rows + 1L) / 2 || db.Held[1].Sum != 512L * 513 / 2 ||
                    db.Held[2].Sum != rows / 16 * 120L || db.Held[3].Sum != rows * (rows + 1L) / 2)
                    throw new Exception("Complete-consumption checksum mismatch");
                foreach (var cursor in db.Held) cursor.Reset();
            }
            Snapshot("after-complete-reset");
            foreach (var db in databases)
            {
                // Complete a common posting, borrow it, then fill/evict other
                // entries while the original reader is still active.
                db.Held[1].Drain(); db.Held[1].Reset();
                if (!db.Held[1].Step()) throw new Exception("Borrowed posting disappeared");
                using var search = db.Prepare("SELECT rowid FROM f WHERE f MATCH ?1");
                foreach (string term in Enumerable.Repeat("common", 8)
                    .Concat(Enumerable.Range(0, 32).Select(i => "group" + i % 16))
                    .Concat(Enumerable.Range(1, 160).Select(i => "token" + i)))
                { search.Bind(term); search.Drain(); search.Reset(); }
            }
            Snapshot("hot-rotating-unique-with-borrower");
            foreach (var db in databases)
            {
                foreach (var cursor in db.Held) cursor.Dispose();
                db.Held.Clear();
                db.Exec("BEGIN;SAVEPOINT outer;UPDATE t SET body=body||'outer' WHERE id%2=0;" +
                    "UPDATE f SET body='replacement common' WHERE rowid<=32;SAVEPOINT inner;" +
                    "UPDATE t SET body=body||'inner' WHERE id%3=0;UPDATE f SET body='nested common' WHERE rowid<=16;");
            }
            Snapshot("nested-savepoint-undo");
            foreach (var db in databases)
            {
                if (db.TryExec("INSERT INTO t VALUES(1,0,'duplicate')") == 0)
                    throw new Exception("Expected constraint failure");
                db.Exec("ROLLBACK TO inner;RELEASE inner;ROLLBACK TO outer;RELEASE outer;ROLLBACK;");
                if (db.TryExec("SELECT json_extract('{broken', '$.n')") == 0)
                    throw new Exception("Expected malformed JSON failure");
                if (db.Scalar("SELECT count(*) FROM t WHERE length(body)!=520") != 0 ||
                    db.Scalar("SELECT count(*) FROM f WHERE f MATCH 'replacement OR nested'") != 0)
                    throw new Exception("Failed statement/rollback changed data");
                db.Exec("INSERT INTO f(f) VALUES('integrity-check')");
            }
            checks.Add(new { stage = "nested-rollback-and-exception-cleanup", connections, passed = true });
            Snapshot("rollback-and-errors-cleared");
            foreach (var db in databases) db.Dispose();
            Snapshot("disposed");
            if (NativeReserved(vfsOwners) != 0) throw new Exception("Closed memory databases retain native mappings");
            checks.Add(new { stage = "closed-native-mappings", bytes = 0L, passed = true });
        }
        finally { foreach (var db in databases) db.Dispose(); }

        monitor.Dispose();
        File.WriteAllText(output, JsonSerializer.Serialize(new {
            kind = "m21-memory-lifetime", backend, connections, profile, rowsPerConnection = rows,
            cachePages, queryMemoryBytes = queryBytes, undoMemoryBytes = undoBytes,
            nativeQueryUndoBudgetEquivalent = false,
            engineSha256 = Hash(typeof(Database).Assembly.Location), harnessSha256 = Hash(typeof(M21MemoryProbe).Assembly.Location),
            nativeSha256 = Hash(nativePath), measuredAtUtc = DateTimeOffset.UtcNow,
            totalProcessAllocatedBytes = GC.GetTotalAllocatedBytes(true) - initialAllocated,
            observedManagedHeapPeakBytes = monitor.Heap, observedRssPeakBytes = monitor.Rss,
            sampledManagedVfsNativePeakBytes = sampledNativePeak,
            method = "Fresh process per backend/configuration. Untimed forced-GC ownership snapshots; 25-ms process heap/RSS sampling is a lower bound, not an exact allocation high-water. Process heap includes runtime/harness/results and pools, not only engine owners. Native SQLite status64 is allocator current/high-water; managed VFS native bytes are live NativeStorage capacities sampled at stages, not RSS or all process-native allocations. Query/undo settings have no equal native knob; native cache_size is matched. Four concurrent statements per connection; point results, full consumption, active FTS borrower across cache churn, nested rollback, errors and deterministic mapping release are verified. No throughput gain or original-448 ratio may be inferred from this probe.",
            samples, checks }, new JsonSerializerOptions { WriteIndented = true }) + "\n");
        Console.WriteLine($"{backend}/{connections}/{profile}: ownership and cleanup verified");

        void Snapshot(string stage)
        {
            long heapBefore = GC.GetTotalMemory(false), retained = GC.GetTotalMemory(true);
            long nativeReserved = NativeReserved(vfsOwners);
            sampledNativePeak = Math.Max(sampledNativePeak, nativeReserved);
            long cache = 0, undo = 0, ftsPending = 0, ftsCache = 0, rtree = 0, jsonBytes = 0, spill = 0, nativeStatementBytes = 0;
            int statements = 0, active = 0, jsonEntries = 0, undoEntries = 0, borrowingTables = 0;
            foreach (var db in databases)
            {
                if (db.Managed is { } managed)
                {
                    cache += managed.GetStatus(DatabaseStatus.CacheBytes).Current;
                    statements += (int)managed.GetStatus(DatabaseStatus.PreparedStatements).Current;
                    active += (int)managed.GetStatus(DatabaseStatus.ActiveStatements).Current;
                    borrowingTables += (Member(managed, "_virtualReaders") as ICollection)?.Count ?? 0;
                    foreach (object pager in Pagers(managed))
                    {
                        undo += Long(Member(pager, "_dirty"), "RetainedBytes") + Long(Member(pager, "_idleUndo"), "RetainedBytes");
                    }
                    foreach (object resolved in Values(Member(managed, "_virtualTables")))
                    {
                        object? table = Member(Member(resolved, "Virtual"), "Table");
                        ftsPending += Long(table, "_pendingBytes");
                        undoEntries += (Member(table, "_pendingUndo") as ICollection)?.Count ?? 0;
                        ftsCache += Long(Member(table, "_reads5"), "EstimatedBytes");
                        rtree += Long(table, "_readBytes");
                    }
                    foreach (var cursor in db.Held)
                    {
                        spill += cursor.Managed?.GetStatus(StatementStatus.SpillBytes) ?? 0;
                        object? scope = Member(Member(cursor.Managed, "_machine"), "_scope");
                        if (Member(scope, "JsonCache") is not IEnumerable entries) continue;
                        foreach (object entry in entries)
                        {
                            jsonEntries++;
                            jsonBytes += ((SqlValue)Member(entry, "Item1")!).ByteLength;
                            if (Member(Member(entry, "Item2"), "Data") is ReadOnlyMemory<byte> data) jsonBytes += data.Length;
                        }
                    }
                }
                else if (db.Native != 0)
                {
                    Check(DbStatus(db.Native, 1, out int used, out _, 0)); cache += used;
                    Check(DbStatus(db.Native, 3, out int statementBytes, out _, 0));
                    nativeStatementBytes += statementBytes;
                    statements += db.Held.Count;
                }
            }
            Check(Status64(0, out long sqliteBytes, out long sqlitePeak, 0));
            samples.Add(new { stage, heapBeforeGcBytes = heapBefore, retainedManagedHeapAfterGcBytes = retained,
                gcHeapAfterLastCollectionBytes = GC.GetGCMemoryInfo().HeapSizeBytes,
                processRssBytes = Process.GetCurrentProcess().WorkingSet64,
                gcCollections = new[] { GC.CollectionCount(0), GC.CollectionCount(1), GC.CollectionCount(2) },
                gcPauseMs = GC.GetTotalPauseDuration().TotalMilliseconds,
                sqliteAllocatorCurrentBytes = backend == "native" ? (long?)sqliteBytes : null,
                sqliteAllocatorHighWaterBytes = backend == "native" ? (long?)sqlitePeak : null,
                sqlitePreparedStatementBytes = backend == "native" ? (long?)nativeStatementBytes : null,
                managedVfsNativeReservedBytes = backend == "managed" ? (long?)nativeReserved : null,
                pagerCacheChargeBytes = cache, privateUndoRetainedBufferBytes = backend == "managed" ? (long?)undo : null,
                ftsPendingEstimatedBytes = backend == "managed" ? (long?)ftsPending : null, ftsUndoEntries = undoEntries,
                ftsReadCacheEstimatedBytes = backend == "managed" ? (long?)ftsCache : null,
                rtreeReadCacheEstimatedBytes = backend == "managed" ? (long?)rtree : null,
                jsonCachedInputAndParsedPayloadBytes = backend == "managed" ? (long?)jsonBytes : null,
                jsonEntries, preparedStatements = statements, activeStatements = backend == "managed" ? (int?)active : null,
                activeBorrowingVirtualTables = backend == "managed" ? (int?)borrowingTables : null,
                statementSpillBytes = backend == "managed" ? (long?)spill : null });
        }
    }

    private sealed class Connection : IDisposable
    {
        internal Database? Managed;
        internal nint Native;
        internal readonly List<Cursor> Held = [];
        internal Connection(string backend, int pages, long query, long undo, string path = ":memory:")
        {
            if (backend == "managed") Managed = Database.Open(path, new() {
                QueryMemoryBytes = query, Storage = new() { CachePages = pages, UndoMemoryBytes = undo } });
            else Check(Open(path, out Native));
        }
        internal int TryExec(string sql)
        {
            if (Managed is null) return Execute(Native, sql, 0, 0, 0);
            try { Managed.Execute(sql); return 0; }
            catch (EngineException e) { return (int)e.Code; }
        }
        internal void Exec(string sql) { int rc = TryExec(sql); if (rc != 0) throw new Exception($"SQL {rc}: {sql}: {Managed?.LastError}"); }
        internal Cursor Prepare(string sql) => new(this, sql);
        internal long Scalar(string sql) { using var s = Prepare(sql); s.Drain(); return s.Sum; }
        public void Dispose()
        {
            foreach (var cursor in Held) cursor.Dispose();
            Held.Clear(); Managed?.Dispose(); Managed = null;
            if (Native != 0) { Check(Close(Native)); Native = 0; }
        }
    }

    private sealed class Cursor : IDisposable
    {
        internal Statement? Managed;
        private nint _native;
        internal nint Native => _native;
        internal long Rows, Sum;
        internal Cursor(Connection owner, string sql)
        {
            if (owner.Managed is { } db)
            { var result = db.Prepare(sql); Check((int)result.Code); Managed = result.Statement!; }
            else Check(Prepare(owner.Native, sql, -1, out _native, 0));
        }
        internal bool Step()
        {
            int code = Managed is { } managed ? (int)managed.Step() : NativeStep(_native);
            if (code == 101) return false;
            if (code != 100) throw new Exception($"Step {code}: {Managed?.Database.LastError}");
            Rows++; Sum += Managed is { } s ? s.GetInt64(0) : ColumnInt64(_native, 0);
            return true;
        }
        internal void Drain() { while (Step()) { } }
        internal void Reset() { Check(Managed is { } m ? (int)m.Reset() : NativeReset(_native)); Rows = Sum = 0; }
        internal void Bind(string text)
        {
            if (Managed is { } m) Check((int)m.BindText(1, text));
            else Check(BindText(_native, 1, text, -1, -1));
        }
        public void Dispose() { Managed?.Dispose(); Managed = null; if (_native != 0) { Check(NativeFinalize(_native)); _native = 0; } }
    }

    private sealed class PeakSampler : IDisposable
    {
        private readonly CancellationTokenSource _stop = new();
        private readonly Thread _thread;
        private bool _disposed;
        internal long Heap, Rss;
        internal PeakSampler()
        {
            _thread = new Thread(() => {
                using var process = Process.GetCurrentProcess();
                while (!_stop.IsCancellationRequested)
                {
                    Heap = Math.Max(Heap, GC.GetTotalMemory(false));
                    process.Refresh(); Rss = Math.Max(Rss, process.WorkingSet64);
                    if (Rss > 2L << 30) Environment.FailFast("M21 probe exceeded the 2-GiB RSS envelope");
                    _stop.Token.WaitHandle.WaitOne(25);
                }
            }) { IsBackground = true };
            _thread.Start();
        }
        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true; _stop.Cancel(); _thread.Join(); _stop.Dispose();
        }
    }

    private static IEnumerable<object> Values(object? value) => value is IDictionary map ? map.Values.Cast<object>() : [];
    private static IEnumerable<object> Pagers(Database db) => Values(Member(db, "Schemas")).Select(s => Member(s, "Pager")!);
    private static object? Member(object? value, string name)
    {
        if (value is null) return null;
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        return value.GetType().GetField(name, flags)?.GetValue(value) ?? value.GetType().GetProperty(name, flags)?.GetValue(value);
    }
    private static long Long(object? value, string name) => Member(value, name) is { } number ? Convert.ToInt64(number) : 0;
    private static long NativeReserved(IEnumerable<object> owners)
    {
        long bytes = 0;
        foreach (object node in owners.Distinct(ReferenceEqualityComparer.Instance).SelectMany(v => Values(Member(v, "_files"))))
            if (Member(node, "_mappingStorage") is SafeHandle { IsClosed: false } storage) bytes += Long(storage, "_length");
        return bytes;
    }
    private static string Hash(string path) => Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(path)));
    private static void Check(int code) { if (code != 0) throw new Exception("SQLite result " + code); }

    [LibraryImport("m21_sqlite", EntryPoint = "sqlite3_open", StringMarshalling = StringMarshalling.Utf8)]
    private static partial int Open(string path, out nint db);
    [LibraryImport("m21_sqlite", EntryPoint = "sqlite3_close")]
    private static partial int Close(nint db);
    [LibraryImport("m21_sqlite", EntryPoint = "sqlite3_exec", StringMarshalling = StringMarshalling.Utf8)]
    private static partial int Execute(nint db, string sql, nint callback, nint context, nint error);
    [LibraryImport("m21_sqlite", EntryPoint = "sqlite3_prepare_v2", StringMarshalling = StringMarshalling.Utf8)]
    private static partial int Prepare(nint db, string sql, int length, out nint statement, nint tail);
    [LibraryImport("m21_sqlite", EntryPoint = "sqlite3_step")]
    private static partial int NativeStep(nint statement);
    [LibraryImport("m21_sqlite", EntryPoint = "sqlite3_reset")]
    private static partial int NativeReset(nint statement);
    [LibraryImport("m21_sqlite", EntryPoint = "sqlite3_finalize")]
    private static partial int NativeFinalize(nint statement);
    [LibraryImport("m21_sqlite", EntryPoint = "sqlite3_column_int64")]
    private static partial long ColumnInt64(nint statement, int column);
    [LibraryImport("m21_sqlite", EntryPoint = "sqlite3_bind_text", StringMarshalling = StringMarshalling.Utf8)]
    private static partial int BindText(nint statement, int index, string value, int bytes, nint destructor);
    [LibraryImport("m21_sqlite", EntryPoint = "sqlite3_status64")]
    private static partial int Status64(int operation, out long current, out long highwater, int reset);
    [LibraryImport("m21_sqlite", EntryPoint = "sqlite3_db_status")]
    private static partial int DbStatus(nint db, int operation, out int current, out int highwater, int reset);
}
