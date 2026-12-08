extern alias Native;

using System.Text.Json;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Storage;
using static PumaDB.SqliteParityTests.M19UnusedJoinTests;
using static PumaDB.SqliteParityTests.M19TclAdapterTests;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19ReopenedControlTests
{
    [TestCase(Durability.Normal), TestCase(Durability.Full)]
    public void ClearDeletePreservesRollbackBlobInvalidationAndRowSemantics(Durability mode)
    {
        WithDatabases(mode, (db, native) =>
        {
            const string setup = "CREATE TABLE t(id INTEGER PRIMARY KEY,b BLOB);CREATE INDEX ix ON t(b);" +
                "INSERT INTO t VALUES(1,x'0102'),(2,x'0304');SAVEPOINT s";
            db.Execute(setup); M19PlanAssertions.Execute(native, setup);
            using var blob = db.OpenBlob("t", "b", 1);
            db.Execute("DELETE FROM t"); M19PlanAssertions.Execute(native, "DELETE FROM t");
            Assert.That(db.Changes, Is.EqualTo(2));
            Assert.That(Assert.Throws<EngineException>(() => blob.ReadAll())!.Code, Is.EqualTo(ResultCode.Abort));
            blob.Dispose();
            db.Execute("ROLLBACK TO s;RELEASE s"); M19PlanAssertions.Execute(native, "ROLLBACK TO s;RELEASE s");
            foreach (string sql in new[] { "SELECT * FROM t ORDER BY id", "PRAGMA integrity_check" })
                PumaDB.SqliteParity.Compare.Rows(M19PlanAssertions.Query(native, sql),
                    db.Query(sql).Select(row => row.Select(M19PlanAssertions.CellValue).ToArray()).ToArray(), "ordered");
        });
        const string fixture = """
            db eval {PRAGMA foreign_keys=ON;
              CREATE TABLE parent(id INTEGER PRIMARY KEY);
              CREATE TABLE child(p REFERENCES parent ON DELETE CASCADE);
              CREATE TABLE audit(x);
              CREATE TRIGGER track AFTER DELETE ON parent BEGIN INSERT INTO audit VALUES(old.id);END;
              INSERT INTO parent VALUES(1),(2);INSERT INTO child VALUES(1),(2)}
            do_execsql_test row_semantics {DELETE FROM parent RETURNING id} {1 2}
            do_execsql_test effects {SELECT count(*) FROM child;SELECT x FROM audit ORDER BY x;SELECT changes()} {0 1 2 2}
            do_execsql_test integrity {PRAGMA integrity_check} ok
            finish_test
            """;
        var expected = Run(fixture, "native", durability: mode.ToString());
        Assert.That(Run(fixture, "puma", durability: mode.ToString()).Select(Observation), Is.EqualTo(expected.Select(Observation)));
    }

    [TestCase(Durability.Normal), TestCase(Durability.Full)]
    public void TempStoreRejectsOnlyAnExistingTemporaryDatabaseInTransaction(Durability mode)
    {
        const string fixture = """
            do_execsql_test unopened {BEGIN;PRAGMA temp_store=MEMORY;ROLLBACK} {}
            do_execsql_test open {CREATE TEMP TABLE t(x);INSERT INTO t VALUES(7);BEGIN} {}
            do_catchsql_test reject {PRAGMA temp_store=FILE} {1 {temporary storage cannot be changed from within a transaction}}
            do_execsql_test preserved {SELECT * FROM t;ROLLBACK;SELECT * FROM t} {7 7}
            finish_test
            """;
        var expected = Run(fixture, "native", durability: mode.ToString());
        Assert.That(Run(fixture, "puma", durability: mode.ToString()).Select(Observation), Is.EqualTo(expected.Select(Observation)));
    }

    [Test]
    public void MissingCollationIsRequiredByTheChosenFunctionArgument()
    {
        WithDatabases(Durability.Normal, (db, native) =>
        {
            using var registration = db.RegisterCollation("gone", (left, right) => left.SequenceCompareTo(right));
            native.CreateCollation("gone", StringComparer.Ordinal.Compare);
            const string setup = "CREATE TABLE t(a TEXT,b TEXT COLLATE gone);INSERT INTO t VALUES('A','a')";
            db.Execute(setup); M19PlanAssertions.Execute(native, setup);
            registration.Dispose(); native.CreateCollation("gone", null);
            foreach (string expression in new[] { "min('x',b)", "max('x',b)", "nullif('x',b)", "min(b)" })
            {
                string sql = "SELECT " + expression + " FROM t";
                using var statement = db.Prepare(sql).Statement;
                Assert.That(statement, Is.Null, sql + " must fail during preparation even on empty input.");
                Assert.Throws<Native::Microsoft.Data.Sqlite.SqliteException>(() => M19PlanAssertions.Query(native, sql));
            }
            foreach (string expression in new[] { "b", "min(a,b)", "max(a,b)", "nullif(a,b)", "nullif(a,b COLLATE NOCASE)" })
            {
                string sql = "SELECT " + expression + " FROM t";
                PumaDB.SqliteParity.Compare.Rows(M19PlanAssertions.Query(native, sql),
                    db.Query(sql).Select(row => row.Select(M19PlanAssertions.CellValue).ToArray()).ToArray(), "ordered");
            }
        });
    }

    [TestCase(Durability.Normal), TestCase(Durability.Full)]
    public void ApplicationComparatorsDoNotInheritBuiltinCollationRequirements(Durability mode)
    {
        WithDatabases(mode, (db, native) =>
        {
            using var collation = db.RegisterCollation("gone", (left, right) => left.SequenceCompareTo(right));
            native.CreateCollation("gone", StringComparer.Ordinal.Compare);
            const string setup = "CREATE TABLE t(x TEXT COLLATE gone);INSERT INTO t VALUES('value')";
            db.Execute(setup); M19PlanAssertions.Execute(native, setup);
            collation.Dispose(); native.CreateCollation("gone", null);
            foreach (string name in new[] { "min", "max", "nullif" })
            {
                string sql = $"SELECT {name}(x,'x') FROM t";
                // The built-in still needs the missing comparison callback.
                using var rejected = db.Prepare(sql).Statement;
                Assert.That(rejected, Is.Null, name);
                Assert.That(db.LastError?.Code, Is.EqualTo(ResultCode.ErrorMissingCollation));
                Assert.That(Assert.Throws<Native::Microsoft.Data.Sqlite.SqliteException>(() => M19PlanAssertions.Query(native, sql))!.Message,
                    Does.Contain("no such collation sequence: gone"));
                int managedCalls = 0, nativeCalls = 0;
                native.CreateFunction(name, (string left, string right) => { nativeCalls++; return 37L; });
                using var replacement = db.RegisterScalar(name, 2, (context, args) =>
                { managedCalls++; context.SetResult(37L); });
                PumaDB.SqliteParity.Compare.Rows(M19PlanAssertions.Query(native, sql),
                    db.Query(sql).Select(row => row.Select(M19PlanAssertions.CellValue).ToArray()).ToArray(), "ordered");
                Assert.That((managedCalls, nativeCalls), Is.EqualTo((1, 1)), name);
            }
        });
    }

    [TestCase(Durability.Normal), TestCase(Durability.Full)]
    public void PartialIntegrityCheckDoesNotRequireAnUnrelatedCollation(Durability mode)
    {
        WithDatabases(mode, (db, native) =>
        {
            using var registration = db.RegisterCollation("gone", (left, right) => left.SequenceCompareTo(right));
            native.CreateCollation("gone", StringComparer.Ordinal.Compare);
            const string setup = "CREATE TABLE checked(x);INSERT INTO checked VALUES(7);" +
                "CREATE TABLE unrelated(x COLLATE gone);CREATE INDEX unrelated_x ON unrelated(x);" +
                "INSERT INTO unrelated VALUES('a'),('b')";
            db.Execute(setup); M19PlanAssertions.Execute(native, setup);
            registration.Dispose(); native.CreateCollation("gone", null);
            foreach (string sql in new[] { "PRAGMA integrity_check(checked)", "PRAGMA integrity_check('checked')",
                         "PRAGMA main.integrity_check(checked)", "PRAGMA temp.integrity_check" })
                PumaDB.SqliteParity.Compare.Rows(M19PlanAssertions.Query(native, sql),
                    db.Query(sql).Select(row => row.Select(M19PlanAssertions.CellValue).ToArray()).ToArray(), "ordered");
            foreach (string sql in new[] { "PRAGMA integrity_check(unrelated)", "PRAGMA integrity_check" })
            {
                using var statement = db.Prepare(sql).Statement;
                Assert.That(statement, Is.Null, sql);
                Assert.Throws<Native::Microsoft.Data.Sqlite.SqliteException>(() => M19PlanAssertions.Query(native, sql));
            }
        });
    }

    [TestCase(Durability.Normal), TestCase(Durability.Full)]
    public void DetachedTemporaryTriggerRemainsDroppableWithoutFiringOnAShadowTable(Durability mode)
    {
        const string fixture = """
            db eval {CREATE TABLE audit(x);ATTACH 'aux.db' AS aux;CREATE TABLE aux.t(x);
              CREATE TEMP TRIGGER tr AFTER INSERT ON aux.t BEGIN INSERT INTO audit VALUES(new.x);END;
              CREATE TEMP TABLE t(x);INSERT INTO aux.t VALUES(1);DETACH aux}
            do_execsql_test retained {SELECT name FROM sqlite_temp_schema WHERE type='trigger'} tr
            do_execsql_test inactive {INSERT INTO temp.t VALUES(2);SELECT * FROM audit} 1
            do_execsql_test droppable {DROP TRIGGER tr;SELECT name FROM sqlite_temp_schema WHERE type='trigger'} {}
            do_execsql_test reattached {ATTACH 'aux.db' AS aux;INSERT INTO aux.t VALUES(3);SELECT * FROM audit} 1
            finish_test
            """;
        var expected = Run(fixture, "native", durability: mode.ToString());
        Assert.That(Run(fixture, "puma", durability: mode.ToString()).Select(Observation), Is.EqualTo(expected.Select(Observation)));
    }

    [TestCase(Durability.Normal), TestCase(Durability.Full)]
    public void ConstantSecondaryIndexRequiresTheWithoutRowidPrimaryKeyCollation(Durability mode)
    {
        WithDatabases(mode, (db, native) =>
        {
            using var registration = db.RegisterCollation("gone", (left, right) => left.SequenceCompareTo(right));
            native.CreateCollation("gone", StringComparer.Ordinal.Compare);
            const string setup = "CREATE TABLE t(a TEXT PRIMARY KEY COLLATE gone,b) WITHOUT ROWID;INSERT INTO t VALUES('a',1)";
            db.Execute(setup); M19PlanAssertions.Execute(native, setup);
            registration.Dispose(); native.CreateCollation("gone", null);
            foreach (string sql in new[] { "CREATE INDEX ix ON t(1)", "CREATE UNIQUE INDEX ix ON t(1)" })
            {
                var prepared = db.Prepare(sql);
                using var statement = prepared.Statement;
                Assert.That(statement, Is.Null, sql);
                Assert.That(db.ExtendedErrorCode, Is.EqualTo(ResultCode.ErrorMissingCollation));
                var error = Assert.Throws<Native::Microsoft.Data.Sqlite.SqliteException>(() => M19PlanAssertions.Execute(native, sql));
                Assert.That(error!.SqliteExtendedErrorCode, Is.EqualTo(257));
                const string count = "SELECT count(*) FROM sqlite_schema WHERE name='ix'";
                PumaDB.SqliteParity.Compare.Rows(M19PlanAssertions.Query(native, count),
                    db.Query(count).Select(row => row.Select(M19PlanAssertions.CellValue).ToArray()).ToArray(), "ordered");
            }
            using var restored = db.RegisterCollation("gone", (left, right) => left.SequenceCompareTo(right));
            native.CreateCollation("gone", StringComparer.Ordinal.Compare);
            db.Execute("CREATE UNIQUE INDEX ix ON t(1)");
            M19PlanAssertions.Execute(native, "CREATE UNIQUE INDEX ix ON t(1)");
            const string retry = "PRAGMA integrity_check";
            PumaDB.SqliteParity.Compare.Rows(M19PlanAssertions.Query(native, retry),
                db.Query(retry).Select(row => row.Select(M19PlanAssertions.CellValue).ToArray()).ToArray(), "ordered");
        });
    }

    [Test]
    public void CheckpointNormalizationRejectsIncompleteBusyAndWrongScopeObservations()
    {
        static JsonElement Row(int busy, int log, int checkpointed, string id = "savepoint-11.8") =>
            JsonSerializer.SerializeToElement(new { kind = "typed-row", id, status = "", detail = JsonSerializer.Serialize(new {
                call = 1, columns = new[] { "busy", "log", "checkpointed" },
                row = new[] { busy, log, checkpointed }.Select(n => new { Type = "integer", Value = n.ToString() }).ToArray() }) });
        var original = new[] { Row(0, 16, 16) };
        M19OriginalSchedule.CompareTrace(original, [Row(0, 28, 28)], "test/savepoint.test");
        foreach (var bad in new[] { Row(1, 28, 28), Row(0, 28, 27), Row(0, 0, 0), Row(0, 28, 28, "savepoint-11.9") })
            Assert.Throws<AssertionException>(() => M19OriginalSchedule.CompareTrace(original, [bad], "test/savepoint.test"));
        Assert.Throws<AssertionException>(() => M19OriginalSchedule.CompareTrace(original, [Row(0, 28, 28)], "test/other.test"));
    }

    [TestCase("native"), TestCase("puma")]
    public void SeparateClientUsesSelectedEngineAndContributesItsObservations(string backend)
    {
        string fixture = """
            source $testdir/lock_common.tcl
            db eval {CREATE TABLE t(x);INSERT INTO t VALUES(7)}
            set client [launch_testfixture]
            do_test child_backend {testfixture $client {set ::m19_backend}} BACKEND
            do_test child_read {
              testfixture $client {sqlite3 observer test.db;observer eval {SELECT * FROM t}}
            } 7
            do_test child_write {testfixture $client {observer eval {INSERT INTO t VALUES(8)}}} {}
            do_execsql_test visible {SELECT * FROM t ORDER BY x} {7 8}
            testfixture $client {observer close}
            close $client
            finish_test
            """.Replace("BACKEND", backend, StringComparison.Ordinal);
        var events = Run(fixture, backend, sourceFileName: "exists.test");
        Assert.That(events.Any(e => e.GetProperty("kind").GetString() == "sql-start" &&
            e.GetProperty("id").GetString() == "child_read" &&
            e.GetProperty("detail").GetString()!.Contains("client1:observer", StringComparison.Ordinal)), Is.True);
        Assert.That(events.Any(e => e.GetProperty("kind").GetString() == "typed-row" &&
            e.GetProperty("id").GetString() == "child_read"), Is.True);
    }

    [TestCase("native"), TestCase("puma")]
    public void SeparateClientMissingObservationFailsClosed(string backend)
    {
        const string fixture = """
            source $testdir/lock_common.tcl
            set client [launch_testfixture]
            testfixture $client {sqlite3 observer test.db}
            dict set ::m19_clients($client) sequence 999
            catch {testfixture $client {observer eval {SELECT 1}}}
            catch {close $client}
            finish_test
            """;
        Assert.That(Assert.Throws<AssertionException>(() => Run(fixture, backend, sourceFileName: "exists.test"))!.Message,
            Does.Contain("Missing child event"));
    }
}
