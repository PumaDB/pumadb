using System.Buffers.Binary;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using PumaDB.CacheInvestigation;
using PumaDB.Core;
using PumaDB.Storage;
using BaselineCache = PumaDB.CacheInvestigation.Baseline.PageCache;

string root = Directory.GetCurrentDirectory();
while (!File.Exists(Path.Combine(root, "global.json"))) root = Directory.GetParent(root)?.FullName ?? throw new Exception("Run inside repository.");
VerifyPrototype();
Console.WriteLine("Prototype ownership checks passed (idempotent concurrent disposal, pinned invalidation/disposal, eviction/budget, callback exception and invalidation).");
if (args.Contains("--verify-only")) return;
NativeLibrary.SetDllImportResolver(typeof(Native).Assembly, (name, _, _) => name == "pumadb_pager_bench" ? NativeLibrary.Load(Path.Combine(root, (OperatingSystem.IsWindows() ? "artifacts/native/pager/pumadb_pager_bench.dll" : OperatingSystem.IsLinux() ? "artifacts/native/pager/libpumadb_pager_bench.so" : "artifacts/native/pager/libpumadb_pager_bench.dylib"))) : 0);
string dir = Path.Combine(Path.GetTempPath(), "pumadb-cache-investigation-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(dir);
try
{
    const int count = 1_000_000, repetitions = 9, warmups = 2;
    string path = Path.Combine(dir, "reads.db");
    byte[] contents;
    using (var fixture = PagePager.Open(path)) { using var p = fixture.ReadPage(1); contents = p.Span.ToArray(); }
    string nativePath = Path.Combine(dir, "native-reads.db");
    File.Copy(path, nativePath);
    Action<uint, Memory<byte>> loader = (_, memory) => contents.CopyTo(memory);
    using var pager = PagePager.Open(path, new() { ReadOnly = true });
    pager.BeginRead(); using (var warm = pager.ReadPage(1)) { }
    using var baseline = new BaselineCache(4096, 128);
    using var direct = new CandidateCache(4096, 128);
    using var mru = new CandidateCache(4096, 128);
    using var borrow = new CandidateCache(4096, 128);
    using (var lease = baseline.Get(1, loader)) { }
    using (var lease = direct.Get(1, loader, false)) { }
    using (var lease = mru.Get(1, loader, true)) { }
    _ = borrow.Borrow(1, loader, Readers.UserVersion);
    nint native = Native.Open(nativePath, 2);
    if (native == 0) throw new Exception("Native open failed.");
    try
    {
        Check(Native.BeginRead(native));
        var cases = new Case[]
        {
            new("native_internal_pager", () => Native.Reads(native, count)),
            new("production_page_pager", () => { ulong sum = 0; for (int i = 0; i < count; i++) { using var lease = pager.ReadPage(1); sum += BinaryPrimitives.ReadUInt32BigEndian(lease.Span[60..]); } return sum; }),
            new("copied_baseline_cache", () => { ulong sum = 0; for (int i = 0; i < count; i++) { using var lease = baseline.Get(1, loader); sum += BinaryPrimitives.ReadUInt32BigEndian(lease.Span[60..]); } return sum; }),
            new("single_object_lease", () => { ulong sum = 0; for (int i = 0; i < count; i++) { using var lease = direct.Get(1, loader, false); sum += BinaryPrimitives.ReadUInt32BigEndian(lease.Span[60..]); } return sum; }),
            new("single_object_lease_skip_redundant_mru", () => { ulong sum = 0; for (int i = 0; i < count; i++) { using var lease = mru.Get(1, loader, true); sum += BinaryPrimitives.ReadUInt32BigEndian(lease.Span[60..]); } return sum; }),
            new("internal_scoped_callback_borrow", () => { ulong sum = 0; for (int i = 0; i < count; i++) sum += borrow.Borrow(1, loader, Readers.UserVersion); return sum; })
        };
        for (int repeat = -warmups; repeat < repetitions; repeat++)
        {
            for (int position = 0; position < cases.Length; position++)
            {
                var candidate = cases[(position + repeat + warmups) % cases.Length];
                long allocated = GC.GetAllocatedBytesForCurrentThread();
                int[] beforeGc = [GC.CollectionCount(0), GC.CollectionCount(1), GC.CollectionCount(2)];
                // Exclude the small bookkeeping array above from allocation totals.
                allocated = GC.GetAllocatedBytesForCurrentThread();
                long start = Stopwatch.GetTimestamp(); ulong sum = candidate.Run();
                long end = Stopwatch.GetTimestamp();
                long bytes = GC.GetAllocatedBytesForCurrentThread() - allocated;
                int[] collections = [GC.CollectionCount(0) - beforeGc[0], GC.CollectionCount(1) - beforeGc[1], GC.CollectionCount(2) - beforeGc[2]];
                if (sum != 0) throw new Exception("Unexpected fixture result.");
                if (repeat >= 0) { candidate.Times.Add(Stopwatch.GetElapsedTime(start, end).TotalMilliseconds); candidate.Allocations.Add(bytes); candidate.Collections.Add(collections); }
            }
        }
        double nativeMedian = cases[0].Median;
        var rows = cases.Select(c => new { workload = c.Name, operationsPerRepeat = count, elapsedMs = c.Median, samplesMs = c.Times,
            slowdownVsNative = c.Median / nativeMedian, relativeToCopiedCache = c.Median / cases[2].Median,
            allocatedBytesPerOperation = c.Allocations.Select(b => (double)b / count).ToArray(), gcCollectionsPerRepeat = c.Collections }).ToArray();
        foreach (var row in rows) Console.WriteLine($"{row.workload}: {row.slowdownVsNative:F3}x native, {row.elapsedMs:F4}ms, {row.allocatedBytesPerOperation[0]:F1}B/op");
        string output = Path.Combine(root, "benchmarks/results/cache-investigation-current.json");
        var report = new { schemaVersion = 1, kind = "cache-ownership-investigation", measuredAtUtc = DateTimeOffset.UtcNow,
            nativeSourceId = "2026-10-09 15:46:58 be8d059e9a49089ab2dce5ed26dd87aaf598fdc5fbe0b107c0dd758464bcd5e3",
            environment = new { os = RuntimeInformation.OSDescription, architecture = RuntimeInformation.ProcessArchitecture.ToString(), runtime = RuntimeInformation.FrameworkDescription,
                build = "Release .NET10 C#14; native clang -O3 -DNDEBUG", tieredCompilation = Environment.GetEnvironmentVariable("DOTNET_TieredCompilation") ?? "default" },
            fixture = new { pageSize = 4096, cachePages = 128, threads = 1, warmups, repetitions, value = "page1 user_version=0", checksumVerifiedOutsideTiming = true },
            sourceHashes = new { productionCache = Hash(Path.Combine(root, "src/PumaDB/Storage/PageCache.cs")), candidateCache = Hash(Path.Combine(root, "benchmarks/PumaDB.CacheInvestigation/CandidateCache.cs")) },
            method = new { slowdownFormula = "variant median elapsedMs / native median elapsedMs", order = "rotate first case each repetition", timing = "open, load, read transaction, JIT warmups and correctness checks outside timing; no forced GC; same native helper and operation as original pager benchmark",
                interpretation = "Only production_page_pager is the implemented engine. Native and managed handles use separate copies of the same database. All remaining managed rows use benchmark-only caches and omit pager state/page validation. Compare candidate rows to copied_baseline_cache for optimization effect. The callback is a possible internal nonescaping API, not a replacement for public leases. Variants are cumulative, so timing differences do not identify exact individual instruction cost.",
                concurrency = "Cache operations remain serialized, matching current cache; leases use reference identity and atomic exactly-once Dispose. Pins are retained across invalidation and cache disposal. No pooled reusable lease or copyable ownership structs.",
                ownershipChecks = "double/concurrent Dispose; stale lease memory rejected; pinned invalidation and cache disposal defer buffer return; capacity prevents evicting a pinned entry; callback exception releases pin; invalidation inside callback keeps span valid until return" },
            measurements = rows };
        File.WriteAllText(output, JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }) + "\n");
        Console.WriteLine(output);
        Check(Native.EndRead(native));
    }
    finally { Check(Native.Close(native)); }
}
finally { Directory.Delete(dir, true); }

static string Hash(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant();
static void Check(int code) { if (code != 0) throw new Exception("Native error " + code); }
static void VerifyPrototype()
{
    static void Require(bool value) { if (!value) throw new Exception("Prototype ownership check failed."); }
    static void Load(uint p, Memory<byte> m) { m.Span.Fill((byte)p); }
    using (var cache = new CandidateCache(4096, 1))
    {
        var a = cache.Get(1, Load, true); var b = cache.Get(1, Load, true);
        cache.Invalidate(1); Require(cache.UsedBytes == 4096 && a.Span[0] == 1 && b.Span[0] == 1);
        a.Dispose(); a.Dispose(); Require(cache.UsedBytes == 4096 && b.Span[0] == 1);
        Parallel.For(0, 32, _ => b.Dispose()); Require(cache.UsedBytes == 0);
        try { _ = b.Span.Length; throw new Exception("Disposed span remained available."); } catch (ObjectDisposedException) { }
        var c = cache.Get(2, Load, true); cache.Dispose(); Require(cache.UsedBytes == 4096 && c.Span[0] == 2);
        c.Dispose(); Require(cache.UsedBytes == 0);
    }
    using (var cache = new CandidateCache(4096, 1))
    {
        var pinned = cache.Get(1, Load, false);
        try { using var disallowed = cache.Get(2, Load, false); throw new Exception("Evicted a pinned page."); }
        catch (EngineException e) when (e.Code == ResultCode.NoMemory) { }
        Require(pinned.Span[0] == 1); pinned.Dispose();
        using var replacement = cache.Get(2, Load, false); Require(replacement.Span[0] == 2);
    }
    using (var cache = new CandidateCache(4096, 1))
    {
        try { cache.Borrow<int>(1, Load, static _ => throw new ApplicationException("Expected")); }
        catch (ApplicationException) { }
        cache.Invalidate(1); Require(cache.UsedBytes == 0);
        uint value = cache.Borrow<uint>(1, Load, span => { cache.Invalidate(1); Require(cache.UsedBytes == 4096); return span[0]; });
        Require(value == 1 && cache.UsedBytes == 0);
    }
}

internal sealed class Case(string name, Func<ulong> run)
{
    internal string Name => name;
    internal Func<ulong> Run => run;
    internal List<double> Times { get; } = [];
    internal List<long> Allocations { get; } = [];
    internal List<int[]> Collections { get; } = [];
    internal double Median => Times.Order().ElementAt(Times.Count / 2);
}
internal static class Readers
{
    internal static readonly PageReader<uint> UserVersion = static span => BinaryPrimitives.ReadUInt32BigEndian(span[60..]);
}
internal static partial class Native
{
    [LibraryImport("pumadb_pager_bench", EntryPoint = "pumadb_pager_open", StringMarshalling = StringMarshalling.Utf8)] internal static partial nint Open(string path, int mode);
    [LibraryImport("pumadb_pager_bench", EntryPoint = "pumadb_pager_reads")] internal static partial ulong Reads(nint db, uint count);
    [LibraryImport("pumadb_pager_bench", EntryPoint = "pumadb_pager_begin_read")] internal static partial int BeginRead(nint db);
    [LibraryImport("pumadb_pager_bench", EntryPoint = "pumadb_pager_end_read")] internal static partial int EndRead(nint db);
    [LibraryImport("pumadb_pager_bench", EntryPoint = "pumadb_pager_close")] internal static partial int Close(nint db);
}
