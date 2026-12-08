extern alias Native;

using System.Text.Json;
using NativeConnection = Native::Microsoft.Data.Sqlite.SqliteConnection;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.SqliteParity;
using PumaDB.Storage;
using static PumaDB.SqliteParityTests.M19PlanAssertions;
using static PumaDB.SqliteParityTests.M19CteMaterializationPlanTests;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19TuplePlanTests
{
    private static IEnumerable<TestCaseData> Cases()
    {
        using var ledger = JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root,
            "tests/PumaDB.SqliteParityTests/UpstreamM19/manual-equivalents.json")));
        var source = ledger.RootElement.GetProperty("files").EnumerateArray()
            .Single(f => f.GetProperty("path").GetString() == "test/rowvalue4.test");
        foreach (var item in source.GetProperty("cases").EnumerateArray())
        foreach (var parameter in item.GetProperty("parameters").EnumerateArray())
            yield return new TestCaseData(item.GetProperty("setupSql").GetString()!, item.GetProperty("sql").GetString()!,
                item.GetProperty("originalPlan").GetString()!, Enum.Parse<Durability>(parameter.GetProperty("durability").GetString()!))
                .SetName(parameter.GetProperty("managedTest").GetString()!);
    }

    [TestCaseSource(nameof(Cases))]
    public void TupleAndScalarMembershipKeepBothPredicatesAndBoundedWork(string setup, string sql, string originalPlan, Durability durability)
    {
        string folder = Path.Combine(Path.GetTempPath(), "pumadb-m19-tuples-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            using var db = Database.Open(Path.Combine(folder, "managed.db"), new() { Storage = new() { Durability = durability } });
            using var native = new NativeConnection("Data Source=" + Path.Combine(folder, "native.db") + ";Pooling=False");
            native.Open();
            Execute(native, "PRAGMA journal_mode=WAL;PRAGMA synchronous=" + (durability == Durability.Full ? "FULL" : "NORMAL"));
            void Both(string text) { db.Execute(text); Execute(native, text); }
            Both(setup);
            Assert.That(Words(NativeGraph(native, sql)), Is.EqualTo(Words(originalPlan)), "Original native graph");
            using var statement = db.Prepare(sql).Statement!;
            Check(0);
            statement.Reset();
            Both("INSERT INTO d1 VALUES(2,2),(7,7),(2,2),(NULL,1),(1,NULL);INSERT INTO d2 VALUES(2,2,2)");
            Check(3);
            statement.Reset();
            Both("SAVEPOINT s;DELETE FROM d1;INSERT INTO d1 VALUES(2,3),(7,1),(NULL,2)");
            Check(1);
            statement.Reset();
            Both("ROLLBACK TO s;RELEASE s");
            Check(3);
            Assert.That(db.Query("PRAGMA integrity_check")[0][0].GetText(), Is.EqualTo("ok"));

            void Check(int rows)
            {
                int visits = 0;
                db.SetProgressHandler(1, () => { visits++; return false; });
                var actual = Read(statement);
                db.SetProgressHandler(0, null);
                Compare.Rows(Query(native, sql), actual, "multiset");
                Assert.That(actual, Has.Length.EqualTo(rows));
                Assert.That(statement.GetQueryPlan().Select(p => p.Detail),
                    Does.Contain("SEARCH d2 USING INDEX d2ab (a=? AND b=?)"));
                Assert.That(visits, Is.LessThan(100), "Seek each projected tuple instead of scanning the 1,000-row table");
                Assert.That(statement.GetStatus(StatementStatus.FullScanSteps, reset: true), Is.LessThanOrEqualTo(20),
                    "Only the small RHS populations require scans");
            }
        }
        finally { Directory.Delete(folder, recursive: true); }
    }
}
