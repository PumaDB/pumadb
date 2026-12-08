using System.Diagnostics;
using System.IO.Compression;
using System.Text.Json;
using PumaDB.Api;
using PumaDB.SqliteParity;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("M19PublicCorpus"), Category("M19slow")]
internal sealed class PublicCorpusPorts
{
    private static IEnumerable<TestCaseData> Files()
    {
        foreach (string kind in new[] { "sample", "fuzz", "seed" })
        {
            using var manifest = ReadManifest(kind);
            foreach (var entry in manifest.RootElement.GetProperty("files").EnumerateArray())
                if (entry.GetProperty("disposition").GetString() == "execute")
                    foreach (string mode in new[] { "NORMAL", "FULL" })
                        yield return new TestCaseData(kind, entry.Clone(), mode).SetName($"SQLitePublicCorpus[{kind},{entry.GetProperty("path").GetString()},{mode}]");
        }
    }

    private static JsonDocument ReadManifest(string kind)
    {
        string name = kind == "fuzz" ? "fuzz-corpus.json.gz" : kind == "seed" ? "public-seeds.json" : "sample-corpus.json";
        using var file = File.OpenRead(Path.Combine(Oracle.Root, "tests/PumaDB.SqliteParityTests/UpstreamM19", name));
        if (kind != "fuzz") return JsonDocument.Parse(file);
        using var zip = new GZipStream(file, CompressionMode.Decompress);
        return JsonDocument.Parse(zip);
    }

    [TestCaseSource(nameof(Files))]
    public void EveryOriginalInputHasACompletedIsolatedExecution(string kind, JsonElement entry, string mode)
    {
#if DEBUG
        const string configuration = "Debug";
#else
        const string configuration = "Release";
#endif
        Oracle.Load();
        string source = entry.GetProperty("path").GetString()!;
        string? evidence = Environment.GetEnvironmentVariable("PUMADB_PUBLIC_CORPUS_EVIDENCE");
        string output = evidence is null ? Path.Combine(Oracle.Root, "artifacts/m19-public/nunit", Guid.NewGuid().ToString("N"))
            : Path.Combine(Path.GetFullPath(evidence, Oracle.Root), configuration, kind);
        if (evidence is null)
        {
            var start = new ProcessStartInfo(OperatingSystem.IsWindows() ? "python" : "python3") { WorkingDirectory = Oracle.Root, RedirectStandardOutput = true, RedirectStandardError = true };
            start.Environment["PYTHONUTF8"] = "1";
            foreach (string arg in new[] { "tools/m19/run_public_corpus.py", "--kind", kind, "--file", source, "--mode", mode, "--workers", "1", "--output", output, "--configuration", configuration }) start.ArgumentList.Add(arg);
            using var process = Process.Start(start)!;
            var stdout = process.StandardOutput.ReadToEndAsync(); var stderr = process.StandardError.ReadToEndAsync();
            if (!process.WaitForExit(3_660_000)) { process.Kill(true); Assert.Fail("Public corpus supervisor deadline"); }
            Assert.That(process.ExitCode, Is.Zero, stdout.GetAwaiter().GetResult() + stderr.GetAwaiter().GetResult());
        }
        int count = entry.GetProperty("cases").GetArrayLength();
        int batchSize = kind == "fuzz" ? 100 : count;
        int actualCount = 0;
        for (int start = 0; start < count; start += batchSize)
        {
            string folder = Path.Combine(output, mode, source.Replace("/", "__", StringComparison.Ordinal) + (kind == "fuzz" ? $"__{start:D6}" : ""));
            using var supervision = JsonDocument.Parse(File.ReadAllText(Path.Combine(folder, "supervision.json")));
            var status = supervision.RootElement;
            Assert.That(status.GetProperty("complete").GetBoolean(), Is.True, status.ToString());
            Assert.That(status.GetProperty("exitCode").GetInt32(), Is.Zero);
            Assert.That(status.GetProperty("stopped").ValueKind, Is.EqualTo(JsonValueKind.Null));
            Assert.That(status.GetProperty("minimumFreeFraction").GetDouble(), Is.GreaterThanOrEqualTo(.20));
            using var receipt = JsonDocument.Parse(File.ReadAllText(Path.Combine(folder, "summary.json")));
            var run = receipt.RootElement;
            Assert.That(run.GetProperty("complete").GetBoolean(), Is.True, run.ToString());
            Assert.That(run.GetProperty("clean").GetBoolean(), Is.True);
            Assert.That(run.GetProperty("mode").GetString(), Is.EqualTo(mode));
            Assert.That(run.GetProperty("sourceSha256").GetString(), Is.EqualTo(entry.GetProperty("sha256").GetString()));
            Assert.That(run.GetProperty("nativeSha256").GetString(), Is.EqualTo(Oracle.BinarySha256));
            Assert.That(run.GetProperty("engineSha256").GetString(), Is.EqualTo(SampleCorpus.HashFile(typeof(Database).Assembly.Location)));
            Assert.That(run.GetProperty("workerSha256").GetString(), Is.EqualTo(SampleCorpus.HashFile(typeof(FuzzCorpus).Assembly.Location)));
            int expected = Math.Min(batchSize, count - start);
            Assert.That(run.GetProperty("processed").GetInt32(), Is.EqualTo(expected));
            string records = Path.Combine(folder, kind == "sample" ? "records.json" : "records.jsonl");
            Assert.That(run.GetProperty("recordsSha256").GetString(), Is.EqualTo(SampleCorpus.HashFile(records)));
            if (kind == "fuzz")
            {
                int ordinal = start;
                foreach (string line in File.ReadLines(records))
                {
                    using var row = JsonDocument.Parse(line);
                    Assert.That(row.RootElement.GetProperty("status").GetString(), Is.EqualTo("passed"));
                    Assert.That(JsonElement.DeepEquals(row.RootElement.GetProperty("item"), entry.GetProperty("cases")[ordinal++]), Is.True, "Every DB/SQL combination and payload hash must retain its exact ordinal");
                }
                Assert.That(ordinal, Is.EqualTo(start + expected));
            }
            else if (kind == "sample")
            {
                using var rows = JsonDocument.Parse(File.ReadAllText(records));
                Assert.That(rows.RootElement.GetArrayLength(), Is.EqualTo(expected));
                int ordinal = 0;
                foreach (var row in rows.RootElement.EnumerateArray())
                {
                    var original = entry.GetProperty("cases")[ordinal++];
                    Assert.That(row.GetProperty("id").GetString(), Is.EqualTo(original.GetProperty("id").GetString()));
                    bool memo = original.TryGetProperty("op", out var op) && op.GetString() == "memo";
                    Assert.That(row.GetProperty("status").GetString(), Is.EqualTo(memo ? "memo" : "passed"));
                    if (!memo) Assert.That(row.GetProperty("sql").GetString(), Is.EqualTo(original.GetProperty("sql").GetString()));
                }
            }
            else
            {
                int ordinal = 0;
                foreach (string line in File.ReadLines(records))
                {
                    using var row = JsonDocument.Parse(line);
                    var original = entry.GetProperty("cases")[ordinal++];
                    Assert.That(row.RootElement.GetProperty("passed").GetBoolean(), Is.True);
                    Assert.That(row.RootElement.GetProperty("id").GetString(), Is.EqualTo(original.GetProperty("id").GetString()));
                    Assert.That(row.RootElement.GetProperty("sql").GetString(), Is.EqualTo(original.GetProperty("sql").GetString()));
                }
                Assert.That(ordinal, Is.EqualTo(expected));
            }
            actualCount += expected;
        }
        Assert.That(actualCount, Is.EqualTo(count));
        TestContext.Out.WriteLine($"{source}: {actualCount} complete original records; {mode}");
    }
}
