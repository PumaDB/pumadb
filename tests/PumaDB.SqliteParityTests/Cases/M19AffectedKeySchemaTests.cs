extern alias Native;

using NativeConnection = Native::Microsoft.Data.Sqlite.SqliteConnection;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.SqliteParity;
using static PumaDB.SqliteParityTests.M19PlanAssertions;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19AffectedKeySchemaTests
{
    [Test]
    public void ParentUpdateChecksOnlyModifiedKeyColumns(
        [Values(false, true)] bool upsert,
        [Values("a", "b")] string column,
        [Values(false, true)] bool absent,
        [Values(false, true)] bool indexedChild)
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeConnection("Data Source=:memory:");
        native.Open();
        string setup = "PRAGMA foreign_keys=ON;" + (absent
            ? "CREATE TABLE p(a PRIMARY KEY,b);CREATE TABLE c(x REFERENCES p(missing));"
            : "CREATE TABLE p(a,b UNIQUE);CREATE TABLE c(x REFERENCES p(a));") + "INSERT INTO p VALUES(1,2)";
        Execute(native, setup); db.Execute(setup);
        if (indexedChild) { Execute(native, "CREATE INDEX ci ON c(x)"); db.Execute("CREATE INDEX ci ON c(x)"); }
        string sql = upsert ? $"INSERT INTO p VALUES(1,2) ON CONFLICT DO UPDATE SET {column}=3"
            : $"UPDATE p SET {column}=3";
        Outcome(db, native, sql, !absent && column == "a");
        CheckRows(db, native, "SELECT rowid,* FROM p ORDER BY rowid");
    }

    [Test]
    public void UpdateReplacementValidatesKeysOnlyWhenAConflictingRowCanBeDeleted(
        [Values("p(a,b)", "p(a,b UNIQUE)", "p(a,b UNIQUE ON CONFLICT REPLACE)", "p(a,b,c UNIQUE)")] string shape,
        [Values("UPDATE p SET b=3", "UPDATE OR REPLACE p SET b=3", "UPDATE OR REPLACE p SET rowid=3")] string sql)
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeConnection("Data Source=:memory:");
        native.Open();
        string setup = "PRAGMA foreign_keys=OFF;CREATE TABLE " + shape +
            ";CREATE TABLE c(x REFERENCES p(a));INSERT INTO p VALUES(" +
            (shape.Contains(",c", StringComparison.Ordinal) ? "1,2,2" : "1,2") + ");PRAGMA foreign_keys=ON";
        Execute(native, setup); db.Execute(setup);
        bool fails = sql.Contains("rowid", StringComparison.Ordinal) ||
            shape.Contains("b UNIQUE", StringComparison.Ordinal) &&
            (shape.Contains("REPLACE", StringComparison.Ordinal) || sql.Contains("REPLACE", StringComparison.Ordinal));
        Outcome(db, native, sql, fails);
        CheckRows(db, native, "SELECT rowid,* FROM p ORDER BY rowid");
    }

    [Test]
    public void ChildUpdateSkipsUntouchedKeysButTheInsertArmStillValidatesThem(
        [Values(false, true)] bool upsert,
        [Values("x", "y")] string column)
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeConnection("Data Source=:memory:");
        native.Open();
        const string setup = "PRAGMA foreign_keys=OFF;CREATE TABLE c(x REFERENCES absent,y UNIQUE);" +
            "INSERT INTO c VALUES(1,2);PRAGMA foreign_keys=ON";
        Execute(native, setup); db.Execute(setup);
        string sql = upsert ? $"INSERT INTO c VALUES(1,2) ON CONFLICT DO UPDATE SET {column}=3"
            : $"UPDATE c SET {column}=3";
        Outcome(db, native, sql, upsert || column == "x");
        CheckRows(db, native, "SELECT rowid,* FROM c ORDER BY rowid");
    }

    [Test]
    public void ReplacementChecksIncomingKeysWhenItCanDeleteARow(
        [Values("", "CREATE INDEX pi ON p(b)", "CREATE UNIQUE INDEX pi ON p(b)")] string index,
        [Values(false, true)] bool rowid)
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeConnection("Data Source=:memory:");
        native.Open();
        string setup = "PRAGMA foreign_keys=ON;CREATE TABLE p(a,b);CREATE TABLE c(x REFERENCES p(a));" + index;
        Execute(native, setup); db.Execute(setup);
        string sql = rowid ? "INSERT OR REPLACE INTO p(rowid,a,b) VALUES(3,1,2)" : "INSERT OR REPLACE INTO p VALUES(1,2)";
        Outcome(db, native, sql, rowid || index.StartsWith("CREATE UNIQUE", StringComparison.Ordinal));
        CheckRows(db, native, "SELECT rowid,* FROM p ORDER BY rowid");
    }

    private static void Outcome(Database db, NativeConnection native, string sql, bool fails)
    {
        Assert.That(SQLitePCL.raw.sqlite3_prepare_v2(native.Handle!, sql, out var nativeStatement), Is.EqualTo(fails ? 1 : 0));
        using (nativeStatement)
        {
            var result = db.Prepare(sql);
            using var statement = result.Statement;
            Assert.That(result.Code, Is.EqualTo(fails ? ResultCode.Error : ResultCode.Ok));
            if (fails) Assert.That(db.LastError?.Message, Is.EqualTo(SQLitePCL.raw.sqlite3_errmsg(native.Handle!).utf8_to_string()));
            else
            {
                Assert.That(SQLitePCL.raw.sqlite3_step(nativeStatement), Is.EqualTo(101));
                Assert.That(statement!.Step(), Is.EqualTo(ResultCode.Done), db.LastError?.Message);
            }
        }
    }

    private static void CheckRows(Database db, NativeConnection native, string sql)
    {
        using var statement = db.Prepare(sql).Statement!;
        Compare.Rows(Query(native, sql), M19CteMaterializationPlanTests.Read(statement), "ordered");
    }
}
