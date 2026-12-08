using PumaDB.SqliteParity;
using static PumaDB.SqliteParityTests.M19TclAdapterTests;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19DanglingIndexTests
{
    [TestCase("NORMAL"), TestCase("FULL")]
    public void OriginalDanglingIndexTargetsRetainReadAndMutationContracts(string mode)
    {
        string original = File.ReadAllText(Path.Combine(Oracle.Root, "vendor/sqlite/source/test/where.test"));
        int first = original.IndexOf("do_execsql_test where-25.0", StringComparison.Ordinal);
        int last = original.IndexOf("# 2019-08-21 Ticket", first, StringComparison.Ordinal);
        string body = "db eval {PRAGMA synchronous=" + mode + "}\n" + original[first..last]
            .Replace("sqlite3 db test.db\n", "sqlite3 db test.db\ndb eval {PRAGMA synchronous=" + mode + "}\n", StringComparison.Ordinal)
            .Replace("reset_db\n", "reset_db\ndb eval {PRAGMA synchronous=" + mode + "}\n", StringComparison.Ordinal) + "finish_test\n";
        var native = Run(body, "native", sourceFileName: "where.test");
        Assert.That(native.Count(e => e.GetProperty("kind").GetString() == "assertion-end"), Is.EqualTo(6));
        Assert.That(Run(body, "puma", sourceFileName: "where.test").Select(Observation), Is.EqualTo(native.Select(Observation)));
    }
}
