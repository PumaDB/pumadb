using System.Security.Cryptography;
using System.Text.Json;
using PumaDB.SqliteParity;
namespace PumaDB.SqliteParityTests;

internal sealed record LogicCase(Scenario Scenario, LogicRecord Target, bool[] StatementErrors, bool LegacyOverflow);

[TestFixture, NonParallelizable, Category("SqliteParity")]
internal sealed class SqlLogicPorts
{
    private static IEnumerable<TestCaseData> Cases()
    {
        string suite = Path.Combine(Oracle.Root,"tests/PumaDB.SqliteParityTests");
        string? candidate = Environment.GetEnvironmentVariable("PUMADB_SLT_CANDIDATE");
        using var selection = JsonDocument.Parse(File.ReadAllText(candidate ?? Path.Combine(suite,"Upstream/slt-selection.json")));
        foreach (var file in selection.RootElement.GetProperty("files").EnumerateArray())
        {
            string path = file.GetProperty("fixture").GetString()!;
            byte[] bytes = File.ReadAllBytes(Path.Combine(candidate is null ? Path.Combine(suite,"Fixtures/SqlLogic") : Path.GetDirectoryName(candidate)!,path));
            if (Convert.ToHexStringLower(SHA256.HashData(bytes)) != file.GetProperty("sha256").GetString()) throw new InvalidDataException("SLT fixture hash");
            var records = SqlLogic.Parse(System.Text.Encoding.UTF8.GetString(bytes));
            var selected = file.GetProperty("lines").EnumerateArray().Select(x => x.GetInt32()).ToHashSet();
            foreach (int line in selected)
            {
                var target = records.Single(r => r.Start == line);
                if (!target.Active || target.Kind is not ("ok" or "error" or "query")) throw new InvalidDataException("Inactive SLT admission");
                string source = file.GetProperty("path").GetString()!;
                string identity = source.StartsWith("test/index/",StringComparison.Ordinal) || source.StartsWith("test/random/",StringComparison.Ordinal)
                    ? source[5..^5].Replace('/','-') : Path.GetFileNameWithoutExtension(source);
                string id = "slt:" + identity + ":" + line;
                var steps = new List<Step>(); var errors = new List<bool>(); var batch = new System.Text.StringBuilder();
                void Flush() { if(batch.Length == 0)return;steps.Add(new(batch.ToString(),"nonquery"));errors.Add(false);batch.Clear(); }
                bool transaction = source is "test/select1.test" or "test/select2.test" or "test/select3.test" or "test/select4.test" or "test/select5.test" || (file.TryGetProperty("setupTransaction",out var setupTransaction) && setupTransaction.GetBoolean());
                if (transaction) batch.AppendLine("BEGIN;");
                foreach (var prior in records.Where(r => r.End < target.Start && r.Active && r.Kind is "ok" or "error"))
                {
                    if (transaction && (prior.Kind != "ok" || !System.Text.RegularExpressions.Regex.IsMatch(prior.Sql,@"^(CREATE TABLE|CREATE(?: UNIQUE)? INDEX|INSERT INTO)\s")))
                        throw new InvalidDataException("Unreviewed transactional SLT setup");
                    if (prior.Kind == "error") { Flush(); steps.Add(new(prior.Sql,"nonquery"));errors.Add(true); }
                    else { if (batch.Length + prior.Sql.Length > 32000) Flush();batch.AppendLine(prior.Sql.TrimEnd().TrimEnd(';') + ";"); }
                }
                if (transaction) batch.AppendLine("COMMIT;");
                Flush(); steps.Add(new(target.Sql, target.Kind == "query" ? "query" : "nonquery", Order:target.Sort == "nosort" ? "ordered" : "multiset",ColumnNames:false));
                bool overflow = file.GetProperty("legacyOverflowLine").ValueKind == JsonValueKind.Number && file.GetProperty("legacyOverflowLine").GetInt32() == line;
                if(target.Kind != "query") errors.Add(target.Kind == "error");
                var scenario = new Scenario(id,steps.ToArray(),TimeoutMilliseconds:source.StartsWith("test/evidence/",StringComparison.Ordinal) ? 2000 : 10000,MeasureResources:true);
                var data = new TestCaseData(new LogicCase(scenario,target,errors.ToArray(),overflow));
                yield return candidate is null ? AdmissionLanes.Case(data, "SQLiteLogic["+id+"]", scenario)
                    : data.SetName("SQLiteLogic["+id+"]").SetCategory("SltCandidate");
            }
        }
    }
    private WorkerClient _worker = null!;
    [OneTimeSetUp] public void Start() => _worker = new();
    [OneTimeTearDown] public void Stop() => _worker.Dispose();
    [SetUp] public void Recover() { if(_worker.IsDisposed) _worker = new(); }
    [TestCaseSource(nameof(Cases))]
    public void PreservesOriginalLogicRecord(LogicCase port)
    {
        var scenario = SynchronousPolicy.Logical(port.Scenario);
        var response = _worker.Run(scenario);Assert.That(response.Failure,Is.Null);
        TestContext.Out.WriteLine("sltMeasurement=" + JsonSerializer.Serialize(new {
            scenario.Id, Worker = _worker.Measurements,
            Native = response.Native!.Measurements, Puma = response.Puma!.Measurements,
            NativeMilliseconds = response.Native.Milliseconds, PumaMilliseconds = response.Puma.Milliseconds,
            ResultRows = response.Puma.Observations.Sum(o => o.Results.Sum(r => r.Rows.Length)),
            ResultBytes = response.Puma.Observations.Sum(o => o.Results.Sum(r => r.Rows.Sum(row => row.Sum(c => c.Bytes)))),
            Clean = response.Native.FilesCleaned && response.Puma.FilesCleaned
        }));
        using var renderer = new LogicRenderer();
        foreach (var run in new[] { response.Native!, response.Puma! })
        {
            for(int i=0;i<port.StatementErrors.Length;i++)
                Assert.That(run.Observations[i].Error is not null,Is.EqualTo(port.StatementErrors[i]),"Original SLT statement outcome at "+i+": "+run.Observations[i].Error);
            if(port.Target.Kind == "query")
            {
                var observed = run.Observations[^1];
                if(port.LegacyOverflow)
                {
                    Assert.That(observed.Error?.Primary,Is.EqualTo(1));
                    Assert.That(observed.Error!.Message,Does.Contain("integer overflow"));
                    Assert.That(observed.Results.SelectMany(r=>r.Rows),Is.Empty);SqlLogic.CheckValues(port.Target,[]);
                }
                else
                {
                    // Only the candidate runner can classify this exact enforced engine
                    // ceiling. Admitted suites still fail any unexpected query error.
                    if (Environment.GetEnvironmentVariable("PUMADB_SLT_CANDIDATE") is not null && ReferenceEquals(run,response.Puma) &&
                        observed.Error is { Primary:9, Extended:9, Message:"Statement work limit exceeded." })
                    {
                        Assert.That(response.Native!.FilesCleaned && response.Puma!.FilesCleaned,Is.True);
                        TestContext.Out.WriteLine("sltResourceHold=engine-instructions");
                        Assert.Fail("Candidate exceeds the unchanged engine instruction ceiling; not eligible for admission.");
                    }
                    Assert.That(observed.Error,Is.Null);SqlLogic.CheckValues(port.Target,renderer.Values(port.Target,observed));
                }
            }
        }
        Compare.Runs(port.Scenario,response.Native!,response.Puma!);
        TestContext.Out.WriteLine($"native={response.Native!.Milliseconds:F3}ms puma={response.Puma!.Milliseconds:F3}ms; clean={response.Puma.FilesCleaned}");
        TestContext.Out.WriteLine($"syncMode={PumaDB.Testing.TestSynchronous.Mode}; reducedSync={scenario.LogicalSynchronization && PumaDB.Testing.TestSynchronous.Mode == "default"}");

    }
}
