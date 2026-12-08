using System.Buffers.Binary;
using NUnit.Framework;
using PumaDB.Core;
using PumaDB.Platform;
using PumaDB.Storage;

namespace PumaDB.Tests;

[TestFixture, NonParallelizable]
public sealed class WalReadOnlyTests
{
    private const string Database = "/readonly-wal/db";
    private static PagerOptions Options(bool readOnly = false) => new()
    {
        ReadOnly = readOnly, Durability = Durability.Full,
        CheckpointOnClose = false, AutoCheckpointPages = 0, CachePages = 1,
    };

    [TestCase(true), TestCase(false)]
    public void StaleReadonlySharedMemoryUsesPrivateIndexWithoutMappingOrClaimingDms(bool readOnly)
    {
        MemoryVfs underlying = Seed(77);
        using (IVfsFile shm = underlying.Open(Database + "-shm")) shm.Truncate(0);
        underlying.ClearOperations();
        var vfs = new ReadOnlyShmVfs(underlying);
        using var reader = PagePager.Open(Database, Options(readOnly), vfs);
        Assert.That(StorageTests.Version(reader), Is.EqualTo(77));
        using IVfsFile inspect = underlying.Open(Database + "-shm");
        Assert.That(inspect.Length, Is.Zero, "Private recovery must not initialize the readonly sidecar.");
        Assert.That(inspect.QueryLock(128, 1), Is.EqualTo(VfsLockKind.None));
        Assert.That(inspect.QueryLock(123, 1), Is.EqualTo(VfsLockKind.Shared));
        Assert.That(underlying.Operations.Any(operation => operation.Path == Database + "-shm" && operation.Kind == VfsOperationKind.Map), Is.False);
        reader.Rollback();
        Assert.That(inspect.QueryLock(123, 1), Is.EqualTo(VfsLockKind.None));
    }

    [TestCase(false), TestCase(true)]
    public void WritableDatabaseWithReadonlyShmRejectsWritesAndCheckpointWithoutChangingFiles(bool activeWriter)
    {
        MemoryVfs underlying = Seed(17);
        using var writer = activeWriter ? PagePager.Open(Database, Options(), underlying) : null;
        using var reader = PagePager.Open(Database, Options() with { CheckpointOnClose = true }, new ReadOnlyShmVfs(underlying));
        Assert.That(StorageTests.Version(reader), Is.EqualTo(17));
        byte[] databaseBefore = ReadBytes(underlying, Database);
        byte[] walBefore = ReadBytes(underlying, Database + "-wal");
        Assert.That(Assert.Throws<EngineException>(() => reader.BeginWrite())!.Code, Is.EqualTo(ResultCode.ReadOnly));
        reader.Rollback();
        Assert.That(Assert.Throws<EngineException>(() => reader.Checkpoint(CheckpointMode.Full))!.Code, Is.EqualTo(ResultCode.ReadOnly));
        Assert.That(ReadBytes(underlying, Database), Is.EqualTo(databaseBefore));
        Assert.That(ReadBytes(underlying, Database + "-wal"), Is.EqualTo(walBefore));
        Assert.That(StorageTests.Version(reader), Is.EqualTo(17));
        reader.Rollback();
    }

    private static byte[] ReadBytes(IVfs vfs, string path)
    {
        using var file = vfs.Open(path, true, false);
        byte[] bytes = new byte[checked((int)file.Length)];
        Assert.That(file.Read(0, bytes), Is.EqualTo(bytes.Length));
        return bytes;
    }

    [Test]
    public void PrivateReaderCanJoinLiveWriterWhileCheckpointHoldsReadZero()
    {
        MemoryVfs underlying = Seed(1);
        using var reader = PagePager.Open(Database, Options(), new ReadOnlyShmVfs(underlying));
        Assert.That(StorageTests.Version(reader), Is.EqualTo(1));
        reader.Rollback();
        int observed = 0;
        using var writer = PagePager.Open(Database, Options() with
        {
            Observer = point =>
            {
                if (point != "checkpoint-read0-locked") return;
                Assert.That(StorageTests.Version(reader), Is.EqualTo(22));
                reader.Rollback();
                observed++;
            }
        }, underlying);
        StorageTests.SetVersion(writer, 22);
        writer.Commit();
        Assert.That(writer.Checkpoint(CheckpointMode.Truncate).Code, Is.EqualTo(ResultCode.Ok));
        Assert.That(observed, Is.EqualTo(1));
        Assert.That(StorageTests.Version(reader), Is.EqualTo(22));
        reader.Rollback();
    }

    [TestCase(0U), TestCase(11U)]
    public void WriterJoiningPrivateReaderCannotCheckpointItsSnapshotAndNextReadUsesReliableIndex(uint initialVersion)
    {
        MemoryVfs underlying = Seed(initialVersion);
        var vfs = new ReadOnlyShmVfs(underlying);
        using var reader = PagePager.Open(Database, Options(readOnly: true), vfs);
        Assert.That(StorageTests.Version(reader), Is.EqualTo(initialVersion));
        using var writer = PagePager.Open(Database, Options(), underlying);
        StorageTests.SetVersion(writer, 22); writer.Commit();
        Assert.That(writer.Checkpoint(CheckpointMode.Full).Code, Is.EqualTo(ResultCode.Busy));
        Assert.That(StorageTests.Version(reader), Is.EqualTo(initialVersion));
        reader.Rollback();
        Assert.That(StorageTests.Version(reader), Is.EqualTo(22));
        using IVfsFile inspect = underlying.Open(Database + "-shm");
        Assert.That(inspect.QueryLock(128, 1), Is.EqualTo(VfsLockKind.Shared));
        reader.Rollback();
        Assert.That(writer.Checkpoint(CheckpointMode.Truncate).Code, Is.EqualTo(ResultCode.Ok));
        Assert.That(StorageTests.Version(reader), Is.EqualTo(22));
        reader.Rollback();
    }

    [Test]
    public void PrivateReadRecoversFreshSnapshotAfterWriterArrivesAndLeavesBetweenTransactions()
    {
        MemoryVfs underlying = Seed(1);
        using var reader = PagePager.Open(Database, Options(readOnly: true), new ReadOnlyShmVfs(underlying));
        Assert.That(StorageTests.Version(reader), Is.EqualTo(1)); reader.Rollback();
        using (var writer = PagePager.Open(Database, Options(), underlying))
        {
            StorageTests.SetVersion(writer, 2); writer.Commit();
            writer.Checkpoint(CheckpointMode.Truncate);
            StorageTests.SetVersion(writer, 3); writer.Commit();
        }
        Assert.That(StorageTests.Version(reader), Is.EqualTo(3)); reader.Rollback();
    }

    [Test]
    public void PrivateReadInvalidatesCacheWhenTransientWriterLeavesAnEmptyWal()
    {
        MemoryVfs underlying = Seed(0);
        using var reader = PagePager.Open(Database, Options(readOnly: true) with { CachePages = 2 }, new ReadOnlyShmVfs(underlying));
        Assert.That(StorageTests.Version(reader), Is.Zero);
        using var oldPage = reader.ReadPage(1);
        reader.Rollback();
        using (var writer = PagePager.Open(Database, Options(), underlying))
        {
            StorageTests.SetVersion(writer, 23); writer.Commit();
            Assert.That(writer.Checkpoint(CheckpointMode.Truncate).Code, Is.EqualTo(ResultCode.Ok));
        }
        using (IVfsFile wal = underlying.Open(Database + "-wal", true, false))
            Assert.That(wal.Length, Is.Zero);
        using (IVfsFile shm = underlying.Open(Database + "-shm", true, false))
            Assert.That(shm.QueryLock(128, 1), Is.EqualTo(VfsLockKind.None));

        // Both private WAL scans yield an identical zero-frame header. The
        // database nevertheless changed; native walBeginShmUnreliable likewise
        // forces cache invalidation when the WAL is shorter than its header.
        Assert.That(StorageTests.Version(reader), Is.EqualTo(23));
        Assert.That(BinaryPrimitives.ReadUInt32BigEndian(oldPage.Span[60..]), Is.Zero);
        reader.Rollback();
    }

    [Test]
    public void FailedPrivateScanReleasesReadZeroAndCanBeRetried()
    {
        MemoryVfs underlying = Seed(33);
        using var reader = PagePager.Open(Database, Options(readOnly: true), new ReadOnlyShmVfs(underlying));
        underlying.EnqueueFault(new VfsFault(VfsOperationKind.Read, VfsFaultKind.ShortRead, ByteCount: 10, Path: Database + "-wal"));
        Assert.That(Assert.Throws<EngineException>(() => reader.BeginRead())!.Code, Is.EqualTo(ResultCode.IoErrorShortRead));
        Assert.That(reader.AutoCommit, Is.True);
        using IVfsFile inspect = underlying.Open(Database + "-shm");
        Assert.That(inspect.QueryLock(123, 1), Is.EqualTo(VfsLockKind.None));
        Assert.That(inspect.QueryLock(128, 1), Is.EqualTo(VfsLockKind.None));
        Assert.That(StorageTests.Version(reader), Is.EqualTo(33)); reader.Rollback();
    }

    [Test]
    public void ReadonlyReliableIndexWithoutUsableReadMarkReturnsCantInitialize()
    {
        var underlying = new MemoryVfs();
        using var writer = PagePager.Open(Database, Options(), underlying);
        StorageTests.SetVersion(writer, 33); writer.Commit();
        using IVfsFile shm = underlying.Open(Database + "-shm");
        byte[] unused = new byte[16]; unused.AsSpan().Fill(255);
        shm.Write(104, unused);
        using var reader = PagePager.Open(Database, Options(readOnly: true), new ReadOnlyShmVfs(underlying));
        Assert.That(Assert.Throws<EngineException>(() => reader.BeginRead())!.Code, Is.EqualTo(ResultCode.ReadOnlyCannotInitialize));
        Assert.That(shm.QueryLock(123, 5), Is.EqualTo(VfsLockKind.None));
    }

    [TestCase(true), TestCase(false)]
    public void NativeWriterCanReplaceStaleReadonlyShmWhileManagedPrivateSnapshotRemainsReadable(bool readOnly)
    {
        if (!OperatingSystem.IsMacOS() && !OperatingSystem.IsLinux()) Assert.Ignore("Local POSIX permission/interop test.");
        if (!OperatingSystem.IsMacOS() && !OperatingSystem.IsLinux()) return;
        string directory = StorageTests.NewDirectory();
        string path = System.IO.Path.Combine(directory, "db");
        try
        {
            using (var seed = PagePager.Open(path, Options()))
            {
                StorageTests.SetVersion(seed, 77); seed.Commit();
            }
            File.SetUnixFileMode(path + "-shm", UnixFileMode.UserRead);
            using var reader = PagePager.Open(path, Options(readOnly));
            Assert.That(StorageTests.Version(reader), Is.EqualTo(77));
            using (var nativeReader = new StorageTests.NativeChild(path))
                Assert.That(nativeReader.Run("PRAGMA user_version;"), Is.EqualTo(new[] { "77" }));
            File.SetUnixFileMode(path + "-shm", UnixFileMode.UserRead | UnixFileMode.UserWrite);
            using var nativeWriter = new StorageTests.NativeChild(path);
            nativeWriter.Run("PRAGMA user_version=88;");
            Assert.That(nativeWriter.Run("PRAGMA wal_checkpoint(FULL);")[0], Does.StartWith("1|"));
            Assert.That(StorageTests.Version(reader), Is.EqualTo(77));
            reader.Rollback();
            Assert.That(StorageTests.Version(reader), Is.EqualTo(88)); reader.Rollback();
            Assert.That(nativeWriter.Run("PRAGMA wal_checkpoint(TRUNCATE);"), Is.EqualTo(new[] { "0|0|0" }));
            Assert.That(StorageTests.Version(reader), Is.EqualTo(88)); reader.Rollback();
        }
        finally
        {
            if (File.Exists(path + "-shm")) File.SetUnixFileMode(path + "-shm", UnixFileMode.UserRead | UnixFileMode.UserWrite);
            Directory.Delete(directory, recursive: true);
        }
    }

    private static MemoryVfs Seed(uint version)
    {
        var vfs = new MemoryVfs();
        using var pager = PagePager.Open(Database, Options(), vfs);
        if (version != 0) { StorageTests.SetVersion(pager, version); pager.Commit(); }
        return vfs;
    }

    private sealed class ReadOnlyShmVfs(IVfs inner) : IVfs
    {
        public IVfsFile Open(string path, bool readOnly = false, bool create = true)
        {
            if (!readOnly && path.EndsWith("-shm", StringComparison.Ordinal))
                throw new VfsException(14, OperatingSystem.IsWindows() ? 5 : 13,
                    "Fixture denies writable shared memory.");
            return inner.Open(path, readOnly, create);
        }
        public bool Exists(string path) => inner.Exists(path);
        public void Delete(string path) => inner.Delete(path);
        public void SyncDirectory(string path) => inner.SyncDirectory(path);
        public void FillRandom(Span<byte> destination) => inner.FillRandom(destination);
        public DateTimeOffset UtcNow => inner.UtcNow;
        public VfsCapabilities Capabilities => inner.Capabilities;
    }
}
