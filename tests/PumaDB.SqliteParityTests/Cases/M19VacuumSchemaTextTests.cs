extern alias Native;

using PumaDB.Api;
using PumaDB.SqliteParity;
using PumaDB.Storage;
using static PumaDB.SqliteParityTests.M19PlanAssertions;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19VacuumSchemaTextTests
{
    [Test]
    public void VacuumNormalizesRecreatedTableAndIndexTerminatorsButPreservesCopiedDefinitions(
        [Values(Durability.Normal, Durability.Full)] Durability mode,
        [Values(false, true)] bool into)
    {
        M19UnusedJoinTests.WithDatabases(mode, (db, native) =>
        {
            string nativeOut = native.DataSource + ".vacuum", managedOut = native.DataSource + ".managed-vacuum";
            try
            {
                db.Configure(DatabaseSetting.Defensive, false);
                Both("CREATE TABLE t(a INTEGER PRIMARY KEY,b TEXT);CREATE INDEX ix ON t(b);" +
                    "CREATE VIEW v AS SELECT * FROM t;CREATE TRIGGER tr AFTER UPDATE ON t BEGIN SELECT new.b;END;" +
                    "INSERT INTO t VALUES(1,'first'),(2,'second');PRAGMA writable_schema=1;" +
                    "UPDATE sqlite_schema SET sql=sql||';' WHERE type IN('table','index') AND sql IS NOT NULL;PRAGMA writable_schema=0");
                const string schema = "SELECT type,name,sql FROM sqlite_schema WHERE sql IS NOT NULL ORDER BY name";
                var original = Query(native, schema);
                Compare.Rows(original, db.Query(schema).Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered");
                if (into)
                {
                    Execute(native, "VACUUM INTO '" + nativeOut.Replace("'", "''") + "'");
                    db.Execute("VACUUM INTO '" + managedOut.Replace("'", "''") + "'");
                    using var nc = new Native::Microsoft.Data.Sqlite.SqliteConnection("Data Source=" + nativeOut + ";Pooling=False");
                    nc.Open();
                    using var mc = Database.Open(managedOut, new() { Storage = new() { Durability = mode } });
                    Compare.Rows(Query(nc, schema), mc.Query(schema).Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered");
                    Compare.Rows(original, Query(native, schema), "ordered", "VACUUM INTO leaves source SQL unchanged");
                    Compare.Rows(original, db.Query(schema).Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered");
                    CheckResult(nc, mc, original);
                }
                else
                {
                    Both("VACUUM");
                    Compare.Rows(Query(native, schema), db.Query(schema).Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered");
                    CheckResult(native, db, original);
                }
            }
            finally
            {
                foreach (string path in new[] { nativeOut, managedOut })
                foreach (string suffix in new[] { "", "-wal", "-shm" }) File.Delete(path + suffix);
            }
            void Both(string sql) { Execute(native, sql); db.Execute(sql); }
        });
    }

    private static void CheckResult(Native::Microsoft.Data.Sqlite.SqliteConnection native, Database db, Cell[][] original)
    {
        foreach (string sql in new[] { "SELECT * FROM v ORDER BY a", "PRAGMA integrity_check" })
            Compare.Rows(Query(native, sql), db.Query(sql).Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered");
        var rows = db.Query("SELECT type,name,sql FROM sqlite_schema WHERE sql IS NOT NULL ORDER BY name");
        foreach (var row in rows)
        {
            Assert.That(row[2].GetText().EndsWith(';'), Is.False);
            if (row[0].GetText() is "view" or "trigger")
                Assert.That(row[2].GetText(), Is.EqualTo(original.Single(r => Equals(r[1].ToValue(), row[1].GetText()))[2].ToValue()));
        }
    }
}
