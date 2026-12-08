using System.Text.Json;
using System.Text.Json.Nodes;
using PumaDB.SqliteParity;

namespace PumaDB.SqliteParityTests;

// The optimized FTS writer batches statistics and packs segments differently.
// Every reviewed physical counter has an exact value on each engine. Rows,
// errors, original goldens and unlisted counters stay strict. Source-bound
// Changes() observations also own physical flushes and reviewed early-corruption rejection.
internal static partial class M19FtsContracts
{
    internal static JsonElement[] Apply(JsonElement[] events, string path, string backend)
    {
        if (path == "ext/fts5/test/fts5aa.test") events = RandomRowIds(events);
        if(path is "test/fts3corrupt4.test" or "ext/fts5/test/fts5corrupt3.test" or "ext/fts5/test/fts5corrupt5.test")
            events=CorruptionObservations(CorruptionCases(events,path,backend),path,backend);
        if(path=="test/fts3corrupt7.test")events=Fts4BoundedQueries(events);
        if(path=="ext/fts5/test/fts5corruptA.test")events=CorruptAResults(events);
        if(path=="ext/fts5/test/fts5ah.test")events=ReadWorkCounters(events);
        if(path=="ext/fts5/test/fts5corrupt2.test")events=Corrupt2Diagnostics(Corrupt2OptionalResults(events),backend);
        if(path is "test/fts3corrupt2.test" or "ext/fts5/test/fts5corrupt4.test")events=DiscardedCorruptQueries(events,path);
        if (path == "test/fts4unicode.test") events = UnicodeCommitChanges(events, backend);
        if (path == "ext/fts5/test/fts5corrupt7.test") events = Corrupt7CrashOnly(events, backend);
        string file = Path.Combine(Oracle.Root, "tests/PumaDB.SqliteParityTests/UpstreamM19/fts-counter-contracts.json");
        if (!File.Exists(file)) return events;
        using var ledger = JsonDocument.Parse(File.ReadAllText(file));
        if (!ledger.RootElement.GetProperty("sources").TryGetProperty(path, out var profile)) return events;
        Assert.That(M19OriginalSchedule.Hash(File.ReadAllText(Path.Combine(Oracle.Root, "vendor/sqlite/source", path))),
            Is.EqualTo(profile.GetProperty("sourceSha256").GetString()));
        Assert.That(profile.GetProperty("reason").GetString(), Is.Not.Empty);
        JsonElement[] calls;
        if(profile.TryGetProperty("calls",out var legacy))calls=legacy.EnumerateArray().ToArray();
        else
        {
            string relative=profile.GetProperty("callsFile").GetString()!;
            string pathToCalls=Path.GetFullPath(Path.Combine(Path.GetDirectoryName(file)!,relative));
            Assert.That(Path.GetDirectoryName(pathToCalls),Is.EqualTo(Path.Combine(Path.GetDirectoryName(file)!,"fts-counter-contracts")));
            byte[] raw=File.ReadAllBytes(pathToCalls);
            Assert.That(Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(raw)),Is.EqualTo(profile.GetProperty("callsSha256").GetString()));
            calls=System.Text.Encoding.UTF8.GetString(raw).Split('\n',StringSplitOptions.RemoveEmptyEntries)
                .Select(line=>JsonSerializer.Deserialize<JsonElement>(line)).ToArray();
            Assert.That(calls.Length,Is.EqualTo(profile.GetProperty("callCount").GetInt32()));
        }
        var rules = calls.ToDictionary(v => v.GetProperty("call").GetInt32());
        var starts = new Dictionary<int, JsonElement>();
        var seen = new HashSet<int>();
        return events.Select(e =>
        {
            string? kind = e.GetProperty("kind").GetString();
            if (kind == "sql-start")
            {
                using var start = JsonDocument.Parse(e.GetProperty("detail").GetString()!);
                starts.Add(start.RootElement.GetProperty("call").GetInt32(), start.RootElement.Clone());
            }
            if (kind == "complete") Assert.That(seen, Is.EquivalentTo(rules.Keys), "Missing FTS counter owner");
            if (kind != "sql-end") return e;
            var value = JsonNode.Parse(e.GetProperty("detail").GetString()!)!;
            int call = value["call"]!.GetValue<int>();
            if (!rules.TryGetValue(call, out var rule)) return e;
            var input = starts[call];
            Assert.That(e.GetProperty("id").GetString(), Is.EqualTo(rule.GetProperty("id").GetString()));
            Assert.That(M19JsonText.Get(input.GetProperty("sql")), Is.EqualTo(M19JsonText.Get(rule.GetProperty("sql"))));
            Assert.That(input.GetProperty("connection").GetString(), Is.EqualTo(rule.GetProperty("connection").GetString()));
            Assert.That(CounterBindingsMatch(path, e.GetProperty("id").GetString()!,
                input.GetProperty("parameters"), rule.GetProperty("parameters")), Is.True, "FTS counter binding drift");
            Assert.That(seen.Add(call), Is.True);
            Assert.That(rule.GetProperty("values").EnumerateObject().Any(), Is.True);
            foreach (var field in rule.GetProperty("values").EnumerateObject())
            {
                Assert.That(field.Name, Is.AnyOf("totalChanges", "lastInsertRowId", "changes"));
                if(field.Name=="changes")
                {
                    Assert.That(PhysicalChangesOwner(path,e.GetProperty("id").GetString()!,call,M19JsonText.Get(input.GetProperty("sql"))),Is.True);
                }
                Assert.That(value[field.Name]!.GetValue<long>(), Is.EqualTo(field.Value.GetProperty(backend).GetInt64()),
                    $"FTS {backend} {field.Name} drift at call {call}");
                value[field.Name] = "${REVIEWED_FTS_" + field.Name + "}";
            }
            var entry = JsonNode.Parse(e.GetRawText())!;
            entry["detail"] = value.ToJsonString();
            return JsonSerializer.SerializeToElement(entry);
        }).ToArray();
    }

    internal static bool CounterBindingsMatch(string source, string id, JsonElement actual, JsonElement expected)
    {
        if (JsonElement.DeepEquals(actual, expected)) return true;
        // The literal 4 in fts4langid's final foreach list acquires an integer
        // representation in Tcl 8.6. SQL, call and source hashes are checked
        // by the caller; both engines' actual bindings remain in the trace.
        if (source == "test/fts4langid.test" && id is "fts4langid-5.4.4.2" or "fts4langid-5.4.4.4")
            return JsonElement.DeepEquals(expected, JsonSerializer.SerializeToElement(new[]
                { new { Name = "$lid", Value = new { Type = "text-utf8", Value = "34" } } })) &&
                JsonElement.DeepEquals(actual, JsonSerializer.SerializeToElement(new[]
                { new { Name = "$lid", Value = new { Type = "integer", Value = "4" } } }));
        // Tcl 8.5 and 8.6 retain different internal types for the original
        // COLS(a/b/c) constants. Keep actual bindings unchanged in the trace.
        if (source != "ext/fts5/test/fts5prefix.test" || !System.Text.RegularExpressions.Regex.IsMatch(id,
            @"^fts5prefix-3\.3\.[01]\.(?:[1-9]|10)\.(?:[abc]|\{(?:a b|b c|c a|a c|b a)\})\.highlight$")) return false;
        if (actual.GetArrayLength() != expected.GetArrayLength()) return false;
        for (int index = 0; index < actual.GetArrayLength(); index++)
        {
            if (JsonElement.DeepEquals(actual[index], expected[index])) continue;
            var declared = expected[index];
            if (declared.EnumerateObject().Count() != 2 || !declared.TryGetProperty("Name", out var name) ||
                name.GetString() is not ("$idx" or "$idx1" or "$idx2") || !declared.TryGetProperty("Value", out var value)) return false;
            if (value.EnumerateObject().Count() != 2 || value.GetProperty("Type").GetString() != "text-utf8") return false;
            string? integer = value.GetProperty("Value").GetString() switch { "30" => "0", "31" => "1", "32" => "2", _ => null };
            if (integer is null || !JsonElement.DeepEquals(actual[index], JsonSerializer.SerializeToElement(
                new { Name = name.GetString(), Value = new { Type = "integer", Value = integer } }))) return false;
        }
        return true;
    }

    internal static JsonElement[] ReadWorkCounters(JsonElement[] events)
    {
        Assert.That(M19OriginalSchedule.Hash(File.ReadAllText(Path.Combine(Oracle.Root,
            "vendor/sqlite/source/ext/fts5/test/fts5ah.test"))),
            Is.EqualTo("da9c33fe2af3867b0472b2894091e37e0ab175566a71e1e9eaf6941aca05b437"));
        const string sql="SELECT t1 FROM t1 WHERE t1 MATCH '*reads'";
        List<string> inputs=[];List<JsonElement> result=[];
        (string Id,int Call)? active=null;bool rowSeen=false;
        foreach(var e in events)
        {
            string kind=e.GetProperty("kind").GetString()!,id=e.GetProperty("id").GetString()!;
            var output=e;
            if(kind is "sql-start" or "typed-row" or "sql-end")
            {
                var d=JsonNode.Parse(e.GetProperty("detail").GetString()!)!;
                int call=d["call"]!.GetValue<int>();
                if(kind=="sql-start" && d["sql"]!.GetValue<string>()==sql)
                {
                    Assert.That(active,Is.Null);
                    Assert.That(d["connection"]!.GetValue<string>(),Is.EqualTo("db"));
                    Assert.That(d["parameters"]!.AsArray(),Is.Empty);
                    active=(id,call);rowSeen=false;inputs.Add(id+"\t"+call+"\n");
                }
                else if(active is not null)
                {
                    Assert.That((id,call),Is.EqualTo(active.Value));
                    if(kind=="typed-row")
                    {
                        Assert.That(rowSeen,Is.False);
                        Assert.That(d["columns"]!.AsArray().Select(v=>v!.GetValue<string>()),Is.EqualTo(new[]{"t1"}));
                        Assert.That(d["row"]!.AsArray(),Has.Count.EqualTo(1));
                        Assert.That(d["row"]![0]!["Type"]!.GetValue<string>(),Is.EqualTo("integer"));
                        string value=d["row"]![0]!["Value"]!.ToString();
                        Assert.That(long.TryParse(value,System.Globalization.NumberStyles.None,
                            System.Globalization.CultureInfo.InvariantCulture,out long n),Is.True);
                        Assert.That(inputs.Count%2==1?n==0:n>0,Is.True,"Cold/positive page-read counter");
                        rowSeen=true;d["row"]![0]!["Value"]="${REVIEWED_FTS_READ_WORK}";
                        var entry=JsonNode.Parse(e.GetRawText())!;entry["detail"]=d.ToJsonString();
                        output=JsonSerializer.SerializeToElement(entry);
                    }
                    else
                    {
                        Assert.That(kind,Is.EqualTo("sql-end"));Assert.That(rowSeen,Is.True);
                        Assert.That(d["tclCode"]!.GetValue<int>(),Is.Zero);
                        Assert.That(d["extended"]!.ToString(),Is.EqualTo("0"));
                        Assert.That(d["error"]!.GetValue<string>(),Is.Empty);active=null;
                    }
                }
            }
            result.Add(output);
        }
        Assert.That(active,Is.Null);Assert.That(inputs,Has.Count.EqualTo(170));
        Assert.That(M19OriginalSchedule.Hash(string.Concat(inputs)),
            Is.EqualTo("e9fd361dc15a84d8933ac07c7581bf754549ab26e3c740982e19489c4b83877f"));
        return result.ToArray();
    }

    private static bool PhysicalChangesOwner(string path,string id,int call,string sql)
    {
        if(path is "test/fts3corrupt4.test" or "ext/fts5/test/fts5corrupt3.test" or "ext/fts5/test/fts5corrupt5.test")
        {
            using var review=JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root,
                "tests/PumaDB.SqliteParityTests/UpstreamM19/fts-corruption-cases.json")));
            return review.RootElement.GetProperty("sources").GetProperty(path).GetProperty("changesOwners").EnumerateArray().Any(r=>
                r.GetProperty("id").GetString()==id && r.GetProperty("call").GetInt32()==call && r.GetProperty("sql").GetString()==sql &&
                !string.IsNullOrEmpty(r.GetProperty("reason").GetString()));
        }
        if(path=="ext/fts5/test/fts5corruptA.test")return (id,call,sql)==("",24,"DELETE FROM t1_data");
        if(path=="test/fts4merge4.test")return (id,call,sql)==
            ("fts4merge4-1.3",4005,"\n    INSERT INTO t1(t1) VALUES('merge=8,50');\n    COMMIT\n  ");
        if(path=="ext/fts5/test/fts5rowid.test")
            return id=="fts5rowid-2.4" && call==11 && sql.Contains("SELECT changes()=count(*) FROM x1_data;",StringComparison.Ordinal);
        if(path!="ext/fts5/test/fts5corrupt2.test")return false;
        return (call,id,sql) is (701,"","DELETE FROM x3_data") or
            (16283,"fts5corrupt2-5.1.1"," INSERT INTO x5(x5) VALUES('integrity-check') ") or
            (16284,"","ROLLBACK") or (16285,"fts5corrupt2-5.1.2","BEGIN");
    }

    internal static JsonElement[] Corrupt2Diagnostics(JsonElement[] events,string backend)
    {
        var pointers=new (int N,int Call,long Native,long Puma)[]{(1210,10866,137438953474,137707388810),
            (1220,10898,137438953750,137707388818),(1230,10930,137438954023,137707388810),
            (1240,10962,137438954299,137707388816),(1250,10994,137438954574,137707388810)};
        var rules=pointers.SelectMany(p=>new[]{2,3}.Select(s=>(Id:$"fts5corrupt2-3.2.{p.N}.{s}",Call:p.Call+s-2,
            Pointer:backend=="native"?p.Native:p.Puma,Suffix:s))).ToDictionary(p=>p.Id);
        HashSet<string> starts=[],seen=[],observed=[];List<JsonElement> result=[];
        foreach(var e in events)
        {
            string kind=e.GetProperty("kind").GetString()!,id=e.GetProperty("id").GetString()!;var output=e;
            if(rules.TryGetValue(id,out var observation) && kind=="observation")
            {
                var d=JsonNode.Parse(e.GetProperty("detail").GetString()!)!;string prefix=observation.Suffix==2?"1 ":"";
                Assert.That(seen,Does.Contain(id));Assert.That(observed.Add(id),Is.True);
                Assert.That(d["returnCode"]!.GetValue<int>(),Is.Zero);
                Assert.That(d["value"]!.GetValue<string>(),Is.EqualTo(prefix+"{fts5: corruption found reading blob "+observation.Pointer+" from table \"x3\"}"));
                d["value"]=prefix+"{fts5: corruption found reading blob ${REVIEWED_INVALID_POINTER} from table \"x3\"}";
                var entry=JsonNode.Parse(e.GetRawText())!;entry["detail"]=d.ToJsonString();output=JsonSerializer.SerializeToElement(entry);
            }
            if(rules.TryGetValue(id,out var rule) && kind is "sql-start" or "sql-end" or "typed-row")
            {
                var d=JsonNode.Parse(e.GetProperty("detail").GetString()!)!;
                Assert.That(d["call"]!.GetValue<int>(),Is.EqualTo(rule.Call));
                if(kind=="sql-start")
                {
                    Assert.That(starts.Add(id),Is.True);Assert.That(d["connection"]!.GetValue<string>(),Is.EqualTo("db"));
                    Assert.That(d["parameters"]!.AsArray(),Is.Empty);
                    Assert.That(d["sql"]!.GetValue<string>(),Is.EqualTo(rule.Suffix==2?
                        " INSERT INTO x3(x3) VALUES('integrity-check') ":"\n        PRAGMA integrity_check(x3);\n      "));
                }
                else if(kind==(rule.Suffix==2?"sql-end":"typed-row"))
                {
                    string expected=$"fts5: corruption found reading blob {rule.Pointer} from table \"x3\"";
                    const string projected="fts5: corruption found reading blob ${REVIEWED_INVALID_POINTER} from table \"x3\"";
                    Assert.That(starts,Does.Contain(id));Assert.That(seen.Add(id),Is.True);
                    if(rule.Suffix==2)
                    {
                        Assert.That(d["tclCode"]!.GetValue<int>(),Is.EqualTo(1));Assert.That(int.Parse(d["extended"]!.ToString()),Is.EqualTo(267));
                        Assert.That(d["error"]!.GetValue<string>(),Is.EqualTo(expected));d["error"]=projected;
                    }
                    else
                    {
                        Assert.That(d["columns"]!.AsArray().Select(v=>v!.GetValue<string>()),Is.EqualTo(new[]{"integrity_check"}));
                        Assert.That(d["row"]!.AsArray(),Has.Count.EqualTo(1));var cell=d["row"]![0]!;
                        Assert.That(cell["Type"]!.GetValue<string>(),Is.EqualTo("text-utf8"));
                        Assert.That(System.Text.Encoding.UTF8.GetString(Convert.FromHexString(cell["Value"]!.GetValue<string>())),Is.EqualTo(expected));
                        cell["Value"]=Convert.ToHexString(System.Text.Encoding.UTF8.GetBytes(projected));
                    }
                    var entry=JsonNode.Parse(e.GetRawText())!;entry["detail"]=d.ToJsonString();output=JsonSerializer.SerializeToElement(entry);
                }
            }
            result.Add(output);
        }
        Assert.That(starts,Is.EquivalentTo(rules.Keys));Assert.That(seen,Is.EquivalentTo(rules.Keys));
        Assert.That(observed,Is.EquivalentTo(rules.Keys));return result.ToArray();
    }

    // Native explicitly permits success OR corruption in these exact bodies.
    // Section 2 still requires every original document on success. Mutations,
    // the three positive detection counters, and all other goldens stay strict.
    internal static JsonElement[] Corrupt2OptionalResults(JsonElement[] events)
    {
        Assert.That(M19OriginalSchedule.Hash(File.ReadAllText(Path.Combine(Oracle.Root,
            "vendor/sqlite/source/ext/fts5/test/fts5corrupt2.test"))),
            Is.EqualTo("7af411c042a8c85631bba874ee8da528a40b30a17dba35a2e513bb8a8d5e9205"));
        var profiles=new Dictionary<char,(string Hash,string Expected,string Sql,int Count)>
        {
            ['2']=("5a3321fb794b0fbeb7fc01086efb634f847897e398f4c50dc1f799053e6bc512","1","SELECT rowid FROM t1 WHERE t1 MATCH 'x*'",22),
            ['3']=("6c533dc5b07165f1144e241637d30ec2019b84bd4967f07eb12f458bc6c61683","1","SELECT rowid FROM x3 WHERE x3 MATCH 'x AND a'",3759),
            ['4']=("f6aec6055bb95c59968b8acfad8709157e8fd9110a1a16728f8c9a90c00b6618","1","\n        SELECT rowid FROM x4 WHERE x4 MATCH 'a' ORDER BY 1 DESC\n      ",28),
            ['5']=("aff4022699c3341063c6b979f48875a8207c2b9afa46abe185114de5cf906dd5",""," INSERT INTO x5(x5) VALUES('integrity-check') ",1102)
        };
        var pattern=new System.Text.RegularExpressions.Regex(@"^fts5corrupt2-(2\.\d+\.3|3\.\d+\.\d+\.1|[45]\.\d+\.\d+)$");
        var counts=profiles.Keys.ToDictionary(k=>k,_=>0);string? active=null;int? call=null;bool ended=false;
        List<JsonElement> rows=[],result=[];
        foreach(var e in events)
        {
            string kind=e.GetProperty("kind").GetString()!,id=e.GetProperty("id").GetString()!;var output=e;
            if(pattern.IsMatch(id) && kind is "assertion-start" or "assertion-end")
            {
                using var document=JsonDocument.Parse(e.GetProperty("detail").GetString()!);var d=document.RootElement;
                char section=id.Split('-')[1][0];var profile=profiles[section];
                Assert.That(M19OriginalSchedule.Hash(d.GetProperty("command").GetString()!),Is.EqualTo(profile.Hash));
                Assert.That(d.GetProperty("expected").GetString(),Is.EqualTo(profile.Expected));
                if(kind=="assertion-start")
                {Assert.That(active,Is.Null);active=id;call=null;ended=false;rows.Clear();}
                else
                {
                    Assert.That(active,Is.EqualTo(id));Assert.That(call,Is.Not.Null);Assert.That(ended,Is.True);
                    Assert.That(e.GetProperty("status").GetString(),Is.EqualTo("passed"));counts[section]++;active=null;
                }
            }
            else if(active is not null && kind is "sql-start" or "sql-end" or "typed-row")
            {
                using var document=JsonDocument.Parse(e.GetProperty("detail").GetString()!);var d=document.RootElement;
                char section=active.Split('-')[1][0];int current=d.GetProperty("call").GetInt32();
                if(kind=="sql-start" && M19JsonText.Get(d.GetProperty("sql"))==profiles[section].Sql)
                {
                    Assert.That(call,Is.Null);Assert.That(id,Is.EqualTo(active));
                    Assert.That(d.GetProperty("connection").GetString(),Is.EqualTo("db"));
                    Assert.That(d.GetProperty("parameters").GetArrayLength(),Is.Zero);call=current;
                }
                else if(call==current)
                {
                    Assert.That(id,Is.EqualTo(active));Assert.That(ended,Is.False);
                    if(kind=="typed-row"){rows.Add(d.Clone());continue;}
                    Assert.That(kind,Is.EqualTo("sql-end"));int code=d.GetProperty("tclCode").GetInt32();
                    int extended=int.Parse(d.GetProperty("extended").ToString());string error=d.GetProperty("error").GetString()!;
                    bool success=code==0 && extended==0 && error=="";
                    Assert.That(success || code==1 && extended==267 && (error.StartsWith("fts5: corruption",StringComparison.Ordinal) ||
                        section!='2' && error=="database disk image is malformed" ||
                        section=='5' && error=="fts5: checksum mismatch for table \"x5\""),Is.True);
                    if(section=='2' && success)
                    {
                        Assert.That(rows,Has.Count.EqualTo(100));
                        for(int i=0;i<rows.Count;i++)
                        {
                            Assert.That(rows[i].GetProperty("columns").EnumerateArray().Select(v=>v.GetString()),Is.EqualTo(new[]{"rowid"}));
                            var row=rows[i].GetProperty("row");Assert.That(row.GetArrayLength(),Is.EqualTo(1));
                            Assert.That(row[0].GetProperty("Type").GetString(),Is.EqualTo("integer"));
                            Assert.That(row[0].GetProperty("Value").GetInt64(),Is.EqualTo(i+1));
                        }
                    }
                    ended=true;var value=JsonNode.Parse(d.GetRawText())!;value["tclCode"]=0;value["extended"]=0;value["error"]="";
                    var entry=JsonNode.Parse(e.GetRawText())!;entry["detail"]=value.ToJsonString();output=JsonSerializer.SerializeToElement(entry);
                }
            }
            result.Add(output);
        }
        Assert.That(active,Is.Null);foreach(var pair in profiles)Assert.That(counts[pair.Key],Is.EqualTo(pair.Value.Count));
        return result.ToArray();
    }

    // These original assertions explicitly discard corrupt SELECT results.
    // Preserve every mutation and input, but do not equate an undefined
    // partial rowset with an asserted result. Other errors still fail closed.
    internal static JsonElement[] DiscardedCorruptQueries(JsonElement[] events,string source)
    {
        bool four=source=="test/fts3corrupt2.test";
        Assert.That(source,Is.AnyOf("test/fts3corrupt2.test","ext/fts5/test/fts5corrupt4.test"));
        Assert.That(M19OriginalSchedule.Hash(File.ReadAllText(Path.Combine(Oracle.Root,"vendor/sqlite/source",source))),
            Is.EqualTo(four?"63e21796b3345d2a5c48f9776b06e9ad1faace60a19ee5ecf82508e460f78af5":
                "fe0ffd3c2f8568f10310e3d6436e285261f07fb1195dad9aef204605e233087f"));
        string prefix=four?"fts3corrupt2":"fts5corrupt4";
        string[] commands=four?["40db73546e0f465ba87a323c9c0c0695e97ac6e20fb488cada092b81e14237e1",
            "26939ee301b530111e3812259674b7c5057e9b144047c23ac1191ad8f4672510"]:
            ["12d0792f69d441d094dd3b5f64571485fba05ca1259393cfe831736fdadaff44"];
        string[] queries=four?[" SELECT * FROM t2 WHERE t2 MATCH 'a*' "]:
            ["SELECT snippet(ttt, -1, '.', '..', '[', ']'), * FROM ttt('e*')",
             "SELECT snippet(ttt, -1, '.', '..', '[', ']'), * FROM ttt('e* NOT ee*')"];
        string? active=null;int count=0,ordinal=0;HashSet<int> started=[],ended=[];List<JsonElement> result=[];
        foreach(var e in events)
        {
            string kind=e.GetProperty("kind").GetString()!,id=e.GetProperty("id").GetString()!;
            bool selected=id.StartsWith(prefix+"-",StringComparison.Ordinal) && id!=prefix+"-1.0";
            var output=e;
            if(selected && kind is "assertion-start" or "assertion-end")
            {
                using var detail=JsonDocument.Parse(e.GetProperty("detail").GetString()!);var d=detail.RootElement;
                Assert.That(d.GetProperty("expected").GetString(),Is.Empty);
                Assert.That(commands,Does.Contain(M19OriginalSchedule.Hash(d.GetProperty("command").GetString()!)));
                if(kind=="assertion-start")
                {Assert.That(active,Is.Null);active=id;started.Clear();ended.Clear();ordinal=0;}
                else
                {
                    Assert.That(active,Is.EqualTo(id));Assert.That(e.GetProperty("status").GetString(),Is.EqualTo("passed"));
                    Assert.That(started,Has.Count.EqualTo(four?1:2000));Assert.That(ended,Is.EquivalentTo(started));active=null;count++;
                }
            }
            else if(active is not null && kind is "sql-start" or "sql-end" or "typed-row")
            {
                var d=JsonNode.Parse(e.GetProperty("detail").GetString()!)!;int call=d["call"]!.GetValue<int>();
                if(kind=="sql-start" && queries.Contains(d["sql"]!.GetValue<string>()))
                {
                    Assert.That(id,Is.EqualTo(active));Assert.That(d["connection"]!.GetValue<string>(),Is.EqualTo("db"));
                    Assert.That(d["parameters"]!.AsArray(),Is.Empty);Assert.That(started.Add(call),Is.True);
                    Assert.That(d["sql"]!.GetValue<string>(),Is.EqualTo(queries[ordinal++%queries.Length]));
                }
                else if(started.Contains(call))
                {
                    Assert.That(id,Is.EqualTo(active));Assert.That(ended.Contains(call),Is.False);
                    if(kind=="typed-row")continue;
                    Assert.That(kind,Is.EqualTo("sql-end"));
                    int code=d["tclCode"]!.GetValue<int>(),extended=int.Parse(d["extended"]!.ToString());
                    string error=d["error"]!.GetValue<string>();
                    Assert.That(IsDiscardedCorruptQueryResult(source, code, extended, error), Is.True);
                    ended.Add(call);d["tclCode"]=0;d["extended"]=0;d["error"]="";
                    var entry=JsonNode.Parse(e.GetRawText())!;entry["detail"]=d.ToJsonString();output=JsonSerializer.SerializeToElement(entry);
                }
            }
            result.Add(output);
        }
        Assert.That(active,Is.Null);Assert.That(count,Is.EqualTo(four?3924:5));return result.ToArray();
    }

    internal static bool IsDiscardedCorruptQueryResult(string source, int code, int extended, string error)
    {
        if (code == 0) return extended == 0 && error.Length == 0;
        if (code != 1 || extended != 267) return false;
        if (error == "database disk image is malformed" || error.StartsWith("fts5: corruption", StringComparison.Ordinal))
            return true;
        if (source != "ext/fts5/test/fts5corrupt4.test") return false;
        // fts5SeekCursor also reports CORRUPT_VTAB when a mutated posting
        // names a missing content row. This source mutates only index blobs;
        // its four original content rows must still exist throughout.
        var missing = System.Text.RegularExpressions.Regex.Match(error,
            @"^fts5: missing row (-?(?:0|[1-9][0-9]*)) from content table 'main'\.'ttt_content'$");
        return missing.Success && long.TryParse(missing.Groups[1].Value,
            System.Globalization.NumberStyles.AllowLeadingSign, System.Globalization.CultureInfo.InvariantCulture, out long row) &&
            row.ToString(System.Globalization.CultureInfo.InvariantCulture) == missing.Groups[1].Value && row is not (>= 1 and <= 4);
    }

    // The full 65536-row original ends with COMMIT. Its xSync promotion
    // leaves a physical shadow-write count, also inherited by the next SELECT.
    internal static JsonElement[] UnicodeCommitChanges(JsonElement[] events, string backend)
    {
        Assert.That(M19OriginalSchedule.Hash(File.ReadAllText(Path.Combine(Oracle.Root,
            "vendor/sqlite/source/test/fts4unicode.test"))),
            Is.EqualTo("088e054fbe8a86e9ae60724dd1c03cac4a1d61b072c6bcde9304b7926cbd42c6"));
        Assert.That(backend, Is.AnyOf("native", "puma"));
        var rules = new Dictionary<int, (string Id, string Sql)>
        {
            [35] = ("fts4unicode-3.3", "3ca1a24960d5fad13ad2fe8cd68e4855f6bbf7fa94042cf3ad7d7647109f2b35"),
            [36] = ("fts4unicode-3.4", "24e3913bf12b881523c429b47bee7cf4b0bb8fb1356633de5c527e4763e43cdb")
        };
        HashSet<int> starts = [], ends = [];
        var result = events.Select(e =>
        {
            string? kind = e.GetProperty("kind").GetString();
            if (kind is not ("sql-start" or "sql-end")) return e;
            var value = JsonNode.Parse(e.GetProperty("detail").GetString()!)!;
            int call = value["call"]!.GetValue<int>();
            if (!rules.TryGetValue(call, out var rule)) return e;
            Assert.That(e.GetProperty("id").GetString(), Is.EqualTo(rule.Id));
            Assert.That(value["connection"]!.GetValue<string>(), Is.EqualTo("db"));
            if (kind == "sql-start")
            {
                Assert.That(starts.Add(call), Is.True);
                Assert.That(value["parameters"]!.AsArray(), Is.Empty);
                Assert.That(M19OriginalSchedule.Hash(value["sql"]!.GetValue<string>()), Is.EqualTo(rule.Sql));
                return e;
            }
            Assert.That(starts.Contains(call) && ends.Add(call), Is.True);
            Assert.That(value["extended"]!.ToJsonString(), Is.AnyOf("0", "\"0\""));
            Assert.That((value["tclCode"]!.GetValue<int>(), value["error"]!.GetValue<string>(),
                value["changes"]!.GetValue<int>()), Is.EqualTo((0, "", backend == "native" ? 2 : 1)));
            value["changes"] = "${REVIEWED_FTS4_COMMIT_FLUSH_changes}";
            var entry = JsonNode.Parse(e.GetRawText())!;
            entry["detail"] = value.ToJsonString();
            return JsonSerializer.SerializeToElement(entry);
        }).ToArray();
        Assert.That(starts, Is.EquivalentTo(rules.Keys));
        Assert.That(ends, Is.EquivalentTo(rules.Keys));
        return result;
    }

    // The original fourteen assertions discard both catchsql results. Preserve
    // their crash-safety contract without weakening the later error assertions.
    internal static JsonElement[] Corrupt7CrashOnly(JsonElement[] events, string backend)
    {
        const string source = "vendor/sqlite/source/ext/fts5/test/fts5corrupt7.test";
        Assert.That(M19OriginalSchedule.Hash(File.ReadAllText(Path.Combine(Oracle.Root, source))),
            Is.EqualTo("bb33c48306c1e9ab883d331d7148d4fe66799d6c595fc1e1756107acb9c8952c"));
        Assert.That(backend, Is.AnyOf("native", "puma"));
        long[] rowids = [1, 10, 137438953473, 137438953474, 137438953475, 137438953476, 137438953477];
        string[] population = [..rowids.Select(r => $"fts5corrupt7-1.2.{r}.3"),
            ..Enumerable.Repeat("fts5corrupt7-1.2.137438953475.3", 7)];
        string[] commands = ["9e46e4a928cd9f0e9b5a603fd733254fae888e107abf6fd18aac3d6fe634c4c5",
            "41bc247fd39869d580e68be51bafe098977e8304f360bdf9bc468f350bcfc33e"];
        var native = new Dictionary<int, (int Code, string Error, int Extended, int Changes)>
        {
            [17] = (0, "", 0, 1), [18] = (0, "", 0, 1), [25] = (0, "", 0, 1),
            [22] = (1, "fts5: corruption on page 2, segment 1, table \"t1\"", 267, 0),
            [30] = (1, "fts5: corruption on page 4, segment 1, table \"t1\"", 267, 0)
        };
        string? active = null;
        int ordinal = 0;
        List<int> calls = [];
        HashSet<int> ended = [], seen = [];
        var result = new List<JsonElement>(events.Length);
        foreach (var e in events)
        {
            string kind = e.GetProperty("kind").GetString()!, name = e.GetProperty("id").GetString()!;
            bool selected = name.StartsWith("fts5corrupt7-1.2.", StringComparison.Ordinal) && name.EndsWith(".3", StringComparison.Ordinal);
            JsonElement output = e;
            if (selected && kind == "assertion-start")
            {
                Assert.That(active, Is.Null);
                Assert.That(ordinal, Is.LessThan(14));
                Assert.That(name, Is.EqualTo(population[ordinal]));
                CheckAssertion(e, commands[ordinal / 7]);
                active = name;
                calls.Clear();
                ended.Clear();
            }
            else if (selected && kind is "sql-start" or "sql-end" or "typed-row")
            {
                Assert.That(active, Is.EqualTo(name));
                Assert.That(kind, Is.Not.EqualTo("typed-row"));
                var d = JsonNode.Parse(e.GetProperty("detail").GetString()!)!;
                int call = d["call"]!.GetValue<int>();
                if (kind == "sql-start")
                {
                    int index = calls.Count;
                    Assert.That(index, Is.LessThan(2));
                    int row = ordinal < 7 ? 123 + index : 124 - index;
                    Assert.That(call, Is.EqualTo(9 + 4 * ordinal + index));
                    Assert.That(d["connection"]!.GetValue<string>(), Is.EqualTo("db"));
                    Assert.That(d["parameters"]!.AsArray(), Is.Empty);
                    Assert.That(d["sql"]!.GetValue<string>(), Is.EqualTo($" DELETE FROM t1 WHERE rowid={row}; "));
                    calls.Add(call);
                }
                else
                {
                    Assert.That(calls, Does.Contain(call));
                    Assert.That(ended.Add(call), Is.True);
                    if (native.TryGetValue(call, out var canonical))
                    {
                        var wanted = backend == "native" ? canonical : (Code: 1, Error: "fts5: corruption in table \"t1\"", Extended: 267, Changes: 0);
                        Assert.That((d["tclCode"]!.GetValue<int>(), d["error"]!.GetValue<string>(),
                            d["extended"]!.GetValue<int>(), d["changes"]!.GetValue<int>()), Is.EqualTo(wanted), $"Crash-only call {call}");
                        d["tclCode"] = canonical.Code;
                        d["error"] = canonical.Error;
                        d["extended"] = canonical.Extended;
                        d["changes"] = canonical.Changes;
                        var entry = JsonNode.Parse(e.GetRawText())!;
                        entry["detail"] = d.ToJsonString();
                        output = JsonSerializer.SerializeToElement(entry);
                        seen.Add(call);
                    }
                }
            }
            else if (selected && kind == "assertion-end")
            {
                Assert.That(active, Is.EqualTo(name));
                Assert.That(e.GetProperty("status").GetString(), Is.EqualTo("passed"));
                Assert.That(calls, Has.Count.EqualTo(2));
                Assert.That(ended, Is.EquivalentTo(calls));
                CheckAssertion(e, commands[ordinal / 7]);
                active = null;
                ordinal++;
            }
            result.Add(output);
        }
        Assert.That(active, Is.Null);
        Assert.That(ordinal, Is.EqualTo(14));
        Assert.That(seen, Is.EquivalentTo(native.Keys));
        return result.ToArray();

        static void CheckAssertion(JsonElement e, string hash)
        {
            using var detail = JsonDocument.Parse(e.GetProperty("detail").GetString()!);
            Assert.That(detail.RootElement.GetProperty("expected").GetString(), Is.Empty);
            Assert.That(M19OriginalSchedule.Hash(detail.RootElement.GetProperty("command").GetString()!), Is.EqualTo(hash));
        }
    }
}
