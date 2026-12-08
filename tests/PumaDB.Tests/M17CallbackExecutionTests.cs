using System.Text;
using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Tests.Native;
using PumaDB.Values;

namespace PumaDB.Tests;

public sealed class M17CallbackExecutionTests
{
    private sealed class Audit(List<string> events,Action<FunctionContext>? action=null):WindowFunction
    {
        private long _sum;
        public int Disposed;
        public override void Step(FunctionContext c,ReadOnlySpan<SqlValue> a){events.Add("S:"+a[0].ToInteger());_sum+=a[0].ToInteger();action?.Invoke(c);}
        public override void Inverse(FunctionContext c,ReadOnlySpan<SqlValue> a){events.Add("I:"+a[0].ToInteger());_sum-=a[0].ToInteger();}
        public override void Value(FunctionContext c){events.Add("V");c.SetResult(_sum);}
        public override void Finish(FunctionContext c){events.Add("F");c.SetResult(_sum);}
        public override void Dispose()=>Disposed++;
    }
    [TestCase("SELECT m17_audit(x),m17_audit(x) FILTER(WHERE x>2) FROM t")]
    [TestCase("SELECT m17_audit(DISTINCT x) FROM t")]
    [TestCase("SELECT m17_audit(x ORDER BY id DESC) FROM t")]
    [TestCase("SELECT g,m17_audit(x) FROM t GROUP BY g ORDER BY g")]
    [TestCase("SELECT m17_audit(x) OVER(ORDER BY id ROWS 2 PRECEDING) FROM t ORDER BY id")]
    [TestCase("SELECT m17_audit(x) OVER(ORDER BY id ROWS BETWEEN CURRENT ROW AND 2 FOLLOWING) FROM t ORDER BY id")]
    [TestCase("SELECT m17_audit(x) OVER(ORDER BY id ROWS BETWEEN 3 PRECEDING AND 1 PRECEDING) FROM t ORDER BY id")]
    [TestCase("SELECT m17_audit(x) OVER(ORDER BY id ROWS BETWEEN 1 FOLLOWING AND 2 FOLLOWING) FROM t ORDER BY id")]
    [TestCase("SELECT m17_audit(x) OVER(ORDER BY id ROWS BETWEEN 4 FOLLOWING AND 6 FOLLOWING) FROM t ORDER BY id")]
    [TestCase("SELECT m17_audit(x) OVER(ORDER BY id ROWS BETWEEN 1 FOLLOWING AND UNBOUNDED FOLLOWING) FROM t ORDER BY id")]
    [TestCase("SELECT m17_audit(x) OVER(ORDER BY id ROWS BETWEEN 4 FOLLOWING AND 2 FOLLOWING) FROM t ORDER BY id")]
    [TestCase("SELECT m17_audit(x) OVER(ORDER BY id ROWS BETWEEN 5000000000 FOLLOWING AND 4000000000 FOLLOWING) FROM t ORDER BY id")]
    [TestCase("SELECT m17_audit(x) OVER(ORDER BY id ROWS BETWEEN 4000000000 FOLLOWING AND 5000000000 FOLLOWING) FROM t ORDER BY id")]
    [TestCase("SELECT m17_audit(x) OVER(ORDER BY id ROWS BETWEEN 9223372036854775806 FOLLOWING AND 9223372036854775807 FOLLOWING) FROM t ORDER BY id")]
    [TestCase("SELECT m17_audit(x) OVER(ORDER BY id ROWS BETWEEN 1 PRECEDING AND 3 PRECEDING) FROM t ORDER BY id")]
    [TestCase("SELECT m17_audit(x) OVER(ORDER BY id ROWS BETWEEN 0 FOLLOWING AND 0 FOLLOWING) FROM t ORDER BY id")]
    [TestCase("SELECT m17_audit(x) FILTER(WHERE 0) OVER(ORDER BY id ROWS 2 PRECEDING) FROM t ORDER BY id")]
    [TestCase("SELECT m17_audit(x) OVER(ORDER BY id ROWS BETWEEN 20 PRECEDING AND 10 PRECEDING) FROM t ORDER BY id")]
    [TestCase("SELECT m17_audit(x) OVER(ORDER BY id ROWS BETWEEN UNBOUNDED PRECEDING AND UNBOUNDED FOLLOWING) FROM t ORDER BY id")]
    [TestCase("SELECT m17_audit(x) FILTER(WHERE x>2) OVER(ORDER BY id ROWS 2 PRECEDING) FROM t ORDER BY id DESC LIMIT 3")]
    [TestCase("SELECT m17_audit(x) FROM t WHERE id<0")]
    public void CallbackSequenceAndFinalizationMatchNativeAcrossReset(string sql)
        => CheckCallbackSequence(sql, 16*1024*1024);

    [Test]
    public void SharedWindowFramesRetainPeerCallbacksAcrossSpillAndReset(
        [Values("ROWS", "RANGE", "GROUPS")] string frame,
        [Values("1 PRECEDING", "BETWEEN 1 PRECEDING AND 1 PRECEDING", "BETWEEN 3 PRECEDING AND 1 PRECEDING", "BETWEEN 1 FOLLOWING AND 2 FOLLOWING",
            "BETWEEN CURRENT ROW AND 2 FOLLOWING", "BETWEEN UNBOUNDED PRECEDING AND UNBOUNDED FOLLOWING",
            "BETWEEN 4 FOLLOWING AND 2 FOLLOWING", "BETWEEN 1 PRECEDING AND 3 PRECEDING")] string bounds,
        [Values(1024, 2*1024*1024)] int budget,
        [Values(false, true)] bool limited)
        => CheckCallbackSequence("SELECT m17_audit(x) OVER win,m17_audit(x) FILTER(WHERE x>2) OVER win " +
            "FROM t WINDOW win AS(ORDER BY x " + frame + " " + bounds + ")" + (limited ? " LIMIT 2" : ""), budget);

    private static void CheckCallbackSequence(string sql, int budget)
    {
        using var db=Database.Open(":memory:",new(){QueryMemoryBytes=budget});using var native=new NativeDatabase();
        const string setup="CREATE TABLE t(id INTEGER PRIMARY KEY,g,x);INSERT INTO t VALUES(1,1,3),(2,1,1),(3,1,3),(4,2,2),(5,2,4),(6,2,2)";
        db.Execute(setup);native.Execute(setup);
        List<string> actual=[],expected=[];List<Audit> states=[];
        using var oracle=native.AuditCallbacks(expected);
        using var registration=db.RegisterWindow("m17_audit",1,()=>{var state=new Audit(actual);states.Add(state);return state;});
        using var statement=db.Prepare(sql).Statement!;
        for(int pass=0;pass<2;pass++)
        {
            expected.Clear();actual.Clear();var rows=native.Query(sql);Assert.That(rows.ResultCode,Is.Zero);
            List<SqlValue[]> result=[];ResultCode code;
            while((code=statement.Step())==ResultCode.Row)result.Add(Enumerable.Range(0,statement.ColumnCount).Select(statement.CopyValue).ToArray());
            Assert.That(code,Is.EqualTo(ResultCode.Done));BuiltinFunctionTests.AssertRows(rows.Rows,result);
            Assert.That(actual,Is.EqualTo(expected),$"Native: {string.Join(',',expected)}; managed: {string.Join(',',actual)}");Assert.That(statement.Reset(),Is.EqualTo(ResultCode.Ok));
        }
        Assert.That(states.All(s=>s.Disposed==1),Is.True);
    }

    [TestCase("UTF-8",1024),TestCase("UTF-16le",4096),TestCase("UTF-16be",16777216)]
    public void CollationSurvivorsKeepStableTiesEncodingAndOwnedOutputs(string encoding,int budget)
    {
        using var db=Database.Open(":memory:",new(){QueryMemoryBytes=budget});using var native=new NativeDatabase();
        int comparisons=0;
        using var registration=db.RegisterCollation("m17_fold",(a,b)=>
        {
            comparisons++;
            // Invalid byte slices or lost transcoding are observable here.
            _=new UTF8Encoding(false,true).GetString(a);_=new UTF8Encoding(false,true).GetString(b);
            return SqliteText.Compare(a,b,BuiltinCollation.NoCase);
        });
        string setup=$"PRAGMA encoding='{encoding}';CREATE TABLE t(id INTEGER PRIMARY KEY,k TEXT,p);WITH RECURSIVE c(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM c WHERE x<211) INSERT INTO t SELECT x,CASE x%7 WHEN 0 THEN NULL WHEN 1 THEN 'É🙂' WHEN 2 THEN 'a' ELSE 'A'||(x%11) END,zeroblob(200+x%17) FROM c";
        db.Execute(setup);native.Execute(setup);
        foreach(string sql in new[]{
            "SELECT id,p FROM t ORDER BY k COLLATE m17_fold DESC NULLS LAST LIMIT 17 OFFSET 5",
            "SELECT k,id,p FROM t ORDER BY k COLLATE m17_fold DESC,id LIMIT 19",
            "SELECT count(DISTINCT k COLLATE m17_fold) FROM t",
            "SELECT k COLLATE m17_fold,count(*) FROM t GROUP BY k COLLATE m17_fold ORDER BY 1",
            "SELECT id,row_number() OVER(PARTITION BY k COLLATE m17_fold ORDER BY id) FROM t ORDER BY id"})
        {
            var expected=native.Query(sql.Replace("m17_fold","NOCASE",StringComparison.Ordinal)).Rows;
            var owned=db.Query(sql);BuiltinFunctionTests.AssertRows(expected,owned);
            db.Query("SELECT id FROM t ORDER BY k COLLATE m17_fold LIMIT 3");
            BuiltinFunctionTests.AssertRows(expected,owned);
        }
        Assert.That(comparisons,Is.GreaterThan(0));
    }

    [TestCase(false),TestCase(true)]
    public void StepResultsErrorsAndReentrantAuxdataKeepTheirLifetimes(bool failure)
    {
        using var db=Database.Open(":memory:");db.Execute("PRAGMA encoding='UTF-16be';CREATE TABLE t(x);INSERT INTO t VALUES(1),(2),(3)");
        List<string> events=[];List<Audit> states=[];FunctionContext? saved=null;int releases=0;
        using var registration=db.RegisterAggregate("m17_audit",1,()=>
        {
            var state=new Audit(events,c=>
            {
                saved=c;Assert.That(c.Database.Query("SELECT 7")[0][0].Integer,Is.EqualTo(7));
                c.SetAuxData(0,new object(),_=>releases++);
                c.SetText("discarded🙂");
                if(failure)c.SetError(ResultCode.Constraint,"step failure");
            });states.Add(state);return state;
        });
        if(failure)Assert.That(db.TryExecute("SELECT m17_audit(x) FROM t"),Is.EqualTo(ResultCode.Constraint));
        else Assert.That(db.Query("SELECT m17_audit(x) FROM t")[0][0].Integer,Is.EqualTo(6));
        Assert.That(events.Count(e=>e=="F"),Is.EqualTo(1));Assert.That(states.Single().Disposed,Is.EqualTo(1));
        Assert.That(releases,Is.EqualTo(failure?1:3));Assert.Throws<InvalidOperationException>(()=>saved!.SetNull());
        Assert.That(db.Query("SELECT 9")[0][0].Integer,Is.EqualTo(9));
    }

    private sealed class Arguments(Action<SqlValue[]> inspect):AggregateFunction
    {
        private long _count;
        public override void Step(FunctionContext c,ReadOnlySpan<SqlValue> a)
        {
            inspect(a.ToArray());_count++;
            c.Database.Execute("UPDATE u SET x=x+1");
        }
        public override void Finish(FunctionContext c)=>c.SetResult(_count);
    }
    [TestCase("a,b"),TestCase("b,a"),TestCase("a,a"),TestCase("a+1,b"),TestCase("")]
    public void BorrowedArgumentRangesStayPrivateAcrossNestedWrites(string arguments)
    {
        using var db=Database.Open(":memory:");
        db.Execute("CREATE TABLE t(id INTEGER PRIMARY KEY,a,b);INSERT INTO t VALUES(1,4,'one'),(2,9,'two');CREATE TABLE u(x);INSERT INTO u VALUES(0)");
        var expected=db.Query("SELECT "+(arguments.Length==0?"id":arguments)+" FROM t ORDER BY id");
        List<SqlValue[]> seen=[];
        using var registration=db.RegisterAggregate("m17_args",arguments.Length==0?0:2,()=>new Arguments(a=>seen.Add(a.Select(v=>v.OwnedCopy()).ToArray())));
        Assert.That(db.Query("SELECT m17_args("+arguments+") FROM t")[0][0].Integer,Is.EqualTo(2));
        Assert.That(db.Query("SELECT x FROM u")[0][0].Integer,Is.EqualTo(2));
        for(int i=0;i<seen.Count;i++)
        {
            if(arguments.Length==0){Assert.That(seen[i],Is.Empty);continue;}
            Assert.That(seen[i].Select(v=>v.ToString()),Is.EqualTo(expected[i].Select(v=>v.ToString())));
        }
    }
}
