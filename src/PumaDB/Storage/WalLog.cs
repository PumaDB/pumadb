using System.Buffers;
using PumaDB.Core;
using PumaDB.Platform;

namespace PumaDB.Storage;

/// <summary>SQLite-compatible WAL protocol. See upstream wal.c for the lock/format invariants.</summary>
internal sealed class WalLog : IDisposable
{
    private readonly IVfs _vfs;
    private readonly IVfsFile _database;
    private PagerOptions _options;
    private readonly int _pageSize;
    private readonly int _sectorSize;
    private readonly bool _padToSectorBoundary;
    private readonly string _path;
    private IVfsFile? _wal;
    private IVfsFile? _shm;
    private bool _readOnlyShm;
    private bool _readOnlyWal;
    private WalIndex? _index;
    private WalHeader? _snapshot;
    private WriteState? _writing;
    private WriteState? _writeState;
    private uint _minimumFrame;
    private int _reader = -1;
    private bool _writer;
    private bool _headerWritten;
    private bool _truncateOnCommit;
    private bool _directorySynced;
    private bool _tailMayDiffer;
    private bool _disposed;
    private bool _unreliableShm;
    internal bool CommitPublished { get; private set; }
    private uint _checkpointSequence;
    internal uint PageCount => _snapshot?.Pages ?? 0;
    internal bool IsWriting => _writer;
    internal bool IsReadOnly => _options.ReadOnly || _readOnlyShm || _readOnlyWal;
    internal bool? HasExternalReaders
    {
        get
        {
            // os_unix.c:unixFcntlExternalReader queries all five reader bytes.
            // F_GETLK deliberately excludes every connection in this process.
            if (_shm is null) return false;
            var kind = _shm.QueryExternalLock(123, 5);
            return kind.HasValue ? kind.Value != VfsLockKind.None : null;
        }
    }
    internal uint FrameCount => _writing?.Frames ?? _snapshot?.Frames ?? 0;
    // Even a backfilled frame remains recovery evidence until this WAL is
    // reset. BeginWrite holds WRITE and clears the index on a reset, so this
    // check cannot race a checkpoint's restart or reuse an obsolete salt.
    internal bool HasRecoverablePage(uint page) => _writing is { Frames: > 0 } state && Index.Find(page, state.Frames, 1) != 0;
    internal WalHeader? Snapshot => _snapshot;
    internal void ConfigureDurability(Durability durability) => _options = _options with { Durability = durability };
    internal void Configure(PagerOptions options)=>_options=options;
    // A private index reconstructed from an empty WAL has no durable change
    // counter. A transient writer may update/checkpoint/truncate between reads.
    internal bool SnapshotCacheable => !_unreliableShm;
    internal ulong RecoveryVersion { get; private set; }
    private WalIndex Index => _index ?? throw new ObjectDisposedException(nameof(WalLog));

    // SQLite updates the writer's private WalIndexHdr in place. Published
    // headers and savepoints must remain immutable; materialize those only
    // when requested, rather than allocating one header for every frame.
    private sealed class WriteState
    {
        private WalHeader? _snapshot;
        internal uint Change, Frames, Pages, Checksum1, Checksum2, Salt1, Salt2;
        internal int PageSize;
        internal bool BigChecksum;

        internal WriteState(WalHeader header) => Restore(header);
        internal WalHeader Snapshot => _snapshot ??= new(Change, Frames, Pages, PageSize,
            BigChecksum, Checksum1, Checksum2, Salt1, Salt2);
        internal void Restore(WalHeader header)
        {
            Change = header.Change; Frames = header.Frames; Pages = header.Pages;
            PageSize = header.PageSize; BigChecksum = header.BigChecksum;
            Checksum1 = header.Checksum1; Checksum2 = header.Checksum2;
            Salt1 = header.Salt1; Salt2 = header.Salt2;
            _snapshot = header;
        }
        internal void Changed() => _snapshot = null;
    }

    internal WalLog(IVfs vfs, IVfsFile database, int pageSize, PagerOptions options, bool privateMemory = false)
    {
        _vfs = vfs; _database = database; _options = options; _pageSize = pageSize;
        _path = database.Path;
        try
        {
            if (!options.ReadOnly || vfs.Exists(_path + "-wal"))
            {
                try { _wal = vfs.OpenRelated(_path + "-wal", _path, options.ReadOnly, !options.ReadOnly); }
                catch (VfsException error) when (!options.ReadOnly && error.ResultCode == (int)ResultCode.CannotOpen &&
                    (OperatingSystem.IsWindows() ? error.NativeError is 5 or 19 : error.NativeError is 1 or 13 or 30))
                {
                    // os_unix.c:unixOpen reports the directory cause
                    // when a new sidecar cannot be created.
                    // Retrying a missing WAL as read-only would replace that
                    // cause with ENOENT/CANTOPEN. Existing read-only WAL files
                    // still use the ordinary fallback below.
                    if (!OperatingSystem.IsWindows() && error.NativeError == 13 && !vfs.Exists(_path + "-wal"))
                        throw new VfsException((int)ResultCode.ReadOnlyDirectory, error.NativeError,
                            "attempt to write a readonly database");
                    // unixOpen/winOpen may return a read-only WAL even though
                    // the database itself is writable. Preserve reads while
                    // rejecting every writer/checkpoint entry before mutation.
                    _wal = vfs.OpenRelated(_path + "-wal", _path, true, false);
                    _readOnlyWal = true;
                }
            }
            // pager.c:sqlite3SectorSize bounds custom VFS metadata. Cache it
            // once; ordinary commits retain the built-in 4 KiB geometry.
            int sectorSize = _wal?.SectorSize ?? 4096;
            _sectorSize = sectorSize < 32 ? 512 : Math.Min(sectorSize, 65536);
            // sqlite3WalOpen takes PSOW from the main file, not the WAL file.
            _padToSectorBoundary = !(options.PowerSafeOverwrite ?? database.PowerSafeOverwrite);
            bool writable = true;
            try { _shm = vfs.OpenRelated(_path + "-shm", _path, false, true); }
            catch (Exception e) when (e is UnauthorizedAccessException || e is VfsException denied &&
                (options.ReadOnly || denied.ResultCode == (int)ResultCode.CannotOpen &&
                    (OperatingSystem.IsWindows() ? denied.NativeError is 5 or 19 : denied.NativeError is 1 or 13 or 30)))
            {
                writable = false;
                _readOnlyShm = true;
                if (!vfs.Exists(_path + "-shm"))
                {
                    if (_wal is null && !OperatingSystem.IsWindows() && e is VfsException permission &&
                        permission.ResultCode == (int)ResultCode.CannotOpen && permission.NativeError == 13)
                        throw new VfsException((int)ResultCode.ReadOnlyDirectory, permission.NativeError,
                            "attempt to write a readonly database");
                    throw new EngineException(ResultCode.CannotOpen, "unable to open database file", e);
                }
                _shm = vfs.OpenRelated(_path + "-shm", _path, true, false);
            }
            // unixLockSharedMemory: distinguish an existing shared DMS owner from
            // an initializer. Falling from failed EXCLUSIVE to SHARED is a crash race.
            int retry = 0;
            while (true)
            {
                var kind = _shm.QueryLock(128, 1);
                if (kind == VfsLockKind.Exclusive)
                {
                    if (options.BusyHandler?.Invoke(retry++) == true) continue;
                    throw new EngineException(ResultCode.Busy, "WAL shared memory is being initialized.");
                }
                if (kind == VfsLockKind.None)
                {
                    if (!writable)
                    {
                        // Do not take DMS: that would incorrectly tell a future
                        // writer the stale index was initialized by a live owner.
                        // Each read builds a private index under READ0 instead.
                        _unreliableShm = true;
                        return;
                    }
                    if (!_shm.TryLock(128, 1, true))
                    {
                        if (options.BusyHandler?.Invoke(retry++) == true) continue;
                        throw new EngineException(ResultCode.Busy, "WAL initialization raced another opener.");
                    }
                    _shm.ResetSharedMemory();
                }
                if (_shm.TryLock(128, 1, false)) break;
                if (kind == VfsLockKind.None) _shm.Unlock(128, 1);
                if (options.BusyHandler?.Invoke(retry++) != true)
                    throw new EngineException(ResultCode.Busy, "WAL deadman lock is busy.");
            }
            // walIndexPageRealloc uses WAL_HEAPMEMORY_MODE when no independent
            // connection shares this index. Private memory pagers have that
            // ownership guarantee; rent only the 32 KiB blocks actually used.
            _index = new WalIndex(_shm, writable, privateMemory);
            // SQLite encounters this contention on the first read after the
            // busy handler is installed. Our eager Open must honor it too.
            while (true)
            {
                try { GetHeader(); break; }
                catch (EngineException e) when (e.Code is ResultCode.Busy or ResultCode.BusyRecovery)
                {
                    // walTryBeginRead probes RECOVER after a failed header read.
                    // Eager Open must also expose an I/O failure from that probe,
                    // before consulting the busy handler or returning contention.
                    if (Lock(2, false)) Unlock(2);
                    if (options.BusyHandler?.Invoke(retry++) == true) continue;
                    throw new EngineException(e.Code, Api.EngineInfo.ErrorString(e.Code), e);
                }
            }
        }
        catch { Dispose(); throw; }
    }

    private bool Lock(int slot, bool exclusive, bool busy = false)
    {
        int retry = 0;
        return Lock(slot, exclusive, busy, ref retry);
    }
    private bool Lock(int slot, bool exclusive, bool busy, ref int retry)
    {
        do
        {
            if (_shm!.TryLock(120 + slot, 1, exclusive)) return true;
        } while (busy && (_options.BusyHandler?.Invoke(retry++) ?? false));
        return false;
    }
    private void Unlock(int slot) => _shm!.Unlock(120 + slot, 1);

    private WalHeader GetHeader(bool writerHeld = false, bool checkpointHeld = false)
    {
        var header = Index.ReadHeader();
        if (header is not null) return Validate(header);
        if (!Index.Writable)
        {
            // A writer may be halfway through publishing the two header copies.
            // Establish that publication finished before diagnosing corruption.
            if (!Lock(0, false)) throw new EngineException(ResultCode.Busy, "A writer is publishing the WAL index.");
            try
            {
                header = Index.ReadHeader();
                if (header is not null) return Validate(header);
                throw new EngineException(ResultCode.ReadOnlyRecovery, "WAL-index recovery requires writable shared memory.");
            }
            finally { Unlock(0); }
        }
        bool own = writerHeld;
        if (!own && !Lock(0, true)) throw new EngineException(ResultCode.BusyRecovery, "database is locked");
        try
        {
            header = Index.ReadHeader();
            if (header is not null) return Validate(header);
            bool ckpt = checkpointHeld;
            if (!ckpt && !Lock(1, true)) throw new EngineException(ResultCode.BusyRecovery, "database is locked");
            try
            {
                if (!Lock(2, true)) throw new EngineException(ResultCode.BusyRecovery, "database is locked");
                try
                {
                    // walIndexReadHdr sets pChanged even if recovery produces
                    // identical header bytes (including an empty WAL). A file
                    // swap under a superlock may have replaced every page.
                    RecoveryVersion++;
                    if (_wal is null && _vfs.Exists(_path + "-wal")) _wal = _vfs.OpenRelated(_path + "-wal", _path, _options.ReadOnly, false);
                    using (var rebuild = Index.BeginRebuild())
                    {
                        header = Scan(_wal, _pageSize, rebuild.Append, out _checkpointSequence);
                        rebuild.Finish();
                    }
                    Index.Cleanup(header.Frames);
                    Index.WriteRecoveredHeader(header, _options.Observer);
                    Index.Set(96, 0); Index.Set(128, header.Frames); Index.Set(100, 0);
                    for (int i = 1; i < 5; i++)
                    {
                        if (!Lock(3 + i, true)) continue;
                        try { Index.Set(100 + i * 4, i == 1 && header.Frames > 0 ? header.Frames : uint.MaxValue); }
                        finally { Unlock(3 + i); }
                    }
                    if (header.Pages != 0) Api.EngineInfo.LogWalRecovery(header.Frames, _path);
                    return Validate(header);
                }
                finally { Unlock(2); }
            }
            finally { if (!ckpt) Unlock(1); }
        }
        finally { if (!own) Unlock(0); }
    }

    private WalHeader Validate(WalHeader header)
    {
        if (header.Frames == uint.MaxValue || header.Pages > DatabaseConstants.MaximumPageCount)
            throw new EngineException(ResultCode.Corrupt, "WAL frame or database page count is outside the format limits.");
        if (header.Frames > 0 && (header.PageSize != _pageSize || header.Pages == 0))
            throw new EngineException(ResultCode.Corrupt, "WAL page size or committed database size is invalid.");
        return header;
    }

    // A partial/invalid tail is uncommitted. The last valid commit wins, even
    // when later complete-looking frames have invalid salts or checksums.
    internal static WalHeader Scan(IVfsFile? wal, int pageSize, Action<uint, uint>? append, out uint checkpointSequence)
    {
        checkpointSequence = 0;
        if (wal is null) return EmptyHeader(pageSize);
        long walLength = wal.Length;
        if (walLength < 32) return EmptyHeader(pageSize);
        Span<byte> header = stackalloc byte[32];
        if (wal.Read(0, header) != 32) throw new EngineException(ResultCode.IoErrorShortRead, "WAL header read was unexpectedly short.");
        uint magic = WalFormat.Big(header, 0);
        uint size = WalFormat.Big(header, 8);
        if ((magic & 0xfffffffe) != WalFormat.Magic || size < 512 || size > 65536 || (size & (size - 1)) != 0) return EmptyHeader(pageSize);
        bool big = (magic & 1) != 0;
        var sum = WalFormat.Checksum(header[..24], big);
        if (sum != (WalFormat.Big(header, 24), WalFormat.Big(header, 28))) return EmptyHeader(pageSize);
        if (WalFormat.Big(header, 4) != WalFormat.Version) throw new EngineException(ResultCode.CannotOpen, "unable to open database file");
        if (size != pageSize) throw new EngineException(ResultCode.Corrupt, "Database and WAL page sizes differ.");
        checkpointSequence = WalFormat.Big(header, 12);
        uint salt1 = WalFormat.Big(header, 16), salt2 = WalFormat.Big(header, 20);
        uint committedFrames = 0, committedPages = 0, committedChecksum1 = 0, committedChecksum2 = 0;
        byte[] frame = new byte[pageSize + 24];
        long available = (walLength - 32) / frame.Length;
        if (available > uint.MaxValue - 1) throw new EngineException(ResultCode.TooBig, "WAL frame count exceeds the format limit.");
        for (uint i = 1; i <= available; i++)
        {
            if (wal.Read(WalFormat.FrameOffset(i, pageSize), frame) != frame.Length)
                throw new EngineException(ResultCode.IoErrorShortRead, "WAL frame read was unexpectedly short.");
            uint page = WalFormat.Big(frame, 0), pages = WalFormat.Big(frame, 4);
            if (page == 0 || page == uint.MaxValue || WalFormat.Big(frame, 8) != salt1 || WalFormat.Big(frame, 12) != salt2) break;
            sum = WalFormat.Checksum(frame.AsSpan(0, 8), big, sum.Item1, sum.Item2);
            sum = WalFormat.Checksum(frame.AsSpan(24), big, sum.Item1, sum.Item2);
            if (sum != (WalFormat.Big(frame, 16), WalFormat.Big(frame, 20))) break;
            append?.Invoke(i, page);
            if (pages != 0)
            {
                if (pages == uint.MaxValue) break;
                committedFrames = i; committedPages = pages;
                committedChecksum1 = sum.Item1; committedChecksum2 = sum.Item2;
            }
        }
        return new WalHeader(0, committedFrames, committedPages, pageSize, big,
            committedChecksum1, committedChecksum2, salt1, salt2);
    }

    private static WalHeader EmptyHeader(int pageSize) => new(0, 0, 0, pageSize, false, 0, 0, 0, 0);

    internal void BeginRead(bool forceWal = false)
    {
        if (_reader >= 0) return;
        for (int attempt = 0; attempt < 100; attempt++)
        {
            // walTryBeginRead yields after five publication races, then
            // backs off with a bounded quadratic delay. This is a protocol
            // retry, independent of the caller's busy handler.
            if (attempt >= 5)
            {
                if (attempt < 9) Thread.Yield();
                else Thread.Sleep(((attempt - 8) * (attempt - 8) * 39 + 999) / 1000);
            }
            if (_unreliableShm)
            {
                if (TryBeginUnreliableRead()) return;
                if (_unreliableShm) { Thread.Yield(); continue; }
            }
            WalHeader header;
            try { header = GetHeader(_writer); }
            catch (EngineException error) when (error.Code is ResultCode.Busy or ResultCode.BusyRecovery)
            {
                // A mismatched header plus a held WRITE byte often means
                // publication, not recovery. Native probes RECOVER before
                // distinguishing WAL_RETRY from SQLITE_BUSY_RECOVERY.
                if (!Lock(2, false))
                    throw new EngineException(ResultCode.BusyRecovery, "database is locked");
                Unlock(2);
                continue;
            }
            if (!forceWal && Index.Get(96) == header.Frames && Lock(3, false))
            {
                WalIndex.Barrier();
                if (header == Index.ReadHeader()) { _snapshot = header; _reader = 0; _minimumFrame = header.Frames + 1; return; }
                Unlock(3); continue;
            }
            uint mark = 0; int slot = 0;
            for (int i = 1; i < 5; i++)
            {
                uint value = Index.Get(100 + i * 4);
                if (value <= header.Frames && value >= mark) { mark = value; slot = i; }
            }
            if (Index.Writable && (slot == 0 || mark < header.Frames))
            {
                for (int i = 1; i < 5; i++)
                {
                    if (!Lock(3 + i, true)) continue;
                    Index.Set(100 + i * 4, header.Frames); Unlock(3 + i);
                    slot = i; mark = header.Frames; break;
                }
            }
            if (slot == 0 && !Index.Writable)
                throw new EngineException(ResultCode.ReadOnlyCannotInitialize, "Read-only shared memory has no usable read mark.");
            if (slot == 0 || !Lock(3 + slot, false)) continue;
            uint minimum = Index.Get(96) + 1;
            WalIndex.Barrier();
            if (Index.Get(100 + slot * 4) == mark && header == Index.ReadHeader())
            {
                _snapshot = header; _reader = slot; _minimumFrame = minimum;
                if (_wal is null && header.Frames > 0) _wal = _vfs.OpenRelated(_path + "-wal", _path, _options.ReadOnly, false);
                return;
            }
            Unlock(3 + slot);
        }
        throw new EngineException(ResultCode.Protocol, "locking protocol");
    }

    private bool TryBeginUnreliableRead()
    {
        // walBeginShmUnreliable discards its private index on WAL_RETRY,
        // including a busy READ0, so the next attempt can discover a live
        // writer's initialized index. Recheck DMS before READ0 here: a
        // checkpoint can hold READ0 while a perfectly usable WAL read mark
        // is available. Waiting for READ0 would deadlock a reader callback.
        if (_shm!.QueryLock(128, 1) == VfsLockKind.Shared && _shm.TryLock(128, 1, false))
        {
            _index?.Dispose();
            _index = new WalIndex(_shm, writable: false);
            _unreliableShm = false;
            return false;
        }
        if (!Lock(3, false)) return false;
        _reader = 0;
        bool accepted = false;
        try
        {
            VfsLockKind kind = _shm!.QueryLock(128, 1);
            if (kind == VfsLockKind.Exclusive) return false;
            if (kind == VfsLockKind.Shared)
            {
                if (!_shm.TryLock(128, 1, false)) return false;
                _index?.Dispose();
                _index = new WalIndex(_shm, writable: false);
                _unreliableShm = false;
                return false; // Release READ0 and use the reliable index/read marks.
            }

            // This is walBeginShmUnreliable with READ0 acquired before the scan.
            // No DMS owner exists at this point. A subsequent writer must first
            // rebuild the real index with nBackfill=0; our READ0 then prevents
            // checkpoints, reset and reuse. Old committed frames cannot change.
            // Capture file length once in Scan; concurrent appends are harmless.
            // Never map the real SHM here: a new writer is allowed to truncate it.
            _index?.Dispose();
            _index = new WalIndex(_shm, writable: true, privateMemory: true);
            if (_wal is null && _vfs.Exists(_path + "-wal")) _wal = _vfs.OpenRelated(_path + "-wal", _path, true, false);
            WalHeader header = Scan(_wal, _pageSize, Index.Append, out _checkpointSequence);
            Index.Cleanup(header.Frames);
            Index.WriteHeader(header);
            _snapshot = Validate(header);
            _minimumFrame = 1;
            accepted = true;
            return true;
        }
        finally
        {
            if (!accepted)
            {
                _reader = -1;
                try { Unlock(3); }
                finally
                {
                    if (_unreliableShm) { _index?.Dispose(); _index = null; }
                }
            }
        }
    }

    internal bool ReadPage(uint page, Span<byte> target)
    {
        if (_snapshot is null) throw new EngineException(ResultCode.Misuse, "Begin a read transaction first.");
        if (_reader == 0 && !_unreliableShm) return false;
        uint frame = Index.Find(page, _snapshot.Frames, _minimumFrame);
        if (frame == 0) return false;
        ReadFrame(frame, target);
        return true;
    }

    private void ReadFrame(uint frame, Span<byte> target)
    {
        if (_wal is null || _wal.Read(WalFormat.FrameOffset(frame, _pageSize) + 24, target) != _pageSize)
            throw new EngineException(ResultCode.IoErrorShortRead, "WAL frame is truncated.");
    }

    internal void BeginWrite(bool busy = true)
    {
        // WAL_SHM_RDONLY prevents writes even when the main database opened
        // read/write. A private recovery index is writable memory, not a
        // writable shared index, so retain the original sidecar access mode.
        if (IsReadOnly) throw new EngineException(ResultCode.ReadOnly, "attempt to write a readonly database");
        BeginRead();
        if (_writer) return;
        if (!Lock(0, true, busy)) throw new EngineException(ResultCode.Busy, "database is locked");
        _writer = true;
        CommitPublished = false;
        try
        {
            if (_snapshot != GetHeader(true)) throw new EngineException(ResultCode.BusySnapshot, "database is locked");
            if (_reader == 0)
            {
                if (_snapshot!.Frames > 0 && Index.Get(96) == _snapshot.Frames && LockReaders())
                {
                    try { ResetHeader(_snapshot); }
                    finally { UnlockReaders(); }
                }
                Unlock(3); _reader = -1;
                BeginRead(true);
            }
            _writing = _writeState ??= new WriteState(_snapshot!);
            _writing.Restore(_snapshot!);
            _headerWritten = _writing!.Frames > 0;
            _tailMayDiffer = false;
        }
        catch { _writer = false; Unlock(0); throw; }
    }

    private bool LockReaders(bool busy = false)
    {
        int retry = 0;
        return LockReaders(busy, ref retry);
    }
    private bool LockReaders(bool busy, ref int retry)
    {
        int acquired = 0;
        for (int i = 1; i < 5; i++)
        {
            bool locked;
            try { locked = Lock(3 + i, true, busy, ref retry); }
            catch (Exception failure)
            {
                // The VFS may report an error after the operation took effect.
                // This group never owns a slot before acquisition, so attempting
                // to release the current slot is safe in either outcome.
                try { UnlockReaderSlots(acquired + 1); }
                catch (Exception cleanup) { failure.Data["ReadLockCleanupFailure"] = cleanup; }
                throw;
            }
            if (locked) { acquired++; continue; }
            UnlockReaderSlots(acquired);
            return false;
        }
        return true;
    }
    private void UnlockReaders() => UnlockReaderSlots(4);

    private void UnlockReaderSlots(int count)
    {
        Exception? firstFailure = null;
        for (int i = 1; i <= count; i++)
        {
            try { Unlock(3 + i); }
            catch (Exception failure)
            {
                if (firstFailure is null) firstFailure = failure;
                else firstFailure.Data[$"AdditionalUnlockFailure{i}"] = failure;
            }
        }
        if (firstFailure is not null)
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(firstFailure).Throw();
    }

    private void ResetHeader(WalHeader header)
    {
        Span<byte> salt = stackalloc byte[4]; _vfs.FillRandom(salt);
        _checkpointSequence++;
        header = header with { Frames = 0, Salt1 = unchecked(header.Salt1 + 1), Salt2 = WalFormat.Big(salt, 0) };
        Index.WriteHeader(header);
        Index.Set(96, 0); Index.Set(128, 0); Index.Set(104, 0);
        for (int i = 2; i < 5; i++) Index.Set(100 + i * 4, uint.MaxValue);
        _options.Observer?.Invoke("wal-reset");
    }

    private void WriteWalHeader()
    {
        if (_wal is null) _wal = _vfs.OpenRelated(_path + "-wal", _path);
        Span<byte> bytes = stackalloc byte[32]; bytes.Clear();
        WalFormat.PutBig(bytes, 0, WalFormat.Magic); WalFormat.PutBig(bytes, 4, WalFormat.Version);
        WalFormat.PutBig(bytes, 8, (uint)_pageSize); WalFormat.PutBig(bytes, 12, _checkpointSequence);
        if (_writing!.Salt1 == 0 && _writing.Salt2 == 0) _vfs.FillRandom(bytes.Slice(16, 8));
        else { WalFormat.PutBig(bytes, 16, _writing.Salt1); WalFormat.PutBig(bytes, 20, _writing.Salt2); }
        var sum = WalFormat.Checksum(bytes[..24], false);
        WalFormat.PutBig(bytes, 24, sum.Item1); WalFormat.PutBig(bytes, 28, sum.Item2);
        _tailMayDiffer = true;
        _wal.Write(0, bytes);
        // Header synchronization is required in BOTH modes before reusing WAL
        // sectors, independent of whether this transaction synchronizes at commit.
        _wal.Sync(_options.CheckpointFullFileSync || _options.FullFileSync);
        if (!_directorySynced)
        {
            // Like unixSync's UNIXFILE_DIRSYNC flag, the directory entry needs
            // one successful sync per open file, not one per WAL restart.
            _vfs.SyncDirectory(System.IO.Path.GetDirectoryName(_path) ?? ".");
            _directorySynced = true;
        }
        _options.Observer?.Invoke("wal-header-synced");
        _writing.PageSize = _pageSize; _writing.BigChecksum = false;
        _writing.Salt1 = WalFormat.Big(bytes, 16); _writing.Salt2 = WalFormat.Big(bytes, 20);
        _writing.Checksum1 = sum.Item1; _writing.Checksum2 = sum.Item2;
        _writing.Changed();
        _headerWritten = true;
        _truncateOnCommit = true;
    }

    internal void Append(uint page, ReadOnlySpan<byte> data, uint commitPages = 0)
    {
        WorkDiagnostics.Count(WorkCounter.WalFrames);
        if (!_writer || _writing is null) throw new EngineException(ResultCode.Misuse, "No WAL write transaction.");
        if (data.Length != _pageSize) throw new ArgumentException("Incorrect page length.");
        if (_writing.Frames == uint.MaxValue - 1) throw new EngineException(ResultCode.Full, "WAL frame limit.");
        if (!_headerWritten) WriteWalHeader();
        Span<byte> header = stackalloc byte[24];
        WalFormat.PutBig(header, 0, page); WalFormat.PutBig(header, 4, commitPages);
        WalFormat.PutBig(header, 8, _writing.Salt1); WalFormat.PutBig(header, 12, _writing.Salt2);
        var sum = WalFormat.Checksum(header[..8], _writing.BigChecksum, _writing.Checksum1, _writing.Checksum2);
        sum = WalFormat.Checksum(data, _writing.BigChecksum, sum.Item1, sum.Item2);
        WalFormat.PutBig(header, 16, sum.Item1); WalFormat.PutBig(header, 20, sum.Item2);
        uint frame = _writing.Frames + 1;
        long offset = WalFormat.FrameOffset(frame, _pageSize);
        // A VFS/observer can fail after writing bytes but before the frame count
        // advances. Rollback must still remove that potentially committed tail.
        _tailMayDiffer = true;
        if (_options.Observer is null) _wal!.WriteGathered(offset, header, data);
        else
        {
            // Crash/fault observers retain the exact header/page boundaries.
            _wal!.Write(offset, header); _options.Observer.Invoke("frame-header-written");
            _wal.Write(offset + 24, data); _options.Observer.Invoke("frame-written");
        }
        Index.Append(frame, page);
        _writing.Frames = frame; _writing.Checksum1 = sum.Item1; _writing.Checksum2 = sum.Item2;
        if (commitPages != 0) _writing.Pages = commitPages;
        _writing.Changed();
        _tailMayDiffer = false;
    }

    internal WalHeader Savepoint => _writing?.Snapshot ?? throw new EngineException(ResultCode.Misuse, "No write transaction.");
    internal void Restore(WalHeader savepoint)
    {
        if (!_writer || _writing is null) throw new EngineException(ResultCode.Misuse, "No write transaction.");
        bool tailChanged = _tailMayDiffer || _writing.Frames != savepoint.Frames;
        _writing.Restore(savepoint);
        if (!tailChanged) return;
        // Keep the flag set if cleanup or truncation fails, so retry cannot
        // mistake the restored in-memory frame count for a clean on-disk tail.
        _tailMayDiffer = true;
        Index.Cleanup(savepoint.Frames);
        if (_wal is not null) _wal.Truncate(WalFormat.FrameOffset(savepoint.Frames + 1, _pageSize));
        _headerWritten = savepoint.Frames > 0;
        _tailMayDiffer = false;
    }

    internal void Publish(uint lastPage, ReadOnlySpan<byte> lastData, uint pages)
    {
        if (_writing is null || _writing.Frames == 0) throw new EngineException(ResultCode.Misuse, "No committed frame.");
        if (_options.Durability == Durability.Full)
        {
            // Repeated commit frames protect a previously acknowledged transaction
            // from a later torn write sharing its last sector (walFrames padding).
            if (_padToSectorBoundary)
            {
                long end = WalFormat.FrameOffset(_writing.Frames + 1, _pageSize);
                long syncBoundary = checked((end + _sectorSize - 1) / _sectorSize * _sectorSize);
                while (WalFormat.FrameOffset(_writing.Frames + 1, _pageSize) < syncBoundary) Append(lastPage, lastData, pages);
            }
            _wal!.Sync(_options.FullFileSync); _options.Observer?.Invoke("commit-synced");
        }
        if (_options.JournalSizeLimit >= 0 && _truncateOnCommit)
        {
            // wal.c:walFrames limits a restarted WAL only after its first
            // commit. Truncating before the new header is durable can leave
            // an old valid commit prefix that overwrites checkpointed pages
            // during crash recovery. Never cut new frames or FULL padding.
            long limit = Math.Max(_options.JournalSizeLimit, WalFormat.FrameOffset(_writing.Frames + 1, _pageSize));
            try { if (_wal!.Length > limit) _wal.Truncate(limit); }
            catch (VfsException error)
            {
                Api.EngineInfo.Log((ResultCode)error.ResultCode, "cannot limit WAL size: " + _path + "-wal");
            }
            catch (EngineException error) when (error.Code == ResultCode.NoMemory)
            {
                // The native helper uses sqlite3BeginBenignMalloc. Retain a
                // successful commit if the optional size cap cannot allocate.
                Api.EngineInfo.Log(error.Code, "cannot limit WAL size: " + _path + "-wal");
            }
            _truncateOnCommit = false;
        }
        _writing.Change = unchecked(_writing.Change + 1);
        _writing.Changed();
        WalHeader published = _writing.Snapshot;
        Index.WriteHeader(published);
        _snapshot = published;
        CommitPublished = true;
        _options.Observer?.Invoke("commit-published");
    }

    internal void End(bool rollback,bool retainRead=false)
    {
        try
        {
            if (_writer && rollback && _snapshot is not null) Restore(_snapshot);
        }
        finally
        {
            bool writer = _writer;
            int reader = _reader;
            // wal.c ends the writer independently of still-active readers.
            // Keep the existing read mark: it protects the published snapshot
            // from external checkpoints without an unlock/reacquire race.
            retainRead=retainRead && !rollback && reader>=0;
            _writer = false;
            if(!retainRead){_reader = -1;_snapshot = null;}
            _writing = null;
            CommitPublished = false;
            try { if (writer) Unlock(0); }
            finally
            {
                try { if (reader >= 0 && !retainRead) Unlock(3 + reader); }
                finally
                {
                    if (_unreliableShm && !retainRead) { _index?.Dispose(); _index = null; }
                }
            }
        }
    }

    internal CheckpointResult Checkpoint(CheckpointMode mode, bool batchPages = false, Action? poll = null)
    {
        if (!Enum.IsDefined(mode)) throw new ArgumentOutOfRangeException(nameof(mode));
        if (_writer || _reader >= 0) throw new EngineException(ResultCode.Locked, "End this connection's transaction before checkpointing.");
        if (IsReadOnly || !Index.Writable) throw new EngineException(ResultCode.ReadOnly, "attempt to write a readonly database");
        if (mode == CheckpointMode.Noop)
        {
            try
            {
                var current = GetHeader();
                return new(ResultCode.Ok, current.Frames, Index.Get(96));
            }
            catch (EngineException e) when (e.Code is ResultCode.Busy or ResultCode.BusyRecovery)
            { return new(ResultCode.Busy, 0, 0) { HasFrameCounts = false }; }
        }
        if (!Lock(1, true)) return new(ResultCode.Busy, 0, 0) { HasFrameCounts = false };
        bool writer = false;
        // sqlite3Checkpoint resets the busy count once for the operation.
        // Each subsequent writer/read-mark/restart wait advances that count.
        int retry = 0;
        try
        {
            bool incomplete = false;
            if (mode > CheckpointMode.Passive)
            {
                writer = Lock(0, true, true, ref retry);
                incomplete = !writer;
            }
            WalHeader h;
            try { h = GetHeader(writer, true); }
            catch (EngineException e) when (e.Code is ResultCode.Busy or ResultCode.BusyRecovery)
            { return new(ResultCode.Busy, 0, 0) { HasFrameCounts = false }; }
            uint frames = h.Frames;
            _options.Observer?.Invoke("checkpoint-header-read");
            uint safe = frames;
            for (int i = 1; i < 5; i++)
            {
                uint mark = Index.Get(100 + i * 4);
                if (mark >= safe) continue;
                if (Lock(3 + i, true, writer, ref retry))
                {
                    Index.Set(100 + i * 4, i == 1 ? safe : uint.MaxValue); Unlock(3 + i);
                }
                else safe = Math.Min(safe, mark);
            }
            if (Index.Get(96) < safe && Lock(3, true, writer, ref retry))
            {
                try
                {
                    _options.Observer?.Invoke("checkpoint-read0-locked");
                    var live = Index.ReadHeader();
                    // Upstream 2026 WAL-reset race fix: reread salts AFTER locking
                    // read-0; a writer may reset between header read and this lock.
                    if (live is not null && live.Salt1 == h.Salt1 && live.Salt2 == h.Salt2)
                    {
                        long requestedSize = (long)h.Pages * _pageSize;
                        if (_database.Length + 65536L + (long)frames * _pageSize < requestedSize)
                            throw new EngineException(ResultCode.Corrupt, "WAL database growth exceeds the available page images.");
                        Index.Set(128, safe);
                        _wal ??= _vfs.OpenRelated(_path + "-wal", _path, false, false);
                        _wal.Sync(_options.CheckpointFullFileSync || _options.FullFileSync);
                        _options.Observer?.Invoke("checkpoint-wal-synced");
                        uint backfill = Index.Get(96);
                        if (batchPages && _options.Observer is null) CopyCheckpointRuns(frames, safe, h.Pages, backfill, poll);
                        else if (frames - backfill > 32) CopyCheckpointOrdered(frames, safe, h.Pages, backfill, poll);
                        else
                        {
                            // Ordinary checkpoints and fault/crash observers
                            // retain their exact single-page copy boundaries.
                            var seen = new HashSet<uint>();
                            byte[] buffer = new byte[_pageSize];
                            for (uint frame = frames; frame > backfill; frame--)
                            {
                                poll?.Invoke();
                                uint page = Index.PageNumber(frame);
                                if (!seen.Add(page) || frame > safe || page > h.Pages) continue;
                                if (page == 0) throw new EngineException(ResultCode.Corrupt, "Invalid WAL-index page number.");
                                ReadFrame(frame, buffer);
                                _database.Write(((long)page - 1) * _pageSize, buffer);
                                _options.Observer?.Invoke("checkpoint-page-written");
                            }
                        }
                        if (safe == Index.ReadHeader()?.Frames)
                        {
                            _database.Truncate((long)h.Pages * _pageSize);
                            _database.Sync(_options.CheckpointFullFileSync || _options.FullFileSync);
                            _options.Observer?.Invoke("checkpoint-database-synced");
                        }
                        Index.Set(96, safe);
                    }
                }
                finally { Unlock(3); }
            }
            uint done = Index.Get(96);
            if (mode > CheckpointMode.Passive && done < frames) incomplete = true;
            if (!incomplete && mode >= CheckpointMode.Restart)
            {
                if (!LockReaders(true, ref retry)) incomplete = true;
                else
                {
                    try
                    {
                        if (mode == CheckpointMode.Truncate)
                        {
                            ResetHeader(h); _wal?.Truncate(0);
                            frames = done = 0;
                        }
                    }
                    finally { UnlockReaders(); }
                }
            }
            return new(incomplete ? ResultCode.Busy : ResultCode.Ok, frames, done);
        }
        finally
        {
            try { if (writer) Unlock(0); }
            finally { Unlock(1); }
        }
    }

    private void CopyCheckpointOrdered(uint frames, uint safe, uint pages, uint backfill, Action? poll)
    {
        // walIteratorNext returns pages in database order. Large ordinary
        // backfills should likewise write forward instead of following the
        // reverse WAL scan. Small checkpoints retain their allocation profile.
        // Keep the newest frame even when it is above the safe reader boundary:
        // copying an older image of that page would overwrite a pinned snapshot.
        int capacity = checked((int)Math.Min(frames - backfill, pages));
        ulong[] ordered = ArrayPool<ulong>.Shared.Rent(capacity);
        try
        {
            var seen = new HashSet<uint>();
            int count = 0;
            for (uint frame = frames; frame > backfill; frame--)
            {
                poll?.Invoke();
                uint page = Index.PageNumber(frame);
                if (!seen.Add(page) || frame > safe || page > pages) continue;
                if (page == 0) throw new EngineException(ResultCode.Corrupt, "Invalid WAL-index page number.");
                ordered[count++] = ((ulong)page << 32) | frame;
            }
            Span<ulong> selected = ordered.AsSpan(0, count);
            selected.Sort();
            byte[] buffer = new byte[_pageSize];
            foreach (ulong entry in selected)
            {
                poll?.Invoke();
                ReadFrame((uint)entry, buffer);
                _database.Write(((long)(entry >> 32) - 1) * _pageSize, buffer);
                _options.Observer?.Invoke("checkpoint-page-written");
            }
        }
        finally { ArrayPool<ulong>.Shared.Return(ordered); }
    }

    private void CopyCheckpointRuns(uint frames,uint safe,uint pages,uint backfill,Action? poll)
    {
        // walCheckpoint selects the latest eligible image of each page. Keep
        // that selection/order, combining only adjacent frames whose page
        // numbers are adjacent too. A bounded scratch buffer includes frame
        // headers; compacting them out permits one contiguous main-file write.
        // Backfill advances only after every write and required sync succeeds.
        int capacity=Math.Max(1,Math.Min((int)Math.Min(int.MaxValue,frames-backfill),65536/(_pageSize+24)));
        byte[] buffer=ArrayPool<byte>.Shared.Rent(capacity*_pageSize+(capacity-1)*24);
        var seen=new HashSet<uint>();uint lowFrame=0,lowPage=0;int count=0;
        try
        {
            for(uint frame=frames;frame>backfill;frame--)
            {
                poll?.Invoke();
                uint page=Index.PageNumber(frame);
                if(!seen.Add(page) || frame>safe || page>pages)continue;
                if(page==0)throw new EngineException(ResultCode.Corrupt,"Invalid WAL-index page number.");
                if(count!=0 && (count==capacity || frame+1!=lowFrame || page+1!=lowPage))Flush();
                lowFrame=frame;lowPage=page;count++;
            }
            Flush();
        }
        finally{ArrayPool<byte>.Shared.Return(buffer,clearArray:true);}

        void Flush()
        {
            if(count==0)return;
            int length=count*_pageSize+(count-1)*24;
            if(_wal!.Read(WalFormat.FrameOffset(lowFrame,_pageSize)+24,buffer.AsSpan(0,length))!=length)
                throw new EngineException(ResultCode.IoErrorShortRead,"WAL frame read was unexpectedly short.");
            for(int i=1;i<count;i++)buffer.AsSpan(i*(_pageSize+24),_pageSize).CopyTo(buffer.AsSpan(i*_pageSize,_pageSize));
            _database.Write(((long)lowPage-1)*_pageSize,buffer.AsSpan(0,count*_pageSize));count=0;
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        try { End(true); }
        finally
        {
            try { _index?.Dispose(); }
            finally { try { _shm?.Dispose(); } finally { _wal?.Dispose(); } }
        }
    }
}
