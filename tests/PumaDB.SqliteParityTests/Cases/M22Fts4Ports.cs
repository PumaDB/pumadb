using System.Text.Json;
using PumaDB.SqliteParity;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity")]
internal sealed class M22Fts4PortTests
{
    private static IEnumerable<TestCaseData> Cases()
    {
        string file = Path.Combine(Oracle.Root, "tests/PumaDB.SqliteParityTests/Fixtures/m22-fts4.json");
        foreach (var port in JsonSerializer.Deserialize<PortCase[]>(File.ReadAllText(file))!)
            yield return AdmissionLanes.Case(new TestCaseData(port), "SQLiteParity[" + port.Scenario.Id + "]", port.Scenario);
    }
    private WorkerClient _worker = null!;
    [OneTimeSetUp] public void Start() => _worker = new(fts4: true);
    [OneTimeTearDown] public void Stop() => _worker.Dispose();
    [SetUp] public void Recover() { if (_worker.IsDisposed) _worker = new(fts4: true); }
    [TestCaseSource(nameof(Cases))]
    public void OriginalAssertionsAndTypedNativeResults(PortCase port)
    {
        var scenario = SynchronousPolicy.Logical(port.Scenario);
        var result = _worker.Run(scenario);
        Assert.That(result.Failure, Is.Null);
        SourcePortTests.Check(port, result.Native!);
        SourcePortTests.Check(port, result.Puma!);
        Compare.Runs(scenario, result.Native!, result.Puma!);
        TestContext.Out.WriteLine($"FTS4 oracle; native={result.Native!.Milliseconds:F3}ms puma={result.Puma!.Milliseconds:F3}ms; syncMode={PumaDB.Testing.TestSynchronous.Mode}");
    }
}
