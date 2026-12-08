using System.Runtime.InteropServices;

namespace PumaDB.Platform;

internal sealed class LinuxFileHandle : SafeHandle
{
    internal LinuxFileHandle(int descriptor) : base(-1, true) => SetHandle(descriptor);
    // POSIX open may return descriptor zero when standard input was closed.
    public override bool IsInvalid => handle == -1;
    protected override bool ReleaseHandle() => LinuxNative.Close((int)handle) == 0;
}

internal static partial class LinuxNative
{
    private const string LibC = "libc";
    internal const int Eintr = 4;
    internal const int Eagain = 11;
    internal const int Eacces = 13;
    internal const int OpenReadWrite = 2;
    internal const int OpenCreate = 0x40;
    internal const int OpenCloseOnExec = 0x80000;
    internal const int OpenNoFollow = 0x20000;

    // Fixed bridge ABI; native stat/flock layouts differ between Linux architectures.
    internal const int QueryLockCommand = 0, SetLockCommand = 1;
    internal const short LockShared = 1, LockNone = 2, LockExclusive = 3;

    [StructLayout(LayoutKind.Sequential)]
    internal struct Stat
    {
        internal ulong Device;
        internal ulong Inode;
        internal long Size;
        internal uint Mode;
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
    [LibraryImport(LibC, EntryPoint = "close", SetLastError = true)]
    internal static partial int Close(int descriptor);
    [LibraryImport("pumadb_vfs", EntryPoint = "pumadb_fstat", SetLastError = true)]
    internal static partial int FileStat(LinuxFileHandle file, out Stat stat);
    [LibraryImport(LibC, EntryPoint = "fchmod", SetLastError = true)]
    internal static partial int SetMode(LinuxFileHandle file, uint mode);
    [LibraryImport("pumadb_vfs", EntryPoint = "pumadb_path_identity", SetLastError = true)]
    internal static unsafe partial int PathIdentity(byte* path, out ulong device, out ulong inode);
    [LibraryImport(LibC, EntryPoint = "pread", SetLastError = true)]
    internal static unsafe partial nint Read(LinuxFileHandle file, byte* buffer, nuint count, long offset);
    [LibraryImport(LibC, EntryPoint = "pwrite", SetLastError = true)]
    internal static unsafe partial nint Write(LinuxFileHandle file, byte* buffer, nuint count, long offset);
    [LibraryImport(LibC, EntryPoint = "pwritev", SetLastError = true)]
    internal static unsafe partial nint WriteVector(LinuxFileHandle file, IoVector* vectors, int count, long offset);
    [LibraryImport(LibC, EntryPoint = "ftruncate", SetLastError = true)]
    internal static partial int Truncate(LinuxFileHandle file, long length);
    [LibraryImport(LibC, EntryPoint = "fsync", SetLastError = true)]
    internal static partial int Sync(LinuxFileHandle file);
    [LibraryImport(LibC, EntryPoint = "fdatasync", SetLastError = true)]
    internal static partial int DataSync(LinuxFileHandle file);
    [LibraryImport("pumadb_vfs", EntryPoint = "pumadb_getpath", SetLastError = true)]
    internal static unsafe partial int GetPath(LinuxFileHandle file, byte* path, nuint capacity);
    [LibraryImport("pumadb_vfs", EntryPoint = "pumadb_realpath", StringMarshalling = StringMarshalling.Utf8, SetLastError = true)]
    internal static unsafe partial int RealPath(string path, byte* result, nuint capacity);
    [LibraryImport("pumadb_vfs", EntryPoint = "pumadb_fcntl_lock", SetLastError = true)]
    internal static partial int Lock(LinuxFileHandle file, int command, ref Flock value);
    [LibraryImport(LibC, EntryPoint = "unlink", StringMarshalling = StringMarshalling.Utf8, SetLastError = true)]
    internal static partial int Unlink(string path);
    [LibraryImport(LibC, EntryPoint = "access", StringMarshalling = StringMarshalling.Utf8, SetLastError = true)]
    internal static partial int Access(string path, int mode);
    [LibraryImport(LibC, EntryPoint = "mmap", SetLastError = true)]
    internal static partial nint Map(nint address, nuint length, int protection, int flags, LinuxFileHandle file, long offset);
    [LibraryImport(LibC, EntryPoint = "munmap", SetLastError = true)]
    internal static partial int Unmap(nint address, nuint length);

    internal static bool IsLockBusy(int error) => error is Eacces or Eagain or 110 or 16 or Eintr or 37;

    internal static VfsException StatError(string path)
    {
        int error = Marshal.GetLastPInvokeError();
        // A kernel metadata failure is SQLITE_IOERR_FSTAT even for ENOMEM.
        return new VfsException(10 | (7 << 8), error, $"fstat '{path}' failed (errno {error}).");
    }

    internal static VfsException LockError(string operation, string path, int ioCode, int? explicitError = null)
    {
        int error = explicitError ?? Marshal.GetLastPInvokeError();
        // os_unix.c:sqliteErrorFromPosixError, using Linux errno values.
        // A failed fcntl does not indicate an engine allocation failure.
        int result = IsLockBusy(error) ? 5 : error == 1 ? 3 : ioCode;
        return new VfsException(result, error, $"{operation} '{path}' failed (errno {error}).");
    }

    internal static VfsException Error(string operation, string path, int ioCode, int? explicitError = null)
    {
        int error = explicitError ?? Marshal.GetLastPInvokeError();
        int result = error switch
        {
            28 or 122 => 13, // SQLITE_FULL: ENOSPC / EDQUOT.
            12 => 7, // SQLITE_NOMEM.
            30 => 8, // SQLITE_READONLY: EROFS.
            _ => ioCode,
        };
        return new VfsException(result, error, $"{operation} '{path}' failed (errno {error}).");
    }
}
