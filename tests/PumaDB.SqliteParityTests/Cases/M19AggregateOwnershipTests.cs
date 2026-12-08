extern alias Native;

using NativeConnection = Native::Microsoft.Data.Sqlite.SqliteConnection;
using PumaDB.Api;
using PumaDB.SqliteParity;
using static PumaDB.SqliteParityTests.M19PlanAssertions;
using static PumaDB.SqliteParityTests.M19CteMaterializationPlanTests;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19AggregateOwnershipTests
{
    [Test]
    public void CorrelatedAliasesShareTheOriginalAggregateIncludingVolatileArguments()
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeConnection("Data Source=:memory:"); native.Open();
        int managedCalls = 0, nativeCalls = 0;
        using var callback = db.RegisterScalar("observe", 1, (context, args) => { managedCalls++; context.SetResult(args[0]); });
        native.CreateFunction("observe", (long x) => { nativeCalls++; return x; });
        const string setup = "CREATE TABLE t(x,y);INSERT INTO t VALUES(106,4),(107,3),(106,5),(107,5)";
        db.Execute(setup); Execute(native, setup);
        const string sql = "SELECT a.x,sum(observe(a.y)) AS first FROM t a GROUP BY a.x HAVING NOT EXISTS(" +
            "SELECT b.x,sum(b.y) AS second FROM t b GROUP BY b.x HAVING first>second) ORDER BY a.x";
        using var statement = db.Prepare(sql).Statement!;
        for (int pass = 0; pass < 2; pass++)
        {
            managedCalls = nativeCalls = 0; statement.Reset();
            Compare.Rows(Query(native, sql), Read(statement), "ordered");
            Assert.That(nativeCalls, Is.EqualTo(4));
            Assert.That(managedCalls, Is.EqualTo(nativeCalls), "Alias references reuse one aggregate register, including volatile argument calls");
        }
    }

    [TestCase("avg(a.y)", "avg(b.y)", 107L)]
    [TestCase("sum(a.y)+1", "sum(b.y)+1", 107L)]
    [TestCase("count(a.y)", "count(b.y)", 106L)]
    public void OuterAggregateAliasRemainsOwnedByItsOriginalGroup(string outer, string inner, long winner)
    {
        string setup = "CREATE TABLE t(x,y);INSERT INTO t VALUES(106,4),(107,3),(106,5),(107,5)";
        string query = $"SELECT a.x,{outer} AS first FROM t a GROUP BY a.x " +
            $"HAVING NOT EXISTS(SELECT b.x,{inner} AS second FROM t b GROUP BY b.x HAVING first>second) ORDER BY a.x";
        var scenario = new Scenario("m19-outer-aggregate-alias-" + outer, [
            new(setup, "nonquery"), new(query), new(query, Prepare: true),
            new(query.Replace("HAVING first>second", "HAVING " + outer + ">" + inner)),
            new("DELETE FROM t", "nonquery"), new(query)]);
        using var worker = new WorkerClient(); var response = worker.Run(scenario);
        Assert.That(response.Failure, Is.Null); Compare.Runs(scenario, response.Native!, response.Puma!);
        foreach (var result in new[] { response.Native!, response.Puma! })
        {
            Assert.That(result.Observations.All(o => o.Error is null), Is.True);
            Assert.That(result.Observations[1].Results[0].Rows[0][0], Is.EqualTo(Cell.From(winner)));
            Compare.Rows([], result.Observations[5].Results[0].Rows, "ordered");
        }
    }

    [TestCase("SELECT max((SELECT count(x) FROM b)) FROM a")]
    [TestCase("SELECT max((SELECT v FROM (SELECT count(x) AS v FROM b))) FROM a")]
    [TestCase("SELECT max((SELECT count(x)+1 FROM b)) FROM a")]
    public void AggregateArgumentsRejectAnAggregateOwnedByTheSameOuterQuery(string sql)
    {
        // subquery-3.5.4..3.5.6: the nested SELECT references only a.x,
        // so count belongs to a's query and cannot be an argument of max.
        var scenario = new Scenario("m19-invalid-aggregate-owner-" + sql, [
            new("CREATE TABLE a(x);INSERT INTO a VALUES(1),(2),(3);CREATE TABLE b(y);INSERT INTO b VALUES(98),(99)", "nonquery"),
            new(sql), new("SELECT max((SELECT count(y) FROM b)) FROM a"),
            new("SELECT max((SELECT count(*) FROM b)) FROM a"), new("SELECT sum(count(x)) OVER() FROM a")]);
        using var worker = new WorkerClient(); var response = worker.Run(scenario);
        Assert.That(response.Failure, Is.Null); Compare.Runs(scenario, response.Native!, response.Puma!);
        foreach (var result in new[] { response.Native!, response.Puma! })
        {
            Assert.That(result.Observations[1].Error?.Message, Does.Contain("misuse of aggregate: count()"));
            foreach (int i in new[] { 2, 3 }) Compare.Rows([[Cell.From(2L)]], result.Observations[i].Results[0].Rows, "ordered");
            Compare.Rows([[Cell.From(3L)]], result.Observations[4].Results[0].Rows, "ordered");
        }
    }
}
