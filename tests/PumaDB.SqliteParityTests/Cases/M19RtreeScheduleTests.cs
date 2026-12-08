using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using PumaDB.Api;
using PumaDB.SqliteParity;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteSlow"), Category("M19"), Category("M19Rtree")]
internal sealed class M19RtreeScheduleTests
{
    private static IEnumerable<TestCaseData> Sources()
    {
        using var ledger = JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root,
            "tests/PumaDB.SqliteParityTests/UpstreamM19/rtree-schedules.json")));
        foreach (var source in ledger.RootElement.GetProperty("files").EnumerateArray())
        {
            string path = source.GetProperty("path").GetString()!;
            yield return new TestCaseData(path).SetName($"M19Rtree[{path}:Normal+Full]");
        }
    }

    [TestCaseSource(nameof(Sources))]
    public void CompleteOriginalAndBothWalPopulationsRetainEveryNamedAssertion(string source)
    {
        string output = "artifacts/m19-rtree/nunit/" + Guid.NewGuid().ToString("N");
        string? receipt = Environment.GetEnvironmentVariable("PUMADB_RTREE_RECEIPT");
        List<string> arguments;
        if (receipt is null)
            arguments = ["tools/m19/run_rtree_schedules.py", source, "--output", output, "--verify"];
        else
        {
            // A full live capture may be shared by the NUnit owners, provided
            // its frozen production binary is exactly the one under test.
            using var report = JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root, receipt)));
            using var assembly = File.OpenRead(typeof(Database).Assembly.Location);
            string digest = Convert.ToHexString(SHA256.HashData(assembly)).ToLowerInvariant();
            Assert.That(report.RootElement.GetProperty("engineSha256").GetString(), Is.EqualTo(digest));
            Directory.CreateDirectory(Path.Combine(Oracle.Root, output));
            arguments = ["tools/m19/qualify_rtree.py", "--report", receipt, "--source", source,
                "--output", output + "/qualification.json"];
        }
        Run(arguments, 3600);
        if (receipt is null) AssertEngine(output + "/report.json");
    }

    [Test, Category("SqliteFast")]
    public void NativeSupervisorFreezesTheEngineUnderTest()
    {
        string output = "artifacts/m19-rtree/worker-controls/" + Guid.NewGuid().ToString("N");
        Run(["-c", "import hashlib,json,sys; from pathlib import Path; sys.path.insert(0,'tools/m19'); " +
            "from run_rtree_schedules import freeze; h=freeze(Path(sys.argv[1])); " +
            "(h.parent/'report.json').write_text(json.dumps({'engineSha256':hashlib.sha256((h/'worker/PumaDB.dll').read_bytes()).hexdigest()}))",
            output], 60);
        AssertEngine(output + "/report.json");
    }

    private static void AssertEngine(string receipt)
    {
        string path = Path.Combine(Oracle.Root, receipt);
        using var report = JsonDocument.Parse(File.ReadAllText(path));
        using var assembly = File.OpenRead(typeof(Database).Assembly.Location);
        string expected = Convert.ToHexStringLower(SHA256.HashData(assembly));
        Assert.That(report.RootElement.GetProperty("engineSha256").GetString(), Is.EqualTo(expected),
            "The frozen Tcl worker must execute the engine configuration under test");
        TestContext.WriteLine($"Frozen worker engine SHA-256: {expected}; receipt: {receipt}; " +
            $"receipt SHA-256: {Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(path)))}");
    }

    [Test]
    public void OriginalAndAuxiliaryFaultSchedulesReachEveryResourceBoundary()
    {
        string output = "artifacts/m19-rtree/nunit-faults/" + Guid.NewGuid().ToString("N");
        List<string> arguments = ["tools/m19/run_rtree_faults.py", "--output", output];
        if (Environment.GetEnvironmentVariable("PUMADB_RTREE_FAULT_RECEIPT") is { } receipt)
        {
            using var report = JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root, receipt)));
            using var assembly = File.OpenRead(typeof(Database).Assembly.Location);
            Assert.That(report.RootElement.GetProperty("engineSha256").GetString(),
                Is.EqualTo(Convert.ToHexString(SHA256.HashData(assembly)).ToLowerInvariant()));
            arguments.AddRange(["--verify-report", receipt]);
        }
        Run(arguments, 7200);
        AssertEngine(output + "/qualification.json");
    }

    internal static void Run(IEnumerable<string> arguments, int seconds)
    {
        var start = new ProcessStartInfo(OperatingSystem.IsWindows() ? "python" : "python3")
        {
            WorkingDirectory = Oracle.Root,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        foreach (string argument in arguments) start.ArgumentList.Add(argument);
        start.Environment["PYTHONUTF8"] = "1";
        #if DEBUG
        const string configuration = "Debug";
        #else
        const string configuration = "Release";
        #endif
        start.Environment["PUMADB_CORPUS_WORKER"] = Path.Combine(Oracle.Root,
            $"tests/PumaDB.SqliteParityTests/Worker/bin/{configuration}/net10.0/PumaDB.SqliteParityWorker.dll");
        using var process = Process.Start(start)!;
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        try
        {
            Assert.That(process.WaitForExit(seconds * 1000), Is.True, "Complete RTREE source exceeded its budget");
            Assert.That(process.ExitCode, Is.Zero, stdout.GetAwaiter().GetResult() + stderr.GetAwaiter().GetResult());
        }
        finally
        {
            if (!process.HasExited) process.Kill(true);
        }
    }
}
