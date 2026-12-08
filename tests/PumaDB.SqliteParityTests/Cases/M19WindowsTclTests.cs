using System.Text.RegularExpressions;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteSlow"), Category("M19Storage"), Category("M19Windows")]
internal sealed class M19WindowsTclTests
{
    [TestCase("win32shm", 5)]
    [TestCase("win32longpath", 13)]
    [TestCase("win32nolock", 16)]
    [TestCase("symlink2", 13)]
    [TestCase("win32lock", -1)]
    public void NativeWindowsOriginalRetainsEveryApplicableAssertion(string source, int count)
    {
        M19HostDatabase.Original(source);
        if (!OperatingSystem.IsWindows()) Assert.Ignore("The pinned original requires the actual Windows host.");
        string script = File.ReadAllText(Path.Combine(PumaDB.SqliteParity.Oracle.Root,
            "vendor/sqlite/source/test", source + ".test"));
        var events = M19TclAdapterTests.Run(script, "native", sourceFileName: source + ".test",
            nativeProfile: "sqlite-default", timeoutSeconds: 600, retainSqlTrace: false);
        var cases = M19OriginalSchedule.Assertions(events);
        if (source == "symlink2" && cases.Count == 0)
            Assert.Ignore("The original symlink2 prerequisite could not create a Windows symlink with this account.");
        if (count >= 0)
        {
            Assert.That(cases, Has.Count.EqualTo(count));
            return;
        }

        // Native lock delays depend on the scheduler. Retain all original
        // iterations and goldens, and require every fixed endpoint. The loop
        // population must be contiguous even when optional log cases occur.
        string[] fixedNames = ["win32lock-1.1", "win32lock-2.0", "win32lock-2.1",
            "win32lock-3.0", "win32lock-3.1", "win32lock-3.2", "win32lock-3.3", "win32lock-3.4"];
        foreach (string name in fixedNames) Assert.That(cases.ContainsKey((name, 1)), Is.True, name);
        foreach (int phase in new[] { 1, 2 })
        {
            int step = phase == 1 ? 25 : 1;
            var pattern = new Regex($"^win32lock-{phase}\\.2-(\\d+)-(ok|error|log1)$", RegexOptions.CultureInvariant);
            var positions = cases.Keys.Select(key => pattern.Match(key.Item1)).Where(match => match.Success).ToArray();
            int[] ends = positions.Where(match => match.Groups[2].Value != "log1")
                .Select(match => int.Parse(match.Groups[1].Value)).Order().ToArray();
            Assert.That(ends.Length, Is.InRange(1, 500));
            Assert.That(ends, Is.EqualTo(Enumerable.Range(1, ends.Length).Select(i => i * step)));
            foreach (var log in positions.Where(match => match.Groups[2].Value == "log1"))
                Assert.That(cases.ContainsKey(($"win32lock-{phase}.2-{log.Groups[1].Value}-ok", 1)), Is.True);
        }
        Assert.That(cases.Keys.All(key => key.Item2 == 1 && (fixedNames.Contains(key.Item1) ||
            Regex.IsMatch(key.Item1, @"^win32lock-[12]\.2-\d+-(ok|error|log1)$", RegexOptions.CultureInvariant))), Is.True);
    }
}
