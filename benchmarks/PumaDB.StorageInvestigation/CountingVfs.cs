using PumaDB.Platform;

internal sealed class CountingVfs(IVfs inner) : IVfs
{
    internal readonly Dictionary<string, long> Counts = [];
    internal void Add(string name, long amount = 1) => Counts[name] = Counts.GetValueOrDefault(name) + amount;
    public VfsCapabilities Capabilities => inner.Capabilities;
    public DateTimeOffset UtcNow => inner.UtcNow;
    public IVfsFile Open(string path, bool readOnly = false, bool create = true) { Add("Open"); return new File(this, inner.Open(path, readOnly, create)); }
    public bool Exists(string path) { Add("Exists"); return inner.Exists(path); }
    public void Delete(string path) { Add("Delete"); inner.Delete(path); }
    public void SyncDirectory(string path) { Add("DirectorySync"); inner.SyncDirectory(path); }
    public void FillRandom(Span<byte> destination) { Add("Random"); inner.FillRandom(destination); }
    private sealed class File(CountingVfs owner, IVfsFile inner) : IVfsFile
    {
        private readonly string _kind = inner.Path.EndsWith("-wal") ? "WAL" : inner.Path.EndsWith("-shm") ? "SHM" : inner.Path.Contains("puma-undo") ? "Undo" : "DB";
        private void Add(string name, long n = 1) => owner.Add(_kind + "." + name, n);
        public string Path => inner.Path;
        public bool HasMoved { get { Add("Identity"); return inner.HasMoved; } }
        public long Length { get { Add("FileSize"); return inner.Length; } }
        public int Read(long offset, Span<byte> destination) { Add("Read"); Add("ReadBytes", destination.Length); return inner.Read(offset, destination); }
        public void Write(long offset, ReadOnlySpan<byte> source) { Add("Write"); Add("WriteBytes", source.Length); inner.Write(offset, source); }
        public void Truncate(long length) { Add("Truncate"); inner.Truncate(length); }
        public void Sync(bool fullSync = false) { Add(fullSync ? "FullSync" : "Sync"); inner.Sync(fullSync); }
        public bool TryLock(long offset, long length, bool exclusive) { Add("TryLock"); return inner.TryLock(offset, length, exclusive); }
        public VfsLockKind QueryLock(long offset, long length) { Add("QueryLock"); return inner.QueryLock(offset, length); }
        public void Unlock(long offset, long length) { Add("Unlock"); inner.Unlock(offset, length); }
        public IVfsMapping Map(long offset, int length, bool writable) { Add("Map"); return inner.Map(offset, length, writable); }
        public void Dispose() => inner.Dispose();
    }
}
