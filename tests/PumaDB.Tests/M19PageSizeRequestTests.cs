using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Platform;
using PumaDB.Storage;
using PumaDB.Tests.Native;

namespace PumaDB.Tests;

[TestFixture, NonParallelizable]
public sealed class M19PageSizeRequestTests
{
    [TestCase(Durability.Normal, 512), TestCase(Durability.Full, 512)]
    [TestCase(Durability.Normal, 8192), TestCase(Durability.Full, 8192)]
    public void NoOpEncodingRequestDoesNotFixTheNewDatabasePageSize(Durability mode, int pageSize)
    {
        string folder = StorageTests.NewDirectory();
        string path = Path.Combine(folder, "managed.db");
        try
        {
            using (var native = new NativeDatabase(Path.Combine(folder, "native.db")))
            using (var db = Database.Open(path, new() { Storage = new() { Durability = mode } }))
            {
                string configure = $"PRAGMA encoding='UTF-8'; PRAGMA encoding='UTF-8'; PRAGMA page_size={pageSize}";
                native.Execute(configure + "; PRAGMA journal_mode=WAL");
                db.Execute(configure);
                Assert.That(db.Query("PRAGMA page_size")[0][0].Integer, Is.EqualTo(pageSize));
                const string populate = "CREATE TABLE t(x); INSERT INTO t VALUES('value')";
                native.Execute(populate); db.Execute(populate);
                foreach (string sql in new[] { "PRAGMA page_size", "PRAGMA encoding", "SELECT * FROM t", "PRAGMA integrity_check" })
                    BuiltinFunctionTests.AssertRows(native.Query(sql).Rows, db.Query(sql));
            }
            using var reopened = new NativeDatabase(path, readOnly: true);
            Assert.That(reopened.Query("PRAGMA page_size").Rows[0][0].Integer, Is.EqualTo(pageSize));
            Assert.That(reopened.Query("SELECT x FROM t").Rows[0][0].Text, Is.EqualTo("value"));
        }
        finally { Directory.Delete(folder, true); }
    }

    [TestCase(Durability.Normal, false, true), TestCase(Durability.Full, false, true)]
    [TestCase(Durability.Normal, true, true), TestCase(Durability.Full, true, true)]
    [TestCase(Durability.Normal, true, false), TestCase(Durability.Full, true, false)]
    public void PageSizeRequestPreservesAnOwnedOrCommittedEmptyImage(Durability mode, bool committed, bool livePeer)
    {
        string folder = StorageTests.NewDirectory();
        string path = Path.Combine(folder, "managed.db");
        var options = new DatabaseOptions { Storage = new() { PageSize = 1024, Durability = mode } };
        try
        {
            using (var native = new NativeDatabase(Path.Combine(folder, "native.db")))
            using (var db = Database.Open(path, options))
            {
                native.Execute($"PRAGMA page_size=1024; PRAGMA journal_mode=WAL; PRAGMA synchronous={(int)mode}");
                if (committed)
                {
                    native.Execute("PRAGMA user_version=17");
                    db.Execute("PRAGMA user_version=17");
                }
                using var nativePeer = livePeer ? new NativeDatabase(Path.Combine(folder, "native.db")) : null;
                using var peer = livePeer ? Database.Open(path, options) : null;
                // A size request is accepted even when the current WAL image
                // cannot be resized. The peer must retain a usable pager.
                foreach (int size in new[] { 4096, 2048, 1024 })
                {
                    string sql = "PRAGMA page_size=" + size;
                    Assert.That(native.Query(sql).ResultCode, Is.Zero);
                    Assert.That(db.TryExecute(sql), Is.EqualTo(ResultCode.Ok));
                    BuiltinFunctionTests.AssertRows(native.Query("PRAGMA page_size").Rows, db.Query("PRAGMA page_size"));
                }
                const string changes = "CREATE TABLE abc(a,b,c); BEGIN; INSERT INTO abc VALUES(1,2,3); ROLLBACK";
                (nativePeer ?? native).Execute(changes);
                (peer ?? db).Execute(changes);
                foreach (string sql in new[] { "SELECT count(*) FROM abc", "PRAGMA user_version", "PRAGMA integrity_check" })
                    BuiltinFunctionTests.AssertRows(native.Query(sql).Rows, db.Query(sql));
            }
            using var reopened = new NativeDatabase(path, readOnly: true);
            Assert.That(reopened.Query("PRAGMA page_size").Rows[0][0].Integer, Is.EqualTo(1024));
            Assert.That(reopened.Query("PRAGMA integrity_check").Rows[0][0].Text, Is.EqualTo("ok"));
        }
        finally { Directory.Delete(folder, true); }
    }
}
