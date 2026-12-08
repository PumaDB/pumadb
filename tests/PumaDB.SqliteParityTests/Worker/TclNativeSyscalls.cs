using System.Runtime.InteropServices;
using System.Text.Json;
using PumaDB.Api;

namespace PumaDB.SqliteParity;

internal sealed partial class TclWorker
{
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void ArmOpen(int position);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int OpenCounter();
    private static ArmOpen? _armOpen;
    private static OpenCounter? _openVisited, _openHits;

    internal static void InstallNativeSyscallFixture()
    {
        if (!OperatingSystem.IsMacOS() && !OperatingSystem.IsLinux()) throw new PlatformNotSupportedException("The syscall fixture requires actual POSIX imports.");
        nint handle = NativeLibrary.Load(Path.Combine(AppContext.BaseDirectory,
            OperatingSystem.IsLinux() ? "libpumadb_syscall_fixture.so" : "libpumadb_syscall_fixture.dylib"));
        _armOpen = Marshal.GetDelegateForFunctionPointer<ArmOpen>(NativeLibrary.GetExport(handle, "m19_open_arm"));
        _openVisited = Marshal.GetDelegateForFunctionPointer<OpenCounter>(NativeLibrary.GetExport(handle, "m19_open_visited"));
        _openHits = Marshal.GetDelegateForFunctionPointer<OpenCounter>(NativeLibrary.GetExport(handle, "m19_open_hits"));
        NativeLibrary.SetDllImportResolver(typeof(Database).Assembly, (name, _, _) => name == "pumadb_vfs" ? handle : 0);
    }

    private void NativeSyscallControl(JsonElement request)
    {
        if (_armOpen is null || _openHits is null || _openVisited is null)
            throw new InvalidDataException("Native syscall fixture was not installed before opening a database");
        int hits = _openHits(), visited = _openVisited();
        int position = request.GetProperty("position").GetInt32();
        if (position < 0 || position > 200) throw new InvalidDataException("Invalid open fault position");
        _armOpen(position);
        Send(new { kind = "result", code = 0, hits, visited });
    }
}
