using System.Buffers.Binary;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime;
using System.Security.Cryptography;
using System.Text.Json;
using PumaDB.Storage;

string root = Directory.GetCurrentDirectory();
while (!File.Exists(Path.Combine(root, "global.json"))) root = Directory.GetParent(root)?.FullName ?? throw new Exception("Run inside the repository.");
NativeLibrary.SetDllImportResolver(typeof(Native).Assembly, (name, _, _) => name == "pumadb_pager_bench" ? NativeLibrary.Load(Path.Combine(root, (OperatingSystem.IsWindows() ? "artifacts/native/pager/pumadb_pager_bench.dll" : OperatingSystem.IsLinux() ? "artifacts/native/pager/libpumadb_pager_bench.so" : "artifacts/native/pager/libpumadb_pager_bench.dylib"))) : 0);
if (args.Length > 0 && args[0] == "--savepoints")
{
    UnchangedSavepointBench.Run(root, args.Length > 1 ? args[1] : null);
    return;
}
string dir = Path.Combine(Path.GetTempPath(), "pumadb-bench-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(dir);
var results = new List<object>();
try
{
    foreach (var mode in new[] { Durability.Normal, Durability.Full })
    foreach (bool checkpoint in new[] { false, true })
    {
        const int repetitions = 7, count = 300;
        var nativeTimes = new List<double>(); var managedTimes = new List<double>(); var allocations = new List<long>(); var collections = new List<int[]>();
        for (int run = -4; run < repetitions; run++)
        {
            double native = 0, managed = 0; long allocated = 0; int[] gc = [];
            if ((run & 1) == 0) { NativeRun(); ManagedRun(); }
            else { ManagedRun(); NativeRun(); }
            if (run >= 0) { nativeTimes.Add(native); managedTimes.Add(managed); allocations.Add(allocated); collections.Add(gc); }

            void NativeRun()
            {
                string path = Path.Combine(dir, $"native-{mode}-{checkpoint}-{run}.db");
                using (var fixture = PagePager.Open(path)) { }
                nint handle = Native.Open(path, (int)mode);
                if (handle == 0) throw new Exception("Native open failed.");
                try
                {
                    var watch = Stopwatch.StartNew();
                    Check(Native.Commits(handle, count));
                    if (checkpoint) Check(Native.Checkpoint(handle));
                    watch.Stop(); native = watch.Elapsed.TotalMilliseconds;
                    if (Native.Reads(handle, 1) != count) throw new Exception("Native fixture verification failed.");
                }
                finally { Check(Native.Close(handle)); }
            }
            void ManagedRun()
            {
                string path = Path.Combine(dir, $"managed-{mode}-{checkpoint}-{run}.db");
                using var pager = PagePager.Open(path, new() { Durability = mode, AutoCheckpointPages = 0, CheckpointOnClose = false });
                byte[] page = new byte[pager.PageSize];
                int[] beforeGc = GcCounts();
                var before = GC.GetAllocatedBytesForCurrentThread();
                var watch = Stopwatch.StartNew();
                for (uint i = 1; i <= count; i++)
                {
                    pager.BeginWrite();
                    using (var lease = pager.ReadPage(1)) lease.Span.CopyTo(page);
                    BinaryPrimitives.WriteUInt32BigEndian(page.AsSpan(60), i);
                    pager.WritePage(1, page); pager.Commit();
                }
                if (checkpoint) Check((int)pager.Checkpoint(CheckpointMode.Truncate).Code);
                watch.Stop(); managed = watch.Elapsed.TotalMilliseconds;
                allocated = GC.GetAllocatedBytesForCurrentThread() - before;
                gc = GcCounts().Zip(beforeGc, (after, prior) => after - prior).ToArray();
                using var result = pager.ReadPage(1);
                if (BinaryPrimitives.ReadUInt32BigEndian(result.Span[60..]) != count) throw new Exception("Managed fixture verification failed.");
                result.Dispose(); pager.Rollback();
            }
        }
        results.Add(Report("page1_transaction_commits", mode.ToString(), checkpoint, count, nativeTimes, managedTimes, allocations, collections));
    }

    // Warm resident page-cache pin/unpin. Each engine holds one read transaction.
    {
        const int count = 200000;
        var nt = new List<double>(); var mt = new List<double>(); var alloc = new List<long>(); var collections = new List<int[]>();
        string path = Path.Combine(dir, "reads.db");
        using (var fixture = PagePager.Open(path)) { }
        for (int run = -4; run < 7; run++)
        {
            nint native = Native.Open(path, 2);
            double n;
            try
            {
                Check(Native.BeginRead(native));
                var w = Stopwatch.StartNew(); ulong value = Native.Reads(native, count); w.Stop(); n = w.Elapsed.TotalMilliseconds;
                Check(Native.EndRead(native));
                if (value != 0) throw new Exception("Read mismatch");
            }
            finally { Check(Native.Close(native)); }
            using var pager = PagePager.Open(path, new() { ReadOnly = true });
            pager.BeginRead(); using (var warm = pager.ReadPage(1)) { }
            int[] beforeGc = GcCounts();
            long before = GC.GetAllocatedBytesForCurrentThread();
            var watch = Stopwatch.StartNew(); ulong sum = 0;
            for (int i = 0; i < count; i++) { using var page = pager.ReadPage(1); sum += BinaryPrimitives.ReadUInt32BigEndian(page.Span[60..]); }
            watch.Stop(); long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            int[] gc = GcCounts().Zip(beforeGc, (after, prior) => after - prior).ToArray();
            if (sum != 0) throw new Exception("Read mismatch"); pager.Rollback();
            if (run >= 0) { nt.Add(n); mt.Add(watch.Elapsed.TotalMilliseconds); alloc.Add(bytes); collections.Add(gc); }
        }
        results.Add(Report("resident_page_pin_read_unpin", "read-only", false, count, nt, mt, alloc, collections));
    }
    string output = args.Length == 0 ? Path.Combine(root, "benchmarks/results/m3-pager-optimized.json") : Path.GetFullPath(args[0]);
    Directory.CreateDirectory(Path.GetDirectoryName(output)!);
    var report = new
    {
        schemaVersion = 1, kind = "paired-pager-wal", measuredAtUtc = DateTimeOffset.UtcNow, sqliteVersion = "3.54.0",
        nativeSourceId = "2026-10-09 15:46:58 be8d059e9a49089ab2dce5ed26dd87aaf598fdc5fbe0b107c0dd758464bcd5e3",
        managedRevision = "see-loaded-assembly-hash", workspaceSourceSha256 = SourceHash(root),
        managedAssemblySha256 = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(typeof(PagePager).Assembly.Location))),
        environment = new { os = RuntimeInformation.OSDescription, architecture = RuntimeInformation.ProcessArchitecture.ToString(), runtime = RuntimeInformation.FrameworkDescription,
            build = "Release .NET10 C#14; native clang -O3 -DNDEBUG", tieredCompilation = Environment.GetEnvironmentVariable("DOTNET_TieredCompilation") ?? "default", processors = Environment.ProcessorCount,
            cpu = OperatingSystem.IsWindows() ? Environment.GetEnvironmentVariable("PROCESSOR_IDENTIFIER") : OperatingSystem.IsLinux() ? File.ReadLines("/proc/cpuinfo").FirstOrDefault(line => line.StartsWith("model name")) : Command("/usr/sbin/sysctl", "-n", "machdep.cpu.brand_string"),
            operatingSystem = !OperatingSystem.IsMacOS() ? RuntimeInformation.OSDescription : Command("/usr/bin/sw_vers", "-productVersion"),
            storage = !OperatingSystem.IsMacOS() ? new DriveInfo(Path.GetPathRoot(dir)!).DriveFormat : Command("/bin/df", "-T", "apfs", dir),
            nativeBuild = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "artifacts/native/pager/metadata.json"))).RootElement.Clone(),
            serverGc = GCSettings.IsServerGC, gcLatency = GCSettings.LatencyMode.ToString() },
        fixture = new { version = "pager-user-version-v1", pageSize = 4096, cachePages = 128, mmapBytes = 0, seed = 1, threads = 1,
            description = "empty SQLite schema; update page1 user_version monotonically on local temporary filesystem" },
        method = new {
            slowdownFormula = "managed.elapsedMs / native.elapsedMs", checkpointPolicy = "autocheckpoint disabled; foreground-only and TRUNCATE-checkpoint-inclusive pairs explicitly labeled",
            timing = "four untimed warmups; seven repetitions; alternating engine order for writes; read transactions/pages warmed before timing; excludes open/setup/close and result checks",
            nativeBoundary = "one P/Invoke per batch into original internal Btree/Pager API; managed loop uses PagePager; no SQL parser/ORM; sequential separate files",
            caveat = "Local warm-cache baseline, not full-engine SQL parity or power-loss qualification. Native includes Btree wrapper; managed page leases allocate. Ratios include current safety and staging overhead. Read order is native then managed." },
        measurements = results
    };
    File.WriteAllText(output, JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }) + "\n");
    Console.WriteLine(output);
}
finally { Directory.Delete(dir, true); }

static object Report(string workload, string mode, bool checkpoint, int count, List<double> native, List<double> managed, List<long> allocations, List<int[]> collections)
{
    double n = native.Order().ElementAt(native.Count / 2), m = managed.Order().ElementAt(managed.Count / 2);
    Console.WriteLine($"{workload} {mode} checkpoint={checkpoint}: {m / n:F2}x (native {n:F3} ms; managed {m:F3} ms)");
    return new { workload, durability = mode == "read-only" ? null : mode.ToUpperInvariant(), status = "measured", checkpointInclusive = checkpoint, operationsPerRepeat = count,
        native = new { elapsedMs = n, samplesMs = native, operationsPerSecond = count / (n / 1000), rangeMs = native.Max() - native.Min(), standardDeviationMs = Deviation(native) },
        managed = new { elapsedMs = m, samplesMs = managed, operationsPerSecond = count / (m / 1000), rangeMs = managed.Max() - managed.Min(), standardDeviationMs = Deviation(managed), allocatedBytesPerRepeat = allocations, gcCollectionsPerRepeat = collections },
        slowdown = m / n };
}
static int[] GcCounts() => [GC.CollectionCount(0), GC.CollectionCount(1), GC.CollectionCount(2)];
static double Deviation(List<double> values) { double mean = values.Average(); return Math.Sqrt(values.Sum(x => (x - mean) * (x - mean)) / values.Count); }
static string Command(string executable, params string[] arguments)
{
    var info = new ProcessStartInfo(executable) { RedirectStandardOutput = true, RedirectStandardError = true };
    foreach (string argument in arguments) info.ArgumentList.Add(argument);
    using var process = Process.Start(info) ?? throw new Exception("Cannot inspect benchmark environment.");
    string output = process.StandardOutput.ReadToEnd(); process.WaitForExit();
    return process.ExitCode == 0 ? output.Trim() : "unavailable";
}
static string SourceHash(string root)
{
    using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
    foreach (string path in Directory.EnumerateFiles(Path.Combine(root, "src/PumaDB"), "*.cs", SearchOption.AllDirectories).Where(p => !p.Replace('\\','/').Contains("/obj/") && !p.Replace('\\','/').Contains("/bin/")).Order())
    {
        hash.AppendData(System.Text.Encoding.UTF8.GetBytes(Path.GetRelativePath(root, path).Replace('\\','/')));
        hash.AppendData(File.ReadAllBytes(path));
    }
    return Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant();
}
static void Check(int code) { if (code != 0) throw new Exception("Native or managed result " + code); }

internal static partial class Native
{
    [LibraryImport("pumadb_pager_bench", EntryPoint = "pumadb_pager_open", StringMarshalling = StringMarshalling.Utf8)] internal static partial nint Open(string path, int mode);
    [LibraryImport("pumadb_pager_bench", EntryPoint = "pumadb_pager_commits")] internal static partial int Commits(nint db, uint count);
    [LibraryImport("pumadb_pager_bench", EntryPoint = "pumadb_pager_reads")] internal static partial ulong Reads(nint db, uint count);
    [LibraryImport("pumadb_pager_bench", EntryPoint = "pumadb_pager_begin_read")] internal static partial int BeginRead(nint db);
    [LibraryImport("pumadb_pager_bench", EntryPoint = "pumadb_pager_end_read")] internal static partial int EndRead(nint db);
    [LibraryImport("pumadb_pager_bench", EntryPoint = "pumadb_pager_checkpoint")] internal static partial int Checkpoint(nint db);
    [LibraryImport("pumadb_pager_bench", EntryPoint = "pumadb_pager_close")] internal static partial int Close(nint db);
}
