using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Security.Cryptography;
using PumaDB.Core;

namespace PumaDB.PrimitiveBench;

internal static unsafe class Program
{
    private const uint Rounds = 10, Count = 100_000;
    private const int Repeats = 9;
    internal static string[] NativeFlags => OperatingSystem.IsWindows()
        ? ["-O3", "-DNDEBUG", "-DSQLITE_API=__declspec(dllexport)", "-shared"]
        : ["-O3", "-DNDEBUG", "-dynamiclib"];
    private static int Main(string[] args)
    {
        string root = FindRoot();
        string output = args.Length == 0 ? Path.Combine(root, "benchmarks/results/m1-codec-optimized.json") : Path.GetFullPath(args[0]);
        string libraryPath = Environment.GetEnvironmentVariable("PUMADB_CODEC_LIBRARY") ?? Path.Combine(root, "artifacts/native/codec", OperatingSystem.IsWindows() ? "sqlite3-codec.dll" : OperatingSystem.IsLinux() ? "libsqlite3-codec.so" : "libsqlite3-codec.dylib");
        nint library = NativeLibrary.Load(libraryPath);
        try
        {
            if (Environment.GetEnvironmentVariable("PUMADB_CHECKSUM_DIRECT") == "1")
            { ChecksumBench.Run(library, output, directCalls:true); return 0; }
            if (Environment.GetEnvironmentVariable("PUMADB_RECORD_ONLY") == "1")
            { RecordBench.Run(library, output); return 0; }
            if (Environment.GetEnvironmentVariable("PUMADB_VALUE_ONLY") == "1")
            { ValueBench.Run(library, output); return 0; }
            if (Environment.GetEnvironmentVariable("PUMADB_COMPARISON_ONLY") == "1")
            { ComparisonBench.Run(library, output); return 0; }
            if (Environment.GetEnvironmentVariable("PUMADB_VARINT_ONLY") == "1")
            { RepresentativeBench.Run(library, output); return 0; }
            if (Environment.GetEnvironmentVariable("PUMADB_CHECKSUM_ONLY") == "1")
            { ChecksumBench.Run(library, output); return 0; }
            var native = (delegate* unmanaged<uint, uint, ulong>)NativeLibrary.GetExport(library, "pumadb_varint_batch");
            var sourceId = (delegate* unmanaged<nint>)NativeLibrary.GetExport(library, "sqlite3_sourceid");
            ulong expected = unchecked((ulong)((UInt128)Rounds * Count * (Count - 1) / 2 * 2_000_000_003));
            for (int i = 0; i < 4; i++)
            {
                Validate(native(Rounds, Count), expected);
                Validate(ManagedBatch(Rounds, Count), expected);
            }
            double[] nativeTimes = new double[Repeats], managedTimes = new double[Repeats];
            long[] allocations = new long[Repeats];
            int[] gcBefore = [GC.CollectionCount(0), GC.CollectionCount(1), GC.CollectionCount(2)];
            for (int repeat = 0; repeat < Repeats; repeat++)
            {
                // Alternate pair order to reduce temperature/frequency/order bias.
                for (int side = 0; side < 2; side++)
                {
                    bool managed = ((repeat + side) & 1) != 0;
                    long allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
                    long start = Stopwatch.GetTimestamp();
                    ulong sum = managed ? ManagedBatch(Rounds, Count) : native(Rounds, Count);
                    long stop = Stopwatch.GetTimestamp();
                    long allocated = GC.GetAllocatedBytesForCurrentThread() - allocatedBefore;
                    Validate(sum, expected);
                    double milliseconds = (stop - start) * 1000.0 / Stopwatch.Frequency;
                    if (managed) { managedTimes[repeat] = milliseconds; allocations[repeat] = allocated; }
                    else nativeTimes[repeat] = milliseconds;
                }
            }
            var nativeSummary = Summarize(nativeTimes);
            var managedSummary = Summarize(managedTimes);
            double slowdown = Median(managedTimes) / Median(nativeTimes);
            var report = new
            {
                schemaVersion = 1,
                kind = "paired-primitive-codec",
                createdUtc = DateTimeOffset.UtcNow,
                nativeSourceId = Marshal.PtrToStringUTF8(sourceId()),
                managedRevision = "working-tree",
                managedAssemblySha256 = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(typeof(SqliteVarint).Assembly.Location))),
                environment = new
                {
                    os = RuntimeInformation.OSDescription,
                    architecture = RuntimeInformation.ProcessArchitecture.ToString(),
                    runtime = RuntimeInformation.FrameworkDescription,
                    processors = Environment.ProcessorCount,
                    nativeCompilerMetadata = "artifacts/native/enabled/metadata.json",
                    nativeFlags = NativeFlags,
                    managedConfiguration = "Release",
                    tieredCompilation = Environment.GetEnvironmentVariable("DOTNET_TieredCompilation") ?? "runtime-default"
                },
                fixture = new { version = "varint-pairs-v1", seed = "i * 2000000003 unsigned, i=0..99999", rounds = Rounds, count = Count, checksum = expected, threads = 1 },
                method = new
                {
                    warmupRepeats = 4,
                    repeats = Repeats,
                    pairOrder = "alternating native/managed",
                    cacheState = "warm",
                    timing = "one native call per batch; native internal SQLite put/get versus managed span put/get; startup and checksum validation excluded",
                    checkpointPolicy = "not applicable: memory-only codec",
                    slowdownFormula = "managed.elapsedMs / native.elapsedMs",
                    throughputSlowdownFormula = "native.operationsPerSecond / managed.operationsPerSecond"
                },
                measurements = new[]
                {
                    new
                    {
                        workload = "varint_encode_decode",
                        durability = (string?)null,
                        status = "measured",
                        operationsPerRepeat = (ulong)Rounds * Count,
                        repeats = Repeats,
                        native = nativeSummary,
                        managed = managedSummary,
                        slowdown,
                        allocations = new { managedBytesPerRepeat = allocations },
                        gcCollections = new[] { GC.CollectionCount(0) - gcBefore[0], GC.CollectionCount(1) - gcBefore[1], GC.CollectionCount(2) - gcBefore[2] }
                    }
                }
            };
            Directory.CreateDirectory(Path.GetDirectoryName(output)!);
            File.WriteAllText(output, JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }) + "\n");
            Console.WriteLine($"varint encode/decode: native {Median(nativeTimes):F3} ms; managed {Median(managedTimes):F3} ms; slowdown {slowdown:F3}x; managed allocation {allocations.Max()} bytes/batch.");
            Console.WriteLine(output);
            RepresentativeBench.Run(library, Path.Combine(Path.GetDirectoryName(output)!, Path.GetFileNameWithoutExtension(output) + "-representative.json"));
            RecordBench.Run(library, Path.Combine(Path.GetDirectoryName(output)!, Path.GetFileNameWithoutExtension(output) + "-records.json"));
            ValueBench.Run(library, Path.Combine(Path.GetDirectoryName(output)!, Path.GetFileNameWithoutExtension(output) + "-values.json"));
            ComparisonBench.Run(library, Path.Combine(Path.GetDirectoryName(output)!, Path.GetFileNameWithoutExtension(output) + "-comparisons.json"));
            ChecksumBench.Run(library, Path.Combine(Path.GetDirectoryName(output)!, Path.GetFileNameWithoutExtension(output) + "-checksums.json"));
            return 0;
        }
        finally { NativeLibrary.Free(library); }
    }

    private static ulong ManagedBatch(uint rounds, uint count)
    {
        Span<byte> bytes = stackalloc byte[9];
        ulong sum = 0;
        for (uint round = 0; round < rounds; round++)
        for (uint i = 0; i < count; i++)
        {
            ulong value = i * 2_000_000_003UL;
            SqliteVarint.Write(bytes, value);
            sum = unchecked(sum + SqliteVarint.Read(bytes, out _));
        }
        return sum;
    }
    private static void Validate(ulong actual, ulong expected)
    {
        if (actual != expected) throw new InvalidOperationException($"Codec checksum mismatch: {actual} != {expected}.");
    }
    private static object Summarize(double[] samples)
    {
        double mean = samples.Average(), median = Median(samples);
        return new
        {
            elapsedMs = median,
            samplesMs = samples,
            minimumMs = samples.Min(),
            maximumMs = samples.Max(),
            standardDeviationMs = Math.Sqrt(samples.Sum(value => (value - mean) * (value - mean)) / (samples.Length - 1)),
            operationsPerSecond = Rounds * (double)Count * 1000 / median
        };
    }
    private static double Median(double[] samples) => samples.Order().ElementAt(samples.Length / 2);
    private static string FindRoot()
    {
        for (DirectoryInfo? directory = new(AppContext.BaseDirectory); directory != null; directory = directory.Parent)
            if (File.Exists(Path.Combine(directory.FullName, "vendor/sqlite/upstream.json"))) return directory.FullName;
        throw new DirectoryNotFoundException("Run this benchmark from the PumaDB checkout.");
    }
}
