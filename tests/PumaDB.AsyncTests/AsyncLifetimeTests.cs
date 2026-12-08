using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Async;
using PumaDB.Core;
using PumaDB.Platform;
using PumaDB.Storage;
using PumaDB.Values;

namespace PumaDB.AsyncTests;

[TestFixture, NonParallelizable]
public sealed class AsyncLifetimeTests
{
    [Test]
    public async Task CallbackSessionDisposalRejectionDoesNotAbandonReservation()
    {
        await using var db = await AsyncDatabase.OpenAsync(":memory:");
        AsyncSession? session = null;
        await using var registration = (await db.RegisterScalarAsync("dispose_session", 0, (context, _) =>
        {
            Assert.Throws<InvalidOperationException>(() => session!.DisposeAsync().GetAwaiter().GetResult());
            context.SetResult(7L);
        })).ThrowIfFailed()!;
        session = await db.BeginSessionAsync();
        Assert.That((await session.QueryAsync("SELECT dispose_session()"))[0][0].Integer, Is.EqualTo(7));
        await session.DisposeAsync();
        Assert.That((await db.QueryAsync("SELECT 1"))[0][0].Integer, Is.EqualTo(1));
    }

    [Test]
    public async Task ExplicitInterruptIsNotClearedByUnrelatedHandleCleanup()
    {
        await using var db = await AsyncDatabase.OpenAsync(":memory:");
        await using var active = (await db.PrepareAsync("SELECT 1 UNION ALL SELECT 2")).Value!.Statement!;
        var idle = (await db.PrepareAsync("SELECT 3")).Value!.Statement!;
        Assert.That((await active.StepAsync()).Code, Is.EqualTo(ResultCode.Row));
        db.Interrupt();
        await idle.DisposeAsync();
        var interrupted = await active.StepAsync();
        Assert.That(interrupted.Code, Is.EqualTo(ResultCode.Interrupt));
        Assert.That(interrupted.Cancellation, Is.EqualTo(CancellationObservation.None));
        (await active.ResetAsync()).ThrowIfFailed();
        Assert.That((await active.StepAsync()).Code, Is.EqualTo(ResultCode.Row));
    }

    [Test]
    public async Task DeferredCloseWaitsForLogicalTransactionEvenWithoutStatements()
    {
        await using var executor = new AsyncExecutor();
        var db = await AsyncDatabase.OpenAsync(":memory:", executor: executor);
        var transaction = await db.BeginTransactionAsync();
        var close = await db.CloseDeferredAsync();
        Assert.That(close.Completion.IsCompleted, Is.False);
        await transaction.DisposeAsync();
        await close.Completion.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.That(executor.GetStatistics().Connections, Is.Zero);
    }

    [Test]
    public async Task CallbackCloseRejectionDoesNotPoisonConnectionAdmission()
    {
        await using var db = await AsyncDatabase.OpenAsync(":memory:");
        await using var function = (await db.RegisterScalarAsync("close_attempt", 0, (context, _) =>
        { context.SetResult((long)db.TryCloseAsync().GetAwaiter().GetResult().Code); })).ThrowIfFailed()!;
        Assert.That((await db.QueryAsync("SELECT close_attempt()"))[0][0].Integer, Is.EqualTo((long)ResultCode.Misuse));
        await db.ExecuteAsync("CREATE TABLE still_open(x)");
    }

    [Test]
    public async Task OldCancellationCannotInterruptReusedStatement()
    {
        await using var db = await AsyncDatabase.OpenAsync(":memory:");
        await using var statement = (await db.PrepareAsync("SELECT 1 UNION ALL SELECT 2")).Value!.Statement!;
        using var old = new CancellationTokenSource();
        Assert.That((await statement.StepAsync(old.Token)).Code, Is.EqualTo(ResultCode.Row));
        (await statement.ResetAsync()).ThrowIfFailed();
        old.Cancel();
        Assert.That((await statement.StepAsync()).Value![0].Integer, Is.EqualTo(1));
        Assert.That((await statement.StepAsync()).Value![0].Integer, Is.EqualTo(2));
        Assert.That((await statement.StepAsync()).Code, Is.EqualTo(ResultCode.Done));
    }

    [Test]
    public async Task PrecancellingNextStepAbortsExistingReturningExecution()
    {
        await using var db = await AsyncDatabase.OpenAsync(":memory:");
        await db.ExecuteAsync("CREATE TABLE t(x)");
        await using var statement = (await db.PrepareAsync("INSERT INTO t VALUES(1),(2) RETURNING x")).Value!.Statement!;
        Assert.That((await statement.StepAsync()).Code, Is.EqualTo(ResultCode.Row));
        using var cancellation = new CancellationTokenSource(); cancellation.Cancel();
        Assert.That((await statement.StepAsync(cancellation.Token)).Code, Is.EqualTo(ResultCode.Interrupt));
        Assert.That((await db.QueryAsync("SELECT count(*) FROM t"))[0][0].Integer, Is.Zero);
    }

    [Test]
    public async Task CancellingReadStreamReleasesSnapshotAndPreservesOwnedRows()
    {
        await using var db = await AsyncDatabase.OpenAsync(":memory:");
        await db.ExecuteAsync("CREATE TABLE t(x); INSERT INTO t VALUES(1),(2),(3)");
        using var cancellation = new CancellationTokenSource();
        var iterator = db.StreamAsync("SELECT x FROM t", options: new() { BatchRows = 1 },
            cancellationToken: cancellation.Token).GetAsyncEnumerator();
        Assert.That(await iterator.MoveNextAsync(), Is.True);
        var row = iterator.Current;
        cancellation.Cancel();
        await iterator.DisposeAsync();
        Assert.That(row[0].Integer, Is.EqualTo(1));
        await db.ExecuteAsync("INSERT INTO t VALUES(4)");
    }

    [Test]
    public async Task BusyRetriesRetainEngineOriginAndReleaseAfterWriterFinishes()
    {
        var vfs = new MemoryVfs();
        await using var executor = new AsyncExecutor();
        var options = new DatabaseOptions { Vfs = vfs, Storage = new() { AutoCheckpointPages = 0 } };
        await using var first = await AsyncDatabase.OpenAsync("/busy", options, executor);
        await using var second = await AsyncDatabase.OpenAsync("/busy", options, executor);
        await first.ExecuteAsync("CREATE TABLE t(x)");
        await using var transaction = await first.BeginTransactionAsync(TransactionMode.Immediate);
        (await second.SetBusyTimeoutAsync(20)).ThrowIfFailed();
        var result = await second.TryExecuteAsync("INSERT INTO t VALUES(1)");
        Assert.That(result.Code, Is.EqualTo(ResultCode.Busy));
        Assert.That(result.Origin, Is.EqualTo(DiagnosticOrigin.Engine));
        using var entered = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        using var cancellation = new CancellationTokenSource();
        (await second.SetBusyHandlerAsync(_ =>
        {
            entered.Set();
            if (!release.Wait(TimeSpan.FromSeconds(10))) throw new TimeoutException();
            return true;
        })).ThrowIfFailed();
        var waiting = second.TryExecuteAsync("INSERT INTO t VALUES(9)", cancellationToken: cancellation.Token).AsTask();
        try
        {
            Assert.That(entered.Wait(TimeSpan.FromSeconds(10)), Is.True);
            cancellation.Cancel();
            Assert.That(waiting.IsCompleted, Is.False, "Cancellation drains the executing busy handler.");
        }
        finally { release.Set(); }
        var cancelledWait = await waiting;
        Assert.That(cancelledWait.Code, Is.EqualTo(ResultCode.Busy), "Preserve the engine's terminal busy result.");
        Assert.That(cancelledWait.Cancellation, Is.EqualTo(CancellationObservation.ObservedDuringExecution));
        Assert.That(cancelledWait.Origin, Is.EqualTo(DiagnosticOrigin.Engine));
        (await second.SetBusyHandlerAsync(null)).ThrowIfFailed();
        await transaction.RollbackAsync();
        await second.ExecuteAsync("INSERT INTO t VALUES(2)");
        Assert.That((await second.QueryAsync("SELECT x FROM t"))[0][0].Integer, Is.EqualTo(2));
    }

    [Test]
    public async Task OppositeBackupsFailAdmissionWithoutDeadlockAndCancellationDrains()
    {
        await using var executor = new AsyncExecutor();
        await using var source = await AsyncDatabase.OpenAsync(":memory:", executor: executor);
        await using var destination = await AsyncDatabase.OpenAsync(":memory:", executor: executor);
        await source.ExecuteAsync("CREATE TABLE t(x); INSERT INTO t VALUES(zeroblob(65536))");
        await using var backup = (await source.BeginBackupAsync(destination)).ThrowIfFailed()!;
        Assert.That((await destination.BeginBackupAsync(source)).Code, Is.EqualTo(ResultCode.Busy));
        Assert.That((await backup.StepAsync(1)).Code, Is.EqualTo(ResultCode.Ok));
        using var cancellation = new CancellationTokenSource(); cancellation.Cancel();
        Assert.That((await backup.StepAsync(1, cancellation.Token)).Code, Is.EqualTo(ResultCode.Interrupt));
        (await backup.FinishAsync()).ThrowIfFailed();
        Assert.That((await destination.QueryAsync("PRAGMA integrity_check"))[0][0].GetText(), Is.EqualTo("ok"));
        await source.BackupToAsync(destination);
        Assert.That((await destination.QueryAsync("SELECT length(x) FROM t"))[0][0].Integer, Is.EqualTo(65536));
    }

    [Test]
    public async Task InputBudgetsRejectBeforeCopyAndReconfigurationPreservesLimits()
    {
        await using var executor = new AsyncExecutor(new() { MaximumInputBytesPerConnection = 256 });
        await using var db = await AsyncDatabase.OpenAsync(":memory:", executor: executor);
        var oversized = await db.PrepareUtf8Async(new byte[1024]);
        Assert.That(oversized.Origin, Is.EqualTo(DiagnosticOrigin.SchedulerCapacity));
        Assert.That(executor.GetStatistics().RetainedInputBytes, Is.Zero);
        await using var statement = (await db.PrepareAsync("SELECT ?1")).Value!.Statement!;
        (await db.SetLimitAsync(LimitCategory.Length, 100)).ThrowIfFailed();
        Assert.That(statement.BindZeroBlob(1, 101), Is.EqualTo(ResultCode.TooBig));
        Assert.That(statement.Bind(1, 17L), Is.EqualTo(ResultCode.Ok));
        Assert.That((await statement.GetExpandedSqlAsync()).Value, Does.Contain("17"));
    }

    [TestCase("fts4"), TestCase("fts5")]
    public async Task FtsModulesRunOnWorkerAndKeepTheirMaintenanceSemantics(string module)
    {
        await using var db = await AsyncDatabase.OpenAsync(":memory:");
        await db.ExecuteAsync($"CREATE VIRTUAL TABLE docs USING {module}(body); INSERT INTO docs VALUES('quick brown fox'),('slow turtle')");
        Assert.That((await db.QueryAsync("SELECT rowid FROM docs WHERE docs MATCH 'quick'"))[0][0].Integer, Is.EqualTo(1));
        await db.ExecuteAsync("UPDATE docs SET body='fast fox' WHERE rowid=1");
        Assert.That((await db.QueryAsync("SELECT rowid FROM docs WHERE docs MATCH 'quick'")).Count, Is.Zero);
    }

    [Test]
    public async Task RtreeAndManagedCallbackRegistrationsRetainTheirContracts()
    {
        await using var db = await AsyncDatabase.OpenAsync(":memory:");
        await using var geometry = (await db.RegisterRtreeGeometryAsync("inside", (_, coordinates) => coordinates[0] <= 5)).ThrowIfFailed()!;
        await db.ExecuteAsync("CREATE VIRTUAL TABLE boxes USING rtree(id,x0,x1,y0,y1); INSERT INTO boxes VALUES(1,1,2,1,2),(2,10,11,10,11)");
        Assert.That((await db.QueryAsync("SELECT id FROM boxes WHERE id MATCH inside()"))[0][0].Integer, Is.EqualTo(1));
    }
}
