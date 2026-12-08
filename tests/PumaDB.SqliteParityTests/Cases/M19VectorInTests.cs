extern alias Native;

using NativeConnection = Native::Microsoft.Data.Sqlite.SqliteConnection;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.SqliteParity;
using PumaDB.Values;
using static PumaDB.SqliteParityTests.M19PlanAssertions;
using static PumaDB.SqliteParityTests.M19CteMaterializationPlanTests;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19VectorInTests
{
    private const string Setup = "CREATE TABLE t(a INTEGER,b INTEGER,c INTEGER,pad);" +
        "WITH RECURSIVE n(x) AS(VALUES(0) UNION ALL SELECT x+1 FROM n WHERE x<2047) " +
        "INSERT INTO t SELECT x/32,x%32,7,zeroblob(24) FROM n;" +
        "INSERT INTO t VALUES(11,7,7,X'01'),(NULL,1,7,NULL),(11,NULL,7,NULL);" +
        "CREATE TABLE keys(x,y);INSERT INTO keys VALUES(58,5),(11,7),(58,5),(NULL,1),(11,NULL),(NULL,NULL);";
    private const string Tuples = "(58,5),(11,7),(58,5),(NULL,1),(11,NULL),(NULL,NULL)";

    [TestCase("a", false)]
    [TestCase("a", true)]
    [TestCase("a,b", false)]
    [TestCase("a,b", true)]
    [TestCase("b,a", false)]
    [TestCase("b,a", true)]
    [TestCase("a DESC,b", false)]
    [TestCase("a DESC,b", true)]
    [TestCase("b DESC,a DESC", false)]
    [TestCase("b DESC,a DESC", true)]
    [TestCase("a,c,b", false)]
    [TestCase("a,c,b", true)]
    public void TupleProbesRetainPairedValuesAcrossPartialAndReorderedIndexes(string keys, bool subquery)
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeConnection("Data Source=:memory:"); native.Open();
        string setup = Setup + "CREATE INDEX ix ON t(" + keys + ");ANALYZE";
        db.Execute(setup); Execute(native, setup);
        string rhs = subquery ? "SELECT x,y FROM keys" : Tuples;
        string sql = "SELECT rowid,a,b,c,pad FROM t WHERE (a,b) IN(" + rhs + ") AND c=7 ORDER BY rowid";
        using var statement = db.Prepare(sql).Statement!;
        int visits = 0;
        db.SetProgressHandler(1, () => { visits++; return false; });
        var actual = Read(statement);
        db.SetProgressHandler(0, null);
        Compare.Rows(Query(native, sql), actual, "ordered");
        Assert.That(actual, Has.Length.EqualTo(3), "Two tuple keys, with one duplicated table row");
        Assert.That(statement.GetQueryPlan().Select(p => p.Detail), Has.Some.StartsWith("SEARCH t USING INDEX ix"));
        Assert.That(statement.GetStatus(StatementStatus.FullScanSteps), Is.LessThanOrEqualTo(subquery ? 12 : 0));
        Assert.That(visits, Is.LessThan(keys == "a" ? 250 : 100), "Paired fields must not become cross-product probes");
    }

    [TestCase(false)]
    [TestCase(true)]
    public void RebindingAndResetDoNotRetainAnEarlierTupleSet(bool reverse)
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeConnection("Data Source=:memory:"); native.Open();
        string setup = Setup + "CREATE INDEX ix ON t(" + (reverse ? "b,a" : "a,b") + ")";
        db.Execute(setup); Execute(native, setup);
        const string sql = "SELECT rowid,a,b FROM t WHERE (a,b) IN(($a,$b),(11,7)) ORDER BY rowid";
        using var statement = db.Prepare(sql).Statement!;
        foreach ((long? a, long? b) in new (long?, long?)[] { (58,5), (null,5), (11,7), (58,null), (1,2), (58,5) })
        {
            statement.Reset();
            if (a is null) statement.BindNull(1); else statement.Bind(1, a.Value);
            if (b is null) statement.BindNull(2); else statement.Bind(2, b.Value);
            Compare.Rows(Query(native, sql.Replace("$a", a?.ToString() ?? "NULL").Replace("$b", b?.ToString() ?? "NULL")),
                Read(statement), "ordered");
            Assert.That(statement.GetStatus(StatementStatus.FullScanSteps, reset: true), Is.Zero);
        }
    }

    [TestCase("a TEXT COLLATE NOCASE,b BLOB", "a,b")]
    [TestCase("a TEXT COLLATE NOCASE,b BLOB", "b,a")]
    [TestCase("a NUMERIC,b TEXT COLLATE RTRIM", "b,a")]
    [TestCase("a BLOB,b TEXT COLLATE BINARY", "a,b")]
    public void TupleProjectionRetainsAffinityCollationAndStorageClasses(string columns, string index)
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeConnection("Data Source=:memory:"); native.Open();
        string setup = "CREATE TABLE t(" + columns + ");CREATE INDEX ix ON t(" + index + ");" +
            "INSERT INTO t VALUES('A','x'),('a','x'),('a','x '),(1,2),('1','2'),(X'31',X'32'),(NULL,'x'),('a',NULL)";
        db.Execute(setup); Execute(native, setup);
        foreach (string rhs in new[] { "('A','x'),('1',2),(X'31',X'32')", "('a' COLLATE BINARY,'x '),(1,'2'),(NULL,'x')" })
        {
            string sql = "SELECT rowid,a,b,typeof(a),typeof(b) FROM t WHERE (a,b) IN(" + rhs + ") ORDER BY rowid";
            Compare.Rows(Query(native, sql), db.Query(sql).Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered");
        }
    }

    [Test]
    public void SeparateTupleSetsAndScalarMembershipKeepTheirOwnPairing()
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeConnection("Data Source=:memory:"); native.Open();
        const string setup = "CREATE TABLE t(a,b,c,d);CREATE INDEX ix ON t(a,c,b,d);" +
            "WITH n(x) AS(VALUES(1),(2),(3)) INSERT INTO t SELECT a.x,b.x,c.x,d.x FROM n a,n b,n c,n d";
        db.Execute(setup); Execute(native, setup);
        const string sql = "SELECT * FROM t WHERE (a,b) IN((1,3),(2,1),(1,3)) " +
            "AND (c,d) IN((2,3),(1,1)) AND d IN(1,3) ORDER BY a,b,c,d";
        using var statement = db.Prepare(sql).Statement!;
        Compare.Rows(Query(native, sql), Read(statement), "ordered");
        Assert.That(statement.GetStatus(StatementStatus.FullScanSteps), Is.Zero);
    }

    [TestCase(1024)]
    [TestCase(1048576)]
    public void SubqueryTupleStorageSpillsAndIsReleasedBeforeReset(long budget)
    {
        using var db = Database.Open(":memory:", new() { QueryMemoryBytes = budget });
        using var native = new NativeConnection("Data Source=:memory:"); native.Open();
        string setup = Setup + "CREATE INDEX ix ON t(a,b);DELETE FROM keys;" +
            "WITH RECURSIVE n(x) AS(VALUES(0) UNION ALL SELECT x+1 FROM n WHERE x<511) " +
            "INSERT INTO keys SELECT x/32,x%32 FROM n";
        db.Execute(setup); Execute(native, setup);
        const string sql = "SELECT count(*) FROM t WHERE (a,b) IN(SELECT x,y FROM keys)";
        using var statement = db.Prepare(sql).Statement!;
        Compare.Rows(Query(native, sql), Read(statement), "ordered");
        if (budget == 1024) Assert.That(statement.GetStatus(StatementStatus.SpillBytes), Is.GreaterThan(0));
        statement.Reset();
        const string change = "DELETE FROM keys;INSERT INTO keys VALUES(58,5),(11,7),(11,7)";
        db.Execute(change); Execute(native, change);
        Compare.Rows(Query(native, sql), Read(statement), "ordered");
        Assert.That(statement.GetQueryPlan().Select(p => p.Detail), Has.Some.StartsWith("SEARCH t USING COVERING INDEX ix"));
    }

    [TestCase("a")]
    [TestCase("b,a")]
    public void NumericSubqueryAffinityCannotDriveAnIncompatibleTextKey(string index)
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeConnection("Data Source=:memory:"); native.Open();
        string setup = "CREATE TABLE t(a TEXT,b INTEGER);CREATE INDEX ix ON t(" + index + ");" +
            "INSERT INTO t VALUES('01',2),('1',2),('1.0',2),('x',2),('2',1);" +
            "CREATE TABLE rhs(x NUMERIC,y);INSERT INTO rhs VALUES(1,2)";
        db.Execute(setup); Execute(native, setup);
        const string sql = "SELECT rowid,a,b FROM t WHERE (a,b) IN(SELECT x,y FROM rhs) ORDER BY rowid";
        Compare.Rows(Query(native, sql), db.Query(sql).Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered");
    }

    [Test]
    public void NegatedTuplesRetainPartialNullTruthValues()
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeConnection("Data Source=:memory:"); native.Open();
        const string setup = Setup + "CREATE INDEX ix ON t(b,a)";
        db.Execute(setup); Execute(native, setup);
        const string sql = "SELECT rowid,a,b FROM t WHERE (a,b) NOT IN((58,5),(NULL,1),(11,NULL)) ORDER BY rowid";
        Compare.Rows(Query(native, sql), db.Query(sql).Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered");
    }

    [Test]
    public void CorrelatedTupleValuesUseTheCurrentOuterRow()
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeConnection("Data Source=:memory:"); native.Open();
        const string setup = Setup + "CREATE INDEX ix ON t(b,a)";
        db.Execute(setup); Execute(native, setup);
        const string sql = "SELECT x,y,(SELECT count(*) FROM t WHERE (a,b) IN((keys.x,keys.y),(11,7))) FROM keys ORDER BY rowid";
        Compare.Rows(Query(native, sql), db.Query(sql).Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered");
    }

    [Test]
    public void VolatileTupleElementsKeepTheOriginalEvaluationSchedule()
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeConnection("Data Source=:memory:"); native.Open();
        const string setup = "CREATE TABLE t(a,b);INSERT INTO t VALUES(1,1),(2,2),(3,3);CREATE INDEX ix ON t(a,b)";
        db.Execute(setup); Execute(native, setup);
        int managedCalls = 0;
        using var callback = db.RegisterScalar("observe", 1, (context, args) => { managedCalls++; context.SetResult(args[0]); });
        native.CreateFunction("observe", (long value) => value);
        const string sql = "SELECT * FROM t NOT INDEXED WHERE (a,b) IN((observe(1),1),(observe(2),2)) ORDER BY a";
        var expected = db.Query(sql).Select(r => r.Select(CellValue).ToArray()).ToArray();
        int scanCalls = managedCalls;
        managedCalls = 0;
        Compare.Rows(expected, db.Query(sql.Replace(" NOT INDEXED", "")).Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered");
        Assert.That(managedCalls, Is.EqualTo(scanCalls), "Do not introduce eager evaluations of volatile tuple fields");
        Compare.Rows(Query(native, sql), expected, "ordered");
    }
}
