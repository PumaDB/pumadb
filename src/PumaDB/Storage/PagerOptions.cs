using PumaDB.Core;

namespace PumaDB.Storage;

public enum Durability { Normal = 1, Full = 2 }
public enum CheckpointMode { Noop = -1, Passive, Full, Restart, Truncate }
public enum TransactionMode { Deferred, Immediate, Exclusive }
public enum PagerTransactionState { None, Read, Write }
public readonly record struct CheckpointResult(ResultCode Code, uint LogFrames, uint CheckpointedFrames)
{
    /// <summary>False when contention prevented reading the WAL header. Frame
    /// counts are then zero; PRAGMA wal_checkpoint reports SQLite's -1 values.</summary>
    public bool HasFrameCounts { get; init; } = true;
}

/// <summary>Storage-level settings. SQL connection configuration arrives with the SQL engine.</summary>
public sealed record PagerOptions
{
    public int PageSize { get; init; } = 4096;
    public int CachePages { get; init; } = 128;
    public long UndoMemoryBytes { get; init; } = 1024 * 1024;
    /// <summary>Maximum main-database prefix eligible for read-only mmap; zero disables it.</summary>
    public long DatabaseMmapBytes { get; init; }
    public Durability Durability { get; init; } = Durability.Full;
    /// <summary>Require read-only access. Otherwise a denied writable file open may
    /// fall back to read-only, as in SQLite; PagePager.ReadOnly reports actual access.</summary>
    public bool ReadOnly { get; init; }
    public bool Create { get; init; } = true;
    /// <summary>Reject symbolic links when opening main/attached Unix files.
    /// The native Windows VFS ignores this flag, as SQLite does.</summary>
    public bool NoFollowLinks { get; init; }
    public bool Immutable { get; init; }
    public bool FullFileSync { get; init; }
    /// <summary>Override the VFS powersafe-overwrite assumption at open. Null uses
    /// the main file's capability (true for native disk adapters, false by default
    /// for custom VFS files). False retains sector protection and FULL WAL padding;
    /// true assumes writes cannot damage bytes outside their range. FULL still syncs.</summary>
    public bool? PowerSafeOverwrite { get; init; }
    public bool CheckpointFullFileSync { get; init; }
    public bool CheckpointOnClose { get; init; } = true;
    public bool PersistentWal { get; init; }
    public int AutoCheckpointPages { get; init; } = 1000;
    public long JournalSizeLimit { get; init; } = -1;
    public Func<int, bool>? BusyHandler { get; init; }
    public Action<string>? Observer { get; init; }
    // SQLITE_TEST corruption images may relocate the reserved lock-byte page.
    // This owned-image setting affects page validity, never OS lock locations.
    internal uint TestPendingByte { get; init; } = DatabaseConstants.PendingByte;

    internal void Validate()
    {
        if (PageSize < 512 || PageSize > 65536 || (PageSize & (PageSize - 1)) != 0)
            throw new ArgumentOutOfRangeException(nameof(PageSize));
        if (CachePages < 1 || UndoMemoryBytes < 0 || AutoCheckpointPages < 0)
            throw new ArgumentOutOfRangeException(nameof(CachePages));
        if (DatabaseMmapBytes < 0) throw new ArgumentOutOfRangeException(nameof(DatabaseMmapBytes));
        if (Durability is not (Durability.Normal or Durability.Full))
            throw new EngineException(ResultCode.Error, "Persistent storage supports WAL/NORMAL and WAL/FULL only.");
    }
}
