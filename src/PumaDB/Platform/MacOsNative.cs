using System.Runtime.InteropServices;

namespace PumaDB.Platform;

internal sealed class MacFileHandle : SafeHandle
{
    internal MacFileHandle(int descriptor) : base(-1, true) => SetHandle(descriptor);
    // POSIX open may return descriptor zero when standard input was closed.
    public override bool IsInvalid => handle == -1;
    protected override bool ReleaseHandle() => MacOsNative.Close((int)handle) == 0;
}

internal static partial class MacOsNative
{
    private const string LibSystem = "/usr/lib/libSystem.B.dylib";
    internal const int Eintr = 4;
    internal const int Eagain = 35;
    internal const int Eacces = 13;
    internal const int OpenReadWrite = 2;
    internal const int OpenCreate = 0x200;
    internal const int OpenCloseOnExec = 0x1000000;
    internal const int OpenNoFollowAny = 0x20000000;

    [StructLayout(LayoutKind.Explicit, Size = 144)]
    internal struct Stat
    {
        [FieldOffset(0)] internal int Device;
        [FieldOffset(4)] internal ushort Mode;
        [FieldOffset(8)] internal ulong Inode;
        [FieldOffset(96)] internal long Size;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct Flock
    {
        internal long Start;
        internal long Length;
        internal int ProcessId;
        internal short Type;
        internal short Whence;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal unsafe struct IoVector
    {
        internal byte* Base;
        internal nuint Length;
    }

    [LibraryImport("pumadb_vfs", EntryPoint = "pumadb_open", StringMarshalling = StringMarshalling.Utf8, SetLastError = true)]
    internal static partial int Open(string path, int flags, int mode);
    [LibraryImport(LibSystem, EntryPoint = "close", SetLastError = true)]
    internal static partial int Close(int descriptor);
    [LibraryImport(LibSystem, EntryPoint = "fstat", SetLastError = true)]
    internal static partial int FileStat(MacFileHandle file, out Stat stat);
    [LibraryImport(LibSystem, EntryPoint = "fchmod", SetLastError = true)]
    internal static partial int SetMode(MacFileHandle file, ushort mode);
    [LibraryImport("pumadb_vfs", EntryPoint = "pumadb_path_identity", SetLastError = true)]
    internal static unsafe partial int PathIdentity(byte* path, out int device, out ulong inode);
    [LibraryImport(LibSystem, EntryPoint = "pread", SetLastError = true)]
    internal static unsafe partial nint Read(MacFileHandle file, byte* buffer, nuint count, long offset);
    [LibraryImport(LibSystem, EntryPoint = "pwrite", SetLastError = true)]
    internal static unsafe partial nint Write(MacFileHandle file, byte* buffer, nuint count, long offset);
    [LibraryImport(LibSystem, EntryPoint = "pwritev", SetLastError = true)]
    internal static unsafe partial nint WriteVector(MacFileHandle file, IoVector* vectors, int count, long offset);
    [LibraryImport(LibSystem, EntryPoint = "ftruncate", SetLastError = true)]
    internal static partial int Truncate(MacFileHandle file, long length);
    [LibraryImport(LibSystem, EntryPoint = "fsync", SetLastError = true)]
    internal static partial int Sync(MacFileHandle file);
    [LibraryImport("pumadb_vfs", EntryPoint = "pumadb_fullfsync", SetLastError = true)]
    internal static partial int FullSync(MacFileHandle file);
    [LibraryImport("pumadb_vfs", EntryPoint = "pumadb_getpath", SetLastError = true)]
    internal static unsafe partial int GetPath(MacFileHandle file, byte* path);
    [LibraryImport("pumadb_vfs", EntryPoint = "pumadb_fcntl_lock", SetLastError = true)]
    internal static partial int Lock(MacFileHandle file, int command, ref Flock value);
    [LibraryImport(LibSystem, EntryPoint = "unlink", StringMarshalling = StringMarshalling.Utf8, SetLastError = true)]
    internal static partial int Unlink(string path);
    [LibraryImport(LibSystem, EntryPoint = "access", StringMarshalling = StringMarshalling.Utf8, SetLastError = true)]
    internal static partial int Access(string path, int mode);
    [LibraryImport(LibSystem, EntryPoint = "mmap", SetLastError = true)]
    internal static partial nint Map(nint address, nuint length, int protection, int flags, MacFileHandle file, long offset);
    [LibraryImport(LibSystem, EntryPoint = "munmap", SetLastError = true)]
    internal static partial int Unmap(nint address, nuint length);

    internal static bool IsLockBusy(int error) => error is Eacces or Eagain or 60 or 16 or Eintr or 77;

    internal static VfsException StatError(string path)
    {
        int error = Marshal.GetLastPInvokeError();
        // A kernel metadata failure is SQLITE_IOERR_FSTAT even for ENOMEM.
        return new VfsException(10 | (7 << 8), error, $"fstat '{path}' failed (errno {error}).");
    }

    internal static VfsException LockError(string operation, string path, int ioCode, int? explicitError = null)
    {
        int error = explicitError ?? Marshal.GetLastPInvokeError();
        // os_unix.c:sqliteErrorFromPosixError. ENOMEM from fcntl is a lock
        // I/O failure, not an allocation failure in the database engine.
        int result = IsLockBusy(error) ? 5 : error == 1 ? 3 : ioCode;
        return new VfsException(result, error, $"{operation} '{path}' failed (errno {error}).");
    }

    internal static VfsException Error(string operation, string path, int ioCode, int? explicitError = null)
    {
        int error = explicitError ?? Marshal.GetLastPInvokeError();
        int result = error switch
        {
            28 or 69 => 13, // SQLITE_FULL: ENOSPC / EDQUOT.
            12 => 7, // SQLITE_NOMEM.
            30 => 8, // SQLITE_READONLY: EROFS.
            _ => ioCode,
        };
        return new VfsException(result, error, $"{operation} '{path}' failed (errno {error}).");
    }
}
