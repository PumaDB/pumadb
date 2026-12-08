using System.Text.Json;
using System.Text.Json.Nodes;
using PumaDB.SqliteParity;

namespace PumaDB.SqliteParityTests;

internal static partial class M19FtsContracts
{
    // The failing 1.5 catchsql discards its partial row. Section 5 explicitly
    // discards both caught results. Preserve all raw evidence and inputs while
    // requiring the asserted continuation error and every original invocation.
    internal static JsonElement[] CorruptAResults(JsonElement[] events)
    {
        Assert.That(M19OriginalSchedule.Hash(File.ReadAllText(Path.Combine(Oracle.Root,
            "vendor/sqlite/source/ext/fts5/test/fts5corruptA.test"))),Is.EqualTo("b865611075f972d8d8b40b47024b0a0c3f9eef7785110b603422108a52da2ab5"));
        long[] pages=[1,10,..Enumerable.Range(0,12).Select(i=>137438953473L+i),206158430209];
        string[] population=[..pages.SelectMany(p=>new[]{"fts5corruptA-5.1."+p,"fts5corruptA-5.1."+p+".2"})];
        string[] commands=["7aa9385c5355b8ed98abbf78e7f1e70bda78239d2da56cb3c5c25d726e589866",
            "a1ae6bbc4d60052b3959a8b22ed330cac2cf83e04bb61687872f734c7b9ff45c"];
        string[] queries=["\n      SELECT rowid FROM t WHERE t MATCH 'shared' ORDER BY rowid DESC;\n    ",
            "\n      PRAGMA integrity_check;\n    "];
        string? active=null;int? call=null;bool ended=false,partialSeen=false,partialEnded=false;
        int ordinal=0,partial=0;List<JsonElement> result=[];
        foreach(var e in events)
        {
            string kind=e.GetProperty("kind").GetString()!,id=e.GetProperty("id").GetString()!;
            var output=e;
            if(id=="fts5corruptA-1.5" && kind is "sql-start" or "typed-row" or "sql-end")
            {
                var d=JsonNode.Parse(e.GetProperty("detail").GetString()!)!;
                Assert.That(d["call"]!.GetValue<int>(),Is.EqualTo(12));
                if(kind=="sql-start")
                {
                    Assert.That(partialSeen,Is.False);Assert.That(d["connection"]!.GetValue<string>(),Is.EqualTo("db"));
                    Assert.That(d["parameters"]!.AsArray(),Is.Empty);
                    Assert.That(d["sql"]!.GetValue<string>(),Is.EqualTo("\n  SELECT rowid FROM t WHERE t MATCH 'a'\n"));
                    partialSeen=true;
                }
                else
                {
                    Assert.That(partialSeen && !partialEnded,Is.True);
                    if(kind=="typed-row")
                    {
                        Assert.That(partial++,Is.Zero);
                        Assert.That(d["columns"]!.ToJsonString(),Is.EqualTo("[\"rowid\"]"));
                        Assert.That(d["row"]!.AsArray(),Has.Count.EqualTo(1));
                        Assert.That(d["row"]![0]!["Type"]!.GetValue<string>(),Is.EqualTo("integer"));
                        Assert.That(d["row"]![0]!["Value"]!.GetValue<string>(),Is.EqualTo("1"));
                        continue;
                    }
                    Assert.That(d["tclCode"]!.GetValue<int>(),Is.EqualTo(1));
                    Assert.That(int.Parse(d["extended"]!.ToString()),Is.EqualTo(267));
                    Assert.That(d["error"]!.GetValue<string>(),Is.EqualTo("fts5: corruption found reading blob 137438953481 from table \"t\""));
                    partialEnded=true;
                }
            }
            if(id.StartsWith("fts5corruptA-5.1.",StringComparison.Ordinal) && kind is "assertion-start" or "assertion-end")
            {
                var d=JsonNode.Parse(e.GetProperty("detail").GetString()!)!;
                Assert.That(ordinal,Is.LessThan(population.Length));Assert.That(id,Is.EqualTo(population[ordinal]));
                Assert.That(d["expected"]!.GetValue<string>(),Is.Empty);
                Assert.That(M19OriginalSchedule.Hash(d["command"]!.GetValue<string>()),Is.EqualTo(commands[ordinal%2]));
                if(kind=="assertion-start")
                {Assert.That(active,Is.Null);active=id;call=null;ended=false;}
                else
                {
                    Assert.That(active,Is.EqualTo(id));Assert.That(call,Is.Not.Null);Assert.That(ended,Is.True);
                    Assert.That(e.GetProperty("status").GetString(),Is.EqualTo("passed"));ordinal++;active=null;
                }
            }
            else if(active is not null && kind is "sql-start" or "typed-row" or "sql-end")
            {
                var d=JsonNode.Parse(e.GetProperty("detail").GetString()!)!;
                Assert.That(id,Is.EqualTo(active));
                if(kind=="sql-start")
                {
                    Assert.That(call,Is.Null);Assert.That(d["connection"]!.GetValue<string>(),Is.EqualTo("db"));
                    Assert.That(d["parameters"]!.AsArray(),Is.Empty);
                    Assert.That(d["sql"]!.GetValue<string>(),Is.EqualTo(queries[ordinal%2]));call=d["call"]!.GetValue<int>();
                }
                else
                {
                    Assert.That(call,Is.Not.Null);Assert.That(d["call"]!.GetValue<int>(),Is.EqualTo(call));Assert.That(ended,Is.False);
                    if(kind=="typed-row")continue;
                    int code=d["tclCode"]!.GetValue<int>(),extended=int.Parse(d["extended"]!.ToString());
                    string error=d["error"]!.GetValue<string>();
                    Assert.That(code==0 && extended==0 && error=="" || code==1 && extended is 11 or 267 &&
                        (error=="database disk image is malformed" || error.StartsWith("fts5: corruption",StringComparison.Ordinal)),Is.True);
                    ended=true;d["tclCode"]=0;d["extended"]=0;d["error"]="";
                    var entry=JsonNode.Parse(e.GetRawText())!;entry["detail"]=d.ToJsonString();output=JsonSerializer.SerializeToElement(entry);
                }
            }
            result.Add(output);
        }
        Assert.That(active,Is.Null);Assert.That(ordinal,Is.EqualTo(population.Length));Assert.That(partialEnded,Is.True);
        return result.ToArray();
    }
}
