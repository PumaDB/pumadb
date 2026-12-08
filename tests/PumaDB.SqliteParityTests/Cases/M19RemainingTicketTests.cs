using System.Text.Json;
using System.Text.RegularExpressions;
using PumaDB.SqliteParity;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("M19Reconciliation")]
internal sealed class M19RemainingTicketTests
{
    private const string Ticket = "tkt-bdc6bbbb38.test";

    [TestCase("Normal"), TestCase("Full")]
    public void NonFtsFilenameRetainsEveryDefaultFts4Case(string mode)
    {
        string original = File.ReadAllText(Path.Combine(Oracle.Root, "vendor/sqlite/source/test", Ticket));
        string modern = original.Replace("set sqlite_fts3_enable_parentheses 1", "set sqlite_fts3_enable_parentheses 0", StringComparison.Ordinal);
        // These eight assertion templates (sixteen expanded cases) exclusively
        // test optional enhanced AND/OR precedence. Keep both sort directions,
        // both tables and every independent CREATE/INSERT assertion.
        foreach (string block in new[] { "1.3", "1.4", "1.6", "1.7", "2.3", "2.4", "2.6", "2.7" })
        {
            string pattern = @"(?ms)^  do_execsql_test \$tn\." + Regex.Escape(block) + @" \{.*?^  \}\s*\{.*?^  \}\n";
            Assert.That(Regex.Matches(modern, pattern), Has.Count.EqualTo(1));
            modern = Regex.Replace(modern, pattern, match => new string('\n', match.Value.Count(c => c == '\n')));
        }
        var originalCases = M19OriginalSchedule.Assertions(M19TclAdapterTests.Run(original, "native",
            sourceFileName: Ticket, nativeProfile: "sqlite-default", timeoutSeconds: 60));
        var retained = (from order in new[] { 1, 2 }
                        from table in new[] { 1, 2 }
                        from stage in new[] { 1, 2, 5 }
                        select ($"tkt-bdc6bbbb38-{order}.{table}.{stage}", 1)).ToArray();
        Assert.That(originalCases, Has.Count.EqualTo(28));
        foreach (string backend in new[] { "native", "puma" })
        {
            var cases = M19OriginalSchedule.Assertions(M19TclAdapterTests.Run(modern, backend,
                sourceFileName: Ticket, durability: mode, timeoutSeconds: 60));
            Assert.That(cases.Keys, Is.EquivalentTo(retained));
            foreach (var key in retained)
            {
                Assert.That(cases[key].GetProperty("expected").ToString(), Is.EqualTo(originalCases[key].GetProperty("expected").ToString()));
                Assert.That(cases[key].GetProperty("command").ToString(), Is.EqualTo(originalCases[key].GetProperty("command").ToString()));
            }
        }
    }
}
