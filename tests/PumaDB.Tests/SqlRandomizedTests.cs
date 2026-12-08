using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Storage;
using PumaDB.Tests.Native;
using PumaDB.Values;

namespace PumaDB.Tests;

[TestFixture, NonParallelizable, Category("Interop")]
public sealed class SqlRandomizedTests
{
    [TestCase(731, false, Durability.Normal), TestCase(732, true, Durability.Normal)]
    [TestCase(993, false, Durability.Full), TestCase(994, true, Durability.Full)]
    public void IndexedCrudAndNestedSavepointHistoriesMatchNative(int seed, bool withoutRowid, Durability mode)
    {
        string directory = Path.Combine(Path.GetTempPath(), "pumadb-sql-history-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(directory);
        string managedPath = Path.Combine(directory, "managed.db"), nativePath = Path.Combine(directory, "native.db");
        try
        {
            using (var managed = Database.Open(managedPath, new() { Storage = new() { PageSize = 512, CachePages = 2, UndoMemoryBytes = 1024, AutoCheckpointPages = 0, Durability = mode } }))
            using (var native = new NativeDatabase(nativePath))
            {
                native.Execute($"PRAGMA page_size=512; PRAGMA journal_mode=WAL; PRAGMA synchronous={(mode == Durability.Full ? "FULL" : "NORMAL")}; PRAGMA wal_autocheckpoint=0;");
                string schema = withoutRowid
                    ? "CREATE TABLE t(k TEXT COLLATE NOCASE,n INTEGER,u TEXT COLLATE NOCASE UNIQUE,v INTEGER CHECK(v>=0),b BLOB,PRIMARY KEY(k DESC,n)) WITHOUT ROWID;"
                    : "CREATE TABLE t(id INTEGER PRIMARY KEY,u TEXT COLLATE NOCASE UNIQUE,v INTEGER CHECK(v>=0),b BLOB);";
                schema += "CREATE INDEX iv ON t(v DESC,u) WHERE v%2=0; CREATE INDEX ie ON t(length(b),v);";
                managed.Execute(schema); native.Execute(schema);
                var random = new Random(seed); var history = new List<string>();
                for (int batch = 0; batch < 8; batch++)
                {
                    Pair("BEGIN"); Pair("SAVEPOINT outer_s");
                    for (int step = 0; step < 24; step++)
                    {
                        if (step == 8) Pair("SAVEPOINT inner_s");
                        if (step == 16) { Pair(batch % 2 == 0 ? "ROLLBACK TO inner_s" : "RELEASE inner_s"); if (batch % 2 == 0) Pair("RELEASE inner_s"); }
                        string conflict = new[] { "", "OR IGNORE ", "OR REPLACE ", "OR FAIL " }[random.Next(4)];
                        int id = random.Next(1, 25), v = random.Next(-1, 13); string u = "'" + (random.Next(2) == 0 ? "U" : "u") + random.Next(18) + "'";
                        string blob = "X'" + new string('a', random.Next(5) == 0 ? 1800 : random.Next(0, 50) * 2) + "'";
                        string key = "'k" + random.Next(9) + "'", condition = withoutRowid ? $"k={key} AND n={id % 3}" : $"id={id}";
                        string tuple = withoutRowid ? $"({key},{id % 3},{u},{v},{blob})" : $"({id},{u},{v},{blob})";
                        string sql = random.Next(7) switch
                        {
                            0 => $"INSERT {conflict}INTO t VALUES{tuple}",
                            1 => $"UPDATE {conflict}t SET u={u},v={v},b={blob} WHERE {condition}",
                            2 => $"DELETE FROM t WHERE {condition}",
                            3 => $"UPDATE {conflict}t SET v=v+1 WHERE v%3={id % 3}",
                            4 => $"INSERT {conflict}INTO t VALUES{tuple},{tuple}",
                            5 => withoutRowid ? $"UPDATE {conflict}t SET k='k{id % 9}',n={v % 3} WHERE {condition}" : $"UPDATE {conflict}t SET id={random.Next(1, 25)} WHERE {condition}",
                            _ => $"INSERT INTO t VALUES{tuple} ON CONFLICT(u) DO UPDATE SET v=excluded.v,b=excluded.b"
                        };
                        Pair(sql, true); Snapshot();
                    }
                    if (batch % 3 == 0) Pair("ROLLBACK TO outer_s");
                    Pair("RELEASE outer_s"); Pair(batch % 4 == 0 ? "ROLLBACK" : "COMMIT"); Snapshot();
                }
                Assert.That(managed.Query("PRAGMA integrity_check")[0][0].GetText(), Is.EqualTo("ok"));
                void Pair(string sql, bool checkChanges = false)
                {
                    history.Add(sql); NativeResult expected = native.Query(sql); var (code, rows) = Execute(managed, sql);
                    string context = $"seed={seed}, WR={withoutRowid}; statement {history.Count}: {sql}\n" + string.Join("\n", history.TakeLast(15));
                    Assert.That((int)code, Is.EqualTo(expected.ExtendedCode), context + " native=" + expected.Error + " managed=" + managed.LastError?.Message);
                    Assert.That(managed.AutoCommit, Is.EqualTo(expected.AutoCommit), context);
                    SqlEngineTests.AssertRows(expected.Rows, rows);
                    if (checkChanges)
                    {
                        Assert.That(managed.Changes, Is.EqualTo(expected.Changes), context + " changes");
                        Assert.That(managed.LastInsertRowId, Is.EqualTo(expected.LastInsertRowId), context + " last rowid");
                    }
                }
                void Snapshot()
                {
                    string query = withoutRowid ? "SELECT k,n,u,v,b FROM t ORDER BY k,n" : "SELECT id,u,v,b FROM t ORDER BY id";
                    try { SqlEngineTests.AssertRows(native.Query(query).Rows, managed.Query(query)); }
                    catch (AssertionException) { TestContext.Error.WriteLine(string.Join("\n", history)); throw; }
                }
            }
            using (var oracle = new NativeDatabase(managedPath))
                Assert.That(oracle.Query("PRAGMA integrity_check").Rows.Select(r => r[0].Text), Is.EqualTo(new[] { "ok" }));
        }
        finally { Directory.Delete(directory, true); }
    }

    [Test]
    public void UpdateReplaceRemovesEveryConflictingUniqueRow()
    {
        using var managed = Database.Open(":memory:"); using var native = new NativeDatabase();
        const string setup = "CREATE TABLE t(id INTEGER PRIMARY KEY,b TEXT UNIQUE,c TEXT UNIQUE); INSERT INTO t VALUES(1,'a','x'),(2,'b','y'),(3,'c','z');";
        native.Execute(setup); managed.Execute(setup);
        const string sql = "UPDATE OR REPLACE t SET b='b',c='z' WHERE id=1";
        NativeResult expected = native.Query(sql); var result = Execute(managed, sql);
        Assert.That(result.Code, Is.EqualTo(ResultCode.Ok)); Assert.That(managed.Changes, Is.EqualTo(expected.Changes));
        SqlEngineTests.AssertRows(native.Query("SELECT * FROM t ORDER BY id").Rows, managed.Query("SELECT * FROM t ORDER BY id"));
        Assert.That(managed.Query("PRAGMA integrity_check")[0][0].GetText(), Is.EqualTo("ok"));
    }

    [TestCase(false), TestCase(true)]
    public void StatementAbortDoesNotCountPrimaryWritesButPreservesTriggerChangeAccounting(bool trigger)
    {
        using var managed = Database.Open(":memory:"); using var native = new NativeDatabase();
        string setup = "CREATE TABLE t(a INTEGER PRIMARY KEY,b UNIQUE); CREATE TABLE audit(a);";
        if (trigger) setup += "CREATE TRIGGER tr AFTER INSERT ON t BEGIN INSERT INTO audit VALUES(new.a); END;";
        setup += "INSERT INTO t VALUES(1,1);"; managed.Execute(setup); native.Execute(setup);
        const string failure = "INSERT INTO t VALUES(2,2),(3,1)"; var expected = native.Query(failure); var actual = Execute(managed, failure);
        Assert.That((int)actual.Code, Is.EqualTo(expected.ExtendedCode));
        Assert.That(managed.LastInsertRowId, Is.EqualTo(expected.LastInsertRowId));
        Assert.That(managed.TotalChanges, Is.EqualTo(native.Query("SELECT total_changes()").Rows[0][0].Integer));
        SqlEngineTests.AssertRows(native.Query("SELECT * FROM audit ORDER BY a").Rows, managed.Query("SELECT * FROM audit ORDER BY a"));
    }


    [TestCase("UPDATE OR REPLACE t SET id=id+1")]
    [TestCase("UPDATE OR REPLACE t SET u='b' WHERE id<=2")]
    [TestCase("UPDATE OR REPLACE t SET id=3-id WHERE id<3")]
    [TestCase("UPDATE OR IGNORE t SET id=id+1")]
    [TestCase("UPDATE OR REPLACE t SET u='b'")]
    public void MultirowUpdateRestoresQueuedRowidsAfterReplace(string command)
    {
        using var managed = Database.Open(":memory:"); using var native = new NativeDatabase();
        const string setup = "CREATE TABLE t(id INTEGER PRIMARY KEY,u TEXT UNIQUE);INSERT INTO t VALUES(1,'a'),(2,'b'),(3,'c');";
        managed.Execute(setup); native.Execute(setup); var expected = native.Query(command); var actual = Execute(managed, command);
        Assert.That((int)actual.Code, Is.EqualTo(expected.ExtendedCode)); Assert.That(managed.Changes, Is.EqualTo(expected.Changes));
        SqlEngineTests.AssertRows(native.Query("SELECT * FROM t ORDER BY id").Rows, managed.Query("SELECT * FROM t ORDER BY id"));
    }

    [TestCase(false), TestCase(true)]
    public void TriggerChangesToQueuedRowsAreVisibleToLaterUpdateOrDelete(bool delete)
    {
        using var managed = Database.Open(":memory:"); using var native = new NativeDatabase();
        string setup = "CREATE TABLE t(id INTEGER PRIMARY KEY,v);CREATE TABLE audit(id,v);INSERT INTO t VALUES(1,10),(2,20),(3,30);";
        setup += delete
            ? "CREATE TRIGGER tr AFTER DELETE ON t WHEN old.id=1 BEGIN DELETE FROM t WHERE id=2; END; CREATE TRIGGER ta AFTER DELETE ON t BEGIN INSERT INTO audit VALUES(old.id,old.v); END;"
            : "CREATE TRIGGER tr AFTER UPDATE ON t WHEN new.id=1 BEGIN UPDATE t SET v=100 WHERE id=2; END; CREATE TRIGGER ta AFTER UPDATE ON t BEGIN INSERT INTO audit VALUES(new.id,new.v); END;";
        managed.Execute(setup); native.Execute(setup); string command = delete ? "DELETE FROM t" : "UPDATE t SET v=v+1";
        var expected = native.Query(command); var actual = Execute(managed, command);
        Assert.That((int)actual.Code, Is.EqualTo(expected.ExtendedCode)); Assert.That(managed.Changes, Is.EqualTo(expected.Changes));
        SqlEngineTests.AssertRows(native.Query("SELECT * FROM t ORDER BY id").Rows, managed.Query("SELECT * FROM t ORDER BY id"));
        SqlEngineTests.AssertRows(native.Query("SELECT * FROM audit ORDER BY id,v").Rows, managed.Query("SELECT * FROM audit ORDER BY id,v"));
    }

    [Test]
    public void ForeignKeyFailureAtStatementEndPreservesNativeChangeCounters()
    {
        using var managed = Database.Open(":memory:"); using var native = new NativeDatabase();
        const string setup = "PRAGMA foreign_keys=ON;CREATE TABLE p(a INTEGER PRIMARY KEY);CREATE TABLE c(a REFERENCES p(a));INSERT INTO p VALUES(1);";
        managed.Execute(setup); native.Execute(setup); var expected = native.Query("INSERT INTO c VALUES(1),(99)"); var actual = Execute(managed, "INSERT INTO c VALUES(1),(99)");
        Assert.That((int)actual.Code, Is.EqualTo(expected.ExtendedCode)); Assert.That(managed.Changes, Is.EqualTo(expected.Changes));
        Assert.That(managed.TotalChanges, Is.EqualTo(native.Query("SELECT total_changes()").Rows[0][0].Integer));
        Assert.That(managed.LastInsertRowId, Is.EqualTo(expected.LastInsertRowId));
    }


    [TestCase("INSERT OR IGNORE INTO t(u) VALUES('a')")]
    [TestCase("INSERT INTO t(u) VALUES('a') ON CONFLICT(u) DO NOTHING")]
    [TestCase("INSERT INTO t(u) VALUES('a') ON CONFLICT(u) DO UPDATE SET u=excluded.u")]
    [TestCase("INSERT OR FAIL INTO t(u) VALUES('b'),('a')")]
    [TestCase("INSERT OR IGNORE INTO t(id,u) VALUES(1000,'a')")]
    public void AutoincrementReservationAndFailedStatementSequenceWritesMatchNative(string command)
    {
        using var managed = Database.Open(":memory:"); using var native = new NativeDatabase();
        const string setup = "CREATE TABLE t(id INTEGER PRIMARY KEY AUTOINCREMENT,u TEXT UNIQUE);INSERT INTO t(u)VALUES('a');";
        managed.Execute(setup); native.Execute(setup); var expected = native.Query(command); var actual = Execute(managed, command);
        Assert.That((int)actual.Code, Is.EqualTo(expected.ExtendedCode));
        Assert.That(managed.LastInsertRowId, Is.EqualTo(expected.LastInsertRowId)); Assert.That(managed.Changes, Is.EqualTo(expected.Changes));
        SqlEngineTests.AssertRows(native.Query("SELECT * FROM sqlite_sequence").Rows, managed.Query("SELECT * FROM sqlite_sequence"));
        managed.Execute("INSERT INTO t(u)VALUES('c')"); native.Execute("INSERT INTO t(u)VALUES('c')");
        SqlEngineTests.AssertRows(native.Query("SELECT * FROM t ORDER BY id").Rows, managed.Query("SELECT * FROM t ORDER BY id"));
    }

    [Test]
    public void WithoutRowidSecondaryIndexRepeatsPrimaryColumnWithDifferentCollation()
    {
        string path = Path.Combine(Path.GetTempPath(), "pumadb-wr-collation-" + Guid.NewGuid().ToString("N") + ".db");
        try
        {
            using (var managed = Database.Open(path, new() { Storage = new() { Durability = Durability.Normal } }))
            {
                managed.Execute("CREATE TABLE w(k TEXT COLLATE NOCASE,n INT,v,PRIMARY KEY(k DESC,n))WITHOUT ROWID;CREATE INDEX ix ON w(k COLLATE BINARY);INSERT INTO w VALUES('a',1,10),('B',2,20),('z',3,30);");
            }
            using var native = new NativeDatabase(path);
            Assert.That(native.Query("PRAGMA index_xinfo(ix)").Rows.Length, Is.EqualTo(3));
            Assert.That(native.Query("PRAGMA integrity_check").Rows.Select(r => r[0].Text), Is.EqualTo(new[] { "ok" }));
            Assert.That(native.Query("SELECT v FROM w INDEXED BY ix WHERE k COLLATE BINARY='a' AND n=1").Rows[0][0].Integer, Is.EqualTo(10));
            native.Execute("UPDATE w SET v=100 WHERE k='a';");
        }
        finally { foreach (string suffix in new[] { "", "-wal", "-shm" }) File.Delete(path + suffix); }
    }

    private static (ResultCode Code, List<SqlValue[]> Rows) Execute(Database database, string sql)
    {
        PrepareResult prepared = database.Prepare(sql); var rows = new List<SqlValue[]>();
        if (prepared.Code != ResultCode.Ok) return (prepared.Code, rows);
        using Statement? statement = prepared.Statement;
        if (statement is null) return (ResultCode.Ok, rows);
        ResultCode code;
        while ((code = statement.Step()) == ResultCode.Row)
        {
            var row = new SqlValue[statement.ColumnCount]; for (int i = 0; i < row.Length; i++) row[i] = statement.CopyValue(i); rows.Add(row);
        }
        return (code == ResultCode.Done ? ResultCode.Ok : code, rows);
    }
}
