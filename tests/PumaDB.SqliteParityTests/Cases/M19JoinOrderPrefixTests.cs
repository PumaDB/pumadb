extern alias Native;

using PumaDB.Api;
using PumaDB.Core;
using PumaDB.SqliteParity;
using PumaDB.Storage;
using static PumaDB.SqliteParityTests.M19PlanAssertions;
using static PumaDB.SqliteParityTests.M19CteMaterializationPlanTests;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19JoinOrderPrefixTests
{
    [TestCase(Durability.Normal, false)]
    [TestCase(Durability.Normal, true)]
    [TestCase(Durability.Full, false)]
    [TestCase(Durability.Full, true)]
    public void SingletonOnlyMakesItsOwnColumnsConstant(Durability mode, bool qualified)
    {
        M19UnusedJoinTests.WithDatabases(mode, (db, native) =>
        {
            Both("CREATE TABLE t2(x,y);INSERT INTO t2 VALUES(1,3),(1,4),(1,2),(1,1),(1,5),(1,6);" +
                "CREATE TABLE t3(a,b);INSERT INTO t3 VALUES(2,2),(4,4),(5,5);" +
                "CREATE UNIQUE INDEX t3i1 ON t3(a);CREATE UNIQUE INDEX t3i2 ON t3(b DESC)");
            // The original ticket permutes eight index layouts and three IN
            // sources. The singleton t3 row cannot make t2.y constant.
            foreach (string index in new[] { "x,y", "x,y DESC", "x DESC,y", "x DESC,y DESC", "y,x", "y,x DESC", "y DESC,x", "y DESC,x DESC" })
            {
                Both("CREATE INDEX i1 ON t2(" + index + ")");
                foreach (string membership in new[] { "(2,4,5)", "(SELECT a FROM t3)", "(SELECT b FROM t3)" })
                foreach (string direction in new[] { "ASC", "DESC" })
                {
                    string a = qualified ? "t3.a" : "a", x = qualified ? "t2.x" : "x", y = qualified ? "t2.y" : "y";
                    string sql = $"SELECT a,x,y FROM t2,t3 WHERE a=4 AND x=1 AND y IN {membership} ORDER BY {a},{x},{y} {direction}";
                    using var statement = db.Prepare(sql).Statement!;
                    for (int repeat = 0; repeat < 2; repeat++)
                    {
                        Compare.Rows(Query(native, sql), Read(statement), "ordered");
                        Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
                    }
                }
                Both("DROP INDEX i1");
            }
            void Both(string text) { Execute(native, text); db.Execute(text); }
        });
    }

    [TestCase(Durability.Normal)]
    [TestCase(Durability.Full)]
    public void OriginalUniqueOuterPrefixAndOrderedInnerProbeNeedNoSorter(Durability mode)
    {
        M19UnusedJoinTests.WithDatabases(mode, (db, native) =>
        {
            Both("CREATE TABLE t3(id INTEGER PRIMARY KEY,b NOT NULL);CREATE TABLE t4(c,d,e);" +
                "CREATE UNIQUE INDEX i3 ON t3(b);CREATE UNIQUE INDEX i4 ON t4(c,d)");
            const string sql = "SELECT e FROM t3,t4 WHERE b=c ORDER BY b,d";
            string[] original = ["SCAN t3 USING COVERING INDEX i3", "SEARCH t4 USING INDEX i4 (c=?)"];
            Assert.That(Query(native, "EXPLAIN QUERY PLAN " + sql).Select(r => r[3].ToValue()), Is.EqualTo(original));
            using var statement = db.Prepare(sql).Statement!;
            Assert.That(statement.GetQueryPlan().Select(p => p.Detail), Is.EqualTo(original), "Original cost-1.2 graph");
            Compare.Rows([], Read(statement), "ordered");
            Both("WITH RECURSIVE n(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<128) INSERT INTO t3 SELECT x,129-x FROM n;" +
                "INSERT INTO t4 SELECT b,v.column1,b||':'||v.column1 FROM t3 CROSS JOIN (VALUES(4),(2),(1),(3)) AS v");
            for (int repeat = 0; repeat < 3; repeat++)
            {
                Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
                statement.GetStatus(StatementStatus.Sorts, reset: true);
                statement.GetStatus(StatementStatus.AutomaticIndexRows, reset: true);
                Compare.Rows(Query(native, sql), Read(statement), "ordered");
                Assert.That(statement.GetStatus(StatementStatus.Sorts), Is.Zero);
                Assert.That(statement.GetStatus(StatementStatus.AutomaticIndexRows), Is.Zero);
                if (repeat == 0) Both("SAVEPOINT s;INSERT INTO t4 VALUES(1,NULL,'null-a'),(1,NULL,'null-b');DELETE FROM t3 WHERE b=2");
                if (repeat == 1) Both("ROLLBACK TO s;RELEASE s");
            }
            void Both(string text) { Execute(native, text); db.Execute(text); }
        });
    }

    private static IEnumerable<TestCaseData> Cases()
    {
        (string Key, string Predicate, string Order, bool Ordered)[] cases =
        [
            ("b NOT NULL UNIQUE", "b=c", "b,d", true),
            ("b NOT NULL UNIQUE", "b=c", "t3.id,d", true),
            ("b NOT NULL UNIQUE", "b=c AND t3.id=1", "b,d", true),
            ("b NOT NULL UNIQUE", "b=c", "b,d DESC", true),
            ("b NOT NULL UNIQUE", "b=c", "b DESC,d", true),
            ("b NOT NULL UNIQUE", "b=c AND b IN(1,2)", "b,d", false),
            ("b UNIQUE", "b IS c", "b,d", false),
            ("b", "b=c", "b,d", false),
            ("b TEXT COLLATE NOCASE NOT NULL UNIQUE", "b=c", "b COLLATE binary,d", false),
            ("b NOT NULL UNIQUE", "b=c", "b,d NULLS LAST", false)
        ];
        foreach (var mode in new[] { Durability.Normal, Durability.Full })
        for (int i = 0; i < cases.Length; i++)
        {
            var item = cases[i];
            yield return new TestCaseData(item.Key, item.Predicate, item.Order, item.Ordered, mode).SetName($"M19JoinOrderPrefix[{i}:{mode}]");
        }
    }

    [TestCaseSource(nameof(Cases))]
    public void UniquenessNullsCollationAndScanDirectionKeepTheSortProofSound(string key, string predicate, string order, bool ordered, Durability mode)
    {
        M19UnusedJoinTests.WithDatabases(mode, (db, native) =>
        {
            Both("CREATE TABLE t3(id INTEGER PRIMARY KEY," + key + ");CREATE TABLE t4(c,d,e);CREATE INDEX i4 ON t4(c,d);" +
                "INSERT INTO t3 VALUES(1,2),(2,1),(3,3);INSERT INTO t4 VALUES(1,2,'a'),(1,1,'b'),(2,2,'c'),(2,1,'d'),(3,NULL,'e'),(3,1,'f'),(NULL,2,'g'),(NULL,1,'h')");
            if (key == "b") Both("INSERT INTO t3 VALUES(4,1),(5,2)");
            if (key == "b UNIQUE") Both("INSERT INTO t3 VALUES(4,NULL),(5,NULL)");
            if (key.Contains("TEXT", StringComparison.Ordinal)) Both("INSERT INTO t3 VALUES(4,'B'),(5,'a');INSERT INTO t4 VALUES('B',2,'i'),('B',1,'j'),('a',2,'k'),('a',1,'l')");
            string sql = "SELECT t3.id,b,c,d,e FROM t3 JOIN t4 ON " + predicate + " ORDER BY " + order;
            using var statement = db.Prepare(sql).Statement!;
            for (int repeat = 0; repeat < 2; repeat++)
            {
                statement.GetStatus(StatementStatus.Sorts, reset: true);
                Compare.Rows(Query(native, sql), Read(statement), "ordered");
                Assert.That(statement.GetStatus(StatementStatus.Sorts), ordered ? Is.Zero : Is.GreaterThan(0), "Incomplete or unsafe proofs retain sorting");
                Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
            }
            void Both(string text) { Execute(native, text); db.Execute(text); }
        });
    }
}
