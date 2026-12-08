extern alias Native;

using System.Text.Json;
using PumaDB.Core;
using PumaDB.SqliteParity;
using PumaDB.Storage;
using SQLitePCL;
using static PumaDB.SqliteParityTests.M19PlanAssertions;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19WindowErrorContractTests
{
    [TestCase(Durability.Normal, TestName = "M19Equivalent[window1-71.0:Normal]")]
    [TestCase(Durability.Full, TestName = "M19Equivalent[window1-71.0:Full]")]
    public void InvalidCorrelatedAggregateIsRejectedDuringPreparationWithoutChangingState(Durability mode)
    {
        using var ledger = JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root,
            "tests/PumaDB.SqliteParityTests/UpstreamM19/manual-equivalents.json")));
        var item = ledger.RootElement.GetProperty("files").EnumerateArray().Single(f =>
            f.GetProperty("owner").GetString()!.EndsWith("/M19WindowErrorContractTests.cs", StringComparison.Ordinal))
            .GetProperty("cases")[0];
        string original = item.GetProperty("sql").GetString()!;
        int at = original.IndexOf("SELECT a FROM", StringComparison.Ordinal);
        Assert.That(at, Is.GreaterThan(0));
        string setup = original[..at], sql = original[at..];
        M19UnusedJoinTests.WithDatabases(mode, (db, native) =>
        {
            Both(setup);
            for (int repeat = 0; repeat < 3; repeat++)
            {
                // Native expr.c replaces a failed vector subquery with
                // TK_ERROR, then emits a secondary vector-width diagnostic.
                // The managed resolver retains its aggregate-owner error.
                Assert.That(raw.sqlite3_prepare_v2(native.Handle!, sql, out var ns), Is.EqualTo(raw.SQLITE_ERROR));
                ns?.Dispose();
                Assert.That(raw.sqlite3_extended_errcode(native.Handle!), Is.EqualTo(raw.SQLITE_ERROR));
                Assert.That(raw.sqlite3_errmsg(native.Handle!).utf8_to_string(), Is.EqualTo(item.GetProperty("nativeError").GetString()));
                var result = db.Prepare(sql);
                Assert.That(result.Code, Is.EqualTo(ResultCode.Error));
                Assert.That(result.Statement, Is.Null);
                Assert.That(db.LastError?.Message, Is.EqualTo(item.GetProperty("managedError").GetString()));
                Check("SELECT changes(),total_changes(),last_insert_rowid()");
                Check("SELECT a,sum(a) OVER() FROM t0 ORDER BY a");
                if (repeat == 0) Both("SAVEPOINT s;INSERT INTO t0 VALUES(1),(4)");
                if (repeat == 1) Both("ROLLBACK TO s;RELEASE s");
            }
            Check("PRAGMA integrity_check");
            void Both(string text) { Execute(native, text); db.Execute(text); }
            void Check(string text) => Compare.Rows(Query(native, text), db.Query(text).Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered");
        });
    }
}
