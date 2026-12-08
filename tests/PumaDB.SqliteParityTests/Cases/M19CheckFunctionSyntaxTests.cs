extern alias Native;

using NativeConnection = Native::Microsoft.Data.Sqlite.SqliteConnection;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.SqliteParity;
using PumaDB.Values;
using static PumaDB.SqliteParityTests.M19PlanAssertions;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19CheckFunctionSyntaxTests
{
    [TestCase("myzero(*)")]
    [TestCase("myzero()")]
    [TestCase("random(*) IS NOT NULL")]
    [TestCase("a REGEXP 'ok'")]
    public void SchemaFunctionSyntaxUsesTheNativeArgumentContract(string check)
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeConnection("Data Source=:memory:"); native.Open();
        using var zero = db.RegisterScalar("myzero", 0, (context, args) =>
        {
            Assert.That(args.Length, Is.Zero);
            context.SetResult(SqlValue.FromInteger(1));
        });
        using var regexp = db.RegisterScalar("regexp", 2, (context, args) => context.SetResult(SqlValue.FromInteger(1)));
        native.CreateFunction("myzero", () => 1L);
        native.CreateFunction("regexp", (string pattern, string value) => 1L);
        string create = "CREATE TABLE t(a CHECK(" + check + "))";
        Execute(native, create); db.Execute(create);
        const string insert = "INSERT INTO t VALUES('ok')";
        Execute(native, insert); db.Execute(insert);
        Compare.Rows(Query(native, "SELECT a FROM t"), db.Query("SELECT a FROM t").Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered");
    }

    [TestCase("myfunc(a)")]
    [TestCase("0 AND myfunc(a)")]
    [TestCase("myfunc(a) AND 0")]
    [TestCase("1 OR myfunc(a)")]
    [TestCase("myfunc(a) OR 1")]
    [TestCase("CASE WHEN 0 THEN myfunc(a) ELSE 1 END")]
    [TestCase("iif(0,myfunc(a),1)")]
    [TestCase("myfunc(a) IN ()")]
    [TestCase("myfunc(a) NOT IN ()")]
    [TestCase("a REGEXP 'ok'")]
    public void UnavailableCheckFunctionsFollowNativeCodeGeneration(string check)
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeConnection("Data Source=:memory:"); native.Open();
        var function = db.RegisterScalar("myfunc", 1, (context, args) => context.SetResult(SqlValue.FromInteger(1)));
        var regexp = db.RegisterScalar("regexp", 2, (context, args) => context.SetResult(SqlValue.FromInteger(1)));
        native.CreateFunction("myfunc", (string value) => 1L);
        native.CreateFunction("regexp", (string pattern, string value) => 1L);
        string create = "CREATE TABLE t(a CHECK(" + check + "))";
        Execute(native, create); db.Execute(create);
        function.Dispose(); regexp.Dispose();
        native.CreateFunction<string, long>("myfunc", null);
        native.CreateFunction<string, string, long>("regexp", null);
        const string sql = "INSERT INTO t VALUES('ok')";
        int code = SQLitePCL.raw.sqlite3_prepare_v2(native.Handle!, sql, out var ns);
        using (ns)
        {
            var prepared = db.Prepare(sql);
            using var statement = prepared.Statement;
            Assert.That(prepared.Code, Is.EqualTo((ResultCode)code), check);
            if (code == 0)
            {
                int expected = SQLitePCL.raw.sqlite3_step(ns);
                Assert.That((int)statement!.Step() & 255, Is.EqualTo(expected));
            }
            if (SQLitePCL.raw.sqlite3_errcode(native.Handle!) != 0 && SQLitePCL.raw.sqlite3_errcode(native.Handle!) != 101)
                Assert.That(db.LastError?.Message, Is.EqualTo(SQLitePCL.raw.sqlite3_errmsg(native.Handle!).utf8_to_string()));
        }
        foreach (string query in new[] { "SELECT a FROM t", "SELECT changes(),total_changes(),last_insert_rowid()" })
            Compare.Rows(Query(native, query), db.Query(query).Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered");
    }
}
