using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using PumaDB.SqliteParity;
using static PumaDB.SqliteParityTests.M19OriginalSchedule;
using static PumaDB.SqliteParityTests.M19TclAdapterTests;

namespace PumaDB.SqliteParityTests;

// The source visits every instruction/progress position in each execution
// model. Different program lengths require complete independent populations.
internal sealed class M19CalibratedInterruptSchedule
{
    private Dictionary<(string, int), JsonElement>? _original;
    private readonly HashSet<string> _qualifiedModes = [];

    internal void Verify(JsonElement source, JsonElement item, string mode)
    {
        Assert.That(source.GetProperty("populationContract").GetString(), Is.EqualTo("calibrated-interrupt"));
        string script = File.ReadAllText(Path.Combine(Oracle.Root, "vendor/sqlite/source/test/interrupt.test"));
        Assert.That(Hash(script), Is.EqualTo(source.GetProperty("sourceSha256").GetString()));
        if (_original is null)
        {
            _original = Assertions(Run(script, "native", sourceFileName: "interrupt.test", timeoutSeconds: 600));
            AssertPopulation(_original, source.GetProperty("cases"), "originalExpected", "commandSha256");
            Assert.That(_original, Has.Count.EqualTo(source.GetProperty("originalCount").GetInt32()));
        }
        Check(_original[(item.GetProperty("id").GetString()!, item.GetProperty("occurrence").GetInt32())], item,
            "originalExpected", "commandSha256");
        if (!_qualifiedModes.Contains(mode))
        {
            string modern = Patch(script, source.GetProperty("patches"));
            Assert.That(Hash(modern), Is.EqualTo(source.GetProperty("modernSourceSha256").GetString()));
            var native = Run(modern, "native", sourceFileName: "interrupt.test", timeoutSeconds: 600, durability: mode);
            var managed = Run(modern, "puma", sourceFileName: "interrupt.test", timeoutSeconds: 600, durability: mode);
            AssertPopulation(Assertions(native), source.GetProperty("nativePopulation"), "modernExpected", "modernCommandSha256");
            AssertPopulation(Assertions(managed), source.GetProperty("ownedPopulation"), "modernExpected", "modernCommandSha256");
            Assert.That(Assertions(native), Has.Count.EqualTo(source.GetProperty("retainedCount").GetInt32()));
            Assert.That(Assertions(managed), Has.Count.EqualTo(source.GetProperty("managedRetainedCount").GetInt32()));
            Assert.That(CommonTrace(managed), Is.EqualTo(CommonTrace(native)));
            _qualifiedModes.Add(mode);
        }
    }

    private static void AssertPopulation(Dictionary<(string, int), JsonElement> actual, JsonElement declared,
        string expected, string command)
    {
        var cases = declared.EnumerateArray().ToDictionary(c => (c.GetProperty("id").GetString()!, c.GetProperty("occurrence").GetInt32()));
        Assert.That(actual.Keys, Is.EqualTo(cases.Keys), "Complete ordered generated population");
        foreach (var (key, value) in cases) Check(actual[key], value, expected, command);
        foreach (var (prefix, first) in new[] { ("interrupt-1.2.", 1), ("interrupt-2.2.", 101) })
        {
            string[] ids = actual.Keys.Select(k => k.Item1).Where(id => id.StartsWith(prefix, StringComparison.Ordinal)).ToArray();
            string terminal = ids.Single(id => id.EndsWith(".99", StringComparison.Ordinal));
            int last = int.Parse(terminal[prefix.Length..^3], CultureInfo.InvariantCulture);
            Assert.That(last, Is.GreaterThan(first), "Each operation must actually be interrupted before succeeding");
            var positions = Enumerable.Range(first, last - first).SelectMany(i => new[] { prefix + i + ".1", prefix + i + ".2" })
                .Concat([prefix + last + ".1", terminal]);
            Assert.That(ids, Is.EqualTo(positions), "No cancellation/rollback-check position may be sampled");
        }
        int[] groups = actual.Keys.Select(k => Regex.Match(k.Item1, @"^interrupt-4\.(\d+)\.1$"))
            .Where(m => m.Success).Select(m => int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture)).ToArray();
        Assert.That(groups.Length, Is.GreaterThan(100));
        Assert.That(groups, Is.EqualTo(Enumerable.Range(1, groups.Length)));
        foreach (int point in Enumerable.Range(0, 10).Select(i => i * 5 + 1))
            for (int step = 1; step <= 5; step++) Assert.That(actual.ContainsKey(($"interrupt-3.{point}.{step}", 1)), Is.True);
    }

    private static string[] CommonTrace(JsonElement[] events)
    {
        var common = new List<string>();
        foreach (var entry in events)
        {
            string kind = entry.GetProperty("kind").GetString()!;
            string id = entry.GetProperty("id").GetString()!;
            bool calibrated = id.StartsWith("interrupt-1.2.", StringComparison.Ordinal) ||
                id.StartsWith("interrupt-2.2.", StringComparison.Ordinal) || id.StartsWith("interrupt-4.", StringComparison.Ordinal);
            if (kind is not ("sql-start" or "typed-row" or "sql-end" or "observation")) continue;
            var detail = JsonNode.Parse(entry.GetProperty("detail").GetString()!)!;
            // Callback positions are not equivalent native instructions.
            // Validate all actual errors/counters, including calibrated loops,
            // then compare common SQL, bindings, typed rows and observations.
            if (kind == "sql-end")
            {
                int code = int.Parse(detail["extended"]!.ToString(), CultureInfo.InvariantCulture);
                Assert.That(detail["tclCode"]!.GetValue<int>(), Is.EqualTo(code == 0 ? 0 : 1));
                Assert.That(code, Is.AnyOf(0, 1, 9));
                Assert.That(detail["error"]!.GetValue<string>(), Is.EqualTo(code switch
                { 0 => "", 9 => "interrupted", _ => "cannot rollback - no transaction is active" }));
                Assert.That(detail["changes"]!.GetValue<long>(), Is.InRange(0, 64));
                Assert.That(detail["totalChanges"]!.GetValue<long>(), Is.InRange(0, 192));
                Assert.That(detail["lastInsertRowId"]!.GetValue<long>(), Is.InRange(0, 64));
                continue;
            }
            if (calibrated) continue;
            detail.AsObject().Remove("call");
            if (kind == "typed-row")
            {
                var cells = detail["row"]!.AsArray();
                foreach (var cell in cells) cell!.AsObject().Remove("Bytes");
                if (detail["columns"]!.AsArray().Select(c => c!.GetValue<string>()).SequenceEqual(["busy", "log", "checkpointed"]))
                {
                    Assert.That(cells.Select(c => c!["Type"]!.GetValue<string>()), Is.EqualTo(new[] { "integer", "integer", "integer" }));
                    Assert.That(cells.Select(c => c!["Value"]!.GetValue<string>()), Is.EqualTo(new[] { "0", "0", "0" }));
                }
            }
            common.Add(kind + "|" + id + "|" + detail.ToJsonString());
        }
        return common.ToArray();
    }
}
