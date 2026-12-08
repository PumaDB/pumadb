using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Tests.Native;
using PumaDB.Values;

namespace PumaDB.Tests;

[TestFixture]
public sealed class SqlExpressionRuntimeTests
{
    [TestCase("SELECT 1+2*3, 9223372036854775807+1, -9223372036854775808, 7/2, 7%2, 1/0")]
    [TestCase("SELECT 0 AND NULL, 1 AND NULL, 1 OR NULL, 0 OR NULL, NOT NULL, NOT '12x', NULL IS NULL, 5 IS TRUE, 5 IS NOT FALSE")]
    [TestCase("SELECT '1'=1,CAST('1' AS INTEGER)='1',+'1'=1, 'A'='a' COLLATE nocase, 'x '='x' COLLATE rtrim")]
    [TestCase("SELECT 1 BETWEEN 0 AND 2, NULL NOT BETWEEN 0 AND 2, 1 IN(NULL,1),2 IN(NULL,1),NULL IN(),NULL NOT IN(),(1,2)=(1,NULL),(1,NULL)=(2,NULL),(1,2)<(2,NULL)")]
    [TestCase("SELECT 0 BETWEEN 'a'<>11 AND '',1 BETWEEN 2=2 AND 3,1 NOT BETWEEN 0 IS NULL AND 2,1 BETWEEN 0 IN(0) AND 3")]
    [TestCase("SELECT 1 BETWEEN 2 BETWEEN 1 AND 3 AND 4,1 BETWEEN 0 AND 2=0,1 BETWEEN 0 AND 2 AND 0,(1,2)<=(2,0 BETWEEN 'a'<>11 AND '')")]
    [TestCase("SELECT CASE 1 WHEN 1 THEN 'a' ELSE 'b' END,CASE WHEN NULL THEN 1 WHEN 2 THEN 3 END,coalesce(NULL,2),ifnull(NULL,'x'),iif(0,1,2),nullif(1,1)")]
    [TestCase("SELECT 1<<64, -1>>64,1<<-2,8>>-2,~NULL, ~1,1|2,3&1,1||2")]
    [TestCase("SELECT 1_000+0xff, CAST('123x' AS INTEGER),CAST('123.5x' AS NUMERIC),CAST(42 AS BLOB),CAST(x'3432' AS TEXT)")]
    [TestCase("SELECT typeof(NULL),typeof(1),typeof(1.0),typeof('1'),typeof(x'31'),length('é😀'),length(x'0123'),length('ab'||char(0)||'cd'),octet_length('é')")]
    [TestCase("SELECT abs(-4),abs('12x'),round(1.25,1),round(-1.5),lower('ÄAB'),upper('äßab'),hex(x'abcd'),hex(123),unhex('ab cd',' ')")]
    [TestCase("SELECT round(2.675,2),round(-2.675,2),round(0.0005,3),round(49.47,16),round(1.2345678901234567,15),round(1e-30,30),round(1e30,30),round(-0.005,2)")]
    [TestCase("SELECT quote('a''b'),quote(x'abcd'),quote(NULL),replace('abcabc','b','B'),trim('xyabcxy','xy'),ltrim('  x '),rtrim(' x  '),instr('éabc','a')")]
    [TestCase("SELECT substr('abcdef',2,3),substr('abcdef',-2),substr('abcdef',3,-2),substr('abcdef',0,3),substr('abcdef',-20,25),substr(x'012345',2,1)")]
    [TestCase("SELECT 'aéZ' LIKE 'A_Z','ab' LIKE 'a#_' ESCAPE '#','x' LIKE NULL,'é' GLOB '?','b' GLOB '[a-c]','d' GLOB '[^a-c]','a]' GLOB 'a[]]'")]
    [TestCase("SELECT (SELECT 5),EXISTS(SELECT 1 WHERE 0),2 IN(SELECT 2)")]
    public void ScalarExpressionsMatchNativeTypesAndValues(string sql)
    {
        using var managed=Database.Open(":memory:"); using var native=new NativeDatabase();
        var expected=native.Query(sql); Assert.That(expected.ResultCode,Is.Zero,expected.Error);
        var actual=managed.Query(sql);
        Assert.That(actual.Count,Is.EqualTo(expected.Rows.Length));
        for(int r=0;r<actual.Count;r++)
        {
            Assert.That(actual[r].Length,Is.EqualTo(expected.Rows[r].Length));
            for(int c=0;c<actual[r].Length;c++) AssertValue(actual[r][c],expected.Rows[r][c],$"column {c}: {sql}");
        }
    }

    [Test]
    public void ColumnAffinityAndExplicitCollationMatchNative()
    {
        const string setup="CREATE TABLE t(a TEXT,b INTEGER,c TEXT COLLATE NOCASE);INSERT INTO t VALUES('1',1,'A'),('2',2,'b'),(NULL,NULL,NULL);";
        const string sql="SELECT a=1,b='1',+b='1',c='a',c COLLATE binary='a','a'=c,a=b,a IN(1,2),b IN('1','2') FROM t ORDER BY rowid";
        using var managed=Database.Open(":memory:"); using var native=new NativeDatabase(); managed.Execute(setup);native.Execute(setup);
        var expected=native.Query(sql);var actual=managed.Query(sql);
        Assert.That(actual.Count,Is.EqualTo(expected.Rows.Length));
        for(int r=0;r<actual.Count;r++) for(int c=0;c<actual[r].Length;c++) AssertValue(actual[r][c],expected.Rows[r][c],$"row {r}, col {c}");
    }
    [Test]
    public void AggregatesEmptyGroupsAndFiltersMatchNative()
    {
        const string setup="CREATE TABLE t(a INTEGER,b TEXT);INSERT INTO t VALUES(1,'a'),(2,'b'),(2,'b'),(NULL,'c');";
        using var managed=Database.Open(":memory:");using var native=new NativeDatabase();managed.Execute(setup);native.Execute(setup);
        foreach(string sql in new[]{"SELECT count(*),count(a),sum(a),avg(a),total(a),min(a),max(a),group_concat(b) FROM t", "SELECT count(DISTINCT a),sum(a) FILTER(WHERE a>1),group_concat(b ORDER BY a DESC) FROM t", "SELECT count(*),sum(a),avg(a),total(a),min(a),group_concat(b) FROM t WHERE 0"})
        {
            var expected=native.Query(sql); Assert.That(expected.ResultCode,Is.Zero,expected.Error);var actual=managed.Query(sql);
            for(int c=0;c<actual[0].Length;c++) AssertValue(actual[0][c],expected.Rows[0][c],sql);
        }
    }
    private static void AssertValue(SqlValue actual,NativeValue expected,string context)
    {
        int type=actual.Type switch {StorageClass.Null=>5,StorageClass.Integer=>1,StorageClass.Real=>2,StorageClass.Text=>3,StorageClass.Blob=>4,_=>0};
        Assert.That(type,Is.EqualTo(expected.StorageClass),context);
        switch(type)
        {case 1:Assert.That(actual.Integer,Is.EqualTo(expected.Integer),context);break;case 2:Assert.That(actual.Real,Is.EqualTo(expected.Real),context);break;case 3:Assert.That(actual.GetText(),Is.EqualTo(expected.Text),context);break;case 4:Assert.That(actual.Bytes.ToArray(),Is.EqualTo(expected.Blob),context);break;}
    }
}
