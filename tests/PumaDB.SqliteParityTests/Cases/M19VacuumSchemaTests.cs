extern alias Native;

using NativeConnection = Native::Microsoft.Data.Sqlite.SqliteConnection;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.SqliteParity;
using PumaDB.Storage;
using static PumaDB.SqliteParityTests.M19PlanAssertions;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19VacuumSchemaTests
{
    [Test]
    public void VacuumOutputValidationPrecedesStoredSqlCompilation([Values(false, true)] bool validDatabase)
    {
        string folder = Path.Combine(Path.GetTempPath(), "pumadb-m19-vacuum-output-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            using var db = Database.Open(":memory:");
            using var native = new NativeConnection("Data Source=:memory:"); native.Open();
            const string setup = "CREATE TABLE t(x);PRAGMA writable_schema=ON;UPDATE sqlite_schema SET sql='CREATE TABLE ['";
            Execute(native, setup); db.Execute(setup);
            string output = Path.Combine(folder, "existing.db");
            if (validDatabase)
            {
                using var target = new NativeConnection("Data Source=" + output + ";Pooling=False");
                target.Open(); Execute(target, "CREATE TABLE preserved(x);INSERT INTO preserved VALUES(7)");
            }
            else File.WriteAllText(output, "Keep existing output");
            byte[] before = File.ReadAllBytes(output);
            string sql = "VACUUM INTO '" + output + "'";
            Assert.Throws<Native::Microsoft.Data.Sqlite.SqliteException>(() => Execute(native, sql));
            string expected = SQLitePCL.raw.sqlite3_errmsg(native.Handle!).utf8_to_string();
            Assert.That(expected, Is.EqualTo(validDatabase ? "output file already exists" : "file is not a database"));
            var actual = Assert.Throws<EngineException>(() => db.Execute(sql));
            Assert.That(actual!.Message, Is.EqualTo(expected));
            Assert.That(actual.Code, Is.EqualTo(validDatabase ? ResultCode.Error : ResultCode.NotADatabase));
            Assert.That(File.ReadAllBytes(output), Is.EqualTo(before));
        }
        finally { Directory.Delete(folder, true); }
    }

    [Test]
    public void VacuumValidatesStoredCreateBeforeChangingTheSource(
        [Values("table", "index")] string kind,
        [Values(false, true)] bool into,
        [Values(Durability.Normal, Durability.Full)] Durability durability)
    {
        string folder = Path.Combine(Path.GetTempPath(), "pumadb-m19-vacuum-schema-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            using var db = Database.Open(Path.Combine(folder, "managed.db"), new() { Storage = new() { Durability = durability } });
            using var native = new NativeConnection("Data Source=" + Path.Combine(folder, "native.db") + ";Pooling=False");
            native.Open();
            Execute(native, "PRAGMA journal_mode=WAL;PRAGMA synchronous=" + (durability == Durability.Full ? "FULL" : "NORMAL"));
            Both("CREATE TABLE t(x);CREATE INDEX i ON t(x);INSERT INTO t VALUES(1),(2),(NULL);PRAGMA writable_schema=ON");
            string original = kind == "table" ? "CREATE TABLE t(x)" : "CREATE INDEX i ON t(x)";
            string corrupt = "CREATE " + kind.ToUpperInvariant() + " [M%s%s%s%s%s%s%s%s%s%s%s%s%s";
            Both("UPDATE sqlite_schema SET sql='" + corrupt + "' WHERE type='" + kind + "'");
            byte[] before = db.Serialize();
            string nativeSql = "VACUUM" + (into ? " INTO '" + Path.Combine(folder, "native-out.db") + "'" : "");
            string managedSql = "VACUUM" + (into ? " INTO '" + Path.Combine(folder, "managed-out.db") + "'" : "");
            var expected = Assert.Throws<Native::Microsoft.Data.Sqlite.SqliteException>(() => Execute(native, nativeSql));
            string nativeError = SQLitePCL.raw.sqlite3_errmsg(native.Handle!).utf8_to_string();
            Assert.That(expected!.SqliteErrorCode, Is.EqualTo(1));
            Assert.That(nativeError, Is.EqualTo("unrecognized token: \"[M%s%s%s%s%s%s%s%s%s%s%s%s%s\""));
            var actual = Assert.Throws<EngineException>(() => db.Execute(managedSql));
            Assert.That(actual!.Code, Is.EqualTo(ResultCode.Error));
            Assert.That(actual.Message, Is.EqualTo(nativeError));
            Assert.That(db.AutoCommit, Is.True);
            Assert.That(db.Serialize(), Is.EqualTo(before), "Failed VACUUM must preserve the source image");
            Both("UPDATE sqlite_schema SET sql='" + original + "' WHERE type='" + kind + "';PRAGMA writable_schema=RESET");
            foreach (string sql in new[] { "SELECT x FROM t ORDER BY rowid", "PRAGMA integrity_check" })
                Compare.Rows(Query(native, sql), db.Query(sql).Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered");
            Both("VACUUM");
            Compare.Rows(Query(native, "SELECT x FROM t ORDER BY rowid"),
                db.Query("SELECT x FROM t ORDER BY rowid").Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered");
            void Both(string sql) { Execute(native, sql); db.Execute(sql); }
        }
        finally { Directory.Delete(folder, true); }
    }
}
