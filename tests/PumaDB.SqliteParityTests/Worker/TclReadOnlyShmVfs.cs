using PumaDB.Platform;

namespace PumaDB.SqliteParity;

// os_unix.c's test-only readonly_shm URI option denies a writable SHM open
// even when filesystem permissions permit it. Exercise the real managed
// fallback with the same denied operation, without marking the main file RO.
internal sealed class TclReadOnlyShmVfs(IVfs inner) : IVfs
{
    public IVfsFile Open(string path, bool readOnly = false, bool create = true)
    {
        if (!readOnly && path.EndsWith("-shm", StringComparison.Ordinal))
            throw new VfsException(14, OperatingSystem.IsWindows() ? 5 : 13, "Fixture denies writable shared memory.");
        return inner.Open(path, readOnly, create);
    }

    public bool Exists(string path) => inner.Exists(path);
    public void Delete(string path) => inner.Delete(path);
    public void SyncDirectory(string path) => inner.SyncDirectory(path);
    public void FillRandom(Span<byte> destination) => inner.FillRandom(destination);
    public DateTimeOffset UtcNow => inner.UtcNow;
    public VfsCapabilities Capabilities => inner.Capabilities;
}
