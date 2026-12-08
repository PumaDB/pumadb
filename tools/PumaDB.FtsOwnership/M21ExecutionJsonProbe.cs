using System.Collections;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using PumaDB.Api;

internal static partial class M21MemoryProbe
{
    // Companions deliberately include API consumption on both sides. They do
    // not replace the frozen C-batched native measurements in the original 448.
    internal static void ExecutionJson(string[] args)
    {
        string output = args[0], backend = args[1], mode = args[2], root = args[3];
        string? only = args.Length > 4 && args[4] != "*" ? args[4] : null;
        int operations = args.Length > 5 ? int.Parse(args[5]) : 1;
        if (operations is < 1 or > 64) throw new ArgumentException("Invalid operation multiplier");
        if (File.Exists(output)) throw new ArgumentException("Preserve earlier evidence");
        NativeLibrary.SetDllImportResolver(typeof(M21MemoryProbe).Assembly,
            (name, _, _) => name == "m21_sqlite" ? NativeLibrary.Load(NativePath(root)) : 0);
        using var monitor = new PeakSampler();
        List<object> measurements = [];
        if (mode == "sort")
        {
            foreach (int mib in new[] { 2, 4, 8 })
            foreach (int rows in new[] { 2048, 8192 })
            {
                using var db = new Connection(backend, 483, mib * (1L << 20), 1L << 20);
                db.Exec("CREATE TABLE t(id INTEGER PRIMARY KEY,body TEXT);" +
                    $"WITH RECURSIVE n(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<{rows}) " +
                    "INSERT INTO t SELECT x,printf('%08d',x)||replace(hex(zeroblob(256)),'0','x') FROM n");
                foreach (string suffix in new[] { "", " LIMIT 3", " LIMIT 100" })
                    Measure(db, $"sort-{rows}-{mib}MiB{suffix}", "SELECT id,body FROM t ORDER BY body DESC,id" + suffix);
            }
        }
        else if (mode == "json")
        {
            foreach ((int length, int rotation) in new[] {
                (64,1),(64,4),(64,8),(64,16),(64,32),(64,128),
                (16384,1),(16384,4),(16384,8),(16384,16),(16384,32),(16384,128),
                (262144,4),(262144,8),(262144,16) })
            {
                using var db = new Connection(backend, 483, 2L << 20, 1L << 20);
                db.Exec("CREATE TABLE t(j TEXT)");
                string[] documents = Enumerable.Range(0, rotation).Select(i =>
                    "{\"n\":" + i + ",\"pad\":\"" + new string('x', length) + "\",\"a\":[1,2,3]}").ToArray();
                using (var insert = db.Prepare("INSERT INTO t VALUES(?1)"))
                    for (int i = 0; i < 128; i++) { insert.Bind(documents[i % rotation]); insert.Drain(); insert.Reset(); }
                Measure(db, $"extract-{length}-{rotation}", "SELECT json_extract(j,'$.n'),json_extract(j,'$.a[1]') FROM t");
                if (rotation == 128) Measure(db, $"render-{length}-changing", "SELECT json(j),json_set(j,'$.n',rowid) FROM t");
            }
            foreach (string encoding in new[] { "UTF-8", "UTF-16le", "UTF-16be" })
            foreach (int length in new[] { 8, 4096 })
            {
                using var db = new Connection(backend, 483, 2L << 20, 1L << 20);
                db.Exec($"PRAGMA encoding='{encoding}';CREATE TABLE t(x)");
                string key = new('a', length);
                Measure(db, $"root-{encoding}-{length}", $"SELECT value FROM json_each('{{\"{key}\":[1,2,3]}}','$.{key}')");
            }
        }
        else if (mode == "owners")
        {
            foreach (int connections in new[] { 1, 8, 64 })
            foreach (int active in new[] { 1, 4, 32 })
            {
                long before = GC.GetTotalMemory(true);
                List<Connection> owners = [];
                for (int i = 0; i < connections; i++)
                {
                    var db = new Connection(backend, 483, 2L << 20, 1L << 20); owners.Add(db);
                    for (int j = 0; j < active; j++)
                    {
                        // Suspend after several distinct documents, then keep
                        // the oldest result alive while cache entries rotate.
                        var cursor = db.Prepare("WITH RECURSIVE n(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<32) " +
                            "SELECT json_object('x',x,'s',json_extract('{\"a\":1}','$.a')) FROM n");
                        db.Held.Add(cursor);
                        for (int k = 0; k < 8; k++) if (!cursor.Step()) throw new Exception("Missing owner row");
                    }
                }
                long held = GC.GetTotalMemory(true); long cacheBytes = owners.Sum(CacheBytes);
                foreach (var db in owners) foreach (var cursor in db.Held) { cursor.Drain(); cursor.Reset(); }
                long reset = GC.GetTotalMemory(true), resetCache = owners.Sum(CacheBytes);
                foreach (var db in owners) db.Dispose(); owners.Clear();
                long disposed = GC.GetTotalMemory(true);
                if (resetCache != 0) throw new Exception("JSON cache survived reset");
                Status64(0, out long nativeBytes, out _, 0);
                if (nativeBytes != 0) throw new Exception("Native ownership leaked");
                measurements.Add(new { connections, active, before, held, reset, disposed, cacheBytes, resetCache, nativeBytes });
            }
            foreach (int mib in new[] { 2, 4, 8 })
            {
                long before = GC.GetTotalMemory(true);
                using var db = new Connection(backend, 483, mib * (1L << 20), 1L << 20);
                db.Exec("CREATE TABLE t(id INTEGER PRIMARY KEY,body TEXT);" +
                    "WITH RECURSIVE n(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<2048) " +
                    "INSERT INTO t SELECT x,printf('%08d',x)||replace(hex(zeroblob(256)),'0','x') FROM n");
                for (int i = 0; i < 4; i++)
                {
                    var cursor = db.Prepare("SELECT id,body FROM t ORDER BY body DESC,id");
                    db.Held.Add(cursor);
                    if (!cursor.Step()) throw new Exception("Missing overlap sort row");
                    Consume(cursor);
                }
                long held = GC.GetTotalMemory(true);
                foreach (var cursor in db.Held)
                {
                    while (cursor.Step()) Consume(cursor);
                    if (cursor.Rows != 2048) throw new Exception("Overlap sort lost rows");
                    cursor.Reset();
                }
                long reset = GC.GetTotalMemory(true);
                db.Dispose();
                measurements.Add(new { name="four-active-sorts", mib, before, held, reset, disposed=GC.GetTotalMemory(true) });
            }
        }
        else throw new ArgumentException("Unknown mode");
        File.WriteAllText(output, JsonSerializer.Serialize(new {
            kind = "m21-execution-json-companion", backend, mode, only, operations, engineSha256 = Hash(typeof(Database).Assembly.Location),
            harnessSha256 = Hash(typeof(M21MemoryProbe).Assembly.Location),
            nativeSha256 = Hash(NativePath(root)),
            runtime = Environment.GetEnvironmentVariable("DOTNET_TieredCompilation"),
            cacheEntries = Environment.GetEnvironmentVariable("PUMADB_JSON_CACHE_ENTRIES"),
            cacheMiB = Environment.GetEnvironmentVariable("PUMADB_JSON_CACHE_MIB"),
            peakManagedHeap = monitor.Heap, peakRss = monitor.Rss,
            contract = "Cold preparation/first row/complete/reset, then two warmups and seven complete consumption/reset samples. Reflection and full GC occur outside timed work. Native uses the same API consumer, not original C batches. Query budgets have no equal native per-operator setting. Cache charge includes complete backing arrays and capacity; live borrower ownership also appears in heap/RSS.",
            measurements }, new JsonSerializerOptions { WriteIndented = true }) + "\n");

        void Measure(Connection db, string name, string sql)
        {
            if (only is not null && name != only) return;
            long start = Stopwatch.GetTimestamp();
            using var cursor = db.Prepare(sql);
            double prepareMs = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            start = Stopwatch.GetTimestamp();
            if (!cursor.Step()) throw new Exception("Empty companion");
            ulong coldHash = Consume(cursor);
            double firstRowMs = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            long cache = CacheBytes(db), activeHeap = GC.GetTotalMemory(true);
            // The retained-memory observation is outside the completion clock.
            start = Stopwatch.GetTimestamp();
            while (cursor.Step()) coldHash = unchecked(coldHash + Consume(cursor));
            long rows = cursor.Rows;
            long spill = cursor.Managed?.GetStatus(StatementStatus.SpillBytes) ?? 0;
            cursor.Reset();
            double remainingMs = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            List<object> samples = [];
            for (int repeat = -2; repeat < 7; repeat++)
            {
                long allocated = GC.GetAllocatedBytesForCurrentThread();
                int g0 = GC.CollectionCount(0), g1 = GC.CollectionCount(1), g2 = GC.CollectionCount(2);
                start = Stopwatch.GetTimestamp(); ulong checksum = 0;
                long count = 0;
                for (int operation = 0; operation < operations; operation++)
                {
                    while (cursor.Step()) checksum = unchecked(checksum + Consume(cursor));
                    count += cursor.Rows; cursor.Reset();
                }
                double elapsedMs = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
                if (count != rows * operations || checksum != unchecked(coldHash * (ulong)operations)) throw new Exception("Reset/consume mismatch");
                if (repeat >= 0) samples.Add(new { elapsedMs, allocatedBytes = GC.GetAllocatedBytesForCurrentThread() - allocated,
                    gc = new[] { GC.CollectionCount(0)-g0, GC.CollectionCount(1)-g1, GC.CollectionCount(2)-g2 } });
            }
            long resetCache = CacheBytes(db);
            if (resetCache != 0) throw new Exception("Parse-cache owner survived reset");
            // Separate untimed replay: the first row alone cannot expose the
            // full rotating working set. Count backing allocations at pressure.
            for (int i = 0; i < 32 && cursor.Step(); i++) cache = Math.Max(cache, CacheBytes(db));
            activeHeap = Math.Max(activeHeap, GC.GetTotalMemory(true));
            cursor.Reset();
            if (CacheBytes(db) != 0) throw new Exception("Pressure replay survived reset");
            measurements.Add(new { name, sql, rows, checksum = coldHash, prepareMs, firstRowMs, remainingMs, samples,
                spillBytes = spill, cacheRetainedBytes = cache, activeManagedHeap = activeHeap, resetCache,
                resetManagedHeap = GC.GetTotalMemory(true) });
        }
    }

    private static unsafe ulong Consume(Cursor cursor)
    {
        ulong hash = 14695981039346656037;
        int count = cursor.Managed?.ColumnCount ?? LabColumnCount(cursor.Native);
        for (int i = 0; i < count; i++)
        {
            int type = cursor.Managed is { } m ? (int)m.GetColumnType(i) : LabColumnType(cursor.Native,i);
            hash = unchecked((hash ^ (uint)type) * 1099511628211);
            if (type is 1 or 2)
            {
                long value = type == 1 ? cursor.Managed?.GetInt64(i) ?? ColumnInt64(cursor.Native,i)
                    : BitConverter.DoubleToInt64Bits(cursor.Managed?.GetDouble(i) ?? LabColumnDouble(cursor.Native,i));
                hash = unchecked((hash ^ (ulong)value) * 1099511628211);
            }
            else if (type is 3 or 4)
            {
                ReadOnlySpan<byte> bytes = cursor.Managed is { } managed
                    ? type == 3 ? managed.GetTextUtf8(i) : managed.GetBlob(i)
                    : new ReadOnlySpan<byte>((void*)(type == 3 ? LabColumnText(cursor.Native,i) : LabColumnBlob(cursor.Native,i)),LabColumnBytes(cursor.Native,i));
                foreach (byte value in bytes) hash = unchecked((hash ^ value) * 1099511628211);
            }
        }
        return hash;
    }

    private static long CacheBytes(Connection db)
    {
        if (db.Managed is null) return 0;
        long bytes = 0; HashSet<object> seen = new(ReferenceEqualityComparer.Instance);
        foreach (var statement in db.Managed.GetStatements())
        {
            var scope = Member(Member(statement,"_machine"),"_scope");
            if (Member(scope,"JsonCache") is not IEnumerable entries) continue;
            bytes += 32 + 24 + Long(Member(scope,"JsonCache"),"Capacity") * 40;
            foreach (object entry in entries)
            {
                bytes += 32;
                foreach (object? memory in new[] { Member(Member(entry,"Item1"),"ByteMemory"),Member(Member(entry,"Item2"),"Data") })
                    if (memory is ReadOnlyMemory<byte> data && MemoryMarshal.TryGetArray(data,out var array) && seen.Add(array.Array!)) bytes += 24 + array.Array!.Length;
            }
        }
        return bytes;
    }

    [LibraryImport("m21_sqlite", EntryPoint="sqlite3_column_count")] private static partial int LabColumnCount(nint s);
    [LibraryImport("m21_sqlite", EntryPoint="sqlite3_column_type")] private static partial int LabColumnType(nint s,int i);
    [LibraryImport("m21_sqlite", EntryPoint="sqlite3_column_text")] private static partial nint LabColumnText(nint s,int i);
    [LibraryImport("m21_sqlite", EntryPoint="sqlite3_column_blob")] private static partial nint LabColumnBlob(nint s,int i);
    [LibraryImport("m21_sqlite", EntryPoint="sqlite3_column_bytes")] private static partial int LabColumnBytes(nint s,int i);
    [LibraryImport("m21_sqlite", EntryPoint="sqlite3_column_double")] private static partial double LabColumnDouble(nint s,int i);
}
