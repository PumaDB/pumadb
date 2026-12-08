using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Storage;
using PumaDB.Tests.Native;
using PumaDB.Values;

namespace PumaDB.Tests;

[TestFixture, NonParallelizable]
public sealed class SqlEngineTests
{
    private static Database Memory(bool foreignKeys = false) => Database.Open(":memory:", new() { ForeignKeys = foreignKeys, Storage = new() { Durability = Durability.Normal } });

    [TestCase("CREATE TABLE t(id INTEGER PRIMARY KEY, value TEXT); INSERT INTO t VALUES(1,'one'),(2,'two'); UPDATE t SET value=value||'!' WHERE id=2; DELETE FROM t WHERE id=1;", "SELECT id,value FROM t")]
    [TestCase("CREATE TABLE t(a INTEGER,b TEXT DEFAULT 'x',c INT GENERATED ALWAYS AS(a*2) STORED); INSERT INTO t(a) VALUES(3),(4);", "SELECT a,b,c FROM t ORDER BY a DESC")]
    [TestCase("CREATE TABLE t(id INTEGER PRIMARY KEY AUTOINCREMENT,x); INSERT INTO t(x) VALUES(10),(20); DELETE FROM t WHERE id=2; INSERT INTO t(x) VALUES(30);", "SELECT * FROM t ORDER BY id")]
    [TestCase("CREATE TABLE t(a TEXT COLLATE NOCASE,b INT,PRIMARY KEY(a,b)) WITHOUT ROWID; INSERT INTO t VALUES('b',2),('A',1);", "SELECT * FROM t ORDER BY a,b")]
    [TestCase("CREATE TABLE t(id INTEGER PRIMARY KEY,v TEXT UNIQUE); INSERT INTO t VALUES(1,'a'); INSERT INTO t VALUES(2,'a') ON CONFLICT(v) DO UPDATE SET id=excluded.id;", "SELECT * FROM t")]
    [TestCase("CREATE TABLE t(a INT UNIQUE,b TEXT); INSERT INTO t VALUES(1,'old'); INSERT OR REPLACE INTO t VALUES(1,'new'); INSERT OR IGNORE INTO t VALUES(1,'ignored');", "SELECT * FROM t")]
    [TestCase("CREATE TABLE t(a INT,b TEXT); INSERT INTO t VALUES(1,'a'),(2,'b'); CREATE INDEX ix ON t(b DESC) WHERE a>1;", "SELECT * FROM t WHERE a=2")]
    [TestCase("CREATE TABLE t(a INT,b INT); INSERT INTO t VALUES(1,2),(2,4),(3,6);", "SELECT count(*),sum(b),avg(b),min(a),max(b) FROM t WHERE a>1")]
    [TestCase("CREATE TABLE t(a TEXT); INSERT INTO t VALUES('a'),('b'),('a');", "SELECT a,count(*) FROM t GROUP BY a ORDER BY a")]
    [TestCase("CREATE TABLE t(a INT); CREATE TABLE u(a INT,b TEXT); INSERT INTO t VALUES(1),(2); INSERT INTO u VALUES(2,'two');", "SELECT t.a,u.b FROM t LEFT JOIN u ON t.a=u.a ORDER BY t.a")]
    [TestCase("CREATE TABLE t(a INT,b INT); CREATE TABLE u(a INT,b INT); INSERT INTO t VALUES(1,1),(2,2); INSERT INTO u VALUES(2,99); UPDATE t SET b=u.b FROM u WHERE t.a=u.a;", "SELECT * FROM t ORDER BY a")]
    [TestCase("CREATE TABLE t(a INT); CREATE TABLE audit(a INT); CREATE TRIGGER tr AFTER INSERT ON t BEGIN INSERT INTO audit VALUES(new.a); END; INSERT INTO t VALUES(5),(6);", "SELECT * FROM audit ORDER BY a")]
    [TestCase("PRAGMA foreign_keys=ON; CREATE TABLE p(a INTEGER PRIMARY KEY); CREATE TABLE c(b INT REFERENCES p(a) ON DELETE CASCADE); INSERT INTO p VALUES(1); INSERT INTO c VALUES(1); DELETE FROM p;", "SELECT count(*) FROM c")]
    [TestCase("CREATE TABLE t(a INT,b TEXT); INSERT INTO t VALUES(1,'x'); ALTER TABLE t ADD COLUMN c INT DEFAULT 9; ALTER TABLE t RENAME COLUMN b TO value;", "SELECT * FROM t")]
    public void ManagedSqlMatchesNative(string setup, string query)
    {
        using var managed = Memory(); using var native = new NativeDatabase();
        native.Execute(setup); managed.Execute(setup);
        AssertRows(native.Query(query).Rows, managed.Query(query));
    }

    [Test]
    public void StatementBindingResetTailColumnLifetimeAndStrictClose()
    {
        using var db = Memory();
        db.Execute("CREATE TABLE t(id INTEGER PRIMARY KEY,value TEXT);");
        var prepared = db.Prepare("INSERT INTO t VALUES(?1,:value); SELECT 1;");
        Assert.That(prepared.Code, Is.EqualTo(ResultCode.Ok));
        Assert.That(prepared.ConsumedUtf8Bytes, Is.EqualTo("INSERT INTO t VALUES(?1,:value);".Length));
        using var insert = prepared.Statement!;
        Assert.That(insert.ParameterCount, Is.EqualTo(2)); Assert.That(insert.GetParameterName(2), Is.EqualTo(":value"));
        for (int i = 1; i <= 3; i++)
        {
            Assert.That(insert.Bind(1, i), Is.EqualTo(ResultCode.Ok)); insert.BindText(2, "value" + i);
            Assert.That(insert.Step(), Is.EqualTo(ResultCode.Done), db.LastError?.Message); Assert.That(insert.Reset(), Is.EqualTo(ResultCode.Ok));
        }
        using var select = db.Prepare("SELECT value FROM t WHERE id=?1").Statement!;
        Assert.That(select.ColumnCount, Is.EqualTo(1)); select.Bind(1, 2);
        Assert.That(select.Step(), Is.EqualTo(ResultCode.Row)); Assert.That(select.GetText(0), Is.EqualTo("value2"));
        Assert.That(select.GetColumnType(0), Is.EqualTo(ColumnType.Text));
        Assert.That(db.TryClose(), Is.EqualTo(ResultCode.Busy));
        Assert.That(select.Step(), Is.EqualTo(ResultCode.Done)); Assert.Throws<InvalidOperationException>(() => select.GetInt64(0));
        insert.Dispose(); select.Dispose(); Assert.That(db.TryClose(), Is.EqualTo(ResultCode.Ok));
    }

    [Test]
    public void ConstraintAbortRollsBackOnlyStatementAndSavepointUndoSurvives()
    {
        using var db = Memory(); db.Execute("CREATE TABLE t(a INTEGER PRIMARY KEY,b TEXT UNIQUE); BEGIN; INSERT INTO t VALUES(1,'one'); SAVEPOINT s;");
        using var bad = db.Prepare("INSERT INTO t VALUES(2,'two'),(3,'one')").Statement!;
        Assert.That(bad.Step(), Is.EqualTo(ResultCode.ConstraintUnique));
        Assert.That(bad.Reset(), Is.EqualTo(ResultCode.ConstraintUnique));
        Assert.That(db.Query("SELECT count(*) FROM t")[0][0].ToInteger(), Is.EqualTo(1));
        db.Execute("INSERT INTO t VALUES(2,'two'); ROLLBACK TO s; RELEASE s; COMMIT;");
        Assert.That(db.AutoCommit, Is.True); Assert.That(db.Query("SELECT count(*) FROM t")[0][0].ToInteger(), Is.EqualTo(1));
    }

    [Test]
    public void DeferredForeignKeyFailureLeavesTransactionRepairable()
    {
        using var db = Memory(true);
        db.Execute("CREATE TABLE p(a INTEGER PRIMARY KEY); CREATE TABLE c(a INT REFERENCES p(a) DEFERRABLE INITIALLY DEFERRED); BEGIN; INSERT INTO c VALUES(7);");
        using (var commit = db.Prepare("COMMIT").Statement!) Assert.That(commit.Step(), Is.EqualTo(ResultCode.ConstraintForeignKey));
        Assert.That(db.AutoCommit, Is.False);
        db.Execute("INSERT INTO p VALUES(7); COMMIT;"); Assert.That(db.AutoCommit, Is.True);
    }

    [Test]
    public void StrictConstraintsAndReturningHaveCorrectErrorAndRows()
    {
        using var db = Memory(); db.Execute("CREATE TABLE t(id INTEGER PRIMARY KEY,a INT NOT NULL CHECK(a>0)) STRICT;");
        Assert.That(db.Query("INSERT INTO t(a) VALUES(4),(5) RETURNING id,a").Select(r => r[0].ToInteger()), Is.EqualTo(new long[] { 1, 2 }));
        using var bad = db.Prepare("INSERT INTO t(a) VALUES('abc')").Statement!;
        Assert.That(bad.Step(), Is.EqualTo(ResultCode.ConstraintDatatype));
        Assert.That(db.Query("SELECT count(*) FROM t")[0][0].ToInteger(), Is.EqualTo(2));
    }

    [TestCase(Durability.Normal), TestCase(Durability.Full)]
    public void PersistentManagedSqlReopensInNativeAndNativeChangesReprepare(Durability mode)
    {
        string directory = StorageTests.NewDirectory(); string path = Path.Combine(directory, "db");
        try
        {
            using (var db = Database.Open(path, new() { Storage = new() { Durability = mode } }))
            {
                db.Execute("CREATE TABLE t(id INTEGER PRIMARY KEY,name TEXT UNIQUE); INSERT INTO t VALUES(1,'one'),(2,'two');");
                using var select = db.Prepare("SELECT * FROM t WHERE id=?1").Statement!; select.Bind(1, 1);
                Assert.That(select.Step(), Is.EqualTo(ResultCode.Row)); select.Reset();
                using (var native = new StorageTests.NativeChild(path)) native.Run("ALTER TABLE t ADD COLUMN extra INT DEFAULT 9; UPDATE t SET name='native' WHERE id=1;");
                Assert.That(select.Step(), Is.EqualTo(ResultCode.Row), db.LastError?.Message);
                Assert.That(select.ColumnCount, Is.EqualTo(3)); Assert.That(select.GetText(1), Is.EqualTo("native")); Assert.That(select.GetInt64(2), Is.EqualTo(9)); select.Reset();
                db.Execute("UPDATE t SET extra=10 WHERE id=2;");
            }
            using var oracle = new NativeDatabase(path);
            Assert.That(oracle.Query("PRAGMA integrity_check").Rows[0][0].Text, Is.EqualTo("ok"));
            Assert.That(oracle.Query("SELECT extra FROM t WHERE id=2").Rows[0][0].Integer, Is.EqualTo(10));
        }
        finally { Directory.Delete(directory, true); }
    }

    internal static void AssertRows(NativeValue[][] expected, IReadOnlyList<SqlValue[]> actual)
    {
        Assert.That(actual.Count, Is.EqualTo(expected.Length));
        for (int r = 0; r < expected.Length; r++)
        {
            Assert.That(actual[r].Length, Is.EqualTo(expected[r].Length));
            for (int c = 0; c < expected[r].Length; c++)
            {
                NativeValue n = expected[r][c]; SqlValue m = actual[r][c];
                Assert.That(m.Type, Is.EqualTo(n.StorageClass switch { 1 => StorageClass.Integer, 2 => StorageClass.Real, 3 => StorageClass.Text, 4 => StorageClass.Blob, _ => StorageClass.Null }), $"row{r}col{c}");
                if (n.StorageClass == 1) Assert.That(m.Integer, Is.EqualTo(n.Integer));
                if (n.StorageClass == 2) Assert.That(m.Real, Is.EqualTo(n.Real).Within(1e-12));
                if (n.StorageClass == 3) Assert.That(m.GetText(), Is.EqualTo(n.Text ?? System.Text.Encoding.UTF8.GetString(n.Utf8!)));
                if (n.StorageClass == 4) Assert.That(m.Bytes.ToArray(), Is.EqualTo(n.Blob));
            }
        }
    }
}
