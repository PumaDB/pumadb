using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Async;
using PumaDB.Core;
using PumaDB.Platform;
using PumaDB.Storage;
using PumaDB.Values;

namespace PumaDB.AsyncTests;

[TestFixture, NonParallelizable]
public sealed class AsyncIoTests
{
    [TestCase(false), TestCase(true)]
    public async Task CancellationDrainsBlockedStorageCallBeforeCompletion(bool writing)
    {
        var vfs = new BlockingVfs(new MemoryVfs());
        var options = new DatabaseOptions { Vfs = vfs, Storage = new() { CachePages = 2, AutoCheckpointPages = 0, CheckpointOnClose = false } };
        await using var db = await AsyncDatabase.OpenAsync("/blocking", options);
        await db.ExecuteAsync("CREATE TABLE t(x); INSERT INTO t VALUES(zeroblob(131072))");
        using var entered = new ManualResetEventSlim(); using var release = new ManualResetEventSlim();
        void Block() { entered.Set(); if (!release.Wait(TimeSpan.FromSeconds(10))) throw new TimeoutException(); }
        using var cancellation = new CancellationTokenSource();
        if (writing) vfs.BeforeWrite = Block; else vfs.BeforeRead = Block;
        var request = db.TryExecuteAsync(writing ? "INSERT INTO t VALUES(zeroblob(131072))" : "SELECT x FROM t",
            cancellationToken: cancellation.Token).AsTask();
        try
        {
            Assert.That(entered.Wait(TimeSpan.FromSeconds(10)), Is.True);
            cancellation.Cancel();
            Assert.That(request.IsCompleted, Is.False);
        }
        finally { vfs.BeforeRead = null; vfs.BeforeWrite = null; release.Set(); }
        var result = await request;
        Assert.That(result.Code, Is.EqualTo(ResultCode.Interrupt));
        Assert.That((await db.QueryAsync("SELECT count(*) FROM t"))[0][0].Integer, Is.EqualTo(1));
        Assert.That((await db.QueryAsync("PRAGMA integrity_check"))[0][0].GetText(), Is.EqualTo("ok"));
    }

    [Test]
    public async Task CpuCancellationAndExecutorReuseHaveNoStaleInterrupt()
    {
        await using var db = await AsyncDatabase.OpenAsync(":memory:");
        using var cancellation = new CancellationTokenSource();
        int ticks = 0;
        (await db.SetProgressHandlerAsync(1, () => { if (++ticks == 40) cancellation.Cancel(); return false; })).ThrowIfFailed();
        var result = await db.TryExecuteAsync("WITH RECURSIVE c(x) AS (VALUES(1) UNION ALL SELECT x+1 FROM c WHERE x<100000) SELECT sum(x) FROM c",
            cancellationToken: cancellation.Token);
        Assert.That(result.Code, Is.EqualTo(ResultCode.Interrupt));
        (await db.SetProgressHandlerAsync(0, null)).ThrowIfFailed();
        Assert.That((await db.QueryAsync("SELECT 42"))[0][0].Integer, Is.EqualTo(42));
    }

    [Test]
    public async Task PreparedBatchesPreserveBindingsAndPartialCommitDiagnostics()
    {
        await using var db = await AsyncDatabase.OpenAsync(":memory:");
        await db.ExecuteAsync("CREATE TABLE t(x UNIQUE)");
        await using var insert = (await db.PrepareAsync("INSERT INTO t VALUES(?1) RETURNING x")).Value!.Statement!;
        var result = await insert.RunBatchAsync([[SqlValue.FromInteger(1)], [SqlValue.FromInteger(2)], [SqlValue.FromInteger(1)]]);
        Assert.That(result.Code, Is.EqualTo(ResultCode.ConstraintUnique));
        Assert.That(result.Effects.CompletedStatements, Is.EqualTo(2));
        Assert.That(result.Effects.MayHaveCommitted, Is.True);
        Assert.That((await db.QueryAsync("SELECT count(*) FROM t"))[0][0].Integer, Is.EqualTo(2));
        (await insert.ResetAsync()).ThrowIfFailed();
        var next = await insert.RunAsync([SqlValue.FromInteger(3)]);
        Assert.That(next.Value![0][0].Integer, Is.EqualTo(3));
    }

    [Test]
    public async Task InvalidOpenDoesNotLeakExecutorOwnership()
    {
        await using var executor = new AsyncExecutor();
        Assert.ThrowsAsync<ArgumentOutOfRangeException>(async () => await AsyncDatabase.OpenAsync(":memory:",
            new() { Storage = new() { PageSize = 123 } }, executor));
        Assert.That(executor.GetStatistics().Connections, Is.Zero);
    }
}
