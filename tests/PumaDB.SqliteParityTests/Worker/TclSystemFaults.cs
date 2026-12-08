using System.Runtime.InteropServices;
using System.Text.Json;
using PumaDB.Api;
using PumaDB.Platform;

namespace PumaDB.SqliteParity;

internal sealed partial class TclWorker
{
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void SystemReset(int mask);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void SystemPair(int first, int second);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void SystemStop();
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int SystemCount(int operation, int failed);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int SystemValue(int operation);
    private static SystemReset? _systemReset;
    private static SystemReset? _systemLockScope;
    private static SystemPair? _systemErrno, _systemArm;
    private static SystemStop? _systemStop;
    private static SystemCount? _systemCount;
    private static SystemValue? _systemError;

    internal static void InstallSystemFaultFixture()
    {
        if (!OperatingSystem.IsMacOS() && !OperatingSystem.IsLinux()) throw new PlatformNotSupportedException("Actual POSIX syscall imports are required.");
        nint library = NativeLibrary.Load(Path.Combine(AppContext.BaseDirectory,
            OperatingSystem.IsLinux() ? "libpumadb_system_faults.so" : "libpumadb_system_faults.dylib"));
        T Export<T>(string symbol) where T : Delegate => Marshal.GetDelegateForFunctionPointer<T>(NativeLibrary.GetExport(library, symbol));
        _systemReset = Export<SystemReset>("m19_system_reset");
        _systemLockScope = Export<SystemReset>("m19_system_lock_scope");
        _systemErrno = Export<SystemPair>("m19_system_errno");
        _systemArm = Export<SystemPair>("m19_system_arm");
        _systemStop = Export<SystemStop>("m19_system_stop");
        _systemCount = Export<SystemCount>("m19_system_count");
        _systemError = Export<SystemValue>("m19_system_errno_value");
        NativeLibrary.SetDllImportResolver(typeof(Database).Assembly,
            (name, _, _) => name is "pumadb_vfs" or "/usr/lib/libSystem.B.dylib" or "libc" ? library : 0);
        _systemReset(0);
    }

    private void SystemBoundaryProbe(JsonElement request)
    {
        if (_systemReset is null || _systemLockScope is null || _systemErrno is null ||
            _systemArm is null || _systemStop is null || _systemCount is null)
            throw new InvalidDataException("Missing isolated native syscall fixture");
        string action = request.GetProperty("action").GetString()!;
        if (action is not ("try" or "query" or "external" or "unlock" or "size" or "open"))
            throw new InvalidDataException("Unreviewed native boundary");
        int error = request.GetProperty("error").GetInt32();
        if (error is not (1 or 4 or 11 or 12 or 13 or 16 or 35 or 37 or 60 or 75 or 77 or 84 or 110))
            throw new InvalidDataException("Unreviewed native errno");
        long offset = request.GetProperty("offset").GetInt64();
        if (offset is not (120 or 0x40000000)) throw new InvalidDataException("Unreviewed lock range");
        int operation = action is "size" or "open" ? 2 : 4;
        _systemReset(1 << operation);
        _systemLockScope(1);
        using IVfsFile file = PlatformVfs.Default.Open(Path.Combine(_root, "system-boundary.dat"));
        if (action == "unlock" && !file.TryLock(offset, 1, true)) throw new InvalidDataException("Cannot prepare lock");
        _systemErrno(operation, error);
        _systemArm(1, request.GetProperty("persistent").GetBoolean() ? 1 : 0);
        int code = 0, nativeError = 0;
        try
        {
            switch (action)
            {
                case "try":
                    if (!file.TryLock(offset, 1, true)) { code = 5; nativeError = Marshal.GetLastPInvokeError(); }
                    break;
                case "query": _ = file.QueryLock(offset, 1); break;
                case "external": _ = file.QueryExternalLock(offset, 1); break;
                case "unlock": file.Unlock(offset, 1); break;
                case "size": _ = file.Length; break;
                case "open":
                    using (PlatformVfs.Default.Open(Path.Combine(_root, "system-boundary-open.dat"))) { }
                    break;
            }
        }
        catch (VfsException failure) { code = failure.ResultCode; nativeError = failure.NativeError; }
        finally { _systemStop(); }
        int visited = _systemCount(-1, 0), hits = _systemCount(-1, 1);
        file.Unlock(offset, 1);
        bool recovered = file.TryLock(offset, 1, true);
        file.Unlock(offset, 1);
        using (var reopen = PlatformVfs.Default.Open(Path.Combine(_root, "system-boundary-open.dat")))
            recovered &= reopen.Length == 0;
        Send(new { kind = "result", code = 0, observedCode = code, nativeError, visited, hits, recovered });
    }

    private void SystemFaultControl(JsonElement request)
    {
        if (_systemReset is null || _systemErrno is null || _systemArm is null || _systemStop is null || _systemCount is null)
            throw new InvalidDataException("System fault imports must be installed before opening a database");
        switch (request.GetProperty("method").GetString())
        {
            case "reset":
                int mask = request.GetProperty("mask").GetInt32();
                if (mask is < 0 or > 255) throw new InvalidDataException("Invalid syscall mask");
                _systemReset(mask);
                break;
            case "errno":
                int operation = request.GetProperty("operation").GetInt32(), error = request.GetProperty("error").GetInt32();
                if (operation is < 0 or > 7 || error is < 1 or > 1024) throw new InvalidDataException("Invalid syscall errno");
                // The frozen adapter serializes the original Darwin errno
                // labels. Inject the corresponding real host errno and report
                // that actual value; never simulate a Darwin ABI on Linux.
                if (OperatingSystem.IsLinux()) error = error switch
                {
                    35 => 11, 60 => 110, 77 => 37, 11 => 35, 84 => 75, _ => error
                };
                _systemErrno(operation, error);
                break;
            case "start":
                int position = request.GetProperty("position").GetInt32();
                if (position is < 1 or > 100000) throw new InvalidDataException("Invalid syscall position");
                _systemArm(position, request.GetProperty("persistent").GetBoolean() ? 1 : 0);
                break;
            case "stop": _systemStop(); break;
            default: throw new InvalidDataException("Unreviewed system fault control");
        }
        Send(new { kind = "result", code = 0, host = OperatingSystem.IsLinux() ? "Linux" : "Darwin",
            visited = _systemCount(-1, 0), hits = _systemCount(-1, 1),
            calls = Enumerable.Range(0, 8).Select(i => _systemCount(i, 0)).ToArray(),
            failures = Enumerable.Range(0, 8).Select(i => _systemCount(i, 1)).ToArray(),
            errors = Enumerable.Range(0, 8).Select(i => _systemError!(i)).ToArray() });
    }
}
