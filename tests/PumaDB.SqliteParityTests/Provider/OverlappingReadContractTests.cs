using PumaDB.SqliteParity;
using static PumaDB.SqliteParityTests.StatementHarnessTests;

namespace PumaDB.SqliteParityTests;

// Original managed-provider schedules: counted separately from upstream ports.
[NonParallelizable, Category("ProviderContract"), Category("SqliteFast"), Category("SqliteFastShard00")]
internal sealed class OverlappingReadContractTests
{
    private const string Setup = "CREATE TABLE t(id INTEGER PRIMARY KEY,v TEXT);INSERT INTO t VALUES(1,'a'),(2,'b'),(3,'c');CREATE TABLE u(id INTEGER PRIMARY KEY,v TEXT);INSERT INTO u VALUES(1,'A'),(2,'B'),(3,'C')";
    private static RunResult Check(string id, Step[] steps, object?[][] expected)
    {
        var scenario = new Scenario(id, steps);
        using var worker = new WorkerClient(); var result = worker.Run(scenario);
        Assert.That(result.Failure, Is.Null); Compare.Runs(scenario, result.Native!, result.Puma!);
        Assert.That(result.Puma!.FilesCleaned, Is.True);
        var rows = result.Puma.Observations.SelectMany(o => o.Results).SelectMany(r => r.Rows).ToArray();
        Assert.That(rows, Is.EqualTo(expected.Select(r => r.Select(Cell.From).ToArray()).ToArray()));
        return result.Puma;
    }

    [Test]
    public void ThreeReadersPrepareScalarAndNonQueryMatchReference()
    {
        var result = Check("overlap-three", [new(Setup, "nonquery"),
            S("command-create", sql: "SELECT id+$p AS n FROM t ORDER BY id", parameters: [new("$p", Cell.From(10L))]),
            S("command-prepare"), S("command-execute-reader"), S("reader-read"),
            S("command-create", "b", sql: "SELECT v FROM u WHERE id=$p", parameters: [new("$p", Cell.From(2L))]),
            S("command-prepare", "b"), S("command-execute-reader", "b", "s"),
            S("command-create", "c", sql: "SELECT x'0102' AS bytes"), S("command-execute-reader", "c", "t"),
            S("reader-read", reader: "s"), S("reader-read", reader: "t"),
            S("command-create", "d", sql: "SELECT count(*) FROM u"), S("command-execute-scalar", "d"), S("command-execute-nonquery", "d"),
            S("reader-read"), S("reader-dispose", reader: "s"), S("reader-read"), S("reader-read"), S("reader-read", reader: "t")
        ], [[11L], ["B"], [new byte[] { 1, 2 }], [3L], [12L], [13L]]);
        Assert.That(result.Observations.All(o => o.Error is null && o.ApiError is null), Is.True);
    }

    [Test]
    public void BatchesCaptureBindingsPerStatementAndReuseAfterClose()
    {
        Check("overlap-bindings", [
            S("command-create", sql: "SELECT $p AS n UNION ALL SELECT $p+1;SELECT $p AS n", parameters: [new("$p", Cell.From(10L))]),
            S("command-execute-reader"), S("reader-read"),
            S("command-create", "b", sql: "SELECT 40 UNION ALL SELECT 41"), S("command-execute-reader", "b", "s"),
            S("command-bind", parameters: [new("$p", Cell.From(20L))]), S("reader-read"), S("reader-read", reader: "s"),
            S("reader-next-result"), S("reader-read"), S("reader-dispose"),
            S("command-bind", parameters: [new("$p", Cell.From(30L))]), S("command-execute-reader"), S("reader-read"),
            S("reader-read", reader: "s"), S("reader-dispose", reader: "s"), S("reader-dispose")
        ], [[10L], [11L], [40L], [20L], [30L], [41L]]);
    }

    [Test]
    public void DerivedJoinAndRecursiveReadersInterleaveWithoutChangingRows()
    {
        Check("overlap-streaming", [new(Setup, "nonquery"),
            S("command-create", sql: "SELECT d.id,u.v FROM (SELECT id FROM t WHERE id>=1) d JOIN u ON u.id=d.id LIMIT 3"),
            S("command-execute-reader"),
            S("command-create", "b", sql: "WITH RECURSIVE q(x) AS(VALUES(10) UNION ALL SELECT x+1 FROM q WHERE x<1000000) SELECT x FROM q LIMIT 3"),
            S("command-execute-reader", "b", "s"),
            S("reader-read"), S("reader-read", reader: "s"), S("reader-read"), S("reader-read", reader: "s"),
            S("reader-dispose"), S("reader-read", reader: "s"), S("reader-read", reader: "s")
        ], [[1L, "A"], [10L], [2L, "B"], [11L], [12L]]);
    }

    [Test]
    public void ActiveCommandReuseIsRejectedWithoutClosingItsReader()
    {
        var result = Check("overlap-reuse-error", [
            S("command-create", sql: "SELECT 1 AS n UNION ALL SELECT 2"), S("command-execute-reader"),
            S("command-create", "b", sql: "SELECT 3"), S("command-execute-reader", "b", "s"),
            S("command-execute-reader", reader: "duplicate"), S("command-execute-scalar"), S("reader-read"),
            S("reader-read", reader: "s"), S("reader-read"), S("reader-dispose"), S("command-execute-scalar")
        ], [[1L], [3L], [2L], [1L]]);
        Assert.That(result.Observations[4].ApiError, Is.EqualTo("InvalidOperationException"));
        Assert.That(result.Observations[5].ApiError, Is.EqualTo("InvalidOperationException"));
    }

    [Test]
    public void PreparingInvalidSiblingPreservesSuspendedRead()
    {
        var result = Check("overlap-prepare-error", [new(Setup, "nonquery"),
            S("command-create", sql: "SELECT id FROM t ORDER BY id"), S("command-execute-reader"), S("reader-read"),
            S("command-create", "b", sql: "SELECT * FROM missing"), S("command-prepare", "b"),
            S("command-create", "c", sql: "SELECT v FROM u"), S("command-prepare", "c"), S("command-execute-reader", "c", "s"),
            S("reader-read"), S("reader-read", reader: "s"), S("reader-dispose", reader: "s"), S("reader-read")
        ], [[1L], [2L], ["A"], [3L]]);
        Assert.That(result.Observations[5].Error?.Phase, Is.EqualTo("prepare"));
    }

    [Test]
    public void ReadOnlyPragmasCanInspectWhileAQueryIsSuspended()
    {
        Check("overlap-pragmas", [new(Setup, "nonquery"),
            S("command-create", sql: "SELECT id FROM t ORDER BY id"), S("command-execute-reader"),
            S("command-create", "b", sql: "PRAGMA table_info(t)"), S("command-execute-reader", "b", "s"),
            S("reader-read"), S("reader-read", reader: "s"), S("reader-read", reader: "s"), S("reader-dispose", reader: "s"),
            S("command-create", "c", sql: "PRAGMA integrity_check"), S("command-execute-scalar", "c"), S("reader-read")
        ], [[1L], [0L, "id", "INTEGER", 0L, null, 1L], [1L, "v", "TEXT", 0L, null, 0L], ["ok"], [2L]]);
    }

    [Test]
    public void ReusedPlansRefreshSchemaBetweenOverlappingExecutions()
    {
        Check("overlap-schema-reuse", [new(Setup, "nonquery"),
            S("command-create", sql: "SELECT * FROM t WHERE id=1"), S("command-prepare"), S("command-execute-reader"),
            S("command-create", "b", sql: "SELECT id FROM u ORDER BY id"), S("command-execute-reader", "b", "s"),
            S("reader-read"), S("reader-read", reader: "s"), S("reader-dispose"), S("reader-dispose", reader: "s"),
            new("ALTER TABLE t ADD COLUMN extra INTEGER DEFAULT 7;UPDATE t SET v='changed' WHERE id=1", "nonquery"),
            S("command-execute-reader"), S("command-execute-reader", "b", "s"), S("reader-read"), S("reader-read", reader: "s")
        ], [[1L, "a"], [1L], [1L, "changed", 7L], [1L]]);
    }
}
