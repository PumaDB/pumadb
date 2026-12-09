using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Tests.Native;

namespace PumaDB.Tests;

[TestFixture]
public sealed class AffectedForeignKeyTests
{
    [Test]
    public void ImplicitParentWithRepeatedPrimaryKeyTermsUsesBothChildValues()
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeDatabase();
        const string setup = "PRAGMA foreign_keys=ON; CREATE TABLE p(a,b,PRIMARY KEY(a,a));" +
            "CREATE TABLE c(x,y,FOREIGN KEY(x,y) REFERENCES p); INSERT INTO p VALUES(1,2); INSERT INTO c VALUES(1,1)";
        native.Execute(setup);
        db.Execute(setup);
        const string invalid = "INSERT INTO c VALUES(1,2)";
        var expected = native.Query(invalid);
        Assert.That(expected.Error, Does.Contain("FOREIGN KEY constraint failed"));
        Assert.That((int)Assert.Throws<EngineException>(() => db.Execute(invalid))!.Code, Is.EqualTo(expected.ExtendedCode));
        db.Execute("PRAGMA foreign_keys=OFF;" + invalid);
        native.Execute("PRAGMA foreign_keys=OFF;" + invalid);
        const string check = "PRAGMA foreign_key_check(c)";
        SqlEngineTests.AssertRows(native.Query(check).Rows, db.Query(check));
        Assert.That(db.Query(check), Has.Count.EqualTo(1));
    }

    [TestCase("")]
    [TestCase(" WITHOUT ROWID")]
    public void ImplicitCompositeParentUsesItsPrimaryIndexCollation(string tableOption)
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeDatabase();
        string setup = "PRAGMA foreign_keys=ON; CREATE TABLE p(a TEXT,b,PRIMARY KEY(a COLLATE NOCASE,b))" + tableOption +
            "; CREATE TABLE c(x,y,FOREIGN KEY(x,y) REFERENCES p DEFERRABLE INITIALLY DEFERRED);" +
            "INSERT INTO p VALUES('a',1); BEGIN; INSERT INTO c VALUES('A',1); COMMIT";
        native.Execute(setup);
        db.Execute(setup);
        const string check = "PRAGMA foreign_key_check";
        SqlEngineTests.AssertRows(native.Query(check).Rows, db.Query(check));
        const string explicitKey = "CREATE TABLE d(x,y,FOREIGN KEY(x,y) REFERENCES p(a,b))";
        native.Execute(explicitKey);
        db.Execute(explicitKey);
        const string insert = "INSERT INTO d VALUES('a',1)";
        var expected = native.Query(insert);
        Assert.That(expected.Error, Does.Contain("foreign key mismatch"));
        Assert.That(Assert.Throws<EngineException>(() => db.Execute(insert))!.Message, Is.EqualTo(expected.Error));
    }

    [TestCase("UNIQUE(a,b)", "")]
    [TestCase("PRIMARY KEY(a,b)", " WITHOUT ROWID")]
    public void CompositeParentKeyMatchesNativeOnDisk(string parentKey, string tableOption)
    {
        var directory = Directory.CreateTempSubdirectory("puma-composite-fk-");
        try
        {
            string path = Path.Combine(directory.FullName, "keys.db");
            using var native = new NativeDatabase();
            using (var db = Database.Open(path))
            {
                string setup = $"PRAGMA foreign_keys=ON; CREATE TABLE parent(a,b,{parentKey}){tableOption};" +
                    "INSERT INTO parent VALUES(1,2);";
                db.Execute(setup);
                native.Execute(setup);
                foreach (var (columns, values) in new[] { ("a,b", "1,2"), ("b,a", "2,1") })
                {
                    string child = $"CREATE TABLE child(x,y,FOREIGN KEY(x,y) REFERENCES parent({columns}))";
                    db.Execute(child);
                    native.Execute(child);
                    string insert = $"INSERT INTO child VALUES({values}) RETURNING x,y";
                    SqlEngineTests.AssertRows(native.Query(insert).Rows, db.Query(insert));
                    const string noParent = "INSERT INTO child VALUES(7,8)";
                    Assert.That((int)Assert.Throws<EngineException>(() => db.Execute(noParent))!.Code,
                        Is.EqualTo(native.Query(noParent).ExtendedCode));
                    db.Execute("DROP TABLE child");
                    native.Execute("DROP TABLE child");
                }
                const string invalid = "CREATE TABLE child(x,y,FOREIGN KEY(x,y) REFERENCES parent(a,a))";
                db.Execute(invalid);
                native.Execute(invalid);
                foreach (string sql in new[] { "INSERT INTO child VALUES(1,1)", "PRAGMA foreign_key_check" })
                {
                    var expected = native.Query(sql);
                    var actual = Assert.Throws<EngineException>(() => db.Query(sql))!;
                    Assert.That(expected.Error, Does.Contain("foreign key mismatch"));
                    Assert.That(actual.Message, Is.EqualTo(expected.Error));
                    Assert.That((int)actual.Code, Is.EqualTo(expected.ExtendedCode));
                }
            }
            using var reopened = new NativeDatabase(path);
            Assert.That(reopened.Query("SELECT count(*) FROM child").Rows[0][0].Integer, Is.Zero);
        }
        finally { directory.Delete(true); }
    }

    [Test]
    public void PreparedParentBindingsFollowForeignKeySettingsAndRecreatedParentSchema()
    {
        using var managed = Database.Open(":memory:"); using var native = new NativeDatabase();
        const string setup = "CREATE TABLE p(id INTEGER PRIMARY KEY); CREATE TABLE c(id INTEGER PRIMARY KEY,p REFERENCES p); INSERT INTO p VALUES(1);";
        managed.Execute(setup); native.Execute(setup);
        using var insert = managed.Prepare("INSERT INTO c VALUES(?1,?2)").Statement!;
        void Execute(string sql) { managed.Execute(sql); native.Execute(sql); }
        void Insert(long id, long parent)
        {
            var expected = native.Query($"INSERT INTO c VALUES({id},{parent})");
            insert.Bind(1, id); insert.Bind(2, parent);
            Assert.That(insert.Step(), Is.EqualTo(expected.ExtendedCode == 0 ? ResultCode.Done : (ResultCode)expected.ExtendedCode));
            insert.Reset();
        }
        Insert(1, 9);
        Execute("PRAGMA foreign_keys=ON"); Insert(2, 1);
        Execute("PRAGMA foreign_keys=OFF"); Insert(3, 9);
        Execute("PRAGMA foreign_keys=ON"); Insert(4, 9); Insert(5, 1);
        Execute("PRAGMA foreign_keys=OFF; DROP TABLE p; CREATE TABLE p(id INTEGER PRIMARY KEY); INSERT INTO p VALUES(2); PRAGMA foreign_keys=ON;");
        Insert(6, 2); Insert(7, 1);
        SqlEngineTests.AssertRows(native.Query("SELECT * FROM c ORDER BY id").Rows, managed.Query("SELECT * FROM c ORDER BY id"));
    }

    [TestCase("CREATE TABLE p(id INTEGER PRIMARY KEY); CREATE TABLE c(id INTEGER PRIMARY KEY,p REFERENCES p,n); INSERT INTO p VALUES(1); INSERT INTO c VALUES(1,999,'old'); PRAGMA foreign_keys=ON; BEGIN; INSERT INTO c VALUES(2,1,'new'); UPDATE c SET n='kept' WHERE id=1; COMMIT;", "SELECT * FROM c ORDER BY id")]
    [TestCase("PRAGMA foreign_keys=ON; CREATE TABLE t(id INTEGER PRIMARY KEY,p REFERENCES t); INSERT INTO t VALUES(1,2),(2,1);", "SELECT * FROM t ORDER BY id")]
    [TestCase("PRAGMA foreign_keys=ON; CREATE TABLE p(a TEXT COLLATE NOCASE,b INT); CREATE UNIQUE INDEX pi ON p(b DESC,a); CREATE TABLE c(x,y,FOREIGN KEY(x,y) REFERENCES p(a,b)); INSERT INTO p VALUES('Hello',2); INSERT INTO c VALUES('hello','2');", "SELECT * FROM c")]
    [TestCase("PRAGMA foreign_keys=ON; CREATE TABLE p(a TEXT COLLATE NOCASE,b INT,PRIMARY KEY(b,a)) WITHOUT ROWID; CREATE TABLE c(x,y,z,PRIMARY KEY(z),FOREIGN KEY(x,y) REFERENCES p(a,b)) WITHOUT ROWID; INSERT INTO p VALUES('Hello',2); INSERT INTO c VALUES('hello','2',1); UPDATE c SET y=2 WHERE z=1;", "SELECT * FROM c")]
    [TestCase("PRAGMA foreign_keys=ON; CREATE TABLE p(id INTEGER PRIMARY KEY); CREATE TABLE c(id INTEGER PRIMARY KEY,p REFERENCES p); INSERT INTO p VALUES(1); INSERT INTO c VALUES(1,1); CREATE TRIGGER repair AFTER DELETE ON p BEGIN INSERT INTO p VALUES(old.id); END; DELETE FROM p;", "SELECT * FROM c")]
    [TestCase("PRAGMA foreign_keys=ON; CREATE TABLE p(id INTEGER PRIMARY KEY); CREATE TABLE c(id INTEGER PRIMARY KEY,p REFERENCES p); INSERT INTO p VALUES(1); INSERT INTO c VALUES(1,1); CREATE TRIGGER remove_child AFTER DELETE ON p BEGIN DELETE FROM c WHERE p=old.id; END; DELETE FROM p;", "SELECT * FROM c")]
    public void AffectedRowsAndFinalStatementImageMatchNative(string sql, string query)
    {
        using var managed = Database.Open(":memory:"); using var native = new NativeDatabase();
        native.Execute(sql); managed.Execute(sql);
        SqlEngineTests.AssertRows(native.Query(query).Rows, managed.Query(query));
        Assert.That(managed.Query("PRAGMA integrity_check")[0][0].GetText(), Is.EqualTo("ok"));
    }

    [Test]
    public void ParentKeyFailuresAndStatementUndoKeepDeferredSavepointRecovery()
    {
        const string setup = "PRAGMA foreign_keys=ON; CREATE TABLE p(id INTEGER PRIMARY KEY);" +
            "CREATE TABLE c(id INTEGER PRIMARY KEY,p REFERENCES p);" +
            "CREATE TABLE d(id INTEGER PRIMARY KEY,p REFERENCES p DEFERRABLE INITIALLY DEFERRED);" +
            "INSERT INTO p VALUES(1); INSERT INTO c VALUES(1,1); BEGIN; SAVEPOINT keep;";
        using var managed = Database.Open(":memory:"); using var native = new NativeDatabase();
        managed.Execute(setup); native.Execute(setup);
        foreach (string sql in new[] { "DELETE FROM p", "UPDATE p SET id=2", "INSERT INTO c VALUES(2,9)", "UPDATE c SET p=9" })
        {
            Assert.That(native.Query(sql).ExtendedCode, Is.EqualTo((int)ResultCode.ConstraintForeignKey));
            using var statement = managed.Prepare(sql).Statement!;
            Assert.That(statement.Step(), Is.EqualTo(ResultCode.ConstraintForeignKey));
            SqlEngineTests.AssertRows(native.Query("SELECT * FROM c").Rows, managed.Query("SELECT * FROM c"));
        }
        const string deferred = "INSERT INTO d VALUES(1,9); ROLLBACK TO keep; INSERT INTO d VALUES(2,8);";
        managed.Execute(deferred); native.Execute(deferred);
        using (var commit = managed.Prepare("COMMIT").Statement!) Assert.That(commit.Step(), Is.EqualTo(ResultCode.ConstraintForeignKey));
        Assert.That(native.Query("COMMIT").ExtendedCode, Is.EqualTo((int)ResultCode.ConstraintForeignKey));
        managed.Execute("INSERT INTO p VALUES(8); COMMIT"); native.Execute("INSERT INTO p VALUES(8); COMMIT");
        SqlEngineTests.AssertRows(native.Query("SELECT * FROM d").Rows, managed.Query("SELECT * FROM d"));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void ReturningStatementsValidateCurrentRowsAfterAnotherStatementChangesThem(bool transaction)
    {
        using var db = Database.Open(":memory:"); using var native = new NativeDatabase();
        // Immediate keys must fail before RETURNING (returning1-14.1).
        // The interleaved repair contract needs an explicitly deferred key.
        string setup = "PRAGMA foreign_keys=ON; CREATE TABLE p(id INTEGER PRIMARY KEY);" +
            "CREATE TABLE c(id INTEGER PRIMARY KEY,p REFERENCES p DEFERRABLE INITIALLY DEFERRED); INSERT INTO p VALUES(1);" +
            (transaction ? "BEGIN;" : "");
        db.Execute(setup); native.Execute(setup);
        const string sql = "INSERT INTO c VALUES(1,9) RETURNING id";
        const string repair = "UPDATE c SET p=1 WHERE id=1";
        var expected = native.QueryAcrossMutation(sql, repair);
        Assert.That(expected.ExtendedCode, Is.Zero);
        Assert.That(expected.Rows, Has.Length.EqualTo(1));
        using var insert = db.Prepare(sql).Statement!;
        Assert.That(insert.Step(), Is.EqualTo(ResultCode.Row));
        db.Execute(repair);
        Assert.That(insert.Step(), Is.EqualTo(ResultCode.Done));
        if (transaction) { db.Execute("COMMIT"); native.Execute("COMMIT"); }
        SqlEngineTests.AssertRows(native.Query("SELECT * FROM c").Rows, db.Query("SELECT * FROM c"));
        Assert.That(db.Query("SELECT p FROM c")[0][0].Integer, Is.EqualTo(1));
    }

    [Test]
    public void OneForeignKeyInsertDoesNotMaterializeThousandsOfUnchangedRows()
    {
        using var db = Database.Open(":memory:");
        db.Execute("PRAGMA foreign_keys=ON; CREATE TABLE p(id INTEGER PRIMARY KEY); CREATE TABLE c(id INTEGER PRIMARY KEY,p REFERENCES p); INSERT INTO p VALUES(1); BEGIN IMMEDIATE;");
        using var insert = db.Prepare("INSERT INTO c VALUES(?1,1)").Statement!;
        for (int i = 1; i <= 2048; i++) { insert.Bind(1, i); Assert.That(insert.Step(), Is.EqualTo(ResultCode.Done)); insert.Reset(); }
        insert.Bind(1, 3000);
        long before = GC.GetAllocatedBytesForCurrentThread();
        ResultCode code = insert.Step(); insert.Reset();
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.That(code, Is.EqualTo(ResultCode.Done));
        Assert.That(allocated, Is.LessThan(64_000), "Constraint work should scale with the changed row, not the existing child table.");
        db.Execute("COMMIT");
        Assert.That(db.Query("SELECT count(*) FROM c")[0][0].Integer, Is.EqualTo(2049));
    }
}
