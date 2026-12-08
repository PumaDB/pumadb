extern alias Native;

using NativeConnection = Native::Microsoft.Data.Sqlite.SqliteConnection;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.SqliteParity;
using PumaDB.Storage;
using static PumaDB.SqliteParityTests.M19PlanAssertions;
using static PumaDB.SqliteParityTests.M19CteMaterializationPlanTests;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("M19Permutations")]
internal sealed class M19PermutationTests
{
    private static IEnumerable<TestCaseData> Settings()
    {
        foreach (var mode in new[] { Durability.Normal, Durability.Full })
        foreach (string encoding in new[] { "UTF-8", "UTF-16le", "UTF-16be" })
        foreach (int pageSize in new[] { 512, 1024, 4096, 65536 })
        foreach (int cache in new[] { 2, 64 })
        foreach (int temp in new[] { 1, 2 })
        foreach (int mmap in new[] { 0, 268435456 })
        foreach (bool foreignKeys in new[] { false, true })
        foreach (bool recursiveTriggers in new[] { false, true })
            yield return new TestCaseData(mode, encoding, pageSize, cache, temp, mmap, foreignKeys, recursiveTriggers)
                .SetName($"M19Permutation[{mode},{encoding},page={pageSize},cache={cache},temp={temp},mmap={mmap},fk={foreignKeys},recursive={recursiveTriggers}]");
    }

    [TestCaseSource(nameof(Settings))]
    public void SupportedSettingsRetainTransactionsIndexesTriggersAndReopen(Durability mode, string encoding,
        int pageSize, int cache, int temp, int mmap, bool foreignKeys, bool recursiveTriggers)
    {
        string folder = M19HostDatabase.DirectoryFor("permutation");
        string managedPath = Path.Combine(folder, "managed.db");
        try
        {
            Cell[][] expected;
            using (var db = Database.Open(managedPath, new() { Storage = new()
                { PageSize = pageSize, Durability = mode, CachePages = cache, DatabaseMmapBytes = mmap } }))
            using (var native = new NativeConnection("Data Source=" + Path.Combine(folder, "native.db") + ";Pooling=False"))
            {
                native.Open();
                Execute(native, $"PRAGMA page_size={pageSize};PRAGMA journal_mode=WAL;PRAGMA synchronous={(int)mode}");
                void Both(string sql) { db.Execute(sql); Execute(native, sql); }
                void Check(string sql)
                {
                    using var statement = db.Prepare(sql).Statement!;
                    Compare.Rows(Query(native, sql), Read(statement), "ordered");
                }
                Both($"PRAGMA encoding='{encoding}';PRAGMA cache_size={cache};PRAGMA temp_store={temp};" +
                     $"PRAGMA mmap_size={mmap};PRAGMA foreign_keys={(foreignKeys ? 1 : 0)};" +
                     $"PRAGMA recursive_triggers={(recursiveTriggers ? 1 : 0)}");
                foreach (string setting in new[] { "encoding", "page_size", "cache_size", "temp_store", "mmap_size", "foreign_keys", "recursive_triggers", "synchronous" })
                    Check("PRAGMA " + setting);
                Both("CREATE TABLE parent(id INTEGER PRIMARY KEY);INSERT INTO parent VALUES(1),(2);" +
                     "CREATE TABLE child(id INTEGER PRIMARY KEY,p REFERENCES parent ON DELETE CASCADE,t TEXT,n INTEGER);" +
                     "CREATE INDEX child_text ON child(t,n);CREATE TEMP TABLE scratch(v);" +
                     "BEGIN;WITH RECURSIVE n(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<128) " +
                     "INSERT INTO child SELECT x,1+(x%2),'é漢🙂-'||x,x FROM n;COMMIT;" +
                     "INSERT INTO scratch SELECT t FROM child ORDER BY t DESC;" +
                     "SAVEPOINT s;UPDATE child SET t=t||'-undo' WHERE n%3=0;DELETE FROM child WHERE n%5=0;" +
                     "ROLLBACK TO s;RELEASE s");
                Check("SELECT id,t,n FROM child WHERE t>='é漢🙂-4' ORDER BY t,n");
                Check("SELECT v FROM scratch ORDER BY v");
                // Retain the prepared point lookup across an indexed write,
                // then verify Reset observes the new row under every setting.
                using (var point = db.Prepare("SELECT t,n FROM child WHERE id=?1").Statement!)
                {
                    Assert.That(point.Bind(1, 17L), Is.EqualTo(ResultCode.Ok));
                    Compare.Rows(Query(native, "SELECT t,n FROM child WHERE id=17"), Read(point), "ordered");
                    Both("UPDATE child SET n=n+1000 WHERE id=17");
                    point.Reset();
                    Compare.Rows(Query(native, "SELECT t,n FROM child WHERE id=17"), Read(point), "ordered");
                }
                Both("CREATE TABLE counter(n);INSERT INTO counter VALUES(0);" +
                     "CREATE TRIGGER again AFTER UPDATE ON counter WHEN new.n<3 BEGIN UPDATE counter SET n=new.n+1;END;" +
                     "UPDATE counter SET n=1;DELETE FROM parent WHERE id=1");
                Check("SELECT n FROM counter");
                Check("SELECT count(*) FROM child");
                Check("PRAGMA integrity_check");
                Both("PRAGMA wal_checkpoint(TRUNCATE)");
                Check("SELECT id,p,t,n FROM child ORDER BY id");
                expected = Query(native, "SELECT id,p,t,n FROM child ORDER BY id");
            }
            // Native reopen checks actual persisted encoding/page geometry and
            // every remaining row, independently of the managed connection.
            using var reopened = new NativeConnection("Data Source=" + managedPath + ";Pooling=False");
            reopened.Open();
            Compare.Rows(expected, Query(reopened, "SELECT id,p,t,n FROM child ORDER BY id"), "ordered");
            Assert.That(Query(reopened, "PRAGMA encoding")[0][0], Is.EqualTo(Cell.From(encoding)));
            Assert.That(Query(reopened, "PRAGMA page_size")[0][0], Is.EqualTo(Cell.From((long)pageSize)));
            Assert.That(Query(reopened, "PRAGMA integrity_check")[0][0], Is.EqualTo(Cell.From("ok")));
        }
        finally { Directory.Delete(folder, true); }
    }

    [TestCase(Durability.Normal), TestCase(Durability.Full)]
    public void EveryMappedOptimizerControlRetainsQueryResults(Durability mode)
    {
        using var db = Database.Open(":memory:", new() { Storage = new() { Durability = mode } });
        using var native = new NativeConnection("Data Source=:memory:"); native.Open();
        const string setup = "CREATE TABLE t(a,b);CREATE INDEX i ON t(a,b);INSERT INTO t VALUES(1,2),(1,3),(2,4),(3,NULL)";
        db.Execute(setup); Execute(native, setup);
        string[] sql = [
            "SELECT a,sum(b) FROM (SELECT * FROM t WHERE a>0) GROUP BY a ORDER BY a",
            "SELECT a,b FROM t WHERE EXISTS(SELECT 1 FROM t u WHERE u.a=t.a AND u.b>2) ORDER BY a,b",
            "SELECT DISTINCT t.a FROM t LEFT JOIN t u ON t.a=u.a WHERE t.a>1 ORDER BY t.a",
            "WITH c AS(SELECT * FROM t ORDER BY b) SELECT * FROM c WHERE a=1 ORDER BY b"];
        foreach (var mask in Enum.GetValues<Database.TestOptimizations>())
        {
            db.DisableTestOptimizations(mask);
            foreach (string query in sql)
            {
                using var statement = db.Prepare(query).Statement!;
                Compare.Rows(Query(native, query), Read(statement), "ordered");
            }
        }
    }
}
