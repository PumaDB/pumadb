using System.Collections;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using PumaDB.Api;

// Supplemental consumers: native-created physical images, identical operations,
// explicit retained-memory observations. These do not change the original 448.
internal static partial class M21MemoryProbe
{
    internal static void Locality(string[] args)
    {
        if (args.Length != 5 || File.Exists(args[0]))
            throw new ArgumentException("output backend profile cache-pages repository-root");
        string output = args[0], backend = args[1], profile = args[2];
        int pages = int.Parse(args[3]);
        NativeLibrary.SetDllImportResolver(typeof(M21MemoryProbe).Assembly,
            (name, _, _) => name == "m21_sqlite" ? NativeLibrary.Load(NativePath(args[4])) : 0);
        string directory = Path.Combine(Path.GetTempPath(), "puma-m21-locality-" + Guid.NewGuid());
        Directory.CreateDirectory(directory);
        List<object> phases = [], samples = [];
        Connection? db = null;
        using var peak = new PeakSampler();
        void Snapshot(string stage)
        {
            long heap = GC.GetTotalMemory(true), charge = 0, entries = 0, budget = 0;
            if (db?.Managed is { } managed)
                foreach (object resolved in Values(Member(managed, "_virtualTables")))
                {
                    object? table = Member(Member(resolved, "Virtual"), "Table");
                    if (table?.GetType().Name != "RtreeTable") continue;
                    charge += Long(table, "_readBytes");
                    entries += (Member(table, "_readNodes") as ICollection)?.Count ?? 0;
                    budget += Long(table, "ReadBudget");
                }
            if (charge > budget) throw new Exception("RTREE cache exceeded its charge budget");
            Check(Status64(0, out long native, out long nativePeak, 0));
            samples.Add(new { stage, heapBytesAfterForcedGc = heap, cacheChargeBytes = charge, cacheEntries = entries,
                cacheBudgetBytes = budget, nativeAllocatorBytes = native, nativeAllocatorPeakBytes = nativePeak,
                sampledHeapPeakBytes = peak.Heap, sampledRssPeakBytes = peak.Rss });
        }
        void Measure(string phase, Action action)
        {
            bool jitInfo = Environment.GetEnvironmentVariable("PUMADB_M21_LOCALITY_JIT") == "1";
            var compile = jitInfo ? System.Runtime.JitInfo.GetCompilationTime(true) : default;
            long methods = jitInfo ? System.Runtime.JitInfo.GetCompiledMethodCount() : 0;
            long allocated = GC.GetAllocatedBytesForCurrentThread(), start = Stopwatch.GetTimestamp();
            var pause = GC.GetTotalPauseDuration();
            action();
            phases.Add(new { phase, elapsedMs = Stopwatch.GetElapsedTime(start).TotalMilliseconds,
                managedAllocatedBytes = backend == "managed" ? GC.GetAllocatedBytesForCurrentThread() - allocated : (long?)null,
                gcPauseMs = (GC.GetTotalPauseDuration() - pause).TotalMilliseconds,
                jitCompileMs = jitInfo ? (System.Runtime.JitInfo.GetCompilationTime(true) - compile).TotalMilliseconds : (double?)null,
                jitMethods = jitInfo ? System.Runtime.JitInfo.GetCompiledMethodCount() - methods : (long?)null });
        }
        try
        {
            Snapshot("process-start");
            string path = Path.Combine(directory, "seed.db");
            bool rtree = profile.StartsWith("rtree", StringComparison.Ordinal);
            int dimensions = rtree ? int.Parse(profile[5..]) : 0;
            const int rows = 12000;
            using (var seed = new Connection("native", 483, 2 << 20, 1 << 20, path))
            {
                seed.Exec("PRAGMA page_size=512;PRAGMA journal_mode=WAL");
                if (rtree)
                {
                    string columns = string.Join(',', Enumerable.Range(0, dimensions).Select(d => $"x{d},y{d}"));
                    string coordinates = string.Join(',', Enumerable.Range(0, dimensions).Select(d => $"x%{37 + d},x%{37 + d}+1"));
                    seed.Exec($"CREATE VIRTUAL TABLE r USING rtree(id,{columns});WITH RECURSIVE s(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM s WHERE x<{rows}) INSERT INTO r SELECT x,{coordinates} FROM s");
                }
                else
                {
                    int bytes = profile == "blob-overflow" ? 5000 : 24;
                    seed.Exec($"CREATE TABLE t(id INTEGER PRIMARY KEY,b);WITH RECURSIVE s(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM s WHERE x<1024) INSERT INTO t SELECT x,zeroblob({bytes}) FROM s;CREATE TABLE unrelated(v);INSERT INTO unrelated VALUES(0)");
                }
            }
            db = new(backend, Math.Max(1, pages), 2 << 20, 1 << 20, path);
            db.Exec($"PRAGMA cache_size={pages};PRAGMA synchronous=NORMAL");
            Snapshot("opened");
            if (rtree)
            {
                using var point = db.Prepare("SELECT * FROM r WHERE id=?1");
                void Point(int id)
                {
                    if (point.Managed is { } m) Check((int)m.Bind(1, id));
                    else Check(LocalityBindInt64(point.Native, 1, id));
                    point.Drain();
                    if (point.Rows != 1 || point.Sum != id) throw new Exception("RTREE point mismatch");
                    point.Reset();
                }
                Measure("first-point", () => Point(rows));
                using var broad = db.Prepare("SELECT * FROM r");
                void Broad()
                {
                    broad.Drain();
                    if (broad.Rows != rows || broad.Sum != rows * (rows + 1L) / 2) throw new Exception("RTREE broad mismatch");
                    broad.Reset();
                }
                Measure("first-broad", Broad); Snapshot("first-fill");
                using (var held = db.Prepare("SELECT id FROM r"))
                {
                    if (!held.Step()) throw new Exception("Missing retained snapshot");
                    Measure("broad-three", () => { for (int i = 0; i < 3; i++) Broad(); });
                    Measure("rotating-points", () => { for (int i = 0; i < 512; i++) Point(1 + i * 7919 % rows); });
                    held.Drain();
                    if (held.Rows != rows || held.Sum != rows * (rows + 1L) / 2) throw new Exception("Retained snapshot changed");
                    Snapshot("pressure-held");
                }
                Snapshot("reset");
                db.Exec("SAVEPOINT edit;DELETE FROM r WHERE id%7=0;ROLLBACK TO edit;RELEASE edit");
                Broad(); Snapshot("rollback");
                using var integrity = db.Prepare("SELECT rtreecheck('r')='ok'");
                integrity.Drain(); if (integrity.Sum != 1) throw new Exception("RTREE integrity failure");
            }
            else
            {
                byte[] bytes = new byte[1];
                long checksum = 0;
                void ReadOpen(int id)
                {
                    if (db.Managed is { } m)
                    { using var blob = m.OpenBlob("t", "b", id); blob.Read(0, bytes); }
                    else
                    {
                        Check(LocalityBlobOpen(db.Native, "main", "t", "b", id, 0, out nint blob));
                        try { Check(LocalityBlobRead(blob, bytes, 1, 0)); }
                        finally { Check(LocalityBlobClose(blob)); }
                    }
                    checksum += bytes[0];
                }
                db.Exec("BEGIN");
                Measure("first-open-read-close", () => ReadOpen(1024));
                Measure("rotating-open-read-close", () => { for (int i = 0; i < 2048; i++) ReadOpen(1 + i * 719 % 1024); });
                Snapshot("reads");
                db.Exec("SAVEPOINT edit;UPDATE unrelated SET v=1");
                Measure("after-mutation", () => { for (int i = 0; i < 256; i++) ReadOpen(1 + i * 719 % 1024); });
                db.Exec("ROLLBACK TO edit;RELEASE edit;COMMIT");
                if (checksum != 0 || db.Scalar("SELECT v FROM unrelated") != 0) throw new Exception("BLOB contents changed");
                Snapshot("rollback");
            }
            db.Dispose(); db = null; Snapshot("disposed");
        }
        finally { db?.Dispose(); Directory.Delete(directory, true); }
        File.WriteAllText(output, JsonSerializer.Serialize(new {
            kind = "m21-locality-consumer", backend, profile, cachePages = pages,
            engineSha256 = Hash(typeof(Database).Assembly.Location), harnessSha256 = Hash(typeof(M21MemoryProbe).Assembly.Location),
            timingIsPrimaryAcceptance = false,
            contract = "Native-created 512-byte WAL image; identical queries or C#-orchestrated native/managed BLOB API calls. Includes first use separately. Reflection/forced GC between phases, sampled peaks and process history make these supplemental only; never pooled into the 448.",
            phases, samples
        }, new JsonSerializerOptions { WriteIndented = true }) + "\n");
    }

    [LibraryImport("m21_sqlite", EntryPoint = "sqlite3_bind_int64")]
    private static partial int LocalityBindInt64(nint statement, int index, long value);
    [LibraryImport("m21_sqlite", EntryPoint = "sqlite3_blob_open", StringMarshalling = StringMarshalling.Utf8)]
    private static partial int LocalityBlobOpen(nint db, string schema, string table, string column, long rowid, int flags, out nint blob);
    [LibraryImport("m21_sqlite", EntryPoint = "sqlite3_blob_read")]
    private static partial int LocalityBlobRead(nint blob, [Out] byte[] bytes, int count, int offset);
    [LibraryImport("m21_sqlite", EntryPoint = "sqlite3_blob_close")]
    private static partial int LocalityBlobClose(nint blob);
}
