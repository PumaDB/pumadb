using PumaDB.Api;
using PumaDB.Core;
using PumaDB.SqliteParity;
using PumaDB.Storage;
using static PumaDB.SqliteParityTests.M19PlanAssertions;
using static PumaDB.SqliteParityTests.M19CteMaterializationPlanTests;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19DistinctJoinOrderTests
{
    [Test]
    public void CompleteOrderProofKeepsDistinctCollationsJoinBarriersAndReprepare(
        [Values(Durability.Normal, Durability.Full)] Durability mode,
        [Values("UTF-8", "UTF-16le", "UTF-16be")] string encoding)
    {
        M19UnusedJoinTests.WithDatabases(mode, (db, native) =>
        {
            Both("PRAGMA encoding='" + encoding + "';CREATE TABLE a(id INTEGER PRIMARY KEY,label TEXT);" +
                "INSERT INTO a VALUES(1,'one'),(2,'two'),(3,'three');" +
                "CREATE TABLE b(id INTEGER PRIMARY KEY,x TEXT COLLATE NOCASE,y);" +
                "WITH RECURSIVE n(i) AS(VALUES(1) UNION ALL SELECT i+1 FROM n WHERE i<512) " +
                "INSERT INTO b SELECT i,CASE WHEN i%17=0 THEN NULL ELSE printf('s%03d',i%64) END,513-i FROM n;" +
                "INSERT INTO b(x,y) VALUES('B',2),('a',1),('zz',3);CREATE INDEX bx ON b(x,y)");
            string[] queries =
            [
                "SELECT DISTINCT b.x FROM a,b ORDER BY b.x",
                "SELECT DISTINCT b.x FROM a,b ORDER BY b.x DESC NULLS LAST",
                "SELECT DISTINCT b.x FROM a,b ORDER BY b.x LIMIT 5 OFFSET 2",
                "SELECT DISTINCT b.x,a.label FROM a,b ORDER BY b.x,a.label",
                "SELECT DISTINCT b.x FROM a CROSS JOIN b ORDER BY b.x",
                "SELECT DISTINCT b.x FROM b LEFT JOIN a ON a.id=b.y%4 ORDER BY b.x",
                "SELECT DISTINCT b.x FROM a FULL JOIN b ON a.id=b.y%4 ORDER BY b.x",
                "SELECT DISTINCT b.x COLLATE BINARY FROM a,b ORDER BY b.x COLLATE BINARY"
            ];
            foreach (string sql in queries)
            {
                using var statement = db.Prepare(sql).Statement!;
                for (int pass = 0; pass < 3; pass++)
                {
                    Compare.Rows(Query(native, sql), Read(statement), "ordered", sql);
                    long sorts = statement.GetStatus(StatementStatus.Sorts, true);
                    if (sql == queries[0] && pass != 1) Assert.That(sorts, Is.Zero);
                    if (sql == queries[4] || sql == queries[7]) Assert.That(sorts, Is.Positive, "A join barrier or collation mismatch must retain sorting");
                    Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
                    if (pass == 0) Both("DROP INDEX bx");
                    if (pass == 1) Both("CREATE INDEX bx ON b(x,y)");
                }
            }
            Both("SAVEPOINT s;UPDATE b SET x=NULL WHERE id<100;DELETE FROM a WHERE id=2");
            Check(); Both("ROLLBACK TO s;RELEASE s"); Check();
            Compare.Rows(Query(native, "PRAGMA integrity_check"), M19DeleteLegacyTests.All(db, "PRAGMA integrity_check"), "ordered");
            void Check()
            {
                foreach (string sql in queries) Compare.Rows(Query(native, sql), M19DeleteLegacyTests.All(db, sql), "ordered", sql);
            }
            void Both(string sql) { Execute(native, sql); db.Execute(sql); }
        }, queryMemoryBytes: 1024);
    }
}
