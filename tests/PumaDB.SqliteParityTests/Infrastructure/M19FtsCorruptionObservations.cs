using System.Text.Json;
using System.Text.Json.Nodes;
using PumaDB.SqliteParity;

namespace PumaDB.SqliteParityTests;

internal static partial class M19FtsContracts
{
    // Native catchsql discards partial rows, and corruption regex assertions
    // accept different detail text. Preserve exact raw outcomes before their
    // reviewed projection; the original assertions themselves remain intact.
    internal static JsonElement[] CorruptionObservations(JsonElement[] events, string source, string backend)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root,
            "tests/PumaDB.SqliteParityTests/UpstreamM19/fts-corruption-cases.json")));
        var profile = document.RootElement.GetProperty("sources").GetProperty(source);
        Assert.That(M19OriginalSchedule.Hash(File.ReadAllText(Path.Combine(Oracle.Root, "vendor/sqlite/source", source))),
            Is.EqualTo(profile.GetProperty("sourceSha256").GetString()));
        var review = profile.GetProperty("observed");
        var calls = review.GetProperty("calls").EnumerateArray().ToDictionary(c => c.GetProperty("call").GetInt32());
        var owners = review.GetProperty("assertions").EnumerateArray().ToDictionary(c =>
            (c.GetProperty("id").GetString()!, c.GetProperty("occurrence").GetInt32()));
        Dictionary<string, int> counts = [];
        HashSet<int> seen = [];
        HashSet<(string, int)> ended = [];
        List<JsonElement> result = [];
        (string, int)? active = null;
        int? pending = null;
        int observation = 0;
        JsonArray rows = [];
        foreach (var e in events)
        {
            string kind = e.GetProperty("kind").GetString()!, id = e.GetProperty("id").GetString()!;
            var output = e;
            if (kind == "assertion-start")
            {
                int occurrence = counts.GetValueOrDefault(id) + 1;
                counts[id] = occurrence;
                Assert.That(active, Is.Null);
                if (owners.TryGetValue((id, occurrence), out var rule))
                {
                    using var start = JsonDocument.Parse(M19JsonText.Get(e.GetProperty("detail")));
                    Assert.That(M19JsonText.Hash(M19JsonText.Get(start.RootElement.GetProperty("command"))),
                        Is.EqualTo(rule.GetProperty("commandSha256").GetString()));
                    Assert.That(M19JsonText.Get(start.RootElement.GetProperty("expected")),
                        Is.EqualTo(M19JsonText.Get(rule.GetProperty("expected"))));
                    Assert.That(rule.GetProperty("reason").GetString(), Is.Not.Empty);
                    active = (id, occurrence);
                    observation = 0;
                }
            }
            if (kind is "sql-start" or "typed-row" or "sql-end")
            {
                using var detail = JsonDocument.Parse(M19JsonText.Get(e.GetProperty("detail")));
                var d = detail.RootElement;
                int call = d.GetProperty("call").GetInt32();
                if (calls.TryGetValue(call, out var rule))
                {
                    var expected = rule.GetProperty(backend);
                    Assert.That(active, Is.EqualTo((rule.GetProperty("id").GetString()!, rule.GetProperty("occurrence").GetInt32())));
                    Assert.That(id, Is.EqualTo(rule.GetProperty("id").GetString()));
                    if (kind == "sql-start")
                    {
                        Assert.That(pending, Is.Null);
                        Assert.That(seen.Contains(call), Is.False);
                        foreach (string field in new[] { "sql", "parameters", "connection" })
                            Assert.That(JsonElement.DeepEquals(d.GetProperty(field), rule.GetProperty(field)), Is.True, field);
                        pending = call;
                        rows = [];
                    }
                    else
                    {
                        Assert.That(pending, Is.EqualTo(call));
                        if (kind == "typed-row")
                        {
                            rows.Add(new JsonObject
                            {
                                ["columns"] = JsonNode.Parse(d.GetProperty("columns").GetRawText()),
                                ["row"] = new JsonArray(d.GetProperty("row").EnumerateArray().Select(c => (JsonNode)new JsonObject
                                {
                                    ["Type"] = M19JsonText.Get(c.GetProperty("Type")), ["Value"] = M19JsonText.Get(c.GetProperty("Value"))
                                }).ToArray())
                            });
                            continue;
                        }
                        Assert.That(JsonNode.DeepEquals(rows, JsonNode.Parse(expected.GetProperty("rows").GetRawText())), Is.True, "Partial rows");
                        Assert.That(d.GetProperty("tclCode").GetInt32(), Is.EqualTo(expected.GetProperty("tclCode").GetInt32()));
                        Assert.That(int.Parse(M19JsonText.Get(d.GetProperty("extended"))), Is.EqualTo(expected.GetProperty("extended").GetInt32()));
                        Assert.That(M19JsonText.Get(d.GetProperty("error")), Is.EqualTo(M19JsonText.Get(expected.GetProperty("error"))));
                        var projected = JsonNode.Parse(d.GetRawText())!;
                        projected["tclCode"] = 0; projected["extended"] = 0; projected["error"] = "";
                        var entry = JsonNode.Parse(e.GetRawText())!;
                        entry["detail"] = projected.ToJsonString();
                        output = JsonSerializer.SerializeToElement(entry);
                        pending = null;
                        seen.Add(call);
                    }
                }
                else Assert.That(pending, Is.Null);
            }
            if (active is { } key && kind == "observation")
            {
                var values = owners[key].GetProperty("observations").GetProperty(backend);
                Assert.That(id, Is.EqualTo(key.Item1));
                Assert.That(observation, Is.LessThan(values.GetArrayLength()));
                using var actual = JsonDocument.Parse(M19JsonText.Get(e.GetProperty("detail")));
                Assert.That(actual.RootElement.GetProperty("returnCode").GetInt32(), Is.EqualTo(values[observation].GetProperty("returnCode").GetInt32()));
                Assert.That(M19JsonText.Get(actual.RootElement.GetProperty("value")), Is.EqualTo(M19JsonText.Get(values[observation].GetProperty("value"))));
                observation++;
                var entry = JsonNode.Parse(e.GetRawText())!;
                entry["detail"] = "{\"returnCode\":0,\"value\":\"${REVIEWED_CORRUPTION_OBSERVATION}\"}";
                output = JsonSerializer.SerializeToElement(entry);
            }
            if (active is { } completed && kind == "assertion-end")
            {
                Assert.That(pending, Is.Null);
                Assert.That(id, Is.EqualTo(completed.Item1));
                Assert.That(observation, Is.EqualTo(owners[completed].GetProperty("observations").GetProperty(backend).GetArrayLength()));
                Assert.That(e.GetProperty("status").GetString(), Is.EqualTo("passed"));
                ended.Add(completed);
                active = null;
            }
            result.Add(output);
        }
        Assert.That(active, Is.Null);
        Assert.That(pending, Is.Null);
        Assert.That(seen, Is.EquivalentTo(calls.Keys));
        Assert.That(ended, Is.EquivalentTo(owners.Keys));
        return result.ToArray();
    }
}
