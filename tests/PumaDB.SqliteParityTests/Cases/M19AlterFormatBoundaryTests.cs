extern alias Native;

using System.Buffers.Binary;
using System.Text.Json;
using NativeConnection = Native::Microsoft.Data.Sqlite.SqliteConnection;
using NativeException = Native::Microsoft.Data.Sqlite.SqliteException;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.SqliteParity;
using PumaDB.Storage;
using static PumaDB.SqliteParityTests.M19PlanAssertions;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19AlterFormatBoundaryTests
{
    private static IEnumerable<TestCaseData> Originals()
    {
        using var ledger = JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root,
            "tests/PumaDB.SqliteParityTests/UpstreamM19/manual-equivalents.json")));
        var file = ledger.RootElement.GetProperty("files").EnumerateArray().Single(f =>
            f.GetProperty("owner").GetString()!.EndsWith("/M19AlterFormatBoundaryTests.cs"));
        foreach (var item in file.GetProperty("cases").EnumerateArray())
        foreach (var parameter in item.GetProperty("parameters").EnumerateArray())
            yield return new TestCaseData(item.GetProperty("id").GetString()!, Enum.Parse<Durability>(parameter.GetProperty("durability").GetString()!))
                .SetName(parameter.GetProperty("managedTest").GetString()!);
    }

    [TestCaseSource(nameof(Originals))]
    public void FileFormatBoundariesPreserveShortRowsAndExplicitOpenErrorContracts(string identity, Durability mode)
    {
        Oracle.Load();
        string directory = Path.Combine(Path.GetTempPath(), "pumadb-m19-alter-boundary-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        string np = Path.Combine(directory, "native.db"), mp = Path.Combine(directory, "managed.db");
        try
        {
            using (var native = OpenNative())
            using (var db = OpenManaged())
            {
                Execute(native, "PRAGMA journal_mode=WAL;PRAGMA synchronous=" + (mode == Durability.Full ? "FULL" : "NORMAL"));
                db.Configure(DatabaseSetting.Defensive, false);
                Both("CREATE TABLE abc3(a, b);CREATE TABLE blog(o, n);" +
                    "CREATE TRIGGER abc3_t AFTER UPDATE OF b ON abc3 BEGIN INSERT INTO blog VALUES(old.b, new.b);END;" +
                    "INSERT INTO abc3 VALUES(1, 4);UPDATE abc3 SET b=2 WHERE b=4;" +
                    "INSERT INTO abc3 VALUES(3,4);INSERT INTO abc3 VALUES(5,6)");
                Both("PRAGMA writable_schema=1;UPDATE sqlite_master SET sql='CREATE TABLE abc3(a, b, c);' " +
                    "WHERE name='abc3' AND type='table';PRAGMA writable_schema=0");
                long cookie = (long)Query(native, "PRAGMA schema_version")[0][0].ToValue()!;
                Assert.That(db.Query("PRAGMA schema_version")[0][0].Integer, Is.EqualTo(cookie));
                Both("PRAGMA schema_version=" + (cookie + 1));
                Both("UPDATE abc3 SET b=b*2 WHERE a<4;CREATE TABLE clog(o,n);" +
                    "CREATE TRIGGER abc3_t2 AFTER UPDATE OF c ON abc3 BEGIN INSERT INTO clog VALUES(old.c,new.c);END;" +
                    "UPDATE abc3 SET c=a*2");
                Check("SELECT * FROM abc3 ORDER BY a", [[Cell.From(1L),Cell.From(4L),Cell.From(2L)],
                    [Cell.From(3L),Cell.From(8L),Cell.From(6L)],[Cell.From(5L),Cell.From(6L),Cell.From(10L)]]);
                Check("SELECT * FROM blog ORDER BY rowid", [[Cell.From(4L),Cell.From(2L)],
                    [Cell.From(2L),Cell.From(4L)],[Cell.From(4L),Cell.From(8L)]]);
                Check("SELECT * FROM clog ORDER BY rowid", [[Cell.From(null),Cell.From(2L)],
                    [Cell.From(null),Cell.From(6L)],[Cell.From(null),Cell.From(10L)]]);
                Execute(native, "PRAGMA wal_checkpoint(TRUNCATE)");
                Assert.That(db.Checkpoint(CheckpointMode.Truncate).Code, Is.EqualTo(ResultCode.Ok));
                void Both(string sql) { Execute(native, sql); db.Execute(sql); }
                void Check(string sql, Cell[][] expected)
                {
                    Compare.Rows(expected, Query(native, sql), "ordered");
                    Compare.Rows(expected, db.Query(sql).Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered");
                }
            }

            if (identity.StartsWith("alter2-4.", StringComparison.Ordinal))
            {
                ChangeFormat(np, 5); ChangeFormat(mp, 5);
                byte[] nativeBytes = M19HostDatabase.ReadLive(np), managedBytes = M19HostDatabase.ReadLive(mp);
                using var native = OpenNative(); // SQLite defers the unsupported-format error until SQL.
                for (int attempt = 0; attempt < 3; attempt++)
                {
                    var error = Assert.Throws<NativeException>(() => Query(native, "SELECT * FROM sqlite_master"))!;
                    Assert.That(error.SqliteExtendedErrorCode, Is.EqualTo(1));
                    Assert.That(error.Message, Does.Contain("unsupported file format"));
                    Assert.That(SQLitePCL.raw.sqlite3_errcode(native.Handle!), Is.EqualTo(1));
                }
                var actual = Assert.Throws<EngineException>(() => { using var unexpected = OpenManaged(); })!;
                Assert.That(actual.Code, Is.EqualTo(ResultCode.Error));
                Assert.That(actual.Message, Is.EqualTo("unsupported file format"));
                Assert.That(M19HostDatabase.ReadLive(np), Is.EqualTo(nativeBytes));
                Assert.That(M19HostDatabase.ReadLive(mp), Is.EqualTo(managedBytes));
                return;
            }

            ChangeFormat(np, 2);
            using (var native = OpenNative())
            using (var db = OpenManaged())
            {
                Check("SELECT 1 FROM sqlite_master LIMIT 1");
                if (identity != "alter2-5.1")
                {
                    Execute(native, "VACUUM"); db.Execute("VACUUM");
                    Execute(native, "PRAGMA wal_checkpoint(TRUNCATE)");
                    Assert.That(db.Checkpoint(CheckpointMode.Truncate).Code, Is.EqualTo(ResultCode.Ok));
                }
                void Check(string sql) => Compare.Rows(Query(native, sql), db.Query(sql).Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered");
            }
            if (identity != "alter2-5.1") ChangeFormat(np, 2);
            using (var native = OpenNative())
            using (var db = OpenManaged())
            {
                if (identity == "alter2-6.3")
                {
                    Execute(native, "ATTACH '" + Path.Combine(directory, "native-aux.db") + "' AS aux;CREATE TABLE aux.t1(a,b);CREATE TABLE t1(a,b)");
                    db.Execute("ATTACH '" + Path.Combine(directory, "managed-aux.db") + "' AS aux;CREATE TABLE aux.t1(a,b);CREATE TABLE t1(a,b)");
                }
                foreach (string sql in new[] { "SELECT * FROM abc3 ORDER BY a", "SELECT * FROM blog ORDER BY rowid",
                    "SELECT * FROM clog ORDER BY rowid", "SELECT changes(),total_changes(),last_insert_rowid()", "PRAGMA integrity_check" })
                    Compare.Rows(Query(native, sql), db.Query(sql).Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered", sql);
                Execute(native, "PRAGMA wal_checkpoint(TRUNCATE)");
                Assert.That(db.Checkpoint(CheckpointMode.Truncate).Code, Is.EqualTo(ResultCode.Ok));
                Assert.That(BinaryPrimitives.ReadInt32BigEndian(M19HostDatabase.ReadLive(np).AsSpan(44)), Is.EqualTo(2));
                Assert.That(BinaryPrimitives.ReadInt32BigEndian(M19HostDatabase.ReadLive(mp).AsSpan(44)), Is.EqualTo(4));
            }
        }
        finally { Directory.Delete(directory, true); }

        Database OpenManaged() => Database.Open(mp, new() { Storage = new() { Durability = mode, PageSize = 1024 } });
        NativeConnection OpenNative()
        {
            var connection = new NativeConnection("Data Source=" + np + ";Pooling=False");
            connection.Open(); return connection;
        }
    }

    private static void ChangeFormat(string path, int format)
    {
        byte[] bytes = M19HostDatabase.ReadLive(path);
        BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(44), format);
        uint cookie = BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(40));
        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(40), unchecked(cookie + 1));
        File.WriteAllBytes(path, bytes);
    }
}
