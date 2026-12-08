using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Storage;

internal static class ExecutionBench
{
    private const int Rows = 1000, Repeats = 7;
    private sealed record Case(string Name, string Sql, int Kind, int Executions, bool HeldRead = true)
    {
        internal int Columns => Kind == 0 ? 2 : Kind == 3 ? 16 : 1;
        internal int Parameters => Kind == 0 ? 2 : Kind == 1 ? 1 : 0;
        internal int OutputRows => Kind <= 1 ? Executions : Executions * Rows;
        internal string ColumnName(int column) => Kind == 0 ? column == 0 ? "result" : "difference" : Kind == 3 ? $"c{column:D2}" : "value";
    }

    internal static void Run(string root, string output)
    {
        string directory = Path.Combine(Path.GetTempPath(), "pumadb-execution-bench-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            string fixture = Path.Combine(directory, "fixture.db");
            CheckNative(Native.Fixture(fixture, Rows));
            const string expression = "SELECT ?1 + ?2 * 3 AS result, ?1 - ?2 AS difference";
            Case[] cases =
            [
                new("prepared_expression_held_read", expression, 0, 10_000),
                new("prepared_expression_autocommit", expression, 0, 10_000, false),
                new("prepared_primary_key_lookup", "SELECT value AS value FROM t WHERE id=?1", 1, 10_000),
                new("prepared_narrow_scan_ordered", "SELECT value AS value FROM t ORDER BY id", 2, 10),
                new("prepared_narrow_scan_unordered", "SELECT value AS value FROM t", 2, 10),
                new("prepared_wide_projection_scan_unordered", "SELECT " + string.Join(", ", Enumerable.Range(0, 16).Select(i => $"value + {i + 1} AS c{i:D2}")) + " FROM t", 3, 5)
            ];
            List<object> measurements = [];
            foreach (Case test in cases)
            {
                long expected = Expected(test);
                double[] nativeMs = new double[Repeats], managedMs = new double[Repeats];
                long[] allocated = new long[Repeats]; int[][] collections = new int[Repeats][];
                for (int repeat = -4; repeat < Repeats; repeat++)
                {
                    if ((repeat & 1) == 0) { RunNative(repeat); RunManaged(repeat); }
                    else { RunManaged(repeat); RunNative(repeat); }
                }
                double slowdown = Median(managedMs) / Median(nativeMs);
                measurements.Add(new
                {
                    workload = test.Name, sql = test.Sql, operationsPerRepeat = test.OutputRows,
                    operationUnit = "output row", statementExecutionsPerRepeat = test.Executions,
                    columnsPerRow = test.Columns, parameterCount = test.Parameters, explicitReadTransaction = test.HeldRead,
                    checksum = expected, native = Summary(nativeMs),
                    managed = new
                    {
                        elapsedMs = Median(managedMs), samplesMs = managedMs,
                        minimumMs = managedMs.Min(), maximumMs = managedMs.Max(), allocatedBytesPerRepeat = allocated,
                        allocatedBytesPerOutputRow = allocated.Order().ElementAt(Repeats / 2) / (double)test.OutputRows,
                        gcCollectionsPerRepeat = collections
                    },
                    slowdown
                });
                Console.WriteLine($"Execution {test.Name}: native {Median(nativeMs):F3} ms; managed {Median(managedMs):F3} ms; {slowdown:F3}x");

                void RunNative(int repeat)
                {
                    string path = Path.Combine(directory, $"n-{test.Name}-{repeat}.db");File.Copy(fixture, path);
                    nint handle = OpenNative(path), statement = 0;
                    try
                    {
                        if (test.HeldRead)
                        {
                            CheckNative(Native.Exec(handle, "BEGIN"), handle);
                            CheckNative(Native.Exec(handle, "SELECT id FROM t LIMIT 1"), handle);
                        }
                        CheckNative(ExecutionNative.Prepare(handle, test.Sql, test.Kind, out statement), handle);
                        CheckNative(ExecutionNative.Verify(statement, test.Kind, test.Executions, Rows, out long verified), handle);
                        ValidateChecksum(verified, expected);
                        long start = Stopwatch.GetTimestamp();
                        int rc = ExecutionNative.Batch(statement, test.Kind, test.Executions, Rows, out long actual);
                        long stop = Stopwatch.GetTimestamp();
                        CheckNative(rc, handle);ValidateChecksum(actual, expected);
                        CheckNative(ExecutionNative.Verify(statement, test.Kind, test.Executions, Rows, out verified), handle);
                        ValidateChecksum(verified, expected);
                        if (repeat >= 0) nativeMs[repeat] = (stop - start) * 1000.0 / Stopwatch.Frequency;
                        int finalized = ExecutionNative.FinalizeStatement(statement);statement = 0;CheckNative(finalized, handle);
                        if (test.HeldRead) CheckNative(Native.Exec(handle, "ROLLBACK"), handle);
                        CheckNative(Native.Verify(handle, Rows, 3L * Rows * (Rows + 1) / 2), handle);
                    }
                    finally
                    {
                        try { if (statement != 0) CheckNative(ExecutionNative.FinalizeStatement(statement), handle); }
                        finally { CheckNative(Native.Close(handle)); }
                    }
                }
                void RunManaged(int repeat)
                {
                    string path = Path.Combine(directory, $"m-{test.Name}-{repeat}.db");File.Copy(fixture, path);
                    using (var database = Database.Open(path, new()
                    {
                        Storage = new() { Durability = Durability.Normal, CachePages = 128, AutoCheckpointPages = 0, CheckpointOnClose = false }
                    }))
                    {
                        if (test.HeldRead) { database.Execute("BEGIN");database.Execute("SELECT id FROM t LIMIT 1"); }
                        PrepareResult result = database.Prepare(test.Sql);
                        if (result.Code != ResultCode.Ok || result.Statement is null)
                            throw new InvalidOperationException($"Prepare {result.Code}: {database.LastError?.Message}");
                        using Statement statement = result.Statement;
                        ValidateMetadata(statement, test);
                        ValidateChecksum(Managed(statement, test, verify: true), expected);
                        int[] gcBefore = [GC.CollectionCount(0), GC.CollectionCount(1), GC.CollectionCount(2)];
                        long before = GC.GetAllocatedBytesForCurrentThread(), start = Stopwatch.GetTimestamp();
                        long actual = Managed(statement, test, verify: false);
                        long stop = Stopwatch.GetTimestamp(), allocation = GC.GetAllocatedBytesForCurrentThread() - before;
                        int[] gc = [GC.CollectionCount(0) - gcBefore[0], GC.CollectionCount(1) - gcBefore[1], GC.CollectionCount(2) - gcBefore[2]];
                        ValidateChecksum(actual, expected);
                        ValidateChecksum(Managed(statement, test, verify: true), expected);
                        ValidateMetadata(statement, test);
                        if (repeat >= 0)
                        {
                            managedMs[repeat] = (stop - start) * 1000.0 / Stopwatch.Frequency;
                            allocated[repeat] = allocation;collections[repeat] = gc;
                        }
                        CheckManaged(statement.FinalizeStatement());
                        if (test.HeldRead) database.Execute("ROLLBACK");
                        if (!database.AutoCommit) throw new InvalidOperationException("Execution fixture left an active transaction.");
                    }
                    nint verify = OpenNative(path);
                    try { CheckNative(Native.Verify(verify, Rows, 3L * Rows * (Rows + 1) / 2), verify); }
                    finally { CheckNative(Native.Close(verify)); }
                }
            }
            MeasureParameterMetadata(directory, fixture, measurements);
            var report = new
            {
                schemaVersion = 1, kind = "paired-prepared-read-execution", measuredAtUtc = DateTimeOffset.UtcNow,
                nativeSourceId = "2026-10-09 15:46:58 be8d059e9a49089ab2dce5ed26dd87aaf598fdc5fbe0b107c0dd758464bcd5e3",
                managedAssemblySha256 = Hash(typeof(Database).Assembly.Location),
                nativeAssemblySha256 = Hash(Path.Combine(root, (OperatingSystem.IsWindows() ? "artifacts/native/sql/pumadb_sql_bench.dll" : OperatingSystem.IsLinux() ? "artifacts/native/sql/libpumadb_sql_bench.so" : "artifacts/native/sql/libpumadb_sql_bench.dylib"))),
                nativeHelpersSha256 = new Dictionary<string, string>
                {
                    ["sql-benchmark.c"] = Hash(Path.Combine(root, "tools/native/sql-benchmark.c")),
                    ["prepare-benchmark.c"] = Hash(Path.Combine(root, "tools/native/prepare-benchmark.c")),
                    ["execution-benchmark.c"] = Hash(Path.Combine(root, "tools/native/execution-benchmark.c"))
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
                    version = "prepared-integer-results-v1", rows = Rows, pageSize = 4096, cachePages = 128,
                    mmapBytes = 0, threads = 1, sha256 = Hash(fixture),
                    description = "Identical copies of a checkpointed native WAL database with t(id INTEGER PRIMARY KEY,value INTEGER NOT NULL), id=1..1000, value=id*3. Point keys use (i*7919)%1000+1. Ordered narrow scan specifies ORDER BY id; unordered narrow/wide scans follow the fixture's physical rowid order, checked outside timing."
                },
                method = new
                {
                    warmups = 4, repeats = Repeats, order = "alternating native/managed", slowdownFormula = "managed.elapsedMs / native.elapsedMs",
                    timing = "Prepared statement creation/finalization, fixture copy/open/close, transaction setup and full validation are excluded. Execution loops bind changing integers where applicable, Step through every row and Done, consume every typed Int64 column, check output row counts and Reset each execution. The same retained statement is used before/during/after timing. The separate metadata profile calls parameter-name and parameter-index APIs without stepping.",
                    nativeBoundary = "One batch into original sqlite3_bind_int64/step/column_int64/reset APIs; native retains prepared VDBE storage.",
                    managedBoundary = "Public Statement.Bind/Step/GetInt64/Reset; managed statement and row ownership plus current reprepare/snapshot checks are included. No reflection or internal production access.",
                    verification = "Before and after each timed batch, replay every execution and verify every cell's integer storage type and exact value, row order/count and metadata. Timed typed values contribute to a checked expected sum. Final native count/sum/integrity_check follows sequential connection handoff.",
                    transactionProfiles = "All table profiles retain an explicit read snapshot. Arithmetic expression is measured both with that held snapshot and under autocommit to expose read/reprepare lifecycle cost. BEGIN, the first table read and ROLLBACK are outside timing.",
                    caveat = "Prepared read-only integer workload diagnostics, not full SQL or planner parity. Native and managed retain different internal row/register representations; allocation reports include only managed GC bytes. Statement reprepare checks are execution API costs here, while initial parsing/compilation is excluded. There are no measured writes, commits or checkpoints."
                },
                measurements
            };
            output = Path.GetFullPath(output);Directory.CreateDirectory(Path.GetDirectoryName(output)!);
            File.WriteAllText(output, JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }) + "\n");
            Console.WriteLine(output);
        }
        finally { Directory.Delete(directory, true); }
    }

    private static void MeasureParameterMetadata(string directory, string fixture, List<object> measurements)
    {
        const string sql = "SELECT ?1 AS a, :named AS b, ?100 AS c, ?01 AS d, :tail AS e";
        const int iterations = 10_000;const long expected = iterations * 105L;
        byte[] tail = System.Text.Encoding.UTF8.GetBytes(":tail");
        double[] nativeMs = new double[Repeats], managedMs = new double[Repeats];
        long[] allocated = new long[Repeats];int[][] collections = new int[Repeats][];
        for (int repeat = -4; repeat < Repeats; repeat++)
        {
            if ((repeat & 1) == 0) { RunNative();RunManaged(); } else { RunManaged();RunNative(); }
            void RunNative()
            {
                string path = Path.Combine(directory, $"n-parameter-{repeat}.db");File.Copy(fixture, path);
                nint handle = OpenNative(path), statement = 0;
                try
                {
                    CheckNative(ExecutionNative.ParameterPrepare(handle, sql, out statement), handle);
                    long start = Stopwatch.GetTimestamp();
                    int rc = ExecutionNative.ParameterBatch(statement, iterations, out long checksum);
                    long stop = Stopwatch.GetTimestamp();
                    CheckNative(rc, handle);ValidateChecksum(checksum, expected);
                    CheckNative(ExecutionNative.ParameterValidate(statement), handle);
                    if (repeat >= 0) nativeMs[repeat] = (stop - start) * 1000.0 / Stopwatch.Frequency;
                }
                finally
                {
                    try { if (statement != 0) CheckNative(ExecutionNative.FinalizeStatement(statement), handle); }
                    finally { CheckNative(Native.Close(handle)); }
                }
            }
            void RunManaged()
            {
                string path = Path.Combine(directory, $"m-parameter-{repeat}.db");File.Copy(fixture, path);
                using var database = Database.Open(path, new()
                {
                    Storage = new() { Durability = Durability.Normal, CachePages = 128, AutoCheckpointPages = 0, CheckpointOnClose = false }
                });
                PrepareResult result = database.Prepare(sql);
                if (result.Code != ResultCode.Ok || result.Statement is null) throw new InvalidOperationException("Parameter metadata prepare failed.");
                using Statement statement = result.Statement;
                Validate(statement);
                int[] gcBefore = [GC.CollectionCount(0), GC.CollectionCount(1), GC.CollectionCount(2)];
                long before = GC.GetAllocatedBytesForCurrentThread(), start = Stopwatch.GetTimestamp(), checksum = 0;
                for (int i = 0; i < iterations; i++)
                {
                    string? name = statement.GetParameterName(100);int index = statement.FindParameter(tail);
                    if (name != "?100" || index != 101) throw new InvalidOperationException("Parameter metadata lookup mismatch.");
                    checksum += index + name.Length;
                }
                long stop = Stopwatch.GetTimestamp(), allocation = GC.GetAllocatedBytesForCurrentThread() - before;
                int[] gc = [GC.CollectionCount(0) - gcBefore[0], GC.CollectionCount(1) - gcBefore[1], GC.CollectionCount(2) - gcBefore[2]];
                ValidateChecksum(checksum, expected);Validate(statement);
                if (repeat >= 0)
                {
                    managedMs[repeat] = (stop - start) * 1000.0 / Stopwatch.Frequency;
                    allocated[repeat] = allocation;collections[repeat] = gc;
                }
            }
        }
        double slowdown = Median(managedMs) / Median(nativeMs);
        measurements.Add(new
        {
            workload = "sparse_parameter_name_and_index", sql, operationsPerRepeat = iterations * 2,
            operationUnit = "parameter metadata API call", iterationsPerRepeat = iterations,
            parameterCount = 101, statementExecutionsPerRepeat = 0, checksum = expected,
            native = Summary(nativeMs), managed = new
            {
                elapsedMs = Median(managedMs), samplesMs = managedMs, minimumMs = managedMs.Min(), maximumMs = managedMs.Max(),
                allocatedBytesPerRepeat = allocated, allocatedBytesPerOperation = allocated.Order().ElementAt(Repeats / 2) / (double)(iterations * 2),
                gcCollectionsPerRepeat = collections
            },
            slowdown,
            boundary = "One name-at-index-100 and one index-for-UTF8-:tail lookup per iteration. All returned names/indexes are checked in timing. Complete sparse/duplicate-name metadata is checked outside; ?01 aliases index 1 but is not a separately registered name. No bind/step/reset/prepare occurs in timing."
        });
        Console.WriteLine($"Parameter metadata: native {Median(nativeMs):F3} ms; managed {Median(managedMs):F3} ms; {slowdown:F3}x");

        static void Validate(Statement statement)
        {
            if (statement.ParameterCount != 101 || statement.ColumnCount != 5 || !statement.ReadOnly)
                throw new InvalidOperationException("Sparse parameter metadata counts mismatch.");
            foreach (var (index, name) in new[] { (1, "?1"), (2, ":named"), (100, "?100"), (101, ":tail") })
                if (statement.GetParameterName(index) != name || statement.FindParameter(System.Text.Encoding.UTF8.GetBytes(name)) != index)
                    throw new InvalidOperationException("Sparse parameter metadata name mismatch.");
            if (statement.GetParameterName(3) is not null || statement.FindParameter("?01"u8) != 0)
                throw new InvalidOperationException("Sparse/aliased parameter metadata mismatch.");
            for (int i = 0; i < 5; i++)
                if (statement.GetColumnName(i) != ((char)('a' + i)).ToString()) throw new InvalidOperationException("Parameter fixture column mismatch.");
        }
    }

    private static long Managed(Statement statement, Case test, bool verify)
    {
        long sum = 0;
        for (int iteration = 0; iteration < test.Executions; iteration++)
        {
            long left = iteration % 1000 + 1, right = iteration * 7L % 101 + 1;
            long id = iteration * 7919L % Rows + 1;
            if (test.Kind == 0) { CheckManaged(statement.Bind(1, left));CheckManaged(statement.Bind(2, right)); }
            else if (test.Kind == 1) CheckManaged(statement.Bind(1, id));
            int row = 0;ResultCode code;
            while ((code = statement.Step()) == ResultCode.Row)
            {
                row++;
                for (int column = 0; column < test.Columns; column++)
                {
                    long value = statement.GetInt64(column);
                    if (verify)
                    {
                        long expected = test.Kind == 0 ? column == 0 ? left + right * 3 : left - right
                            : test.Kind == 1 ? id * 3 : row * 3L + (test.Kind == 3 ? column + 1 : 0);
                        if (statement.GetColumnType(column) != ColumnType.Integer || value != expected)
                            throw new InvalidOperationException($"Execution value/type mismatch at iteration {iteration}, row {row}, column {column}.");
                    }
                    sum += value;
                }
            }
            CheckManaged(code, ResultCode.Done);
            if (row != (test.Kind <= 1 ? 1 : Rows)) throw new InvalidOperationException("Execution row count mismatch.");
            CheckManaged(statement.Reset());
        }
        return sum;
    }
    private static long Expected(Case test)
    {
        if (test.Kind >= 2)
            return test.Executions * (test.Columns * 3L * Rows * (Rows + 1) / 2 + (test.Kind == 3 ? Rows * 16L * 17 / 2 : 0));
        long sum = 0;
        for (int i = 0; i < test.Executions; i++)
            sum += test.Kind == 0 ? 2L * (i % 1000 + 1) + 2L * (i * 7L % 101 + 1) : 3L * (i * 7919L % Rows + 1);
        return sum;
    }
    private static void ValidateMetadata(Statement statement, Case test)
    {
        if (!statement.ReadOnly || statement.ParameterCount != test.Parameters || statement.ColumnCount != test.Columns)
            throw new InvalidOperationException("Prepared execution metadata mismatch.");
        for (int i = 0; i < test.Columns; i++)
            if (statement.GetColumnName(i) != test.ColumnName(i)) throw new InvalidOperationException("Execution column name mismatch.");
        for (int i = 1; i <= test.Parameters; i++)
            if (statement.GetParameterName(i) != $"?{i}") throw new InvalidOperationException("Execution parameter name mismatch.");
    }
    private static void CheckManaged(ResultCode actual, ResultCode expected = ResultCode.Ok)
    {
        if (actual != expected) throw new InvalidOperationException($"Managed execution result {actual}; expected {expected}.");
    }
    private static nint OpenNative(string path)
    {
        nint handle = Native.Open(path, (int)Durability.Normal);
        return handle != 0 ? handle : throw new InvalidOperationException("Native execution fixture open failed.");
    }
    private static void CheckNative(int rc, nint handle = 0)
    {
        if (rc != 0) throw new InvalidOperationException($"Native execution result {rc}: {(handle == 0 ? "" : Marshal.PtrToStringUTF8(Native.Error(handle)))}");
    }
    private static void ValidateChecksum(long actual, long expected)
    {
        if (actual != expected) throw new InvalidOperationException($"Execution checksum {actual} != {expected}.");
    }
    private static string Hash(string path) => Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(path)));
    private static double Median(double[] samples) => samples.Order().ElementAt(samples.Length / 2);
    private static object Summary(double[] samples) => new { elapsedMs = Median(samples), samplesMs = samples, minimumMs = samples.Min(), maximumMs = samples.Max() };
}

internal static partial class ExecutionNative
{
    [LibraryImport("pumadb_sql_bench", EntryPoint = "pumadb_execution_prepare", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int Prepare(nint handle, string sql, int kind, out nint statement);
    [LibraryImport("pumadb_sql_bench", EntryPoint = "pumadb_execution_batch")]
    internal static partial int Batch(nint statement, int kind, int executions, int rows, out long checksum);
    [LibraryImport("pumadb_sql_bench", EntryPoint = "pumadb_execution_verify")]
    internal static partial int Verify(nint statement, int kind, int executions, int rows, out long checksum);
    [LibraryImport("pumadb_sql_bench", EntryPoint = "pumadb_execution_finalize")]
    internal static partial int FinalizeStatement(nint statement);
    [LibraryImport("pumadb_sql_bench", EntryPoint = "pumadb_execution_parameter_prepare", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int ParameterPrepare(nint handle, string sql, out nint statement);
    [LibraryImport("pumadb_sql_bench", EntryPoint = "pumadb_execution_parameter_validate")]
    internal static partial int ParameterValidate(nint statement);
    [LibraryImport("pumadb_sql_bench", EntryPoint = "pumadb_execution_parameter_batch")]
    internal static partial int ParameterBatch(nint statement, int count, out long checksum);
}
