extern alias Native;

using NativeConnection = Native::Microsoft.Data.Sqlite.SqliteConnection;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.SqliteParity;
using static PumaDB.SqliteParityTests.M19PlanAssertions;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19ForeignKeyBoundaryTests
{
    [Test]
    public void IncomingKeyValidationFollowsTheInsertProgram(
        [Values("INSERT INTO p VALUES(1)", "INSERT OR REPLACE INTO p VALUES(1)",
            "INSERT INTO p VALUES(1),(2)", "INSERT INTO p SELECT 1",
            "INSERT INTO p VALUES(1) RETURNING *", "INSERT INTO t VALUES(1)")] string sql,
        [Values("immediate", "deferred", "defer_pragma")] string mode)
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeConnection("Data Source=:memory:");
        native.Open();
        string deferral = mode == "deferred" ? " DEFERRABLE INITIALLY DEFERRED" : "";
        string setup = "PRAGMA foreign_keys=ON;CREATE TABLE p(a);" +
            $"CREATE TABLE c(x REFERENCES p(a){deferral});CREATE TABLE t(v);" +
            "CREATE TRIGGER tr AFTER INSERT ON t BEGIN INSERT INTO p VALUES(new.v);END;" +
            (mode == "defer_pragma" ? "PRAGMA defer_foreign_keys=ON" : "");
        Execute(native, setup); db.Execute(setup);
        bool skipped = mode == "immediate" && sql is "INSERT INTO p VALUES(1)" or "INSERT OR REPLACE INTO p VALUES(1)";
        Assert.That(SQLitePCL.raw.sqlite3_prepare_v2(native.Handle!, sql, out var statement), Is.EqualTo(skipped ? 0 : 1));
        using (statement)
        {
            var result = db.Prepare(sql);
            using var managed = result.Statement;
            bool triggerBody = sql == "INSERT INTO t VALUES(1)";
            // PumaDB binds trigger bodies at Step, retaining its established
            // authorization/limit contract. Check both phases explicitly.
            Assert.That(result.Code, Is.EqualTo(skipped || triggerBody ? ResultCode.Ok : ResultCode.Error));
            if (skipped)
            {
                Assert.That(SQLitePCL.raw.sqlite3_step(statement), Is.EqualTo(101));
                Assert.That(managed!.Step(), Is.EqualTo(ResultCode.Done));
            }
            else
            {
                if (triggerBody) Assert.That(managed!.Step(), Is.EqualTo(ResultCode.Error));
                Assert.That(db.LastError?.Message, Is.EqualTo(SQLitePCL.raw.sqlite3_errmsg(native.Handle!).utf8_to_string()));
                Assert.That(db.Query("SELECT * FROM p"), Is.Empty);
                Assert.That(db.Query("SELECT * FROM t"), Is.Empty);
            }
        }
    }

    [TestCase("BEFORE")]
    [TestCase("AFTER")]
    public void ATriggerOnTheParentMakesItsSingleInsertAMultiWrite(string timing)
    {
        var scenario = new Scenario("m19-parent-insert-trigger-" + timing, [
            new("PRAGMA foreign_keys=ON;CREATE TABLE p(a);CREATE TABLE c(x REFERENCES p(a));" +
                $"CREATE TRIGGER tr {timing} INSERT ON p BEGIN SELECT 1;END", "nonquery"),
            new("INSERT INTO p VALUES(1)", "nonquery"), new("SELECT * FROM p")]);
        var response = Run(scenario);
        Assert.That(response.Native!.Observations[1].Error?.Message, Is.EqualTo("SQLite Error 1: 'foreign key mismatch - \"c\" referencing \"p\"'."));
    }

    [Test]
    public void DroppingParentsRetainsActionsAndSuppressesTheirDeleteTriggers(
        [Values("SET NULL", "SET DEFAULT", "CASCADE")] string action,
        [Values(false, true)] bool transaction)
    {
        var commands = new List<Step>
        {
            new("PRAGMA foreign_keys=ON;CREATE TABLE p(a,b,PRIMARY KEY(a,b));" +
                $"CREATE TABLE c(x,y,FOREIGN KEY(x,y) REFERENCES p ON DELETE {action});" +
                "CREATE TABLE log(x);CREATE TRIGGER tr AFTER DELETE ON p BEGIN INSERT INTO log VALUES(old.a);END;" +
                "INSERT INTO p VALUES(1,2);INSERT INTO c VALUES(1,2);" + (transaction ? "BEGIN" : ""), "nonquery"),
            new("DROP TABLE p", "nonquery"), new("SELECT * FROM c"), new("SELECT * FROM log"),
            new("SELECT name FROM sqlite_schema WHERE name='p'")
        };
        if (transaction)
        {
            commands.Add(new("ROLLBACK", "nonquery"));
            commands.Add(new("SELECT * FROM p"));
            commands.Add(new("SELECT * FROM c"));
        }
        var response = Run(new Scenario("m19-drop-fk-actions-" + action + transaction, commands.ToArray()));
        foreach (var result in new[] { response.Native!, response.Puma! })
        {
            Compare.Rows(action == "CASCADE" ? [] : [[Cell.From(null), Cell.From(null)]], result.Observations[2].Results[0].Rows, "ordered");
            Compare.Rows([], result.Observations[3].Results[0].Rows, "ordered");
            Compare.Rows([], result.Observations[4].Results[0].Rows, "ordered");
            if (transaction)
                foreach (int i in new[] { 6, 7 })
                    Compare.Rows([[Cell.From(1L), Cell.From(2L)]], result.Observations[i].Results[0].Rows, "ordered");
        }
    }

    [Test]
    public void MissingDeferredParentReportsAConstraintAndCanBeRepairedBeforeCommit()
    {
        var response = Run(new Scenario("m19-drop-deferred-parent", [
            new("PRAGMA foreign_keys=ON;CREATE TABLE p(a PRIMARY KEY);" +
                "CREATE TABLE c(x REFERENCES p DEFERRABLE INITIALLY DEFERRED);" +
                "INSERT INTO p VALUES(1);INSERT INTO c VALUES(1);BEGIN;DROP TABLE p", "nonquery"),
            new("COMMIT", "nonquery"), new("CREATE TABLE p(a PRIMARY KEY)", "nonquery"),
            new("COMMIT", "nonquery"), new("INSERT INTO p VALUES(1);COMMIT", "nonquery"),
            new("SELECT * FROM c"), new("PRAGMA foreign_key_check") ]));
        foreach (int i in new[] { 1, 3 })
            Assert.That(response.Native!.Observations[i].Error?.Message, Is.EqualTo("SQLite Error 19: 'FOREIGN KEY constraint failed'."));
        Assert.That(response.Native!.Observations[4].Error, Is.Null);
    }

    [Test]
    public void DropIgnoresMalformedForeignKeysWithoutIgnoringValidActions()
    {
        Run(new Scenario("m19-drop-fk-mismatch", [
            new("PRAGMA foreign_keys=OFF;CREATE TABLE p(a PRIMARY KEY,b REFERENCES nosuchtable);" +
                "CREATE TABLE c1(c,d,FOREIGN KEY(c,d) REFERENCES absent);" +
                "CREATE TABLE c2(c REFERENCES p(b),d);CREATE TABLE c3(c REFERENCES p ON DELETE SET NULL,d);" +
                "INSERT INTO p VALUES(1,2);INSERT INTO c1 VALUES(1,2);INSERT INTO c2 VALUES(1,2);" +
                "INSERT INTO c3 VALUES(1,2);PRAGMA foreign_keys=ON", "nonquery"),
            new("DELETE FROM p", "nonquery"), new("BEGIN;DROP TABLE p", "nonquery"),
            new("SELECT * FROM c1"), new("SELECT * FROM c2"), new("SELECT * FROM c3"),
            new("ROLLBACK", "nonquery"), new("SELECT * FROM p"), new("SELECT * FROM c3") ]));
    }

    private static Response Run(Scenario scenario)
    {
        using var worker = new WorkerClient();
        var response = worker.Run(scenario);
        Assert.That(response.Failure, Is.Null);
        Compare.Runs(scenario, response.Native!, response.Puma!);
        return response;
    }
}
