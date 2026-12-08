using PumaDB.Platform;

namespace PumaDB.SqliteParity;

// Observe actual I/O for the original large-payload fixtures. This never
// translates a native cache-miss count into a pretend managed counter.
internal sealed class TclIoReadTracker(IVfs inner) : IVfs
{
    internal long ReadBytes;
    internal long WriteBytes;
    internal long SyncCount;
    internal long FullSyncCount;
    internal Action<string, long, int>? Written;
    internal int SharedMemoryQuantum;
    internal bool ObserveDatabaseMappings;
    internal long DatabaseReadBytes, DatabaseMappings, MaximumMappingEnd;
    internal string? ChunkDatabasePath;
    internal int DatabaseChunkSize;
    private readonly List<File> _trackedFiles = [];
    internal void SizeHint(long length)
    {
        File file = _trackedFiles.Single(f => f.Path == ChunkDatabasePath);
        file.SizeHint(length);
    }
    private readonly Dictionary<string, int> _openFiles = [];
    internal int OpenFileCount => _openFiles.Values.Sum();
    internal long TotalOpenCount;
    internal bool HasTemporaryFile => _openFiles.Keys.Any(path => System.IO.Path.GetFileName(path).StartsWith("pumadb-temp-", StringComparison.Ordinal));
    public IVfsFile Open(string path, bool readOnly = false, bool create = true)
        => Track(inner.Open(path, readOnly, create));
    public IVfsFile OpenNoFollow(string path, bool readOnly = false, bool create = true)
        => Track(inner.OpenNoFollow(path, readOnly, create));
    public IVfsFile OpenRelated(string path, string databasePath, bool readOnly = false, bool create = true)
        => Track(inner.OpenRelated(path, databasePath, readOnly, create));
    private IVfsFile Track(IVfsFile file)
    {
        TotalOpenCount++;
        _openFiles[file.Path] = _openFiles.GetValueOrDefault(file.Path) + 1;
        var tracked = new File(this, file);
        _trackedFiles.Add(tracked);
        return tracked;
    }
    public bool Exists(string path) => inner.Exists(path);
    public void Delete(string path) => inner.Delete(path);
    public void SyncDirectory(string path)
    {
        // WindowsVfs follows os_win.c: this API is a no-op on Windows.
        // Count actual synchronization, as sqlite_sync_count does.
        if (!OperatingSystem.IsWindows()) SyncCount++;
        inner.SyncDirectory(path);
    }
    public void FillRandom(Span<byte> destination) => inner.FillRandom(destination);
    public DateTimeOffset UtcNow => inner.UtcNow;
    public VfsCapabilities Capabilities => inner.Capabilities;

    private sealed class File(TclIoReadTracker owner, IVfsFile file) : IVfsFile
    {
        private bool _disposed;
        public string Path => file.Path;
        public bool HasMoved => file.HasMoved;
        public long Length => file.Length;
        public int SectorSize => file.SectorSize;
        public int Read(long offset, Span<byte> destination)
        {
            int read = file.Read(offset, destination);
            owner.ReadBytes += read;
            if (owner.ObserveDatabaseMappings && !Path.EndsWith("-wal", StringComparison.Ordinal) && !Path.EndsWith("-shm", StringComparison.Ordinal))
                owner.DatabaseReadBytes += read;
            return read;
        }
        public void Write(long offset, ReadOnlySpan<byte> source)
        {
            GrowChunk(checked(offset + source.Length));
            file.Write(offset, source);
            owner.WriteBytes += source.Length;
            owner.Written?.Invoke(Path, offset, source.Length);
        }
        public void WriteGathered(long offset, ReadOnlySpan<byte> first, ReadOnlySpan<byte> second)
        {
            GrowChunk(checked(offset + first.Length + second.Length));
            file.WriteGathered(offset, first, second);
            owner.WriteBytes += first.Length + second.Length;
            owner.Written?.Invoke(Path, offset, first.Length + second.Length);
        }
        private long ChunkExtent(long length) => owner.DatabaseChunkSize > 0 && Path == owner.ChunkDatabasePath
            ? checked((length + owner.DatabaseChunkSize - 1) / owner.DatabaseChunkSize * owner.DatabaseChunkSize)
            : length;
        private void GrowChunk(long length)
        {
            if (owner.DatabaseChunkSize > 0 && Path == owner.ChunkDatabasePath && length > file.Length)
                file.Truncate(ChunkExtent(length));
        }
        internal void SizeHint(long length) => GrowChunk(length);
        public void Truncate(long length) => file.Truncate(ChunkExtent(length));
        public void ResetSharedMemory() => file.ResetSharedMemory();
        public void Sync(bool fullSync = false)
        {
            owner.SyncCount++;
            if (fullSync) owner.FullSyncCount++;
            file.Sync(fullSync);
        }
        public bool TryLock(long offset, long length, bool exclusive) => file.TryLock(offset, length, exclusive);
        public bool TryLockDatabaseShared() => file.TryLockDatabaseShared();
        public VfsLockKind QueryLock(long offset, long length) => file.QueryLock(offset, length);
        public VfsLockKind? QueryExternalLock(long offset, long length) => file.QueryExternalLock(offset, length);
        public void Unlock(long offset, long length) => file.Unlock(offset, length);
        public IVfsMapping Map(long offset, int length, bool writable)
        {
            if(!Path.EndsWith("-shm",StringComparison.Ordinal))
            {
                if (!owner.ObserveDatabaseMappings)
                    throw new InvalidDataException("Payload I/O fixture must not bypass read observation through mapping");
                IVfsMapping mapped = file.Map(offset, length, writable);
                owner.DatabaseMappings++;
                owner.MaximumMappingEnd = Math.Max(owner.MaximumMappingEnd, checked(offset + length));
                return mapped;
            }
            if (writable && owner.SharedMemoryQuantum != 0)
            {
                // wal64k's test_syscall changes the native allocation quantum,
                // not SQL pages. Preserve the actual 32 KiB mapped windows and
                // grow their backing file on the requested 64 KiB boundaries.
                long quantum = owner.SharedMemoryQuantum;
                long extent = checked((offset + length + quantum - 1) / quantum * quantum);
                if (file.Length < extent) file.Truncate(extent);
            }
            return file.Map(offset, length, writable);
        }
        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            try { file.Dispose(); }
            finally
            {
                owner._trackedFiles.Remove(this);
                if (--owner._openFiles[file.Path] == 0) owner._openFiles.Remove(file.Path);
            }
        }
    }
}
