using NUnit.Framework;
using System.Text;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Platform;
using PumaDB.Storage;
using PumaDB.Tests.Native;
using PumaDB.Values;

namespace PumaDB.Tests;

public sealed class ManagedApiOptimizationTests
{
    [Test]
    public void CompiledScalarContextCacheKeepsAuxdataScopedAcrossNestedCallsResetAndReplacement()
    {
        using var db=Database.Open(":memory:");db.Execute("CREATE TABLE t(x);INSERT INTO t VALUES(1),(2),(3)");
        int created=0,released=0,nested=0;FunctionContext? saved=null;
        using var inner=db.RegisterScalar("inner_value",1,(c,a)=>
        {
            nested++;
            if(c.GetAuxData<object>(0) is null){created++;c.SetAuxData(0,new object(),_=>released++);}
            c.SetResult(a[0]);
        });
        using var first=db.RegisterScalar("outer_value",2,(c,a)=>
        {
            saved=c;
            if(c.GetAuxData<object>(0) is null){created++;c.SetAuxData(0,new object(),_=>released++);}
            c.SetResult(c.Database.Query("SELECT inner_value(?1)",a[1])[0][0].Integer+a[0].Integer);
        });
        using var statement=db.Prepare("SELECT outer_value(?1,x) FROM t").Statement!;statement.Bind(1,10);
        Assert.That(statement.Step(),Is.EqualTo(ResultCode.Row));Assert.That(statement.GetInt64(0),Is.EqualTo(11));
        Assert.That((created,released),Is.EqualTo((2,1)));
        Assert.That(statement.Reset(),Is.EqualTo(ResultCode.Ok));Assert.That(released,Is.EqualTo(created));
        statement.Bind(1,20);List<long> values=[];
        while(statement.Step()==ResultCode.Row)values.Add(statement.GetInt64(0));
        Assert.That(values,Is.EqualTo(new long[]{21,22,23}));Assert.That(nested,Is.EqualTo(4));
        Assert.That((created,released),Is.EqualTo((6,6)));
        Assert.Throws<InvalidOperationException>(()=>saved!.SetNull());statement.Reset();
        using var replacement=db.RegisterScalar("outer_value",2,(c,a)=>c.SetResult(a[0].Integer*10+a[1].Integer));
        first.Dispose();Assert.That(statement.Step(),Is.EqualTo(ResultCode.Row));Assert.That(statement.GetInt64(0),Is.EqualTo(201));
        statement.Reset();Assert.That((created,released),Is.EqualTo((6,6)));
    }

    [TestCase(TextEncoding.Utf8)] [TestCase(TextEncoding.Utf16LittleEndian)] [TestCase(TextEncoding.Utf16BigEndian)]
    public void FormattingStackAndOwnedGrowthPreserveBytesLimitsAndOwnership(TextEncoding encoding)
    {
        using var native=new NativeDatabase();
        foreach(int length in new[]{0,1,127,128,129,255,256,257,4096})
        {
            string input=new string('a',length)+"é🙂'";
            var argument=SqlValue.FromText(input).Reencode(encoding);
            foreach(string format in new[]{"%s","%Q","%!.5s","%0300s",new string('x',length)+"%s", "%s\0ignored"})
            {
                string expected=native.Query("SELECT printf(?1,?2)",NativeValue.From(format),NativeValue.From(input)).Rows[0][0].Text!;
                var value=SqliteUtilities.FormatUtf8(format,[argument]);
                Assert.That(value.GetText(),Is.EqualTo(expected),$"length={length}, encoding={encoding}");
                byte[] original=value.Bytes.ToArray();
                _=SqliteUtilities.FormatUtf8("%09000d",[SqlValue.FromInteger(7)]);
                Assert.That(value.Bytes.ToArray(),Is.EqualTo(original));
                Assert.That(SqliteUtilities.FormatUtf8(format,[argument],original.Length).Bytes.ToArray(),Is.EqualTo(original));
                if(original.Length>0)
                    Assert.That(Assert.Throws<EngineException>(()=>SqliteUtilities.FormatUtf8(format,[argument],original.Length-1))!.Code,Is.EqualTo(ResultCode.TooBig));
                byte[] destination=new byte[9];
                int count=SqliteUtilities.Format(destination,format,argument);
                Assert.That(count,Is.EqualTo(Math.Min(8,original.Length)));
                Assert.That(destination[..count],Is.EqualTo(original[..count]));Assert.That(destination[count],Is.Zero);
            }
        }
        using var builder=new SqlTextBuilder(128);builder.AppendFormat("%0128d",SqlValue.FromInteger(1));
        Assert.That(builder.Length,Is.EqualTo(128));builder.AppendFormat("%d",SqlValue.FromInteger(2));
        Assert.That(builder.ErrorCode,Is.EqualTo(ResultCode.TooBig));builder.AppendFormat("ignored");Assert.That(builder.Length,Is.Zero);
        builder.Reset();builder.AppendFormat("%s",SqlValue.FromText("ok"));Assert.That(builder.Finish(),Is.EqualTo("ok"));
        Assert.That(SqliteUtilities.FormatUtf8("",[],0).ByteLength,Is.Zero);
        Assert.That(SqliteUtilities.Format(Span<byte>.Empty,"%s",SqlValue.FromText("x")),Is.Zero);
    }

    private sealed class Sum(Action<FunctionContext>? step = null) : WindowFunction
    {
        private long _sum, _count;
        internal int Finished, Disposed;
        public override void Step(FunctionContext context, ReadOnlySpan<SqlValue> arguments)
        {
            step?.Invoke(context);
            if(arguments[0].Type!=StorageClass.Null){_sum+=arguments[0].ToInteger();_count++;}
        }
        public override void Inverse(FunctionContext context, ReadOnlySpan<SqlValue> arguments)
        {if(arguments[0].Type!=StorageClass.Null){_sum-=arguments[0].ToInteger();_count--;}}
        public override void Value(FunctionContext context){if(_count==0)context.SetNull();else context.SetResult(_sum);}
        public override void Finish(FunctionContext context){Finished++;Value(context);}
        public override void Dispose()=>Disposed++;
    }

    [TestCase("SELECT app_sum(x),count(*) FROM t")]
    [TestCase("SELECT app_sum(DISTINCT x),app_sum(x) FILTER(WHERE x>1) FROM t")]
    [TestCase("SELECT app_sum(x+1) FROM t WHERE id%2=1")]
    [TestCase("SELECT app_sum(x) FROM t WHERE id<0")]
    [TestCase("SELECT app_sum(x ORDER BY id DESC) FROM t")]
    [TestCase("SELECT x,app_sum(id) FROM t GROUP BY x ORDER BY x")]
    [TestCase("SELECT id,min(x),app_sum(x) FROM t")]
    [TestCase("SELECT app_sum(x) FROM t WHERE x IN (SELECT x FROM t WHERE id<4)")]
    [TestCase("SELECT app_sum(x) FROM t WHERE id>2")]
    public void RegisteredAggregatesPreserveInputsAcrossScansGroupsAndResets(string sql)
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();List<Sum> states=[];
        const string setup="CREATE TABLE t(id INTEGER PRIMARY KEY,x);INSERT INTO t VALUES(1,1),(2,2),(3,1),(4,3),(5,2),(6,NULL)";
        db.Execute(setup);native.Execute(setup);
        using var f=db.RegisterWindow("app_sum",1,()=>{var state=new Sum();states.Add(state);return state;});
        using var statement=db.Prepare(sql).Statement!;
        for(int run=0;run<2;run++)
        {
            List<SqlValue[]> rows=[];ResultCode code;
            while((code=statement.Step())==ResultCode.Row)rows.Add(Enumerable.Range(0,statement.ColumnCount).Select(statement.CopyValue).ToArray());
            Assert.That(code,Is.EqualTo(ResultCode.Done));
            BuiltinFunctionTests.AssertRows(native.Query(sql.Replace("app_sum","sum",StringComparison.Ordinal)).Rows,rows);
            Assert.That(statement.Reset(),Is.EqualTo(ResultCode.Ok));
        }
        Assert.That(states.All(s=>s.Finished==1 && s.Disposed==1),Is.True);
    }

    [Test]
    public void AggregateScanRetainsBareRowsDefaultsAndNestedCallbackState()
    {
        using var db=Database.Open(":memory:");db.Execute("CREATE TABLE t(id INTEGER PRIMARY KEY,x);INSERT INTO t VALUES(1,2),(2,3);ALTER TABLE t ADD COLUMN y DEFAULT 7");
        List<Sum> states=[];int steps=0;
        using var f=db.RegisterAggregate("app_sum",1,()=>{var state=new Sum(c=>{steps++;Assert.That(c.Database.Query("SELECT 42")[0][0].Integer,Is.EqualTo(42));});states.Add(state);return state;});
        var row=db.Query("SELECT id,x,y,app_sum(x+y) FROM t")[0];
        Assert.That(row.Select(v=>v.Integer),Is.EqualTo(new long[]{1,2,7,19}));
        Assert.That(steps,Is.EqualTo(2));Assert.That(states.Single().Finished,Is.EqualTo(1));Assert.That(states.Single().Disposed,Is.EqualTo(1));
    }

    [Test]
    public void AggregateErrorsAndFactoryFailuresFinalizeEveryCreatedState()
    {
        using var db=Database.Open(":memory:");db.Execute("CREATE TABLE t(x);INSERT INTO t VALUES(1),(2)");List<Sum> states=[];
        using var first=db.RegisterAggregate("first_sum",1,()=>{var s=new Sum();states.Add(s);return s;});
        using var broken=db.RegisterAggregate("broken_sum",1,()=>throw new InvalidOperationException("factory failure"));
        Assert.That(db.TryExecute("SELECT first_sum(x),broken_sum(x) FROM t"),Is.EqualTo(ResultCode.Error));
        Assert.That(states.Single().Finished,Is.EqualTo(1));Assert.That(states.Single().Disposed,Is.EqualTo(1));
        states.Clear();
        using var cancelled=db.RegisterAggregate("cancelled_sum",1,()=>{var s=new Sum(c=>c.Database.Interrupt());states.Add(s);return s;});
        Assert.That(db.TryExecute("SELECT cancelled_sum(x) FROM t"),Is.EqualTo(ResultCode.Interrupt));
        Assert.That(states.Single().Finished,Is.EqualTo(1));Assert.That(states.Single().Disposed,Is.EqualTo(1));
        Assert.That(db.Query("SELECT 9")[0][0].Integer,Is.EqualTo(9));
    }

    [TestCase(1024,"UTF-8")]
    [TestCase(2*1024*1024,"UTF-16le")]
    public void BoundCustomCollationsPreserveDistinctOrderingPartitionsAndReplacement(int budget,string encoding)
    {
        using var db=Database.Open(":memory:",new(){QueryMemoryBytes=budget});using var native=new NativeDatabase();
        using var first=db.RegisterCollation("app_fold",(a,b)=>
        {
            int c=SqliteText.Compare(a,b,BuiltinCollation.NoCase);
            return c<0?int.MinValue:c>0?int.MaxValue:0;
        });
        string setup=$"PRAGMA encoding='{encoding}';CREATE TABLE t(id INTEGER PRIMARY KEY,k TEXT COLLATE app_fold,x);INSERT INTO t VALUES"+
            string.Join(',',Enumerable.Range(1,100).Select(i=>$"({i},{(i%11==0?"NULL":"'"+(i%2==0?"A":"a")+(i%17)+"'")},{i%7})"));
        db.Execute(setup);native.Execute(setup.Replace("app_fold","NOCASE",StringComparison.Ordinal));
        foreach(string sql in new[]{
            "SELECT DISTINCT k FROM t ORDER BY k DESC NULLS FIRST",
            "SELECT count(DISTINCT k),count(*) FROM t",
            "SELECT id,k FROM t ORDER BY k DESC,id LIMIT 13 OFFSET 3",
            "SELECT k FROM t WHERE id<40 UNION SELECT k FROM t WHERE id>60 ORDER BY 1",
            "SELECT k FROM t WHERE id<40 EXCEPT SELECT k FROM t WHERE id>60 ORDER BY 1",
            "SELECT id,row_number() OVER(PARTITION BY k ORDER BY id),sum(x) OVER(PARTITION BY k) FROM t ORDER BY id"})
            BuiltinFunctionTests.AssertRows(native.Query(sql).Rows,db.Query(sql));
        using var prepared=db.Prepare("SELECT id,k FROM t ORDER BY k COLLATE app_fold DESC,id LIMIT 5").Statement!;
        Assert.That(prepared.Step(),Is.EqualTo(ResultCode.Row));prepared.Reset();
        using var replacement=db.RegisterCollation("app_fold",(a,b)=>-Math.Sign(SqliteText.Compare(a,b,BuiltinCollation.NoCase)));
        first.Dispose();List<SqlValue[]> result=[];ResultCode code;
        while((code=prepared.Step())==ResultCode.Row)result.Add([prepared.CopyValue(0),prepared.CopyValue(1)]);
        Assert.That(code,Is.EqualTo(ResultCode.Done));
        BuiltinFunctionTests.AssertRows(native.Query("SELECT id,k FROM t ORDER BY k ASC NULLS LAST,id LIMIT 5").Rows,result);
    }

    [Test]
    public void CustomDistinctUsesBoundedComparisonsAndOrderedKeysRetainReplacementOwnership()
    {
        using var db=Database.Open(":memory:");int comparisons=0;
        using var registration=db.RegisterCollation("app_trim",(a,b)=>{comparisons++;return SqliteText.Compare(a,b,BuiltinCollation.RTrim);});
        db.Execute("CREATE TABLE t(k TEXT);WITH RECURSIVE n(x) AS (VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<1000) INSERT INTO t SELECT printf('%04d',x) FROM n");
        Assert.That(db.Query("SELECT count(DISTINCT k COLLATE app_trim) FROM t")[0][0].Integer,Is.EqualTo(1000));
        Assert.That(comparisons,Is.LessThan(40_000),"Arbitrary collations must not degenerate to a single quadratic hash bucket.");
        var id=db.ResolveCollation("app_trim");
        using var keys=new EphemeralKeySet([id],1024,new MemoryVfs());
        keys.Add([SqlValue.FromText("key")]);Assert.That(keys.Spilled,Is.False);
        string replacement="key"+new string(' ',5000);
        Assert.That(keys.Add([SqlValue.FromText(replacement)],replace:true),Is.False);
        Assert.That(keys.Spilled,Is.True);Assert.That(keys.Read().Single()[0].GetText(),Is.EqualTo(replacement));
        Assert.That(keys.Contains([SqlValue.FromText("key")]),Is.True);Assert.That(keys.Remove([SqlValue.FromText("key")]),Is.True);
        Assert.That(keys.Read(),Is.Empty);
        using var stale=new EphemeralKeySet([id],65536);stale.Add([SqlValue.FromText("key")]);registration.Dispose();
        Assert.That(Assert.Throws<EngineException>(()=>stale.Contains([SqlValue.FromText("key")]))!.Code,Is.EqualTo(ResultCode.ErrorMissingCollation));
    }

    private sealed class TextWindow : WindowFunction
    {
        private readonly Queue<string> _values=[];
        public override void Step(FunctionContext context,ReadOnlySpan<SqlValue> arguments)=>_values.Enqueue(arguments[0].GetText());
        public override void Inverse(FunctionContext context,ReadOnlySpan<SqlValue> arguments)=>_values.Dequeue();
        public override void Value(FunctionContext context){if(_values.Count==0)context.SetNull();else context.SetText(string.Join('|',_values));}
        public override void Finish(FunctionContext context)=>Value(context);
    }
    [TestCase(1024)] [TestCase(2*1024*1024)]
    public void MultipleWindowCallbackResultsAndLargeTextSurviveSpillsAndReset(int budget)
    {
        using var db=Database.Open(":memory:",new(){QueryMemoryBytes=budget});using var native=new NativeDatabase();
        string setup="CREATE TABLE t(id INTEGER PRIMARY KEY,x,s);INSERT INTO t VALUES"+
            string.Join(',',Enumerable.Range(1,80).Select(i=>$"({i},{i%7},'{new string((char)('a'+i%5),200)}')"));
        db.Execute(setup);native.Execute(setup);
        using var sum=db.RegisterWindow("app_sum",1,()=>new Sum());using var text=db.RegisterWindow("app_text",1,()=>new TextWindow());
        foreach(string sql in new[]{
            "SELECT id,app_text(s) OVER(ORDER BY id ROWS 3 PRECEDING),app_sum(x) FILTER(WHERE id%2=0) OVER(ORDER BY id ROWS BETWEEN 2 PRECEDING AND 1 FOLLOWING) FROM t ORDER BY id DESC",
            "SELECT id,app_sum(x) OVER(ORDER BY x GROUPS BETWEEN 1 PRECEDING AND 1 FOLLOWING EXCLUDE TIES),app_sum(x) OVER(ORDER BY id ROWS CURRENT ROW) FROM t ORDER BY id"})
        {
            var expected=native.Query(sql.Replace("app_sum","sum",StringComparison.Ordinal).Replace("app_text(s)","group_concat(s,'|')",StringComparison.Ordinal)).Rows;
            var owned=db.Query(sql);BuiltinFunctionTests.AssertRows(expected,owned);
            using var statement=db.Prepare(sql).Statement!;Assert.That(statement.Step(),Is.EqualTo(ResultCode.Row));statement.Reset();
            BuiltinFunctionTests.AssertRows(expected,owned);
            if(budget==1024)Assert.That(statement.GetStatus(StatementStatus.SpillBytes),Is.GreaterThan(0));
        }
    }
}
