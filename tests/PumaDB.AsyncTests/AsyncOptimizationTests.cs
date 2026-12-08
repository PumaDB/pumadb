using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Async;
using PumaDB.Core;
using PumaDB.Values;

namespace PumaDB.AsyncTests;

[TestFixture, NonParallelizable]
public sealed class AsyncOptimizationTests
{
    [Test]
    public async Task PreparedBatchCancellationReportsEarlierCommitsAndAllowsReset()
    {
        await using var db = await AsyncDatabase.OpenAsync(":memory:");
        await db.ExecuteAsync("CREATE TABLE t(x)");
        using var cancellation = new CancellationTokenSource();
        await using var function = (await db.RegisterScalarAsync("cancel_set", 1, (context, arguments) =>
        {
            if (arguments[0].Integer == 2) cancellation.Cancel();
            context.SetResult(arguments[0]);
        })).ThrowIfFailed()!;
        await using var statement = (await db.PrepareAsync("INSERT INTO t VALUES(cancel_set(?1)) RETURNING x"))
            .ThrowIfFailed()!.Statement!;
        var result = await statement.RunBatchAsync([[SqlValue.FromInteger(1)], [SqlValue.FromInteger(2)], [SqlValue.FromInteger(3)]],
            cancellationToken: cancellation.Token);
        Assert.That(result.Code, Is.EqualTo(ResultCode.Interrupt));
        Assert.That(result.Effects.CompletedStatements, Is.EqualTo(1));
        Assert.That(result.Effects.MayHaveCommitted, Is.True);
        Assert.That((await db.QueryAsync("SELECT x FROM t")).Select(row => row[0].Integer), Is.EqualTo(new long[] { 1 }));
        (await statement.ResetAsync()).ThrowIfFailed();
        (await statement.RunAsync([SqlValue.FromInteger(4)])).ThrowIfFailed();
        Assert.That((await db.QueryAsync("SELECT x FROM t ORDER BY x")).Select(row => row[0].Integer), Is.EqualTo(new long[] { 1, 4 }));
    }

    [Test]
    public async Task PreparedBatchesKeepReservationAndRefreshMetadata()
    {
        await using var db = await AsyncDatabase.OpenAsync(":memory:");
        await db.ExecuteAsync("CREATE TABLE t(id INTEGER); INSERT INTO t VALUES(1),(2)");
        await using (var statement = (await db.PrepareAsync("SELECT * FROM t WHERE id=?1")).Value!.Statement!)
        {
            (await statement.RunAsync([SqlValue.FromInteger(1)])).ThrowIfFailed();
            var original = statement.Metadata;
            await db.ExecuteAsync("ALTER TABLE t ADD COLUMN v TEXT DEFAULT 'new'");
            var rows = (await statement.RunBatchAsync([[SqlValue.FromInteger(1)], [SqlValue.FromInteger(2)]]))
                .ThrowIfFailed()!;
            Assert.That(rows.Select(row => row[1].GetText()), Is.EqualTo(new[] { "new", "new" }));
            Assert.That(statement.Metadata.Columns, Is.EqualTo(new[] { "id", "v" }));
            Assert.That(original.Columns, Is.EqualTo(new[] { "id" }));
        }
        await using var session = await db.BeginSessionAsync();
        await using var active = (await session.PrepareAsync("SELECT id FROM t")).Value!.Statement!;
        await using var other = (await session.PrepareAsync("SELECT 42")).Value!.Statement!;
        Assert.That((await active.StepAsync()).Code, Is.EqualTo(ResultCode.Row));
        Assert.That((await other.RunAsync()).Origin, Is.EqualTo(DiagnosticOrigin.Ownership));
        Assert.That((await other.RunBatchAsync([])).Code, Is.EqualTo(ResultCode.Ok));
        Assert.That((await active.StepAsync()).Value![0].Integer, Is.EqualTo(2));
        (await active.ResetAsync()).ThrowIfFailed();
        Assert.That((await other.RunAsync()).Value![0][0].Integer, Is.EqualTo(42));
    }

    [Test]
    public async Task CachedScriptValidationRespectsLimitsAuthorizersAndTransactionTails()
    {
        await using var db = await AsyncDatabase.OpenAsync(":memory:");
        await db.ExecuteAsync("CREATE TABLE t(x)");
        const string script = "INSERT INTO t VALUES(1); SELECT 1 UNION ALL SELECT 2 UNION ALL SELECT 3";
        await db.ExecuteAsync(script);
        (await db.SetLimitAsync(LimitCategory.SqlLength, script.Length - 1)).ThrowIfFailed();
        Assert.That((await db.TryExecuteAsync(script)).Code, Is.EqualTo(ResultCode.TooBig));
        Assert.That((await db.QueryAsync("SELECT count(*) FROM t"))[0][0].Integer, Is.EqualTo(1));
        (await db.SetLimitAsync(LimitCategory.SqlLength, 1_000_000_000)).ThrowIfFailed();
        (await db.SetLimitAsync(LimitCategory.CompoundSelect, 2)).ThrowIfFailed();
        // Compilation is still statement-by-statement: preflight checks syntax
        // and transaction boundaries, not the semantics of every later statement.
        var limited = await db.TryExecuteAsync(script);
        Assert.That(limited.Succeeded, Is.False);
        Assert.That(limited.Effects.CompletedStatements, Is.EqualTo(1));
        Assert.That(limited.Effects.MayHaveCommitted, Is.True);
        Assert.That((await db.QueryAsync("SELECT count(*) FROM t"))[0][0].Integer, Is.EqualTo(2));
        (await db.SetLimitAsync(LimitCategory.CompoundSelect, 500)).ThrowIfFailed();
        await db.ExecuteAsync(script);
        int authorizations = 0;
        (await db.SetAuthorizerAsync(_ => { authorizations++; return AuthorizationResult.Deny; })).ThrowIfFailed();
        Assert.That((await db.TryExecuteAsync(script)).Code, Is.EqualTo(ResultCode.Authorization));
        Assert.That(authorizations, Is.GreaterThan(0));
        (await db.SetAuthorizerAsync(null)).ThrowIfFailed();
        Assert.That((await db.TryExecuteAsync(script + "; BEGIN")).Code, Is.EqualTo(ResultCode.Misuse));
        Assert.That((await db.QueryAsync("SELECT count(*) FROM t"))[0][0].Integer, Is.EqualTo(3));
    }

    [Test]
    public async Task FailedInputCopyDoesNotRetainAdmissionOrPoisonStatement()
    {
        await using var executor = new AsyncExecutor();
        await using var db = await AsyncDatabase.OpenAsync(":memory:", executor: executor);
        await using var statement = (await db.PrepareAsync("SELECT ?1")).Value!.Statement!;
        Assert.ThrowsAsync<InvalidOperationException>(async () => await statement.RunAsync(new FailingCopy()));
        Assert.That(executor.GetStatistics().OutstandingRequests, Is.Zero);
        Assert.That(executor.GetStatistics().RetainedInputBytes, Is.Zero);
        Assert.That((await statement.RunAsync([SqlValue.FromInteger(42)])).Value![0][0].Integer, Is.EqualTo(42));
    }

    private sealed class FailingCopy : IReadOnlyList<SqlValue>
    {
        private int _reads;
        public int Count => 1;
        public SqlValue this[int index] => ++_reads == 1 ? SqlValue.FromInteger(1) : throw new InvalidOperationException("Input copy failed.");
        public IEnumerator<SqlValue> GetEnumerator() { yield return this[0]; }
        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }

    [Test]
    public async Task IdleWorkersKeepOtherConnectionsResponsive()
    {
        await using var executor = new AsyncExecutor(new() { WorkerCount = 2 });
        await using var first = await AsyncDatabase.OpenAsync(":memory:", executor: executor);
        await using var second = await AsyncDatabase.OpenAsync(":memory:", executor: executor);
        await using var identity = (await first.RegisterScalarAsync("worker_id", 0,
            (context, _) => context.SetResult((long)Environment.CurrentManagedThreadId))).ThrowIfFailed()!;
        await using var point = (await first.PrepareAsync("SELECT worker_id()")).ThrowIfFailed()!.Statement!;
        var workers = new List<long>();
        for (int i = 0; i < 128; i++) workers.Add((await point.RunAsync()).ThrowIfFailed()![0][0].Integer);
        TestContext.Out.WriteLine("Dispatch probe: " + System.Text.Json.JsonSerializer.Serialize(new
        {
            asyncAssemblySha256 = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(
                File.ReadAllBytes(typeof(AsyncDatabase).Assembly.Location))),
            workers, switches = workers.Zip(workers.Skip(1), (a, b) => a != b).Count(changed => changed)
        }));
        using var entered = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        await using var pause = (await first.RegisterScalarAsync("pause", 0, (context, _) =>
        {
            entered.Set();
            if (!release.Wait(TimeSpan.FromSeconds(10))) throw new TimeoutException();
            context.SetResult(1L);
        })).ThrowIfFailed()!;
        var blocked = first.QueryAsync("SELECT pause()");
        try
        {
            Assert.That(entered.Wait(TimeSpan.FromSeconds(10)), Is.True);
            for (int i = 0; i < 8; i++)
                Assert.That((await second.QueryAsync("SELECT 42").WaitAsync(TimeSpan.FromSeconds(5)))[0][0].Integer, Is.EqualTo(42));
            Assert.That(blocked.IsCompleted, Is.False);
        }
        finally { release.Set(); }
        await blocked;
        Assert.That(executor.GetStatistics().Workers, Is.EqualTo(2));
    }

    [Test]
    public async Task RetainedSnapshotsSurviveTransactionAndSameCountSchemaChanges()
    {
        await using var db = await AsyncDatabase.OpenAsync(":memory:");
        var initial = await db.TryExecuteAsync("CREATE TABLE t(x)");
        await db.ExecuteAsync("ATTACH ':memory:' AS aux");
        AsyncResult<ExecutionSummary> writing;
        await using (var transaction = await db.BeginTransactionAsync())
        {
            writing = await transaction.TryExecuteAsync("INSERT INTO t VALUES(1)");
            Assert.That(writing.Snapshot.AutoCommit, Is.False);
            Assert.That(writing.Snapshot.Transactions["main"], Is.EqualTo(TransactionState.Write));
            await transaction.CommitAsync();
        }
        var replaced = await db.TryExecuteAsync("DETACH aux; ATTACH ':memory:' AS other");
        Assert.That(replaced.Snapshot.Transactions.Keys, Is.EquivalentTo(new[] { "main", "other" }));
        Assert.That(replaced.Snapshot.AutoCommit, Is.True);
        Assert.That(initial.Snapshot.Transactions.Keys, Is.EqualTo(new[] { "main" }));
        Assert.That(initial.Snapshot.TotalChanges, Is.Zero);
        Assert.That(writing.Snapshot.Transactions.Keys, Is.EquivalentTo(new[] { "main", "aux" }));
        Assert.That(writing.Snapshot.Transactions["main"], Is.EqualTo(TransactionState.Write));
        Assert.That(writing.Snapshot.TotalChanges, Is.EqualTo(1));
    }

    [Test]
    public async Task StreamKeepsByteBackpressureAndDoesNotPrefetch()
    {
        await using var db = await AsyncDatabase.OpenAsync(":memory:");
        await db.ExecuteAsync("CREATE TABLE t(x); INSERT INTO t VALUES(1),(2),(3),(4),(5)");
        int calls = 0;
        await using var registration = (await db.RegisterScalarAsync("tracked", 1, (context, arguments) =>
        { Interlocked.Increment(ref calls); context.SetResult(arguments[0]); })).ThrowIfFailed()!;
        await using (var rows = db.StreamAsync("SELECT tracked(x) FROM t",
            options: new() { BatchRows = 8, BatchBytes = 64 }).GetAsyncEnumerator())
        {
            Assert.That(await rows.MoveNextAsync(), Is.True);
            Assert.That(rows.Current[0].Integer, Is.EqualTo(1));
            Assert.That(Volatile.Read(ref calls), Is.EqualTo(2));
            Assert.That(await rows.MoveNextAsync(), Is.True);
            Assert.That(rows.Current[0].Integer, Is.EqualTo(2));
            Assert.That(Volatile.Read(ref calls), Is.EqualTo(2));
        }
        Assert.That(calls, Is.EqualTo(2));
        Assert.That((await db.QueryAsync("SELECT count(*) FROM t"))[0][0].Integer, Is.EqualTo(5));
    }

    [Test]
    public async Task CancellationInsideLaterStreamBatchDrainsBeforeReuse()
    {
        await using var db = await AsyncDatabase.OpenAsync(":memory:");
        await db.ExecuteAsync("CREATE TABLE t(x); WITH RECURSIVE c(x) AS (VALUES(1) UNION ALL SELECT x+1 FROM c WHERE x<32) INSERT INTO t SELECT x FROM c");
        using var cancellation = new CancellationTokenSource();
        await using var registration = (await db.RegisterScalarAsync("cancel_at", 1, (context, arguments) =>
        {
            if (arguments[0].Integer == 13) cancellation.Cancel();
            context.SetResult(arguments[0]);
        })).ThrowIfFailed()!;
        var values = new List<long>();
        Assert.ThrowsAsync<AsyncOperationCanceledException>(async () =>
        {
            await foreach (var row in db.StreamAsync("SELECT cancel_at(x) FROM t",
                options: new() { BatchRows = 8 }, cancellationToken: cancellation.Token))
                values.Add(row[0].Integer);
        });
        Assert.That(values, Is.EqualTo(Enumerable.Range(1, 8).Select(x => (long)x)));
        await db.ExecuteAsync("INSERT INTO t VALUES(33)");
        Assert.That((await db.QueryAsync("SELECT count(*) FROM t"))[0][0].Integer, Is.EqualTo(33));
    }
}
