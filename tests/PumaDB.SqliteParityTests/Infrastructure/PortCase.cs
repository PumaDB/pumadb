using System.Globalization;
using PumaDB.SqliteParity;

namespace PumaDB.SqliteParityTests;

// Tcl execsql expectations are flat lists. Keep that independent original assertion,
// then compare the two providers with full storage classes, row shapes and metadata.
internal sealed record Original(int Step, string[] Values, int? Error = null, string? ErrorContains = null,
    double RealRelativeTolerance = 0, bool TextFractionalZeroPadding = false, string? ApiError = null, bool? InTransaction = null, bool BlobHex = false, int? ReferenceStep = null, int? ErrorExtended = null);
internal sealed record PortCase(Scenario Scenario, Original[] Expected);

internal static partial class Ports
{
    public static IEnumerable<PortCase> All()
    {
        var ports = new List<PortCase>();
        AddM18Memory(ports);
        AddValues(ports); AddSelect(ports); AddJoins(ports); AddAggregates(ports);
        AddSchema(ports); AddDml(ports); AddFunctions(ports); AddJson(ports); AddFts(ports); AddRtree(ports); AddTransactions(ports); AddStorage(ports); AddHistorical(ports); AddOverlap(ports);
        AddSmallSql(ports);
        AddExpandedSql(ports);
        AddWithoutRowidFkeys(ports);
        AddWithoutRowidTriggers(ports);
        AddWithoutRowidKeys(ports);
        return ports;
    }
    static partial void AddM18Memory(List<PortCase> ports);
    static partial void AddValues(List<PortCase> ports);
    static partial void AddSelect(List<PortCase> ports);
    static partial void AddJoins(List<PortCase> ports);
    static partial void AddAggregates(List<PortCase> ports);
    static partial void AddSchema(List<PortCase> ports);
    static partial void AddDml(List<PortCase> ports);
    static partial void AddFunctions(List<PortCase> ports);
    static partial void AddJson(List<PortCase> ports);
    static partial void AddFts(List<PortCase> ports);
    static partial void AddRtree(List<PortCase> ports);
    static partial void AddTransactions(List<PortCase> ports);
    static partial void AddStorage(List<PortCase> ports);
    static partial void AddHistorical(List<PortCase> ports);
    static partial void AddOverlap(List<PortCase> ports);
    static partial void AddSmallSql(List<PortCase> ports);
    static partial void AddExpandedSql(List<PortCase> ports);
    static partial void AddWithoutRowidFkeys(List<PortCase> ports);
    static partial void AddWithoutRowidTriggers(List<PortCase> ports);
    static partial void AddWithoutRowidKeys(List<PortCase> ports);
}

[TestFixture, NonParallelizable, Category("SqliteParity")]
internal sealed class SourcePortTests
{
    private static IEnumerable<TestCaseData> Cases() => Ports.All().Select(PortAdaptations.Prepare).Select(p =>
        AdmissionLanes.Case(new TestCaseData(p), "SQLiteParity[" + p.Scenario.Id + "]", p.Scenario));

    private sealed record Diagnostic(string Case,int Step,string Native,string PumaDB);
    private static readonly Dictionary<(string,int),Diagnostic> Diagnostics = System.Text.Json.JsonSerializer.Deserialize<Diagnostic[]>(
        File.ReadAllText(Path.Combine(TestContext.CurrentContext.TestDirectory,"DiagnosticExpectations.json")))!.ToDictionary(d=>(d.Case,d.Step));

    public static void Check(PortCase port, RunResult result, bool managed = false)
    {
        foreach (var original in port.Expected)
        {
            var observation = result.Observations[original.Step];
            if(original.InTransaction is not null) Assert.That(observation.InTransaction,Is.EqualTo(original.InTransaction),"Original transaction state");
            Assert.That(observation.ApiError, Is.EqualTo(original.ApiError), "Original managed API error intent");
            Assert.That(observation.Error?.Primary, Is.EqualTo(original.Error), "Original error intent: " + observation.Error);
            if (original.ErrorExtended is not null) Assert.That(observation.Error?.Extended, Is.EqualTo(original.ErrorExtended), "Original extended error intent");
            if (original.ErrorContains is not null)
            {
                string expected=original.ErrorContains;
                if(managed && Diagnostics.TryGetValue((port.Scenario.Id,original.Step),out var diagnostic))
                {
                    Assert.That(diagnostic.Native,Is.EqualTo(original.ErrorContains),"Reviewed diagnostic mapping must match the upstream assertion");
                    expected=diagnostic.PumaDB;
                }
                Assert.That(observation.Error?.Message, Does.Contain(expected));
            }
            if (original.ReferenceStep is { } reference)
            {
                Assert.That(reference, Is.InRange(0, original.Step - 1), "Original SQL reference precedes assertion");
                Assert.That(original.Values, Is.Empty, "SQL reference cannot replace a literal golden");
                var expected = result.Observations[reference];
                Assert.That(expected.Error, Is.Null, "Original reference SQL succeeded");
                Assert.That(expected.ApiError, Is.Null);
                Assert.That(observation.Results.Length, Is.EqualTo(expected.Results.Length));
                for (int set = 0; set < expected.Results.Length; set++)
                {
                    Assert.That(observation.Results[set].Columns, Is.EqualTo(expected.Results[set].Columns));
                    Compare.Rows(expected.Results[set].Rows, observation.Results[set].Rows, port.Scenario.Steps[original.Step].Order);
                }
                continue;
            }
            var values = observation.Results.SelectMany(r => r.Rows).SelectMany(r => r).ToArray();
            Assert.That(values, Has.Length.EqualTo(original.Values.Length), "Original Tcl result count");
            var step = port.Scenario.Steps[original.Step];
            if (step.Order == "multiset" || step.TieColumns is not null)
            {
                Assert.That(observation.Results, Has.Length.EqualTo(1));
                var rowSet = observation.Results[0]; int width = rowSet.Columns.Length;
                var sourceRows = original.Values.Chunk(width).ToArray();
                var aligned = new List<Cell>();
                for (int start = 0; start < sourceRows.Length;)
                {
                    int end = step.Order == "multiset" ? sourceRows.Length : start + 1;
                    while (end < sourceRows.Length && step.TieColumns!.All(i => sourceRows[start][i] == sourceRows[end][i])) end++;
                    var remaining = rowSet.Rows[start..end].ToList();
                    for (int row = start; row < end; row++)
                    {
                        int match = remaining.FindIndex(cells => cells.Length == width && Enumerable.Range(0, width).All(i => Matches(cells[i], sourceRows[row][i], original.RealRelativeTolerance, original.TextFractionalZeroPadding, original.BlobHex)));
                        Assert.That(match, Is.GreaterThanOrEqualTo(0), "Original row multiset/tie group at " + row);
                        aligned.AddRange(remaining[match]); remaining.RemoveAt(match);
                    }
                    start = end;
                }
                values = aligned.ToArray();
            }
            for (int i = 0; i < values.Length; i++)
            {
                var cell = values[i]; var expected = original.Values[i];
                if (cell.Type == "real")
                {
                    double e = expected switch { "Inf" => double.PositiveInfinity, "-Inf" => double.NegativeInfinity, _ => double.Parse(expected, CultureInfo.InvariantCulture) }, a = (double)cell.ToValue();
                    if (double.IsInfinity(e)) Assert.That(a, Is.EqualTo(e));
                    else Assert.That(a, Is.EqualTo(e).Within(Math.Abs(e) * original.RealRelativeTolerance), "Original REAL at " + i);
                }
                else
                {
                    string actual = cell.Type switch { "null" => "", "blob" => original.BlobHex ? cell.Value : System.Text.Encoding.UTF8.GetString((byte[])cell.ToValue()), _ => cell.Value };
                    Assert.That(EqualText(actual, expected, original.TextFractionalZeroPadding), Is.True, "Original Tcl value at " + i + ": " + actual + " != " + expected);
                }
            }
        }
    }

    private static bool EqualText(string actual, string expected, bool zeroPadding)
    {
        if (actual == expected) return true;
        // Only the reviewed trailing-zero branch of Tcl fpnum_compare. Do not
        // round text, ignore leading zeros or relax native/Puma storage types.
        return zeroPadding && System.Text.RegularExpressions.Regex.IsMatch(actual, @"^-?[0-9]+\.[0-9]+$") &&
            System.Text.RegularExpressions.Regex.IsMatch(expected, @"^-?[0-9]+\.[0-9]+$") && actual.TrimEnd('0') == expected.TrimEnd('0');
    }
    private static bool Matches(Cell cell, string expected, double tolerance, bool zeroPadding, bool blobHex)
    {
        if (cell.Type == "real")
        {
            double e = expected switch { "Inf" => double.PositiveInfinity, "-Inf" => double.NegativeInfinity, _ => double.Parse(expected, CultureInfo.InvariantCulture) };
            double a = (double)cell.ToValue();
            return a == e || Math.Abs(a - e) <= Math.Abs(e) * tolerance;
        }
        return EqualText(cell.Type switch { "null" => "", "blob" => blobHex ? cell.Value : System.Text.Encoding.UTF8.GetString((byte[])cell.ToValue()), _ => cell.Value }, expected, zeroPadding);
    }

    private WorkerClient _worker = null!;
    [OneTimeSetUp] public void StartWorker() => _worker = new();
    [OneTimeTearDown] public void StopWorker() => _worker.Dispose();
    // A budget breach still fails its case. Start a fresh process for the next
    // independent fixture instead of reporting hundreds of disposed-client errors.
    [SetUp] public void RecoverWorker() { if (_worker.IsDisposed) _worker = new(); }

    [TestCaseSource(nameof(Cases))]
    public void PreservesSourceExpectationAndNativeContract(PortCase port)
    {
        var scenario = SynchronousPolicy.Logical(port.Scenario);
        var response = _worker.Run(scenario);
        Assert.That(response.Failure, Is.Null);
        Compare.Runs(port.Scenario, PortAdaptations.NativePresentation(port,response.Native!), response.Puma!);
        TestContext.Out.WriteLine("Checking native source expectations"); Check(port, response.Native!);
        TestContext.Out.WriteLine("Checking PumaDB source expectations"); Check(port, response.Puma!, managed:true);
        TestContext.Out.WriteLine($"native={response.Native!.Milliseconds:F3}ms puma={response.Puma!.Milliseconds:F3}ms; clean={response.Puma.FilesCleaned}");
        TestContext.Out.WriteLine($"syncMode={PumaDB.Testing.TestSynchronous.Mode}; reducedSync={scenario.LogicalSynchronization && PumaDB.Testing.TestSynchronous.Mode == "default"}");
    }
}
