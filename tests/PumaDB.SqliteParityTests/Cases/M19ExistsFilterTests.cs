extern alias Native;

using NativeConnection = Native::Microsoft.Data.Sqlite.SqliteConnection;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.SqliteParity;
using static PumaDB.SqliteParityTests.M19PlanAssertions;
using static PumaDB.SqliteParityTests.M19CteMaterializationPlanTests;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19ExistsFilterTests
{
    private const string Setup = "CREATE TABLE a(x);CREATE TABLE b(y);CREATE TABLE probe(k PRIMARY KEY);" +
        "WITH RECURSIVE n(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<256) INSERT INTO a SELECT x FROM n;" +
        "INSERT INTO b SELECT x FROM a WHERE x<=64;INSERT INTO probe VALUES(2),(4),(8);ANALYZE";

    [Test]
    public void AnIndependentExistsFilterRunsBeforeTheUnrelatedJoinLoop()
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeConnection("Data Source=:memory:"); native.Open();
        db.Execute(Setup); Execute(native, Setup);
        const string sql = "SELECT count(*) FROM a,b WHERE EXISTS(SELECT 1 FROM probe WHERE k=b.y)";
        using var statement = db.Prepare(sql).Statement!;
        Compare.Rows(Query(native, sql), Read(statement), "ordered");
        Assert.That(statement.GetStatus(StatementStatus.FullScanSteps), Is.LessThanOrEqualTo(64 + 3 * 256 + 64 * 3),
            "Filter 64 b rows, visit 256 a rows for each match, and permit up to three probe rows per b");
        Assert.That(statement.GetQueryPlan()[0].Detail, Is.EqualTo("SCAN b"));
    }

    [TestCase("EXISTS(SELECT 1 FROM probe WHERE k=b.y AND k=a.x)")]
    [TestCase("EXISTS(SELECT 1 FROM probe a WHERE a.k=b.y)")]
    [TestCase("NOT EXISTS(SELECT 1 FROM probe WHERE k=b.y)")]
    [TestCase("EXISTS(SELECT 1 FROM probe WHERE k=b.y) OR a.x=1")]
    [TestCase("EXISTS(SELECT 1 FROM probe WHERE k=b.y LIMIT 0)")]
    public void ExistsDependenciesAndShadowingRetainTheFullTruthCondition(string predicate)
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeConnection("Data Source=:memory:"); native.Open();
        db.Execute(Setup); Execute(native, Setup);
        string sql = "SELECT a.x,b.y FROM a,b WHERE a.x<4 AND " + "(" + predicate + ") ORDER BY a.x,b.y";
        Compare.Rows(Query(native, sql), db.Query(sql).Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered");
    }

    [TestCase("CROSS JOIN")]
    [TestCase("LEFT JOIN")]
    public void JoinBarriersRemainInPlace(string join)
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeConnection("Data Source=:memory:"); native.Open();
        db.Execute(Setup); Execute(native, Setup);
        string sql = "SELECT a.x,b.y FROM a " + join + " b" + (join == "LEFT JOIN" ? " ON a.x=b.y" : "") +
            " WHERE a.x IN(2,3,100) AND NOT EXISTS(SELECT 1 FROM probe WHERE k=b.y) ORDER BY a.x,b.y";
        Compare.Rows(Query(native, sql), db.Query(sql).Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered");
    }

    [Test]
    public void AVolatileSubqueryKeepsItsPerJoinedRowEvaluations()
    {
        using var db = Database.Open(":memory:");
        db.Execute("CREATE TABLE a(x);INSERT INTO a VALUES(1),(2),(3);CREATE TABLE b(y);INSERT INTO b VALUES(1),(2)");
        int calls = 0;
        using var registration = db.RegisterScalar("visit", 1, (context, args) => { calls++; context.SetResult(args[0]); });
        const string sql = "SELECT count(*) FROM a,b WHERE EXISTS(SELECT 1 WHERE visit(b.y)>0)";
        Assert.That(db.Query(sql)[0][0].Integer, Is.EqualTo(6));
        Assert.That(calls, Is.EqualTo(6));
    }

    [Test]
    public void SameNamedTablesInDifferentSchemasDoNotHideALaterDependency()
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeConnection("Data Source=:memory:"); native.Open();
        const string setup = Setup + ";ATTACH ':memory:' AS aux;CREATE TABLE aux.b(y);INSERT INTO aux.b VALUES(2),(4)";
        db.Execute(setup); Execute(native, setup);
        const string sql = "SELECT a.x,b.y FROM a CROSS JOIN main.b WHERE a.x<4 AND " +
            "EXISTS(SELECT 1 FROM aux.b WHERE aux.b.y=main.b.y) ORDER BY a.x,b.y";
        Compare.Rows(Query(native, sql), db.Query(sql).Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered");
    }

    [Test]
    public void AShadowedLocalTableStillAllowsTheIndependentFilterFirst()
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeConnection("Data Source=:memory:"); native.Open();
        const string setup = "CREATE TABLE a1(c,b INTEGER,a TEXT,PRIMARY KEY(a,b));" +
            "INSERT INTO a1(rowid,c,b,a) VALUES(3,'0x03',1,1),(14,'0x0E',2,2),(15,'0x0F',3,3),(92,'0x5C',4,4);" +
            "CREATE TABLE a2(x BLOB,y BLOB);INSERT INTO a2 VALUES(1,1),(2,'2'),('3',3),('4','4')";
        db.Execute(setup); Execute(native, setup);
        const string sql = "SELECT a1.rowid FROM a1,a2 WHERE EXISTS(SELECT 1 FROM a1 WHERE a=x AND b=y)";
        using var statement = db.Prepare(sql).Statement!;
        Compare.Rows(Query(native, sql), Read(statement), "ordered");
        Assert.That(statement.GetQueryPlan()[0].Detail, Is.EqualTo("SCAN a2"));
    }

    [TestCase("SELECT a.x,q.y FROM a CROSS JOIN (SELECT y FROM b LIMIT 5) q WHERE a.x<4 AND EXISTS(SELECT 1 FROM probe WHERE k=q.y) ORDER BY a.x,q.y")]
    [TestCase("SELECT a.x,b.y FROM (a CROSS JOIN b) WHERE a.x<4 AND EXISTS(SELECT 1 FROM probe WHERE k=b.y) ORDER BY a.x,b.y")]
    [TestCase("SELECT p.k,(SELECT count(*) FROM a,b WHERE EXISTS(SELECT 1 FROM probe z WHERE z.k=b.y AND z.k=p.k)) FROM probe p ORDER BY p.k")]
    public void NestedSourcesAndOuterAncestorsRetainTheirLexicalScope(string sql)
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeConnection("Data Source=:memory:"); native.Open();
        db.Execute(Setup); Execute(native, Setup);
        Compare.Rows(Query(native, sql), db.Query(sql).Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered");
    }
}
