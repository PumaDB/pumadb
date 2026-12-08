using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using PumaDB.SqliteParity;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("M19SltCorpus"), Category("M19slow")]
internal sealed class SqlLogicCorpusPorts
{
    private static IEnumerable<TestCaseData> Files()
    {
        using var manifest = JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root, "tests/PumaDB.SqliteParityTests/UpstreamM19/slt-corpus.json")));
        int ordinal = 0;
        foreach (var entry in manifest.RootElement.GetProperty("files").EnumerateArray())
        {
            foreach (string mode in new[] { "NORMAL", "FULL" })
                yield return new TestCaseData(entry.Clone(), mode, manifest.RootElement.GetProperty("root").GetString()!).SetName($"SQLiteLogicCorpus[{entry.GetProperty("path").GetString()},{mode}]")
                    .SetCategory($"M19SltCorpusShard{ordinal % 16:D2}");
            ordinal++;
        }
    }

    [TestCaseSource(nameof(Files))]
    public void CompleteOriginalFileMatchesGoldenAndIndependentNative(JsonElement entry, string mode, string corpusRoot)
    {
        string source = entry.GetProperty("path").GetString()!;
        Assert.That(Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(Path.Combine(Oracle.Root, corpusRoot, source)))),
            Is.EqualTo(entry.GetProperty("sha256").GetString()), "Pinned original source changed");
        string name = source[5..^5].Replace("/", "__", StringComparison.Ordinal);
        string? evidence = Environment.GetEnvironmentVariable("PUMADB_SLT_CORPUS_EVIDENCE");
        string output = evidence is null ? Path.Combine(Oracle.Root, "artifacts/m19-slt/nunit", Guid.NewGuid().ToString("N")) : Path.GetFullPath(evidence, Oracle.Root);
        if (evidence is null)
        {
#if DEBUG
            const string configuration = "Debug";
#else
            const string configuration = "Release";
#endif
            var start = new ProcessStartInfo(OperatingSystem.IsWindows() ? "python" : "python3") { WorkingDirectory = Oracle.Root, RedirectStandardOutput = true, RedirectStandardError = true };
            start.Environment["PYTHONUTF8"] = "1";
            foreach (string arg in new[] { "tools/m19/run_slt_corpus.py", "--file", source, "--mode", mode, "--workers", "1", "--output", output, "--configuration", configuration }) start.ArgumentList.Add(arg);
            using var process = Process.Start(start)!;
            var stdout = process.StandardOutput.ReadToEndAsync(); var stderr = process.StandardError.ReadToEndAsync();
            if (!process.WaitForExit(3_660_000)) { process.Kill(true); Assert.Fail("SLT file supervisor exceeded deadline"); }
            Assert.That(process.ExitCode, Is.Zero, stdout.GetAwaiter().GetResult() + stderr.GetAwaiter().GetResult());
        }
        string folder = Path.Combine(output, mode, name);
        using var supervision = JsonDocument.Parse(File.ReadAllText(Path.Combine(folder, "supervision.json")));
        Assert.That(supervision.RootElement.GetProperty("exitCode").GetInt32(), Is.Zero);
        Assert.That(supervision.RootElement.GetProperty("stopped").ValueKind, Is.EqualTo(JsonValueKind.Null));
        Assert.That(supervision.RootElement.GetProperty("minimumFreeFraction").GetDouble(), Is.GreaterThanOrEqualTo(.20));
        using var receipt = JsonDocument.Parse(File.ReadAllText(Path.Combine(folder, "summary.json")));
        JsonElement run = receipt.RootElement;
        Assert.That(run.GetProperty("complete").GetBoolean(), Is.True, run.ToString());
        Assert.That(run.GetProperty("clean").GetBoolean(), Is.True);
        Assert.That(run.GetProperty("mode").GetString(), Is.EqualTo(mode));
        Assert.That(run.GetProperty("sourceSha256").GetString(), Is.EqualTo(entry.GetProperty("sha256").GetString()));
        Assert.That(run.GetProperty("coverageSha256").GetString(), Is.EqualTo(entry.GetProperty("coverageSha256").GetString()));
        Assert.That(run.GetProperty("processed").GetInt32(), Is.EqualTo(entry.GetProperty("counts").TryGetProperty("records", out var count) ? count.GetInt32() : 0));
        Assert.That(run.GetProperty("nativeSha256").GetString(), Is.EqualTo(Oracle.BinarySha256));
        foreach (var (property, assembly) in new[] { ("engineSha256", typeof(PumaDB.Api.Database).Assembly), ("workerSha256", typeof(SqlLogicCorpus).Assembly) })
            Assert.That(run.GetProperty(property).GetString(), Is.EqualTo(Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(assembly.Location)))), "Evidence must match the executing binaries");
        Assert.That(run.GetProperty("eventsSha256").GetString(), Is.EqualTo(Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(Path.Combine(folder, "records.jsonl.gz"))))));
        TestContext.Out.WriteLine($"Complete source records={run.GetProperty("processed")}; queries={run.GetProperty("queries")}; statements={run.GetProperty("statements")}; mode={mode}");
    }
}
