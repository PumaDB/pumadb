using NUnit.Framework;
using PumaDB.Core;
using PumaDB.Platform;
using PumaDB.Storage;

namespace PumaDB.Tests;

[TestFixture, NonParallelizable]
public sealed class PagerMmapTests
{
    private static readonly string Database = System.IO.Path.GetFullPath("/pager-mmap/db");
    private static PagerOptions Options(long cap = 0) => new()
    {
        Durability = Durability.Normal, AutoCheckpointPages = 0,
        CheckpointOnClose = false, CachePages = 1, DatabaseMmapBytes = cap,
    };

    [TestCase(0L, 0)]
    [TestCase(4095L, 0)]
    [TestCase(4096L, 1)]
    [TestCase(8192L, 2)]
    [TestCase(long.MaxValue, 3)]
    public void MmapIsOptionalAndOnlyMapsPagesInsideConfiguredPrefix(long cap, int expectedMappings)
    {
        MemoryVfs vfs = Seed();
        using var pager = PagePager.Open(Database, Options(cap), vfs);
        vfs.ClearOperations();
        using (PageReadLease first = pager.ReadPage(1)) Assert.That(first.Span[..16].ToArray(), Is.EqualTo("SQLite format 3\0"u8.ToArray()));
        using (PageReadLease second = pager.ReadPage(2)) Assert.That(second.Span[0], Is.EqualTo(22));
        using (PageReadLease third = pager.ReadPage(3)) Assert.That(third.Span[0], Is.EqualTo(33));
        VfsOperation[] maps = vfs.Operations.Where(operation => operation.Path == Database && operation.Kind == VfsOperationKind.Map).ToArray();
        Assert.That(maps.Length, Is.EqualTo(expectedMappings));
        Assert.That(maps.All(operation => operation.Offset + operation.Length <= cap), Is.True);
        Assert.That(vfs.Operations.Count(operation => operation.Path == Database && operation.Kind == VfsOperationKind.Read && operation.Length == 4096), Is.EqualTo(3 - expectedMappings));
        pager.Rollback();
    }

    [Test]
    public void TruncatedPagesFailBeforeMappingAndNeverGrowTheFile()
    {
        MemoryVfs vfs = Seed();
        using IVfsFile file = vfs.Open(Database);
        file.Truncate(4096); // Header still declares the committed three-page image.
        using var pager = PagePager.Open(Database, Options(long.MaxValue), vfs);
        vfs.ClearOperations();
        // lockBtree now rejects the header's impossible extent before any
        // page mapping or short read, matching the native corruption result.
        Assert.That(Assert.Throws<EngineException>(() => pager.ReadPage(2))!.Code, Is.EqualTo(ResultCode.Corrupt));
        Assert.That(file.Length, Is.EqualTo(4096));
        Assert.That(vfs.Operations.Any(operation => operation.Path == Database && operation.Kind == VfsOperationKind.Map), Is.False);
        pager.Rollback();
    }

    [Test]
    public void MappingErrorFallsBackToPositionalReadsAndDisablesFurtherAttempts()
    {
        MemoryVfs vfs = Seed();
        using var pager = PagePager.Open(Database, Options(8192), vfs);
        vfs.EnqueueFault(new VfsFault(VfsOperationKind.Map, Path: Database));
        vfs.ClearOperations();
        using (PageReadLease page = pager.ReadPage(2)) Assert.That(page.Span[0], Is.EqualTo(22));
        using (PageReadLease page = pager.ReadPage(3)) Assert.That(page.Span[0], Is.EqualTo(33));
        Assert.That(vfs.Operations.Count(op => op.Kind == VfsOperationKind.Map && op.Path == Database), Is.EqualTo(1));
        Assert.That(vfs.Operations.Count(op => op.Kind == VfsOperationKind.Read && op.Path == Database && op.Length == 4096), Is.EqualTo(2));
        pager.Rollback();
    }

    [Test]
    public void MappingFallbackDoesNotHideReadFailureOrLeakCacheBudget()
    {
        MemoryVfs vfs = Seed();
        using var pager = PagePager.Open(Database, Options(8192), vfs);
        vfs.EnqueueFault(new VfsFault(VfsOperationKind.Map, Path: Database));
        vfs.EnqueueFault(new VfsFault(VfsOperationKind.Read, Path: Database));
        Assert.Throws<VfsException>(() => pager.ReadPage(2));
        Assert.That(pager.CachedBytes, Is.Zero);
        using (PageReadLease retry = pager.ReadPage(2)) Assert.That(retry.Span[0], Is.EqualTo(22));
        pager.Rollback();
    }

    [Test]
    public void UnsupportedMappingCapabilityKeepsPositionalReadPath()
    {
        MemoryVfs underlying = Seed();
        using var pager = PagePager.Open(Database, Options(long.MaxValue), new NoDatabaseMappingVfs(underlying));
        underlying.ClearOperations();
        using (PageReadLease page = pager.ReadPage(2)) Assert.That(page.Span[0], Is.EqualTo(22));
        Assert.That(underlying.Operations.Any(operation => operation.Path == Database && operation.Kind == VfsOperationKind.Map), Is.False);
        pager.Rollback();
    }

    [Test]
    public void NegativeMappingCapIsRejected()
        => Assert.Throws<ArgumentOutOfRangeException>(() => PagePager.CreateMemory(Options(-1)));

    [Test]
    public void NativeWalWritesAndCheckpointPreserveManagedMappedReadSnapshot()
    {
        if (!OperatingSystem.IsMacOS() && !OperatingSystem.IsWindows() && !OperatingSystem.IsLinux()) Assert.Ignore("Native mmap/SQLite interoperation test.");
        string directory = StorageTests.NewDirectory();
        try
        {
            string path = System.IO.Path.Combine(directory, "db");
            using var native = new StorageTests.NativeChild(path);
            native.Run("PRAGMA journal_mode=WAL; CREATE TABLE t(x); INSERT INTO t VALUES(1); PRAGMA wal_checkpoint(TRUNCATE);");
            using var reader = PagePager.Open(path, Options(16384) with { ReadOnly = true });
            Assert.That(StorageTests.Version(reader), Is.Zero);
            native.Run("PRAGMA user_version=88;");
            Assert.That(native.Run("PRAGMA wal_checkpoint(FULL);")[0], Does.StartWith("1|"));
            using (PageReadLease second = reader.ReadPage(2)) Assert.That(second.Span[0], Is.EqualTo(13));
            Assert.That(StorageTests.Version(reader), Is.Zero, "Evicted page 1 must remap the original snapshot while READ0 blocks checkpoint.");
            reader.Rollback();
            Assert.That(StorageTests.Version(reader), Is.EqualTo(88), "WAL frames take priority over the mmap path.");
            reader.Rollback();
            Assert.That(native.Run("PRAGMA wal_checkpoint(TRUNCATE);"), Is.EqualTo(new[] { "0|0|0" }));
            Assert.That(StorageTests.Version(reader), Is.EqualTo(88), "A subsequent transaction maps the checkpointed version.");
            reader.Rollback();
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    private static MemoryVfs Seed()
    {
        var vfs = new MemoryVfs();
        using var pager = PagePager.Open(Database, Options(), vfs);
        byte[] second = new byte[4096]; second[0] = 22;
        byte[] third = new byte[4096]; third[0] = 33;
        pager.WritePage(2, second); pager.WritePage(3, third); pager.Commit();
        pager.Checkpoint(CheckpointMode.Truncate);
        return vfs;
    }

    private sealed class NoDatabaseMappingVfs(IVfs inner) : IVfs
    {
        public IVfsFile Open(string path, bool readOnly = false, bool create = true) => inner.Open(path, readOnly, create);
        public bool Exists(string path) => inner.Exists(path);
        public void Delete(string path) => inner.Delete(path);
        public void SyncDirectory(string path) => inner.SyncDirectory(path);
        public void FillRandom(Span<byte> destination) => inner.FillRandom(destination);
        public DateTimeOffset UtcNow => inner.UtcNow;
        public VfsCapabilities Capabilities => inner.Capabilities & ~VfsCapabilities.MemoryMapping;
    }
}
