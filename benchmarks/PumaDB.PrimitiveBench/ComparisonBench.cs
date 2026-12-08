using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using PumaDB.Values;

namespace PumaDB.PrimitiveBench;

internal static unsafe class ComparisonBench
{
    private const int Count = 49_000, Rounds = 20, Repeats = 7;

    internal static void Run(nint library, string output)
    {
        var open = (delegate* unmanaged<nint>)NativeLibrary.GetExport(library, "pumadb_comparison_open");
        var close = (delegate* unmanaged<nint, void>)NativeLibrary.GetExport(library, "pumadb_comparison_close");
        var native = (delegate* unmanaged<nint, int*, int*, uint, uint, ulong>)NativeLibrary.GetExport(library, "pumadb_comparison_batch");
        var sourceId = (delegate* unmanaged<nint>)NativeLibrary.GetExport(library, "sqlite3_sourceid");
        SqlValue[] values = [SqlValue.Null, SqlValue.FromInteger(-42), SqlValue.FromReal(1.5), SqlValue.FromText("a"), SqlValue.FromText("z"), SqlValue.FromBlob([1, 2, 3]), SqlValue.FromBlob([9, 8, 7])];
        int[] left = new int[Count], right = new int[Count];
        for (int i = 0; i < Count; i++) { left[i] = i % 7; right[i] = i / 7 % 7; }
        ulong expected = 0;
        // Values above are in known SQLite sort order. Weight by the left
        // index so an all-equal or reversed comparison cannot pass validation.
        for (int i = 0; i < Count; i++) expected += (uint)((left[i].CompareTo(right[i]) + 1) * (left[i] + 1));
        expected *= Rounds;
        nint fixture = open();
        if (fixture == 0) throw new OutOfMemoryException("Native comparison fixture allocation failed.");
        double[] nativeMs = new double[Repeats], managedMs = new double[Repeats];
        long[] allocations = new long[Repeats];
        int[] collections = [GC.CollectionCount(0), GC.CollectionCount(1), GC.CollectionCount(2)];
        try
        {
            fixed (int* l = left)
            fixed (int* r = right)
            {
                for (int warmup = 0; warmup < 3; warmup++)
                { Validate(native(fixture, l, r, Count, Rounds), expected); Validate(Managed(values, left, right), expected); }
                for (int repeat = 0; repeat < Repeats; repeat++)
                for (int side = 0; side < 2; side++)
                {
                    bool managed = ((repeat + side) & 1) != 0;
                    long before = GC.GetAllocatedBytesForCurrentThread(), start = Stopwatch.GetTimestamp();
                    ulong checksum = managed ? Managed(values, left, right) : native(fixture, l, r, Count, Rounds);
                    long stop = Stopwatch.GetTimestamp(), allocated = GC.GetAllocatedBytesForCurrentThread() - before;
                    Validate(checksum, expected);
                    double elapsed = (stop - start) * 1000.0 / Stopwatch.Frequency;
                    if (managed) { managedMs[repeat] = elapsed; allocations[repeat] = allocated; } else nativeMs[repeat] = elapsed;
                }
            }
        }
        finally { close(fixture); }
        double slowdown = Median(managedMs) / Median(nativeMs);
        var report = new { schemaVersion = 1, kind = "paired-value-comparison", createdUtc = DateTimeOffset.UtcNow,
            nativeSourceId = Marshal.PtrToStringUTF8(sourceId()), managedAssemblySha256 = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(typeof(SqlValue).Assembly.Location))),
            environment = new { os = RuntimeInformation.OSDescription, architecture = RuntimeInformation.ProcessArchitecture.ToString(), runtime = RuntimeInformation.FrameworkDescription,
                processors = Environment.ProcessorCount, configuration = "Release", tieredCompilation = Environment.GetEnvironmentVariable("DOTNET_TieredCompilation") ?? "runtime-default" },
            fixture = new { values = 7, pairsPerRound = Count, rounds = Rounds, pattern = "all 49 ordered pairs repeated equally: NULL, INTEGER, REAL, two UTF8 TEXTs, two BLOBs" },
            method = new { warmupRepeats = 3, repeats = Repeats, pairOrder = "alternating native/managed", threads = 1,
                timing = "One native call per batch using actual sqlite3MemCompare; all value and index-array construction outside timing. Both sides normalize and weight comparison signs for a checksum independently calculated from known fixture ordering.",
                slowdownFormula = "managed.elapsedMs / native.elapsedMs", limitations = "Small mixed-class scalar comparison fixture, not SQL sorting or index-search throughput. Managed array bounds and public immutable-value argument costs are included." },
            measurements = new[] { new { workload = "mixed_storage_class_compare", operationsPerRepeat = Count * Rounds, checksum = expected,
                native = Summary(nativeMs), managed = Summary(managedMs), slowdown, managedBytesPerRepeat = allocations,
                gcCollections = new[] { GC.CollectionCount(0) - collections[0], GC.CollectionCount(1) - collections[1], GC.CollectionCount(2) - collections[2] } } } };
        File.WriteAllText(output, JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }) + "\n");
        Console.WriteLine($"mixed_storage_class_compare: native {Median(nativeMs):F3} ms; managed {Median(managedMs):F3} ms; {slowdown:F3}x; {allocations.Max()} B/batch");
        Console.WriteLine(output);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static ulong Managed(SqlValue[] values, int[] left, int[] right)
    {
        ulong sum = 0;
        for (int round = 0; round < Rounds; round++)
        for (int i = 0; i < left.Length; i++)
        {
            int leftIndex = left[i];
            int result = SqlValue.Compare(values[leftIndex], values[right[i]]);
            sum += (uint)(((result > 0 ? 1 : 0) - (result < 0 ? 1 : 0) + 1) * (leftIndex + 1));
        }
        return sum;
    }
    private static object Summary(double[] samples) => new { elapsedMs = Median(samples), samplesMs = samples, minimumMs = samples.Min(), maximumMs = samples.Max() };
    private static double Median(double[] samples) => samples.Order().ElementAt(samples.Length / 2);
    private static void Validate(ulong actual, ulong expected)
    { if (actual != expected) throw new InvalidOperationException($"Comparison checksum mismatch: {actual} != {expected}."); }
}
