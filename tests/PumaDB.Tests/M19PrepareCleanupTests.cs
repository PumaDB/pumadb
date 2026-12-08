using System.Text;
using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Platform;
using PumaDB.Storage;

namespace PumaDB.Tests;

[TestFixture]
public sealed class M19PrepareCleanupTests
{
    [TestCase(Durability.Normal, false, false), TestCase(Durability.Normal, false, true)]
    [TestCase(Durability.Normal, true, false), TestCase(Durability.Normal, true, true)]
    [TestCase(Durability.Full, false, false), TestCase(Durability.Full, false, true)]
    [TestCase(Durability.Full, true, false), TestCase(Durability.Full, true, true)]
    public void FailedPrepareReleasesUnpublishedStatementsAndEveryFile(Durability mode, bool persistent, bool utf8)
    {
        List<string> failures = [];
        int reached = 0;
        for (int position = 1; position <= 64; position++)
        {
            var vfs = new UnlockFailureVfs();
            var options = new DatabaseOptions { Vfs = vfs, Storage = new() { Durability = mode } };
            using (var seed = Database.Open("prepare.db", options))
                seed.Execute("CREATE TABLE t(x PRIMARY KEY,y);INSERT INTO t VALUES(1,2)");
            using var db = Database.Open("prepare.db", options);
            using var retained = db.Prepare("SELECT 42").Statement!;
            const string sql = "UPDATE t SET y=y+1";
            vfs.Arm(position, persistent);
            PrepareResult result = default;
            Exception? thrown = null;
            try { result = utf8 ? db.Prepare(Encoding.UTF8.GetBytes(sql)) : db.Prepare(sql); }
            catch (Exception error) { thrown = error; }
            finally { vfs.Armed = false; }
            result.Statement?.Dispose();
            var owners = db.GetStatements();
            if (owners.Count != 1 || !ReferenceEquals(owners[0], retained))
                failures.Add($"Position {position}: failed preparation left {owners.Count - 1} unreturned statement(s).");
            if (thrown is not null)
                failures.Add($"Position {position}: Prepare threw {thrown.GetType().Name} instead of returning its I/O error.");
            if (vfs.Hits > 0 && (result.Code != ResultCode.IoErrorUnlock || result.Statement is not null))
                failures.Add($"Position {position}: expected IOERR_UNLOCK and no returned statement; got {result.Code}.");
            retained.Dispose();
            ResultCode close = db.TryClose();
            if (close != ResultCode.Ok || vfs.OpenFiles != 0)
                failures.Add($"Position {position}: close returned {close} with {vfs.OpenFiles} files still owned.");
            // Preserve the failure evidence, then release leaked owners in the
            // red control so a failing test does not pollute later cases.
            foreach (var statement in db.GetStatements()) statement.Dispose();
            db.Dispose();
            if (vfs.Hits == 0)
            {
                Assert.That(result.Code, Is.EqualTo(ResultCode.Ok));
                Assert.That(reached, Is.GreaterThan(0));
                Assert.That(failures, Is.Empty, string.Join(Environment.NewLine, failures));
                return;
            }
            reached++;
        }
        Assert.Fail("Unlock enumeration did not reach terminal success.");
    }

    private sealed class UnlockFailureVfs : IVfs
    {
        private readonly MemoryVfs _inner = new();
        private int _remaining;
        private bool _persistent;
        internal bool Armed;
        internal int Hits, OpenFiles;
        internal void Arm(int position, bool persistent)
        { _remaining = position; _persistent = persistent; Armed = true; }
        public IVfsFile Open(string path, bool readOnly = false, bool create = true)
        {
            var file = _inner.Open(path, readOnly, create);
            OpenFiles++;
            return new FileOwner(file, this);
        }
        public VfsCapabilities Capabilities => _inner.Capabilities;
        public DateTimeOffset UtcNow => _inner.UtcNow;
        public bool Exists(string path) => _inner.Exists(path);
        public void Delete(string path) => _inner.Delete(path);
        public void SyncDirectory(string path) => _inner.SyncDirectory(path);
        public void FillRandom(Span<byte> destination) => _inner.FillRandom(destination);

        private sealed class FileOwner(IVfsFile inner, UnlockFailureVfs owner) : IVfsFile
        {
            private bool _disposed;
            public string Path => inner.Path;
            public long Length => inner.Length;
            public bool HasMoved => inner.HasMoved;
            public int Read(long offset, Span<byte> destination) => inner.Read(offset, destination);
            public void Write(long offset, ReadOnlySpan<byte> source) => inner.Write(offset, source);
            public void Truncate(long length) => inner.Truncate(length);
            public void Sync(bool fullSync = false) => inner.Sync(fullSync);
            public bool TryLock(long offset, long length, bool exclusive) => inner.TryLock(offset, length, exclusive);
            public VfsLockKind QueryLock(long offset, long length) => inner.QueryLock(offset, length);
            public void Unlock(long offset, long length)
            {
                if (owner.Armed && (--owner._remaining == 0 || owner._persistent && owner.Hits > 0))
                {
                    owner.Hits++;
                    throw new VfsException((int)ResultCode.IoErrorUnlock, 5, "Injected prepare unlock failure");
                }
                inner.Unlock(offset, length);
            }
            public IVfsMapping Map(long offset, int length, bool writable) => inner.Map(offset, length, writable);
            public void Dispose()
            {
                if (_disposed) return;
                _disposed = true;
                try { inner.Dispose(); }
                finally { owner.OpenFiles--; }
            }
        }
    }
}
