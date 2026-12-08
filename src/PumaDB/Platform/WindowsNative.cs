using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace PumaDB.Platform;

internal static unsafe partial class WindowsNative
{
    internal const uint ReadAccess = 0x80000000, WriteAccess = 0x40000000;
    internal const int LockViolation = 33, HandleEof = 38, UserMappedFile = 1224;
    [StructLayout(LayoutKind.Sequential)]
    internal struct Overlapped
    {
        internal nuint Internal, InternalHigh;
        internal uint Offset, OffsetHigh;
        internal nint Event;
        internal Overlapped(long offset) { this = default; Offset = (uint)offset; OffsetHigh = (uint)((ulong)offset >> 32); }
    }
    [StructLayout(LayoutKind.Sequential)]
    internal struct FileInfo
    {
        internal uint Attributes;
        internal uint CreationLow, CreationHigh, AccessLow, AccessHigh, WriteLow, WriteHigh;
        internal uint Volume, SizeHigh, SizeLow, Links, IndexHigh, IndexLow;
        internal (uint, uint, uint) Identity => (Volume, IndexHigh, IndexLow);
    }
    [StructLayout(LayoutKind.Sequential)]
    internal struct SystemInfo
    {
        internal uint Architecture, PageSize;
        internal nint MinimumAddress, MaximumAddress;
        internal nuint ProcessorMask;
        internal uint Processors, ProcessorType, AllocationGranularity;
        internal ushort ProcessorLevel, ProcessorRevision;
    }

    [LibraryImport("kernel32.dll", EntryPoint = "CreateFileW", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    internal static partial nint Open(string path, uint access, uint sharing, nint security, uint creation, uint flags, nint template);
    [LibraryImport("kernel32.dll", EntryPoint = "CloseHandle", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)] internal static partial bool Close(nint handle);
    [LibraryImport("kernel32.dll", EntryPoint = "GetFileInformationByHandle", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)] internal static partial bool GetInfo(nint handle, out FileInfo info);
    [LibraryImport("kernel32.dll", EntryPoint = "GetFileSizeEx", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)] internal static partial bool GetSize(SafeFileHandle handle, out long size);
    [LibraryImport("kernel32.dll", EntryPoint = "GetFinalPathNameByHandleW", SetLastError = true)]
    internal static partial uint GetPath(SafeFileHandle handle, char* path, uint length, uint flags);
    [LibraryImport("kernel32.dll", EntryPoint = "ReadFile", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)] internal static partial bool Read(SafeFileHandle handle, byte* bytes, uint count, out uint read, ref Overlapped offset);
    [LibraryImport("kernel32.dll", EntryPoint = "WriteFile", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)] internal static partial bool Write(SafeFileHandle handle, byte* bytes, uint count, out uint written, ref Overlapped offset);
    [LibraryImport("kernel32.dll", EntryPoint = "SetFileInformationByHandle", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)] internal static partial bool SetEnd(SafeFileHandle handle, int infoClass, ref long size, uint bufferSize);
    [LibraryImport("kernel32.dll", EntryPoint = "FlushFileBuffers", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)] internal static partial bool Flush(SafeFileHandle handle);
    [LibraryImport("kernel32.dll", EntryPoint = "DeleteFileW", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)] internal static partial bool Delete(string path);
    [LibraryImport("kernel32.dll", EntryPoint = "LockFileEx", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)] internal static partial bool Lock(SafeFileHandle handle, uint flags, uint reserved, uint lengthLow, uint lengthHigh, ref Overlapped offset);
    [LibraryImport("kernel32.dll", EntryPoint = "UnlockFileEx", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)] internal static partial bool Unlock(SafeFileHandle handle, uint reserved, uint lengthLow, uint lengthHigh, ref Overlapped offset);
    [LibraryImport("kernel32.dll", EntryPoint = "CreateFileMappingW", SetLastError = true)]
    internal static partial nint CreateMapping(SafeFileHandle handle, nint security, uint protection, uint sizeHigh, uint sizeLow, nint name);
    [LibraryImport("kernel32.dll", EntryPoint = "MapViewOfFile", SetLastError = true)]
    internal static partial nint Map(nint mapping, uint access, uint offsetHigh, uint offsetLow, nuint bytes);
    [LibraryImport("kernel32.dll", EntryPoint = "UnmapViewOfFile", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)] internal static partial bool Unmap(nint address);
    [LibraryImport("kernel32.dll", EntryPoint = "GetSystemInfo")]
    internal static partial void GetSystemInfo(out SystemInfo info);

    internal static VfsException Error(string operation, string path, int code, int? nativeError = null)
    {
        int error = nativeError ?? Marshal.GetLastPInvokeError();
        if (error is 39 or 112) code = 13; // ERROR_HANDLE_DISK_FULL / ERROR_DISK_FULL.
        return new(code, error, $"{operation} '{path}' failed (Windows error {error}).");
    }
}
