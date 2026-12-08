using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Tests.Native;
using PumaDB.Values;

namespace PumaDB.Tests;

[TestFixture]
public sealed class PreparedMathJsonOptimizationTests
{
    [TestCase(1)][TestCase(64)][TestCase(2048)]
    public void RetainedUnescapeOwnerHasBoundedSlack(int length)
    {
        byte[] escaped=System.Text.Encoding.UTF8.GetBytes(string.Concat(Enumerable.Repeat("\\u0061",length)));
        var value=PumaDB.Json.JsonBinary.Unescape(escaped);
        Assert.That(System.Runtime.InteropServices.MemoryMarshal.TryGetArray(value,out var owner),Is.True);
        Assert.That(owner.Array!.Length-value.Length,Is.LessThanOrEqualTo(128));
        escaped.AsSpan().Fill((byte)'x');
        Assert.That(System.Text.Encoding.UTF8.GetString(value.Span),Is.EqualTo(new string('a',length)));
    }

    [Test]
    public void FullkeyEqualityKeepsByteSemanticsAndLongPathFallback()
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        string longKey=new('k',300),doc="{\"a\":1,\"café\":2,\""+longKey+"\":3}";
        const string sql="SELECT key,value,fullkey FROM json_tree(?1) WHERE fullkey=?2";
        foreach(var (expected,actual) in new (NativeValue,SqlValue)[]{
            (NativeValue.From("$.a"),SqlValue.FromText("$.a")),
            (NativeValue.From("$.\"café\""),SqlValue.FromText("$.\"café\"")),
            (NativeValue.From("$."+longKey),SqlValue.FromText("$."+longKey)),
            (NativeValue.From("$.a\0"),SqlValue.FromText("$.a\0")),
            (NativeValue.FromUtf8([36,46,255]),SqlValue.FromText(new byte[]{36,46,255})),
            (NativeValue.From(new byte[]{36,46,97}),SqlValue.FromBlob(new byte[]{36,46,97})),
            (NativeValue.From(0),SqlValue.FromInteger(0)),(NativeValue.Null,SqlValue.Null),
            (NativeValue.From("$.a"),SqlValue.FromText(System.Text.Encoding.Unicode.GetBytes("$.a"),TextEncoding.Utf16LittleEndian))})
            SqlEngineTests.AssertRows(native.Query(sql,NativeValue.From(doc),expected).Rows,db.Query(sql,SqlValue.FromText(doc),actual));
    }

    [Test]
    public void UnescapedValuesStayOwnedAcrossCursorResetAndInputMutation()
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        const string doc="{\"\\u0061\":\"line\\n\\u0000\\ud83d\\ude00\",\"other\":\"\\tend\"}";
        const string sql="SELECT key,value,atom FROM json_each(?1)";
        byte[] input=System.Text.Encoding.UTF8.GetBytes(doc);
        var rows=db.Query(sql,SqlValue.BorrowText(input));
        input.AsSpan().Fill((byte)' ');
        db.Query(sql,SqlValue.FromText("[\"next\"]"));
        SqlEngineTests.AssertRows(native.Query(sql,NativeValue.From(doc)).Rows,rows);
        foreach(string path in new[]{"$.a","$.\"\\u0061\""})
            SqlEngineTests.AssertRows(native.Query("SELECT json_extract(?1,?2)",NativeValue.From(doc),NativeValue.From(path)).Rows,
                db.Query("SELECT json_extract(?1,?2)",SqlValue.FromText(doc),SqlValue.FromText(path)));
    }

    [Test]
    public void PreparedMathRetainsTypesDomainsAndReplacement()
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        const string setup="CREATE TABLE t(id INTEGER PRIMARY KEY,v);INSERT INTO t(v) VALUES(NULL),(-0.0),(0),(1),(-1),(2.5),('2.5'),('2.5x'),(x'322e35'),('bad'),(1e999),(-1e999),(-9223372036854775808),(9223372036854775807)";
        db.Execute(setup);native.Execute(setup);
        foreach(string projection in new[]{"ceil(v),ceiling(v),floor(v),trunc(v)","ln(v),log(v),log2(v),log10(v)",
            "exp(v),pow(v,2),power(v,-1),mod(v,3)","acos(v),asin(v),atan(v),atan2(v,2)",
            "cos(v),sin(v),tan(v),cosh(v),sinh(v),tanh(v)","acosh(v),asinh(v),atanh(v),sqrt(v),radians(v),degrees(v),pi()",
            "log(2,v),log(v,'2x'),log(v,NULL),pow(v,'3x'),mod(v,x'32')"})
            SqlEngineTests.AssertRows(native.Query($"SELECT {projection} FROM t ORDER BY id").Rows,db.Query($"SELECT {projection} FROM t ORDER BY id"));
        const string zero="SELECT pow(-0.0,-1),pow(-(-0.0),-1),pow(-(-(-0.0)),-1),atan2(-0.0,-1)";
        SqlEngineTests.AssertRows(native.Query(zero).Rows,db.Query(zero));
        using var statement=db.Prepare("SELECT sqrt(v),sqrt(?1) FROM t WHERE id=4").Statement!;
        statement.Bind(1,4);Assert.That(statement.Step(),Is.EqualTo(ResultCode.Row));Assert.That(statement.GetDouble(1),Is.EqualTo(2));
        statement.Reset();statement.Bind(1,9);Assert.That(statement.Step(),Is.EqualTo(ResultCode.Row));Assert.That(statement.GetDouble(1),Is.EqualTo(3));statement.Reset();
        using(var replacement=db.RegisterScalar("sqrt",1,(c,a)=>c.SetResult(77)))
        {Assert.That(statement.Step(),Is.EqualTo(ResultCode.Row));Assert.That(statement.GetInt64(0),Is.EqualTo(77));Assert.That(statement.GetInt64(1),Is.EqualTo(77));statement.Reset();}
        Assert.That(statement.Step(),Is.EqualTo(ResultCode.Row));Assert.That(statement.GetDouble(1),Is.EqualTo(3));
    }

    [TestCase("json_each")][TestCase("json_tree")][TestCase("jsonb_each")][TestCase("jsonb_tree")]
    public void JsonKeyAndFullkeyConstraintsKeepDuplicatesTypesAndNestedUse(string module)
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        const string doc="{\"a\":1,\"a\":2,\"A\":3,\"n\":[4,{\"a\":5}],\"\\u0061\":6,\"café\":7,\"a b\":8}";
        foreach(string input in new[]{"?1","jsonb(?1)"})
        foreach(string root in new[]{"$","$.n","$.n[1]","$.a","$.missing"})
        foreach(string predicate in new[]{"e.key='a'","e.key='A' COLLATE NOCASE","e.key=0","e.key='0'","e.key IS NULL","e.key=NULL",
            "e.key='café'","e.fullkey='$.a'","e.fullkey='$.n[1].a'","e.fullkey='$.n[0]'","e.fullkey=NULL",
            "e.fullkey='$.a' AND e.key='a'","e.fullkey='$.a' AND e.key='x'","e.key IN ('a','A')","e.fullkey IN ('$.a','$.n')"})
        {
            string sql=$"SELECT e.rowid,e.key,e.value,e.type,e.atom,e.id,e.parent,e.fullkey,e.path FROM {module}({input},?2) e WHERE {predicate} ORDER BY e.rowid";
            var expected=native.Query(sql,NativeValue.From(doc),NativeValue.From(root));Assert.That(expected.ResultCode,Is.Zero,sql);
            SqlEngineTests.AssertRows(expected.Rows,db.Query(sql,SqlValue.FromText(doc),SqlValue.FromText(root)));
        }
        const string setup="CREATE TABLE t(id INTEGER PRIMARY KEY,j);INSERT INTO t VALUES(1,'{\"a\":1,\"b\":2}'),(2,'{\"a\":3}'),(3,'[]')";
        db.Execute(setup);native.Execute(setup);
        string joined=$"SELECT t.id,e.value,(SELECT sum(f.atom) FROM {module}(t.j) f WHERE f.fullkey='$.a') FROM t LEFT JOIN {module}(t.j) e ON e.fullkey='$.a' ORDER BY t.id";
        SqlEngineTests.AssertRows(native.Query(joined).Rows,db.Query(joined));
        db.Execute("UPDATE t SET j='{\"a\":99}' WHERE id=1");native.Execute("UPDATE t SET j='{\"a\":99}' WHERE id=1");
        SqlEngineTests.AssertRows(native.Query(joined).Rows,db.Query(joined));
    }
}
