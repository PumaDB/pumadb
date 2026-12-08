extern alias Native;

using System.Buffers.Binary;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Platform;
using PumaDB.SqliteParity;
using PumaDB.Storage;
using static PumaDB.SqliteParityTests.M19PlanAssertions;
using static PumaDB.SqliteParityTests.M19CteMaterializationPlanTests;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19RandomRowidTests
{
    [TestCase(Durability.Normal), TestCase(Durability.Full)]
    public void OverflowRowidsUseTheVfsAndRespectNativeRangeRetryAndFailureRules(Durability mode)
    {
        Oracle.Load();
        string folder = Path.Combine(Path.GetTempPath(), "pumadb-m19-random-rowid-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            var vfs = new RandomVfs(PlatformVfs.Default);
            using var db = Database.Open(Path.Combine(folder, "managed.db"), new() { Vfs = vfs, Storage = new() { Durability = mode } });
            using var native = new Native::Microsoft.Data.Sqlite.SqliteConnection("Data Source=" + Path.Combine(folder, "native.db") + ";Pooling=False");
            native.Open(); Execute(native, "PRAGMA journal_mode=WAL;PRAGMA synchronous=" + (mode == Durability.Full ? "FULL" : "NORMAL"));
            Both("CREATE TABLE t7(x INTEGER PRIMARY KEY,y);CREATE TABLE t7temp(a INTEGER PRIMARY KEY);INSERT INTO t7 VALUES(9223372036854775807,'a')");
            // A write initializes WAL salts before the controlled rowid stream.
            // No storage operation is replaced by this entropy-only wrapper.
            Both("BEGIN;INSERT INTO t7temp VALUES(1)");
            vfs.Sequence = [0, ulong.MaxValue]; vfs.Calls = 0;
            db.Execute("INSERT INTO t7 VALUES(NULL,'zero');INSERT INTO t7 VALUES(NULL,'high')");
            Assert.That(vfs.Calls, Is.EqualTo(2));
            Assert.That(db.Query("SELECT x FROM t7 WHERE y='zero'")[0][0].ToInteger(), Is.EqualTo(1));
            Assert.That(db.Query("SELECT x FROM t7 WHERE y='high'")[0][0].ToInteger(), Is.EqualTo(1L << 62));
            Execute(native, "INSERT INTO t7 VALUES(1,'zero'),(4611686018427387904,'high')");
            Both("COMMIT");
            Check("SELECT * FROM t7 ORDER BY x");
            vfs.Sequence = null;

            Both("BEGIN;DELETE FROM t7temp;INSERT INTO t7temp VALUES(1)");
            vfs.Sequence = Enumerable.Repeat(0UL, 99).Append(2UL).ToArray(); vfs.Calls = 0;
            db.Execute("INSERT INTO t7 VALUES(NULL,'last-attempt')");
            Assert.That(vfs.Calls, Is.EqualTo(100));
            Assert.That(db.Query("SELECT x FROM t7 WHERE y='last-attempt'")[0][0].ToInteger(), Is.EqualTo(3));
            Execute(native, "INSERT INTO t7 VALUES(3,'last-attempt')");
            Both("COMMIT"); vfs.Sequence = null;
            Check("SELECT * FROM t7 ORDER BY x");

            // Every candidate collides: SQLITE_FULL occurs after exactly 100
            // attempts, and the earlier committed rows stay intact.
            vfs.Sequence = Enumerable.Repeat(0UL, 100).ToArray(); vfs.Calls = 0;
            var failed = db.Prepare("INSERT INTO t7 VALUES(NULL,'must-not-exist')");
            using (var statement = failed.Statement)
            {
                Assert.That(failed.Code, Is.EqualTo(ResultCode.Ok));
                Assert.That(statement!.Step(), Is.EqualTo(ResultCode.Full));
                Assert.That(db.LastError?.Message, Is.EqualTo("database or disk is full"));
            }
            Assert.That(vfs.Calls, Is.EqualTo(100)); vfs.Sequence = null;
            Check("SELECT * FROM t7 ORDER BY x");
            Check("PRAGMA integrity_check");
            // Ordinary allocation and AUTOINCREMENT exhaustion never use the
            // random fallback. Native retains its own random-range control.
            Both("CREATE TABLE ordinary(x INTEGER PRIMARY KEY);CREATE TABLE auto(x INTEGER PRIMARY KEY AUTOINCREMENT);INSERT INTO auto VALUES(9223372036854775807)");
            int calls = vfs.TotalCalls;
            Both("INSERT INTO ordinary DEFAULT VALUES");
            Assert.That(vfs.TotalCalls, Is.EqualTo(calls));
            Assert.Throws<Native::Microsoft.Data.Sqlite.SqliteException>(() => Execute(native, "INSERT INTO auto DEFAULT VALUES"));
            Assert.That(Assert.Throws<EngineException>(() => db.Execute("INSERT INTO auto DEFAULT VALUES"))!.PrimaryCode, Is.EqualTo(ResultCode.Full));
            Assert.That(vfs.TotalCalls, Is.EqualTo(calls));
            Execute(native, "INSERT INTO t7 VALUES(NULL,'native-random')");
            long nativeId = (long)Query(native, "SELECT x FROM t7 WHERE y='native-random'")[0][0].ToValue();
            Assert.That(nativeId, Is.InRange(1L, 1L << 62));
            void Both(string sql) { Execute(native, sql); db.Execute(sql); }
            void Check(string sql) => Compare.Rows(Query(native, sql), db.Query(sql).Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered");
        }
        finally { Directory.Delete(folder, true); }
    }

    private sealed class RandomVfs(IVfs inner) : IVfs
    {
        internal ulong[]? Sequence;
        internal int Calls;
        internal int TotalCalls;
        public IVfsFile Open(string path, bool readOnly = false, bool create = true) => inner.Open(path, readOnly, create);
        public bool Exists(string path) => inner.Exists(path);
        public void Delete(string path) => inner.Delete(path);
        public void SyncDirectory(string path) => inner.SyncDirectory(path);
        public DateTimeOffset UtcNow => inner.UtcNow;
        public VfsCapabilities Capabilities => inner.Capabilities;
        public void FillRandom(Span<byte> destination)
        {
            TotalCalls++;
            if (Sequence is null) { inner.FillRandom(destination); return; }
            Assert.That(destination.Length, Is.EqualTo(8));
            Assert.That(Calls, Is.LessThan(Sequence.Length));
            BinaryPrimitives.WriteUInt64LittleEndian(destination, Sequence[Calls++]);
        }
    }
}
