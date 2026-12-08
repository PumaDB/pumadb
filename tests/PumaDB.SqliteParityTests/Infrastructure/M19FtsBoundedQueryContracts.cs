using System.Text.Json;
using System.Text.Json.Nodes;
using PumaDB.SqliteParity;

namespace PumaDB.SqliteParityTests;

internal static partial class M19FtsContracts
{
    // These two malformed-tail queries permit safe earlier CORRUPT_VTAB.
    // They do not claim identical row semantics on damaged bytes. Every
    // input, successful row, rejected outcome and invocation remains owned.
    internal static JsonElement[] Fts4BoundedQueries(JsonElement[] events)
    {
        Assert.That(M19OriginalSchedule.Hash(File.ReadAllText(Path.Combine(Oracle.Root,
            "vendor/sqlite/source/test/fts3corrupt7.test"))),Is.EqualTo("19e3d2c30ecbced9a4a2405e1f1c4f2c4be952c850bbcf74644fd398894ad035"));
        var rules=new Dictionary<string,(string Sql,string? Column)>
        {
            ["fts3corrupt7-1.1"]=("\n  SELECT offsets(t1) FROM t1 WHERE t1 MATCH 'rtree NEAR rtree NEAR \"json1 enable\"';\n",null),
            ["fts3corrupt7-8.1"]=("\n  SELECT count(*) FROM t WHERE t MATCH 'a NEAR/100 b';\n","count(*)")
        };
        HashSet<string> seen=[];List<JsonElement> result=[];
        (string Id,int Call)? active=null;int rows=0;
        foreach(var e in events)
        {
            string kind=e.GetProperty("kind").GetString()!,id=e.GetProperty("id").GetString()!;
            if(!rules.TryGetValue(id,out var rule) || kind is not ("sql-start" or "typed-row" or "sql-end"))
            {result.Add(e);continue;}
            var d=JsonNode.Parse(e.GetProperty("detail").GetString()!)!;var output=e;
            int call=d["call"]!.GetValue<int>();
            if(kind=="sql-start")
            {
                Assert.That(active,Is.Null);Assert.That(seen.Contains(id),Is.False);
                Assert.That(d["connection"]!.GetValue<string>(),Is.EqualTo("db"));
                Assert.That(d["parameters"]!.AsArray(),Is.Empty);
                Assert.That(d["sql"]!.GetValue<string>(),Is.EqualTo(rule.Sql));
                active=(id,call);rows=0;
            }
            else
            {
                Assert.That(active,Is.EqualTo((id,call)));
                if(kind=="typed-row")
                {
                    Assert.That(rule.Column,Is.Not.Null);Assert.That(rows++,Is.Zero);
                    Assert.That(d["columns"]!.AsArray(),Has.Count.EqualTo(1));
                    Assert.That(d["columns"]![0]!.GetValue<string>(),Is.EqualTo(rule.Column));
                    Assert.That(d["row"]!.AsArray(),Has.Count.EqualTo(1));
                    Assert.That(d["row"]![0]!["Type"]!.GetValue<string>(),Is.EqualTo("integer"));
                    Assert.That(d["row"]![0]!["Value"]!.GetValue<string>(),Is.EqualTo("1"));
                    continue;
                }
                int code=d["tclCode"]!.GetValue<int>(),extended=int.Parse(d["extended"]!.ToString());
                string error=d["error"]!.GetValue<string>();
                bool success=code==0 && extended==0 && error=="" && rows==(rule.Column is null?0:1);
                bool rejected=code==1 && extended==267 && error=="database disk image is malformed" && rows==0;
                Assert.That(success || rejected,Is.True,"Bounded query outcome drift: "+id);
                d["tclCode"]=0;d["extended"]=0;d["error"]="";
                var entry=JsonNode.Parse(e.GetRawText())!;entry["detail"]=d.ToJsonString();output=JsonSerializer.SerializeToElement(entry);
                seen.Add(id);active=null;
            }
            result.Add(output);
        }
        Assert.That(active,Is.Null);Assert.That(seen,Is.EquivalentTo(rules.Keys));
        return result.ToArray();
    }
}
