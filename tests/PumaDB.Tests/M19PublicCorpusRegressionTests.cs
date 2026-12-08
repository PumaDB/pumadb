using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Values;
using PumaDB.Tests.Native;

namespace PumaDB.Tests;

[TestFixture, NonParallelizable]
public sealed class M19PublicCorpusRegressionTests
{
    [Test]
    public void BlobIntegrityCheckDoesNotRetainTheWholeTable()
    {
        // A small counterpart of test-dbs/employee.db: observe retained BLOB
        // owners during CHECK evaluation without measuring unrelated GC users.
        using var db = Database.Open(":memory:");
        bool observe = false; int peak = 0;
        var payloads = new List<WeakReference>();
        using var function = db.RegisterScalar("payload_guard", 1, (context, arguments) =>
        {
            if (observe)
            {
                Assert.That(System.Runtime.InteropServices.MemoryMarshal.TryGetArray(arguments[0].ByteMemory, out var bytes), Is.True);
                payloads.Add(new WeakReference(bytes.Array));
                GC.Collect(2, GCCollectionMode.Forced, true, true);
                peak = Math.Max(peak, payloads.Count(reference => reference.IsAlive));
            }
            context.SetResult(1L);
        }, FunctionFlags.Deterministic);
        db.Execute("CREATE TABLE t(payload BLOB CHECK(payload_guard(payload))); BEGIN");
        for (int i = 0; i < 16; i++) db.Execute("INSERT INTO t VALUES(zeroblob(262144))");
        db.Execute("COMMIT");
        Assert.That(db.Query("SELECT sum(length(payload)) FROM t")[0][0].Integer, Is.EqualTo(4 * 1024 * 1024));
        observe = true;
        Assert.That(db.Query("PRAGMA integrity_check")[0][0].GetText(), Is.EqualTo("ok"));
        Assert.That(payloads, Has.Count.EqualTo(16));
        Assert.That(peak, Is.LessThanOrEqualTo(4), "Integrity checking must stream BLOB rows");
        TestContext.Out.WriteLine($"Peak retained BLOB owners during integrity checking: {peak}");
    }

    // fuzzdata5.db SQL 1094, 5380, 5437 and 6810: an empty transaction
    // must not dereference a catalog that no statement has needed to load.
    [TestCase("BEGIN; END")]
    [TestCase("SAVEPOINT a; SAVEPOINT b; RELEASE a")]
    [TestCase("BEGIN IMMEDIATE; COMMIT")]
    [TestCase("BEGIN; ROLLBACK; SAVEPOINT a; RELEASE a")]
    public void EmptyForeignKeyTransactionsDoNotRequireACatalog(string sql)
    {
        using var db = Database.Open(":memory:", new() { ForeignKeys = true });
        using var native = new NativeDatabase(); native.Execute("PRAGMA foreign_keys=ON");
        Assert.That(db.Main.Catalog, Is.Null);
        native.Execute(sql);
        Assert.DoesNotThrow(() => db.Execute(sql));
        Assert.That(db.AutoCommit, Is.True);
        Assert.That(db.Main.Catalog, Is.Null);
        Assert.That(db.Changes, Is.Zero);
        Assert.That(db.TotalChanges, Is.Zero);
    }

    [Test]
    public void PersistedIndexColumnDamageIsSchemaCorruption()
    {
        string path = Path.Combine(Path.GetTempPath(), "puma-index-schema-" + Guid.NewGuid() + ".db");
        try
        {
            using (var original = new NativeDatabase(path))
                original.Execute("PRAGMA journal_mode=WAL; CREATE TABLE t(a); CREATE INDEX i ON t(a);" +
                    "PRAGMA writable_schema=ON; UPDATE sqlite_schema SET sql='CREATE INDEX i ON t(missing)' WHERE name='i'");
            using var native = new NativeDatabase(path);
            using var managed = Database.Open(path);
            var expected = native.Query("PRAGMA integrity_check");
            Assert.That(expected.ExtendedCode & 255, Is.EqualTo((int)ResultCode.Corrupt));
            Assert.That(managed.TryExecute("PRAGMA integrity_check") & (ResultCode)255, Is.EqualTo(ResultCode.Corrupt));
            Assert.That(managed.LastError!.Value.Message, Does.Contain("malformed database schema (i)"));
        }
        finally { foreach (string suffix in new[] { "", "-wal", "-shm" }) File.Delete(path + suffix); }
    }

    [Test]
    public void CorruptAutoVacuumFlagCannotOverflowPointerMapOffsets()
    {
        string path = Path.Combine(Path.GetTempPath(), "puma-pointer-map-" + Guid.NewGuid() + ".db");
        try
        {
            using (var original = new NativeDatabase(path))
                original.Execute("PRAGMA journal_mode=WAL; CREATE TABLE t(a); INSERT INTO t VALUES(42)");
            byte[] image = File.ReadAllBytes(path);
            // dbfuzz001-320 and fuzz3 byte-52 mutations claim that a normal
            // table root on page 2 is instead an auto-vacuum pointer map.
            System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(image.AsSpan(52), 2);
            File.WriteAllBytes(path, image);
            using var managed = Database.Open(path);
            var rows = managed.Query("PRAGMA integrity_check");
            Assert.That(rows[0][0].GetText(), Is.EqualTo("Invalid pointer-map offset."));
            using var native = new NativeDatabase(path);
            var expected = native.Query("PRAGMA integrity_check");
            Assert.That(expected.ExtendedCode != 0 || expected.Rows[0][0].Text != "ok", Is.True);
        }
        finally { foreach (string suffix in new[] { "", "-wal", "-shm" }) File.Delete(path + suffix); }
    }

    [TestCase(PumaDB.Storage.Durability.Normal)]
    [TestCase(PumaDB.Storage.Durability.Full)]
    public void DbFuzzJournalSequenceRetainsAllInsertsInWal(PumaDB.Storage.Durability mode)
    {
        string path = Path.Combine(Path.GetTempPath(), "puma-dbfuzz-wal-" + Guid.NewGuid() + ".db");
        string nativePath = path + ".native";
        try
        {
            using (var native = new NativeDatabase(nativePath))
            using (var managed = Database.Open(path, new() { Storage = new() { Durability = mode } }))
            {
                native.Execute("PRAGMA journal_mode=WAL; PRAGMA synchronous=" + (int)mode);
                // dbfuzz001-430/420/430/440: only journal transitions are
                // excluded; preserve every INSERT and exclusive lock policy.
                const string sql = "CREATE TABLE t1(a INTEGER,b INT,c DEFAULT 0); PRAGMA locking_mode=EXCLUSIVE;" +
                    "INSERT INTO t1 VALUES(1,2,3); INSERT INTO t1 VALUES(4,5,6); INSERT INTO t1 VALUES(7,8,9);";
                native.Execute(sql); managed.Execute(sql);
                BuiltinFunctionTests.AssertRows(native.Query("SELECT * FROM t1 ORDER BY a").Rows, managed.Query("SELECT * FROM t1 ORDER BY a"));
                Assert.That(managed.TotalChanges, Is.EqualTo(3));
                const string rollback = "BEGIN; INSERT INTO t1 VALUES(10,11,12); ROLLBACK";
                native.Execute(rollback); managed.Execute(rollback);
                BuiltinFunctionTests.AssertRows(native.Query("PRAGMA integrity_check").Rows, managed.Query("PRAGMA integrity_check"));
                Assert.That(managed.Query("PRAGMA journal_mode")[0][0].GetText(), Is.EqualTo("wal"));
            }
            using var reopened = Database.Open(path);
            using var nativeReopened = new NativeDatabase(nativePath);
            BuiltinFunctionTests.AssertRows(nativeReopened.Query("SELECT * FROM t1 ORDER BY a").Rows, reopened.Query("SELECT * FROM t1 ORDER BY a"));
            Assert.That(reopened.Query("SELECT count(*) FROM t1")[0][0].Integer, Is.EqualTo(3));
        }
        finally
        {
            foreach (string file in new[] { path, nativePath })
            foreach (string suffix in new[] { "", "-wal", "-shm" }) File.Delete(file + suffix);
        }
    }

    [TestCase(900, false), TestCase(999, false), TestCase(900, true), TestCase(999, true)]
    public void DeepStandaloneArithmeticPreservesNativeDepthAndErrors(int terms, bool parameterized)
    {
        using var managed = Database.Open(":memory:");
        using var native = new NativeDatabase();
        string expression = string.Join('-', Enumerable.Repeat(parameterized ? "?1" : "1", terms));
        string sql = "DETACH " + expression;
        var expected = native.Query(sql, parameterized ? [NativeValue.Null] : []);
        Assert.That(expected.ExtendedCode, Is.EqualTo((int)ResultCode.Error));
        Assert.That(managed.TryExecute(sql), Is.EqualTo(ResultCode.Error));
        Assert.That(managed.LastError?.Message, Is.EqualTo(expected.Error));
        Assert.That(managed.Query("SELECT 42")[0][0].Integer, Is.EqualTo(42));
    }

    // test-dbs/sqliterepo.db sqlite_autoindex_rcvfrom_1 uses a four-column
    // sqlite_schema record. OP_Column supplies the missing fifth NULL.
    [Test]
    public void HistoricalImplicitIndexRecordMayOmitTrailingNull()
    {
        byte[] image;
        using (var source = Database.Open(":memory:"))
        {
            source.Execute("CREATE TABLE t(id INTEGER PRIMARY KEY, value TEXT UNIQUE); INSERT INTO t VALUES(1,'one')");
            source.Execute("BEGIN IMMEDIATE");
            var entry = source.Main.Catalog.Entries.Single(e => e.Name == "sqlite_autoindex_t_1");
            var record = source.Main.Tree.SeekTable(1, entry.RowId)!.Value.Record;
            var values = RecordCodec.Decode(record, TextEncoding.Utf8);
            source.Main.Tree.UpsertTable(1, entry.RowId, RecordCodec.Encode(values[..4]));
            source.Execute("COMMIT");
            image = source.Serialize();
        }
        string file = Path.Combine(Path.GetTempPath(), "puma-m19-old-schema-" + Guid.NewGuid() + ".db");
        try
        {
            File.WriteAllBytes(file, image);
            using var native = new NativeDatabase(file);
            using var db = Database.Deserialize(image);
            foreach (string sql in new[] { "SELECT * FROM t WHERE value='one'", "PRAGMA integrity_check", "SELECT sql IS NULL FROM sqlite_schema WHERE type='index'" })
                BuiltinFunctionTests.AssertRows(native.Query(sql).Rows, db.Query(sql));
            Assert.That(db.TryExecute("INSERT INTO t VALUES(2,'one')"), Is.EqualTo(ResultCode.ConstraintUnique));
            Assert.That(db.Main.Tree.IntegrityCheck(), Is.Empty);
            native.Execute("VACUUM"); db.Execute("VACUUM");
            BuiltinFunctionTests.AssertRows(native.Query("SELECT * FROM t ORDER BY id").Rows, db.Query("SELECT * FROM t ORDER BY id"));
            Assert.That(db.Main.Tree.IntegrityCheck(), Is.Empty);
        }
        finally { foreach (string suffix in new[] { "", "-wal", "-shm" }) File.Delete(file + suffix); }
    }
}
