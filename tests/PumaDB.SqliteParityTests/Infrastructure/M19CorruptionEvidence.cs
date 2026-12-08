using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace PumaDB.SqliteParityTests;

internal static class M19CorruptionEvidence
{
    internal static void Check(string path, string profile, JsonElement[] events)
    {
        if (path is "test/corruptG.test" or "test/corruptN.test")
        {
            bool managed = profile is "Normal/puma" or "Full/puma";
            Assert.That(profile, Is.AnyOf("original/native", "Normal/native", "Full/native", "Normal/puma", "Full/puma"));
            var assertions = M19OriginalSchedule.Assertions(events);
            if (path == "test/corruptG.test")
            {
                Assert.That(assertions.Keys, Is.EquivalentTo(new[] { "1.1", "1.2", "1.3", "1.4", "2.1" }.Select(id => ("corruptG-" + id, 1))));
                foreach (string id in new[] { "1.2", "1.3", "1.4", "2.1" })
                {
                    string diagnostic = managed && id == "1.3"
                        ? "0 {{t1abc: Invalid record header length.}}" : "1 {database disk image is malformed}";
                    Assert.That(M19JsonText.Get(assertions[("corruptG-" + id, 1)].GetProperty("expected")), Is.EqualTo(diagnostic));
                }
            }
            else
            {
                Assert.That(assertions, Has.Count.EqualTo(17));
                Assert.That(M19JsonText.Get(assertions[("corruptN-4.2", 1)].GetProperty("expected")),
                    Is.EqualTo(managed ? "1 {database disk image is malformed}" : "0 {}"));
                var protectedWrites = events.Where(e => e.GetProperty("kind").GetString() == "storage-corruption-protected-write").ToArray();
                Assert.That(protectedWrites, Has.Length.EqualTo(managed ? 1 : 0));
                if (managed)
                {
                    Assert.That(protectedWrites[0].GetProperty("id").GetString(), Is.EqualTo("corruptN-4.2"));
                    Assert.That(protectedWrites[0].GetProperty("detail").GetString(), Is.EqualTo("{1 1 2 2 2 3 3 3 4 4 5 6} {0 0 1}"));
                }
            }
            return;
        }
        if (path == "test/corrupt.test" && profile != "original/native")
        {
            string[] blocks = events.Where(e => e.GetProperty("kind").GetString() == "storage-corruption-block")
                .Select(e => e.GetProperty("detail").GetString()!).ToArray();
            Assert.That(blocks, Is.EqualTo(Enumerable.Range(1, 1538).Select(i => $"{i} {i * 256} 256")));
            return;
        }
        if (path != "test/corruptC.test" || profile == "original/native") return;
        string[] mutations = events.Where(e => e.GetProperty("kind").GetString() == "storage-corruption-mutation")
            .Select(e => e.GetProperty("detail").GetString()!).ToArray();
        Assert.That(mutations, Has.Length.EqualTo(9966));
        // Derived independently using the original seed-zero Tcl random stream.
        string digest = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\n', mutations) + "\n")));
        Assert.That(digest, Is.EqualTo("3f18d96bafcbf604a5bfe157ad64f1edc8d612dda6a8dad3b661c3e396dc932e"));
        var checks = events.Where(e => e.GetProperty("kind").GetString() == "storage-corruption-integrity").ToArray();
        Assert.That(checks, Has.Length.EqualTo(1));
        Assert.That(checks[0].GetProperty("id").GetString(), Is.EqualTo("corruptC-2.2"));
        string expected = profile.EndsWith("/puma", StringComparison.Ordinal)
            ? "0 {{Invalid B-tree cell offset.}}"
            : "0 {{*** in database main ***\nTree 2 page 2 cell 50: Offset 21124 out of range 540..1020} {database disk image is malformed}}";
        Assert.That(checks[0].GetProperty("detail").GetString(), Is.EqualTo(expected));
    }
}

[TestFixture, NonParallelizable, Category("ParityHarness"), Category("SqliteFast"), Category("M19")]
internal sealed class M19CorruptionContractTests
{
    [Test]
    public void CorruptionContractsRejectOkDiagnosticsMissingChecksAndMutatedRows()
    {
        using var ledger = JsonDocument.Parse(File.ReadAllText(Path.Combine(PumaDB.SqliteParity.Oracle.Root,
            "tests/PumaDB.SqliteParityTests/UpstreamM19/storage-schedules.json")));
        var sources = ledger.RootElement.GetProperty("files").EnumerateArray()
            .Where(s => s.GetProperty("path").GetString() is "test/corruptG.test" or "test/corruptN.test").ToArray();
        Assert.That(sources, Has.Length.EqualTo(2));
        foreach (var source in sources)
        {
            string path = source.GetProperty("path").GetString()!;
            var populations = source.GetProperty("evidence").GetProperty("populations").EnumerateArray().ToArray();
            Assert.That(populations.Select(p => p.GetProperty("profile").GetString()),
                Is.EquivalentTo(new[] { "original/native", "Normal/native", "Full/native", "Normal/puma", "Full/puma" }));
            foreach (var population in populations)
            {
                string file = Path.Combine(PumaDB.SqliteParity.Oracle.Root, population.GetProperty("events").GetString()!);
                byte[] bytes = File.ReadAllBytes(file);
                Assert.That(Convert.ToHexStringLower(SHA256.HashData(bytes)), Is.EqualTo(population.GetProperty("sha256").GetString()));
                var events = Encoding.UTF8.GetString(bytes).Split('\n', StringSplitOptions.RemoveEmptyEntries)
                    .Select(line => JsonSerializer.Deserialize<JsonElement>(line)).ToArray();
                string profile = population.GetProperty("profile").GetString()!;
                M19CorruptionEvidence.Check(path, profile, events);
                string id = path == "test/corruptG.test" ? "corruptG-1.3" : "corruptN-4.2";
                Assert.Throws<AssertionException>(() => M19CorruptionEvidence.Check(path, profile,
                    events.Where(e => e.GetProperty("id").GetString() != id).ToArray()));
                if (!profile.EndsWith("/puma", StringComparison.Ordinal)) continue;
                int index = Array.FindIndex(events, e => e.GetProperty("kind").GetString() == "assertion-end" && e.GetProperty("id").GetString() == id);
                var changed = events.ToArray();
                var record = System.Text.Json.Nodes.JsonNode.Parse(events[index].GetRawText())!;
                var detail = System.Text.Json.Nodes.JsonNode.Parse(record["detail"]!.GetValue<string>())!;
                detail["expected"] = "0 ok";
                record["detail"] = detail.ToJsonString();
                changed[index] = JsonSerializer.Deserialize<JsonElement>(record.ToJsonString());
                Assert.Throws<AssertionException>(() => M19CorruptionEvidence.Check(path, profile, changed));
                if (path != "test/corruptN.test") continue;
                int write = Array.FindIndex(events, e => e.GetProperty("kind").GetString() == "storage-corruption-protected-write");
                foreach (string invalid in new[] { "{1 1 2} {0 0 1}", "{1 1 2 2 2 3 3 3 4 4 5 6} {1 1 1}", "{1 1 2 2 2 3 3 3 4 4 5 6} {0 0 0}" })
                {
                    changed = events.ToArray();
                    record = System.Text.Json.Nodes.JsonNode.Parse(events[write].GetRawText())!;
                    record["detail"] = invalid;
                    changed[write] = JsonSerializer.Deserialize<JsonElement>(record.ToJsonString());
                    Assert.Throws<AssertionException>(() => M19CorruptionEvidence.Check(path, profile, changed));
                }
                Assert.Throws<AssertionException>(() => M19CorruptionEvidence.Check(path, profile, events.Where((_, i) => i != write).ToArray()));
                Assert.Throws<AssertionException>(() => M19CorruptionEvidence.Check(path, profile, [.. events, events[write]]));
            }
        }
    }
}
