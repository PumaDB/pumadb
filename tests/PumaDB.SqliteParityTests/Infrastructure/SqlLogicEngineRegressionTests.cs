using PumaDB.SqliteParity;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("SqliteFastShard00")]
internal sealed class SqlLogicEngineRegressionTests
{
    [TestCase("ASC", false), TestCase("DESC", false), TestCase("ASC", true), TestCase("DESC", true)]
    public void OrBranchesKeepColumnsNeededByTheSharedResidual(string direction, bool commute)
    {
        using var worker = new WorkerClient();
        string setup = $"""
            CREATE TABLE t(pk INTEGER PRIMARY KEY, c0 INTEGER, c1 FLOAT, c2 TEXT, c3 INTEGER, c4 FLOAT, c5 TEXT);
            INSERT INTO t VALUES(0,94,49.85,'a',67,74.32,'b'),(1,30,99.1,'c',11,90.66,'d'),
              (2,76,37.11,'e',15,17.27,'f'),(3,77,23.67,'g',37,75.70,'h'),
              (4,200,67.17,'i',15,75.70,'j'),(5,NULL,11.23,'k',15,75.70,'l');
            CREATE UNIQUE INDEX i0 ON t(c3 {direction},c0 {direction});
            CREATE INDEX i1 ON t(c4 {direction});
            CREATE UNIQUE INDEX i2 ON t(c1);
            """;
        string predicate = commute ? "98>c0 AND (15=c3 OR c4 IN (75.70,80.33,50.66,57.14))" :
            "c0<98 AND (c3=15 OR c4 IN (75.70,80.33,50.66,57.14))";
        var scenario = new Scenario("slt-shared-or-columns", [new(setup, "nonquery"),
            new("SELECT pk FROM t WHERE " + predicate, Order: "multiset"),
            new("SELECT pk FROM t NOT INDEXED WHERE " + predicate, Order: "multiset"),
            new("EXPLAIN QUERY PLAN SELECT pk FROM t WHERE " + predicate)]);
        var response = worker.Run(scenario); Assert.That(response.Failure, Is.Null);
        // Plan ids/cost estimates are engine-specific; both must actually take
        // the OR path so a future scan fallback cannot hide this regression.
        foreach (var run in new[] { response.Native!, response.Puma! })
        {
            for (int i = 1; i <= 2; i++)
                Compare.Rows([[Cell.From(2L)], [Cell.From(3L)]], run.Observations[i].Results[0].Rows, "multiset");
            Assert.That(run.Observations[3].Results[0].Rows.Any(row => row[^1].Value == "MULTI-INDEX OR"), Is.True);
        }
    }

    [TestCase("", "VIEW v AS SELECT x FROM t"), TestCase("TEMP ", "VIEW v AS SELECT x FROM t")]
    [TestCase("", "TRIGGER r UPDATE ON t BEGIN SELECT 1; END"), TestCase("TEMP ", "TRIGGER r UPDATE ON t BEGIN SELECT 1; END")]
    public void DuplicateViewAndTriggerNamesFailDuringPrepare(string scope, string definition)
    {
        using var worker = new WorkerClient();
        string sql = "CREATE " + scope + definition;
        var scenario = new Scenario("slt-duplicate-schema-prepare", [new("CREATE TABLE t(x);" + sql, "nonquery"),
            new(sql, "nonquery", Prepare: true),
            new(sql.Replace("VIEW v", "VIEW IF NOT EXISTS v").Replace("TRIGGER r", "TRIGGER IF NOT EXISTS r"), "nonquery", Prepare: true),
            new("SELECT name FROM sqlite_schema WHERE type IN ('view','trigger') UNION ALL SELECT name FROM sqlite_temp_schema WHERE type IN ('view','trigger')", Order: "multiset")]);
        var response = worker.Run(scenario); Assert.That(response.Failure, Is.Null);
        Compare.Runs(scenario, response.Native!, response.Puma!);
        Assert.That(response.Puma!.Observations[1].Error, Is.Not.Null);
        Assert.That(response.Puma.Observations[1].Error!.Phase, Is.EqualTo("prepare"));
    }
}
