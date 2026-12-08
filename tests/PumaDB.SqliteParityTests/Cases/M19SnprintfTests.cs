using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using PumaDB.Api;
using PumaDB.SqliteParity;
using PumaDB.Values;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19"), Category("M19BuiltinsApi")]
internal sealed class M19SnprintfTests
{
    private const string SourceHash = "95194cabf9dd369023ae32fc8ae2fac64401b63aff9953e69f8c9e3434de020b";
    private static readonly Lazy<JsonElement> Native = new(() =>
    {
        string directory = Path.Combine(Path.GetTempPath(), "pumadb-snprintf-" + Guid.NewGuid().ToString("N"));
        var start = new ProcessStartInfo(OperatingSystem.IsWindows() ? "python" : "python3")
        {
            WorkingDirectory = Oracle.Root, RedirectStandardOutput = true, RedirectStandardError = true
        };
        start.ArgumentList.Add("tools/m19/run_snprintf.py");
        start.ArgumentList.Add("--output");
        start.ArgumentList.Add(directory);
        try
        {
            using var process = Process.Start(start)!;
            var output = process.StandardOutput.ReadToEndAsync();
            var error = process.StandardError.ReadToEndAsync();
            if (!process.WaitForExit(300_000)) { process.Kill(entireProcessTree: true); Assert.Fail("Native snprintf timed out"); }
            Assert.That(process.ExitCode, Is.Zero, error.GetAwaiter().GetResult());
            using var receipt = JsonDocument.Parse(output.GetAwaiter().GetResult());
            return receipt.RootElement.Clone();
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true); }
    });

    [TestCase(17), TestCase(16)]
    public void OriginalSnprintfFloatingBufferCapacitiesPreserveTheGoldenAndBounds(int capacity)
    {
        byte[] source = File.ReadAllBytes(Path.Combine(Oracle.Root, "vendor/sqlite/source/test/c/snprintf1.c"));
        Assert.That(Convert.ToHexStringLower(SHA256.HashData(source)), Is.EqualTo(SourceHash));
        Assert.That(Native.Value.GetProperty("sourceSha256").GetString(), Is.EqualTo(SourceHash));
        Assert.That(Native.Value.GetProperty("passed").GetInt32(), Is.EqualTo(2));

        // Match the original 32-byte array and its two public buffer capacities.
        // Sentinels also detect a write beyond the terminator or supplied span.
        byte[] buffer = Enumerable.Repeat((byte)0xa5, 32).ToArray();
        int written = SqliteUtilities.Format(buffer.AsSpan(0, capacity), "%.3f", SqlValue.FromReal(2023.0));
        Assert.That(written, Is.EqualTo(8));
        Assert.That(buffer[..8], Is.EqualTo("2023.000"u8.ToArray()));
        Assert.That(buffer[8], Is.Zero);
        Assert.That(buffer[9..], Is.All.EqualTo((byte)0xa5));
    }
}
