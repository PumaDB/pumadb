using System.Diagnostics;
using System.Text.Json;
using PumaDB.SqliteParity;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("M19Orchestration"), Category("M19slow")]
internal sealed class M19OrchestrationTests
{
    private static IEnumerable<TestCaseData> Campaigns()
    {
        foreach(string kind in new[]{"soak","mallocAll"})
            foreach(string backend in new[]{"native","Normal","Full"})
                yield return new TestCaseData(kind,backend).SetName($"M19Campaign[{kind},{backend}]");
    }

    [TestCaseSource(nameof(Campaigns))]
    public void OriginalAggregateDriverCompletesAndReleasesEveryChild(string kind,string backend)
        => ExecuteOrVerify("campaign/"+kind+"/"+backend,output=>
        {
            if(backend=="native") Run(["tools/m19/run_native_campaign.py",kind,"--output",output],7500);
            else Run(["tools/m19/run_managed_campaign.py",kind,"--durability",backend,"--configuration",Configuration,"--output",output],7500);
            Run(["tools/m19/qualify_campaign.py",output,"--output",output+".qualified.json"],3600);
        });

    [TestCase("speed1"),TestCase("speed1p"),TestCase("speed2"),TestCase("speed3"),TestCase("speed4"),TestCase("speed4p")]
    public void EntireTclSpeedWorkloadRetainsBothWalPolicies(string source)
        => ExecuteOrVerify("tcl/"+source,output=>
        {
            Run(["tools/m19/run_speed_schedules.py",source,"--configuration",Configuration,"--output",output],14400);
            Run(["tools/m19/qualify_companions.py","tcl",output,"--output",output+".qualified.json"],3600);
        });

    [TestCase("speedtest1"),TestCase("wordcount"),TestCase("startup-atrc"),TestCase("json-monitor")]
    public void CompleteGeneratedSqlCompanionRetainsAllStagesAndRows(string source)
        => ExecuteOrVerify("sql/"+source,output=>
        {
            string capture=output+".capture";
            if(source=="speedtest1") Run(["tools/m19/capture_speedtest.py","--output",capture],3600);
            else if(source=="wordcount")Run(["tools/m19/capture_wordcount.py","--output",capture],3600);
            else Run(["tools/m19/capture_support_workloads.py",source,"--output",capture],3600);
            Run(["tools/m19/run_speed_corpus.py","--capture",capture,"--configuration",Configuration,"--output",output],14400);
            Run(["tools/m19/qualify_companions.py","sql",output,"--output",output+".qualified.json"],3600);
        });

#if DEBUG
    private const string Configuration="Debug";
#else
    private const string Configuration="Release";
#endif

    private static void ExecuteOrVerify(string key,Action<string> execute)
    {
        string? evidence=Environment.GetEnvironmentVariable("PUMADB_M19_RECONCILIATION_EVIDENCE");
        if(evidence is null)
        {
            string output=Path.Combine(Oracle.Root,"artifacts/m19-reconcile/nunit",Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path.GetDirectoryName(output)!);
            execute(output);
            using var result=JsonDocument.Parse(File.ReadAllText(output+".qualified.json"));
            ValidateIdentity(key,result.RootElement);
        }
        else
        {
            // Explicit evidence mode verifies prior full execution. It is
            // never presented as a fresh run of the currently loaded engine.
            using var manifest=JsonDocument.Parse(File.ReadAllText(Path.GetFullPath(evidence,Oracle.Root)));
            Assert.That(manifest.RootElement.GetProperty("complete").GetBoolean(),Is.True);
            foreach(var input in manifest.RootElement.GetProperty("commonFiles").EnumerateArray())
                Assert.That(SampleCorpus.HashFile(Path.GetFullPath(input.GetProperty("path").GetString()!,Oracle.Root)),
                    Is.EqualTo(input.GetProperty("sha256").GetString()),input.ToString());
            var entry=manifest.RootElement.GetProperty("entries").GetProperty(key);
            string proof=Path.GetFullPath(entry.GetProperty("qualification").GetString()!,Oracle.Root);
            Assert.That(SampleCorpus.HashFile(proof),Is.EqualTo(entry.GetProperty("sha256").GetString()));
            using var result=JsonDocument.Parse(File.ReadAllText(proof));
            ValidateIdentity(key,result.RootElement);
            string report=Path.GetFullPath(result.RootElement.GetProperty("report").GetString()!,Oracle.Root);
            Assert.That(SampleCorpus.HashFile(report),Is.EqualTo(result.RootElement.GetProperty("reportSha256").GetString()));
            foreach(var input in entry.GetProperty("files").EnumerateArray())
                Assert.That(SampleCorpus.HashFile(Path.GetFullPath(input.GetProperty("path").GetString()!,Oracle.Root)),
                    Is.EqualTo(input.GetProperty("sha256").GetString()),input.ToString());
            TestContext.Out.WriteLine("Verified complete frozen execution: "+proof+"; not a fresh engine execution.");
        }
    }

    private static void ValidateIdentity(string key,JsonElement result)
    {
        Assert.That(result.GetProperty("complete").GetBoolean(),Is.True);
        string[] parts=key.Split('/');
        if(parts[0]=="campaign")
        {
            Assert.That(result.GetProperty("kind").GetString(),Is.EqualTo(parts[1]));
            Assert.That(result.GetProperty("backend").GetString(),Is.EqualTo(parts[2]));
        }
        else if(parts[0]=="tcl")
        {
            Assert.That(result.GetProperty("kind").GetString(),Is.EqualTo("tcl"));
            Assert.That(result.GetProperty("sources").EnumerateArray().Count(source=>
                source.GetProperty("source").GetString()=="test/"+parts[1]+".test"),Is.EqualTo(1));
        }
        else
        {
            Assert.That(result.GetProperty("kind").GetString(),Is.EqualTo("sql"));
            Assert.That(result.GetProperty("source").GetString(),Is.EqualTo(parts[1]=="speedtest1"?"speedtest1-mix1":parts[1]));
        }
    }

    private static void Run(string[] arguments,int seconds)
    {
        var start=new ProcessStartInfo(OperatingSystem.IsWindows() ? "python" : "python3"){WorkingDirectory=Oracle.Root,RedirectStandardOutput=true,RedirectStandardError=true};
        foreach(string argument in arguments)start.ArgumentList.Add(argument);
        start.Environment["PYTHONUTF8"] = "1";
        using var process=Process.Start(start)!;
        var stdout=process.StandardOutput.ReadToEndAsync();var stderr=process.StandardError.ReadToEndAsync();
        try
        {
            if(!process.WaitForExit(checked(seconds*1000))){process.Kill(true);Assert.Fail("Complete companion supervisor deadline");}
            Assert.That(process.ExitCode,Is.Zero,stdout.GetAwaiter().GetResult()+stderr.GetAwaiter().GetResult());
        }
        finally { if(!process.HasExited)process.Kill(true); }
    }
}
