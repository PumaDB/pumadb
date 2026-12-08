using PumaDB.Platform;

namespace PumaDB.AsyncTests;

internal sealed class BlockingVfs(IVfs inner) : IVfs
{
    internal Action? BeforeRead;
    internal Action? BeforeWrite;
    public IVfsFile Open(string path, bool readOnly = false, bool create = true) => new File(this, inner.Open(path, readOnly, create));
    public bool Exists(string path) => inner.Exists(path);
    public void Delete(string path) => inner.Delete(path);
    public void SyncDirectory(string path) => inner.SyncDirectory(path);
    public void FillRandom(Span<byte> destination) => inner.FillRandom(destination);
    public DateTimeOffset UtcNow => inner.UtcNow;
    public VfsCapabilities Capabilities => inner.Capabilities;
    private sealed class File(BlockingVfs owner, IVfsFile inner) : IVfsFile
    {
        public string Path => inner.Path;
        public bool HasMoved => inner.HasMoved;
        public long Length => inner.Length;
        public int Read(long offset, Span<byte> destination) { owner.BeforeRead?.Invoke(); return inner.Read(offset, destination); }
        public void Write(long offset, ReadOnlySpan<byte> source) { owner.BeforeWrite?.Invoke(); inner.Write(offset, source); }
        public void WriteGathered(long offset, ReadOnlySpan<byte> first, ReadOnlySpan<byte> second)
        { owner.BeforeWrite?.Invoke(); inner.WriteGathered(offset, first, second); }
        public void Truncate(long length) => inner.Truncate(length);
        public void Sync(bool fullSync = false) => inner.Sync(fullSync);
        public bool TryLock(long offset, long length, bool exclusive) => inner.TryLock(offset, length, exclusive);
        public VfsLockKind QueryLock(long offset, long length) => inner.QueryLock(offset, length);
        public void Unlock(long offset, long length) => inner.Unlock(offset, length);
        public IVfsMapping Map(long offset, int length, bool writable) => inner.Map(offset, length, writable);
        public void Dispose() => inner.Dispose();
    }
}
