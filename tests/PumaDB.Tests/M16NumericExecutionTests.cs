using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Tests.Native;
using PumaDB.Values;

namespace PumaDB.Tests;

[TestFixture]
public sealed class M16NumericExecutionTests
{
    [Test]
    public void PureNumericWorkPreservesMetadataOfUnchangedOutputs()
    {
        using var db=Database.Open(":memory:");
        db.Execute("CREATE TABLE t(a);INSERT INTO t VALUES(7)");
        using var statement=db.Prepare("SELECT ?1,a,(a+1)*3-a/2+7*3+(a*3-2)/5,?1 COLLATE BINARY FROM t").Statement!;
        foreach(var value in new[]{SqlValue.FromInteger(4),SqlValue.Null,SqlValue.FromInteger(9).WithNoChange()})
        {
            statement.BindValue(1,value);Assert.That(statement.Step(),Is.EqualTo(ResultCode.Row));
            foreach(int column in new[]{0,3})
            {
                Assert.That(statement.CopyValue(column).FromBind,Is.True);
                Assert.That(statement.CopyValue(column).NoChange,Is.EqualTo(value.NoChange));
            }
            Assert.That(statement.CopyValue(2).FromBind,Is.False);statement.Reset();
        }
    }
    [Test]
    public void IntegerLaneAndFallbackMatchNativeAcrossStorageClassesAndOverflow()
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        const string setup="CREATE TABLE t(id INTEGER PRIMARY KEY,a,b);INSERT INTO t VALUES"+
            "(1,7,3),(2,NULL,2),(3,1.5,3),(4,'12',5),(5,'x',2),(6,x'3132',3),"+
            "(7,9223372036854775807,2),(8,-9223372036854775808,-1),(9,9,0),(10,1e300,1e300);";
        db.Execute(setup);native.Execute(setup);
        foreach(string expression in new[]{"((a+b)*3-a/2+b*7)%101+(a*3-b*2)/5",
            "(a+b)+(a-b)+(a*b)+(a/b)+(a%b)+(a+1)","((a+1)*3+(b+2)*5)+((a+7)*11+(b+13)*17)",
            "((a+b)*3-a/2+b*7)%101+(a*3-b*2)/5>9", "(a+1)+(b+2)+(a+3)+(b+4)+(a+5)+(b+6)"})
        {
            string sql="SELECT id,"+expression+",a,b FROM t ORDER BY id";
            SqlEngineTests.AssertRows(native.Query(sql).Rows,db.Query(sql));
        }
    }
    [Test]
    public void RebindingIndependentFramesAndShortCircuitCallbacksRemainObservable()
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        const string setup="CREATE TABLE t(id INTEGER PRIMARY KEY,a);INSERT INTO t VALUES(1,3),(2,7),(3,9)";
        db.Execute(setup);native.Execute(setup);
        const string sql="SELECT (a+(?1 COLLATE BINARY))*3-a/2+?1*7+(a*3-?1*2)/5 FROM t ORDER BY id";
        using var first=db.Prepare(sql).Statement!;using var second=db.Prepare(sql).Statement!;
        foreach(long parameter in new[]{2L,long.MaxValue,0,3})
        {
            first.Bind(1,parameter);second.Bind(1,11L);var actual=new List<SqlValue[]>();
            Assert.That(second.Step(),Is.EqualTo(ResultCode.Row));var retained=second.CopyValue(0);
            while(first.Step()==ResultCode.Row)actual.Add([first.CopyValue(0)]);
            SqlEngineTests.AssertRows(native.Query(sql,NativeValue.From(parameter)).Rows,actual);
            Assert.That(second.CopyValue(0),Is.EqualTo(retained));first.Reset();second.Reset();
        }
        int calls=0;using var callback=db.RegisterScalar("observe",1,(context,args)=>{calls++;context.SetResult(args[0]);});
        db.Query("SELECT observe((a+1)*3-a/2+7*3+(a*3-2)/5) FROM t WHERE a=7");Assert.That(calls,Is.EqualTo(1));
        db.Query("SELECT CASE WHEN a<0 THEN observe(a) ELSE (a+1)*3-a/2+7*3+(a*3-2)/5 END FROM t");Assert.That(calls,Is.EqualTo(1));
        db.SetProgressHandler(1,()=>true);Assert.That(first.Step(),Is.EqualTo(ResultCode.Interrupt));
        db.SetProgressHandler(0,null);first.Reset();Assert.That(first.Step(),Is.EqualTo(ResultCode.Row));first.Reset();
    }
    [Test]
    public void ReusedTemporariesPreserveFunctionsSubtypesAndConstantInitialization()
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        const string setup="CREATE TABLE t(a,b);INSERT INTO t VALUES(1,2),(3,4),(NULL,9)";
        db.Execute(setup);native.Execute(setup);
        foreach(string sql in new[]{
            "SELECT (a+1)+(b+2)+(a+3)+(b+4),printf('%d/%d',a+5,b+6),a+7 FROM t",
            "SELECT json_array(json('{\"a\":1}')),a+1+a+2+a+3+a+4+a+5+a+6 FROM t",
            "SELECT (a+1)+(b+2)+(a+3)+(b+4),NULL+(a+1)*(b+2) FROM t",
            "SELECT ((a+1) COLLATE BINARY)+(b+2)+(a+3)+(4 COLLATE BINARY),printf('%d',a+5)+(b+6) FROM t"})
            SqlEngineTests.AssertRows(native.Query(sql).Rows,db.Query(sql));
        using var nan=db.Prepare("SELECT (?1+1)*3-?1/2+7*3+(?1*3-2)/5").Statement!;
        nan.Bind(1,double.NaN);Assert.That(nan.Step(),Is.EqualTo(ResultCode.Row));Assert.That(nan.CopyValue(0).Type,Is.EqualTo(StorageClass.Null));
    }
}
