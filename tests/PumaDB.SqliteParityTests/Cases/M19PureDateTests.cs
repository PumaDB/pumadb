extern alias Native;

using PumaDB.Api;
using PumaDB.Core;
using PumaDB.SqliteParity;
using PumaDB.Storage;
using static PumaDB.SqliteParityTests.M19PlanAssertions;
using static PumaDB.SqliteParityTests.M19UnusedJoinTests;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19PureDateTests
{
    private static IEnumerable<TestCaseData> Cases()
    {
        (string Function, string Expression)[] functions =
        [
            ("date", "date(v)"), ("time", "time(v)"), ("datetime", "datetime(v)"),
            ("julianday", "julianday(v)"), ("unixepoch", "unixepoch(v)"),
            ("strftime", "strftime('%s',v)"), ("timediff", "timediff(v,'2000-01-01')"),
            ("timediff", "timediff('2000-01-01',v)"), ("date", "date()"),
            ("datetime", "datetime('2000-01-01','localtime')"),
            ("time", "time('2000-01-01','utc')"), ("unixepoch", "unixepoch('subsec')")
        ];
        foreach (var mode in new[] { Durability.Normal, Durability.Full })
        foreach (string context in new[] { "index", "partial", "check", "virtual", "stored" })
        foreach (var item in functions)
            yield return new TestCaseData(item.Function, item.Expression, context, mode)
                .SetName($"M19PureDate[{item.Expression}:{context}:{mode}]");
    }

    [TestCaseSource(nameof(Cases))]
    public void RuntimeDateErrorsRetainFunctionContextPhaseAndRollback(string function, string expression, string context, Durability mode)
    {
        WithDatabases(mode, (db, native) =>
        {
            string guarded = "CASE WHEN v='keep' THEN NULL ELSE " + expression + " END";
            string schema = context switch
            {
                "index" => "CREATE TABLE t(v);CREATE INDEX ix ON t(" + guarded + ")",
                "partial" => "CREATE TABLE t(v);CREATE INDEX ix ON t(v) WHERE (" + guarded + ") IS NOT NULL",
                "check" => "CREATE TABLE t(v CHECK((" + guarded + ") IS NULL))",
                _ => "CREATE TABLE t(v,g GENERATED ALWAYS AS(" + guarded + ") " + context + ")"
            };
            Both(schema + ";INSERT INTO t(v) VALUES('keep');SAVEPOINT s");
            const string insert = "INSERT INTO t(v) VALUES('now')";
            int prepared = SQLitePCL.raw.sqlite3_prepare_v2(native.Handle!, insert, out var original);
            using (original)
            {
                var result = db.Prepare(insert);
                using var statement = result.Statement;
                Assert.That(prepared, Is.Zero);
                Assert.That(result.Code, Is.EqualTo(ResultCode.Ok));
                Assert.That(SQLitePCL.raw.sqlite3_step(original), Is.EqualTo(1));
                Assert.That(statement!.Step(), Is.EqualTo(ResultCode.Error));
                string location = context switch { "check" => "a CHECK constraint", "virtual" or "stored" => "a generated column", _ => "an index" };
                string error = $"non-deterministic use of {function}() in {location}";
                Assert.That(SQLitePCL.raw.sqlite3_errmsg(native.Handle!).utf8_to_string(), Is.EqualTo(error));
                Assert.That(db.LastError?.Message, Is.EqualTo(error));
                Assert.That(SQLitePCL.raw.sqlite3_reset(original), Is.EqualTo(1));
                Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Error));
            }
            Check("SELECT rowid,* FROM t ORDER BY rowid");
            Check("SELECT changes(),total_changes(),last_insert_rowid()");
            Both("ROLLBACK TO s;RELEASE s;INSERT INTO t(v) VALUES('keep')");
            Check("SELECT rowid,* FROM t ORDER BY rowid");
            Check("SELECT changes(),total_changes(),last_insert_rowid()");
            // The failed pure expression must not leak its restriction into
            // ordinary date evaluation on the same connection.
            Check("SELECT typeof(date('now')),typeof(timediff('now','2000-01-01'))");
            Check("PRAGMA integrity_check");
            void Both(string sql) { Execute(native, sql); db.Execute(sql); }
            void Check(string sql) => Compare.Rows(Query(native, sql), db.Query(sql).Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered");
        });
    }

    [TestCase(Durability.Normal)]
    [TestCase(Durability.Full)]
    public void OriginalPopulatedIndexCreationFailsAtExecutionWithoutChangingSchema(Durability mode)
    {
        WithDatabases(mode, (db, native) =>
        {
            const string setup = "CREATE TABLE t2(a,b,c);INSERT INTO t2 VALUES(1,2,3)";
            Execute(native, setup); db.Execute(setup);
            const string sql = "CREATE INDEX t2x1 ON t2(julianday('now',a))";
            Assert.That(SQLitePCL.raw.sqlite3_prepare_v2(native.Handle!, sql, out var original), Is.Zero);
            using (original)
            using (var statement = db.Prepare(sql).Statement!)
            {
                Assert.That(SQLitePCL.raw.sqlite3_step(original), Is.EqualTo(1));
                Assert.That(statement.Step(), Is.EqualTo(ResultCode.Error));
                const string error = "non-deterministic use of julianday() in an index";
                Assert.That(SQLitePCL.raw.sqlite3_errmsg(native.Handle!).utf8_to_string(), Is.EqualTo(error));
                Assert.That(db.LastError?.Message, Is.EqualTo(error));
            }
            foreach (string query in new[] { "SELECT type,name,tbl_name,sql FROM sqlite_schema ORDER BY name", "SELECT * FROM t2", "PRAGMA integrity_check" })
                Compare.Rows(Query(native, query), db.Query(query).Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered");
        });
    }
}
