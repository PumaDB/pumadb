extern alias Native;
using System.Buffers.Binary;
using System.Text;
using System.Text.Json;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Platform;
using PumaDB.SqliteParity;
using PumaDB.Storage;
using NativeConnection = Native::Microsoft.Data.Sqlite.SqliteConnection;
using NativeException = Native::Microsoft.Data.Sqlite.SqliteException;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("M19Storage")]
internal sealed class M19CapiStorageTests
{
    private static string Original(string name)
    {
        string path = "test/" + name;
        string source = File.ReadAllText(Path.Combine(Oracle.Root, "vendor/sqlite/source", path));
        using var selection = JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root,
            "tests/PumaDB.SqliteParityTests/UpstreamM19/storage-selection.json")));
        Assert.That(M19OriginalSchedule.Hash(source), Is.EqualTo(selection.RootElement.GetProperty("files")
            .EnumerateArray().Single(row => row.GetProperty("path").GetString() == path).GetProperty("sourceSha256").GetString()));
        return source;
    }

    [TestCase("capi3.test", 248, 6), TestCase("capi3c.test", 290, 3), Category("SqliteSlow")]
    public void CompleteNativeApiSourceRetainsCorruptionAndAllocatorDiagnostics(string name, int count, int faults)
    {
        var cases = M19OriginalSchedule.Assertions(M19TclAdapterTests.Run(Original(name), "native",
            sourceFileName: name, nativeProfile: "sqlite-default", retainSqlTrace: false, timeoutSeconds: 120));
        Assert.That(cases.Count, Is.EqualTo(count));
        string prefix = Path.GetFileNameWithoutExtension(name);
        foreach (string id in new[] { "7.1", "7.2", "8.1", "8.2", "8.3", "8.4", "8.5" })
            Assert.That(cases.ContainsKey(($"{prefix}-{id}", 1)), Is.True);
        for (int i = 1; i <= faults; i++)
            Assert.That(cases.ContainsKey(($"{prefix}-10-{i}", 1)), Is.True);
    }

    [TestCase(Durability.Normal, 0), TestCase(Durability.Full, 0)]
    [TestCase(Durability.Normal, 1), TestCase(Durability.Full, 1)]
    [TestCase(Durability.Normal, 2), TestCase(Durability.Full, 2)]
    public void FileFormatAndNullCatalogRowsHaveExplicitOpenAndQueryErrors(Durability mode, int kind)
    {
        _ = Original("capi3.test"); _ = Original("capi3c.test");
        Oracle.Load();
        string folder = Path.Combine(Path.GetTempPath(), "puma-m19-capi-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        string nativePath = Path.Combine(folder, "native.db"), managedPath = Path.Combine(folder, "managed.db");
        try
        {
            using (var native = OpenNative(nativePath))
            using (var db = Database.Open(managedPath, new() { Storage = new() { Durability = mode, PageSize = 1024 } }))
            {
                Execute(native, $"PRAGMA page_size=1024;PRAGMA journal_mode=WAL;PRAGMA synchronous={mode}");
                db.Configure(DatabaseSetting.Defensive, false);
                string sql = kind == 0
                    ? "CREATE TABLE tablename(x);CREATE TABLE t1(a VARINT,b BLOB,c VARCHAR(16));" +
                      "INSERT INTO t1 VALUES(1,2,3),('one','two',NULL),(1.2,1.3,1.4)"
                    : "CREATE TABLE t1(a);PRAGMA writable_schema=ON;INSERT INTO sqlite_master VALUES(" +
                      (kind == 1 ? "NULL" : "'table'") + ",NULL,NULL,NULL,NULL)";
                Execute(native, sql); db.Execute(sql);
                Execute(native, "PRAGMA wal_checkpoint(TRUNCATE)");
                Assert.That(db.Checkpoint(CheckpointMode.Truncate).Code, Is.EqualTo(ResultCode.Ok));
            }
            if (kind == 0)
                foreach (string path in new[] { nativePath, managedPath })
                {
                    byte[] bytes = File.ReadAllBytes(path);
                    BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(44), 5);
                    BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(40),
                        BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(40)) + 1);
                    File.WriteAllBytes(path, bytes);
                }
            byte[] before = File.ReadAllBytes(managedPath);
            using var reference = OpenNative(nativePath);
            var expected = Assert.Throws<NativeException>(() => Execute(reference, "SELECT * FROM sqlite_master"))!;
            Assert.That(expected.SqliteErrorCode, Is.EqualTo(kind == 0 ? 1 : 11));
            Assert.That(expected.Message, Does.Contain(kind == 0 ? "unsupported file format" : "malformed database schema (?)"));
            var opened = Database.TryOpen(managedPath, new() { Storage = new() { Durability = mode } });
            if (kind == 0)
            {
                Assert.That(opened.Database, Is.Null);
                Assert.That(opened.Code, Is.EqualTo(ResultCode.Error));
                Assert.That(opened.Error?.Message, Is.EqualTo("unsupported file format"));
            }
            else
            {
                Assert.That(opened.Code, Is.EqualTo(ResultCode.Ok));
                using var db = opened.Database!;
                Assert.That(db.TryExecute("SELECT * FROM sqlite_master"), Is.EqualTo(ResultCode.Corrupt));
                Assert.That(db.LastError?.Message, Is.EqualTo("malformed database schema (?)"));
            }
            Assert.That(File.ReadAllBytes(managedPath), Is.EqualTo(before));
        }
        finally { Directory.Delete(folder, true); }
    }

    [TestCase(Durability.Normal, false), TestCase(Durability.Full, false)]
    [TestCase(Durability.Normal, true), TestCase(Durability.Full, true)]
    public void CatalogResourceFailuresPreserveOwnedErrorTextAndRecover(Durability mode, bool predicate)
    {
        _ = Original("capi3.test"); _ = Original("capi3c.test");
        string folder = Path.Combine(Path.GetTempPath(), "puma-m19-capi-fault-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        var vfs = new TclWorker.FtsFaultVfs(PlatformVfs.Default);
        int reached = 0;
        try
        {
            using (var db = Database.Open(Path.Combine(folder, "test.db"), new() { Vfs = vfs, Storage = new() { Durability = mode } }))
            {
                string sql = "SELECT * FROM sqlite_master" + (predicate ? " WHERE rowid>5" : "");
                bool complete = false;
                for (int position = 1; position <= 200; position++)
                {
                    db.ReleaseMemory();
                    vfs.Faults.Start("memory", position, false);
                    ResultCode result = db.TryExecute(sql);
                    vfs.Faults.Stop();
                    if (vfs.Faults.Hits == 0)
                    {
                        Assert.That(result, Is.EqualTo(ResultCode.Ok));
                        complete = true;
                        break;
                    }
                    reached++;
                    Assert.That(result, Is.EqualTo(ResultCode.NoMemory));
                    Assert.That(db.ErrorCode, Is.EqualTo(ResultCode.NoMemory));
                    string error = db.LastError!.Value.Message;
                    Assert.That(error, Is.EqualTo("out of memory"));
                    Assert.That(Encoding.UTF8.GetString(Encoding.UTF8.GetBytes(error)), Is.EqualTo(error));
                    Assert.That(db.TryExecute(sql), Is.EqualTo(ResultCode.Ok));
                    Assert.That(error, Is.EqualTo("out of memory"), "Owned text survives later successful calls");
                }
                Assert.That(complete, Is.True, "Resource sequence must reach its no-hit terminal");
                Assert.That(reached, Is.Positive);
                Assert.That(db.Query("PRAGMA integrity_check")[0][0].GetText(), Is.EqualTo("ok"));
            }
            Assert.That(vfs.OpenFiles, Is.Zero);
        }
        finally { vfs.Faults.Stop(); Directory.Delete(folder, true); }
    }

    private static NativeConnection OpenNative(string path)
    {
        var connection = new NativeConnection("Data Source=" + path + ";Pooling=False");
        connection.Open();
        return connection;
    }

    private static void Execute(NativeConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }
}
