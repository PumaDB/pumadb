using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Storage;

internal static partial class BuiltinsBench
{
    private sealed record Case(string Name, string Sql, int Executions = 8);
    private static readonly Case[] Cases =
    [
        new("core_text", "SELECT length(label),upper(label),substr(label,2,4),instr(label,'a') FROM t"),
        new("core_numeric", "SELECT abs(v),round(v/7.0,3),sign(v),min(v,k) FROM t"),
        new("concat", "SELECT concat_ws(':',label,id,NULL,'') FROM t"),
        new("unicode", "SELECT unicode(unistr('\\+01F642')),unistr_quote(label||char(10)||'🙂') FROM t"),
        new("format_integer", "SELECT format('%08x:%+6d:%Q',v,id,label) FROM t"),
        new("format_real", "SELECT printf('%!.17g:%.3f',v/7.0,v/3.0) FROM t"),
        new("date_parse", "SELECT date('2024-02-29','+'||k||' months'),datetime(1700000000+v,'unixepoch') FROM t"),
        new("date_format", "SELECT strftime('%G-W%V-%u %j %f','2024-01-01','+'||v||' seconds') FROM t"),
        new("date_diff", "SELECT timediff('2024-03-01','2024-02-01'),unixepoch('2024-01-01','subsec') FROM t"),
        new("json_text_extract", "SELECT json_extract(j,'$.n'),json_extract(j,'$.a[1]') FROM t"),
        new("jsonb_extract", "SELECT jsonb_extract(jb,'$.n'),jsonb_extract(jb,'$.a[1]') FROM t"),
        new("json_operators", "SELECT j->'a',jb->>'n' FROM t"),
        new("json_construct", "SELECT json_object('id',id,'a',json_array(v,label,NULL)) FROM t"),
        new("jsonb_construct", "SELECT jsonb_object('id',id,'a',jsonb_array(v,label,NULL)) FROM t"),
        new("json_validate", "SELECT json_valid(j),json_valid(jb,8),json_error_position(j) FROM t"),
        new("json5", "SELECT json('{a:0x12,b:[Infinity,NaN,],/*c*/c:\"x\"}'),json_valid('{a:1}',2) FROM t"),
        new("json_mutate", "SELECT json_set(j,'$.n',v,'$.a[#]',id),json_remove(j,'$.s') FROM t"),
        new("jsonb_mutate", "SELECT jsonb_set(jb,'$.n',v,'$.a[#]',id),jsonb_remove(jb,'$.s') FROM t"),
        new("json_patch", "SELECT json_patch(j,'{\"a\":[1],\"s\":null,\"x\":true}') FROM t"),
        new("json_insert_array", "SELECT json_array_insert(j,'$.a[1]',id),jsonb_array_insert(jb,'$.a[0]',v) FROM t"),
        new("json_pretty", "SELECT json_pretty(j,' ') FROM t WHERE id<=256"),
        new("json_aggregate", "SELECT k,json_group_array(v ORDER BY id),json_group_object(id,label ORDER BY id) FROM t GROUP BY k"),
        new("jsonb_aggregate", "SELECT k,jsonb_group_array(v ORDER BY id),jsonb_group_object(id,label ORDER BY id) FROM t GROUP BY k"),
        new("json_window", "SELECT id,json_group_array(v) OVER(ORDER BY id ROWS 2 PRECEDING) FROM t ORDER BY id LIMIT 64"),
        new("json_each", "SELECT t.id,e.key,e.value FROM t,json_each(t.j,'$.a') e WHERE t.id<=64"),
        new("json_tree", "SELECT t.id,e.fullkey,e.type,e.atom FROM t,json_tree(t.jb) e WHERE t.id<=32"),
        new("jsonb_each", "SELECT key,value,type FROM jsonb_each('[1,{\"a\":[2]},[3]]')"),
        new("jsonb_tree", "SELECT key,value,type FROM jsonb_tree('{\"a\":[1,{\"b\":2}]}')"),
        new("pragma_tables", "SELECT name,type,ncol,wr,strict FROM pragma_table_list WHERE schema='main' ORDER BY name"),
        new("pragma_indexes", "SELECT name,seqno,cid,desc,coll,key FROM pragma_index_xinfo('t_k_v') ORDER BY seqno")
    ];

    private static readonly Case[] ParityCases =
    [
        new("math_numeric", "SELECT sqrt(abs(v)),pow(k,2),ceil(v/7.0),floor(v/7.0),mod(v,7) FROM t"),
        new("math_transcendental", "SELECT sin(v*0.001),cos(v*0.001),ln(abs(v)+1.0),atan2(v,k) FROM t"),
        new("median_unsorted", "SELECT median(v) FROM t",32),
        new("median_table_scan", "SELECT median(v) FROM t NOT INDEXED",32),
        new("median_covering_filtered", "SELECT median(v) FILTER(WHERE k%3=0) FROM t",32),
        new("median_distinct", "SELECT median(DISTINCT v) FROM t",32),
        new("median_expression", "SELECT median(v/7.0),percentile_cont(-v,0.25) FROM t",32),
        new("median_index_range", "SELECT median(v) FROM t WHERE k=7",64),
        new("aggregate_covering_control", "SELECT count(v),sum(v),avg(v) FROM t",32),
        new("percentiles_unsorted", "SELECT percentile(v,25),percentile_cont(v,0.9),percentile_disc(v,0.9) FROM t",32),
        new("percentiles_grouped", "SELECT k,median(v),percentile_cont(v,0.95) FROM t GROUP BY k",16),
        new("median_sliding_32", "SELECT id,median(v) OVER(ORDER BY id ROWS 31 PRECEDING) FROM t"),
        new("percentiles_sliding_128", "SELECT id,percentile_cont(v,0.9) OVER w,percentile_disc(v,0.25) OVER w FROM t WINDOW w AS(ORDER BY id ROWS 127 PRECEDING)"),
        new("json_filtered_key", "SELECT t.id,e.value FROM t,json_each(t.j) e WHERE e.key='n'"),
    ];

    internal static void Run(string root, string output,bool parityFeatures=false)
    {
        string directory = Path.Combine(Path.GetTempPath(), "pumadb-builtins-bench-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var measurements = new List<object>(); int failures = 0;
        bool firstExecution=Environment.GetEnvironmentVariable("PUMADB_M17_FIRST_EXECUTION")=="1";
        string? only=Environment.GetEnvironmentVariable("PUMADB_BUILTINS_ONLY");
        int executionScale=int.TryParse(Environment.GetEnvironmentVariable("PUMADB_BUILTINS_SCALE"),out int scale)?Math.Clamp(scale,1,10000):1;
        int prepareScale=int.TryParse(Environment.GetEnvironmentVariable("PUMADB_BUILTINS_PREPARE_SCALE"),out int preparationScale)?Math.Clamp(preparationScale,1,10000):1;
        try
        {
            string seed = Path.Combine(directory, "seed.db"); Check(NativeQuery.Fixture(seed));
            foreach (Case test in parityFeatures?ParityCases:Cases)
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
                schemaVersion = 2, kind = "paired-m9-builtins", measuredAtUtc = DateTimeOffset.UtcNow,
                managedAssemblySha256 = hash(typeof(Database).Assembly.Location),
                nativeSourceId = "2026-10-09 15:46:58 be8d059e9a49089ab2dce5ed26dd87aaf598fdc5fbe0b107c0dd758464bcd5e3",
                nativeAssemblySha256 = hash(Path.Combine(root, (OperatingSystem.IsWindows() ? "artifacts/native/builtins/pumadb_builtins_bench.dll" : OperatingSystem.IsLinux() ? "artifacts/native/builtins/libpumadb_builtins_bench.so" : "artifacts/native/builtins/libpumadb_builtins_bench.dylib"))),
                helperSourceSha256 = hash(Path.Combine(root, "tools/native/builtins-benchmark.c")),
                includedHelperSourceSha256 = hash(Path.Combine(root, "tools/native/query-benchmark.c")),
                environment = new { os = RuntimeInformation.OSDescription, architecture = RuntimeInformation.ProcessArchitecture.ToString(), runtime = RuntimeInformation.FrameworkDescription, tieredCompilation = Environment.GetEnvironmentVariable("DOTNET_TieredCompilation") },
                fixture = new { version = "m9-builtins-v2", rows = 2048, secondaryRows = 64, pageSize = 4096, cachePages = 128, mmapBytes = 0, threads = 1, durability = "NORMAL", heldReadTransaction = true },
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
        private const string Library = "pumadb_builtins_bench";
        [LibraryImport(Library, EntryPoint = "pumadb_builtins_fixture", StringMarshalling = StringMarshalling.Utf8)] internal static partial int Fixture(string path);
        [LibraryImport(Library, EntryPoint = "pumadb_query_open", StringMarshalling = StringMarshalling.Utf8)] internal static partial nint Open(string path);
        [LibraryImport(Library, EntryPoint = "pumadb_query_prepare", StringMarshalling = StringMarshalling.Utf8)] internal static partial int Prepare(nint db, string sql);
        [LibraryImport(Library, EntryPoint = "pumadb_query_run")] internal static partial int Run(nint db, int count, int prepare, out ulong hash, out long rows);
        [LibraryImport(Library, EntryPoint = "pumadb_query_plan")] internal static partial nint Plan(nint db);
        [LibraryImport(Library, EntryPoint = "pumadb_query_free")] internal static partial void Free(nint value);
        [LibraryImport(Library, EntryPoint = "pumadb_query_error")] internal static partial nint Error(nint db);
        [LibraryImport(Library, EntryPoint = "pumadb_query_close")] internal static partial int Close(nint db);
    }
}
