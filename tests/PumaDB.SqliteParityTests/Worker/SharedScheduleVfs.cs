using PumaDB.Platform;

namespace PumaDB.SqliteParity;

// The original shared.test URI registry is outside the product contract.
// Its separable named memory-image workloads instead share this
// explicit public VFS instance, with ordinary independent pager caches.
internal sealed class SharedScheduleVfs : IVfs
{
    private readonly MemoryVfs _memory = new();
    private readonly IVfs _disk = PlatformVfs.Default;
    private IVfs For(string path) => System.IO.Path.GetFileName(path).StartsWith("m19-shared-", StringComparison.Ordinal)
        ? _memory : _disk;
    public IVfsFile Open(string path, bool readOnly = false, bool create = true) => For(path).Open(path, readOnly, create);
    public IVfsFile OpenRelated(string path, string databasePath, bool readOnly = false, bool create = true)
        => For(path).OpenRelated(path, databasePath, readOnly, create);
    public IVfsFile OpenNoFollow(string path, bool readOnly = false, bool create = true) => For(path).OpenNoFollow(path, readOnly, create);
    public bool Exists(string path) => For(path).Exists(path);
    public void Delete(string path) => For(path).Delete(path);
    public void SyncDirectory(string path) => For(path).SyncDirectory(path);
    public void FillRandom(Span<byte> destination) => _disk.FillRandom(destination);
    public DateTimeOffset UtcNow => _disk.UtcNow;
    public VfsCapabilities Capabilities => _disk.Capabilities & _memory.Capabilities;
}
