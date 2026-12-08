using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text.Json;
using PumaDB.Core;

namespace PumaDB.CodecInvestigation;

internal static unsafe class Program
{
    private const int Count = 100_000, Rounds = 20, Repeats = 7;
    private static readonly List<object> Results = [];
    private static delegate* unmanaged<ulong*, byte*, uint, uint, int, ulong> _native;
    private static delegate* unmanaged<byte*, ulong, int> _put;
    private static delegate* unmanaged<byte*, ulong*, int> _get;
    private static int Main(string[] args)
    {
        string root = FindRoot();
        string libraryPath = Path.Combine(root, (OperatingSystem.IsWindows() ? "artifacts/native/codec-investigation/codec-investigation.dll" : OperatingSystem.IsLinux() ? "artifacts/native/codec-investigation/libcodec-investigation.so" : "artifacts/native/codec-investigation/libcodec-investigation.dylib"));
        nint library = NativeLibrary.Load(libraryPath);
        try
        {
            _native = (delegate* unmanaged<ulong*, byte*, uint, uint, int, ulong>)NativeLibrary.GetExport(library, "pumadb_codec_investigation");
            _put = (delegate* unmanaged<byte*, ulong, int>)NativeLibrary.GetExport(library, "pumadb_investigation_put");
            _get = (delegate* unmanaged<byte*, ulong*, int>)NativeLibrary.GetExport(library, "pumadb_investigation_get");
            Validate<Baseline>(); Validate<InlineLoops>(); Validate<UnrolledRead>(); Validate<FastWrite>(); Validate<Combined>(); Validate<UnrolledWrite>(); Validate<UnrolledBoth>();
            Console.WriteLine("All seven candidates match native encoding/decoding over boundaries, random canonical/noncanonical buffers and short/truncated buffers.");
            if (args.Contains("--validate-only")) return 0;
            foreach (string dataset in new[] { "original_6_7_byte", "one_byte", "two_byte", "mixed_1_9_byte", "uniform_uint64" })
            {
                ulong[] values = Values(dataset);
                byte[] bytes = new byte[Count * 9];
                int[] lengths = new int[9];
                for (int i = 0; i < Count; i++) lengths[SqliteVarint.Write(bytes.AsSpan(i * 9, 9), values[i]) - 1]++;
                for (int mode = 0; mode < 3; mode++)
                {
                    Measure<Baseline>(dataset, values, bytes, lengths, mode);
                    if (args.Contains("--unrolled-write"))
                    {
                        Measure<UnrolledWrite>(dataset, values, bytes, lengths, mode);
                        Measure<UnrolledBoth>(dataset, values, bytes, lengths, mode);
                        continue;
                    }
                    if (args.Contains("--baseline-only")) continue;
                    Measure<InlineLoops>(dataset, values, bytes, lengths, mode);
                    Measure<UnrolledRead>(dataset, values, bytes, lengths, mode);
                    Measure<FastWrite>(dataset, values, bytes, lengths, mode);
                    Measure<Combined>(dataset, values, bytes, lengths, mode);
                }
            }
            var sourceId = (delegate* unmanaged<nint>)NativeLibrary.GetExport(library, "sqlite3_sourceid");
            var report = new
            {
                schemaVersion = 1, kind = "codec-investigation", createdUtc = DateTimeOffset.UtcNow,
                nativeSourceId = Marshal.PtrToStringUTF8(sourceId()),
                environment = new { os = RuntimeInformation.OSDescription, architecture = RuntimeInformation.ProcessArchitecture.ToString(), runtime = RuntimeInformation.FrameworkDescription, tieredCompilation = Environment.GetEnvironmentVariable("DOTNET_TieredCompilation") ?? "runtime-default", nativeFlags = new[] { "-O3", "-DNDEBUG", "-dynamiclib" } },
                method = new { operationsPerRepeat = Count * Rounds, repeats = Repeats, warmups = 2, timing = "One native call per batch; separate encode/decode/pair loops; values and decode buffers prebuilt outside timing; encode-only writes the external buffer so unused stores cannot be discarded; alternating engine order; candidate sequence fixed.", slowdownFormula = "managedMedianMs/nativeMedianMs", limitations = "Microbenchmarks of padded 9-byte buffers; no full SQL claim. Last-eight-byte fallback validates but is not separately timed. Runtime-default tiering is a short-process observation, not steady-state PGO. Native and managed loops share external input buffers, unlike original computed fixture." },
                validation = new { perCandidateCanonicalValues = 20_194, perCandidateRandomBuffers = 20_000, truncatedEveryPrefix = true, nativeOracle = true },
                measurements = Results
            };
            string output = args.FirstOrDefault(a => !a.StartsWith("--")) ?? Path.Combine(root, "benchmarks/results/codec-investigation.json");
            File.WriteAllText(output, JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }) + "\n");
            Console.WriteLine(output);
            return 0;
        }
        finally { NativeLibrary.Free(library); }
    }
    private static void Measure<T>(string dataset, ulong[] values, byte[] bytes, int[] lengths, int mode) where T : struct, ICodec
    {
        ulong expected = 0;
        for (int i = 0; i < Count; i++)
        {
            int n = SqliteVarint.Length(values[i]);
            expected = unchecked(expected + (mode == 0 ? (ulong)(n + bytes[i * 9 + n - 1]) : values[i]));
        }
        expected = unchecked(expected * Rounds);
        fixed (ulong* p = values)
        fixed (byte* b = bytes)
        {
            for (int warm = 0; warm < 2; warm++) { Require(_native(p, b, Count, Rounds, mode) == expected); Require(Managed<T>(values, bytes, mode) == expected); }
            double[] nativeMs = new double[Repeats], managedMs = new double[Repeats];
            long[] allocated = new long[Repeats];
            for (int repeat = 0; repeat < Repeats; repeat++)
            for (int order = 0; order < 2; order++)
            {
                bool managed = ((repeat + order) & 1) == 0;
                long before = GC.GetAllocatedBytesForCurrentThread();
                long start = Stopwatch.GetTimestamp();
                ulong sum = managed ? Managed<T>(values, bytes, mode) : _native(p, b, Count, Rounds, mode);
                long stop = Stopwatch.GetTimestamp();
                long delta = GC.GetAllocatedBytesForCurrentThread() - before;
                Require(sum == expected);
                double ms = (stop - start) * 1000.0 / Stopwatch.Frequency;
                if (managed) { managedMs[repeat] = ms; allocated[repeat] = delta; } else nativeMs[repeat] = ms;
            }
            double nativeMedianMs = Median(nativeMs), managedMedianMs = Median(managedMs), slowdown = managedMedianMs / nativeMedianMs;
            string operation = new[] { "encode", "decode", "encode_decode" }[mode];
            Results.Add(new { dataset, encodedLengthCounts = lengths, operation, candidate = typeof(T).Name, nativeMedianMs, managedMedianMs, slowdown, nativeSamplesMs = nativeMs, managedSamplesMs = managedMs, managedAllocationsBytes = allocated });
            Console.WriteLine($"{dataset,-18} {operation,-13} {typeof(T).Name,-12} native={nativeMedianMs:F3} managed={managedMedianMs:F3} slowdown={slowdown:F3}x");
        }
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static ulong Managed<T>(ulong[] values, byte[] encoded, int mode) where T : struct, ICodec
    {
        Span<byte> scratch = stackalloc byte[9];
        ulong sum = 0;
        if (mode == 0)
        {
            for (int r = 0; r < Rounds; r++) for (int i = 0; i < values.Length; i++)
            { Span<byte> destination = encoded.AsSpan(i * 9, 9); int n = T.Write(destination, values[i]); sum = unchecked(sum + (uint)(n + destination[n - 1])); }
        }
        else if (mode == 1)
        {
            for (int r = 0; r < Rounds; r++) for (int i = 0; i < values.Length; i++)
                sum = unchecked(sum + T.Read(encoded.AsSpan(i * 9, 9), out _));
        }
        else
        {
            for (int r = 0; r < Rounds; r++) for (int i = 0; i < values.Length; i++)
            { T.Write(scratch, values[i]); sum = unchecked(sum + T.Read(scratch, out _)); }
        }
        return sum;
    }
    private static ulong[] Values(string name)
    {
        ulong[] result = new ulong[Count]; ulong state = 0x5a9c001234abcdef;
        for (int i = 0; i < Count; i++)
        {
            state ^= state << 13; state ^= state >> 7; state ^= state << 17;
            result[i] = name switch
            {
                "original_6_7_byte" => (ulong)i * 2_000_000_003,
                "one_byte" => (ulong)(i % 128),
                "two_byte" => (ulong)(128 + i % 16256),
                "mixed_1_9_byte" => i % 9 == 8 ? state : state & ((1UL << (7 * (i % 9 + 1))) - 1),
                _ => state
            };
        }
        return result;
    }
    private static void Validate<T>() where T : struct, ICodec
    {
        List<ulong> values = [0, ulong.MaxValue];
        for (int i = 0; i < 64; i++) { ulong v = 1UL << i; values.Add(v); values.Add(v - 1); values.Add(v + 1); }
        var random = new Random(0x45123);
        byte[] buffer = new byte[9], expected = new byte[9], randomBytes = new byte[9];
        for (int i = 0; i < 20_000; i++) { random.NextBytes(randomBytes); values.Add(BitConverter.ToUInt64(randomBytes)); }
        fixed (byte* p = expected)
        foreach (ulong value in values)
        {
            int expectedLength = _put(p, value);
            int n = T.Write(buffer, value);
            Require(n == expectedLength && buffer.AsSpan(0, n).SequenceEqual(expected.AsSpan(0, n)));
            Array.Fill(buffer, (byte)0xa5);
            Require(T.Write(buffer.AsSpan(0, n), value) == n);
            Require(buffer.AsSpan(0, n).SequenceEqual(expected.AsSpan(0, n)));
            for (int untouched = n; untouched < buffer.Length; untouched++) Require(buffer[untouched] == 0xa5);
            Require(T.Read(buffer, out int consumed) == value && consumed == n);
            Require(T.Read(buffer.AsSpan(0, n), out consumed) == value && consumed == n);
            for (int prefix = 0; prefix < n; prefix++)
            {
                bool threw = false;
                try { T.Read(buffer.AsSpan(0, prefix), out _); }
                catch (EngineException e) when (e.Code == ResultCode.Corrupt) { threw = true; }
                Require(threw);
            }
            if (n > 1)
            {
                bool threw = false;
                try { T.Write(buffer.AsSpan(0, n - 1), value); }
                catch (ArgumentException) { threw = true; }
                Require(threw);
            }
        }
        fixed (byte* p = randomBytes)
        for (int i = 0; i < 20_000; i++)
        {
            random.NextBytes(randomBytes); ulong expectedValue; int n = _get(p, &expectedValue);
            Require(T.Read(randomBytes, out int consumed) == expectedValue && consumed == n);
            for (int length = 0; length < 9; length++)
            {
                bool valid = SqliteVarint.TryRead(randomBytes.AsSpan(0, length), out ulong value, out int count);
                try { ulong candidate = T.Read(randomBytes.AsSpan(0, length), out consumed); Require(valid && candidate == value && consumed == count); }
                catch (EngineException e) when (e.Code == ResultCode.Corrupt) { Require(!valid); }
            }
        }
    }
    private static double Median(double[] samples) => samples.Order().ElementAt(samples.Length / 2);
    private static void Require(bool condition) { if (!condition) throw new InvalidOperationException("Codec validation failed."); }
    private static string FindRoot()
    {
        for (DirectoryInfo? p = new(AppContext.BaseDirectory); p != null; p = p.Parent)
            if (File.Exists(Path.Combine(p.FullName, "vendor/sqlite/upstream.json"))) return p.FullName;
        throw new DirectoryNotFoundException();
    }
}
