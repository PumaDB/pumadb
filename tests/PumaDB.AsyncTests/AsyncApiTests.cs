using System.Text;
using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Async;
using PumaDB.Core;
using PumaDB.Storage;
using PumaDB.Values;
using PumaDB.Tests.Native;

namespace PumaDB.AsyncTests;

[TestFixture, NonParallelizable]
public sealed class AsyncApiTests
{
    [Test]
    public async Task SessionReportsOwnershipBusyForAnOverlappingExecution()
    {
        await using var db = await AsyncDatabase.OpenAsync(":memory:");
        await using var session = await db.BeginSessionAsync();
        await using var first = (await session.PrepareAsync("SELECT 1 UNION ALL SELECT 2")).Value!.Statement!;
        await using var second = (await session.PrepareAsync("SELECT 3")).Value!.Statement!;
        Assert.That((await first.StepAsync()).Code, Is.EqualTo(ResultCode.Row));
        var rejected = await second.StepAsync();
        Assert.That(rejected.Code, Is.EqualTo(ResultCode.Busy));
        Assert.That(rejected.Origin, Is.EqualTo(DiagnosticOrigin.Ownership));
        Assert.That((await session.TryExecuteAsync("SELECT 4")).Origin, Is.EqualTo(DiagnosticOrigin.Ownership));
        (await first.ResetAsync()).ThrowIfFailed();
        Assert.That((await second.StepAsync()).Value![0].Integer, Is.EqualTo(3));
    }

    [Test]
    public async Task PreparedSqlBindingsRowsAndTailAreOwned()
    {
        await using var db = await AsyncDatabase.OpenAsync(":memory:");
        byte[] sql = Encoding.UTF8.GetBytes("SELECT ?1 AS v; SELECT 42;");
        string original = Encoding.UTF8.GetString(sql);
        var task = db.PrepareUtf8Async(sql);
        Array.Fill(sql, (byte)'x');
        var result = await task;
        var prepared = result.ThrowIfFailed()!;
        await using var statement = prepared.Statement!;
        Assert.That(prepared.ConsumedUtf8Bytes, Is.EqualTo(15));
        Assert.That(statement.Sql, Is.EqualTo(original));
        byte[] binding = Encoding.UTF8.GetBytes("café");
        Assert.That(statement.BindText(1, binding), Is.EqualTo(ResultCode.Ok));
        Array.Fill(binding, (byte)'x');
        var row = (await statement.StepAsync()).ThrowIfFailed()!;
        Assert.That(row[0].GetText(), Is.EqualTo("café"));
        Assert.That(statement.Bind(1, 1L), Is.EqualTo(ResultCode.Misuse));
        (await statement.ResetAsync()).ThrowIfFailed();
        Assert.That(row[0].GetText(), Is.EqualTo("café"));
        Assert.That(statement.Bind(1, 7L), Is.EqualTo(ResultCode.Ok));
        Assert.That((await statement.StepAsync()).Value![0].Integer, Is.EqualTo(7));
    }

    [Test]
    public async Task SessionsPreventTransactionInterleavingAndSavepointsWork()
    {
        await using var db = await AsyncDatabase.OpenAsync(":memory:");
        await db.ExecuteAsync("CREATE TABLE t(id INTEGER PRIMARY KEY,v TEXT)");
        await using (var transaction = await db.BeginTransactionAsync(TransactionMode.Immediate))
        {
            await transaction.ExecuteAsync("INSERT INTO t VALUES(1,'keep')");
            var outsider = await db.TryExecuteAsync("INSERT INTO t VALUES(2,'outside')");
            Assert.That(outsider.Code, Is.EqualTo(ResultCode.Busy));
            Assert.That(outsider.Origin, Is.EqualTo(DiagnosticOrigin.Ownership));
            await transaction.SavepointAsync("quoted \" name");
            await transaction.ExecuteAsync("INSERT INTO t VALUES(3,'undo')");
            await transaction.RollbackToAsync("quoted \" name");
            await transaction.ReleaseSavepointAsync("quoted \" name");
            var commit = await transaction.TryCommitAsync();
            Assert.That(commit.Code, Is.EqualTo(ResultCode.Ok));
            Assert.That(commit.Snapshot.AutoCommit, Is.True);
        }
        Assert.That((await db.QueryAsync("SELECT v FROM t"))[0][0].GetText(), Is.EqualTo("keep"));
        await using (var transaction = await db.BeginTransactionAsync())
            await transaction.ExecuteAsync("INSERT INTO t VALUES(4,'rollback')");
        Assert.That((await db.QueryAsync("SELECT count(*) FROM t"))[0][0].Integer, Is.EqualTo(1));
    }

    [TestCase("CREATE TABLE should_not_exist(x); /* comment */ BEGIN")]
    [TestCase("CREATE TABLE should_not_exist(x); SAVEPOINT s")]
    public async Task UnscopedTransactionScriptsAreRejectedBeforeAnyEffects(string sql)
    {
        await using var db = await AsyncDatabase.OpenAsync(":memory:");
        Assert.That((await db.TryExecuteAsync(sql)).Code, Is.EqualTo(ResultCode.Misuse));
        Assert.That((await db.QueryAsync("SELECT count(*) FROM sqlite_schema"))[0][0].Integer, Is.Zero);
        await using var session = await db.BeginSessionAsync();
        await session.ExecuteAsync("BEGIN; CREATE TABLE t(x); COMMIT");
    }

    [Test]
    public async Task StreamingOwnsRowsAndReleasesReservationOnEarlyDisposal()
    {
        await using var db = await AsyncDatabase.OpenAsync(":memory:");
        await db.ExecuteAsync("CREATE TABLE t(x); INSERT INTO t VALUES('a'),('b'),('c')");
        OwnedRow? retained = null;
        await foreach (var row in db.StreamAsync("SELECT x FROM t", options: new() { BatchRows = 1 }))
        {
            retained = row;
            Assert.That((await db.TryExecuteAsync("SELECT 1")).Code, Is.EqualTo(ResultCode.Busy));
            break;
        }
        Assert.That(retained![0].GetText(), Is.EqualTo("a"));
        await db.ExecuteAsync("INSERT INTO t VALUES('d')");
        Assert.That((await db.QueryAsync("SELECT count(*) FROM t"))[0][0].Integer, Is.EqualTo(4));
    }

    [Test]
    public async Task NormalReturningDisposalCommitsButExplicitTransactionDisposalRollsBack()
    {
        await using var db = await AsyncDatabase.OpenAsync(":memory:");
        await db.ExecuteAsync("CREATE TABLE t(x)");
        await using (var statement = (await db.PrepareAsync("INSERT INTO t VALUES(1),(2) RETURNING x")).Value!.Statement!)
            Assert.That((await statement.StepAsync()).Code, Is.EqualTo(ResultCode.Row));
        Assert.That((await db.QueryAsync("SELECT count(*) FROM t"))[0][0].Integer, Is.EqualTo(2));
        await using (var tx = await db.BeginTransactionAsync())
        {
            var statement = (await tx.PrepareAsync("INSERT INTO t VALUES(3) RETURNING x")).Value!.Statement!;
            Assert.That((await statement.StepAsync()).Code, Is.EqualTo(ResultCode.Row));
        }
        Assert.That((await db.QueryAsync("SELECT count(*) FROM t"))[0][0].Integer, Is.EqualTo(2));
    }

    [Test]
    public async Task StrictAndDeferredCloseKeepChildLifetimeContracts()
    {
        var db = await AsyncDatabase.OpenAsync(":memory:");
        var statement = (await db.PrepareAsync("SELECT 7")).Value!.Statement!;
        Assert.That((await db.TryCloseAsync()).Code, Is.EqualTo(ResultCode.Busy));
        var receipt = await db.CloseDeferredAsync();
        Assert.That(receipt.Completion.IsCompleted, Is.False);
        Assert.That((await db.PrepareAsync("SELECT 1")).Code, Is.EqualTo(ResultCode.Misuse));
        Assert.That((await statement.StepAsync()).Value![0].Integer, Is.EqualTo(7));
        await statement.DisposeAsync();
        await receipt.Completion.WaitAsync(TimeSpan.FromSeconds(10));
        await db.DisposeAsync();
        await statement.DisposeAsync();
    }

    [Test]
    public async Task BlobImagesBackupAndCheckpointPreserveNativeReadableContent()
    {
        await using var executor = new AsyncExecutor();
        await using var db = await AsyncDatabase.OpenAsync(":memory:", executor: executor);
        await db.ExecuteAsync("CREATE TABLE t(id INTEGER PRIMARY KEY,b BLOB); INSERT INTO t VALUES(1,zeroblob(4096)),(2,zeroblob(4096))");
        byte[] bytes = Enumerable.Range(0, 4096).Select(i => (byte)i).ToArray();
        await using (var blob = (await db.OpenBlobAsync("t", "b", 1, writable: true)).ThrowIfFailed()!)
            (await blob.WriteAsync(0, bytes)).ThrowIfFailed();
        await using (var blob = (await db.OpenBlobAsync("t", "b", 1)).ThrowIfFailed()!)
        {
            var read = new byte[bytes.Length];
            (await blob.ReadAsync(0, read)).ThrowIfFailed();
            Assert.That(read, Is.EqualTo(bytes));
            (await blob.ReopenAsync(2)).ThrowIfFailed();
            (await blob.ReadAsync(0, read)).ThrowIfFailed();
            Assert.That(read, Is.All.Zero);
        }
        await using var destination = await AsyncDatabase.OpenAsync(":memory:", executor: executor);
        await db.BackupToAsync(destination, pagesPerStep: 1);
        var image = (await destination.SerializeAsync()).ThrowIfFailed()!;
        await using var restored = await AsyncDatabase.DeserializeAsync(image, executor: executor);
        Assert.That((await restored.QueryAsync("SELECT b FROM t"))[0][0].Bytes.ToArray(), Is.EqualTo(bytes));
        string path = Path.Combine(Path.GetTempPath(), "pumadb-async-" + Guid.NewGuid() + ".db");
        try
        {
            File.WriteAllBytes(path, image);
            using var native = new NativeDatabase(path);
            Assert.That(native.Query("PRAGMA integrity_check").Rows[0][0].Text, Is.EqualTo("ok"));
            Assert.That(native.Query("SELECT b FROM t").Rows[0][0].Blob, Is.EqualTo(bytes));
        }
        finally { foreach (string suffix in new[] { "", "-wal", "-shm" }) File.Delete(path + suffix); }
    }

    [TestCase("SELECT 7, 'café', x'0080ff', NULL, 1.25")]
    [TestCase("WITH t(x) AS (VALUES(3),(1),(2)) SELECT x,sum(x) OVER(ORDER BY x) FROM t ORDER BY x")]
    [TestCase("SELECT json_extract('{\"a\":[1,2]}','$.a[1]'),median(x) FROM (SELECT 1 x UNION ALL SELECT 3)")]
    public async Task QueryMatchesSyncAndNative(string sql)
    {
        await using var db = await AsyncDatabase.OpenAsync(":memory:");
        using var sync = Database.Open(":memory:");
        using var native = new NativeDatabase();
        var asyncRows = await db.QueryAsync(sql);
        var syncRows = sync.Query(sql);
        var expected = native.Query(sql);
        Assert.That(expected.ResultCode, Is.Zero);
        Assert.That(asyncRows.Count, Is.EqualTo(expected.Rows.Length));
        for (int i = 0; i < asyncRows.Count; i++)
        for (int j = 0; j < asyncRows[i].Count; j++)
        {
            Assert.That(asyncRows[i][j].Type, Is.EqualTo(syncRows[i][j].Type));
            Assert.That(asyncRows[i][j].Bytes.ToArray(), Is.EqualTo(syncRows[i][j].Bytes.ToArray()));
            Assert.That(asyncRows[i][j].ToReal(), Is.EqualTo(syncRows[i][j].ToReal()));
            var actual = asyncRows[i][j]; var oracle = expected.Rows[i][j];
            Assert.That(actual.Type switch
            {
                StorageClass.Integer => actual.Integer == oracle.Integer,
                StorageClass.Real => actual.Real == oracle.Real,
                StorageClass.Text => actual.GetText() == oracle.Text,
                StorageClass.Blob => actual.Bytes.SequenceEqual(oracle.Blob),
                _ => oracle.StorageClass == 5
            }, Is.True);
        }
    }

    [Test]
    public async Task DiagnosticsRemainBoundToTheirOperation()
    {
        await using var db = await AsyncDatabase.OpenAsync(":memory:");
        await db.ExecuteAsync("CREATE TABLE t(x UNIQUE); INSERT INTO t VALUES(1)");
        var failed = await db.TryExecuteAsync("INSERT INTO t VALUES(1)");
        await db.ExecuteAsync("INSERT INTO t VALUES(2)");
        Assert.That(failed.Code, Is.EqualTo(ResultCode.ConstraintUnique));
        Assert.That(failed.Error!.Value.Message, Does.Contain("UNIQUE"));
        Assert.That(failed.Snapshot.TotalChanges, Is.EqualTo(1));
    }

    [Test]
    public async Task QueryBudgetAndEmptySqlAreHandled()
    {
        await using var db = await AsyncDatabase.OpenAsync(":memory:");
        Assert.That((await db.PrepareAsync(" -- empty")).Value!.Statement, Is.Null);
        Assert.ThrowsAsync<AsyncDatabaseException>(async () => await db.QueryAsync("SELECT zeroblob(1024)", maximumResultBytes: 100));
        Assert.That((await db.QueryAsync("SELECT 1"))[0][0].Integer, Is.EqualTo(1));
    }
}
