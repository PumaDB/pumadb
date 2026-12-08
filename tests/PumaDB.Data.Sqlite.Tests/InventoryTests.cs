using System.Diagnostics;
using System.Text.Json;
using NUnit.Framework;

namespace PumaDB.Data.Sqlite.Tests;

[TestFixture]
public class InventoryTests
{
    [Test]
    public void ReferenceOwnershipLedgerContainsEveryPinnedMethodAndExpandedCase()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(TestContext.CurrentContext.TestDirectory, "Reference/test-inventory.json")));
        var entries = document.RootElement.EnumerateArray().ToArray();
        Assert.That(entries.Length, Is.EqualTo(514));
        Assert.That(entries.All(e => e.GetProperty("Id").GetString()!.StartsWith("upstream/")), Is.True);
        Assert.That(entries.Select(e => e.GetProperty("Id").GetString()).Distinct().Count(), Is.EqualTo(entries.Length));
        string[] dispositions = ["provider-parity", "shared-cache-boundary", "native-runtime-boundary"];
        var cases = new List<string>();
        foreach (var entry in entries)
        {
            Assert.That(entry.GetProperty("Disposition").GetString(), Is.AnyOf(dispositions));
            Assert.That(entry.GetProperty("Owner").GetString(), Does.Match(@"^M20\.(?:[1-9]|1[0-4])$"));
            var expanded = entry.GetProperty("Cases").EnumerateArray().Select(e => e.GetString()!).ToArray();
            Assert.That(expanded, Is.Not.Empty); cases.AddRange(expanded);
        }
        Assert.That(cases.Count, Is.EqualTo(689)); Assert.That(cases.Distinct().Count(), Is.EqualTo(cases.Count));
    }

    [Test]
    public void PinnedSourcePackagesEngineAndBenchmarkInputsHaveNotDrifted()
    {
        var start = new ProcessStartInfo(OperatingSystem.IsWindows() ? "python" : "python3") { WorkingDirectory = WorkerTests.RepositoryRoot, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        start.ArgumentList.Add("tools/provider_reference.py"); start.ArgumentList.Add("verify"); start.ArgumentList.Add("--static-only");
        using var process = Process.Start(start)!;
        var output = process.StandardOutput.ReadToEndAsync(); var error = process.StandardError.ReadToEndAsync();
        try
        {
            Assert.That(process.WaitForExit(30000), Is.True);
            Assert.That(process.ExitCode, Is.Zero, output.GetAwaiter().GetResult() + error.GetAwaiter().GetResult());
        }
        finally { if (!process.HasExited) process.Kill(true); }
    }

    [Test]
    public void ProductionProviderHasOnlyManagedEngineAndFrameworkDependencies()
    {
        var names = typeof(SqliteConnection).Assembly.GetReferencedAssemblies().Select(a => a.Name!).ToArray();
        Assert.That(names, Does.Contain("PumaDB"));
        Assert.That(names.Any(n => n.StartsWith("Microsoft.Data.Sqlite") || n.StartsWith("SQLitePCL") || n == "PumaDB.Async"), Is.False);
        Assert.That(names.Where(n => n != "PumaDB" && !n.StartsWith("System.") && n != "netstandard"), Is.Empty);
    }
}
