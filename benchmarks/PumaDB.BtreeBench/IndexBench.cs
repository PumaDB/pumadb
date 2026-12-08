using System.Buffers.Binary;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using PumaDB.Core;
using PumaDB.Storage;
using PumaDB.Values;

internal static class IndexBench
{
    private const int Rows = 3000, Seeks = 3000, Repeats = 7;

    internal static void Run(string root, string output, bool ownedNative = false)
    {
        string directory = Path.Combine(Path.GetTempPath(), "pumadb-index-bench-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            string fixture = Path.Combine(directory, "fixture.db");
            Check(IndexNative.Fixture(fixture, Rows));
            if (BinaryPrimitives.ReadUInt16BigEndian(File.ReadAllBytes(fixture).AsSpan(16, 2)) != 4096)
                throw new InvalidOperationException("The index fixture requires 4096-byte pages.");
            byte[][] records = Enumerable.Range(1, Rows).Select(id => RecordCodec.Encode(
                [SqlValue.FromInteger(id * 3L), SqlValue.FromInteger(id)])).ToArray();
            int[] offsets = new int[Rows + 1];
            for (int i = 0; i < Rows; i++) offsets[i + 1] = offsets[i] + records[i].Length;
            byte[] packed = new byte[offsets[^1]];
            for (int i = 0; i < Rows; i++) records[i].CopyTo(packed, offsets[i]);
            ulong expected = 0;
            for (uint i = 0; i < Seeks; i++)
            {
                int id = (int)((ulong)i * 7919 % Rows + 1);
                expected += Consume(id, records[id - 1]);
            }
            double[] nativeMs = new double[Repeats], managedMs = new double[Repeats];
            long[] allocated = new long[Repeats]; int[][] collections = new int[Repeats][];
            for (int repeat = -3; repeat < Repeats; repeat++)
            {
                if ((repeat & 1) == 0) { RunNative(repeat); RunManaged(repeat); }
                else { RunManaged(repeat); RunNative(repeat); }
            }
            double slowdown = Median(managedMs) / Median(nativeMs);
            var report = new
            {
                schemaVersion = 1, kind = "paired-btree-index", measuredAtUtc = DateTimeOffset.UtcNow,
                nativeSourceId = "2026-10-09 15:46:58 be8d059e9a49089ab2dce5ed26dd87aaf598fdc5fbe0b107c0dd758464bcd5e3",
                managedAssemblySha256 = Hash(typeof(BtreeDatabase).Assembly.Location),
                nativeAssemblySha256 = Hash(Path.Combine(root, (OperatingSystem.IsWindows() ? "artifacts/native/btree/pumadb_btree_bench.dll" : OperatingSystem.IsLinux() ? "artifacts/native/btree/libpumadb_btree_bench.so" : "artifacts/native/btree/libpumadb_btree_bench.dylib"))),
                nativeHelperSha256 = Hash(Path.Combine(root, "tools/native/btree-index-benchmark.c")),
                environment = new
                {
                    os = RuntimeInformation.OSDescription, architecture = RuntimeInformation.ProcessArchitecture.ToString(),
                    runtime = RuntimeInformation.FrameworkDescription, managedConfiguration = "Release",
                    tieredCompilation = Environment.GetEnvironmentVariable("DOTNET_TieredCompilation") ?? "runtime-default",
                    nativeFlags = "-O3 -DNDEBUG +FTS4/FTS5/RTREE"
                },
                nativeOwnership = ownedNative ? "malloc/copy/free per result" : "reused caller buffer",
                fixture = new
                {
                    version = "integer-index-shared-pages-v1", rows = Rows, pageSize = 4096, cachePages = 128,
                    mmapBytes = 0, indexRoot = 3, threads = 1,
                    description = "Identical copies of native-created database: table t(v INTEGER), index ix ON t(v), rowid=1..3000, v=rowid*3; one-field integer prefix seeks in (i*7919)%3000+1 order."
                },
                method = new
                {
                    warmups = 3, repeats = Repeats, order = "alternating native/managed",
                    slowdownFormula = "managed.elapsedMs / native.elapsedMs",
                    timing = "Fixture creation/copy, open/read-transaction/cursor setup, full warm seek pass, validation and close are excluded. Both engines copy the entire matched record and consume requested rowid, length, first/middle/last byte; every complete index record and each seek result are validated before and after timing.",
                    nativeBoundary = ownedNative
                        ? "One batch into original sqlite3BtreeIndexMoveto with retained KeyInfo, unpacked integer key and cursor, followed by malloc/sqlite3BtreePayload/compiler barrier/consume/free for each result."
                        : "One batch into original sqlite3BtreeIndexMoveto with retained KeyInfo, unpacked integer key and cursor, followed by sqlite3BtreePayload into reusable caller storage.",
                    managedBoundary = "Public BtreeDatabase.SeekIndex with a reused one-element search-key array, returning an owned record byte array; no reflection or internal production API.",
                    caveat = "Index subsystem diagnostic, not SQL throughput. Native retains its cursor; the original fixture reuses caller storage while the optional owned-native control uses malloc/copy/free with a compiler barrier. Managed owns each returned record and performs its current page/record validation. Native allocator and GC lifetimes still differ. Managed seeks the first prefix match; native may return any match. Integer unique-prefix fixture does not represent text, collations, duplicate prefixes or overflow keys."
                },
                measurements = new[]
                {
                    new
                    {
                        workload = ownedNative ? "integer_index_owned_native_control" : "integer_index_random_prefix_seek_copy_record", operationsPerRepeat = Seeks,
                        checksum = expected, native = Summary(nativeMs),
                        managed = new
                        {
                            elapsedMs = Median(managedMs), samplesMs = managedMs,
                            minimumMs = managedMs.Min(), maximumMs = managedMs.Max(),
                            allocatedBytesPerRepeat = allocated, gcCollectionsPerRepeat = collections
                        },
                        slowdown
                    }
                }
            };
            output = Path.GetFullPath(output);
            Directory.CreateDirectory(Path.GetDirectoryName(output)!);
            File.WriteAllText(output, JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }) + "\n");
            Console.WriteLine($"Integer index prefix seeks: native {Median(nativeMs):F3} ms; managed {Median(managedMs):F3} ms; {slowdown:F3}x");
            Console.WriteLine(output);

            void RunNative(int repeat)
            {
                string path = Path.Combine(directory, $"native-{repeat}.db"); File.Copy(fixture, path);
                nint handle = IndexNative.Open(path);
                if (handle == 0) throw new InvalidOperationException("Native index open failed.");
                try
                {
                    Check(IndexNative.Verify(handle, Rows, packed, offsets, packed.Length));
                    Validate(IndexNative.Seek(handle, Rows, Seeks), expected);
                    long start = Stopwatch.GetTimestamp();
                    ulong actual = ownedNative ? IndexNative.SeekOwned(handle, Rows, Seeks) : IndexNative.Seek(handle, Rows, Seeks);
                    long stop = Stopwatch.GetTimestamp();
                    Validate(actual, expected);
                    Check(IndexNative.Verify(handle, Rows, packed, offsets, packed.Length));
                    if (repeat >= 0) nativeMs[repeat] = (stop - start) * 1000.0 / Stopwatch.Frequency;
                }
                finally { Check(IndexNative.Close(handle)); }
            }
            void RunManaged(int repeat)
            {
                string path = Path.Combine(directory, $"managed-{repeat}.db"); File.Copy(fixture, path);
                using var pager = PagePager.Open(path, new()
                {
                    Durability = Durability.Normal, CachePages = 128,
                    AutoCheckpointPages = 0, CheckpointOnClose = false
                });
                pager.BeginRead(); var tree = new BtreeDatabase(pager);
                ValidateRecords(tree.ReadIndex(3), records);
                SqlValue[] prefix = new SqlValue[1];
                ValidateSeeks(tree, prefix, records);
                Validate(SeekManaged(tree, prefix), expected);
                int[] gcBefore = [GC.CollectionCount(0), GC.CollectionCount(1), GC.CollectionCount(2)];
                long allocationBefore = GC.GetAllocatedBytesForCurrentThread(), start = Stopwatch.GetTimestamp();
                ulong actual = SeekManaged(tree, prefix);
                long stop = Stopwatch.GetTimestamp(), allocation = GC.GetAllocatedBytesForCurrentThread() - allocationBefore;
                int[] gc = [GC.CollectionCount(0) - gcBefore[0], GC.CollectionCount(1) - gcBefore[1], GC.CollectionCount(2) - gcBefore[2]];
                Validate(actual, expected); ValidateRecords(tree.ReadIndex(3), records);
                ValidateSeeks(tree, prefix, records);
                if (repeat >= 0)
                {
                    managedMs[repeat] = (stop - start) * 1000.0 / Stopwatch.Frequency;
                    allocated[repeat] = allocation; collections[repeat] = gc;
                }
                pager.Rollback();
            }
        }
        finally { Directory.Delete(directory, true); }
    }

    private static ulong SeekManaged(BtreeDatabase tree, SqlValue[] prefix)
    {
        ulong sum = 0;
        for (uint i = 0; i < Seeks; i++)
        {
            long id = (long)((ulong)i * 7919 % Rows + 1);
            prefix[0] = SqlValue.FromInteger(id * 3);
            byte[] bytes = tree.SeekIndex(3, prefix) ?? throw new InvalidOperationException("Managed index key missing.");
            sum += Consume(id, bytes);
        }
        return sum;
    }
    private static ulong Consume(long id, byte[] bytes) => (ulong)(id + bytes.Length + bytes[0] + bytes[bytes.Length / 2] + bytes[^1]);
    private static void ValidateRecords(IReadOnlyList<byte[]> actual, byte[][] expected)
    {
        if (actual.Count != expected.Length) throw new InvalidOperationException("Index record count mismatch.");
        for (int i = 0; i < expected.Length; i++)
            if (!actual[i].AsSpan().SequenceEqual(expected[i])) throw new InvalidOperationException($"Full index record mismatch at {i}.");
    }
    private static void ValidateSeeks(BtreeDatabase tree, SqlValue[] prefix, byte[][] records)
    {
        for (uint i = 0; i < Rows; i++)
        {
            int id = (int)((ulong)i * 7919 % Rows + 1);
            prefix[0] = SqlValue.FromInteger(id * 3L);
            byte[] actual = tree.SeekIndex(3, prefix) ?? throw new InvalidOperationException("Managed index key missing.");
            if (!actual.AsSpan().SequenceEqual(records[id - 1]))
                throw new InvalidOperationException($"Full index seek record mismatch for {id}.");
        }
    }
    private static string Hash(string path) => Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(path)));
    private static double Median(double[] samples) => samples.Order().ElementAt(samples.Length / 2);
    private static object Summary(double[] samples) => new { elapsedMs = Median(samples), samplesMs = samples, minimumMs = samples.Min(), maximumMs = samples.Max() };
    private static void Validate(ulong actual, ulong expected)
    {
        if (actual != expected) throw new InvalidOperationException($"Index seek checksum mismatch: {actual} != {expected}.");
    }
    private static void Check(int rc)
    {
        if (rc != 0) throw new InvalidOperationException("SQLite index benchmark result " + rc);
    }
}

internal static partial class IndexNative
{
    [LibraryImport("pumadb_btree_bench", EntryPoint = "pumadb_btree_index_fixture", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int Fixture(string path, uint rows);
    [LibraryImport("pumadb_btree_bench", EntryPoint = "pumadb_btree_index_open", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial nint Open(string path);
    [LibraryImport("pumadb_btree_bench", EntryPoint = "pumadb_btree_index_seek_owned")]
    internal static partial ulong SeekOwned(nint handle, uint rows, uint count);
    [LibraryImport("pumadb_btree_bench", EntryPoint = "pumadb_btree_index_seek")]
    internal static partial ulong Seek(nint handle, uint rows, uint count);
    [LibraryImport("pumadb_btree_bench", EntryPoint = "pumadb_btree_index_verify")]
    internal static partial int Verify(nint handle, uint rows, byte[] expected, int[] offsets, int totalBytes);
    [LibraryImport("pumadb_btree_bench", EntryPoint = "pumadb_btree_index_close")]
    internal static partial int Close(nint handle);
}
