extern alias Native;

using NativeConnection = Native::Microsoft.Data.Sqlite.SqliteConnection;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.SqliteParity;
using static PumaDB.SqliteParityTests.M19PlanAssertions;
using static PumaDB.SqliteParityTests.M19CteMaterializationPlanTests;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19VectorRangeTests
{
    private const string Setup = "CREATE TABLE t(a INTEGER,b INTEGER,c INTEGER,pad);" +
        "WITH RECURSIVE n(x) AS(VALUES(0) UNION ALL SELECT x+1 FROM n WHERE x<2047) " +
        "INSERT INTO t SELECT 7,x,3,zeroblob(24) FROM n;" +
        "INSERT INTO t VALUES(7,2040,3,X'01'),(NULL,1,3,NULL),(7,NULL,3,NULL);";

    [TestCase("a,b", "(a,b)>(7,2040)", "a,b", 7)]
    [TestCase("a DESC,b DESC", "(a,b)>(7,2040)", "a DESC,b DESC", 7)]
    [TestCase("a,b", "(a,b)<(7,7)", "a,b", 7)]
    [TestCase("a DESC,b DESC", "(a,b)<(7,7)", "a DESC,b DESC", 7)]
    [TestCase("a,b", "(a,b)>=(7,2040)", "a DESC,b DESC", 9)]
    [TestCase("a DESC,b DESC", "(a,b)<=(7,7)", "a,b", 8)]
    [TestCase("c,a,b", "c=3 AND (a,b)>(7,2040)", "a,b", 7)]
    [TestCase("c,a DESC,b DESC", "c=3 AND (a,b)<(7,7)", "a DESC,b DESC", 7)]
    [TestCase("c,a,b", "c=3 AND (a,b) BETWEEN (7,1000) AND (7,1008)", "a,b", 9)]
    [TestCase("c,a DESC,b DESC", "c=3 AND (7,1000)<=(a,b) AND (7,1008)>=(a,b)", "a,b", 9)]
    public void ConsecutiveTupleFieldsBoundTheActualIndexWork(string index, string predicate, string order, int rows)
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeConnection("Data Source=:memory:"); native.Open();
        string setup = Setup + "CREATE INDEX ix ON t(" + index + ")";
        db.Execute(setup); Execute(native, setup);
        string sql = "SELECT rowid,a,b,c,pad FROM t WHERE " + predicate + " ORDER BY " + order + ",rowid";
        using var statement = db.Prepare(sql).Statement!;
        int visits = 0;
        db.SetProgressHandler(1, () => { visits++; return false; });
        var actual = Read(statement);
        db.SetProgressHandler(0, null);
        Compare.Rows(Query(native, sql), actual, "ordered");
        Assert.That(actual, Has.Length.EqualTo(rows));
        Assert.That(statement.GetQueryPlan().Select(p => p.Detail), Has.Some.Contains("(a,b)"));
        Assert.That(visits, Is.LessThan(100), "The 2,048 equal first components must not all be visited");
        Assert.That(statement.GetStatus(StatementStatus.FullScanSteps), Is.Zero);
    }

    [TestCase("a,b")]
    [TestCase("a DESC,b DESC")]
    [TestCase("a,b DESC")]
    [TestCase("a")]
    public void RebindingRetainsPartialBoundsNullsDuplicatesAndTheFullTupleResidual(string index)
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeConnection("Data Source=:memory:"); native.Open();
        string setup = Setup + "INSERT INTO t VALUES(8,NULL,3,NULL),(6,NULL,3,NULL);CREATE INDEX ix ON t(" + index + ")";
        db.Execute(setup); Execute(native, setup);
        const string sql = "SELECT rowid,a,b FROM t WHERE (a,b)>($a,$b) ORDER BY rowid";
        using var statement = db.Prepare(sql).Statement!;
        foreach ((long? a, long? b) in new (long?, long?)[] { (7,2040), (7,null), (null,0), (8,0), (6,0), (7,2040) })
        {
            statement.Reset();
            if (a is null) statement.BindNull(1); else statement.Bind(1, a.Value);
            if (b is null) statement.BindNull(2); else statement.Bind(2, b.Value);
            Compare.Rows(Query(native, sql.Replace("$a", a?.ToString() ?? "NULL").Replace("$b", b?.ToString() ?? "NULL")),
                Read(statement), "ordered");
        }
    }

    [TestCase("a TEXT COLLATE NOCASE,b BLOB", "a,b")]
    [TestCase("a INTEGER,b TEXT COLLATE RTRIM", "a,b")]
    [TestCase("a BLOB,b NUMERIC", "a DESC,b DESC")]
    [TestCase("a TEXT COLLATE NOCASE,b TEXT", "a,b COLLATE NOCASE")]
    public void TupleBoundsRetainEveryStorageClassAndComparisonCollation(string columns, string index)
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeConnection("Data Source=:memory:"); native.Open();
        string setup = "CREATE TABLE t(" + columns + ");CREATE INDEX ix ON t(" + index + ");" +
            "INSERT INTO t VALUES('A','x'),('a','x'),('a','x '),(1,2),('1','2'),(X'31',X'32'),(NULL,'x'),('a',NULL)";
        db.Execute(setup); Execute(native, setup);
        foreach (string op in new[] { ">", ">=", "<", "<=" })
        foreach (string bound in new[] { "('A','x')", "('a' COLLATE BINARY,'x ')", "(1,2)", "(NULL,'x')", "('a',NULL)" })
        {
            string sql = "SELECT rowid,a,b,typeof(a),typeof(b) FROM t INDEXED BY ix WHERE (a,b)" + op + bound + " ORDER BY rowid";
            Compare.Rows(Query(native, sql), db.Query(sql).Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered");
        }
    }

    [Test]
    public void ACorrelatedTailUsesTheCurrentOuterRowWithAConstantFirstBound()
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeConnection("Data Source=:memory:"); native.Open();
        const string setup = Setup + "CREATE INDEX ix ON t(a,b);CREATE TABLE rhs(x);INSERT INTO rhs VALUES(2040),(7),(NULL)";
        db.Execute(setup); Execute(native, setup);
        const string sql = "SELECT x,(SELECT count(*) FROM t WHERE (a,b)>(7,rhs.x)) FROM rhs ORDER BY rowid";
        Compare.Rows(Query(native, sql), db.Query(sql).Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered");
    }

    [Test]
    public void AnIncompatibleTailAffinityCannotExcludeMatchingTextKeys()
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeConnection("Data Source=:memory:"); native.Open();
        const string setup = "CREATE TABLE t(a INTEGER,b TEXT);CREATE INDEX ix ON t(a,b);" +
            "INSERT INTO t VALUES(1,'02'),(1,'2'),(1,'10'),(1,'x'),(2,NULL);CREATE TABLE rhs(x NUMERIC);INSERT INTO rhs VALUES(2)";
        db.Execute(setup); Execute(native, setup);
        const string sql = "SELECT t.rowid,a,b FROM rhs CROSS JOIN t INDEXED BY ix WHERE (a,b)>(1,rhs.x) ORDER BY t.rowid";
        Compare.Rows(Query(native, sql), db.Query(sql).Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered");
    }

    [TestCase(false, false)]
    [TestCase(false, true)]
    [TestCase(true, false)]
    [TestCase(true, true)]
    public void WithoutRowidPrimaryAndSecondaryRangesRetainTheirPhysicalKeyOrder(bool secondary, bool reverse)
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeConnection("Data Source=:memory:"); native.Open();
        string setup = "CREATE TABLE t(a,b,c,pad,PRIMARY KEY(a DESC,b DESC)) WITHOUT ROWID;" +
            "WITH RECURSIVE n(x) AS(VALUES(0) UNION ALL SELECT x+1 FROM n WHERE x<2047) INSERT INTO t SELECT 7,x,x,zeroblob(16) FROM n;" +
            (secondary ? "CREATE INDEX ix ON t(a,c)" : "");
        db.Execute(setup); Execute(native, setup);
        string columns = secondary ? "a,c" : "a,b";
        string sql = "SELECT a,b,c,pad FROM t" + (secondary ? " INDEXED BY ix" : "") + " WHERE (" + columns +
            ") BETWEEN (7,2040) AND (7,2047) ORDER BY a" + (reverse ? " DESC" : "") + ",b" + (reverse ? " DESC" : "");
        using var statement = db.Prepare(sql).Statement!;
        int visits = 0;
        db.SetProgressHandler(1, () => { visits++; return false; });
        var actual = Read(statement);
        db.SetProgressHandler(0, null);
        Compare.Rows(Query(native, sql), actual, "ordered");
        Assert.That(visits, Is.LessThan(100));
        Assert.That(statement.GetQueryPlan().Select(p => p.Detail), Has.Some.Contains("(" + columns + ")"));
    }

    [TestCase("a,b,c")]
    [TestCase("a,b,c DESC")]
    [TestCase("a,b")]
    public void PartialThreeFieldBoundsRetainTheUnindexedSuffix(string index)
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeConnection("Data Source=:memory:"); native.Open();
        string setup = Setup + "INSERT INTO t VALUES(7,2040,NULL,NULL),(7,2040,2,NULL),(7,2040,4,NULL);CREATE INDEX ix ON t(" + index + ")";
        db.Execute(setup); Execute(native, setup);
        foreach (string op in new[] { ">", ">=", "<", "<=" })
        {
            string sql = "SELECT rowid,a,b,c FROM t WHERE (a,b,c)" + op + "(7,2040,3) ORDER BY rowid";
            Compare.Rows(Query(native, sql), db.Query(sql).Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered");
        }
    }
}
