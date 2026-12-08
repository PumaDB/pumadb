using PumaDB.SqliteParity;
using System.Diagnostics;
using System.Text.Json;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("SqliteFastShard00")]
internal sealed class SqlLogicCorpusContractTests
{
    [Test]
    public void WholeFileWorkerPreservesGuardedMutationsThresholdsLabelsErrorsAndHalt()
    {
        string output = Path.Combine(Oracle.Root, "artifacts/m19-slt/contracts", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(output);
        string source = Path.Combine(output, "controls.test");
        File.WriteAllText(source, """
            statement ok
            CREATE TABLE t(x); INSERT INTO t VALUES(1)

            onlyif mysql
            statement ok
            INSERT INTO t VALUES(9)

            skipif SQLITE
            statement ok
            INSERT INTO t VALUES(10)

            skipif mysql
            onlyif SQLite
            query I nosort repeated
            SELECT x FROM t
            ----
            1

            onlyif mysql
            hash-threshold 0

            hash-threshold 1

            query I
            SELECT x FROM t UNION ALL SELECT x FROM t
            ----
            2 values hashing to f2160c8ffedf48068f2e1137e0a3a7e7

            onlyif mysql
            query I nosort repeated
            SELECT 1
            ----
            1

            hash-threshold 0

            query I
            SELECT x FROM t UNION ALL SELECT x FROM t
            ----
            1
            1

            statement error
            INSERT INTO t VALUES(2); INSERT INTO absent VALUES(7)

            onlyif mysql
            halt

            query I
            SELECT count(*) FROM t; INSERT INTO t VALUES(999)
            ----
            2

            query I
            SELECT count(*) FROM t
            ----
            2

            halt

            statement ok
            INSERT INTO t VALUES(999)

            query I
            SELECT 999
            ----
            999
            """);
        var start = new ProcessStartInfo("dotnet") { WorkingDirectory = Oracle.Root, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (string arg in new[] { typeof(SqlLogicCorpus).Assembly.Location, "slt-corpus", source, "NORMAL", Path.Combine(output, "run") }) start.ArgumentList.Add(arg);
        using var process = Process.Start(start)!;
        var stdout = process.StandardOutput.ReadToEndAsync(); var stderr = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(30_000)) { process.Kill(true); Assert.Fail("SLT controls worker deadline"); }
        Assert.That(process.ExitCode, Is.Zero, stdout.GetAwaiter().GetResult() + stderr.GetAwaiter().GetResult());
        using var report = JsonDocument.Parse(File.ReadAllText(Path.Combine(output, "run/summary.json")));
        var summary = report.RootElement;
        Assert.That(summary.GetProperty("complete").GetBoolean(), Is.True);
        Assert.That(summary.GetProperty("processed").GetInt32(), Is.EqualTo(17));
        Assert.That(summary.GetProperty("queries").GetInt32(), Is.EqualTo(5));
        Assert.That(summary.GetProperty("statements").GetInt32(), Is.EqualTo(2));
        Assert.That(summary.GetProperty("inactive").GetInt32(), Is.EqualTo(7));
        Assert.That(summary.GetProperty("controls").GetInt32(), Is.EqualTo(3));
    }

    [Test]
    public void FullCorpusLimitsAdmitLargeOriginalsWithoutWeakeningProjectionLimits()
    {
        string query = "query I\nSELECT 1\n----\n1\n\n";
        string text = string.Concat(Enumerable.Repeat(query, 10_000));
        Assert.That(SqlLogicGrammar.Parse(text), Has.Length.EqualTo(10_000));
        Assert.Throws<InvalidDataException>(() => SqlLogic.Parse(text));
        Assert.Throws<InvalidDataException>(() => SqlLogicGrammar.Parse(text, maximumRecords: 9_999));
        Assert.That(SqlLogicGrammar.Parse("query I\nSELECT 1\n----\n94080 values hashing to 00000000000000000000000000000000\n"), Has.Length.EqualTo(1));
        Assert.Throws<InvalidDataException>(() => SqlLogicGrammar.Parse("query I\nSELECT 1\n----\n1000001 values hashing to 00000000000000000000000000000000\n"));
    }

    [Test]
    public void ObservedLabelsIncludeEmptyResultsAndStayLocalToAFile()
    {
        var first = new Dictionary<string, string>();
        SqlLogicCorpus.CheckLabel(first, "x", SqlLogicGrammar.Hash([]));
        SqlLogicCorpus.CheckLabel(first, "x", SqlLogicGrammar.Hash([]));
        Assert.Throws<InvalidDataException>(() => SqlLogicCorpus.CheckLabel(first, "x", SqlLogicGrammar.Hash(["1"])));
        SqlLogicCorpus.CheckLabel(new(), "x", SqlLogicGrammar.Hash(["1"]));
    }

    [Test]
    public void StackedGuardsUseOriginalCaseInsensitiveEngineMatchingAndDoNotChangeState()
    {
        var records = SqlLogicGrammar.Parse("onlyif SQLite\nskipif mysql\nquery I nosort same\nSELECT 1\n----\n1\n\nskipif sqlite\nonlyif SQLite\nhash-threshold 0\n\nonlyif mysql\nhalt\n\nquery I nosort same\nSELECT 1\n----\n1\n\nhalt\n\nquery I nosort same\nSELECT 2\n----\n2\n");
        Assert.That(records.Select(r => r.Active), Is.EqualTo(new[] { true, false, false, true, true, false }));
        Assert.That(records.Select(r => r.Threshold), Is.All.EqualTo(8));
        Assert.That(records[^1].Disposition, Is.EqualTo("after-halt"));
    }

    [Test]
    public void CorpusRendererAndProjectedRendererAgreeOnLossyAdapterBoundaryValues()
    {
        using var original = new LogicRenderer(); using var corpus = new CorpusRenderer();
        object[] values = [DBNull.Value, long.MinValue, long.MaxValue, 2147483648L, -2147483649L, 0L, 1.25, -0.0, -9223372036854775808.0, "12.7suffix", "é\n\0discard", "", new byte[] { 65, 0, 66 }, new byte[] { 255, 10 }];
        foreach (object value in values)
        foreach (char type in "ITR")
        {
            var cell = Cell.From(value);
            Assert.That(corpus.Render(cell, type), Is.EqualTo(original.Render(cell, type)));
            Assert.That(corpus.Render(cell, type), Is.EqualTo(original.Render(cell, type)), "Conversion cache");
        }
    }
}
