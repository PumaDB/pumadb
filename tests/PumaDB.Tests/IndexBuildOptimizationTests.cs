using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Storage;
using PumaDB.Tests.Native;

namespace PumaDB.Tests;

[TestFixture, NonParallelizable]
public sealed class IndexBuildOptimizationTests
{
    private static DatabaseOptions Options => new()
    {
        Storage = new() { Durability = Durability.Normal, AutoCheckpointPages = 0, CachePages = 2 }
    };

    [TestCase("UTF-8", 512), TestCase("UTF-16le", 512), TestCase("UTF-16be", 512)]
    [TestCase("UTF-8", 4096), TestCase("UTF-16le", 4096), TestCase("UTF-16be", 4096)]
    public void ShuffledIndexBuildsAndReindexKeepCollationsNullsDefaultsAndRealAffinity(string encoding, int pageSize)
    {
        string path = Path.Combine(Path.GetTempPath(), "pumadb-index-build-" + Guid.NewGuid().ToString("N") + ".db");
        try
        {
            using var reference = new NativeDatabase();
            string setup = $"PRAGMA encoding='{encoding}'; PRAGMA page_size={pageSize}; CREATE TABLE t(id INTEGER PRIMARY KEY,k TEXT COLLATE NOCASE,v REAL)";
            reference.Execute(setup);
            using (var seed = new NativeDatabase(path))
            {
                seed.Execute(setup + "; PRAGMA journal_mode=WAL; PRAGMA synchronous=NORMAL; BEGIN");
                for (int i = 1; i <= 251; i++)
                {
                    int shuffled = i * 197 % 251;
                    string key = (i % 2 == 0 ? "ÄX" : "Äx") + (shuffled % 17);
                    if (i == 127) key = new string('z', 3000) + "界";
                    NativeValue[] values = [NativeValue.From(i), i % 13 == 0 ? NativeValue.Null : NativeValue.From(key),
                        i % 19 == 0 ? NativeValue.Null : NativeValue.From(shuffled)];
                    Assert.That(seed.Query("INSERT INTO t VALUES(?1,?2,?3)", values).ResultCode, Is.Zero);
                    Assert.That(reference.Query("INSERT INTO t VALUES(?1,?2,?3)", values).ResultCode, Is.Zero);
                }
                seed.Execute("COMMIT; PRAGMA wal_checkpoint(TRUNCATE)");
            }
            string[] statements =
            [
                "CREATE INDEX ix_text ON t(k DESC,v,id)",
                "CREATE UNIQUE INDEX ix_real ON t(v DESC)",
                "ALTER TABLE t ADD COLUMN c TEXT DEFAULT 'old'",
                "CREATE INDEX ix_defaults ON t(c,k COLLATE BINARY DESC,v)",
                "CREATE INDEX ix_expression ON t(lower(k),v DESC) WHERE v IS NOT NULL",
                "REINDEX ix_text", "REINDEX ix_real", "REINDEX ix_defaults", "REINDEX ix_expression"
            ];
            using (var managed = Database.Open(path, Options))
                foreach (string sql in statements) { managed.Execute(sql); reference.Execute(sql); }
            using var reopened = new NativeDatabase(path);
            foreach (string query in new[]
            {
                "SELECT id,k,v,c FROM t INDEXED BY ix_text ORDER BY k DESC,v,id",
                "SELECT id,k,v,c FROM t INDEXED BY ix_real ORDER BY v DESC,id",
                "SELECT id,k,v,c FROM t INDEXED BY ix_defaults ORDER BY c,k COLLATE BINARY DESC,v,id",
                "SELECT id,k,v,c FROM t INDEXED BY ix_expression WHERE v IS NOT NULL ORDER BY lower(k),v DESC,id",
                "PRAGMA integrity_check"
            }) EqualRows(reopened.Query(query), reference.Query(query), query);
        }
        finally { foreach (string suffix in new[] { "", "-wal", "-shm" }) File.Delete(path + suffix); }
    }

    [Test]
    public void UniqueBuildFailureRollsBackOnlyItsStatementAndPreservesExistingIndexes()
    {
        using var managed = Database.Open(":memory:", Options);
        using var native = new NativeDatabase();
        const string setup = "CREATE TABLE t(id INTEGER PRIMARY KEY,k TEXT COLLATE NOCASE); " +
            "INSERT INTO t VALUES(1,'one'),(2,'two'),(3,NULL),(4,NULL); CREATE INDEX ix ON t(k); " +
            "BEGIN; INSERT INTO t VALUES(5,'ONE')";
        managed.Execute(setup); native.Execute(setup);
        const string failing = "CREATE UNIQUE INDEX ux ON t(k)";
        EngineException error = Assert.Throws<EngineException>(() => managed.Execute(failing))!;
        NativeResult nativeError = native.Query(failing);
        Assert.That((int)error.Code, Is.EqualTo(nativeError.ExtendedCode));
        Assert.That(managed.AutoCommit, Is.False);
        Assert.That(managed.Query("SELECT name FROM sqlite_schema WHERE name='ux'"), Is.Empty);
        Assert.That(managed.Query("SELECT id FROM t ORDER BY id").Select(row => row[0].Integer), Is.EqualTo(new long[] { 1, 2, 3, 4, 5 }));
        managed.Execute("DELETE FROM t WHERE id=5; CREATE UNIQUE INDEX ux ON t(k); REINDEX ux; COMMIT");
        native.Execute("DELETE FROM t WHERE id=5; CREATE UNIQUE INDEX ux ON t(k); REINDEX ux; COMMIT");
        Assert.That(managed.Query("PRAGMA integrity_check")[0][0].GetText(), Is.EqualTo("ok"));
        Assert.That(managed.Query("SELECT id FROM t ORDER BY k,id").Select(row => row[0].Integer),
            Is.EqualTo(native.Query("SELECT id FROM t ORDER BY k,id").Rows.Select(row => row[0].Integer)));
    }

    [TestCase(false), TestCase(true)]
    public void IntegerFirstSorterHandlesSignedBoundariesTiesAndUniqueFailures(bool descending)
    {
        using var managed = Database.Open(":memory:", Options);
        using var native = new NativeDatabase();
        string order = descending ? "DESC" : "ASC";
        string setup = "CREATE TABLE t(id INTEGER PRIMARY KEY,v INT,k TEXT COLLATE NOCASE); " +
            "INSERT INTO t VALUES(1,9223372036854775807,'z'),(2,-9223372036854775808,'a')," +
            "(3,0,'b'),(4,1,'c'),(5,-1,'d'),(6,-9223372036854775808,'A')," +
            "(7,9007199254740993,'x'),(8,9007199254740992,'y'); " +
            $"CREATE INDEX ix ON t(v {order},k DESC); REINDEX ix";
        managed.Execute(setup); native.Execute(setup);
        const string failing = "CREATE UNIQUE INDEX ux ON t(v)";
        Assert.That((int)Assert.Throws<EngineException>(() => managed.Execute(failing))!.Code,
            Is.EqualTo(native.Query(failing).ExtendedCode));
        string path = Path.Combine(Path.GetTempPath(), "pumadb-index-integer-" + Guid.NewGuid().ToString("N") + ".db");
        try
        {
            File.WriteAllBytes(path, managed.Serialize());
            using var reopened = new NativeDatabase(path);
            string query = $"SELECT id,v,k FROM t INDEXED BY ix ORDER BY v {order},k DESC,id";
            EqualRows(reopened.Query(query), native.Query(query), query);
            Assert.That(reopened.Query("PRAGMA integrity_check").Rows[0][0].Text, Is.EqualTo("ok"));
        }
        finally { foreach (string suffix in new[] { "", "-wal", "-shm" }) File.Delete(path + suffix); }
    }

    [TestCase(false), TestCase(true)]
    public void ShuffledIntegerPrefixRunsKeepCompleteSuffixOrderAndUniqueRollback(bool descending)
    {
        using var managed = Database.Open(":memory:", Options);
        using var native = new NativeDatabase();
        const string schema = "PRAGMA page_size=512; CREATE TABLE t(id INTEGER PRIMARY KEY,v INT,k TEXT)";
        managed.Execute(schema); native.Execute(schema);
        long[] values = [long.MinValue, -9007199254740993, -9007199254740992, -1, 0, 1,
            9007199254740992, 9007199254740993, long.MaxValue];
        string[] texts = ["NULL", "'a'", "'A'", "'b'", "'B'", "'é'", "'É'"];
        string rows = string.Join(',', Enumerable.Range(1, 1009).Select(i =>
            $"({i},{values[(i * 197) % values.Length]},{texts[(i * 53) % texts.Length]})"));
        string setup = "INSERT INTO t VALUES" + rows;
        managed.Execute(setup); native.Execute(setup);
        string order = descending ? "DESC" : "ASC";
        string index = $"CREATE INDEX ix ON t(v {order},k COLLATE NOCASE DESC,id DESC)";
        managed.Execute(index); native.Execute(index);
        managed.Execute("BEGIN"); native.Execute("BEGIN");
        const string failing = "CREATE UNIQUE INDEX ux ON t(v)";
        Assert.That((int)Assert.Throws<EngineException>(() => managed.Execute(failing))!.Code,
            Is.EqualTo(native.Query(failing).ExtendedCode));
        Assert.That(managed.AutoCommit, Is.False);
        managed.Execute("REINDEX ix; COMMIT"); native.Execute("REINDEX ix; COMMIT");
        string path = Path.Combine(Path.GetTempPath(), "pumadb-index-prefix-" + Guid.NewGuid().ToString("N") + ".db");
        try
        {
            File.WriteAllBytes(path, managed.Serialize());
            using var reopened = new NativeDatabase(path);
            string query = $"SELECT id,v,k FROM t INDEXED BY ix ORDER BY v {order},k COLLATE NOCASE DESC,id DESC";
            EqualRows(reopened.Query(query), native.Query(query), query);
            Assert.That(reopened.Query("PRAGMA integrity_check").Rows[0][0].Text, Is.EqualTo("ok"));
            Assert.That(reopened.Query("SELECT name FROM sqlite_schema WHERE name='ux'").Rows, Is.Empty);
        }
        finally { foreach (string suffix in new[] { "", "-wal", "-shm" }) File.Delete(path + suffix); }
    }

    [TestCase(false), TestCase(true)]
    public void GeneralBuildPathPreservesGeneratedColumnsAndWithoutRowidSuffixes(bool withoutRowid)
    {
        using var managed = Database.Open(":memory:", Options);
        using var native = new NativeDatabase();
        string setup = "CREATE TABLE t(k TEXT COLLATE NOCASE PRIMARY KEY,v INT,g INT AS (v*2))" + (withoutRowid ? " WITHOUT ROWID" : "") +
            "; INSERT INTO t(k,v) VALUES('z',9),('A',1),('C',3),('b',2),('n',NULL); " +
            "CREATE UNIQUE INDEX ix ON t(g DESC,k COLLATE BINARY); REINDEX ix";
        managed.Execute(setup); native.Execute(setup);
        Assert.That(managed.Query("SELECT k FROM t ORDER BY g DESC,k").Select(row => row[0].GetText()),
            Is.EqualTo(native.Query("SELECT k FROM t ORDER BY g DESC,k").Rows.Select(row => row[0].Text)));
        byte[] bytes = managed.Serialize();
        string path = Path.Combine(Path.GetTempPath(), "pumadb-index-general-" + Guid.NewGuid().ToString("N") + ".db");
        try
        {
            File.WriteAllBytes(path, bytes);
            using var reopened = new NativeDatabase(path);
            EqualRows(reopened.Query("SELECT k,v,g FROM t INDEXED BY ix ORDER BY g DESC,k COLLATE BINARY"),
                native.Query("SELECT k,v,g FROM t INDEXED BY ix ORDER BY g DESC,k COLLATE BINARY"), "general index");
            Assert.That(reopened.Query("PRAGMA integrity_check").Rows[0][0].Text, Is.EqualTo("ok"));
        }
        finally { foreach (string suffix in new[] { "", "-wal", "-shm" }) File.Delete(path + suffix); }
    }

    private static void EqualRows(NativeResult actual, NativeResult expected, string sql)
    {
        Assert.That(actual.ResultCode, Is.Zero, actual.Error); Assert.That(expected.ResultCode, Is.Zero, expected.Error);
        Assert.That(actual.Rows.Length, Is.EqualTo(expected.Rows.Length), sql);
        for (int i = 0; i < actual.Rows.Length; i++)
        {
            Assert.That(actual.Rows[i].Length, Is.EqualTo(expected.Rows[i].Length), sql);
            for (int j = 0; j < actual.Rows[i].Length; j++)
                Assert.That(actual.Rows[i][j].ContentEquals(expected.Rows[i][j]), Is.True, $"{sql}: row {i}, column {j}");
        }
    }
}
