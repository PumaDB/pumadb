extern alias Native;

using System.Security.Cryptography;
using System.Text;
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
internal sealed class M19InEarlyOutTests
{
    private static readonly Lazy<JsonElement[]> Original = new(() => M19TclAdapterTests.Run(
        File.ReadAllText(Path.Combine(Oracle.Root, "vendor/sqlite/source/test/in6.test")),
        "native", sourceFileName: "in6.test"));

    private static JsonElement Source()
    {
        using var ledger = JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root,
            "tests/PumaDB.SqliteParityTests/UpstreamM19/manual-equivalents.json")));
        return ledger.RootElement.GetProperty("files").EnumerateArray().Single(f =>
            f.GetProperty("owner").GetString()!.EndsWith("/M19InEarlyOutTests.cs", StringComparison.Ordinal)).Clone();
    }

    private static IEnumerable<TestCaseData> Cases()
    {
        var source = Source();
        foreach (var item in source.GetProperty("cases").EnumerateArray())
        foreach (var parameter in item.GetProperty("parameters").EnumerateArray())
            yield return new TestCaseData(source, item.Clone(), Enum.Parse<Durability>(parameter.GetProperty("durability").GetString()!))
                .SetName(parameter.GetProperty("managedTest").GetString()!);
    }

    [Test]
    public void CompleteOriginalPopulationAndSqlTimelineRemainOwned()
    {
        var source = Source();
        var originals = Original.Value.Where(e => e.GetProperty("kind").GetString() == "assertion-end").ToArray();
        var cases = source.GetProperty("cases").EnumerateArray().ToArray();
        Assert.That(originals, Has.Length.EqualTo(10));
        Assert.That(cases, Has.Length.EqualTo(originals.Length));
        for (int i = 0; i < cases.Length; i++) CheckOriginal(cases[i], originals[i]);
        var sql = Original.Value.Where(e => e.GetProperty("kind").GetString() == "sql-start").ToArray();
        Assert.That(sql, Has.Length.EqualTo(12));
        Assert.That(source.GetProperty("sqlCalls").GetArrayLength(), Is.EqualTo(sql.Length));
        for (int i = 0; i < sql.Length; i++)
        {
            using var detail = JsonDocument.Parse(sql[i].GetProperty("detail").GetString()!);
            Assert.That(source.GetProperty("sqlCalls")[i].GetString(), Is.EqualTo(detail.RootElement.GetProperty("sql").GetString()));
        }
    }

    [TestCaseSource(nameof(Cases))]
    public void OriginalInEarlyOutRetainsAllRowsNullExtensionsAffinityAndNativeCounters(JsonElement source, JsonElement item, Durability mode)
    {
        string id = item.GetProperty("id").GetString()!;
        CheckOriginal(item, Original.Value.Single(e => e.GetProperty("kind").GetString() == "assertion-end" && e.GetProperty("id").GetString() == id));
        WithDatabases(mode, (db, native) =>
        {
            // reset_db owns new schemas at calls 1, 7 and 10. The original
            // native counter assertions run in the complete Tcl source above.
            for (int i = item.GetProperty("startCall").GetInt32() - 1; i < item.GetProperty("endCall").GetInt32(); i++)
            {
                string sql = source.GetProperty("sqlCalls")[i].GetString()!;
                if (mode == Durability.Full) sql = sql.Replace("synchronous=NORMAL", "synchronous=FULL", StringComparison.Ordinal);
                if (i == 3)
                {
                    var program = Query(native, sql);
                    Assert.That(program.Select(r => r[1].ToValue()), Does.Not.Contain("IfNoHope"));
                    Assert.That(program.Select(r => r[1].ToValue()), Does.Not.Contain("SeekHit"));
                    Assert.That(M19DeleteLegacyTests.All(db, sql), Is.Not.Empty, "Execute the managed program explanation too");
                    string select = sql.Replace("EXPLAIN", "", StringComparison.Ordinal);
                    Compare.Rows(Query(native, select), M19DeleteLegacyTests.All(db, select), "ordered");
                }
                else
                {
                    var expected = ReceiptRows(source.GetProperty("nativeRows")[i]);
                    Compare.Rows(expected, M19DeleteLegacyTests.All(native, sql), "ordered", "Original native call " + (i + 1));
                    Compare.Rows(expected, M19DeleteLegacyTests.All(db, sql), "ordered", "Managed call " + (i + 1));
                }
                var counters = source.GetProperty("nativeCounters")[i];
                Assert.That(new[] { db.Changes, db.TotalChanges, db.LastInsertRowId }, Is.EqualTo(counters.EnumerateArray().Select(v => v.GetInt64())));
            }
            Compare.Rows(Query(native, "PRAGMA integrity_check"), M19DeleteLegacyTests.All(db, "PRAGMA integrity_check"), "ordered");
        });
    }

    [Test]
    public void MissingEarlierKeysStopTheCartesianInProbeLoop(
        [Values(Durability.Normal, Durability.Full)] Durability mode,
        [Values(false, true)] bool descending)
    {
        WithDatabases(mode, (db, native) =>
        {
            int managedComparisons = 0, nativeComparisons = 0;
            using var registration = db.RegisterCollation("observed", (a, b) => { managedComparisons++; return a.SequenceCompareTo(b); });
            native.CreateCollation("observed", (a, b) => { nativeComparisons++; return string.CompareOrdinal(a, b); });
            // Keep the original 100 rows and exact integer divisions, using
            // text keys solely to observe actual B-tree comparison work.
            Both("CREATE TABLE t1(a TEXT COLLATE observed,b TEXT COLLATE observed,c TEXT COLLATE observed,d);" +
                "WITH RECURSIVE n(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<100) " +
                "INSERT INTO t1 SELECT '100',printf('%03d',200+x/2),printf('%03d',300+x/5),x FROM n;" +
                "CREATE INDEX t1abc ON t1(a " + (descending ? "DESC" : "ASC") + ",b,c);" +
                "ANALYZE;UPDATE sqlite_stat1 SET stat='1000000 500000 500 50';ANALYZE sqlite_schema");
            const string sql = "SELECT d FROM t1 INDEXED BY t1abc WHERE a=?1 AND b IN('200','205','201','204') AND c IN('304','302','309','308')";
            using var statement = db.Prepare(sql).Statement!;
            foreach (string? key in new string?[] { "099", "100", null, "101", "099" })
            {
                if (key is null) statement.BindNull(1); else statement.BindText(1, key);
                managedComparisons = nativeComparisons = 0;
                Compare.Rows(Query(native, sql, new Dictionary<string, object> { ["?1"] = key is null ? DBNull.Value : key }), Read(statement), "multiset");
                if (key is "099" or "101")
                    Assert.That(managedComparisons, Is.LessThan(nativeComparisons * 2 + 30),
                        "An absent earlier key must prevent repeated probes of all 16 suffix combinations");
                Assert.That(statement.GetStatus(StatementStatus.FullScanSteps, true), Is.Zero);
                Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
            }
            Both("SAVEPOINT s;INSERT INTO t1 VALUES('099','200','304',999)");
            Check(); Both("ROLLBACK TO s;RELEASE s"); Check();
            // An IN on the left-most key has no fixed preceding prefix. It
            // must still reach the later matching key after earlier misses.
            const string leading = "SELECT d FROM t1 INDEXED BY t1abc WHERE a IN('098','099','100','101') AND b='200' AND c='300'";
            Compare.Rows(Query(native, leading), M19DeleteLegacyTests.All(db, leading), "ordered");
            void Check()
            {
                statement.BindText(1, "099");
                Compare.Rows(Query(native, sql, new Dictionary<string, object> { ["?1"] = "099" }), Read(statement), "ordered");
                statement.Reset();
            }
            void Both(string text) { Execute(native, text); db.Execute(text); }
        });
    }

    [Test]
    public void AFailedSuffixSeekDoesNotProveThatAnEarlierPrefixIsAbsent(
        [Values(Durability.Normal, Durability.Full)] Durability mode,
        [Values(false, true)] bool descending)
    {
        WithDatabases(mode, (db, native) =>
        {
            string setup = "CREATE TABLE t(a,b,c,d);INSERT INTO t VALUES(1,1,1,'first'),(1,3,1,'third'),(2,1,1,'other');" +
                "CREATE INDEX abc ON t(a,b " + (descending ? "DESC" : "ASC") + ",c)";
            Execute(native, setup); db.Execute(setup);
            // The first full-key seek lands beyond the existing b prefix.
            // Its lower c=1 entry must still be found by a later IN value.
            const string sql = "SELECT d FROM t INDEXED BY abc WHERE a=?1 AND b IN(1,2,3) AND c IN(9,1,9,NULL)";
            using var statement = db.Prepare(sql).Statement!;
            foreach (int key in new[] { 1, 2, 0, 1 })
            {
                statement.Bind(1, key);
                Compare.Rows(Query(native, sql, new Dictionary<string, object> { ["?1"] = key }), Read(statement), "multiset");
                Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
            }
        });
    }

    private static void CheckOriginal(JsonElement item, JsonElement original)
    {
        Assert.That(original.GetProperty("status").GetString(), Is.EqualTo("passed"));
        using var detail = JsonDocument.Parse(original.GetProperty("detail").GetString()!);
        Assert.That(Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(detail.RootElement.GetProperty("command").GetString()!))),
            Is.EqualTo(item.GetProperty("commandSha256").GetString()));
        Assert.That(detail.RootElement.GetProperty("expected").GetString(), Is.EqualTo(item.GetProperty("originalExpected").GetString()));
    }

    private static Cell[][] ReceiptRows(JsonElement rows) =>
        JsonSerializer.Deserialize<Cell[][]>(rows.GetRawText())!.Select(row => row.Select(cell =>
            cell.Type == "text-utf8" ? Cell.From(new UTF8Encoding(false, true).GetString(Convert.FromHexString(cell.Value))) : cell).ToArray()).ToArray();
}
