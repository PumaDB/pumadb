using System.Diagnostics;
using System.Text.Json;
using PumaDB.SqliteParity;
namespace PumaDB.SqliteParityTests;

internal sealed record WorkerMeasurements(double WallMilliseconds, long SampledPeakResidentBytes, long LifetimePeakResidentBytes,
    long SampledPeakOwnedBytes, int SampledPeakOwnedFiles, long ResponseBytes);

internal sealed class WorkerClient : IDisposable
{
    private readonly string _folder=Path.Combine(Path.GetTempPath(),"parity-worker-"+Guid.NewGuid().ToString("N"));
    private Process? _process;
    internal bool IsDisposed => _process is null;
    private Task<string>? _errors;
    internal static long MaximumWorkingSetBytes => 512L*1024*1024;
    private readonly long _maximumWorkingSetBytes;
    internal WorkerMeasurements? Measurements { get; private set; }
    public WorkerClient(long maximumWorkingSetBytes = 512L*1024*1024, bool fts4 = false)
    {
        _maximumWorkingSetBytes=maximumWorkingSetBytes;
        Directory.CreateDirectory(_folder);
        try
        {
            string configuration=TestContext.CurrentContext.TestDirectory.Replace(Path.DirectorySeparatorChar,'/').Contains("/Release/",StringComparison.Ordinal)?"Release":"Debug";
            var start=new ProcessStartInfo("dotnet") { RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true,UseShellExecute=false };
            // Force collections before the process watchdog ceiling on hosts
            // whose RAM-based default GC budget is much larger than 512 MiB.
            start.Environment["DOTNET_GCHeapHardLimit"]="8000000";
            start.ArgumentList.Add(Path.Combine(Oracle.Root,"tests/PumaDB.SqliteParityTests/Worker/bin",configuration,"net10.0/PumaDB.SqliteParityWorker.dll"));
            start.ArgumentList.Add(_folder);
            if (fts4) start.ArgumentList.Add("fts4");
            foreach (string variable in new[] { "TMPDIR", "TMP", "TEMP" }) start.Environment[variable]=_folder;
            _process=Process.Start(start)??throw new InvalidOperationException("Cannot start parity worker");
            _errors=_process.StandardError.ReadToEndAsync();
            var ready=_process.StandardOutput.ReadLineAsync();
            if(!ready.Wait(TimeSpan.FromSeconds(10)) || ready.Result!="ready")
            {
                string detail = _process.HasExited ? _errors.GetAwaiter().GetResult() : "startup timeout";
                throw new InvalidDataException("Parity worker did not become ready: " + detail);
            }
        }
        catch { Dispose();throw; }
    }
    public Response Run(Scenario scenario)
    {
        Executor.Validate(scenario);
        var process=_process??throw new ObjectDisposedException(nameof(WorkerClient));
        Measurements = null;
        long peakResident = 0, peakFiles = 0; int peakFileCount = 0;
        void Sample()
        {
            process.Refresh();
            var owned = OwnedFiles();
            peakResident = Math.Max(peakResident, process.WorkingSet64);
            peakFiles = Math.Max(peakFiles, owned.Bytes); peakFileCount = Math.Max(peakFileCount, owned.Count);
            if (process.WorkingSet64 > _maximumWorkingSetBytes) throw new InvalidDataException("Parity worker resident memory budget exceeded: " + process.WorkingSet64);
            if (owned.Bytes > scenario.MaxFileBytes) throw new InvalidDataException("Parity worker owned-file budget exceeded");
        }
        process.StandardInput.WriteLine(JsonSerializer.Serialize(scenario));process.StandardInput.Flush();
        var response=process.StandardOutput.ReadLineAsync();var clock=Stopwatch.StartNew();
        try
        {
            if (scenario.MeasureResources) Sample();
            while(!response.Wait(10))
            {
                Sample();
                if(clock.ElapsedMilliseconds>scenario.TimeoutMilliseconds)throw new TimeoutException("Parity worker exceeded case wall-time budget: "+scenario.Id);
            }
            if(response.Result is not { } json)throw new InvalidDataException("Worker exited: "+(_errors?.GetAwaiter().GetResult()??""));
            if(json.Length>64*1024*1024)throw new InvalidDataException("Worker response budget exceeded");
            var result=JsonSerializer.Deserialize<Response>(json)??throw new InvalidDataException("Missing worker response");
            if(result.Id!=scenario.Id)throw new InvalidDataException("Wrong worker request identity");
            if (scenario.MeasureResources)
            {
                Sample();
                Measurements = new(clock.Elapsed.TotalMilliseconds,peakResident,process.PeakWorkingSet64,peakFiles,peakFileCount,System.Text.Encoding.UTF8.GetByteCount(json));
            }
            return result;
        }
        catch { Dispose();throw; }
    }
    private (long Bytes, int Count) OwnedFiles() => SampleOwnedFiles(_folder);

    internal static (long Bytes, int Count) SampleOwnedFiles(string root)
    {
        long total=0; int count=0;
        var pending = new Stack<string>();
        pending.Push(root);
        while (pending.TryPop(out string? folder))
        {
            int previousDepth = pending.Count, previousCount = count;
            long previousTotal = total;
            for (int attempt = 0; ; attempt++)
            {
                try
                {
                    foreach (string directory in Directory.EnumerateDirectories(folder)) pending.Push(directory);
                    foreach (string file in Directory.EnumerateFiles(folder))
                        try { total += new FileInfo(file).Length; count++; }
                        catch (FileNotFoundException) { }
                        catch (UnauthorizedAccessException) when (OperatingSystem.IsWindows() && Disappeared(file)) { }
                    break;
                }
                catch (DirectoryNotFoundException) { break; }
                catch (UnauthorizedAccessException) when (OperatingSystem.IsWindows())
                {
                    if (Disappeared(folder)) break;
                    if (attempt == 4) throw;
                    // The worker may have recreated the directory before the
                    // existence check. Retry its enumeration, keeping siblings
                    // and rolling back this attempt's partial resource counts.
                    while (pending.Count > previousDepth) pending.Pop();
                    total = previousTotal;
                    count = previousCount;
                    Thread.Sleep(1);
                }
            }
        }
        return (total,count);
    }

    private static bool Disappeared(string path)
    {
        // Exists() also returns false for a permission error. Require an
        // actual not-found result, allowing a short delete-pending transition.
        for (int attempt = 0; attempt < 5; attempt++)
        {
            try { File.GetAttributes(path); return false; }
            catch (FileNotFoundException) { return true; }
            catch (DirectoryNotFoundException) { return true; }
            catch (UnauthorizedAccessException) when (attempt < 4) { Thread.Sleep(1); }
            catch (UnauthorizedAccessException) { return false; }
        }
        return false;
    }
    public void Dispose()
    {
        var process=_process;_process=null;
        if(process is not null)
        {
            try { if(!process.HasExited) { process.Kill(true);process.WaitForExit(5000); } }
            finally { process.Dispose(); }
        }
        if(Directory.Exists(_folder))Directory.Delete(_folder,true);
    }
}
