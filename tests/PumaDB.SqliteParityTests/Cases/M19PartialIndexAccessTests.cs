extern alias Native;

using NativeConnection = Native::Microsoft.Data.Sqlite.SqliteConnection;
using NativeException = Native::Microsoft.Data.Sqlite.SqliteException;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.SqliteParity;
using static PumaDB.SqliteParityTests.M19PlanAssertions;
using static PumaDB.SqliteParityTests.M19CteMaterializationPlanTests;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19PartialIndexAccessTests
{
    [TestCase("TABLE")]
    [TestCase("VIEW")]
    [TestCase("INDEX")]
    [TestCase("TRIGGER")]
    public void ConditionalDropResolvesAnUnopenedTempSchema(string kind)
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeConnection("Data Source=:memory:"); native.Open();
        string sql = "DROP " + kind + " IF EXISTS temp.absent";
        Execute(native, sql); db.Execute(sql);
        Assert.That(db.Changes, Is.Zero);
        sql = "DROP " + kind + " temp.absent";
        string expected = "no such " + kind.ToLowerInvariant() + ": temp.absent";
        Assert.That(Assert.Throws<NativeException>(() => Execute(native, sql))!.Message, Does.Contain(expected));
        Assert.That(Assert.Throws<EngineException>(() => db.Execute(sql))!.Message, Is.EqualTo(expected));
        db.Execute("CREATE TEMP TABLE t(x);INSERT INTO temp.t VALUES(7)");
        Execute(native, "CREATE TEMP TABLE t(x);INSERT INTO temp.t VALUES(7)");
        Compare.Rows(Query(native, "SELECT * FROM temp.t"), db.Query("SELECT * FROM temp.t").Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered");
    }

    [TestCase(false)]
    [TestCase(true)]
    public void MissingPartialIndexStatisticsDoNotHideAnEmptySeek(bool withoutRowid)
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeConnection("Data Source=:memory:"); native.Open();
        string setup = "CREATE TABLE t(x INTEGER PRIMARY KEY,y)" + (withoutRowid ? " WITHOUT ROWID" : "") +
            ";CREATE INDEX ty ON t(y) WHERE y IS NOT NULL;INSERT INTO t(x) VALUES(1),(2);ANALYZE";
        db.Execute(setup); Execute(native, setup);
        const string sql = "SELECT 1 FROM t WHERE y=5";
        using var statement = db.Prepare(sql).Statement!;
        foreach (string change in new[] { "", "INSERT INTO t VALUES(3,5)", "ANALYZE", "DELETE FROM sqlite_stat1 WHERE idx='ty';ANALYZE sqlite_schema" })
        {
            if (change.Length != 0) { db.Execute(change); Execute(native, change); }
            const string statistics = "SELECT tbl,idx,stat FROM sqlite_stat1 ORDER BY tbl,idx";
            Compare.Rows(Query(native, statistics), db.Query(statistics).Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered");
            Compare.Rows(Query(native, sql), Read(statement), "ordered");
            Assert.That(Query(native, "EXPLAIN QUERY PLAN " + sql).Select(r => r[3].ToValue()), Does.Contain("SEARCH t USING COVERING INDEX ty (y=?)"));
            Assert.That(statement.GetQueryPlan().Select(p => p.Detail), Does.Contain("SEARCH t USING COVERING INDEX ty (y=?)"), "After: " + change);
            Assert.That(statement.GetStatus(StatementStatus.FullScanSteps, reset: true), Is.Zero);
            statement.Reset();
        }
    }

    [TestCase("a=1 AND b=2 AND c=3", "d", true)]
    [TestCase("c=3 AND 2=b AND a=1", "d DESC", true)]
    [TestCase("a=1 AND b=2", "d DESC", false)]
    [TestCase("a=1 AND b=2 AND (c=3 OR c IS NULL)", "d", false)]
    public void PartialIndexMembershipPreservesOrderedScansAndMissingPredicateGuards(string predicate, string order, bool indexed)
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeConnection("Data Source=:memory:"); native.Open();
        const string setup = "CREATE TABLE t(a,b,c,d,e INTEGER PRIMARY KEY);" +
            "INSERT INTO t VALUES(1,2,3,4,5),(2,3,4,5,6),(3,4,5,6,7),(1,2,3,8,9),(1,2,NULL,2,10);" +
            "CREATE INDEX td ON t(d) WHERE a=1 AND b=2 AND c=3";
        db.Execute(setup); Execute(native, setup);
        string sql = "SELECT e FROM t WHERE " + predicate + " ORDER BY " + order;
        using var statement = db.Prepare(sql).Statement!;
        for (int repeat = 0; repeat < 2; repeat++)
        {
            Compare.Rows(Query(native, sql), Read(statement), "ordered");
            Assert.That(Query(native, "EXPLAIN QUERY PLAN " + sql).Any(r => r[3].ToValue()!.ToString()!.Contains("INDEX td", StringComparison.Ordinal)), Is.EqualTo(indexed));
            Assert.That(statement.GetQueryPlan().Any(p => p.Detail.Contains("INDEX td", StringComparison.Ordinal)), Is.EqualTo(indexed));
            Assert.That(statement.GetStatus(StatementStatus.Sorts, reset: true), Is.EqualTo(indexed ? 0 : 1));
            statement.Reset();
        }
    }

    [TestCase("")]
    [TestCase(" AND c<>98")]
    public void NoncoveringPartialFullScansReadOnlyTheIndexPopulation(string residual)
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeConnection("Data Source=:memory:"); native.Open();
        const string setup = "CREATE TABLE t(a,b,c);CREATE INDEX ta ON t(a) WHERE b<>99;" +
            "WITH RECURSIVE n(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<64) " +
            "INSERT INTO t SELECT x,CASE WHEN x<=8 THEN 1 ELSE 99 END,CASE WHEN x%3=0 THEN 98 ELSE x END FROM n";
        db.Execute(setup); Execute(native, setup);
        string sql = "SELECT a FROM t WHERE b<>99" + residual;
        using var statement = db.Prepare(sql).Statement!;
        for (int repeat = 0; repeat < 2; repeat++)
        {
            Compare.Rows(Query(native, sql), Read(statement), "ordered");
            Assert.That(Query(native, "EXPLAIN QUERY PLAN " + sql).Any(r => r[3].ToValue()!.ToString()!.Contains("INDEX ta", StringComparison.Ordinal)), Is.True);
            Assert.That(statement.GetQueryPlan().Any(p => p.Detail.Contains("INDEX ta", StringComparison.Ordinal)), Is.True);
            Assert.That(statement.GetStatus(StatementStatus.FullScanSteps, reset: true), Is.InRange(1L, 8L));
            Assert.That(statement.GetStatus(StatementStatus.Sorts, reset: true), Is.Zero);
            statement.Reset();
        }
    }

    [TestCase("")]
    [TestCase(" WHERE r.b IS NULL")]
    public void PartialIndexOnAnOuterJoinPreservesUnmatchedRowsAndItsPlanAnnotation(string filter)
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeConnection("Data Source=:memory:"); native.Open();
        const string setup = "CREATE TABLE l(a);INSERT INTO l VALUES(1),(2),(3);" +
            "CREATE TABLE r(a,b);CREATE INDEX ra ON r(a) WHERE b=1;INSERT INTO r VALUES(1,1),(2,2),(3,1)";
        db.Execute(setup); Execute(native, setup);
        string sql = "SELECT l.a,r.a,r.b FROM l LEFT JOIN r ON r.a=l.a AND r.b=1" + filter + " ORDER BY l.a";
        using var statement = db.Prepare(sql).Statement!;
        Compare.Rows(Query(native, sql), Read(statement), "ordered");
        string detail = "SEARCH r USING INDEX ra (a=?) LEFT-JOIN";
        Assert.That(Query(native, "EXPLAIN QUERY PLAN " + sql).Select(r => r[3].ToValue()), Does.Contain(detail));
        Assert.That(statement.GetQueryPlan().Select(p => p.Detail), Does.Contain(detail));
    }
}
