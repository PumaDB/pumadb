using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Tests.Native;
using PumaDB.Values;

namespace PumaDB.Tests;

public class JsonFunctionTests
{
    [Test]
    public void ExactEditBuffersPreserveHeaderTransitionsAndSequentialPaths()
    {
        using var n=new NativeDatabase();using var m=Database.Open(":memory:");
        const string sql="SELECT hex(jsonb_set(jsonb(?1),'$.a[0]',?2,'$.a[#]',-9223372036854775808,'$.b',null)),hex(jsonb_remove(jsonb(?1),'$.a[0]','$.b')),json_set(?1,'$.a[0]',?2,'$.a[0]',3,'$.a[#]',?2),hex(jsonb_array_insert(jsonb(?1),'$.a[1]',?2))";
        foreach(int length in new[]{0,10,11,12,13,254,255,256,257,65534,65535,65536})
        {
            string doc="{\"a\":[\""+new string('x',length)+"\",2],\"b\":1,\"b\":2}";
            string value=new('y',Math.Max(0,length-7));
            var expected=n.Query(sql,NativeValue.From(doc),NativeValue.From(value));Assert.That(expected.ResultCode,Is.Zero);
            var rows=m.Query(sql,SqlValue.FromText(doc),SqlValue.FromText(value));
            m.Query("SELECT json_set('{}','$.a',1)");BuiltinFunctionTests.AssertRows(expected.Rows,rows);
        }
        byte[] input=n.Query("SELECT jsonb('{\"a\":[1,2]}')").Rows[0][0].Blob!;
        var expectedBlob=n.Query("SELECT jsonb_set(?1,'$.a[1]',?2)",NativeValue.From(input),NativeValue.From(long.MaxValue)).Rows[0][0].Blob!;
        var actual=PumaDB.Json.JsonFunctions.Invoke(m,"jsonb_set",[SqlValue.BorrowBlob(input),SqlValue.FromText("$.a[1]"),SqlValue.FromInteger(long.MaxValue)]);
        Array.Fill(input,(byte)0);Assert.That(actual.Bytes.ToArray(),Is.EqualTo(expectedBlob));
    }

    [TestCase("json_each")]
    [TestCase("json_tree")]
    [TestCase("jsonb_each")]
    [TestCase("jsonb_tree")]
    public void ReusedCursorsKeepNestedInputsAndRecoverAfterFilterErrors(string module)
    {
        using var n=new NativeDatabase();using var m=Database.Open(":memory:",new(){QueryMemoryBytes=1024});
        const string setup="CREATE TABLE t(id INTEGER PRIMARY KEY,j);INSERT INTO t VALUES(1,'[[1,2],[],[3]]'),(2,'[]'),(3,'[[4],null,[5,6]]')";
        n.Execute(setup);m.Execute(setup);
        foreach(string sql in new[]{
            $"SELECT t.id,e.key,f.key,f.atom FROM t,{module}(t.j) e,{module}(e.value) f WHERE e.type='array' ORDER BY t.id,e.id,f.id",
            $"SELECT t.id,(SELECT sum(e.atom) FROM {module}(t.j) e) FROM t ORDER BY t.id",
            $"WITH x AS NOT MATERIALIZED (SELECT t.id,e.value FROM t,{module}(t.j) e) SELECT a.id,b.value FROM x a,x b WHERE a.id=1 AND b.id=3 ORDER BY b.value LIMIT 7",
            $"SELECT value FROM {module} WHERE json IN ('[1,2]','[3]','[1,2]') ORDER BY value"})
        {
            var expected=n.Query(sql);Assert.That(expected.ResultCode,Is.Zero,sql);
            var rows=m.Query(sql);m.Query($"SELECT value FROM {module}('[99]')");BuiltinFunctionTests.AssertRows(expected.Rows,rows);
        }
        string query=$"WITH input(j) AS (VALUES('[1,2]'),(?1),('[3]')) SELECT e.value FROM input,{module}(input.j) e";
        using var statement=m.Prepare(query).Statement!;
        foreach(string invalid in new[]{"[", "{\"x\":", "[1,] trailing"})
        {
            Assert.That(statement.BindText(1,invalid),Is.EqualTo(ResultCode.Ok));
            ResultCode rc;while((rc=statement.Step())==ResultCode.Row){}
            Assert.That(rc,Is.EqualTo(ResultCode.Error));Assert.That(statement.Reset(),Is.EqualTo(ResultCode.Error));
            Assert.That(statement.BindText(1,"[7,8]"),Is.EqualTo(ResultCode.Ok));
            var rows=new List<SqlValue[]>();while((rc=statement.Step())==ResultCode.Row)rows.Add([statement.CopyValue(0)]);
            Assert.That(rc,Is.EqualTo(ResultCode.Done));Assert.That(statement.Reset(),Is.EqualTo(ResultCode.Ok));
            BuiltinFunctionTests.AssertRows(n.Query(query,NativeValue.From("[7,8]")).Rows,rows);
        }
    }

    [TestCase("UTF-8")]
    [TestCase("UTF-16le")]
    [TestCase("UTF-16be")]
    public void DirectJsonOutputPreservesEscapesGrowthAndOwnedResults(string encoding)
    {
        using var n=new NativeDatabase();using var m=Database.Open(":memory:");
        string setup=$"PRAGMA encoding='{encoding}';CREATE TABLE t(x)";n.Execute(setup);m.Execute(setup);
        const string sql="SELECT json_quote(?1),json_array(?1,-9223372036854775808,9223372036854775807),hex(jsonb_object(?1,?1)),json_set('{}','$.x',?1),json_pretty(json_object(?1,json_array(?1)),?2)";
        string controls=new(Enumerable.Range(0,32).Select(i=>(char)i).ToArray());
        foreach(string value in new[]{"", "plain", "é🙂", controls+"\"\\'",new string('a',127)+"\n"+new string('b',4096)+controls})
        foreach(string indent in new[]{"", " ", "é🙂", "xx\0ignored"})
        {
            var expected=n.Query(sql,NativeValue.From(value),NativeValue.From(indent));
            Assert.That(expected.ResultCode,Is.Zero);
            var rows=m.Query(sql,SqlValue.FromText(value),SqlValue.FromText(indent));
            m.Query("SELECT json_array('overwrite'),json_pretty('[1,[2,3]]')");
            BuiltinFunctionTests.AssertRows(expected.Rows,rows);
        }
        byte[] invalid=[0xff,0x80,0xc0,0,(byte)'"',(byte)'\\',31];
        const string raw="SELECT json_quote(?1),json_pretty('{\"a\":[1,2]}',?2)";
        // UTF-8 must remain byte-exact, including invalid sequences. UTF-16
        // conversions have their own separately tested replacement semantics.
        if(encoding=="UTF-8")BuiltinFunctionTests.AssertRows(n.Query(raw,NativeValue.FromUtf8(invalid),NativeValue.FromUtf8([0xff])).Rows,m.Query(raw,SqlValue.FromText(invalid),SqlValue.FromText(new byte[]{0xff})));
    }

    [TestCase("UTF-8")]
    [TestCase("UTF-16le")]
    [TestCase("UTF-16be")]
    public void ScalarPathsKeepEncodingQuotedLabelsAndNulContracts(string encoding)
    {
        using var n=new NativeDatabase();using var m=Database.Open(":memory:");
        string setup=$"PRAGMA encoding='{encoding}';CREATE TABLE t(x)";n.Execute(setup);m.Execute(setup);
        const string doc="{\"é🙂\":[1,2],\"a.b\":{\"x\\\"y\":3},\"\":4}";
        const string sql="SELECT json_extract(?1,?2),jsonb_extract(jsonb(?1),?2),json_type(?1,?2),json_set(?1,?2,9),json_remove(?1,?2),?1->?2,?1->>?2";
        foreach(string path in new[]{"$","$.é🙂[1]","$.é🙂[#-1]","$.\"a.b\"","$.\"a.b\".\"x\\\"y\"","$.\"\"","$.é🙂\0ignored","$.none[invalid]"})
        {
            var expected=n.Query(sql,NativeValue.From(doc),NativeValue.From(path));
            if(expected.ResultCode!=0)Assert.That((int)Assert.Throws<EngineException>(()=>m.Query(sql,SqlValue.FromText(doc),SqlValue.FromText(path)))!.Code,Is.EqualTo(expected.ResultCode));
            else BuiltinFunctionTests.AssertRows(expected.Rows,m.Query(sql,SqlValue.FromText(doc),SqlValue.FromText(path)));
        }
    }

    [Test]
    public void ScalarPathsCompareRawUtf8BytesLikeJsonLookupStep()
    {
        using var n=new NativeDatabase();using var m=Database.Open(":memory:");
        byte[] doc=[(byte)'{',(byte)'"',0xff,(byte)'"',(byte)':',(byte)'7',(byte)'}'];
        byte[] path=[(byte)'$',(byte)'.',0xff];
        const string sql="SELECT json_extract(?1,?2),json_set(?1,?2,8),json_remove(?1,?2),?1->>?2";
        BuiltinFunctionTests.AssertRows(n.Query(sql,NativeValue.FromUtf8(doc),NativeValue.FromUtf8(path)).Rows,m.Query(sql,SqlValue.FromText(doc),SqlValue.FromText(path)));
    }

    [TestCase("json_each")]
    [TestCase("json_tree")]
    [TestCase("jsonb_each")]
    [TestCase("jsonb_tree")]
    public void BoundVirtualJoinsPreserveFiltersOuterRowsAndRetainingConsumers(string module)
    {
        using var n=new NativeDatabase();using var m=Database.Open(":memory:",new(){QueryMemoryBytes=1024});
        const string setup="CREATE TABLE t(id INTEGER PRIMARY KEY,j);INSERT INTO t VALUES(1,'[1,2,3]'),(2,'[]'),(3,'[null,4,5]'),(4,'{\"a\":[6],\"b\":7}'),(5,null)";
        n.Execute(setup);m.Execute(setup);
        foreach(string sql in new[]{
            $"SELECT t.id,e.key,e.value,e.id,e.parent FROM t,{module}(t.j) e WHERE t.id>=2",
            $"SELECT t.id,e.key,e.value FROM t LEFT JOIN {module}(t.j) e ON e.type='integer' WHERE e.value IS NULL OR e.value>=3 ORDER BY t.id DESC,e.key LIMIT 6",
            $"SELECT DISTINCT e.value,t.id FROM t,{module}(t.j) e WHERE e.atom IS NOT NULL ORDER BY e.value DESC,t.id",
            $"SELECT t.id,count(e.value),max(e.atom) FROM t LEFT JOIN {module}(t.j) e GROUP BY t.id ORDER BY t.id",
            $"SELECT t.id,e.key,e.atom,row_number() OVER(ORDER BY t.id,e.id) FROM t,{module}(t.j) e ORDER BY t.id,e.id",
            $"WITH x AS MATERIALIZED (SELECT t.id,e.key,e.value FROM t,{module}(t.j) e) SELECT * FROM x ORDER BY id,key"})
        {
            var expected=n.Query(sql);Assert.That(expected.ResultCode,Is.Zero,sql);
            var rows=m.Query(sql);m.Query($"SELECT * FROM {module}('[8,9]')");BuiltinFunctionTests.AssertRows(expected.Rows,rows);
        }
        string insert=$"CREATE TABLE copies AS SELECT t.id,e.value FROM t,{module}(t.j) e";n.Execute(insert);m.Execute(insert);
        BuiltinFunctionTests.AssertRows(n.Query("SELECT * FROM copies ORDER BY id,value").Rows,m.Query("SELECT * FROM copies ORDER BY id,value"));
    }

    [TestCase("json_each")]
    [TestCase("json_tree")]
    [TestCase("jsonb_each")]
    [TestCase("jsonb_tree")]
    public void CursorStackResetsAndPublishedRowsRetainTheirValues(string module)
    {
        using var n=new NativeDatabase();using var m=Database.Open(":memory:");
        string sql=$"SELECT key,value,type,atom,id,parent,fullkey,path FROM {module}(?,?)";
        foreach(string doc in new[]{"[]","{}","17","{\"a\":[],\"b\":{},\"c\":[1,{},[2,3],4],\"d\":5}","{\"a.b\":{\"\":1,\"x\\\"y\":2},\"é\":[\"🙂\"]}",new string('[',64)+"1"+new string(']',64)})
        foreach(string root in new[]{"$","$.c","$.c[2]","$.\"a.b\"","$.missing"})
        {
            var expected=n.Query(sql,NativeValue.From(doc),NativeValue.From(root));
            var rows=m.Query(sql,SqlValue.FromText(doc),SqlValue.FromText(root));
            // Advance and dispose additional cursors before inspecting the
            // retained results. None may reference a mutable cursor frame.
            m.Query($"SELECT value FROM {module}('[7,8,9]')");
            BuiltinFunctionTests.AssertRows(expected.Rows,rows);
        }
        using var statement=m.Prepare(sql).Statement!;
        for(int pass=0;pass<3;pass++)
        {
            Assert.That(statement.BindText(1,"[1,[],[2],3]"),Is.EqualTo(ResultCode.Ok));
            Assert.That(statement.BindText(2,"$"),Is.EqualTo(ResultCode.Ok));
            Assert.That(statement.Step(),Is.EqualTo(ResultCode.Row));
            Assert.That(statement.Reset(),Is.EqualTo(ResultCode.Ok));
        }
        string deep=new string('[',1000)+"1"+new string(']',1000);
        string count=$"SELECT count(*) FROM {module}(?)";
        BuiltinFunctionTests.AssertRows(n.Query(count,NativeValue.From(deep)).Rows,m.Query(count,SqlValue.FromText(deep)));
    }

    private static string Quote(string text)=>"'"+text.Replace("'","''",StringComparison.Ordinal)+"'";
    private static IEnumerable<string> Cases()
    {
        foreach(string document in new[]{"null","true","false","0","-0","-9223372036854775808","9223372036854775808","18446744073709551616","1.25","1e999","[1,null,true,\"a\\nb\"]","{\"a\":1,\"b\":[2,{\"é\":\"🙂\"}],\"a\":3}","{x:0x12,y:-0x8000000000000000,z:0xffffffffffffffff,}","[.5,-.5,5.,1.e3,+4,Infinity,-inf,NaN,QNaN,sNaN]","{'a':'x\\v\\x41\\0\\uD800\\uD834\\uDD1e','q':'\\\"'}","/*lead*/{a:1,//line\n b:[2,],} //tail","{\"a.b\":{\"\":2},\"x\\\"y\":3}","{}","[]","\"a\\\n\"","\"a\\u0000b\""})
        {
            string q=Quote(document);
            yield return $"SELECT json({q}),hex(jsonb({q})),json(jsonb({q})),json_valid({q}),json_valid({q},2),json_valid(jsonb({q}),4),json_valid(jsonb({q}),8),json_error_position({q}),json_type({q}),json_array_length({q})";
            foreach(string path in new[]{"$","$.a","$.b[1]","$[1]","$[#-1]","$.\"a.b\".\"\"","$.\"x\\\"y\"","$.missing[notvalid]"})
                yield return $"SELECT json_extract({q},{Quote(path)}),hex(jsonb_extract(jsonb({q}),{Quote(path)})),{q}->{Quote(path)},{q}->>{Quote(path)},json_type({q},{Quote(path)}),json_array_length({q},{Quote(path)})";
        }
        yield return "SELECT json_array(1,2.5,NULL,'a',json('[1,2]'),jsonb('[3]')),hex(jsonb_array(1,2.5,NULL,'a',json('[1,2]'),jsonb('[3]'))),json_object('a',1,'a',2,'x',char(0,1,10)),hex(jsonb_object('a',1,'a',2,'x',char(0,1,10)))";
        yield return "SELECT json_quote(1e999),json_quote(-1e999),json_quote(json('{\"a\":1}')),json_quote(char(0,1,9,10,13)),json_quote(NULL),json_array(),json_object()";
        yield return "SELECT '[1,2,3]'->-1,'[1,2,3]'->>0,'[1,2,3]'->>'[1]','{\"x\":4,\"a.b\":5}'->>'a.b'";
        yield return "SELECT subtype(json('{}')),subtype(jsonb('{}')),subtype(json_array()),subtype(jsonb_array()),subtype(json_extract('{\"x\":[]}','$.x')),subtype('{}'->'$'),subtype('{}'->>'$')";
        foreach(string doc in new[]{"{}","[]","{\"a\":1,\"b\":[1,2,3]}","{\"a\":{},\"b\":[{\"x\":1}]}"})
        foreach(string path in new[]{"$.a","$.a.x","$.c[0].x","$.c[3].x","$.b[0]","$.b[#]","$.b[#-1]","$[0]","$[3]","$"})
        foreach(string op in new[]{"set","insert","replace"})
            yield return $"SELECT json_{op}({Quote(doc)},{Quote(path)},json('[7]')),hex(jsonb_{op}(jsonb({Quote(doc)}),{Quote(path)},'s'))";
        yield return "SELECT json_remove('[1,2,3]','$[0]','$[0]'),json_remove('{}','$'),json_remove('{}',NULL),json_set('{}',NULL,x'1234'),json_set('{}','$.x',jsonb('[1]'))";
        foreach(string path in new[]{"$[0]","$[1]","$[#]","$[#-1]","$.a[0]","$.a[#]","$.a.x[0]","$.none[0]","$"})
            yield return $"SELECT json_array_insert('[1,2,3]',{Quote(path)},9),hex(jsonb_array_insert(jsonb('{{\"a\":[1,2]}}'),{Quote(path)},9))";
        foreach(string a in new[]{"{\"a\":1,\"b\":2}","[]","{\"a\":{\"x\":1,\"y\":2},\"b\":[1,2]}","{\"a\":1,\"a\":2}"})
        foreach(string b in new[]{"{\"a\":null,\"b\":[3],\"c\":{\"x\":null,\"y\":2}}","{\"a\":{\"x\":null,\"z\":3}}","[3]","{\"a\":1,\"a\":2}"})
            yield return $"SELECT json_patch({Quote(a)},{Quote(b)}),hex(jsonb_patch(jsonb({Quote(a)}),jsonb({Quote(b)}))),json_pretty(json_patch({Quote(a)},{Quote(b)}),' ')";
        foreach(string table in new[]{"json_each","json_tree","jsonb_each","jsonb_tree"})
        foreach(string root in new[]{"$","$.a","$.a[1]","$.a[#-1]","$.s","$.missing"})
            yield return $"SELECT key,value,type,atom,id,parent,fullkey,path FROM {table}('{{\"a\":[1,{{\"x\":[2,3]}}],\"s\":\"🙂\"}}',{Quote(root)})";
        yield return "SELECT json_group_array(x),json_group_object(x,y),hex(jsonb_group_array(x)),hex(jsonb_group_object(x,y)) FROM (SELECT 1 x,'a' y UNION ALL SELECT NULL,'b' UNION ALL SELECT 2,'c')";
        yield return "SELECT json_group_array(x),json_group_object(x,x),hex(jsonb_group_array(x)) FROM (SELECT 1 x WHERE 0)";
        yield return "SELECT json_group_array(json(x) ORDER BY x DESC),json_group_array(DISTINCT x) FILTER(WHERE x!='3') FROM (SELECT '1' x UNION ALL SELECT '2' UNION ALL SELECT '2' UNION ALL SELECT '3')";
        yield return "SELECT x,json_group_array(x) OVER(ORDER BY x ROWS BETWEEN 1 PRECEDING AND 1 FOLLOWING),json_group_object(x,x) OVER(ORDER BY x ROWS BETWEEN 1 PRECEDING AND CURRENT ROW EXCLUDE CURRENT ROW) FROM (SELECT 1 x UNION ALL SELECT 2 UNION ALL SELECT 3)";
        yield return "SELECT json_array(x),subtype(x) FROM (SELECT json('{\"a\":1}') x)";
        yield return "WITH x AS MATERIALIZED (SELECT json('[1]') j) SELECT json_array(j),subtype(j) FROM x";
    }
    [TestCaseSource(nameof(Cases))]
    public void JsonMatchesPinnedEngine(string sql)
    {
        using var n=new NativeDatabase();using var m=Database.Open(":memory:");var expected=n.Query(sql);
        if(expected.ResultCode!=0){var error=Assert.Throws<EngineException>(()=>m.Query(sql));Assert.That((int)error!.Code,Is.EqualTo(expected.ResultCode));}
        else BuiltinFunctionTests.AssertRows(expected.Rows,m.Query(sql));
    }
    [Test]
    public void InvalidTextAndBinaryValidationCorpus()
    {
        using var n=new NativeDatabase();using var m=Database.Open(":memory:");
        foreach(string text in new[]{""," ","[","{","[1,","[1 2]","{a}","{\"a\":}","{a:1}x","[1]x","01","-01","+",".","1e","1e+","1..2","1e2e3","'\\q'","'\\01'","\"\\uZZZZ\"","é","[é]","/*x","[truex]","true_","{1:2}"})
        {string sql=$"SELECT json_valid({Quote(text)}),json_valid({Quote(text)},2),json_error_position({Quote(text)})";TestContext.Out.WriteLine(sql);using(Assert.EnterMultipleScope()){BuiltinFunctionTests.AssertRows(n.Query(sql).Rows,m.Query(sql));}}
        var random=new Random(5491);
        for(int i=0;i<400;i++)
        {byte[] bytes=new byte[i<256?1:random.Next(2,20)];random.NextBytes(bytes);if(i<256)bytes[0]=(byte)i;string blob="x'"+Convert.ToHexString(bytes)+"'";string sql=$"SELECT json_valid({blob},4),json_valid({blob},8),json_error_position({blob})";TestContext.Out.WriteLine(sql);BuiltinFunctionTests.AssertRows(n.Query(sql).Rows,m.Query(sql));}
    }
    [Test]
    public void StoredDocumentsRepeatedEditsAndOrderedAggregates()
    {
        using var n=new NativeDatabase();using var m=Database.Open(":memory:");
        string setup="CREATE TABLE t(id INTEGER PRIMARY KEY,k INT,v INT,label TEXT,j TEXT,jb BLOB);WITH RECURSIVE n(i) AS(VALUES(1) UNION ALL SELECT i+1 FROM n WHERE i<128) INSERT INTO t SELECT i,i%32,(i*7919)%10007,printf('tag-%02d',i%47),json_object('n',(i*7919)%10007,'s',printf('tag-%02d',i%47),'a',json_array(i,i%32,null)),NULL FROM n;UPDATE t SET jb=jsonb(j);CREATE INDEX t_k_v ON t(k,v);";
        n.Execute(setup);m.Execute(setup);
        foreach(var row in m.Query("SELECT id,v,j,jb FROM t ORDER BY id"))
        {
            PumaDB.Json.JsonFunctions.Invoke(m,"json_set",[row[2],SqlValue.FromText("$.n"),row[1],SqlValue.FromText("$.a[#]"),row[0]]);
            PumaDB.Json.JsonFunctions.Invoke(m,"json_remove",[row[2],SqlValue.FromText("$.s")]);
        }
        foreach(string sql in new[]{"SELECT id,json_set(j,'$.n',v,'$.a[#]',id),json_remove(j,'$.s') FROM t ORDER BY id","SELECT id,hex(jsonb_set(jb,'$.n',v,'$.a[#]',id)),hex(jsonb_remove(jb,'$.s')) FROM t ORDER BY id","SELECT k,json_group_array(v ORDER BY id),json_group_object(id,label ORDER BY id) FROM t GROUP BY k ORDER BY k","SELECT id,json_group_array(v) OVER(ORDER BY id ROWS 2 PRECEDING) FROM t ORDER BY id LIMIT 64"})
        {TestContext.Out.WriteLine(sql);BuiltinFunctionTests.AssertRows(n.Query(sql).Rows,m.Query(sql));}
    }
    [Test]
    public void JsonDepthAndSizeBoundaries()
    {
        using var n=new NativeDatabase();using var m=Database.Open(":memory:");
        foreach(int depth in new[]{999,1000,1001}){string text=new string('[',depth)+"0"+new string(']',depth);string sql=$"SELECT json_valid({Quote(text)}),json_error_position({Quote(text)})";TestContext.Out.WriteLine(sql);BuiltinFunctionTests.AssertRows(n.Query(sql).Rows,m.Query(sql));}
    }
    [Test]
    public void OrderedAggregateSpillsPreserveJsonSubtypes()
    {
        using var n=new NativeDatabase();using var m=Database.Open(":memory:",new(){QueryMemoryBytes=1024});
        string sql="WITH RECURSIVE n(i) AS(VALUES(1) UNION ALL SELECT i+1 FROM n WHERE i<200) SELECT json_group_array(json_object('i',i) ORDER BY i DESC),json_group_object(i,json_array(i) ORDER BY i DESC) FROM n";
        BuiltinFunctionTests.AssertRows(n.Query(sql).Rows,m.Query(sql));
    }
    [Test]
    public void NativeNonminimalJsonbHeadersAndCursorSubtypes()
    {
        using var n=new NativeDatabase();using var m=Database.Open(":memory:");
        foreach(string json in new[]{"{\"a\":1,\"b\":[2]}","[1,2,3]"})
        {
            byte[] minimal=n.Query("SELECT jsonb(?)",NativeValue.From(json)).Rows[0][0].Blob!;
            int header=(minimal[0]>>4)<12?1:2;int payload=minimal.Length-header;
            foreach(int width in new[]{2,3,5,9})
            {
                byte[] blob=new byte[payload+width];blob[0]=(byte)((minimal[0]&15)|(width switch{2=>0xc0,3=>0xd0,5=>0xe0,_=>0xf0}));blob[width-1]=(byte)payload;minimal.AsSpan(header).CopyTo(blob.AsSpan(width));
                foreach(string expression in new[]{"json(?)","hex(jsonb_set(?,'$.a',2))","hex(jsonb_set(?,'$[0]',4))","hex(jsonb_set(?,'$.a','text'))","hex(jsonb_remove(?,'$.b'))","hex(jsonb_patch(?,'{\"a\":2}'))"})
                {string sql="SELECT "+expression;BuiltinFunctionTests.AssertRows(n.Query(sql,NativeValue.From(blob)).Rows,m.Query(sql,SqlValue.FromBlob(blob)));}
            }
        }
        foreach(string module in new[]{"json_each","json_tree","jsonb_each","jsonb_tree"})
        {string sql=$"SELECT key,subtype(value),subtype(atom) FROM {module}('{{\"a\":[],\"b\":{{}},\"s\":\"x\"}}')";BuiltinFunctionTests.AssertRows(n.Query(sql).Rows,m.Query(sql));}
    }
}
