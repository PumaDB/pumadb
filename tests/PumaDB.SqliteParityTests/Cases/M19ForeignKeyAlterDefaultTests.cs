extern alias Native;

using PumaDB.Core;
using PumaDB.SqliteParity;
using PumaDB.Storage;
using static PumaDB.SqliteParityTests.M19PlanAssertions;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19ForeignKeyAlterDefaultTests
{
    [TestCase(Durability.Normal), TestCase(Durability.Full)]
    public void ReferencesDefaultErrorPrecedesNonconstantDefaultAndKeepsSchema(Durability mode)
    {
        M19UnusedJoinTests.WithDatabases(mode, (db, native) =>
        {
            Both("PRAGMA foreign_keys=ON;CREATE TABLE parent(a PRIMARY KEY);CREATE TABLE child(a);INSERT INTO child VALUES(1)");
            foreach (string expression in new[] { "CURRENT_TIME", "CURRENT_DATE", "CURRENT_TIMESTAMP", "'text'", "(CAST(NULL AS TEXT))" })
            {
                string sql = $"ALTER TABLE child ADD COLUMN b DEFAULT {expression} REFERENCES parent";
                using var command = native.CreateCommand(); command.CommandText = sql;
                var error = Assert.Throws<Native::Microsoft.Data.Sqlite.SqliteException>(() => command.ExecuteNonQuery())!;
                Assert.That(error.Message, Does.Contain("Cannot add a REFERENCES column with non-NULL default value"));
                var result = db.TryExecute(sql);
                Assert.That(result, Is.EqualTo(ResultCode.Error));
                Assert.That(db.LastError?.Message, Is.EqualTo("Cannot add a REFERENCES column with non-NULL default value"));
                Compare.Rows(Query(native, "SELECT sql FROM sqlite_schema WHERE name='child'"),
                    M19DeleteLegacyTests.All(db, "SELECT sql FROM sqlite_schema WHERE name='child'"), "ordered");
            }
            Both("ALTER TABLE child ADD COLUMN b DEFAULT (NULL) REFERENCES parent");
            Both("CREATE TABLE empty_child(a);ALTER TABLE empty_child ADD COLUMN b DEFAULT CURRENT_TIME REFERENCES parent");
            Both("PRAGMA foreign_keys=OFF");
            Assert.That(db.TryExecute("ALTER TABLE child ADD COLUMN c DEFAULT CURRENT_TIME REFERENCES parent"), Is.EqualTo(ResultCode.Error));
            Assert.That(db.LastError?.Message, Is.EqualTo("Cannot add a column with non-constant default"));
            Both("PRAGMA integrity_check");

            void Both(string sql) { Execute(native, sql); db.Execute(sql); }
        });
    }
}
