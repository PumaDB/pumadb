using NUnit.Framework;
using PumaDB.Platform;

namespace PumaDB.Tests;

[TestFixture("memory")]
[TestFixture("native")]
public sealed class M17LockOwnershipTests(string backend)
{
    [Test]
    public void FragmentedOwnersMatchAnIndependentByteRangeModel()
    {
        if (backend == "native" && !OperatingSystem.IsMacOS() && !OperatingSystem.IsWindows() && !OperatingSystem.IsLinux())
            Assert.Ignore("Native adapter requires macOS, Windows or Linux.");
        string directory = Path.Combine(Path.GetTempPath(), "pumadb-m17-locks-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        string path = Path.Combine(directory, "ranges.db");
        IVfs vfs = backend == "memory" ? new MemoryVfs() : PlatformVfs.Default;
        var files = new IVfsFile[8];
        var model = new byte[8][];
        var random = new Random(17012);
        try
        {
            for (int owner = 0; owner < files.Length; owner++)
            {
                files[owner] = vfs.Open(path);
                model[owner] = new byte[128];
            }
            for (int step = 0; step < 800; step++)
            {
                int owner = random.Next(files.Length), start = random.Next(128);
                int end = Math.Min(128, start + random.Next(1, 49));
                int operation = random.Next(12);
                if (operation == 0)
                {
                    files[owner].Dispose();
                    Array.Clear(model[owner]);
                    files[owner] = vfs.Open(path);
                }
                else if (operation < 4)
                {
                    files[owner].Unlock(start, end - start);
                    model[owner].AsSpan(start, end - start).Clear();
                }
                else
                {
                    byte kind = (byte)(random.Next(2) + 1);
                    bool allowed = true;
                    for (int peer = 0; peer < files.Length; peer++)
                    for (int at = start; at < end; at++)
                        if (peer != owner && model[peer][at] != 0 && (kind == 2 || model[peer][at] == 2))
                            allowed = false;
                    Assert.That(files[owner].TryLock(start, end - start, kind == 2), Is.EqualTo(allowed),
                        $"step {step}, owner {owner}, [{start},{end}), kind {kind}");
                    if (allowed) model[owner].AsSpan(start, end - start).Fill(kind);
                }
                for (int probe = 0; probe < 4; probe++)
                {
                    int at = random.Next(128);
                    byte expected = 0;
                    for (int peer = 0; peer < files.Length; peer++)
                        if (peer != owner) expected = Math.Max(expected, model[peer][at]);
                    Assert.That(files[owner].QueryLock(at, 1), Is.EqualTo(expected switch
                    {
                        2 => VfsLockKind.Exclusive, 1 => VfsLockKind.Shared, _ => VfsLockKind.None
                    }), $"step {step}, observer {owner}, byte {at}");
                }
            }
        }
        finally
        {
            foreach (IVfsFile? file in files) file?.Dispose();
            Directory.Delete(directory, true);
        }
    }

    [Test]
    public void PublishedDatabaseProofCannotSurviveDisposalOrPartialUnlock()
    {
        if (backend == "native" && !OperatingSystem.IsMacOS() && !OperatingSystem.IsWindows() && !OperatingSystem.IsLinux())
            Assert.Ignore("Native adapter requires macOS, Windows or Linux.");
        const long first = 0x40000002, size = 510;
        string directory = Path.Combine(Path.GetTempPath(), "pumadb-m17-proof-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        IVfs vfs = backend == "memory" ? new MemoryVfs() : PlatformVfs.Default;
        try
        {
            using IVfsFile file = vfs.Open(Path.Combine(directory, "db"));
            using IVfsFile peer = vfs.Open(file.Path);
            Assert.That(file.TryLock(first, size, true), Is.True);
            Assert.That(file.TryLockDatabaseShared(), Is.True);
            file.Unlock(first + 17, 1);
            Assert.That(peer.TryLock(first + 17, 1, true), Is.True);
            Assert.That(file.TryLockDatabaseShared(), Is.False);
            Assert.That(file.TryLock(first, size, true), Is.False);
            peer.Unlock(first + 17, 1);
            Assert.That(file.TryLock(first, size, false), Is.True);
            Assert.That(file.TryLockDatabaseShared(), Is.True);
            file.Dispose();
            Assert.Throws<ObjectDisposedException>(() => file.TryLockDatabaseShared());
            Assert.Throws<ObjectDisposedException>(() => file.TryLock(first, size, false));
            Assert.Throws<ObjectDisposedException>(() => file.TryLock(first, size, true));
            Assert.That(peer.TryLock(first, size, true), Is.True);
        }
        finally { Directory.Delete(directory, true); }
    }
}
