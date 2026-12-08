using System.Buffers.Binary;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using PumaDB.Platform;
using PumaDB.Storage;

string root = Directory.GetCurrentDirectory();
while (!File.Exists(Path.Combine(root, "global.json"))) root = Directory.GetParent(root)!.FullName;
string variant = args.Length == 0 ? "baseline" : args[0];
string outputLabel = args.Length < 2 ? variant : args[1];
NativeLibrary.SetDllImportResolver(typeof(Native).Assembly, (name, _, _) => name == "pager_investigation"
    ? NativeLibrary.Load(Path.Combine(root, (OperatingSystem.IsWindows() ? "artifacts/native/pager-investigation/pumadb_pager_investigation.dll" : OperatingSystem.IsLinux() ? "artifacts/native/pager-investigation/libpumadb_pager_investigation.so" : "artifacts/native/pager-investigation/libpumadb_pager_investigation.dylib"))) : 0);
string directory = Path.Combine(Path.GetTempPath(), "pumadb-investigate-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(directory);
const int count = 300, repeats = 9, warmups = 4;
var measurements = new List<object>();
try
{
    ValidateTailReuse();
    foreach (Durability mode in new[] { Durability.Normal, Durability.Full })
    {
        List<double>[] times = [[], [], []];
        List<long> allocations = [], walLengths = [];
        int nativeDefaultPadding = -1, nativeConservativePadding = -1, nativeSector = -1;
        long[] nativeLengths = new long[2];
        for (int run = -warmups; run < repeats; run++)
        for (int turn = 0; turn < 3; turn++)
        {
            int side = (run + warmups + turn) % 3;
            string path = Path.Combine(directory, $"{mode}-{run}-{side}.db");
            double elapsed;
            if (side < 2)
            {
                using (var fixture = PagePager.Open(path)) { }
                nint db = Native.Open(path, (int)mode, side == 0 ? 1 : 0);
                if (db == 0) throw new Exception("Native open failed.");
                try
                {
                    long start = Stopwatch.GetTimestamp();
                    Check(Native.Commits(db, count));
                    elapsed = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
                    if (Native.Reads(db, 1) != count) throw new Exception("Native value mismatch.");
                    nativeLengths[side] = new FileInfo(path + "-wal").Length;
                    if (side == 0) nativeDefaultPadding = Native.Padding(db);
                    else nativeConservativePadding = Native.Padding(db);
                    nativeSector = Native.Sector(db);
                }
                finally { Check(Native.Close(db)); }
            }
            else
            {
                using var pager = PagePager.Open(path, Options(mode));
                byte[] page = new byte[4096];
                long before = GC.GetAllocatedBytesForCurrentThread(), start = Stopwatch.GetTimestamp();
                for (uint i = 1; i <= count; i++) CommitValue(pager, page, i);
                elapsed = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
                long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
                VerifyValue(pager, count);
                if (run >= 0) { allocations.Add(allocated); walLengths.Add(new FileInfo(path + "-wal").Length); }
            }
            if (run >= 0) times[side].Add(elapsed);
        }
        double managed = Median(times[2]), normal = Median(times[0]), conservative = Median(times[1]);
        var profile = Profile(mode);
        measurements.Add(new { workload = "page1_transaction_commits", durability = mode.ToString().ToUpperInvariant(), status = "measured", operationsPerRepeat = count,
            native = new { elapsedMs = normal, samplesMs = times[0], powersafeOverwrite = true, paddingEnabled = nativeDefaultPadding, walBytes = nativeLengths[0] },
            nativeConservative = new { elapsedMs = conservative, samplesMs = times[1], powersafeOverwrite = false, paddingEnabled = nativeConservativePadding, sectorBytes = nativeSector, walBytes = nativeLengths[1] },
            managed = new { elapsedMs = managed, samplesMs = times[2], allocatedBytesPerRepeat = allocations, walBytes = walLengths },
            slowdown = managed / normal, slowdownVersusConservativeNative = managed / conservative, profile });
        Console.WriteLine($"{variant} {mode}: {managed / normal:F3}x default, {managed / conservative:F3}x PSOW=0; managed {managed:F3}ms; {allocations[0] / (double)count:F1}B/commit");
    }
    string output = Path.Combine(root, "benchmarks/results/storage-investigation-" + outputLabel + ".json");
    File.WriteAllText(output, JsonSerializer.Serialize(new {
        schemaVersion = 1, kind = "paired-storage-investigation", nativeSourceId = "2026-10-09 15:46:58 be8d059e9a49089ab2dce5ed26dd87aaf598fdc5fbe0b107c0dd758464bcd5e3",
        variant, outputLabel, measuredAtUtc = DateTimeOffset.UtcNow, source = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "artifacts/investigation/storage", variant, "source.json"))).RootElement.Clone(),
        environment = new { os = RuntimeInformation.OSDescription, architecture = RuntimeInformation.ProcessArchitecture.ToString(), runtime = RuntimeInformation.FrameworkDescription,
            tieredCompilation = Environment.GetEnvironmentVariable("DOTNET_TieredCompilation"), nativeBuild = "Apple clang -O3 -DNDEBUG, FTS4/FTS5/RTREE" },
        fixture = new { version = "pager-user-version-v1", count, pageSize = 4096, cachePages = 128, mmapBytes = 0, threads = 1 },
        method = new { slowdownFormula = "managed.elapsedMs / native.elapsedMs", checkpointPolicy = "autocheckpoint=0; no checkpoint inside timing", warmups, repeats,
            order = "rotating native-default/native-PSOW0/managed; each engine on fresh separate files", profile = "separate untimed counts and allocation phases, not instrumented timing",
            limitation = "Compiled source copy identified by sourceRef/hash; historical prototypes or workspace production selected at preparation. Native includes Btree wrapper, managed page API. This is not SQL-engine throughput." },
        validation = new { finalValues = "checked every batch", tailReuse = "savepoint spill rollback and 4100 commits crossing WAL hash block" }, measurements
    }, new JsonSerializerOptions { WriteIndented = true }) + "\n");
    Console.WriteLine(output);
}
finally { Directory.Delete(directory, true); }

object Profile(Durability mode)
{
    var vfs = new CountingVfs(PlatformVfs.Default);
    string path = Path.Combine(directory, "counts-" + mode);
    using var pager = PagePager.Open(path, Options(mode), vfs);
    byte[] bytes = new byte[4096]; vfs.Counts.Clear();
    for (uint i = 1; i <= count; i++) CommitValue(pager, bytes, i);
    var operations = new Dictionary<string, long>(vfs.Counts);
    VerifyValue(pager, count);
    using var plain = PagePager.Open(Path.Combine(directory, "alloc-" + mode), Options(mode));
    long[] phases = new long[4];
    for (uint i = 1; i <= count; i++)
    {
        long before = GC.GetAllocatedBytesForCurrentThread(); plain.BeginWrite(); phases[0] += GC.GetAllocatedBytesForCurrentThread() - before;
        before = GC.GetAllocatedBytesForCurrentThread(); using (var page = plain.ReadPage(1)) page.Span.CopyTo(bytes); phases[1] += GC.GetAllocatedBytesForCurrentThread() - before;
        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(60), i);
        before = GC.GetAllocatedBytesForCurrentThread(); plain.WritePage(1, bytes); phases[2] += GC.GetAllocatedBytesForCurrentThread() - before;
        before = GC.GetAllocatedBytesForCurrentThread(); plain.Commit(); phases[3] += GC.GetAllocatedBytesForCurrentThread() - before;
    }
    VerifyValue(plain, count);
    return new { operations, allocatedBytesByPhase = new { beginWrite = phases[0], readCopyDispose = phases[1], writePage = phases[2], commit = phases[3] } };
}
static PagerOptions Options(Durability mode) => new() { Durability = mode, AutoCheckpointPages = 0, CheckpointOnClose = false };
static void CommitValue(PagePager pager, byte[] page, uint value)
{
    pager.BeginWrite(); using (var lease = pager.ReadPage(1)) lease.Span.CopyTo(page);
    BinaryPrimitives.WriteUInt32BigEndian(page.AsSpan(60), value); pager.WritePage(1, page); pager.Commit();
}
static void VerifyValue(PagePager pager, uint value)
{
    using (var page = pager.ReadPage(1))
        if (BinaryPrimitives.ReadUInt32BigEndian(page.Span[60..]) != value) throw new Exception("Managed value mismatch.");
    pager.Rollback();
}
static void ValidateTailReuse()
{
    using var pager = PagePager.CreateMemory(Options(Durability.Normal));
    byte[] page = new byte[4096]; CommitValue(pager, page, 1);
    pager.BeginWrite(); using (var lease = pager.ReadPage(1)) lease.Span.CopyTo(page);
    BinaryPrimitives.WriteUInt32BigEndian(page.AsSpan(60), 2); pager.WritePage(1, page); pager.Savepoint("s");
    BinaryPrimitives.WriteUInt32BigEndian(page.AsSpan(60), 3); pager.WritePage(1, page); pager.Spill();
    pager.RollbackTo("s"); pager.Commit(); VerifyValue(pager, 2);
    pager.BeginWrite(); pager.WritePage(1, page); pager.Spill(); pager.Rollback();
    for (uint i = 3; i <= 4100; i++) CommitValue(pager, page, i);
    VerifyValue(pager, 4100); Check((int)pager.Checkpoint(CheckpointMode.Truncate).Code); VerifyValue(pager, 4100);
}
static double Median(List<double> values) => values.Order().ElementAt(values.Count / 2);
static void Check(int code) { if (code != 0) throw new Exception("Result " + code); }
internal static partial class Native
{
    [LibraryImport("pager_investigation", EntryPoint = "pumadb_pager_open_psow", StringMarshalling = StringMarshalling.Utf8)] internal static partial nint Open(string path, int synchronous, int psow);
    [LibraryImport("pager_investigation", EntryPoint = "pumadb_pager_commits")] internal static partial int Commits(nint db, uint count);
    [LibraryImport("pager_investigation", EntryPoint = "pumadb_pager_reads")] internal static partial ulong Reads(nint db, uint count);
    [LibraryImport("pager_investigation", EntryPoint = "pumadb_pager_close")] internal static partial int Close(nint db);
    [LibraryImport("pager_investigation", EntryPoint = "pumadb_pager_wal_padding_enabled")] internal static partial int Padding(nint db);
    [LibraryImport("pager_investigation", EntryPoint = "pumadb_pager_wal_sector_size")] internal static partial int Sector(nint db);
}
