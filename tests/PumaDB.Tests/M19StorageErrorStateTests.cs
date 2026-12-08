using System.Buffers.Binary;
using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Storage;
using PumaDB.Tests.Native;

namespace PumaDB.Tests;

[TestFixture]
public sealed class M19StorageErrorStateTests
{
    [TestCase(ResultCode.NoMemory), TestCase(ResultCode.IoError)]
    public void FailedStepPreservesItsDiagnosticAfterVirtualTableRollback(ResultCode code)
    {
        using var db = Database.Open(":memory:");
        var module = new RollbackQueryModule(code);
        db.RegisterModule("rollback_query", module);
        db.Execute("CREATE VIRTUAL TABLE t USING rollback_query");
        using var statement = db.Prepare("INSERT INTO t VALUES(1)").Statement!;
        Assert.That(statement.Step(), Is.EqualTo(code));
        Assert.That(module.Table!.Rollbacks, Is.EqualTo(1));
        Assert.That(db.LastError?.Code, Is.EqualTo(code));
        Assert.That(db.LastError?.Message, Is.EqualTo("original injected failure"));
        Assert.That(db.AutoCommit, Is.True);
        Assert.That(statement.Reset(), Is.EqualTo(code));
        Assert.That(db.LastError?.Message, Is.EqualTo("original injected failure"));
        Assert.That(db.Query("SELECT 42")[0][0].Integer, Is.EqualTo(42));
    }

    private sealed class RollbackQueryModule(ResultCode code) : VirtualTableModule
    {
        internal RollbackQueryTable? Table;
        public override VirtualTable Connect(VirtualTableContext context, IReadOnlyList<string> arguments)
            => Table = new(context.Database, code);
    }

    private sealed class RollbackQueryTable(Database database, ResultCode code) : VirtualTable
    {
        internal int Rollbacks;
        public override string Declaration => "CREATE TABLE x(value)";
        public override bool ReadOnly => false;
        public override void BestIndex(VirtualIndexInfo info) { }
        public override VirtualTableCursor Open() => throw new NotSupportedException();
        public override long Update(VirtualTableUpdate update) => throw new EngineException(code, "original injected failure");
        public override void Rollback()
        {
            Rollbacks++;
            // Built-in modules perform nested SQL while releasing shadow
            // statements. That cleanup must not replace the outer error.
            database.Query("SELECT 1");
        }
    }

    [TestCase(Durability.Normal), TestCase(Durability.Full)]
    public void OverflowAppendsRetainNativePackingAtThePageLimit(Durability mode)
    {
        string folder = StorageTests.NewDirectory();
        string path = Path.Combine(folder, "managed.db");
        try
        {
            using var native = new NativeDatabase(Path.Combine(folder, "native.db"));
            native.Execute($"PRAGMA page_size=1024; PRAGMA journal_mode=WAL; PRAGMA synchronous={(int)mode}; PRAGMA max_page_count=40; CREATE TABLE filler(fill); BEGIN");
            using (var db = Database.Open(path, new() { Storage = new() { PageSize = 1024, Durability = mode } }))
            {
                db.Execute("PRAGMA max_page_count=40; CREATE TABLE filler(fill); BEGIN");
                for (int i = 0; i < 34; i++)
                {
                    native.Execute("INSERT INTO filler VALUES(randomblob(1024))");
                    Assert.That(db.TryExecute("INSERT INTO filler VALUES(randomblob(1024))"), Is.EqualTo(ResultCode.Ok), $"row {i + 1}");
                }
                native.Execute("COMMIT"); db.Execute("COMMIT");
                Assert.That(db.Query("PRAGMA page_count")[0][0].Integer, Is.EqualTo(native.Query("PRAGMA page_count").Rows[0][0].Integer));
                native.Execute("BEGIN"); db.Execute("BEGIN");
                var failure = native.Query("INSERT INTO filler VALUES(randomblob(1024))");
                Assert.That(failure.ExtendedCode, Is.EqualTo((int)ResultCode.Full));
                Assert.That(db.TryExecute("INSERT INTO filler VALUES(randomblob(1024))"), Is.EqualTo(ResultCode.Full));
                Assert.That(db.AutoCommit, Is.EqualTo(failure.AutoCommit).And.True);
                db.Execute("PRAGMA max_page_count=41");
                Assert.That(db.TryExecute("INSERT INTO filler VALUES(randomblob(2048))"), Is.EqualTo(ResultCode.Full));
                db.Execute("PRAGMA max_page_count=42; INSERT INTO filler VALUES(randomblob(2048))");
                Assert.That(db.Query("SELECT count(*),sum(length(fill)) FROM filler")[0].Select(x => x.Integer),
                    Is.EqualTo(new long[] { 35, 34 * 1024 + 2048 }));
                Assert.That(db.Query("PRAGMA integrity_check")[0][0].GetText(), Is.EqualTo("ok"));
            }
            using var reopened = new NativeDatabase(path);
            Assert.That(reopened.Query("PRAGMA integrity_check").Rows[0][0].Text, Is.EqualTo("ok"));
            Assert.That(reopened.Query("SELECT count(*) FROM filler").Rows[0][0].Integer, Is.EqualTo(35));
        }
        finally { Directory.Delete(folder, recursive: true); }
    }

    [TestCase(false), TestCase(true)]
    public void DiskFullRollsBackOneStatementOnlyWhenItNeedsStatementUndo(bool multipleRows)
    {
        string sql = multipleRows ? "INSERT INTO t VALUES(zeroblob(10000)),(zeroblob(10000))"
            : "INSERT INTO t VALUES(zeroblob(10000))";
        using var native = new NativeDatabase();
        native.Execute("PRAGMA page_size=1024; CREATE TABLE t(v); PRAGMA max_page_count=3; BEGIN; INSERT INTO t VALUES(123)");
        var expected = native.Query(sql);
        Assert.That(expected.ExtendedCode, Is.EqualTo((int)ResultCode.Full));
        Assert.That(expected.AutoCommit, Is.EqualTo(!multipleRows));
        using var db = Database.Open(":memory:", new() { Storage = new() { PageSize = 1024 } });
        db.Execute("CREATE TABLE t(v); PRAGMA max_page_count=3; BEGIN; INSERT INTO t VALUES(123)");
        Assert.That(db.TryExecute(sql), Is.EqualTo(ResultCode.Full));
        Assert.That(db.AutoCommit, Is.EqualTo(expected.AutoCommit));
        Assert.That(db.Query("SELECT count(*) FROM t")[0][0].Integer, Is.EqualTo(native.Query("SELECT count(*) FROM t").Rows[0][0].Integer));
        Assert.That(db.Query("PRAGMA integrity_check")[0][0].GetText(), Is.EqualTo("ok"));
    }

    [TestCase(false), TestCase(true)]
    public void FailedStatementRestoresItsErrorAfterAnotherStatementClearsIt(bool finalize)
    {
        using var db = Database.Open(":memory:");
        db.Execute("CREATE TABLE t(x UNIQUE); INSERT INTO t VALUES(1)");
        using var statement = db.Prepare("INSERT INTO t VALUES(1)").Statement!;
        Assert.That(statement.Step(), Is.EqualTo(ResultCode.ConstraintUnique));
        var error = db.LastError;
        Assert.That(error?.Message, Is.EqualTo("UNIQUE constraint failed: t.x"));
        using (var other = db.Prepare("SELECT 1").Statement!)
            Assert.That(other.Step(), Is.EqualTo(ResultCode.Row));
        Assert.That(db.LastError, Is.Null);
        Assert.That(finalize ? statement.FinalizeStatement() : statement.Reset(), Is.EqualTo(ResultCode.ConstraintUnique));
        Assert.That(db.LastError, Is.EqualTo(error));
        if (!finalize)
        {
            db.Execute("DELETE FROM t");
            Assert.That(statement.Step(), Is.EqualTo(ResultCode.Done));
            Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
            Assert.That(db.LastError, Is.Null, "The previous failure must not leak into a later successful execution.");
        }
    }

    [TestCase(Durability.Normal), TestCase(Durability.Full)]
    public void FreeingAnotherPageRejectsAnOversizedExistingFreelistTrunk(Durability mode)
    {
        string folder = StorageTests.NewDirectory();
        string path = Path.Combine(folder, "db");
        try
        {
            using (var native = new NativeDatabase(path)) native.Execute("""
                PRAGMA page_size=1024; PRAGMA journal_mode=WAL;
                CREATE TABLE t1(x); INSERT INTO t1 VALUES(zeroblob(2000));
                CREATE TABLE t2(y); INSERT INTO t2 VALUES(1); DROP TABLE t1;
                """);
            byte[] bytes = File.ReadAllBytes(path);
            uint trunk = BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(32));
            int offset = checked(((int)trunk - 1) * 1024 + 4);
            Assert.That(BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(offset)), Is.EqualTo(1));
            // corrupt4's negative leaf count is an impossible unsigned count.
            BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(offset), -100000000);
            File.WriteAllBytes(path, bytes);
            using (var native = new NativeDatabase(path))
                Assert.That(native.Query("DROP TABLE t2").ExtendedCode, Is.EqualTo((int)ResultCode.Corrupt));
            using var db = Database.Open(path, new() { Storage = new() { Durability = mode } });
            Assert.That(db.TryExecute("DROP TABLE t2"), Is.EqualTo(ResultCode.Corrupt));
            Assert.That(db.Query("SELECT y FROM t2")[0][0].Integer, Is.EqualTo(1));
        }
        finally { Directory.Delete(folder, recursive: true); }
    }
}
