using System.Diagnostics;
using System.IO.Compression;
using System.Text.Json;
using PumaDB.SqliteParity;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("M19PublicTcl"), Category("M19slow")]
internal sealed class PublicTclCorpusPorts
{
    private static IEnumerable<TestCaseData> Sources()
    {
        using var file = File.OpenRead(Path.Combine(Oracle.Root, "tests/PumaDB.SqliteParityTests/UpstreamM19/public-tcl.json.gz"));
        using var zip = new GZipStream(file, CompressionMode.Decompress);
        using var manifest = JsonDocument.Parse(zip);
        foreach (var entry in manifest.RootElement.GetProperty("files").EnumerateArray())
        foreach (string mode in new[] { "NORMAL", "FULL" })
        {
            string source = entry.GetProperty("path").GetString()!;
            yield return new TestCaseData(source, mode).SetName($"SQLitePublicTcl[{source},{mode}]");
        }
    }

    [TestCaseSource(nameof(Sources))]
    public void CompleteOriginalGeneratedPopulationHasExactIdentityAndVerdict(string source, string mode)
    {
#if DEBUG
        const string configuration = "Debug";
#else
        const string configuration = "Release";
#endif
        string? evidence = Environment.GetEnvironmentVariable("PUMADB_PUBLIC_CORPUS_EVIDENCE");
        string output = evidence is null ? Path.Combine(Oracle.Root, "artifacts/m19-public/nunit-tcl", Guid.NewGuid().ToString("N")) : Path.GetFullPath(evidence, Oracle.Root);
        if (evidence is null)
            Run(["tools/m19/run.py", source, "--lane", "stress", "--backend", "puma", "--configuration", configuration,
                "--output", Path.Combine(output, configuration, "tcl", mode)], mode, 3_660_000);
        Run(["tools/m19/public_tcl.py", "--root", output, "--configuration", configuration, "--mode", mode, "--source", source], mode, 180_000);
    }

    [TestCase("NORMAL"), TestCase("FULL")]
    public void EveryOriginalFuzzyInputCompletesBothResourceFaultSchedules(string mode)
    {
#if DEBUG
        const string configuration = "Debug";
#else
        const string configuration = "Release";
#endif
        string? evidence = Environment.GetEnvironmentVariable("PUMADB_PUBLIC_CORPUS_EVIDENCE");
        string output = evidence is null ? Path.Combine(Oracle.Root, "artifacts/m19-public/nunit-faults", Guid.NewGuid().ToString("N"))
            : Path.Combine(Path.GetFullPath(evidence, Oracle.Root), configuration, "fault", mode);
        if (evidence is null)
            Run(["tools/m19/run.py", "test/fuzz_malloc.test", "--lane", "stress", "--backend", "puma", "--configuration", configuration, "--output", output], mode, 3_660_000, true);
        Run(["tools/m19/public_faults.py", output, "--configuration", configuration], mode, 60_000);
    }

    private static void Run(string[] args, string mode, int deadline, bool fault = false)
    {
        var start = new ProcessStartInfo(OperatingSystem.IsWindows() ? "python" : "python3") { WorkingDirectory = Oracle.Root, RedirectStandardOutput = true, RedirectStandardError = true };
        start.Environment["PYTHONUTF8"] = "1";
        foreach (string arg in args) start.ArgumentList.Add(arg);
        start.Environment["M19_SCHEDULE_DURABILITY"] = mode == "FULL" ? "Full" : "Normal";
        if (fault) start.Environment["M19_STORAGE_FAULT_MODEL"] = "owned-resource";
        using var process = Process.Start(start)!;
        var stdout = process.StandardOutput.ReadToEndAsync(); var stderr = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(deadline)) { process.Kill(true); Assert.Fail("Public Tcl qualification deadline"); }
        Assert.That(process.ExitCode, Is.Zero, stdout.GetAwaiter().GetResult() + stderr.GetAwaiter().GetResult());
    }
}
