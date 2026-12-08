using PumaDB.SqliteParity;

namespace PumaDB.SqliteParityTests;

[NonParallelizable, Category("ParityHarness"), Category("SqliteFast"), Category("SqliteFastShard00")]
internal sealed class StatementHarnessTests
{
    [Test]
    public void FinishingNamedReadersOwnsCleanupAndEnforcesBudgets()
    {
        using var worker=new WorkerClient();
        var scenario=new Scenario("finish-reader",[S("command-create",sql:"SELECT 1 AS x UNION ALL SELECT 2"),S("command-execute-reader"),S("reader-finish")]);
        var result=worker.Run(scenario);Assert.That(result.Failure,Is.Null);Compare.Runs(scenario,result.Native!,result.Puma!);
        Assert.That(result.Puma!.Observations[2].Reader!.Closed,Is.True);
        Assert.That(result.Puma.Observations[2].Results[0].Rows.Select(r=>r[0]),Is.EqualTo(new[]{Cell.From(1L),Cell.From(2L)}));
        Assert.That(worker.Run(scenario with{MaxRows=1}).Failure,Does.Contain("Result budget"));
        Assert.That(worker.Run(scenario with{MaxResultBytes=1}).Failure,Does.Contain("Result budget"));
        Assert.That(worker.Run(new("reuse-after-finish",[new("SELECT 42")])).Failure,Is.Null);
    }
    [Test]
    public void FinishingAbortedReadersDiscardsPartialResultsAndClosesBothProviders()
    {
        var scenario=new Scenario("finish-aborted",[new("CREATE TABLE t(x);INSERT INTO t VALUES(1),(2);BEGIN;CREATE TABLE u(x)","nonquery"),
            S("command-create",sql:"SELECT x FROM t"),S("command-execute-reader"),S("reader-read"),new("ROLLBACK","nonquery"),S("reader-finish"),new("SELECT x FROM t")]);
        using var worker=new WorkerClient();var result=worker.Run(scenario);Assert.That(result.Failure,Is.Null);Compare.Runs(scenario,result.Native!,result.Puma!);
        var aborted=result.Puma!.Observations[5];Assert.That(aborted.Error,Is.TypeOf<SqlError>());
        Assert.That(aborted.Error!.Extended,Is.EqualTo(516));Assert.That(aborted.Error.Phase,Is.EqualTo("read"));
        Assert.That(aborted.Reader!.Closed,Is.True);Assert.That(aborted.Results,Is.Empty);
    }
    [Test]
    public void ManagedEvalRunsNestedCommandsAtExpressionTimeAndPropagatesErrors()
    {
        var scenario=new Scenario("nested-eval",[new("","register",Callback:"eval"),new("CREATE TABLE t(x);INSERT INTO t VALUES(1),(2)","nonquery"),
            new("SELECT eval('INSERT INTO t VALUES(3);SELECT count(*) FROM t')"),new("SELECT count(*) FROM t"),
            new("SELECT eval('SELECT missing FROM t')"),new("SELECT 42")]);
        using var worker=new WorkerClient();var result=worker.Run(scenario);Assert.That(result.Failure,Is.Null);Compare.Runs(scenario,result.Native!,result.Puma!);
        Assert.That(result.Puma!.Observations[2].Results[0].Rows[0][0],Is.EqualTo(Cell.From("3")));
        Assert.That(result.Puma.Observations[3].Results[0].Rows[0][0],Is.EqualTo(Cell.From(3L)));
        Assert.That(result.Puma.Observations[4].Error!.Primary,Is.EqualTo(1));
    }
    internal static Step S(string operation, string command = "a", string reader = "r", string sql = "", Binding[]? parameters = null, bool transaction = false, string connection = "main") =>
        new(sql, "statement", Parameters: parameters, ProbeTransaction: transaction, Connection: connection, Statement: new(operation, command, reader));

    [Test]
    public void NamedStatementsPreserveBindingsMetadataRowsAndReuse()
    {
        var scenario = new Scenario("named-serial", [
            S("command-create", sql: "SELECT $p AS value;SELECT x'0102' AS bytes", parameters: [new("$p", Cell.From(7L))]),
            S("command-prepare"), S("command-execute-reader", transaction: true), S("reader-read"), S("reader-current"),
            S("reader-next-result"), S("reader-read"), S("reader-dispose"),
            S("command-bind", parameters: [new("$p", Cell.From(9L))]), S("command-execute-scalar"),
            S("command-execute-nonquery"), S("command-cancel"), S("command-dispose")]);
        using var worker = new WorkerClient(); var result = worker.Run(scenario);
        Assert.That(result.Failure, Is.Null); Compare.Runs(scenario, result.Native!, result.Puma!);
        Assert.That(result.Puma!.Observations[2].InTransaction, Is.False);
        Assert.That(result.Puma.Observations[3].Results[0].Rows[0], Is.EqualTo(new[] { Cell.From(7L) }));
        Assert.That(result.Puma.Observations[6].Results[0].Rows[0], Is.EqualTo(new[] { Cell.From(new byte[] { 1, 2 }) }));
        Assert.That(result.Puma.Observations[9].Results[0].Rows[0], Is.EqualTo(new[] { Cell.From(9L) }));
    }

    [Test]
    public void NamedStatementReferenceScheduleActuallyKeepsThreeReadersOpen()
    {
        // This characterizes the adapter against the oracle before PumaDB's
        // overlap implementation. It is a harness check, never a passing port.
        var scenario = new Scenario("named-native-overlap", [
            S("command-create", sql: "SELECT 1 AS x UNION ALL SELECT 2"),
            S("command-create", "b", sql: "SELECT 11 AS y UNION ALL SELECT 12"),
            S("command-create", "c", sql: "SELECT 21 AS z UNION ALL SELECT 22"),
            S("command-execute-reader"), S("command-execute-reader", "b", "s"), S("command-execute-reader", "c", "t"),
            S("reader-read"), S("reader-read", reader: "s"), S("reader-read", reader: "t"),
            S("reader-dispose", reader: "s"), S("reader-read"), S("reader-read", reader: "t")]);
        var result = Executor.Run(scenario, true, Path.Combine(Path.GetTempPath(), "named-native-" + Guid.NewGuid().ToString("N")));
        Assert.That(result.FilesCleaned, Is.True);
        Assert.That(result.Observations.All(o => o.Error is null && o.ApiError is null), Is.True);
        Assert.That(new[] { 6, 7, 8, 10, 11 }.Select(i => result.Observations[i].Results[0].Rows[0][0]),
            Is.EqualTo(new long[] { 1, 11, 21, 2, 22 }.Select(n => Cell.From(n))));
    }

    [Test]
    public void NamedStatementsCaptureFailurePhaseAndLeaveOtherHandlesOwned()
    {
        var scenario = new Scenario("named-errors", [
            S("command-create", sql: "SELECT 1;SELECT * FROM missing"), S("command-execute-reader"),
            S("reader-read"), S("command-execute-reader", reader: "second"), S("reader-next-result"), S("reader-dispose"),
            S("command-create", "bad", sql: "SELECT * FROM missing"), S("command-prepare", "bad"),
            S("command-create", "good", sql: "SELECT 42"), S("command-execute-scalar", "good")]);
        using var worker = new WorkerClient(); var result = worker.Run(scenario);
        Assert.That(result.Failure, Is.Null);
        foreach (var run in new[] { result.Native!, result.Puma! })
        {
            Assert.That(run.Observations[3].ApiError, Is.EqualTo("InvalidOperationException"));
            Assert.That(run.Observations[3].ApiErrorPhase, Is.EqualTo("execute"));
            Assert.That(run.Observations[4].Error?.Phase, Is.EqualTo("next-result"));
            Assert.That(run.Observations[7].Error?.Phase, Is.EqualTo("prepare"));
            Assert.That(run.Observations[9].Results[0].Rows[0][0], Is.EqualTo(Cell.From(42L)));
            Assert.That(run.FilesCleaned, Is.True);
        }
    }

    [Test]
    public void NamedStatementsRejectMalformedSchedulesAndCrossConnectionHandles()
    {
        foreach (var step in new[] { new Step("", "statement"), S("unknown"), S("command-create", "../escape"),
            S("reader-read", sql: "SELECT 1"), S("command-prepare", parameters: []),
            new Step("SELECT 1", Statement: new("reader-read")) })
            Assert.Throws<InvalidDataException>(() => Executor.Validate(new("bad-statement", [step])));
        using var worker = new WorkerClient();
        foreach (var steps in new Step[][] {
            [S("reader-read")], [S("command-prepare")],
            [S("command-create", sql: "SELECT 1"), S("command-create", sql: "SELECT 2")],
            [S("command-create", sql: "SELECT 1"), S("command-execute-reader"), S("command-execute-reader")],
            [S("command-create", sql: "SELECT 1"), new("", "api", Connection: "other", Api: new("open")), S("command-prepare", connection: "other")],
            [S("command-create", sql: "SELECT 1"), S("command-execute-reader"), new("", "api", Connection: "other", Api: new("open")), S("reader-read", connection: "other")]
        })
        {
            Assert.That(worker.Run(new("bad-handles", steps)).Failure, Is.Not.Null);
            Assert.That(worker.Run(new("reuse-worker", [new("SELECT 1")])).Failure, Is.Null);
        }
    }

    [Test]
    public void NamedStatementsEnforceHandleAndResultBudgetsAndCleanFailures()
    {
        using var worker = new WorkerClient();
        var many = Enumerable.Range(0, 33).Select(i => S("command-create", "c" + i, sql: "SELECT 1")).ToArray();
        Assert.That(worker.Run(new("command-budget", many)).Failure, Does.Contain("command handle"));
        var readers = Enumerable.Range(0, 32).SelectMany(i => new[] {
            S("command-create", "c" + i, sql: "SELECT 1"), S("command-execute-reader", "c" + i, "r" + i)
        }).Append(S("command-execute-reader", "c0", "excess")).ToArray();
        Assert.That(worker.Run(new("reader-budget", readers)).Failure, Does.Contain("reader handle"));
        var scenario = new Scenario("named-budget", [S("command-create", sql: "SELECT zeroblob(1024)"), S("command-execute-reader"), S("reader-read")], MaxResultBytes: 32);
        Assert.That(worker.Run(scenario).Failure, Does.Contain("Result budget"));
        Assert.That(worker.Run(scenario with { Id = "row-budget", MaxRows = 0, MaxResultBytes = 4096 }).Failure, Does.Contain("Result budget"));
        Assert.That(worker.Run(new("after-budgets", [new("SELECT 42")])).Failure, Is.Null);
        Assert.That(SynchronousPolicy.Applicable(scenario), Is.False);
        Assert.Throws<InvalidDataException>(() => Executor.Validate(scenario with { LogicalSynchronization = true }));
    }

    [Test]
    public void NamedStatementComparerRejectsReaderStateAndApiPhaseDifferences()
    {
        var scenario = new Scenario("reader-compare", [S("reader-read")]);
        var observed = new Observation([new(["x"], [[Cell.From(1L)]])], -1, null, [], false, "Open", Reader: new(false, true, 1, -1, true));
        var expected = new RunResult([observed], 0, true);
        foreach (var bad in new[] {
            observed with { Reader = observed.Reader! with { Closed = true } },
            observed with { Reader = observed.Reader! with { Advanced = false } },
            observed with { Reader = observed.Reader! with { FieldCount = 2 } },
            observed with { Reader = observed.Reader! with { RecordsAffected = 1 } },
            observed with { ApiErrorPhase = "read" }, observed with { InTransaction = true }
        }) Assert.Throws<ParityMismatch>(() => Compare.Runs(scenario, expected, expected with { Observations = [bad] }));
    }

    [Test]
    public void NamedStatementWaitAndResidentMemoryBudgetsStillKillTheWorker()
    {
        var steps = new[] { S("command-create", sql: "WITH RECURSIVE t(x) AS (VALUES(1) UNION ALL SELECT x+1 FROM t) SELECT sum(x) FROM t"), S("command-execute-reader") };
        using (var deadline = new WorkerClient())
        {
            Assert.Throws<TimeoutException>(() => deadline.Run(new("named-deadline", steps, TimeoutMilliseconds: 100)));
            Assert.That(deadline.IsDisposed, Is.True);
        }
        using var memory = new WorkerClient(maximumWorkingSetBytes: 1);
        Assert.That(Assert.Throws<InvalidDataException>(() => memory.Run(new("named-memory", steps, TimeoutMilliseconds: 2000)))!.Message, Does.Contain("memory budget"));
        Assert.That(memory.IsDisposed, Is.True);
    }

    [Test]
    public void NamedReadersObserveConnectionCloseAndExplicitTransactionState()
    {
        var scenario = new Scenario("named-lifetimes", [
            S("command-create", sql: "BEGIN;SELECT 1 AS x;ROLLBACK;SELECT 2 AS x"),
            S("command-execute-reader", transaction: true), S("reader-read", transaction: true),
            S("reader-next-result", transaction: true), S("reader-read", transaction: true),
            new("", "api", Api: new("close")), S("reader-read"), S("reader-dispose")]);
        using var worker = new WorkerClient(); var result = worker.Run(scenario);
        Assert.That(result.Failure, Is.Null); Compare.Runs(scenario, result.Native!, result.Puma!);
        Assert.That(result.Puma!.Observations[1].InTransaction, Is.True);
        Assert.That(result.Puma.Observations[3].InTransaction, Is.False);
        Assert.That(result.Puma.Observations[6].ApiError, Is.EqualTo("InvalidOperationException"));
        Assert.That(result.Puma.Observations[6].Reader!.Closed, Is.True);
    }
}
