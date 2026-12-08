extern alias Native;

using System.Text.Json;
using System.Text.RegularExpressions;
using NativeConnection = Native::Microsoft.Data.Sqlite.SqliteConnection;
using PumaDB.Core;
using PumaDB.SqliteParity;
using PumaDB.Storage;
using static PumaDB.SqliteParityTests.M19PlanAssertions;
using static PumaDB.SqliteParityTests.M19CteMaterializationPlanTests;
using static PumaDB.SqliteParityTests.M19UnusedJoinTests;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19JoinFixtureTests
{
    private static string OriginalSql(string id)
    {
        using var ledger = JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root,
            "tests/PumaDB.SqliteParityTests/UpstreamM19/manual-equivalents.json")));
        return ledger.RootElement.GetProperty("files").EnumerateArray().Single(f =>
            f.GetProperty("owner").GetString()!.EndsWith("/M19JoinFixtureTests.cs", StringComparison.Ordinal))
            .GetProperty("cases").EnumerateArray().Single(c => c.GetProperty("id").GetString() == id)
            .GetProperty("sql").GetString()!;
    }

    [TestCase(Durability.Normal, TestName = "M19Equivalent[join-7.1:Normal]")]
    [TestCase(Durability.Full, TestName = "M19Equivalent[join-7.1:Full]")]
    public void LegacyQuotedInputRetainsEveryOriginalRowAndOuterJoinResult(Durability mode)
    {
        WithDatabases(mode, (db, original) =>
        {
            using var native = new NativeConnection("Data Source=" + Path.Combine(Path.GetDirectoryName(original.DataSource)!, "strict.db") + ";Pooling=False");
            native.Open();
            Execute(native, "PRAGMA journal_mode=WAL;PRAGMA synchronous=" + (mode == Durability.Full ? "FULL" : "NORMAL"));
            Assert.That(SQLitePCL.raw.sqlite3_db_config(original.Handle!, SQLitePCL.raw.SQLITE_DBCONFIG_DQS_DML, 1, out _), Is.Zero);
            Assert.That(SQLitePCL.raw.sqlite3_db_config(native.Handle!, SQLitePCL.raw.SQLITE_DBCONFIG_DQS_DML, 0, out _), Is.Zero);
            string sql = OriginalSql("join-7.1");
            int at = sql.IndexOf("SELECT coalesce", StringComparison.Ordinal);
            Assert.That(at, Is.GreaterThan(0));
            string setup = sql[..at], query = sql[at..];
            Assert.That(Regex.Matches(setup, "\"pa[0-9]+\"").Count, Is.EqualTo(11));
            string strict = Regex.Replace(setup, "\"(pa[0-9]+)\"", "'$1'");
            Execute(original, setup); Execute(native, strict); db.Execute(strict);
            var golden = new long[] { 1, 999, 999, 2, 131, 130, 999 }.Select(x => new[] { Cell.From(x) }).ToArray();
            Compare.Rows(golden, Query(original, query), "ordered", "Original join-7.1 golden");
            Compare.Rows(golden, Query(native, query), "ordered");
            using var statement = db.Prepare(query).Statement!;
            for (int repeat = 0; repeat < 2; repeat++)
            {
                Compare.Rows(golden, Read(statement), "ordered");
                Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
            }
            foreach (string check in new[] { "SELECT rowid,x,y FROM t7 ORDER BY rowid", "SELECT a,b FROM t8 ORDER BY a",
                "SELECT changes(),total_changes(),last_insert_rowid()", "PRAGMA integrity_check" })
            {
                var expected = Query(original, check);
                Compare.Rows(expected, Query(native, check), "ordered");
                Compare.Rows(expected, db.Query(check).Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered");
            }
        });
    }

    [TestCase(Durability.Normal, TestName = "M19Equivalent[join-35.1:Normal]")]
    [TestCase(Durability.Full, TestName = "M19Equivalent[join-35.1:Full]")]
    public void NativeRightJoinSubroutineLimitRetainsTheCompleteManagedQueryAndBoundary(Durability mode)
    {
        WithDatabases(mode, (db, native) =>
        {
            string sql = OriginalSql("join-35.1");
            int at = sql.IndexOf("SELECT (SELECT", StringComparison.Ordinal);
            Assert.That(at, Is.GreaterThan(0));
            Execute(native, sql[..at]); db.Execute(sql[..at]);
            string query = sql[at..];
            Assert.That(Regex.Matches(query, "RIGHT JOIN").Count, Is.EqualTo(100));
            int code = SQLitePCL.raw.sqlite3_prepare_v2(native.Handle!, query, out var rejected);
            using (rejected)
            {
                Assert.That(code, Is.EqualTo(1));
                Assert.That(SQLitePCL.raw.sqlite3_errmsg(native.Handle!).utf8_to_string(), Is.EqualTo("too many RIGHT JOINs"));
            }
            // wherecode.c limits native RIGHT-join subroutine nesting to 100.
            // PumaDB has no VDBE subroutine counter; execute the full original
            // and compare the immediately adjacent native-supported boundary.
            const string join = " FROM a AS ia37 RIGHT JOIN a AS ib37 ON 1";
            Assert.That(query.Split(join, StringSplitOptions.None).Length, Is.EqualTo(2));
            string boundary = query.Replace(join, " FROM a AS ia37", StringComparison.Ordinal);
            Cell[][] expected = [[Cell.From(1L)]];
            Compare.Rows(expected, Query(native, boundary), "ordered");
            foreach (string text in new[] { query, boundary })
            {
                var prepared = db.Prepare(text);
                Assert.That(prepared.Code, Is.EqualTo(ResultCode.Ok), db.LastError?.Message);
                using var statement = prepared.Statement!;
                for (int repeat = 0; repeat < 2; repeat++)
                {
                    Compare.Rows(expected, Read(statement), "ordered");
                    Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
                }
            }
            foreach (string check in new[] { "SELECT * FROM a", "SELECT changes(),total_changes(),last_insert_rowid()", "PRAGMA integrity_check" })
                Compare.Rows(Query(native, check), db.Query(check).Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered");
        });
    }
}
