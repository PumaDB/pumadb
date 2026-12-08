using System.Buffers;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Microsoft.Win32.SafeHandles;

namespace PumaDB.Platform;

/// <summary>Win32 positional I/O, byte-range locks and shared mappings; see SQLite os_win.c.</summary>
public sealed class WindowsVfs : IVfs
{
    private static readonly object RegistryGate = new();
    private static readonly Dictionary<(uint, uint, uint), FileEntry> Registry = [];
    public WindowsVfs()
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("WindowsVfs requires Windows.");
    }
    public VfsCapabilities Capabilities => VfsCapabilities.SharedMemory | VfsCapabilities.MemoryMapping | VfsCapabilities.FullSync | VfsCapabilities.ProcessLocks;
    public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;
    public void FillRandom(Span<byte> destination) => RandomNumberGenerator.Fill(destination);

    internal static string NativePath(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        if (path.Contains('\0')) throw new ArgumentException("Paths cannot contain NUL.", nameof(path));
        // winFullPathname removes the URI root before drive/device paths.
        if (path[0] == '/' && (path.AsSpan(1).StartsWith(@"\\?\") ||
            path.Length >= 3 && char.IsAsciiLetter(path[1]) && path[2] == ':')) path = path[1..];
        // GetFullPath preserves device paths verbatim; Win32 requires backslashes.
        string full = System.IO.Path.TrimEndingDirectorySeparator(System.IO.Path.GetFullPath(path.Replace('/', '\\')));
        if (full.StartsWith(@"\\?\", StringComparison.Ordinal)) return full;
        return full.StartsWith(@"\\", StringComparison.Ordinal) ? @"\\?\UNC\" + full[2..] : @"\\?\" + full;
    }

    // SQLite os_win.c likewise ignores SQLITE_OPEN_NOFOLLOW.
    public IVfsFile OpenNoFollow(string path, bool readOnly = false, bool create = true)
        => Open(path, readOnly, create);

    public IVfsFile Open(string path, bool readOnly = false, bool create = true)
    {
        string nativePath = NativePath(path);
        // SQLite's Windows VFS shares reads/writes, but prohibits replacement or
        // deletion while a database/WAL handle is open. Handles are not inherited.
        lock (RegistryGate)
        {
            nint raw = WindowsNative.Open(nativePath, WindowsNative.ReadAccess | (readOnly ? 0 : WindowsNative.WriteAccess),
                3, 0, create && !readOnly ? 4u : 3u, 0x80, 0);
            if (raw == -1) throw WindowsNative.Error("CreateFile", path, 14);
            var handle = new SafeFileHandle(raw, true);
            try
            {
                if (!WindowsNative.GetInfo(raw, out var info)) throw WindowsNative.Error("GetFileInformationByHandle", path, 10 | (7 << 8));
                if ((info.Attributes & 0x10) != 0) throw new VfsException(14, 5, "Cannot open a directory as a database.");
                if (!Registry.TryGetValue(info.Identity, out FileEntry? entry))
                    Registry.Add(info.Identity, entry = new(info.Identity, CanonicalPath(handle, path)));
                entry.OpenCount++;
                return new WindowsFile(handle, entry, readOnly);
            }
            catch { handle.Dispose(); throw; }
        }
    }

    public bool Exists(string path) => System.IO.Path.Exists(NativePath(path));
    public void Delete(string path)
    {
        if (WindowsNative.Delete(NativePath(path))) return;
        int error = Marshal.GetLastPInvokeError();
        if (error is not (2 or 3)) throw WindowsNative.Error("DeleteFile", path, 10 | (10 << 8), error);
    }
    public void SyncDirectory(string path)
    {
        _ = NativePath(path);
        // os_win.c has no directory-fsync operation. FlushFileBuffers on the
        // database/WAL is the supported Windows durability primitive in both modes.
    }

    private static unsafe string CanonicalPath(SafeFileHandle handle, string fallback)
    {
        Span<char> buffer = stackalloc char[512];
        uint count;
        fixed (char* data = buffer) count = WindowsNative.GetPath(handle, data, (uint)buffer.Length, 0);
        if (count >= buffer.Length)
        {
            buffer = new char[checked((int)count + 1)];
            fixed (char* data = buffer) count = WindowsNative.GetPath(handle, data, (uint)buffer.Length, 0);
        }
        if (count == 0 || count >= buffer.Length) return System.IO.Path.GetFullPath(fallback);
        string path = new(buffer[..(int)count]);
        return path.StartsWith(@"\\?\UNC\", StringComparison.OrdinalIgnoreCase) ? @"\\" + path[8..]
            : path.StartsWith(@"\\?\", StringComparison.Ordinal) ? path[4..] : path;
    }

    private sealed class FileEntry((uint, uint, uint) identity, string path)
    {
        internal readonly (uint, uint, uint) Identity = identity;
        internal readonly string Path = path, NativePath = WindowsVfs.NativePath(path);
        internal readonly object Gate = new();
        internal readonly List<FileLock> Locks = [];
        internal int OpenCount;
    }

    private sealed class WindowsFile(SafeFileHandle handle, FileEntry entry, bool readOnly) : IVfsFile
    {
        private bool _disposed, _poisoned;
        public string Path => entry.Path;
        public bool PowerSafeOverwrite => true;
        public bool HasMoved
        {
            get
            {
                ThrowIfDisposed();
                // Metadata-only open does not disturb Windows handle-owned locks.
                // Use a raw temporary handle to avoid allocating a SafeHandle here.
                nint probe = WindowsNative.Open(entry.NativePath, 0, 3, 0, 3, 0x80, 0);
                if (probe == -1)
                {
                    int error = Marshal.GetLastPInvokeError();
                    if (error is 2 or 3) return true;
                    throw WindowsNative.Error("open identity", Path, 10 | (7 << 8), error);
                }
                try
                {
                    if (!WindowsNative.GetInfo(probe, out var info)) throw WindowsNative.Error("get identity", Path, 10 | (7 << 8));
                    return info.Identity != entry.Identity;
                }
                finally { WindowsNative.Close(probe); }
            }
        }
        public long Length
        {
            get
            {
                ThrowIfDisposed();
                if (!WindowsNative.GetSize(handle, out long size)) throw WindowsNative.Error("GetFileSizeEx", Path, 10 | (7 << 8));
                return size;
            }
        }
        public unsafe int Read(long offset, Span<byte> destination)
        {
            ThrowIfDisposed(); ValidateOffset(offset, destination.Length);
            int total = 0;
            fixed (byte* data = destination)
            {
                while (total < destination.Length)
                {
                    var position = new WindowsNative.Overlapped(offset + total);
                    if (!WindowsNative.Read(handle, data + total, (uint)(destination.Length - total), out uint count, ref position))
                    {
                        int error = Marshal.GetLastPInvokeError();
                        if (error == WindowsNative.HandleEof) break;
                        throw WindowsNative.Error("ReadFile", Path, 10 | (1 << 8), error);
                    }
                    if (count == 0) break;
                    total += checked((int)count);
                }
            }
            destination[total..].Clear();
            return total;
        }
        public unsafe void Write(long offset, ReadOnlySpan<byte> source)
        {
            EnsureWritable(); ValidateOffset(offset, source.Length);
            int total = 0;
            fixed (byte* data = source)
            {
                while (total < source.Length)
                {
                    var position = new WindowsNative.Overlapped(offset + total);
                    if (!WindowsNative.Write(handle, data + total, (uint)(source.Length - total), out uint count, ref position))
                        throw WindowsNative.Error("WriteFile", Path, 10 | (3 << 8));
                    if (count == 0) throw new VfsException(13, 0, "WriteFile made no progress.");
                    total += checked((int)count);
                }
            }
        }
        public void WriteGathered(long offset, ReadOnlySpan<byte> first, ReadOnlySpan<byte> second)
        {
            EnsureWritable(); ValidateOffset(offset, (long)first.Length + second.Length);
            if (first.IsEmpty) { Write(offset, second); return; }
            if (second.IsEmpty) { Write(offset, first); return; }
            // WriteFileGather requires unbuffered page-aligned I/O. Combine the
            // small WAL header/page pair instead; one buffered write, no heap
            // allocation for ordinary 4 KiB pages, bounded stack for larger ones.
            int size = checked(first.Length + second.Length);
            byte[]? rented = null;
            Span<byte> buffer = size <= 8192 ? stackalloc byte[size] : (rented = ArrayPool<byte>.Shared.Rent(size)).AsSpan(0, size);
            try { first.CopyTo(buffer); second.CopyTo(buffer[first.Length..]); Write(offset, buffer); }
            finally { if (rented is not null) ArrayPool<byte>.Shared.Return(rented); }
        }
        public void Truncate(long length)
        {
            EnsureWritable(); ArgumentOutOfRangeException.ThrowIfNegative(length);
            if (!WindowsNative.SetEnd(handle, 6, ref length, sizeof(long)))
                throw WindowsNative.Error("SetEndOfFile", Path, 10 | (6 << 8));
        }
        public void ResetSharedMemory()
        {
            try { Truncate(0); }
            catch (VfsException error) when (error.NativeError == WindowsNative.UserMappedFile)
            {
                // winLockSharedMemory/winZeroSharedMemory: a crashed process's
                // section can outlive its DMS lock. Invalidating the first header
                // makes the normal WAL recovery path rebuild the shared index.
                Write(0, [0, 0, 0, 0, 0, 0, 0, 0]);
            }
        }
        public void Sync(bool fullSync = false)
        {
            ThrowIfDisposed();
            // winSync uses FlushFileBuffers for both SQLite NORMAL and FULL.
            if (!WindowsNative.Flush(handle)) throw WindowsNative.Error("FlushFileBuffers", Path, 10 | (4 << 8));
        }

        public bool TryLock(long offset, long length, bool exclusive)
        {
            long end = FileLocks.End(offset, length);
            lock (entry.Gate)
            {
                ThrowIfDisposed();
                if (FileLocks.Conflicts(entry.Locks, this, offset, end, exclusive)) return false;
                foreach (var item in entry.Locks)
                    if (ReferenceEquals(item.Owner, this) && item.Start <= offset && end <= item.End && item.Exclusive == exclusive) return true;
                try { return ReplaceLocks(offset, end, exclusive); }
                catch (VfsException) { Poison(); throw; }
            }
        }
        public bool TryLockDatabaseShared()
        {
            lock (entry.Gate)
            {
                ThrowIfDisposed();
                foreach (var item in entry.Locks)
                    if (ReferenceEquals(item.Owner, this) && item.Start <= FileLocks.SharedFirst && item.End >= FileLocks.SharedFirst + FileLocks.SharedSize) return true;
                // Unlike unixLock, separate Windows database handles acquire
                // their own kernel SHARED range and observe the pending byte.
                if (!TryLock(FileLocks.PendingByte, 1, false)) return false;
                try { return TryLock(FileLocks.SharedFirst, FileLocks.SharedSize, false); }
                finally { Unlock(FileLocks.PendingByte, 1); }
            }
        }
        public void Unlock(long offset, long length)
        {
            long end = FileLocks.End(offset, length);
            lock (entry.Gate)
            {
                ThrowIfDisposed();
                try { ReplaceLocks(offset, end, null); }
                catch (VfsException) { Poison(); throw; }
            }
        }

        private bool ReplaceLocks(long start, long end, bool? exclusive)
        {
            // UnlockFileEx requires the exact original interval; unlike fcntl,
            // it cannot split a range. Keep exact kernel ranges in this table.
            int overlaps = 0, exactIndex = -1;
            for (int i = 0; i < entry.Locks.Count; i++)
            {
                var item = entry.Locks[i];
                if (!ReferenceEquals(item.Owner, this) || item.Start >= end || start >= item.End) continue;
                overlaps++;
                if (item.Start == start && item.End == end) exactIndex = i;
            }
            if (!exclusive.HasValue && exactIndex >= 0 && overlaps == 1)
            {
                NativeUnlock(start, end); entry.Locks.RemoveAt(exactIndex); return true;
            }
            if (overlaps == 0)
            {
                if (!exclusive.HasValue) return true;
                if (!NativeLock(start, end, exclusive.Value)) return false;
                entry.Locks.Add(new(this, start, end, exclusive.Value)); return true;
            }
            var old = entry.Locks.Where(item => ReferenceEquals(item.Owner, this) && item.Start < end && start < item.End).ToArray();
            var next = new List<FileLock>(old.Length * 2 + 1);
            foreach (var item in old)
            {
                if (item.Start < start) next.Add(item with { End = start });
                if (item.End > end) next.Add(item with { Start = end });
            }
            if (exclusive.HasValue) next.Add(new(this, start, end, exclusive.Value));

            if (next.All(item => !item.Exclusive))
            {
                // A shared lock can overlap this handle's exclusive lock.
                // Acquire every retained/shared portion before releasing the
                // old intervals: splitting/downgrading never drops protection.
                int acquired = 0;
                try
                {
                    foreach (var item in next)
                    {
                        if (!NativeLock(item.Start, item.End, false)) return false;
                        acquired++;
                    }
                }
                finally
                {
                    if (acquired != next.Count)
                        for (int i = 0; i < acquired; i++) NativeUnlock(next[i].Start, next[i].End);
                }
                foreach (var item in old) NativeUnlock(item.Start, item.End);
            }
            else
            {
                // Windows cannot atomically promote or repartition exclusive
                // ranges. Like winLock, release then try, and restore the old
                // locks on contention. If restoration loses a race, invalidate
                // this handle and throw instead of claiming stale ownership.
                foreach (var item in old) NativeUnlock(item.Start, item.End);
                int acquired = 0;
                bool success = false;
                try
                {
                    foreach (var item in next)
                    {
                        if (!NativeLock(item.Start, item.End, item.Exclusive)) return false;
                        acquired++;
                    }
                    success = true;
                }
                finally
                {
                    if (!success)
                    {
                        for (int i = 0; i < acquired; i++) NativeUnlock(next[i].Start, next[i].End);
                        foreach (var item in old)
                            if (!NativeLock(item.Start, item.End, item.Exclusive))
                            {
                                // CloseHandle releases any restored ranges too.
                                throw new VfsException(10 | (15 << 8), WindowsNative.LockViolation, "Windows lock conversion lost ownership; reopen the file.");
                            }
                    }
                }
            }
            foreach (var item in old) entry.Locks.Remove(item);
            entry.Locks.AddRange(next);
            return true;
        }

        public VfsLockKind QueryLock(long offset, long length)
        {
            long end = FileLocks.End(offset, length);
            lock (entry.Gate)
            {
                ThrowIfDisposed();
                VfsLockKind known = VfsLockKind.None;
                foreach (var item in entry.Locks)
                {
                    if (ReferenceEquals(item.Owner, this) || item.Start >= end || offset >= item.End) continue;
                    if (item.Exclusive) return VfsLockKind.Exclusive;
                    known = VfsLockKind.Shared;
                }
                // There is no F_GETLK on Windows. Probe only uncovered ranges;
                // probing our own shared lock would mistake it for a peer.
                // As with SQLite's winCheckReservedLock, this is advisory; all
                // synchronization depends on TryLock, never on this observation.
                long cursor = offset;
                foreach (var own in entry.Locks.Where(item => ReferenceEquals(item.Owner, this) && item.Start < end && offset < item.End).OrderBy(item => item.Start))
                {
                    if (cursor < own.Start) known = Max(known, Probe(cursor, Math.Min(end, own.Start)));
                    cursor = Math.Max(cursor, own.End);
                }
                return cursor < end ? Max(known, Probe(cursor, end)) : known;
            }
        }
        private static VfsLockKind Max(VfsLockKind a, VfsLockKind b) => a > b ? a : b;
        private VfsLockKind Probe(long start, long end)
        {
            try
            {
                if (NativeLock(start, end, true)) { NativeUnlock(start, end); return VfsLockKind.None; }
                if (NativeLock(start, end, false)) { NativeUnlock(start, end); return VfsLockKind.Shared; }
                return VfsLockKind.Exclusive;
            }
            catch (VfsException) { Poison(); throw; }
        }
        private bool NativeLock(long start, long end, bool exclusive)
        {
            long length = end - start;
            var position = new WindowsNative.Overlapped(start);
            if (WindowsNative.Lock(handle, exclusive ? 3u : 1u, 0, (uint)length, (uint)((ulong)length >> 32), ref position)) return true;
            int error = Marshal.GetLastPInvokeError();
            if (error == WindowsNative.LockViolation) return false;
            throw WindowsNative.Error("LockFileEx", Path, 10 | (15 << 8), error);
        }
        private void NativeUnlock(long start, long end)
        {
            long length = end - start;
            var position = new WindowsNative.Overlapped(start);
            if (!WindowsNative.Unlock(handle, 0, (uint)length, (uint)((ulong)length >> 32), ref position))
                throw WindowsNative.Error("UnlockFileEx", Path, 10 | (8 << 8));
        }

        public IVfsMapping Map(long offset, int length, bool writable)
        {
            ThrowIfDisposed(); ValidateOffset(offset, length); ArgumentOutOfRangeException.ThrowIfNegativeOrZero(length);
            if (writable) EnsureWritable();
            long end = checked(offset + length);
            if (end > Length)
            {
                if (!writable) throw new VfsException(10 | (1 << 8), 0, "Read-only mapping extends past the file.");
                Truncate(end);
            }
            WindowsNative.GetSystemInfo(out var system);
            long aligned = offset - offset % system.AllocationGranularity;
            int adjustment = checked((int)(offset - aligned));
            nint mapping = WindowsNative.CreateMapping(handle, 0, writable ? 4u : 2u, (uint)((ulong)end >> 32), (uint)end, 0);
            if (mapping == 0) throw WindowsNative.Error("CreateFileMapping", Path, 10 | (21 << 8));
            try
            {
                nint address = WindowsNative.Map(mapping, writable ? 2u : 4u, (uint)((ulong)aligned >> 32), (uint)aligned, checked((nuint)length + (nuint)adjustment));
                if (address == 0) throw WindowsNative.Error("MapViewOfFile", Path, 10 | (21 << 8));
                return new WindowsMapping(address, adjustment, length);
            }
            finally { WindowsNative.Close(mapping); } // The view owns a section reference.
        }
        public void Dispose()
        {
            lock (RegistryGate)
            lock (entry.Gate)
            {
                if (_disposed) return;
                _disposed = true;
                entry.Locks.RemoveAll(item => ReferenceEquals(item.Owner, this));
                // Windows locks are handle-owned; closing a sibling cannot drop them.
                handle.Dispose();
                if (--entry.OpenCount == 0) Registry.Remove(entry.Identity);
            }
        }
        private static void ValidateOffset(long offset, long length)
        { ArgumentOutOfRangeException.ThrowIfNegative(offset); _ = checked(offset + length); }
        private void Poison()
        {
            _poisoned = true;
            handle.Dispose();
            entry.Locks.RemoveAll(item => ReferenceEquals(item.Owner, this));
        }
        private void ThrowIfDisposed() => ObjectDisposedException.ThrowIf(_disposed || _poisoned, this);
        private void EnsureWritable()
        { ThrowIfDisposed(); if (readOnly) throw new VfsException(8, 0, $"'{Path}' was opened read-only."); }
    }

    private sealed unsafe class WindowsMapping(nint address, int adjustment, int length) : IVfsMapping
    {
        private nint _address = address;
        public Span<byte> Bytes
        {
            get { ObjectDisposedException.ThrowIf(_address == 0, this); return new Span<byte>((byte*)_address + adjustment, length); }
        }
        public void Barrier() { ObjectDisposedException.ThrowIf(_address == 0, this); Thread.MemoryBarrier(); }
        public void Dispose()
        {
            nint address = Interlocked.Exchange(ref _address, 0);
            if (address != 0) WindowsNative.Unmap(address);
            GC.SuppressFinalize(this);
        }
        ~WindowsMapping() => Dispose();
    }
}
