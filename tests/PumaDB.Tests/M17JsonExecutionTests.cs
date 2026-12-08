using System.Text;
using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Tests.Native;
using PumaDB.Values;

namespace PumaDB.Tests;

[TestFixture]
public sealed class M17JsonExecutionTests
{
    [TestCase(AuthorizationResult.Allow),TestCase(AuthorizationResult.Deny),TestCase(AuthorizationResult.Ignore)]
    public void PragmaCursorAuthorizationMatchesNative(AuthorizationResult decision)
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        const string setup="CREATE TABLE t(a INTEGER,b TEXT);CREATE INDEX ti ON t(b)";
        db.Execute(setup);native.Execute(setup);
        var managedCalls=new List<(string?,string?,string)>();var nativeCalls=new List<(string?,string?,string)>();
        db.SetAuthorizer(request=>
        {
            if(request.Action!="PRAGMA")return AuthorizationResult.Allow;
            managedCalls.Add((request.Object,request.Column,request.Schema));return decision;
        });
        int NativeAuthorize(int action,string? first,string? second,string? schema,string? source)
        {
            if(action!=19)return 0; // SQLITE_PRAGMA in the pinned sqlite3.h.
            nativeCalls.Add((first,second,schema??"main"));return decision switch
            {AuthorizationResult.Allow=>0,AuthorizationResult.Deny=>1,_=>2};
        }
        foreach(string sql in new[]{"SELECT * FROM pragma_table_list","SELECT * FROM pragma_table_info('t','main')",
            "SELECT * FROM pragma_index_info('ti')"})
        {
            for(int repeat=0;repeat<2;repeat++)
            {
                managedCalls.Clear();nativeCalls.Clear();var expected=native.QueryAuthorizing(sql,NativeAuthorize);
                if(expected.ResultCode==0)SqlEngineTests.AssertRows(expected.Rows,db.Query(sql));
                else Assert.That((int)db.TryExecute(sql),Is.EqualTo(expected.ResultCode));
                Assert.That(managedCalls,Is.EqualTo(nativeCalls),sql);
            }
        }
    }

    [Test]
    public void SchemaMetadataReuseKeepsRefreshAliasesAndPragmaAuthorization()
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        const string sql="SELECT schema,name,type,ncol,wr,strict FROM pragma_table_list ORDER BY schema,name";
        foreach(string setup in new[]{"CREATE TABLE t(x)","ALTER TABLE t ADD COLUMN y TEXT",
            "CREATE TEMP TABLE tt(a);ATTACH ':memory:' AS aux;CREATE TABLE aux.a(v)",
            "CREATE VIEW v AS SELECT * FROM t;DROP TABLE temp.tt","DETACH aux"})
        {
            db.Execute(setup);native.Execute(setup);
            for(int repeat=0;repeat<2;repeat++)SqlEngineTests.AssertRows(native.Query(sql).Rows,db.Query(sql));
            foreach(string alias in new[]{"sqlite_schema","sqlite_master"})
                SqlEngineTests.AssertRows(native.Query($"SELECT name,type FROM {alias} ORDER BY name").Rows,
                    db.Query($"SELECT name,type FROM {alias} ORDER BY name"));
        }
        db.SetAuthorizer(request=>request.Action=="PRAGMA"?AuthorizationResult.Deny:AuthorizationResult.Allow);
        Assert.That(db.TryExecute(sql),Is.EqualTo(ResultCode.Authorization));
        db.SetAuthorizer(null);SqlEngineTests.AssertRows(native.Query(sql).Rows,db.Query(sql));
    }

    [TestCase("json_extract",2,"json_extract(j,'$.x')")]
    [TestCase("printf",2,"printf('%s',j)")]
    [TestCase("concat",2,"concat(j,'!')")]
    [TestCase("concat_ws",3,"concat_ws('!',j,'end')")]
    public void PreparedBuiltinsRespectFunctionReplacementAndOwnedResults(string name,int arguments,string expression)
    {
        using var db=Database.Open(":memory:");
        db.Execute("CREATE TABLE t(j);INSERT INTO t VALUES('{\"x\":\"é\"}'),('{\"x\":\"next\"}')");
        string sql=$"SELECT {expression} FROM t";
        string expected=db.Query(sql)[0][0].GetText();
        using var statement=db.Prepare(sql).Statement!;
        Assert.That(statement.Step(),Is.EqualTo(ResultCode.Row));var owned=statement.CopyValue(0);statement.Reset();
        int calls=0;
        using(var replacement=db.RegisterScalar(name,arguments,(context,_)=>{calls++;context.SetResult(77L);}))
        {
            Assert.That(statement.Step(),Is.EqualTo(ResultCode.Row));Assert.That(statement.GetInt64(0),Is.EqualTo(77));
            Assert.That(statement.Step(),Is.EqualTo(ResultCode.Row));Assert.That(statement.GetInt64(0),Is.EqualTo(77));
            Assert.That(statement.Step(),Is.EqualTo(ResultCode.Done));Assert.That(calls,Is.EqualTo(2));statement.Reset();
        }
        Assert.That(statement.Step(),Is.EqualTo(ResultCode.Row));Assert.That(statement.GetText(0),Is.EqualTo(expected));
        Assert.That(owned.GetText(),Is.EqualTo(expected));
    }

    [Test]
    public void PreparedBuiltinConstantsRefreshBindingsAcrossReset()
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        const string sql="SELECT json_array(?1),printf('%s:%d',?1,?2),concat(?1,NULL,?2),concat_ws(?1,NULL,?2,'')";
        using var statement=db.Prepare(sql).Statement!;
        foreach(string text in new[]{"é","","next"})
        {
            statement.BindText(1,text);statement.Bind(2,text.Length);
            Assert.That(statement.Step(),Is.EqualTo(ResultCode.Row));
            SqlValue[] row=Enumerable.Range(0,4).Select(statement.CopyValue).ToArray();
            Assert.That(statement.Step(),Is.EqualTo(ResultCode.Done));statement.Reset();
            SqlEngineTests.AssertRows(native.Query(sql,NativeValue.From(text),NativeValue.From(text.Length)).Rows,new[]{row});
        }
    }

    [Test]
    public void JsonWindowFramesKeepFiltersNullsExclusionsAndOwnedOutputs()
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        const string setup="CREATE TABLE t(id INTEGER PRIMARY KEY,k,v);INSERT INTO t VALUES(1,1,'é'),(2,1,NULL),(3,2,1.25),(4,NULL,x'31'),(5,3,'x');";
        db.Execute(setup);native.Execute(setup);
        foreach(string function in new[]{"json_group_array(v)","json_group_object(k,v)","jsonb_group_array(v)","jsonb_group_object(k,v)"})
        foreach(string frame in new[]{"ROWS 2 PRECEDING","ROWS BETWEEN 1 FOLLOWING AND 2 FOLLOWING","ROWS 2 PRECEDING EXCLUDE CURRENT ROW","GROUPS 1 PRECEDING EXCLUDE TIES"})
        {
            string sql=$"SELECT id,{function} FILTER(WHERE id<>4) OVER(ORDER BY k {frame}) FROM t ORDER BY id";
            var expected=native.Query(sql);
            if(expected.ResultCode==0)SqlEngineTests.AssertRows(expected.Rows,db.Query(sql));
            else Assert.That((int)Assert.Throws<EngineException>(()=>db.Query(sql))!.Code,Is.EqualTo(expected.ResultCode),sql);
        }
    }
    [TestCase(false),TestCase(true)]
    public void ScalarConstructorsKeepCanonicalJsonbEscapesAndFallbacks(bool utf16)
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        foreach(string value in new[]{"","ordinary","é😀","\"\\\n\0\t\u001f","'"})
        {
            var text=utf16?SqlValue.FromText(Encoding.Unicode.GetBytes(value),TextEncoding.Utf16LittleEndian):SqlValue.FromText(value);
            foreach(string sql in new[]{"SELECT hex(jsonb_array(?1,0,-1,9223372036854775807,NULL)),json(jsonb_array(?1))",
                "SELECT hex(jsonb_object(?1,7,'b',?1,'b',NULL))",
                "SELECT hex(jsonb_array(?1,1.25,json('[1]'),jsonb('{\"a\":2}')))"})
                SqlEngineTests.AssertRows(native.Query(sql,NativeValue.From(value)).Rows,db.Query(sql,text));
        }
        foreach(string sql in new[]{"SELECT hex(jsonb_array())","SELECT hex(jsonb_object())",
            "SELECT hex(jsonb_array(json('[1]')))","SELECT hex(jsonb_object('a',jsonb_array(1,'x',NULL)))"})
            SqlEngineTests.AssertRows(native.Query(sql).Rows,db.Query(sql));
    }

    [Test]
    public void BinaryConstructorValidatesEveryChildAndNormalizesNoncanonicalNodes()
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        foreach(string input in new[]{"jsonb('[1,2]')","jsonb('{\"\\u0061\":\"x\\n\",\"a\":true}')",
            "jsonb_set('{}','$.x','a'||char(10))","jsonb('{a:0x12,b:.5,c:\"x\"}')",
            "x'c30131'","x'233031'","x'285c6e'","x'1761'","x'4b133119'","x'3b1331ff'","x'cc0817614b13311900'"})
        {
            string sql=$"SELECT hex(jsonb_array({input},7)),json(jsonb_object('x',{input}))";
            var expected=native.Query(sql);
            if(expected.ResultCode==0)SqlEngineTests.AssertRows(expected.Rows,db.Query(sql));
            else Assert.That((int)Assert.Throws<EngineException>(()=>db.Query(sql))!.Code,Is.EqualTo(expected.ResultCode),sql);
        }
    }

    [TestCase("%.200f"),TestCase("%!400.200g"),TestCase("%+0400.300e"),TestCase("%,-400.200f")]
    public void FloatingOutputGrowthKeepsNativeRoundingAndPadding(string format)
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        foreach(double value in new[]{double.Epsilon,double.MaxValue,-0.0,0.1,-123456789.125,double.PositiveInfinity})
            SqlEngineTests.AssertRows(native.Query("SELECT printf(?1,?2)",NativeValue.From(format),NativeValue.From(value)).Rows,
                db.Query("SELECT printf(?1,?2)",SqlValue.FromText(format),SqlValue.FromReal(value)));
    }

    [TestCase(false), TestCase(true)]
    public void PatchPreservesLabelsOrderNestedEditsAndBinaryRepresentation(bool binary)
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        string[] documents=["{}","null","[]","{\"a\":1,\"a\":2,\"b\":3}",
            "{\"\\u0061\":1,\"a\":2,\"café\":{\"x\":3,\"z\":[1,2]}}",
            "{a:0x12,b:[Infinity,NaN,],/*tail*/c:'x'}",
            "{\"a\":{\"b\":1,\"c\":2},\"d\":0}"];
        string[] patches=["{}","null","[1,2]","{\"a\":null}","{\"a\":4,\"a\":null,\"a\":5}",
            "{\"\\u0061\":7,\"café\":{\"x\":null,\"z\":[9]}}",
            "{\"a\":{\"b\":null,\"e\":3},\"d\":null}"];
        string a=binary?"jsonb(?1)":"?1",b=binary?"jsonb(?2)":"?2";
        string sql=$"SELECT json_patch({a},{b}),hex(jsonb_patch({a},{b})),json_valid(jsonb_patch({a},{b}),8)";
        foreach(string document in documents)foreach(string patch in patches)
            SqlEngineTests.AssertRows(native.Query(sql,NativeValue.From(document),NativeValue.From(patch)).Rows,
                db.Query(sql,SqlValue.FromText(document),SqlValue.FromText(patch)));
    }

    [TestCase(1), TestCase(11), TestCase(12), TestCase(255), TestCase(256), TestCase(65535)]
    public void PatchOutputOwnsItsBytesAcrossHeaderBoundariesAndReset(int length)
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        string document="{\"a\":\""+new string('x',length)+"\",\"b\":1}";
        const string patch="{\"b\":null,\"c\":{\"d\":2}}";
        const string sql="SELECT json_patch(?1,?2),hex(jsonb_patch(?1,?2))";
        byte[] input=Encoding.UTF8.GetBytes(document);
        var actual=db.Query(sql,SqlValue.BorrowText(input),SqlValue.FromText(patch));
        input.AsSpan().Fill((byte)' ');
        db.Query(sql,SqlValue.FromText("{}"),SqlValue.FromText("{}"));
        SqlEngineTests.AssertRows(native.Query(sql,NativeValue.From(document),NativeValue.From(patch)).Rows,actual);
    }

    [TestCase("{\"a\":1} trailing"), TestCase("{\"a\":1,\"unused\":[1,] broken}"), TestCase("{\"a\":1,\"unused\":\"\\q\"}")]
    public void UnusedMalformedTextStillFailsBeforeFirstOutput(string document)
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        foreach(string sql in new[]{"SELECT value FROM json_each(?1) WHERE key='a' LIMIT 1",
            "SELECT json_patch(?1,'{\"a\":2}')","SELECT json_extract(?1,'$.a')"})
        {
            Assert.That(native.Query(sql,NativeValue.From(document)).ResultCode,Is.Not.Zero);
            using var statement=db.Prepare(sql).Statement!;
            statement.BindValue(1,SqlValue.FromText(document));
            Assert.That(statement.Step(),Is.EqualTo(ResultCode.Error),sql);
        }
    }
}
