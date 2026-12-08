using System.Runtime.InteropServices;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;

namespace PumaDB.Platform;

/// <summary>Linux VFS, following os_unix.c positional I/O and inode lock coordination.</summary>
public sealed class LinuxVfs : IVfs
{
    // POSIX locks belong to a process and closing ANY descriptor for an inode drops them.
    // Thus every managed VFS instance shares this registry; unused descriptors wait for the
    // final lock. Independent native SQLite connections inside this process are unsupported.
    private static readonly object RegistryGate = new();
    private static readonly Dictionary<(ulong Device, ulong Inode), InodeEntry> Registry = [];
    private static int _deferredHandleCount;

    public LinuxVfs()
    {
        if (!OperatingSystem.IsLinux()) throw new PlatformNotSupportedException("The current native VFS supports Linux only.");
    }

    public VfsCapabilities Capabilities => VfsCapabilities.SharedMemory | VfsCapabilities.MemoryMapping | VfsCapabilities.FullSync | VfsCapabilities.ProcessLocks | VfsCapabilities.ExternalLockQuery;
    public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;
    public void FillRandom(Span<byte> destination) => RandomNumberGenerator.Fill(destination);

    public IVfsFile Open(string path, bool readOnly = false, bool create = true)
        => OpenCore(path, readOnly, create, null);

    public IVfsFile OpenNoFollow(string path, bool readOnly = false, bool create = true)
        => OpenCore(path, readOnly, create, null, noFollow: true);

    public IVfsFile OpenRelated(string path, string databasePath, bool readOnly = false, bool create = true)
    {
        if (readOnly || !create) return Open(path, readOnly, create);
        if (!OperatingSystem.IsLinux()) throw new PlatformNotSupportedException();
        return OpenCore(path, readOnly, create, (int)File.GetUnixFileMode(databasePath) & 0x1ff);
    }

    private IVfsFile OpenCore(string path, bool readOnly, bool create, int? relatedMode, bool noFollow = false)
    {
        ValidatePath(path);
        // Preserve dot components until the no-follow open: normalizing a
        // symlink/.. first would hide the symbolic link from the OS check.
        string absolutePath = noFollow ? System.IO.Path.IsPathRooted(path) ? path
            : System.IO.Path.Combine(Environment.CurrentDirectory, path)
            : System.IO.Path.TrimEndingDirectorySeparator(System.IO.Path.GetFullPath(path));
        if (noFollow) UnixNoFollow.CheckComponents(absolutePath);
        lock (RegistryGate)
        {
            // os_unix.c findReusableFd matches the current inode and access
            // mode before opening another descriptor. Never close a redundant
            // fd while a peer owns POSIX locks: close would release those locks.
            if (!noFollow && _deferredHandleCount != 0 && TryReuse(absolutePath, readOnly) is { } reused)
                return reused;
            int flags = LinuxNative.OpenCloseOnExec | (readOnly ? 0 : LinuxNative.OpenReadWrite);
            if (create && !readOnly) flags |= LinuxNative.OpenCreate;
            if (noFollow) flags |= LinuxNative.OpenNoFollow;
            int fd;
            do { fd = LinuxNative.Open(absolutePath, flags, relatedMode ?? 0x180); }
            while (fd < 0 && Marshal.GetLastPInvokeError() == LinuxNative.Eintr);
            if (fd < 0) throw LinuxNative.Error("open", absolutePath,
                noFollow && Marshal.GetLastPInvokeError() == 40 ? 14 | (6 << 8) : 14);
            var handle = new LinuxFileHandle(fd);
            if (LinuxNative.FileStat(handle, out LinuxNative.Stat stat) != 0)
            {
                VfsException error = LinuxNative.StatError(absolutePath);
                handle.Dispose();
                throw error;
            }
            if ((stat.Mode & 0xf000) != 0x8000)
            {
                handle.Dispose();
                throw new VfsException(14, 0, $"'{absolutePath}' is not a regular file.");
            }
            // os_unix.c:robust_open preserves database access across recovery,
            // without changing the permissions of an existing nonempty sidecar.
            if (relatedMode is int mode && stat.Size == 0 && (stat.Mode & 0x1ff) != mode)
            {
                int result;
                do { result = LinuxNative.SetMode(handle, (uint)mode); }
                while (result != 0 && Marshal.GetLastPInvokeError() == LinuxNative.Eintr);
                if (result != 0)
                {
                    var error = LinuxNative.Error("fchmod", absolutePath, 14);
                    handle.Dispose();
                    throw error;
                }
            }
            var identity = (stat.Device, stat.Inode);
            if (!Registry.TryGetValue(identity, out InodeEntry? entry))
                Registry.Add(identity, entry = new InodeEntry(identity, CanonicalPath(handle, absolutePath)));
            entry.OpenCount++;
            return new LinuxFile(entry.CanonicalPath, handle, entry, readOnly);
        }
    }

    private static unsafe IVfsFile? TryReuse(string path, bool readOnly)
    {
        byte[] encoded = Encoding.UTF8.GetBytes(path + '\0');
        int result; ulong device; ulong inode;
        fixed (byte* pointer = encoded)
        {
            do { result = LinuxNative.PathIdentity(pointer, out device, out inode); }
            while (result != 0 && Marshal.GetLastPInvokeError() == LinuxNative.Eintr);
        }
        if (result != 0 || !Registry.TryGetValue((device, inode), out var entry)) return null;
        for (int i = entry.DeferredClose.Count - 1; i >= 0; i--)
        {
            var candidate = entry.DeferredClose[i];
            if (candidate.ReadOnly != readOnly) continue;
            entry.DeferredClose.RemoveAt(i);
            _deferredHandleCount--;
            entry.OpenCount++;
            return new LinuxFile(entry.CanonicalPath, candidate.Handle, entry, readOnly);
        }
        return null;
    }

    public bool Exists(string path)
    {
        ValidatePath(path);
        int result;
        do { result = LinuxNative.Access(path, 0); }
        while (result != 0 && Marshal.GetLastPInvokeError() == LinuxNative.Eintr);
        return result == 0;
    }

    public void Delete(string path)
    {
        ValidatePath(path);
        int result;
        do { result = LinuxNative.Unlink(path); } while (result != 0 && Marshal.GetLastPInvokeError() == LinuxNative.Eintr);
        if (result != 0 && Marshal.GetLastPInvokeError() != 2) throw LinuxNative.Error("unlink", path, 10 | (10 << 8));
    }

    public void SyncDirectory(string path)
    {
        ValidatePath(path);
        int fd;
        do { fd = LinuxNative.Open(path, LinuxNative.OpenCloseOnExec, 0); }
        while (fd < 0 && Marshal.GetLastPInvokeError() == LinuxNative.Eintr);
        if (fd < 0) throw LinuxNative.Error("open directory", path, 10 | (5 << 8));
        using var handle = new LinuxFileHandle(fd);
        int result;
        do { result = LinuxNative.Sync(handle); } while (result != 0 && Marshal.GetLastPInvokeError() == LinuxNative.Eintr);
        if (result != 0) throw LinuxNative.Error("directory fsync", path, 10 | (5 << 8));
    }

    private static void ValidatePath(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        if (path.Contains('\0')) throw new ArgumentException("Paths cannot contain NUL.", nameof(path));
    }

    private static unsafe string CanonicalPath(LinuxFileHandle handle, string fallback)
    {
        // /proc/self/fd resolves this descriptor without opening/closing another inode handle.
        Span<byte> path = stackalloc byte[4096];
        fixed (byte* pointer = path)
        {
            if (LinuxNative.GetPath(handle, pointer, (nuint)path.Length) != 0 &&
                LinuxNative.RealPath(fallback, pointer, (nuint)path.Length) != 0)
                throw LinuxNative.Error("resolve path", fallback, 14);
        }
        int terminator = path.IndexOf((byte)0);
        return terminator < 0 ? fallback : Encoding.UTF8.GetString(path[..terminator]);
    }

    private sealed class InodeEntry((ulong Device, ulong Inode) identity, string canonicalPath)
    {
        internal readonly (ulong Device, ulong Inode) Identity = identity;
        internal readonly string CanonicalPath = canonicalPath;
        // Like unixFile.zPath, retain the immutable native pathname once.
        // Identity must still be stat'ed on every request to detect replacement.
        internal readonly byte[] Utf8Path = EncodePath(canonicalPath);
        internal readonly List<FileLock> Locks = [];
        internal readonly List<(LinuxFileHandle Handle, bool ReadOnly)> DeferredClose = [];
        internal int OpenCount;

        private static byte[] EncodePath(string path)
        {
            byte[] result = new byte[checked(Encoding.UTF8.GetByteCount(path) + 1)];
            Encoding.UTF8.GetBytes(path, result);
            return result; // The final zero byte is the required C terminator.
        }
    }

    private sealed class LinuxFile(string path, LinuxFileHandle handle, InodeEntry entry, bool readOnly) : IVfsFile
    {
        private bool _disposed;
        private const byte RangeShared = 1, RangeExclusive = 2, RangeMixed = 3;
        // Zero means no complete-range proof. Mixed still proves at least a
        // shared lock, but cannot satisfy an exact generic lock-kind request.
        private volatile byte _databaseRangeKind;
        public string Path { get; } = path;
        public bool PowerSafeOverwrite => true;
        public unsafe bool HasMoved
        {
            get
            {
                ThrowIfDisposed();
                int result; ulong device, inode;
                fixed (byte* encodedPath = entry.Utf8Path)
                {
                    do { result = LinuxNative.PathIdentity(encodedPath, out device, out inode); }
                    while (result != 0 && Marshal.GetLastPInvokeError() == LinuxNative.Eintr);
                }
                if (result != 0)
                {
                    int error = Marshal.GetLastPInvokeError();
                    if (error is 2 or 20) return true; // ENOENT / ENOTDIR.
                    throw LinuxNative.Error("stat identity", Path, 10 | (7 << 8), error);
                }
                return device != entry.Identity.Device || inode != entry.Identity.Inode;
            }
        }
        public long Length
        {
            get
            {
                ThrowIfDisposed();
                if (LinuxNative.FileStat(handle, out LinuxNative.Stat stat) != 0) throw LinuxNative.StatError(Path);
                return stat.Size;
            }
        }

        public unsafe int Read(long offset, Span<byte> destination)
        {
            ThrowIfDisposed();
            ArgumentOutOfRangeException.ThrowIfNegative(offset);
            _ = checked(offset + destination.Length);
            int total = 0;
            fixed (byte* data = destination)
            {
                while (total < destination.Length)
                {
                    nint count = LinuxNative.Read(handle, data + total, (nuint)(destination.Length - total), offset + total);
                    if (count > 0) total += checked((int)count);
                    else if (count == 0) break;
                    else if (Marshal.GetLastPInvokeError() != LinuxNative.Eintr) throw LinuxNative.Error("pread", Path, 10 | (1 << 8));
                }
            }
            destination[total..].Clear();
            return total;
        }

        public unsafe void Write(long offset, ReadOnlySpan<byte> source)
        {
            EnsureWritable();
            ArgumentOutOfRangeException.ThrowIfNegative(offset);
            _ = checked(offset + source.Length);
            int total = 0;
            fixed (byte* data = source)
            {
                while (total < source.Length)
                {
                    nint count = LinuxNative.Write(handle, data + total, (nuint)(source.Length - total), offset + total);
                    if (count > 0) total += checked((int)count);
                    else if (count == 0) throw new VfsException(13, 0, $"pwrite '{Path}' made no progress.");
                    else if (Marshal.GetLastPInvokeError() != LinuxNative.Eintr) throw LinuxNative.Error("pwrite", Path, 10 | (3 << 8));
                }
            }
        }

        public unsafe void WriteGathered(long offset, ReadOnlySpan<byte> first, ReadOnlySpan<byte> second)
        {
            EnsureWritable();
            ArgumentOutOfRangeException.ThrowIfNegative(offset);
            _ = checked(offset + (long)first.Length + second.Length);
            if (first.IsEmpty && second.IsEmpty) return;
            fixed (byte* a = first, b = second)
            {
                LinuxNative.IoVector* vectors = stackalloc LinuxNative.IoVector[2];
                vectors[0] = new() { Base = a, Length = (nuint)first.Length };
                vectors[1] = new() { Base = b, Length = (nuint)second.Length };
                int remaining = 2;
                while (remaining != 0)
                {
                    // Empty leading/trailing inputs need no system call.
                    if (vectors[0].Length == 0) { vectors++; remaining--; continue; }
                    nint written = LinuxNative.WriteVector(handle, vectors, remaining, offset);
                    if (written > 0)
                    {
                        offset += written; nuint consumed = (nuint)written;
                        while (remaining != 0 && consumed >= vectors[0].Length)
                        { consumed -= vectors[0].Length; vectors++; remaining--; }
                        if (remaining != 0) { vectors[0].Base += consumed; vectors[0].Length -= consumed; }
                    }
                    else if (written == 0) throw new VfsException(13, 0, $"pwritev '{Path}' made no progress.");
                    else if (Marshal.GetLastPInvokeError() != LinuxNative.Eintr) throw LinuxNative.Error("pwritev", Path, 10 | (3 << 8));
                }
            }
        }

        public void Truncate(long length)
        {
            EnsureWritable();
            ArgumentOutOfRangeException.ThrowIfNegative(length);
            int result;
            do { result = LinuxNative.Truncate(handle, length); } while (result != 0 && Marshal.GetLastPInvokeError() == LinuxNative.Eintr);
            if (result != 0) throw LinuxNative.Error("ftruncate", Path, 10 | (6 << 8));
        }

        public void Sync(bool fullSync = false)
        {
            ThrowIfDisposed();
            int result;
            // os_unix.c full_fsync uses fdatasync for both request kinds on Linux.
            // WAL/NORMAL versus WAL/FULL determines the call schedule, not a weaker syscall.
            do { result = LinuxNative.DataSync(handle); }
            while (result != 0 && Marshal.GetLastPInvokeError() == LinuxNative.Eintr);
            if (result != 0) throw LinuxNative.Error("fdatasync", Path, 10 | (4 << 8));
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool TryLock(long offset, long length, bool exclusive)
        {
            // These exact constants already prove the range arguments valid.
            // A published range proof also proves that this handle was live:
            // Dispose clears it before closing or marking the handle disposed.
            // Concurrent unlock/disposal can linearize after this volatile read.
            if (offset == FileLocks.SharedFirst && length == FileLocks.SharedSize &&
                _databaseRangeKind == (exclusive ? RangeExclusive : RangeShared))
                return true;
            return LockRangeSlow(offset, length, exclusive);
        }

        private bool LockRangeSlow(long offset, long length, bool exclusive)
        {
            long end = FileLocks.End(offset, length);
            lock (RegistryGate)
            {
                ThrowIfDisposed();
                return TryLockCore(offset, end, exclusive);
            }
        }

        private bool TryLockCore(long offset, long end, bool exclusive)
        {
            bool ownHeld = false, sharedHeld = false;
            foreach (FileLock item in entry.Locks)
            {
                if (ReferenceEquals(item.Owner, this))
                {
                    // Exact type matters: generic range locking also downgrades.
                    ownHeld |= item.Start <= offset && end <= item.End && item.Exclusive == exclusive;
                }
                else if (item.Start < end && offset < item.End)
                {
                    if (item.Exclusive || exclusive) return false;
                    sharedHeld |= item.Start <= offset && end <= item.End;
                }
            }
            // Check conflicts and reusable process ownership in one traversal.
            if (ownHeld) return true;
            if (!sharedHeld && !SetNativeLock(offset, end - offset, exclusive ? LinuxNative.LockExclusive : LinuxNative.LockShared, allowBusy: true)) return false;
            FileLocks.Replace(entry.Locks, this, offset, end, exclusive);
            RememberDatabaseRange(offset, end, exclusive);
            return true;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private void RememberDatabaseRange(long start, long end, bool exclusive)
        {
            const long first = FileLocks.SharedFirst, last = first + FileLocks.SharedSize;
            if (start <= first && end >= last) _databaseRangeKind = exclusive ? RangeExclusive : RangeShared;
            else if (start < last && end > first && _databaseRangeKind != 0) _databaseRangeKind = RangeMixed;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool TryLockDatabaseShared()
        {
            // unixLock first checks the handle's existing lock without entering
            // the inode mutex. Volatile publication also permits concurrent calls
            // to linearize before a subsequent unlock/disposal.
            if (_databaseRangeKind != 0) return true;
            return LockDatabaseSharedSlow();
        }

        private bool LockDatabaseSharedSlow()
        {
            lock (RegistryGate)
            {
                ThrowIfDisposed();
                // A concurrent acquisition on this same handle may have won
                // between the optimistic read and taking the inode mutex.
                if (_databaseRangeKind != 0) return true;
                const long first = FileLocks.SharedFirst, end = first + FileLocks.SharedSize;
                bool covered = false, replace = false;
                foreach (FileLock item in entry.Locks)
                {
                    if (ReferenceEquals(item.Owner, this))
                    {
                        replace |= item.Start < end && first < item.End;
                        continue;
                    }
                    if (item.Exclusive && (item.Start < FileLocks.PendingByte + 1 && FileLocks.PendingByte < item.End ||
                        item.Start < end && first < item.End)) return false;
                    covered |= !item.Exclusive && item.Start <= first && end <= item.End;
                }
                if (covered)
                {
                    // A shared process lock already excludes external exclusive
                    // owners. Like unixLock's nShared path, no pending-byte syscall
                    // is required; generic range locking keeps its original contract.
                    if (replace) FileLocks.Replace(entry.Locks, this, first, end, false);
                    else entry.Locks.Add(new(this, first, end, false));
                    _databaseRangeKind = RangeShared;
                    return true;
                }
                if (!TryLockCore(FileLocks.PendingByte, FileLocks.PendingByte + 1, false)) return false;
                try { return TryLockCore(first, end, false); }
                finally { UnlockCore(FileLocks.PendingByte, FileLocks.PendingByte + 1); }
            }
        }

        public void Unlock(long offset, long length)
        {
            long end = FileLocks.End(offset, length);
            lock (RegistryGate)
            {
                ThrowIfDisposed();
                UnlockCore(offset, end);
            }
        }

        private void UnlockCore(long offset, long end)
        {
            if (_databaseRangeKind == RangeShared && offset == FileLocks.SharedFirst && end == offset + FileLocks.SharedSize &&
                ReleaseSharedOwner(offset, end)) return;
            if (offset < FileLocks.SharedFirst + FileLocks.SharedSize && end > FileLocks.SharedFirst) _databaseRangeKind = 0;
            FileLocks.Replace(entry.Locks, this, offset, end, null);
            ReconcileNativeLocks(offset, end);
            DrainDeferredCloses();
        }

        private bool ReleaseSharedOwner(long start, long end)
        {
            int own = -1;
            bool covered = false;
            for (int i = 0; i < entry.Locks.Count; i++)
            {
                FileLock item = entry.Locks[i];
                if (ReferenceEquals(item.Owner, this))
                {
                    if (item.Start == start && item.End == end && !item.Exclusive) own = i;
                }
                else covered |= !item.Exclusive && item.Start <= start && end <= item.End;
            }
            if (own < 0 || !covered) return false;
            // unixUnlock's nShared path: another complete shared owner keeps
            // the process lock and any deferred descriptors alive.
            entry.Locks.RemoveAt(own);
            _databaseRangeKind = 0;
            return true;
        }

        public VfsLockKind QueryLock(long offset, long length)
        {
            long end = FileLocks.End(offset, length);
            lock (RegistryGate)
            {
                ThrowIfDisposed();
                VfsLockKind managed = VfsLockKind.None;
                foreach (FileLock item in entry.Locks)
                {
                    if (ReferenceEquals(item.Owner, this) || item.Start >= end || offset >= item.End) continue;
                    if (item.Exclusive) return VfsLockKind.Exclusive;
                    managed = VfsLockKind.Shared;
                }
                var value = new LinuxNative.Flock { Start = offset, Length = length, Type = LinuxNative.LockExclusive };
                int result = LinuxNative.Lock(handle, LinuxNative.QueryLockCommand, ref value);
                if (result != 0) throw LinuxNative.LockError("fcntl query lock", Path, 10 | (14 << 8));
                if (value.Type == LinuxNative.LockExclusive) return VfsLockKind.Exclusive;
                return value.Type == LinuxNative.LockShared ? VfsLockKind.Shared : managed;
            }
        }

        public VfsLockKind? QueryExternalLock(long offset, long length)
        {
            _ = FileLocks.End(offset, length);
            lock (RegistryGate)
            {
                ThrowIfDisposed();
                var value = new LinuxNative.Flock { Start = offset, Length = length, Type = LinuxNative.LockExclusive };
                int result = LinuxNative.Lock(handle, LinuxNative.QueryLockCommand, ref value);
                if (result != 0) throw LinuxNative.LockError("fcntl external lock query", Path, 10 | (15 << 8));
                return value.Type == LinuxNative.LockExclusive ? VfsLockKind.Exclusive
                    : value.Type == LinuxNative.LockShared ? VfsLockKind.Shared : VfsLockKind.None;
            }
        }

        private void ReconcileNativeLocks(long start, long end)
        {
            bool overlap = false;
            foreach (FileLock item in entry.Locks)
            {
                // Another shared owner still covers the complete released
                // range. The existing process lock needs no kernel change.
                // Partial overlaps retain the interval reconciliation below.
                if (!item.Exclusive && item.Start <= start && end <= item.End) return;
                if (item.Start < end && start < item.End) overlap = true;
            }
            if (!overlap)
            {
                // The common WAL-byte unlock needs no interval partitioning.
                // Keep the actual POSIX unlock and deferred-close coordination.
                SetNativeLock(start, end - start, LinuxNative.LockNone, allowBusy: false);
                return;
            }
            // Small overlapping owner sets need no tree nodes. Keep a bounded
            // stack buffer and fall back to one array for larger range sets.
            Span<long> points = entry.Locks.Count <= 15
                ? stackalloc long[32] : new long[checked(entry.Locks.Count * 2 + 2)];
            points[0] = start; points[1] = end;
            int count = 2;
            foreach (FileLock item in entry.Locks)
            {
                if (item.Start < end && start < item.End)
                {
                    points[count++] = Math.Max(start, item.Start);
                    points[count++] = Math.Min(end, item.End);
                }
            }
            points = points[..count];
            points.Sort();
            long previous = start;
            foreach (long point in points)
            {
                if (point == previous) continue;
                short type = LinuxNative.LockNone;
                foreach (FileLock item in entry.Locks)
                {
                    if (item.Start <= previous && previous < item.End)
                    {
                        if (item.Exclusive) { type = LinuxNative.LockExclusive; break; }
                        type = LinuxNative.LockShared;
                    }
                }
                SetNativeLock(previous, point - previous, type, allowBusy: false);
                previous = point;
            }
        }

        private bool SetNativeLock(long offset, long length, short type, bool allowBusy)
        {
            var value = new LinuxNative.Flock { Start = offset, Length = length, Type = type };
            // Nonblocking F_SETLK must return retryable errors to the bounded
            // busy policy instead of spinning indefinitely on persistent EINTR.
            int result = LinuxNative.Lock(handle, LinuxNative.SetLockCommand, ref value);
            if (result == 0) return true;
            int error = Marshal.GetLastPInvokeError();
            if (allowBusy && LinuxNative.IsLockBusy(error)) return false;
            throw LinuxNative.LockError("fcntl lock", Path, 10 | ((type == LinuxNative.LockNone ? 8 : 15) << 8), error);
        }

        public IVfsMapping Map(long offset, int length, bool writable)
        {
            ThrowIfDisposed();
            ArgumentOutOfRangeException.ThrowIfNegative(offset);
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(length);
            long end = checked(offset + length);
            if (writable) EnsureWritable();
            if (end > Length)
            {
                if (!writable) throw new VfsException(10 | (1 << 8), 0, "Read-only mapping extends past the file.");
                Truncate(end);
            }
            long alignedOffset = offset - offset % Environment.SystemPageSize;
            int adjustment = checked((int)(offset - alignedOffset));
            nuint mappedLength = checked((nuint)length + (nuint)adjustment);
            nint address = LinuxNative.Map(0, mappedLength, writable ? 3 : 1, 1, handle, alignedOffset);
            if (address == -1) throw LinuxNative.Error("mmap", Path, 10 | (21 << 8));
            return new LinuxMapping(address, mappedLength, adjustment, length);
        }

        public void Dispose()
        {
            lock (RegistryGate)
            {
                if (_disposed) return;
                _databaseRangeKind = 0;
                FileLock[] ownLocks = entry.Locks.Where(item => ReferenceEquals(item.Owner, this)).ToArray();
                entry.Locks.RemoveAll(item => ReferenceEquals(item.Owner, this));
                try
                {
                    foreach (FileLock item in ownLocks) ReconcileNativeLocks(item.Start, item.End);
                }
                finally
                {
                    _disposed = true;
                    entry.OpenCount--;
                    if (entry.Locks.Count == 0) handle.Dispose();
                    else { entry.DeferredClose.Add((handle, readOnly)); _deferredHandleCount++; }
                    DrainDeferredCloses();
                    if (entry.OpenCount == 0) Registry.Remove(entry.Identity);
                }
            }
        }

        private void DrainDeferredCloses()
        {
            if (entry.Locks.Count != 0) return;
            foreach (var deferred in entry.DeferredClose) deferred.Handle.Dispose();
            _deferredHandleCount -= entry.DeferredClose.Count;
            entry.DeferredClose.Clear();
        }

        private void ThrowIfDisposed() => ObjectDisposedException.ThrowIf(_disposed, this);
        private void EnsureWritable()
        {
            ThrowIfDisposed();
            if (readOnly) throw new VfsException(8, 0, $"'{Path}' was opened read-only.");
        }
    }

    private sealed unsafe class LinuxMapping(nint address, nuint mappedLength, int adjustment, int length) : IVfsMapping
    {
        private nint _address = address;
        public Span<byte> Bytes
        {
            get
            {
                ObjectDisposedException.ThrowIf(_address == -1, this);
                return new Span<byte>((byte*)_address + adjustment, length);
            }
        }
        public void Barrier() { ObjectDisposedException.ThrowIf(_address == -1, this); Thread.MemoryBarrier(); }
        public void Dispose()
        {
            nint oldAddress = Interlocked.Exchange(ref _address, -1);
            if (oldAddress != -1) LinuxNative.Unmap(oldAddress, mappedLength);
            GC.SuppressFinalize(this);
        }
        ~LinuxMapping() => Dispose();
    }
}
