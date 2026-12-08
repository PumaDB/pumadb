using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using PumaDB.Platform;

if (args.Length != 2) throw new ArgumentException("Expected output JSON and isolated native helper path.");
string helper = Path.GetFullPath(args[1]);
NativeLibrary.SetDllImportResolver(typeof(Native).Assembly,
    (name, _, _) => name == "m17_lock_probe" ? NativeLibrary.Load(helper) : 0);
const long pending = 0x40000000, first = pending + 2, size = 510;
const int operations = 20_000, warmups = 3, repeats = 7;
string directory = Path.Combine(OperatingSystem.IsMacOS() ? "/private/tmp" : Path.GetTempPath(), "pumadb-m17-lock-probe-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(directory);
var measurements = new List<object>();
try
{
    foreach (var (name, mode) in new (string, int)[]
    {
        ("empty_counter_control", -1), ("shared_lock_unlock", 3),
        ("already_held_shared_lock", 4), ("shared_owner_churn", 5),
        ("database_already_held_shared_lock", 7), ("database_shared_owner_churn", 8),
        ("database_shared_lock_unlock", 9)
    })
    {
        nint fixture = Native.Open(Path.Combine(directory, "native-" + name), out int rc); Check(rc);
        if (fixture == 0) throw new Exception("Native VFS fixture is null.");
        using var file = new CountedFile(new MacOsVfs().Open(Path.Combine(directory, "managed-" + name)));
        using var peer = new CountedFile(new MacOsVfs().Open(file.Inner.Path));
        int count = mode < 0 ? 0 : operations;
        int nativeMode = mode switch { -1 => 4, 7 => 4, 8 => 5, 9 => 3, _ => mode };
        var nativeSamples = new List<Sample>();
        var managedSamples = new List<Sample>();
        try
        {
            if (mode is 4 or 5 or 7 or 8)
            {
                Check(Native.Hold(fixture, 1));
                Acquire(file);
            }
            for (int repeat = -warmups; repeat < repeats; repeat++)
            {
                if ((repeat & 1) == 0) { MeasureNative(); MeasureManaged(); }
                else { MeasureManaged(); MeasureNative(); }
                void MeasureNative()
                {
                    long allocated = GC.GetAllocatedBytesForCurrentThread();
                    var before = KernelCounts();
                    long start = Stopwatch.GetTimestamp();
                    Check(Native.Run(fixture, nativeMode, (uint)count, out ulong checksum, out ulong locks, out ulong unlocks));
                    long ticks = Stopwatch.GetTimestamp() - start;
                    var after = KernelCounts();
                    if (checksum != (ulong)count || locks != (ulong)count || unlocks != (mode is 3 or 5 or 8 or 9 ? (ulong)count : 0))
                        throw new Exception("Native dispatch/checksum contract changed.");
                    if (repeat >= 0) nativeSamples.Add(new(ticks * 1000.0 / Stopwatch.Frequency,
                        unchecked(after.Unix - before.Unix), unchecked(after.Mach - before.Mach),
                        locks, unlocks, 0, GC.GetAllocatedBytesForCurrentThread() - allocated));
                }
                void MeasureManaged()
                {
                    file.Reset(); peer.Reset();
                    long allocated = GC.GetAllocatedBytesForCurrentThread();
                    var before = KernelCounts();
                    long start = Stopwatch.GetTimestamp();
                    for (int i = 0; i < count; i++)
                    {
                        switch (mode)
                        {
                            case 3: Acquire(file); file.Unlock(first, size); break;
                            case 4: Require(file.Lock(first, size, false)); break;
                            case 5: Acquire(peer); peer.Unlock(first, size); break;
                            case 7: Require(file.DatabaseShared()); break;
                            case 8: Require(peer.DatabaseShared()); peer.Unlock(first, size); break;
                            case 9: Require(file.DatabaseShared()); file.Unlock(first, size); break;
                        }
                    }
                    long ticks = Stopwatch.GetTimestamp() - start;
                    var after = KernelCounts();
                    ulong locks = file.Locks + peer.Locks, unlocks = file.Unlocks + peer.Unlocks;
                    ulong databaseLocks = file.DatabaseLocks + peer.DatabaseLocks;
                    if (repeat >= 0) managedSamples.Add(new(ticks * 1000.0 / Stopwatch.Frequency,
                        unchecked(after.Unix - before.Unix), unchecked(after.Mach - before.Mach),
                        locks, unlocks, databaseLocks, GC.GetAllocatedBytesForCurrentThread() - allocated));
                }
            }
            if (mode is 4 or 5 or 7 or 8)
            {
                Check(Native.Hold(fixture, 0));
                file.Unlock(first, size);
            }
            Require(peer.Lock(first, size, true));
            peer.Unlock(first, size);
            Check(Native.Verify(fixture, 0));
            measurements.Add(new { workload = name, operationsPerRepeat = count, native = nativeSamples, managed = managedSamples });
            Console.WriteLine(name + " native Unix: " + string.Join(",", nativeSamples.Select(s => s.UnixSyscalls)) +
                "; managed Unix: " + string.Join(",", managedSamples.Select(s => s.UnixSyscalls)));
        }
        finally { Check(Native.Close(fixture)); }
    }
}
finally { Directory.Delete(directory, true); }
File.WriteAllText(args[0], JsonSerializer.Serialize(new
{
    kind = "m17-lock-dispatch-and-kernel-counts",
    measuredAtUtc = DateTimeOffset.UtcNow,
    engineSha256 = Hash(typeof(PlatformVfs).Assembly.Location),
    harnessSha256 = Hash(typeof(Native).Assembly.Location),
    nativeHelperSha256 = Hash(helper),
    sqliteSourceId = Marshal.PtrToStringUTF8(Native.SourceId()),
    environment = new { os = RuntimeInformation.OSDescription, runtime = RuntimeInformation.FrameworkDescription,
        tieredCompilation = Environment.GetEnvironmentVariable("DOTNET_TieredCompilation") },
    method = new { warmups, repeats, operations, order = "alternating native/managed",
        timingIsAcceptance = false,
        kernel = "Darwin PROC_PIDTASKINFO process-wide Unix/Mach syscall counters. Includes observer boundary and any runtime/background activity. Empty-counter control is recorded; no subtraction, filtering or per-syscall identity is inferred.",
        dispatch = "Native xLock/xUnlock are counted by forwarding methods. Managed counts are observed caller dispatch through CountedFile; internal byte-range calls are not counted as additional public dispatch.",
        contracts = "Generic pending/shared-range acquisition differs from SQLite database xLock under an existing local shared owner. Same modes, operations, ownership and release endpoints as original VFS fixtures. Counts and diagnostic clocks do not replace clean frozen-family timings." },
    measurements
}, new JsonSerializerOptions { WriteIndented = true }) + "\n");

static string Hash(string path) => Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(path)));
static void Check(int code) { if (code != 0) throw new Exception("Native result " + code); }
static void Require(bool success) { if (!success) throw new Exception("Unexpected busy lock."); }
static (uint Unix, uint Mach) KernelCounts()
{
    Check(Native.Syscalls(Environment.ProcessId, out uint unixCalls, out uint machCalls));
    return (unixCalls, machCalls);
}
static void Acquire(CountedFile file)
{
    Require(file.Lock(pending, 1, false));
    try { Require(file.Lock(first, size, false)); }
    finally { file.Unlock(pending, 1); }
}
internal sealed record Sample(double ElapsedMs, uint UnixSyscalls, uint MachSyscalls,
    ulong LockCalls, ulong UnlockCalls, ulong DatabaseLockCalls, long AllocatedBytes);
internal sealed class CountedFile(IVfsFile inner) : IDisposable
{
    internal IVfsFile Inner => inner;
    internal ulong Locks, Unlocks, DatabaseLocks;
    internal void Reset() { Locks = Unlocks = DatabaseLocks = 0; }
    internal bool Lock(long offset, long length, bool exclusive) { Locks++; return inner.TryLock(offset, length, exclusive); }
    internal bool DatabaseShared() { DatabaseLocks++; return inner.TryLockDatabaseShared(); }
    internal void Unlock(long offset, long length) { Unlocks++; inner.Unlock(offset, length); }
    public void Dispose() => inner.Dispose();
}
internal static partial class Native
{
    [LibraryImport("m17_lock_probe", EntryPoint = "pumadb_vfs_open", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial nint Open(string path, out int result);
    [LibraryImport("m17_lock_probe", EntryPoint = "pumadb_vfs_hold")]
    internal static partial int Hold(nint handle, int held);
    [LibraryImport("m17_lock_probe", EntryPoint = "m17_counted_run")]
    internal static partial int Run(nint handle, int mode, uint count, out ulong checksum, out ulong locks, out ulong unlocks);
    [LibraryImport("m17_lock_probe", EntryPoint = "pumadb_vfs_verify")]
    internal static partial int Verify(nint handle, int written);
    [LibraryImport("m17_lock_probe", EntryPoint = "pumadb_vfs_close")]
    internal static partial int Close(nint handle);
    [LibraryImport("m17_lock_probe", EntryPoint = "m17_kernel_syscalls")]
    internal static partial int Syscalls(int pid, out uint unixCalls, out uint machCalls);
    [LibraryImport("m17_lock_probe", EntryPoint = "sqlite3_sourceid")]
    internal static partial nint SourceId();
}
