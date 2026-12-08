using PumaDB.SqliteParity;
namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("SqliteFastShard00")]
internal sealed class SqlLogicContractTests
{
    [Test] public void LogicMeasurementsRetainResultsAndAccountForEveryStep()
    {
        using var worker = new WorkerClient();
        var scenario = new Scenario("logic-measurements", [new("CREATE TABLE t(a); INSERT INTO t VALUES(1),(2)", "nonquery"), new("SELECT a FROM t ORDER BY a")], MeasureResources: true);
        var response = worker.Run(scenario);
        Assert.That(response.Failure, Is.Null);
        Compare.Runs(scenario, response.Native!, response.Puma!);
        foreach (var run in new[] { response.Native!, response.Puma! })
        {
            Assert.That(run.Measurements, Is.Not.Null);
            Assert.That(run.Measurements!.StepMilliseconds, Has.Length.EqualTo(2));
            Assert.That(run.Measurements.StepMilliseconds, Is.All.GreaterThanOrEqualTo(0));
            Assert.That(run.Measurements.ConnectionSetupMilliseconds + run.Measurements.StepMilliseconds.Sum() + run.Measurements.CleanupMilliseconds, Is.EqualTo(run.Milliseconds).Within(0.001));
            Assert.That(run.FilesCleaned, Is.True);
        }
        Assert.That(worker.Measurements!.SampledPeakResidentBytes, Is.InRange(1, WorkerClient.MaximumWorkingSetBytes));
        Assert.That(worker.Measurements.SampledPeakOwnedBytes, Is.InRange(0, scenario.MaxFileBytes));
        Assert.That(worker.Measurements.ResponseBytes, Is.GreaterThan(0));
    }
    [Test] public void LogicControlsPreserveConditionalHaltAndSourceLines()
    {
        var records=SqlLogic.Parse("# source\r\nskipif SQLITE # inline comment\r\nhalt\r\n\r\nonlyif sqlite\r\nquery I\r\nSELECT\r\n# SQL comment\r\n1\r\n----\r\n1\r\n\r\nonlyif mysql\r\nhash-threshold 0\r\n\r\nhalt\r\n\r\nstatement ok\r\nCREATE TABLE t(x)\r\n");
        Assert.That(records.Select(r=>r.Active),Is.EqualTo(new[]{false,true,false,true,false}));
        Assert.That(records[1].Start,Is.EqualTo(5));Assert.That(records[1].End,Is.EqualTo(11));
        Assert.That(records[1].Sql,Is.EqualTo("SELECT\n1"));Assert.That(records[^1].Threshold,Is.EqualTo(8));
        Assert.That(records[^1].Disposition,Is.EqualTo("after-halt"));
        Assert.That(SqlLogic.Parse("query I\nSELECT 1 WHERE 0\n")[0].Expected,Is.Empty);
    }
    [Test] public void LogicGrammarRejectsUnknownControlsTypesSortsAndMalformedHashes()
    {
        foreach(string text in new[]{"mystery\n", "skipif sqlite\n", "statement maybe\nSELECT 1\n", "query Z\nSELECT 1\n", "query I randomsort\nSELECT 1\n", "hash-threshold -1\n", "query I\nSELECT 1\n----\n1 values hashing to nope\n", "query II\nSELECT 1,2\n----\n1\n", "query I nosort label01234567890123456789\nSELECT 1\n----\n1\n", "statement ok\n", "halt extra\n"})
            Assert.Throws<InvalidDataException>(()=>SqlLogic.Parse(text),text);
    }
    [Test] public void LogicReaderEnforcesByteRecordAndValueBounds()
    {
        Assert.Throws<InvalidDataException>(()=>SqlLogic.Parse(new string('x',SqlLogic.MaximumBytes+1)));
        Assert.Throws<InvalidDataException>(()=>SqlLogic.Parse(string.Concat(Enumerable.Repeat("halt\n\n",SqlLogic.MaximumRecords+1))));
        Assert.Throws<InvalidDataException>(()=>SqlLogic.Parse("query I\nSELECT 1\n----\n10001 values hashing to 00000000000000000000000000000000\n"));
    }
    [Test] public void LogicLabelsIncludeSkippedGoldensAndRemainFileLocal()
    {
        string first="skipif sqlite\nquery I nosort x\nSELECT 1\n----\n1\n\n";
        Assert.Throws<InvalidDataException>(()=>SqlLogic.Parse(first+"query I nosort x\nSELECT 2\n----\n2\n"));
        Assert.That(SqlLogic.Parse(first+"query I nosort x\nSELECT 1\n----\n1\n"),Has.Length.EqualTo(2));
        Assert.That(SqlLogic.Parse("query I nosort x\nSELECT 2\n----\n2\n"),Has.Length.EqualTo(1));
    }
    [Test] public void LogicRenderingMatchesOriginalSqliteAdapterConversions()
    {
        using var renderer=new LogicRenderer();
        Assert.That(renderer.Render(Cell.From(2147483648L),'I'),Is.EqualTo("-2147483648"));
        Assert.That(renderer.Render(Cell.From("12.7suffix"),'I'),Is.EqualTo("12"));
        Assert.That(renderer.Render(Cell.From(0.5),'I'),Is.EqualTo("0"));
        Assert.That(renderer.Render(Cell.From("false"),'I'),Is.EqualTo("0"));
        Assert.That(renderer.Render(Cell.From(-9223372036854775808.0),'R'),Is.EqualTo("-9223372036854776000.000"));
        Assert.That(renderer.Render(Cell.From(1.25),'R'),Is.EqualTo("1.250"));
        Assert.That(renderer.Render(Cell.From("é\n\0discard"),'T'),Is.EqualTo("@@@"));
        Assert.That(renderer.Render(Cell.From(""),'T'),Is.EqualTo("(empty)"));
        Assert.That(renderer.Render(Cell.From(DBNull.Value),'I'),Is.EqualTo("NULL"));
    }
    [Test] public void LogicSortsAndHashesRetainLexicalOrderAndDuplicates()
    {
        string[][] rows=[["2","b"],["10","a"],["2","a"],["2","a"]];
        Assert.That(SqlLogic.Sort(rows,"rowsort"),Is.EqualTo(new[]{"10","a","2","a","2","a","2","b"}));
        Assert.That(SqlLogic.Sort(rows,"valuesort"),Is.EqualTo(new[]{"10","2","2","2","a","a","a","b"}));
        Assert.That(SqlLogic.Sort(rows,"nosort"),Is.EqualTo(rows.SelectMany(r=>r)));
        Assert.That(SqlLogic.Hash([]),Is.EqualTo("d41d8cd98f00b204e9800998ecf8427e"));
        Assert.That(SqlLogic.Hash(["1"]),Is.EqualTo("b026324c6904b2a9cb4b88d6d61c81d1"));
        Cell[][] first=[[Cell.From(1L),Cell.From(2L)],[Cell.From(3L),Cell.From(4L)]];
        Cell[][] swapped=[[Cell.From(1L),Cell.From(3L)],[Cell.From(2L),Cell.From(4L)]];
        Assert.Throws<ParityMismatch>(()=>Compare.Rows(first,swapped,"multiset"));
    }
    [Test] public void LogicHashThresholdCountAndGoldenFailuresAreNotIgnored()
    {
        var record=SqlLogic.Parse("hash-threshold 1\n\nquery I\nSELECT 1 UNION ALL SELECT 1\n----\n2 values hashing to "+SqlLogic.Hash(["1","1"])+"\n")[1];
        SqlLogic.CheckValues(record,["1","1"]);
        Assert.Throws<AssertionException>(()=>SqlLogic.CheckValues(record,["1","2"]));
        Assert.Throws<AssertionException>(()=>SqlLogic.CheckValues(record,["1","1","1"]));
        var values=SqlLogic.Parse("hash-threshold 0\n\nquery I\nSELECT 1 UNION ALL SELECT 1\n----\n1\n1\n")[1];
        SqlLogic.CheckValues(values,["1","1"]);
        Assert.Throws<AssertionException>(()=>SqlLogic.CheckValues(values,["1"]));
    }
}
