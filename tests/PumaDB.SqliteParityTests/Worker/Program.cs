using System.Text.Json;
using PumaDB.SqliteParity;
if (args is ["speed-corpus", var speedSource, var speedMode, var speedOutput])
{ SpeedCorpus.Run(speedSource, speedMode, speedOutput); return; }
if (args is ["corpus-supervisor-probe", var behavior, _, var probeOutput])
{ CorpusSupervisorProbe.Run(behavior, probeOutput); return; }
if (args is ["fuzz-corpus", var fuzzSource, var fuzzStart, var fuzzCount, var fuzzMode, var fuzzOutput])
{ FuzzCorpus.Run(fuzzSource, int.Parse(fuzzStart), int.Parse(fuzzCount), fuzzMode, fuzzOutput); return; }
if (args is ["seed-corpus", var seedSource, var seedMode, var seedOutput])
{ PublicSeedCorpus.Run(seedSource, seedMode, seedOutput); return; }
if (args is ["sample-corpus", var sampleSource, var sampleMode, var sampleOutput])
{ SampleCorpus.Run(sampleSource, sampleMode, sampleOutput); return; }
if (args is ["slt-corpus", var sltSource, var sltMode, var sltOutput])
{ SqlLogicCorpus.Run(sltSource, sltMode, sltOutput); return; }
if (Environment.GetEnvironmentVariable("M19_NATIVE_SYSCALL_FIXTURE") == "1") TclWorker.InstallNativeSyscallFixture();
if (Environment.GetEnvironmentVariable("M19_NATIVE_SYSCALL_FIXTURE") == "2") TclWorker.InstallSystemFaultFixture();
if(Environment.GetEnvironmentVariable("M19_EXCEPTION_TRACE")=="1")
{
    int remaining=32;
    AppDomain.CurrentDomain.FirstChanceException+=(_,args)=>
    {
        if(args.Exception is PumaDB.Core.EngineException or PumaDB.Platform.VfsException or OverflowException && Interlocked.Decrement(ref remaining)>=0)
            Console.Error.WriteLine(args.Exception.ToString());
    };
}
if(args is ["fts-large-boundary"]) { FtsLargeBoundary.Run(); return; }
if (args is ["wal-source-role", var walPath, var walEngine, var walMode, var walStage, var walRole, var walOrdinal])
{ WalThreadSource.Child(walPath, walEngine, walMode, int.Parse(walStage), walRole, int.Parse(walOrdinal)); return; }
if(args is ["os-error-open-loop", var osFolder, var osMode]) { OsErrorOpenLoop.Run(osFolder, osMode); return; }
if(args is ["misc7-open-exhaustion", var descriptorFolder, var descriptorMode, var descriptorSql])
{ Misc7OpenExhaustion.Run(descriptorFolder, descriptorMode, descriptorSql); return; }
if(args is ["write-crash", var crashRoot, var crashPosition, var crashMode, var crashSql, var crashReceipt])
{ TclWorker.RunWriteCrash(crashRoot, int.Parse(crashPosition), crashMode, crashSql, crashReceipt); return; }
if(args is ["recovery-hold", var recoveryPath, var recoveryMode])
{ TclWorker.RunRecoveryHold(recoveryPath, recoveryMode); return; }
if(args.Length == 2 && args[0] == "tcl")
{
    if (!OperatingSystem.IsWindows()) { TclWorker.Run(args[1]); return; }
    // Match the POSIX worker's 8 MiB stack budget. Managed trigger programs
    // currently consume call frames; the smaller Windows main-thread stack
    // reaches the engine's safety guard before the original depth-1000 cases.
    Exception? failure = null;
    var thread = new Thread(() =>
    {
        try { TclWorker.Run(args[1]); }
        catch (Exception error) { failure = error; }
    }, 8 * 1024 * 1024);
    thread.Start();
    thread.Join();
    if (failure is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
    return;
}
if(args.Length is 3 or 4 && args[0]=="actor") { Actor.Run(args[1],args[2],args.Length==4?int.Parse(args[3]):null);return; }
_ = PumaDB.Testing.TestSynchronous.Mode;
Oracle.Load(args.Length == 2 && args[1] == "fts4");
string workspace = Path.GetFullPath(args[0]);
Directory.CreateDirectory(workspace);
Console.WriteLine("ready");
while(Console.ReadLine() is { } line)
{
    // The suite processes thousands of independent databases in one worker.
    // Reclaim completed fixtures between requests, within its fixed RSS budget.
    if(GC.GetTotalMemory(false)>16*1024*1024 || System.Diagnostics.Process.GetCurrentProcess().WorkingSet64>256L*1024*1024)
    {GC.Collect(2,GCCollectionMode.Aggressive,true,true);GC.WaitForPendingFinalizers();}
    string id="unparsed";
    try
    {
        if(line.Length>2*1024*1024)throw new InvalidDataException("Request budget exceeded");
        var scenario=JsonSerializer.Deserialize<Scenario>(line)??throw new InvalidDataException("Missing scenario");id=scenario.Id;
        Executor.Validate(scenario);
        var native=Executor.Run(scenario,true,Path.Combine(workspace,"native"));
        var puma=Executor.Run(scenario,false,Path.Combine(workspace,"puma"));
        Console.WriteLine(JsonSerializer.Serialize(new Response(id,native,puma,null)));
    }
    catch(Exception error)
    {
        foreach(var directory in Directory.GetDirectories(workspace))Directory.Delete(directory,true);
        Console.WriteLine(JsonSerializer.Serialize(new Response(id,null,null,error.ToString())));
    }
}
