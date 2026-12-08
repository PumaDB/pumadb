using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Storage;

namespace PumaDB.Tests;

[TestFixture, NonParallelizable, Category("M12"), Category("Interop")]
public sealed class M12UpstreamWalTests
{
    // Exact wal.test wal-2.1..wal-2.6 row expectations, pinned source attribution
    // and the explicit two-durability adaptation are in upstream-imports.json.
    [TestCase(Durability.Normal), TestCase(Durability.Full)]
    public void WalTwoConnectionMvccRetainsUpstreamRowExpectations(Durability mode)
    {
        string directory = StorageTests.NewDirectory();
        try
        {
            string path = Path.Combine(directory, "wal.db");
            var options = new DatabaseOptions { Storage = new() { Durability = mode, AutoCheckpointPages = 0 } };
            using var writer = Database.Open(path, options);
            writer.Execute("CREATE TABLE t1(a,b); INSERT INTO t1 VALUES(1,2),(3,4),(5,6),(7,8),(9,10)");
            using var reader = Database.Open(path, options);
            reader.Execute("BEGIN");
            Rows(reader, 10, "wal-2.1");
            writer.Execute("INSERT INTO t1 VALUES(11,12)");
            Rows(writer, 12, "wal-2.2"); Rows(reader, 10, "wal-2.3");
            writer.Execute("INSERT INTO t1 VALUES(13,14)");
            Rows(writer, 14, "wal-2.4"); Rows(reader, 10, "wal-2.5");
            reader.Execute("COMMIT"); Rows(reader, 14, "wal-2.6");
        }
        finally { Directory.Delete(directory, true); }
    }
    private static void Rows(Database db, int count, string identity) =>
        Assert.That(db.Query("SELECT * FROM t1").SelectMany(r => r.Select(v => v.Integer)),
            Is.EqualTo(Enumerable.Range(1, count).Select(v => (long)v)), identity);
}
