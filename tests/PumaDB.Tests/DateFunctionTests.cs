using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Values;
using PumaDB.Tests.Native;

namespace PumaDB.Tests;

public class DateFunctionTests
{
    [Test]
    public void StrftimeOwnsGrownOutputAndPreservesLiteralBytesAndLengthLimits()
    {
        using var n=new NativeDatabase();using var m=Database.Open(":memory:");
        const string sql="SELECT strftime(?,'-0001-12-31 12:34:56.1234') AS x";
        foreach(byte[] format in new[]{System.Text.Encoding.UTF8.GetBytes(string.Concat(Enumerable.Repeat("%F|%T|%G|%g|%V|%f|🙂",40))),new byte[]{0xff,(byte)'%',(byte)'Y',0xc0,0x80,(byte)'%',(byte)'f'},"literal %% trailing %"u8.ToArray()})
        {
            var expected=n.Query(sql,NativeValue.FromUtf8(format));var rows=m.Query(sql,SqlValue.FromText(format));
            m.Query("SELECT strftime('%F','2000-01-01')");BuiltinFunctionTests.AssertRows(expected.Rows,rows);
        }
        n.Limit(0,120);m.Limits.Set(LimitCategory.Length,120);
        string expansion=string.Concat(Enumerable.Repeat("%F",20));
        Assert.That(n.Query(sql,NativeValue.From(expansion)).ResultCode,Is.EqualTo((int)ResultCode.TooBig));
        Assert.That(Assert.Throws<EngineException>(()=>m.Query(sql,SqlValue.FromText(expansion)))!.Code,Is.EqualTo(ResultCode.TooBig));
        BuiltinFunctionTests.AssertRows(n.Query(sql,NativeValue.From("%F")).Rows,m.Query(sql,SqlValue.FromText("%F")));
    }

    [TestCase("UTF-8")]
    [TestCase("UTF-16le")]
    [TestCase("UTF-16be")]
    public void ByteParsingPreservesCaseWhitespaceNulAndEncodingContracts(string encoding)
    {
        using var n=new NativeDatabase();using var m=Database.Open(":memory:");
        string setup=$"PRAGMA encoding='{encoding}';CREATE TABLE t(x)";n.Execute(setup);m.Execute(setup);
        const string sql="SELECT date(?1,?2),time(?1,?2,'subsec'),datetime(?1,?2),strftime('%F %T %Y %G %g %V %j %f',?1,?2)";
        foreach(string date in new[]{"2024-02-29 12:34:56.9999","-0001-12-31 00:00:00","0000-01-01","1700000000","2024-01-01\0ignored","24:00","2024-01-01\u00a0","bad"})
        foreach(string modifier in new[]{"+1 MoNtH","\t+1 day","+1\tDaYs","EnD oF MoNtH","STart OF Year","WeekDAY -0","UNIXEPOCH","subsec\0ignored","+"+new string('0',128)+"1 day","1 day ","1 day\0ignored","\u017Fubsec"})
            BuiltinFunctionTests.AssertRows(n.Query(sql,NativeValue.From(date),NativeValue.From(modifier)).Rows,m.Query(sql,SqlValue.FromText(date),SqlValue.FromText(modifier)));
        foreach(byte[] bytes in new byte[][]{[0xff,0x31],"2024-01-01\0bad"u8.ToArray(),[0x32,0x30,0xc0,0x80],"2024-01-01 "u8.ToArray()})
            BuiltinFunctionTests.AssertRows(n.Query("SELECT datetime(?),julianday(?)",NativeValue.FromUtf8(bytes),NativeValue.FromUtf8(bytes)).Rows,m.Query("SELECT datetime(?),julianday(?)",SqlValue.FromText(bytes),SqlValue.FromText(bytes)));
    }

    [TestCase("date('now')"),TestCase("datetime()"),TestCase("date('2000-01-01','localtime')"),TestCase("datetime('2000-01-01','utc')"),TestCase("unixepoch('subsec')")]
    public void NondeterministicSchemaExpressionsMatchNative(string expression)
    {
        foreach(string schema in new[]{"CREATE TABLE t(x,y GENERATED ALWAYS AS("+expression+"))","CREATE TABLE t(x CHECK("+expression+" IS NOT NULL))","CREATE TABLE t(x);CREATE INDEX ix ON t("+expression+")"})
        {
            using var n=new NativeDatabase();using var m=Database.Open(":memory:");n.Execute(schema);m.Execute(schema);
            var native=n.Query("INSERT INTO t(x) VALUES(1)");Assert.That(native.ResultCode,Is.Not.Zero);
            Assert.That((int)Assert.Throws<EngineException>(()=>m.Execute("INSERT INTO t(x) VALUES(1)"))!.Code,Is.EqualTo(native.ResultCode));
        }
        using var managed=Database.Open(":memory:");managed.Execute("CREATE TABLE d(x DEFAULT("+expression+"));INSERT INTO d DEFAULT VALUES");Assert.That(managed.Query("SELECT x FROM d")[0][0].Type,Is.Not.EqualTo(StorageClass.Null));
    }
    private static IEnumerable<string> Dates()
    {
        foreach(string date in new[]{"'2024-02-29'","'2023-02-31'","'2024-01-31 23:59:59.9999'","'2000-01-01 24:00'","'24:00'","'2000-01-01T01:02:03.456+01:30'","'-0001-12-31'","'-4713-11-24 12:00'","'9999-12-31 23:59:59.999'","'bad'","NULL","0","2440587.5","1700000000.123","-210866760000","253402300799","'2024-01-01 24:01'","'2024-01-01Z'","'2024-01-01 T 01:02:03z'"})
        foreach(string modifier in new[]{"","'subsec'","'unixepoch'","'auto'","'julianday'","'+1 month'","'+1 month','floor'","'-1 year','ceiling'","'weekday -0'","'weekday -4'","'weekday 6'","'end of month','subsec'","'end of year'","'end of day','subsec'","'start of year'","'start of month'","'start of day'","'+0001-02-03 04:05:06.789'","'-0000-00-01'","'+01:02:03.456'","'-24:00'","'+1.5 months'","'-1.75 years'","'+1 day','unixepoch'","'localtime','utc'","'utc','localtime'","'1e2 days'","'1 day '","'weekday 6.1'","NULL"})
        {
            string args=date+(modifier.Length==0?"":","+modifier);
            yield return "SELECT date("+args+"),time("+args+"),datetime("+args+"),julianday("+args+"),unixepoch("+args+"),strftime('%d %e %f %F %G %g %H %k %I %l %j %J %m %M %p %P %R %s %S %T %u %w %U %V %W %Y %%',"+args+")";
        }
        foreach(string a in new[]{"2024-03-01","2024-02-29 12:00:00.123","2023-01-31","-0001-12-31","9999-12-31"})
        foreach(string b in new[]{"2024-03-01","2023-02-28","2000-02-29 01:02:03.456","-4713-11-24 12:00"})
            yield return $"SELECT timediff('{a}','{b}'),datetime('{b}',timediff('{a}','{b}'))";
    }
    [TestCaseSource(nameof(Dates))]
    public void MatchesPinnedDateEngine(string sql)
    {using var n=new NativeDatabase();using var m=Database.Open(":memory:");BuiltinFunctionTests.AssertRows(n.Query(sql).Rows,m.Query(sql));}
    [Test]
    public void ClockIsInjectableAndStableWithinStepAndRefreshesOnReset()
    {
        int calls=0;var clock=new DateTimeOffset(2024,2,29,12,34,56,123,TimeSpan.Zero);
        using var db=Database.Open(":memory:",new(){Clock=()=>{calls++;return clock;},TimeZone=TimeZoneInfo.Utc});
        using var s=db.Prepare("SELECT current_timestamp,datetime('now'),unixepoch('subsec'),date(),time()").Statement!;
        Assert.That(s.Step(),Is.EqualTo(ResultCode.Row));Assert.That(calls,Is.EqualTo(1));Assert.That(s.GetText(0),Is.EqualTo("2024-02-29 12:34:56"));Assert.That(s.GetText(1),Is.EqualTo(s.GetText(0)));Assert.That(s.GetDouble(2),Is.EqualTo(clock.ToUnixTimeMilliseconds()/1000.0));
        s.Reset();clock=clock.AddDays(1);Assert.That(s.Step(),Is.EqualTo(ResultCode.Row));Assert.That(calls,Is.EqualTo(2));Assert.That(s.GetText(3),Is.EqualTo("2024-03-01"));
    }
}
