extern alias Native;

using PumaDB.Api;
using PumaDB.Core;
using PumaDB.SqliteParity;
using PumaDB.Storage;
using static PumaDB.SqliteParityTests.M19PlanAssertions;
using static PumaDB.SqliteParityTests.M19UnusedJoinTests;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19UsingNameResolutionTests
{
    [TestCase(Durability.Normal), TestCase(Durability.Full)]
    public void OriginalCorrelatedSelfJoinUsingRetainsMergedNames(Durability mode)
    {
        WithDatabases(mode, (db, native) =>
        {
            const string setup = "CREATE TABLE t1(a INTEGER PRIMARY KEY,b AS('Y') UNIQUE);INSERT INTO t1(a) VALUES(10)";
            const string sql = "SELECT * FROM t1 JOIN t1 USING(a,b) WHERE ((SELECT t1.a FROM t1 AS x GROUP BY b) AND b=0) OR a=10";
            Execute(native, setup); db.Execute(setup);
            var expected = Query(native, sql);
            Compare.Rows([[Cell.From(10L), Cell.From("Y")]], expected, "ordered", "Original select1-20.10 golden");
            using var statement = db.Prepare(sql).Statement!;
            Assert.That(statement, Is.Not.Null, db.LastError?.Message);
            Compare.Rows(expected, M19CteMaterializationPlanTests.Read(statement), "ordered");
        });
    }

    private static IEnumerable<TestCaseData> Cases()
    {
        foreach (var mode in new[] { Durability.Normal, Durability.Full })
        foreach (string join in new[] { "JOIN", "LEFT JOIN", "RIGHT JOIN", "FULL JOIN", "NATURAL JOIN", "NATURAL FULL JOIN" })
        foreach (bool correlated in new[] { false, true })
            yield return new TestCaseData(join, correlated, mode);
    }

    [TestCaseSource(nameof(Cases))]
    public void RepeatedQualifierUsesTheCorrectJoinedKey(string join, bool correlated, Durability mode)
    {
        WithDatabases(mode, (db, native) =>
        {
            const string setup = "CREATE TABLE l(k,a);CREATE TABLE r(k,b);" +
                "INSERT INTO l VALUES(1,'one'),(2,'two'),(NULL,'ln');INSERT INTO r VALUES(2,'two'),(3,'three'),(NULL,'rn');" +
                "CREATE TABLE probe(v);INSERT INTO probe VALUES(1)";
            string expression = correlated ? "(SELECT x.k FROM probe LIMIT 1)" : "x.k";
            string sql = "SELECT " + expression + ",a,b FROM l AS x " + join + " r AS x" +
                (join.StartsWith("NATURAL", StringComparison.Ordinal) ? "" : " USING(k)") + " ORDER BY 1,2,3";
            Execute(native, setup); db.Execute(setup);
            using var statement = db.Prepare(sql).Statement!;
            Assert.That(statement, Is.Not.Null, db.LastError?.Message);
            for (int repeat = 0; repeat < 3; repeat++)
            {
                Compare.Rows(Query(native, sql), M19CteMaterializationPlanTests.Read(statement), "ordered");
                Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
                string change = repeat == 0 ? "SAVEPOINT s;INSERT INTO r VALUES(1,'matched');INSERT INTO l VALUES(4,'four')" : "ROLLBACK TO s;RELEASE s";
                if (repeat != 2) { Execute(native, change); db.Execute(change); }
            }
        });
    }

    [TestCase(Durability.Normal), TestCase(Durability.Full)]
    public void QualifiedMergeExcludesOtherAliasesAndKeepsRealAmbiguity(Durability mode)
    {
        WithDatabases(mode, (db, native) =>
        {
            const string setup = "CREATE TABLE l(k,v);CREATE TABLE r(k,v);CREATE TABLE z(k,v);" +
                "INSERT INTO l VALUES(1,'l'),(2,'l2');INSERT INTO r VALUES(2,'r2'),(3,'r');INSERT INTO z VALUES(4,'z')";
            Execute(native, setup); db.Execute(setup);
            foreach (string sql in new[]
            {
                "SELECT x.k,z.k FROM l x FULL JOIN r x USING(k) FULL JOIN z z USING(k) ORDER BY 1,2",
                "SELECT x.k FROM l x FULL JOIN r x USING(k) FULL JOIN z x USING(k) ORDER BY 1",
                "SELECT x.k FROM l x FULL JOIN r x USING(k) RIGHT JOIN z x USING(k) ORDER BY 1",
                "SELECT x.k FROM l x RIGHT JOIN r x USING(k) FULL JOIN z x USING(k) ORDER BY 1"
            })
            {
                using var statement = db.Prepare(sql).Statement!;
                Assert.That(statement, Is.Not.Null, db.LastError?.Message);
                Compare.Rows(Query(native, sql), M19CteMaterializationPlanTests.Read(statement), "ordered", sql);
            }
            foreach (string sql in new[]
            {
                "SELECT x.v FROM l x JOIN r x USING(k)",
                "SELECT x.k FROM l x JOIN r x ON x.k=x.k",
                "SELECT x.k FROM l x JOIN r x USING(k),z x",
                "SELECT x.rowid FROM l x JOIN r x USING(k)",
                "SELECT (SELECT x.v) FROM l x FULL JOIN r x USING(k)"
            })
            {
                Assert.Throws<Native::Microsoft.Data.Sqlite.SqliteException>(() => Query(native, sql));
                string error = SQLitePCL.raw.sqlite3_errmsg(native.Handle!).utf8_to_string();
                var prepared = db.Prepare(sql); using var statement = prepared.Statement;
                Assert.That(prepared.Code, Is.EqualTo(ResultCode.Error), sql);
                Assert.That(db.LastError?.Message, Is.EqualTo(error), sql);
            }
        });
    }
}
