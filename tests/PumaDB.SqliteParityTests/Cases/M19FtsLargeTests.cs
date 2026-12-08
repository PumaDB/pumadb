using System.Diagnostics;
using System.Text.Json;
using PumaDB.SqliteParity;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("M19"), Category("M19large")]
internal sealed class M19FtsLargeTests
{
    [Test]
    public void Original1080MegabyteBindingRejectsWithoutCopyAndInsertsNull()
    {
        string output = "artifacts/m19-fts/large-nunit/" + Guid.NewGuid().ToString("N");
        var start = new ProcessStartInfo(OperatingSystem.IsWindows() ? "python" : "python3") { WorkingDirectory = Oracle.Root, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (string argument in new[] { "tools/m19/run_fts_large.py", "--boundary-only", "--output", output }) start.ArgumentList.Add(argument);
        #if DEBUG
        start.ArgumentList.Add("--configuration"); start.ArgumentList.Add("Debug");
        #endif
        start.Environment["PYTHONUTF8"] = "1";
        using var process = Process.Start(start)!;
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        try
        {
            Assert.That(process.WaitForExit(610_000), Is.True, "The budgeted child exceeded its deadline.");
            Assert.That(process.ExitCode, Is.Zero, stderr.GetAwaiter().GetResult());
        }
        finally { if (!process.HasExited) { process.Kill(true); process.WaitForExit(); } }
        using var receipt = JsonDocument.Parse(stdout.GetAwaiter().GetResult());
        var result = receipt.RootElement.GetProperty("result");
        Assert.That(result.GetProperty("length").GetInt32(), Is.EqualTo(1_080_000_000));
        Assert.That(result.GetProperty("nativeBind").GetInt32(), Is.EqualTo(18));
        Assert.That(result.GetProperty("managedBind").GetInt32(), Is.EqualTo(18));
        Assert.That(result.GetProperty("insertedNull").GetBoolean(), Is.True);
        Assert.That(result.GetProperty("managedBindingAllocatedBytes").GetInt64(), Is.LessThanOrEqualTo(4096));
    }
}
