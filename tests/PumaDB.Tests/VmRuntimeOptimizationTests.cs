using System.Collections;
using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Sql;
using PumaDB.Tests.Native;
using PumaDB.Values;
using PumaDB.Vm;

namespace PumaDB.Tests;

[TestFixture]
public sealed class VmRuntimeOptimizationTests
{
    [TestCase("SELECT n BETWEEN '1' AND '2',n NOT BETWEEN NULL AND 2,n IN('1',NULL),n NOT IN('2',NULL),CASE n WHEN '1' THEN 'one' WHEN 2 THEN 'two' ELSE 'other' END FROM t ORDER BY rowid")]
    [TestCase("SELECT s IN('a','B'),CASE s WHEN 'a' THEN 1 ELSE 0 END,s BETWEEN 'a' AND 'z',s COLLATE binary IN('a','B') FROM t ORDER BY rowid")]
    [TestCase("SELECT (1,NULL)=(2,NULL),(1,NULL)!=(2,NULL),(1,NULL)=(1,NULL),(1,2)<(2,NULL),(1,NULL) IS (1,NULL),(1,2) IS NOT (1,NULL),(1,2) IN((1,NULL),(1,2)),(1,NULL) NOT IN((2,NULL))")]
    [TestCase("SELECT NULL IS TRUE,NULL IS NOT TRUE,7 IS TRUE,0 IS FALSE,typeof(NULL),typeof(1),typeof(1.0),typeof('a'),typeof(x'61')")]
    [TestCase("SELECT char(65,128512,-1,55296),round(1.25,1),round(NULL,1),round(1,NULL),unicode('😀'),unicode(''),replace('éé','é','x'),trim('😀x😀','😀'),trim(NULL,'x'),trim('x',NULL)")]
    [TestCase("SELECT hex(char(55296)),hex(char(1114112)),hex(char(4294967361)),hex(char(-4294967231)),hex(char(NULL)),hex(char(0,127,128,2047,2048,65535,65536,1114111))")]
    [TestCase("SELECT count(DISTINCT s),min(s),max(s),sum(DISTINCT n),group_concat(DISTINCT s) FROM t")]
    public void OptimizedExpressionValuesMatchNative(string sql)
    {
        const string setup="CREATE TABLE t(n INTEGER,s TEXT COLLATE NOCASE);INSERT INTO t VALUES(1,'A'),(2,'b'),(2,'B'),(NULL,NULL);";
        using var db=Database.Open(":memory:"); using var native=new NativeDatabase();
        db.Execute(setup); native.Execute(setup);
        var expected=native.Query(sql);
        Assert.That(expected.ResultCode,Is.Zero,expected.Error);
        SqlEngineTests.AssertRows(expected.Rows,db.Query(sql));
    }

    [TestCase(0)]
    [TestCase(128)]
    [TestCase(129)]
    [TestCase(1000)]
    public void CharacterOutputMatchesNativeAcrossStackAndPoolSizes(int count)
    {
        string sql="SELECT char("+string.Join(',',Enumerable.Repeat("128512",count))+")";
        using var db=Database.Open(":memory:"); using var native=new NativeDatabase();
        var expected=native.Query(sql);
        Assert.That(expected.ResultCode,Is.Zero,expected.Error);
        var actual=db.Query(sql)[0][0];
        Assert.That(actual.Bytes.ToArray(),Is.EqualTo(expected.Rows[0][0].Utf8));
    }

    [Test]
    public void ScalarEvaluationDoesNotAllocatePerNodeOrComparison()
    {
        using var db=Database.Open(":memory:");
        SqlExpression[] expressions=
        [Parse("?1+2*3"),Parse("?1>=2"),Parse("?1 BETWEEN 1 AND 9"),Parse("?1 IN(NULL,2,3)"),
         Parse("CASE ?1 WHEN 1 THEN 10 WHEN 2 THEN 20 ELSE 30 END"),Parse("typeof(?1)"),Parse("min(?1,3,4)")];
        SqlValue[] bindings=[SqlValue.FromInteger(2)];
        for(int warm=0;warm<32;warm++) foreach(var expression in expressions) _=ExpressionRuntime.Evaluate(db,expression,null,bindings);
        long before=GC.GetAllocatedBytesForCurrentThread(),sum=0;
        for(int iteration=0;iteration<512;iteration++)
            foreach(var expression in expressions)
            {
                var value=ExpressionRuntime.Evaluate(db,expression,null,bindings);
                if(value.Type==StorageClass.Integer) sum+=value.Integer;
            }
        long allocated=GC.GetAllocatedBytesForCurrentThread()-before;
        Assert.Multiple(() =>
        {
            Assert.That(sum,Is.EqualTo(33L*512));
            Assert.That(allocated,Is.Zero,"Scalar registers, comparisons, CASE/IN and immutable typeof names need no per-evaluation objects.");
        });
    }

    [TestCase("char",65,"A")]
    [TestCase("round",1,"1.3")]
    [TestCase("trim",0,"abc")]
    public void FunctionArgumentsAreEvaluatedOnce(string function,long value,string expected)
    {
        using var db=Database.Open(":memory:");
        var parts=new CountingParts(); var argument=new NameExpression(parts);
        var row=new SqlRow(Array.Empty<RowPart>())
        {ProjectedNames=["arg"],Projected=[function=="trim"?SqlValue.FromText("x"):SqlValue.FromInteger(value)]};
        SqlExpression[] arguments=function switch
        {
            "char"=>[argument],
            "round"=>[new LiteralExpression(SqlValue.FromReal(1.25)),argument],
            _=>[new LiteralExpression(SqlValue.FromText("xxabcxx")),argument]
        };
        var result=ExpressionRuntime.Evaluate(db,new CallExpression(function,arguments),row,[]);
        Assert.Multiple(() =>
        {
            Assert.That(result.GetText(),Is.EqualTo(expected));
            Assert.That(parts.Reads,Is.EqualTo(1));
        });
    }

    [Test]
    public void BetweenAndSimpleCaseEvaluateTheirOperandOnce()
    {
        using var db=Database.Open(":memory:");
        var row=new SqlRow(Array.Empty<RowPart>()){ProjectedNames=["arg"],Projected=[SqlValue.FromInteger(2)]};
        var betweenParts=new CountingParts(); var caseParts=new CountingParts();
        var between=new BetweenExpression(new NameExpression(betweenParts),new LiteralExpression(SqlValue.FromInteger(1)),new LiteralExpression(SqlValue.FromInteger(3)));
        var choice=new CaseExpression(new NameExpression(caseParts),
            [new(new LiteralExpression(SqlValue.FromInteger(1)),new LiteralExpression(SqlValue.FromInteger(10))),
             new(new LiteralExpression(SqlValue.FromInteger(2)),new LiteralExpression(SqlValue.FromInteger(20)))],null);
        Assert.That(ExpressionRuntime.Evaluate(db,between,row,[]).Integer,Is.EqualTo(1));
        Assert.That(ExpressionRuntime.Evaluate(db,choice,row,[]).Integer,Is.EqualTo(20));
        Assert.Multiple(() => {Assert.That(betweenParts.Reads,Is.EqualTo(1));Assert.That(caseParts.Reads,Is.EqualTo(1));});
    }

    [Test]
    public void ResultRowsRemainIndependentAcrossConversionEarlyResetAndImplicitRestart()
    {
        using var db=Database.Open(":memory:");
        db.Execute("CREATE TABLE t(id INTEGER PRIMARY KEY,s TEXT);INSERT INTO t VALUES(1,'first'),(2,'second');");
        using var statement=db.Prepare("SELECT s,typeof(s) FROM t WHERE id>=?1 ORDER BY id").Statement!;
        Assert.That(statement.Bind(1,1),Is.EqualTo(ResultCode.Ok));
        Assert.That(statement.Step(),Is.EqualTo(ResultCode.Row)); var first=statement.CopyValue(0); var type=statement.CopyValue(1);
        Assert.That(statement.GetBlob(0).ToArray(),Is.EqualTo("first"u8.ToArray()));
        Assert.That(statement.GetBlob(1).ToArray(),Is.EqualTo("text"u8.ToArray()));
        Assert.That(statement.Step(),Is.EqualTo(ResultCode.Row)); Assert.That(statement.GetText(0),Is.EqualTo("second"));
        Assert.That(statement.GetColumnType(1),Is.EqualTo(ColumnType.Text));
        Assert.That(statement.Reset(),Is.EqualTo(ResultCode.Ok));
        Assert.That(statement.Bind(1,2),Is.EqualTo(ResultCode.Ok));
        Assert.That(statement.Step(),Is.EqualTo(ResultCode.Row)); Assert.That(statement.GetText(0),Is.EqualTo("second"));
        Assert.That(statement.Step(),Is.EqualTo(ResultCode.Done));
        Assert.That(statement.Step(),Is.EqualTo(ResultCode.Row)); Assert.That(statement.GetText(0),Is.EqualTo("second"));
        statement.Dispose();
        Assert.Multiple(() =>
        {
            Assert.That(first.Type,Is.EqualTo(StorageClass.Text)); Assert.That(first.GetText(),Is.EqualTo("first"));
            Assert.That(type.Type,Is.EqualTo(StorageClass.Text)); Assert.That(type.GetText(),Is.EqualTo("text"));
        });
    }

    [Test]
    public void InterruptedReadDiscardsItsVmAndCanRestartWithFreshBindings()
    {
        bool cancel=false;
        using var db=Database.Open(":memory:",new(){ProgressInterval=1,Progress=()=>cancel});
        using var statement=db.Prepare("SELECT ?1+1").Statement!;
        statement.Bind(1,2);
        Assert.That(statement.Step(),Is.EqualTo(ResultCode.Row));
        cancel=true;
        Assert.That(statement.Step(),Is.EqualTo(ResultCode.Interrupt));
        Assert.Throws<InvalidOperationException>(()=>statement.GetInt64(0));
        Assert.That(statement.Reset(),Is.EqualTo(ResultCode.Interrupt));
        cancel=false;
        Assert.That(statement.Bind(1,8),Is.EqualTo(ResultCode.Ok));
        Assert.That(statement.Step(),Is.EqualTo(ResultCode.Row)); Assert.That(statement.GetInt64(0),Is.EqualTo(9));
        Assert.That(statement.Step(),Is.EqualTo(ResultCode.Done));
    }

    private static SqlExpression Parse(string expression)
    {var tokens=SqlParser.ParseForExecution("SELECT "+expression).Tokens;int index=1;return ExpressionParser.Parse(tokens,ref index);}

    private sealed class CountingParts:IReadOnlyList<string>
    {
        internal int Reads;
        public int Count=>1;
        public string this[int index] {get {if(index!=0)throw new IndexOutOfRangeException();Reads++;return "arg";}}
        public IEnumerator<string> GetEnumerator(){yield return "arg";}
        IEnumerator IEnumerable.GetEnumerator()=>GetEnumerator();
    }
}
