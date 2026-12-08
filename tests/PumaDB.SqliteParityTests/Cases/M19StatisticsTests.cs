extern alias Native;

using NativeConnection = Native::Microsoft.Data.Sqlite.SqliteConnection;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.SqliteParity;
using static PumaDB.SqliteParityTests.M19PlanAssertions;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19StatisticsTests
{
    private const string Setup = "CREATE TABLE t1(a,b,c);INSERT INTO t1 VALUES(1,2,3),(7,8,9),(4,5,6),(10,11,12),(4,8,12),(1,11,111);";

    [TestCase(false)]
    [TestCase(true)]
    public void NoncoveringGroupingUsesIndexOrderUntilStatisticsDisallowIt(bool descending)
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeConnection("Data Source=:memory:"); native.Open();
        void Both(string sql) { db.Execute(sql); Execute(native, sql); }
        Both(Setup + "CREATE INDEX t1a ON t1(a" + (descending ? " DESC" : "") + ");ANALYZE");
        const string sql = "SELECT a,group_concat(b) FROM t1 GROUP BY a";
        using var statement = db.Prepare(sql).Statement!;
        Check(ordered: true);
        statement.Reset();
        Both("UPDATE sqlite_stat1 SET stat=stat||' unordered';ANALYZE sqlite_schema");
        Check(ordered: false);
        Assert.That(statement.GetStatus(StatementStatus.Reprepares), Is.GreaterThan(0));
        statement.Reset();
        Both("ANALYZE t1");
        Check(ordered: true);

        void Check(bool ordered)
        {
            Compare.Rows(Query(native, sql), Read(db, statement), "multiset");
            string access = ordered ? "SCAN t1 USING INDEX t1a" : "SCAN t1";
            Assert.That(Query(native, "EXPLAIN QUERY PLAN " + sql).Select(r => r[3].ToValue()), Does.Contain(access));
            var plan = statement.GetQueryPlan().Select(p => p.Detail).ToArray();
            Assert.That(plan, Does.Contain(access));
            Assert.That(plan.Contains("USE TEMP B-TREE FOR GROUP BY"), Is.EqualTo(!ordered));
        }
    }

    [TestCase("unordered")]
    [TestCase("whatever=5 unordered xyzzy=11")]
    [TestCase("unordered-extra")]
    public void UnorderedStatisticsRetainEqualityButDisableRangesAndOrder(string annotation)
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeConnection("Data Source=:memory:"); native.Open();
        void Both(string sql) { db.Execute(sql); Execute(native, sql); }
        Both(Setup + "CREATE INDEX t1a ON t1(a);ANALYZE;UPDATE sqlite_stat1 SET stat='12345 2';ANALYZE sqlite_schema");
        const string query = "SELECT * FROM t1 WHERE a BETWEEN 3 AND 8 ORDER BY c";
        using var range = db.Prepare(query).Statement!;
        Run(range, query, "SEARCH t1 USING INDEX t1a (a>? AND a<?)", 0);
        range.Reset();
        Both("UPDATE sqlite_stat1 SET stat='12345 2 " + annotation + "';ANALYZE sqlite_schema");
        Run(range, query, "SCAN t1", 6);
        Assert.That(range.GetStatus(StatementStatus.Reprepares), Is.GreaterThan(0));
        range.Reset();
        foreach (string equality in new[] { "a=4", "a IS 4", "a IN(4,7)" })
        {
            string sql = "SELECT * FROM t1 WHERE " + equality + " ORDER BY c";
            using var statement = db.Prepare(sql).Statement!;
            Run(statement, sql, "SEARCH t1 USING INDEX t1a (a=?)", 0);
        }
        const string ordered = "SELECT c FROM t1 ORDER BY a";
        using (var statement = db.Prepare(ordered).Statement!)
        {
            Run(statement, ordered, "SCAN t1", 6);
            Assert.That(statement.GetQueryPlan().Select(p => p.Detail), Does.Contain("USE TEMP B-TREE FOR ORDER BY"));
        }
        const string forced = "SELECT * FROM t1 INDEXED BY t1a WHERE a BETWEEN 3 AND 8 ORDER BY c";
        // The index filters three keys before publishing table candidates;
        // FullScanSteps counts those candidates, not internal index advances.
        using (var statement = db.Prepare(forced).Statement!) Run(statement, forced, "SCAN t1 USING INDEX t1a", 3);
        int managedCalls=0,nativeCalls=0;
        using var callback=db.RegisterScalar("observe",1,(context,args)=>{managedCalls++;context.SetResult(args[0]);});
        native.CreateFunction("observe",(long value)=>{nativeCalls++;return value;});
        string observed=forced.Replace("WHERE a BETWEEN","WHERE observe(a) BETWEEN");
        Compare.Rows(Query(native,observed),db.Query(observed).Select(r=>r.Select(CellValue).ToArray()).ToArray(),"ordered");
        Assert.That(nativeCalls,Is.EqualTo(6));Assert.That(managedCalls,Is.EqualTo(6));
        Both("UPDATE sqlite_stat1 SET stat='12345 2';ANALYZE sqlite_schema");
        Run(range, query, "SEARCH t1 USING INDEX t1a (a>? AND a<?)", 0);

        void Run(Statement statement, string sql, string access, long scans)
        {
            var actual = Read(db, statement);
            Compare.Rows(Query(native, sql), actual, "ordered");
            Assert.That(Query(native, "EXPLAIN QUERY PLAN " + sql).Select(r => r[3].ToValue()), Does.Contain(access));
            Assert.That(statement.GetQueryPlan().Select(p => p.Detail), Does.Contain(access));
            Assert.That(statement.GetStatus(StatementStatus.FullScanSteps, reset: true), Is.EqualTo(scans));
        }
    }

    [TestCase("10", "20", "t1ab")]
    [TestCase("20", "10", "t1ca")]
    [TestCase("0", "10", "t1ab")]
    [TestCase("00010tail", "20", "t1ab")]
    [TestCase("2147483648", "10", "t1ab")]
    public void ExplicitRowSizeStatisticsChooseTheSmallerCoveringIndex(string first, string second, string expectedIndex)
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeConnection("Data Source=:memory:"); native.Open();
        string setup = Setup + "CREATE INDEX t1ab ON t1(a,b);CREATE INDEX t1ca ON t1(c,a);ANALYZE;DELETE FROM sqlite_stat1;" +
            $"INSERT INTO sqlite_stat1 VALUES('t1','t1ab','12345 3 2 x=5 sz={first} y=10'),('t1','t1ca','12345 3 2 whatever sz={second} junk');ANALYZE sqlite_schema";
        db.Execute(setup); Execute(native, setup);
        const string sql = "SELECT count(a) FROM t1";
        using var statement = db.Prepare(sql).Statement!;
        Compare.Rows(Query(native, sql), Read(db, statement), "ordered");
        string access = "SCAN t1 USING COVERING INDEX " + expectedIndex;
        Assert.That(Query(native, "EXPLAIN QUERY PLAN " + sql).Select(r => r[3].ToValue()), Does.Contain(access));
        Assert.That(statement.GetQueryPlan().Select(p => p.Detail), Does.Contain(access));
        Assert.That(statement.GetStatus(StatementStatus.FullScanSteps), Is.EqualTo(6));
    }

    [Test]
    public void ChangedRowSizeStatisticsInvalidateAnAlreadyPreparedAggregate()
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeConnection("Data Source=:memory:"); native.Open();
        void Both(string sql) { db.Execute(sql); Execute(native, sql); }
        Both(Setup + "CREATE INDEX t1ab ON t1(a,b);CREATE INDEX t1ca ON t1(c,a);ANALYZE;DELETE FROM sqlite_stat1;" +
            "INSERT INTO sqlite_stat1 VALUES('t1','t1ab','12345 3 2 sz=10'),('t1','t1ca','12345 3 2 sz=20');ANALYZE sqlite_schema");
        const string sql = "SELECT count(a) FROM t1";
        using var statement = db.Prepare(sql).Statement!;
        Check("SCAN t1 USING COVERING INDEX t1ab"); statement.Reset();
        Both("UPDATE sqlite_stat1 SET stat=CASE idx WHEN 't1ab' THEN '12345 3 2 sz=20' ELSE '12345 3 2 sz=10' END;ANALYZE sqlite_schema");
        Check("SCAN t1 USING COVERING INDEX t1ca"); statement.Reset();
        Assert.That(statement.GetStatus(StatementStatus.Reprepares), Is.GreaterThan(0));
        Both("INSERT INTO sqlite_stat1 VALUES('t1',NULL,'12345 sz=3');ANALYZE sqlite_schema");
        Check("SCAN t1");

        void Check(string expected)
        {
            Compare.Rows(Query(native, sql), Read(db, statement), "ordered");
            Assert.That(Query(native, "EXPLAIN QUERY PLAN " + sql).Select(r => r[3].ToValue()), Does.Contain(expected));
            Assert.That(statement.GetQueryPlan().Select(p => p.Detail), Does.Contain(expected));
        }
    }

    private static Cell[][] Read(Database db, Statement statement)
    {
        var rows = new List<Cell[]>(); ResultCode code;
        while ((code = statement.Step()) == ResultCode.Row)
            rows.Add(Enumerable.Range(0, statement.ColumnCount).Select(i => CellValue(statement.CopyValue(i))).ToArray());
        Assert.That(code, Is.EqualTo(ResultCode.Done), db.LastError?.Message);
        return rows.ToArray();
    }
}
