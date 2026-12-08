namespace PumaDB.Platform;

[Flags]
public enum VfsCapabilities
{
    None = 0,
    SharedMemory = 1,
    MemoryMapping = 2,
    FullSync = 4,
    ProcessLocks = 8,
    SequentialWrites = 16,
    ExternalLockQuery = 32,
}

public enum VfsLockKind { None, Shared, Exclusive }

/// <summary>SQLite-style positional I/O. Successful writes are not necessarily durable.</summary>
public interface IVfs
{
    IVfsFile Open(string path, bool readOnly = false, bool create = true);
    /// <summary>Open without following symbolic links. An adapter without this
    /// capability must reject the request instead of silently following links.</summary>
    IVfsFile OpenNoFollow(string path, bool readOnly = false, bool create = true)
        => throw new VfsException(14, 0, "This VFS does not support opening without following symbolic links.");
    /// <summary>Open a WAL or shared-memory file belonging to an existing database.
    /// Native Unix adapters inherit its permissions for new or empty sidecars,
    /// as SQLite does. Other adapters may retain their ordinary Open behavior.</summary>
    IVfsFile OpenRelated(string path, string databasePath, bool readOnly = false, bool create = true)
        => Open(path, readOnly, create);
    /// <summary>Whether the path exists, including an empty file or a directory.
    /// A directory at a database sidecar path must reach the ordinary file-operation error.</summary>
    bool Exists(string path);
    void Delete(string path);
    void SyncDirectory(string path);
    void FillRandom(Span<byte> destination);
    DateTimeOffset UtcNow { get; }
    VfsCapabilities Capabilities { get; }
}

public interface IVfsFile : IDisposable
{
    string Path { get; }
    /// <summary>True if the canonical pathname no longer identifies this open file.</summary>
    bool HasMoved { get; }
    long Length { get; }
    /// <summary>Smallest physical write unit that may be damaged by a torn write.
    /// FULL commits pad to this boundary when powersafe overwrite is unavailable.
    /// Custom devices may require more than the default 4 KiB.</summary>
    int SectorSize => 4096;
    /// <summary>Whether a failed write leaves bytes outside its requested range intact.
    /// Native disk adapters assume this by default, as SQLite does. Custom adapters
    /// default to false; report true only when their storage contract supports it.</summary>
    bool PowerSafeOverwrite => false;
    /// <summary>Returns bytes obtained; fills the rest of the destination with zero.</summary>
    int Read(long offset, Span<byte> destination);
    /// <summary>Writes the entire input, or throws; an error may leave a partial write.</summary>
    void Write(long offset, ReadOnlySpan<byte> source);
    /// <summary>Writes adjacent buffers without requiring a combined allocation.
    /// Adapters may use vector I/O; failures may leave either buffer partially written.</summary>
    void WriteGathered(long offset, ReadOnlySpan<byte> first, ReadOnlySpan<byte> second)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(offset);
        _ = checked(offset + (long)first.Length + second.Length);
        Write(offset, first); Write(offset + first.Length, second);
    }
    void Truncate(long length);
    /// <summary>Invalidate a stale WAL index while holding its exclusive deadman lock.
    /// Windows may retain an orphaned mapping briefly after process exit.</summary>
    void ResetSharedMemory() => Truncate(0);
    void Sync(bool fullSync = false);
    /// <summary>Nonblocking process-compatible byte-range lock. Replaces this owner's locks in the range.</summary>
    bool TryLock(long offset, long length, bool exclusive);
    /// <summary>Acquire SQLite's database SHARED lock. Adapters may reuse an existing
    /// process owner as unixLock does. Release with Unlock(0x40000002, 510).
    /// The default preserves the pending-byte protocol for custom adapters.</summary>
    bool TryLockDatabaseShared()
    {
        if (!TryLock(FileLocks.PendingByte, 1, false)) return false;
        try { return TryLock(FileLocks.SharedFirst, FileLocks.SharedSize, false); }
        finally { Unlock(FileLocks.PendingByte, 1); }
    }
    /// <summary>Advisory observation, never a substitute for TryLock. On Windows,
    /// foreign shared locks hidden beneath this handle's own shared ranges cannot
    /// be enumerated without releasing ownership; query an unowned range.</summary>
    VfsLockKind QueryLock(long offset, long length);
    /// <summary>Observe only locks held by other processes, without releasing
    /// this process's ownership. Null means this adapter cannot distinguish
    /// external owners. This advisory query never acquires a lock.</summary>
    VfsLockKind? QueryExternalLock(long offset, long length) => null;
    void Unlock(long offset, long length);
    IVfsMapping Map(long offset, int length, bool writable);
}

public interface IVfsMapping : IDisposable
{
    /// <summary>Shared bytes, valid only until disposal. Do not retain a span across unmapping.</summary>
    Span<byte> Bytes { get; }
    /// <summary>Full CPU barrier around wal-index publication/observation; not a persistence operation.</summary>
    void Barrier();
}

/// <summary>Preserves SQLite's primary/extended I/O result and the platform errno.</summary>
public sealed class VfsException : IOException
{
    public VfsException(int resultCode, int nativeError, string message) : base(message)
    {
        ResultCode = resultCode;
        NativeError = nativeError;
    }

    public int ResultCode { get; }
    public int NativeError { get; }
    // SQL operations may add context while retaining the OS error and the
    // extended result code. Ordinary VFS failures use the canonical message.
    internal string? SqlDiagnostic { get; init; }
}

internal readonly record struct FileLock(object Owner, long Start, long End, bool Exclusive);

internal static class FileLocks
{
    internal const long PendingByte = 0x40000000, SharedFirst = PendingByte + 2, SharedSize = 510;
    internal static long End(long offset, long length)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(offset);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(length);
        return checked(offset + length);
    }

    internal static bool Conflicts(List<FileLock> locks, object owner, long start, long end, bool exclusive)
    {
        foreach (FileLock item in locks)
            if (!ReferenceEquals(item.Owner, owner) && item.Start < end && start < item.End && (item.Exclusive || exclusive))
                return true;
        return false;
    }

    internal static void Replace(List<FileLock> locks, object owner, long start, long end, bool? exclusive)
    {
        for (int i = locks.Count - 1; i >= 0; --i)
        {
            FileLock item = locks[i];
            if (!ReferenceEquals(item.Owner, owner) || item.Start >= end || start >= item.End) continue;
            // Replace maintains disjoint intervals for each owner. An exact
            // interval therefore cannot overlap another interval of this owner.
            if (item.Start == start && item.End == end)
            {
                if (exclusive is bool kind) locks[i] = item with { Exclusive = kind };
                else locks.RemoveAt(i);
                return;
            }
            locks.RemoveAt(i);
            if (item.Start < start) locks.Add(item with { End = start });
            if (end < item.End) locks.Add(item with { Start = end });
        }
        if (exclusive.HasValue) locks.Add(new FileLock(owner, start, end, exclusive.Value));
    }
}
