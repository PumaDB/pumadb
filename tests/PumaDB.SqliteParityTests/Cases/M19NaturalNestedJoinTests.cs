extern alias Native;

using PumaDB.Api;
using PumaDB.Core;
using PumaDB.SqliteParity;
using PumaDB.Storage;
using static PumaDB.SqliteParityTests.M19PlanAssertions;
using static PumaDB.SqliteParityTests.M19CteMaterializationPlanTests;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19NaturalNestedJoinTests
{
    [TestCase(Durability.Normal)]
    [TestCase(Durability.Full)]
    public void NestedNaturalBindingsKeepPublicNamesHiddenArgumentsAndAmbiguity(Durability mode)
    {
        M19UnusedJoinTests.WithDatabases(mode, (db, native) =>
        {
            const string setup = """
                CREATE TABLE t1(a,b);
                CREATE TABLE t2(k,v);
                CREATE TABLE t3(k,v);
                INSERT INTO t1 VALUES(1,'a'),(2,'b');
                INSERT INTO t2 VALUES(1,'one'),(2,'two');
                INSERT INTO t3 VALUES(1,'one'),(3,'three');
                CREATE TABLE generated(a,b GENERATED ALWAYS AS(a+1));
                INSERT INTO generated(a) VALUES(1),(2);
                CREATE TABLE matches(b);
                INSERT INTO matches VALUES(2);
                CREATE TABLE hiddenarg(arg,name);
                INSERT INTO hiddenarg VALUES('different','a');
                """;
            Execute(native, setup); db.Execute(setup);
            string[] queries =
            [
                "SELECT * FROM(t1 NATURAL JOIN t3)q NATURAL JOIN t2",
                "SELECT q.k,t2.k,t3.k FROM(t1 NATURAL JOIN t3)q NATURAL JOIN t2",
                "SELECT * FROM(t1 NATURAL JOIN pragma_table_xinfo('t1') NATURAL JOIN t3)t1 NATURAL JOIN t2 NATURAL JOIN t3",
                "SELECT * FROM(t1 NATURAL JOIN t3)q NATURAL LEFT JOIN t2",
                "SELECT * FROM(t1 NATURAL JOIN t3)q NATURAL RIGHT JOIN t2",
                "SELECT * FROM(t1 NATURAL JOIN t3)q NATURAL FULL JOIN t2",
                "SELECT * FROM generated NATURAL JOIN matches",
                "SELECT * FROM matches NATURAL JOIN generated",
                "SELECT hiddenarg.arg,p.name FROM hiddenarg NATURAL JOIN pragma_table_xinfo('t1')p",
                "SELECT hiddenarg.arg,p.name FROM pragma_table_xinfo('t1')p NATURAL JOIN hiddenarg"
            ];
            foreach (string sql in queries)
            {
                var expected = Query(native, sql);
                using var statement = db.Prepare(sql).Statement;
                Assert.That(statement, Is.Not.Null, sql + ": " + db.LastError?.Message);
                for (int repeat = 0; repeat < 2; repeat++)
                {
                    Compare.Rows(expected, Read(statement!), "multiset", sql);
                    Assert.That(statement!.Reset(), Is.EqualTo(ResultCode.Ok));
                }
            }
            foreach (string sql in new[]
            {
                "SELECT * FROM(t1 NATURAL JOIN pragma_table_xinfo('t1') NATURAL JOIN t3)t1 NATURAL JOIN t2 NATURAL JOIN t3 WHERE rowid ISNULL>0 AND 0%y",
                "SELECT q.column0 FROM(t1 NATURAL JOIN t3)q NATURAL JOIN t2",
                "SELECT q.column14 FROM(t1 NATURAL JOIN t3)q NATURAL JOIN t2",
                "SELECT * FROM t1 NATURAL JOIN pragma_table_xinfo('t1') ON 1"
            })
            {
                Assert.Throws<Native::Microsoft.Data.Sqlite.SqliteException>(() => Query(native, sql));
                string error = SQLitePCL.raw.sqlite3_errmsg(native.Handle!).utf8_to_string();
                Assert.That(db.Prepare(sql).Code, Is.EqualTo(ResultCode.Error), sql);
                Assert.That(db.LastError?.Message, Is.EqualTo(error), sql);
            }
        });
    }
}
