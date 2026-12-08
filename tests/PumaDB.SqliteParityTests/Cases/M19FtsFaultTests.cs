using System.Diagnostics;
using System.Text.Json;
using System.Text.RegularExpressions;
using PumaDB.SqliteParity;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteSlow"), Category("M19"), Category("M19FtsFault")]
internal sealed class M19FtsFaultTests
{
    private readonly HashSet<string> _native = [];
    private readonly Dictionary<string,string[]> _nativeRegular = [];

    private static IEnumerable<TestCaseData> Sources()
    {
        using var ledger=JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root,
            "tests/PumaDB.SqliteParityTests/UpstreamM19/fts-fault-schedules.json")));
        foreach(var source in ledger.RootElement.GetProperty("files").EnumerateArray())
        foreach(string mode in new[]{"Normal","Full"})
            yield return new TestCaseData(source.Clone(),mode)
                .SetName($"M19FtsFault[{source.GetProperty("path").GetString()}:{mode}]");
    }

    [TestCaseSource(nameof(Sources))]
    public void EveryOriginalFaultBlockHasIndependentNativeAndOwnedResourceSchedules(JsonElement source,string mode)
    {
        string path=source.GetProperty("path").GetString()!;
        string original=File.ReadAllText(Path.Combine(Oracle.Root,"vendor/sqlite/source",path));
        Assert.That(M19OriginalSchedule.Hash(original),Is.EqualTo(source.GetProperty("sourceSha256").GetString()));
        int timeout=source.GetProperty("timeoutSeconds").GetInt32();
        if(!_native.Contains(path))
        {
            // JSON/typed observers consume sqlite3_malloc calls. Run the
            // original native fault fixture without an observer instead.
            string output="artifacts/m19-fts/nunit-native-faults/"+Guid.NewGuid().ToString("N");
            var start=new ProcessStartInfo(OperatingSystem.IsWindows() ? "python" : "python3")
                {WorkingDirectory=Oracle.Root,RedirectStandardOutput=true,RedirectStandardError=true};
            foreach(string arg in new[]{"tools/m19/run_fts_native_faults.py","--output",output,"--seconds",timeout.ToString(),path})
                start.ArgumentList.Add(arg);
            start.Environment["PYTHONUTF8"] = "1";
            using var process=Process.Start(start)!;
            var stdout=process.StandardOutput.ReadToEndAsync();var stderr=process.StandardError.ReadToEndAsync();
            try
            {
                Assert.That(process.WaitForExit((timeout+30)*1000),Is.True,"Native fault runner exceeded its resource budget");
                Assert.That(process.ExitCode,Is.Zero,stdout.GetAwaiter().GetResult()+stderr.GetAwaiter().GetResult());
            }
            finally{if(!process.HasExited)process.Kill(true);}
            using var report=JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root,output,"report.json")));
            var run=report.RootElement.GetProperty("runs")[0];
            Assert.That(run.GetProperty("complete").GetBoolean(),Is.True);
            Assert.That(run.GetProperty("errors").GetInt32(),Is.Zero);
            // C allocator positions vary with filenames and host allocation
            // details. Require the exact original block population and every
            // original golden, not a fabricated native allocation count.
            string identities=Path.Combine(Oracle.Root,output,path,"passing-identities.json");
            string[] nativeNames=JsonSerializer.Deserialize<string[]>(File.ReadAllText(identities))!;
            bool legacy=Path.GetFileName(path) is "fts3malloc.test" or "fts3cov.test" or "fts3expr.test" or
                "fts3defer.test" or "fts3rnd.test" or "fts3snippet.test" or "e_fts3.test";
            bool progress=path=="ext/fts5/test/fts5interrupt.test";
            string[] nativeBlocks=progress
                ?nativeNames.Where(id=>Regex.IsMatch(id,@"^fts5interrupt-1\.[12]\.1$")).Select(id=>id[..^2]).Order().ToArray()
                :legacy
                ?nativeNames.Select(id=>Regex.Match(id,@"^(.+\.(?:transient|persistent|ridiculous))\.(?:100000\.)?1$"))
                    .Where(m=>m.Success).Select(m=>m.Groups[1].Value).Order().ToArray()
                :nativeNames.Where(id=>Regex.IsMatch(id,@"-(?:oom|ioerr|shmerr|full|fullerr|cantopen|interrupt)[\w-]*\.1$") ||
                    path=="test/fts4merge2.test" && id=="fts4merge2-1.2-oom-transient.803")
                .Select(id=>id[..id.LastIndexOf('.')]).Order().ToArray();
            var expected=source.GetProperty("faultBlocks").EnumerateArray().Select(v=>v.GetString()!);
            if(source.TryGetProperty("excludedFaultBlocks",out var excluded))
                expected=expected.Concat(excluded.EnumerateArray().Select(v=>v.GetProperty("id").GetString()!));
            Assert.That(nativeBlocks,Is.EqualTo(expected.Order()));
            if(legacy)_nativeRegular[path]=nativeNames.Where(id=>!Regex.IsMatch(id,@"\.(?:transient|persistent|ridiculous)\.\d+(?:\.\d+)?$")).ToArray();
            if(progress)_nativeRegular[path]=nativeNames.Where(id=>!Regex.IsMatch(id,@"^fts5interrupt-1\.[12]\.\d+$")).ToArray();
            Assert.That(run.GetProperty("tests").GetInt32(),Is.GreaterThan(nativeBlocks.Length));
            _native.Add(path);
        }
        string modern=M19OriginalSchedule.Patch(original,source.GetProperty("patches"));
        Assert.That(M19OriginalSchedule.Hash(modern),Is.EqualTo(source.GetProperty("modernSourceSha256").GetString()));
        var events=M19TclAdapterTests.Run(modern,"puma",sourceFileName:Path.GetFileName(path),
            timeoutSeconds:timeout,durability:mode,ownedResourceFaults:true);
        Assert.That(M19OriginalSchedule.Assertions(events),Is.Not.Empty);
        AssertCompleteFaultBlocks(events,source.GetProperty("faultBlocks").EnumerateArray().Select(v=>v.GetString()!));
        if(_nativeRegular.TryGetValue(path,out var regular))
        {
            List<string> actual=[];bool active=false;
            foreach(var e in events)
            {
                string kind=e.GetProperty("kind").GetString()!;
                if(kind=="fts-fault-block-start")active=true;
                else if(kind=="fts-fault-block-end")active=false;
                else if(kind=="assertion-end" && !active)actual.Add(e.GetProperty("id").GetString()!);
            }
            if(source.TryGetProperty("excludedRegularCases",out var omitted))
                actual.AddRange(omitted.EnumerateArray().Select(e=>e.GetProperty("id").GetString()!));
            Assert.That(actual.Order(),Is.EqualTo(regular.Order()),"Every ordinary original assertion must also execute");
        }
    }

    internal static void AssertCompleteFaultBlocks(JsonElement[] events,IEnumerable<string> expected)
    {
        List<string> blocks=[];string? active=null,profile=null;int position=0,hits=-1;bool pending=false,stopped=false,effect=false,write=false,legacyIo=false,legacyMallocC=false;
        foreach(var e in events)
        {
            string kind=e.GetProperty("kind").GetString()!,id=e.GetProperty("id").GetString()!;
            string detail=e.GetProperty("detail").ToString();
            switch(kind)
            {
                case "fts-fault-block-start":
                    Assert.That(active,Is.Null,"Fault blocks may not nest");
                    active=id;position=0;hits=-1;pending=stopped=effect=false;profile=null;
                    write=detail.StartsWith("legacy-write ",StringComparison.Ordinal);
                    legacyIo=detail.StartsWith("legacy-ioerr ",StringComparison.Ordinal);
                    legacyMallocC=detail=="legacy-mallocC";blocks.Add(id);break;
                case "fts-fault-start":
                    Assert.That(active,Is.Not.Null);Assert.That(pending,Is.False);
                    var start=detail.Split(' ');Assert.That(start,Has.Length.EqualTo(3));
                    Assert.That(start[0],Is.AnyOf("memory","io","shm","open","full","interrupt","temp-read","temp-write","open-io","write-unlock"));
                    Assert.That(start[1],Is.AnyOf("0","1"));
                    string nextProfile=start[0]+" "+start[1];
                    if(profile is not null)Assert.That(nextProfile,Is.EqualTo(profile));
                    profile=nextProfile;
                    Assert.That(int.Parse(start[2]),Is.EqualTo(++position),"No reached fault position may be skipped");
                    if(position>1)Assert.That(hits,Is.GreaterThan(0),"Continue only while faults are reached");
                    pending=true;stopped=false;break;
                case "fts-fault-stop":
                    Assert.That(pending,Is.True);Assert.That(stopped,Is.False);
                    var stop=detail.Split(' ');hits=int.Parse(stop[0]);int visited=int.Parse(stop[1]);
                    Assert.That(visited,Is.GreaterThanOrEqualTo(0));Assert.That(hits,Is.GreaterThanOrEqualTo(0));
                    Assert.That(hits>0,Is.EqualTo(visited>=position));stopped=true;break;
                case "assertion-end" when pending && id==active+"."+position+(legacyIo?".3":legacyMallocC?".1":""):
                    Assert.That(stopped,Is.True);Assert.That(e.GetProperty("status").GetString(),Is.EqualTo("passed"));
                    pending=false;break;
                case "fts-fault-write-effect":
                    Assert.That(write,Is.True);Assert.That(id,Is.EqualTo(active));
                    Assert.That(stopped,Is.True);Assert.That(pending,Is.False);Assert.That(effect,Is.False);Assert.That(hits,Is.Positive);
                    var sums=detail.Split(' ');Assert.That(sums,Has.Length.EqualTo(2));
                    Assert.That(sums.All(s=>Regex.IsMatch(s,@"^[a-f0-9]{32}$")),Is.True);
                    Assert.That(sums[0],Is.Not.EqualTo(sums[1]));effect=true;break;
                case "fts-fault-block-end":
                    Assert.That(id,Is.EqualTo(active));Assert.That(detail,Is.EqualTo("0"));
                    Assert.That(position,Is.Positive);Assert.That(pending,Is.False);
                    Assert.That(hits==0 || effect,Is.True,"Require no-fault success or the original write checksum terminal");active=null;break;
            }
        }
        Assert.That(active,Is.Null);Assert.That(blocks.Order(),Is.EqualTo(expected.Order()),"Every original named fault block must execute");
    }
}
