using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Platform;
using PumaDB.Tests.Native;
using PumaDB.Values;

namespace PumaDB.Tests;

[TestFixture]
public sealed class PreparedWriteTests
{
    [TestCase(false, false), TestCase(false, true), TestCase(true, false), TestCase(true, true)]
    public void BoundValidationPreservesStrictAnyNullReplacementAndConflictCodes(bool ignore, bool prepared)
    {
        using var db = Database.Open(":memory:", new() { Progress = prepared ? null : static () => false });
        using var native = new NativeDatabase();
        const string setup = "CREATE TABLE t(id INTEGER PRIMARY KEY,a ANY NOT NULL ON CONFLICT REPLACE DEFAULT 3," +
            "b INT NOT NULL,p BLOB,g REAL AS(a+b) STORED,CONSTRAINT positive CHECK(b>0)) STRICT; BEGIN; SAVEPOINT s";
        db.Execute(setup); native.Execute(setup);
        string sql = "INSERT " + (ignore ? "OR IGNORE " : "") + "INTO t(id,a,b,p) VALUES(?1,?2,?3,?4)";
        using var statement = db.Prepare(sql).Statement!;
        (SqlValue Managed, NativeValue Native)[] values =
        [ (SqlValue.Null, new(5)), (SqlValue.FromText("4"), NativeValue.From("4")),
          (SqlValue.FromBlob(new byte[] { 49 }), NativeValue.From(new byte[] { 49 })),
          (SqlValue.FromReal(1.25), NativeValue.From(1.25)), (SqlValue.FromInteger(2), NativeValue.From(2L)) ];
        for (int i = 0; i < 20; i++)
        {
            var a = values[i % values.Length];
            var b = i % 4 == 0 ? values[0] : i % 4 == 1 ? values[3] : i % 4 == 2 ? values[1] : values[4];
            NativeResult expected = native.Query(sql, NativeValue.From(i + 1L), a.Native, b.Native, NativeValue.From(new byte[] { 1, 2 }));
            statement.Bind(1, i + 1); statement.BindValue(2, a.Managed); statement.BindValue(3, b.Managed); statement.BindBlob(4, new byte[] { 1, 2 });
            Assert.That((int)statement.Step(), Is.EqualTo(expected.ExtendedCode == 0 ? (int)ResultCode.Done : expected.ExtendedCode), $"row {i}");
            Assert.That(db.Changes, Is.EqualTo(expected.Changes)); statement.Reset();
            SqlEngineTests.AssertRows(native.Query("SELECT * FROM t ORDER BY id").Rows, db.Query("SELECT * FROM t ORDER BY id"));
        }
        db.Execute("ROLLBACK TO s; RELEASE s; COMMIT");
        Assert.That(db.Query("SELECT * FROM t"), Is.Empty);
    }

    [Test]
    public void SparseSchemaExpressionsObserveCurrentInputsAndReplacementDependencies()
    {
        using var db = Database.Open(":memory:"); using var native = new NativeDatabase();
        string padding = string.Join(',', Enumerable.Range(0, 64).Select(i => $"p{i} BLOB DEFAULT x'0102'"));
        string setup = "CREATE TABLE t(id INTEGER PRIMARY KEY,a INT NOT NULL ON CONFLICT REPLACE DEFAULT 7," +
            padding + ",b INT DEFAULT 3,g INT AS(a+b) STORED,h INT AS(g*2),CHECK(h>0)); BEGIN";
        db.Execute(setup); native.Execute(setup);
        const string sql = "INSERT INTO t(id,a,b) VALUES(?1,?2,?3)";
        using var first = db.Prepare(sql).Statement!;
        using var second = db.Prepare(sql).Statement!;
        for (int i = 0; i < 16; i++)
        {
            Statement statement = (i & 1) == 0 ? first : second;
            long a = i % 4 == 1 ? -50 : i + 1, b = i + 3;
            bool replace = i % 4 == 0;
            NativeResult expected = native.Query(sql, NativeValue.From(i + 1L), replace ? new(5) : NativeValue.From(a), NativeValue.From(b));
            statement.Bind(1, i + 1); if (replace) statement.BindNull(2); else statement.Bind(2, a); statement.Bind(3, b);
            Assert.That((int)statement.Step(), Is.EqualTo(expected.ExtendedCode == 0 ? (int)ResultCode.Done : expected.ExtendedCode));
            Assert.That(db.Changes, Is.EqualTo(expected.Changes)); statement.Reset();
            SqlEngineTests.AssertRows(native.Query("SELECT * FROM t ORDER BY id").Rows, db.Query("SELECT * FROM t ORDER BY id"));
        }
        db.Execute("COMMIT");
        Assert.That(db.Query("PRAGMA integrity_check")[0][0].GetText(), Is.EqualTo("ok"));
    }

    [Test]
    public void PreparedAffinityRegistersPreserveNativeStorageClassesAcrossResets()
    {
        using var db = Database.Open(":memory:"); using var native = new NativeDatabase();
        const string setup = "CREATE TABLE t(id INTEGER PRIMARY KEY,i INTEGER,n NUMERIC,r REAL,t TEXT,b BLOB); BEGIN";
        db.Execute(setup); native.Execute(setup);
        const string sql = "INSERT INTO t VALUES(?1,?2,?2,?2,?2,?2)";
        using var statement = db.Prepare(sql).Statement!;
        (SqlValue Managed, NativeValue Native)[] values =
        [ (SqlValue.Null, new(5)), (SqlValue.FromInteger(7), NativeValue.From(7L)),
          (SqlValue.FromInteger(long.MaxValue), NativeValue.From(long.MaxValue)),
          (SqlValue.FromReal(7), NativeValue.From(7d)), (SqlValue.FromReal(7.5), NativeValue.From(7.5)),
          (SqlValue.FromText("7.0"), NativeValue.From("7.0")), (SqlValue.FromText("猫"), NativeValue.From("猫")),
          (SqlValue.FromBlob(new byte[] { 55 }), NativeValue.From(new byte[] { 55 })) ];
        for (int i = 0; i < values.Length; i++)
        {
            NativeResult expected = native.Query(sql, NativeValue.From(i + 1L), values[i].Native);
            statement.Bind(1, i + 1); statement.BindValue(2, values[i].Managed);
            Assert.That((int)statement.Step(), Is.EqualTo(expected.ExtendedCode == 0 ? (int)ResultCode.Done : expected.ExtendedCode));
            statement.Reset();
        }
        SqlEngineTests.AssertRows(native.Query("SELECT * FROM t ORDER BY id").Rows, db.Query("SELECT * FROM t ORDER BY id"));
    }

    [Test]
    public void SimpleSchemaExpressionsReadCurrentOperandsWithoutChangingOtherInputs()
    {
        using var db = Database.Open(":memory:"); using var native = new NativeDatabase();
        const string setup = "CREATE TABLE t(id INTEGER PRIMARY KEY,a BLOB,b NUMERIC,c TEXT COLLATE NOCASE," +
            "plus AS(a+b) STORED,minus AS(a-b) STORED,times AS(a*b) STORED,quotient AS(a/b) STORED," +
            "remainder AS(a%b) STORED,equal AS(b='9') STORED,less AS('10'<b) STORED," +
            "text_equal AS(c='ALPHA') STORED,copy AS(a) STORED,collated AS(c COLLATE BINARY) STORED," +
            "nested AS((a+b)*2) STORED,key_value AS(id+1) STORED); BEGIN";
        db.Execute(setup); native.Execute(setup);
        const string sql = "INSERT INTO t(id,a,b,c) VALUES(?1,?2,?3,?4)";
        using var statement = db.Prepare(sql).Statement!;
        (SqlValue Managed, NativeValue Native)[] values =
        [
            (SqlValue.Null, new(5)), (SqlValue.FromInteger(long.MaxValue), NativeValue.From(long.MaxValue)),
            (SqlValue.FromInteger(long.MinValue), NativeValue.From(long.MinValue)), (SqlValue.FromInteger(0), NativeValue.From(0L)),
            (SqlValue.FromReal(3.5), NativeValue.From(3.5)), (SqlValue.FromText("09"), NativeValue.From("09")),
            (SqlValue.FromText("word"), NativeValue.From("word")),
            (SqlValue.FromBlob("3"u8), NativeValue.From("3"u8.ToArray()))
        ];
        long id = 0;
        foreach (var left in values) foreach (var right in values)
        {
            id++; string text = id % 2 == 0 ? "alpha" : "ALPHA ";
            NativeResult expected = native.Query(sql, NativeValue.From(id), left.Native, right.Native, NativeValue.From(text));
            statement.Bind(1, id); statement.BindValue(2, left.Managed); statement.BindValue(3, right.Managed); statement.BindText(4, text);
            Assert.That((int)statement.Step(), Is.EqualTo(expected.ExtendedCode == 0 ? (int)ResultCode.Done : expected.ExtendedCode));
            statement.Reset();
        }
        SqlEngineTests.AssertRows(native.Query("SELECT * FROM t ORDER BY id").Rows, db.Query("SELECT * FROM t ORDER BY id"));
    }

    [TestCase(1), TestCase(2)]
    public void PreparedUpdateConsumesBorrowedRecordBeforeHeaderOrIndexEviction(int cachePages)
    {
        using var db = Database.Open(":memory:", new() { Storage = new() { CachePages = cachePages } });
        using var native = new NativeDatabase();
        const string setup = "CREATE TABLE t(id INTEGER PRIMARY KEY,v TEXT COLLATE NOCASE,n INT); " +
            "CREATE UNIQUE INDEX ix ON t(v); CREATE INDEX ix_n ON t(n); " +
            "INSERT INTO t VALUES(1,'one',11),(2,'two',22); BEGIN";
        db.Execute(setup); native.Execute(setup);
        const string sql = "UPDATE t SET v=?2 WHERE id=?1";
        using var statement = db.Prepare(sql).Statement!;
        foreach (string value in new[] { "one", "ONE", "new", "new" })
        {
            NativeResult expected = native.Query(sql, NativeValue.From(1L), NativeValue.From(value));
            statement.Bind(1, 1); statement.BindText(2, value);
            Assert.That((int)statement.Step(), Is.EqualTo(expected.ExtendedCode == 0 ? (int)ResultCode.Done : expected.ExtendedCode), db.LastError?.ToString());
            Assert.That(db.Changes, Is.EqualTo(expected.Changes)); statement.Reset();
            SqlEngineTests.AssertRows(native.Query("SELECT * FROM t ORDER BY id").Rows, db.Query("SELECT * FROM t ORDER BY id"));
        }
        db.Execute("COMMIT");
        Assert.That(db.Query("PRAGMA integrity_check")[0][0].GetText(), Is.EqualTo("ok"));
    }

    [Test]
    public void GrowingIntegerRecordsRedistributeLeavesWithoutRepeatedNearlyEmptySplits()
    {
        using var db = Database.Open(":memory:", new() { Storage = new() { CachePages = 128 } });
        db.Execute("CREATE TABLE t(id INTEGER PRIMARY KEY,value INTEGER NOT NULL); CREATE INDEX ix ON t(value); BEGIN IMMEDIATE");
        using (var insert = db.Prepare("INSERT INTO t VALUES(?1,?2)").Statement!)
            for (int i = 1; i <= 8192; i++)
            { insert.Bind(1, i); insert.Bind(2, i * 3); Assert.That(insert.Step(), Is.EqualTo(ResultCode.Done)); insert.Reset(); }
        int before = db.Serialize().Length;
        using (var update = db.Prepare("UPDATE t SET value=?2 WHERE id=?1").Statement!)
            for (int i = 1; i <= 8192; i++)
            { update.Bind(1, i); update.Bind(2, i * 3 + 32768); Assert.That(update.Step(), Is.EqualTo(ResultCode.Done)); update.Reset(); }
        Assert.That(db.Serialize().Length, Is.LessThanOrEqualTo(before * 2), "A one-byte growth must not produce a split for every following row.");
        Assert.That(db.Query("SELECT value FROM t ORDER BY id").Select(r => r[0].Integer), Is.EqualTo(Enumerable.Range(1, 8192).Select(i => i * 3L + 32768)));
        Assert.That(db.Query("PRAGMA integrity_check")[0][0].GetText(), Is.EqualTo("ok"));
    }

    [Test]
    public void PreparedConstraintsKeepGeneratedDependenciesDefaultReplacementAndFailures()
    {
        using var db = Database.Open(":memory:"); using var native = new NativeDatabase();
        const string setup = "CREATE TABLE t(id INTEGER PRIMARY KEY,value INTEGER NOT NULL ON CONFLICT REPLACE DEFAULT 7 CHECK(value>0),stamp INTEGER DEFAULT 3,total INTEGER AS(value+stamp) STORED,doubled INTEGER AS(total*2)) STRICT; CREATE UNIQUE INDEX ix ON t(total); BEGIN; SAVEPOINT s;";
        db.Execute(setup); native.Execute(setup);
        const string sql = "INSERT INTO t(id,value) VALUES(?1,?2)";
        using var statement = db.Prepare(sql).Statement!;
        (SqlValue Managed, NativeValue Native)[] values =
        [ (SqlValue.Null, new(5)), (SqlValue.FromText("8"), NativeValue.From("8")),
          (SqlValue.FromInteger(-1), NativeValue.From(-1L)), (SqlValue.FromReal(3.5), NativeValue.From(3.5)),
          (SqlValue.FromInteger(7), NativeValue.From(7L)), (SqlValue.FromInteger(10), NativeValue.From(10L)) ];
        for (int i = 0; i < values.Length; i++)
        {
            var expected = native.Query(sql, NativeValue.From(i + 1L), values[i].Native);
            statement.Bind(1, i + 1); statement.BindValue(2, values[i].Managed);
            Assert.That((int)statement.Step(), Is.EqualTo(expected.ExtendedCode == 0 ? (int)ResultCode.Done : expected.ExtendedCode));
            Assert.That(db.Changes, Is.EqualTo(expected.Changes)); Assert.That(db.LastInsertRowId, Is.EqualTo(expected.LastInsertRowId));
            Assert.That(db.AutoCommit, Is.EqualTo(expected.AutoCommit)); statement.Reset();
            SqlEngineTests.AssertRows(native.Query("SELECT * FROM t ORDER BY id").Rows, db.Query("SELECT * FROM t ORDER BY id"));
        }
        db.Execute("ROLLBACK TO s; RELEASE s; COMMIT"); Assert.That(db.Query("SELECT * FROM t"), Is.Empty);
    }

    [Test]
    public void PreparedIndexedUpdateFailuresLeaveEarlierRowsAndIndexesIntact()
    {
        using var db = Database.Open(":memory:"); using var native = new NativeDatabase();
        const string setup = "CREATE TABLE t(id INTEGER PRIMARY KEY,value INTEGER NOT NULL); CREATE UNIQUE INDEX ix ON t(value DESC); INSERT INTO t VALUES(1,11),(2,22); BEGIN; SAVEPOINT s;";
        db.Execute(setup); native.Execute(setup);
        const string sql = "UPDATE t SET id=?2,value=?3 WHERE id=?1";
        using var statement = db.Prepare(sql).Statement!;
        foreach (var args in new[] { new long[] { 1, 2, 33 }, new long[] { 1, 3, 22 }, new long[] { 1, 3, 44 }, new long[] { 3, 3, 44 }, new long[] { 2, 4, 55 } })
        {
            var expected = native.Query(sql, args.Select(NativeValue.From).ToArray());
            for (int i = 0; i < args.Length; i++) statement.Bind(i + 1, args[i]);
            Assert.That((int)statement.Step(), Is.EqualTo(expected.ExtendedCode == 0 ? (int)ResultCode.Done : expected.ExtendedCode));
            Assert.That(db.Changes, Is.EqualTo(expected.Changes)); Assert.That(db.LastInsertRowId, Is.EqualTo(expected.LastInsertRowId));
            Assert.That(db.AutoCommit, Is.False); statement.Reset();
            SqlEngineTests.AssertRows(native.Query("SELECT * FROM t INDEXED BY ix ORDER BY value DESC").Rows, db.Query("SELECT * FROM t ORDER BY value DESC"));
        }
        db.Execute("ROLLBACK TO s; RELEASE s; COMMIT");
        Assert.That(db.Query("SELECT value FROM t ORDER BY id").Select(r => r[0].Integer), Is.EqualTo(new long[] { 11, 22 }));
        Assert.That(db.Query("PRAGMA integrity_check")[0][0].GetText(), Is.EqualTo("ok"));
    }

    [TestCase(0, 0), TestCase(1, 0), TestCase(0, 1), TestCase(1, 1)]
    [TestCase(0, 2), TestCase(1, 2), TestCase(2, 2)]
    public void PreparedIndexedUpdateStorageFailureRollsBackTheWholeTransaction(int skip, int extent)
    {
        var fs = new MemoryVfs();
        using var db = Database.Open("/indexed-update-failure", new() { Vfs = fs, Storage = new() { UndoMemoryBytes = 0 } });
        db.Execute("CREATE TABLE t(id INTEGER PRIMARY KEY,value INTEGER); CREATE INDEX ix ON t(value); INSERT INTO t VALUES(1,11); BEGIN IMMEDIATE; INSERT INTO t VALUES(2,22)");
        using var statement = db.Prepare("UPDATE t SET value=?2 WHERE id=?1").Statement!;
        // Equal and growing local replacements publish one index page plus the
        // table page. An overflow index still exercises delete/insert fallback.
        statement.Bind(1, 1);
        if (extent == 2) statement.BindBlob(2, new byte[3000]);
        else statement.Bind(2, extent == 0 ? 77 : 1000000);
        fs.EnqueueFault(new(VfsOperationKind.Write, Skip: skip));
        Assert.That((int)statement.Step() & 255, Is.EqualTo((int)ResultCode.IoError)); fs.ClearFaults();
        Assert.That(db.AutoCommit, Is.True); Assert.That(db.Changes, Is.Zero);
        Assert.That(db.Query("SELECT value FROM t").Single()[0].Integer, Is.EqualTo(11));
        statement.Reset(); statement.Bind(1, 1); statement.Bind(2, 88);
        Assert.That(statement.Step(), Is.EqualTo(ResultCode.Done));
        Assert.That(db.Query("SELECT value FROM t").Single()[0].Integer, Is.EqualTo(88));
        Assert.That(db.Query("PRAGMA integrity_check")[0][0].GetText(), Is.EqualTo("ok"));
    }

    [TestCase(0, false), TestCase(1, false), TestCase(0, true), TestCase(1, true)]
    public void CombinedRowidAndIndexReplacementFailureRestoresBothTrees(int skip, bool grow)
    {
        var fs = new MemoryVfs();
        using var db = Database.Open("/combined-update-failure", new() { Vfs = fs, Storage = new() { UndoMemoryBytes = 0 } });
        db.Execute("CREATE TABLE t(id INTEGER PRIMARY KEY,value INTEGER); CREATE INDEX ix ON t(value); " +
            "INSERT INTO t VALUES(1000,11); BEGIN IMMEDIATE; INSERT INTO t VALUES(2000,22)");
        using var statement = db.Prepare("UPDATE t SET id=?2,value=?3 WHERE id=?1").Statement!;
        long rowid = grow ? long.MaxValue : 3000, value = grow ? 1000000 : 77;
        statement.Bind(1, 1000); statement.Bind(2, rowid); statement.Bind(3, value);
        fs.EnqueueFault(new(VfsOperationKind.Write, Skip: skip));
        try { Assert.That((int)statement.Step() & 255, Is.EqualTo((int)ResultCode.IoError)); }
        finally { fs.ClearFaults(); }
        Assert.That(db.AutoCommit, Is.True); Assert.That(db.Changes, Is.Zero);
        Assert.That(db.Query("SELECT id,value FROM t").Single().Select(value => value.Integer), Is.EqualTo(new long[] { 1000, 11 }));
        statement.Reset();
        Assert.That(statement.Step(), Is.EqualTo(ResultCode.Done));
        Assert.That(db.Query("SELECT id,value FROM t").Single().Select(value => value.Integer), Is.EqualTo(new long[] { rowid, value }));
        Assert.That(db.Query("PRAGMA integrity_check")[0][0].GetText(), Is.EqualTo("ok"));
    }

    [TestCase(false), TestCase(true)]
    public void SingleRowForeignKeyFailurePreservesNativeLastRowidAndTransactionState(bool transaction)
    {
        using var db = Database.Open(":memory:"); using var native = new NativeDatabase();
        const string setup = "PRAGMA foreign_keys=ON; CREATE TABLE p(id INTEGER PRIMARY KEY); CREATE TABLE t(id INTEGER PRIMARY KEY,value REFERENCES p); INSERT INTO p VALUES(3); INSERT INTO t VALUES(1,3);";
        db.Execute(setup); native.Execute(setup);
        if (transaction) { db.Execute("BEGIN"); native.Execute("BEGIN"); }
        const string sql = "INSERT INTO t VALUES(?1,?2)";
        using var statement = db.Prepare(sql).Statement!;
        statement.Bind(1, 99); statement.Bind(2, 9);
        var expected = native.Query(sql, NativeValue.From(99L), NativeValue.From(9L));
        Assert.That((int)statement.Step(), Is.EqualTo(expected.ExtendedCode));
        Assert.That(db.AutoCommit, Is.EqualTo(expected.AutoCommit)); Assert.That(db.LastInsertRowId, Is.EqualTo(expected.LastInsertRowId));
        Assert.That(db.Changes, Is.EqualTo(expected.Changes)); statement.Reset();
        statement.Bind(1, 2); statement.Bind(2, 3); Assert.That(statement.Step(), Is.EqualTo(ResultCode.Done)); statement.Reset();
        if (transaction) db.Execute("COMMIT");
        Assert.That(db.Query("SELECT count(*) FROM t").Single()[0].Integer, Is.EqualTo(2));
    }

    [Test]
    public void SingleWriteConstraintAndLengthErrorsPreserveEarlierTransactionRows()
    {
        using var db = Database.Open(":memory:"); using var native = new NativeDatabase();
        const string setup = "CREATE TABLE t(id INTEGER PRIMARY KEY,value BLOB NOT NULL); BEGIN; INSERT INTO t VALUES(1,x'01'); SAVEPOINT s;";
        db.Execute(setup); native.Execute(setup);
        const string sql = "INSERT INTO t VALUES(?1,?2)";
        using var statement = db.Prepare(sql).Statement!;
        statement.Bind(1, 1); statement.BindBlob(2, new byte[] { 9 });
        var expected = native.Query(sql, NativeValue.From(1L), NativeValue.From(new byte[] { 9 }));
        Assert.That((int)statement.Step(), Is.EqualTo(expected.ExtendedCode)); statement.Reset();
        Assert.That(db.AutoCommit, Is.False);
        db.Limits.Set(LimitCategory.Length, 30);
        statement.Bind(1, 2);
        Assert.That(statement.BindBlob(2,new byte[64]),Is.EqualTo(ResultCode.TooBig));
        // The value fits at bind time; its SQLite record header pushes the
        // complete stored row over the limit during execution.
        Assert.That(statement.BindBlob(2,new byte[28]),Is.EqualTo(ResultCode.Ok));
        Assert.That(statement.Step(), Is.EqualTo(ResultCode.TooBig)); statement.Reset();
        Assert.That(db.AutoCommit, Is.False);
        Assert.That(db.Query("SELECT id FROM t").Single()[0].Integer, Is.EqualTo(1));
        db.Limits.Set(LimitCategory.Length, 1_000_000_000);
        statement.Bind(1, 2); statement.BindBlob(2, new byte[] { 2 });
        Assert.That(statement.Step(), Is.EqualTo(ResultCode.Done)); statement.Reset();
        db.Execute("ROLLBACK TO s; RELEASE s; COMMIT");
        Assert.That(db.Query("SELECT id FROM t").Single()[0].Integer, Is.EqualTo(1));
    }

    [Test]
    public void SingleWriteStorageErrorAbortsTheTransactionWithoutStatementUndo()
    {
        var fs = new MemoryVfs();
        using var db = Database.Open("/single-write-failure", new() { Vfs = fs, Storage = new() { UndoMemoryBytes = 0 } });
        db.Execute("CREATE TABLE t(id INTEGER PRIMARY KEY,value INTEGER); BEGIN IMMEDIATE; INSERT INTO t VALUES(1,1)");
        using var statement = db.Prepare("INSERT INTO t VALUES(?1,?2)").Statement!;
        statement.Bind(1, 2); statement.Bind(2, 2);
        fs.EnqueueFault(new(VfsOperationKind.Write));
        Assert.That((int)statement.Step() & 255, Is.EqualTo((int)ResultCode.IoError));
        fs.ClearFaults();
        Assert.That(db.AutoCommit, Is.True);
        Assert.That(db.Changes, Is.Zero);
        Assert.That(db.Query("SELECT * FROM t"), Is.Empty);
        statement.Reset(); statement.Bind(1, 3); statement.Bind(2, 3);
        Assert.That(statement.Step(), Is.EqualTo(ResultCode.Done));
        Assert.That(db.Query("SELECT id FROM t").Single()[0].Integer, Is.EqualTo(3));
    }

    [TestCase("INSERT OR IGNORE INTO t VALUES(?1,?2)", "value INTEGER NOT NULL")]
    [TestCase("INSERT INTO t VALUES(?1,?2)", "value INTEGER NOT NULL ON CONFLICT IGNORE")]
    public void ReusedInsertCellsPreserveNullIgnoreAffinityAndChanges(string sql, string column)
    {
        using var db = Database.Open(":memory:"); using var native = new NativeDatabase();
        string setup = $"CREATE TABLE t(id INTEGER PRIMARY KEY,{column}); BEGIN";
        db.Execute(setup); native.Execute(setup);
        using var statement = db.Prepare(sql).Statement!;
        SqlValue[] values = [SqlValue.Null, SqlValue.FromText("42"), SqlValue.FromReal(3.5), SqlValue.FromBlob(new byte[] { 7, 9 })];
        NativeValue[] expected = [new(5), NativeValue.From("42"), NativeValue.From(3.5), NativeValue.From(new byte[] { 7, 9 })];
        for (int i = 0; i < values.Length; i++)
        {
            Assert.That(native.Query(sql, NativeValue.From(i + 1L), expected[i]).ResultCode, Is.Zero);
            statement.Bind(1, i + 1); statement.BindValue(2, values[i]);
            Assert.That(statement.Step(), Is.EqualTo(ResultCode.Done));
            Assert.That(db.Changes, Is.EqualTo(i == 0 ? 0 : 1));
            Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
        }
        SqlEngineTests.AssertRows(native.Query("SELECT * FROM t ORDER BY id").Rows, db.Query("SELECT * FROM t ORDER BY id"));
        db.Execute("ROLLBACK"); native.Execute("ROLLBACK");
        statement.ClearBindings(); statement.Bind(1, 10); statement.Bind(2, 11);
        Assert.That(statement.Step(), Is.EqualTo(ResultCode.Done));
        Assert.That(db.LastInsertRowId, Is.EqualTo(10));
    }

    [Test]
    public void ReusedInsertRepreparesWhenIndexesTriggersAndDefaultsAreAdded()
    {
        using var db = Database.Open(":memory:"); using var native = new NativeDatabase();
        const string setup = "CREATE TABLE t(id INTEGER PRIMARY KEY,value INTEGER NOT NULL); CREATE TABLE audit(v INTEGER);";
        db.Execute(setup); native.Execute(setup);
        const string sql = "INSERT INTO t(id,value) VALUES(?1,?2)";
        using var statement = db.Prepare(sql).Statement!;
        void Insert(long id)
        {
            statement.Bind(1, id); statement.Bind(2, id * 3);
            Assert.That(statement.Step(), Is.EqualTo(ResultCode.Done)); statement.Reset();
            Assert.That(native.Query(sql, NativeValue.From(id), NativeValue.From(id * 3)).ResultCode, Is.Zero);
        }
        Insert(1);
        const string change = "CREATE UNIQUE INDEX ix ON t(value); CREATE TRIGGER tr AFTER INSERT ON t BEGIN INSERT INTO audit VALUES(new.value); END; ALTER TABLE t ADD COLUMN added TEXT DEFAULT 'tail';";
        db.Execute(change); native.Execute(change); Insert(2);
        db.Execute("BEGIN; DROP TRIGGER tr; DROP INDEX ix; ROLLBACK"); native.Execute("BEGIN; DROP TRIGGER tr; DROP INDEX ix; ROLLBACK"); Insert(3);
        SqlEngineTests.AssertRows(native.Query("SELECT * FROM t ORDER BY id").Rows, db.Query("SELECT * FROM t ORDER BY id"));
        SqlEngineTests.AssertRows(native.Query("SELECT * FROM audit ORDER BY rowid").Rows, db.Query("SELECT * FROM audit ORDER BY rowid"));
    }

    [TestCase("UPDATE t SET a=b,b=a WHERE id=?1")]
    [TestCase("UPDATE t SET (a,b)=(b,a) WHERE id=?1")]
    public void SingleKeyUpdateKeepsSimultaneousAssignmentsAndBindingCoercions(string sql)
    {
        using var db = Database.Open(":memory:"); using var native = new NativeDatabase();
        const string setup = "CREATE TABLE t(id INTEGER PRIMARY KEY,a INTEGER,b INTEGER); CREATE INDEX ix ON t(a DESC,b); INSERT INTO t VALUES(1,3,7),(2,4,9);";
        db.Execute(setup); native.Execute(setup);
        using var statement = db.Prepare(sql).Statement!;
        SqlValue[] values = [SqlValue.FromInteger(1), SqlValue.FromText("2"), SqlValue.FromReal(1.5), SqlValue.Null, SqlValue.FromBlob("1"u8), SqlValue.FromInteger(2)];
        NativeValue[] expected = [NativeValue.From(1L), NativeValue.From("2"), NativeValue.From(1.5), new(5), NativeValue.From("1"u8.ToArray()), NativeValue.From(2L)];
        for (int i = 0; i < values.Length; i++)
        {
            Assert.That(native.Query(sql, expected[i]).ResultCode, Is.Zero);
            statement.BindValue(1, values[i]); Assert.That(statement.Step(), Is.EqualTo(ResultCode.Done)); statement.Reset();
            SqlEngineTests.AssertRows(native.Query("SELECT * FROM t ORDER BY id").Rows, db.Query("SELECT * FROM t ORDER BY id"));
        }
    }
}
