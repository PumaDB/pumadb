using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Storage;
using PumaDB.Values;

internal static class MaintenanceBench
{
    private const int Repeats = 7, BlobBytes = 65536, WriteBytes = 32;
    private sealed record Case(string Name, int Kind, int Rows, int Operations);
    private static readonly string[] AlterSql = Enumerable.Range(0, 8).Select(i => $"ALTER TABLE t ADD COLUMN extra{i} INTEGER DEFAULT 7").ToArray();
    private const string IndexSql = "CREATE INDEX ix_new ON t(value)";

    internal static void Run(string root, string output)
    {
        string directory = Path.Combine(Path.GetTempPath(), "pumadb-maintenance-bench-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            Case[] cases =
            [
                new("blob_write_32_bytes_in_64k", 0, 1, 256),
                new("add_nullable_column_128_rows", 1, 128, 8),
                new("add_nullable_column_1000_rows", 1, 1000, 8),
                new("create_index_with_two_existing_indexes", 2, 1000, 1),
                new("create_index_shuffled_keys", 3, 1000, 1)
            ];
            byte[] data = Enumerable.Range(0, WriteBytes).Select(i => (byte)(i * 7 + 3)).ToArray();
            List<object> measurements = [];Dictionary<string, string> fixtures = [];
            foreach (Case test in cases)
            {
                string fixture = Path.Combine(directory, $"fixture-{test.Kind}-{test.Rows}.db");
                CheckNative(MaintenanceNative.Fixture(fixture, test.Kind, test.Rows));
                fixtures[test.Name] = Hash(fixture);
                nint initial = OpenNative(fixture);
                try { CheckNative(MaintenanceNative.Verify(initial, test.Kind, test.Rows, 0), initial); }
                finally { CheckNative(Native.Close(initial)); }
                double[] nativeMs = new double[Repeats], managedMs = new double[Repeats];
                long[] allocations = new long[Repeats];int[][] collections = new int[Repeats][];
                for (int repeat = -4; repeat < Repeats; repeat++)
                {
                    if ((repeat & 1) == 0) { RunNative(repeat);RunManaged(repeat); }
                    else { RunManaged(repeat);RunNative(repeat); }
                }
                double slowdown = Median(managedMs) / Median(nativeMs);
                measurements.Add(new
                {
                    workload = test.Name, operationsPerRepeat = test.Operations, seedRows = test.Rows,
                    operationUnit = test.Kind == 0 ? "32-byte blob write" : "DDL statement", explicitWriteTransaction = true, durability = "NORMAL",
                    native = new { elapsedMs = Median(nativeMs), samplesMs = nativeMs },
                    managed = new { elapsedMs = Median(managedMs), samplesMs = managedMs, allocatedBytesPerRepeat = allocations,
                        allocatedBytesPerOperation = allocations.Order().ElementAt(Repeats / 2) / (double)test.Operations, gcCollectionsPerRepeat = collections },
                    slowdown,
                    pairs = Enumerable.Range(0, Repeats).Select(i => new { repeat = i, nativeFirst = (i & 1) == 0,
                        nativeMs = nativeMs[i], managedMs = managedMs[i], slowdown = managedMs[i] / nativeMs[i], managedAllocatedBytes = allocations[i] }).ToArray()
                });
                Console.WriteLine($"Maintenance {test.Name}: native {Median(nativeMs):F3} ms; managed {Median(managedMs):F3} ms; {slowdown:F3}x");

                void RunNative(int repeat)
                {
                    string path = Path.Combine(directory, $"n-{test.Kind}-{test.Rows}-{repeat}.db");File.Copy(fixture, path);
                    nint handle = OpenNative(path), blob = 0;
                    try
                    {
                        CheckNative(Native.Exec(handle, "BEGIN IMMEDIATE"), handle);
                        if (test.Kind == 0) CheckNative(MaintenanceNative.BlobOpen(handle, out blob), handle);
                        long start = Stopwatch.GetTimestamp();
                        int rc = MaintenanceNative.Batch(handle, blob, test.Kind, test.Operations, data);
                        long stop = Stopwatch.GetTimestamp();CheckNative(rc, handle);
                        if (repeat >= 0) nativeMs[repeat] = (stop - start) * 1000.0 / Stopwatch.Frequency;
                        if (blob != 0) { nint closing = blob;blob = 0;CheckNative(MaintenanceNative.BlobClose(closing), handle); }
                        CheckNative(Native.Exec(handle, "COMMIT"), handle);
                        CheckNative(MaintenanceNative.Verify(handle, test.Kind, test.Rows, test.Operations), handle);
                    }
                    finally
                    {
                        try { if (blob != 0) CheckNative(MaintenanceNative.BlobClose(blob), handle); }
                        finally { CheckNative(Native.Close(handle)); }
                    }
                }

                void RunManaged(int repeat)
                {
                    string path = Path.Combine(directory, $"m-{test.Kind}-{test.Rows}-{repeat}.db");File.Copy(fixture, path);
                    using (var database = Database.Open(path, new()
                    {
                        Storage = new() { Durability = Durability.Normal, CachePages = 128, AutoCheckpointPages = 0, CheckpointOnClose = false }
                    }))
                    {
                        database.Execute("BEGIN IMMEDIATE");
                        using (BlobHandle? blob = test.Kind == 0 ? database.OpenBlob("t", "b", 1, writable: true) : null)
                        {
                            int[] gcBefore = [GC.CollectionCount(0), GC.CollectionCount(1), GC.CollectionCount(2)];
                            long allocatedBefore = GC.GetAllocatedBytesForCurrentThread(), start = Stopwatch.GetTimestamp();
                            for (int i = 0; i < test.Operations; i++)
                            {
                                if (test.Kind == 0) blob!.Write(i * 251 % (BlobBytes - WriteBytes + 1), data);
                                else database.Execute(test.Kind == 1 ? AlterSql[i] : IndexSql);
                            }
                            long stop = Stopwatch.GetTimestamp(), allocated = GC.GetAllocatedBytesForCurrentThread() - allocatedBefore;
                            if (repeat >= 0)
                            {
                                managedMs[repeat] = (stop - start) * 1000.0 / Stopwatch.Frequency;allocations[repeat] = allocated;
                                collections[repeat] = [GC.CollectionCount(0) - gcBefore[0], GC.CollectionCount(1) - gcBefore[1], GC.CollectionCount(2) - gcBefore[2]];
                            }
                        }
                        ValidateRows(database, test, data);
                        database.Execute("COMMIT");
                        if (!database.AutoCommit) throw new InvalidOperationException("Maintenance fixture retained a transaction.");
                    }
                    nint verify = OpenNative(path);
                    try { CheckNative(MaintenanceNative.Verify(verify, test.Kind, test.Rows, test.Operations), verify); }
                    finally { CheckNative(Native.Close(verify)); }
                }
            }
            var report = new
            {
                schemaVersion = 1, kind = "paired-held-write-maintenance", measuredAtUtc = DateTimeOffset.UtcNow,
                managedAssemblySha256 = Hash(typeof(Database).Assembly.Location),
                nativeAssemblySha256 = Hash(Path.Combine(root, (OperatingSystem.IsWindows() ? "artifacts/native/sql/pumadb_sql_bench.dll" : OperatingSystem.IsLinux() ? "artifacts/native/sql/libpumadb_sql_bench.so" : "artifacts/native/sql/libpumadb_sql_bench.dylib"))),
                helperSourceSha256 = Hash(Path.Combine(root, "tools/native/maintenance-benchmark.c")),
                nativeBuild = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "artifacts/native/sql/metadata.json"))).RootElement.Clone(),
                environment = new { os = RuntimeInformation.OSDescription, architecture = RuntimeInformation.ProcessArchitecture.ToString(),
                    runtime = RuntimeInformation.FrameworkDescription, tieredCompilation = Environment.GetEnvironmentVariable("DOTNET_TieredCompilation") ?? "runtime-default" },
                fixture = new { version = "blob-range-add-column-create-index-v2", pageSize = 4096, cachePages = 128,
                    mmapBytes = 0, autoCheckpointPages = 0, threads = 1, sha256 = fixtures,
                    description = "Identical copied checkpointed native WAL inputs. One 64KiB zero BLOB; or t(id INTEGER PRIMARY KEY,value INTEGER NOT NULL), value=id*3. The shuffled index control uses value=((id*7919)%1000)*3. Both index fixtures already have ix_existing1(id,value) and ix_existing2(value DESC,id). The original four v1 fixtures are unchanged." },
                method = new
                {
                    warmups = 4, repeats = Repeats, order = "alternating native/managed", slowdownFormula = "managed.elapsedMs / native.elapsedMs",
                    timing = "Only 256 fixed 32-byte blob writes, eight nullable ADD COLUMN statements, or one CREATE INDEX statement are timed. BEGIN IMMEDIATE, BLOB open/close, final COMMIT, copying/opening/closing inputs and validation are excluded. DDL includes prepare/execute/finalize in both engines; static SQL and blob input bytes are prepared outside timing.",
                    nativeBoundary = "One P/Invoke per batch into unmodified sqlite3_blob_write or sqlite3_exec. The 32-byte buffer is marshalled once per batch; no host call per operation.",
                    managedBoundary = "Public BlobHandle.Write or Database.Execute. Each blob offset is i*251 modulo 65505 and source byte j is j*7+3. Native uses identical offsets and bytes.",
                    verification = "All final managed rows/types/default columns and full blob bytes are checked outside timing. Every committed result is reopened sequentially by native SQLite; full bytes/rows, forced existing/new index scans and integrity_check must match.",
                    caveat = "These are bounded maintenance diagnostics, not whole-engine parity. BLOB open/close is excluded; range writes retain cursor state in both engines. Schema refresh and index construction are included. Managed GC allocations exclude native allocation; sync durability is not measured because final COMMIT is untimed."
                }, measurements
            };
            output = Path.GetFullPath(output);Directory.CreateDirectory(Path.GetDirectoryName(output)!);
            File.WriteAllText(output, JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }) + "\n");Console.WriteLine(output);
        }
        finally { Directory.Delete(directory, true); }
    }

    private static void ValidateRows(Database database, Case test, byte[] data)
    {
        var rows = database.Query("SELECT * FROM t ORDER BY id");
        if (rows.Count != test.Rows) throw new InvalidOperationException("Maintenance row count mismatch.");
        if (test.Kind == 0)
        {
            byte[] expected = new byte[BlobBytes];
            for (int i = 0; i < test.Operations; i++) data.CopyTo(expected, i * 251 % (BlobBytes - WriteBytes + 1));
            if (rows[0].Length != 2 || rows[0][0].Type != StorageClass.Integer || rows[0][0].Integer != 1 ||
                rows[0][1].Type != StorageClass.Blob || !rows[0][1].Bytes.SequenceEqual(expected))
                throw new InvalidOperationException("Maintenance blob bytes/type mismatch.");
            return;
        }
        int columns = test.Kind == 1 ? 2 + test.Operations : 2;
        for (int row = 0; row < rows.Count; row++)
        {
            if (rows[row].Length != columns) throw new InvalidOperationException("Maintenance column count mismatch.");
            for (int column = 0; column < columns; column++)
            {
                long expected = column == 0 ? row + 1 : column == 1 ?
                    (test.Kind == 3 ? (row + 1L) * 7919 % test.Rows : row + 1L) * 3 : 7;
                if (rows[row][column].Type != StorageClass.Integer || rows[row][column].Integer != expected)
                    throw new InvalidOperationException("Maintenance row value/type mismatch.");
            }
        }
    }
    private static nint OpenNative(string path)
    { nint handle = Native.Open(path, (int)Durability.Normal);return handle != 0 ? handle : throw new InvalidOperationException("Native maintenance open failed."); }
    private static void CheckNative(int rc, nint handle = 0)
    { if (rc != 0) throw new InvalidOperationException($"Native maintenance {rc}: {(handle == 0 ? "" : Marshal.PtrToStringUTF8(Native.Error(handle)))}"); }
    private static string Hash(string path) => Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(path)));
    private static double Median(double[] values) => values.Order().ElementAt(values.Length / 2);
}

internal static partial class MaintenanceNative
{
    [LibraryImport("pumadb_sql_bench", EntryPoint = "pumadb_maintenance_fixture", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int Fixture(string path, int kind, int rows);
    [LibraryImport("pumadb_sql_bench", EntryPoint = "pumadb_maintenance_blob_open")]
    internal static partial int BlobOpen(nint handle, out nint blob);
    [LibraryImport("pumadb_sql_bench", EntryPoint = "pumadb_maintenance_blob_close")]
    internal static partial int BlobClose(nint blob);
    [LibraryImport("pumadb_sql_bench", EntryPoint = "pumadb_maintenance_batch")]
    internal static partial int Batch(nint handle, nint blob, int kind, int operations, byte[] data);
    [LibraryImport("pumadb_sql_bench", EntryPoint = "pumadb_maintenance_verify")]
    internal static partial int Verify(nint handle, int kind, int rows, int operations);
}
