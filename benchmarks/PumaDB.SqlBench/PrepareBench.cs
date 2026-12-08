using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Storage;

internal static class PrepareBench
{
    private const int Repeats = 7, SeedRows = 32, Indexes = 24;
    private sealed record Case(string Name, string Sql, string?[] Parameters, string[] Columns, int Count, bool Heavy = false, int ConsumedBytes = -1, bool ReadFullSql = false)
    {
        internal byte[] Utf8 { get; } = Encoding.UTF8.GetBytes(Sql);
        internal int Consumed => ConsumedBytes < 0 ? Utf8.Length : ConsumedBytes;
    }

    internal static void Run(string root, string output)
    {
        string directory = Path.Combine(Path.GetTempPath(), "pumadb-prepare-bench-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            string basic = Path.Combine(directory, "basic.db"), heavy = Path.Combine(directory, "indexes.db");
            Check(Native.Fixture(basic, SeedRows)); Check(Native.Fixture(heavy, SeedRows));
            nint schemaHandle = OpenNative(heavy);
            try
            {
                for (int i = 0; i < Indexes; i++) Check(Native.Exec(schemaHandle, $"CREATE INDEX ix{i:D2} ON t(value,id)"), schemaHandle);
                Check(PrepareNative.Checkpoint(schemaHandle), schemaHandle);
            }
            finally { Check(Native.Close(schemaHandle)); }
            const string expression = "SELECT ?1 + :scale * 3 AS result";
            Case[] cases =
            [
                new("aliased_expression", expression, ["?1", ":scale"], ["result"], 1000),
                new("unaliased_expression", "SELECT ?1+?2*3", ["?1", "?2"], ["?1+?2*3"], 1000),
                new("table_point_query", "SELECT value AS value FROM t WHERE id=?1", ["?1"], ["value"], 1000),
                new("wide_projection_16", "SELECT " + string.Join(", ", Enumerable.Range(1, 16).Select(i => $"value + ?{i} AS c{i - 1:D2}")) + " FROM t WHERE id=:id",
                    Enumerable.Range(1, 16).Select(i => (string?)$"?{i}").Append(":id").ToArray(), Enumerable.Range(0, 16).Select(i => $"c{i:D2}").ToArray(), 1000),
                new("named_projection_16", "SELECT " + string.Join(", ", Enumerable.Range(1, 16).Select(i => $"value + :p{i} AS c{i - 1:D2}")) + " FROM t WHERE id=:id",
                    Enumerable.Range(1, 16).Select(i => (string?)$":p{i}").Append(":id").ToArray(), Enumerable.Range(0, 16).Select(i => $"c{i:D2}").ToArray(), 1000),
                new("named_projection_64", "SELECT " + string.Join(", ", Enumerable.Range(1, 64).Select(i => $"value + :p{i} AS c{i - 1:D2}")) + " FROM t WHERE id=:id",
                    Enumerable.Range(1, 64).Select(i => (string?)$":p{i}").Append(":id").ToArray(), Enumerable.Range(0, 64).Select(i => $"c{i:D2}").ToArray(), 250),
                new("table_query_24_indexes", "SELECT id AS id, value AS value FROM t WHERE value=?1 ORDER BY id LIMIT ?2", ["?1", "?2"], ["id", "value"], 250, true),
                new("first_statement_long_tail", expression + ";" + string.Concat(Enumerable.Repeat(" SELECT 1;", 1000)),
                    ["?1", ":scale"], ["result"], 250, ConsumedBytes: Encoding.UTF8.GetByteCount(expression + ";")),
                new("first_statement_late_unicode_tail", expression + ";" + string.Concat(Enumerable.Repeat(" SELECT 1;", 1000)) + " é😀",
                    ["?1", ":scale"], ["result"], 250, ConsumedBytes: Encoding.UTF8.GetByteCount(expression + ";")),
                new("first_statement_long_tail_read_sql", expression + ";" + string.Concat(Enumerable.Repeat(" SELECT 1;", 1000)),
                    ["?1", ":scale"], ["result"], 250, ConsumedBytes: Encoding.UTF8.GetByteCount(expression + ";"), ReadFullSql: true),
                new("first_statement_quoted_semicolon_tail", "SELECT ';' AS result;" + string.Concat(Enumerable.Repeat(" SELECT 1;", 1000)),
                    [], ["result"], 250, ConsumedBytes: Encoding.UTF8.GetByteCount("SELECT ';' AS result;")),
            ];
            // Optional longer diagnostic batches amortize the discrete Gen0
            // collections in the original 250-operation owned-tail controls.
            // Defaults preserve every historical fixture and operation count.
            int operationScale=int.TryParse(Environment.GetEnvironmentVariable("PUMADB_PREPARE_SCALE"),out int scale)?Math.Clamp(scale,1,64):1;
            string? only=Environment.GetEnvironmentVariable("PUMADB_PREPARE_ONLY");
            if(only is not null)cases=cases.Where(c=>only.Split(',').Contains(c.Name)).ToArray();
            if(operationScale!=1)cases=cases.Select(c=>c with{Count=checked(c.Count*operationScale)}).ToArray();
            List<object> measurements = [];
            foreach (Case test in cases)
            foreach (bool heldRead in new[] { true, false })
            foreach (bool utf8Input in new[] { false, true })
            {
                double[] nativeMs = new double[Repeats], managedMs = new double[Repeats];
                long[] allocated = new long[Repeats]; int[][] collections = new int[Repeats][];
                ulong metadata = MetadataHash(test.Parameters, test.Columns);
                ulong expected = (ulong)test.Count * (uint)(test.Parameters.Length * 31 + test.Columns.Length + test.Consumed);
                string transaction = heldRead ? "held_read" : "autocommit";
                string input = utf8Input ? "preencoded_utf8" : "string";
                for (int repeat = -4; repeat < Repeats; repeat++)
                {
                    if ((repeat & 1) == 0) { RunNative(repeat); RunManaged(repeat); }
                    else { RunManaged(repeat); RunNative(repeat); }
                }
                double slowdown = Median(managedMs) / Median(nativeMs);
                measurements.Add(new
                {
                    workload = test.Name, materializesFullManagedSql = test.ReadFullSql, transactionProfile = transaction, managedInput = input,
                    operationsPerRepeat = test.Count, sqlUtf8Bytes = test.Utf8.Length, consumedUtf8Bytes = test.Consumed,
                    sql = test.Sql, parameterNames = test.Parameters, columnNames = test.Columns,
                    schemaIndexes = test.Heavy ? Indexes : 0, metadataHash = metadata, checksum = expected,
                    native = Summary(nativeMs),
                    managed = new
                    {
                        elapsedMs = Median(managedMs), samplesMs = managedMs, minimumMs = managedMs.Min(), maximumMs = managedMs.Max(),
                        allocatedBytesPerRepeat = allocated, allocatedBytesPerOperation = allocated.Order().ElementAt(Repeats / 2) / (double)test.Count,
                        gcCollectionsPerRepeat = collections
                    },
                    slowdown
                });
                Console.WriteLine($"Prepare {test.Name} {transaction} {input}: native {Median(nativeMs):F3} ms; managed {Median(managedMs):F3} ms; {slowdown:F3}x");

                void RunNative(int repeat)
                {
                    string path = Path.Combine(directory, $"n-{test.Name}-{transaction}-{input}-{repeat}.db");
                    File.Copy(test.Heavy ? heavy : basic, path);
                    nint handle = OpenNative(path);
                    try
                    {
                        if (heldRead)
                        {
                            Check(Native.Exec(handle, "BEGIN"), handle);
                            Check(Native.Exec(handle, "SELECT id FROM t LIMIT 1"), handle);
                        }
                        Check(PrepareNative.Validate(handle, test.Sql, test.Utf8.Length, test.Parameters.Length, test.Columns.Length, test.Consumed, metadata), handle);
                        long start = Stopwatch.GetTimestamp();
                        int rc = PrepareNative.Batch(handle, test.Sql, test.Utf8.Length, test.Count, test.Parameters.Length, test.Columns.Length, test.Consumed, out ulong checksum);
                        long stop = Stopwatch.GetTimestamp();
                        Check(rc, handle); ValidateChecksum(checksum, expected);
                        Check(PrepareNative.Validate(handle, test.Sql, test.Utf8.Length, test.Parameters.Length, test.Columns.Length, test.Consumed, metadata), handle);
                        if (heldRead) Check(Native.Exec(handle, "ROLLBACK"), handle);
                        Check(Native.Verify(handle, SeedRows, 3L * SeedRows * (SeedRows + 1) / 2), handle);
                        if (repeat >= 0) nativeMs[repeat] = (stop - start) * 1000.0 / Stopwatch.Frequency;
                    }
                    finally { Check(Native.Close(handle)); }
                }
                void RunManaged(int repeat)
                {
                    string path = Path.Combine(directory, $"m-{test.Name}-{transaction}-{input}-{repeat}.db");
                    File.Copy(test.Heavy ? heavy : basic, path);
                    using (var database = Database.Open(path, new()
                    {
                        Storage = new() { Durability = Durability.Normal, CachePages = 128, AutoCheckpointPages = 0, CheckpointOnClose = false }
                    }))
                    {
                        if (heldRead) { database.Execute("BEGIN"); database.Execute("SELECT id FROM t LIMIT 1"); }
                        ValidateMetadata(database, test, utf8Input);
                        int[] gcBefore = [GC.CollectionCount(0), GC.CollectionCount(1), GC.CollectionCount(2)];
                        long before = GC.GetAllocatedBytesForCurrentThread(), start = Stopwatch.GetTimestamp();
                        ulong checksum = ManagedBatch(database, test, utf8Input);
                        long stop = Stopwatch.GetTimestamp(), allocation = GC.GetAllocatedBytesForCurrentThread() - before;
                        int[] gc = [GC.CollectionCount(0) - gcBefore[0], GC.CollectionCount(1) - gcBefore[1], GC.CollectionCount(2) - gcBefore[2]];
                        ValidateChecksum(checksum, expected); ValidateMetadata(database, test, utf8Input);
                        if (heldRead) database.Execute("ROLLBACK");
                        if (!database.AutoCommit) throw new InvalidOperationException("Prepare fixture left an active transaction.");
                        if (repeat >= 0)
                        {
                            managedMs[repeat] = (stop - start) * 1000.0 / Stopwatch.Frequency;
                            allocated[repeat] = allocation; collections[repeat] = gc;
                        }
                    }
                    // Validate the managed file only after its connection closes.
                    nint verify = OpenNative(path);
                    try { Check(Native.Verify(verify, SeedRows, 3L * SeedRows * (SeedRows + 1) / 2), verify); }
                    finally { Check(Native.Close(verify)); }
                }
            }
            var report = new
            {
                schemaVersion = 1, kind = "paired-prepare-finalize", measuredAtUtc = DateTimeOffset.UtcNow,
                nativeSourceId = "2026-10-09 15:46:58 be8d059e9a49089ab2dce5ed26dd87aaf598fdc5fbe0b107c0dd758464bcd5e3",
                managedAssemblySha256 = Hash(typeof(Database).Assembly.Location),
                nativeAssemblySha256 = Hash(Path.Combine(root, (OperatingSystem.IsWindows() ? "artifacts/native/sql/pumadb_sql_bench.dll" : OperatingSystem.IsLinux() ? "artifacts/native/sql/libpumadb_sql_bench.so" : "artifacts/native/sql/libpumadb_sql_bench.dylib"))),
                nativeHelpersSha256 = new Dictionary<string, string>
                {
                    ["sql-benchmark.c"] = Hash(Path.Combine(root, "tools/native/sql-benchmark.c")),
                    ["prepare-benchmark.c"] = Hash(Path.Combine(root, "tools/native/prepare-benchmark.c"))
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
                    version = "prepare-metadata-and-tail-v3", seedRows = SeedRows, schemaIndexes = Indexes,
                    pageSize = 4096, cachePages = 128, mmapBytes = 0, threads = 1,
                    basicSha256 = Hash(basic), indexedSha256 = Hash(heavy),
                    description = "Native-created WAL table t(id INTEGER PRIMARY KEY,value INTEGER NOT NULL), value=id*3. Schema-heavy copy adds 24 indexes ON t(value,id). Every native/managed pair starts from identical checkpointed bytes."
                },
                method = new
                {
                    warmups = 4, repeats = Repeats, operationScale, selectedWorkloads=only, order = "alternating native/managed", slowdownFormula = "managed.elapsedMs / native.elapsedMs",
                    timing = "Prepare and finalize only; no measured statement execution. Fixture copy/open, held-read setup, full parameter/column-name validation and native file verification are excluded. Counts and consumed UTF-8 tail offset are checked and consumed for every prepare. Four complete warmup pairs precede seven measured pairs.",
                    nativeBoundary = "One P/Invoke per batch into original sqlite3_prepare_v2/sqlite3_finalize, with UTF-8 SQL marshaled once per batch and an explicit byte length. Parameter/column counts and tail offset are checked per operation.",
                    managedBoundary = "Public Database.Prepare and Statement.Dispose per operation. String profile receives the same .NET string each time; UTF-8 profile reuses preencoded bytes. Both use the unchanged runner against archived and current production assemblies.",
                    transactionProfiles = "Held-read establishes BEGIN and one table read outside timing, retaining the same snapshot throughout preparation; autocommit permits normal per-prepare schema refresh/read cleanup. Both profiles warm metadata before timing.",
                    metadata = "Before and after every timed batch, validate all parameter and column names, counts, read-only status and consumed UTF-8 offset. Native name validation uses an expected FNV-1a hash with explicit count/null/name boundaries; managed compares each name directly.",
                    caveat = "Preparation subsystem comparison includes semantic resolution, program compilation, statement ownership and schema refresh; it is not an isolated lexer or parser timing and does not measure SQL execution. Native input is UTF-8; managed string conversion/validation and UTF-8 decoding costs remain in their respective public API profiles. The original 1000-statement tail fixture prepares only its first statement. The read_sql diagnostic additionally materializes the entire managed SQL text; its native denominator remains prepare/finalize only, since sqlite3_sql exposes only the first statement. Compare its managed medians across revisions to measure deferred work. Quoted-semicolon and late non-ASCII tails remain separate controls. Managed allocation excludes native heap usage."
                },
                measurements
            };
            output = Path.GetFullPath(output); Directory.CreateDirectory(Path.GetDirectoryName(output)!);
            File.WriteAllText(output, JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }) + "\n");
            Console.WriteLine(output);
        }
        finally { Directory.Delete(directory, true); }
    }

    private static ulong ManagedBatch(Database database, Case test, bool utf8)
    {
        ulong checksum = 0;
        for (int i = 0; i < test.Count; i++)
        {
            PrepareResult result = utf8 ? database.Prepare(test.Utf8) : database.Prepare(test.Sql);
            using Statement statement = RequireStatement(database, result);
            if (test.ReadFullSql)
            {
                string fullSql = statement.Sql;
                if (fullSql.Length != test.Sql.Length || fullSql[^1] != test.Sql[^1])
                    throw new InvalidOperationException("Full SQL ownership mismatch.");
            }
            int parameters = statement.ParameterCount, columns = statement.ColumnCount;
            if (parameters != test.Parameters.Length || columns != test.Columns.Length || result.ConsumedUtf8Bytes != test.Consumed)
                throw new InvalidOperationException("Managed prepared metadata counts/tail mismatch.");
            checksum += (uint)(parameters * 31 + columns + result.ConsumedUtf8Bytes);
        }
        return checksum;
    }
    private static void ValidateMetadata(Database database, Case test, bool utf8)
    {
        PrepareResult result = utf8 ? database.Prepare(test.Utf8) : database.Prepare(test.Sql);
        using Statement statement = RequireStatement(database, result);
        if (statement.ParameterCount != test.Parameters.Length || statement.ColumnCount != test.Columns.Length
            || result.ConsumedUtf8Bytes != test.Consumed || !statement.ReadOnly)
            throw new InvalidOperationException("Managed prepared metadata counts/tail/read-only mismatch.");
        if (statement.Sql != test.Sql) throw new InvalidOperationException("Full SQL text mismatch.");
        for (int i = 0; i < test.Parameters.Length; i++)
            if (statement.GetParameterName(i + 1) != test.Parameters[i]) throw new InvalidOperationException($"Parameter name mismatch at {i + 1}.");
        for (int i = 0; i < test.Columns.Length; i++)
            if (statement.GetColumnName(i) != test.Columns[i]) throw new InvalidOperationException($"Column name mismatch at {i}.");
    }
    private static Statement RequireStatement(Database database, PrepareResult result)
        => result.Code == ResultCode.Ok && result.Statement is not null ? result.Statement
            : throw new InvalidOperationException($"Prepare {result.Code}: {database.LastError?.Message}");
    private static ulong MetadataHash(string?[] parameters, string[] columns)
    {
        ulong hash = 14695981039346656037;
        Number((uint)parameters.Length); foreach (string? parameter in parameters) Name(parameter);
        Number((uint)columns.Length); foreach (string column in columns) Name(column);
        return hash;
        void Byte(byte value) => hash = unchecked((hash ^ value) * 1099511628211);
        void Number(uint value) { for (int i = 0; i < 4; i++) { Byte((byte)value); value >>= 8; } }
        void Name(string? value)
        {
            Byte(value is null ? (byte)0 : (byte)1);
            if (value is null) return;
            foreach (byte item in Encoding.UTF8.GetBytes(value)) Byte(item);
            Byte(0);
        }
    }
    private static nint OpenNative(string path)
    {
        nint handle = Native.Open(path, (int)Durability.Normal);
        return handle != 0 ? handle : throw new InvalidOperationException("Native prepare fixture open failed.");
    }
    private static void Check(int rc, nint handle = 0)
    {
        if (rc != 0) throw new InvalidOperationException($"Native prepare benchmark result {rc}: {(handle == 0 ? "" : Marshal.PtrToStringUTF8(Native.Error(handle)))}");
    }
    private static void ValidateChecksum(ulong actual, ulong expected)
    {
        if (actual != expected) throw new InvalidOperationException($"Prepare checksum {actual} != {expected}.");
    }
    private static string Hash(string path) => Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(path)));
    private static double Median(double[] samples) => samples.Order().ElementAt(samples.Length / 2);
    private static object Summary(double[] samples) => new { elapsedMs = Median(samples), samplesMs = samples, minimumMs = samples.Min(), maximumMs = samples.Max() };
}

internal static partial class PrepareNative
{
    [LibraryImport("pumadb_sql_bench", EntryPoint = "pumadb_prepare_validate", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int Validate(nint handle, string sql, int sqlBytes, int parameters, int columns, int consumedBytes, ulong metadata);
    [LibraryImport("pumadb_sql_bench", EntryPoint = "pumadb_prepare_batch", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int Batch(nint handle, string sql, int sqlBytes, int count, int parameters, int columns, int consumedBytes, out ulong checksum);
    [LibraryImport("pumadb_sql_bench", EntryPoint = "pumadb_prepare_checkpoint")]
    internal static partial int Checkpoint(nint handle);
}
