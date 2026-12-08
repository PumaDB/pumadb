extern alias Native;

using NativeConnection = Native::Microsoft.Data.Sqlite.SqliteConnection;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.SqliteParity;
using PumaDB.Storage;
using static PumaDB.SqliteParityTests.M19PlanAssertions;
using static PumaDB.SqliteParityTests.M19CteMaterializationPlanTests;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19ForeignKeyWorkTests
{
    private static IEnumerable<TestCaseData> Cases()
    {
        foreach (string id in new[] { "e_fkey-25.3", "e_fkey-27.3", "e_fkey-27.4" })
        foreach (Durability durability in new[] { Durability.Normal, Durability.Full })
            yield return new TestCaseData(id, durability).SetName($"M19Equivalent[{id}:{durability}]");
    }

    [TestCaseSource(nameof(Cases))]
    public void ForeignKeyChecksRetainIndexedOrScannedChildWork(string id, Durability durability)
    {
        string directory = Path.Combine(Path.GetTempPath(), "pumadb-m19-fk-work-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            using var db = Database.Open(Path.Combine(directory, "managed.db"), new() { Storage = new() { Durability = durability } });
            using var native = new NativeConnection("Data Source=" + Path.Combine(directory, "native.db") + ";Pooling=False"); native.Open();
            Execute(native, "PRAGMA journal_mode=WAL;PRAGMA synchronous=" + (durability == Durability.Full ? "FULL" : "NORMAL"));
            bool indexed = id != "e_fkey-25.3";
            bool update = id == "e_fkey-27.3";
            Both("PRAGMA foreign_keys=ON;CREATE TABLE artist(artistid INTEGER PRIMARY KEY,artistname TEXT);" +
                (indexed ? "CREATE TABLE track(trackid INTEGER,trackname TEXT,trackartist INTEGER REFERENCES artist);CREATE INDEX trackindex ON track(trackartist)"
                    : "CREATE TABLE track(trackid INTEGER,trackname TEXT,trackartist INTEGER,FOREIGN KEY(trackartist) REFERENCES artist(artistid))"));
            if (indexed) Both("INSERT INTO artist VALUES(NULL,NULL)"); // Original e_fkey-27.2.
            string original = update ? "UPDATE artist SET artistid = ?, artistname = ?" :
                indexed ? "DELETE FROM artist" : "DELETE FROM artist WHERE 1";
            var plan = NativePlan(native, original);
            string child = indexed ? "SEARCH track USING COVERING INDEX trackindex (trackartist=?)" : "SCAN track";
            Assert.That(plan, Is.EqualTo(update ? new[] { "SCAN artist", child, child } : new[] { "SCAN artist", child }), "Unchanged original native plan golden");
            using (var statement = db.Prepare(original).Statement!)
            {
                Assert.That(statement.GetQueryPlan().Select(p => p.Detail), Does.Contain("SCAN artist"));
                Assert.That(SQLitePCL.raw.sqlite3_prepare_v2(native.Handle!, original, out var ns), Is.Zero);
                using (ns)
                {
                    int expected = update ? 20 : 101;
                    Assert.That(SQLitePCL.raw.sqlite3_step(ns), Is.EqualTo(expected));
                    Assert.That((int)statement.Step(), Is.EqualTo(expected));
                }
            }
            Check("SELECT * FROM artist ORDER BY artistid");

            // Nonmatching children distinguish a real indexed probe from a
            // hidden full scan. The original empty/single-row cases above are
            // retained; this companion observes their intended work invariant.
            Both("DELETE FROM artist;INSERT INTO artist VALUES(1,'unreferenced'),(2,'referenced');" +
                "WITH RECURSIVE n(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<1024) " +
                "INSERT INTO track SELECT x,'track',2 FROM n");
            string mutation = update ? "UPDATE artist SET artistid=3,artistname='new' WHERE artistid=1" : "DELETE FROM artist WHERE artistid=1";
            Both("SAVEPOINT s");
            int work = Mutate(mutation, ResultCode.Done, out int nativeScans);
            Assert.That(work, indexed ? Is.LessThan(100) : Is.GreaterThanOrEqualTo(1024), "Actual child-probe progress work");
            Assert.That(nativeScans, indexed ? Is.Zero : Is.GreaterThanOrEqualTo(1023));
            Check("SELECT * FROM artist ORDER BY artistid"); Check("SELECT * FROM track ORDER BY trackid");
            Both("ROLLBACK TO s;RELEASE s");

            // A matching child must still reject the mutation and restore the
            // parent, including on the efficient path and after a prior reset.
            Mutate(update ? "UPDATE artist SET artistid=3 WHERE artistid=2" : "DELETE FROM artist WHERE artistid=2",
                ResultCode.ConstraintForeignKey, out _);
            Check("SELECT * FROM artist ORDER BY artistid"); Check("SELECT * FROM track ORDER BY trackid");
            Check("PRAGMA foreign_key_check"); Check("PRAGMA integrity_check");

            void Both(string sql) { Execute(native, sql); db.Execute(sql); }
            void Check(string sql)
            {
                using var statement = db.Prepare(sql).Statement!;
                Compare.Rows(Query(native, sql), Read(statement), "ordered");
            }
            int Mutate(string sql, ResultCode expected, out int scans)
            {
                Assert.That(SQLitePCL.raw.sqlite3_prepare_v2(native.Handle!, sql, out var ns), Is.Zero);
                using (ns)
                using (var statement = db.Prepare(sql).Statement!)
                {
                    int work = 0; db.SetProgressHandler(1, () => { work++; return false; });
                    try
                    {
                        Assert.That(SQLitePCL.raw.sqlite3_step(ns) & 255, Is.EqualTo((int)expected & 255));
                        Assert.That(statement.Step(), Is.EqualTo(expected), db.LastError?.Message);
                        scans = SQLitePCL.raw.sqlite3_stmt_status(ns, 1, 0);
                        return work;
                    }
                    finally { db.SetProgressHandler(0, null); }
                }
            }
        }
        finally { Directory.Delete(directory, true); }
    }

    private static string[] NativePlan(NativeConnection db, string sql)
    {
        Assert.That(SQLitePCL.raw.sqlite3_prepare_v2(db.Handle!, "EXPLAIN QUERY PLAN " + sql, out var statement), Is.Zero);
        using (statement)
        {
            var result = new List<string>(); int code;
            while ((code = SQLitePCL.raw.sqlite3_step(statement)) == 100)
                result.Add(SQLitePCL.raw.sqlite3_column_text(statement, 3).utf8_to_string()!);
            Assert.That(code, Is.EqualTo(101)); return result.ToArray();
        }
    }
}
