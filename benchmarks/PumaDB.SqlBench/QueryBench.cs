using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Storage;

internal static partial class QueryBench
{
    private sealed record Case(string Name, string Sql, int Executions = 8);
    private static readonly Case[] Cases =
    [
        new("scan", "SELECT id,k,v FROM t"),
        new("aggregate", "SELECT k,count(*),sum(v) FROM t GROUP BY k ORDER BY k"),
        new("sort_top100", "SELECT id,v FROM t ORDER BY v DESC,id LIMIT 100"),
        new("join", "SELECT t.id,u.w FROM t JOIN u ON t.k=u.k WHERE t.id<257", 4),
        new("left_join", "SELECT u.id,t.v FROM u LEFT JOIN t ON t.id=u.id*71", 4),
        new("full_join", "SELECT u.id,t.id FROM u FULL JOIN t ON t.id=u.id*71", 4),
        new("distinct_collation", "SELECT DISTINCT label FROM t ORDER BY label"),
        new("covering_range", "SELECT k,v FROM t WHERE k=7 AND v BETWEEN 100 AND 5000 ORDER BY v"),
        new("expression_index", "SELECT id FROM t WHERE v%17=3"),
        new("partial_index", "SELECT id,v FROM t WHERE k>8 AND v<100"),
        new("or_in", "SELECT id FROM t WHERE k IN (1,7,19) OR id=2000"),
        new("correlated_subquery", "SELECT id,(SELECT sum(v) FROM t WHERE t.k=u.k) FROM u", 4),
        new("derived_table", "SELECT x.k,x.n FROM (SELECT k,count(*) AS n FROM t GROUP BY k) AS x WHERE x.n>10"),
        new("union_all", "SELECT k FROM t WHERE id<32 UNION ALL SELECT k FROM u WHERE id<32"),
        new("intersect", "SELECT k FROM t WHERE id<32 INTERSECT SELECT k FROM u WHERE id>16"),
        new("cte_materialized", "WITH x AS MATERIALIZED (SELECT k,sum(v) AS s FROM t GROUP BY k) SELECT a.k,a.s+b.s FROM x a JOIN x b ON a.k=b.k"),
        new("recursive_cte", "WITH RECURSIVE n(x) AS (VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<256) SELECT sum(x) FROM n"),
        new("window_rank", "SELECT id,row_number() OVER (PARTITION BY k ORDER BY v,id) FROM t ORDER BY id LIMIT 64", 4),
        new("window_frame", "SELECT id,sum(v) OVER (ORDER BY id ROWS BETWEEN 3 PRECEDING AND 2 FOLLOWING EXCLUDE CURRENT ROW) FROM t ORDER BY id LIMIT 64", 4)
    ];

    internal static void Run(string root, string output)
    {
        string directory = Path.Combine(Path.GetTempPath(), "pumadb-query-bench-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var measurements = new List<object>(); int failures = 0;
        bool firstExecution=Environment.GetEnvironmentVariable("PUMADB_M17_FIRST_EXECUTION")=="1";
        string? only=Environment.GetEnvironmentVariable("PUMADB_QUERY_ONLY");
        int executionScale=int.TryParse(Environment.GetEnvironmentVariable("PUMADB_QUERY_SCALE"),out int scale)?Math.Clamp(scale,1,10000):1;
        int prepareScale=int.TryParse(Environment.GetEnvironmentVariable("PUMADB_QUERY_PREPARE_SCALE"),out int preparationScale)?Math.Clamp(preparationScale,1,64):1;
        try
        {
            string seed = Path.Combine(directory, "seed.db"); Check(NativeQuery.Fixture(seed));
            foreach (Case test in Cases)
            {
                if(only is not null && test.Name!=only)continue;
                string np = Path.Combine(directory, "native.db"), mp = Path.Combine(directory, "managed.db");
                File.Copy(seed, np, true); File.Copy(seed, mp, true);
                nint native = NativeQuery.Open(np); if (native == 0) throw new InvalidOperationException("Native open failed.");
                try
                {
                    Check(NativeQuery.Prepare(native, test.Sql), native);
                    nint planPointer = NativeQuery.Plan(native);
                    string nativePlan = Marshal.PtrToStringUTF8(planPointer) ?? ""; NativeQuery.Free(planPointer);
                    using var db = Database.Open(mp, new() { Storage = new() { Durability = Durability.Normal, CachePages = 128, AutoCheckpointPages = 0, CheckpointOnClose = false } });
                    db.Execute("BEGIN");
                    var preparation = db.Prepare(test.Sql); using Statement? statement = preparation.Statement;
                    IReadOnlyList<QueryPlanEntry>? managedPlan=statement?.GetQueryPlan();
                    string? failure = preparation.Code == ResultCode.Ok ? null : db.LastError?.Message ?? preparation.Code.ToString();
                    // Separate first-use evidence: preserve the original validation
                    // order and measure its existing execution, without extra warmups.
                    long coldStart=firstExecution?Stopwatch.GetTimestamp():0;
                    Check(NativeQuery.Run(native, 1, 0, out ulong expectedHash, out long expectedRows), native);
                    double coldNativeMs=firstExecution?Stopwatch.GetElapsedTime(coldStart).TotalMilliseconds:0;
                    object? cold=null;
                    if (failure is null)
                    {
                        try
                        {
                            long coldBytes=firstExecution?GC.GetAllocatedBytesForCurrentThread():0;
                            int gen0=firstExecution?GC.CollectionCount(0):0,gen1=firstExecution?GC.CollectionCount(1):0,gen2=firstExecution?GC.CollectionCount(2):0;
                            coldStart=firstExecution?Stopwatch.GetTimestamp():0;
                            var actual = ManagedRun(db, statement!, test.Sql, 1, false);
                            if(firstExecution)
                            {
                                double coldManagedMs=Stopwatch.GetElapsedTime(coldStart).TotalMilliseconds;
                                cold=new {nativeMs=coldNativeMs,managedMs=coldManagedMs,slowdown=coldManagedMs/coldNativeMs,
                                    allocatedBytes=GC.GetAllocatedBytesForCurrentThread()-coldBytes,
                                    gcCollections=new[]{GC.CollectionCount(0)-gen0,GC.CollectionCount(1)-gen1,GC.CollectionCount(2)-gen2},
                                    contract="First complete step/consume/reset on this statement and connection, after plan extraction; original family order, no added warmups. One observation per process; includes first-use JIT, not pure execution throughput."};
                            }
                            if (actual.Hash != expectedHash || actual.Rows != expectedRows) failure = "Typed result checksum/row count differs from SQLite.";
                        }
                        catch (Exception e) when (e is EngineException or InvalidOperationException) { failure = e.Message; }
                    }
                    if (failure is not null) failures++;
                    foreach (bool prepareOnly in new[] { true, false })
                    {
                        int operations = prepareOnly ? checked(250*prepareScale) : checked(test.Executions*executionScale);
                        List<double> nt = [], mt = []; List<long> allocations = [];
                        for (int repeat = -3; repeat < 7; repeat++)
                        {
                            if ((repeat & 1) == 0) { N(); M(); } else { M(); N(); }
                            void N()
                            {
                                long start = Stopwatch.GetTimestamp();
                                int code = NativeQuery.Run(native, operations, prepareOnly ? 1 : 0, out ulong hash, out long rows);
                                double ms = Stopwatch.GetElapsedTime(start).TotalMilliseconds; Check(code, native);
                                if (!prepareOnly && (hash != unchecked(expectedHash * (ulong)operations) || rows != expectedRows * operations))
                                    throw new InvalidOperationException("Native result changed across resets.");
                                if (repeat >= 0) nt.Add(ms);
                            }
                            void M()
                            {
                                if (failure is not null) return;
                                long before = GC.GetAllocatedBytesForCurrentThread(), start = Stopwatch.GetTimestamp();
                                var result = ManagedRun(db, statement!, test.Sql, operations, prepareOnly);
                                double ms = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
                                long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
                                if (!prepareOnly && (result.Hash != unchecked(expectedHash * (ulong)operations) || result.Rows != expectedRows * operations))
                                    throw new InvalidOperationException("Managed result changed across resets.");
                                if (repeat >= 0) { mt.Add(ms); allocations.Add(allocated); }
                            }
                        }
                        double nativeMs = Median(nt); double? managedMs = mt.Count == 0 ? null : Median(mt);
                        measurements.Add(new
                        {
                            workload = test.Name, phase = prepareOnly ? "prepare" : "execute", sql = test.Sql,
                            status = failure is null ? "measured" : "pending_or_incorrect", error = failure,
                            operationsPerRepeat = operations, nativePlan, managedPlan, expectedRows, expectedHash, cold,
                            native = new { elapsedMs = nativeMs, samplesMs = nt },
                            managed = managedMs is null ? null : new { elapsedMs = managedMs.Value, samplesMs = mt, allocatedBytesPerRepeat = allocations },
                            slowdown = managedMs / nativeMs
                        });
                        Console.WriteLine($"{test.Name} {(prepareOnly ? "prepare" : "execute")}: {(managedMs is null ? "pending: " + failure : (managedMs / nativeMs)!.Value.ToString("F3") + "x")}");
                    }
                }
                finally { Check(NativeQuery.Close(native)); }
                foreach (string path in new[] { np, mp }) foreach (string suffix in new[] { "", "-wal", "-shm" }) File.Delete(path + suffix);
            }
            string hash(string path) => Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(path)));
            var report = new
            {
                schemaVersion = 2, kind = "paired-m8-queries", measuredAtUtc = DateTimeOffset.UtcNow,
                managedAssemblySha256 = hash(typeof(Database).Assembly.Location),
                nativeSourceId = "2026-10-09 15:46:58 be8d059e9a49089ab2dce5ed26dd87aaf598fdc5fbe0b107c0dd758464bcd5e3",
                nativeAssemblySha256 = hash(Path.Combine(root, (OperatingSystem.IsWindows() ? "artifacts/native/query/pumadb_query_bench.dll" : OperatingSystem.IsLinux() ? "artifacts/native/query/libpumadb_query_bench.so" : "artifacts/native/query/libpumadb_query_bench.dylib"))),
                helperSourceSha256 = hash(Path.Combine(root, "tools/native/query-benchmark.c")),
                environment = new { os = RuntimeInformation.OSDescription, architecture = RuntimeInformation.ProcessArchitecture.ToString(), runtime = RuntimeInformation.FrameworkDescription, tieredCompilation = Environment.GetEnvironmentVariable("DOTNET_TieredCompilation") },
                fixture = new { version = "m8-queries-v1", rows = 2048, secondaryRows = 64, pageSize = 4096, cachePages = 128, mmapBytes = 0, threads = 1, durability = "NORMAL", heldReadTransaction = true },
                method = new { repeats = 7, warmups = 3, order = "alternating native/managed", slowdownFormula = "managed.elapsedMs / native.elapsedMs", validation = "typed multiset checksum and row count; independent differential tests validate ordered results", timing = "prepare/finalize and prepared step/consume/reset measured separately; access paths selected during prepare; setup/open/validation/plan extraction excluded; native execution batches remain in C", pending = "Missing or incorrect managed queries have null timing/ratio; no native production fallback." },
                measurements
            };
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(output))!);
            File.WriteAllText(output, JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }) + "\n");
            Console.WriteLine(output);
            if (failures != 0 && Environment.GetEnvironmentVariable("PUMADB_QUERY_ALLOW_PENDING") != "1") Environment.ExitCode = 1;
        }
        finally { Directory.Delete(directory, true); }
    }

    private static (ulong Hash, long Rows) ManagedRun(Database db, Statement statement, string sql, int count, bool prepareOnly)
    {
        ulong sum = 0; long rows = 0;
        for (int repeat = 0; repeat < count; repeat++)
        {
            if (prepareOnly)
            {
                var result = db.Prepare(sql); using var prepared = result.Statement;
                if (result.Code != ResultCode.Ok || prepared is null) throw new InvalidOperationException(db.LastError?.Message);
                sum += (uint)prepared.ColumnCount; continue;
            }
            ResultCode code;
            while ((code = statement.Step()) == ResultCode.Row)
            {
                rows++; ulong hash = Hash64(14695981039346656037UL, (uint)statement.ColumnCount);
                for (int c = 0; c < statement.ColumnCount; c++)
                {
                    ColumnType type = statement.GetColumnType(c); hash = HashByte(hash, (byte)type);
                    if (type == ColumnType.Integer) hash = Hash64(hash, unchecked((ulong)statement.GetInt64(c)));
                    else if (type == ColumnType.Real) hash = Hash64(hash, BitConverter.DoubleToUInt64Bits(statement.GetDouble(c)));
                    else if (type is ColumnType.Text or ColumnType.Blob)
                    {
                        ReadOnlySpan<byte> bytes = type == ColumnType.Text ? statement.GetTextUtf8(c) : statement.GetBlob(c);
                        hash = Hash64(hash, (uint)bytes.Length); foreach (byte b in bytes) hash = HashByte(hash, b);
                    }
                }
                sum = unchecked(sum + hash);
            }
            if (code != ResultCode.Done) throw new InvalidOperationException(db.LastError?.Message ?? code.ToString());
            if (statement.Reset() != ResultCode.Ok) throw new InvalidOperationException("Reset failed.");
        }
        return (sum, rows);
    }
    private static ulong HashByte(ulong hash, byte b) => unchecked((hash ^ b) * 1099511628211UL);
    private static ulong Hash64(ulong hash, ulong value) { for (int i = 0; i < 8; i++) { hash = HashByte(hash, (byte)value); value >>= 8; } return hash; }
    private static double Median(List<double> values) => values.Order().ElementAt(values.Count / 2);
    private static void Check(int code, nint db = 0) { if (code != 0) throw new InvalidOperationException($"Native {code}: {(db == 0 ? "" : Marshal.PtrToStringUTF8(NativeQuery.Error(db)))}"); }
    private static partial class NativeQuery
    {
        private const string Library = "pumadb_query_bench";
        [LibraryImport(Library, EntryPoint = "pumadb_query_fixture", StringMarshalling = StringMarshalling.Utf8)] internal static partial int Fixture(string path);
        [LibraryImport(Library, EntryPoint = "pumadb_query_open", StringMarshalling = StringMarshalling.Utf8)] internal static partial nint Open(string path);
        [LibraryImport(Library, EntryPoint = "pumadb_query_prepare", StringMarshalling = StringMarshalling.Utf8)] internal static partial int Prepare(nint db, string sql);
        [LibraryImport(Library, EntryPoint = "pumadb_query_run")] internal static partial int Run(nint db, int count, int prepare, out ulong hash, out long rows);
        [LibraryImport(Library, EntryPoint = "pumadb_query_plan")] internal static partial nint Plan(nint db);
        [LibraryImport(Library, EntryPoint = "pumadb_query_free")] internal static partial void Free(nint value);
        [LibraryImport(Library, EntryPoint = "pumadb_query_error")] internal static partial nint Error(nint db);
        [LibraryImport(Library, EntryPoint = "pumadb_query_close")] internal static partial int Close(nint db);
    }
}
