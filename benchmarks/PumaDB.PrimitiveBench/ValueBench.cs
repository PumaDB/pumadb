using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using PumaDB.Values;

namespace PumaDB.PrimitiveBench;

internal static unsafe class ValueBench
{
    private const int Count = 200_000, Repeats = 7;

    internal static void Run(nint library, string output)
    {
        var open = (delegate* unmanaged<byte*, nint*, int>)NativeLibrary.GetExport(library, "sqlite3_open");
        var close = (delegate* unmanaged<nint, int>)NativeLibrary.GetExport(library, "sqlite3_close");
        nint database = 0;
        fixed (byte* filename = ":memory:\0"u8)
            if (open(filename, &database) != 0) throw new InvalidOperationException("Native value benchmark connection failed.");
        try { Run(library, output, database); }
        finally { close(database); }
    }

    private static void Run(nint library, string output, nint database)
    {
        var native = (delegate* unmanaged<nint, byte*, int, uint, int, int, ulong>)NativeLibrary.GetExport(library, "pumadb_value_fixture");
        var sourceId = (delegate* unmanaged<nint>)NativeLibrary.GetExport(library, "sqlite3_sourceid");
        List<object> measurements = [];
        foreach (var job in new[] {
            ("decimal_affinity_utf8", "1234567.75", 0, TextEncoding.Utf8),
            ("decimal_affinity_utf16le", "1234567.75", 0, TextEncoding.Utf16LittleEndian),
            ("integer_affinity_utf8", "1234567", 0, TextEncoding.Utf8),
            ("integer_affinity_utf16le", "1234567", 0, TextEncoding.Utf16LittleEndian),
            ("text_utf8_to_utf16le", "some ASCII, café, 漢字 and 🙂 for a representative value", 1, TextEncoding.Utf8),
            ("text_utf16le_to_utf8", "some ASCII, café, 漢字 and 🙂 for a representative value", 1, TextEncoding.Utf16LittleEndian),
            ("text_utf16le_ascii_to_utf8", "ASCII text with spaces and digits 0123456789 for a typical value", 1, TextEncoding.Utf16LittleEndian),
            ("text_utf16le_short_to_utf8", "café", 1, TextEncoding.Utf16LittleEndian),
            ("text_utf16le_dense_to_utf8", "漢字日本語漢字日本語漢字日本語漢字日本語", 1, TextEncoding.Utf16LittleEndian),
            ("text_utf16be_to_utf8", "some ASCII, café, 漢字 and 🙂 for a representative value", 1, TextEncoding.Utf16BigEndian),
            ("text_utf16be_short_to_utf8", "café", 1, TextEncoding.Utf16BigEndian),
            ("text_utf16be_ascii_to_utf8", "ASCII text with spaces and digits 0123456789 for a typical value", 1, TextEncoding.Utf16BigEndian),
            ("text_utf16be_dense_to_utf8", "漢字日本語漢字日本語漢字日本語漢字日本語", 1, TextEncoding.Utf16BigEndian),
            ("text_utf16be_long_to_utf8", string.Concat(Enumerable.Repeat("ASCII café 漢字🙂", 80)), 1, TextEncoding.Utf16BigEndian),
            ("declared_affinity", "NATIVE CHARACTER VARYING(100)", 2, TextEncoding.Utf8),
            ("declared_affinity_integer", "INTEGER", 2, TextEncoding.Utf8),
            ("declared_affinity_text", "TEXT", 2, TextEncoding.Utf8),
            ("declared_affinity_varchar", "VARCHAR(100)", 2, TextEncoding.Utf8),
            ("declared_affinity_blob", "BLOB", 2, TextEncoding.Utf8),
            ("declared_affinity_real", "REAL", 2, TextEncoding.Utf8),
            ("declared_affinity_numeric", "NUMERIC(20,4)", 2, TextEncoding.Utf8),
            ("declared_affinity_late_int", "TEXT FLOATING POINT", 2, TextEncoding.Utf8),
            ("decimal_signed_utf8", "-1234567.75", 0, TextEncoding.Utf8),
            ("decimal_whitespace_utf8", " \t1234567.75 \r\n", 0, TextEncoding.Utf8),
            ("decimal_exponent_utf8", "123456775e-2", 0, TextEncoding.Utf8),
            ("integer_boundary_utf8", "9223372036854775807", 0, TextEncoding.Utf8),
            ("decimal_long_utf8", "1.2345678901234567890123456789", 0, TextEncoding.Utf8) })
        {
            SqlValue value = SqlValue.FromText(job.Item2).Reencode(job.Item4);
            byte[] bytes = new byte[value.ByteLength + 2]; value.Bytes.CopyTo(bytes);
            ulong expected = Managed(value, job.Item3);
            double[] nativeMs = new double[Repeats], managedMs = new double[Repeats];
            long[] allocations = new long[Repeats];
            fixed (byte* input = bytes)
            {
                for (int warmup = 0; warmup < 3; warmup++)
                { Validate(native(database, input, value.ByteLength, Count, job.Item3, (int)job.Item4), expected); Validate(Managed(value, job.Item3), expected); }
                for (int repeat = 0; repeat < Repeats; repeat++)
                for (int side = 0; side < 2; side++)
                {
                    bool managed = ((repeat + side) & 1) != 0;
                    long before = GC.GetAllocatedBytesForCurrentThread(), start = Stopwatch.GetTimestamp();
                    ulong checksum = managed ? Managed(value, job.Item3) : native(database, input, value.ByteLength, Count, job.Item3, (int)job.Item4);
                    long stop = Stopwatch.GetTimestamp();
                    long allocation = GC.GetAllocatedBytesForCurrentThread() - before;
                    Validate(checksum, expected);
                    double elapsed = (stop - start) * 1000.0 / Stopwatch.Frequency;
                    if (managed) { managedMs[repeat] = elapsed; allocations[repeat] = allocation; } else nativeMs[repeat] = elapsed;
                }
            }
            double slowdown = Median(managedMs) / Median(nativeMs);
            measurements.Add(new { workload = job.Item1, status = "measured", operationsPerRepeat = Count, checksum = expected,
                native = Summary(nativeMs), managed = Summary(managedMs), slowdown, managedBytesPerRepeat = allocations });
            Console.WriteLine($"{job.Item1}: native {Median(nativeMs):F3} ms; managed {Median(managedMs):F3} ms; {slowdown:F3}x; {allocations.Max() / Count} B/op");
        }
        List<object> ownershipDiagnostics = [];
        string text = "owned immutable UTF-8 value";
        SqlValue owned = SqlValue.FromText(text);
        foreach (bool construct in new[] { true, false })
        {
            for (int warmup = 0; warmup < 3; warmup++) Ownership(owned, text, construct);
            double[] elapsed = new double[Repeats]; long[] allocated = new long[Repeats];
            for (int repeat = 0; repeat < Repeats; repeat++)
            {
                long before = GC.GetAllocatedBytesForCurrentThread(), start = Stopwatch.GetTimestamp();
                ulong sum = Ownership(owned, text, construct);
                elapsed[repeat] = (Stopwatch.GetTimestamp() - start) * 1000.0 / Stopwatch.Frequency;
                allocated[repeat] = GC.GetAllocatedBytesForCurrentThread() - before;
                Validate(sum, (ulong)Count * (uint)owned.ByteLength);
            }
            ownershipDiagnostics.Add(new { workload = construct ? "owned_from_string" : "owned_snapshot", operationsPerRepeat = Count,
                managed = Summary(elapsed), managedBytesPerRepeat = allocated, native = (object?)null,
                slowdown = (double?)null, limitation = "Managed ownership/allocation diagnostic; no native-equivalent timing claimed." });
            Console.WriteLine($"{(construct ? "owned_from_string" : "owned_snapshot")}: managed {Median(elapsed):F3} ms; {allocated.Max() / Count} B/op");
        }
        var report = new { schemaVersion = 1, kind = "paired-value-primitives", createdUtc = DateTimeOffset.UtcNow,
            nativeSourceId = Marshal.PtrToStringUTF8(sourceId()),
            managedAssemblySha256 = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(typeof(SqlValue).Assembly.Location))),
            environment = new { os = RuntimeInformation.OSDescription, runtime = RuntimeInformation.FrameworkDescription,
                architecture = RuntimeInformation.ProcessArchitecture.ToString(), processors = Environment.ProcessorCount,
                managedConfiguration = "Release", tieredCompilation = Environment.GetEnvironmentVariable("DOTNET_TieredCompilation") ?? "runtime-default" },
            method = new { warmupRepeats = 3, repeats = Repeats, pairOrder = "alternating native/managed", threads = 1,
                timing = "Native internal applyNumericAffinity, sqlite3VdbeMemTranslate and sqlite3AffinityType; one native call per batch. Construction and native connection open/close outside timing. Compiler-only memory clobber prevents affinity fixture hoisting. Each conversion creates owned output and native releases it per iteration; managed GC collection costs are included when triggered.",
                limitations = "Single repeated value per job; primitive-level costs do not predict SQL throughput. Ownership diagnostics have no native ratio.",
                slowdownFormula = "managed.elapsedMs / native.elapsedMs" }, measurements, ownershipDiagnostics };
        File.WriteAllText(output, JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }) + "\n");
        Console.WriteLine(output);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static ulong Managed(SqlValue value, int mode)
    {
        ulong sum = 0;
        for (int i = 0; i < Count; i++)
        {
            if (mode == 0)
            {
                SqlValue result = value.ApplyAffinity(Affinity.Numeric);
                sum = unchecked(sum + (ulong)result.ToInteger() + (result.Type == StorageClass.Integer ? 1UL : result.Type == StorageClass.Real ? 2UL : 3UL));
            }
            else if (mode == 1)
            {
                SqlValue result = value.Reencode(value.Encoding == TextEncoding.Utf8 ? TextEncoding.Utf16LittleEndian : TextEncoding.Utf8);
                ReadOnlySpan<byte> resultBytes = result.Bytes;
                sum += (uint)(resultBytes.Length + resultBytes[0] + resultBytes[^1]);
            }
            else
            {
                Affinity affinity = SqliteAffinity.FromDeclaration(value.Bytes);
                sum += affinity switch { Affinity.Blob => 0x41U, Affinity.Text => 0x42U, Affinity.Numeric => 0x43U, Affinity.Integer => 0x44U, _ => 0x45U };
            }
        }
        return sum;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static ulong Ownership(SqlValue value, string text, bool construct)
    {
        ulong sum = 0;
        for (int i = 0; i < Count; i++) sum += (uint)(construct ? SqlValue.FromText(text) : value.OwnedCopy()).ByteLength;
        return sum;
    }
    private static object Summary(double[] samples) => new { elapsedMs = Median(samples), samplesMs = samples, minimumMs = samples.Min(), maximumMs = samples.Max() };
    private static double Median(double[] samples) => samples.Order().ElementAt(samples.Length / 2);
    private static void Validate(ulong actual, ulong expected)
    { if (actual != expected) throw new InvalidOperationException($"Value checksum mismatch: {actual} != {expected}."); }
}
