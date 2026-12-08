using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Async;
using PumaDB.Core;
using PumaDB.Values;

namespace PumaDB.AsyncTests;

[TestFixture, NonParallelizable]
public sealed class AsyncConcurrencyTests
{
    [Test]
    public async Task PrecancelledOperationsCompleteSynchronouslyWithoutOpening()
    {
        using var cancellation = new CancellationTokenSource(); cancellation.Cancel();
        var request = AsyncDatabase.TryOpenAsync("/does/not/exist", cancellationToken: cancellation.Token);
        Assert.That(request.IsCompletedSuccessfully, Is.True);
        var result = await request;
        Assert.That(result.Code, Is.EqualTo(ResultCode.Interrupt));
        Assert.That(result.Cancellation, Is.EqualTo(CancellationObservation.NotStarted));
    }

    [Test]
    public async Task QueueSaturationCancellationAndCleanupAreBounded()
    {
        await using var executor = new AsyncExecutor(new() { WorkerCount = 1, MaximumRequestsPerConnection = 2 });
        await using var db = await AsyncDatabase.OpenAsync(":memory:", executor: executor);
        using var entered = new ManualResetEventSlim(); using var release = new ManualResetEventSlim();
        await using var registration = (await db.RegisterScalarAsync("pause", 0, (context, _) =>
        { entered.Set(); if (!release.Wait(TimeSpan.FromSeconds(10))) throw new TimeoutException(); context.SetResult(SqlValue.FromInteger(1)); })).ThrowIfFailed()!;
        var active = db.QueryAsync("SELECT pause()");
        try
        {
            Assert.That(entered.Wait(TimeSpan.FromSeconds(10)), Is.True);
            Assert.That(active.IsCompleted, Is.False);
            using var cancellation = new CancellationTokenSource();
            var queued = db.TryExecuteAsync("CREATE TABLE forbidden(x)", cancellationToken: cancellation.Token);
            var rejected = await db.TryExecuteAsync("SELECT 2");
            Assert.That(rejected.Code, Is.EqualTo(ResultCode.Busy));
            Assert.That(rejected.Origin, Is.EqualTo(DiagnosticOrigin.SchedulerCapacity));
            cancellation.Cancel();
            Assert.That((await queued).Cancellation, Is.EqualTo(CancellationObservation.NotStarted));
            Assert.That(executor.GetStatistics().OutstandingRequests, Is.EqualTo(1));
        }
        finally { release.Set(); }
        await active;
        Assert.That((await db.QueryAsync("SELECT count(*) FROM sqlite_schema WHERE name='forbidden'"))[0][0].Integer, Is.Zero);
    }

    [Test]
    public async Task ActiveCancellationWaitsForCallbackAndConnectionCanBeReused()
    {
        await using var db = await AsyncDatabase.OpenAsync(":memory:");
        using var entered = new ManualResetEventSlim(); using var release = new ManualResetEventSlim();
        await using var registration = (await db.RegisterScalarAsync("pause", 0, (context, _) =>
        { entered.Set(); if (!release.Wait(TimeSpan.FromSeconds(10))) throw new TimeoutException(); context.SetResult(SqlValue.FromInteger(1)); })).ThrowIfFailed()!;
        using var cancellation = new CancellationTokenSource();
        var request = db.TryExecuteAsync("SELECT pause()", cancellationToken: cancellation.Token).AsTask();
        try
        {
            Assert.That(entered.Wait(TimeSpan.FromSeconds(10)), Is.True);
            cancellation.Cancel();
            Assert.That(request.IsCompleted, Is.False, "Completion must wait for the callback and cleanup.");
        }
        finally { release.Set(); }
        var result = await request;
        Assert.That(result.Code, Is.EqualTo(ResultCode.Interrupt));
        Assert.That(result.Cancellation, Is.EqualTo(CancellationObservation.ObservedDuringExecution));
        Assert.That((await db.QueryAsync("SELECT 42"))[0][0].Integer, Is.EqualTo(42));
    }

    [Test]
    public async Task RawCallbackHandlesRejectEscapedUseAndAsyncReentryFailsFast()
    {
        await using var db = await AsyncDatabase.OpenAsync(":memory:");
        Database? raw = null; Statement? child = null;
        ResultCode callbackCode = ResultCode.Ok;
        await using var registration = (await db.RegisterScalarAsync("nested", 0, (context, _) =>
        {
            raw = context.Database;
            child = raw.Prepare("SELECT 11").Statement!;
            Assert.That(child.Step(), Is.EqualTo(ResultCode.Row));
            context.SetResult(child.CopyValue(0));
            callbackCode = db.TryExecuteAsync("SELECT 99").GetAwaiter().GetResult().Code;
            child.FinalizeStatement();
        })).ThrowIfFailed()!;
        Assert.That((await db.QueryAsync("SELECT nested()"))[0][0].Integer, Is.EqualTo(11));
        Assert.That(callbackCode, Is.EqualTo(ResultCode.Misuse));
        Assert.Throws<EngineException>(() => raw!.Prepare("SELECT 1"));
        Assert.Throws<EngineException>(() => raw!.Limits.Set(LimitCategory.Length, 100));
        Assert.Throws<EngineException>(() => child!.Step());
    }

    [Test]
    public async Task MultipleConnectionsShareWorkersAndSameConnectionRequestsStayOrdered()
    {
        await using var executor = new AsyncExecutor(new() { WorkerCount = 2, MaximumRequestsPerConnection = 32, MaximumRequests = 256 });
        var databases = new List<AsyncDatabase>();
        try
        {
            for (int i = 0; i < 8; i++) databases.Add(await AsyncDatabase.OpenAsync(":memory:", executor: executor));
            await Task.WhenAll(databases.Select(async db =>
            {
                await db.ExecuteAsync("CREATE TABLE t(x)");
                var writes = Enumerable.Range(0, 24).Select(i => db.ExecuteAsync("INSERT INTO t VALUES(" + i + ")")).ToArray();
                await Task.WhenAll(writes);
                var rows = await db.QueryAsync("SELECT x FROM t ORDER BY rowid");
                Assert.That(rows.Select(row => row[0].Integer), Is.EqualTo(Enumerable.Range(0, 24).Select(i => (long)i)));
            }));
            Assert.That(executor.GetStatistics().Workers, Is.EqualTo(2));
        }
        finally { foreach (var db in databases) await db.DisposeAsync(); }
        Assert.That(executor.GetStatistics().Connections, Is.Zero);
    }
}
