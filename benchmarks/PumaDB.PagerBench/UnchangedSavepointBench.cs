using System.Buffers.Binary;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using PumaDB.Storage;

internal static class UnchangedSavepointBench
{
    internal static void Run(string root, string? output)
    {
        const int count = 20_000, warmups = 4, repeats = 7;
        string directory = Path.Combine(Path.GetTempPath(), "pumadb-savepoint-bench-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var nativeMs = new List<double>(); var managedMs = new List<double>();
        var allocations = new List<long>(); var collections = new List<int[]>();
        try
        {
            for (int repeat = -warmups; repeat < repeats; repeat++)
            {
                double n = 0, m = 0; long allocated = 0; int[] gc = [];
                if ((repeat & 1) == 0) { RunNative(); RunManaged(); } else { RunManaged(); RunNative(); }
                if (repeat >= 0) { nativeMs.Add(n); managedMs.Add(m); allocations.Add(allocated); collections.Add(gc); }

                void RunNative()
                {
                    string path = Path.Combine(directory, "native-" + repeat + ".db");
                    CreateFixture(path);
                    byte[] original = File.ReadAllBytes(path);
                    nint handle = Native.Open(path, (int)Durability.Normal);
                    if (handle == 0) throw new InvalidOperationException("Native savepoint fixture open failed.");
                    try
                    {
                        Check(Native.BeginUnchangedSavepoint(handle));
                        long start = Stopwatch.GetTimestamp();
                        int rc = Native.UnchangedSavepointRollbacks(handle, count);
                        long elapsed = Stopwatch.GetTimestamp() - start;
                        Check(rc); n = elapsed * 1000.0 / Stopwatch.Frequency;
                        if (Native.Reads(handle, 1) != 0) throw new InvalidOperationException("Native rollback changed page contents.");
                        Check(Native.EndUnchangedSavepoint(handle));
                    }
                    finally { Check(Native.Close(handle)); }
                    if (!File.ReadAllBytes(path).AsSpan().SequenceEqual(original)) throw new InvalidOperationException("Native rollback changed the database file.");
                }

                void RunManaged()
                {
                    string path = Path.Combine(directory, "managed-" + repeat + ".db");
                    CreateFixture(path);
                    byte[] original = File.ReadAllBytes(path);
                    using (var pager = PagePager.Open(path, new() { Durability = Durability.Normal, AutoCheckpointPages = 0, CheckpointOnClose = false }))
                    {
                        pager.BeginWrite(); pager.Savepoint("unchanged");
                        int g0 = GC.CollectionCount(0), g1 = GC.CollectionCount(1), g2 = GC.CollectionCount(2);
                        long before = GC.GetAllocatedBytesForCurrentThread(), start = Stopwatch.GetTimestamp();
                        for (int i = 0; i < count; i++) pager.RollbackTo("unchanged");
                        long elapsed = Stopwatch.GetTimestamp() - start;
                        allocated = GC.GetAllocatedBytesForCurrentThread() - before;
                        m = elapsed * 1000.0 / Stopwatch.Frequency;
                        gc = [GC.CollectionCount(0) - g0, GC.CollectionCount(1) - g1, GC.CollectionCount(2) - g2];
                        using (PageReadLease page = pager.ReadPage(1))
                            if (BinaryPrimitives.ReadUInt32BigEndian(page.Span[60..]) != 0) throw new InvalidOperationException("Managed rollback changed page contents.");
                        pager.ReleaseSavepoint("unchanged"); pager.Rollback();
                    }
                    if (!File.ReadAllBytes(path).AsSpan().SequenceEqual(original)) throw new InvalidOperationException("Managed rollback changed the database file.");
                }
            }
            double native = Median(nativeMs), managed = Median(managedMs);
            var report = new
            {
                schemaVersion = 1, kind = "paired-unchanged-savepoint", measuredAtUtc = DateTimeOffset.UtcNow,
                nativeSourceId = Marshal.PtrToStringUTF8(Native.SavepointSourceId()),
                managedAssemblySha256 = HashFile(typeof(PagePager).Assembly.Location),
                nativeAssemblySha256 = HashFile(Path.Combine(root, (OperatingSystem.IsWindows() ? "artifacts/native/pager/pumadb_pager_bench.dll" : OperatingSystem.IsLinux() ? "artifacts/native/pager/libpumadb_pager_bench.so" : "artifacts/native/pager/libpumadb_pager_bench.dylib"))),
                nativeHelperSha256 = HashFile(Path.Combine(root, "tools/native/pager-benchmark.c")),
                environment = new { os = RuntimeInformation.OSDescription, architecture = RuntimeInformation.ProcessArchitecture.ToString(), runtime = RuntimeInformation.FrameworkDescription,
                    tieredCompilation = Environment.GetEnvironmentVariable("DOTNET_TieredCompilation") ?? "default", managedConfiguration = "Release", nativeFlags = "-O3 -DNDEBUG +FTS4/FTS5/RTREE" },
                fixture = new { pageSize = 4096, cachePages = 128, mmapBytes = 0, threads = 1, contents = "one initialized SQLite schema page, user_version=0; unchanged savepoint in a write transaction" },
                method = new { warmups, repeats, order = "alternating native/managed", slowdownFormula = "managed.elapsedMs / native.elapsedMs",
                    timing = "Open, BeginTrans/BeginWrite, BeginStmt/Savepoint, full-file validation and final rollback/close excluded; repeatedly roll back to the same unchanged savepoint.",
                    boundary = "One native batch calls original sqlite3BtreeSavepoint(SAVEPOINT_ROLLBACK,0); managed loop calls PagePager.RollbackTo. Both retain the write transaction and savepoint throughout the batch.",
                    limitations = "Diagnostic for rollback without appended WAL frames, not SQL failure throughput. Managed includes name lookup, dirty-store restoration and cache invalidation; native includes B-tree savepoint/cursor handling. No durability sync or checkpoint occurs inside the timed batch." },
                measurements = new[] { new { workload = "unchanged_savepoint_rollback", durability = "NORMAL", operationsPerRepeat = count,
                    native = new { elapsedMs = native, samplesMs = nativeMs, minimumMs = nativeMs.Min(), maximumMs = nativeMs.Max() },
                    managed = new { elapsedMs = managed, samplesMs = managedMs, minimumMs = managedMs.Min(), maximumMs = managedMs.Max(), allocatedBytesPerRepeat = allocations, gcCollectionsPerRepeat = collections },
                    slowdown = managed / native } }
            };
            string result = output is null ? Path.Combine(root, "benchmarks/results/reanalysis-m3-savepoint.json") : Path.GetFullPath(output);
            Directory.CreateDirectory(Path.GetDirectoryName(result)!);
            File.WriteAllText(result, JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }) + "\n");
            Console.WriteLine($"unchanged_savepoint_rollback: {managed / native:F3}x (native {native:F4} ms; managed {managed:F4} ms)");
            Console.WriteLine(result);
        }
        finally { Directory.Delete(directory, true); }
    }

    private static void CreateFixture(string path)
    {
        using var pager = PagePager.Open(path, new() { Durability = Durability.Normal, AutoCheckpointPages = 0, CheckpointOnClose = false });
    }
    private static void Check(int rc) { if (rc != 0) throw new InvalidOperationException("Native savepoint result " + rc); }
    private static double Median(List<double> values) => values.Order().ElementAt(values.Count / 2);
    private static string HashFile(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant();
}

internal static partial class Native
{
    [LibraryImport("pumadb_pager_bench", EntryPoint = "pumadb_pager_begin_unchanged_savepoint")] internal static partial int BeginUnchangedSavepoint(nint db);
    [LibraryImport("pumadb_pager_bench", EntryPoint = "pumadb_pager_unchanged_savepoint_rollbacks")] internal static partial int UnchangedSavepointRollbacks(nint db, uint count);
    [LibraryImport("pumadb_pager_bench", EntryPoint = "pumadb_pager_end_unchanged_savepoint")] internal static partial int EndUnchangedSavepoint(nint db);
    [LibraryImport("pumadb_pager_bench", EntryPoint = "sqlite3_sourceid")] internal static partial nint SavepointSourceId();
}
