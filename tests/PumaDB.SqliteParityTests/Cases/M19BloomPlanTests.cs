extern alias Native;

using System.Text.Json;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.SqliteParity;
using PumaDB.Storage;
using static PumaDB.SqliteParityTests.M19PlanAssertions;
using static PumaDB.SqliteParityTests.M19CteMaterializationPlanTests;
using static PumaDB.SqliteParityTests.M19UnusedJoinTests;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19BloomPlanTests
{
    private static IEnumerable<TestCaseData> Cases()
    {
        using var ledger = JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root,
            "tests/PumaDB.SqliteParityTests/UpstreamM19/manual-equivalents.json")));
        var source = ledger.RootElement.GetProperty("files").EnumerateArray().Single(f =>
            f.GetProperty("owner").GetString()!.EndsWith("/M19BloomPlanTests.cs", StringComparison.Ordinal));
        foreach (var item in source.GetProperty("cases").EnumerateArray())
        foreach (var parameter in item.GetProperty("parameters").EnumerateArray())
            yield return new TestCaseData(item.Clone(), Enum.Parse<Durability>(parameter.GetProperty("durability").GetString()!))
                .SetName(parameter.GetProperty("managedTest").GetString()!);
    }

    [TestCaseSource(nameof(Cases))]
    public void OriginalBloomGraphsRetainCollationAndBoundedJoinWork(JsonElement item, Durability mode)
    {
        WithDatabases(mode, (db, native) =>
        {
            string id = item.GetProperty("id").GetString()!, sql = item.GetProperty("sql").GetString()!;
            Both(item.GetProperty("setupSql").GetString()!);
            Assert.That(Words(NativeGraph(native, sql)), Is.EqualTo(Words(item.GetProperty("originalPlan").GetString()!)));
            using var statement = db.Prepare(sql).Statement!;
            Check(100_000);
            Both("SAVEPOINT populated");
            if (id == "bloom1-2.1")
            {
                Both("INSERT INTO objs VALUES(1,500,9,32805),(2,500,9,32805),(1,501,9,500),(1,32805,9,501);" +
                    "WITH RECURSIVE n(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<2048) INSERT INTO objs SELECT 0,x,8,x+100000 FROM n");
                Check(150);
                Compare.Rows([[Cell.From(500L)], [Cell.From(501L)], [Cell.From(32805L)]], Query(native, sql), "multiset");
                // Disabling the real index makes each recursive frontier scan
                // the unrelated population; a graph label alone cannot pass.
                Both("DROP INDEX objs_cspo;PRAGMA automatic_index=OFF");
                Assert.That(Check(100_000), Is.GreaterThan(2000));
            }
            else if (id is "bloom1-3.2" or "bloom1-3.4")
            {
                string table = id == "bloom1-3.2" ? "t0" : "t1";
                Both("WITH RECURSIVE n(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<2048) INSERT INTO " + table +
                    " SELECT printf('tail%05d',x) FROM n;INSERT INTO " + table + " VALUES('b '),('B'),(NULL),(NULL)");
                Check(30_000);
                var expected = Query(native, sql);
                Assert.That(expected[0][0].ToValue(), Is.EqualTo(id == "bloom1-3.2" ? 4106L : 2054L));
                Both("DELETE FROM " + table + " WHERE x='b'");
                Check(30_000);
            }
            else
            {
                Assert.That(statement.GetQueryPlan().Any(p => p.Detail.Contains("SEARCH small USING PRIMARY KEY", StringComparison.Ordinal)), Is.True);
                Both("INSERT INTO big(b) VALUES('k0000050'),('k0000050 '),('K0000050'),(NULL)");
                Assert.That(Query(native, sql)[0][0].ToValue(), Is.EqualTo(101L));
                Check(60_000);
                Both("UPDATE small SET v='nope' WHERE k='k0000050'");
                Assert.That(Query(native, sql)[0][0].ToValue(), Is.EqualTo(99L));
                Check(60_000);
            }
            Both("ROLLBACK TO populated;RELEASE populated");
            Check(100_000); Check(100_000);
            Compare.Rows(Query(native, "PRAGMA integrity_check"), M19DeleteLegacyTests.All(db, "PRAGMA integrity_check"), "ordered");

            long Check(long bound)
            {
                Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
                var expected = Query(native, sql);
                long work = 0; db.SetProgressHandler(1, () => { work++; return false; });
                try { Compare.Rows(expected, Read(statement), "multiset"); }
                finally { db.SetProgressHandler(0, null); }
                Assert.That(work, Is.LessThan(bound), "Actual recursive/index/materialization work");
                Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
                return work;
            }
            void Both(string text) { Execute(native, text); db.Execute(text); }
        });
    }
}
