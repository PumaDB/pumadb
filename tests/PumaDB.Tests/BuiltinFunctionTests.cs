using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Tests.Native;
using PumaDB.Values;

namespace PumaDB.Tests;

public class BuiltinFunctionTests
{
    [TestCase("UTF-8")]
    [TestCase("UTF-16le")]
    [TestCase("UTF-16be")]
    public void DirectIntegerAndQuotedFieldsMatchNativeFlagsAndBoundaries(string encoding)
    {
        using var n=new NativeDatabase();using var m=Database.Open(":memory:");
        string setup=$"PRAGMA encoding='{encoding}';CREATE TABLE t(x)";n.Execute(setup);m.Execute(setup);
        const string sql="SELECT printf(?1,?2),printf(?1,?2)||'suffix'";
        foreach(string format in new[]{"%d","%u","%r","%#o","%#x","%#X","%p","%+08d","%-020.12d","%,020d","% ,.30d","%#.24x","%!.0r","%010r","%50.40u","%.1024d"})
        foreach(long value in new[]{long.MinValue,long.MaxValue,-1000,-1,0,1,2,3,4,11,12,13,21,101,1000})
            AssertRows(n.Query(sql,NativeValue.From(format),NativeValue.From(value)).Rows,m.Query(sql,SqlValue.FromText(format),SqlValue.FromInteger(value)));
        foreach(string format in new[]{"%q","%Q","%w","%#Q","%#q","%!30.4Q","%-30.3Q","%20.5w","%!.4q"})
        foreach(string value in new[]{"","é🙂'x\\\"",new string(Enumerable.Range(1,31).Select(i=>(char)i).ToArray()),"a\0tail",new string('a',1024)+"'\\"})
            AssertRows(n.Query(sql,NativeValue.From(format),NativeValue.From(value)).Rows,m.Query(sql,SqlValue.FromText(format),SqlValue.FromText(value)));
        if(encoding=="UTF-8")
        {
            byte[] invalid=[0xff,0x80,(byte)'\'',(byte)'\\',1];
            const string raw="SELECT printf('%#!20Q',?1),unistr_quote(?1)";
            AssertRows(n.Query(raw,NativeValue.FromUtf8(invalid)).Rows,m.Query(raw,SqlValue.FromText(invalid)));
        }
    }

    [Test]
    public void FloatingFormattingCoversBinaryExponentsAndRoundingBoundaries()
    {
        using var native=new NativeDatabase();using var db=Database.Open(":memory:");var random=new Random(354);
        const string sql="SELECT printf('%.17g',?1),printf('%!.20g',?1),printf('%.6e',?1),round(?1,2)";
        var values=new List<double>{double.Epsilon,double.MaxValue,double.MinValue,double.PositiveInfinity,double.NegativeInfinity,0,-0.0,0.1,0.5,9.999999999999998,1e-300,1e300};
        for(int i=0;i<300;i++)values.Add(BitConverter.Int64BitsToDouble(random.NextInt64(long.MinValue,long.MaxValue)));
        foreach(double value in values)BuiltinFunctionTests.AssertRows(native.Query(sql,NativeValue.From(value)).Rows,db.Query(sql,SqlValue.FromReal(value)));
    }
    private static IEnumerable<string> CoreCases()
    {
        yield return "SELECT concat('a',NULL,1,2.5,x'6263'),concat_ws(':','',NULL,'a',''),concat_ws(NULL,1),concat(NULL),sign('12x'),sign('12.5'),sign(x'31'),sign(NULL),subtype(1)";
        yield return "SELECT unistr('a\\0041\\u00E9\\+01F642\\U0010ffff\\\\z'),hex(unistr('\\D800')),hex(unistr('\\Uffffffff')),hex(unistr('a'||char(0)||'\\notescape'))";
        yield return "SELECT unistr_quote('a'||char(1,9,10,13)||'\\''🙂'),unistr_quote('a\\b'),quote(1e999),quote(-1e999),quote(49.47),quote(NULL)";
        yield return "SELECT substr('a'||char(0)||'bc',1),substr('a'||char(0)||'bc',-1),hex(substr(x'00aabb',-2,1)),replace('a', '',NULL),replace('abc',char(0),NULL),instr('a'||char(0)||'b','b')";
        yield return "SELECT unicode(char(0)),unicode(cast(x'eda080' as text)),unicode(cast(x'80' as text)),hex(substr(cast(x'c1806162' as text),1,1)),hex(trim(cast(x'806180' as text),cast(x'80' as text)))";
        yield return "SELECT hex(unhex('AA-BB','-')),hex(unhex('A-B','-')),unhex('AA',NULL),hex(unhex('AB'||char(0)||'CD')),hex(unhex('éAB🙂CD','é🙂'))";
        yield return "SELECT min('a' COLLATE binary,'B' COLLATE nocase),min(1,1.0),max(1,1.0),min('a' COLLATE nocase,'A'),max('a' COLLATE nocase,'A')";
        yield return "SELECT hex(group_concat(x,char(0))),hex(string_agg(x,cast(x'80' AS TEXT))) FROM(SELECT cast(x'eda080' AS TEXT) x UNION ALL SELECT 'a'||char(0)||'b')";
        foreach(string pattern in new[]{"'a%'","'_'","'%b'","'%a_b'","'a'||char(0)||'x'","cast(x'80' as text)","x'61'"})
        foreach(string text in new[]{"'ab'","'a'||char(0)||'b'","cast(x'80' as text)","x'61'"})yield return $"SELECT {text} LIKE {pattern},{text} GLOB {pattern}";
        foreach(string pattern in new[]{"'[a-z]*'","'[]a]'","'[^]]'","'[a-b-c]'","'*a?b*'","'[[]'","'['","'a%%b'"})yield return $"SELECT 'a' GLOB {pattern},']' GLOB {pattern},'[' GLOB {pattern},'zaXb' GLOB {pattern}";
        foreach(string format in new[]{"%d|%i|%u|%x|%X|%o|%p|%r","%#x:%#o:%#X","%+08d:%08.4d:%-08d","%,d:%010,d","%.3s|%!.3s|%8s|%!8s","%q|%Q|%w|%#Q|%#q","%j|%J|%!12.2J","%c|%.4c|%8.3c|%-8.3c","%s:%n:%d:%%:end%","%*.*s"})
        foreach(string args in new[]{"-12345,22,3,4,5,6,7,8","'é🙂x','a''b','x\"y','a'||char(10),'\\x'","NULL,NULL,NULL,NULL,NULL","9223372036854775807,-9223372036854775808,0"})yield return "SELECT format('"+format+"',"+args+")";
        foreach(string input in new[]{"0.0","-0.0","0.0049","-0.005","1.25","49.47","9999999999999999.0","1.7976931348623157e308","5e-324","1e999","-1e999"})
        foreach(string format in new[]{"%f","%g","%e","%!.17g","%!.26g","%.0f","%#.0f","%+010.3f","%0g","%#g","%!.0f","%,.3f","%#.12g"})yield return "SELECT printf('"+format+"',"+input+")";
    }
    [TestCaseSource(nameof(CoreCases))]
    public void CoreMatchesPinnedNative(string sql)
    {
        using var native=new NativeDatabase();using var managed=Database.Open(":memory:");
        AssertRows(native.Query(sql).Rows,managed.Query(sql));
    }
    [TestCase("SELECT unistr('\\x')"),TestCase("SELECT unistr('\\123')"),TestCase("SELECT unistr('\\uZZZZ')")]
    public void InvalidEscapeMatchesNativeError(string sql)
    {using var n=new NativeDatabase();using var m=Database.Open(":memory:");Assert.That((int)Assert.Throws<EngineException>(()=>m.Query(sql))!.Code,Is.EqualTo(n.Query(sql).ResultCode));}
    [Test]
    public void EveryRetainedDefaultOverloadExecutes()
    {
        using var n=new NativeDatabase();using var m=Database.Open(":memory:");
        foreach(var function in PumaDB.Sql.RuntimeCatalog.Functions.Where(f=>f.Encoding=="utf8"))
        {
            string name=function.Name;
            if(name is "random" or "randomblob" or "current_date" or "current_time" or "current_timestamp" or "sqlite_compileoption_get" or "sqlite_compileoption_used")continue;
            int count=function.Arity>=0?function.Arity:function.Arity==-1?1:-2-function.Arity;
            if(name=="json_object" || name=="jsonb_object")count=0;
            string[] arguments=Enumerable.Repeat("NULL",count).ToArray();
            if(name=="likelihood")arguments[1]="0.5";
            string call=name is "->" or "->>"?"NULL "+name+" NULL":name+"("+string.Join(',',arguments)+")";
            if(function.Kind=="w")call+=" OVER()";
            string sql="SELECT "+call;var expected=n.Query(sql);TestContext.Out.WriteLine(sql);
            if(expected.ResultCode==0)AssertRows(expected.Rows,m.Query(sql));
            else Assert.That((int)Assert.Throws<EngineException>(()=>m.Query(sql))!.Code,Is.EqualTo(expected.ResultCode));
        }
        var random=m.Query("SELECT typeof(random()),length(randomblob(0)),length(randomblob(64))")[0];Assert.That(random[0].GetText(),Is.EqualTo("integer"));Assert.That(random[1].Integer,Is.EqualTo(1));Assert.That(random[2].Integer,Is.EqualTo(64));
    }
    [Test]
    public void CompiledFunctionRegistersResetAndKeepOwnedResults()
    {
        using var m=Database.Open(":memory:");m.Execute("CREATE TABLE t(x TEXT COLLATE nocase);INSERT INTO t VALUES('a'),('B');");
        using var statement=m.Prepare("SELECT json_array(x,?),concat(x,?),min(+q.x,'b' COLLATE binary) FROM t q").Statement!;
        for(int iteration=0;iteration<3;iteration++)
        {
            statement.Bind(1,iteration);statement.BindText(2,iteration.ToString());var rows=new List<string[]>();
            while(statement.Step()==ResultCode.Row)rows.Add(Enumerable.Range(0,3).Select(statement.GetText).ToArray());
            Assert.That(rows[0][0],Is.EqualTo("[\"a\","+iteration+"]"));Assert.That(rows[0][1],Is.EqualTo("a"+iteration));Assert.That(rows[1][2],Is.EqualTo("b"));statement.Reset();
        }
        using var lazy=m.Prepare("SELECT iif(?,json('bad'),json('[1]'))").Statement!;lazy.Bind(1,0L);Assert.That(lazy.Step(),Is.EqualTo(ResultCode.Row));lazy.Reset();lazy.Bind(1,1L);Assert.That(lazy.Step(),Is.EqualTo(ResultCode.Error));
    }
    [Test]
    public void OctetLengthUsesStoredEncodingAndConcatenationPreservesBytes()
    {
        using var n=new NativeDatabase();using var m=Database.Open(":memory:");string setup="PRAGMA encoding='UTF-16le';CREATE TABLE t(x);INSERT INTO t VALUES('é🙂'),(123),(2.5);";n.Execute(setup);m.Execute(setup);
        foreach(string sql in new[]{"SELECT octet_length(x),length(x) FROM t ORDER BY rowid","SELECT octet_length(123),octet_length(2.5),octet_length('é🙂')","SELECT hex(cast(x'eda080' AS TEXT)||cast(x'80' AS TEXT))"})AssertRows(n.Query(sql).Rows,m.Query(sql));
    }
    internal static void AssertRows(NativeValue[][] expected,IReadOnlyList<SqlValue[]> actual)
    {
        SqlEngineTests.AssertRows(expected,actual);
        for(int r=0;r<expected.Length;r++)for(int c=0;c<expected[r].Length;c++)
            if(expected[r][c].StorageClass==3)Assert.That(actual[r][c].Cast(Affinity.Text).Bytes.ToArray(),Is.EqualTo(expected[r][c].Utf8),$"UTF8 row {r} column {c}");
    }
}
