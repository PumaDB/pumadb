using System.Diagnostics;
using System.Text.Json;
using NUnit.Framework;
using static PumaDB.Data.Sqlite.Tests.ConnectionTests;

namespace PumaDB.Data.Sqlite.Tests;

[TestFixture, NonParallelizable]
public class WorkerTests
{
    internal static string RepositoryRoot
    {
        get
        {
            var directory = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
            while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "global.json"))) directory = directory.Parent;
            return directory?.FullName ?? throw new DirectoryNotFoundException("Repository root");
        }
    }
    private static Process Start(params string[] arguments)
    {
        string configuration = new DirectoryInfo(TestContext.CurrentContext.TestDirectory).Parent!.Name;
        var start = new ProcessStartInfo("dotnet") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        start.ArgumentList.Add(Path.Combine(RepositoryRoot, "tests/PumaDB.Data.Sqlite.Tests/Worker/bin", configuration, "net10.0/PumaDB.ProviderWorker.dll"));
        foreach (string argument in arguments) start.ArgumentList.Add(argument);
        if (arguments is ["--temporal", _, _, _, var timeZone]) start.Environment["TZ"] = timeZone;
        return Process.Start(start)!;
    }

    [TestCase(false, "fr-FR", "UTC"), TestCase(true, "fr-FR", "UTC")]
    [TestCase(false, "ar-SA", "UTC"), TestCase(true, "ar-SA", "UTC")]
    [TestCase(false, "fr-FR", "America/New_York"), TestCase(true, "fr-FR", "America/New_York")]
    [TestCase(false, "ar-SA", "America/New_York"), TestCase(true, "ar-SA", "America/New_York")]
    public void TemporalAppContextSwitchMatchesInFreshProcesses(bool oldBehavior, string culture, string timeZone)
    {
        string Observe(string engine)
        {
            using var process = Start("--temporal", engine, oldBehavior.ToString(), culture, timeZone);
            var output = process.StandardOutput.ReadToEndAsync(); var error = process.StandardError.ReadToEndAsync();
            try
            {
                Assert.That(process.WaitForExit(10000), Is.True);
                Assert.That(process.ExitCode, Is.Zero, error.GetAwaiter().GetResult());
                return output.GetAwaiter().GetResult();
            }
            finally { if (!process.HasExited) { process.Kill(true); process.WaitForExit(5000); } }
        }
        Assert.That(Observe("provider"), Is.EqualTo(Observe("reference")));
    }

    [TestCase("SELECT 1<NUL>;SELECT 2", 1L)]
    [TestCase("<NUL>SELECT 2", null)]
    [TestCase("SELECT 1;<NUL>SELECT 2", 1L)]
    public void EmbeddedNulTerminatesSqlWhilePinnedReferenceHangIsIsolated(string sql, long? expected)
    {
        using var connection = new SqliteConnection("Data Source=:memory:"); connection.Open();
        Assert.That(Scalar(connection, sql.Replace("<NUL>", "\0", StringComparison.Ordinal)), Is.EqualTo(expected));
        using var process = Start("--nul-reference", sql);
        try
        {
            var started = process.StandardOutput.ReadLineAsync();
            Assert.That(started.Wait(TimeSpan.FromSeconds(10)), Is.True);
            Assert.That(started.Result, Is.EqualTo("executing"));
            Assert.That(process.WaitForExit(500), Is.False, "Pinned reference behavior changed: review the embedded-NUL boundary.");
        }
        finally { if (!process.HasExited) { process.Kill(entireProcessTree: true); process.WaitForExit(5000); } }
    }

    [TestCase("reference")]
    [TestCase("provider")]
    public void StreamingChildDoesNotRetainResultRows(string engine)
    {
        string directory = NewDirectory();
        try
        {
            string path = directory + "/stream.db";
            using (var connection = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={path};Pooling=False"))
            {
                connection.Open(); Execute(connection, "PRAGMA journal_mode=WAL; CREATE TABLE t(id INTEGER PRIMARY KEY,payload TEXT); WITH RECURSIVE n(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<30000) INSERT INTO t SELECT x,printf('%01024d',x) FROM n;");
            }
            var growth = new List<long>();
            foreach (int count in new[] { 5000, 30000 })
            {
                using var process = Start("--stream-memory", engine, path, count.ToString());
                var output = process.StandardOutput.ReadToEndAsync(); var error = process.StandardError.ReadToEndAsync();
                try
                {
                    Assert.That(process.WaitForExit(30000), Is.True, "Streaming child timeout");
                    Assert.That(process.ExitCode, Is.Zero, error.GetAwaiter().GetResult());
                    string receipt = output.GetAwaiter().GetResult(); TestContext.Out.WriteLine(engine + ": " + receipt);
                    using var result = JsonDocument.Parse(receipt);
                    Assert.That(result.RootElement.GetProperty("count").GetInt32(), Is.EqualTo(count));
                    Assert.That(result.RootElement.GetProperty("checksum").GetInt64(), Is.EqualTo((long)count * (count + 1) / 2 + (long)count * 1024));
                    growth.Add(result.RootElement.GetProperty("retainedGrowth").GetInt64());
                    Assert.That(growth[^1], Is.LessThan(8 * 1024 * 1024));
                }
                finally { if (!process.HasExited) { process.Kill(true); process.WaitForExit(5000); } }
            }
            Assert.That(growth[1] - growth[0], Is.LessThan(2 * 1024 * 1024), "Retained memory must stay flat as the returned data grows by 25 MiB.");
        }
        finally { Cleanup(directory); }
    }

    [Test]
    public void PoolChurnBoundsRetainedMemoryAndOperatingSystemHandles()
    {
        string directory = NewDirectory();
        try
        {
            using var process = Start("--pool-resources", directory);
            var output = process.StandardOutput.ReadToEndAsync();
            var error = process.StandardError.ReadToEndAsync();
            try
            {
                Assert.That(process.WaitForExit(30000), Is.True, "Pool resource child timeout");
                Assert.That(process.ExitCode, Is.Zero, error.GetAwaiter().GetResult());
                string receipt = output.GetAwaiter().GetResult();
                TestContext.Out.WriteLine(receipt);
                using var result = JsonDocument.Parse(receipt);
                long Value(string key) => result.RootElement.GetProperty(key).GetInt64();
                Assert.That(Value("baselineHandles"), Is.Positive, "The host must report actual handle counts.");
                // One physical connection per key in this fixture; allow four
                // OS handles each for the database, WAL and platform bookkeeping.
                long handleBound = Value("baselineHandles") + SqliteConnectionFactory.MaximumPoolGroups * 4 + 8;
                Assert.That(Value("firstHandles"), Is.LessThanOrEqualTo(handleBound));
                Assert.That(Value("secondHandles"), Is.LessThanOrEqualTo(handleBound));
                Assert.That(Value("clearedHandles"), Is.LessThanOrEqualTo(Value("baselineHandles") + 8));
                Assert.That(Value("secondMemory") - Value("firstMemory"), Is.LessThan(4 * 1024 * 1024));
                Assert.That(Value("clearedMemory") - Value("baselineMemory"), Is.LessThan(4 * 1024 * 1024));
            }
            finally { if (!process.HasExited) { process.Kill(true); process.WaitForExit(5000); } }
        }
        finally { Cleanup(directory); }
    }
}
