using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Storage;
using PumaDB.Values;

internal static class DmlBench
{
    private const int Repeats = 7;
    private sealed record Case(string Name, string Sql, int Kind, int Operations, int SeedRows = 128)
    {
        internal int Parameters => Kind == 3 ? 3 : 2;
        internal int ResultRows => Kind is 2 or 3 or 5 or 6 ? SeedRows : Operations;
    }

    internal static void Run(string root, string output, bool sustained = false)
    {
        string directory = Path.Combine(Path.GetTempPath(), "pumadb-dml-bench-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            Case[] cases =
            [
                new("strict_checked_generated_unique_insert", "INSERT INTO t(id,value) VALUES(?1,?2)", 0, 1024),
                new("after_insert_trigger_audit", "INSERT INTO t(id,value) VALUES(?1,?2)", 1, 1024),
                new("indexed_update_same_rowid", "UPDATE t SET value=?2 WHERE id=?1", 2, 1024),
                new("indexed_update_changed_rowid", "UPDATE t SET id=?2,value=?3 WHERE id=?1", 3, 1024),
                new("foreign_key_parent_lookup_insert", "INSERT INTO t(id,value) VALUES(?1,?2)", 4, 512),
                new("indexed_update_interior_pages", "UPDATE t SET value=?2 WHERE id=?1", 2, 16384, 8192),
                new("indexed_update_moving_rowids", "UPDATE t SET id=?2,value=?3 WHERE id=?1", 3, 16384, 8192),
                new("indexed_update_all_values_changed", "UPDATE t SET value=?2 WHERE id=?1", 5, 1024),
                new("indexed_update_interior_all_values_changed", "UPDATE t SET value=?2 WHERE id=?1", 5, 16384, 8192),
                new("update_with_unaffected_index", "UPDATE t SET value=?2 WHERE id=?1", 6, 1024)
            ];
            // Longer update loops reduce the influence of sub-millisecond
            // scheduling/frequency changes. Keep the original profiles intact;
            // more update passes also cross additional key-width boundaries.
            if (sustained) cases = cases.Where(test => test.Kind is 2 or 3 or 5 or 6)
                .Select(test => test with { Operations = 131072 }).ToArray();
            List<object> measurements = [];Dictionary<string, string> fixtures = [];
            foreach (Case test in cases)
            {
                string fixture = Path.Combine(directory, $"fixture-{test.Name}.db");
                CheckNative(DmlNative.Fixture(fixture, test.Kind, test.SeedRows));
                fixtures[test.Name] = Hash(fixture);
                nint initial = OpenNative(fixture);
                try { CheckNative(DmlNative.Verify(initial, test.Kind, 0, test.SeedRows), initial); }
                finally { CheckNative(Native.Close(initial)); }
                double[] nativeMs = new double[Repeats], managedMs = new double[Repeats];
                long[] allocated = new long[Repeats];int[][] collections = new int[Repeats][];
                for (int repeat = -4; repeat < Repeats; repeat++)
                {
                    if ((repeat & 1) == 0) { RunNative(repeat);RunManaged(repeat); }
                    else { RunManaged(repeat);RunNative(repeat); }
                }
                double slowdown = Median(managedMs) / Median(nativeMs);
                measurements.Add(new
                {
                    workload = test.Name, sql = test.Sql, operationsPerRepeat = test.Operations,
                    operationUnit = "top-level changed row", seedRows = test.Kind >= 2 ? test.SeedRows : 0,
                    finalRows = test.ResultRows, parameterCount = test.Parameters,
                    explicitWriteTransaction = true, foreignKeys = true, durability = "NORMAL",
                    native = Summary(nativeMs), managed = new
                    {
                        elapsedMs = Median(managedMs), samplesMs = managedMs, minimumMs = managedMs.Min(), maximumMs = managedMs.Max(),
                        allocatedBytesPerRepeat = allocated, allocatedBytesPerOperation = allocated.Order().ElementAt(Repeats / 2) / (double)test.Operations,
                        gcCollectionsPerRepeat = collections
                    }, slowdown
                });
                Console.WriteLine($"DML {test.Name}: native {Median(nativeMs):F3} ms; managed {Median(managedMs):F3} ms; {slowdown:F3}x");

                void RunNative(int repeat)
                {
                    string path = Path.Combine(directory, $"n-{test.Name}-{repeat}.db");File.Copy(fixture, path);
                    nint handle = OpenNative(path), statement = 0;
                    try
                    {
                        CheckNative(Native.Exec(handle, "BEGIN IMMEDIATE"), handle);
                        CheckNative(DmlNative.Prepare(handle, test.Sql, test.Kind, out statement), handle);
                        long start = Stopwatch.GetTimestamp();
                        int rc = DmlNative.Batch(statement, test.Kind, test.Operations, test.SeedRows, out long changes);
                        long stop = Stopwatch.GetTimestamp();
                        CheckNative(rc, handle);CheckChanges(changes, test.Operations);
                        if (repeat >= 0) nativeMs[repeat] = (stop - start) * 1000.0 / Stopwatch.Frequency;
                        int done = DmlNative.FinalizeStatement(statement);statement = 0;CheckNative(done, handle);
                        CheckNative(Native.Exec(handle, "COMMIT"), handle);
                        CheckNative(DmlNative.Verify(handle, test.Kind, test.Operations, test.SeedRows), handle);
                    }
                    finally
                    {
                        try { if (statement != 0) CheckNative(DmlNative.FinalizeStatement(statement), handle); }
                        finally { CheckNative(Native.Close(handle)); }
                    }
                }

                void RunManaged(int repeat)
                {
                    string path = Path.Combine(directory, $"m-{test.Name}-{repeat}.db");File.Copy(fixture, path);
                    using (var database = Database.Open(path, new()
                    {
                        ForeignKeys = true,
                        Storage = new() { Durability = Durability.Normal, CachePages = 128, AutoCheckpointPages = 0, CheckpointOnClose = false }
                    }))
                    {
                        database.Execute("BEGIN IMMEDIATE");
                        PrepareResult prepared = database.Prepare(test.Sql);
                        if (prepared.Code != ResultCode.Ok || prepared.Statement is null)
                            throw new InvalidOperationException($"DML prepare {prepared.Code}: {database.LastError?.Message}");
                        using Statement statement = prepared.Statement;ValidateMetadata(statement, test);
                        int[] gcBefore = [GC.CollectionCount(0), GC.CollectionCount(1), GC.CollectionCount(2)];
                        long before = GC.GetAllocatedBytesForCurrentThread(), start = Stopwatch.GetTimestamp();
                        long totalBefore = database.TotalChanges;
                        long changes = Managed(database, statement, test);
                        CheckChanges(database.TotalChanges - totalBefore, (long)test.Operations * (test.Kind == 1 ? 2 : 1));
                        if (test.Kind is 0 or 1 or 4) CheckChanges(database.LastInsertRowId, test.Operations);
                        long stop = Stopwatch.GetTimestamp(), allocation = GC.GetAllocatedBytesForCurrentThread() - before;
                        int[] gc = [GC.CollectionCount(0) - gcBefore[0], GC.CollectionCount(1) - gcBefore[1], GC.CollectionCount(2) - gcBefore[2]];
                        CheckChanges(changes, test.Operations);
                        ValidateMetadata(statement, test);
                        if (repeat >= 0)
                        {
                            managedMs[repeat] = (stop - start) * 1000.0 / Stopwatch.Frequency;
                            allocated[repeat] = allocation;collections[repeat] = gc;
                        }
                        CheckManaged(statement.FinalizeStatement());
                        ValidateRows(database, test);
                        database.Execute("COMMIT");
                        if (!database.AutoCommit) throw new InvalidOperationException("DML fixture retained a transaction after COMMIT.");
                    }
                    nint verify = OpenNative(path);
                    try { CheckNative(DmlNative.Verify(verify, test.Kind, test.Operations, test.SeedRows), verify); }
                    finally { CheckNative(Native.Close(verify)); }
                }
            }
            var report = new
            {
                schemaVersion = 1, kind = "paired-held-write-dml", measuredAtUtc = DateTimeOffset.UtcNow,
                nativeSourceId = "2026-10-09 15:46:58 be8d059e9a49089ab2dce5ed26dd87aaf598fdc5fbe0b107c0dd758464bcd5e3",
                managedAssemblySha256 = Hash(typeof(Database).Assembly.Location),
                nativeAssemblySha256 = Hash(Path.Combine(root, (OperatingSystem.IsWindows() ? "artifacts/native/sql/pumadb_sql_bench.dll" : OperatingSystem.IsLinux() ? "artifacts/native/sql/libpumadb_sql_bench.so" : "artifacts/native/sql/libpumadb_sql_bench.dylib"))),
                nativeHelpersSha256 = new Dictionary<string, string>
                {
                    ["sql-benchmark.c"] = Hash(Path.Combine(root, "tools/native/sql-benchmark.c")),
                    ["prepare-benchmark.c"] = Hash(Path.Combine(root, "tools/native/prepare-benchmark.c")),
                    ["execution-benchmark.c"] = Hash(Path.Combine(root, "tools/native/execution-benchmark.c")),
                    ["dml-benchmark.c"] = Hash(Path.Combine(root, "tools/native/dml-benchmark.c"))
                },
                environment = new
                {
                    os = RuntimeInformation.OSDescription, architecture = RuntimeInformation.ProcessArchitecture.ToString(),
                    runtime = RuntimeInformation.FrameworkDescription, managedConfiguration = "Release",
                    tieredCompilation = Environment.GetEnvironmentVariable("DOTNET_TieredCompilation") ?? "runtime-default",
                    nativeFlags = "-O3 -DNDEBUG +FTS4/FTS5/RTREE"
                },
                fixture = new
                {
                    version = sustained ? "held-write-indexes-sustained-v1" : "held-write-constraints-triggers-indexes-v3", pageSize = 4096, cachePages = 128,
                    mmapBytes = 0, threads = 1, sha256 = fixtures,
                    description = "Identical checkpointed native WAL inputs. STRICT inserts exercise CHECK/NOT NULL, default 7, stored value*2 and unique value index. Trigger inserts write (id,value+1) into audit. Indexed updates rotate over 128 rows (8192 in the interior-page control); changed-rowid updates move each row forward by the seed row count. Original v2 fixtures are unchanged: the first pass of same-rowid updates assigns existing values. The added all-values-changed controls seed negative values, and the unaffected-index control indexes an unchanged tag=id*5 column. FK inserts reference 128 existing parent primary keys. All changes are valid; failure/conflict paths are tested separately."
                },
                method = new
                {
                    warmups = 4, repeats = Repeats, order = "alternating native/managed", slowdownFormula = "managed.elapsedMs / native.elapsedMs",
                    timing = "Only prepared bind/Step/changes/Reset loops are timed. BEGIN IMMEDIATE, initial prepare, finalization, final COMMIT, full verification and file/open/close setup are excluded. Per-statement undo/savepoint work within the explicit write transaction is included. Each sample starts from an identical fixture copy; no rollback/replay mutates a timed input.",
                    nativeBoundary = "One batch into original sqlite3_bind_int64/step/changes64/reset APIs using a retained prepared VDBE; total changes and last rowid are also checked.",
                    managedBoundary = "Public Statement.Bind/Step/Reset and Database.Changes with managed row/index/constraint/trigger work and execution schema checks included. No reflection or internal production access.",
                    verification = "Every statement must report Done and exactly one top-level change. Total changes account for trigger inserts. Untimed full table rows/types/default/generated fields, trigger audit rows and parent keys are checked; native index-forced scans, foreign_key_check and integrity_check validate every committed result after sequential connection handoff.",
                    caveat = "Successful-write diagnostics, not full SQL or maintenance parity. NORMAL is used to hold durability fixed; final COMMIT is excluded, unlike the separate default batched NORMAL/FULL workloads. Native and managed use different internal ownership/undo representations; allocations count managed GC bytes only.",
                    sustained = sustained ? "131072 updates per sample, with unchanged seed counts. Additional passes change key widths and page occupancy, so this supplements rather than replaces the original workload gates." : null
                }, measurements
            };
            output = Path.GetFullPath(output);Directory.CreateDirectory(Path.GetDirectoryName(output)!);
            File.WriteAllText(output, JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }) + "\n");
            Console.WriteLine(output);
        }
        finally { Directory.Delete(directory, true); }
    }

    private static long Managed(Database database, Statement statement, Case test)
    {
        long changes = 0;
        for (int i = 0; i < test.Operations; i++)
        {
            long id = test.Kind is 2 or 5 or 6 ? i % test.SeedRows + 1 : i + 1;
            long value = test.Kind == 4 ? i % test.SeedRows + 1 : (i + 1L) * 3;
            CheckManaged(statement.Bind(1, id));
            CheckManaged(statement.Bind(2, test.Kind == 3 ? test.SeedRows + i + 1L : value));
            if (test.Kind == 3) CheckManaged(statement.Bind(3, value));
            CheckManaged(statement.Step(), ResultCode.Done);
            CheckChanges(database.Changes, 1);changes += database.Changes;
            CheckManaged(statement.Reset());
        }
        return changes;
    }
    private static void ValidateRows(Database database, Case test)
    {
        var rows = database.Query(test.Kind == 0 ? "SELECT id,value,stamp,doubled FROM t ORDER BY id" : test.Kind == 6 ? "SELECT id,value,tag FROM t ORDER BY id" : "SELECT id,value FROM t ORDER BY id");
        if (rows.Count != test.ResultRows) throw new InvalidOperationException("DML result row count mismatch.");
        for (int i = 0; i < rows.Count; i++)
        {
            long id = test.Kind == 3 ? test.Operations + i + 1L : i + 1;
            long value = test.Kind == 4 ? i % test.SeedRows + 1 : test.Kind is 2 or 3 or 5 or 6 ? (test.Operations - test.SeedRows + i + 1L) * 3 : (i + 1L) * 3;
            ValidateInteger(rows[i][0], id);ValidateInteger(rows[i][1], value);
            if (test.Kind == 0) { ValidateInteger(rows[i][2], 7);ValidateInteger(rows[i][3], value * 2); }
            if (test.Kind == 6) ValidateInteger(rows[i][2], id * 5);
        }
        if (test.Kind == 1)
        {
            var audit = database.Query("SELECT id,value FROM audit ORDER BY id");
            if (audit.Count != test.Operations) throw new InvalidOperationException("DML trigger audit row count mismatch.");
            for (int i = 0; i < audit.Count; i++) { ValidateInteger(audit[i][0], i + 1);ValidateInteger(audit[i][1], (i + 1L) * 3 + 1); }
        }
        if (test.Kind == 4)
        {
            var parents = database.Query("SELECT id FROM parent ORDER BY id");
            if (parents.Count != test.SeedRows) throw new InvalidOperationException("DML parent row count mismatch.");
            for (int i = 0; i < parents.Count; i++) ValidateInteger(parents[i][0], i + 1);
        }
    }
    private static void ValidateInteger(SqlValue value, long expected)
    {
        if (value.Type != StorageClass.Integer || value.Integer != expected)
            throw new InvalidOperationException($"DML cell mismatch: {value.Type} {value} != integer {expected}.");
    }
    private static void ValidateMetadata(Statement statement, Case test)
    {
        if (statement.ReadOnly || statement.ColumnCount != 0 || statement.ParameterCount != test.Parameters)
            throw new InvalidOperationException("DML statement metadata mismatch.");
        for (int i = 1; i <= test.Parameters; i++)
            if (statement.GetParameterName(i) != $"?{i}") throw new InvalidOperationException("DML parameter name mismatch.");
    }
    private static nint OpenNative(string path)
    {
        nint handle = Native.Open(path, (int)Durability.Normal);
        if (handle == 0) throw new InvalidOperationException("Native DML fixture open failed.");
        int rc = Native.Exec(handle, "PRAGMA foreign_keys=ON");
        if (rc != 0) { Native.Close(handle);throw new InvalidOperationException($"Native foreign key configuration failed: {rc}."); }
        return handle;
    }
    private static void CheckManaged(ResultCode actual, ResultCode expected = ResultCode.Ok)
    { if (actual != expected) throw new InvalidOperationException($"Managed DML result {actual}; expected {expected}."); }
    private static void CheckNative(int rc, nint handle = 0)
    { if (rc != 0) throw new InvalidOperationException($"Native DML result {rc}: {(handle == 0 ? "" : Marshal.PtrToStringUTF8(Native.Error(handle)))}"); }
    private static void CheckChanges(long actual, long expected)
    { if (actual != expected) throw new InvalidOperationException($"DML changes/rowid {actual} != {expected}."); }
    private static string Hash(string path) => Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(path)));
    private static double Median(double[] samples) => samples.Order().ElementAt(samples.Length / 2);
    private static object Summary(double[] samples) => new { elapsedMs = Median(samples), samplesMs = samples, minimumMs = samples.Min(), maximumMs = samples.Max() };
}

internal static partial class DmlNative
{
    [LibraryImport("pumadb_sql_bench", EntryPoint = "pumadb_dml_fixture", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int Fixture(string path, int kind, int rows);
    [LibraryImport("pumadb_sql_bench", EntryPoint = "pumadb_dml_prepare", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int Prepare(nint handle, string sql, int kind, out nint statement);
    [LibraryImport("pumadb_sql_bench", EntryPoint = "pumadb_dml_batch")]
    internal static partial int Batch(nint statement, int kind, int operations, int seedRows, out long changes);
    [LibraryImport("pumadb_sql_bench", EntryPoint = "pumadb_dml_verify")]
    internal static partial int Verify(nint handle, int kind, int operations, int seedRows);
    [LibraryImport("pumadb_sql_bench", EntryPoint = "pumadb_dml_finalize")]
    internal static partial int FinalizeStatement(nint statement);
}
