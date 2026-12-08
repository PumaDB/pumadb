extern alias Native;

using System.Text.Json;
using NativeConnection = Native::Microsoft.Data.Sqlite.SqliteConnection;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.SqliteParity;
using PumaDB.Storage;
using SQLitePCL;
using static PumaDB.SqliteParityTests.M19PlanAssertions;
using static PumaDB.SqliteParityTests.M19CteMaterializationPlanTests;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19WhereFTests
{
    private static IEnumerable<TestCaseData> Cases(string prefix)
    {
        using var ledger = JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root,
            "tests/PumaDB.SqliteParityTests/UpstreamM19/manual-equivalents.json")));
        var file = ledger.RootElement.GetProperty("files").EnumerateArray()
            .Single(f => f.GetProperty("owner").GetString()!.EndsWith("/M19WhereFTests.cs"));
        foreach (var item in file.GetProperty("cases").EnumerateArray())
        {
            if (!item.GetProperty("id").GetString()!.StartsWith(prefix, StringComparison.Ordinal)) continue;
            foreach (var parameter in item.GetProperty("parameters").EnumerateArray())
                yield return new TestCaseData(item.Clone(), Enum.Parse<Durability>(parameter.GetProperty("durability").GetString()!))
                    .SetName(parameter.GetProperty("managedTest").GetString()!);
        }
    }

    private static IEnumerable<TestCaseData> WorkCases() => Cases("whereF-5.");
    private static IEnumerable<TestCaseData> JsonCases() => Cases("whereF-6.");
    private static IEnumerable<TestCaseData> GlobCases() => Cases("whereF-7.");

    [TestCaseSource(nameof(WorkCases))]
    public void CorrelatedOrGuardBoundsActualJoinWork(JsonElement item, Durability durability)
    {
        WithDatabases(durability, (db, native, _) =>
        {
            string setup = item.GetProperty("setupSql").GetString()!;
            Execute(native, setup); db.Execute(setup);
            string sql = item.GetProperty("sql").GetString()!;
            bool large = item.GetProperty("id").GetString() == "whereF-5.4";
            using var statement = db.Prepare(sql).Statement!;
            for (int repeat = 0; repeat < 2; repeat++)
            {
                Assert.That(raw.sqlite3_prepare_v2(native.Handle!, sql, out var original), Is.EqualTo(raw.SQLITE_OK));
                using (original)
                {
                    Assert.That(raw.sqlite3_step(original), Is.EqualTo(raw.SQLITE_ROW));
                    Assert.That(raw.sqlite3_column_int64(original, 0), Is.EqualTo(large ? 4000L : 4L));
                    Assert.That(raw.sqlite3_step(original), Is.EqualTo(raw.SQLITE_DONE));
                    int steps = raw.sqlite3_stmt_status(original, raw.SQLITE_STMTSTATUS_VM_STEP, 0);
                    Assert.That(steps, large ? Is.GreaterThan(1000) : Is.LessThan(200), "Original SQLite work bound");
                }
                int progress = 0;
                db.SetProgressHandler(1, () => { progress++; return false; });
                Cell[][] rows;
                try { rows = Read(statement); }
                finally { db.SetProgressHandler(0, null); }
                Compare.Rows(Query(native, sql), rows, "ordered");
                Assert.That(progress, large ? Is.GreaterThan(1000) : Is.LessThan(200), "Actual managed join work, not fused VM-driver units");
                Assert.That(statement.GetStatus(StatementStatus.Sorts, reset: true), Is.Zero);
                TestContext.Out.WriteLine($"{item.GetProperty("id").GetString()}: progress={progress}, scans={statement.GetStatus(StatementStatus.FullScanSteps, reset: true)}");
                statement.Reset();
            }
        });
    }

    [TestCaseSource(nameof(JsonCases))]
    public void CorrelatedJsonPathRetainsRowsWithStrictLiteralSpelling(JsonElement item, Durability durability)
    {
        WithDatabases(durability, (db, original, folder) =>
        {
            using var strict = OpenNative(Path.Combine(folder, "strict.db"), durability);
            foreach (int option in new[] { 1013, 1014 })
            {
                Assert.That(raw.sqlite3_db_config(original.Handle!, option, 1, out _), Is.Zero);
                Assert.That(raw.sqlite3_db_config(strict.Handle!, option, 0, out _), Is.Zero);
            }
            // Execute every original setup/mutation; only the reviewed JSON
            // path changes from legacy double quotes to a SQL string literal.
            string originalSql = item.GetProperty("setupSql").GetString()! + item.GetProperty("sql").GetString()!;
            string retainedSql = originalSql.Replace("\"$.foo\"", "'$.foo'", StringComparison.Ordinal);
            Execute(original, originalSql); Execute(strict, retainedSql); db.Execute(retainedSql);
            const string tail = "SELECT * FROM t WHERE EXISTS(SELECT 1 FROM json_each(t.json,'$.foo') j WHERE j.value='meep')";
            var expected = Query(original, tail.Replace("'$.foo'", "\"$.foo\"", StringComparison.Ordinal));
            bool populated = item.GetProperty("id").GetString() == "whereF-6.4";
            Assert.That(expected, Has.Length.EqualTo(populated ? 1 : 0));
            if (populated) Assert.That(expected[0][0].ToValue(), Is.EqualTo("{\"foo\":\"meep\",\"other\":12345}"));
            using var statement = db.Prepare(tail).Statement!;
            for (int repeat = 0; repeat < 2; repeat++)
            {
                Compare.Rows(expected, Query(strict, tail), "ordered");
                Compare.Rows(expected, Read(statement), "ordered");
                Assert.That(statement.GetStatus(StatementStatus.Sorts, reset: true), Is.Zero);
                statement.Reset();
            }
            foreach (string sql in new[] { "SELECT rowid,json FROM t ORDER BY rowid", "SELECT changes(),total_changes(),last_insert_rowid()", "PRAGMA integrity_check" })
            {
                Compare.Rows(Query(original, sql), Query(strict, sql), "ordered");
                Compare.Rows(Query(original, sql), db.Query(sql).Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered");
            }
        });
    }

    [TestCaseSource(nameof(GlobCases))]
    public void GlobDerivedRangesNeverLeakIntoOtherOrArms(JsonElement item, Durability durability)
    {
        WithDatabases(durability, (db, native, _) =>
        {
            string original = item.GetProperty("sql").GetString()!;
            int explain = original.IndexOf("EXPLAIN SELECT", StringComparison.Ordinal);
            string setup = original[..explain];
            string sql = original[(explain + "EXPLAIN ".Length)..];
            Execute(native, setup); db.Execute(setup);
            Assert.That(Query(native, "EXPLAIN " + sql).Any(r => r[1].ToValue() is "Lt" or "Ge"), Is.False,
                "Original negative opcode invariant: GLOB's virtual range terms must not enter the OR subprogram");
            using var statement = db.Prepare(sql).Statement!;
            Check();
            foreach (string value in new[] { "'zzz'", "'a00z'", "NULL", "'xyz'", "'abcxyz'" })
            {
                string update = "UPDATE t1 SET b=" + value;
                Execute(native, update); db.Execute(update);
                Check();
            }
            void Check()
            {
                var expected = Query(native, sql);
                int progress = 0; db.SetProgressHandler(1, () => { progress++; return false; });
                Cell[][] actual;
                try { actual = Read(statement); }
                finally { db.SetProgressHandler(0, null); }
                Compare.Rows(expected, actual, "ordered");
                Assert.That(progress, Is.LessThan(200), "At most the original three candidate rows per outer input");
                Assert.That(statement.GetStatus(StatementStatus.Sorts, reset: true), Is.Zero);
                statement.Reset();
            }
        });
    }

    private static NativeConnection OpenNative(string path, Durability durability)
    {
        var native = new NativeConnection("Data Source=" + path + ";Pooling=False"); native.Open();
        Execute(native, "PRAGMA journal_mode=WAL;PRAGMA synchronous=" + (durability == Durability.Full ? "FULL" : "NORMAL"));
        return native;
    }

    [TestCase(Durability.Normal, false)]
    [TestCase(Durability.Full, false)]
    [TestCase(Durability.Normal, true)]
    [TestCase(Durability.Full, true)]
    public void OrGuardsRetainBindingsNullExtensionAndOverlappingKeys(Durability durability, bool withoutRowid)
    {
        WithDatabases(durability, (db, native, _) =>
        {
            string setup = "CREATE TABLE l(id INTEGER PRIMARY KEY,v);INSERT INTO l VALUES(1,-1),(2,1),(3,NULL);" +
                "CREATE TABLE r(id INTEGER PRIMARY KEY,v)" + (withoutRowid ? " WITHOUT ROWID" : "") +
                ";CREATE INDEX rv ON r(v);WITH RECURSIVE n(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<64) INSERT INTO r SELECT x,1 FROM n";
            Execute(native, setup); db.Execute(setup);
            var queries = new List<string>();
            foreach (string join in new[] { "CROSS JOIN", "LEFT JOIN" })
            foreach (string predicate in new[]
            {
                "r.id=l.id OR (r.v=l.v AND l.v!=?1)",
                // Constant keys still need the current outer row for guards.
                "r.id=1 OR (r.v=1 AND l.v!=?1)",
                // Inner values must still be checked for each candidate.
                "r.id=l.id OR (r.v=1 AND r.v!=?1)"
            })
                queries.Add($"SELECT l.id,r.id,r.v FROM l {join} r ON ({predicate}) ORDER BY l.id,r.id");
            // This unqualified v belongs to the inner scope even though the
            // already available outer row has an identically named column.
            queries.Add("SELECT l.id,(SELECT count(*) FROM r WHERE r.id=l.id OR (v=1 AND v!=?1)) FROM l ORDER BY l.id");
            foreach (string sql in queries)
            {
                using var statement = db.Prepare(sql).Statement!;
                foreach (long? value in new long?[] { -1, 1, null, 9, -1 })
                {
                    if (value is long number) statement.Bind(1, number); else statement.BindNull(1);
                    using var command = native.CreateCommand(); command.CommandText = sql;
                    command.Parameters.AddWithValue("?1", value is null ? DBNull.Value : value.Value);
                    using var reader = command.ExecuteReader();
                    var expected = new List<Cell[]>();
                    while (reader.Read()) expected.Add(Enumerable.Range(0, reader.FieldCount).Select(i => Cell.From(reader.GetValue(i))).ToArray());
                    Compare.Rows(expected.ToArray(), Read(statement), "ordered", sql);
                    statement.Reset();
                }
            }
        });
    }

    private static void WithDatabases(Durability durability, Action<Database, NativeConnection, string> action)
    {
        string folder = Path.Combine(Path.GetTempPath(), "pumadb-m19-wheref-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            using var db = Database.Open(Path.Combine(folder, "managed.db"), new() { Storage = new() { Durability = durability } });
            using var native = OpenNative(Path.Combine(folder, "native.db"), durability);
            action(db, native, folder);
        }
        finally { Directory.Delete(folder, true); }
    }
}
