using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Platform;
using PumaDB.Tests.Native;
using PumaDB.Values;

namespace PumaDB.Tests;

[TestFixture]
public sealed class M19PublicApiBoundaryTests
{
    [TestCase(false), TestCase(true)]
    public void InitialWriterRetriesRepeatedPublicationRacesWithoutLosingItsBusyPolicy(bool decline)
    {
        var options = new DatabaseOptions { Vfs = new MemoryVfs(), Storage = new() { CheckpointOnClose = false } };
        using var peer = Database.Open("/repeated-writer-race", options);
        peer.Execute("CREATE TABLE t(v); INSERT INTO t VALUES(0)");
        using var db = Database.Open("/repeated-writer-race", options);
        int starts = 0, evaluations = 0, retryWaits = 0;
        using var function = db.RegisterScalar("bump", 1, (context, args) =>
        {
            evaluations++;
            context.SetResult(args[0].Integer + 1);
        });
        using var update = db.Prepare("UPDATE t SET v=bump(v)").Statement!;
        db.SetTrace(TraceEvents.Statement, _ =>
        {
            // Each initial reservation encounters a different committed image.
            // More than sixteen races reproduces the former arbitrary limit.
            if (++starts <= 25) peer.Execute("BEGIN IMMEDIATE; UPDATE t SET v=v+1");
        });
        db.SetBusyHandler(_ =>
        {
            Assert.That(evaluations, Is.Zero);
            if (!peer.AutoCommit) { peer.Execute("COMMIT"); return true; }
            retryWaits++;
            return !decline;
        });
        Assert.That(update.Step(), Is.EqualTo(decline ? ResultCode.Busy : ResultCode.Done));
        db.SetTrace(TraceEvents.None, null);
        Assert.That(starts, Is.EqualTo(decline ? 2 : 26));
        Assert.That(retryWaits, Is.EqualTo(decline ? 1 : 24));
        Assert.That(evaluations, Is.EqualTo(decline ? 0 : 1));
        Assert.That(db.GetTransactionState("main"), Is.EqualTo(TransactionState.None));
        Assert.That(db.Query("SELECT v FROM t")[0][0].Integer, Is.EqualTo(decline ? 2 : 26));
    }

    [TestCase(false, false), TestCase(false, true)]
    [TestCase(true, false), TestCase(true, true)]
    public void TriggerPseudoColumnsKeepTheirInvocationFrameInsideSelects(bool temporary, bool derived)
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeDatabase();
        string query = "SELECT old.v, new.v FROM t LIMIT 1";
        if (derived) query = "SELECT * FROM (" + query + ")";
        string setup = "CREATE TABLE log(before_value TEXT,after_value TEXT); CREATE " + (temporary ? "TEMP " : "") +
            "TABLE t(id INTEGER PRIMARY KEY,v TEXT); CREATE " + (temporary ? "TEMP " : "") +
            "TRIGGER tr AFTER UPDATE ON t BEGIN INSERT INTO log " + query + "; END;" +
            "INSERT INTO t VALUES(1,'1'),(2,'2')";
        db.Execute(setup); native.Execute(setup);
        using var update = db.Prepare("UPDATE t SET v=v+?1 WHERE id=1 OR id=2").Statement!;
        foreach (int increment in new[] { 1, 10 })
        {
            Assert.That(update.Bind(1, (long)increment), Is.EqualTo(ResultCode.Ok));
            Assert.That(update.Step(), Is.EqualTo(ResultCode.Done), db.LastError?.Message);
            Assert.That(update.Reset(), Is.EqualTo(ResultCode.Ok));
            native.Execute("UPDATE t SET v=v+" + increment + " WHERE id=1 OR id=2");
            var expected = native.Query("SELECT before_value,after_value FROM log ORDER BY rowid");
            Assert.That(db.Query("SELECT before_value,after_value FROM log ORDER BY rowid")
                .SelectMany(row => row.Select(value => value.GetText())),
                Is.EqualTo(expected.Rows.SelectMany(row => row.Select(value => value.Text))));
        }
        Assert.That(db.Query("SELECT group_concat(after_value) FROM log")[0][0].GetText(), Is.EqualTo("2,3,12,13"));
    }

    [TestCase(false, false, false), TestCase(true, false, false)]
    [TestCase(false, true, false), TestCase(true, true, false)]
    [TestCase(false, false, true), TestCase(true, false, true)]
    [TestCase(false, true, true), TestCase(true, true, true)]
    public void InitialWriteRetryRepreparesAfterTheBusyCallbackCommits(bool changeSchema, bool explicitTransaction, bool withClause)
    {
        var options = new DatabaseOptions { Vfs = new MemoryVfs(), Storage = new() { CheckpointOnClose = false } };
        using var peer = Database.Open("/retry", options);
        peer.Execute("CREATE TABLE t(id INTEGER PRIMARY KEY, v); INSERT INTO t VALUES(1,10),(2,20)");
        using var db = Database.Open("/retry", options);
        int evaluations = 0, busyCalls = 0;
        using var function = db.RegisterScalar("bump", 1, (context, args) =>
        {
            evaluations++;
            context.SetResult(args[0].Integer + 1);
        });
        if (explicitTransaction) db.Execute("BEGIN");
        using var update = db.Prepare((withClause ? "WITH unused(x) AS (VALUES(1)) " : "") + "UPDATE t SET v=bump(v)").Statement!;
        peer.Execute("BEGIN IMMEDIATE; UPDATE t SET v=v+100");
        if (changeSchema) peer.Execute("ALTER TABLE t ADD COLUMN extra DEFAULT 42");
        db.SetBusyHandler(_ =>
        {
            Assert.That(evaluations, Is.Zero, "Mutation expressions must wait for the write lock.");
            Assert.That(++busyCalls, Is.EqualTo(1));
            peer.Execute("COMMIT");
            return true;
        });
        Assert.That(update.Step(), Is.EqualTo(ResultCode.Done), db.LastError?.Message);
        Assert.That(busyCalls, Is.EqualTo(1));
        Assert.That(evaluations, Is.EqualTo(2));
        Assert.That(db.AutoCommit, Is.EqualTo(!explicitTransaction));
        Assert.That(db.Query("SELECT v FROM t ORDER BY id").Select(row => row[0].Integer), Is.EqualTo(new long[] { 111, 121 }));
        if (changeSchema)
        {
            Assert.That(update.GetStatus(StatementStatus.Reprepares), Is.GreaterThan(0));
            Assert.That(db.Query("SELECT extra FROM t").Select(row => row[0].Integer), Is.EqualTo(new long[] { 42, 42 }));
        }
        Assert.That(db.Query("PRAGMA integrity_check")[0][0].GetText(), Is.EqualTo("ok"));
        if (explicitTransaction) db.Execute("COMMIT");
    }

    [TestCase(false, false), TestCase(false, true)]
    [TestCase(true, false), TestCase(true, true)]
    public void BusyFirstWriteOnlyRetainsAPreexistingTransactionSnapshot(bool readBefore, bool withClause)
    {
        var options = new DatabaseOptions { Vfs = new MemoryVfs() };
        using var peer = Database.Open("/busy-first-write", options);
        peer.Execute("CREATE TABLE t(id INTEGER PRIMARY KEY,v); INSERT INTO t VALUES(1,10)");
        using var db = Database.Open("/busy-first-write", options);
        db.Execute("BEGIN");
        if (readBefore) Assert.That(db.Query("SELECT v FROM t")[0][0].Integer, Is.EqualTo(10));
        peer.Execute("BEGIN IMMEDIATE; UPDATE t SET v=20");
        string sql = (withClause ? "WITH unused(x) AS (VALUES(1)) " : "") + "UPDATE t SET v=v+1";
        Assert.That(db.TryExecute(sql), Is.EqualTo(ResultCode.Busy));
        Assert.That(db.AutoCommit, Is.False);
        Assert.That(db.GetTransactionState("main"), Is.EqualTo(readBefore ? TransactionState.Read : TransactionState.None));
        peer.Execute("COMMIT");
        Assert.That(db.TryExecute(sql), Is.EqualTo(readBefore ? ResultCode.BusySnapshot : ResultCode.Ok));
        if (readBefore)
        {
            Assert.That(db.Query("SELECT v FROM t")[0][0].Integer, Is.EqualTo(10));
            db.Execute("ROLLBACK");
        }
        else
        {
            Assert.That(db.Query("SELECT v FROM t")[0][0].Integer, Is.EqualTo(21));
            db.Execute("COMMIT");
        }
    }

    [TestCase("CREATE TABLE u(a)")]
    [TestCase("CREATE INDEX j ON t(v)")]
    [TestCase("DROP INDEX i")]
    [TestCase("ALTER TABLE t ADD COLUMN extra DEFAULT 42")]
    [TestCase("VACUUM")]
    public void InitialSchemaWriteRetriesAfterTheBusyCallbackCommits(string sql)
    {
        var options = new DatabaseOptions { Vfs = new MemoryVfs(), Storage = new() { CheckpointOnClose = false } };
        using var peer = Database.Open("/schema-retry", options);
        peer.Execute("CREATE TABLE t(id INTEGER PRIMARY KEY,v);CREATE INDEX i ON t(v);INSERT INTO t VALUES(1,10)");
        using var db = Database.Open("/schema-retry", options);
        using var statement = db.Prepare(sql).Statement!;
        peer.Execute("BEGIN IMMEDIATE; UPDATE t SET v=20");
        int busyCalls = 0;
        db.SetBusyHandler(_ =>
        {
            Assert.That(++busyCalls, Is.EqualTo(1));
            peer.Execute("COMMIT");
            return true;
        });
        Assert.That(statement.Step(), Is.EqualTo(ResultCode.Done), db.LastError?.Message);
        Assert.That(busyCalls, Is.EqualTo(1));
        Assert.That(db.Query("SELECT v FROM t")[0][0].Integer, Is.EqualTo(20));
        Assert.That(db.Query("PRAGMA integrity_check")[0][0].GetText(), Is.EqualTo("ok"));
    }

    [TestCase(false), TestCase(true)]
    public void WriteRetryDoesNotReplaceAnEstablishedReadSnapshot(bool explicitTransaction)
    {
        var options = new DatabaseOptions { Vfs = new MemoryVfs(), Storage = new() { CheckpointOnClose = false } };
        using var peer = Database.Open("/snapshot", options);
        peer.Execute("CREATE TABLE t(id INTEGER PRIMARY KEY,v);INSERT INTO t VALUES(1,10),(2,20)");
        using var db = Database.Open("/snapshot", options);
        int evaluations = 0;
        using var function = db.RegisterScalar("bump", 1, (context, args) =>
        {
            evaluations++;
            context.SetResult(args[0].Integer + 1);
        });
        if (explicitTransaction) db.Execute("BEGIN");
        using var reader = db.Prepare("SELECT v FROM t ORDER BY id").Statement!;
        Assert.That(reader.Step(), Is.EqualTo(ResultCode.Row));
        Assert.That(reader.GetInt64(0), Is.EqualTo(10));
        peer.Execute("UPDATE t SET v=v+100");
        using var update = db.Prepare("UPDATE t SET v=bump(v)").Statement!;
        Assert.That(update.Step(), Is.EqualTo(ResultCode.BusySnapshot));
        Assert.That(evaluations, Is.Zero);
        Assert.That(reader.Step(), Is.EqualTo(ResultCode.Row));
        Assert.That(reader.GetInt64(0), Is.EqualTo(20));
        Assert.That(reader.Step(), Is.EqualTo(ResultCode.Done));
        reader.Reset();
        if (explicitTransaction)
        {
            Assert.That(db.Query("SELECT v FROM t ORDER BY id").Select(row => row[0].Integer), Is.EqualTo(new long[] { 10, 20 }));
            db.Execute("ROLLBACK");
        }
        Assert.That(db.Query("SELECT v FROM t ORDER BY id").Select(row => row[0].Integer), Is.EqualTo(new long[] { 110, 120 }));
    }

    [Test]
    public void ExplicitCheckCollationBindsToItsConnectionAndInvalidatesOnReplacement()
    {
        using var db = Database.Open(":memory:");
        using var first = db.RegisterCollation("app", (a, b) =>
            StringComparer.OrdinalIgnoreCase.Compare(System.Text.Encoding.UTF8.GetString(a), System.Text.Encoding.UTF8.GetString(b)));
        db.Execute("CREATE TABLE t(a, CHECK(a COLLATE app IN ('one','two','three')))");
        using var insert = db.Prepare("INSERT INTO t VALUES(?1)").Statement!;
        insert.BindText(1, "ONE");
        Assert.That(insert.Step(), Is.EqualTo(ResultCode.Done));
        insert.Reset();
        using var replacement = db.RegisterCollation("app", (a, b) => a.SequenceCompareTo(b));
        insert.BindText(1, "TWO");
        Assert.That(insert.Step(), Is.EqualTo(ResultCode.ConstraintCheck));
        insert.Reset();
        insert.BindText(1, "two");
        Assert.That(insert.Step(), Is.EqualTo(ResultCode.Done));
        Assert.That(db.Query("SELECT a FROM t").Select(row => row[0].GetText()), Is.EqualTo(new[] { "ONE", "two" }));
        Assert.That(insert.GetStatus(StatementStatus.Reprepares), Is.GreaterThan(0));
    }

    [TestCase(true)]
    [TestCase(false)]
    public void ReadOnlyMemoryOpensAnEmptyImageAndRejectsWrites(bool create)
    {
        using var native = new NativeDatabase(":memory:", readOnly: true);
        var options = new DatabaseOptions();
        using var db = Database.Open(":memory:", options with { Storage = options.Storage with { ReadOnly = true, Create = create } });
        const string read = "SELECT * FROM sqlite_schema";
        Assert.That(native.Query(read).Rows, Is.Empty);
        Assert.That(db.Query(read), Is.Empty);
        Assert.That(db.DatabaseReadOnly("main"), Is.EqualTo(1));
        const string write = "CREATE TABLE t(x)";
        Assert.That(db.TryExecute(write), Is.EqualTo((ResultCode)native.Query(write).ResultCode));
        Assert.That(db.LastError?.Message, Is.EqualTo("attempt to write a readonly database"));
        Assert.That(db.Query(read), Is.Empty);
    }

    [Test]
    public void NullColumnMetadataChecksTableExistenceAndRejectsViews()
    {
        using var db = Database.Open(":memory:");
        db.Execute("CREATE TABLE t(k PRIMARY KEY) WITHOUT ROWID;CREATE VIEW v AS SELECT k FROM t");
        Assert.DoesNotThrow(() => db.GetTableColumnMetadata("t", null));
        Assert.Throws<EngineException>(() => db.GetTableColumnMetadata("missing", null));
        Assert.Throws<EngineException>(() => db.GetTableColumnMetadata("v", null));
        Assert.That(db.Query("SELECT count(*) FROM t")[0][0].Integer, Is.Zero);
    }

    [TestCase("626C6F62", "blob")]
    [TestCase("00C3A9F09F998200", "\0é🙂\0")]
    public void BlobColumnUtf16ConversionRetainsEveryUtf8Byte(string hex, string text)
    {
        using var db = Database.Open(":memory:");
        SqlValue original;
        using (var statement = db.Prepare("SELECT ?1").Statement!)
        {
            statement.BindBlob(1, Convert.FromHexString(hex));
            Assert.That(statement.Step(), Is.EqualTo(ResultCode.Row));
            original = statement.CopyValue(0);
            Assert.That(statement.GetText(0, TextEncoding.Utf16LittleEndian).ToArray(), Is.EqualTo(System.Text.Encoding.Unicode.GetBytes(text)));
            Assert.That(statement.GetByteCount(0, TextEncoding.Utf16BigEndian), Is.EqualTo(text.Length * 2));
            Assert.That(statement.GetText(0, TextEncoding.Utf16BigEndian).ToArray(), Is.EqualTo(System.Text.Encoding.BigEndianUnicode.GetBytes(text)));
            Assert.That(Convert.ToHexString(statement.GetTextUtf8(0)), Is.EqualTo(hex));
        }
        Assert.That(original.Type, Is.EqualTo(StorageClass.Blob));
        Assert.That(Convert.ToHexString(original.Bytes), Is.EqualTo(hex));
    }

    [TestCase("VACUUM")]
    [TestCase("PRAGMA page_size=2048;VACUUM")]
    public void SourceVacuumRestartsAnIncrementalBackup(string mutation)
    {
        using var source = Database.Open(":memory:");
        using var destination = Database.Open(":memory:");
        using var nativeSource = new NativeDatabase();
        using var nativeDestination = new NativeDatabase();
        const string setup = "CREATE TABLE t(id INTEGER PRIMARY KEY,b);" +
            "WITH RECURSIVE c(x) AS (VALUES(1) UNION ALL SELECT x+1 FROM c WHERE x<80) " +
            "INSERT INTO t SELECT x,printf('%01000d',x) FROM c;DELETE FROM t WHERE id%3=0";
        source.Execute(setup);
        nativeSource.Execute(setup);
        using var backup = source.BeginBackup(destination);
        Assert.That(backup.TryStep(1), Is.EqualTo(ResultCode.Ok));
        long cookie = source.Query("PRAGMA schema_version")[0][0].Integer;
        source.Execute(mutation);
        Assert.That(source.Query("PRAGMA schema_version")[0][0].Integer, Is.EqualTo(cookie + 1));
        Assert.That(backup.TryStep(), Is.EqualTo(ResultCode.Done));
        Assert.That(backup.Finish(), Is.EqualTo(ResultCode.Ok));
        Assert.That(nativeSource.BackupWithSourceMutation(nativeDestination, mutation), Is.EqualTo(101));
        const string query = "SELECT id,b FROM t ORDER BY id";
        Assert.That(destination.Query(query).Select(row => (row[0].Integer, row[1].GetText())),
            Is.EqualTo(nativeDestination.Query(query).Rows.Select(row => (row[0].Integer, row[1].Text))));
        Assert.That(destination.Query("PRAGMA integrity_check")[0][0].GetText(), Is.EqualTo("ok"));
    }

    [Test]
    public void BusyClosePublishesItsOwnDiagnosticAndRetainsTheHandle()
    {
        using var source = Database.Open(":memory:");
        using var destination = Database.Open(":memory:");
        source.Execute("CREATE TABLE t(x);INSERT INTO t VALUES(1)");
        using var backup = source.BeginBackup(destination);
        Assert.That(destination.TryClose(), Is.EqualTo(ResultCode.Busy));
        Assert.That(destination.LastError?.Message,
            Is.EqualTo("unable to close due to unfinalized statements or unfinished backups"));
        Assert.That(backup.TryStep(), Is.EqualTo(ResultCode.Done));
        backup.Finish();
        Assert.That(destination.Query("SELECT x FROM t")[0][0].Integer, Is.EqualTo(1));
        Assert.That(destination.TryClose(), Is.EqualTo(ResultCode.Ok));
    }

    [Test]
    public void Fts4SavepointRetainsNativePendingWriteRowId()
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeDatabase();
        const string setup = "CREATE VIRTUAL TABLE f USING fts4(body);BEGIN;" +
            "INSERT INTO f(rowid,body) VALUES(47,'alpha beta');SAVEPOINT nested";
        db.Execute(setup);
        native.Execute(setup);
        // fts3SavepointMethod executes INSERT('flush'), setting native rowid=0.
        // M19.7 now publishes pending terms at the same explicit boundary.
        Assert.That(native.Query("SELECT 1").LastInsertRowId, Is.Zero);
        Assert.That(db.LastInsertRowId, Is.Zero);
        const string rollback = "INSERT INTO f(rowid,body) VALUES(49,'discard');ROLLBACK TO nested;RELEASE nested;COMMIT";
        db.Execute(rollback);
        native.Execute(rollback);
        Assert.That(db.Query("SELECT rowid,body FROM f").Select(row => row[0].Integer), Is.EqualTo(new long[] { 47 }));
        Assert.That(native.Query("SELECT rowid,body FROM f").Rows.Select(row => row[0].Integer), Is.EqualTo(new long[] { 47 }));
        Assert.That(db.Query("SELECT rowid FROM f WHERE f MATCH 'discard'"), Is.Empty);
        Assert.That(native.Query("SELECT rowid FROM f WHERE f MATCH 'discard'").Rows, Is.Empty);
    }

    [TestCase("fts4", false), TestCase("fts4", true)]
    [TestCase("fts5", false), TestCase("fts5", true)]
    public void FtsFlushPreservesTheApplicationLastInsertRowId(string module, bool transaction)
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeDatabase();
        string setup = $"CREATE VIRTUAL TABLE f USING {module}(body)";
        db.Execute(setup);
        native.Execute(setup);
        string insert = (transaction ? "BEGIN;" : "") + "INSERT INTO f(rowid,body) VALUES(47,'alpha beta')";
        db.Execute(insert);
        native.Execute(insert);
        Assert.That(db.LastInsertRowId, Is.EqualTo(47));
        if (transaction)
        {
            string finish = module == "fts5" ? "SAVEPOINT nested;RELEASE nested;COMMIT" : "COMMIT";
            db.Execute(finish);
            native.Execute(finish);
        }
        Assert.That(db.LastInsertRowId, Is.EqualTo(native.Query("SELECT 1").LastInsertRowId));
        Assert.That(db.LastInsertRowId, Is.EqualTo(47));
        Assert.That(db.Query("SELECT rowid FROM f WHERE f MATCH 'beta'")[0][0].Integer, Is.EqualTo(47));
    }

    [Test]
    public void NewFunctionRegistrationsDoNotRestartAnActiveRowCallback()
    {
        using var db = Database.Open(":memory:");
        db.Execute("CREATE TABLE t(x);INSERT INTO t VALUES(1),(2),(3)");
        CallbackRegistration? scalar = null, aggregate = null, secondArity = null;
        List<long> rows = [];
        Assert.That(db.TryExecute("SELECT x FROM t ORDER BY rowid", (row, _) =>
        {
            rows.Add(row[0].Integer);
            if (rows.Count == 1)
            {
                scalar = db.RegisterScalar("new_scalar", 1, (context, args) => context.SetResult(args[0]));
                aggregate = db.RegisterAggregate("new_count", 1, () => new RowCount());
                secondArity = db.RegisterAggregate("new_count", 0, () => new RowCount());
            }
            else
            {
                Assert.That(Assert.Throws<EngineException>(() => db.RegisterScalar("new_scalar", 1,
                    (context, _) => context.SetResult(99)))!.Code, Is.EqualTo(ResultCode.Busy));
            }
            return true;
        }), Is.EqualTo(ResultCode.Ok));
        Assert.That(rows, Is.EqualTo(new long[] { 1, 2, 3 }));
        Assert.That(db.Query("SELECT new_count(new_scalar(x)) FROM t")[0][0].Integer, Is.EqualTo(3));
        Assert.That(db.Query("SELECT new_count(*) FROM t")[0][0].Integer, Is.EqualTo(3));
        scalar!.Dispose();
        aggregate!.Dispose();
        secondArity!.Dispose();
    }

    private sealed class RowCount : AggregateFunction
    {
        private long count;
        public override void Step(FunctionContext context, ReadOnlySpan<SqlValue> values) => count++;
        public override void Finish(FunctionContext context) => context.SetResult(count);
    }

    [TestCase("main", "temp", false), TestCase("temp", "main", false), TestCase("temp", "temp", false)]
    [TestCase("main", "temp", true), TestCase("temp", "main", true), TestCase("temp", "temp", true)]
    public void BackupOpensAnUnusedTempSchema(string sourceSchema, string destinationSchema, bool empty)
    {
        using var nativeSource = new NativeDatabase();
        using var nativeDestination = new NativeDatabase();
        using var source = Database.Open(":memory:");
        using var destination = Database.Open(":memory:");
        if (!empty)
        {
            string setup = $"CREATE TABLE {sourceSchema}.t(x);INSERT INTO {sourceSchema}.t VALUES(7),('payload')";
            source.Execute(setup);
            nativeSource.Execute(setup);
        }
        var opened = source.TryBeginBackup(destination, sourceSchema, destinationSchema);
        Assert.That(opened.Code, Is.EqualTo(ResultCode.Ok), opened.Error?.Message);
        using var backup = opened.Backup!;
        Assert.That(backup.TryStep(), Is.EqualTo(ResultCode.Done));
        Assert.That((int)backup.Finish(), Is.EqualTo(nativeSource.BackupTo(nativeDestination, sourceSchema, destinationSchema)));
        Assert.That(backup.TryStep(), Is.EqualTo(ResultCode.Misuse));
        string query = empty ? $"SELECT count(*) FROM {destinationSchema}.sqlite_schema" : $"SELECT x FROM {destinationSchema}.t ORDER BY rowid";
        Assert.That(destination.Query(query).Select(row => row[0].Type == StorageClass.Integer ? row[0].Integer.ToString() : row[0].GetText()),
            Is.EqualTo(nativeDestination.Query(query).Rows.Select(row => row[0].StorageClass == 1 ? row[0].Integer.ToString() : row[0].Text)));
        Assert.That(destination.Query($"PRAGMA {destinationSchema}.integrity_check")[0][0].GetText(), Is.EqualTo("ok"));
    }

    [Test]
    public void BackupDestinationBusyRetainsItsDiagnosticAndRecoversOnFinish()
    {
        using var source = Database.Open(":memory:");
        using var destination = Database.Open(":memory:");
        source.Execute("CREATE TABLE t(x);INSERT INTO t VALUES(zeroblob(10000))");
        destination.Execute("ATTACH ':memory:' AS aux");
        using var backup = source.BeginBackup(destination, destinationSchema: "aux");
        var blocked = destination.Prepare("DETACH aux");
        Assert.That(blocked.Code, Is.EqualTo(ResultCode.Busy));
        Assert.That(blocked.Statement, Is.Null);
        Assert.That(destination.LastError?.Code, Is.EqualTo(ResultCode.Busy));
        Assert.That(destination.LastError?.Message, Is.EqualTo("destination database is in use"));
        Assert.That(backup.TryStep(), Is.EqualTo(ResultCode.Done));
        Assert.That(backup.Finish(), Is.EqualTo(ResultCode.Ok));
        Assert.That(destination.Query("SELECT length(x) FROM aux.t")[0][0].Integer, Is.EqualTo(10000));
        Assert.That(destination.TryExecute("DETACH aux"), Is.EqualTo(ResultCode.Ok));
        Assert.That(destination.LastError, Is.Null);
    }

    [Test]
    public void ProgressReentranceHasExplicitNativeAndOwnedContracts()
    {
        const string setup = "CREATE TABLE t(a);WITH RECURSIVE c(x) AS (VALUES(1) UNION ALL SELECT x+1 FROM c WHERE x<10) INSERT INTO t SELECT x FROM c";
        using var native = new NativeDatabase();
        using var db = Database.Open(":memory:");
        native.Execute(setup);
        db.Execute(setup);
        NativeResult? nested = null;
        var outer = native.QueryWithProgress("SELECT sum(a) FROM t", 1, () =>
        {
            nested = native.Query("SELECT count(*) FROM t");
            return 0;
        }, disableBeforeCallback: true);
        Assert.That(outer.ResultCode, Is.Zero);
        Assert.That(outer.Rows[0][0].Integer, Is.EqualTo(55));
        Assert.That(nested!.ResultCode, Is.Zero);
        Assert.That(nested.Rows[0][0].Integer, Is.EqualTo(10));

        ResultCode queryCode = ResultCode.Ok, replacementCode = ResultCode.Ok;
        int calls = 0;
        db.SetProgressHandler(1, () =>
        {
            if (calls++ == 0)
            {
                queryCode = db.Prepare("SELECT count(*) FROM t").Code;
                try { db.SetProgressHandler(0, null); }
                catch (EngineException error) { replacementCode = error.Code; }
            }
            return false;
        });
        Assert.That(db.Query("SELECT sum(a) FROM t")[0][0].Integer, Is.EqualTo(55));
        db.SetProgressHandler(0, null);
        Assert.That(calls, Is.GreaterThan(0));
        Assert.That(queryCode, Is.EqualTo(ResultCode.Misuse));
        Assert.That(replacementCode, Is.EqualTo(ResultCode.Misuse));
        Assert.That(db.Query("SELECT count(*) FROM t")[0][0].Integer, Is.EqualTo(10));
    }

    [TestCase("SELECT sum(a) FROM t"), TestCase("UPDATE t SET a=a+1")]
    public void ReplacingEnabledProgressCallbacksPreservesPreparedPrograms(string sql)
    {
        using var db = Database.Open(":memory:");
        db.Execute("CREATE TABLE t(a);INSERT INTO t VALUES(1),(2),(3)");
        int first = 0, second = 0;
        db.SetProgressHandler(1, () => { first++; return false; });
        using var statement = db.Prepare(sql).Statement!;
        ResultCode result;
        while ((result = statement.Step()) == ResultCode.Row) { }
        Assert.That(result, Is.EqualTo(ResultCode.Done));
        Assert.That(first, Is.GreaterThan(0));
        statement.Reset();
        first = 0;
        db.SetProgressHandler(2, () => { second++; return false; });
        while ((result = statement.Step()) == ResultCode.Row) { }
        Assert.That(result, Is.EqualTo(ResultCode.Done));
        Assert.That(first, Is.Zero);
        Assert.That(second, Is.GreaterThan(0));
        Assert.That(statement.GetStatus(StatementStatus.Reprepares), Is.Zero);
        statement.Reset();
        db.SetProgressHandler(1, () => true);
        Assert.That(statement.Step(), Is.EqualTo(ResultCode.Interrupt));
        Assert.That(statement.GetStatus(StatementStatus.Reprepares), Is.Zero);
        statement.Reset();
        db.SetProgressHandler(0, null);
        while ((result = statement.Step()) == ResultCode.Row) { }
        Assert.That(result, Is.EqualTo(ResultCode.Done));
        Assert.That(statement.GetStatus(StatementStatus.Reprepares), Is.EqualTo(1));
    }

    [TestCase(false), TestCase(true)]
    public void FirstWorkUnitInterruptRollsBackOnlyWriteTransactions(bool writable)
    {
        using var native = new NativeDatabase();
        using var db = Database.Open(":memory:");
        const string setup = "CREATE TABLE t(a);INSERT INTO t VALUES(1);BEGIN;INSERT INTO t VALUES(2)";
        string sql = writable ? "INSERT INTO t VALUES(3)" : "SELECT * FROM t";
        native.Execute(setup);
        db.Execute(setup);
        var expected = native.QueryWithProgress(sql, 1, () => 1);
        db.SetProgressHandler(1, () => true);
        Assert.That((int)db.TryExecute(sql), Is.EqualTo(expected.ResultCode));
        db.SetProgressHandler(0, null);
        Assert.That(expected.ResultCode, Is.EqualTo(9));
        Assert.That(db.Changes, Is.EqualTo(expected.Changes));
        Assert.That(db.AutoCommit, Is.EqualTo(expected.AutoCommit));
        Assert.That(db.AutoCommit, Is.EqualTo(writable));
        Assert.That(db.Query("SELECT a FROM t ORDER BY a").Select(row => row[0].Integer),
            Is.EqualTo(native.Query("SELECT a FROM t ORDER BY a").Rows.Select(row => row[0].Integer)));
    }

    [TestCase(false), TestCase(true)]
    public void CommitDecisionOwnsPendingRowsAndRejectsSameConnectionSql(bool veto)
    {
        using var db = Database.Open(":memory:");
        db.Execute("CREATE TABLE t(x);INSERT INTO t VALUES(1);BEGIN;INSERT INTO t VALUES(2)");
        var pending = db.Query("SELECT x FROM t ORDER BY x").Select(row => row[0].Integer).ToArray();
        Assert.That(pending, Is.EqualTo(new long[] { 1, 2 }));
        int calls = 0, rollbacks = 0;
        db.SetRollbackHook(() => rollbacks++);
        db.SetCommitHook(() =>
        {
            calls++;
            Assert.That(db.Prepare("SELECT x FROM t").Code, Is.EqualTo(ResultCode.Misuse));
            Assert.That(pending, Is.EqualTo(new long[] { 1, 2 }));
            return veto;
        });
        Assert.That(db.TryExecute("COMMIT"), Is.EqualTo(veto ? ResultCode.ConstraintCommitHook : ResultCode.Ok));
        if (veto) Assert.That(db.LastError?.Message, Is.EqualTo("constraint failed"));
        Assert.That(calls, Is.EqualTo(1));
        Assert.That(rollbacks, Is.EqualTo(veto ? 1 : 0));
        Assert.That(db.AutoCommit, Is.True);
        Assert.That(db.Query("SELECT x FROM t ORDER BY x").Select(row => row[0].Integer),
            Is.EqualTo(veto ? new long[] { 1 } : pending));
    }

    [TestCase("SELECT 'abcdefghij'"), TestCase("SELECT char(233,0,8364)"), TestCase("SELECT ''")]
    public void TextAsBlobPreservesStorageClassAndOwnedBytes(string sql)
    {
        using var native = new NativeDatabase();
        using var db = Database.Open(":memory:");
        var expected = native.ObserveTextAsBlob(sql);
        using var statement = db.Prepare(sql).Statement!;
        Assert.That(statement.Step(), Is.EqualTo(ResultCode.Row));
        Assert.That(expected.Before, Is.EqualTo(3));
        Assert.That(expected.After, Is.EqualTo(3));
        Assert.That(statement.GetColumnType(0), Is.EqualTo(ColumnType.Text));
        byte[] bytes = statement.GetBlob(0).ToArray();
        Assert.That(bytes, Is.EqualTo(expected.Bytes));
        Assert.That(statement.GetColumnType(0), Is.EqualTo(ColumnType.Text));
        var retained = statement.CopyValue(0);
        statement.Reset();
        statement.Dispose();
        db.Dispose();
        Assert.That(retained.Type, Is.EqualTo(StorageClass.Text));
        Assert.That(retained.Bytes.ToArray(), Is.EqualTo(bytes));
    }

    [Test]
    public void TraceSqlOwnsExecutedUnicodeTextAndTriggerStepsWithoutTail()
    {
        using var native = new NativeDatabase();
        using var db = Database.Open(":memory:");
        const string setup = "CREATE TABLE t(x);CREATE TABLE log(x);" +
            "CREATE TRIGGER record_insert AFTER INSERT ON t BEGIN INSERT INTO log VALUES(new.x); END;";
        const string sql = "  INSERT INTO t VALUES('é☃'); SELECT 'tail';";
        native.Execute(setup);
        db.Execute(setup);
        const string executed = "  INSERT INTO t VALUES('é☃');";
        var expected = native.ExecuteTracing(executed);
        List<string?> actual = [], profiles = [];
        db.SetTrace(TraceEvents.Statement | TraceEvents.Profile, item =>
        {
            if (item.Kind == TraceEvents.Statement) actual.Add(item.Sql);
            else profiles.Add(item.Sql);
        });
        using var statement = db.Prepare(sql).Statement!;
        Assert.That(statement.Step(), Is.EqualTo(ResultCode.Done));
        statement.Dispose();
        db.Dispose();
        Assert.That(actual, Is.EqualTo(expected));
        Assert.That(profiles, Is.EqualTo(new[] { executed }));
    }

    [Test]
    public void BinaryReindexIncludesTheAppendedRowidCollation()
    {
        using var native = new NativeDatabase();
        using var db = Database.Open(":memory:");
        const string setup = "CREATE TABLE t(a,b);CREATE INDEX ni ON t(a COLLATE NOCASE);" +
            "CREATE TABLE w(a TEXT PRIMARY KEY COLLATE NOCASE,b TEXT) WITHOUT ROWID;" +
            "CREATE INDEX wi ON w(b COLLATE RTRIM);INSERT INTO w VALUES('a','payload'),('b','preserved')";
        native.Execute(setup);
        db.Execute(setup);
        List<string?> expected = [], actual = [];
        Assert.That(native.QueryAuthorizing("REINDEX BINARY", (action, name, _) =>
        {
            if (action == 27) expected.Add(name);
            return 0;
        }).ResultCode, Is.Zero);
        db.SetAuthorizer(request =>
        {
            if (request.Action == "REINDEX") actual.Add(request.Object);
            return AuthorizationResult.Allow;
        });
        db.Execute("REINDEX BINARY");
        Assert.That(actual, Is.EquivalentTo(expected));
        Assert.That(actual, Is.EquivalentTo(new[] { "ni", "sqlite_autoindex_w_1" }));
        db.SetAuthorizer(null);
        Assert.That(db.Query("SELECT b FROM w ORDER BY a").Select(row=>row[0].GetText()),
            Is.EqualTo(new[] { "payload", "preserved" }));
        Assert.That(db.Query("PRAGMA integrity_check")[0][0].GetText(), Is.EqualTo("ok"));
    }

    [Test]
    public void FullJoinAuthorizesSourceColumnsWithoutItsGeneratedCoalesce()
    {
        using var native = new NativeDatabase();
        using var db = Database.Open(":memory:");
        const string setup = "CREATE TABLE t1(x,y1);INSERT INTO t1 VALUES(1,'a');" +
            "CREATE TABLE t2(x,y2);INSERT INTO t2 VALUES(99,'z')";
        const string sql = "SELECT x,y2 FROM t1 FULL JOIN t2 USING(x)";
        native.Execute(setup);
        db.Execute(setup);
        List<string> expected = [], actual = [];
        native.QueryAuthorizing(sql, (action, table, column) =>
        {
            expected.Add($"{action}:{table}:{column}");
            return action == 31 ? 1 : 0;
        });
        db.SetAuthorizer(request =>
        {
            int action = request.Action switch { "SELECT" => 21, "READ" => 20, "FUNCTION" => 31, _ => -1 };
            actual.Add($"{action}:{request.Object}:{request.Column}");
            return action == 31 ? AuthorizationResult.Deny : AuthorizationResult.Allow;
        });
        Assert.That(db.Query(sql), Has.Count.EqualTo(2));
        Assert.That(actual, Is.EqualTo(expected));
    }

    [TestCase(AuthorizationResult.Allow)]
    [TestCase(AuthorizationResult.Deny)]
    [TestCase(AuthorizationResult.Ignore)]
    public void DefaultFunctionSyntaxIsAuthorizedAtCreation(AuthorizationResult decision)
    {
        using var native = new NativeDatabase();
        using var db = Database.Open(":memory:");
        const string sql = "CREATE TABLE t(x DEFAULT (application_default(abs(-7))))";
        List<string?> nativeCalls = [], managedCalls = [];
        var expected = native.QueryAuthorizing(sql, (action, _, function) =>
        {
            if (action != 31) return 0;
            nativeCalls.Add(function);
            return (int)decision;
        });
        db.SetAuthorizer(request =>
        {
            if (request.Action != "FUNCTION") return AuthorizationResult.Allow;
            managedCalls.Add(request.Column);
            return decision;
        });
        Assert.That((int)db.TryExecute(sql), Is.EqualTo(expected.ResultCode));
        Assert.That(managedCalls, Is.EqualTo(nativeCalls));
        if (decision != AuthorizationResult.Allow) Assert.That(db.LastError?.Message, Is.EqualTo(expected.Error));
    }

    [TestCase(AuthorizationResult.Deny)]
    [TestCase(AuthorizationResult.Ignore)]
    public void ReopeningDoesNotAuthorizeDefaultsButUsingThemDoes(AuthorizationResult decision)
    {
        string directory = Path.Combine(Path.GetTempPath(), "pumadb-default-auth-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        string file = Path.Combine(directory, "test.db");
        try
        {
            using (var setup = Database.Open(file)) setup.Execute("CREATE TABLE t(x DEFAULT (abs(-7)));INSERT INTO t VALUES(3)");
            int calls = 0;
            AuthorizationResult Authorize(AuthorizationRequest request)
            {
                if (request.Action != "FUNCTION" || request.Column != "abs") return AuthorizationResult.Allow;
                calls++;
                return decision;
            }
            using var db = Database.Open(file, new() { Authorizer = Authorize });
            Assert.That(db.Query("SELECT x FROM t")[0][0].Integer, Is.EqualTo(3));
            Assert.That(calls, Is.Zero, "Schema loading must not authorize stored defaults");
            using var native = new NativeDatabase(file);
            var expected = native.QueryAuthorizing("INSERT INTO t DEFAULT VALUES", (action, _, function) =>
                action == 31 && function == "abs" ? (int)decision : 0);
            Assert.That((int)db.TryExecute("INSERT INTO t DEFAULT VALUES"), Is.EqualTo(expected.ResultCode));
            Assert.That(db.LastError?.Message, Is.EqualTo(expected.Error));
            Assert.That(calls, Is.EqualTo(1));
            db.Execute("INSERT INTO t VALUES(4)");
            Assert.That(calls, Is.EqualTo(1));
        }
        finally { Directory.Delete(directory, true); }
    }

    [TestCase(AuthorizationResult.Ignore)]
    [TestCase(AuthorizationResult.Deny)]
    public void FunctionAuthorizationPrunesIgnoredArgumentsAndNamesDeniedFunctions(AuthorizationResult decision)
    {
        using var native = new NativeDatabase();
        using var db = Database.Open(":memory:");
        const string setup = "CREATE TABLE t(x);INSERT INTO t VALUES(7)";
        native.Execute(setup);
        db.Execute(setup);
        List<string?> nativeReads = [];
        var expected = native.QueryAuthorizing("SELECT coalesce(abs(x),99) FROM t", (action, table, column) =>
        {
            if (action == 20) nativeReads.Add(column);
            return action == 31 && column == "abs" ? (int)decision : 0;
        });
        List<string?> managedReads = [];
        db.SetAuthorizer(request =>
        {
            if (request.Action == "READ") managedReads.Add(request.Column);
            return request.Action == "FUNCTION" && request.Column == "abs" ? decision : AuthorizationResult.Allow;
        });
        var prepared = db.Prepare("SELECT coalesce(abs(x),99) FROM t");
        Assert.That((int)prepared.Code, Is.EqualTo(expected.ResultCode));
        if (decision == AuthorizationResult.Ignore)
        {
            using var statement = prepared.Statement!;
            Assert.That(statement.Step(), Is.EqualTo(ResultCode.Row));
            Assert.That(statement.GetInt64(0), Is.EqualTo(99));
            Assert.That(managedReads, Does.Not.Contain("x"));
            Assert.That(nativeReads, Does.Not.Contain("x"));
        }
        else Assert.That(db.LastError?.Message, Is.EqualTo(expected.Error));
    }

    [TestCase(AuthorizationResult.Allow)]
    [TestCase(AuthorizationResult.Ignore)]
    public void DeleteAuthorizationControlsActualTableClearing(AuthorizationResult decision)
    {
        using var db = Database.Open(":memory:");
        db.Execute("CREATE TABLE t(x);WITH RECURSIVE c(x) AS (VALUES(1) UNION ALL SELECT x+1 FROM c WHERE x<256) INSERT INTO t SELECT x FROM c");
        db.SetAuthorizer(request => request.Action == "DELETE" ? decision : AuthorizationResult.Allow);
        using var statement = db.Prepare("DELETE FROM t").Statement!;
        Assert.That(statement.Step(), Is.EqualTo(ResultCode.Done));
        Assert.That(statement.GetStatus(StatementStatus.FullScanSteps),
            Is.EqualTo(decision == AuthorizationResult.Allow ? 0 : 256));
        Assert.That(db.Changes, Is.EqualTo(256));
        Assert.That(db.Query("SELECT count(*) FROM t")[0][0].Integer, Is.Zero);
        statement.Reset();
        // Replacing the authorizer invalidates the retained statement's proof.
        db.SetAuthorizer(request => request.Action == "DELETE" ? AuthorizationResult.Deny : AuthorizationResult.Allow);
        Assert.That(statement.Step(), Is.EqualTo(ResultCode.Authorization));
    }

    [Test]
    public void InvalidAuthorizationDecisionReportsMalfunctionAndPreservesRows()
    {
        using var db = Database.Open(":memory:");
        db.Execute("CREATE TABLE t(x);INSERT INTO t VALUES(1),(2)");
        db.SetAuthorizer(request => request.Action == "DELETE" ? (AuthorizationResult)(-1) : AuthorizationResult.Allow);
        Assert.That(db.TryExecute("DELETE FROM t"), Is.EqualTo(ResultCode.Error));
        Assert.That(db.LastError?.Message, Is.EqualTo("authorizer malfunction"));
        Assert.That(db.Query("SELECT count(*) FROM t")[0][0].Integer, Is.EqualTo(2));
    }

    [TestCase("SELECT absent;SELECT 7")]
    [TestCase("SELECT * FROM absent;  SELECT 'é'")]
    [TestCase("INSERT INTO absent VALUES(1);;SELECT 9")]
    [TestCase("SELECT")]
    [TestCase("SELECT 'é😀' +")]
    [TestCase("SELECT 'é😀' +;SELECT 9")]
    [TestCase("SELECT FROM t;SELECT 9")]
    [TestCase("SELECT 1 @;SELECT 9")]
    public void SemanticPrepareErrorsRetainTheFollowingSql(string sql)
    {
        using var native = new NativeDatabase();
        using var db = Database.Open(":memory:");
        var expected = native.InspectPrepare(sql);
        var actual = db.Prepare(sql);
        Assert.That(actual.Code, Is.EqualTo((ResultCode)expected.Code));
        Assert.That(actual.Statement, Is.Null);
        Assert.That(actual.ConsumedUtf8Bytes, Is.EqualTo(expected.Tail));
        Assert.That(db.LastError?.Message, Is.EqualTo(expected.Error));
    }

    [Test]
    public void InvalidBindingReportsTheConnectionErrorAndValidBindingClearsIt()
    {
        using var native = new NativeDatabase();
        using var db = Database.Open(":memory:");
        using var statement = db.Prepare("SELECT ?1").Statement!;
        var expected = native.ObserveBindingErrors();
        Assert.That(statement.BindNull(0), Is.EqualTo((ResultCode)expected.Range));
        Assert.That(db.LastError?.Message, Is.EqualTo(expected.RangeMessage));
        Assert.That(statement.Bind(1, 42L), Is.EqualTo((ResultCode)expected.Success));
        Assert.That(db.LastError, Is.Null);
        Assert.That(statement.Step(), Is.EqualTo(ResultCode.Row));
        Assert.That(statement.BindNull(1), Is.EqualTo((ResultCode)expected.Busy));
        Assert.That(db.LastError?.Message, Is.EqualTo(expected.BusyMessage));
        Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
        Assert.That(statement.BindNull(1), Is.EqualTo(ResultCode.Ok));
        Assert.That(db.LastError, Is.Null);
    }
}
