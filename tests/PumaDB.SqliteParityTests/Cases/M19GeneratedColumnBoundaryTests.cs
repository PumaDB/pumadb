extern alias Native;

using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using NativeConnection = Native::Microsoft.Data.Sqlite.SqliteConnection;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.SqliteParity;
using PumaDB.Storage;
using static PumaDB.SqliteParityTests.M19PlanAssertions;
using static PumaDB.SqliteParityTests.M19CteMaterializationPlanTests;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19GeneratedColumnBoundaryTests
{
    private static IEnumerable<TestCaseData> ImageCases()
    {
        foreach (string id in new[] { "gencol1-15.10", "gencol1-15.20" })
        foreach (var mode in new[] { Durability.Normal, Durability.Full })
            yield return new TestCaseData(id, mode).SetName($"M19Equivalent[{id}:{mode}]");
    }

    [TestCaseSource(nameof(ImageCases))]
    public void MalformedGeneratedImagePreservesWritableSchemaRecovery(string id, Durability durability)
    {
        byte[] image = OriginalImage();
        byte[] unchanged = image.ToArray();
        using var native = new NativeConnection("Data Source=:memory:"); native.Open();
        NativeDeserialize(native, image);
        using var db = Database.Deserialize(image, new() { Storage = new() { Durability = durability } });
        // The native API defers schema loading, allowing writable_schema to
        // sanitize the malformed expression before the first table access.
        if (id == "gencol1-15.20")
        {
            Execute(native, "PRAGMA writable_schema=ON;REPLACE INTO t1 VALUES(9)");
            db.Execute("PRAGMA writable_schema=ON;REPLACE INTO t1 VALUES(9)");
            var rows = Query(native, "SELECT a, quote(b) FROM t1");
            using var statement = db.Prepare("SELECT a, quote(b) FROM t1").Statement!;
            Compare.Rows(rows, Read(statement), "ordered");
            Assert.That(rows, Has.Length.EqualTo(1));
            Assert.That(rows[0].Select(c => c.ToValue()), Is.EqualTo(new object[] { 9L, "NULL" }));
        }
        // Both APIs own an image copy; selecting a durability option does not
        // turn this in-memory deserialize assertion into a WAL transaction.
        Assert.That(image, Is.EqualTo(unchanged));
    }

    private static IEnumerable<TestCaseData> AccessCases()
    {
        foreach (bool covering in new[] { true, false })
        foreach (var mode in new[] { Durability.Normal, Durability.Full })
            yield return new TestCaseData(covering, mode).SetName($"M19Equivalent[gencol1-23.{(covering ? 3 : 4)}:{mode}]");
    }

    [TestCase("(SELECT 1)")]
    [TestCase("missing + 1")]
    [TestCase("sum(a)")]
    public void WritableSchemaPreservesValidPredecessorsAndNullsTheFailedSuffix(string expression)
    {
        string folder = Path.Combine(Path.GetTempPath(), "pumadb-m19-generated-recovery-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        string nativePath = Path.Combine(folder, "native.db");
        string managedPath = Path.Combine(folder, "managed.db");
        string damagedSql = $"CREATE TABLE t1(a INT,c AS(a*2),b AS({expression}),d AS(a*3))";
        try
        {
            using (var fixture = new NativeConnection("Data Source=" + nativePath + ";Pooling=False"))
            {
                fixture.Open();
                Execute(fixture, "PRAGMA journal_mode=WAL;CREATE TABLE t1(a INT,c AS(a*2),b AS(a+1),d AS(a*3));INSERT INTO t1(a) VALUES(9)");
                Execute(fixture, "PRAGMA writable_schema=ON;UPDATE sqlite_schema SET sql='" + damagedSql + "' WHERE name='t1'");
            }
            File.Copy(nativePath, managedPath);
            using var native = new NativeConnection("Data Source=" + nativePath + ";Pooling=False"); native.Open();
            using var db = Database.Open(managedPath);
            Execute(native, "PRAGMA writable_schema=ON"); db.Execute("PRAGMA writable_schema=ON");
            for (int repeat = 0; repeat < 2; repeat++)
            {
                const string sql = "SELECT a,c,b,d FROM t1";
                var expected = Query(native, sql);
                Assert.That(expected[0].Select(c => c.ToValue()), Is.EqualTo(new object[] { 9L, 18L, DBNull.Value, DBNull.Value }));
                Compare.Rows(expected, db.Query(sql).Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered");
                Assert.That(db.Query("SELECT sql FROM sqlite_schema WHERE name='t1'")[0][0].GetText(), Is.EqualTo(damagedSql));
                // Recovery affects stored metadata, never validation of newly
                // supplied CREATE statements, even while writable_schema is ON.
                string invalidCreate = damagedSql.Replace("t1(", "t2(", StringComparison.Ordinal);
                Assert.Throws<Native::Microsoft.Data.Sqlite.SqliteException>(() => Execute(native, invalidCreate));
                Assert.Throws<EngineException>(() => db.Execute(invalidCreate));
                Execute(native, "PRAGMA writable_schema=OFF"); db.Execute("PRAGMA writable_schema=OFF");
            }
        }
        finally { Directory.Delete(folder, true); }
    }

    [TestCaseSource(nameof(AccessCases))]
    public void GeneratedAffinityDeterminesWhetherIndexValuesCanCover(bool covering, Durability durability)
    {
        string folder = Path.Combine(Path.GetTempPath(), "pumadb-m19-generated-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            using var db = Database.Open(Path.Combine(folder, "managed.db"), new() { Storage = new() { Durability = durability } });
            using var native = new NativeConnection("Data Source=" + Path.Combine(folder, "native.db") + ";Pooling=False"); native.Open();
            Execute(native, "PRAGMA journal_mode=WAL;PRAGMA synchronous=" + (durability == Durability.Full ? "FULL" : "NORMAL"));
            const string setup = "CREATE TABLE t1(x,a INT AS (x) VIRTUAL,b BLOB AS (x) VIRTUAL);" +
                "CREATE INDEX x2 ON t1(a);INSERT INTO t1(x) VALUES(NULL),('1'),('xyz'),(2),(3.5)";
            Execute(native, setup); db.Execute(setup);
            string sql = "SELECT " + (covering ? "a" : "b") + " FROM t1 INDEXED BY x2";
            // Preserve both original positive and negative OP_Column tests.
            bool tableColumn = Query(native, "EXPLAIN " + sql).Any(r =>
                Equals(r[1].ToValue(), "Column") && Equals(r[2].ToValue(), 0L));
            Assert.That(tableColumn, Is.EqualTo(!covering));
            using var statement = db.Prepare(sql).Statement!;
            Assert.That(statement.GetQueryPlan().Any(p => p.Detail.Contains("COVERING INDEX x2", StringComparison.Ordinal)), Is.EqualTo(covering));
            for (int repeat = 0; repeat < 2; repeat++)
            {
                var expected = Query(native, sql);
                Compare.Rows(expected, Read(statement), "ordered");
                Assert.That(expected, Has.Length.EqualTo(5));
                Assert.That(expected[1][0].ToValue(), Is.EqualTo(covering ? (object)1L : "1"));
                Assert.That(statement.GetStatus(StatementStatus.Sorts, reset: true), Is.Zero);
                statement.Reset();
            }
            Assert.That(db.Query("PRAGMA integrity_check")[0][0].GetText(), Is.EqualTo("ok"));
        }
        finally { Directory.Delete(folder, true); }
    }

    private static byte[] OriginalImage()
    {
        string source = File.ReadAllText(Path.Combine(Oracle.Root, "vendor/sqlite/source/test/gencol1.test"));
        string fixture = source[source.IndexOf("do_test gencol1-15.10", StringComparison.Ordinal)..];
        fixture = fixture[..fixture.IndexOf("| end c27.db", StringComparison.Ordinal)];
        var image = new byte[8192]; int pageOffset = 0;
        foreach (string line in fixture.Split('\n'))
        {
            var page = Regex.Match(line, @"^\| page \d+ offset (\d+)$");
            if (page.Success) { pageOffset = int.Parse(page.Groups[1].Value); continue; }
            var row = Regex.Match(line, @"^\|\s+(\d+): ([0-9a-f ]{47})");
            if (!row.Success) continue;
            byte[] bytes = Convert.FromHexString(row.Groups[2].Value.Replace(" ", "", StringComparison.Ordinal));
            bytes.CopyTo(image, pageOffset + int.Parse(row.Groups[1].Value));
        }
        Assert.That(image.AsSpan(0, 16).SequenceEqual("SQLite format 3\0"u8), Is.True);
        return image;
    }

    private static unsafe void NativeDeserialize(NativeConnection connection, byte[] image)
    {
        string name = OperatingSystem.IsWindows() ? "sqlite3.dll" : OperatingSystem.IsLinux() ? "libsqlite3.so" : "libsqlite3.dylib";
        nint library = NativeLibrary.Load(Path.Combine(Oracle.Root, "artifacts/native/enabled", name));
        try
        {
            var allocate = (delegate* unmanaged[Cdecl]<ulong, byte*>)NativeLibrary.GetExport(library, "sqlite3_malloc64");
            var deserialize = (delegate* unmanaged[Cdecl]<nint, byte*, byte*, long, long, uint, int>)NativeLibrary.GetExport(library, "sqlite3_deserialize");
            byte* data = allocate((ulong)image.Length);
            Assert.That((nint)data, Is.Not.Zero);
            image.CopyTo(new Span<byte>(data, image.Length));
            int result;
            fixed (byte* schema = "main\0"u8)
                result = deserialize(connection.Handle!.DangerousGetHandle(), schema, data, image.Length, image.Length, 3);
            // FREEONCLOSE transfers ownership even when deserialize fails.
            Assert.That(result, Is.Zero);
        }
        finally { NativeLibrary.Free(library); }
    }
}
