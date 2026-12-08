extern alias Native;

using System.Text.Json;
using NativeConnection = Native::Microsoft.Data.Sqlite.SqliteConnection;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.SqliteParity;
using PumaDB.Storage;
using static PumaDB.SqliteParityTests.M19PlanAssertions;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19UnorderedPlanTests
{
    private static IEnumerable<TestCaseData> Cases()
    {
        using var ledger = JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root,
            "tests/PumaDB.SqliteParityTests/UpstreamM19/manual-equivalents.json")));
        var source = ledger.RootElement.GetProperty("files").EnumerateArray()
            .Single(f => f.GetProperty("path").GetString() == "test/unordered.test");
        foreach (var item in source.GetProperty("cases").EnumerateArray())
        foreach (var parameter in item.GetProperty("parameters").EnumerateArray())
            yield return new TestCaseData(item.GetProperty("unordered").GetBoolean(),
                Enum.Parse<Durability>(parameter.GetProperty("durability").GetString()!))
                .SetName(parameter.GetProperty("managedTest").GetString()!);
    }

    [TestCaseSource(nameof(Cases))]
    public void MaximumUsesAnEndpointOnlyWhenStatisticsPermitOrdering(bool unordered, Durability durability)
    {
        string folder = Path.Combine(Path.GetTempPath(), "pumadb-m19-unordered-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            string managedPath = Path.Combine(folder, "managed.db");
            using var native = new NativeConnection("Data Source=" + Path.Combine(folder, "native.db") + ";Pooling=False");
            native.Open();
            Execute(native, "PRAGMA journal_mode=WAL;PRAGMA synchronous=" +
                (durability == Durability.Full ? "FULL" : "NORMAL"));
            string original = File.ReadAllText(Path.Combine(Oracle.Root, "vendor/sqlite/source/test/unordered.test"));
            int start = original.IndexOf("  CREATE TABLE t1", StringComparison.Ordinal);
            string setup = original[start..original.IndexOf("} {}", start, StringComparison.Ordinal)];
            using (var initial = Database.Open(managedPath, new() { Storage = new() { Durability = durability } }))
            {
                initial.Execute(setup);
                Execute(native, setup);
                // The source catches absent historical statistics tables before reopening.
                foreach (string sql in new[] { "DELETE FROM sqlite_stat2", "DELETE FROM sqlite_stat3" })
                {
                    Assert.Throws<EngineException>(() => initial.Execute(sql));
                    Assert.Throws<Native::Microsoft.Data.Sqlite.SqliteException>(() => Execute(native, sql));
                }
                if (unordered)
                {
                    const string annotation = "UPDATE sqlite_stat1 SET stat = stat || ' unordered'";
                    initial.Execute(annotation);
                    Execute(native, annotation);
                }
            }
            native.Close();
            native.Open();
            Execute(native, "PRAGMA synchronous=" + (durability == Durability.Full ? "FULL" : "NORMAL"));
            using var db = Database.Open(managedPath, new() { Storage = new() { Durability = durability } });
            const string query = "SELECT max(a) FROM t1";
            using var statement = db.Prepare(query).Statement!;
            Check(128, 128);
            statement.Reset();
            Both("SAVEPOINT s;INSERT INTO t1 VALUES(512,'new'),(512,'duplicate'),(NULL,'null')");
            Check(512, 131);
            statement.Reset();
            Both("ROLLBACK TO s;RELEASE s");
            Check(128, 128);
            Assert.That(db.Query("PRAGMA integrity_check")[0][0].GetText(), Is.EqualTo("ok"));
            Assert.That(Query(native, "PRAGMA integrity_check")[0][0].ToValue(), Is.EqualTo("ok"));

            void Both(string sql) { db.Execute(sql); Execute(native, sql); }
            void Check(long expected, long population)
            {
                string nativeDetail = unordered ? "SEARCH t1" : "SEARCH t1 USING COVERING INDEX i1";
                Assert.That(Query(native, "EXPLAIN QUERY PLAN " + query).Select(r => r[3].ToValue()),
                    Is.EqualTo(new[] { nativeDetail }), "Original native plan invariant");
                string[] managedPlan = unordered ? ["SCAN t1"] : ["SCAN t1 USING COVERING INDEX i1", "ORDERED EXTREMUM"];
                Assert.That(statement.GetQueryPlan().Select(p => p.Detail), Is.EqualTo(managedPlan));
                Assert.That(statement.Step(), Is.EqualTo(ResultCode.Row));
                Assert.That(statement.GetInt64(0), Is.EqualTo(expected));
                Assert.That(statement.Step(), Is.EqualTo(ResultCode.Done));
                Assert.That(Query(native, query)[0][0].ToValue(), Is.EqualTo(expected));
                // PumaDB counts published candidates, including the single endpoint;
                // SQLite's counter counts cursor advances after positioning.
                Assert.That(statement.GetStatus(StatementStatus.FullScanSteps, reset: true), Is.EqualTo(unordered ? population : 1));
                Assert.That(statement.GetStatus(StatementStatus.Sorts, reset: true), Is.Zero);
            }
        }
        finally { Directory.Delete(folder, recursive: true); }
    }
}
