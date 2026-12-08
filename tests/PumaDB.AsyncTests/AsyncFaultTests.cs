using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Async;
using PumaDB.Core;
using PumaDB.Platform;
using PumaDB.Storage;
using PumaDB.Tests.Native;

namespace PumaDB.AsyncTests;

[TestFixture, NonParallelizable]
public sealed class AsyncFaultTests
{
    private static DatabaseOptions Options(MemoryVfs vfs, Durability durability, Action<string>? observer = null)
        => new() { Vfs = vfs, Storage = new() { Durability = durability, PageSize = 512, CachePages = 4,
            AutoCheckpointPages = 0, CheckpointOnClose = false, Observer = observer } };

    [TestCase(Durability.Normal), TestCase(Durability.Full)]
    public async Task PostPublicationErrorsRetainCommitOutcome(Durability durability)
    {
        var vfs = new MemoryVfs(); bool armed = false;
        await using var db = await AsyncDatabase.OpenAsync("/outcome", Options(vfs, durability, point =>
        { if (armed && point == "commit-published") { armed = false; throw new VfsException((int)ResultCode.IoError, 5, "after publication"); } }));
        await db.ExecuteAsync("CREATE TABLE t(x)"); armed = true;
        var result = await db.TryExecuteAsync("INSERT INTO t VALUES(1)");
        Assert.That(result.Code, Is.EqualTo(ResultCode.IoError));
        Assert.That(result.Effects.Publications.Any(p => p.State == PublicationState.Published), Is.True);
        Assert.That((await db.QueryAsync("SELECT count(*) FROM t"))[0][0].Integer, Is.EqualTo(1));
    }

    [TestCase(Durability.Normal), TestCase(Durability.Full)]
    public async Task LateCancellationCannotClaimRollbackOfPublishedCommit(Durability durability)
    {
        var vfs = new MemoryVfs(); bool armed = false;
        using var cancellation = new CancellationTokenSource();
        await using var db = await AsyncDatabase.OpenAsync("/late", Options(vfs, durability, point =>
        { if (armed && point == "commit-published") { armed = false; cancellation.Cancel(); } }));
        await db.ExecuteAsync("CREATE TABLE t(x)"); armed = true;
        var result = await db.TryExecuteAsync("INSERT INTO t VALUES(1)", cancellationToken: cancellation.Token);
        Assert.That(result.Effects.MayHaveCommitted, Is.True);
        Assert.That(result.Code, Is.EqualTo(ResultCode.Ok));
        Assert.That(result.Cancellation, Is.EqualTo(CancellationObservation.TooLate));
        Assert.That((await db.QueryAsync("SELECT count(*) FROM t"))[0][0].Integer, Is.EqualTo(1));
    }

    [TestCase(Durability.Normal), TestCase(Durability.Full)]
    public async Task CancellationOfLaterStatementReportsEarlierCommit(Durability durability)
    {
        var vfs = new MemoryVfs();
        using var cancellation = new CancellationTokenSource();
        await using var db = await AsyncDatabase.OpenAsync("/partial", Options(vfs, durability));
        await db.ExecuteAsync("CREATE TABLE t(x)");
        await using var registration = (await db.RegisterScalarAsync("cancel", 0, (context, _) =>
        { cancellation.Cancel(); context.SetResult(1L); })).ThrowIfFailed()!;
        var result = await db.TryExecuteAsync("INSERT INTO t VALUES(1); SELECT cancel(); INSERT INTO t VALUES(2)",
            cancellationToken: cancellation.Token);
        Assert.That(result.Code, Is.EqualTo(ResultCode.Interrupt));
        Assert.That(result.Effects.CompletedStatements, Is.EqualTo(1));
        Assert.That(result.Effects.MayHaveCommitted, Is.True);
        Assert.Throws<AsyncDatabaseException>(() => result.ThrowIfFailed());
        Assert.That((await db.QueryAsync("SELECT count(*) FROM t"))[0][0].Integer, Is.EqualTo(1));
    }

    [TestCase(Durability.Normal), TestCase(Durability.Full)]
    public async Task CancellingPausedReturningAbortsBeforeFinalization(Durability durability)
    {
        var vfs = new MemoryVfs();
        await using var db = await AsyncDatabase.OpenAsync("/returning", Options(vfs, durability));
        await db.ExecuteAsync("CREATE TABLE t(x)");
        using var cancellation = new CancellationTokenSource();
        await using var statement = (await db.PrepareAsync("INSERT INTO t VALUES(1),(2) RETURNING x")).Value!.Statement!;
        Assert.That((await statement.StepAsync(cancellation.Token)).Code, Is.EqualTo(ResultCode.Row));
        cancellation.Cancel();
        await statement.AbortAsync();
        Assert.That((await db.QueryAsync("SELECT count(*) FROM t"))[0][0].Integer, Is.Zero);
        (await statement.ResetAsync()).ThrowIfFailed();
        Assert.That((await statement.StepAsync()).Code, Is.EqualTo(ResultCode.Row));
        (await statement.ResetAsync()).ThrowIfFailed();
        Assert.That((await db.QueryAsync("SELECT count(*) FROM t"))[0][0].Integer, Is.EqualTo(2));
    }

    [TestCase(Durability.Normal), TestCase(Durability.Full)]
    public async Task CancellingCheckpointLeavesValidRecoverableBackfill(Durability durability)
    {
        var vfs = new MemoryVfs(); bool armed = false;
        using var cancellation = new CancellationTokenSource();
        await using var db = await AsyncDatabase.OpenAsync("/checkpoint", Options(vfs, durability, point =>
        { if (armed && point == "checkpoint-page-written") { armed = false; cancellation.Cancel(); } }));
        await db.ExecuteAsync("CREATE TABLE t(x); INSERT INTO t VALUES(zeroblob(16000))");
        armed = true;
        var result = await db.CheckpointAsync(cancellationToken: cancellation.Token);
        Assert.That(result.Code, Is.EqualTo(ResultCode.Interrupt));
        (await db.CheckpointAsync(CheckpointMode.Truncate)).ThrowIfFailed();
        Assert.That((await db.QueryAsync("PRAGMA integrity_check"))[0][0].GetText(), Is.EqualTo("ok"));
        Assert.That((await db.QueryAsync("SELECT length(x) FROM t"))[0][0].Integer, Is.EqualTo(16000));
    }

    [TestCase(Durability.Normal, false), TestCase(Durability.Normal, true)]
    [TestCase(Durability.Full, false), TestCase(Durability.Full, true)]
    public async Task FailedWritesAndSyncHaveOwnedErrorsAndRecoverableFiles(Durability durability, bool after)
    {
        foreach (var operation in new[] { VfsOperationKind.Write, VfsOperationKind.Sync })
        {
            if (operation == VfsOperationKind.Sync && durability == Durability.Normal) continue;
            var vfs = new MemoryVfs();
            var options = Options(vfs, durability);
            await using var db = await AsyncDatabase.OpenAsync("/fault", options);
            await db.ExecuteAsync("CREATE TABLE t(x); INSERT INTO t VALUES(1)");
            (await db.CheckpointAsync(CheckpointMode.Truncate)).ThrowIfFailed();
            vfs.EnqueueFault(new(operation, After: after, Path: "/fault-wal", NativeError: 5));
            var result = await db.TryExecuteAsync("INSERT INTO t VALUES(2)");
            Assert.That((int)result.Code & 255, Is.EqualTo((int)ResultCode.IoError));
            Assert.That(result.Error!.Value.NativeError, Is.EqualTo(5));
            Assert.That(result.Effects.Publications.Any(p => p.State == PublicationState.Indeterminate), Is.True);
            vfs.ClearFaults();
            Assert.That((await db.QueryAsync("PRAGMA integrity_check"))[0][0].GetText(), Is.EqualTo("ok"));
            await db.ExecuteAsync("INSERT INTO t VALUES(3)");
            Assert.That((await db.QueryAsync("SELECT count(*) FROM t WHERE x=3"))[0][0].Integer, Is.EqualTo(1));
        }
    }

    [TestCase(Durability.Normal), TestCase(Durability.Full)]
    public async Task AttachedSchemaCommitReportsEachPublishedFile(Durability durability)
    {
        var vfs = new MemoryVfs();
        await using var db = await AsyncDatabase.OpenAsync("/attached", Options(vfs, durability));
        await db.ExecuteAsync("ATTACH '/aux' AS aux; CREATE TABLE main.t(x); CREATE TABLE aux.t(x)");
        await using var transaction = await db.BeginTransactionAsync();
        await transaction.ExecuteAsync("INSERT INTO main.t VALUES(1); INSERT INTO aux.t VALUES(2)");
        var commit = await transaction.TryCommitAsync();
        commit.ThrowIfFailed();
        Assert.That(commit.Effects.Publications.Where(p => p.State == PublicationState.Published).Select(p => p.Schema),
            Is.EquivalentTo(new[] { "main", "aux" }));
        Assert.That(commit.Snapshot.AutoCommit, Is.True);
        Assert.That((await db.QueryAsync("SELECT x FROM main.t UNION ALL SELECT x FROM aux.t ORDER BY x"))
            .Select(row => row[0].Integer), Is.EqualTo(new long[] { 1, 2 }));
    }

    [TestCase(Durability.Normal), TestCase(Durability.Full)]
    public async Task ShortReadsAndTornCheckpointWritesRemainRetryable(Durability durability)
    {
        foreach (bool reading in new[] { true, false })
        {
            var vfs = new MemoryVfs();
            await using var db = await AsyncDatabase.OpenAsync("/partial-io", Options(vfs, durability));
            await db.ExecuteAsync("CREATE TABLE t(x); INSERT INTO t VALUES(zeroblob(16000))");
            vfs.EnqueueFault(new(reading ? VfsOperationKind.Read : VfsOperationKind.Write,
                reading ? VfsFaultKind.ShortRead : VfsFaultKind.TornWrite, ByteCount: 17,
                Path: reading ? "/partial-io-wal" : "/partial-io"));
            var failure = await db.CheckpointAsync(CheckpointMode.Truncate);
            Assert.That(failure.Code, Is.EqualTo(reading ? ResultCode.IoErrorShortRead : ResultCode.IoError));
            Assert.That(failure.Error, Is.Not.Null);
            vfs.ClearFaults();
            (await db.CheckpointAsync(CheckpointMode.Truncate)).ThrowIfFailed();
            Assert.That((await db.QueryAsync("PRAGMA integrity_check"))[0][0].GetText(), Is.EqualTo("ok"));
            Assert.That((await db.QueryAsync("SELECT length(x) FROM t"))[0][0].Integer, Is.EqualTo(16000));
            Assert.That(failure.Error!.Value.Code, Is.EqualTo(failure.Code), "Later requests must not replace the captured error.");
        }
    }

    [TestCase(Durability.Normal), TestCase(Durability.Full)]
    public async Task AsyncCommitAndCheckpointSurviveModelledCrashAndNativeReopen(Durability durability)
    {
        var vfs = new MemoryVfs(); var options = Options(vfs, durability);
        var db = await AsyncDatabase.OpenAsync("/crash", options);
        await db.ExecuteAsync("CREATE TABLE t(x); INSERT INTO t VALUES(1)");
        (await db.CheckpointAsync()).ThrowIfFailed();
        await db.ExecuteAsync("INSERT INTO t VALUES(2)");
        vfs.Crash();
        try { await db.DisposeAsync(); } catch (Exception error) when (error is AsyncDatabaseException or IOException) { }
        await using var recovered = await AsyncDatabase.OpenAsync("/crash", options);
        long count = (await recovered.QueryAsync("SELECT count(*) FROM t"))[0][0].Integer;
        Assert.That(count, durability == Durability.Full ? Is.EqualTo(2) : Is.InRange(1, 2));
        Assert.That((await recovered.QueryAsync("PRAGMA integrity_check"))[0][0].GetText(), Is.EqualTo("ok"));
        string path = Path.Combine(Path.GetTempPath(), "pumadb-async-recovery-" + Guid.NewGuid() + ".db");
        try
        {
            File.WriteAllBytes(path, (await recovered.SerializeAsync()).ThrowIfFailed()!);
            using var native = new NativeDatabase(path);
            Assert.That(native.Query("SELECT count(*) FROM t").Rows[0][0].Integer, Is.EqualTo(count));
            Assert.That(native.Query("PRAGMA integrity_check").Rows[0][0].Text, Is.EqualTo("ok"));
        }
        finally { foreach (string suffix in new[] { "", "-wal", "-shm" }) File.Delete(path + suffix); }
    }
}
