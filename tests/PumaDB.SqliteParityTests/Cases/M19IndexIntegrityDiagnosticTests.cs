extern alias Native;

using NativeConnection = Native::Microsoft.Data.Sqlite.SqliteConnection;
using PumaDB.Api;
using PumaDB.SqliteParity;
using PumaDB.Storage;
using static PumaDB.SqliteParityTests.M19PlanAssertions;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19IndexIntegrityDiagnosticTests
{
    private static IEnumerable<TestCaseData> Cases()
    {
        foreach (var mode in new[] { Durability.Normal, Durability.Full })
            yield return new TestCaseData(mode).SetName($"M19Equivalent[e_reindex-1.3:{mode}]");
    }

    [TestCaseSource(nameof(Cases))]
    public void ReindexRepairsBothMissingAndOrphanedKeys(Durability durability)
    {
        string folder = Path.Combine(Path.GetTempPath(), "pumadb-m19-reindex-diagnostics-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            for (int phase = 0; phase < 3; phase++)
            {
                using var db = Database.Open(Path.Combine(folder, "managed.db"), new() { Storage = new() { PageSize = 1024, Durability = durability } });
                using var native = new NativeConnection("Data Source=" + Path.Combine(folder, "native.db") + ";Pooling=False");
                native.Open();
                Execute(native, "PRAGMA page_size=1024;PRAGMA journal_mode=WAL;PRAGMA synchronous=" + (durability == Durability.Full ? "FULL" : "NORMAL"));
                if (phase == 0)
                    Both("CREATE TABLE t1(a,b);CREATE INDEX i1 ON t1(a,b);CREATE INDEX i2 ON t1(b,a);" +
                        "INSERT INTO t1 VALUES(1,2);INSERT INTO t1 VALUES(3,4);INSERT INTO t1 VALUES(5,6);CREATE TABLE saved(a,b,c,d,e);" +
                        "INSERT INTO saved SELECT * FROM sqlite_master WHERE type='index';PRAGMA writable_schema=1;" +
                        "DELETE FROM sqlite_master WHERE type='index'");
                else if (phase == 1)
                    Both("DELETE FROM t1 WHERE a=3;INSERT INTO t1 VALUES(7,8);INSERT INTO t1 VALUES(9,10);PRAGMA writable_schema=1;" +
                        "INSERT INTO sqlite_master SELECT * FROM saved;DROP TABLE saved");
                else
                {
                    string[] expectedNative = ["wrong # of entries in index i2", "wrong # of entries in index i1",
                        "row 3 missing from index i2", "row 3 missing from index i1", "row 4 missing from index i2", "row 4 missing from index i1"];
                    string[] expectedManaged = ["wrong # of entries in index i1", "wrong # of entries in index i2",
                        "row 3 missing from index i1", "row 3 missing from index i2", "row 4 missing from index i1", "row 4 missing from index i2"];
                    // Both engines report missing keys by table scan ordinal;
                    // their catalog index traversal orders differ.
                    Assert.That(Query(native, "PRAGMA integrity_check").Select(r => (string)r[0].ToValue()!), Is.EqualTo(expectedNative));
                    Assert.That(db.Query("PRAGMA integrity_check").Select(r => r[0].GetText()), Is.EqualTo(expectedManaged));
                    CheckRows();
                    Both("REINDEX");
                    Assert.That(Query(native, "PRAGMA integrity_check")[0][0].ToValue(), Is.EqualTo("ok"));
                    Assert.That(db.Query("PRAGMA integrity_check")[0][0].GetText(), Is.EqualTo("ok"));
                    CheckRows();
                    foreach (string index in new[] { "i1", "i2" })
                    {
                        string indexed = "SELECT a,b FROM t1 INDEXED BY " + index + " ORDER BY a";
                        Compare.Rows(Query(native, "SELECT a,b FROM t1 NOT INDEXED ORDER BY a"), Query(native, indexed), "ordered");
                        Compare.Rows(Query(native, indexed), db.Query(indexed).Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered");
                    }
                    void CheckRows() => Compare.Rows(Query(native, "SELECT rowid,a,b FROM t1 NOT INDEXED ORDER BY rowid"),
                        db.Query("SELECT rowid,a,b FROM t1 NOT INDEXED ORDER BY rowid").Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered");
                }
                void Both(string sql) { Execute(native, sql); db.Execute(sql); }
            }
        }
        finally { Directory.Delete(folder, true); }
    }
}
