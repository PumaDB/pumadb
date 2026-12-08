extern alias Native;

using NativeConnection = Native::Microsoft.Data.Sqlite.SqliteConnection;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.SqliteParity;
using static PumaDB.SqliteParityTests.M19PlanAssertions;
using static PumaDB.SqliteParityTests.M19CteMaterializationPlanTests;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19ViewBoundaryTests
{
    [Test]
    public void DerivedExpressionsPreserveAbsenceOfAffinity(
        [Values("view","derived","cte","materialized")] string kind,
        [Values("avg(n)","n+0","n")] string expression)
    {
        using var db=Database.Open(":memory:");
        using var native=new NativeConnection("Data Source=:memory:");native.Open();
        const string setup="CREATE TABLE input(t TEXT,n);"+
            "INSERT INTO input VALUES('-1',0),('0',0),('1',2),('2',1),('blob',x'31');";
        string definition="SELECT t,"+expression+" v FROM input GROUP BY t";
        db.Execute(setup+"CREATE VIEW v AS "+definition);Execute(native,setup+"CREATE VIEW v AS "+definition);
        string prefix=kind is "cte" or "materialized"?"WITH v AS "+(kind=="materialized"?"MATERIALIZED ":"")+"("+definition+") ":"";
        string from=kind=="derived"?"("+definition+")": "v";
        string sql=prefix+"SELECT t,v,typeof(v),t<v,v<t,t=v,v=t FROM "+from+" WHERE t<?1 ORDER BY t";
        using var statement=db.Prepare(sql).Statement!;
        using var command=native.CreateCommand();command.CommandText=sql;
        var parameter=command.Parameters.AddWithValue("?1","z");
        foreach(string bound in new[]{"z","1","z"})
        {
            parameter.Value=bound;statement.Reset();statement.BindText(1,bound);
            var expected=new List<Cell[]>();
            using(var reader=command.ExecuteReader())while(reader.Read())
                expected.Add(Enumerable.Range(0,reader.FieldCount).Select(i=>Cell.From(reader.GetValue(i))).ToArray());
            // An ordinary untyped column has BLOB affinity; a computed
            // expression has none. Do not repair one by conflating both.
            Assert.That(expected[0][3].ToValue(),Is.EqualTo(expression=="n"?0L:1L));
            Compare.Rows(expected.ToArray(),Read(statement),"ordered");
        }
    }

    [Test]
    public void CompoundViewTypesAndPhysicalCtasTypesMatchNative()
    {
        using var db=Database.Open(":memory:");
        using var native=new NativeConnection("Data Source=:memory:");native.Open();
        const string setup="CREATE TABLE input(a INT,b TEXT);INSERT INTO input VALUES(1,'one');"+
            "CREATE VIEW v AS SELECT a,b FROM input UNION ALL SELECT 2,2;"+
            "CREATE TABLE physical AS SELECT * FROM v;";
        db.Execute(setup);Execute(native,setup);
        foreach(string sql in new[]{"PRAGMA table_info(v)","PRAGMA table_info(physical)",
            "SELECT sql FROM sqlite_schema WHERE name='physical'","SELECT a,b,typeof(a),typeof(b) FROM physical ORDER BY a"})
        {
            using var statement=db.Prepare(sql).Statement!;
            Compare.Rows(Query(native,sql),Read(statement),"ordered");
        }
        Assert.That(db.Query("PRAGMA table_info(v)")[1][2].GetText(),Is.EqualTo("BLOB"));
    }

    [Test]
    public void ValuesCteWithoutAffinityAllowsTextInComparison()
    {
        using var db=Database.Open(":memory:");
        using var native=new NativeConnection("Data Source=:memory:");native.Open();
        const string setup="CREATE TABLE t(a INTEGER,b TEXT);INSERT INTO t VALUES(123,123),(456,456),(789,789)";
        db.Execute(setup);Execute(native,setup);
        const string sql="WITH s(x) AS(VALUES(123),(456)) SELECT a,b FROM t WHERE b IN s ORDER BY a";
        using var statement=db.Prepare(sql).Statement!;
        var expected=Query(native,sql);Assert.That(expected,Has.Length.EqualTo(2));
        Compare.Rows(expected,Read(statement),"ordered");
    }

    [Test]
    public void DisabledPersistentViewsKeepTemporaryViewsAvailable()
    {
        using var db=Database.Open(":memory:");
        using var native=new NativeConnection("Data Source=:memory:");native.Open();
        const string setup="CREATE TABLE t(a);INSERT INTO t VALUES(1);"+
            "CREATE VIEW v AS SELECT a FROM t;CREATE TEMP VIEW tv AS SELECT a FROM t";
        db.Execute(setup);Execute(native,setup);
        db.Configure(DatabaseSetting.Views,false);
        Assert.That(SQLitePCL.raw.sqlite3_db_config(native.Handle!,1015,0,out _),Is.Zero);
        Assert.That(db.Prepare("SELECT * FROM v").Code,Is.EqualTo(ResultCode.Error));
        Assert.That(db.LastError?.Message,Is.EqualTo("access to view \"v\" prohibited"));
        Assert.That(SQLitePCL.raw.sqlite3_prepare_v2(native.Handle!,"SELECT * FROM v",out var bad),Is.EqualTo(1));
        bad?.Dispose();
        Assert.That(SQLitePCL.raw.sqlite3_errmsg(native.Handle!).utf8_to_string(),Is.EqualTo("access to view \"v\" prohibited"));
        using(var temporary=db.Prepare("SELECT * FROM tv").Statement!)Compare.Rows(Query(native,"SELECT * FROM tv"),Read(temporary),"ordered");
        db.Configure(DatabaseSetting.Views,true);
        Assert.That(SQLitePCL.raw.sqlite3_db_config(native.Handle!,1015,1,out _),Is.Zero);
        using var enabled=db.Prepare("SELECT * FROM v").Statement!;
        Compare.Rows(Query(native,"SELECT * FROM v"),Read(enabled),"ordered");
    }

    [TestCase("DROP VIEW t","use DROP TABLE to delete table t")]
    [TestCase("DROP VIEW IF EXISTS t","use DROP TABLE to delete table t")]
    [TestCase("DROP TABLE v","use DROP VIEW to delete view v")]
    [TestCase("DROP TABLE IF EXISTS v","use DROP VIEW to delete view v")]
    [TestCase("DROP VIEW main.missing","no such view: main.missing")]
    [TestCase("CREATE INDEX idx ON v(missing)","views may not be indexed")]
    [TestCase("CREATE VIEW bad(x,y DESC) AS SELECT a,a FROM t","syntax error after column name \"y\"")]
    public void SchemaObjectDiagnosticsAreReportedAtPreparation(string sql,string expected)
    {
        using var db=Database.Open(":memory:");
        using var native=new NativeConnection("Data Source=:memory:");native.Open();
        const string setup="CREATE TABLE t(a);INSERT INTO t VALUES(1);CREATE VIEW v AS SELECT a FROM t";
        db.Execute(setup);Execute(native,setup);
        int code=SQLitePCL.raw.sqlite3_prepare_v2(native.Handle!,sql,out var nativeStatement);
        using(nativeStatement)
        {
            Assert.That(code,Is.EqualTo(1));
            Assert.That(SQLitePCL.raw.sqlite3_errmsg(native.Handle!).utf8_to_string(),Is.EqualTo(expected));
        }
        var result=db.Prepare(sql);using var statement=result.Statement;
        Assert.That(result.Code,Is.EqualTo(ResultCode.Error));Assert.That(db.LastError?.Message,Is.EqualTo(expected));
        using var rows=db.Prepare("SELECT * FROM v").Statement!;
        Compare.Rows(Query(native,"SELECT * FROM v"),Read(rows),"ordered");
    }

    [Test]
    public void ViewNestingHonorsTheExpressionLimitAndRecoversAfterFailure()
    {
        using var db=Database.Open(":memory:");
        using var native=new NativeConnection("Data Source=:memory:");native.Open();
        const string setup="CREATE TABLE t(a);INSERT INTO t VALUES(0)";
        db.Execute(setup);Execute(native,setup);
        for(int i=1;i<=7;i++)
        {
            string create=$"CREATE VIEW v{i} AS SELECT a+1 a FROM "+(i==1?"t":"v"+(i-1));
            db.Execute(create);Execute(native,create);
        }
        foreach(int limit in new[]{7,6,8,7,8})
        {
            db.Limits.Set(LimitCategory.ExpressionDepth,limit);
            SQLitePCL.raw.sqlite3_limit(native.Handle!,3,limit);
            int nativeCode=SQLitePCL.raw.sqlite3_prepare_v2(native.Handle!,"SELECT * FROM v7",out var nativeStatement);
            using(nativeStatement)
            {
                var result=db.Prepare("SELECT * FROM v7");using var statement=result.Statement;
                Assert.That((int)result.Code,Is.EqualTo(nativeCode),$"limit={limit}: {db.LastError?.Message}");
                if(nativeCode==0)Compare.Rows(Query(native,"SELECT * FROM v7"),Read(statement!),"ordered");
                else Assert.That(db.LastError?.Message,Is.EqualTo("VIEWs and/or subqueries nested too deep"));
            }
        }
    }
}
