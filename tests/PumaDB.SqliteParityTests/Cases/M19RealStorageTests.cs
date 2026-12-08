extern alias Native;

using NativeConnection = Native::Microsoft.Data.Sqlite.SqliteConnection;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.SqliteParity;
using PumaDB.Storage;
using PumaDB.Values;
using static PumaDB.SqliteParityTests.M19PlanAssertions;
using static PumaDB.SqliteParityTests.M19CteMaterializationPlanTests;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19RealStorageTests
{
    [Test]
    public void NegativeZeroAffinityPreservesBlobValuesAndReturningTriggerContracts(
        [Values("", " STRICT", " WITHOUT ROWID")] string layout)
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeConnection("Data Source=:memory:");
        native.Open();
        string setup = "CREATE TABLE t(id INTEGER PRIMARY KEY,r REAL,b " + (layout.Contains("STRICT") ? "ANY" : "BLOB") +
            ",g REAL AS(r*1) STORED)" + layout + ";" +
            "CREATE TABLE log(r BLOB,b BLOB,g BLOB);" +
            "CREATE TRIGGER bi BEFORE INSERT ON t BEGIN INSERT INTO log VALUES(new.r,new.b,new.g);END;" +
            "CREATE TRIGGER bu BEFORE UPDATE ON t BEGIN INSERT INTO log VALUES(new.r,new.b,new.g);END;" +
            "CREATE TRIGGER ai AFTER INSERT ON t BEGIN INSERT INTO log VALUES(new.r,new.b,new.g);END;" +
            "CREATE TRIGGER au AFTER UPDATE ON t BEGIN INSERT INTO log VALUES(new.r,new.b,new.g);END;";
        Execute(native, setup); db.Execute(setup);
        foreach (string sql in new[]
        {
            "SELECT CAST(-0.0 AS REAL),-0.0",
            "INSERT INTO t(id,r,b) VALUES(1,-0.0,-0.0) RETURNING r,b,g",
            "UPDATE t SET r=-0.0,b=-0.0 WHERE id=1 RETURNING r,b,g",
            "SELECT r,b,g FROM log ORDER BY rowid",
            "SELECT r,b,g FROM t"
        })
        {
            using var statement = db.Prepare(sql).Statement!;
            Compare.Rows(Query(native, sql), Read(statement), "ordered", sql);
        }
    }

    [Test]
    public void WideNumericAndMixedRecordsRetainNativeSerialTypes([Values(7, 8, 143)] int width)
    {
        string directory = Path.Combine(Path.GetTempPath(), "pumadb-m19-wide-real-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            string mp = Path.Combine(directory, "managed.db"), np = Path.Combine(directory, "native.db");
            using var db = Database.Open(mp);
            using var native = new NativeConnection("Data Source=" + np + ";Pooling=False"); native.Open();
            Execute(native, "PRAGMA journal_mode=WAL;PRAGMA synchronous=NORMAL");
            Both("CREATE TABLE t(" + string.Join(',', Enumerable.Range(0, width).Select(i => "r" + i + " REAL")) + ",b BLOB)");
            foreach (string pattern in new[] { "zero", "nulls", "mixed", "widths" })
            {
                string[] values = Enumerable.Range(0, width).Select(i => pattern switch
                {
                    "nulls" => i % 9 == 8 ? "128.0" : "NULL",
                    "widths" => i % 3 == 0 ? "140737488355327.0" : i % 3 == 1 ? "-32768.0" : "140737488355328.0",
                    _ => "0.0"
                }).Append(pattern == "mixed" ? "'" + new string('x', 85) + "'" : "0.0").ToArray();
                Both("INSERT INTO t VALUES(" + string.Join(',', values) + ")");
            }
            using (var statement = db.Prepare("SELECT * FROM t ORDER BY rowid").Statement!)
                Compare.Rows(Query(native, "SELECT * FROM t ORDER BY rowid"), Read(statement), "ordered");
            uint nr = checked((uint)(long)Query(native, "SELECT rootpage FROM sqlite_schema WHERE name='t'")[0][0].ToValue()!);
            uint mr = checked((uint)db.Query("SELECT rootpage FROM sqlite_schema WHERE name='t'")[0][0].Integer);
            Execute(native, "PRAGMA wal_checkpoint(TRUNCATE)");
            Assert.That(db.Checkpoint(CheckpointMode.Truncate).Code, Is.EqualTo(ResultCode.Ok));
            using var npager = PagePager.Open(np, new() { ReadOnly = true, Immutable = true, Create = false });
            using var mpager = PagePager.Open(mp, new() { ReadOnly = true, Immutable = true, Create = false });
            var expected = new BtreeDatabase(npager).ReadTable(nr).Select(r => Convert.ToHexString(r.Record)).ToArray();
            var actual = new BtreeDatabase(mpager).ReadTable(mr).Select(r => Convert.ToHexString(r.Record)).ToArray();
            Assert.That(actual, Is.EqualTo(expected));
            void Both(string sql) { Execute(native, sql); db.Execute(sql); }
        }
        finally { Directory.Delete(directory, true); }
    }

    [Test]
    public void RealAffinityCompactsPhysicalRecordsWithoutChangingSqlTypes(
        [Values("", " WITHOUT ROWID", " STRICT")] string layout,
        [Values(false, true)] bool indexesBefore,
        [Values(Durability.Normal, Durability.Full)] Durability durability)
    {
        string directory = Path.Combine(Path.GetTempPath(), "pumadb-m19-real-storage-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            string managedPath = Path.Combine(directory, "managed.db"), nativePath = Path.Combine(directory, "native.db");
            using var db = Database.Open(managedPath, new() { Storage = new() { Durability = durability } });
            using var native = new NativeConnection("Data Source=" + nativePath + ";Pooling=False"); native.Open();
            Execute(native, "PRAGMA journal_mode=WAL;PRAGMA synchronous=" + (durability == Durability.Full ? "FULL" : "NORMAL"));
            // BLOB affinity (STRICT ANY) must keep REAL serial 7, while
            // the REAL column can store compact integer serial types.
            Both("CREATE TABLE t(id INTEGER PRIMARY KEY,r REAL,b " + (layout.Contains("STRICT") ? "ANY" : "BLOB") +
                ",z TEXT,g REAL GENERATED ALWAYS AS(r*1) STORED)" + layout);
            if (indexesBefore) AddIndexes();
            string[] values = ["0.0", "-0.0", "1.0", "-1.0", "127.0", "128.0", "-129.0", "32767.0", "32768.0",
                "8388607.0", "8388608.0", "2147483647.0", "2147483648.0", "140737488355327.0", "140737488355328.0",
                "-140737488355328.0", "-140737488355329.0", "12345.678", "1e999", "-1e999", "NULL", "'7.0'"];
            for (int i = 0; i < values.Length; i++)
                Both($"INSERT INTO t(id,r,b,z) VALUES({i+1},{values[i]},{values[i]},'{new string('x', 80)}')");
            if (!indexesBefore) AddIndexes();
            CheckRows(); CheckRecords();
            // Prepared updates, generic updates, reindex and deletion must all
            // use the same storage representation, including old record lookup.
            Both("UPDATE t SET r=r+1 WHERE id=4;UPDATE t SET r=r+1 WHERE id BETWEEN 5 AND 8;REINDEX");
            CheckRows(); CheckRecords();
            Both("BEGIN;DELETE FROM t WHERE id BETWEEN 2 AND 6;ROLLBACK;DELETE FROM t WHERE id=9");
            CheckRows(); CheckRecords();
            using (var s = db.Prepare("UPDATE t SET r=8.0 WHERE id=1 RETURNING typeof(r),r,typeof(g),g").Statement!)
                Compare.Rows(Query(native, "UPDATE t SET r=8.0 WHERE id=1 RETURNING typeof(r),r,typeof(g),g"), Read(s), "ordered");
            CheckRows(); CheckRecords();

            void AddIndexes() => Both("CREATE INDEX ri ON t(r,id);CREATE INDEX expression_i ON t(r+0.0)");
            void Both(string sql) { Execute(native, sql); db.Execute(sql); }
            void CheckRows()
            {
                foreach (string sql in ReadQueries())
                {
                    using var statement = db.Prepare(sql).Statement!;
                    Compare.Rows(Query(native, sql), Read(statement), "ordered");
                }
            }
            void CheckRecords()
            {
                Execute(native, "PRAGMA wal_checkpoint(TRUNCATE)");
                Assert.That(db.Checkpoint(CheckpointMode.Truncate).Code, Is.EqualTo(ResultCode.Ok));
                const string roots = "SELECT name,rootpage FROM sqlite_schema WHERE rootpage>0 ORDER BY name";
                var expected = Query(native, roots);
                var actual = db.Query(roots);
                using var nativePager = PagePager.Open(nativePath, new() { ReadOnly = true, Immutable = true, Create = false });
                using var managedPager = PagePager.Open(managedPath, new() { ReadOnly = true, Immutable = true, Create = false });
                var nativeTree = new BtreeDatabase(nativePager); var managedTree = new BtreeDatabase(managedPager);
                foreach (var item in expected)
                {
                    string name = (string)item[0].ToValue()!;
                    uint nr = checked((uint)(long)item[1].ToValue()!);
                    uint mr = checked((uint)actual.Single(r => r[0].GetText() == name)[1].Integer);
                    bool table = name == "t" && !layout.Contains("WITHOUT");
                    byte[][] ReadRecords(BtreeDatabase tree, uint root) => (table
                        ? tree.ReadTable(root).Select(r => r.Record)
                        : tree.ReadIndex(root)).ToArray();
                    // OP_RealAffinity can turn MEM_IntReal back into MEM_Real
                    // during expression-index evaluation. Both serial forms are
                    // valid for REAL columns; other fields retain exact types.
                    Cell[][] TypedRecords(byte[][] records) => records.Select(record =>
                        RecordCodec.Decode(record).Select((value, ordinal) =>
                            CellValue(value.Type == StorageClass.Integer &&
                                (name == "t" && ordinal is 1 or 4 || name == "ri" && ordinal == 0)
                                ? SqlValue.FromReal(value.Integer) : value)).ToArray()).ToArray();
                    Compare.Rows(TypedRecords(ReadRecords(nativeTree, nr)),
                        TypedRecords(ReadRecords(managedTree, mr)), "ordered", "Stored fields: " + name);
                }

                string copy = Path.Combine(directory, "interop.db");
                File.Copy(managedPath, copy, overwrite: true);
                using var interop = new NativeConnection("Data Source=" + copy + ";Mode=ReadOnly;Pooling=False");
                interop.Open();
                foreach (string sql in ReadQueries())
                    Compare.Rows(Query(native, sql), Query(interop, sql), "ordered", "Native reads PumaDB file: " + sql);
            }
            string[] ReadQueries() => ["SELECT id,typeof(r),r,typeof(b),b,typeof(g),g FROM t ORDER BY id",
                "SELECT r,typeof(r),id FROM t INDEXED BY ri ORDER BY r,id",
                "SELECT r+0.0,id FROM t INDEXED BY expression_i ORDER BY r+0.0,id", "PRAGMA integrity_check"];
        }
        finally { Directory.Delete(directory, true); }
    }
}
