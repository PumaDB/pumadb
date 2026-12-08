using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Tests.Native;

namespace PumaDB.Tests;

[TestFixture,NonParallelizable]
public sealed class QueryPlannerExtendedTests
{
    [Test]
    public void SkipScanRangesAndInSubqueriesUseBoundedIndexAccess()
    {
        using var db=Database.Open(":memory:",new(){QueryMemoryBytes=1024});using var native=new NativeDatabase();
        string setup="CREATE TABLE t(id INTEGER PRIMARY KEY,a INT,b INT);CREATE INDEX tab ON t(a,b);CREATE TABLE keys(k INT);INSERT INTO keys VALUES(3),(7),(NULL),(3);"+
            "INSERT INTO t VALUES"+string.Join(',',Enumerable.Range(1,300).Select(i=>$"({i},{i%3},{i%50})"))+";ANALYZE";
        db.Execute(setup);native.Execute(setup);
        foreach(string sql in new[]{"SELECT id FROM t WHERE b>=44 ORDER BY id","SELECT id FROM t WHERE a IN (SELECT k%3 FROM keys) AND b>=44 ORDER BY id","SELECT id FROM t WHERE id IN (SELECT k FROM keys) ORDER BY id"})
        {var expected=native.Query(sql);SqlEngineTests.AssertRows(expected.Rows,db.Query(sql));}
        using var skip=db.Prepare("SELECT id FROM t WHERE b>=44").Statement!;Assert.That(skip.GetQueryPlan().Any(p=>p.Detail.Contains("SKIP-SCAN",StringComparison.Ordinal)),Is.True);
        using var included=db.Prepare("SELECT id FROM t WHERE id IN (SELECT k FROM keys)").Statement!;Assert.That(included.GetQueryPlan().Any(p=>p.Detail.StartsWith("SEARCH",StringComparison.Ordinal)),Is.True);
    }
    [TestCase(false)] [TestCase(true)]
    public void LikeParameterPlanningHonorsStabilityAndBindings(bool stable)
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        const string setup="CREATE TABLE t(k TEXT COLLATE NOCASE,v);CREATE INDEX tk ON t(k);INSERT INTO t VALUES('Alpha',1),('a_percent',2),('Beta',3),('éclair',4),('élan',5)";
        db.Execute(setup);native.Execute(setup);db.QueryPlannerStability=stable;
        using var statement=db.Prepare("SELECT v FROM t WHERE k LIKE ?1 ORDER BY v").Statement!;
        foreach(string pattern in new[]{"a%","%a%","é%","none%"})
        {
            statement.BindText(1,pattern);var actual=new List<long>();while(statement.Step()==PumaDB.Core.ResultCode.Row)actual.Add(statement.GetInt64(0));
            Assert.That(actual,Is.EqualTo(native.Query("SELECT v FROM t WHERE k LIKE '"+pattern+"' ORDER BY v").Rows.Select(r=>r[0].Integer)));
            if(!stable && pattern!="%a%")Assert.That(statement.GetQueryPlan().Any(p=>p.Detail.StartsWith("SEARCH",StringComparison.Ordinal)),Is.True);
            statement.Reset();
        }
        Assert.That(statement.GetStatus(StatementStatus.Reprepares),stable?Is.Zero:Is.EqualTo(4));
        foreach(string sql in new[]{"SELECT v FROM t WHERE k LIKE 'a!_%' ESCAPE '!'","SELECT v FROM t WHERE k LIKE 'é%' ORDER BY v"})SqlEngineTests.AssertRows(native.Query(sql).Rows,db.Query(sql));
    }
    [TestCase("SELECT a,b,c FROM t WHERE a='k2' AND b>=15 ORDER BY b DESC")]
    [TestCase("SELECT a,b FROM t WHERE c=3 ORDER BY a,b")]
    [TestCase("SELECT a,b,d FROM t WHERE c=3 ORDER BY a,b")]
    [TestCase("SELECT * FROM t NOT INDEXED WHERE a='k2' ORDER BY b DESC")]
    [TestCase("SELECT * FROM t WHERE a IN ('k1','K2') AND b BETWEEN 10 AND 40 ORDER BY a,b")]
    [TestCase("SELECT a,b FROM t WHERE b>10 AND (a='k1' OR c=3) ORDER BY a,b")]
    [TestCase("SELECT a,b,c FROM t WHERE c=3 OR a='K1' ORDER BY a,b")]
    public void WithoutRowidIndexPathsMatchNative(string sql)
    {
        using var db=Database.Open(":memory:",new(){Storage=new(){CachePages=1},QueryMemoryBytes=2048});using var native=new NativeDatabase();
        string setup="CREATE TABLE t(a TEXT COLLATE NOCASE,b INT,c INT,d TEXT,PRIMARY KEY(a,b DESC)) WITHOUT ROWID;CREATE INDEX tc ON t(c);"+
            "INSERT INTO t VALUES"+string.Join(',',Enumerable.Range(1,130).Select(i=>$"('k{i%7}',{i},{i%5},'{new string('x',100)}')"))+";ANALYZE";
        db.Execute(setup);native.Execute(setup);var expected=native.Query(sql);Assert.That(expected.ResultCode,Is.Zero,expected.Error);
        SqlEngineTests.AssertRows(expected.Rows,db.Query(sql));
    }
    [Test]
    public void VirtualBestIndexRunsDuringPreparation()
    {
        using var db=Database.Open(":memory:");var module=new PlanningModule();db.RegisterModule("planned",module);
        using var statement=db.Prepare("SELECT * FROM planned WHERE a=2").Statement!;
        Assert.That(module.Calls,Is.GreaterThan(0));int prepared=module.Calls;
        Assert.That(statement.Step(),Is.EqualTo(PumaDB.Core.ResultCode.Done));Assert.That(module.Calls,Is.EqualTo(prepared));
    }
    private sealed class PlanningModule:VirtualTableModule
    {
        internal int Calls;public override bool EponymousOnly=>true;
        public override VirtualTable Connect(VirtualTableContext context,IReadOnlyList<string> arguments)=>new Table(this);
        private sealed class Table(PlanningModule module):VirtualTable
        {
            public override string Declaration=>"CREATE TABLE x(a)";
            public override void BestIndex(VirtualIndexInfo info)=>module.Calls++;
            public override VirtualTableCursor Open()=>new Cursor();
        }
        private sealed class Cursor:VirtualTableCursor
        {
            public override void Filter(int indexNumber,string? indexString,IReadOnlyList<VirtualTableArgument> arguments){}
            public override bool Eof=>true;public override void Next(){}
            public override PumaDB.Values.SqlValue Column(int ordinal)=>default;
        }
    }
}
