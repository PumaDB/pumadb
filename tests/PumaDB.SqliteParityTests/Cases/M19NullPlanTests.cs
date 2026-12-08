extern alias Native;

using System.Text.Json;
using NativeConnection = Native::Microsoft.Data.Sqlite.SqliteConnection;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.SqliteParity;
using PumaDB.Storage;
using PumaDB.Values;
using SQLitePCL;
using static PumaDB.SqliteParityTests.M19PlanAssertions;
using static PumaDB.SqliteParityTests.M19CteMaterializationPlanTests;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19NullPlanTests
{
    private static IEnumerable<TestCaseData> UniqueCases() => Cases("test/notnull.test");
    private static IEnumerable<TestCaseData> FilterCases() => Cases("test/notnull2.test");

    private static IEnumerable<TestCaseData> Cases(string path)
    {
        using var ledger = JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root,
            "tests/PumaDB.SqliteParityTests/UpstreamM19/manual-equivalents.json")));
        var file = ledger.RootElement.GetProperty("files").EnumerateArray().Single(f => f.GetProperty("path").GetString() == path);
        foreach (var item in file.GetProperty("cases").EnumerateArray())
        foreach (var parameter in item.GetProperty("parameters").EnumerateArray())
            yield return new TestCaseData(item.Clone(), file.GetProperty("setupSql").GetString()!,
                Enum.Parse<Durability>(parameter.GetProperty("durability").GetString()!))
                .SetName(parameter.GetProperty("managedTest").GetString()!);
    }

    [TestCaseSource(nameof(UniqueCases))]
    public void NullableUniqueLookupKeepsAllNullsAndBoundsEveryRebind(JsonElement item, string setup, Durability durability)
        => WithDatabases(durability, (db, native) =>
        {
            db.Execute(setup); Execute(native, setup);
            string sql = item.GetProperty("sql").GetString()!;
            bool nullable = item.GetProperty("nativeNext").GetInt32() != 0;
            string table = item.GetProperty("table").GetString()!;
            var explain = ReadNative(native, "EXPLAIN " + sql, null);
            Assert.That(explain.Rows.Any(r => r[1].ToValue() as string == "Next"), Is.EqualTo(nullable), "Original Next opcode assertion");
            using var statement = db.Prepare(sql).Statement!;
            Compare.Rows(ReadNative(native, sql, null).Rows, ReadBound(null), "ordered");
            string fill = $"WITH RECURSIVE n(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<128) INSERT INTO {table} SELECT x FROM n;INSERT INTO {table} VALUES('7')";
            Both("SAVEPOINT s;" + fill);
            if (nullable) Both($"INSERT INTO {table} VALUES(NULL),(NULL),(NULL)");
            else
            {
                Assert.Throws<EngineException>(() => db.Execute($"INSERT INTO {table} VALUES(NULL)"));
                Assert.Throws<Native::Microsoft.Data.Sqlite.SqliteException>(() => Execute(native, $"INSERT INTO {table} VALUES(NULL)"));
            }
            foreach (object? value in new object?[] { null, 7L, "7", 256L, null })
            {
                var expected = ReadNative(native, sql, value).Rows;
                Assert.That(expected.Length, Is.EqualTo(value is null ? nullable ? 3 : 0 : value is 256L ? 0 : 1));
                Compare.Rows(expected, ReadBound(value), "ordered");
            }
            Both("ROLLBACK TO s;RELEASE s");
            Compare.Rows(ReadNative(native, sql, null).Rows, ReadBound(null), "ordered");

            Cell[][] ReadBound(object? value)
            {
                statement.Reset();
                switch (value)
                {
                    case null: statement.BindNull(1); break;
                    case long number: statement.Bind(1, number); break;
                    case string text: statement.BindText(1, text); break;
                    default: throw new InvalidOperationException();
                }
                statement.GetStatus(StatementStatus.FullScanSteps, reset: true);
                int progress = 0; db.SetProgressHandler(1, () => { progress++; return false; });
                Cell[][] rows;
                try { rows = Read(statement); }
                finally { db.SetProgressHandler(0, null); }
                Assert.That(statement.GetStatus(StatementStatus.FullScanSteps), Is.Zero, "Equality lookup must not scan the table");
                Assert.That(progress, Is.LessThanOrEqualTo(40), "One bounded index lookup, including all matching NULL keys");
                return rows;
            }
            void Both(string command) { db.Execute(command); Execute(native, command); }
        });

    [TestCaseSource(nameof(FilterCases))]
    public void NullConstraintProofSkipsImpossibleInputButNullableControlStillVisitsRows(JsonElement item, string setup, Durability durability)
        => WithDatabases(durability, (db, native) =>
        {
            db.Execute(setup); Execute(native, setup);
            string sql = item.GetProperty("sql").GetString()!;
            string bound = item.GetProperty("nativeStepBound").GetString()!;
            var expected = ReadNative(native, sql);
            Assert.That(expected.Rows.Length, Is.EqualTo(item.GetProperty("originalResult").GetString() == "" ? 0 : 1));
            if (expected.Rows.Length != 0) Assert.That(expected.Rows[0].Single().ToValue(), Is.EqualTo(0L), "Original count golden");
            if (bound.StartsWith('+')) Assert.That(expected.VmSteps, Is.GreaterThanOrEqualTo(int.Parse(bound[1..])), "Original native VM-step lower bound");
            else Assert.That(expected.VmSteps, Is.LessThanOrEqualTo(int.Parse(bound)), "Original native VM-step upper bound");
            using var statement = db.Prepare(sql).Statement!;
            Check(original: true);
            Both("SAVEPOINT s;INSERT INTO t1 VALUES(NULL,NULL);INSERT INTO t2 VALUES(NULL,-1)");
            Check(original: false);
            Both("ROLLBACK TO s;RELEASE s");
            Check(original: true);

            void Check(bool original)
            {
                statement.Reset(); statement.GetStatus(StatementStatus.FullScanSteps, reset: true);
                int progress = 0; db.SetProgressHandler(1, () => { progress++; return false; });
                Cell[][] actual;
                try { actual = Read(statement); }
                finally { db.SetProgressHandler(0, null); }
                Compare.Rows(ReadNative(native, sql).Rows, actual, "ordered");
                if (!original) return;
                long scans = statement.GetStatus(StatementStatus.FullScanSteps);
                TestContext.Out.WriteLine($"{item.GetProperty("id").GetString()}: scans={scans}, progress={progress}, nativeVmSteps={expected.VmSteps}");
                Assert.That(scans, Is.InRange(item.GetProperty("minimumScans").GetInt64(), item.GetProperty("maximumScans").GetInt64()));
                Assert.That(progress, Is.LessThanOrEqualTo(item.GetProperty("maximumProgress").GetInt32()), "Bound actual work, not fused driver instruction counts");
            }
            void Both(string command) { db.Execute(command); Execute(native, command); }
        });

    [TestCase(Durability.Normal)]
    [TestCase(Durability.Full)]
    public void NullProofRetainsOuterJoinRowsAndEmptyAggregateProjection(Durability durability)
        => WithDatabases(durability, (db, native) =>
        {
            const string setup = "CREATE TABLE a(id INTEGER PRIMARY KEY,v NOT NULL);CREATE TABLE b(id INTEGER PRIMARY KEY,v NOT NULL);" +
                "INSERT INTO a VALUES(1,10),(2,20);INSERT INTO b VALUES(2,200),(3,300);CREATE TABLE empty(v NOT NULL)";
            db.Execute(setup); Execute(native, setup);
            foreach (string sql in new[]
            {
                "SELECT a.id,b.id FROM a LEFT JOIN b ON a.id=b.id WHERE b.v IS NULL ORDER BY 1,2",
                "SELECT a.id,b.id FROM a LEFT JOIN b ON a.id=b.id WHERE b.v IS NOT NULL ORDER BY 1,2",
                "SELECT a.id,b.id FROM a LEFT JOIN b ON a.id=b.id WHERE b.v=200 OR a.id=1 ORDER BY 1,2",
                "SELECT a.id,b.id FROM a LEFT JOIN b ON a.id=b.id WHERE b.v=200 OR b.id=3 ORDER BY 1,2",
                "SELECT a.id,b.id FROM a LEFT JOIN b ON a.id=b.id WHERE coalesce(b.v,200)=200 ORDER BY 1,2",
                "SELECT a.id,b.id FROM a LEFT JOIN b ON a.id=b.id WHERE NOT(b.v=200 AND a.id=1) ORDER BY 1,2",
                "SELECT a.id,b.id FROM a LEFT JOIN b ON a.id=b.id WHERE b.v NOT IN(SELECT v FROM empty) ORDER BY 1,2",
                "SELECT a.id,b.id FROM a RIGHT JOIN b ON a.id=b.id WHERE a.v IS NULL ORDER BY 1,2",
                "SELECT a.id,b.id FROM a RIGHT JOIN b ON a.id=b.id WHERE a.v>0 ORDER BY 1,2",
                "SELECT a.id,b.id FROM a FULL JOIN b ON a.id=b.id WHERE a.v>0 ORDER BY 1,2",
                "SELECT a.id,b.id FROM a FULL JOIN b ON a.id=b.id WHERE b.v>0 ORDER BY 1,2",
                "SELECT a.id,b.id FROM a FULL JOIN b ON a.id=b.id WHERE a.v>0 AND b.v>0 ORDER BY 1,2",
                "SELECT a.id,b.id FROM a FULL JOIN b ON a.id=b.id WHERE a.v IS NULL OR b.v IS NULL ORDER BY 1,2",
                "SELECT a.id,b.id FROM a LEFT JOIN b ON a.id=b.id AND b.v IS NULL ORDER BY 1,2",
                "SELECT v IS NULL,v IS NOT NULL,count(*) FROM empty",
                "SELECT * FROM(SELECT v,count(*) FROM empty) WHERE v IS NULL",
                "SELECT * FROM(SELECT v,count(*) FROM empty) WHERE v IS NOT NULL",
                "SELECT * FROM(SELECT v FROM a UNION ALL SELECT NULL) WHERE v IS NULL",
                "SELECT * FROM a WHERE CAST(v AS TEXT) IS NULL",
                "SELECT * FROM a WHERE -v IS NULL"
            })
            {
                using var statement = db.Prepare(sql).Statement!;
                Compare.Rows(ReadNative(native, sql).Rows, Read(statement), "ordered", sql);
            }
        });

    [TestCase(Durability.Normal)]
    [TestCase(Durability.Full)]
    public void JoinStrengthReductionHasARealDisabledControl(Durability durability)
        => WithDatabases(durability, (db, native) =>
        {
            const string setup = "CREATE TABLE a(id);CREATE TABLE b(id,v NOT NULL);" +
                "WITH RECURSIVE n(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<64) INSERT INTO a SELECT x FROM n;" +
                "INSERT INTO b SELECT id,id FROM a";
            db.Execute(setup); Execute(native, setup);
            const string sql = "SELECT a.id,b.v FROM a LEFT JOIN b WHERE a.id=b.id AND b.v IS NULL";
            using var optimized = db.Prepare(sql).Statement!;
            Compare.Rows(ReadNative(native, sql).Rows, Read(optimized), "ordered");
            Assert.That(optimized.GetStatus(StatementStatus.FullScanSteps), Is.Zero);
            db.DisableTestOptimizations(Database.TestOptimizations.SimplifyJoin);
            using var disabled = db.Prepare(sql).Statement!;
            Compare.Rows(ReadNative(native, sql).Rows, Read(disabled), "ordered");
            Assert.That(disabled.GetStatus(StatementStatus.FullScanSteps), Is.GreaterThanOrEqualTo(4096));
        });

    [TestCase(Durability.Normal)]
    [TestCase(Durability.Full)]
    public void CorrelatedGateUsesCurrentBindingsAndKeepsAggregateAndVolatileSemantics(Durability durability)
        => WithDatabases(durability, (db, native) =>
        {
            const string setup = "CREATE TABLE a(id INTEGER PRIMARY KEY,v);CREATE TABLE b(id INTEGER PRIMARY KEY,v NOT NULL);" +
                "INSERT INTO a VALUES(1,NULL),(2,20);INSERT INTO b VALUES(1,1),(2,2),(3,3)";
            db.Execute(setup); Execute(native, setup);
            const string sql = "SELECT id FROM a WHERE EXISTS(SELECT 1 FROM b WHERE b.v=?1 AND a.v IS NULL) ORDER BY id";
            using var statement = db.Prepare(sql).Statement!;
            foreach (long binding in new long[] { 2, 9, 1, 3, 9 })
            {
                statement.Reset(); statement.Bind(1, binding);
                Compare.Rows(ReadNative(native, sql, binding).Rows, Read(statement), "ordered");
                Assert.That(statement.GetStatus(StatementStatus.FullScanSteps, reset: true), Is.LessThanOrEqualTo(5));
            }
            foreach (string control in new[]
            {
                "SELECT id,(SELECT count(*) FROM b WHERE a.v IS NULL) FROM a ORDER BY id",
                "SELECT id FROM a WHERE EXISTS(SELECT count(*) FROM b WHERE a.v IS NULL) ORDER BY id",
                "SELECT id FROM a WHERE EXISTS(SELECT 1 FROM b AS a WHERE a.v IS NULL) ORDER BY id",
                "SELECT id FROM a WHERE EXISTS(SELECT 1 FROM b WHERE b.id=a.id AND b.v IS NULL) ORDER BY id",
                "SELECT a.id FROM a LEFT JOIN b ON a.id=b.id+1 WHERE EXISTS(SELECT 1 FROM a AS x WHERE b.v IS NULL) ORDER BY a.id"
            })
            {
                using var controlStatement = db.Prepare(control).Statement!;
                Compare.Rows(ReadNative(native, control).Rows, Read(controlStatement), "ordered", control);
            }
            int visits = 0, nativeVisits = 0;
            using var observer = db.RegisterScalar("observe", 1, (context, args) => { visits++; context.SetResult(args[0]); });
            native.CreateFunction("observe", (long? value) => { nativeVisits++; return value; });
            const string volatileSql = "SELECT id FROM a WHERE EXISTS(SELECT 1 FROM b WHERE observe(a.v+b.v) IS NULL) ORDER BY id";
            using var volatileStatement = db.Prepare(volatileSql).Statement!;
            Compare.Rows(ReadNative(native, volatileSql).Rows, Read(volatileStatement), "ordered");
            Assert.That(visits, Is.EqualTo(nativeVisits).And.EqualTo(4));
        });

    [TestCase(Durability.Normal)]
    [TestCase(Durability.Full)]
    public void UnindexedNullableFilterRunsBeforeTheJoinPartner(Durability durability)
        => WithDatabases(durability, (db, native) =>
        {
            const string setup = "CREATE TABLE a(id,k);CREATE TABLE b(id,k);" +
                "WITH RECURSIVE n(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<1000) INSERT INTO a SELECT x,x FROM n;" +
                "INSERT INTO b SELECT * FROM a;PRAGMA automatic_index=OFF";
            db.Execute(setup); Execute(native, setup);
            foreach (string filter in new[] { "b.k IS NULL", "b.k IS NULL OR b.id=?1" })
            {
                string sql = "SELECT a.id,b.id FROM a NOT INDEXED LEFT JOIN b NOT INDEXED WHERE a.k=b.k AND (" + filter + ") ORDER BY 1,2";
                using var statement = db.Prepare(sql).Statement!;
                foreach (long key in new long[] { 1, 999, 0 })
                {
                    statement.Reset();
                    if (sql.Contains("?1", StringComparison.Ordinal)) statement.Bind(1, key);
                    Compare.Rows(ReadNative(native, sql, key).Rows, Read(statement), "ordered");
                    long scans = statement.GetStatus(StatementStatus.FullScanSteps, reset: true);
                    TestContext.Out.WriteLine($"{filter}, key={key}: scans={scans}");
                    Assert.That(scans, Is.LessThanOrEqualTo(2000), "The local nullable/OR filter must run before opening its unindexed partner");
                }
            }
        });

    private static (Cell[][] Rows, int VmSteps) ReadNative(NativeConnection db, string sql, object? binding = null)
    {
        Assert.That(raw.sqlite3_prepare_v2(db.Handle!, sql, out var statement), Is.EqualTo(raw.SQLITE_OK));
        using (statement)
        {
            if (raw.sqlite3_bind_parameter_count(statement) != 0)
            {
                int result = binding switch
                {
                    null => raw.sqlite3_bind_null(statement, 1),
                    long number => raw.sqlite3_bind_int64(statement, 1, number),
                    string text => raw.sqlite3_bind_text(statement, 1, text),
                    _ => throw new InvalidOperationException()
                };
                Assert.That(result, Is.EqualTo(raw.SQLITE_OK));
            }
            var rows = new List<Cell[]>(); int code;
            while ((code = raw.sqlite3_step(statement)) == raw.SQLITE_ROW)
            {
                var row = new Cell[raw.sqlite3_column_count(statement)];
                for (int i = 0; i < row.Length; i++) row[i] = Cell.From(raw.sqlite3_column_type(statement, i) switch
                {
                    raw.SQLITE_NULL => null,
                    raw.SQLITE_INTEGER => (object)raw.sqlite3_column_int64(statement, i),
                    raw.SQLITE_FLOAT => raw.sqlite3_column_double(statement, i),
                    raw.SQLITE_TEXT => raw.sqlite3_column_text(statement, i).utf8_to_string(),
                    _ => raw.sqlite3_column_blob(statement, i).ToArray()
                });
                rows.Add(row);
            }
            Assert.That(code, Is.EqualTo(raw.SQLITE_DONE));
            return (rows.ToArray(), raw.sqlite3_stmt_status(statement, raw.SQLITE_STMTSTATUS_VM_STEP, 0));
        }
    }

    private static void WithDatabases(Durability durability, Action<Database, NativeConnection> run)
    {
        string folder = Path.Combine(Path.GetTempPath(), "pumadb-m19-null-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            using var db = Database.Open(Path.Combine(folder, "managed.db"), new() { Storage = new() { Durability = durability } });
            using var native = new NativeConnection("Data Source=" + Path.Combine(folder, "native.db") + ";Pooling=False"); native.Open();
            Execute(native, "PRAGMA journal_mode=WAL;PRAGMA synchronous=" + (durability == Durability.Full ? "FULL" : "NORMAL"));
            run(db, native);
        }
        finally { Directory.Delete(folder, recursive: true); }
    }
}
