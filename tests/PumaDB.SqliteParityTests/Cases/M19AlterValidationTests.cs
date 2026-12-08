extern alias Native;

using NativeException = Native::Microsoft.Data.Sqlite.SqliteException;
using PumaDB.Core;
using PumaDB.SqliteParity;
using PumaDB.Storage;
using static PumaDB.SqliteParityTests.M19PlanAssertions;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19AlterValidationTests
{
    [Test]
    public void AddedConstraintsValidateExistingRowsInRowOrder(
        [Values(Durability.Normal, Durability.Full)] Durability mode,
        [Values("main", "temp", "aux")] string schema)
    {
        M19UnusedJoinTests.WithDatabases(mode, (db, native) =>
        {
            if (schema == "aux") Both("ATTACH ':memory:' AS aux");
            string table = schema + ".t";
            Both($"CREATE TABLE {table}(a,b);INSERT INTO {table} VALUES(1,2),('null!',NULL),(3,4)");
            string originalSchema = db.Query($"SELECT sql FROM {schema}.sqlite_schema WHERE name='t'")[0][0].GetText();
            Both("SAVEPOINT validation");

            // alter3-9.* requires the first failing row, including a CHECK
            // before a later row's generated NOT NULL failure.
            foreach (var (definition, message) in new (string, string)[]
            {
                ("c CHECK(a!=1)", "CHECK constraint failed"),
                ("c CHECK(a!=3)", "CHECK constraint failed"),
                ("d AS(b+1) NOT NULL", "NOT NULL constraint failed"),
                ("d AS(b+1) NOT NULL CHECK(a!=1)", "CHECK constraint failed"),
                ("d AS(b+1) NOT NULL CHECK(a!=3)", "NOT NULL constraint failed"),
                ("d AS(b+1) NOT NULL ON CONFLICT IGNORE", "NOT NULL constraint failed"),
                ("d AS(b+1) NOT NULL ON CONFLICT REPLACE", "NOT NULL constraint failed")
            })
            {
                string sql = $"ALTER TABLE {table} ADD {definition}";
                var expected = Assert.Throws<NativeException>(() => Execute(native, sql))!;
                Assert.That(expected.SqliteExtendedErrorCode, Is.EqualTo(1), sql);
                Assert.That(expected.Message, Does.Contain(message), sql);
                var actual = Assert.Throws<EngineException>(() => db.Execute(sql))!;
                Assert.That((actual.Code, actual.Message), Is.EqualTo((ResultCode.Error, message)), sql);
                Assert.That(db.AutoCommit, Is.False);
                Assert.That(db.Query($"SELECT sql FROM {schema}.sqlite_schema WHERE name='t'")[0][0].GetText(), Is.EqualTo(originalSchema));
                Check($"SELECT * FROM {table} ORDER BY rowid");
                Check("SELECT changes(),total_changes(),last_insert_rowid()");
                Check($"PRAGMA {schema}.integrity_check");
            }

            Both($"ALTER TABLE {table} ADD c CHECK(a!=2)");
            Check($"SELECT * FROM {table} ORDER BY rowid");
            Both("ROLLBACK TO validation;RELEASE validation");
            Assert.That(db.AutoCommit, Is.True);
            Assert.That(db.Query($"SELECT sql FROM {schema}.sqlite_schema WHERE name='t'")[0][0].GetText(), Is.EqualTo(originalSchema));

            void Both(string sql) { Execute(native, sql); db.Execute(sql); }
            void Check(string sql) => Compare.Rows(Query(native, sql), db.Query(sql).Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered", sql);
        });
    }

    [Test]
    public void ValidGeneratedNotNullColumnNeedsNoDefaultAndSurvivesCommit(
        [Values(Durability.Normal, Durability.Full)] Durability mode,
        [Values("main", "temp", "aux")] string schema,
        [Values(false, true)] bool strict)
    {
        M19UnusedJoinTests.WithDatabases(mode, (db, native) =>
        {
            if (schema == "aux") Both("ATTACH ':memory:' AS aux");
            string table = schema + ".t";
            Both($"CREATE TABLE {table}(a INTEGER PRIMARY KEY,b INT){(strict ? " STRICT" : "")};INSERT INTO {table} VALUES(1,2),(2,3)");
            Both($"ALTER TABLE {table} ADD c INT AS(b+1) NOT NULL CHECK(c>0)");
            Both($"BEGIN;UPDATE {table} SET b=7 WHERE a=1;INSERT INTO {table}(a,b) VALUES(3,9);COMMIT");
            Check($"SELECT * FROM {table} ORDER BY a");
            Check($"PRAGMA {schema}.table_xinfo(t)");
            Check($"PRAGMA {schema}.integrity_check");
            Check("SELECT changes(),total_changes(),last_insert_rowid()");
            Assert.That(db.Query($"SELECT c FROM {table} ORDER BY a").Select(r => r[0].Integer), Is.EqualTo(new long[] { 8, 4, 10 }));

            void Both(string sql) { Execute(native, sql); db.Execute(sql); }
            void Check(string sql) => Compare.Rows(Query(native, sql), db.Query(sql).Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered", sql);
        });
    }
}
