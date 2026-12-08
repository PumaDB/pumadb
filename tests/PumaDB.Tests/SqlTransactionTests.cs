using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Platform;
using PumaDB.Storage;
using PumaDB.Tests.Native;

namespace PumaDB.Tests;

[TestFixture, NonParallelizable]
public sealed class SqlTransactionTests
{
    [TestCase(false), TestCase(true)]
    public void ReusedTriggerScopesReleaseAllSchemasAfterSuccessAndAbort(bool explicitTransaction)
    {
        using var db = Database.Open(":memory:"); using var native = new NativeDatabase();
        const string setup = "CREATE TABLE t(id INTEGER PRIMARY KEY); CREATE TEMP TABLE audit_a(id INTEGER PRIMARY KEY); " +
            "ATTACH ':memory:' AS aux; CREATE TABLE aux.audit_b(id INTEGER PRIMARY KEY); " +
            "CREATE TEMP TRIGGER tr AFTER INSERT ON main.t BEGIN INSERT INTO audit_a VALUES(new.id); " +
            "INSERT INTO audit_b VALUES(new.id); SELECT CASE WHEN new.id IN(5,7) THEN RAISE(ABORT,'audit failure') END; END;";
        db.Execute(setup); native.Execute(setup);
        if (explicitTransaction) { db.Execute("BEGIN"); native.Execute("BEGIN"); }
        const string sql = "INSERT INTO t VALUES(?1)";
        using var statement = db.Prepare(sql).Statement!;
        for (int id = 1; id <= 12; id++)
        {
            NativeResult expected = native.Query(sql, NativeValue.From((long)id));
            Assert.That(statement.Bind(1, id), Is.EqualTo(ResultCode.Ok));
            ResultCode code = statement.Step();
            Assert.That(code == ResultCode.Done ? 0 : (int)code, Is.EqualTo(expected.ExtendedCode));
            Assert.That((int)statement.Reset(), Is.EqualTo(expected.ExtendedCode));
            Assert.That(db.AutoCommit, Is.EqualTo(expected.AutoCommit));
        }
        foreach (string table in new[] { "main.t", "temp.audit_a", "aux.audit_b" })
            SqlEngineTests.AssertRows(native.Query("SELECT id FROM " + table + " ORDER BY id").Rows,
                db.Query("SELECT id FROM " + table + " ORDER BY id"));
        if (explicitTransaction) { db.Execute("ROLLBACK"); native.Execute("ROLLBACK"); }
        db.Execute("DETACH aux"); native.Execute("DETACH aux");
    }

    [TestCase("CREATE TABLE t(a)", "INSERT INTO t(rowid,a) VALUES(1,2)")]
    [TestCase("CREATE TABLE t(id INTEGER PRIMARY KEY,a)", "INSERT INTO t(id,a) VALUES(1,2)")]
    public void DuplicateRowidUsesTheNativeExtendedCode(string schema, string insert)
    {
        using var db = Database.Open(":memory:"); using var native = new NativeDatabase();
        db.Execute(schema); native.Execute(schema); db.Execute(insert); native.Execute(insert);
        using var statement = db.Prepare(insert).Statement!;
        Assert.That((int)statement.Step(), Is.EqualTo(native.Query(insert).ExtendedCode));
    }

    [TestCase("FAIL"), TestCase("ABORT"), TestCase("ROLLBACK"), TestCase("IGNORE"), TestCase("REPLACE")]
    public void ConflictPoliciesMatchNativeIncludingTransactionState(string policy)
    {
        using var db = Database.Open(":memory:"); using var native = new NativeDatabase();
        const string setup = "CREATE TABLE t(id INTEGER PRIMARY KEY,v TEXT UNIQUE); INSERT INTO t VALUES(1,'one'); BEGIN; INSERT INTO t VALUES(2,'two');";
        db.Execute(setup); native.Execute(setup);
        string sql = $"INSERT OR {policy} INTO t VALUES(3,'three'),(4,'one'),(5,'five')";
        var expected = native.Query(sql);
        using var statement = db.Prepare(sql).Statement!;
        var code = statement.Step();
        Assert.That(code == ResultCode.Done ? 0 : (int)code, Is.EqualTo(expected.ExtendedCode));
        Assert.That(db.AutoCommit, Is.EqualTo(expected.AutoCommit));
        Assert.That(db.Changes, Is.EqualTo(expected.Changes));
        SqlEngineTests.AssertRows(native.Query("SELECT * FROM t ORDER BY id").Rows, db.Query("SELECT * FROM t ORDER BY id"));
    }

    [Test]
    public void ResetAfterFirstReturningRowCompletesAllMutations()
    {
        using var db = Database.Open(":memory:"); db.Execute("CREATE TABLE t(a INTEGER PRIMARY KEY)");
        using var statement = db.Prepare("INSERT INTO t VALUES(1),(2),(3) RETURNING a").Statement!;
        Assert.That(statement.Step(), Is.EqualTo(ResultCode.Row));
        Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
        Assert.That(db.Query("SELECT count(*) FROM t")[0][0].Integer, Is.EqualTo(3));
        Assert.That(db.GetTransactionState(), Is.EqualTo(TransactionState.None));
    }

    [Test]
    public void CommitBusyWithActiveReturningStatementCanBeRetried()
    {
        using var db = Database.Open(":memory:"); db.Execute("CREATE TABLE t(a); BEGIN");
        using var insert = db.Prepare("INSERT INTO t VALUES(1),(2) RETURNING a").Statement!;
        Assert.That(insert.Step(), Is.EqualTo(ResultCode.Row));
        using var commit = db.Prepare("COMMIT").Statement!;
        Assert.That(commit.Step(), Is.EqualTo(ResultCode.Busy)); Assert.That(db.AutoCommit, Is.False);
        Assert.That(insert.Reset(), Is.EqualTo(ResultCode.Ok));
        Assert.That(commit.Step(), Is.EqualTo(ResultCode.Done)); Assert.That(db.AutoCommit, Is.True);
        Assert.That(db.Query("SELECT count(*) FROM t")[0][0].Integer, Is.EqualTo(2));
    }

    [Test]
    public void ProgressInterruptRollsBackWholeStatementAndResetAllowsReuse()
    {
        bool cancel = false;
        using var db = Database.Open(":memory:", new() { ProgressInterval = 1, Progress = () => cancel });
        db.Execute("CREATE TABLE t(a); INSERT INTO t VALUES(1),(2),(3)");
        using var statement = db.Prepare("UPDATE t SET a=a+1").Statement!;
        cancel = true; Assert.That(statement.Step(), Is.EqualTo(ResultCode.Interrupt));
        Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Interrupt)); cancel = false;
        Assert.That(db.Query("SELECT sum(a) FROM t")[0][0].Integer, Is.EqualTo(6));
        Assert.That(statement.Step(), Is.EqualTo(ResultCode.Done));
        Assert.That(db.Query("SELECT sum(a) FROM t")[0][0].Integer, Is.EqualTo(9));
    }

    [Test]
    public void BusyStatementRetriesAfterWriterReleasesLock()
    {
        var fs = new MemoryVfs(); var options = new DatabaseOptions { Vfs = fs, Storage = new() { CheckpointOnClose = false } };
        using var writer = Database.Open("/db", options); writer.Execute("CREATE TABLE t(a)");
        using var reader = Database.Open("/db", options);
        using var insert = reader.Prepare("INSERT INTO t VALUES(2)").Statement!;
        writer.Execute("BEGIN IMMEDIATE; INSERT INTO t VALUES(1)");
        Assert.That(insert.Step(), Is.EqualTo(ResultCode.Busy));
        writer.Execute("COMMIT");
        Assert.That(insert.Step(), Is.EqualTo(ResultCode.Done), reader.LastError?.Message);
        Assert.That(reader.Query("SELECT count(*) FROM t")[0][0].Integer, Is.EqualTo(2));
    }

    [Test]
    public void AttachedWriterDoesNotBlockUnrelatedMainWrites()
    {
        var fs = new MemoryVfs(); var options = new DatabaseOptions { Vfs = fs, Storage = new() { CheckpointOnClose = false } };
        using var auxiliary = Database.Open("/aux", options); auxiliary.Execute("CREATE TABLE t(a)");
        using var db = Database.Open("/main", options); db.Execute("CREATE TABLE t(a)");
        db.Query("ATTACH ?1 AS ?2", PumaDB.Values.SqlValue.FromText("/aux"), PumaDB.Values.SqlValue.FromText("aux"));
        auxiliary.Execute("BEGIN IMMEDIATE; INSERT INTO t VALUES(1)");
        db.Execute("SAVEPOINT s; INSERT INTO main.t VALUES(2); RELEASE s");
        Assert.That(db.Query("SELECT a FROM main.t")[0][0].Integer, Is.EqualTo(2));
        auxiliary.Execute("ROLLBACK"); db.Execute("DETACH aux");
        Assert.That(db.Prepare("SELECT * FROM aux.t").Code, Is.EqualTo(ResultCode.Error));
    }

    [Test]
    public void ReadOnlyMainDatabaseStillAllowsPrivateTempTables()
    {
        var fs = new MemoryVfs();
        using (var seed = Database.Open("/db", new() { Vfs = fs })) seed.Execute("CREATE TABLE t(a); INSERT INTO t VALUES(1)");
        using var db = Database.Open("/db", new() { Vfs = fs, Storage = new() { ReadOnly = true } });
        db.Execute("CREATE TEMP TABLE scratch(a); SAVEPOINT s; INSERT INTO scratch VALUES(2); ROLLBACK TO s; RELEASE s");
        Assert.That(db.Query("SELECT count(*) FROM scratch")[0][0].Integer, Is.Zero);
        using var insert = db.Prepare("INSERT INTO main.t VALUES(2)").Statement!;
        Assert.That(insert.Step(), Is.EqualTo(ResultCode.ReadOnly));
        Assert.That(db.Query("SELECT count(*) FROM t")[0][0].Integer, Is.EqualTo(1));
    }

    [Test]
    public void VacuumAppliesRequestedAutoVacuumFormatChanges()
    {
        using var db = Database.Open(":memory:"); using var native = new NativeDatabase();
        const string setup = "CREATE TABLE t(id INTEGER PRIMARY KEY,v TEXT UNIQUE); INSERT INTO t VALUES(1,'one'),(2,'two'); CREATE TABLE w(k TEXT PRIMARY KEY,v BLOB) WITHOUT ROWID; INSERT INTO w VALUES('x',zeroblob(2000))";
        db.Execute(setup); native.Execute(setup);
        foreach (int mode in new[] { 1, 2, 0, 2, 0 })
        {
            db.Execute($"PRAGMA auto_vacuum={mode}"); native.Execute($"PRAGMA auto_vacuum={mode}");
            SqlEngineTests.AssertRows(native.Query("PRAGMA auto_vacuum").Rows, db.Query("PRAGMA auto_vacuum"));
            db.Execute("VACUUM"); native.Execute("VACUUM");
            SqlEngineTests.AssertRows(native.Query("PRAGMA auto_vacuum").Rows, db.Query("PRAGMA auto_vacuum"));
            SqlEngineTests.AssertRows(native.Query("SELECT * FROM t ORDER BY id").Rows, db.Query("SELECT * FROM t ORDER BY id"));
            Assert.That(db.Query("SELECT length(v) FROM w")[0][0].Integer, Is.EqualTo(2000));
            Assert.That(db.Query("PRAGMA integrity_check")[0][0].GetText(), Is.EqualTo("ok"));
        }
    }

    [Test]
    public void CallbackExceptionIsAnErrorAndConnectionRemainsUsable()
    {
        bool fail = false;
        using var db = Database.Open(":memory:", new() { ProgressInterval = 1, Progress = () => fail ? throw new InvalidOperationException("callback failure") : false });
        db.Execute("CREATE TABLE t(a)"); using var insert = db.Prepare("INSERT INTO t VALUES(1)").Statement!;
        fail = true; Assert.That(insert.Step(), Is.EqualTo(ResultCode.Error));
        Assert.That(db.LastError?.Message, Does.Contain("Progress callback failed"));
        fail = false; insert.Reset(); Assert.That(insert.Step(), Is.EqualTo(ResultCode.Done));
        Assert.That(db.Query("SELECT count(*) FROM t")[0][0].Integer, Is.EqualTo(1));
    }

    [Test]
    public void DdlAndReadStatementsPreserveLastDmlChangeCount()
    {
        using var db = Database.Open(":memory:"); using var native = new NativeDatabase();
        foreach (string sql in new[] { "CREATE TABLE t(a)", "INSERT INTO t VALUES(1),(2)", "CREATE INDEX ix ON t(a)", "ALTER TABLE t ADD COLUMN b", "SELECT * FROM t", "DROP INDEX ix" })
        {
            var expected = native.Query(sql); db.Execute(sql);
            Assert.That(db.Changes, Is.EqualTo(expected.Changes), sql);
        }
    }

    [Test]
    public void TempAndAttachedSchemaCreatedInsideSavepointParticipateInRollback()
    {
        using var db = Database.Open(":memory:");
        db.Execute("SAVEPOINT s; CREATE TEMP TABLE scratch(a); INSERT INTO scratch VALUES(1); ATTACH ':memory:' AS aux; CREATE TABLE aux.t(a); INSERT INTO aux.t VALUES(2); ROLLBACK TO s; RELEASE s");
        Assert.That(db.Prepare("SELECT * FROM temp.scratch").Code, Is.EqualTo(ResultCode.Error));
        Assert.That(db.Prepare("SELECT * FROM aux.t").Code, Is.EqualTo(ResultCode.Error));
        db.Execute("CREATE TABLE aux.t(a); INSERT INTO aux.t VALUES(3)");
        using var statement = db.Prepare("SELECT * FROM aux.t").Statement!;
        db.Execute("ALTER TABLE aux.t ADD COLUMN b INT DEFAULT 9");
        Assert.That(statement.Step(), Is.EqualTo(ResultCode.Row));
        Assert.That(statement.ColumnCount, Is.EqualTo(2)); Assert.That(statement.GetInt64(1), Is.EqualTo(9));
    }

    [TestCase("CREATE TABLE t(a TEXT COLLATE NOCASE); CREATE UNIQUE INDEX ix ON t(a COLLATE BINARY); INSERT INTO t VALUES('A'),('a');", "SELECT a FROM t WHERE a='a' ORDER BY a COLLATE BINARY")]
    [TestCase("CREATE TABLE t(a TEXT COLLATE NOCASE UNIQUE,b); INSERT INTO t VALUES('a',1),('b',2); CREATE INDEX ib ON t(b); REINDEX NOCASE; REINDEX BINARY; REINDEX RTRIM;", "PRAGMA integrity_check")]
    [TestCase("CREATE TABLE t(id INTEGER PRIMARY KEY,v); INSERT INTO t VALUES(-5,1); INSERT INTO t(v) VALUES(2);", "SELECT * FROM t")]
    [TestCase("CREATE TABLE t(a); INSERT INTO t VALUES(1),(2),(3); CREATE TRIGGER tr BEFORE DELETE ON t WHEN old.a=2 BEGIN SELECT RAISE(IGNORE); END; DELETE FROM t;", "SELECT * FROM t")]
    [TestCase("CREATE TABLE t(id INTEGER PRIMARY KEY,v AS(id+1)); INSERT INTO t DEFAULT VALUES;", "SELECT * FROM t")]
    [TestCase("CREATE TABLE t(a TEXT COLLATE NOCASE,b INTEGER,c TEXT,PRIMARY KEY(a,b)) WITHOUT ROWID; CREATE UNIQUE INDEX u ON t(c); INSERT INTO t VALUES('a',1,'one'); INSERT INTO t VALUES('b',2,'one') ON CONFLICT(c) DO UPDATE SET b=excluded.b;", "SELECT * FROM t")]
    [TestCase("CREATE TABLE t(a TEXT,b INT); CREATE UNIQUE INDEX u ON t(lower(a)) WHERE b>0; INSERT INTO t VALUES('a',0),('A',1); INSERT OR IGNORE INTO t VALUES('a',2);", "SELECT * FROM t ORDER BY b")]
    [TestCase("PRAGMA foreign_keys=ON; CREATE TABLE p(a INTEGER PRIMARY KEY); CREATE TABLE c(a REFERENCES p(a) ON UPDATE CASCADE); INSERT INTO p VALUES(1); INSERT INTO c VALUES(1); UPDATE p SET a=2;", "SELECT * FROM c")]
    [TestCase("PRAGMA foreign_keys=ON; CREATE TABLE p(a INTEGER PRIMARY KEY); CREATE TABLE c(a REFERENCES p(a)); DROP TABLE p;", "SELECT count(*) FROM c")]
    public void StorageAndForeignKeyEdgesMatchNative(string setup, string query)
    {
        using var db = Database.Open(":memory:"); using var native = new NativeDatabase();
        native.Execute(setup); db.Execute(setup);
        SqlEngineTests.AssertRows(native.Query(query).Rows, db.Query(query));
    }

    [TestCase("CREATE TABLE p(a TEXT); CREATE UNIQUE INDEX u ON p(a COLLATE NOCASE); CREATE TABLE c(a REFERENCES p(a)); INSERT INTO p VALUES('x')", "INSERT INTO c VALUES('x')")]
    [TestCase("CREATE TABLE p(a TEXT,b INT,PRIMARY KEY(a COLLATE NOCASE,b)) WITHOUT ROWID; CREATE TABLE c(a,b,FOREIGN KEY(a,b) REFERENCES p(a,b)); INSERT INTO p VALUES('x',1)", "INSERT INTO c VALUES('x',1)")]
    public void ForeignKeyRequiresUniqueParentWithMatchingCollation(string setup, string insert)
    {
        using var db = Database.Open(":memory:", new() { ForeignKeys = true });
        db.Execute(setup);
        Assert.That(db.Prepare(insert).Code, Is.EqualTo(ResultCode.Error));
        Assert.That(db.LastError?.Message, Does.Contain("foreign key mismatch"));
        Assert.That(db.Query("SELECT count(*) FROM c")[0][0].Integer, Is.Zero);
    }
}
