using PumaDB.SqliteParity;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19ConflictTests
{
    [TestCase("INSERT", "INSERT INTO v VALUES(3)", "new")]
    [TestCase("UPDATE", "UPDATE v SET a=4", "new")]
    [TestCase("DELETE", "DELETE FROM v", "old")]
    public void ViewTriggerErrorsPrecedeInvalidReturningExpressions(string action, string mutation, string row)
    {
        using var worker = new WorkerClient();
        var scenario = new Scenario("m19-view-returning-error-" + action, [
            new("CREATE TABLE t(a);INSERT INTO t VALUES(1);CREATE VIEW v AS SELECT a FROM t;" +
                "CREATE TRIGGER tr INSTEAD OF " + action + " ON v BEGIN SELECT " + row + ".rowid;END", "nonquery"),
            new(mutation + " RETURNING rowid"), new(mutation + " RETURNING absent"), new(mutation + " RETURNING a"),
            new("SELECT a FROM t"), new("DROP TRIGGER tr;CREATE TRIGGER tr INSTEAD OF " + action + " ON v BEGIN SELECT 1;END", "nonquery"),
            new(mutation + " RETURNING absent"), new("SELECT a FROM t")]);
        var response = worker.Run(scenario); Assert.That(response.Failure, Is.Null);
        Compare.Runs(scenario, response.Native!, response.Puma!);
        foreach (var result in new[] { response.Native!, response.Puma! })
        {
            foreach (int i in new[] { 1, 2, 3 }) Assert.That(result.Observations[i].Error?.Message, Does.Contain("no such column: " + row + ".rowid"));
            Assert.That(result.Observations[6].Error?.Message, Does.Contain("no such column: absent"));
            foreach (int i in new[] { 4, 7 }) Compare.Rows([[Cell.From(1L)]], result.Observations[i].Results[0].Rows, "ordered");
        }
    }

    [TestCase("")]
    [TestCase(" WITHOUT ROWID")]
    public void ReplacementDeleteTriggerCannotInvalidateTheOuterUpdate(string suffix)
    {
        var scenario=new Scenario("m19-pinned-replacement-"+suffix,[
            new("PRAGMA recursive_triggers=ON;CREATE TABLE t(a PRIMARY KEY,b UNIQUE,c UNIQUE)"+suffix+";"+
                "INSERT INTO t VALUES(1,1,1),(2,2,2);CREATE TRIGGER tr AFTER DELETE ON t BEGIN DELETE FROM t;END;","nonquery"),
            new("UPDATE OR REPLACE t SET c=0","nonquery"),new("SELECT * FROM t ORDER BY a"),new("PRAGMA integrity_check")]);
        Check(scenario,"constraint failed",[[Cell.From(1L),Cell.From(1L),Cell.From(1L)],[Cell.From(2L),Cell.From(2L),Cell.From(2L)]]);
    }

    [TestCase("")]
    [TestCase(" WITHOUT ROWID")]
    public void BeforeUpdateDeletionSkipsAfterTriggerAndReturning(string suffix)
    {
        var scenario=new Scenario("m19-before-update-delete-"+suffix,[
            new("CREATE TABLE t(id PRIMARY KEY,a,b)"+suffix+";CREATE TABLE log(x);INSERT INTO t VALUES(1,2,3);"+
                "CREATE TRIGGER before_t BEFORE UPDATE ON t BEGIN DELETE FROM t WHERE id=old.id;END;"+
                "CREATE TRIGGER after_t AFTER UPDATE ON t BEGIN INSERT INTO log VALUES(new.id);END;","nonquery"),
            new("UPDATE t SET a=4 RETURNING *"),new("SELECT * FROM t"),new("SELECT * FROM log"),new("PRAGMA integrity_check")]);
        using var worker=new WorkerClient();var response=worker.Run(scenario);Assert.That(response.Failure,Is.Null);
        Compare.Runs(scenario,response.Native!,response.Puma!);
        foreach(var result in new[]{response.Native!,response.Puma!})
            foreach(int i in new[]{1,2,3})Compare.Rows([],result.Observations[i].Results[0].Rows,"ordered");
    }

    [TestCase("")]
    [TestCase(" WITHOUT ROWID")]
    public void BeforeDeleteKeyChangeSkipsAfterTriggerAndReturning(string suffix)
    {
        var scenario=new Scenario("m19-before-delete-move-"+suffix,[
            new("CREATE TABLE t(id INTEGER PRIMARY KEY,a)"+suffix+";CREATE TABLE log(x);INSERT INTO t VALUES(1,2);"+
                "CREATE TRIGGER before_t BEFORE DELETE ON t BEGIN UPDATE t SET id=8 WHERE id=old.id;END;"+
                "CREATE TRIGGER after_t AFTER DELETE ON t BEGIN INSERT INTO log VALUES(old.id);END;","nonquery"),
            new("DELETE FROM t WHERE id=1 RETURNING *"),new("SELECT * FROM t"),new("SELECT * FROM log"),new("PRAGMA integrity_check")]);
        using var worker=new WorkerClient();var response=worker.Run(scenario);Assert.That(response.Failure,Is.Null);
        Compare.Runs(scenario,response.Native!,response.Puma!);
        foreach(var result in new[]{response.Native!,response.Puma!})
        {
            Compare.Rows([],result.Observations[1].Results[0].Rows,"ordered");
            Compare.Rows([[Cell.From(8L),Cell.From(2L)]],result.Observations[2].Results[0].Rows,"ordered");
            Compare.Rows([],result.Observations[3].Results[0].Rows,"ordered");
        }
    }

    [TestCase(false)]
    [TestCase(true)]
    public void ImmediateForeignKeyFailureOverridesLaterFailConflict(bool transaction)
    {
        // fkey7-4.1..4.3: FAIL must not retain an earlier invalid child row.
        var scenario=new Scenario("m19-fk-before-fail-"+transaction,[
            new("PRAGMA foreign_keys=ON; CREATE TABLE p(x PRIMARY KEY); CREATE TABLE c(x UNIQUE REFERENCES p(x));"+
                (transaction?"BEGIN;":""),"nonquery"),
            new("INSERT OR FAIL INTO c VALUES(123),(123)","nonquery"),
            new("SELECT x FROM c"),new("PRAGMA integrity_check"),new("PRAGMA foreign_key_check")]);
        Check(scenario,"FOREIGN KEY constraint failed",[]);
    }

    [TestCase("INSERT INTO t VALUES(100,'HELLO')")]
    [TestCase("UPDATE t SET a=100,b='HELLO' WHERE a=300")]
    public void ReplaceTriggerConflictsAbortInsteadOfRepeatingDeletion(string mutation)
    {
        // conflict4-3.1..3.3, with an UPDATE companion exercising the same
        // sqlite3GenerateConstraintChecks recheck after a replacement delete.
        var scenario = new Scenario("m19-replace-trigger-" + mutation[..6], [
            new("PRAGMA recursive_triggers=ON; CREATE TABLE t(a INTEGER PRIMARY KEY ON CONFLICT REPLACE,b UNIQUE); " +
                "INSERT INTO t VALUES(100,'abcde'),(300,'other'); " +
                "CREATE TRIGGER tr AFTER DELETE ON t BEGIN INSERT INTO t VALUES(200,'HELLO'); END", "nonquery"),
            new(mutation, "nonquery"), new("SELECT * FROM t ORDER BY a"), new("PRAGMA integrity_check")
        ]);
        Check(scenario, "UNIQUE constraint failed: t.b", [[Cell.From(100L), Cell.From("abcde")], [Cell.From(300L), Cell.From("other")]]);
    }

    [Test]
    public void RecheckUsesAbortEvenWhenTheNewConflictSpecifiesFail()
    {
        // conflict4-2.1..2.4: the earlier row (4) must roll back as well.
        var scenario = new Scenario("m19-conflict4-2", [
            new("PRAGMA recursive_triggers=ON; CREATE TABLE t(a INTEGER PRIMARY KEY ON CONFLICT REPLACE," +
                "b INT UNIQUE ON CONFLICT FAIL,c INT UNIQUE ON CONFLICT ABORT);" +
                "CREATE TRIGGER tr AFTER DELETE ON t BEGIN INSERT INTO t VALUES(99,30,999); END;" +
                "INSERT INTO t VALUES(1,10,100),(2,20,200)", "nonquery"),
            new("INSERT INTO t VALUES(4,40,400),(1,30,300),(5,50,500) ON CONFLICT(c) DO NOTHING", "nonquery"),
            new("SELECT * FROM t ORDER BY a"), new("PRAGMA integrity_check")
        ]);
        Check(scenario, "UNIQUE constraint failed: t.b", [
            [Cell.From(1L), Cell.From(10L), Cell.From(100L)], [Cell.From(2L), Cell.From(20L), Cell.From(200L)]
        ]);
    }

    [TestCase("")]
    [TestCase(" WITHOUT ROWID")]
    public void ReplacementDeletesAllInitiallyConflictingRowsOnce(string suffix)
    {
        var scenario = new Scenario("m19-multiple-replacements" + suffix, [
            new("PRAGMA recursive_triggers=ON; CREATE TABLE t(a PRIMARY KEY ON CONFLICT REPLACE,b UNIQUE ON CONFLICT REPLACE)" + suffix + ";" +
                "CREATE TABLE audit(a); CREATE TRIGGER tr AFTER DELETE ON t BEGIN INSERT INTO audit VALUES(old.a); END;" +
                "INSERT INTO t VALUES(1,'one'),(2,'two'); INSERT INTO t VALUES(1,'two')", "nonquery"),
            new("SELECT * FROM t ORDER BY a"), new("SELECT * FROM audit ORDER BY a"), new("PRAGMA integrity_check")
        ]);
        using var worker = new WorkerClient();
        var response = worker.Run(scenario);
        Assert.That(response.Failure, Is.Null);
        Compare.Runs(scenario, response.Native!, response.Puma!);
        foreach (var result in new[] { response.Native!, response.Puma! })
        {
            Assert.That(result.Observations.All(o => o.Error is null), Is.True);
            Compare.Rows([[Cell.From(1L), Cell.From("two")]], result.Observations[1].Results[0].Rows, "ordered");
            Compare.Rows([[Cell.From(1L)], [Cell.From(2L)]], result.Observations[2].Results[0].Rows, "ordered");
        }
    }

    [Test]
    public void ReplacementTriggerCannotReplaceANewRowidConflictRecursively()
    {
        // insert-17.1: a delete trigger takes the automatic rowid reserved
        // by REPLACE. The final uniqueness recheck must abort the statement.
        var scenario = new Scenario("m19-replace-trigger-rowid", [
            new("PRAGMA recursive_triggers=ON; CREATE TABLE t(a,b UNIQUE);" +
                "CREATE TRIGGER tr BEFORE DELETE ON t BEGIN INSERT INTO t VALUES(99,1); END;" +
                "INSERT INTO t VALUES(10,20)", "nonquery"),
            new("REPLACE INTO t VALUES(30,20)", "nonquery"),
            new("SELECT * FROM t"), new("PRAGMA integrity_check")
        ]);
        Check(scenario, "UNIQUE constraint failed: t.rowid", [[Cell.From(10L), Cell.From(20L)]]);
    }

    [TestCase("")]
    [TestCase(" AUTOINCREMENT")]
    public void BeforeInsertReceivesUnallocatedRowid(string automatic)
    {
        var scenario = new Scenario("m19-before-insert-rowid" + automatic, [
            new($"CREATE TABLE t(id INTEGER PRIMARY KEY{automatic},v); CREATE TABLE seen(id);" +
                "CREATE TRIGGER tr BEFORE INSERT ON t BEGIN INSERT INTO seen VALUES(new.id); END;" +
                "INSERT INTO t VALUES(7,'a'); INSERT INTO t(v) VALUES('b'); INSERT INTO t(v) SELECT 'c'", "nonquery"),
            new("SELECT id FROM seen ORDER BY rowid"), new("SELECT id FROM t ORDER BY id")
        ]);
        using var worker = new WorkerClient();
        var response = worker.Run(scenario);
        Assert.That(response.Failure, Is.Null);
        Compare.Runs(scenario, response.Native!, response.Puma!);
        foreach (var result in new[] { response.Native!, response.Puma! })
        {
            Assert.That(result.Observations.All(o => o.Error is null), Is.True);
            Compare.Rows([[Cell.From(7L)], [Cell.From(-1L)], [Cell.From(-1L)]], result.Observations[1].Results[0].Rows, "ordered");
            Compare.Rows([[Cell.From(7L)], [Cell.From(8L)], [Cell.From(9L)]], result.Observations[2].Results[0].Rows, "ordered");
        }
    }

    private static void Check(Scenario scenario, string error, Cell[][] rows)
    {
        using var worker = new WorkerClient();
        var response = worker.Run(scenario);
        Assert.That(response.Failure, Is.Null);
        Compare.Runs(scenario, response.Native!, response.Puma!);
        foreach (var result in new[] { response.Native!, response.Puma! })
        {
            Assert.That(result.Observations[0].Error, Is.Null);
            Assert.That(result.Observations[1].Error?.Primary, Is.EqualTo(19));
            Assert.That(result.Observations[1].Error?.Message, Does.Contain(error));
            Compare.Rows(rows, result.Observations[2].Results[0].Rows, "ordered");
            Compare.Rows([[Cell.From("ok")]], result.Observations[3].Results[0].Rows, "ordered");
        }
    }
}
