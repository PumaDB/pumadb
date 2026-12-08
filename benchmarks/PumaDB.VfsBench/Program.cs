using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using PumaDB.Platform;

string root = Directory.GetCurrentDirectory();
while (!File.Exists(Path.Combine(root, "global.json"))) root = Directory.GetParent(root)?.FullName ?? throw new InvalidOperationException("Run inside the repository.");
string nativePath = Path.Combine(root, (OperatingSystem.IsWindows() ? "artifacts/native/vfs/pumadb_vfs_bench.dll" : OperatingSystem.IsLinux() ? "artifacts/native/vfs/libpumadb_vfs_bench.so" : "artifacts/native/vfs/libpumadb_vfs_bench.dylib"));
NativeLibrary.SetDllImportResolver(typeof(Native).Assembly, (name, _, _) => name == "pumadb_vfs_bench" ? NativeLibrary.Load(nativePath) : 0);
// Use Darwin's canonical /private/tmp path so both engines stat identical UTF-8 names.
string directory = Path.Combine(OperatingSystem.IsMacOS() ? "/private/tmp" : Path.GetTempPath(), "pumadb-vfs-" + Guid.NewGuid().ToString("N"), "canonical-path-" + new string('a', 120) + "-Δ-日本語-é");
Directory.CreateDirectory(directory);
const int repeats = 7, warmups = 3, pageSize = 4096, pages = 16;
const long pendingByte = 0x40000000, sharedFirst = pendingByte + 2, sharedSize = 510;
var reports = new List<object>();
string[] names = ["warm_pread_4096", "warm_pwrite_4096", "file_length", "shared_lock_unlock", "already_held_shared_lock", "shared_owner_churn", "canonical_path_has_moved",
    "database_already_held_shared_lock", "database_shared_owner_churn", "database_shared_lock_unlock"];
try
{
    for (int mode = 0; mode < names.Length; mode++)
    {
        // os_win.c does not implement SQLITE_FCNTL_HAS_MOVED; report this
        // control as unavailable instead of comparing an invented native path.
        if (OperatingSystem.IsWindows() && mode == 6) continue;
        Measure(mode, mode is 4 or 7 ? 2_000_000 : 20_000);
    }
    var result = new
    {
        schemaVersion = 2, kind = OperatingSystem.IsWindows() ? "paired-windows-vfs" : OperatingSystem.IsLinux() ? "paired-linux-vfs" : "paired-macos-vfs", measuredAtUtc = DateTimeOffset.UtcNow,
        sourceId = Marshal.PtrToStringUTF8(Native.SourceId()),
        managedAssemblySha256 = HashFile(typeof(PlatformVfs).Assembly.Location),
        nativeAssemblySha256 = HashFile(nativePath), nativeHelperSha256 = HashFile(Path.Combine(root, "tools/native/vfs-benchmark.c")),
        environment = new { os = RuntimeInformation.OSDescription, architecture = RuntimeInformation.ProcessArchitecture.ToString(), runtime = RuntimeInformation.FrameworkDescription,
            tieredCompilation = Environment.GetEnvironmentVariable("DOTNET_TieredCompilation") ?? "default", managedConfiguration = "Release", nativeMetadata = JsonSerializer.Deserialize<JsonElement>(File.ReadAllText(Path.Combine(root, "artifacts/native/vfs/metadata.json"))) },
        unavailable = OperatingSystem.IsWindows() ? new[] { "canonical_path_has_moved: SQLite win32 VFS has no SQLITE_FCNTL_HAS_MOVED" } : Array.Empty<string>(),
        fixture = new { pageSize, pages, threads = 1, pendingByte, sharedFirst, sharedSize, pathUtf8Bytes = System.Text.Encoding.UTF8.GetByteCount(directory), dataPattern = "byte(j*17 + page*31); writes replace all pages with page-zero pattern" },
        method = new { warmups, repeats, order = "alternating native/managed", cacheState = "warm OS page cache", slowdownFormula = "managed.elapsedMs / native.elapsedMs",
            timing = "One native batch call; managed IVfsFile dispatch per operation. Setup, open, complete file comparison, close and held-lock setup excluded. Read/write loop consumes one deterministic byte per page; full fixture contents checked outside timing.",
            lockBoundary = "Native xLock(SHARED)/xUnlock(NONE). Original generic controls explicitly lock pending-byte, lock shared range, unlock pending-byte; release unlocks shared range. Original already-held control uses TryLock(shared range). New database_* controls use production TryLockDatabaseShared, allowing inode-owner reuse as native unixLock does. Owner-churn keeps one handle shared-locked while a second repeatedly acquires/releases. Original controls and native helper are unchanged.",
            limitations = "VFS microbenchmarks, not SQL throughput or persistence latency. No fsync, WAL, cache misses, contention or concurrent native/managed access to the same inode. Generic range-lock controls retain the pending-byte protocol; database_* controls use the SQLite database lock operation. Path identity uses an unchanged long Unicode canonical path." },
        measurements = reports
    };
    string output = args.Length == 0 ? Path.Combine(root, "benchmarks/results/reanalysis-m2-vfs.json") : Path.GetFullPath(args[0]);
    Directory.CreateDirectory(Path.GetDirectoryName(output)!);
    File.WriteAllText(output, JsonSerializer.Serialize(result, new JsonSerializerOptions { WriteIndented = true }) + "\n");
    Console.WriteLine(output);
}
finally { Directory.Delete(directory, true); }

void Measure(int mode, int operations)
{
    string nativeFile = Path.Combine(directory, "native-" + mode), managedFile = Path.Combine(directory, "managed-" + mode);
    nint native = Native.Open(nativeFile, out int rc); Check(rc);
    if (native == 0) throw new InvalidOperationException("Native VFS open returned null.");
    var vfs = PlatformVfs.Default;
    using IVfsFile file = vfs.Open(managedFile);
    using IVfsFile peer = vfs.Open(managedFile);
    byte[] buffer = new byte[pageSize];
    file.Truncate(pageSize * pages);
    for (int page = 0; page < pages; page++) { FillPage(buffer, page); file.Write(page * pageSize, buffer); }
    FillPage(buffer, 0);
    var nativeMs = new List<double>(); var managedMs = new List<double>(); var allocations = new List<long>(); var collections = new List<int[]>();
    ulong expected = Expected(mode, operations);
    try
    {
        if (mode is 4 or 5 or 7 or 8) { Check(Native.Hold(native, 1)); Acquire(file); }
        for (int repeat = -warmups; repeat < repeats; repeat++)
        {
            double n = 0, m = 0; long allocated = 0; int[] gc = [];
            if ((repeat & 1) == 0) { RunNative(); RunManaged(); } else { RunManaged(); RunNative(); }
            if (repeat >= 0) { nativeMs.Add(n); managedMs.Add(m); allocations.Add(allocated); collections.Add(gc); }
            void RunNative()
            {
                long start = Stopwatch.GetTimestamp();
                int nativeMode = mode switch { 7 => 4, 8 => 5, 9 => 3, _ => mode };
                int result = Native.Run(native, nativeMode, (uint)operations, out ulong sum);
                long elapsed = Stopwatch.GetTimestamp() - start;
                Check(result); Validate(sum, expected); n = elapsed * 1000.0 / Stopwatch.Frequency;
            }
            void RunManaged()
            {
                int gen0 = GC.CollectionCount(0), gen1 = GC.CollectionCount(1), gen2 = GC.CollectionCount(2);
                long before = GC.GetAllocatedBytesForCurrentThread(), start = Stopwatch.GetTimestamp();
                ulong sum = Managed(file, peer, buffer, mode, operations);
                long elapsed = Stopwatch.GetTimestamp() - start;
                allocated = GC.GetAllocatedBytesForCurrentThread() - before;
                Validate(sum, expected); m = elapsed * 1000.0 / Stopwatch.Frequency;
                gc = [GC.CollectionCount(0) - gen0, GC.CollectionCount(1) - gen1, GC.CollectionCount(2) - gen2];
            }
        }
        if (mode is 4 or 5 or 7 or 8) { Check(Native.Hold(native, 0)); file.Unlock(sharedFirst, sharedSize); }
        Check(Native.Verify(native, mode == 1 ? 1 : 0));
        byte[] expectedPage = new byte[pageSize];
        for (int page = 0; page < pages; page++)
        {
            FillPage(expectedPage, mode == 1 ? 0 : page);
            if (file.Read(page * pageSize, buffer) != pageSize || !buffer.AsSpan().SequenceEqual(expectedPage)) throw new InvalidOperationException("Managed VFS full-file validation failed.");
        }
    }
    finally { Check(Native.Close(native)); }
    double nMedian = Median(nativeMs), mMedian = Median(managedMs);
    reports.Add(new { workload = names[mode], operationsPerRepeat = operations, checksum = expected,
        native = Summary(nativeMs), managed = new { elapsedMs = mMedian, samplesMs = managedMs, minimumMs = managedMs.Min(), maximumMs = managedMs.Max(), allocatedBytesPerRepeat = allocations, gcCollectionsPerRepeat = collections }, slowdown = mMedian / nMedian });
    Console.WriteLine($"{names[mode]}: {mMedian / nMedian:F3}x (native {nMedian:F4} ms; managed {mMedian:F4} ms); allocation {allocations[repeats / 2]} bytes");
}

[MethodImpl(MethodImplOptions.NoInlining)]
static ulong Managed(IVfsFile file, IVfsFile peer, byte[] buffer, int mode, int count)
{
    ulong sum = 0;
    for (int i = 0; i < count; i++)
    {
        switch (mode)
        {
            case 0:
                if (file.Read((i & 15) * pageSize, buffer) != pageSize) throw new InvalidOperationException("Short managed read.");
                sum += buffer[(i * 17) & 4095]; break;
            case 1: file.Write((i & 15) * pageSize, buffer); sum += buffer[(i * 17) & 4095]; break;
            case 2: sum += (ulong)file.Length; break;
            case 3: Acquire(file); file.Unlock(sharedFirst, sharedSize); sum++; break;
            case 4: if (!file.TryLock(sharedFirst, sharedSize, false)) throw new InvalidOperationException("Already-held lock busy."); sum++; break;
            case 5: Acquire(peer); peer.Unlock(sharedFirst, sharedSize); sum++; break;
            case 6: if (file.HasMoved) throw new InvalidOperationException("Unchanged managed file reported moved."); sum++; break;
            case 7: if (!file.TryLockDatabaseShared()) throw new InvalidOperationException("Already-held database lock busy."); sum++; break;
            case 8: if (!peer.TryLockDatabaseShared()) throw new InvalidOperationException("Peer database lock busy."); peer.Unlock(sharedFirst, sharedSize); sum++; break;
            case 9: if (!file.TryLockDatabaseShared()) throw new InvalidOperationException("Database lock busy."); file.Unlock(sharedFirst, sharedSize); sum++; break;
            default: throw new ArgumentOutOfRangeException(nameof(mode));
        }
    }
    return sum;
}

static void Acquire(IVfsFile file)
{
    if (!file.TryLock(pendingByte, 1, false)) throw new InvalidOperationException("Pending byte busy.");
    try { if (!file.TryLock(sharedFirst, sharedSize, false)) throw new InvalidOperationException("Shared range busy."); }
    finally { file.Unlock(pendingByte, 1); }
}
static ulong Expected(int mode, int count)
{
    if (mode == 2) return (ulong)count * pageSize * pages;
    if (mode >= 3) return (ulong)count;
    ulong sum = 0;
    for (int i = 0; i < count; i++) sum += (byte)(((i * 17) & 4095) * 17 + (mode == 0 ? (i & 15) * 31 : 0));
    return sum;
}
static void FillPage(Span<byte> bytes, int page) { for (int j = 0; j < bytes.Length; j++) bytes[j] = (byte)(j * 17 + page * 31); }
static void Check(int rc) { if (rc != 0) throw new InvalidOperationException("SQLite VFS result " + rc); }
static void Validate(ulong actual, ulong expected) { if (actual != expected) throw new InvalidOperationException($"VFS checksum {actual} != {expected}."); }
static double Median(List<double> values) => values.Order().ElementAt(values.Count / 2);
static object Summary(List<double> values) => new { elapsedMs = Median(values), samplesMs = values, minimumMs = values.Min(), maximumMs = values.Max() };
static string HashFile(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant();

internal static partial class Native
{
    [LibraryImport("pumadb_vfs_bench", EntryPoint = "pumadb_vfs_open", StringMarshalling = StringMarshalling.Utf8)] internal static partial nint Open(string path, out int result);
    [LibraryImport("pumadb_vfs_bench", EntryPoint = "pumadb_vfs_hold")] internal static partial int Hold(nint handle, int held);
    [LibraryImport("pumadb_vfs_bench", EntryPoint = "pumadb_vfs_run")] internal static partial int Run(nint handle, int mode, uint count, out ulong checksum);
    [LibraryImport("pumadb_vfs_bench", EntryPoint = "pumadb_vfs_verify")] internal static partial int Verify(nint handle, int written);
    [LibraryImport("pumadb_vfs_bench", EntryPoint = "pumadb_vfs_close")] internal static partial int Close(nint handle);
    [LibraryImport("pumadb_vfs_bench", EntryPoint = "sqlite3_sourceid")] internal static partial nint SourceId();
}
