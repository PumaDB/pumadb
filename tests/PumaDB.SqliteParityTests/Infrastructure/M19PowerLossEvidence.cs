using System.Text.Json;
using System.Text.RegularExpressions;

namespace PumaDB.SqliteParityTests;

internal static class M19PowerLossEvidence
{
    internal static void Check(string path, JsonElement[] events)
    {
        if (path == "test/tkt-fc62af4523.test")
        {
            var cut = events.Where(e => e.GetProperty("kind").GetString() == "storage-ticket-cut").ToArray();
            Assert.That(cut, Has.Length.EqualTo(1));
            Assert.That(cut[0].GetProperty("id").GetString(), Is.EqualTo("tkt-fc62af4523.5"));
            using var json = JsonDocument.Parse(cut[0].GetProperty("detail").GetString()!);
            var receipt = json.RootElement;
            if (OperatingSystem.IsWindows())
            {
                Assert.That(receipt.GetProperty("method").GetString(), Is.EqualTo("TerminateProcess"));
                Assert.That(receipt.GetProperty("exitCode").GetInt32(), Is.EqualTo(137));
            }
            Assert.That(receipt.GetProperty("pid").GetInt32(), Is.Positive);
            Assert.That(receipt.GetProperty("lastCommitPages").GetInt32(), Is.Zero);
            long extent = receipt.GetProperty("walBytes").GetInt64();
            Assert.That(extent, Is.GreaterThan(32));
            Assert.That((extent - 32) % (receipt.GetProperty("pageSize").GetInt32() + 24), Is.Zero);
            Assert.That(receipt.GetProperty("rows").GetProperty("ErrorCode").GetInt32(), Is.Zero);
            var rows = receipt.GetProperty("rows").GetProperty("Rows");
            Assert.That(rows.GetArrayLength(), Is.EqualTo(1));
            Assert.That(rows[0].EnumerateArray().Select(c => c.GetProperty("Value").GetString()),
                Is.EqualTo(new[] { "64", "201", "201", "400", "400" }));
            foreach (string sql in new[] { "PRAGMA cache_size = 10;", "BEGIN;", "UPDATE t1 SET b = randomblob(400);", "UPDATE t1 SET a = randomblob(201);" })
                Assert.That(receipt.GetProperty("sql").GetString(), Does.Contain(sql));
            return;
        }
        if (path is "test/trans.test" or "test/avtrans.test")
        {
            string name = Path.GetFileNameWithoutExtension(path);
            string[] expectedCuts = name == "trans" ? ["trans-8.1", "trans-8.4"] : ["avtrans-8.1"];
            var actualCuts = events.Where(e => e.GetProperty("kind").GetString() == "storage-process-cut").ToArray();
            Assert.That(actualCuts.Select(e => e.GetProperty("id").GetString()), Is.EqualTo(expectedCuts));
            var processes = new HashSet<int>();
            foreach (var cut in actualCuts)
            {
                var match = Regex.Match(cut.GetProperty("detail").GetString()!,
                    @"\Apid ([1-9][0-9]*) signal " + (OperatingSystem.IsWindows() ? "TerminateProcess" : "SIGKILL") +
                    @" flushedWalBytes ([0-9]+) rows \{(.*)\} sql \{(.*)\}\z", RegexOptions.Singleline);
                Assert.That(match.Success, Is.True, "Missing actual process-cut receipt");
                Assert.That(processes.Add(int.Parse(match.Groups[1].Value)), Is.True);
                Assert.That(long.Parse(match.Groups[2].Value), Is.GreaterThan(32));
                using var response = JsonDocument.Parse(match.Groups[3].Value);
                Assert.That(response.RootElement.GetProperty("ErrorCode").GetInt32(), Is.Zero);
                var rows = response.RootElement.GetProperty("Rows").EnumerateArray().ToArray();
                Assert.That(rows.Select(r => r.GetArrayLength()), Is.EqualTo(new[] { 1, 1 }));
                Assert.That(rows.Select(r => r[0].GetProperty("Type").GetString()), Is.All.EqualTo("integer"));
                Assert.That(rows.Select(r => r[0].GetProperty("Value").GetString()), Is.EqualTo(new[] { "0", "1001" }));
                foreach (string statement in new[] { "BEGIN;", "CREATE TABLE t3 AS SELECT * FROM t2;", "DELETE FROM t2;" })
                    Assert.That(match.Groups[4].Value, Does.Contain(statement));
            }
            return;
        }
        if (path is not ("test/walcrash3.test" or "test/walcrash4.test")) return;
        var expected = new Dictionary<string, int>();
        bool onSync = path == "test/walcrash3.test";
        if (onSync)
        {
            for (int seed = 2; seed < 10000; seed++) expected.Add($"walcrash3-2.{seed}.1", seed);
        }
        else
        {
            for (int extra = 0; extra < 10; extra++)
            for (int iteration = 0; iteration < 10; iteration++)
                expected.Add($"walcrash4-1.nExtra={extra}.i={iteration}.1", extra * 10 + iteration + 1);
        }
        var nativeChecks = events.Where(e => e.GetProperty("kind").GetString() == "storage-power-loss-native-integrity").ToArray();
        Assert.That(nativeChecks.Select(e => e.GetProperty("id").GetString()), Is.EquivalentTo(expected.Keys));
        Assert.That(nativeChecks.Select(e => e.GetProperty("detail").GetString()), Is.All.EqualTo("ok"));
        var cuts = events.Where(e => e.GetProperty("kind").GetString() == "storage-power-loss").ToArray();
        Assert.That(cuts.Select(e => e.GetProperty("id").GetString()), Is.EquivalentTo(expected.Keys));
        foreach (var cut in cuts)
        {
            using var receipt = JsonDocument.Parse(cut.GetProperty("detail").GetString()!);
            var r = receipt.RootElement;
            Assert.That(r.GetProperty("Seed").GetInt32(), Is.EqualTo(expected[cut.GetProperty("id").GetString()!]));
            Assert.That(r.GetProperty("SectorSize").GetInt32(), Is.EqualTo(4096));
            Assert.That(r.GetProperty("Characteristics").GetInt32(), Is.Zero);
            Assert.That(r.GetProperty("MatchingSyncs").GetInt32(), Is.EqualTo(onSync ? 2 : 0));
            Assert.That(r.GetProperty("PendingEntries").GetInt32(), Is.EqualTo(r.GetProperty("Actions").GetArrayLength()));
            Assert.That(r.GetProperty("PendingEntries").GetInt32(), Is.EqualTo(
                r.GetProperty("Written").GetInt32() + r.GetProperty("Omitted").GetInt32() + r.GetProperty("Torn").GetInt32()));
            string[] actions = r.GetProperty("Actions").EnumerateArray().Select(a => a.GetProperty("Action").GetString()!).ToArray();
            Assert.That(actions, Is.All.AnyOf("write", "omit", "tear"));
            Assert.That(actions.Count(a => a == "write"), Is.EqualTo(r.GetProperty("Written").GetInt32()));
            Assert.That(actions.Count(a => a == "omit"), Is.EqualTo(r.GetProperty("Omitted").GetInt32()));
            Assert.That(actions.Count(a => a == "tear"), Is.EqualTo(r.GetProperty("Torn").GetInt32()));
        }
    }
}
