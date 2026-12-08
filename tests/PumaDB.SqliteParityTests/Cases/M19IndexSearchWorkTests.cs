using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.SqliteParity;
using PumaDB.Storage;
using static PumaDB.SqliteParityTests.M19PlanAssertions;
using static PumaDB.SqliteParityTests.M19CteMaterializationPlanTests;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19IndexSearchWorkTests
{
    private static readonly Lazy<JsonElement[]> Original = new(() => M19TclAdapterTests.Run(
        File.ReadAllText(Path.Combine(Oracle.Root, "vendor/sqlite/source/test/index.test")), "native", sourceFileName: "index.test"));

    [TestCase(Durability.Normal, TestName = "M19Equivalent[index-11.1:Normal]")]
    [TestCase(Durability.Full, TestName = "M19Equivalent[index-11.1:Full]")]
    public void OriginalAutomaticIndexSearchKeepsBoundedWorkResetAndRollback(Durability mode)
    {
        var assertions = Original.Value.Where(e => e.GetProperty("kind").GetString() == "assertion-end").ToArray();
        Assert.That(assertions, Has.Length.EqualTo(120));
        Assert.That(assertions.All(e => e.GetProperty("status").GetString() == "passed"), Is.True);
        using var detail = JsonDocument.Parse(assertions.Single(e => e.GetProperty("id").GetString() == "index-11.1").GetProperty("detail").GetString()!);
        using var ledger = JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root,
            "tests/PumaDB.SqliteParityTests/UpstreamM19/manual-equivalents.json")));
        var item = ledger.RootElement.GetProperty("files").EnumerateArray().Single(f =>
            f.GetProperty("owner").GetString()!.EndsWith("/M19IndexSearchWorkTests.cs", StringComparison.Ordinal)).GetProperty("cases")[0];
        Assert.That(detail.RootElement.GetProperty("expected").GetString(), Is.EqualTo(item.GetProperty("originalExpected").GetString()));
        Assert.That(Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(detail.RootElement.GetProperty("command").GetString()!))),
            Is.EqualTo(item.GetProperty("commandSha256").GetString()));

        M19UnusedJoinTests.WithDatabases(mode, (db, native) =>
        {
            Both("CREATE TABLE t3(a text,b int,c float,PRIMARY KEY(b))");
            for (int i = 1; i <= 50; i++) Both($"INSERT INTO t3 VALUES('x{i}x',{i},0.{i})");
            using var statement = db.Prepare("SELECT c FROM t3 WHERE b==10").Statement!;
            Check(); Check();
            Both("SAVEPOINT s;WITH RECURSIVE n(x) AS(VALUES(51) UNION ALL SELECT x+1 FROM n WHERE x<5050) " +
                "INSERT INTO t3 SELECT 'extra',x,x/10000.0 FROM n");
            Check();
            using (var scan = db.Prepare("SELECT c FROM t3 NOT INDEXED WHERE b==10").Statement!)
            {
                Compare.Rows(Query(native, "SELECT c FROM t3 NOT INDEXED WHERE b==10"), Read(scan), "ordered");
                Assert.That(scan.GetStatus(StatementStatus.FullScanSteps), Is.EqualTo(5050));
            }
            Both("UPDATE t3 SET b=99999 WHERE b=10"); Check();
            Both("ROLLBACK TO s;RELEASE s"); Check();
            Compare.Rows(Query(native, "SELECT changes(),total_changes(),last_insert_rowid()"),
                M19DeleteLegacyTests.All(db, "SELECT changes(),total_changes(),last_insert_rowid()"), "ordered");
            Compare.Rows(Query(native, "PRAGMA integrity_check"), M19DeleteLegacyTests.All(db, "PRAGMA integrity_check"), "ordered");

            void Check()
            {
                long work = 0; db.SetProgressHandler(1, () => { work++; return false; });
                try { Compare.Rows(Query(native, "SELECT c FROM t3 WHERE b==10"), Read(statement), "ordered"); }
                finally { db.SetProgressHandler(0, null); }
                Assert.That(work, Is.LessThan(30), "The index lookup must remain bounded after the 5,000-row addition");
                Assert.That(statement.GetStatus(StatementStatus.FullScanSteps, true), Is.Zero);
                Assert.That(statement.GetStatus(StatementStatus.Sorts, true), Is.Zero);
                Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
            }
            void Both(string sql) { Execute(native, sql); db.Execute(sql); }
        });
    }
}
