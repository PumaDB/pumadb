using System.Diagnostics;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using PumaDB.Core;

namespace PumaDB.PrimitiveBench;

internal static unsafe class ChecksumBench
{
    private const int Repeats = 7;
    private delegate (uint, uint) ChecksumFunction(ReadOnlySpan<byte> bytes, bool bigEndian, uint s1, uint s2);
    private delegate ulong ChecksumBatch(byte[] bytes,bool bigEndian,int operations);

    internal static void Run(nint library, string output, bool directCalls=false)
    {
        // Setup-time reflection keeps exactly the same runner usable with the
        // archived production assembly, which does not grant this runner IVT.
        var checksum = typeof(SqliteVarint).Assembly.GetType("PumaDB.Storage.WalFormat", throwOnError: true)!
            .GetMethod("Checksum", BindingFlags.Static | BindingFlags.NonPublic)!.CreateDelegate<ChecksumFunction>();
        // A generated loop calls the actual private method directly. This lets
        // the JIT inline the production header path while keeping the identical
        // diagnostic harness usable with archived assemblies that grant no IVT.
        ChecksumBatch? direct=directCalls?DirectBatch(checksum.Method):null;
        ulong Batch(byte[] bytes,bool bigEndian,int operations)=>direct is null?Managed(checksum,bytes,bigEndian,operations):direct(bytes,bigEndian,operations);
        var native = (delegate* unmanaged<byte*, int, int, int, ulong>)NativeLibrary.GetExport(library, "pumadb_wal_checksum_batch");
        var sourceId = (delegate* unmanaged<nint>)NativeLibrary.GetExport(library, "sqlite3_sourceid");
        List<object> measurements = [];
        foreach (int length in new[] { 8, 24, 40, 512, 4096, 65536 })
        foreach (bool bigEndian in new[] { false, true })
        {
            byte[] bytes = new byte[length];
            new Random(0x543f + length).NextBytes(bytes);
            int operations = Math.Min(1_000_000, 128 * 1024 * 1024 / length);
            fixed (byte* input = bytes)
            {
                ulong expected = native(input, length, bigEndian ? 1 : 0, operations);
                for (int warmup = 0; warmup < 3; warmup++)
                {
                    Validate(Batch(bytes, bigEndian, operations), expected);
                    Validate(native(input, length, bigEndian ? 1 : 0, operations), expected);
                }
                double[] nativeMs = new double[Repeats], managedMs = new double[Repeats];
                long[] allocated = new long[Repeats];
                int[] collections = [GC.CollectionCount(0), GC.CollectionCount(1), GC.CollectionCount(2)];
                for (int repeat = 0; repeat < Repeats; repeat++)
                for (int side = 0; side < 2; side++)
                {
                    bool managed = ((repeat + side) & 1) != 0;
                    long before = GC.GetAllocatedBytesForCurrentThread(), start = Stopwatch.GetTimestamp();
                    ulong actual = managed ? Batch(bytes, bigEndian, operations)
                        : native(input, length, bigEndian ? 1 : 0, operations);
                    long stop = Stopwatch.GetTimestamp(), allocation = GC.GetAllocatedBytesForCurrentThread() - before;
                    Validate(actual, expected);
                    double elapsed = (stop - start) * 1000.0 / Stopwatch.Frequency;
                    if (managed) { managedMs[repeat] = elapsed; allocated[repeat] = allocation; }
                    else nativeMs[repeat] = elapsed;
                }
                double slowdown = Median(managedMs) / Median(nativeMs);
                string order = bigEndian ? "big" : "little";
                measurements.Add(new
                {
                    workload = $"wal_checksum_{length}_{order}_endian", bytesPerOperation = length, byteOrder = order,
                    operationsPerRepeat = operations, checksum = expected,
                    native = Summary(nativeMs), managed = Summary(managedMs), slowdown,
                    managedBytesPerRepeat = allocated,
                    gcCollections = new[] { GC.CollectionCount(0) - collections[0], GC.CollectionCount(1) - collections[1], GC.CollectionCount(2) - collections[2] }
                });
                Console.WriteLine($"WAL checksum {length,5} bytes {order,-6}: native {Median(nativeMs):F3} ms; managed {Median(managedMs):F3} ms; {slowdown:F3}x");
            }
        }
        var report = new
        {
            schemaVersion = 1, kind = directCalls?"paired-direct-wal-checksum-diagnostic":"paired-wal-checksum", measuredAtUtc = DateTimeOffset.UtcNow,
            nativeSourceId = Marshal.PtrToStringUTF8(sourceId()),
            managedAssemblySha256 = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(typeof(SqliteVarint).Assembly.Location))),
            environment = new
            {
                os = RuntimeInformation.OSDescription, architecture = RuntimeInformation.ProcessArchitecture.ToString(),
                runtime = RuntimeInformation.FrameworkDescription, managedConfiguration = "Release",
                tieredCompilation = Environment.GetEnvironmentVariable("DOTNET_TieredCompilation") ?? "runtime-default",
                nativeFlags = string.Join(' ', Program.NativeFlags)
            },
            method = new
            {
                warmups = 3, repeats = Repeats, order = "alternating native/managed", threads = 1,
                fixture = "Deterministic Random(0x543f + length) bytes; checksum state carries between operations from seeds 0x12345678/0x9abcdef0. Each batch resets the seeds.",
                timing = directCalls?"One native batch into SQLite walChecksumBytes; one generated managed batch of direct calls to production WalFormat.Checksum, eligible for normal JIT inlining. Generated IL, JIT, setup and validation excluded.":"One native batch call into actual SQLite walChecksumBytes; one managed delegate call into actual production WalFormat.Checksum per operation. Reflection/delegate setup, fixture construction and final checksum validation are excluded.",
                limitations = directCalls?"Additional direct-call diagnostic; original 12 delegate controls remain unchanged in frozen harnesses. Runtime byte length/endian arguments and carried checksum seeds prevent precomputation. In-memory checksums, not commit or SQL throughput.":"Delegate dispatch is included on the managed side to run unchanged against archived assemblies. It can dominate tiny headers; page-sized jobs are the primary codec comparison. In-memory checksum only, not WAL commit or SQL throughput.",
                slowdownFormula = "managed.elapsedMs / native.elapsedMs"
            },
            measurements
        };
        Directory.CreateDirectory(Path.GetDirectoryName(output)!);
        File.WriteAllText(output, JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }) + "\n");
        Console.WriteLine(output);
    }

    private static ulong Managed(ChecksumFunction checksum, byte[] bytes, bool bigEndian, int operations)
    {
        uint s1 = 0x12345678, s2 = 0x9abcdef0;
        for (int i = 0; i < operations; i++) (s1, s2) = checksum(bytes, bigEndian, s1, s2);
        return ((ulong)s1 << 32) | s2;
    }

    private static ChecksumBatch DirectBatch(MethodInfo checksum)
    {
        var method=new DynamicMethod("DirectWalChecksumBatch",typeof(ulong),[typeof(byte[]),typeof(bool),typeof(int)],typeof(ChecksumBench).Module,true);
        var il=method.GetILGenerator();
        var span=il.DeclareLocal(typeof(ReadOnlySpan<byte>));
        var a=il.DeclareLocal(typeof(uint));var b=il.DeclareLocal(typeof(uint));
        var pair=il.DeclareLocal(typeof(ValueTuple<uint,uint>));var i=il.DeclareLocal(typeof(int));
        var loop=il.DefineLabel();var test=il.DefineLabel();
        il.Emit(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Call,typeof(ReadOnlySpan<byte>).GetMethod("op_Implicit",[typeof(byte[])])!);
        il.Emit(OpCodes.Stloc,span);
        il.Emit(OpCodes.Ldc_I4,unchecked((int)0x12345678));il.Emit(OpCodes.Stloc,a);
        il.Emit(OpCodes.Ldc_I4,unchecked((int)0x9abcdef0));il.Emit(OpCodes.Stloc,b);
        il.Emit(OpCodes.Ldc_I4_0);il.Emit(OpCodes.Stloc,i);il.Emit(OpCodes.Br,test);
        il.MarkLabel(loop);
        il.Emit(OpCodes.Ldloc,span);il.Emit(OpCodes.Ldarg_1);il.Emit(OpCodes.Ldloc,a);il.Emit(OpCodes.Ldloc,b);
        il.Emit(OpCodes.Call,checksum);il.Emit(OpCodes.Stloc,pair);
        il.Emit(OpCodes.Ldloca,pair);il.Emit(OpCodes.Ldfld,typeof(ValueTuple<uint,uint>).GetField("Item1")!);il.Emit(OpCodes.Stloc,a);
        il.Emit(OpCodes.Ldloca,pair);il.Emit(OpCodes.Ldfld,typeof(ValueTuple<uint,uint>).GetField("Item2")!);il.Emit(OpCodes.Stloc,b);
        il.Emit(OpCodes.Ldloc,i);il.Emit(OpCodes.Ldc_I4_1);il.Emit(OpCodes.Add);il.Emit(OpCodes.Stloc,i);
        il.MarkLabel(test);il.Emit(OpCodes.Ldloc,i);il.Emit(OpCodes.Ldarg_2);il.Emit(OpCodes.Blt,loop);
        il.Emit(OpCodes.Ldloc,a);il.Emit(OpCodes.Conv_U8);il.Emit(OpCodes.Ldc_I4,32);il.Emit(OpCodes.Shl);
        il.Emit(OpCodes.Ldloc,b);il.Emit(OpCodes.Conv_U8);il.Emit(OpCodes.Or);il.Emit(OpCodes.Ret);
        return method.CreateDelegate<ChecksumBatch>();
    }
    private static object Summary(double[] samples) => new
    {
        elapsedMs = Median(samples), samplesMs = samples, minimumMs = samples.Min(), maximumMs = samples.Max()
    };
    private static double Median(double[] samples) => samples.Order().ElementAt(samples.Length / 2);
    private static void Validate(ulong actual, ulong expected)
    {
        if (actual != expected) throw new InvalidOperationException($"WAL checksum mismatch: {actual:X16} != {expected:X16}.");
    }
}
