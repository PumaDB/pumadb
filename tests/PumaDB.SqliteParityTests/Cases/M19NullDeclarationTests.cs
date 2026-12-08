extern alias Native;

using PumaDB.Api;
using PumaDB.Core;
using PumaDB.SqliteParity;
using PumaDB.Storage;
using SQLitePCL;
using static PumaDB.SqliteParityTests.M19PlanAssertions;
using static PumaDB.SqliteParityTests.M19CteMaterializationPlanTests;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19NullDeclarationTests
{
    [Test]
    public void InvalidIndexNullOrderingFailsAtPreparationWithoutChangingSchema(
        [Values(Durability.Normal, Durability.Full)] Durability mode)
    {
        M19UnusedJoinTests.WithDatabases(mode, (db, native) =>
        {
            Both("CREATE TABLE t1(a,b,c,d,UNIQUE(b));INSERT INTO t1 VALUES(1,2,3,4)");
            var declarations = new List<(string Sql, string Nulls)>();
            foreach (string order in new[] { "ASC", "DESC" })
            foreach (string prefix in new[] { "a", "a, b" })
            foreach (string nulls in new[] { "LAST", "FIRST" })
                declarations.Add(($"CREATE INDEX i1 ON t1({prefix} {order} NULLS {nulls})", nulls));
            declarations.Add(("CREATE TABLE t2(a,b,PRIMARY KEY(a DESC,b NULLS FIRST))", "FIRST"));
            declarations.Add(("CREATE TABLE t2(a,b,UNIQUE(a DESC NULLS FIRST,b))", "FIRST"));
            declarations.Add(("INSERT INTO t1 VALUES(1,2,3,4) ON CONFLICT(b DESC NULLS LAST) DO UPDATE SET a=a+1", "LAST"));
            declarations.Add(("CREATE TRIGGER tr1 AFTER INSERT ON t1 BEGIN INSERT INTO t1 VALUES(1,2,3,4) ON CONFLICT(b DESC NULLS FIRST) DO UPDATE SET a=a+1;END", "FIRST"));
            declarations.Add(("CREATE TABLE t80(a,b INTEGER,PRIMARY KEY(b NULLS LAST)) WITHOUT ROWID", "LAST"));
            Both("SAVEPOINT s");
            foreach (var (sql, nulls) in declarations)
            {
                string error = "unsupported use of NULLS " + nulls;
                int expected = raw.sqlite3_prepare_v2(native.Handle!, sql, out var original);
                original?.Dispose();
                Assert.That(expected, Is.EqualTo(raw.SQLITE_ERROR), sql);
                Assert.That(raw.sqlite3_errmsg(native.Handle!).utf8_to_string(), Is.EqualTo(error));
                var prepared = db.Prepare(sql); using var statement = prepared.Statement;
                Assert.That(prepared.Code, Is.EqualTo(ResultCode.Error), sql);
                Assert.That(db.LastError?.Message, Is.EqualTo(error));
                Check("SELECT type,name,sql FROM sqlite_schema ORDER BY type,name");
                Check("SELECT changes(),total_changes(),last_insert_rowid()");
                Check("SELECT * FROM t1");
            }
            Both("ROLLBACK TO s;RELEASE s");

            // Trigger syntax is checked on CREATE, while missing functions and
            // referenced tables are deliberately resolved only when it fires.
            Both("CREATE TRIGGER deferred AFTER INSERT ON t1 BEGIN INSERT INTO missing VALUES(new.a) ON CONFLICT(a) DO NOTHING;SELECT absent_function(new.b);END");
            Both("CREATE TABLE first(nulls,last);INSERT INTO first VALUES(200,100),(400,300),(300,200)");
            Both("CREATE INDEX valid ON first(nulls,last)");
            Check("SELECT * FROM first ORDER BY nulls DESC NULLS FIRST");
            Check("SELECT type,name,sql FROM sqlite_schema ORDER BY type,name");
            Check("PRAGMA integrity_check");
            void Both(string sql) { Execute(native, sql); db.Execute(sql); }
            void Check(string sql) => Compare.Rows(Query(native, sql), db.Query(sql).Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered");
        });
    }

    [Test]
    public void TriggerDefersHexRangeErrorsUntilUse(
        [Values(Durability.Normal, Durability.Full)] Durability mode)
    {
        M19UnusedJoinTests.WithDatabases(mode, (db, native) =>
        {
            Execute(native, "CREATE TABLE t(x)"); db.Execute("CREATE TABLE t(x)");
            foreach (string literal in new[] { "0x2147483648e0e0099", "-0x8000000000000000", "0x123456789abcdef00" })
            {
                string create = $"CREATE TRIGGER tr AFTER INSERT ON t BEGIN SELECT {literal} AS y WHERE y;END";
                Execute(native, create); db.Execute(create);
                Assert.That(db.Query("SELECT name FROM sqlite_schema WHERE type='trigger'").Count, Is.EqualTo(1));
                string sql = "INSERT INTO t VALUES(1)";
                int expected = raw.sqlite3_prepare_v2(native.Handle!, sql, out var original);
                original?.Dispose();
                Assert.That(expected, Is.EqualTo(raw.SQLITE_ERROR));
                string error = raw.sqlite3_errmsg(native.Handle!).utf8_to_string();
                var prepared = db.Prepare(sql); using var statement = prepared.Statement;
                // PumaDB's established trigger contract binds the body at the
                // first Step, before any outer mutation or trigger side effect.
                Assert.That(prepared.Code, Is.EqualTo(ResultCode.Ok));
                Assert.That(statement!.Step(), Is.EqualTo(ResultCode.Error));
                Assert.That(db.LastError?.Message, Is.EqualTo(error));
                Compare.Rows(Query(native, "SELECT * FROM t"), db.Query("SELECT * FROM t").Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered");
                var direct = db.Prepare("SELECT " + literal); using var directStatement = direct.Statement;
                Assert.That(direct.Code, Is.EqualTo(ResultCode.Error));
                Execute(native, "DROP TRIGGER tr"); db.Execute("DROP TRIGGER tr");
            }
            // Invalid conflict-target syntax must still fail during CREATE.
            const string invalid = "CREATE TRIGGER bad AFTER INSERT ON t BEGIN INSERT INTO t VALUES(0x123456789abcdef00) ON CONFLICT(x NULLS LAST) DO NOTHING;END";
            Assert.Throws<Native::Microsoft.Data.Sqlite.SqliteException>(() => Execute(native, invalid));
            var rejected = db.Prepare(invalid); using var bad = rejected.Statement;
            Assert.That(rejected.Code, Is.EqualTo(ResultCode.Error));
            Assert.That(db.LastError?.Message, Is.EqualTo("unsupported use of NULLS LAST"));
        });
    }

}
