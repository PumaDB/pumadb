using System.Text.Json;
using PumaDB.SqliteParity;
using static PumaDB.SqliteParityTests.M19TclAdapterTests;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("ParityHarness"), Category("SqliteFast"), Category("M19"), Category("M19Fts")]
internal sealed class M19FtsAdapterTests
{
    [Test]
    public void MixedFtsWritersShareLockGeometryAndCheckpointPast64KiB()
    {
        const string fixture = """
            set testdir [file dirname $argv0]
            source $testdir/tester.tcl
            db close
            m19_fts_interop_activate
            do_all_bc_test {
              do_test geometry {
                if {$::m19_backend eq "puma"} {
                  m19_native_control_pending_byte 0
                } else {
                  sqlite3_test_control_pending_byte 0
                }
              } 1073741824
              do_execsql_test populate {
                CREATE VIRTUAL TABLE t2 USING fts4(content);
                WITH RECURSIVE n(x) AS (VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<300)
                INSERT INTO t2 SELECT printf('%01024d',x) FROM n;
                PRAGMA wal_checkpoint(TRUNCATE);
              } {0 0 0}
              do_test main-file {expr {[file size test.db] > 65536}} 1
              do_test native-writer {
                sql2 {INSERT INTO t2 VALUES('native checkpoint'); PRAGMA wal_checkpoint(TRUNCATE)}
              } {0 0 0}
              do_execsql_test read-after-native {
                SELECT count(*) FROM t2;
                SELECT content FROM t2 WHERE t2 MATCH 'checkpoint';
                PRAGMA integrity_check;
              } {301 {native checkpoint} ok}
            }
            finish_test
            """;
        foreach (string mode in new[] { "Normal", "Full" })
        foreach (string backend in new[] { "native", "puma" })
        {
            var events = Run(fixture, backend, sourceFileName: "fts4merge3.test", durability: mode);
            Assert.That(M19OriginalSchedule.Assertions(events), Has.Count.EqualTo(5), backend + "/" + mode);
        }
    }

    [Test]
    public void CorruptionEquivalentsRequireEveryInputOutcomeAndPredecessor()
    {
        string directory=Path.Combine(Oracle.Root,"tests/PumaDB.SqliteParityTests/UpstreamM19/fts-corruption-controls");
        using var manifest=JsonDocument.Parse(File.ReadAllText(Path.Combine(directory,"manifest.json")));
        foreach(var fixture in manifest.RootElement.EnumerateArray())
        {
            string source=fixture.GetProperty("source").GetString()!,backend=fixture.GetProperty("backend").GetString()!;
            byte[] raw=File.ReadAllBytes(Path.Combine(directory,fixture.GetProperty("file").GetString()!));
            Assert.That(Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(raw)),Is.EqualTo(fixture.GetProperty("sha256").GetString()));
            var rows=System.Text.Encoding.UTF8.GetString(raw).Split('\n',StringSplitOptions.RemoveEmptyEntries)
                .Select(line=>JsonSerializer.Deserialize<JsonElement>(line)).ToArray();
            JsonElement[] Check(JsonElement[] entries)=>M19FtsContracts.CorruptionObservations(M19FtsContracts.CorruptionCases(entries,source,backend),source,backend);
            Assert.That(Check(rows),Is.Not.Empty);
            foreach(var invalid in new[]{rows[1..],rows[..^1],rows.Concat(rows).ToArray()})
                Assert.Throws<AssertionException>(()=>Check(invalid));
            foreach(var (kind,field,value) in new (string,string,object)[]{("sql-start","sql","SELECT 1"),("sql-start","connection","other"),
                ("sql-start","parameters",new[]{1}),("sql-end","extended",999),("sql-end","tclCode",99),
                ("sql-end","error","unrelated error"),("observation","value","wrong result")})
            {
                int index=Array.FindIndex(rows,e=>e.GetProperty("kind").GetString()==kind);
                var invalid=rows.ToArray();var e=System.Text.Json.Nodes.JsonNode.Parse(invalid[index].GetRawText())!;
                var d=System.Text.Json.Nodes.JsonNode.Parse(e["detail"]!.GetValue<string>())!;
                d[field]=JsonSerializer.SerializeToNode(value);e["detail"]=d.ToJsonString();invalid[index]=JsonSerializer.SerializeToElement(e);
                Assert.Throws<AssertionException>(()=>Check(invalid),source+"/"+field);
            }
            int rowIndex=Array.FindIndex(rows,e=>e.GetProperty("kind").GetString()=="typed-row");
            if(rowIndex>=0)
            {
                var invalid=rows.ToArray();var e=System.Text.Json.Nodes.JsonNode.Parse(invalid[rowIndex].GetRawText())!;
                var d=System.Text.Json.Nodes.JsonNode.Parse(e["detail"]!.GetValue<string>())!;
                d["row"]![0]!["Value"]="unexpected";e["detail"]=d.ToJsonString();invalid[rowIndex]=JsonSerializer.SerializeToElement(e);
                Assert.Throws<AssertionException>(()=>Check(invalid));
            }
            if(source.EndsWith("fts5corrupt5.test",StringComparison.Ordinal))
                Assert.Throws<AssertionException>(()=>Check(rows.Where(e=>e.GetProperty("id").GetString()!="fts5corrupt5-10.2").ToArray()));
        }
    }

    [Test]
    public void NativeHistorySnapshotRejectsChangedSchemaRowsAndUnownedPhases()
    {
        const string fixture="""
            set testdir [file dirname $argv0]
            source $testdir/tester.tcl
            set testprefix snapshot
            db eval {CREATE VIRTUAL TABLE t1 USING fts5(x);INSERT INTO t1 VALUES('changed original document')}
            do_test wrong-input {
              list [catch {m19_fts5_reader_image db t1 3.6} message] $message
            } {1 {Native FTS image original input drift}}
            do_execsql_test unchanged {SELECT rowid,x FROM t1} {1 {changed original document}}
            do_test wrong-phase {
              list [catch {m19_fts5_reader_image db t1 3.7} message] $message
            } {1 {Unreviewed native FTS reader image}}
            do_test wrong-owner {
              list [catch {m19_fts_corrupt_case {execsql {SELECT 1} db}} message] $message
            } {1 {Corruption equivalent assertion/input drift}}
            finish_test
            """;
        foreach(string backend in new[]{"native","puma"})Run(fixture,backend,sourceFileName:"fts5corrupt3.test");
    }

    [Test]
    public void BoundedCorruptQueriesRequireExactNativeRowsOrTheReviewedRejection()
    {
        var rows=File.ReadLines(Path.Combine(Oracle.Root,"tests/PumaDB.SqliteParityTests/UpstreamM19/fts3corrupt7-bounded-control.jsonl"))
            .Select(line=>JsonSerializer.Deserialize<JsonElement>(line)).ToArray();
        Assert.That(M19FtsContracts.Fts4BoundedQueries(rows),Has.Length.EqualTo(4));
        JsonElement Change(JsonElement row,string field,object value)
        {
            var e=System.Text.Json.Nodes.JsonNode.Parse(row.GetRawText())!;
            var d=System.Text.Json.Nodes.JsonNode.Parse(e["detail"]!.GetValue<string>())!;
            d[field]=JsonSerializer.SerializeToNode(value);e["detail"]=d.ToJsonString();return JsonSerializer.SerializeToElement(e);
        }
        var rejected=rows.Where(e=>e.GetProperty("kind").GetString()!="typed-row").Select(e=>
            e.GetProperty("kind").GetString()=="sql-end"?Change(Change(Change(e,"tclCode",1),"extended",267),"error","database disk image is malformed"):e).ToArray();
        Assert.That(M19FtsContracts.Fts4BoundedQueries(rejected),Has.Length.EqualTo(4));
        foreach(var invalid in new[]{rows[1..],rows[..^1],rows.Concat(rows[..2]).ToArray(),rows.Where((_,i)=>i!=3).ToArray()})
            Assert.Throws<AssertionException>(()=>M19FtsContracts.Fts4BoundedQueries(invalid));
        foreach(var (index,field,value) in new (int,string,object)[]{(0,"sql","SELECT 1"),(0,"parameters",new[]{1}),
            (0,"connection","other"),(1,"extended",267),(3,"columns",new[]{"other"}),
            (3,"row",new[]{new{Type="integer",Value="2"}}),(4,"tclCode",1),(4,"error","different"),(4,"call",99)})
        {
            var invalid=rows.ToArray();invalid[index]=Change(invalid[index],field,value);
            Assert.Throws<AssertionException>(()=>M19FtsContracts.Fts4BoundedQueries(invalid),field);
        }
        foreach(var (field,value) in new (string,object)[]{("extended",7),("extended",11),("error","SQL logic error")})
        {
            var invalid=rejected.ToArray();invalid[1]=Change(invalid[1],field,value);
            Assert.Throws<AssertionException>(()=>M19FtsContracts.Fts4BoundedQueries(invalid),field);
        }
    }

    [Test]
    public void CorruptAProjectionRetainsTheExactErrorAndEveryDiscardedQuery()
    {
        var rows=File.ReadLines(Path.Combine(Oracle.Root,"tests/PumaDB.SqliteParityTests/UpstreamM19/fts5corruptA-contract-control.jsonl"))
            .Select(line=>JsonSerializer.Deserialize<JsonElement>(line)).ToArray();
        Assert.That(M19FtsContracts.CorruptAResults(rows),Has.Length.EqualTo(rows.Length));
        foreach(var invalid in new[]{rows[1..],rows[..^1],rows[..1].Concat(rows[2..]).ToArray(),rows.Concat(rows[^4..]).ToArray()})
            Assert.Throws<AssertionException>(()=>M19FtsContracts.CorruptAResults(invalid));
        foreach(var (index,field,value) in new (int,string,object)[]{(0,"sql","SELECT 1"),(0,"parameters",new[]{1}),
            (0,"call",99),(1,"extended",0),(1,"error","other error"),(2,"command","catch {SELECT 1}"),
            (3,"sql","SELECT 1"),(3,"connection","other"),(4,"extended",7),(4,"error","out of memory")})
        {
            var invalid=rows.ToArray();var e=System.Text.Json.Nodes.JsonNode.Parse(invalid[index].GetRawText())!;
            var d=System.Text.Json.Nodes.JsonNode.Parse(e["detail"]!.GetValue<string>())!;
            d[field]=JsonSerializer.SerializeToNode(value);e["detail"]=d.ToJsonString();invalid[index]=JsonSerializer.SerializeToElement(e);
            Assert.Throws<AssertionException>(()=>M19FtsContracts.CorruptAResults(invalid),field);
        }
        JsonElement Partial(string type,string value)=>JsonSerializer.SerializeToElement(new{kind="typed-row",id="fts5corruptA-1.5",
            detail=JsonSerializer.Serialize(new{call=12,columns=new[]{"rowid"},row=new[]{new{Type=type,Value=value}}})});
        var partial=Partial("integer","1");
        Assert.That(M19FtsContracts.CorruptAResults([rows[0],partial,..rows[1..]]),Has.Length.EqualTo(rows.Length));
        var withBytes=JsonSerializer.SerializeToElement(new{kind="typed-row",id="fts5corruptA-1.5",
            detail=JsonSerializer.Serialize(new{call=12,columns=new[]{"rowid"},row=new[]{new{Type="integer",Value="1",Bytes=17}}})});
        Assert.That(M19FtsContracts.CorruptAResults([rows[0],withBytes,..rows[1..]]),Has.Length.EqualTo(rows.Length));
        foreach(var invalid in new JsonElement[][]{[rows[0],partial,partial,..rows[1..]],
            [..rows[..2],partial,..rows[2..]],[rows[0],Partial("integer","2"),..rows[1..]],
            [rows[0],Partial("text-utf8","31"),..rows[1..]]})
            Assert.Throws<AssertionException>(()=>M19FtsContracts.CorruptAResults(invalid));
    }

    [Test]
    public void ReadWorkProjectionRequiresEveryColdMeasurementAndItsActualTypedCounter()
    {
        JsonElement E(string kind,string id,object detail)=>JsonSerializer.SerializeToElement(new{kind,id,detail=JsonSerializer.Serialize(detail)});
        List<JsonElement> fixture=[];int ordinal=0;
        foreach(string line in File.ReadAllLines(Path.Combine(Oracle.Root,"tests/PumaDB.SqliteParityTests/UpstreamM19/fts5ah-read-inputs.tsv")))
        {
            string[] input=line.Split('\t');string id=input[0];int call=int.Parse(input[1]);
            fixture.Add(E("sql-start",id,new{call,connection="db",parameters=Array.Empty<int>(),sql="SELECT t1 FROM t1 WHERE t1 MATCH '*reads'"}));
            fixture.Add(E("typed-row",id,new{call,columns=new[]{"t1"},row=new[]{new{Type="integer",Value=ordinal++%2==0?"0":"47"}}}));
            fixture.Add(E("sql-end",id,new{call,tclCode=0,extended=0,error="",totalChanges=123}));
        }
        var rows=fixture.ToArray();var actual=M19FtsContracts.ReadWorkCounters(rows);
        Assert.That(actual,Has.Length.EqualTo(510));Assert.That(actual[2].GetRawText(),Is.EqualTo(rows[2].GetRawText()));
        foreach(var invalid in new[]{rows[3..],rows.Concat(rows[..3]).ToArray(),rows.Where((_,i)=>i!=1).ToArray(),rows[..^1]})
            Assert.Throws<AssertionException>(()=>M19FtsContracts.ReadWorkCounters(invalid));
        foreach(var (index,field,value) in new (int,string,object)[]{(0,"sql","SELECT 1"),(0,"parameters",new[]{1}),
            (0,"call",99),(0,"connection","other"),(1,"row",new[]{new{Type="integer",Value="1"}}),
            (4,"row",new[]{new{Type="integer",Value="0"}}),(4,"row",new[]{new{Type="real",Value="47"}}),
            (4,"row",new[]{new{Type="integer",Value="x"}}),(4,"columns",new[]{"wrong"}),
            (2,"extended",267),(2,"tclCode",1),(2,"error","corrupt")})
        {
            var invalid=(JsonElement[])rows.Clone();var entry=System.Text.Json.Nodes.JsonNode.Parse(invalid[index].GetRawText())!;
            var d=System.Text.Json.Nodes.JsonNode.Parse(entry["detail"]!.GetValue<string>())!;
            d[field]=JsonSerializer.SerializeToNode(value);entry["detail"]=d.ToJsonString();invalid[index]=JsonSerializer.SerializeToElement(entry);
            Assert.Throws<AssertionException>(()=>M19FtsContracts.ReadWorkCounters(invalid),field);
        }
    }

    [Test]
    public void LegacyImageReaderKeepsBytesAndCannotCreateOrEnableOrdinaryFts3Tables()
    {
        Oracle.Load();
        string path=Path.Combine(Path.GetTempPath(),"m19-legacy-image-"+Guid.NewGuid()+".db");
        try
        {
            Assert.That(SQLitePCL.raw.sqlite3_open(path,out var native),Is.Zero);
            try
            {
                Assert.That(SQLitePCL.raw.sqlite3_exec(native,"CREATE VIRTUAL TABLE f USING fts3(x);INSERT INTO f VALUES('hello world');"),Is.Zero);
            }
            finally { SQLitePCL.raw.sqlite3_close(native); }
            string fixture=$$$"""
                do_test install {db deserialize [binary format H* {{{Convert.ToHexString(File.ReadAllBytes(path))}}}]} {}
                do_execsql_test original-schema {
                  SELECT sql FROM sqlite_schema WHERE name='f';
                  SELECT count(*) FROM sqlite_schema WHERE name IN ('f_docsize','f_stat');
                } {{CREATE VIRTUAL TABLE f USING fts3(x)} 0}
                do_execsql_test postings {SELECT rowid,x FROM f WHERE f MATCH 'hello'} {1 {hello world}}
                do_catchsql_test invalid-merge {INSERT INTO f(f) VALUES('merge=0,1')} {1 {SQL logic error}}
                do_execsql_test still-no-stat {SELECT count(*) FROM sqlite_schema WHERE name='f_stat'} 0
                do_execsql_test first-merge {
                  INSERT INTO f(f) VALUES('merge=0,2');
                  SELECT count(*) FROM sqlite_schema WHERE name='f_stat';
                  SELECT rowid,x FROM f WHERE f MATCH 'hello';
                } {1 1 {hello world}}
                """;
            Assert.That(M19OriginalSchedule.Assertions(Run(fixture+"\nfinish_test","native",sourceFileName:"fts3corrupt7.test")),Has.Count.EqualTo(6));
            fixture+="""

                do_test create-rejected {catch {db eval {CREATE VIRTUAL TABLE other USING fts3(x)}}} 1
                do_execsql_test atomic {SELECT count(*) FROM sqlite_schema WHERE name GLOB 'other*'} 0
                reset_db
                do_catchsql_test ordinary {CREATE VIRTUAL TABLE f USING fts3(x)} {1 {no such module: fts3}}
                finish_test
                """;
            Assert.That(M19OriginalSchedule.Assertions(Run(fixture,"puma",sourceFileName:"fts3corrupt7.test")),Has.Count.EqualTo(9));
        }
        finally { File.Delete(path); }
    }

    [TestCase("fts3corrupt4.test"),TestCase("fts5vocab2.test")]
    public void CorruptionPrngPreservesEveryNativeInputByteAcrossShortAndLongRequests(string source)
    {
        const string fixture = """
            reset_prng_state
            foreach n {1 63 64 65 2829 3000 7} {
              do_test bytes-$n {
                set value [db one {SELECT hex(randomblob($n))}]
                expr {[string length $value]==2*$n}
              } 1
            }
            reset_prng_state
            do_test reset {
              set value [db one {SELECT hex(randomblob(1))}]
              expr {[string length $value]==2}
            } 1
            finish_test
            """;
        Assert.That(Observations(Run(fixture,"puma",sourceFileName:source)),
            Is.EqualTo(Observations(Run(fixture,"native",sourceFileName:source))));
    }

    [TestCase("adapter.test", "reset_prng_state")]
    [TestCase("fts3corrupt4.test", "do_test nested {catch {reset_prng_state}} 1")]
    [TestCase("adapter.test", "extra_schema_checks 0")]
    [TestCase("fts3corrupt4.test", "extra_schema_checks 2")]
    public void CorruptionOnlyControlsRejectUnreviewedSourcesAndShapes(string source,string operation)
    {
        var rows=Run("catch {"+operation+"};finish_test","puma",sourceFileName:source,allowUnsupported:true);
        Assert.That(rows.Any(e=>e.GetProperty("kind").GetString()=="unsupported"),Is.True);
    }

    [Test]
    public void CorruptPointerDiagnosticsRequireEveryExactInputAndError()
    {
        JsonElement E(string kind,string id,object detail)
            =>JsonSerializer.SerializeToElement(new{kind,id,detail=JsonSerializer.Serialize(detail)});
        JsonElement[] Fixture(bool native)
        {
            List<JsonElement> rows=[];
            foreach(var (n,first,left,right) in new (int,int,long,long)[]{
                (1210,10866,137438953474,137707388810),(1220,10898,137438953750,137707388818),
                (1230,10930,137438954023,137707388810),(1240,10962,137438954299,137707388816),
                (1250,10994,137438954574,137707388810)})
            foreach(int suffix in new[]{2,3})
            {
                string id=$"fts5corrupt2-3.2.{n}.{suffix}";int call=first+suffix-2;
                string message=$"fts5: corruption found reading blob {(native?left:right)} from table \"x3\"";
                string sql=suffix==2?" INSERT INTO x3(x3) VALUES('integrity-check') ":"\n        PRAGMA integrity_check(x3);\n      ";
                rows.Add(E("sql-start",id,new{call,connection="db",sql,parameters=Array.Empty<int>()}));
                rows.Add(suffix==2?E("sql-end",id,new{call,tclCode=1,extended=267,error=message}):
                    E("typed-row",id,new{call,columns=new[]{"integrity_check"},row=new[]{new{Type="text-utf8",Value=Convert.ToHexString(System.Text.Encoding.UTF8.GetBytes(message))}}}));
                rows.Add(E("observation",id,new{returnCode=0,value=(suffix==2?"1 ":"")+"{"+message+"}"}));
            }
            return rows.ToArray();
        }
        var rows=Fixture(false);
        Assert.That(M19FtsContracts.Corrupt2Diagnostics(rows,"puma").Select(e=>e.GetRawText()),
            Is.EqualTo(M19FtsContracts.Corrupt2Diagnostics(Fixture(true),"native").Select(e=>e.GetRawText())));
        foreach(var bad in new[]{rows[3..],rows.Concat(rows[..3]).ToArray(),rows.Where((_,i)=>i!=1).ToArray()})
            Assert.Throws<AssertionException>(()=>M19FtsContracts.Corrupt2Diagnostics(bad,"puma"));
        foreach(var (index,field,value) in new (int,string,object)[]{(0,"sql","SELECT 1"),(0,"parameters",new[]{1}),
            (0,"call",1),(1,"extended",19),(1,"error","database disk image is malformed"),(2,"value","1"),
            (4,"columns",new[]{"wrong"}),(4,"row",Array.Empty<int>())})
        {
            var bad=(JsonElement[])rows.Clone();var entry=System.Text.Json.Nodes.JsonNode.Parse(bad[index].GetRawText())!;
            var detail=System.Text.Json.Nodes.JsonNode.Parse(entry["detail"]!.GetValue<string>())!;
            detail[field]=JsonSerializer.SerializeToNode(value);entry["detail"]=detail.ToJsonString();
            bad[index]=JsonSerializer.SerializeToElement(entry);
            Assert.Throws<AssertionException>(()=>M19FtsContracts.Corrupt2Diagnostics(bad,"puma"),field);
        }
    }

    [Test]
    public void DiscardedCorruptionQueriesStillRequireEveryOriginalCallAndSafeErrors()
    {
        const string fts5Source = "ext/fts5/test/fts5corrupt4.test";
        const string missing = "fts5: missing row 23 from content table 'main'.'ttt_content'";
        Assert.That(M19FtsContracts.IsDiscardedCorruptQueryResult(fts5Source, 1, 267, missing), Is.True);
        foreach (long row in new[] { long.MinValue, -1L, 0L, 5L, long.MaxValue })
            Assert.That(M19FtsContracts.IsDiscardedCorruptQueryResult(fts5Source, 1, 267,
                $"fts5: missing row {row} from content table 'main'.'ttt_content'"), Is.True);
        foreach (string altered in new[] { missing.Replace("23", "1"), missing.Replace("23", "4"),
            missing.Replace("23", "023"), missing.Replace("23", "-0"), missing.Replace("23", "9223372036854775808"),
            missing.Replace("main", "temp"), missing.Replace("ttt_content", "other_content"), "out of memory" })
            Assert.That(M19FtsContracts.IsDiscardedCorruptQueryResult(fts5Source, 1, 267, altered), Is.False);
        Assert.That(M19FtsContracts.IsDiscardedCorruptQueryResult("test/fts3corrupt2.test", 1, 267, missing), Is.False);
        foreach (var (code, extended) in new[] { (0, 267), (1, 7), (1, 11), (1, 1), (2, 267) })
            Assert.That(M19FtsContracts.IsDiscardedCorruptQueryResult(fts5Source, code, extended, missing), Is.False);
        const string source="test/fts3corrupt2.test";
        const string command="\n      catchsql { SELECT * FROM t2 WHERE t2 MATCH 'a*' }\n      set {} {}\n    ";
        string assertion=JsonSerializer.Serialize(new{command,expected=""});List<JsonElement> fixture=[];
        for(int call=0;call<3924;call++)
        {
            string id="fts3corrupt2-1.1."+call;
            fixture.Add(JsonSerializer.SerializeToElement(new{kind="assertion-start",id,detail=assertion}));
            fixture.Add(JsonSerializer.SerializeToElement(new{kind="sql-start",id,detail=JsonSerializer.Serialize(new{
                call,connection="db",parameters=Array.Empty<int>(),sql=" SELECT * FROM t2 WHERE t2 MATCH 'a*' "})}));
            fixture.Add(JsonSerializer.SerializeToElement(new{kind="typed-row",id,detail=JsonSerializer.Serialize(new{call,row=new[]{"discarded"}})}));
            fixture.Add(JsonSerializer.SerializeToElement(new{kind="sql-end",id,detail=JsonSerializer.Serialize(new{
                call,tclCode=1,extended=267,error="database disk image is malformed",changes=1,totalChanges=100})}));
            fixture.Add(JsonSerializer.SerializeToElement(new{kind="assertion-end",id,detail=assertion,status="passed"}));
        }
        var rows=fixture.ToArray();var result=M19FtsContracts.DiscardedCorruptQueries(rows,source);
        Assert.That(result,Has.Length.EqualTo(3924*4));
        using var detail=JsonDocument.Parse(result[2].GetProperty("detail").GetString()!);
        Assert.That(detail.RootElement.GetProperty("totalChanges").GetInt32(),Is.EqualTo(100));
        foreach(var bad in new[]{rows[5..],rows.Concat(rows[..5]).ToArray(),rows[..3].Concat(rows[4..]).ToArray()})
            Assert.Throws<AssertionException>(()=>M19FtsContracts.DiscardedCorruptQueries(bad,source));
        foreach(var (index,field,value) in new (int,string,object)[]{(0,"command","catch {SELECT 1}"),(0,"expected","1"),
            (1,"sql","SELECT 1"),(1,"parameters",new[]{1}),(3,"extended",7),(3,"error","out of memory")})
        {
            var bad=rows.ToArray();var e=System.Text.Json.Nodes.JsonNode.Parse(bad[index].GetRawText())!;
            var d=System.Text.Json.Nodes.JsonNode.Parse(e["detail"]!.GetValue<string>())!;
            d[field]=JsonSerializer.SerializeToNode(value);e["detail"]=d.ToJsonString();bad[index]=JsonSerializer.SerializeToElement(e);
            Assert.Throws<AssertionException>(()=>M19FtsContracts.DiscardedCorruptQueries(bad,source),field);
        }
    }

    [TestCase("Normal")]
    [TestCase("Full")]
    public void LegacyRenameFaultsCanRetryWithoutStaleVirtualAliases(string durability)
    {
        const string fixture="""
            source $testdir/malloc_common.tcl
            foreach DO_MALLOC_TEST {1 2} {
              reset_db
              do_execsql_test setup-$DO_MALLOC_TEST {
                CREATE VIRTUAL TABLE t10 USING fts4(x);
                INSERT INTO t10 VALUES('fts3 tables'),('are renameable');
              } {}
              do_write_test rename-$DO_MALLOC_TEST sqlite_master {ALTER TABLE t10 RENAME TO t11}
              do_select_test read-$DO_MALLOC_TEST {SELECT x FROM t11 WHERE t11 MATCH 'table*'} {{fts3 tables}}
              do_execsql_test intact-$DO_MALLOC_TEST {
                INSERT INTO t11(t11) VALUES('integrity-check');
                SELECT count(*) FROM sqlite_schema WHERE name LIKE 't10%';
              } 0
            }
            finish_test
            """;
        var rows=Run(fixture,"puma",sourceFileName:"e_fts3.test",durability:durability,ownedResourceFaults:true);
        Assert.That(M19OriginalSchedule.Assertions(rows),Is.Not.Empty);
        M19FtsFaultTests.AssertCompleteFaultBlocks(rows,
            ["rename-1.persistent","read-1.transient","rename-2.transient","read-2.persistent"]);
    }

    [Test]
    public void AuxiliaryOptimizeFaultsRestoreItsPrivateTransaction()
    {
        const string fixture = """
            source $testdir/malloc_common.tcl
            set DO_MALLOC_TEST 1
            do_execsql_test setup {
              CREATE VIRTUAL TABLE ft USING fts4(x);
              INSERT INTO ft(ft) VALUES('nodesize=24');
              WITH n(i) AS (VALUES(1) UNION ALL SELECT i+1 FROM n WHERE i<30)
                INSERT INTO ft SELECT printf('term%05d common',i) FROM n;
              INSERT INTO ft VALUES('extra word');
            } {}
            do_write_test optimize ft_segments {
              SELECT * FROM (SELECT optimize(ft) FROM ft LIMIT 1) EXCEPT SELECT 'Index optimized'
            }
            do_test autocommit {sqlite3_get_autocommit db} 1
            do_execsql_test integrity {INSERT INTO ft(ft) VALUES('integrity-check');SELECT count(*) FROM ft} 31
            finish_test
            """;
        var events=Run(fixture,"puma",sourceFileName:"fts3cov.test",ownedResourceFaults:true);
        Assert.That(M19OriginalSchedule.Assertions(events),Is.Not.Empty);
        M19FtsFaultTests.AssertCompleteFaultBlocks(events,["optimize.persistent"]);
    }

    [Test]
    public void LegacyFaultedCreateCanRetryAndPreservesSubsequentWrites()
    {
        const string fixture = """
            source $testdir/malloc_common.tcl
            set DO_MALLOC_TEST 1
            do_write_test create sqlite_master {CREATE VIRTUAL TABLE ft USING fts4(a,b)}
            do_write_test insert ft_content {INSERT INTO ft VALUES('one two','three')}
            do_select_test read {SELECT a FROM ft WHERE ft MATCH 'two'} {{one two}}
            do_execsql_test count {SELECT count(*) FROM sqlite_schema WHERE name GLOB 'ft*'} 6
            do_execsql_test integrity {INSERT INTO ft(ft) VALUES('integrity-check')} {}
            finish_test
            """;
        var events=Run(fixture,"puma",sourceFileName:"fts3malloc.test",ownedResourceFaults:true);
        Assert.That(M19OriginalSchedule.Assertions(events),Is.Not.Empty);
        M19FtsFaultTests.AssertCompleteFaultBlocks(events,["create.persistent","insert.persistent","read.transient"]);
    }

    [Test]
    public void UnicodeFlushContractRequiresBothExactCallsAndPreservesOtherCounters()
    {
        string source = File.ReadAllText(Path.Combine(Oracle.Root, "vendor/sqlite/source/test/fts4unicode.test"));
        var events = new List<JsonElement>();
        foreach (var (call, suffix) in new[] { (35, "3.3"), (36, "3.4") })
        {
            string marker = "do_execsql_test " + suffix + " {";
            int first = source.IndexOf(marker, StringComparison.Ordinal) + marker.Length;
            string sql = source[first..source.IndexOf("\n}", first, StringComparison.Ordinal)] + "\n";
            string id = "fts4unicode-" + suffix;
            events.Add(JsonSerializer.SerializeToElement(new { kind = "sql-start", id,
                detail = JsonSerializer.Serialize(new { call, connection = "db", sql, parameters = Array.Empty<int>() }) }));
            events.Add(JsonSerializer.SerializeToElement(new { kind = "sql-end", id,
                detail = JsonSerializer.Serialize(new { call, connection = "db", tclCode = 0, error = "", extended = "0",
                    changes = 1, totalChanges = 42, lastInsertRowId = 65538 }) }));
        }
        var rows = events.ToArray();
        var result = M19FtsContracts.UnicodeCommitChanges(rows, "puma");
        using var detail = JsonDocument.Parse(result[1].GetProperty("detail").GetString()!);
        Assert.That(detail.RootElement.GetProperty("totalChanges").GetInt32(), Is.EqualTo(42));
        Assert.That(detail.RootElement.GetProperty("changes").GetString(), Is.EqualTo("${REVIEWED_FTS4_COMMIT_FLUSH_changes}"));
        foreach (var bad in new[] { rows[..2], rows[1..], rows.Concat(rows[2..]).ToArray() })
            Assert.Throws<AssertionException>(() => M19FtsContracts.UnicodeCommitChanges(bad, "puma"));
        foreach (var (index, field, value) in new (int, string, object)[]
            { (0,"sql","COMMIT"), (0,"parameters",new[]{1}), (0,"connection","other"),
              (1,"changes",2), (1,"error","unexpected"), (1,"extended",1) })
        {
            var bad = rows.ToArray();
            var entry = System.Text.Json.Nodes.JsonNode.Parse(bad[index].GetRawText())!;
            var item = System.Text.Json.Nodes.JsonNode.Parse(entry["detail"]!.GetValue<string>())!;
            item[field] = JsonSerializer.SerializeToNode(value);
            entry["detail"] = item.ToJsonString();
            bad[index] = JsonSerializer.SerializeToElement(entry);
            Assert.Throws<AssertionException>(() => M19FtsContracts.UnicodeCommitChanges(bad, "puma"));
        }
    }

    [Test]
    public void CorruptionCrashOnlyContractRequiresAllOriginalBodiesAndExactOutcomes()
    {
        JsonElement[] Fixture(bool managed)
        {
            var events = new List<JsonElement>();
            long[] rows = [1, 10, 137438953473, 137438953474, 137438953475, 137438953476, 137438953477,
                ..Enumerable.Repeat(137438953475L, 7)];
            for (int ordinal = 0; ordinal < rows.Length; ordinal++)
            {
                string id = $"fts5corrupt7-1.2.{rows[ordinal]}.3";
                int[] docs = ordinal < 7 ? [123, 124] : [124, 123];
                string command = "\n" + string.Concat(docs.Select(row => $"    catchsql {{ DELETE FROM t1 WHERE rowid={row}; }}\n")) + "    set {} {}\n  ";
                string assertion = JsonSerializer.Serialize(new { command, expected = "" });
                events.Add(JsonSerializer.SerializeToElement(new { kind = "assertion-start", id, detail = assertion }));
                for (int index = 0; index < 2; index++)
                {
                    int call = 9 + 4 * ordinal + index;
                    events.Add(JsonSerializer.SerializeToElement(new { kind = "sql-start", id, detail = JsonSerializer.Serialize(new
                    { call, connection = "db", parameters = Array.Empty<int>(), sql = $" DELETE FROM t1 WHERE rowid={docs[index]}; " }) }));
                    bool special = call is 17 or 18 or 22 or 25 or 30;
                    bool error = special && (managed || call is 22 or 30);
                    events.Add(JsonSerializer.SerializeToElement(new { kind = "sql-end", id, detail = JsonSerializer.Serialize(new
                    { call, tclCode = error ? 1 : 0, error = !error ? "" : managed ? "fts5: corruption in table \"t1\"" :
                        $"fts5: corruption on page {(call == 22 ? 2 : 4)}, segment 1, table \"t1\"",
                        extended = error ? 267 : 0, changes = error ? 0 : 1, totalChanges = 100, lastInsertRowId = 7 }) }));
                }
                events.Add(JsonSerializer.SerializeToElement(new { kind = "assertion-end", id, detail = assertion, status = "passed" }));
            }
            return events.ToArray();
        }
        var native = Fixture(false);
        var managed = Fixture(true);
        Assert.That(M19FtsContracts.Corrupt7CrashOnly(managed, "puma").Select(e => e.GetRawText()),
            Is.EqualTo(M19FtsContracts.Corrupt7CrashOnly(native, "native").Select(e => e.GetRawText())));
        Assert.Throws<AssertionException>(() => M19FtsContracts.Corrupt7CrashOnly(managed[..^6], "puma"));
        Assert.Throws<AssertionException>(() => M19FtsContracts.Corrupt7CrashOnly([..managed, ..managed[^6..]], "puma"));
        Assert.Throws<AssertionException>(() => M19FtsContracts.Corrupt7CrashOnly(managed[1..], "puma"));
        foreach ((string kind, string field, object value) in new (string, string, object)[]
        {
            ("assertion-start", "command", "catchsql {SELECT 1}"), ("assertion-start", "expected", "1"),
            ("sql-start", "sql", "DELETE FROM other"), ("sql-start", "parameters", new[] { 1 }),
            ("sql-end", "extended", 19), ("sql-end", "changes", 1), ("sql-end", "error", "unexpected")
        })
        {
            var bad = (JsonElement[])managed.Clone();
            int index = Array.FindIndex(bad, e => e.GetProperty("kind").GetString() == kind &&
                (kind == "assertion-start" || JsonDocument.Parse(e.GetProperty("detail").GetString()!).RootElement.GetProperty("call").GetInt32() == 17));
            var entry = System.Text.Json.Nodes.JsonNode.Parse(bad[index].GetRawText())!;
            var detail = System.Text.Json.Nodes.JsonNode.Parse(entry["detail"]!.GetValue<string>())!;
            detail[field] = JsonSerializer.SerializeToNode(value);
            entry["detail"] = detail.ToJsonString();
            bad[index] = JsonSerializer.SerializeToElement(entry);
            Assert.Throws<AssertionException>(() => M19FtsContracts.Corrupt7CrashOnly(bad, "puma"), field);
        }
    }

    [Test]
    public void OriginalCorrupt2AlternativesKeepTheFullPopulationAndSuccessfulDocuments()
    {
        string source=File.ReadAllText(Path.Combine(Oracle.Root,"vendor/sqlite/source/ext/fts5/test/fts5corrupt2.test"));
        List<JsonElement> events=[];int call=0;
        JsonElement E(string kind,string id,object detail,string status="")
            =>JsonSerializer.SerializeToElement(new{kind,id,detail=JsonSerializer.Serialize(detail),status});
        foreach(var (section,marker,end,count,sql) in new[]{
            (2,"do_test 2.$i.3 {","} 1",22,"SELECT rowid FROM t1 WHERE t1 MATCH 'x*'"),
            (3,"do_test 3.$tn.$tn2.1 {","} {1}",3759,"SELECT rowid FROM x3 WHERE x3 MATCH 'x AND a'"),
            (4,"do_test 4.$tn.$tn2 {","} {1}",28,"\n        SELECT rowid FROM x4 WHERE x4 MATCH 'a' ORDER BY 1 DESC\n      "),
            (5,"do_test 5.$tn.$tn2 {","} {}",1102," INSERT INTO x5(x5) VALUES('integrity-check') ")})
        {
            int first=source.IndexOf(marker,StringComparison.Ordinal)+marker.Length;
            string indent=section==2?"  ":"    ";
            string command=source[first..(source.IndexOf("\n"+indent+end,first,StringComparison.Ordinal)+indent.Length+1)];
            var assertion=new{command,expected=section==5?"":"1"};
            for(int i=0;i<count;i++)
            {
                call++;string id="fts5corrupt2-"+(section==2?$"2.{i}.3":section==3?$"3.1.{i}.1":$"{section}.1.{i}");
                events.Add(E("assertion-start",id,assertion));
                events.Add(E("sql-start",id,new{call,connection="db",sql,parameters=Array.Empty<int>()}));
                events.Add(E("sql-end",id,new{call,tclCode=1,extended=267,error="fts5: corruption found",changes=0}));
                events.Add(E("assertion-end",id,assertion,"passed"));
            }
        }
        var rows=events.ToArray();Assert.That(M19FtsContracts.Corrupt2OptionalResults(rows),Has.Length.EqualTo(rows.Length));
        foreach(var bad in new[]{rows[4..],rows.Concat(rows[^4..]).ToArray(),rows.Where((_,i)=>i!=2).ToArray()})
            Assert.Throws<AssertionException>(()=>M19FtsContracts.Corrupt2OptionalResults(bad));
        string firstId=rows[0].GetProperty("id").GetString()!;
        var documents=Enumerable.Range(1,100).Select(i=>E("typed-row",firstId,new{call=1,columns=new[]{"rowid"},row=new[]{new{Type="integer",Value=i}}})).ToArray();
        var success=E("sql-end",firstId,new{call=1,tclCode=0,extended=0,error="",changes=0});
        Assert.That(M19FtsContracts.Corrupt2OptionalResults([..rows[..2],..documents,success,..rows[3..]]),Has.Length.EqualTo(rows.Length));
        Assert.Throws<AssertionException>(()=>M19FtsContracts.Corrupt2OptionalResults([..rows[..2],..documents[..99],success,..rows[3..]]));
        foreach(var (index,field,value) in new (int,string,object)[]{(0,"command","catch {SELECT 1}"),(0,"expected","0"),
            (1,"parameters",new[]{1}),(1,"sql","SELECT 1"),(2,"extended",7),(2,"error","out of memory")})
        {
            var bad=(JsonElement[])rows.Clone();var entry=System.Text.Json.Nodes.JsonNode.Parse(bad[index].GetRawText())!;
            var detail=System.Text.Json.Nodes.JsonNode.Parse(entry["detail"]!.GetValue<string>())!;detail[field]=JsonSerializer.SerializeToNode(value);
            entry["detail"]=detail.ToJsonString();bad[index]=JsonSerializer.SerializeToElement(entry);
            Assert.Throws<AssertionException>(()=>M19FtsContracts.Corrupt2OptionalResults(bad));
        }
    }

    [Test]
    public void CorruptImageFixtureInstallsActualBytesAndDefersValidationToTheOriginalSql()
    {
        const string fixture = """
            do_execsql_test setup {CREATE TABLE t(x);INSERT INTO t VALUES(42)} {}
            set bytes [db serialize]
            binary scan $bytes H* hex
            # Native deserialize expects an image without a WAL sidecar.
            set hex [string replace $hex 36 39 0101]
            # Damage the schema page's unused freeblock link, preserving cells.
            set hex [string replace $hex 202 205 ffff]
            foreach generation {1 2} {
              do_test install-$generation {db deserialize [binary format H* $hex]} {}
              do_execsql_test read-$generation {SELECT x FROM t} 42
              do_test integrity-$generation {expr {[db one {PRAGMA integrity_check}] eq "ok"}} 0
              do_catchsql_test mutate-$generation {CREATE TABLE other(x)} {1 {database disk image is malformed}}
            }
            db close
            finish_test
            """;
        foreach (string backend in new[] { "native", "puma" })
        {
            var events = Run(fixture, backend, sourceFileName: "fts5corrupt5.test");
            Assert.That(M19OriginalSchedule.Assertions(events), Has.Count.EqualTo(9));
        }
    }

    [Test]
    public void FtsFaultPopulationRejectsMissingPositionsBlocksAndTerminalSuccess()
    {
        JsonElement E(string kind,string id,string detail,string status="")
            =>JsonSerializer.SerializeToElement(new{kind,id,detail,status});
        var events=new[]{E("fts-fault-block-start","block",""),E("fts-fault-start","","memory 0 1"),
            E("fts-fault-stop","","1 1"),E("assertion-end","block.1","","passed"),
            E("fts-fault-start","","memory 0 2"),E("fts-fault-stop","","0 1"),
            E("assertion-end","block.2","","passed"),E("fts-fault-block-end","block","0")};
        M19FtsFaultTests.AssertCompleteFaultBlocks(events,["block"]);
        M19FtsFaultTests.AssertCompleteFaultBlocks([..events,..events],["block","block"]);
        Assert.Throws<AssertionException>(()=>M19FtsFaultTests.AssertCompleteFaultBlocks(events,["block","block"]));
        Assert.Throws<AssertionException>(()=>M19FtsFaultTests.AssertCompleteFaultBlocks(events,["block","missing"]));
        Assert.Throws<AssertionException>(()=>M19FtsFaultTests.AssertCompleteFaultBlocks(events[..^1],["block"]));
        Assert.Throws<AssertionException>(()=>M19FtsFaultTests.AssertCompleteFaultBlocks(events.Take(4).Append(events[^1]).ToArray(),["block"]));
        var skipped=(JsonElement[])events.Clone();skipped[4]=E("fts-fault-start","","memory 0 3");
        Assert.Throws<AssertionException>(()=>M19FtsFaultTests.AssertCompleteFaultBlocks(skipped,["block"]));
    }

    [Test]
    public void LegacyWriteTerminalRequiresActualChangedChecksumsAndACompleteFaultPosition()
    {
        JsonElement E(string kind,string id,string detail,string status="")
            =>JsonSerializer.SerializeToElement(new{kind,id,detail,status});
        string sums=new string('a',32)+" "+new string('b',32);
        var events=new[]{E("fts-fault-block-start","write","legacy-write original-sql"),
            E("fts-fault-start","write.1","memory 1 1"),E("fts-fault-stop","write.1","1 1"),
            E("assertion-end","write.1","","passed"),E("fts-fault-write-effect","write",sums),
            E("fts-fault-block-end","write","0")};
        M19FtsFaultTests.AssertCompleteFaultBlocks(events,["write"]);
        foreach(var (index,changed) in new[]{
            (0,E("fts-fault-block-start","write","legacy-read")),
            (1,E("fts-fault-start","write.1","unknown 1 1")),
            (1,E("fts-fault-start","write.1","memory 2 1")),
            (3,E("assertion-end","write.1","","failed")),
            (4,E("fts-fault-write-effect","other",sums)),
            (4,E("fts-fault-write-effect","write",new string('a',32)+" "+new string('a',32))),
            (4,E("fts-fault-write-effect","write","bad checksum"))})
        {
            var invalid=(JsonElement[])events.Clone();invalid[index]=changed;
            Assert.Throws<AssertionException>(()=>M19FtsFaultTests.AssertCompleteFaultBlocks(invalid,["write"]));
        }
        Assert.Throws<AssertionException>(()=>M19FtsFaultTests.AssertCompleteFaultBlocks(events.Where((_,i)=>i!=4).ToArray(),["write"]));
    }

    private static IEnumerable<string> Observations(JsonElement[] events)
        => events.Where(e => e.GetProperty("kind").GetString() != "adaptation").Select(Observation);

    [Test]
    public void HexadecimalPrepareFlagsReachTheManagedPreparationContract()
    {
        const string fixture = """
            proc module {method args} {
              if {$method eq "xConnect"} {return {CREATE TABLE x(a)}}
              return {}
            }
            register_tcl_module db xyz
            do_execsql_test setup {PRAGMA trusted_schema=OFF;CREATE VIRTUAL TABLE aa USING tcl(module)} {}
            foreach flags {32 0x20} {
              do_test blocked-$flags {
                list [catch {sqlite3_prepare_v3 db {INSERT INTO aa VALUES('x')} -1 $flags} message] $message
              } {1 {(1) unsafe use of virtual table "aa"}}
            }
            do_test ordinary {
              set statement [sqlite3_prepare_v3 db {INSERT INTO aa VALUES('x')} -1 0x00]
              sqlite3_finalize $statement
            } SQLITE_OK
            finish_test
            """;
        var native=Run(fixture,"native",sourceFileName:"fts4content.test");
        var managed=Run(fixture,"puma",sourceFileName:"fts4content.test");
        Assert.That(Observations(managed),Is.EqualTo(Observations(native)));
        var call=managed.Single(e=>e.GetProperty("kind").GetString()=="sql-start" && e.GetProperty("id").GetString()=="blocked-0x20");
        using var detail=JsonDocument.Parse(call.GetProperty("detail").GetString()!);
        Assert.That(detail.RootElement.GetProperty("parameters")[0].GetProperty("flags").GetInt32(),Is.EqualTo(32));
    }

    [Test]
    public void ObservingNativeResultsDoesNotChangeLaterBlobBindings()
    {
        const string fixture = """
            do_execsql_test setup {PRAGMA encoding='utf-16le';CREATE TABLE t(x)} {}
            set value [db one {SELECT X'2A12'}]
            do_execsql_test bound {INSERT INTO t VALUES($value);SELECT typeof(x),hex(x) FROM t} {blob 2A12}
            do_test internal-type {tcl_variable_type value} bytearray
            finish_test
            """;
        Assert.That(Observations(Run(fixture,"puma")),Is.EqualTo(Observations(Run(fixture,"native"))));
    }

    [TestCase("\\\"\\ud800\\\"", "eda080")]
    [TestCase("\\\"\\udfff\\\"", "edbfbf")]
    [TestCase("\\\"\\ud83d\\ude00\\\"", "f09f9880")]
    public void EvidenceHashesRetainSurrogates(string escaped,string hex)
    {
        using var document=JsonDocument.Parse(escaped.Replace("\\\"","\"",StringComparison.Ordinal));
        string value=M19JsonText.Get(document.RootElement);
        Assert.That(M19JsonText.Hash(value),Is.EqualTo(Convert.ToHexStringLower(
            System.Security.Cryptography.SHA256.HashData(Convert.FromHexString(hex)))));
        Assert.That(M19JsonText.Hash(value),Is.Not.EqualTo(M19JsonText.Hash("\ufffd")));
    }

    [Test]
    public void SqlAndScalarCallbackTransportKeepSupplementaryUnicodeAndCountedNul()
    {
        const string fixture = """
            set symbol [db one {SELECT char(0x1F75E)}]
            do_execsql_test sql-bytes "SELECT hex('$symbol') AS encoded" F09F9D9E
            proc annotate {text} {string map [list \x00 .] $text}
            db function annotate annotate
            do_execsql_test callback-bytes {
              SELECT annotate(CAST(X'616C7068610062657461' AS TEXT));
            } alpha.beta
            finish_test
            """;
        var native = Run(fixture, "native", sourceFileName: "fts5unicode.test");
        var managed = Run(fixture, "puma", sourceFileName: "fts5unicode.test");
        Assert.That(Observations(managed), Is.EqualTo(Observations(native)));
        Assert.That(native.Where(e => e.GetProperty("kind").GetString() == "sql-start")
            .Any(e => e.GetProperty("detail").GetString()!.Contains("F09F9D9E", StringComparison.Ordinal)), Is.True);
    }

    [TestCase("Normal"), TestCase("Full")]
    public void VirtualParentPrecedesShadowsAndFailedConstructionRollsBack(string mode)
    {
        const string fixture = """
            do_execsql_test schema-order {
              CREATE VIRTUAL TABLE f USING fts4(a,b);
              SELECT name FROM sqlite_schema WHERE type='table' ORDER BY rowid;
            } {f f_content f_segments f_segdir f_docsize f_stat}
            do_execsql_test collision-setup {CREATE TABLE g_segments(x); INSERT INTO g_segments VALUES(42)} {}
            do_catchsql_test collision {CREATE VIRTUAL TABLE g USING fts4(a)} {1 {vtable constructor failed: g}}
            do_execsql_test atomic-rollback {
              SELECT name FROM sqlite_schema WHERE name GLOB 'g*' ORDER BY rowid;
              SELECT x FROM g_segments;
              DROP TABLE g_segments;
              CREATE VIRTUAL TABLE g USING fts4(a);
              INSERT INTO g VALUES('hello');
              SELECT rowid,a FROM g WHERE g MATCH 'hello';
            } {g_segments 42 1 hello}
            finish_test
            """;
        Assert.That(Observations(Run(fixture, "puma", durability: mode)),
            Is.EqualTo(Observations(Run(fixture, "native", durability: mode))));
    }

    [TestCase("Normal"), TestCase("Full")]
    public void MatchInfoReadsOnlyRequestedMetadataAndRejectsCorruption(string mode)
    {
        const string fixture = """
            do_execsql_test setup {
              CREATE VIRTUAL TABLE f USING fts4(a,b);
              INSERT INTO f VALUES('hello world','hello');
              INSERT INTO f VALUES('world','');
            } {}
            sqlite3_db_config db DEFENSIVE 0
            foreach broken {NULL X'' X'00' X'80'} {
              do_execsql_test corrupt-$broken "UPDATE f_stat SET value=$broken" {}
              do_execsql_test local-$broken {
                SELECT length(matchinfo(f,'pcsyb')) FROM f WHERE f MATCH 'hello'
              } {28}
              do_catchsql_test global-$broken {
                SELECT matchinfo(f,'n') FROM f WHERE f MATCH 'hello'
              } {1 {database disk image is malformed}}
            }
            do_execsql_test short-stat {UPDATE f_stat SET value=X'01'} {}
            do_execsql_test count-only {
              SELECT length(matchinfo(f,'n')) FROM f WHERE f MATCH 'hello'
            } {4}
            do_catchsql_test missing-average {
              SELECT matchinfo(f,'a') FROM f WHERE f MATCH 'hello'
            } {1 {database disk image is malformed}}
            do_execsql_test broken-size {UPDATE f_docsize SET size=X''} {}
            do_execsql_test local-no-size {
              SELECT length(matchinfo(f,'pcsyb')) FROM f WHERE f MATCH 'hello'
            } {28}
            do_catchsql_test needed-size {
              SELECT matchinfo(f,'l') FROM f WHERE f MATCH 'hello'
            } {1 {database disk image is malformed}}
            finish_test
            """;
        Assert.That(Observations(Run(fixture, "puma", durability: mode)),
            Is.EqualTo(Observations(Run(fixture, "native", durability: mode))));
    }

    [Test]
    public void OriginTextUsesManagedTokenizerCallbacksAndPreservesOffsets()
    {
        const string fixture = """
            sqlite3_fts5_may_be_corrupt 0
            sqlite3_fts5_register_origintext db
            do_execsql_test origintext {
              CREATE VIRTUAL TABLE t USING fts5(x, tokenize='origintext unicode61', tokendata=1);
              INSERT INTO t VALUES('CAFÉ cafe Hello HELLO world');
              SELECT rowid,highlight(t,0,'[',']') FROM t WHERE t MATCH 'CAFE';
              SELECT rowid,highlight(t,0,'[',']') FROM t WHERE t MATCH 'hello';
              INSERT INTO t(t) VALUES('integrity-check');
            } {1 {[CAFÉ] [cafe] Hello HELLO world} 1 {CAFÉ cafe [Hello] [HELLO] world}}
            finish_test
            """;
        Assert.That(Observations(Run(fixture, "puma", sourceFileName: "fts5aa.test")),
            Is.EqualTo(Observations(Run(fixture, "native", sourceFileName: "fts5aa.test"))));
    }

    [Test]
    public void BasicFtsGrammarSwitchMatchesActualLiteralAndSemantics()
    {
        const string fixture = """
            set sqlite_fts3_enable_parentheses 0
            do_execsql_test grammar-profile {
              SELECT sqlite_compileoption_used('ENABLE_FTS3_PARENTHESIS');
              CREATE VIRTUAL TABLE t USING fts4(x);
              INSERT INTO t VALUES('a b');
              INSERT INTO t VALUES('a AND b');
              INSERT INTO t VALUES('a');
              INSERT INTO t VALUES('b');
              SELECT rowid FROM t WHERE t MATCH 'a AND b' ORDER BY rowid;
            } {0 2}
            do_test grammar-switch {set sqlite_fts3_enable_parentheses} 0
            finish_test
            """;
        var native = Run(fixture, "native", sourceFileName: "fts3matchinfo.test");
        var managed = Run(fixture, "puma", sourceFileName: "fts3matchinfo.test");
        Assert.That(Observations(managed), Is.EqualTo(Observations(native)));
    }

    [TestCase("fts3matchinfo.test", 1)]
    [TestCase("misc.test", 0)]
    public void UnreviewedFtsGrammarSwitchRemainsUnsupported(string source, int value)
    {
        var events = Run($"catch {{set sqlite_fts3_enable_parentheses {value}}};finish_test",
            "puma", sourceFileName: source, allowUnsupported: true);
        Assert.That(events.Any(item => item.GetProperty("kind").GetString() == "unsupported"), Is.True);
    }
}
