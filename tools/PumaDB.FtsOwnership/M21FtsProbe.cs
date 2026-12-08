using System.Collections;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;

// Complete consumers and actual retained owners for isolated budget experiments.
// Reflection and explicit collections make these diagnostic companions only.
internal static partial class M21MemoryProbe
{
    internal static void Fts(string[] args)
    {
        if (args.Length != 5 || File.Exists(args[0]))
            throw new ArgumentException("output backend profile budgetMiB repository-root");
        string output = args[0], backend = args[1], profile = args[2];
        int budget = int.Parse(args[3]);
        NativeLibrary.SetDllImportResolver(typeof(M21MemoryProbe).Assembly, (name, _, _) => name == "m21_sqlite"
            ? NativeLibrary.Load(NativePath(args[4])) : 0);
        string directory = Path.Combine(Path.GetTempPath(), "pumadb-m21-fts-" + Guid.NewGuid());
        Directory.CreateDirectory(directory);
        List<object> samples = [], phases = [];
        using var peak = new PeakSampler();
        Connection? db = null;
        void Snapshot(string stage)
        {
            long heap = GC.GetTotalMemory(true), bytes = 0, entries = 0, pending = 0, undo = 0, retained = 0, arrays = 0;
            if (db?.Managed is { } managed)
                foreach (object resolved in Values(Member(managed, "_virtualTables")))
                {
                    object? table = Member(Member(resolved, "Virtual"), "Table");
                    if (table?.GetType().Name != "FtsTable") continue;
                    var cache = Member(table, "_reads5");
                    bytes += Long(cache, "EstimatedBytes"); entries += Long(cache, "Count");
                    foreach (object node in Values(Member(cache, "_entries")))
                    {
                        object entry = Member(node, "Value")!;
                        if (Member(entry, "Packed") is { } packed)
                        {
                            foreach (var (name, width) in new[] { ("Rowids", 8), ("_offsets", 4), ("_encoded", 1), ("_positions", 8) })
                                arrays += (Member(packed, name) as Array)?.LongLength * width ?? 0;
                        }
                        else if (Member(entry, "Index") is { } index)
                            arrays += Values(Member(index, "Terms")).Sum(rows => Values(rows).Sum(positions => Long(positions, "Capacity") * 8));
                    }
                    pending += Long(table, "_pendingBytes");
                    undo += (Member(table, "_pendingUndo") as ICollection)?.Count ?? 0;
                    foreach (object saved in Values(Member(table, "_savepoints")))
                        if (Member(saved, "Snapshot") is { } snapshot)
                            retained += Values(Member(snapshot, "Terms")).Sum(rows =>
                                Values(rows).Sum(positions => Long(positions, "Capacity") * 8));
                }
            Check(Status64(0, out long nativeBytes, out long nativePeak, 0));
            samples.Add(new { stage, heapBytesAfterForcedGc = heap, cacheChargeBytes = bytes, cacheEntries = entries,
                admittedPostingArrayPayloadBytes = arrays,
                pendingChargeBytes = pending, undoEntries = undo, snapshotPositionCapacityBytes = retained,
                borrowers = db?.Managed is { } m ? (Member(m, "_virtualReaders") as ICollection)?.Count ?? 0 : 0,
                nativeAllocatorBytes = nativeBytes, nativeAllocatorPeakBytes = nativePeak,
                sampledHeapPeakBytes = peak.Heap, sampledRssPeakBytes = peak.Rss });
        }
        void Measure(string phase, Action action)
        {
            long allocated = GC.GetAllocatedBytesForCurrentThread(), start = Stopwatch.GetTimestamp();
            TimeSpan gc = GC.GetTotalPauseDuration(); action();
            phases.Add(new { phase, elapsedMs = Stopwatch.GetElapsedTime(start).TotalMilliseconds,
                managedAllocatedBytes = backend == "managed" ? GC.GetAllocatedBytesForCurrentThread() - allocated : (long?)null,
                managedGcPauseMs = backend == "managed" ? (GC.GetTotalPauseDuration() - gc).TotalMilliseconds : (double?)null });
        }
        try
        {
            Snapshot("process-start");
            if (profile is "read-bytes" or "read-entries")
            {
                string path = Path.Combine(directory, "seed.db");
                // Both backends read the same native-produced layout. Preparation
                // of this fixture is outside every reported read phase.
                using (var seed = new Connection("native", 483, 2 << 20, 1 << 20, path))
                {
                    string document = string.Join(' ', Enumerable.Range(0, 112).Select(i => "term" + i));
                    seed.Exec("PRAGMA journal_mode=WAL;CREATE VIRTUAL TABLE f USING fts5(a);" +
                        "INSERT INTO f(f,rank) VALUES('automerge',0);" +
                        "WITH RECURSIVE r(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM r WHERE x<8192) " +
                        "INSERT INTO f(rowid,a) SELECT x,'" + document + " rare'||(x%512) FROM r;INSERT INTO f(f) VALUES('optimize')");
                }
                db = new(backend, 483, 2 << 20, 1 << 20, path);
                db.Exec("PRAGMA cache_size=483"); Snapshot("opened");
                using var query = db.Prepare("SELECT rowid FROM f WHERE f MATCH ?1");
                long expected = 8192L * 8193 / 2;
                void Read(string term)
                {
                    query.Bind(term); query.Drain();
                    if (term.StartsWith("term", StringComparison.Ordinal) && (query.Rows != 8192 || query.Sum != expected))
                        throw new Exception("Complete broad posting mismatch");
                    if (term.StartsWith("rare", StringComparison.Ordinal) && query.Rows != 16)
                        throw new Exception("Rare posting mismatch");
                    query.Reset();
                }
                Measure("cold-admission", () => Read("term0"));
                using var held = db.Prepare("SELECT rowid FROM f WHERE f MATCH 'term0'");
                if (!held.Step()) throw new Exception("Missing borrowing row");
                Snapshot("borrowed");
                int terms = profile == "read-bytes" ? 112 : 512;
                string prefix = profile == "read-bytes" ? "term" : "rare";
                Measure("rotation-first", () => { for (int i = 0; i < terms; i++) Read(prefix + i); });
                Snapshot("rotation-first-borrowed");
                Measure("rotation-second", () => { for (int i = 0; i < terms; i++) Read(prefix + i); });
                Snapshot("rotation-second-borrowed");
                void Complex()
                {
                    if (db.Scalar("SELECT count(*) FROM f WHERE f MATCH '\"term0 term1\"'") != 8192)
                        throw new Exception("Later phrase mismatch");
                    if (db.Scalar("SELECT rowid FROM f WHERE f MATCH 'term0' ORDER BY rank,rowid LIMIT 10") != 55 ||
                        db.Scalar("SELECT rowid FROM f WHERE f MATCH 'term0' AND length(snippet(f,0,'[',']','...',8))>0 LIMIT 20") != 210)
                        throw new Exception("Later rank/snippet mismatch");
                }
                Measure("later-complex", Complex);
                Measure("later-complex-repeat", () => { for (int i = 0; i < 8; i++) Complex(); });
                held.Drain(); if (held.Rows != 8192 || held.Sum != expected) throw new Exception("Evicted borrower changed");
                held.Reset(); Snapshot("borrower-reset");
                db.Exec("BEGIN;UPDATE f SET a='changed' WHERE rowid=1;ROLLBACK");
                Measure("after-rollback", () => Read("term0"));
                db.Exec("INSERT INTO f(f) VALUES('integrity-check')");
            }
            else if (profile is "pending-memory" or "pending-normal" or "pending-full")
            {
                string path = profile == "pending-memory" ? ":memory:" : Path.Combine(directory, "write.db");
                db = new(backend, 483, 2 << 20, 1 << 20, path);
                db.Exec("PRAGMA journal_mode=WAL;PRAGMA synchronous=" + (profile == "pending-normal" ? "NORMAL" : "FULL") +
                    ";PRAGMA wal_autocheckpoint=0;CREATE VIRTUAL TABLE f USING fts5(a);" +
                    $"INSERT INTO f(f,rank) VALUES('hashsize',{budget * 1048576});INSERT INTO f(f,rank) VALUES('automerge',0)");
                const int count = 16384;
                string body = "'common '" + string.Concat(Enumerable.Range(0, 8).Select(i => "||'token'||x||'" + (char)('a' + i) + " '"));
                Measure("ingest", () => db.Exec("BEGIN;WITH RECURSIVE r(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM r WHERE x<" + count +
                    ") INSERT INTO f(rowid,a) SELECT x," + body + " FROM r"));
                Snapshot("live-pending");
                Measure("pending-query", () => { if (db.Scalar("SELECT count(*) FROM f WHERE f MATCH 'common'") != count) throw new Exception("Pending query"); });
                Measure("nested-update", () => db.Exec("SAVEPOINT outer;UPDATE f SET a='replacement common' WHERE rowid<=64;" +
                    "SAVEPOINT inner;DELETE FROM f WHERE rowid<=32"));
                Snapshot("nested-savepoints");
                Measure("flush-rollback-commit", () => db.Exec("INSERT INTO f(f) VALUES('optimize');ROLLBACK TO inner;RELEASE inner;" +
                    "ROLLBACK TO outer;RELEASE outer;COMMIT"));
                Snapshot("committed");
                Measure("later-read", () => {
                    if (db.Scalar("SELECT sum(rowid) FROM f WHERE f MATCH 'common'") != count * (count + 1L) / 2 ||
                        db.Scalar("SELECT count(*) FROM f WHERE f MATCH 'replacement'") != 0) throw new Exception("Restored query");
                });
                Measure("merge-completion", () => db.Exec("INSERT INTO f(f) VALUES('optimize')"));
                Measure("no-work-merge", () => db.Exec("INSERT INTO f(f,rank) VALUES('merge',1)"));
                db.Exec("INSERT INTO f(f) VALUES('integrity-check')");
            }
            else throw new ArgumentException("Unknown FTS profile");
            db.Dispose(); db = null; Snapshot("disposed");
        }
        finally { db?.Dispose(); Directory.Delete(directory, true); }
        File.WriteAllText(output, JsonSerializer.Serialize(new {
            kind = "m21-fts-budgets-and-complete-consumers", backend, profile, budgetMiB = budget,
            engineSha256 = Hash(typeof(PumaDB.Api.Database).Assembly.Location), harnessSha256 = Hash(Assembly.GetExecutingAssembly().Location),
            phases, samples, method = "Diagnostic phase timings include public SQL preparation and complete execution. Explicit GC/reflection snapshots occur between phases and are excluded; this history does not replace the 448. Read fixtures are native-written; bytes and entry ceilings vary independently in a nonshipping build. Evicted entries remain borrowed by one live statement. Pending hashsize is the same nominal flush threshold in both engines, not equivalent physical memory. Complete writes include pending query, nested update/delete, forced flush, rollback, commit, later reads, optimize and no-work merge. Native allocator stats are process totals including the harness-created fixture. Heap/RSS sampled every 25 ms, 2-GiB RSS stop; retained heap uses forced GC. Admitted array payload sums actual rowid/offset/position array lengths or decoded list capacities, excluding array headers, map nodes, source pages and evicted borrowers. Charges exclude other owners and object overhead; no hard connection cap is claimed." },
            new JsonSerializerOptions { WriteIndented = true }) + "\n");
    }
}
