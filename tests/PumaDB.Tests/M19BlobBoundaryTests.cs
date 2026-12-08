using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Tests.Native;

namespace PumaDB.Tests;

[TestFixture]
public sealed class M19BlobBoundaryTests
{
    [TestCase(PumaDB.Storage.Durability.Normal, false)]
    [TestCase(PumaDB.Storage.Durability.Full, false)]
    [TestCase(PumaDB.Storage.Durability.Normal, true)]
    [TestCase(PumaDB.Storage.Durability.Full, true)]
    public void UnrelatedCreateRelocatesOverflowWithoutExpiringBlob(PumaDB.Storage.Durability durability, bool writable)
    {
        string directory = Path.Combine(Path.GetTempPath(), "puma-blob-schema-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            const string setup = "PRAGMA auto_vacuum=INCREMENTAL;CREATE TABLE t(k PRIMARY KEY,b);" +
                "INSERT INTO t VALUES('original',zeroblob(10000));";
            using var native = new NativeDatabase(Path.Combine(directory, "native.db"));
            native.Execute("PRAGMA page_size=1024;PRAGMA journal_mode=WAL;" + setup);
            byte[] expected = native.BlobAcrossUnrelatedCreate(writable);
            var options = new DatabaseOptions();
            using var db = Database.Open(Path.Combine(directory, "managed.db"), options with
                { Storage = options.Storage with { Durability = durability, PageSize = 1024 } });
            db.Execute(setup);
            using var blob = db.OpenBlob("t", "b", 1, writable);
            db.Execute("CREATE TABLE other(x INTEGER PRIMARY KEY,y)");
            Assert.That(blob.ReadAll(), Is.EqualTo(expected).And.EqualTo(new byte[10000]));
            blob.Reopen(1);
            Assert.That(blob.ReadAll(), Is.EqualTo(expected));
            if (writable)
            {
                blob.Write(9996, new byte[] { 1, 2, 3, 4 });
                Assert.That(db.Query("SELECT hex(substr(b,-4)) FROM t")[0][0].GetText(), Is.EqualTo("01020304"));
            }
            db.Execute("UPDATE t SET b=zeroblob(10000)");
            Assert.That(blob.TryRead(0, new byte[1]), Is.EqualTo(ResultCode.Abort));
        }
        finally { Directory.Delete(directory, true); }
    }

    [TestCase(PumaDB.Storage.Durability.Normal)]
    [TestCase(PumaDB.Storage.Durability.Full)]
    public void LastWriterCloseRetainsAnOpenBlobReadersSnapshot(PumaDB.Storage.Durability durability)
    {
        string directory = Path.Combine(Path.GetTempPath(), "puma-blob-commit-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            const string setup = "CREATE TABLE t(b);INSERT INTO t VALUES(zeroblob(8))";
            string nativePath = Path.Combine(directory, "native.db"), managedPath = Path.Combine(directory, "managed.db");
            using var native = new NativeDatabase(nativePath);
            native.Execute("PRAGMA journal_mode=WAL;" + setup);
            byte[] expected = native.BlobReaderAcrossWriterClose(nativePath);
            var defaults = new DatabaseOptions();
            using var db = Database.Open(managedPath, defaults with { Storage = defaults.Storage with { Durability = durability } });
            db.Execute(setup);
            using var writer = db.OpenBlob("t", "b", 1, true);
            using var reader = db.OpenBlob("t", "b", 1);
            db.Execute("INSERT INTO t VALUES(zeroblob(8))");
            Assert.That(writer.Close(), Is.EqualTo(ResultCode.Ok));
            Assert.That(db.GetTransactionState(), Is.EqualTo(TransactionState.Read));
            using var peer = Database.Open(managedPath);
            peer.Execute("UPDATE t SET b=x'0102030405060708' WHERE rowid=1");
            Assert.That(reader.ReadAll(), Is.EqualTo(expected).And.EqualTo(new byte[8]));
            var checkpoint = peer.Checkpoint();
            Assert.That(checkpoint.CheckpointedFrames, Is.LessThan(checkpoint.LogFrames));
            Assert.That(reader.Close(), Is.EqualTo(ResultCode.Ok));
            Assert.That(db.GetTransactionState(), Is.EqualTo(TransactionState.None));
            Assert.That(db.Query("SELECT hex(b) FROM t WHERE rowid=1")[0][0].GetText(), Is.EqualTo("0102030405060708"));
            Assert.That(peer.Checkpoint(PumaDB.Storage.CheckpointMode.Truncate).Code, Is.EqualTo(ResultCode.Ok));
        }
        finally { Directory.Delete(directory, true); }
    }

    [Test]
    public void BlobResultMethodsReplaceErrorsOnFailuresAndSuccesses()
    {
        using var db = Database.Open(":memory:");
        db.Execute("CREATE TABLE t(b);INSERT INTO t VALUES(zeroblob(8))");
        Assert.That(db.TryOpenBlob("t", "missing", 1).Code, Is.EqualTo(ResultCode.Error));
        Assert.That(db.ErrorCode, Is.EqualTo(ResultCode.Error));
        using var blob = db.TryOpenBlob("t", "b", 1, true).Blob!;
        Assert.That(db.LastError, Is.Null);
        Assert.That(blob.TryWrite(8, new byte[1]), Is.EqualTo(ResultCode.Error));
        Assert.That(db.LastError?.Message, Is.EqualTo("SQL logic error"));
        Assert.That(blob.TryWrite(7, new byte[1]), Is.EqualTo(ResultCode.Ok));
        Assert.That(db.LastError, Is.Null);
        Assert.That(blob.TryRead(-1, new byte[1]), Is.EqualTo(ResultCode.Error));
        Assert.That(db.LastError?.Message, Is.EqualTo("SQL logic error"));
        Assert.That(blob.TryRead(0, new byte[1]), Is.EqualTo(ResultCode.Ok));
        Assert.That(db.LastError, Is.Null);
    }

    [TestCase(false, false), TestCase(true, false), TestCase(false, true), TestCase(true, true)]
    public void ExpiredHandleReleasesPagerLeaseBeforeOwnedHandleIsDisposed(bool writable, bool reopen)
    {
        string directory = Path.Combine(Path.GetTempPath(), "puma-blob-expiry-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            const string setup = "CREATE TABLE t(b);INSERT INTO t VALUES(zeroblob(8))";
            string nativePath = Path.Combine(directory, "native.db"), managedPath = Path.Combine(directory, "managed.db");
            using var native = new NativeDatabase(nativePath);
            native.Execute("PRAGMA journal_mode=WAL;" + setup);
            var expected = native.ExpiredBlob(nativePath, writable, reopen);
            using var db = Database.Open(managedPath);
            db.Execute(setup);
            using var blob = db.OpenBlob("t", "b", 1, writable);
            if (!reopen) db.Execute("UPDATE t SET b='changed' WHERE rowid=1");
            Span<byte> bytes = stackalloc byte[1];
            var code = reopen ? blob.TryReopen(99) : blob.TryRead(0, bytes);
            Assert.That((int)code, Is.EqualTo(expected.Code));
            Assert.That(blob.Length, Is.EqualTo(expected.Bytes).And.Zero);
            Assert.That((int)blob.TryRead(0, bytes), Is.EqualTo(expected.LaterCode).And.EqualTo((int)ResultCode.Abort));
            using var peer = Database.Open(managedPath);
            Assert.That((int)peer.TryExecute("CREATE TABLE other(x)"), Is.EqualTo(expected.PeerCode).And.Zero);
            Assert.That(blob.Close(), Is.EqualTo(ResultCode.Ok));
            Assert.That(blob.Close(), Is.EqualTo(ResultCode.Ok));
            Assert.That(db.Query("PRAGMA integrity_check")[0][0].GetText(), Is.EqualTo("ok"));
        }
        finally { Directory.Delete(directory, true); }
    }

    [Test]
    public void OpeningAndReadingSmallSlicesDoesNotMaterializeTheTenMegabyteBlob()
    {
        using var db = Database.Open(":memory:");
        db.Execute("CREATE TABLE t(b);INSERT INTO t VALUES(zeroblob(10*1024*1024))");
        // Warm helper/JIT paths before measuring managed allocations. The
        // public owned-copy API is the positive allocation control below.
        using (var warm = db.OpenBlob("t", "b", 1)) warm.Read(0, stackalloc byte[1]);
        long before = GC.GetAllocatedBytesForCurrentThread();
        using var blob = db.OpenBlob("t", "b", 1);
        Span<byte> slice = stackalloc byte[32];
        blob.Read(0, slice);
        blob.Read(blob.Length - slice.Length, slice);
        // The first far-offset read can allocate overflow-page/cache metadata.
        // Bound that work well below the 10 MiB payload, including cold pages.
        Assert.That(GC.GetAllocatedBytesForCurrentThread() - before, Is.LessThan(256 * 1024));
        Assert.That(slice.ToArray(), Is.EqualTo(new byte[32]));
        before = GC.GetAllocatedBytesForCurrentThread();
        byte[] owned = blob.ReadAll();
        Assert.That(owned, Has.Length.EqualTo(10 * 1024 * 1024));
        Assert.That(GC.GetAllocatedBytesForCurrentThread() - before, Is.GreaterThanOrEqualTo(owned.Length));
    }
}
