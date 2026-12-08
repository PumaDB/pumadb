using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Platform;
using PumaDB.Storage;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19Storage")]
internal sealed class M19WalOwnershipTests
{
    [TestCase(Durability.Normal, false), TestCase(Durability.Full, false)]
    [TestCase(Durability.Normal, true), TestCase(Durability.Full, true)]
    public void NestedReadsReleaseOnlySnapshotsWithoutAnActiveTableOwner(Durability mode, bool tableReader)
    {
        // wal6.test 2.6.4 and 5.2: a scalar-only outer statement must not
        // pin its nested SELECT's snapshot; a real outer table cursor must.
        var options = new DatabaseOptions { Vfs = new MemoryVfs(), Storage = new()
            { Durability = mode, AutoCheckpointPages = 0 } };
        using var db = Database.Open("m19-nested-reader.db", options);
        using var peer = Database.Open("m19-nested-reader.db", options);
        db.Execute("CREATE TABLE t(x); INSERT INTO t VALUES(1)");
        using var callback = db.RegisterScalar("nested", 0, (context, _) =>
        {
            Assert.That(db.Query("SELECT count(*) FROM t")[0][0].Integer, Is.EqualTo(1));
            peer.Execute("INSERT INTO t VALUES(2)");
            var result = db.TryExecute("INSERT INTO t VALUES(3)");
            Assert.That(result, Is.EqualTo(tableReader ? ResultCode.BusySnapshot : ResultCode.Ok));
            Assert.That(db.Query("SELECT count(*) FROM t")[0][0].Integer, Is.EqualTo(tableReader ? 1 : 3));
            context.SetResult(1L);
        });
        Assert.That(db.Query(tableReader ? "SELECT nested() FROM t LIMIT 1" : "SELECT nested()")[0][0].Integer, Is.EqualTo(1));
        Assert.That(db.Query("SELECT count(*) FROM t")[0][0].Integer, Is.EqualTo(tableReader ? 2 : 3));
        Assert.That(db.Query("PRAGMA integrity_check")[0][0].GetText(), Is.EqualTo("ok"));
    }
}
