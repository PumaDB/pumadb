using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Tests.Native;
using PumaDB.Values;

namespace PumaDB.Tests;

[TestFixture]
public sealed class M19LimitBoundaryTests
{
    [TestCase(false)]
    [TestCase(true)]
    public void QueryRejectsOversizedBindingsBeforeExecuting(bool blob)
    {
        var directory = Directory.CreateTempSubdirectory("puma-bind-");
        try
        {
            string path = Path.Combine(directory.FullName, "bindings.db");
            using (var db = Database.Open(path))
            {
                db.Execute("CREATE TABLE bindings(id INTEGER PRIMARY KEY, value)");
                db.Limits.Set(LimitCategory.Length, 64);
                SqlValue oversized = blob ? SqlValue.FromBlob(new byte[65]) : SqlValue.FromText(new string('x', 65));
                var id = SqlValue.FromInteger(1);
                var select = Assert.Throws<EngineException>(() => db.Query("SELECT ?1, ?2", id, oversized));
                Assert.That(select!.Code, Is.EqualTo(ResultCode.TooBig));
                const string insert = "INSERT INTO bindings VALUES(?1, ?2) RETURNING value";
                var write = Assert.Throws<EngineException>(() => db.Query(insert, id, oversized));
                Assert.That(write!.Code, Is.EqualTo(ResultCode.TooBig));
                Assert.That(db.Query(insert, SqlValue.FromInteger(2), SqlValue.FromText("ok"))[0][0].GetText(), Is.EqualTo("ok"));
                Assert.That(db.Query(insert, SqlValue.FromInteger(3), SqlValue.Null)[0][0].Type, Is.EqualTo(StorageClass.Null));
            }
            using var reopened = Database.Open(path);
            var rows = reopened.Query("SELECT id, value FROM bindings ORDER BY id");
            Assert.That(rows.Select(row => row[0].Integer), Is.EqualTo(new long[] { 2, 3 }));
            Assert.That(rows[0][1].GetText(), Is.EqualTo("ok"));
            Assert.That(rows[1][1].Type, Is.EqualTo(StorageClass.Null));
        }
        finally { directory.Delete(true); }
    }

    [TestCase("SELECT a FROM t GROUP BY {0}")]
    [TestCase("SELECT a FROM t ORDER BY {0}")]
    [TestCase("SELECT a FROM t UNION SELECT a FROM t ORDER BY {0}")]
    public void GroupAndOrderListsEnforceTheConnectionColumnLimit(string template)
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeDatabase();
        const string setup = "CREATE TABLE t(a);INSERT INTO t VALUES(2),(1)";
        db.Execute(setup);
        native.Execute(setup);
        db.Limits.Set(LimitCategory.Column, 4);
        native.Limit((int)LimitCategory.Column, 4);
        foreach (int count in new[] { 4, 5 })
        {
            string sql = string.Format(template, string.Join(',', Enumerable.Repeat("a", count)));
            AssertPrepare(db, native, sql);
        }
    }

    [TestCase(false)]
    [TestCase(true)]
    public void RepeatedUpdateAssignmentsCountBeforeDuplicateElimination(bool upsert)
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeDatabase();
        const string setup = "CREATE TABLE t(a PRIMARY KEY,b);INSERT INTO t VALUES(1,0)";
        db.Execute(setup);
        native.Execute(setup);
        db.Limits.Set(LimitCategory.Column, 4);
        native.Limit((int)LimitCategory.Column, 4);
        foreach (int count in new[] { 4, 5 })
        {
            string prefix = upsert ? "INSERT INTO t VALUES(1,0) ON CONFLICT DO UPDATE SET " : "UPDATE t SET ";
            string sql = prefix + string.Join(',', Enumerable.Range(1, count).Select(i => "b=" + i));
            AssertPrepare(db, native, sql);
            if (count == 4)
            {
                db.Execute(sql);
                native.Execute(sql);
            }
        }
        BuiltinFunctionTests.AssertRows(native.Query("SELECT * FROM t").Rows, db.Query("SELECT * FROM t"));
    }

    [Test]
    public void ExpandedStarsAndViewsRejectOversizedResultsBeforeExecution()
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeDatabase();
        const string setup = "CREATE TABLE t(a,b,c,d);CREATE VIEW v AS SELECT *,a AS extra FROM t";
        db.Execute(setup);
        native.Execute(setup);
        db.Limits.Set(LimitCategory.Column, 4);
        native.Limit((int)LimitCategory.Column, 4);
        foreach (string sql in new[] { "SELECT * FROM t", "SELECT *,a FROM t", "SELECT * FROM v",
            "SELECT * FROM (SELECT *,* FROM (SELECT *,* FROM t))" }) AssertPrepare(db, native, sql);
    }

    [TestCase("+")]
    [TestCase("AND")]
    public void ExpressionHeightIncludesItsLeaf(string operation)
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeDatabase();
        db.Limits.Set(LimitCategory.ExpressionDepth, 4);
        native.Limit((int)LimitCategory.ExpressionDepth, 4);
        foreach (int count in new[] { 4, 5 })
            AssertPrepare(db, native, "SELECT " + string.Join(" " + operation + " ", Enumerable.Repeat("1", count)));
    }

    [TestCase(998)]
    [TestCase(999)]
    [TestCase(1000)]
    public void CollationDepthBoundaryWorksOnAOneMiBThreadStack(int count)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                using var db = Database.Open(":memory:");
                using var native = new NativeDatabase();
                string sql = "SELECT ('abc'='ABC'" + string.Concat(Enumerable.Repeat(" COLLATE nocase", count)) + ")";
                AssertPrepare(db, native, sql);
                if (count == 998)
                    BuiltinFunctionTests.AssertRows(native.Query(sql).Rows, db.Query(sql));
                Assert.That(db.Query("SELECT 7")[0][0].Integer, Is.EqualTo(7));
            }
            catch (Exception exception) { failure = exception; }
        }, 1024 * 1024);
        thread.Start();
        Assert.That(thread.Join(TimeSpan.FromSeconds(30)), Is.True);
        if (failure is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
    }

    [TestCase(63)]
    [TestCase(64)]
    public void StrftimeReservesItsTerminatingByteInTheOutputLimit(int length)
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeDatabase();
        db.Limits.Set(LimitCategory.Length, 64);
        native.Limit((int)LimitCategory.Length, 64);
        const string sql = "SELECT length(strftime(?1,'2000-01-01')) AS n";
        string format = new('x', length);
        var expected = native.Query(sql, NativeValue.From(format));
        using var statement = db.Prepare(sql).Statement!;
        Assert.That(statement.BindText(1, format), Is.EqualTo(ResultCode.Ok));
        Assert.That(statement.Step(), Is.EqualTo(expected.ResultCode == 0 ? ResultCode.Row : (ResultCode)expected.ResultCode));
        if (expected.ResultCode == 0) Assert.That(statement.GetInt64(0), Is.EqualTo(length));
    }

    [Test]
    public void SchemaRowsRespectTheRecordLengthLimitAndRollBackCleanly()
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeDatabase();
        db.Limits.Set(LimitCategory.Length, 1000);
        native.Limit((int)LimitCategory.Length, 1000);
        string sql = "CREATE TABLE " + new string('x', 1000) + "(a PRIMARY KEY)";
        Assert.That(native.Query(sql).ResultCode, Is.EqualTo((int)ResultCode.TooBig));
        Assert.That(db.TryExecute(sql), Is.EqualTo(ResultCode.TooBig));
        Assert.That(db.Query("SELECT * FROM sqlite_schema"), Is.Empty);
        db.Execute("CREATE TABLE retained(a);INSERT INTO retained VALUES(1)");
        Assert.That(db.Query("PRAGMA integrity_check")[0][0].GetText(), Is.EqualTo("ok"));
    }

    [Test]
    public void SqlLengthPrepareFailureRetainsTheNativeDiagnostic()
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeDatabase();
        db.Limits.Set(LimitCategory.SqlLength, 50);
        native.Limit((int)LimitCategory.SqlLength, 50);
        AssertPrepare(db, native, "SELECT 1 /*" + new string('x', 50) + "*/", bounded: true);
    }

    private static void AssertPrepare(Database db, NativeDatabase native, string sql, bool bounded = false)
    {
        var expected = native.InspectPrepare(System.Text.Encoding.UTF8.GetBytes(sql), bounded);
        var actual = db.Prepare(sql);
        using var statement = actual.Statement;
        Assert.That(actual.Code, Is.EqualTo((ResultCode)expected.Code), sql);
        Assert.That(db.LastError?.Message, Is.EqualTo(expected.Error), sql);
    }
}
