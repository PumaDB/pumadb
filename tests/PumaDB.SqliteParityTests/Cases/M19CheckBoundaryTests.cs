extern alias Native;

using NativeConnection = Native::Microsoft.Data.Sqlite.SqliteConnection;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.SqliteParity;
using PumaDB.Values;
using static PumaDB.SqliteParityTests.M19PlanAssertions;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19CheckBoundaryTests
{
    [Test]
    public void RepreparedCheckUsesCurrentFunctionRegistration()
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeConnection("Data Source=:memory:"); native.Open();
        var registration = db.RegisterScalar("myfunc", 1, (context, args) => context.SetResult(SqlValue.FromInteger(1)));
        native.CreateFunction("myfunc", (long value) => 1L);
        const string create = "CREATE TABLE t(a CHECK(myfunc(a)))";
        Execute(native, create); db.Execute(create);
        const string insert = "INSERT INTO t VALUES(7)";
        Assert.That(SQLitePCL.raw.sqlite3_prepare_v2(native.Handle!, insert, out var ns), Is.Zero);
        using (ns)
        using (var statement = db.Prepare(insert).Statement!)
        {
            registration.Dispose(); native.CreateFunction<long, long>("myfunc", null);
            Assert.That(SQLitePCL.raw.sqlite3_step(ns), Is.EqualTo(1));
            Assert.That(statement.Step(), Is.EqualTo(ResultCode.Error));
            Assert.That(db.LastError?.Message, Is.EqualTo("unknown function: myfunc()"));
            Assert.That(SQLitePCL.raw.sqlite3_errmsg(native.Handle!).utf8_to_string(), Is.EqualTo("unknown function: myfunc()"));
            Assert.That(statement.Reset(), Is.EqualTo((ResultCode)SQLitePCL.raw.sqlite3_reset(ns)));
            using var replacement = db.RegisterScalar("myfunc", 1, (context, args) => context.SetResult(SqlValue.FromInteger(0)));
            native.CreateFunction("myfunc", (long value) => 0L);
            Assert.That(SQLitePCL.raw.sqlite3_step(ns), Is.EqualTo(19));
            Assert.That(statement.Step(), Is.EqualTo(ResultCode.ConstraintCheck));
            Assert.That(db.Query("SELECT count(*) FROM t")[0][0].Integer, Is.Zero);
            Assert.That(Query(native, "SELECT count(*) FROM t")[0][0].ToValue(), Is.EqualTo(0L));
        }
    }

    [Test]
    public void StoredCheckFunctionsAreBoundBeforeMutation(
        [Values("INSERT INTO t VALUES(2,3)", "INSERT INTO t SELECT 2,3 WHERE 0", "UPDATE t SET a=2 WHERE 0",
            "UPDATE t SET b=2", "DELETE FROM t")] string sql,
        [Values(false, true)] bool ignoreChecks)
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeConnection("Data Source=:memory:"); native.Open();
        var registration = db.RegisterScalar("myfunc", 1, (context, args) => context.SetResult(SqlValue.FromInteger(args[0].Integer < 10 ? 1 : 0)));
        native.CreateFunction("myfunc", (long value) => value < 10);
        Both("CREATE TABLE t(a CHECK(myfunc(a)),b);INSERT INTO t VALUES(9,1)");
        registration.Dispose(); native.CreateFunction<long, bool>("myfunc", null);
        if (ignoreChecks) Both("PRAGMA ignore_check_constraints=ON");
        int code = SQLitePCL.raw.sqlite3_prepare_v2(native.Handle!, sql, out var ns);
        var managed = db.Prepare(sql);
        try
        {
            Assert.That(managed.Code, Is.EqualTo((ResultCode)code), sql);
            if (code != 0)
            {
                Assert.That(SQLitePCL.raw.sqlite3_errmsg(native.Handle!).utf8_to_string(), Is.EqualTo("unknown function: myfunc()"));
                Assert.That(db.LastError?.Message, Is.EqualTo("unknown function: myfunc()"));
            }
            else
            {
                Assert.That(SQLitePCL.raw.sqlite3_step(ns), Is.EqualTo(101));
                Assert.That(managed.Statement!.Step(), Is.EqualTo(ResultCode.Done));
            }
        }
        finally { ns?.Dispose(); managed.Statement?.Dispose(); }
        foreach (string query in new[] { "SELECT a,b FROM t ORDER BY rowid", "SELECT changes(),total_changes(),last_insert_rowid()" })
            Compare.Rows(Query(native, query), db.Query(query).Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered");
        void Both(string command) { Execute(native, command); db.Execute(command); }
    }

    [Test]
    public void CheckAndPartialIndexIgnoreOnlyTheDatabaseQualifier(
        [Values("main", "xyzzy")] string qualifier,
        [Values(false, true)] bool partialIndex)
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeConnection("Data Source=:memory:"); native.Open();
        string setup = partialIndex ? $"CREATE TABLE t(a);CREATE INDEX i ON t(a) WHERE {qualifier}.t.a>0"
            : $"CREATE TABLE t(a CHECK({qualifier}.t.a>0))";
        Both(setup); Both("INSERT INTO t VALUES(1),(2),(NULL)");
        if (!partialIndex)
        {
            Assert.Throws<Native::Microsoft.Data.Sqlite.SqliteException>(() => Execute(native, "INSERT INTO t VALUES(-1)"));
            var error = Assert.Throws<EngineException>(() => db.Execute("INSERT INTO t VALUES(-1)"));
            Assert.That(error!.Code, Is.EqualTo(ResultCode.ConstraintCheck));
            Assert.That(error.Message, Is.EqualTo(SQLitePCL.raw.sqlite3_errmsg(native.Handle!).utf8_to_string()));
        }
        else Both("UPDATE t SET a=-1 WHERE a=1");
        foreach (string sql in new[] { "SELECT a FROM t WHERE a>0 ORDER BY a", "PRAGMA integrity_check" })
            Compare.Rows(Query(native, sql), db.Query(sql).Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered");
        string bad = partialIndex ? "CREATE INDEX bad ON t(a) WHERE xyzzy.other.a>0" : "CREATE TABLE bad(a CHECK(xyzzy.other.a>0))";
        Assert.Throws<Native::Microsoft.Data.Sqlite.SqliteException>(() => Execute(native, bad));
        var actual = Assert.Throws<EngineException>(() => db.Execute(bad));
        Assert.That(actual!.Message, Is.EqualTo(SQLitePCL.raw.sqlite3_errmsg(native.Handle!).utf8_to_string()));
        void Both(string command) { Execute(native, command); db.Execute(command); }
    }
}
