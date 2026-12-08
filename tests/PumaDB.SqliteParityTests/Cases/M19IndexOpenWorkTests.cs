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
internal sealed class M19IndexOpenWorkTests
{
    private static IEnumerable<TestCaseData> Cases()
    {
        using var ledger = JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root,
            "tests/PumaDB.SqliteParityTests/UpstreamM19/manual-equivalents.json")));
        var file = ledger.RootElement.GetProperty("files").EnumerateArray().Single(f =>
            f.GetProperty("owner").GetString()!.EndsWith("/M19IndexOpenWorkTests.cs", StringComparison.Ordinal));
        foreach (var assertion in file.GetProperty("cases").EnumerateArray())
        foreach (var parameter in assertion.GetProperty("parameters").EnumerateArray())
            yield return new TestCaseData(file.GetProperty("setupSql").GetString()!,
                assertion.GetProperty("updateSql").GetString()!, assertion.GetProperty("originalGolden").GetString()!,
                Enum.Parse<Durability>(parameter.GetProperty("durability").GetString()!))
                .SetName(parameter.GetProperty("managedTest").GetString()!);
    }

    [TestCaseSource(nameof(Cases))]
    public void UpdateTouchesOnlyTheTableAndDependentIndexes(string setup, string update, string golden, Durability mode)
    {
        WithDatabases(mode, (db, native) =>
        {
            Both(setup);
            string[] expected = golden.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var nativeRoots = Query(native, "SELECT rootpage,name FROM sqlite_schema WHERE rootpage>0")
                .ToDictionary(r => (long)r[0].ToValue()!, r => (string)r[1].ToValue()!);
            string[] opened = Query(native, "EXPLAIN " + update)
                .Where(r => ((string)r[1].ToValue()!).StartsWith("Open", StringComparison.Ordinal))
                .Select(r => (long)r[3].ToValue()!).Where(nativeRoots.ContainsKey)
                .Select(p => nativeRoots[p]).Order(StringComparer.Ordinal).ToArray();
            Assert.That(opened, Is.EqualTo(expected), "Original native explain-module Open* root-page golden");

            var managedRoots = db.Query("SELECT rootpage,name FROM sqlite_schema WHERE rootpage>0")
                .ToDictionary(r => (uint)r[0].Integer, r => r[1].GetText());
            string path = db.Query("PRAGMA database_list").Single(r => r[1].GetText() == "main")[2].GetText();
            Assert.That(db.Checkpoint(CheckpointMode.Truncate).Code, Is.EqualTo(ResultCode.Ok));
            Both(update);
            // The managed engine has no native OpenWrite opcode. Observe its
            // persisted writes independently, rather than synthesizing VDBE text.
            string[] published = M19ExpressionIndexTests.PublishedPages(path + "-wal")
                .Where(managedRoots.ContainsKey).Select(p => managedRoots[p]).Order(StringComparer.Ordinal).ToArray();
            Assert.That(published, Is.EqualTo(expected), "Actual table and index WAL page publication");
            Check();
            Both("SAVEPOINT s");
            Both(update);
            Check();
            Both("ROLLBACK TO s;RELEASE s");
            Check();

            void Both(string sql) { Execute(native, sql); db.Execute(sql); }
            void Check()
            {
                foreach (string sql in new[] { "SELECT rowid,* FROM t2 ORDER BY rowid", "SELECT changes(),total_changes(),last_insert_rowid()", "PRAGMA integrity_check" })
                    Compare.Rows(Query(native, sql), db.Query(sql).Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered");
            }
        });
    }
}
