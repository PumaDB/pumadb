using System.Buffers;
using System.Runtime.CompilerServices;
using PumaDB.Core;
using PumaDB.Platform;

namespace PumaDB.Storage;

/// <summary>
/// Transactional page API, preceding the B-tree/SQL milestones. Pages are numbered from one.
/// Serialize calls on a pager; independent pager instances support concurrent readers/writers.
/// </summary>
public sealed class PagePager : IDisposable
{
    private readonly IVfs _vfs;
    private PagerOptions _options;
    private readonly IVfsFile _database;
    private readonly int _sectorSize;
    private PageCache _cache;
    private readonly Action<uint, Memory<byte>> _loader;
    private readonly bool _ephemeral;
    private readonly bool _deleteOnClose;
    private readonly MemoryVfs? _ownedMemoryVfs;
    private WalLog? _wal;
    private IVfsFile? _immutableWal;
    private Dictionary<uint, uint>? _immutableFrames;
    private UndoStore? _dirty;
    private UndoStore? _idleUndo;
    private WalHeader? _cacheSnapshot;
    private ulong _cacheRecoveryVersion;
    private bool _cacheSnapshotValid;
    private uint _pages;
    private uint _originalPages;
    private bool _transaction;
    private bool _reading;
    private bool _disposed;
    private bool _interrupted;
    private bool _failed;
    private WalHeader? _spillRecovery;
    internal Action<bool>? CommitObserver;
    internal Action? CheckpointPoll;
    private uint _maximumPages=DatabaseConstants.MaximumPageCount;
    private bool _exclusive;
    private bool _exclusiveRequested;
    private bool _walReadOpened;
    private bool _created;
    private bool _repairHeaderPageCount;
    private readonly List<PagerSavepoint> _savepoints = [];
    private readonly record struct PagerSavepoint(string Name, Dictionary<uint, long> Offsets, uint Pages, WalHeader Header);

    public int PageSize { get; private set; }
    internal PumaDB.Values.TextEncoding InitialTextEncoding {get;}
    internal uint ReservedPage { get; private set; }
    public bool ReadOnly => _options.ReadOnly;
    // Cursor-owned decoded pages are valid only for this logical image.
    internal ulong ImageVersion { get; private set; }
    internal ulong CachedPageVersion(uint page) => _cache.VersionOf(page);
    internal PageReference RememberBtreeLayout(uint page, int usable)
    {
        if (_dirty is not null && _dirty.TryReference(page, out PageReference reference))
        { reference.RememberBtreeLayout(_pages, usable); return reference; }
        return _cache.RememberBtreeLayout(page, _pages, usable);
    }
    public Durability Durability => _options.Durability;
    internal PagerOptions Options => _options;
    internal IVfs Vfs => _vfs;
    internal bool Ephemeral => _ephemeral;
    internal ulong ExternalDataVersion {get;private set;}=1;
    private bool PrivateImage => _ephemeral || _deleteOnClose || _ownedMemoryVfs is not null;
    internal bool Exclusive => PrivateImage || _exclusiveRequested;
    internal void RequestExclusive(bool exclusive)
    {
        CheckState();
        // pager.c leaves temporary and private-memory images exclusively
        // owned. They need no extra public-file locks to enforce that fact.
        if (PrivateImage) return;
        _exclusiveRequested=exclusive;
        // sqlite3PagerLockingMode only changes the request. The existing
        // exclusive lock survives until a database transaction finishes.
    }
    internal uint MaximumPages
    {
        get=>Math.Max(PageCount,_maximumPages);
        set=>_maximumPages=Math.Max(PageCount,Math.Min(DatabaseConstants.MaximumPageCount,value));
    }
    internal void Configure(PagerOptions options)
    {
        CheckState();options.Validate();
        if(options.CachePages!=_options.CachePages)_cache.Resize(options.CachePages);
        _dirty?.ConfigureMemoryLimit(options.UndoMemoryBytes);_idleUndo?.ConfigureMemoryLimit(options.UndoMemoryBytes);
        _options=options;_wal?.Configure(options);
    }
    internal void ReleaseCache(){CheckState();_cache.Clear();}
    // The eager empty header is configurable until its first real commit.
    // A peer's metadata-only commit fixes the format even without a table.
    internal bool CanConfigureNewAutoVacuum => _created && PageCount == 1 && WalFormat.Big(BorrowPage(1), 24) == 1;
    internal void ConfigureEmptyPageSize(int size)
    {
        if(size==PageSize || !_created || ReadOnly || PageCount!=1)return;
        byte[] original=BorrowPage(1).ToArray();
        // Like BTS_PAGESIZE_FIXED, a real commit fixes even an empty catalog's
        // format. A PRAGMA request may also be deferred while a peer owns the
        // eager empty image; contention must not turn the setter into BUSY.
        if(WalFormat.Big(original,24)!=1)return;
        Rollback();var checkpoint=Checkpoint(CheckpointMode.Truncate);
        if(checkpoint.Code==ResultCode.Busy)return;
        if(checkpoint.Code!=ResultCode.Ok)throw new EngineException(checkpoint.Code,"Unable to checkpoint before changing page size.");
        bool exclusive=_exclusive;
        try{ConfigureExclusive(true);}
        catch(EngineException error) when(error.PrimaryCode==ResultCode.Busy){return;}
        try
        {
            _wal?.Dispose();_wal=null;_cache.Clear();_idleUndo?.Dispose();_idleUndo=null;
            byte[] page=WalFormat.EmptyDatabase(size);original.AsSpan(32,68).CopyTo(page.AsSpan(32));
            _database.Write(0,page);_database.Truncate(size);_database.Sync(_options.FullFileSync);
            PageSize=size;ReservedPage=(uint)(_options.TestPendingByte/size+1);_options=_options with{PageSize=size};_cache=new(size,_options.CachePages);
            _wal=new WalLog(_vfs,_database,size,_options,privateMemory:_ownedMemoryVfs is not null);_cacheSnapshotValid=false;ImageVersion++;
        }
        finally{if(!exclusive)ConfigureExclusive(false);}
    }
    internal void ConfigureExclusive(bool exclusive)
    {
        CheckState();if(exclusive==_exclusive)return;
        if(exclusive)
        {
            if(!_database.TryLock(WalFormat.PendingByte,1,true))throw new EngineException(ResultCode.Busy,"database is locked");
            try{if(!_database.TryLock(WalFormat.SharedFirst,WalFormat.SharedSize,true))throw new EngineException(ResultCode.Busy,"database is locked");_exclusive=true;}
            finally{if(!_exclusive)_database.Unlock(WalFormat.PendingByte,1);}
        }
        else
        {
            _database.TryLock(WalFormat.SharedFirst,WalFormat.SharedSize,false);
            _database.Unlock(WalFormat.PendingByte,1);_exclusive=false;
        }
    }
    public void ConfigureDurability(Durability durability)
    {
        CheckState();
        if (durability is not (Durability.Normal or Durability.Full)) throw new EngineException(ResultCode.Error, "Supported durability modes are NORMAL and FULL.");
        if (_dirty is not null) throw new EngineException(ResultCode.Error, "Cannot change durability within a write transaction.");
        _options = _options with { Durability = durability }; _wal?.ConfigureDurability(durability);
    }
    public string Path => _database.Path;
    internal bool Temporary => _deleteOnClose;
    internal bool HasMoved=>_database.HasMoved;
    internal bool? HasExternalReaders => (_vfs.Capabilities & VfsCapabilities.ExternalLockQuery) == 0
        ? null : _wal is null ? false : _wal.HasExternalReaders;
    public bool AutoCommit => !_transaction;
    public PagerTransactionState TransactionState => _wal?.IsWriting == true ? PagerTransactionState.Write : _reading ? PagerTransactionState.Read : PagerTransactionState.None;
    public uint PageCount { get { EnsureRead(); return _pages; } }
    public long CachedBytes => _cache.UsedBytes;
    public bool UndoSpilled => _dirty?.HasSpilled ?? false;
    public CheckpointResult? LastAutoCheckpoint { get; private set; }
    internal uint LastCommitFrames { get; private set; }
    internal long CommitSequence { get; private set; }

    public static PagePager Open(string path, PagerOptions? options = null, IVfs? vfs = null)
        => new(vfs ?? PlatformVfs.Default, path, options ?? new(), false);

    public static PagePager CreateMemory(PagerOptions? options = null)
    {
        var configured = (options ?? new()) with { CheckpointOnClose = false, Create = true };
        configured.Validate();
        var memory = MemoryVfs.CreateEphemeral();
        const string path = "/private-memory.db";
        // SQLite opens a fresh private image even with OPEN_READONLY. Seed its
        // empty header before acquiring the read-only handle; normal writes
        // must still fail through the same pager admission checks as files.
        if (configured.ReadOnly || configured.Immutable)
        {
            using var seed = memory.Open(path, readOnly: false, create: true);
            seed.Write(0, WalFormat.EmptyDatabase(configured.PageSize));
        }
        return new(memory, path, configured, true, ownsMemoryVfs: true);
    }

    internal static PagePager OpenPrivateImage(string path,PagerOptions options,MemoryVfs vfs)
        => new(vfs,path,options,false,ownsMemoryVfs:true);

    public static PagePager CreateTemporary(PagerOptions? options = null, IVfs? vfs = null)
    {
        vfs ??= PlatformVfs.Default;
        string path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "pumadb-temp-" + Guid.NewGuid().ToString("N"));
        return new(vfs, path, (options ?? new()) with { CheckpointOnClose = true, NoFollowLinks = false }, false, true);
    }

    private PagePager(IVfs vfs, string path, PagerOptions options, bool ephemeral, bool deleteOnClose = false, bool ownsMemoryVfs = false)
    {
        options.Validate();
        if (options.Immutable) options = options with { ReadOnly = true, CheckpointOnClose = false };
        _vfs = vfs; _options = options; _ephemeral = ephemeral; _deleteOnClose = deleteOnClose;
        _ownedMemoryVfs=ownsMemoryVfs?(MemoryVfs)vfs:null;
        try { _database = options.NoFollowLinks ? vfs.OpenNoFollow(path, options.ReadOnly, !options.ReadOnly && options.Create)
            : vfs.Open(path, options.ReadOnly, !options.ReadOnly && options.Create); }
        catch (VfsException error) when (!options.ReadOnly && !ephemeral && !deleteOnClose &&
            error.ResultCode == (int)ResultCode.CannotOpen &&
            (OperatingSystem.IsWindows() ? error.NativeError is 5 or 19 : error.NativeError is 1 or 13 or 30))
        {
            // os_unix.c/unixOpen and os_win.c/winOpen retry denied writable
            // opens as read-only. Keep IVfs.Open strict and tell the pager
            // which access was obtained, so writes still fail before mutation.
            // Other I/O/resource failures retain their original error.
            _options = options = options with { ReadOnly = true, Create = false };
            _database = options.NoFollowLinks ? vfs.OpenNoFollow(path, readOnly: true, create: false)
                : vfs.Open(path, readOnly: true, create: false);
        }
        try
        {
            // pager.c:setSectorSize uses the minimum blast radius when the
            // main file advertises PSOW; custom/fault VFS files stay conservative.
            int sectorSize = (options.PowerSafeOverwrite ?? _database.PowerSafeOverwrite) ? 512 : _database.SectorSize;
            _sectorSize = sectorSize < 32 ? 512 : Math.Min(sectorSize, 65536);
            if (!options.Immutable) AcquireDatabaseReadLock();
            // Admission checks precede initialization, including an empty main file.
            if (vfs.Exists(_database.Path + "-journal"))
            {
                using var journal = vfs.Open(_database.Path + "-journal", true, false);
                if (journal.Length > 0) throw new EngineException(ResultCode.ReadOnlyRollback, "Native SQLite must recover or verify this rollback journal before opening.");
            }
            if (_database.Length == 0)
            {
                if (options.ReadOnly) throw new EngineException(ResultCode.ReadOnly, "Cannot initialize an empty read-only database.");
                if (!_database.TryLock(WalFormat.PendingByte, 1, true)) throw new EngineException(ResultCode.Busy, "Database initialization is busy.");
                try
                {
                    if (!_database.TryLock(WalFormat.SharedFirst, WalFormat.SharedSize, true)) throw new EngineException(ResultCode.Busy, "Other connections are opening this database.");
                    // Recheck after exclusive access: another initializer may have won.
                    if (_database.Length == 0)
                    {
                        // pagerOpenWalIfPresent discards a WAL when its main
                        // file is empty. Do this before publishing our eager
                        // empty header, or recovery could import an unrelated
                        // database's committed frames into this new image.
                        string orphanWal = _database.Path + "-wal";
                        if (vfs.Exists(orphanWal)) vfs.Delete(orphanWal);
                        _created=true;
                        _database.Write(0, WalFormat.EmptyDatabase(options.PageSize));
                        _database.Sync(options.FullFileSync);
                        vfs.SyncDirectory(System.IO.Path.GetDirectoryName(_database.Path) ?? ".");
                    }
                    _database.TryLock(WalFormat.SharedFirst, WalFormat.SharedSize, false);
                }
                finally { _database.Unlock(WalFormat.PendingByte, 1); }
            }
            Span<byte> header = stackalloc byte[100];
            (int Size, uint Pages, bool Wal, bool ReadOnly) format;
            try
            {
                if (_database.Read(0, header) != 100) throw new EngineException(ResultCode.NotADatabase, "file is not a database");
                format = WalFormat.DatabaseHeader(header, _database.Length);
            }
            catch (EngineException error) when (error.Code is ResultCode.NotADatabase or ResultCode.Corrupt or ResultCode.Format or ResultCode.Error)
            {
                if (!TryRecoverDatabaseHeader(header)) throw;
                format = WalFormat.DatabaseHeader(header, _database.Length);
            }
            if (format.ReadOnly) _options = options = options with { ReadOnly = true, CheckpointOnClose = false };
            // prepare.c sqlite3InitOne ignores reserved encoding bits. Apply
            // the same mask before early pragmas can evaluate text literals.
            uint encoding = WalFormat.Big(header, 56) & 3;
            InitialTextEncoding = encoding == 0 ? PumaDB.Values.TextEncoding.Utf8 : (PumaDB.Values.TextEncoding)encoding;
            PageSize = format.Size; ReservedPage = (uint)(_options.TestPendingByte / PageSize + 1); _pages = format.Pages;
            _cache = new(PageSize, options.CachePages); _loader = Load;
            if (!format.Wal && !options.ReadOnly)
                throw new EngineException(ResultCode.ReadOnly, "Convert this database to WAL with native SQLite before writable use.");
            ValidateIdentity();
            if (format.Wal && options.Immutable) OpenImmutable();
            else if (format.Wal) _wal = new WalLog(vfs, _database, PageSize, options,privateMemory:_ownedMemoryVfs is not null);
        }
        catch { try{_wal?.Dispose(); _immutableWal?.Dispose(); _database.Dispose();}finally{_ownedMemoryVfs?.ReleasePrivateStorage();}throw; }
    }

    private void AcquireDatabaseReadLock()
    {
        int attempt = 0;
        while (!_database.TryLockDatabaseShared())
        {
            // A last close briefly upgrades the database lock before deleting
            // its WAL. Like pager_wait_on_lock, let a fresh reader wait here.
            if (_options.BusyHandler?.Invoke(attempt++) != true)
                throw new EngineException(ResultCode.Busy, "Database is exclusively locked or an exclusive operation is pending.")
                    { SqlDiagnostic = "database is locked" };
        }
    }

    private bool TryRecoverDatabaseHeader(Span<byte> header)
    {
        // pagerOpenWalIfPresent precedes lockBtree's header validation. A
        // checkpoint may tear page one while its durable WAL copy is intact.
        // Bootstrap geometry only from a checksum-valid committed WAL prefix;
        // ordinary opens keep their single main-header read and fast path.
        string path = _database.Path + "-wal";
        if (!_vfs.Exists(path)) return false;
        using var wal = _vfs.OpenRelated(path, _database.Path, readOnly: true, create: false);
        Span<byte> walHeader = stackalloc byte[32];
        if (wal.Read(0, walHeader) != walHeader.Length) return false;
        uint size = WalFormat.Big(walHeader, 8);
        if (size < 512 || size > 65536 || (size & (size - 1)) != 0) return false;
        WalHeader committed = WalLog.Scan(wal, (int)size, null, out _);
        Span<byte> frameHeader = stackalloc byte[24];
        for (uint frame = committed.Frames; frame > 0; frame--)
        {
            long offset = WalFormat.FrameOffset(frame, (int)size);
            if (wal.Read(offset, frameHeader) != frameHeader.Length) return false;
            if (WalFormat.Big(frameHeader, 0) != 1) continue;
            if (wal.Read(offset + 24, header) != header.Length) return false;
            var format = WalFormat.DatabaseHeader(header, (long)committed.Pages * size);
            return format.Size == size && format.Wal;
        }
        return false;
    }

    private void OpenImmutable()
    {
        if (!_vfs.Exists(Path + "-wal")) return;
        _immutableWal = _vfs.Open(Path + "-wal", true, false);
        WalHeader header = WalLog.Scan(_immutableWal, PageSize, null, out _);
        if (header.Frames == 0) return;
        _pages = header.Pages; _immutableFrames = [];
        Span<byte> frameHeader = stackalloc byte[24];
        for (uint i = 1; i <= header.Frames; i++)
        {
            if (_immutableWal.Read(WalFormat.FrameOffset(i, PageSize), frameHeader) != 24) throw new EngineException(ResultCode.Corrupt, "Immutable WAL changed.");
            _immutableFrames[WalFormat.Big(frameHeader, 0)] = i;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void CheckState()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_failed) RecoverFailedSpill();
        if (Volatile.Read(ref _interrupted)) throw new EngineException(ResultCode.Interrupt, "interrupted");
    }
    public void Interrupt() => Volatile.Write(ref _interrupted, true);
    public void ClearInterrupt() => Volatile.Write(ref _interrupted, false);

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void RecoverFailedSpill()
    {
        if (_spillRecovery is null)
            throw new EngineException(ResultCode.AbortRollback, "A storage error requires rollback before further operations.");
        // FlushCache only copies authoritative private pages to uncommitted
        // WAL frames. Keep those versions and restore the interrupted append
        // before allowing another operation. A failed cleanup remains pending;
        // ordinary dirty-store/commit failures still require full rollback.
        _wal!.Restore(_spillRecovery);
        _spillRecovery = null;
        _failed = false;
    }

    public void Begin(TransactionMode mode = TransactionMode.Deferred)
    {
        CheckState();
        if (_transaction) throw new EngineException(ResultCode.Misuse, "Transaction already active.");
        if (!Enum.IsDefined(mode)) throw new ArgumentOutOfRangeException(nameof(mode));
        if (mode == TransactionMode.Deferred) { _transaction = true; return; }
        int attempt = 0;
        while (true)
        {
            _transaction = true;
            try { EnsureWrite(busy: false); return; }
            catch (EngineException error) when (error.Code is ResultCode.Busy or ResultCode.BusySnapshot)
            {
                // btreeBeginTrans converts this to ordinary BUSY when no
                // transaction preceded BEGIN IMMEDIATE/EXCLUSIVE. Discard
                // only this new snapshot before consulting the busy handler.
                // Do not also wait inside WAL's writer lock: a callback may
                // commit the peer, so waiting with the old read would add a
                // second BUSY_SNAPSHOT callback instead of one fresh retry.
                Finish(true);
                if (_options.BusyHandler?.Invoke(attempt++) == true) continue;
                throw new EngineException(ResultCode.Busy, "database is locked", error);
            }
            catch { Finish(true); throw; }
        }
    }
    public void BeginRead() => EnsureRead();
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void EnsureRead()
    {
        CheckState();
        if (!_reading) StartRead();
    }
    // Like sqlite3PagerSharedLock's already-open check, keep the held-reader
    // path small. Snapshot acquisition and its cleanup remain in the cold path.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void StartRead()
    {
        try
        {
            // pagerOpenWal needs exclusivity on its first read. An existing
            // normal WAL reader changes modes at sqlite3PagerBegin instead.
            if(!_walReadOpened)AcquireRequestedExclusive();
            _wal?.BeginRead();
            _walReadOpened=true;
            if (_wal is not null)
            {
                if (_wal.PageCount > 0 && _wal.FrameCount > 0) { _pages = _wal.PageCount; _repairHeaderPageCount = false; }
                else
                {
                    Span<byte> header = stackalloc byte[100];
                    if (_database.Read(0, header) != 100) throw new EngineException(ResultCode.IoErrorShortRead, "Database header is truncated.");
                    long length = _database.Length;
                    var format = WalFormat.DatabaseHeader(header, length);
                    // A TRUNCATE checkpoint leaves nPage in the shared WAL
                    // header. With no frames, page one is still the database
                    // image and may contain an old writer's stale size.
                    _pages = _wal.PageCount > 0 ? _wal.PageCount : format.Pages;
                    _repairHeaderPageCount = WalFormat.Big(header, 28) != _pages;
                    if (format.ReadOnly) MakeFormatReadOnly();
                    // lockBtree compares the valid in-header page count with
                    // the pager's physical extent. Only do this without a WAL
                    // image: committed WAL frames may legitimately contain
                    // pages that have not reached the database file yet.
                    if (_pages > length / PageSize)
                        throw new EngineException(ResultCode.Corrupt, "database disk image is malformed");
                }
            }
            // An unchanged WAL snapshot describes the same page image even after
            // checkpointing. Include salts/checksums, not just frame count, so a
            // native reset, recovery or external commit invalidates retained pages.
            WalHeader? snapshot = _wal?.Snapshot;
            bool cacheable = _wal?.SnapshotCacheable ?? true;
            ulong recoveryVersion = _wal?.RecoveryVersion ?? 0;
            if (!cacheable || !_cacheSnapshotValid || snapshot != _cacheSnapshot || recoveryVersion != _cacheRecoveryVersion)
            { if(_cacheSnapshotValid)ExternalDataVersion++;_cache.Clear(); ImageVersion++; }
            _cacheSnapshot = snapshot; _cacheSnapshotValid = cacheable;
            _cacheRecoveryVersion = recoveryVersion;
            _reading = _transaction = true; _originalPages = _pages;
        }
        catch
        {
            _cache.Clear(); _cacheSnapshotValid = false;
            _wal?.End(true); throw;
        }
    }

    public void BeginWrite() => BeginWrite(busy: true);

    internal void BeginWrite(bool busy)
    {
        CheckState();
        if (_wal?.IsWriting == true) ValidateIdentity();
        EnsureWrite(busy: busy);
    }

    private void AcquireRequestedExclusive(bool busy = true)
    {
        if(!_exclusiveRequested || _exclusive)return;
        int attempt=0;
        while(true)
        {
            try{ConfigureExclusive(true);return;}
            catch(EngineException e)when(busy && e.Code==ResultCode.Busy && _options.BusyHandler?.Invoke(attempt++)==true){}
        }
    }

    private void EnsureWrite(bool validateIdentity = true, bool busy = true)
    {
        if (_options.ReadOnly || _wal is null) throw new EngineException(ResultCode.ReadOnly, "attempt to write a readonly database");
        if (_wal.IsWriting) return;
        // Public writer entry retains its immediate moved-file error. SQL can
        // stage private bytes first; every spill/commit checks identity before
        // touching the WAL, including after an internal writer skipped this check.
        if (validateIdentity) ValidateIdentity();
        EnsureRead();AcquireRequestedExclusive(busy);_wal.BeginWrite(busy);
        _dirty = _idleUndo ?? new UndoStore(_vfs, Path, PageSize, _options.UndoMemoryBytes);
        _idleUndo = null;
        if (_repairHeaderPageCount)
        {
            // btreeBeginTrans repairs a stale size before taking savepoints.
            // The existing header read detects this rare old-writer case;
            // ordinary leaf-only commits still avoid an extra header frame.
            Span<byte> count = stackalloc byte[4];
            WalFormat.PutBig(count, 0, _pages);
            PatchPage(1, 28, count);
            _repairHeaderPageCount = false;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public PageReadLease ReadPage(uint page)
    {
        EnsureRead(); ValidatePage(page);
        if (page > _pages) throw new EngineException(ResultCode.Corrupt, "Page is beyond the transaction's database size.");
        return _cache.Get(page, _loader);
    }
    /// <summary>Copies a page range into caller-owned storage. The destination is
    /// independent of subsequent writes, cache eviction and transaction changes.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void CopyPageRange(uint page, int offset, Span<byte> destination)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(offset);
        if (offset > PageSize || destination.Length > PageSize - offset)
            throw new ArgumentOutOfRangeException(nameof(offset), "The requested range exceeds the page size.");
        BorrowPage(page).Slice(offset, destination.Length).CopyTo(destination);
    }
    // Valid only until the next pager/cache operation. No public borrow can
    // escape the connection lock or outlive a cache replacement.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal ReadOnlySpan<byte> BorrowPage(uint page)
    {
        EnsureRead(); ValidatePage(page);
        if (page > _pages) throw new EngineException(ResultCode.Corrupt, "Page is beyond the transaction's database size.");
        if (_dirty is not null && _dirty.TryGetMemory(page, out ReadOnlyMemory<byte> memory)) return memory.Span;
        return _cache.Borrow(page, _loader);
    }
    internal PageReference ReferencePage(uint page)
    {
        EnsureRead(); ValidatePage(page);
        if (page > _pages) throw new EngineException(ResultCode.Corrupt, "Page is beyond the transaction's database size.");
        if (_dirty is not null && _dirty.TryReference(page, out PageReference reference)) return reference;
        return _cache.Reference(page, _loader);
    }
    private void Load(uint page, Memory<byte> memory)
    {
        Span<byte> target = memory.Span;
        if (_dirty?.Read(page, target) == true) return;
        if (_wal?.ReadPage(page, target) == true)
        {
            if (page == 1 && target[18] > 2) MakeFormatReadOnly();
            return;
        }
        if (_immutableFrames?.TryGetValue(page, out uint frame) == true)
        {
            if (_immutableWal!.Read(WalFormat.FrameOffset(frame, PageSize) + 24, target) != PageSize)
                throw new EngineException(ResultCode.IoErrorShortRead, "Immutable WAL is truncated.");
            return;
        }
        if (page > _originalPages) { target.Clear(); return; }
        long offset = ((long)page - 1) * PageSize;
        if (_options.DatabaseMmapBytes >= offset + PageSize &&
            (_vfs.Capabilities & VfsCapabilities.MemoryMapping) != 0)
        {
            // The transaction's read lock prevents an incompatible checkpoint
            // or truncation. Copy into the cache lease before unmapping, so no
            // caller retains mapped memory across transaction boundaries.
            if (_database.Length < offset + PageSize)
                throw new EngineException(ResultCode.IoErrorShortRead, "Database page is truncated.");
            IVfsMapping? mapping = null;
            try { mapping = _database.Map(offset, PageSize, writable: false); }
            catch (VfsException error) when ((error.ResultCode & 255) is (int)ResultCode.IoError or (int)ResultCode.NoMemory)
            {
                // Like os_unix.c/unixRemapfile, an unavailable optional mapping
                // must fall back to xRead. Stop retrying on every cache miss;
                // an explicit mmap_size change can enable a later attempt.
                _options = _options with { DatabaseMmapBytes = 0 };
                PumaDB.Api.EngineInfo.Log(ResultCode.Ok, "mmap unavailable; using positional reads: " + error.Message);
            }
            if (mapping is not null)
            {
                using (mapping) mapping.Bytes.CopyTo(target);
                if (page == 1 && target[18] > 2) MakeFormatReadOnly();
                return;
            }
        }
        if (_database.Read(offset, target) != PageSize)
            throw new EngineException(ResultCode.IoErrorShortRead, "Database page is truncated.");
        if (page == 1 && target[18] > 2) MakeFormatReadOnly();
    }
    private void MakeFormatReadOnly()
    {
        // lockBtree discovers future write versions when page one is loaded,
        // including after an external change on an already open connection.
        // Cached page hits and ordinary row reads need no additional check.
        if (_options.ReadOnly) return;
        _options = _options with { ReadOnly = true, CheckpointOnClose = false };
        _wal?.Configure(_options);
    }
    private void ValidatePage(uint page)
    {
        if (page == 0 || page == uint.MaxValue || page == ReservedPage)
            throw new EngineException(ResultCode.Corrupt, "Invalid or reserved database page number.");
    }

    public void WritePage(uint page, ReadOnlySpan<byte> data)
    {
        CheckState(); ValidatePage(page);
        if(page>_maximumPages && page>_pages)throw new EngineException(ResultCode.Full,"database or disk is full");
        if (data.Length != PageSize) throw new ArgumentException("Page length does not match the database page size.", nameof(data));
        EnsureWrite();
        try
        {
            _dirty!.Write(page, data); _pages = Math.Max(_pages, page);
            // Only write-through spills need a public-cache copy. Resident
            // spill working pages carry the same proofs as private memory.
            if (_dirty.HasSpilled && !_dirty.TryGetMemory(page, out _)) _cache.TryStoreExisting(page, data);
            else _cache.Expire(page);
            ImageVersion++;
        }
        catch { _failed = true; throw; }
    }

    // Patches remain one atomic private page version. Captured/spilled versions
    // take the ordinary copy-on-write path; unshared dirty pages copy only the
    // changed ranges into private storage. Internal readers use that resident
    // image; any independent public cache copy expires at publication.
    internal void PatchPage(uint page, int offset, ReadOnlySpan<byte> data) =>
        PatchPage(page, new SinglePagePatch(offset, data));

    internal void PatchPage(uint page, int firstOffset, ReadOnlySpan<byte> first,
        int secondOffset, ReadOnlySpan<byte> second, int thirdOffset, ReadOnlySpan<byte> third) =>
        PatchPage(page, new ThreePagePatches(firstOffset, first, secondOffset, second, thirdOffset, third));

    internal void PatchPage<TPatch>(uint page, TPatch patch) where TPatch : IPagePatch, allows ref struct
    {
        CheckState(); ValidatePage(page); patch.Validate(PageSize);
        EnsureWrite();
        try
        {
            if (_dirty!.TryPatch(page, patch))
            {
                _cache.Expire(page); ImageVersion++;
                return;
            }
            CopyAndPatchPage(page, patch);
        }
        catch { _failed = true; throw; }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void CopyAndPatchPage<TPatch>(uint page, TPatch patch) where TPatch : IPagePatch, allows ref struct
    {
        // First writes and spilled images need staging; ordinary resident
        // patches do not need this variable-sized stack/pool workspace.
        byte[]? rented = null;
        Span<byte> bytes = PageSize <= 4096 ? stackalloc byte[PageSize] :
            (rented = ArrayPool<byte>.Shared.Rent(PageSize)).AsSpan(0, PageSize);
        try
        {
            BorrowPage(page).CopyTo(bytes);
            patch.Apply(bytes);
            WritePage(page, bytes);
        }
        finally { if (rented is not null) ArrayPool<byte>.Shared.Return(rented, clearArray: true); }
    }

    public void TruncateImage(uint pages)
    {
        if (pages is 0 or uint.MaxValue) throw new ArgumentOutOfRangeException(nameof(pages));
        BeginWrite();
        if (pages > _pages) throw new ArgumentOutOfRangeException(nameof(pages), "Truncation cannot grow the database.");
        _pages = pages; _dirty!.TruncateImage(pages); _cache.Clear(); ImageVersion++;
    }

    public void Savepoint(string name)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        BeginWrite();
        _savepoints.Add(new(name, _dirty!.Capture(), _pages, _wal!.Savepoint));
    }

    internal void StatementSavepoint(string name, bool capture = true, bool busy = true)
    {
        // SQL statement undo only stages private pages. Validate pathname
        // identity at spill/commit before any WAL bytes are written, avoiding
        // a duplicate stat while entering this internal private writer.
        CheckState(); EnsureWrite(validateIdentity: false, busy: busy);
        if (capture) _savepoints.Add(new(name, _dirty!.Capture(), _pages, _wal!.Savepoint));
    }

    public void RollbackTo(string name)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        int i = FindSavepoint(name);
        if (i < 0) throw new EngineException(ResultCode.Error, "No such savepoint.");
        PagerSavepoint s = _savepoints[i];
        _spillRecovery = null; // A failed private-version restore is not a retryable WAL-only flush.
        try
        {
            _wal!.Restore(s.Header); _dirty!.Restore(s.Offsets); _pages = s.Pages;
            for (int j = i + 1; j < _savepoints.Count; j++) _dirty.ReleaseSnapshot(_savepoints[j].Offsets);
            _savepoints.RemoveRange(i + 1, _savepoints.Count - i - 1); _cache.Clear(); ImageVersion++; _failed = false; _spillRecovery = null;
        }
        catch { _failed = true; throw; }
    }
    public void ReleaseSavepoint(string name)
    {
        CheckState();
        int i = FindSavepoint(name);
        if (i < 0) throw new EngineException(ResultCode.Error, "No such savepoint.");
        for (int j = i; j < _savepoints.Count; j++) _dirty!.ReleaseSnapshot(_savepoints[j].Offsets);
        _savepoints.RemoveRange(i, _savepoints.Count - i);
    }

    // SQL statements may finish in a different order than they started (RETURNING
    // and incremental BLOB handles). Their private undo snapshots are independent.
    internal void ReleaseStatementSavepoint(string name)
    {
        CheckState();
        int i = FindSavepoint(name);
        if (i < 0) throw new EngineException(ResultCode.Error, "No such statement savepoint.");
        _dirty!.ReleaseSnapshot(_savepoints[i].Offsets);
        _savepoints.RemoveAt(i);
    }

    private int FindSavepoint(string name)
    {
        for (int i = _savepoints.Count - 1; i >= 0; i--)
            if (_savepoints[i].Name == name) return i;
        return -1;
    }

    /// <summary>Spills current dirty versions to uncommitted WAL frames; readers cannot see them.</summary>
    public void Spill()
    {
        CheckState();
        if (_dirty is null || _dirty.Count == 0) return;
        ValidateIdentity();
        WalHeader before = _wal!.Savepoint;
        byte[]? scratch = null;
        uint[]? rentedPages = null;
        Span<uint> pages = _dirty.Count <= 128 ? stackalloc uint[_dirty.Count] :
            (rentedPages = ArrayPool<uint>.Shared.Rent(_dirty.Count)).AsSpan(0, _dirty.Count);
        try
        {
            _dirty.CopyPages(pages); pages.Sort();
            foreach (uint number in pages)
            {
                CheckState();
                if (!_dirty.TryGetMemory(number, out ReadOnlyMemory<byte> memory))
                {
                    scratch ??= ArrayPool<byte>.Shared.Rent(PageSize);
                    _dirty.Read(number, scratch.AsSpan(0, PageSize)); memory = scratch.AsMemory(0, PageSize);
                }
                _wal!.Append(number, memory.Span);
            }
        }
        catch { _spillRecovery = before; _failed = true; throw; }
        finally
        {
            if (scratch is not null) ArrayPool<byte>.Shared.Return(scratch);
            if (rentedPages is not null) ArrayPool<uint>.Shared.Return(rentedPages);
        }
    }

    public void Commit() => Commit(retainRead:false);
    internal void Commit(bool retainRead)
    {
        CheckState();
        if (!_transaction) throw new EngineException(ResultCode.Misuse, "No active transaction.");
        bool published = false;
        bool attempted = false, reported = false;
        try
        {
            if (_dirty is not null && (_dirty.Count != 0 || _pages != _originalPages))
            {
                ValidateIdentity();
                byte[]? scratch = null;
                uint[]? rentedPages = null;
                try
                {
                    if (PageSize < _sectorSize) PreserveSectorNeighbors();
                    // Like pagerWalFrames, update the change counter only if
                    // page 1 participates. Leaf-only WAL commits need no extra
                    // header frame; resizing must still publish the new nPage.
                    if (_dirty.Contains(1) || _pages != _originalPages)
                    {
                        var patch = new CommitHeaderPatch(_pages);
                        // pager_write_changecounter edits the already-writable
                        // page. UndoStore retains captured versions and falls
                        // back when a resident edit cannot fit the undo budget.
                        if (!_dirty.TryPatch(1, patch))
                        {
                            scratch = ArrayPool<byte>.Shared.Rent(PageSize);
                            Span<byte> headerPage = scratch.AsSpan(0, PageSize);
                            if (!_dirty.Read(1, headerPage) && !_cache.TryCopy(1, headerPage)) Load(1, scratch.AsMemory(0, PageSize));
                            patch.Apply(headerPage);
                            _dirty.Write(1, headerPage);
                        }
                    }
                    Span<uint> pages = _dirty.Count <= 128 ? stackalloc uint[_dirty.Count] :
                        (rentedPages = ArrayPool<uint>.Shared.Rent(_dirty.Count)).AsSpan(0, _dirty.Count);
                    _dirty.CopyPages(pages); pages.Sort();
                    ReadOnlyMemory<byte> data = default;
                    for (int i = 0; i < pages.Length; i++)
                    {
                        CheckState();
                        if (!_dirty.TryGetMemory(pages[i], out data))
                        {
                            scratch ??= ArrayPool<byte>.Shared.Rent(PageSize);
                            _dirty.Read(pages[i], scratch.AsSpan(0, PageSize)); data = scratch.AsMemory(0, PageSize);
                        }
                        attempted = true;
                        _wal!.Append(pages[i], data.Span, i == pages.Length - 1 ? _pages : 0);
                        if (pages[i] == 1) _cache.Store(pages[i], data.Span);
                        else
                        {
                            _dirty.TryReference(pages[i], out PageReference validation, create: false);
                            _cache.KeepOrStore(pages[i], data.Span, validation);
                        }
                    }
                    _wal!.Publish(pages[^1], data.Span, _pages);
                }
                finally
                {
                    if (scratch is not null) ArrayPool<byte>.Shared.Return(scratch);
                    if (rentedPages is not null) ArrayPool<uint>.Shared.Return(rentedPages);
                }
                published = true;
                reported = true;
                CommitObserver?.Invoke(true);
            }
            uint frames = _wal?.FrameCount ?? 0;
            if(published){LastCommitFrames=frames;CommitSequence++;}
            Finish(false,retainRead);
            if (!_options.ReadOnly && _options.AutoCheckpointPages > 0 && frames >= _options.AutoCheckpointPages)
            {
                try { LastAutoCheckpoint = Checkpoint(CheckpointMode.Passive); }
                catch (EngineException e) { LastAutoCheckpoint = new(e.Code, frames, 0); }
                catch (VfsException e) { LastAutoCheckpoint = new((ResultCode)e.ResultCode, frames, 0); }
            }
        }
        catch (Exception failure)
        {
            // Capture before Finish clears CommitPublished, including observer
            // exceptions after WAL-index publication. Failed writes are uncertain.
            if (attempted && !reported) CommitObserver?.Invoke(published || _wal?.CommitPublished == true);
            if (published || _wal?.CommitPublished == true)
            {
                try { Finish(false); }
                catch (Exception cleanup) { failure.Data["CleanupFailure"] = cleanup; }
            }
            else _failed = true;
            throw;
        }
    }

    private void PreserveSectorNeighbors()
    {
        // pagerWriteLargeSector journals every co-resident page. WAL keeps
        // these images until checkpoint sync succeeds, so a torn database
        // sector cannot destroy an unchanged neighbor. Delaying expansion
        // until commit preserves the current savepoint/undo versions.
        uint[]? rented = null;
        Span<uint> pages = _dirty!.Count <= 128 ? stackalloc uint[_dirty.Count] :
            (rented = ArrayPool<uint>.Shared.Rent(_dirty.Count)).AsSpan(0, _dirty.Count);
        try
        {
            _dirty.CopyPages(pages);
            pages.Sort();
            long lastSector = -1;
            if (_pages != _originalPages) Protect(1);
            foreach (uint page in pages) Protect(page);

            void Protect(uint page)
            {
                long firstSector = ((long)page - 1) * PageSize / _sectorSize;
                long finalSector = ((long)page * PageSize - 1) / _sectorSize;
                for (long sector = Math.Max(firstSector, lastSector + 1); sector <= finalSector; sector++)
                {
                    uint first = (uint)(sector * _sectorSize / PageSize + 1);
                    uint last = (uint)Math.Min(_pages, ((sector + 1) * _sectorSize - 1) / PageSize + 1);
                    for (uint neighbor = first; neighbor <= last; neighbor++)
                        if (neighbor != ReservedPage && !_dirty.Contains(neighbor) && !_wal!.HasRecoverablePage(neighbor))
                            _dirty.Write(neighbor, BorrowPage(neighbor));
                }
                lastSector = Math.Max(lastSector, finalSector);
            }
        }
        finally { if (rented is not null) ArrayPool<uint>.Shared.Return(rented); }
    }

    public void Rollback()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        Finish(true);
    }

    private readonly struct CommitHeaderPatch(uint pages) : IPagePatch
    {
        public void Validate(int pageSize)
        {
            if (pageSize < 100) throw new ArgumentOutOfRangeException(nameof(pageSize));
        }
        public void Apply(scoped Span<byte> page)
        {
            uint counter = unchecked(WalFormat.Big(page, 24) + 1);
            WalFormat.PutBig(page, 24, counter); WalFormat.PutBig(page, 28, pages);
            WalFormat.PutBig(page, 92, counter); WalFormat.PutBig(page, 96, 3054000);
        }
    }
    private void Finish(bool rollback,bool retainRead=false)
    {
        retainRead=retainRead && !rollback && _reading && !_failed;
        bool retain = (_wal?.SnapshotCacheable ?? true) && !_failed && !(rollback && _dirty is not null &&
            (_dirty.Count != 0 || _pages != _originalPages));
        WalHeader? snapshot = _wal?.Snapshot;
        try
        {
            try
            {
                _wal?.End(rollback,retainRead);
                // pager_end_transaction downgrades after the last reader or
                // writer finishes, never in the locking_mode setter itself.
                if (_exclusive && !_exclusiveRequested && _reading && !retainRead)
                    ConfigureExclusive(false);
            }
            finally
            {
                if (_dirty is not null)
                {
                    // Return private buffers/files at every transaction boundary,
                    // retaining only small empty bookkeeping containers.
                    _dirty.Reset();
                    _idleUndo = _dirty;
                }
            }
        }
        catch
        {
            retain = false;
            throw;
        }
        finally
        {
            if (retain && _reading)
            {
                _cacheSnapshot = snapshot; _cacheSnapshotValid = true;
            }
            else if (!retain)
            {
                _cache.Clear(); _cacheSnapshotValid = false; ImageVersion++;
            }
            _dirty = null; _savepoints.Clear();
            _transaction = _reading = retainRead;
            _failed = false;
            _spillRecovery = null;
            if(retainRead)_originalPages=_pages;
            Volatile.Write(ref _interrupted, false);
        }
    }

    public CheckpointResult Checkpoint(CheckpointMode mode = CheckpointMode.Passive)
        => Checkpoint(mode, batchPages: false);

    // Fresh VACUUM outputs contain long adjacent page runs. Keep their bounded
    // transfer workspace out of ordinary checkpoints and their GC history.
    // Eligibility, locking, synchronization and backfill publication are shared.
    internal CheckpointResult Checkpoint(CheckpointMode mode, bool batchPages)
    {
        CheckState();
        ValidateIdentity();
        if (_transaction) throw new EngineException(ResultCode.Locked, "database table is locked");
        // wal.c checks interruption while copying frames, before publishing
        // backfill. SQL's next VM tick is too late: the checkpoint may already
        // have completed. Cache the delegate for ordinary synchronous pagers;
        // the async facade supplies its connection/progress poll instead.
        return _wal?.Checkpoint(mode, batchPages, CheckpointPoll ??= CheckState) ?? new(ResultCode.Ok, 0, 0);
    }

    private void ValidateIdentity()
    {
        if (_database.HasMoved)
            throw new EngineException(ResultCode.ReadOnlyDatabaseMoved, "The database pathname no longer identifies this open file.")
            { SqlDiagnostic = "attempt to write a readonly database" };
    }

    public void Dispose()
    {
        if (_disposed) return;
        try
        {
            Finish(true);
            if (_wal is not null && !_wal.IsReadOnly && !_ephemeral && _options.CheckpointOnClose && !_database.HasMoved &&
                _database.TryLock(WalFormat.PendingByte, 1, true))
            {
                try
                {
                    if (_database.TryLock(WalFormat.SharedFirst, WalFormat.SharedSize, true))
                    {
                        CheckpointResult result;
                        try { result = _wal.Checkpoint(CheckpointMode.Truncate, poll: CheckpointPoll ??= CheckState); }
                        // sqlite3PagerClose ignores failed close-time backfill,
                        // keeping the WAL for recovery. Explicit Checkpoint
                        // still reports these errors; disposal releases every
                        // handle without deleting the uncheckpointed log.
                        catch (Exception error) when (error is EngineException or VfsException) { return; }
                        if (result.Code == ResultCode.Ok)
                        {
                            _wal.Dispose(); _wal = null;
                            if(!_options.PersistentWal)
                            {
                                _vfs.Delete(Path + "-wal");
                                try { _vfs.Delete(Path + "-shm"); }
                                catch (VfsException error) when (OperatingSystem.IsWindows() && error.NativeError is 32 or 1224)
                                {
                                    // winShmPurge treats deletion as best effort.
                                    // An unrelated handle/mapping may keep SHM
                                    // alive after its WAL is fully checkpointed.
                                }
                                _vfs.SyncDirectory(System.IO.Path.GetDirectoryName(Path) ?? ".");
                            }
                        }
                    }
                }
                finally { _database.Unlock(WalFormat.PendingByte, 1); }
            }
        }
        finally { DisposeStorage(); }
    }

    // Keep resource release separate from the platform-specific exception
    // filters above. RID trimming must not remove these nested finally blocks
    // when it folds the Windows-only shared-memory deletion filter.
    private void DisposeStorage()
    {
        _disposed = true;
        try
        {
            try { _cache.Dispose(); }
            finally
            {
                try { _wal?.Dispose(); }
                finally
                {
                    try { _immutableWal?.Dispose(); }
                    finally
                    {
                        bool deleteTemporary = false;
                        try { deleteTemporary = _deleteOnClose && !_database.HasMoved; }
                        finally { _database.Dispose(); }
                        if (deleteTemporary)
                        {
                            _vfs.Delete(Path); _vfs.Delete(Path + "-wal"); _vfs.Delete(Path + "-shm");
                        }
                    }
                }
            }
        }
        finally{_ownedMemoryVfs?.ReleasePrivateStorage();}
    }
}
