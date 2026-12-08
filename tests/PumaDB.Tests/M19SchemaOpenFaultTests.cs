using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Platform;
using PumaDB.Storage;

namespace PumaDB.Tests;

[TestFixture]
public sealed class M19SchemaOpenFaultTests
{
    [TestCase(false, false), TestCase(false, true), TestCase(true, false), TestCase(true, true)]
    public void FailedSchemaAdmissionReleasesEveryNewFileAndCanBeRetried(bool attach, bool persistent)
    {
        int reached = 0;
        for (int position = 1; position <= 128; position++)
        {
            var vfs = new MetadataFaultVfs(attach);
            using var db = Database.Open("/main.db", new() { Vfs = vfs });
            db.Execute("CREATE TABLE main.t(x);INSERT INTO main.t VALUES(42)");
            int baseline = vfs.OpenFiles;
            vfs.Arm(position, persistent);
            ResultCode result = db.TryExecute(attach ? "ATTACH '/aux.db' AS aux" : "CREATE TEMP TABLE tt(x)");
            vfs.Armed = false;
            if (vfs.Hits == 0)
            {
                Assert.That(result, Is.EqualTo(ResultCode.Ok));
                Assert.That(reached, Is.GreaterThan(0));
                return;
            }
            reached++;
            Assert.That(result, Is.EqualTo(ResultCode.IoErrorFstat), $"metadata position {position}");
            Assert.That(vfs.OpenFiles, Is.EqualTo(baseline), $"Unpublished schema leaked owners at position {position}");
            Assert.That(db.GetDatabases().Any(d => d.Schema == (attach ? "aux" : "temp")), Is.False);
            db.Interrupt();
            db.Execute(attach ? "ATTACH '/aux.db' AS aux; CREATE TABLE aux.tt(x); INSERT INTO aux.tt VALUES(7)"
                : "CREATE TEMP TABLE tt(x);INSERT INTO temp.tt VALUES(7)");
            Assert.That(db.Query("SELECT x FROM " + (attach ? "aux" : "temp") + ".tt")[0][0].Integer, Is.EqualTo(7));
            Assert.That(db.Query("SELECT x FROM main.t")[0][0].Integer, Is.EqualTo(42));
            Assert.That(db.Query("PRAGMA " + (attach ? "aux" : "temp") + ".integrity_check")[0][0].GetText(), Is.EqualTo("ok"));
        }
        Assert.Fail("Metadata fault enumeration did not reach terminal success");
    }

    private sealed class MetadataFaultVfs(bool attach) : IVfs
    {
        private readonly MemoryVfs _inner = new();
        private int _remaining;
        private bool _persistent;
        internal bool Armed { get; set; }
        internal int Hits { get; private set; }
        internal int OpenFiles { get; private set; }
        internal void Arm(int position, bool persistent) { _remaining = position; _persistent = persistent; Armed = true; }
        private void Size(string path)
        {
            bool target = attach ? path.StartsWith(Path.GetFullPath("/aux.db"), StringComparison.Ordinal)
                : Path.GetFileName(path).StartsWith("pumadb-temp-", StringComparison.Ordinal);
            if (Armed && target && (--_remaining == 0 || _persistent && Hits > 0))
            {
                Hits++;
                throw new VfsException((int)ResultCode.IoErrorFstat, 12, "Injected metadata failure");
            }
        }
        public IVfsFile Open(string path, bool readOnly = false, bool create = true)
        {
            IVfsFile file = _inner.Open(path, readOnly, create);
            OpenFiles++;
            return new FileOwner(file, this);
        }
        public VfsCapabilities Capabilities => _inner.Capabilities;
        public DateTimeOffset UtcNow => _inner.UtcNow;
        public bool Exists(string path) => _inner.Exists(path);
        public void Delete(string path) => _inner.Delete(path);
        public void SyncDirectory(string path) => _inner.SyncDirectory(path);
        public void FillRandom(Span<byte> destination) => _inner.FillRandom(destination);
        private sealed class FileOwner(IVfsFile inner, MetadataFaultVfs owner) : IVfsFile
        {
            private bool _disposed;
            public string Path => inner.Path;
            public long Length { get { owner.Size(Path); return inner.Length; } }
            public bool HasMoved => inner.HasMoved;
            public int Read(long offset, Span<byte> destination) => inner.Read(offset, destination);
            public void Write(long offset, ReadOnlySpan<byte> source) => inner.Write(offset, source);
            public void Truncate(long length) => inner.Truncate(length);
            public void Sync(bool fullSync = false) => inner.Sync(fullSync);
            public bool TryLock(long offset, long length, bool exclusive) => inner.TryLock(offset, length, exclusive);
            public VfsLockKind QueryLock(long offset, long length) => inner.QueryLock(offset, length);
            public void Unlock(long offset, long length) => inner.Unlock(offset, length);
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
