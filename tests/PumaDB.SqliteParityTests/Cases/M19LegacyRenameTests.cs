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
internal sealed class M19LegacyRenameTests
{
    private static IEnumerable<TestCaseData> Cases()
    {
        foreach (string id in new[] { "e_fkey-61.2.2", "e_fkey-61.2.3" })
        foreach (Durability durability in new[] { Durability.Normal, Durability.Full })
            yield return new TestCaseData(id, durability).SetName($"M19Equivalent[{id}:{durability}]");
    }

    [TestCaseSource(nameof(Cases))]
    public void LegacyRenameFixtureRetainsModernRenameAndRestoresForeignKeys(string id, Durability durability)
    {
        string directory = Path.Combine(Path.GetTempPath(), "pumadb-m19-legacy-rename-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            using var db = Database.Open(Path.Combine(directory, "managed.db"), new() { Storage = new() { Durability = durability } });
            using var original = Open("original");
            using var retained = Open("retained");
            Both("PRAGMA foreign_keys=ON;CREATE TABLE p(a UNIQUE);CREATE TABLE c(b REFERENCES p(a));" +
                "BEGIN;ALTER TABLE p RENAME TO parent;ROLLBACK;PRAGMA foreign_keys=OFF");
            Execute(original, "PRAGMA legacy_alter_table=ON");
            Both("ALTER TABLE p RENAME TO parent");
            const string schema = "SELECT sql FROM sqlite_schema WHERE name='c'";
            Compare.Rows([[Cell.From("CREATE TABLE c(b REFERENCES p(a))")]], Query(original, schema), "ordered", "Original legacy golden");
            Compare.Rows([[Cell.From("CREATE TABLE c(b REFERENCES \"parent\"(a))")]], Query(retained, schema), "ordered");
            Check(schema);
            Both("PRAGMA foreign_keys=ON");
            Execute(original, "PRAGMA legacy_alter_table=OFF");
            // The next original fixture discards these empty tables. Keep its
            // object names and counters aligned despite the excluded legacy SQL.
            Both("DROP TABLE c;DROP TABLE parent;CREATE TABLE p(a UNIQUE);CREATE TABLE c(b REFERENCES p(a) ON DELETE SET NULL);" +
                "INSERT INTO p VALUES('x');INSERT INTO c VALUES('x');BEGIN;DROP TABLE p");
            Check("SELECT * FROM c");
            Assert.That(db.Query("SELECT b FROM c")[0][0].Type, Is.EqualTo(PumaDB.Values.StorageClass.Null), id);
            Both("ROLLBACK");
            using (var statement = db.Prepare("INSERT INTO c VALUES('missing')").Statement!)
                Assert.That(statement.Step(), Is.EqualTo(ResultCode.ConstraintForeignKey));
            Assert.Throws<Native::Microsoft.Data.Sqlite.SqliteException>(() => Execute(retained, "INSERT INTO c VALUES('missing')"));
            Assert.Throws<Native::Microsoft.Data.Sqlite.SqliteException>(() => Execute(original, "INSERT INTO c VALUES('missing')"));
            foreach (string sql in new[] { "SELECT * FROM c", "PRAGMA foreign_keys", "PRAGMA foreign_key_check", "PRAGMA integrity_check", "SELECT changes(),total_changes(),last_insert_rowid()" })
            {
                Compare.Rows(Query(original, sql), Query(retained, sql), "ordered");
                Check(sql);
            }

            void Both(string sql) { Execute(original, sql); Execute(retained, sql); db.Execute(sql); }
            void Check(string sql)
            {
                using var statement = db.Prepare(sql).Statement!;
                Compare.Rows(Query(retained, sql), Read(statement), "ordered");
            }
            NativeConnection Open(string name)
            {
                var connection = new NativeConnection("Data Source=" + Path.Combine(directory, name + ".db") + ";Pooling=False");
                connection.Open();
                Execute(connection, "PRAGMA journal_mode=WAL;PRAGMA synchronous=" + (durability == Durability.Full ? "FULL" : "NORMAL"));
                return connection;
            }
        }
        finally { Directory.Delete(directory, true); }
    }
}
