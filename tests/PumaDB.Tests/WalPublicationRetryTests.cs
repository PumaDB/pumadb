using NUnit.Framework;
using PumaDB.Core;
using PumaDB.Platform;
using PumaDB.Storage;

namespace PumaDB.Tests;

[TestFixture, NonParallelizable]
public sealed class WalPublicationRetryTests
{
    private const string Path = "/wal-publication/db";

    [TestCase(false, Durability.Normal), TestCase(true, Durability.Normal)]
    [TestCase(false, Durability.Full), TestCase(true, Durability.Full)]
    public void IncompletePublicationRetriesWithoutCallingTheBusyHandler(bool readOnly, Durability mode)
    {
        Run(readOnly, mode, (reader, shm, original, vfs) =>
        {
            int attempts = 0, recoveryProbes = 0;
            vfs.BeforeLock = (offset, exclusive) =>
            {
                if (offset == 122 && !exclusive) recoveryProbes++;
                if (offset == 120 && ++attempts == 8)
                {
                    shm.Write(0, original);
                    shm.Unlock(120, 1);
                }
            };
            Assert.That(StorageTests.Version(reader), Is.EqualTo(17));
            Assert.That(attempts, Is.EqualTo(8));
            Assert.That(recoveryProbes, Is.EqualTo(7));
            reader.Rollback();
            Assert.That(shm.QueryLock(120, 8), Is.EqualTo(VfsLockKind.None));
        });
    }

    [TestCase(false, Durability.Normal), TestCase(true, Durability.Normal)]
    [TestCase(false, Durability.Full), TestCase(true, Durability.Full)]
    public void RealRecoveryRemainsBusyAndTheReaderCanBeReused(bool readOnly, Durability mode)
    {
        Run(readOnly, mode, (reader, shm, original, vfs) =>
        {
            Assert.That(shm.TryLock(122, 1, true), Is.True);
            int attempts = 0;
            vfs.BeforeLock = (offset, _) => { if (offset == 120) attempts++; };
            Assert.That(Assert.Throws<EngineException>(() => reader.BeginRead())!.Code, Is.EqualTo(ResultCode.BusyRecovery));
            Assert.That(attempts, Is.EqualTo(1));
            Assert.That(reader.TransactionState, Is.EqualTo(PagerTransactionState.None));
            shm.Write(0, original); shm.Unlock(120, 1); shm.Unlock(122, 1);
            Assert.That(StorageTests.Version(reader), Is.EqualTo(17));
            reader.Rollback();
            Assert.That(shm.QueryLock(120, 8), Is.EqualTo(VfsLockKind.None));
        });
    }

    [Test]
    public void RecoveryProbeIoErrorsAreNotRetriedOrHidden()
    {
        Run(false, Durability.Normal, (reader, shm, original, vfs) =>
        {
            int probes = 0;
            vfs.BeforeLock = (offset, _) =>
            {
                if (offset == 122) { probes++; throw new VfsException(10 | (15 << 8), 5, "Injected shared-memory lock failure"); }
            };
            var error = Assert.Throws<VfsException>(() => reader.BeginRead());
            Assert.That(error!.ResultCode, Is.EqualTo(10 | (15 << 8)));
            Assert.That(probes, Is.EqualTo(1));
            vfs.BeforeLock = null; shm.Write(0, original); shm.Unlock(120, 1);
            Assert.That(StorageTests.Version(reader), Is.EqualTo(17)); reader.Rollback();
            Assert.That(shm.QueryLock(120, 8), Is.EqualTo(VfsLockKind.None));
        });
    }

    [Test]
    public void OpeningDuringPublicationPropagatesRecoverProbeIoErrorAndKeepsExistingReadersUsable()
    {
        Run(false, Durability.Normal, (reader, shm, original, vfs) =>
        {
            int probes = 0;
            vfs.BeforeLock = (offset, exclusive) =>
            {
                if (offset == 122 && !exclusive)
                {
                    probes++;
                    throw new VfsException(10 | (15 << 8), 5, "Injected recovery probe failure");
                }
            };
            var error = Assert.Throws<VfsException>(() => PagePager.Open(Path, new PagerOptions {
                AutoCheckpointPages = 0, CheckpointOnClose = false,
                BusyHandler = _ => throw new AssertionException("An I/O failure must not become a busy retry") }, vfs));
            Assert.That(error!.ResultCode, Is.EqualTo(10 | (15 << 8)));
            Assert.That(probes, Is.EqualTo(1));
            vfs.BeforeLock = null; shm.Write(0, original); shm.Unlock(120, 1);
            Assert.That(StorageTests.Version(reader), Is.EqualTo(17)); reader.Rollback();
        });
    }

    [Test]
    public void PersistentPublicationRaceStopsAtTheNativeProtocolBound()
    {
        Run(false, Durability.Normal, (reader, shm, original, vfs) =>
        {
            int attempts = 0;
            vfs.BeforeLock = (offset, _) => { if (offset == 120) attempts++; };
            Assert.That(Assert.Throws<EngineException>(() => reader.BeginRead())!.Code, Is.EqualTo(ResultCode.Protocol));
            Assert.That(attempts, Is.EqualTo(100));
            shm.Write(0, original); shm.Unlock(120, 1);
            Assert.That(StorageTests.Version(reader), Is.EqualTo(17)); reader.Rollback();
            Assert.That(shm.QueryLock(120, 8), Is.EqualTo(VfsLockKind.None));
        });
    }

    private static void Run(bool readOnly, Durability mode, Action<PagePager, IVfsFile, byte[], PublicationVfs> test)
    {
        var memory = new MemoryVfs();
        var options = new PagerOptions { Durability = mode, AutoCheckpointPages = 0, CheckpointOnClose = false };
        using var writer = PagePager.Open(Path, options, memory);
        StorageTests.SetVersion(writer, 17); writer.Commit();
        var vfs = new PublicationVfs(memory, readOnly);
        using var reader = PagePager.Open(Path, options with { ReadOnly = readOnly,
            BusyHandler = _ => throw new AssertionException("Transient WAL publication uses protocol retry, not the busy callback") }, vfs);
        using var shm = memory.Open(Path + "-shm");
        byte[] original = new byte[48]; Assert.That(shm.Read(0, original), Is.EqualTo(48));
        Assert.That(shm.TryLock(120, 1, true), Is.True);
        // Hold the writer byte while only one of the two header copies has
        // changed. The recovery byte deliberately remains available.
        shm.Write(0, [0]);
        try { test(reader, shm, original, vfs); }
        finally { vfs.BeforeLock = null; shm.Write(0, original); shm.Unlock(120, 3); }
    }

    private sealed class PublicationVfs(IVfs inner, bool readOnly) : IVfs
    {
        internal Action<long, bool>? BeforeLock;
        public IVfsFile Open(string path, bool readOnly = false, bool create = true)
        {
            if (path.EndsWith("-shm", StringComparison.Ordinal) && this.readOnly && !readOnly)
                throw new VfsException((int)ResultCode.ReadOnly, 13, "Read-only shared memory fixture");
            return new File(this, inner.Open(path, readOnly, create));
        }
        private readonly bool readOnly = readOnly;
        public bool Exists(string path) => inner.Exists(path);
        public void Delete(string path) => inner.Delete(path);
        public void SyncDirectory(string path) => inner.SyncDirectory(path);
        public void FillRandom(Span<byte> destination) => inner.FillRandom(destination);
        public DateTimeOffset UtcNow => inner.UtcNow;
        public VfsCapabilities Capabilities => inner.Capabilities;

        private sealed class File(PublicationVfs owner, IVfsFile inner) : IVfsFile
        {
            public string Path => inner.Path;
            public bool HasMoved => inner.HasMoved;
            public long Length => inner.Length;
            public int Read(long offset, Span<byte> destination) => inner.Read(offset, destination);
            public void Write(long offset, ReadOnlySpan<byte> source) => inner.Write(offset, source);
            public void Truncate(long length) => inner.Truncate(length);
            public void Sync(bool fullSync = false) => inner.Sync(fullSync);
            public bool TryLock(long offset, long length, bool exclusive)
            {
                if (Path.EndsWith("-shm", StringComparison.Ordinal)) owner.BeforeLock?.Invoke(offset, exclusive);
                return inner.TryLock(offset, length, exclusive);
            }
            public VfsLockKind QueryLock(long offset, long length) => inner.QueryLock(offset, length);
            public void Unlock(long offset, long length) => inner.Unlock(offset, length);
            public IVfsMapping Map(long offset, int length, bool writable) => inner.Map(offset, length, writable);
            public void Dispose() => inner.Dispose();
        }
    }
}
