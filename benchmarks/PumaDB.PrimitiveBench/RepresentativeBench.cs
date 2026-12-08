using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Security.Cryptography;
using PumaDB.Core;

namespace PumaDB.PrimitiveBench;

internal static unsafe class RepresentativeBench
{
    private const int Count = 100_000, Rounds = 20, Repeats = 7;

    internal static void Run(nint library, string output)
    {
        var native = (delegate* unmanaged<ulong*, byte*, int*, uint, uint, int, ulong>)NativeLibrary.GetExport(library, "pumadb_varint_fixture");
        var sourceId = (delegate* unmanaged<nint>)NativeLibrary.GetExport(library, "sqlite3_sourceid");
        List<object> measurements = [];
        foreach (string dataset in new[] { "original_6_7_byte", "mixed_1_9_byte", "packed_record_header", "exact_span_page_edge" })
        {
            ulong[] values = Values(dataset);
            byte[] bytes = new byte[Count * 9];
            int[] offsets = new int[Count], sourceLengths = new int[Count], lengthCounts = new int[9];
            bool packed = dataset == "packed_record_header", exact = dataset == "exact_span_page_edge";
            int offset = 0;
            for (int i = 0; i < Count; i++)
            {
                offsets[i] = offset;
                int length = SqliteVarint.Write(bytes.AsSpan(offset, 9), values[i]);
                lengthCounts[length - 1]++;
                sourceLengths[i] = exact ? length : 9;
                offset += packed ? length : 9;
            }
            // Packed headers are decoded with the actual remaining header span;
            // the final fields exercise the checked short-span path naturally.
            if (packed)
                for (int record = 0; record < Count; record += 20)
                {
                    int end = Math.Min(record + 20, Count);
                    int recordEnd = end == Count ? offset : offsets[end];
                    for (int i = record; i < end; i++) sourceLengths[i] = recordEnd - offsets[i];
                }
            for (int i = 0; i < Count; i++)
                if (offsets[i] < 0 || sourceLengths[i] < 0 || (long)offsets[i] + Math.Max(9, sourceLengths[i]) > bytes.Length)
                    throw new InvalidOperationException("Invalid codec fixture bounds.");
            for (int mode = 0; mode < 3; mode++)
            {
                ulong expected = 0;
                for (int i = 0; i < Count; i++)
                {
                    int length = SqliteVarint.Length(values[i]);
                    expected = unchecked(expected + (mode == 0 ? (ulong)(length + bytes[offsets[i] + length - 1]) : values[i]));
                }
                expected = unchecked(expected * Rounds);
                fixed (ulong* p = values)
                fixed (byte* b = bytes)
                fixed (int* positions = offsets)
                {
                    for (int warmup = 0; warmup < 3; warmup++)
                    {
                        Validate(native(p, b, positions, Count, Rounds, mode), expected);
                        Validate(Managed(values, bytes, offsets, sourceLengths, mode), expected);
                        Validate(ManagedValidated(values, bytes, offsets, sourceLengths, mode), expected);
                    }
                    double[] nativeMs = new double[Repeats], managedMs = new double[Repeats], validatedMs = new double[Repeats];
                    long[] allocated = new long[Repeats];
                    int[] collections = [GC.CollectionCount(0), GC.CollectionCount(1), GC.CollectionCount(2)];
                    for (int repeat = 0; repeat < Repeats; repeat++)
                    for (int side = 0; side < 3; side++)
                    {
                        int engine = (repeat + side) % 3;
                        bool managed = engine == 1;
                        long before = GC.GetAllocatedBytesForCurrentThread(), start = Stopwatch.GetTimestamp();
                        ulong sum = engine == 0 ? native(p, b, positions, Count, Rounds, mode)
                            : engine == 1 ? Managed(values, bytes, offsets, sourceLengths, mode)
                            : ManagedValidated(values, bytes, offsets, sourceLengths, mode);
                        long stop = Stopwatch.GetTimestamp(), delta = GC.GetAllocatedBytesForCurrentThread() - before;
                        Validate(sum, expected);
                        double elapsed = (stop - start) * 1000.0 / Stopwatch.Frequency;
                        if (managed) { managedMs[repeat] = elapsed; allocated[repeat] = delta; }
                        else if (engine == 0) nativeMs[repeat] = elapsed;
                        else validatedMs[repeat] = elapsed;
                    }
                    string operation = new[] { "encode", "decode", "encode_decode" }[mode];
                    double slowdown = Median(managedMs) / Median(nativeMs);
                    measurements.Add(new
                    {
                        workload = $"{dataset}_{operation}", dataset, operation,
                        durability = (string?)null, status = "measured", operationsPerRepeat = (ulong)Count * Rounds,
                        encodedLengthCounts = lengthCounts, checksum = expected,
                        native = Summarize(nativeMs), managed = Summarize(managedMs), slowdown,
                        validatedFixtureDiagnostic = new { managed = Summarize(validatedMs), slowdown = Median(validatedMs) / Median(nativeMs),
                            boundary = "Fixture arrays and complete spans validated before timing; raw fixture indexing removes host-array/slicing checks. The production bounded-span codec is unchanged." },
                        allocations = new { managedBytesPerRepeat = allocated },
                        gcCollections = new[] { GC.CollectionCount(0) - collections[0], GC.CollectionCount(1) - collections[1], GC.CollectionCount(2) - collections[2] }
                    });
                    Console.WriteLine($"{dataset,-24} {operation,-13} native {Median(nativeMs):F3} ms; managed {Median(managedMs):F3} ms; slowdown {slowdown:F3}x; validated fixture {Median(validatedMs) / Median(nativeMs):F3}x");
                }
            }
        }
        var report = new
        {
            schemaVersion = 1, kind = "paired-representative-codecs", createdUtc = DateTimeOffset.UtcNow,
            nativeSourceId = Marshal.PtrToStringUTF8(sourceId()), managedRevision = "working-tree",
            managedAssemblySha256 = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(typeof(SqliteVarint).Assembly.Location))),
            environment = new
            {
                os = RuntimeInformation.OSDescription, architecture = RuntimeInformation.ProcessArchitecture.ToString(),
                runtime = RuntimeInformation.FrameworkDescription, processors = Environment.ProcessorCount,
                nativeFlags = Program.NativeFlags, managedConfiguration = "Release",
                tieredCompilation = Environment.GetEnvironmentVariable("DOTNET_TieredCompilation") ?? "runtime-default"
            },
            fixture = new { version = "representative-varints-v2", seed = "deterministic arithmetic fixtures defined in RepresentativeBench.Values", count = Count, rounds = Rounds, threads = 1 },
            method = new
            {
                warmupRepeats = 3, repeats = Repeats, pairOrder = "rotating native/checked-managed/validated-fixture-managed", cacheState = "warm",
                timing = "One native call per batch; input construction and checksums outside timing. Separate encode/decode use external buffers and offsets; immediate pairs use stack scratch. Exact-span decode models the last bytes of a page; packed record headers model serial-type varints, not complete record parsing.",
                checkpointPolicy = "not applicable: memory-only codec",
                slowdownFormula = "managed.elapsedMs / native.elapsedMs",
                limitations = "Microbenchmarks, not SQL throughput. Exact-span cases constrain managed spans but do not allocate one physical page per value. Packed header fixture contains a repeating mixture of serial types without a record payload. Immediate pair results must not be extrapolated to independent parsing."
            },
            measurements
        };
        File.WriteAllText(output, JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }) + "\n");
        Console.WriteLine(output);
    }

    private static ulong[] Values(string dataset)
    {
        ulong[] result = new ulong[Count];
        ulong[] serialTypes = [0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 12, 13, 21, 53, 127, 128, 255, 1024, 16384, 65536];
        for (int i = 0; i < result.Length; i++)
        {
            int width = i % (dataset == "exact_span_page_edge" ? 8 : 9) + 1;
            ulong mask = width == 9 ? ulong.MaxValue : (1UL << (width * 7)) - 1;
            ulong minimum = width == 1 ? 0 : 1UL << ((width - 1) * 7);
            result[i] = dataset switch
            {
                "original_6_7_byte" => (ulong)i * 2_000_000_003,
                "packed_record_header" => serialTypes[i % serialTypes.Length],
                _ => (((ulong)i * 0x9e3779b97f4a7c15UL) & mask) | minimum
            };
        }
        return result;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static ulong Managed(ulong[] values, byte[] bytes, int[] offsets, int[] lengths, int mode)
    {
        ulong sum = 0;
        if (mode == 0)
        {
            for (int r = 0; r < Rounds; r++) for (int i = 0; i < values.Length; i++)
            {
                Span<byte> output = bytes.AsSpan(offsets[i], 9);
                int length = SqliteVarint.Write(output, values[i]);
                sum = unchecked(sum + (uint)(length + output[length - 1]));
            }
        }
        else if (mode == 1)
        {
            for (int r = 0; r < Rounds; r++) for (int i = 0; i < values.Length; i++)
                sum = unchecked(sum + SqliteVarint.Read(bytes.AsSpan(offsets[i], lengths[i]), out _));
        }
        else
        {
            Span<byte> scratch = stackalloc byte[9];
            for (int r = 0; r < Rounds; r++) for (int i = 0; i < values.Length; i++)
            {
                SqliteVarint.Write(scratch, values[i]);
                sum = unchecked(sum + SqliteVarint.Read(scratch, out _));
            }
        }
        return sum;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static ulong ManagedValidated(ulong[] values, byte[] bytes, int[] offsets, int[] lengths, int mode)
    {
        // Only this controlled fixture removes caller-array bounds checks. The
        // public codec still validates every source/output span passed to it.
        ref ulong inputs = ref MemoryMarshal.GetArrayDataReference(values);
        ref byte data = ref MemoryMarshal.GetArrayDataReference(bytes);
        ref int positions = ref MemoryMarshal.GetArrayDataReference(offsets);
        ref int sizes = ref MemoryMarshal.GetArrayDataReference(lengths);
        ulong sum = 0;
        Span<byte> scratch = stackalloc byte[9];
        for (int round = 0; round < Rounds; round++)
        for (int i = 0; i < values.Length; i++)
        {
            if (mode == 0)
            {
                Span<byte> output = MemoryMarshal.CreateSpan(ref Unsafe.Add(ref data, Unsafe.Add(ref positions, i)), 9);
                int used = SqliteVarint.Write(output, Unsafe.Add(ref inputs, i));
                sum = unchecked(sum + (uint)(used + output[used - 1]));
            }
            else if (mode == 1)
            {
                ReadOnlySpan<byte> source = MemoryMarshal.CreateReadOnlySpan(ref Unsafe.Add(ref data, Unsafe.Add(ref positions, i)), Unsafe.Add(ref sizes, i));
                sum = unchecked(sum + SqliteVarint.Read(source, out _));
            }
            else
            {
                SqliteVarint.Write(scratch, Unsafe.Add(ref inputs, i));
                sum = unchecked(sum + SqliteVarint.Read(scratch, out _));
            }
        }
        return sum;
    }

    private static object Summarize(double[] samples)
    {
        double mean = samples.Average(), median = Median(samples);
        return new
        {
            elapsedMs = median, samplesMs = samples, minimumMs = samples.Min(), maximumMs = samples.Max(),
            standardDeviationMs = Math.Sqrt(samples.Sum(x => (x - mean) * (x - mean)) / (samples.Length - 1)),
            operationsPerSecond = Count * (double)Rounds * 1000 / median
        };
    }
    private static double Median(double[] samples) => samples.Order().ElementAt(samples.Length / 2);
    private static void Validate(ulong actual, ulong expected)
    {
        if (actual != expected) throw new InvalidOperationException($"Codec checksum mismatch: {actual} != {expected}.");
    }
}
