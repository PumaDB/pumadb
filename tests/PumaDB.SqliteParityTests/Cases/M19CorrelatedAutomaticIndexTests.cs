extern alias Native;

using NativeConnection = Native::Microsoft.Data.Sqlite.SqliteConnection;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.SqliteParity;
using static PumaDB.SqliteParityTests.M19PlanAssertions;
using static PumaDB.SqliteParityTests.M19CteMaterializationPlanTests;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19CorrelatedAutomaticIndexTests
{
    [TestCase(1024)]
    [TestCase(2 * 1024 * 1024)]
    public void IndependentDerivedInputIsIndexedOnceAcrossCorrelatedProbes(int budget)
    {
        using var db=Database.Open(":memory:",new(){QueryMemoryBytes=budget});
        using var native=new NativeConnection("Data Source=:memory:");native.Open();
        int managedCalls=0,nativeCalls=0;
        using var observer=db.RegisterScalar("observe",1,(context,args)=>{managedCalls++;context.SetResult(args[0]);});
        native.CreateFunction("observe",(long value)=>{nativeCalls++;return value;});
        const string setup="CREATE TABLE input(k,v);CREATE TABLE probes(k);"+
            "WITH RECURSIVE n(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<256) INSERT INTO input SELECT x%16,x FROM n;"+
            "WITH RECURSIVE n(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<64) INSERT INTO probes SELECT x%16 FROM n;"+
            "INSERT INTO probes VALUES(NULL),(99);"+
            "CREATE VIEW derived AS SELECT DISTINCT k,observe(v) v FROM input ORDER BY v";
        db.Execute(setup);Execute(native,setup);
        const string sql="SELECT p.k,(SELECT d.v FROM derived d WHERE d.k=p.k ORDER BY d.v) FROM probes p ORDER BY p.rowid";
        var expected=Query(native,sql);
        Assert.That(nativeCalls,Is.EqualTo(256),"Native builds the independent derived input once");
        Assert.That(NativeGraph(native,sql),Does.Contain("SEARCH d USING AUTOMATIC COVERING INDEX"));
        using var first=db.Prepare(sql).Statement!;
        using var second=db.Prepare(sql).Statement!;
        Assert.That(first.GetQueryPlan().Any(p=>p.Detail=="SEARCH d USING AUTOMATIC COVERING INDEX (k=?)"),Is.True);
        Assert.That(first.Step(),Is.EqualTo(ResultCode.Row));
        Assert.That(managedCalls,Is.EqualTo(256));
        Assert.That(second.Step(),Is.EqualTo(ResultCode.Row));
        Assert.That(managedCalls,Is.EqualTo(512),"Active statements must own independent stores");
        Compare.Rows(expected[1..],Read(first),"ordered");
        Compare.Rows(expected[1..],Read(second),"ordered");
        Assert.That(managedCalls,Is.EqualTo(512),"Probes must reuse each execution's finished index");
        Assert.That(first.GetStatus(StatementStatus.AutomaticIndexRows),Is.EqualTo(256));
        Assert.That(first.GetStatus(StatementStatus.FullScanSteps),Is.LessThan(600));
        first.Reset();first.GetStatus(StatementStatus.AutomaticIndexRows,reset:true);
        Compare.Rows(expected,Read(first),"ordered");
        Assert.That(managedCalls,Is.EqualTo(768));
        Assert.That(first.GetStatus(StatementStatus.AutomaticIndexRows),Is.EqualTo(256));
        if(budget==1024)Assert.That(first.GetStatus(StatementStatus.SpillBytes),Is.GreaterThan(0));
        first.Reset();second.Reset();
        Assert.That(first.Step(),Is.EqualTo(ResultCode.Row));
        Assert.That(second.Step(),Is.EqualTo(ResultCode.Row));
        Assert.That(managedCalls,Is.EqualTo(1280));
        first.Reset(); // Reset one active reader while the other still owns its index.
        Compare.Rows(expected[1..],Read(second),"ordered");
        Assert.That(managedCalls,Is.EqualTo(1280));
    }

    [Test]
    public void RebindingRebuildsKeysWithNativeNullAffinityAndCollation(
        [Values("=","IS")] string comparison,[Values("nocase","binary")] string collation,
        [Values(1024,2097152)] int budget)
    {
        using var db=Database.Open(":memory:",new(){QueryMemoryBytes=budget});
        using var native=new NativeConnection("Data Source=:memory:");native.Open();
        const string setup="CREATE TABLE input(k COLLATE nocase,v);CREATE TABLE probes(k);"+
            "INSERT INTO input VALUES(NULL,1),(NULL,2),(1,3),('1',4),('a',5),('A',6),(x'31',7);"+
            "INSERT INTO probes SELECT k FROM input;INSERT INTO probes VALUES('missing')";
        db.Execute(setup);Execute(native,setup);
        string sql="SELECT p.k,(SELECT sum(d.w) FROM(SELECT DISTINCT k,v+?1 w FROM input) d WHERE d.k COLLATE "+
            collation+" "+comparison+" p.k) FROM probes p ORDER BY p.rowid";
        using var statement=db.Prepare(sql).Statement!;
        using var command=native.CreateCommand();command.CommandText=sql;
        var parameter=command.Parameters.AddWithValue("?1",0L);
        foreach(long shift in new[]{0L,100L,-1L,0L})
        {
            statement.Reset();statement.Bind(1,shift);statement.GetStatus(StatementStatus.AutomaticIndexRows,reset:true);
            parameter.Value=shift;
            var expected=new List<Cell[]>();
            using(var reader=command.ExecuteReader())while(reader.Read())expected.Add([Cell.From(reader.GetValue(0)),Cell.From(reader.GetValue(1))]);
            Compare.Rows(expected.ToArray(),Read(statement),"ordered");
            Assert.That(statement.GetStatus(StatementStatus.AutomaticIndexRows),Is.EqualTo(7));
        }
    }

    [Test]
    public void MutationSubqueriesBindAutomaticKeysWithoutASelectProjection()
    {
        using var db=Database.Open(":memory:");
        using var native=new NativeConnection("Data Source=:memory:");native.Open();
        const string setup="CREATE TABLE source(k,v);CREATE TABLE target(k,v);"+
            "INSERT INTO source VALUES(1,10),(1,11),(2,20),(3,30);"+
            "INSERT INTO target VALUES(1,0),(2,0),(3,0),(4,0)";
        db.Execute(setup);Execute(native,setup);
        const string update="WITH d AS(SELECT DISTINCT k,v FROM source) "+
            "UPDATE target SET v=coalesce((SELECT sum(v) FROM d WHERE d.k=target.k),-1)";
        for(int run=0;run<2;run++)
        {
            db.Execute(update);Execute(native,update);
            using var result=db.Prepare("SELECT k,v FROM target ORDER BY k").Statement!;
            Compare.Rows(Query(native,"SELECT k,v FROM target ORDER BY k"),Read(result),"ordered");
            db.Execute("UPDATE source SET v=v+100");Execute(native,"UPDATE source SET v=v+100");
        }
    }

    [Test]
    public void CorrelatedDerivedDefinitionRetainsEachOuterRowsValues()
    {
        using var db=Database.Open(":memory:");
        using var native=new NativeConnection("Data Source=:memory:");native.Open();
        const string setup="CREATE TABLE t(k,v);INSERT INTO t VALUES(1,10),(1,11),(2,20),(3,30)";
        db.Execute(setup);Execute(native,setup);
        const string sql="SELECT p.k,(SELECT sum(v) FROM(SELECT DISTINCT q.k,q.v+p.k v FROM t q) d WHERE d.k=p.k) FROM t p ORDER BY p.rowid";
        using var statement=db.Prepare(sql).Statement!;
        var expected=Query(native,sql);
        Compare.Rows(expected,Read(statement),"ordered");
        statement.Reset();
        Compare.Rows(expected,Read(statement),"ordered");
    }
}
