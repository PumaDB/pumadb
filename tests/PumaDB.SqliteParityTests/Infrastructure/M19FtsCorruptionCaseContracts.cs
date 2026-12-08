using System.Text.Json;
using System.Text.Json.Nodes;
using PumaDB.SqliteParity;

namespace PumaDB.SqliteParityTests;

internal static partial class M19FtsContracts
{
    // Corrupt bytes can be rejected at different bounded reader stages. Each
    // exception owns exact inputs and outcomes; healthy results stay strict.
    internal static JsonElement[] CorruptionCases(JsonElement[] events, string source, string backend)
    {
        Assert.That(source, Is.AnyOf("test/fts3corrupt4.test", "ext/fts5/test/fts5corrupt3.test", "ext/fts5/test/fts5corrupt5.test"));
        Assert.That(backend, Is.AnyOf("native", "puma"));
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root,
            "tests/PumaDB.SqliteParityTests/UpstreamM19/fts-corruption-cases.json")));
        var profile = document.RootElement.GetProperty("sources").GetProperty(source);
        Assert.That(M19OriginalSchedule.Hash(File.ReadAllText(Path.Combine(Oracle.Root, "vendor/sqlite/source", source))),
            Is.EqualTo(profile.GetProperty("sourceSha256").GetString()));
        Assert.That(profile.GetProperty("review").GetString(), Is.Not.Empty);
        var cases = profile.GetProperty("cases").EnumerateArray().ToDictionary(c =>
            (c.GetProperty("id").GetString()!, c.GetProperty("occurrence").GetInt32()));
        Dictionary<string, int> counts = [];
        HashSet<(string, int)> seen = [];
        List<JsonElement> result = [];
        (string, int)? active = null;
        int? call = null;
        int ordinal = 0;
        bool observed = false;
        JsonArray rows = [];
        foreach (var e in events)
        {
            string kind = e.GetProperty("kind").GetString()!, id = e.GetProperty("id").GetString()!;
            var output = e;
            if (kind == "assertion-start")
            {
                Assert.That(active, Is.Null);
                int occurrence = counts.GetValueOrDefault(id) + 1;
                counts[id] = occurrence;
                if (cases.TryGetValue((id, occurrence), out var entry))
                {
                    Assert.That(seen.Contains((id, occurrence)), Is.False);
                    Assert.That(entry.GetProperty("reason").GetString(), Is.Not.Empty);
                    foreach (var dependency in entry.GetProperty("dependencies").EnumerateArray())
                        Assert.That(seen.Contains((dependency[0].GetString()!, dependency[1].GetInt32())), Is.True,
                            "Missing earlier rejection owner");
                    using var start = JsonDocument.Parse(e.GetProperty("detail").GetString()!);
                    Assert.That(start.RootElement.GetProperty("command").GetString(),
                        Is.EqualTo("m19_fts_corrupt_case {" + entry.GetProperty("command").GetString() + "}"));
                    Assert.That(start.RootElement.GetProperty("expected").GetString(), Is.EqualTo("1"));
                    if (entry.TryGetProperty("batch", out var batch))
                        Assert.That(string.Concat(batch.GetProperty("parts").EnumerateArray().Select(p => p.GetString())),
                            Is.EqualTo(batch.GetProperty("sql").GetString()));
                    active = (id, occurrence);
                    ordinal = 0;
                    observed = false;
                }
            }
            else if (active is { } key)
            {
                Assert.That(id, Is.EqualTo(key.Item1), "Corruption event owner drift");
                var entry = cases[key];
                var calls = entry.GetProperty("calls");
                if (kind is "sql-start" or "typed-row" or "sql-end")
                {
                    Assert.That(ordinal, Is.LessThan(calls.GetArrayLength()));
                    Assert.That(observed, Is.False);
                    var rule = calls[ordinal];
                    var expected = rule.GetProperty(backend);
                    var detail = JsonNode.Parse(e.GetProperty("detail").GetString()!)!;
                    int number = detail["call"]!.GetValue<int>();
                    if (kind == "sql-start")
                    {
                        Assert.That(call, Is.Null);
                        foreach (string field in new[] { "sql", "connection", "parameters" })
                            Assert.That(JsonNode.DeepEquals(detail[field], JsonNode.Parse(rule.GetProperty(field).GetRawText())),
                                Is.True, "Corruption input drift: " + field);
                        call = number;
                        rows = [];
                    }
                    else
                    {
                        Assert.That(call, Is.EqualTo(number));
                        if (kind == "typed-row")
                        {
                            var cells = new JsonArray(detail["row"]!.AsArray().Select(c => (JsonNode)new JsonObject
                            {
                                ["Type"] = c!["Type"]!.DeepClone(), ["Value"] = c["Value"]!.DeepClone()
                            }).ToArray());
                            rows.Add(new JsonObject { ["columns"] = detail["columns"]!.DeepClone(), ["row"] = cells });
                            continue;
                        }
                        Assert.That(JsonNode.DeepEquals(rows, JsonNode.Parse(expected.GetProperty("rows").GetRawText())),
                            Is.True, "Corruption typed-result drift: " + key);
                        Assert.That(detail["tclCode"]!.GetValue<int>(), Is.EqualTo(expected.GetProperty("tclCode").GetInt32()));
                        Assert.That(int.Parse(detail["extended"]!.ToString()), Is.EqualTo(expected.GetProperty("extended").GetInt32()), "Corruption result code: " + key + " / " + backend);
                        Assert.That(detail["error"]!.GetValue<string>(), Is.EqualTo(expected.GetProperty("error").GetString()), "Corruption diagnostic: " + key + " / " + backend);
                        detail["tclCode"] = 0; detail["extended"] = 0; detail["error"] = "";
                        var projected = JsonNode.Parse(e.GetRawText())!;
                        projected["detail"] = detail.ToJsonString();
                        output = JsonSerializer.SerializeToElement(projected);
                        call = null;
                        ordinal++;
                    }
                }
                else if (kind == "observation")
                {
                    Assert.That(call, Is.Null);
                    Assert.That(ordinal, Is.EqualTo(calls.GetArrayLength()));
                    Assert.That(observed, Is.False);
                    Assert.That(JsonNode.DeepEquals(JsonNode.Parse(e.GetProperty("detail").GetString()!),
                        new JsonObject { ["returnCode"] = 0, ["value"] = "1" }), Is.True);
                    observed = true;
                }
                else if (kind == "assertion-end")
                {
                    Assert.That(call, Is.Null);
                    Assert.That(ordinal, Is.EqualTo(calls.GetArrayLength()));
                    Assert.That(observed, Is.True);
                    Assert.That(e.GetProperty("status").GetString(), Is.EqualTo("passed"));
                    seen.Add(key);
                    active = null;
                }
            }
            result.Add(output);
        }
        Assert.That(active, Is.Null);
        Assert.That(seen, Is.EquivalentTo(cases.Keys), "Missing corruption equivalent population");
        return result.ToArray();
    }
}
