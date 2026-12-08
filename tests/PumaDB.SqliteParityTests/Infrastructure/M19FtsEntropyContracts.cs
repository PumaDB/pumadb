using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using PumaDB.SqliteParity;

namespace PumaDB.SqliteParityTests;

internal static partial class M19FtsContracts
{
    // Both engines deliberately allocate independent random rowids after MAX_ROWID.
    // Check the original rows and read-only continuation before comparing entropy.
    internal static JsonElement[] RandomRowIds(JsonElement[] events)
    {
        Assert.That(M19OriginalSchedule.Hash(File.ReadAllText(Path.Combine(Oracle.Root,
            "vendor/sqlite/source/ext/fts5/test/fts5aa.test"))),
            Is.EqualTo("8afafde34748b90f9a244e838ac44cf72f541fbae971c95c9603d65a8c140f7e"));
        string[] variants = ["full", "full-origintext", "col", "col-origintext", "none", "none-origintext"];
        var expected = variants.SelectMany(v => new[] { "8", "9" }.Select(n => $"fts5aa-{v}-17.{n}")).ToHashSet();
        Dictionary<string, int> starts = [], rows = [];
        Dictionary<string, long> allocated = [];
        HashSet<string> seen = [];
        List<JsonElement> result = [];
        foreach (var e in events)
        {
            string name = e.GetProperty("id").GetString()!, kind = e.GetProperty("kind").GetString()!;
            var output = e;
            if (expected.Contains(name) && kind is "sql-start" or "sql-end" or "typed-row")
            {
                var d = JsonNode.Parse(e.GetProperty("detail").GetString()!)!;
                int call = d["call"]!.GetValue<int>();
                bool insert = name[^1] == '8';
                if (kind == "sql-start")
                {
                    Assert.That(starts.TryAdd(name, call), Is.True);
                    Assert.That(d["connection"]!.GetValue<string>(), Is.EqualTo("db"));
                    Assert.That(d["parameters"]!.AsArray(), Is.Empty);
                    Assert.That(Convert.ToHexStringLower(SHA256.HashData(Convert.FromHexString(d["sqlHex"]!.GetValue<string>()))),
                        Is.EqualTo(insert ? "07e094f6318f1d8ac2a3317fc424fe25a4d421724e58ac4b82b2728f2d82543b" :
                            "0a5007e2ea7f71d454ab54291e671942fc37403c4224cff2586a8a9d3bf792b1"));
                }
                else if (kind == "typed-row")
                {
                    Assert.That(starts.TryGetValue(name, out int start) && start == call, Is.True);
                    Assert.That(rows.TryAdd(name, call), Is.True);
                    Assert.That(d["columns"]!.AsArray().Select(v => v!.GetValue<string>()),
                        Is.EqualTo(new[] { "min(rowid)", "max(rowid)", "count(*)" }));
                    string[] wanted = insert ? ["-9223372036854775808", "9223372036854775807", "259"] :
                        ["-9223372036854775808", "9", "10"];
                    Assert.That(d["row"]!.AsArray().Select(v => (v!["Type"]!.GetValue<string>(), v["Value"]!.GetValue<string>())),
                        Is.EqualTo(wanted.Select(v => ("integer", v))));
                }
                else
                {
                    Assert.That(seen.Add(name), Is.True);
                    Assert.That(starts.TryGetValue(name, out int start) && start == call &&
                        rows.TryGetValue(name, out int row) && row == call, Is.True);
                    long rowId = d["lastInsertRowId"]!.GetValue<long>();
                    Assert.That(rowId, Is.GreaterThan(256).And.LessThanOrEqualTo(1L << 62));
                    Assert.That(d["tclCode"]!.GetValue<int>(), Is.Zero);
                    Assert.That(d["extended"]!.ToString(), Is.EqualTo("0"));
                    Assert.That(d["error"]!.GetValue<string>(), Is.Empty);
                    Assert.That(d["changes"]!.GetValue<long>(), Is.EqualTo(1));
                    string variant = name[..^1];
                    if (insert) allocated.Add(variant, rowId);
                    else Assert.That(allocated.TryGetValue(variant, out long prior) && prior == rowId, Is.True);
                    d["lastInsertRowId"] = "${FTS_RANDOM_ROWID}";
                    var entry = JsonNode.Parse(e.GetRawText())!;
                    entry["detail"] = d.ToJsonString();
                    output = JsonSerializer.SerializeToElement(entry);
                }
            }
            result.Add(output);
        }
        Assert.That(seen, Is.EquivalentTo(expected));
        return result.ToArray();
    }

    // The original Tcl interpolates a native pointer into one assertion body.
    // Validate its provenance and execution before stabilizing only the body hash.
    internal static JsonElement[] NativeTokenizerPointer(JsonElement[] events)
    {
        Assert.That(M19OriginalSchedule.Hash(File.ReadAllText(Path.Combine(Oracle.Root,
            "vendor/sqlite/source/test/fts3atoken2.test"))),
            Is.EqualTo("d12526feae88398a452f6bdbe390b3df048a96774c9cba32f4c856005282445b"));
        int[] calls = [5, 6, 13, 14, 15];
        const string target = "fts3atoken2-1.4.1";
        HashSet<int> starts = [], rows = [], ended = [];
        int assertions = 0;
        string? pointer = null;
        List<JsonElement> result = [];
        static string Registration(string? value) => $"\n    SELECT typeof( fts3_tokenizer('mytok2', {value}) );\n  ";
        foreach (var e in events)
        {
            string kind = e.GetProperty("kind").GetString()!, id = e.GetProperty("id").GetString()!;
            var output = e;
            if (kind is "sql-start" or "typed-row" or "sql-end")
            {
                var d = JsonNode.Parse(e.GetProperty("detail").GetString()!)!;
                int call = d["call"]!.GetValue<int>();
                if (calls.Contains(call))
                {
                    Assert.That(id, Is.EqualTo(call == 15 ? target : ""));
                    if (kind == "sql-start")
                    {
                        Assert.That(starts.Add(call), Is.True);
                        Assert.That(ended.Count, Is.EqualTo(Array.IndexOf(calls, call)));
                        string wanted = call == 15 ? Registration(pointer) : call is 5 or 13 ?
                            "SELECT quote( fts3_tokenizer($bound) )" : "SELECT fts3_tokenizer($bound) ";
                        Assert.That(d["connection"]!.GetValue<string>(), Is.EqualTo("db"));
                        Assert.That(d["sql"]!.GetValue<string>(), Is.EqualTo(wanted));
                        Assert.That(Encoding.UTF8.GetString(Convert.FromHexString(d["sqlHex"]!.GetValue<string>())), Is.EqualTo(wanted));
                        Assert.That(JsonNode.DeepEquals(d["parameters"], JsonNode.Parse(call == 15 ? "[]" :
                            "[{\"Name\":\"$bound\",\"Value\":{\"Type\":\"text-utf8\",\"Value\":\"73696D706C65\"}}]")), Is.True);
                    }
                    else if (kind == "typed-row")
                    {
                        Assert.That(starts.Contains(call) && rows.Add(call) && !ended.Contains(call), Is.True);
                        Assert.That(d["row"]!.AsArray(), Has.Count.EqualTo(1));
                        var cell = d["row"]![0]!;
                        string column;
                        if (call is 5 or 13)
                        {
                            column = "quote( fts3_tokenizer($bound) )";
                            Assert.That(cell["Type"]!.GetValue<string>(), Is.EqualTo("text-utf8"));
                            string literal = Encoding.UTF8.GetString(Convert.FromHexString(cell["Value"]!.GetValue<string>()));
                            Assert.That(Regex.IsMatch(literal, "^X'[0-9A-F]{16}'$"), Is.True);
                            Assert.That(literal[2..^1], Is.Not.EqualTo("0000000000000000"));
                            pointer ??= literal;
                            Assert.That(literal, Is.EqualTo(pointer));
                        }
                        else
                        {
                            column = call == 15 ? $"typeof( fts3_tokenizer('mytok2', {pointer}) )" : "fts3_tokenizer($bound)";
                            Assert.That(cell["Type"]!.GetValue<string>(), Is.EqualTo(call == 15 ? "text-utf8" : "blob"));
                            Assert.That(cell["Value"]!.GetValue<string>(), Is.EqualTo(call == 15 ? "626C6F62" : pointer![2..^1]));
                        }
                        Assert.That(d["columns"]!.AsArray().Select(v => v!.GetValue<string>()), Is.EqualTo(new[] { column }));
                    }
                    else
                    {
                        Assert.That(rows.Contains(call) && ended.Add(call), Is.True);
                        Assert.That(d["tclCode"]!.GetValue<int>(), Is.Zero);
                        Assert.That(d["extended"]!.ToString(), Is.EqualTo("0"));
                        Assert.That(d["error"]!.GetValue<string>(), Is.Empty);
                    }
                }
            }
            else if (id == target && kind is "assertion-start" or "assertion-end")
            {
                Assert.That(assertions, Is.LessThan(2));
                Assert.That(kind, Is.EqualTo(assertions == 0 ? "assertion-start" : "assertion-end"));
                Assert.That(ended, Is.EquivalentTo(assertions == 0 ? calls[..4] : calls));
                var d = JsonNode.Parse(e.GetProperty("detail").GetString()!)!;
                Assert.That(d["command"]!.GetValue<string>(), Is.EqualTo("execsql {" + Registration(pointer) + "} db"));
                Assert.That(d["expected"]!.GetValue<string>(), Is.EqualTo("blob"));
                Assert.That(d["line"]!.GetValue<int>(), Is.EqualTo(95));
                Assert.That(e.GetProperty("status").GetString(), Is.EqualTo(assertions == 0 ? "" : "passed"));
                assertions++;
                d["command"] = "execsql {" + Registration("X'${NATIVE_FTS3_SIMPLE_POINTER}'") + "} db";
                var entry = JsonNode.Parse(e.GetRawText())!;
                entry["detail"] = d.ToJsonString();
                output = JsonSerializer.SerializeToElement(entry);
            }
            result.Add(output);
        }
        Assert.That(ended, Is.EquivalentTo(calls));
        Assert.That(assertions, Is.EqualTo(2));
        return result.ToArray();
    }
}
