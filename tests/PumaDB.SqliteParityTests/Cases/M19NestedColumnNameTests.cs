extern alias Native;

using NativeConnection = Native::Microsoft.Data.Sqlite.SqliteConnection;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.SqliteParity;
using static PumaDB.SqliteParityTests.M19PlanAssertions;
using static PumaDB.SqliteParityTests.M19CteMaterializationPlanTests;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19NestedColumnNameTests
{
    [TestCase("SELECT * FROM t1,t1")]
    [TestCase("SELECT t1.* FROM t1,t1")]
    [TestCase("SELECT * FROM t1 AS q,t1 AS q")]
    [TestCase("SELECT a FROM t1,t1")]
    [TestCase("SELECT t1.a FROM t1,t1")]
    [TestCase("SELECT * FROM t1 JOIN ((t2 JOIN (t1 JOIN t3)) t7)")]
    public void GeneratedStarNamesRetainNativeSchemaQualifiedAmbiguity(string sql)
    {
        using var db=Database.Open(":memory:");
        using var native=new NativeConnection("Data Source=:memory:");native.Open();
        const string setup="CREATE TABLE t1(a);CREATE TABLE t2(a);CREATE TABLE t3(a)";
        db.Execute(setup);Execute(native,setup);
        int code=SQLitePCL.raw.sqlite3_prepare_v2(native.Handle!,sql,out var rejected);
        using(rejected)
        {
            Assert.That(code,Is.EqualTo(1));
            Assert.That(db.Prepare(sql).Code,Is.EqualTo(ResultCode.Error));
            Assert.That(db.LastError?.Message,Is.EqualTo(SQLitePCL.raw.sqlite3_errmsg(native.Handle!).utf8_to_string()));
        }
    }

    [TestCase("SELECT * FROM(t1,t2)", "a b a b")]
    [TestCase("SELECT * FROM(t1,t2),t3", "a b a b a b")]
    [TestCase("SELECT * FROM t1,(t2,t3)", "a b a b a:1 b:1")]
    [TestCase("SELECT * FROM(t1,(t2,t3))", "a b a b a:1 b:1")]
    [TestCase("SELECT * FROM((t1,t2),t3)", "a b a b a b")]
    [TestCase("SELECT * FROM t1 JOIN(t2 JOIN(t3 JOIN t4))", "a b a b a:1 b:1 a:2 b:2")]
    [TestCase("SELECT t3.* FROM t1 JOIN(t2 JOIN(t3 JOIN t4))", "a:1 b:1")]
    [TestCase("SELECT t4.* FROM t1 JOIN(t2 JOIN(t3 JOIN t4))", "a:2 b:2")]
    [TestCase("SELECT t4.a FROM t1 JOIN(t2 JOIN(t3 JOIN t4))", "a:2")]
    [TestCase("SELECT t2.* FROM(t1,t2)", "a b")]
    [TestCase("SELECT * FROM(t1 LEFT JOIN t2 ON 0)", "a b a b")]
    [TestCase("SELECT * FROM t1 LEFT JOIN(t2 JOIN t3)ON 0", "a b a b a:1 b:1")]
    public void NestedOriginsKeepTheirNamesAndUniqueExportedLabels(string sql, string labels)
        => Check(sql, labels, "INSERT INTO t1 VALUES(1,2);INSERT INTO t2 VALUES(3,4);INSERT INTO t3 VALUES(5,6);INSERT INTO t4 VALUES(7,8)");

    [TestCase("SELECT * FROM t1 JOIN(t2 JOIN t3 USING(a))", "a b a b b:1")]
    [TestCase("SELECT t2.*,t3.* FROM t1 JOIN(t2 JOIN t3 USING(a))", "a:1 b a:2 b:1")]
    [TestCase("SELECT t2.a,t3.a FROM t1 JOIN(t2 JOIN t3 USING(a))", "a:1 a:2")]
    [TestCase("SELECT q.a FROM t1 JOIN(t2 JOIN t3 USING(a))q", "a")]
    [TestCase("SELECT * FROM(t1 LEFT JOIN t2 USING(a)) JOIN(t3 LEFT JOIN t4 USING(a))ON 1", "a b b a b b:1")]
    [TestCase("SELECT t1.*,t2.*,t3.*,t4.* FROM(t1 LEFT JOIN t2 USING(a)) JOIN(t3 LEFT JOIN t4 USING(a))ON 1", "a b a b a:1 b a:2 b:1")]
    [TestCase("SELECT * FROM t1 JOIN(t2 JOIN(t3 JOIN t4 USING(a))USING(a))", "a b a b b:1 b:2")]
    [TestCase("SELECT t2.a,t3.a,t4.a FROM t1 JOIN(t2 JOIN(t3 JOIN t4 USING(a))USING(a))", "a:1 a:3 a:4")]
    [TestCase("SELECT * FROM t1 JOIN(t2 JOIN t3 USING(b,a))", "a b b a")]
    [TestCase("SELECT t2.*,t3.* FROM t1 JOIN(t2 JOIN t3 USING(b,a))", "a:1 b:1 a:2 b:2")]
    [TestCase("SELECT t2.a,t3.a FROM t1 LEFT JOIN(t2 LEFT JOIN t3 USING(a))ON 0", "a:1 a:2")]
    public void UsingValuesKeepSeparateMergedAndQualifiedLabels(string sql, string labels)
        => Check(sql, labels, "INSERT INTO t1 VALUES(1,2);INSERT INTO t2 VALUES(1,2);INSERT INTO t3 VALUES(1,2);INSERT INTO t4 VALUES(1,2)");

    [Test]
    public void NestedAliasResolvesAColumnButIsNotAnOriginStar()
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeConnection("Data Source=:memory:"); native.Open();
        const string setup = "CREATE TABLE t1(a);CREATE TABLE t2(a);CREATE TABLE t3(a)";
        const string sql = "SELECT q.* FROM t1 JOIN(t2 JOIN t3 USING(a))q";
        db.Execute(setup); Execute(native, setup);
        var error = Assert.Throws<Native::Microsoft.Data.Sqlite.SqliteException>(() => Query(native, sql));
        Assert.That(error!.Message, Does.Contain("no such table: q"));
        Assert.That(db.Prepare(sql).Code, Is.EqualTo(ResultCode.Error));
        Assert.That(db.LastError!.Value.Message, Is.EqualTo("no such table: q"));
    }

    private static void Check(string sql, string labels, string inserts)
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeConnection("Data Source=:memory:"); native.Open();
        string setup = "CREATE TABLE t1(a,b);CREATE TABLE t2(a,b);CREATE TABLE t3(a,b);CREATE TABLE t4(a,b);" + inserts;
        db.Execute(setup); Execute(native, setup);
        using var command = native.CreateCommand(); command.CommandText = sql;
        using var reader = command.ExecuteReader();
        Assert.That(Enumerable.Range(0, reader.FieldCount).Select(reader.GetName), Is.EqualTo(labels.Split(' ')));
        reader.Close();
        using var statement = db.Prepare(sql).Statement!;
        Assert.That(Enumerable.Range(0, statement.ColumnCount).Select(statement.GetColumnName), Is.EqualTo(labels.Split(' ')));
        Compare.Rows(Query(native, sql), Read(statement), "ordered");
    }
}
