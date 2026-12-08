extern alias Native;

using System.Runtime.InteropServices;
using System.Text.Json;
using NativeConnection = Native::Microsoft.Data.Sqlite.SqliteConnection;
using NativeException = Native::Microsoft.Data.Sqlite.SqliteException;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.SqliteParity;
using PumaDB.Storage;
using PumaDB.Values;

namespace PumaDB.SqliteParityTests;

// memdb1's in-place handle replacement has an intentionally different managed
// equivalent: a fresh owner. Exercise the native boundary and the owned result
// independently; a test adapter must not simulate mutation of a live owner.
[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19"), Category("M19BuiltinsApi")]
internal sealed class M19ImageOwnershipTests
{
    [Test]
    public void OriginalNativeImageSourceCompletesAllAssertions()
    {
        const string source = "test/memdb1.test";
        string original = File.ReadAllText(Path.Combine(Oracle.Root, "vendor/sqlite/source", source));
        using var selection = JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root,
            "tests/PumaDB.SqliteParityTests/UpstreamM19/storage-selection.json")));
        Assert.That(M19OriginalSchedule.Hash(original), Is.EqualTo(selection.RootElement.GetProperty("files")
            .EnumerateArray().Single(row => row.GetProperty("path").GetString() == source).GetProperty("sourceSha256").GetString()));
        var cases = M19OriginalSchedule.Assertions(M19TclAdapterTests.Run(original, "native",
            sourceFileName: "memdb1.test", nativeProfile: "sqlite-default", retainSqlTrace: false));
        Assert.That(cases, Has.Count.EqualTo(56));
        foreach (string identity in new[] { "400", "410", "650", "800", "810", "820", "830", "1210", "1220", "1460" })
            Assert.That(cases.ContainsKey(("memdb1-" + identity, 1)), Is.True);
    }

    [TestCase(Durability.Normal), TestCase(Durability.Full)]
    public void EmptyAndMalformedImagesHaveExplicitEagerValidation(Durability mode)
    {
        using var native = OpenNative();
        using var api = new ImageApi();
        Assert.That(api.Deserialize(native, []), Is.Zero);
        Assert.That(Scalar(native, "PRAGMA integrity_check"), Is.EqualTo("ok"));
        Execute(native, "CREATE TABLE t4(a,b);INSERT INTO t4 VALUES('hello','world!')");
        Assert.That(Scalar(native, "SELECT a||b FROM t4"), Is.EqualTo("helloworld!"));
        Assert.That(Scalar(native, "SELECT a FROM t4"), Is.EqualTo("hello"));
        Assert.That(Scalar(native, "SELECT b FROM t4"), Is.EqualTo("world!"));
        Assert.That(Scalar(native, "PRAGMA integrity_check"), Is.EqualTo("ok"));
        Assert.That(Assert.Throws<EngineException>(() => Database.Deserialize([], Options(mode)))!.Code,
            Is.EqualTo(ResultCode.NotADatabase), "A complete managed image includes its header");
        using var empty = Database.Open(":memory:", Options(mode));
        Assert.That(empty.Query("PRAGMA integrity_check")[0][0].GetText(), Is.EqualTo("ok"));
        empty.Execute("CREATE TABLE t4(a,b);INSERT INTO t4 VALUES('hello','world!')");
        Assert.That(empty.Query("SELECT * FROM t4")[0].Select(v => v.GetText()), Is.EqualTo(new[] { "hello", "world!" }));
        Assert.That(empty.Query("PRAGMA integrity_check")[0][0].GetText(), Is.EqualTo("ok"));
        Assert.That(api.Deserialize(native, "not-a-database"u8.ToArray()), Is.Zero);
        Assert.That(Assert.Throws<NativeException>(() => Scalar(native, "PRAGMA integrity_check"))!.SqliteErrorCode,
            Is.EqualTo(26));
        Assert.That(Assert.Throws<EngineException>(() => Database.Deserialize("not-a-database"u8, Options(mode)))!.Code,
            Is.EqualTo(ResultCode.NotADatabase));
    }

    [TestCase(Durability.Normal), TestCase(Durability.Full)]
    public void ThousandRowImageRetainsMainAndTempOwnership(Durability mode)
    {
        using var native = OpenNative();
        using var api = new ImageApi();
        Execute(native, "CREATE TEMP TABLE t0(a);CREATE TABLE t1(x);" +
            "WITH RECURSIVE c(x) AS (VALUES(1) UNION ALL SELECT x+1 FROM c WHERE x<1000) " +
            "INSERT INTO t1(x) SELECT random() FROM c");
        byte[] image = api.Serialize(native);
        long[] expected;
        using (var command = native.CreateCommand())
        {
            command.CommandText = "SELECT x FROM t1 ORDER BY rowid";
            using var reader = command.ExecuteReader();
            var values = new List<long>();
            while (reader.Read()) values.Add(reader.GetInt64(0));
            expected = values.ToArray();
        }
        Assert.That(expected, Has.Length.EqualTo(1000));
        Assert.That(api.Deserialize(native, image, "temp"), Is.EqualTo(1));
        Assert.That(Scalar(native, "SELECT count(*) FROM t1"), Is.EqualTo(1000));
        Assert.That(Scalar(native, "SELECT count(*) FROM temp.t0"), Is.EqualTo(0));

        using var owner = Database.Deserialize(image, Options(mode));
        owner.Execute("CREATE TEMP TABLE t0(a)");
        using var copy = Database.Deserialize(owner.Serialize(), Options(mode));
        foreach (var db in new[] { owner, copy })
        {
            Assert.That(db.Query("SELECT x FROM t1 ORDER BY rowid").Select(row => row[0].Integer), Is.EqualTo(expected));
            Assert.That(db.Query("PRAGMA integrity_check")[0][0].GetText(), Is.EqualTo("ok"));
        }
        Assert.That(owner.Query("SELECT count(*) FROM temp.t0")[0][0].Integer, Is.Zero);
        Assert.That(copy.Query("SELECT name FROM temp.sqlite_schema"), Is.Empty);
    }

    [TestCase(Durability.Normal), TestCase(Durability.Full)]
    public void EponymousJsonColumnsSurviveFreshImageOwnership(Durability mode)
    {
        using var native = OpenNative();
        using var api = new ImageApi();
        Execute(native, "CREATE TABLE t(x)");
        using var owner = Database.Deserialize(api.Serialize(native), Options(mode));
        const string sql = "SELECT * FROM json_each('[1]')";
        object[] golden = [0L, 1L, "integer", 1L, 1L, DBNull.Value, "$[0]", "$"];
        void CheckNative()
        {
            using var command = native.CreateCommand(); command.CommandText = sql;
            using var reader = command.ExecuteReader();
            Assert.That(reader.Read(), Is.True);
            var row = new object[reader.FieldCount]; reader.GetValues(row);
            Assert.That(row, Is.EqualTo(golden));
            Assert.That(reader.Read(), Is.False);
        }
        void CheckOwned(Database db)
        {
            var rows = db.Query(sql);
            Assert.That(rows, Has.Count.EqualTo(1));
            Assert.That(rows[0], Has.Length.EqualTo(8));
            Assert.That(rows[0].Take(2).Select(v => v.Integer), Is.EqualTo(new long[] { 0, 1 }));
            Assert.That(rows[0][2].GetText(), Is.EqualTo("integer"));
            Assert.That(rows[0][3].Integer, Is.EqualTo(1));
            Assert.That(rows[0][4].Integer, Is.EqualTo(1));
            Assert.That(rows[0][5].Type, Is.EqualTo(StorageClass.Null));
            Assert.That(rows[0].Skip(6).Select(v => v.GetText()), Is.EqualTo(new[] { "$[0]", "$" }));
        }
        CheckNative(); CheckOwned(owner);
        byte[] image = api.Serialize(native);
        Assert.That(api.Deserialize(native, image), Is.Zero);
        using var copy = Database.Deserialize(image, Options(mode));
        CheckNative(); CheckOwned(owner); CheckOwned(copy);
    }

    [TestCase(Durability.Normal), TestCase(Durability.Full)]
    public void TruncatedWalImageHasExplicitEagerValidation(Durability mode)
    {
        string folder = Path.Combine(Path.GetTempPath(), "pumadb-m19-image-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            string path = Path.Combine(folder, "test.db");
            using (var disk = new NativeConnection("Data Source=" + path + ";Pooling=False"))
            {
                disk.Open();
                Execute(disk, "PRAGMA auto_vacuum=0;PRAGMA page_size=8192;PRAGMA journal_mode=WAL;" +
                    "CREATE TABLE t1(x,y);INSERT INTO t1 VALUES(1,2);CREATE TABLE t2(x,y)");
            }
            byte[] complete = File.ReadAllBytes(path);
            Assert.That(complete, Has.Length.EqualTo(3 * 8192));
            byte[] truncated = complete[..(20 * 1024)];
            using var native = OpenNative();
            using var api = new ImageApi();
            Assert.That(api.Deserialize(native, truncated), Is.Zero);
            Execute(native, "PRAGMA locking_mode=exclusive");
            Assert.That(Scalar(native, "PRAGMA locking_mode"), Is.EqualTo("exclusive"));
            Assert.That(Scalar(native, "SELECT x||':'||y FROM t1"), Is.EqualTo("1:2"));
            Execute(native, "INSERT INTO t1 VALUES(3,4)");
            Assert.That(Scalar(native, "SELECT group_concat(x||':'||y) FROM t1"), Is.EqualTo("1:2,3:4"));
            Assert.That(Assert.Throws<NativeException>(() => Scalar(native, "PRAGMA wal_checkpoint"))!.SqliteErrorCode,
                Is.EqualTo(11));
            Assert.That(Assert.Throws<EngineException>(() => Database.Deserialize(truncated, Options(mode, 8192)))!.Code,
                Is.EqualTo(ResultCode.NotADatabase), "An owned image rejects an incomplete 8192-byte page before publishing its owner");
            using var copy = Database.Deserialize(complete, Options(mode, 8192));
            Assert.That(copy.Query("SELECT * FROM t1")[0].Select(v => v.Integer), Is.EqualTo(new long[] { 1, 2 }));
            copy.Execute("INSERT INTO t1 VALUES(3,4)");
            Assert.That(copy.Query("SELECT * FROM t1").SelectMany(row => row).Select(v => v.Integer),
                Is.EqualTo(new long[] { 1, 2, 3, 4 }));
            Assert.That(copy.Query("PRAGMA integrity_check")[0][0].GetText(), Is.EqualTo("ok"));
        }
        finally { Directory.Delete(folder, recursive: true); }
    }

    [TestCase(Durability.Normal, false), TestCase(Durability.Full, false)]
    [TestCase(Durability.Normal, true), TestCase(Durability.Full, true)]
    public void ActiveReadersKeepTheirOwnerWhenAnImageIsCopied(Durability mode, bool eponymous)
    {
        using var native = OpenNative();
        using var api = new ImageApi();
        Execute(native, "CREATE TABLE t(x);INSERT INTO t VALUES(1),(2)");
        byte[] image = api.Serialize(native);
        using var owned = Database.Deserialize(image, Options(mode));
        string sql = eponymous ? "SELECT value FROM json_each('[1,2,3]')" : "SELECT x FROM t";
        using var command = native.CreateCommand(); command.CommandText = sql;
        using var nativeReader = command.ExecuteReader();
        using var reader = owned.Prepare(sql).Statement!;
        var values = new List<long>();
        while (nativeReader.Read())
        {
            Assert.That(reader.Step(), Is.EqualTo(ResultCode.Row));
            values.Add(reader.GetInt64(0));
            Assert.That(values[^1], Is.EqualTo(nativeReader.GetInt64(0)));
            Assert.That(api.Deserialize(native, image), Is.EqualTo(5));
            using var copy = Database.Deserialize(image, Options(mode));
            Assert.That(copy, Is.Not.SameAs(owned));
            Assert.That(copy.Query("SELECT x FROM t").Select(r => r[0].Integer), Is.EqualTo(new long[] { 1, 2 }));
            copy.Execute("INSERT INTO t VALUES(9)");
        }
        Assert.That(reader.Step(), Is.EqualTo(ResultCode.Done));
        Assert.That(values, Is.EqualTo(eponymous ? new long[] { 1, 2, 3 } : new long[] { 1, 2 }));
        Assert.That(owned.Query("SELECT x FROM t").Select(r => r[0].Integer), Is.EqualTo(new long[] { 1, 2 }));
        Assert.That(owned.Query("SELECT value FROM json_each('[4,5]')").Select(r => r[0].Integer),
            Is.EqualTo(new long[] { 4, 5 }));
    }

    [TestCase(Durability.Normal), TestCase(Durability.Full)]
    public void BackupSourceAndDestinationLifetimesAreIndependentOfFreshImages(Durability mode)
    {
        using var source = OpenNative();
        using var destination = OpenNative();
        using var api = new ImageApi();
        Execute(source, "CREATE TABLE t(x);INSERT INTO t VALUES(1),(2)");
        byte[] image = api.Serialize(source);
        using var owned = Database.Deserialize(image, Options(mode));
        using var target = Database.Open(":memory:", Options(mode));
        nint backup = api.BeginBackup(source, destination);
        try
        {
            Assert.That(api.StepBackup(backup, 2), Is.EqualTo(101));
            Assert.That(api.Deserialize(source, image), Is.EqualTo(5));
            using var session = owned.BeginBackup(target);
            Assert.That(session.Step(2), Is.EqualTo(ResultCode.Done));
            using var copy = Database.Deserialize(image, Options(mode));
            Assert.That(copy.Query("SELECT x FROM t").Select(r => r[0].Integer), Is.EqualTo(new long[] { 1, 2 }));
        }
        finally { Assert.That(api.FinishBackup(backup), Is.Zero); }
        backup = api.BeginBackup(source, destination);
        try
        {
            Assert.That(api.Deserialize(destination, image), Is.Zero);
            using var session = owned.BeginBackup(target);
            using var freshTarget = Database.Deserialize(image, Options(mode));
            Assert.That(freshTarget, Is.Not.SameAs(target));
            Assert.That(api.StepBackup(backup, 2), Is.EqualTo(101));
            Assert.That(session.Step(2), Is.EqualTo(ResultCode.Done));
            Assert.That(Assert.Throws<EngineException>(() => target.Query("SELECT x FROM t"))!.Code,
                Is.EqualTo(ResultCode.Busy), "The owned backup destination remains leased until Finish");
            Assert.That(session.Finish(), Is.EqualTo(ResultCode.Ok));
            foreach (var db in new[] { owned, target, freshTarget })
                Assert.That(db.Query("SELECT x FROM t").Select(r => r[0].Integer), Is.EqualTo(new long[] { 1, 2 }));
        }
        finally { Assert.That(api.FinishBackup(backup), Is.Zero); }
    }

    [TestCase(Durability.Normal), TestCase(Durability.Full)]
    public void PreparedStatementsAndAttachedReadersRemainWithTheirOriginalOwner(Durability mode)
    {
        using var original = OpenNative();
        using var native = OpenNative();
        using var api = new ImageApi();
        Execute(original, "CREATE TABLE t1(a,b);CREATE INDEX i1 ON t1(a);INSERT INTO t1 VALUES(1,1),(2,2)");
        byte[] image = api.Serialize(original);
        Execute(native, "CREATE TABLE t2(a,b);CREATE TABLE t1(c,d);INSERT INTO t1 VALUES(1,1),(2,2)");
        using var owned = Database.Deserialize(api.Serialize(native), Options(mode));
        using var command = native.CreateCommand(); command.CommandText = "SELECT * FROM t1"; command.Prepare();
        using var prepared = owned.Prepare("SELECT * FROM t1").Statement!;
        Assert.That(api.Deserialize(native, image), Is.Zero);
        using (var reader = command.ExecuteReader())
        {
            Assert.That(reader.GetName(0), Is.EqualTo("a"));
            Assert.That(reader.GetName(1), Is.EqualTo("b"));
            Assert.That(reader.Read(), Is.True);
        }
        using var fresh = Database.Deserialize(image, Options(mode));
        Assert.That(prepared.Step(), Is.EqualTo(ResultCode.Row));
        Assert.That(prepared.GetColumnName(0), Is.EqualTo("c"));
        using (var replacement = fresh.Prepare("SELECT * FROM t1").Statement!)
        {
            Assert.That(replacement.GetColumnName(0), Is.EqualTo("a"));
            Assert.That(replacement.GetColumnName(1), Is.EqualTo("b"));
        }
        prepared.Reset();
        const string attach = "ATTACH '' AS aux;CREATE TABLE aux.t3(x);INSERT INTO aux.t3 VALUES(1),(2),(3)";
        Execute(native, attach); owned.Execute(attach);
        const string sql = "SELECT (SELECT x FROM t3 WHERE t3.x=o.x) AS a FROM t3 AS o";
        using var attachedCommand = native.CreateCommand(); attachedCommand.CommandText = sql;
        using var attachedReader = attachedCommand.ExecuteReader();
        using var ownedReader = owned.Prepare(sql).Statement!;
        for (int row = 1; row <= 3; row++)
        {
            Assert.That(attachedReader.Read(), Is.True);
            Assert.That(ownedReader.Step(), Is.EqualTo(ResultCode.Row));
            Assert.That(attachedReader.GetInt64(0), Is.EqualTo(row));
            Assert.That(ownedReader.GetInt64(0), Is.EqualTo(row));
            Assert.That(api.Deserialize(native, image), Is.Zero);
            using var copy = Database.Deserialize(image, Options(mode));
            Assert.That(copy.Query("SELECT count(*) FROM t1")[0][0].Integer, Is.EqualTo(2));
        }
        Assert.That(attachedReader.Read(), Is.False);
        Assert.That(ownedReader.Step(), Is.EqualTo(ResultCode.Done));
    }

    [TestCase(Durability.Normal), TestCase(Durability.Full)]
    public void TempSchemaAndTriggersHaveExplicitConnectionOwnership(Durability mode)
    {
        using var native = OpenNative();
        using var api = new ImageApi();
        Execute(native, "CREATE TABLE t1(x)");
        byte[] image = api.Serialize(native);
        using var owned = Database.Deserialize(image, Options(mode));
        const string setup = "CREATE TEMP TABLE tlog(y);CREATE TEMP TRIGGER tr AFTER INSERT ON main.t1 BEGIN INSERT INTO tlog VALUES(new.x);END;INSERT INTO t1 VALUES(1)";
        Execute(native, setup); owned.Execute(setup);
        Assert.That(api.Deserialize(native, image, "temp"), Is.EqualTo(1));
        Assert.That(api.Deserialize(native, image), Is.Zero);
        using var copy = Database.Deserialize(image, Options(mode));
        Execute(native, "INSERT INTO t1 VALUES(2)"); copy.Execute("INSERT INTO t1 VALUES(2)");
        Assert.That(Scalar(native, "SELECT y FROM tlog"), Is.EqualTo(1L));
        Assert.That(Scalar(native, "SELECT name||':'||tbl_name FROM temp.sqlite_schema WHERE type='trigger'"), Is.EqualTo("tr:t1"));
        Assert.That(copy.Query("SELECT name FROM temp.sqlite_schema"), Is.Empty);
        Assert.That(owned.Query("SELECT y FROM tlog")[0][0].Integer, Is.EqualTo(1));
        owned.Execute("INSERT INTO t1 VALUES(3)");
        Assert.That(owned.Query("SELECT y FROM tlog").Select(r => r[0].Integer), Is.EqualTo(new long[] { 1, 3 }));
        Execute(native, "CREATE TEMP TABLE t1(x);INSERT INTO temp.t1 VALUES(3)");
        Assert.That(Scalar(native, "SELECT y FROM tlog"), Is.EqualTo(1L));
        Execute(native, "DROP TRIGGER temp.tr");
        Assert.That(Scalar(native, "SELECT count(*) FROM temp.sqlite_schema WHERE type='trigger'"), Is.EqualTo(0L));
        // Unlike the C receiver API, copying a TEMP image into a fresh main
        // owner is meaningful and does not mutate the old TEMP namespace.
        using var tempCopy = Database.Deserialize(owned.Serialize("temp"), Options(mode));
        Assert.That(tempCopy.Query("SELECT y FROM tlog").Select(r => r[0].Integer), Is.EqualTo(new long[] { 1, 3 }));
    }

    private static DatabaseOptions Options(Durability mode, int pageSize = 1024) => new() { Storage = new() { Durability = mode, PageSize = pageSize } };
    private static NativeConnection OpenNative()
    { var db = new NativeConnection("Data Source=:memory:;Pooling=False"); db.Open(); Execute(db, "PRAGMA page_size=1024"); return db; }
    private static void Execute(NativeConnection db, string sql)
    { using var command = db.CreateCommand(); command.CommandText = sql; command.ExecuteNonQuery(); }
    private static object? Scalar(NativeConnection db, string sql)
    { using var command = db.CreateCommand(); command.CommandText = sql; return command.ExecuteScalar(); }

    private sealed unsafe class ImageApi : IDisposable
    {
        private readonly nint _library = NativeLibrary.Load(Path.Combine(Oracle.Root, "artifacts/native/enabled",
            OperatingSystem.IsWindows() ? "sqlite3.dll" : OperatingSystem.IsLinux() ? "libsqlite3.so" : "libsqlite3.dylib"));
        internal byte[] Serialize(NativeConnection db)
        {
            var serialize = (delegate* unmanaged[Cdecl]<nint, byte*, long*, uint, byte*>)NativeLibrary.GetExport(_library, "sqlite3_serialize");
            long size;
            byte* data;
            fixed (byte* schema = "main\0"u8) data = serialize(db.Handle!.DangerousGetHandle(), schema, &size, 0);
            Assert.That((nint)data, Is.Not.Zero);
            try { return new ReadOnlySpan<byte>(data, checked((int)size)).ToArray(); }
            finally { ((delegate* unmanaged[Cdecl]<void*, void>)NativeLibrary.GetExport(_library, "sqlite3_free"))(data); }
        }
        internal int Deserialize(NativeConnection db, byte[] bytes, string schemaName = "main")
        {
            var allocate = (delegate* unmanaged[Cdecl]<ulong, byte*>)NativeLibrary.GetExport(_library, "sqlite3_malloc64");
            var deserialize = (delegate* unmanaged[Cdecl]<nint, byte*, byte*, long, long, uint, int>)NativeLibrary.GetExport(_library, "sqlite3_deserialize");
            byte* copy = allocate((ulong)Math.Max(bytes.Length, 1));
            Assert.That((nint)copy, Is.Not.Zero);
            bytes.CopyTo(new Span<byte>(copy, bytes.Length));
            // memdb.c frees FREEONCLOSE input on failure as well as close.
            fixed (byte* schema = System.Text.Encoding.UTF8.GetBytes(schemaName + '\0'))
                return deserialize(db.Handle!.DangerousGetHandle(), schema, copy, bytes.Length, bytes.Length, 3);
        }
        internal nint BeginBackup(NativeConnection source, NativeConnection target)
        {
            var init = (delegate* unmanaged[Cdecl]<nint, byte*, nint, byte*, nint>)NativeLibrary.GetExport(_library, "sqlite3_backup_init");
            fixed (byte* schema = "main\0"u8)
            {
                nint backup = init(target.Handle!.DangerousGetHandle(), schema, source.Handle!.DangerousGetHandle(), schema);
                Assert.That(backup, Is.Not.Zero); return backup;
            }
        }
        internal int StepBackup(nint backup, int pages) =>
            ((delegate* unmanaged[Cdecl]<nint, int, int>)NativeLibrary.GetExport(_library, "sqlite3_backup_step"))(backup, pages);
        internal int FinishBackup(nint backup) =>
            ((delegate* unmanaged[Cdecl]<nint, int>)NativeLibrary.GetExport(_library, "sqlite3_backup_finish"))(backup);
        public void Dispose() => NativeLibrary.Free(_library);
    }
}
