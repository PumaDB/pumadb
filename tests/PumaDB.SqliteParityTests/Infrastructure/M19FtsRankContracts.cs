using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using PumaDB.SqliteParity;

namespace PumaDB.SqliteParityTests;

// fts5_aux.c permits compiler contraction of score += idf * fraction. The
// arm64 fixture contracts this expression; MSVC does not. Verify each complete
// ordering against both evaluations of the original formula before comparing
// callback payloads. This is confined to the pinned, uniform-length fts5ag
// corpus. No general SQL ordering or floating-point comparison is relaxed.
internal static class M19FtsRankContracts
{
    internal const string Source = "ext/fts5/test/fts5ag.test";
    private sealed record Row(int Id, string Text, double Fused, double Separate);
    private static readonly Lazy<string[][]> Documents = new(() =>
    {
        string source = File.ReadAllText(Path.Combine(Oracle.Root, "vendor/sqlite/source", Source));
        Assert.That(M19OriginalSchedule.Hash(source), Is.EqualTo("0ac51d0734a4c7b0b3c9cde0c8457f07e997cb81e0f76f7bb4ef780f58f2e14b"));
        var documents = Regex.Matches(source, @"^    \{([a-z](?: [a-z]){9})\} \{([a-z](?: [a-z]){9})\} \{([a-z](?: [a-z]){9})\}$", RegexOptions.Multiline)
            .Select(m => new[] { m.Groups[1].Value, m.Groups[2].Value, m.Groups[3].Value }).ToArray();
        Assert.That(documents, Has.Length.EqualTo(50));
        return documents;
    });

    private static string[][] Phrases(string query) => query switch
    {
        "a" or "b" or "c" or "d" => [[query]],
        "a AND b" or "a OR b" => [["a"], ["b"]],
        "b OR c AND d" => [["b"], ["c"], ["d"]],
        "\"m m\"" => [["m", "m"]],
        "e + s" => [["e", "s"]],
        "NEAR(c d)" => [["c"], ["d"]],
        _ => throw new AssertionException("Unreviewed fts5ag expression: " + query)
    };

    private static (string Query, bool Descending)? Identity(string id)
    {
        var match = Regex.Match(id, @"^fts5ag-(full|col|none)-(2\.[1-4]|3\.[0-2]|4\.[1-3])\.([12])$");
        if (!match.Success) return null;
        string query = match.Groups[2].Value switch
        {
            "2.1" => "a", "2.2" => "b", "2.3" => "c", "2.4" => "d",
            "3.0" => "a AND b", "3.1" => "a OR b", "3.2" => "b OR c AND d",
            "4.1" => "\"m m\"", "4.2" => "e + s", "4.3" => "NEAR(c d)",
            _ => throw new AssertionException("Unreviewed rank identity")
        };
        return (query, match.Groups[3].Value == "2");
    }

    private static bool ContainsPhrase(string column, string[] phrase)
        => (" " + column + " ").Contains(" " + string.Join(' ', phrase) + " ", StringComparison.Ordinal);

    private static Row ParseRow(string text, string[][] phrases)
    {
        var match = Regex.Match(text, @"^columnsize \{10 10 10\} columntext \{\{(?<x>[a-z ]+)\} \{(?<y>[a-z ]+)\} \{(?<z>[a-z ]+)\}\} columntotalsize \{500 500 500\} poslist (?:\{(?<p>[0-9. ]*)\}|(?<p>[0-9.]+)) tokenize \{\{\k<x>\} \{\k<y>\} \{\k<z>\}\} rowcount 50$");
        Assert.That(match.Success, Is.True, "Complete original auxiliary callback shape");
        string[] columns = [match.Groups["x"].Value, match.Groups["y"].Value, match.Groups["z"].Value];
        int id = Array.FindIndex(Documents.Value, d => d.SequenceEqual(columns)) + 1;
        Assert.That(id, Is.InRange(1, 50), "Callback must own an original document");
        var frequencies = new int[phrases.Length];
        HashSet<string> positions = [];
        foreach (string position in match.Groups["p"].Value.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            int[] parts = position.Split('.').Select(int.Parse).ToArray();
            Assert.That(parts, Has.Length.EqualTo(3));
            Assert.That(parts[0], Is.InRange(0, phrases.Length - 1));
            Assert.That(parts[1], Is.InRange(0, 2));
            Assert.That(parts[2], Is.InRange(0, 10 - phrases[parts[0]].Length));
            Assert.That(columns[parts[1]].Split(' ').Skip(parts[2]).Take(phrases[parts[0]].Length),
                Is.EqualTo(phrases[parts[0]]), "Position must identify the original phrase");
            Assert.That(positions.Add(position), Is.True, "Duplicate phrase instance");
            frequencies[parts[0]]++;
        }
        double fused = 0, separate = 0;
        for (int i = 0; i < phrases.Length; i++)
        {
            int matches = Documents.Value.Count(d => d.Any(c => ContainsPhrase(c, phrases[i])));
            double idf = Math.Log((50 - matches + .5) / (matches + .5));
            if (idf <= 0) idf = 1e-6;
            // All 50 documents contain 30 tokens, so D/avgdl is exactly 1.
            double fraction = frequencies[i] * 2.2 / (frequencies[i] + 1.2);
            fused = Math.FusedMultiplyAdd(idf, fraction, fused);
            separate += idf * fraction;
        }
        return new(id, text, -fused, -separate);
    }

    private static Row[] ValidateRows(IEnumerable<string> values, string query, bool descending, bool rowidTieBreak)
    {
        string[][] phrases = Phrases(query);
        Row[] rows = values.Select(value => ParseRow(value, phrases)).ToArray();
        Assert.That(rows.Select(r => r.Id).Distinct().Count(), Is.EqualTo(rows.Length), "One callback per matched document");
        bool Ordered(bool fused)
        {
            for (int i = 1; i < rows.Length; i++)
            {
                double a = fused ? rows[i - 1].Fused : rows[i - 1].Separate;
                double b = fused ? rows[i].Fused : rows[i].Separate;
                int order = a.CompareTo(b);
                if (order == 0 && rowidTieBreak) order = rows[i - 1].Id.CompareTo(rows[i].Id);
                if (descending ? order < 0 : order > 0) return false;
            }
            return true;
        }
        Assert.That(Ordered(true) || Ordered(false), Is.True, "Complete order must match one evaluation of SQLite's BM25 formula");
        return rows;
    }

    private static string[] SplitCallbacks(string list)
    {
        var rows = new List<string>();
        int start = 0, depth = 0;
        for (int i = 0; i < list.Length; i++)
        {
            char c = list[i];
            if (depth == 0)
            {
                if (c == ' ') continue;
                Assert.That(c, Is.EqualTo('{'), "Original callback list quoting");
                start = i + 1;
            }
            if (c == '{') depth++;
            if (c == '}' && --depth == 0) rows.Add(list[start..i]);
            Assert.That(depth, Is.GreaterThanOrEqualTo(0));
        }
        Assert.That(depth, Is.Zero);
        Assert.That(list, Is.EqualTo(string.Join(' ', rows.Select(r => "{" + r + "}"))));
        return rows.ToArray();
    }

    internal static string CanonicalList(string list, string query, bool descending, bool rowidTieBreak)
        => string.Join(' ', ValidateRows(SplitCallbacks(list), query, descending, rowidTieBreak)
            .OrderBy(r => r.Id).Select(r => "{" + r.Text + "}"));

    internal static bool CheckGolden(string path, JsonElement actual, JsonElement item, bool modern)
    {
        if (path != Source || Identity(item.GetProperty("id").GetString()!) is not { } identity) return false;
        string expected = M19JsonText.Get(item.GetProperty(modern ? "modernExpected" : "originalExpected"));
        Assert.That(M19OriginalSchedule.Hash("set {} {" + expected + "}"),
            Is.EqualTo(item.GetProperty(modern ? "modernCommandSha256" : "commandSha256").GetString()));
        string observed = M19JsonText.Get(actual.GetProperty("expected"));
        Assert.That(M19JsonText.Get(actual.GetProperty("command")), Is.EqualTo("set {} {" + observed + "}"));
        Assert.That(CanonicalList(observed, identity.Query, identity.Descending, modern),
            Is.EqualTo(CanonicalList(expected, identity.Query, identity.Descending, modern)),
            "Every original callback value and document remains exact");
        return true;
    }

    internal static JsonElement[] NormalizeTrace(JsonElement[] events)
    {
        var result = events.ToArray();
        List<int> rows = [];
        (string Query, bool Descending)? query = null;
        for (int i = 0; i < result.Length; i++)
        {
            var e = result[i];
            string kind = e.GetProperty("kind").GetString()!, id = e.GetProperty("id").GetString()!;
            if (kind is "sql-start" or "sql-end" or "typed-row")
            {
                var d = JsonNode.Parse(e.GetProperty("detail").GetString()!)!;
                if (kind == "sql-start")
                {
                    Assert.That(query, Is.Null);
                    var sql = Regex.Match(d["sql"]!.GetValue<string>(), @"^SELECT fts5_test_all\(t1\) FROM t1 WHERE t1 MATCH \$E ORDER BY (rank|bm25\(t1\))( DESC|), rowid\2$");
                    if (sql.Success)
                    {
                        Assert.That(d["parameters"]!.AsArray(), Has.Count.EqualTo(1));
                        var p = d["parameters"]![0]!;
                        Assert.That(p["Name"]!.GetValue<string>(), Is.EqualTo("$E"));
                        Assert.That(p["Value"]!["Type"]!.GetValue<string>(), Is.EqualTo("text-utf8"));
                        query = (Encoding.UTF8.GetString(Convert.FromHexString(p["Value"]!["Value"]!.GetValue<string>())), sql.Groups[2].Value.Length != 0);
                    }
                }
                else if (query is not null && kind == "typed-row") rows.Add(i);
                else if (query is { } completed && kind == "sql-end")
                {
                    var parsed = ValidateRows(rows.Select(index =>
                    {
                        var value = JsonNode.Parse(result[index].GetProperty("detail").GetString()!)!;
                        Assert.That(value["columns"]!.AsArray().Select(c => c!.GetValue<string>()), Is.EqualTo(new[] { "fts5_test_all(t1)" }));
                        Assert.That(value["row"]!.AsArray(), Has.Count.EqualTo(1));
                        Assert.That(value["row"]![0]!["Type"]!.GetValue<string>(), Is.EqualTo("text-utf8"));
                        return Encoding.UTF8.GetString(Convert.FromHexString(value["row"]![0]!["Value"]!.GetValue<string>()));
                    }), completed.Query, completed.Descending, true);
                    var ordered = rows.Zip(parsed).OrderBy(p => p.Second.Id).Select(p => result[p.First]).ToArray();
                    for (int j = 0; j < rows.Count; j++) result[rows[j]] = ordered[j];
                    rows.Clear(); query = null;
                }
            }
            if (Identity(id) is not { } assertion || kind is not ("assertion-start" or "assertion-end" or "observation")) continue;
            var detail = JsonNode.Parse(e.GetProperty("detail").GetString()!)!;
            if (kind == "observation")
            {
                Assert.That(detail["returnCode"]!.GetValue<int>(), Is.Zero);
                detail["value"] = CanonicalList(detail["value"]!.GetValue<string>(), assertion.Query, assertion.Descending, true);
            }
            else
            {
                string expected = detail["expected"]!.GetValue<string>();
                Assert.That(detail["command"]!.GetValue<string>(), Is.EqualTo("set {} {" + expected + "}"));
                string canonical = CanonicalList(expected, assertion.Query, assertion.Descending, true);
                detail["expected"] = canonical; detail["command"] = "set {} {" + canonical + "}";
            }
            var changed = JsonNode.Parse(e.GetRawText())!; changed["detail"] = detail.ToJsonString();
            result[i] = JsonSerializer.SerializeToElement(changed);
        }
        Assert.That(query, Is.Null);
        return result;
    }
}
