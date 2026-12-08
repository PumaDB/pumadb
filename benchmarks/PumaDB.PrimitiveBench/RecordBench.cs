using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using PumaDB.Core;
using PumaDB.Values;

namespace PumaDB.PrimitiveBench;

internal static unsafe class RecordBench
{
    private const int Operations = 100_000, Repeats = 7;

    internal static void Run(nint library, string output)
    {
        var open = (delegate* unmanaged<byte*, int, int, nint>)NativeLibrary.GetExport(library, "pumadb_record_open");
        var native = (delegate* unmanaged<nint, int, int, ulong>)NativeLibrary.GetExport(library, "pumadb_record_batch");
        var close = (delegate* unmanaged<nint, void>)NativeLibrary.GetExport(library, "pumadb_record_close");
        var sourceId = (delegate* unmanaged<nint>)NativeLibrary.GetExport(library, "sqlite3_sourceid");
        List<object> measurements = [];
        foreach (string dataset in new[] { "numeric_row", "text_blob_row", "wide_header", "wide_numeric", "wide_alternating_nulls", "wide_mixed_numeric", "wide_all_nulls", "wide_constants" })
        {
            SqlValue[] values = Fixture(dataset);
            byte[] record = RecordCodec.Encode(values);
            SqlValue[] verified = RecordCodec.Decode(record);
            if (verified.Length != values.Length) throw new InvalidOperationException("Record field count mismatch.");
            for (int field = 0; field < values.Length; field++)
                if (SqlValue.Compare(verified[field], values[field]) != 0)
                    throw new InvalidOperationException("Record field mismatch.");
            nint context;
            fixed (byte* bytes = record) context = open(bytes, record.Length, values.Length);
            try
            {
                for (int mode = 0; mode < 2; mode++)
                {
                    ulong expected = unchecked((mode == 0 ? BytesSum(record) : ValuesSum(values)) * Operations);
                    for (int warmup = 0; warmup < 3; warmup++)
                    {
                        Validate(native(context, Operations, mode), expected);
                        Validate(Managed(values, record, mode), expected);
                    }
                    double[] nativeMs = new double[Repeats], managedMs = new double[Repeats];
                    long[] allocated = new long[Repeats];
                    int[] gc = [GC.CollectionCount(0), GC.CollectionCount(1), GC.CollectionCount(2)];
                    for (int repeat = 0; repeat < Repeats; repeat++)
                    for (int side = 0; side < 2; side++)
                    {
                        bool managed = ((repeat + side) & 1) != 0;
                        long before = GC.GetAllocatedBytesForCurrentThread(), start = Stopwatch.GetTimestamp();
                        ulong checksum = managed ? Managed(values, record, mode) : native(context, Operations, mode);
                        long stop = Stopwatch.GetTimestamp(), allocation = GC.GetAllocatedBytesForCurrentThread() - before;
                        Validate(checksum, expected);
                        double elapsed = (stop - start) * 1000.0 / Stopwatch.Frequency;
                        if (managed) { managedMs[repeat] = elapsed; allocated[repeat] = allocation; }
                        else nativeMs[repeat] = elapsed;
                    }
                    string operation = mode == 0 ? "encode_owned" : "decode_owned";
                    double slowdown = Median(managedMs) / Median(nativeMs);
                    measurements.Add(new
                    {
                        workload = $"record_{dataset}_{operation}", dataset, operation,
                        status = "measured", operationsPerRepeat = Operations, checksum = expected,
                        columns = values.Length, recordBytes = record.Length,
                        native = Summarize(nativeMs), managed = Summarize(managedMs), slowdown,
                        allocations = new { managedBytesPerRepeat = allocated },
                        gcCollections = new[] { GC.CollectionCount(0) - gc[0], GC.CollectionCount(1) - gc[1], GC.CollectionCount(2) - gc[2] }
                    });
                    Console.WriteLine($"record {dataset,-14} {operation,-12}: native {Median(nativeMs):F3} ms; managed {Median(managedMs):F3} ms; slowdown {slowdown:F3}x; allocated {allocated.Min() / Operations} B/record");
                }
            }
            finally { close(context); }
        }
        var report = new
        {
            schemaVersion = 1, kind = "paired-record-codecs", createdUtc = DateTimeOffset.UtcNow,
            nativeSourceId = Marshal.PtrToStringUTF8(sourceId()), managedRevision = "working-tree",
            managedAssemblySha256 = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(typeof(RecordCodec).Assembly.Location))),
            environment = new
            {
                os = RuntimeInformation.OSDescription, architecture = RuntimeInformation.ProcessArchitecture.ToString(),
                runtime = RuntimeInformation.FrameworkDescription, processors = Environment.ProcessorCount,
                nativeFlags = Program.NativeFlags, managedConfiguration = "Release",
                tieredCompilation = Environment.GetEnvironmentVariable("DOTNET_TieredCompilation") ?? "runtime-default"
            },
            fixture = new { version = "owned-records-v4", operationsPerRepeat = Operations, encoding = "UTF-8", threads = 1,
                description = "Original numeric/text/BLOB/143-column NULL-run fixtures unchanged; dense-integer and alternating-NULL controls retained; added mixed-width numeric, all-NULL and constant-integer controls." },
            method = new
            {
                warmupRepeats = 3, repeats = Repeats, pairOrder = "alternating native/managed", cacheState = "warm",
                timing = "One native call per batch. Inputs and fixtures are built before timing. Encode creates independent bytes; decode creates an independent value array and owns/copies every text/blob field. All field copies remain live until the complete row has been consumed. Timed checksums consume lengths, numeric values and three byte positions per byte sequence. Native owned outputs are freed after consumption; managed outputs are garbage collected.",
                validation = "Untimed exact native/managed encoded bytes and complete typed record round trips. Timed loops consume lengths, numeric values and three byte positions per text/blob, avoiding a vectorized-native versus scalar-managed checksum bottleneck. A native compiler barrier retains owned copies.",
                nativeEncode = "Actual pinned OP_MakeRecord in a four-opcode VDBE (Init, MakeRecord, ResultRow, Goto). Fixture registers populated once; sqlite3_step dispatch and a copy from the reusable result register into malloc-owned output are included, making this a conservative native encode baseline.",
                nativeDecode = "Actual sqlite3VdbeRecordUnpack into a malloc-owned Mem array followed by independently owned text/blob copies retained together until the whole row has been consumed. Native receives the known fixture column count; managed Decode discovers the count and validates malformed input bounds.",
                slowdownFormula = "managed.elapsedMs / native.elapsedMs",
                limitations = "In-memory public owned codec contracts, not SQL throughput. Native execution normally borrows text/blob bytes and reuses registers, so these ownership-equivalent ratios exclude that separate integration opportunity. Checksums are included equally in each timed batch."
            },
            measurements
        };
        File.WriteAllText(output, JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }) + "\n");
        Console.WriteLine(output);
    }

    private static SqlValue[] Fixture(string dataset) => dataset switch
    {
        "numeric_row" => [SqlValue.FromInteger(18293), SqlValue.FromInteger(-9223372036854775807), SqlValue.FromInteger(1), SqlValue.FromReal(-1.25), SqlValue.Null, SqlValue.FromInteger(140737488355328)],
        "text_blob_row" => [SqlValue.FromInteger(18293), SqlValue.FromText("a small UTF-8 value é🙂"), SqlValue.FromText("second column"), SqlValue.FromBlob([0, 1, 127, 128, 255])],
        "wide_mixed_numeric" => Enumerable.Range(0, 143).Select(i => (i % 10) switch
        {
            0 => SqlValue.Null, 1 => SqlValue.FromInteger(-129), 2 => SqlValue.FromInteger(127),
            3 => SqlValue.FromInteger(-8388609), 4 => SqlValue.FromInteger(8388607),
            5 => SqlValue.FromInteger(140737488355327), 6 => SqlValue.FromInteger(long.MinValue),
            7 => SqlValue.FromReal(-1.25), 8 => SqlValue.FromInteger(0), _ => SqlValue.FromInteger(1)
        }).ToArray(),
        "wide_all_nulls" => new SqlValue[143],
        "wide_constants" => Enumerable.Range(0, 143).Select(i => SqlValue.FromInteger(i & 1)).ToArray(),
        "wide_numeric" => Enumerable.Range(0, 143).Select(i => SqlValue.FromInteger(i * 37L + 1000)).ToArray(),
        "wide_alternating_nulls" => Enumerable.Range(0, 143).Select(i => (i & 1) == 0 ? SqlValue.Null : SqlValue.FromInteger(i * 37L + 1000)).ToArray(),
        _ => Enumerable.Repeat(SqlValue.Null, 140).Concat([SqlValue.FromText(new string('x', 80)), SqlValue.FromBlob(new byte[96]), SqlValue.FromInteger(long.MinValue)]).ToArray()
    };

    private static ulong Managed(SqlValue[] values, byte[] record, int mode)
    {
        ulong sum = 0;
        if (mode == 0)
            for (int i = 0; i < Operations; i++) sum = unchecked(sum + BytesSum(RecordCodec.Encode(values)));
        else
            for (int i = 0; i < Operations; i++) sum = unchecked(sum + ValuesSum(RecordCodec.Decode(record)));
        return sum;
    }
    private static ulong ValuesSum(ReadOnlySpan<SqlValue> values)
    {
        ulong sum = (ulong)values.Length;
        foreach (SqlValue value in values)
            sum = unchecked(sum + (value.Type switch
            {
                StorageClass.Integer => (ulong)value.Integer,
                StorageClass.Real => BitConverter.DoubleToUInt64Bits(value.Real),
                StorageClass.Text or StorageClass.Blob => BytesSum(value.Bytes),
                _ => 0UL
            }));
        return sum;
    }
    private static ulong BytesSum(ReadOnlySpan<byte> bytes)
    {
        return (ulong)bytes.Length + (bytes.IsEmpty ? 0UL : (ulong)(bytes[0] + bytes[bytes.Length / 2] + bytes[^1]));
    }
    private static object Summarize(double[] samples) => new
    {
        elapsedMs = Median(samples), samplesMs = samples, minimumMs = samples.Min(), maximumMs = samples.Max(),
        operationsPerSecond = Operations * 1000 / Median(samples)
    };
    private static double Median(double[] samples) => samples.Order().ElementAt(samples.Length / 2);
    private static void Validate(ulong actual, ulong expected)
    {
        if (actual != expected) throw new InvalidOperationException($"Record checksum mismatch: {actual} != {expected}.");
    }
}
