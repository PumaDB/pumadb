using System.Diagnostics;
using System.Text.Json;
using PumaDB.SqliteParity;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteStress"), Category("M19StorageDynamic")]
internal sealed class M19DynamicStorageTests
{
    [TestCase(TestName = "M19DynamicStorage[crash:complete-original-NORMAL-FULL]")]
    public async Task CompleteCrashSourceRetainsActualNativeAndWalFailurePositions()
    {
        string output = "artifacts/m19-storage/nunit-dynamic/" + Guid.NewGuid().ToString("N");
        var start = new ProcessStartInfo(OperatingSystem.IsWindows() ? "python" : "python3")
        {
            WorkingDirectory = Oracle.Root,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        foreach (string argument in new[] { "tools/m19/run_dynamic_storage.py", "--output", output })
            start.ArgumentList.Add(argument);
        start.Environment["PYTHONUTF8"] = "1";
        using var process = Process.Start(start)!;
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        try
        {
            await process.WaitForExitAsync().WaitAsync(TimeSpan.FromHours(5));
            Assert.That(process.ExitCode, Is.Zero, await stdout + await stderr);
        }
        finally
        {
            if (!process.HasExited) process.Kill(entireProcessTree: true);
        }
        using var validation = JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root, output, "validation.json")));
        var source = validation.RootElement;
        Assert.That(source.GetProperty("path").GetString(), Is.EqualTo("test/crash.test"));
        string original = File.ReadAllText(Path.Combine(Oracle.Root, "vendor/sqlite/source/test/crash.test"));
        Assert.That(M19OriginalSchedule.Hash(original), Is.EqualTo(source.GetProperty("sourceSha256").GetString()));
        Assert.That(source.GetProperty("evidence").GetProperty("populations").EnumerateArray()
            .Select(p => p.GetProperty("profile").GetString()),
            Is.EqualTo(new[] { "original/native", "Normal/native", "Normal/puma", "Full/native", "Full/puma" }));
        // The Python validator requires every original static assertion and
        // every consecutive real sync position through the terminal iteration.
        // Its fresh receipt contains the exact case census for each profile;
        // native journal and WAL synchronization counts are never equated.
    }
}
