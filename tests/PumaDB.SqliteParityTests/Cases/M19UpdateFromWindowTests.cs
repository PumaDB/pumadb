extern alias Native;

using PumaDB.Api;
using PumaDB.Core;
using PumaDB.SqliteParity;
using PumaDB.Storage;
using static PumaDB.SqliteParityTests.M19PlanAssertions;
using static PumaDB.SqliteParityTests.M19CteMaterializationPlanTests;
using static PumaDB.SqliteParityTests.M19UnusedJoinTests;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19UpdateFromWindowTests
{
    [TestCase(Durability.Normal, false, 1024)]
    [TestCase(Durability.Full, false, 2097152)]
    [TestCase(Durability.Normal, true, 2097152)]
    [TestCase(Durability.Full, true, 1024)]
    public void WindowUpdateFromCapturesAssignmentsBeforeMutationAndDeduplicatesOrdinaryTargets(Durability mode, bool withoutRowid, int budget)
    {
        WithDatabases(mode, (db, native) =>
        {
            string setup = "CREATE TABLE t(id INTEGER,k TEXT,a,b,rowid,oid,_rowid_" +
                (withoutRowid ? ",PRIMARY KEY(id,k)) WITHOUT ROWID;" : ");") +
                "INSERT INTO t VALUES(0,'a',10,20,'r','o','u'),(1,'b',30,40,'s','p','v');" +
                "CREATE TABLE s(x);INSERT INTO s VALUES(1),(2),(3);SAVEPOINT original";
            Both(setup);
            const string sql = "UPDATE t AS target SET a=row_number() OVER(ORDER BY target.id,s.x),b=count(*) OVER(PARTITION BY target.id) FROM s RETURNING id,k,a,b";
            using var statement = db.Prepare(sql).Statement!;
            Assert.That(statement, Is.Not.Null, db.LastError?.Message);
            for (int repeat = 0; repeat < 2; repeat++)
            {
                var expected = Query(native, sql);
                Compare.Rows([[Cell.From(0L),Cell.From("a"),Cell.From(3L),Cell.From(3L)],
                    [Cell.From(1L),Cell.From("b"),Cell.From(6L),Cell.From(3L)]], expected, "multiset");
                Compare.Rows(expected, Read(statement), "multiset");
                Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
                Observe(); Both("ROLLBACK TO original");
            }
            Both("DELETE FROM s"); Both(sql); Observe();
            Both("ROLLBACK TO original;RELEASE original"); Observe();
            void Both(string text) { Execute(native, text); db.Execute(text); }
            void Observe()
            {
                foreach (string text in new[] { "SELECT * FROM t ORDER BY id,k", "SELECT changes(),total_changes(),last_insert_rowid()", "PRAGMA integrity_check" })
                    Compare.Rows(Query(native, text), db.Query(text).Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered");
            }
        }, queryMemoryBytes: budget);
    }

    [TestCase(Durability.Normal, 1024)]
    [TestCase(Durability.Full, 2097152)]
    public void OriginalViewWindowUpdateRetainsEveryInsteadOfTriggerInputAndReturningRow(Durability mode, int budget)
    {
        WithDatabases(mode, (db, native) =>
        {
            Both("CREATE TABLE t1(a INT);INSERT INTO t1 VALUES(1),(2),(4);" +
                "CREATE VIEW t2(b,c) AS SELECT * FROM t1 JOIN t1 A ORDER BY sum(0) OVER(PARTITION BY 0);" +
                "CREATE TABLE log(b,c,n);CREATE TRIGGER x1 INSTEAD OF UPDATE ON t2 BEGIN INSERT INTO log VALUES(old.b,old.c,new.c);END;SAVEPOINT original");
            const string sql = "UPDATE t2 SET c=nth_value(15,2) OVER() FROM(SELECT * FROM t1) WHERE b=4 RETURNING *";
            var expected = Enumerable.Range(0,9).Select(_ => new[] { Cell.From(4L), Cell.From(15L) }).ToArray();
            Compare.Rows(expected, Query(native, sql), "ordered");
            using (var statement = db.Prepare(sql).Statement!) Compare.Rows(expected, Read(statement), "ordered");
            Compare.Rows(Query(native,"SELECT * FROM log ORDER BY b,c,n"), db.Query("SELECT * FROM log ORDER BY b,c,n").Select(r=>r.Select(CellValue).ToArray()).ToArray(), "ordered");
            Both("ROLLBACK TO original;DROP TRIGGER x1;CREATE TRIGGER x1 INSTEAD OF UPDATE ON t2 BEGIN SELECT RAISE(ABORT,'window-update-abort');END");
            var nativeError = Assert.Throws<Native::Microsoft.Data.Sqlite.SqliteException>(() => Execute(native,sql))!;
            var managedError = Assert.Throws<EngineException>(() => db.Execute(sql))!;
            Assert.That(nativeError.SqliteExtendedErrorCode, Is.EqualTo((int)managedError.Code));
            Assert.That(managedError.Message, Is.EqualTo("window-update-abort"));
            Both("ROLLBACK TO original;RELEASE original");
            Compare.Rows(Query(native,"SELECT changes(),total_changes(),last_insert_rowid()"),
                db.Query("SELECT changes(),total_changes(),last_insert_rowid()").Select(r=>r.Select(CellValue).ToArray()).ToArray(),"ordered");
            void Both(string text) { Execute(native,text); db.Execute(text); }
        },queryMemoryBytes:budget);
    }

    [TestCase(Durability.Normal)]
    [TestCase(Durability.Full)]
    public void WindowUpdateFromVirtualTargetKeepsAllNativeUpdateInputs(Durability mode)
    {
        WithDatabases(mode,(db,native)=>
        {
            const string setup="CREATE VIRTUAL TABLE r USING rtree(id,x1,x2);INSERT INTO r VALUES(1,0,100),(2,0,100);CREATE TABLE s(x);INSERT INTO s VALUES(1),(2),(3)";
            Execute(native,setup);db.Execute(setup);
            const string sql="UPDATE r SET x1=row_number() OVER(ORDER BY r.id,s.x),x2=100 FROM s";
            Execute(native,sql);db.Execute(sql);
            foreach(string query in new[]{"SELECT * FROM r ORDER BY id","SELECT changes()","PRAGMA integrity_check"})
                Compare.Rows(Query(native,query),db.Query(query).Select(r=>r.Select(CellValue).ToArray()).ToArray(),"ordered");
        });
    }
}
