extern alias Native;

using System.Text.Json;
using NativeConnection = Native::Microsoft.Data.Sqlite.SqliteConnection;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.SqliteParity;
using PumaDB.Storage;
using PumaDB.Values;
using PumaDB.Vm;
using static PumaDB.SqliteParityTests.M19PlanAssertions;
using static PumaDB.SqliteParityTests.M19CteMaterializationPlanTests;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19InIndexTests
{
    private static IEnumerable<TestCaseData> Cases()
    {
        using var ledger = JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root,
            "tests/PumaDB.SqliteParityTests/UpstreamM19/manual-equivalents.json")));
        var files = ledger.RootElement.GetProperty("files").EnumerateArray()
            .Where(f => f.GetProperty("owner").GetString()!.EndsWith("/M19InIndexTests.cs"));
        foreach (var item in files.SelectMany(f => f.GetProperty("cases").EnumerateArray()))
        foreach (var parameter in item.GetProperty("parameters").EnumerateArray())
            yield return new TestCaseData(item.Clone(), Enum.Parse<Durability>(parameter.GetProperty("durability").GetString()!))
                .SetName(parameter.GetProperty("managedTest").GetString()!);
    }

    [TestCaseSource(nameof(Cases))]
    public void OriginalInRhsUsesExistingKeysOrMaterializesUnindexedInputs(JsonElement item, Durability durability)
    {
        WithDatabases(durability, (db, native) =>
        {
            string setup = item.GetProperty("setupSql").GetString()!;
            Execute(native, setup); db.Execute(setup);
            string explain = item.GetProperty("sql").GetString()!;
            bool temporary = item.GetProperty("nativeEphemeral").GetBoolean();
            int nativeCount = Query(native, explain).Count(r => r[1].ToValue() is "OpenEphemeral");
            Assert.That(nativeCount > 0, Is.EqualTo(temporary),
                "Original native positive/negative opcode golden");
            if (item.TryGetProperty("nativeEphemeralCount", out var count)) Assert.That(nativeCount, Is.EqualTo(count.GetInt32()));
            string sql = explain["EXPLAIN ".Length..];
            using var statement = db.Prepare(sql).Statement!;
            for (int repeat = 0; repeat < 2; repeat++)
            {
                int materialized = 0, observed = 0;
                db.SetProgressHandler(1, () =>
                {
                    if (db.QueryContext is { } context)
                    {
                        observed++;
                        materialized = Math.Max(materialized, context.InSources.Count +
                            context.InSets.Values.Count(s => s is ExpressionRuntime.InSet));
                    }
                    return false;
                });
                Cell[][] actual;
                try { actual = Read(statement); }
                finally { db.SetProgressHandler(0, null); }
                Compare.Rows(Query(native, sql), actual, "multiset");
                Assert.That(actual, Has.Length.EqualTo(item.TryGetProperty("expectedRows", out var rows) ? rows.GetInt32() : 2));
                Assert.That(observed, Is.Positive, "Observe a live managed execution, not EXPLAIN text");
                if (item.GetProperty("id").GetString() == "in3-4.4")
                {
                    // A nonunique RHS must be deduplicated when it drives
                    // indexed probes. Check the actual input store as well as
                    // the chosen access and the duplicate-key result below.
                    Assert.That(statement.GetQueryPlan().Any(p => p.Detail.StartsWith("SEARCH t3 USING COVERING INDEX t3_i", StringComparison.Ordinal)), Is.True);
                    Assert.That(materialized, Is.EqualTo(1));
                    Assert.That(statement.GetStatus(StatementStatus.FullScanSteps, reset: true), Is.LessThanOrEqualTo(4));
                }
                else Assert.That(materialized > 0, Is.EqualTo(temporary), "Actual materialized IN inputs");
                Assert.That(statement.GetStatus(StatementStatus.Sorts, reset: true), Is.Zero);
                Assert.That(statement.GetStatus(StatementStatus.SpillBytes, reset: true), Is.Zero);
                statement.Reset();
            }
            if (item.GetProperty("id").GetString() == "in3-4.4")
            {
                const string duplicates = "INSERT INTO t3 VALUES(9,'numeric',9),(10,'numeric',10)";
                Execute(native, duplicates); db.Execute(duplicates);
                var expected = Query(native, sql);
                Assert.That(expected, Has.Length.EqualTo(6));
                Assert.That(expected.Count(r => r[0].ToValue() is "numeric"), Is.EqualTo(3));
                Compare.Rows(expected, Read(statement), "multiset");
                Assert.That(statement.GetStatus(StatementStatus.FullScanSteps, reset: true), Is.LessThanOrEqualTo(6));
                statement.Reset();
            }
            Compare.Rows(Query(native, "PRAGMA integrity_check"), db.Query("PRAGMA integrity_check")
                .Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered");
        });
    }

    [TestCase(Durability.Normal)]
    [TestCase(Durability.Full)]
    public void IrrelevantRhsOrderSkipsCallbacksButLimitRetainsThem(Durability durability)
    {
        WithDatabases(durability, (db, native) =>
        {
            const string setup = "CREATE TABLE rhs(v INTEGER UNIQUE);INSERT INTO rhs VALUES(3),(1),(2)";
            Execute(native, setup); db.Execute(setup);
            int nativeCalls = 0, managedCalls = 0;
            native.CreateFunction("observe", (long value) => { nativeCalls++; return value; });
            using var registration = db.RegisterScalar("observe", 1, (context, args) => { managedCalls++; context.SetResult(args[0]); });
            foreach (string limit in new[] { "", " LIMIT 2", " LIMIT 2 OFFSET 1" })
            {
                string sql = "SELECT 3 IN (SELECT v FROM rhs ORDER BY observe(v)" + limit + ")";
                using var statement = db.Prepare(sql).Statement!;
                for (int repeat = 0; repeat < 2; repeat++)
                {
                    nativeCalls = managedCalls = 0;
                    Compare.Rows(Query(native, sql), Read(statement), "ordered");
                    Assert.That(nativeCalls, Is.EqualTo(limit.Length == 0 ? 0 : 3));
                    Assert.That(managedCalls, Is.EqualTo(nativeCalls));
                    statement.Reset();
                }
            }
        });
    }

    [TestCase(Durability.Normal)]
    [TestCase(Durability.Full)]
    public void RedundantDistinctRetainsOriginalProgramEqualityAndCollationBoundary(Durability durability)
    {
        WithDatabases(durability, (db, native) =>
        {
            const string setup = "CREATE TABLE t1(a INTEGER PRIMARY KEY,b);CREATE TABLE t2(c INTEGER PRIMARY KEY,d);" +
                "CREATE TABLE t3(e INTEGER PRIMARY KEY,f);CREATE INDEX t3f ON t3(f);";
            Execute(native, setup); db.Execute(setup);
            foreach (string source in new[] { "a FROM t1", "f FROM t3" })
            {
                string plain = "EXPLAIN SELECT count(*) FROM t2 WHERE d IN (SELECT " + source + ")";
                string distinct = plain.Replace("IN (SELECT ", "IN (SELECT DISTINCT ", StringComparison.Ordinal);
                Compare.Rows(Query(native, plain), Query(native, distinct), "ordered", "Original native program equality");
                Compare.Rows(db.Query(plain).Select(r => r.Select(CellValue).ToArray()).ToArray(),
                    db.Query(distinct).Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered", "Managed complete program equality");
            }
            const string values = "INSERT INTO t1 VALUES(1,NULL),(2,NULL);INSERT INTO t2 VALUES(1,1),(2,'a'),(3,NULL);" +
                "INSERT INTO t3 VALUES(1,NULL),(2,'a'),(3,'a'),(4,1);" +
                "CREATE TABLE mixed(v COLLATE NOCASE);INSERT INTO mixed VALUES('a'),('A'),(1),(1.0);" +
                "CREATE INDEX mixed_binary ON mixed(v COLLATE BINARY);";
            Execute(native, values); db.Execute(values);
            foreach (string sql in new[]
            {
                "SELECT c,d IN (SELECT DISTINCT a FROM t1) FROM t2 ORDER BY c",
                "SELECT c,d IN (SELECT DISTINCT f FROM t3) FROM t2 ORDER BY c",
                // This DISTINCT uses NOCASE while membership uses BINARY;
                // an available BINARY index must not erase that distinction.
                "SELECT count(*) FROM mixed WHERE v COLLATE BINARY IN (SELECT DISTINCT v FROM mixed)",
                "SELECT count(*) FROM mixed WHERE v COLLATE BINARY IN (SELECT DISTINCT v FROM mixed LIMIT 2)"
            })
            {
                using var statement = db.Prepare(sql).Statement!;
                for (int repeat = 0; repeat < 2; repeat++)
                {
                    Compare.Rows(Query(native, sql), Read(statement), "ordered"); statement.Reset();
                }
            }
        });
    }

    [TestCase(Durability.Normal, false)]
    [TestCase(Durability.Full, false)]
    [TestCase(Durability.Normal, true)]
    [TestCase(Durability.Full, true)]
    public void UniqueIndexedProbeStopsAfterItsOnlyRowButNullKeysKeepDuplicates(Durability durability, bool descending)
    {
        WithDatabases(durability, (db, native) =>
        {
            int managedComparisons = 0, nativeComparisons = 0;
            using var collation = db.RegisterCollation("observed", (a, b) => { managedComparisons++; return a.SequenceCompareTo(b); });
            native.CreateCollation("observed", (a, b) => { nativeComparisons++; return string.CompareOrdinal(a, b); });
            string setup = "CREATE TABLE t(a TEXT COLLATE observed,b TEXT COLLATE observed,pad);" +
                "CREATE UNIQUE INDEX ix ON t(a " + (descending ? "DESC" : "ASC") + ",b);" +
                "INSERT INTO t VALUES('a','1','first'),('b','1','match'),('b',NULL,'null-1'),('b',NULL,'null-2'),('c','1','last')";
            db.Execute(setup); Execute(native, setup);
            foreach (string operation in new[] { "=", "IS" })
            foreach (string projection in new[] { "a,b,pad", "a,b,pad,(SELECT 1)" })
            {
                string sql = "SELECT " + projection + " FROM t WHERE a=?1 AND b " + operation + " ?2";
                using var statement = db.Prepare(sql).Statement!;
                statement.BindText(1, "b"); statement.BindText(2, "1");
                using var command = native.CreateCommand(); command.CommandText = sql;
                command.Parameters.AddWithValue("?1", "b"); command.Parameters.AddWithValue("?2", "1");
                using var reader = command.ExecuteReader();
                Assert.That(reader.Read(), Is.True); Assert.That(statement.Step(), Is.EqualTo(ResultCode.Row));
                Assert.That(statement.GetText(2), Is.EqualTo(reader.GetString(2)));
                managedComparisons = nativeComparisons = 0;
                Assert.That(statement.Step(), Is.EqualTo(ResultCode.Done)); Assert.That(reader.Read(), Is.False);
                // A collation call after returning the sole matching row
                // exposes a redundant advance/comparison of the next key.
                if (operation == "=") Assert.That(nativeComparisons, Is.Zero);
                Assert.That(managedComparisons, Is.Zero, "A non-NULL unique key has no following match");
            }
            const string nullable = "SELECT pad FROM t WHERE a='b' AND b IS NULL ORDER BY rowid";
            using var duplicateKeys = db.Prepare(nullable).Statement!;
            var expected = Query(native, nullable);
            Assert.That(expected, Has.Length.EqualTo(2));
            Compare.Rows(expected, Read(duplicateKeys), "ordered");
        });
    }

    [TestCase(Durability.Normal)]
    [TestCase(Durability.Full)]
    public void IndependentInListsDoNotMultiplySparsePrefixProbes(Durability durability)
    {
        WithDatabases(durability, (db, native) =>
        {
            int managedComparisons = 0, nativeComparisons = 0;
            using var registration = db.RegisterCollation("observed", (a, b) => { managedComparisons++; return a.SequenceCompareTo(b); });
            native.CreateCollation("observed", (a, b) => { nativeComparisons++; return string.CompareOrdinal(a, b); });
            // in4-9.1's two sparse index columns. Text keys make actual seek
            // work observable without inventing a native opcode counter.
            const string setup = "CREATE TABLE edge(node_from TEXT COLLATE observed,node_to TEXT COLLATE observed);" +
                "CREATE TABLE sub_nodes(node_id TEXT COLLATE observed UNIQUE);" +
                "CREATE INDEX edge_from_to ON edge(node_from,node_to);CREATE INDEX edge_to_from ON edge(node_to,node_from);" +
                "WITH RECURSIVE n(x) AS(VALUES(0) UNION ALL SELECT x+1 FROM n WHERE x<1023) " +
                "INSERT INTO edge SELECT printf('n%04d',x),printf('n%04d',x) FROM n UNION ALL SELECT printf('n%04d',x),printf('n%04d',x+2048) FROM n;" +
                "WITH RECURSIVE n(x) AS(VALUES(0) UNION ALL SELECT x+1 FROM n WHERE x<63) INSERT INTO sub_nodes SELECT printf('n%04d',x) FROM n;" +
                "ANALYZE;UPDATE sqlite_stat1 SET stat='20000000 2 2' WHERE tbl='edge';" +
                "UPDATE sqlite_stat1 SET stat='1000000 1' WHERE tbl='sub_nodes';ANALYZE sqlite_schema";
            Execute(native, setup); db.Execute(setup);
            const string sql = "SELECT count(*) FROM edge WHERE node_from IN sub_nodes AND node_to IN sub_nodes";
            using var statement = db.Prepare(sql).Statement!;
            foreach (string mutation in new[] { "", "INSERT INTO sub_nodes VALUES(NULL)", "DELETE FROM sub_nodes WHERE node_id='n0001'", "INSERT INTO edge VALUES('n0002','n0002')" })
            {
                if (mutation.Length != 0) { Execute(native, mutation); db.Execute(mutation); }
                managedComparisons = nativeComparisons = 0;
                var expected = Query(native, sql);
                Compare.Rows(expected, Read(statement), "ordered");
                Assert.That(nativeComparisons, Is.Positive);
                Assert.That(managedComparisons, Is.LessThan(nativeComparisons * 3 + 2000),
                    "Probe one sparse prefix and test membership, instead of multiplying two 64-key inputs");
                var outer = statement.GetQueryPlan().Single(p => p.Detail.StartsWith("SEARCH edge", StringComparison.Ordinal));
                Assert.That(outer.Detail, Does.Contain("COVERING INDEX"));
                Assert.That(outer.Detail.Count(c => c == '='), Is.EqualTo(1));
                Assert.That(statement.GetStatus(StatementStatus.FullScanSteps, reset: true), Is.Zero);
                Assert.That(statement.GetStatus(StatementStatus.Sorts, reset: true), Is.Zero);
                TestContext.Out.WriteLine($"Sparse IN keys: native comparisons={nativeComparisons}, managed comparisons={managedComparisons}");
                statement.Reset();
            }
        });
    }

    [TestCase(Durability.Normal, false)]
    [TestCase(Durability.Full, false)]
    [TestCase(Durability.Normal, true)]
    [TestCase(Durability.Full, true)]
    public void ScalarSubqueryInKeysAreEvaluatedBeforePublishingTheFirstRow(Durability durability, bool rowid)
    {
        WithDatabases(durability, (db, native) =>
        {
            string setup = "CREATE TABLE t(v INTEGER" + (rowid ? " PRIMARY KEY" : "") + ",pad);" +
                (rowid ? "" : "CREATE INDEX iv ON t(v);") +
                "WITH RECURSIVE n(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<2048) INSERT INTO t SELECT x,'row' FROM n";
            Execute(native, setup); db.Execute(setup);
            int nativeCalls = 0, managedCalls = 0;
            native.CreateFunction("observe", (long? value) => { nativeCalls++; return value; });
            using var callback = db.RegisterScalar("observe", 1, (context, args) => { managedCalls++; context.SetResult(args[0]); });
            foreach (string value in new[] { "5", "1", "NULL" })
            {
                string sql = "SELECT v,pad FROM t WHERE v IN (1,(SELECT observe(" + value + ")))";
                using var statement = db.Prepare(sql).Statement!;
                for (int repeat = 0; repeat < 2; repeat++)
                {
                    nativeCalls = managedCalls = 0;
                    using var command = native.CreateCommand(); command.CommandText = sql;
                    using var reader = command.ExecuteReader();
                    Assert.That(reader.Read(), Is.True); Assert.That(statement.Step(), Is.EqualTo(ResultCode.Row));
                    Assert.That(nativeCalls, Is.EqualTo(1));
                    Assert.That(managedCalls, Is.EqualTo(nativeCalls), "The complete IN-key input is evaluated before its first probe result");
                    Assert.That(statement.GetInt64(0), Is.EqualTo(reader.GetInt64(0)));
                    while (reader.Read())
                    {
                        Assert.That(statement.Step(), Is.EqualTo(ResultCode.Row));
                        Assert.That(statement.GetInt64(0), Is.EqualTo(reader.GetInt64(0)));
                    }
                    Assert.That(statement.Step(), Is.EqualTo(ResultCode.Done));
                    Assert.That(managedCalls, Is.EqualTo(1));
                    Assert.That(statement.GetStatus(StatementStatus.FullScanSteps, reset: true), Is.Zero);
                    statement.Reset();
                }
            }
        });
    }

    private static IEnumerable<TestCaseData> Boundaries()
    {
        foreach (var mode in new[] { Durability.Normal, Durability.Full })
        foreach (bool descending in new[] { false, true })
        foreach (string type in new[] { "INTEGER", "REAL", "TEXT COLLATE NOCASE", "BLOB" })
            yield return new TestCaseData(mode, descending, type);
    }

    [TestCase(Durability.Normal, "a")]
    [TestCase(Durability.Full, "a")]
    [TestCase(Durability.Normal, "b")]
    [TestCase(Durability.Full, "b")]
    public void ScalarAggregateTupleRhsUsesItsSingleRowCardinality(Durability durability, string index)
    {
        WithDatabases(durability, (db, native) =>
        {
            // in7-6.2 through 6.4.6: preserve the original four-row fixture
            // and both partial tuple indexes before adding larger controls.
            string setup = "CREATE TABLE t1(a,b);INSERT INTO t1 VALUES(2,'two'),(1,'one'),(4,'four'),(3,'three');" +
                "CREATE TABLE t2(x);INSERT INTO t2 VALUES(1),(2),(3);CREATE INDEX i1 ON t1(" + index + ")";
            Execute(native, setup); db.Execute(setup);
            foreach (string aggregate in new[] { "count(*), 'three'", "min(x), 'one'" })
            {
                string sql = "SELECT * FROM t1 WHERE (a,b) IN (SELECT " + aggregate + " FROM t2)";
                var nativePlan = Query(native, "EXPLAIN QUERY PLAN " + sql).Select(r => (string)r[3].ToValue()!).ToArray();
                Assert.That(nativePlan, Has.Some.StartsWith(aggregate.StartsWith("count", StringComparison.Ordinal)
                    ? "SEARCH t1 USING INDEX i1" : "SCAN t1"), "Retain each original native plan golden");
                using var statement = db.Prepare(sql).Statement!;
                Compare.Rows(Query(native, sql), Read(statement), "multiset");
                Assert.That(statement.GetQueryPlan().Select(p => p.Detail), Has.Some.StartsWith("SEARCH t1 USING INDEX i1"));
                Assert.That(statement.GetStatus(StatementStatus.FullScanSteps), Is.LessThanOrEqualTo(3),
                    "Only the aggregate's three-row RHS may scan; the outer table uses its index");
            }
            const string fill = "WITH RECURSIVE n(x) AS(VALUES(5) UNION ALL SELECT x+1 FROM n WHERE x<2048) " +
                "INSERT INTO t1 SELECT x,'row-'||x FROM n;INSERT INTO t1 VALUES(3,'three'),(NULL,'three'),(3,NULL)";
            Execute(native, fill); db.Execute(fill);
            const string bound = "SELECT rowid,a,b FROM t1 WHERE (a,b) IN " +
                "(SELECT count(*),?1 FROM t2 HAVING count(*)>?2) ORDER BY rowid";
            using var prepared = db.Prepare(bound).Statement!;
            foreach ((string? label, long minimum) in new (string?, long)[] { ("three",0), ("one",0), (null,0), ("three",3), ("three",0) })
            {
                if (label is null) prepared.BindNull(1); else prepared.BindText(1, label);
                prepared.Bind(2, minimum);
                using var command = native.CreateCommand(); command.CommandText = bound;
                command.Parameters.AddWithValue("?1", (object?)label ?? DBNull.Value);
                command.Parameters.AddWithValue("?2", minimum);
                using var reader = command.ExecuteReader();
                var expected = new List<Cell[]>();
                while (reader.Read()) expected.Add(Enumerable.Range(0, reader.FieldCount).Select(i => Cell.From(reader.GetValue(i))).ToArray());
                Compare.Rows(expected.ToArray(), Read(prepared), "ordered");
                Assert.That(prepared.GetStatus(StatementStatus.FullScanSteps, reset: true), Is.LessThanOrEqualTo(3));
                prepared.Reset();
            }
            foreach (string suffix in new[] { "", " HAVING count(*)<0", " LIMIT 0", " LIMIT 1 OFFSET 1", " GROUP BY x", " UNION ALL SELECT 1,'one'" })
            {
                string sql = "SELECT rowid,a,b FROM t1 WHERE (a,b) IN (SELECT count(*),'three' FROM t2" + suffix + ") ORDER BY rowid";
                Compare.Rows(Query(native, sql), db.Query(sql).Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered");
            }
            Execute(native, "DELETE FROM t2"); db.Execute("DELETE FROM t2");
            const string empty = "SELECT rowid,a,b FROM t1 WHERE (a,b) IN (SELECT min(x),'three' FROM t2) ORDER BY rowid";
            Compare.Rows(Query(native, empty), db.Query(empty).Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered");
        });
    }

    [TestCaseSource(nameof(Boundaries))]
    public void IndexedMembershipRetainsNullsTypesCollationAndSchemaRefresh(Durability durability, bool descending, string type)
    {
        WithDatabases(durability, (db, native) =>
        {
            string setup = $"CREATE TABLE rhs(v {type});CREATE INDEX rhs_v ON rhs(v {(descending ? "DESC" : "ASC")});" +
                "INSERT INTO rhs VALUES(NULL),(NULL),(1),(1),(1.25),('a'),('A'),(x'61');";
            void Both(string sql) { Execute(native, sql); db.Execute(sql); }
            Both(setup);
            const string sql = "SELECT ?1 IN (SELECT v FROM rhs),?1 NOT IN (SELECT v FROM rhs)";
            using var statement = db.Prepare(sql).Statement!;
            CheckAll();
            foreach (string mutation in new[]
            {
                "DELETE FROM rhs WHERE v IS NULL", "DELETE FROM rhs", "INSERT INTO rhs VALUES(NULL)",
                "INSERT INTO rhs VALUES(1),('a');CREATE INDEX extra ON rhs(v)",
                "DROP INDEX rhs_v", "DELETE FROM rhs;INSERT INTO rhs VALUES(2),(x'31')"
            })
            {
                Both(mutation); CheckAll();
            }
            void CheckAll()
            {
                foreach (object? value in new object?[] { null, 1L, 1.25, "1", "01", "a", "A", "x", new byte[] { 0x61 }, long.MaxValue })
                {
                    using var command = native.CreateCommand(); command.CommandText = sql;
                    command.Parameters.AddWithValue("?1", value ?? DBNull.Value);
                    using var reader = command.ExecuteReader(); Assert.That(reader.Read(), Is.True);
                    var expected = Enumerable.Range(0, 2).Select(i => Cell.From(reader.GetValue(i))).ToArray();
                    Bind(statement, value);
                    Compare.Rows([expected], Read(statement), "ordered");
                    statement.Reset();
                }
            }
        });
    }

    [TestCase(Durability.Normal)]
    [TestCase(Durability.Full)]
    public void CandidateProofRetainsAffinityDistinctLimitAndCorrelationFallbacks(Durability durability)
    {
        WithDatabases(durability, (db, native) =>
        {
            const string setup = "CREATE TABLE lhs(i INTEGER,t TEXT COLLATE BINARY,b BLOB);" +
                "INSERT INTO lhs VALUES(1,'a',1),(2,'A','1'),(3,'b',x'31'),(NULL,NULL,NULL);" +
                "CREATE TABLE rhs(v TEXT COLLATE NOCASE);INSERT INTO rhs VALUES('1'),('01'),('a'),('A'),(NULL);" +
                "CREATE INDEX rhs_v ON rhs(v);CREATE TABLE bare(v);INSERT INTO bare SELECT v FROM rhs;" +
                "CREATE INDEX partial ON bare(v) WHERE v IS NOT NULL;CREATE INDEX expression ON bare(+v);";
            Execute(native, setup); db.Execute(setup);
            foreach (string sql in new[]
            {
                "SELECT i,i IN (SELECT v FROM rhs),i NOT IN (SELECT v FROM rhs) FROM lhs ORDER BY rowid",
                "SELECT t,t IN (SELECT v FROM rhs),t NOT IN (SELECT v FROM rhs) FROM lhs ORDER BY rowid",
                "SELECT t,t IN (SELECT DISTINCT v FROM rhs),t IN (SELECT DISTINCT v FROM rhs ORDER BY v LIMIT 3) FROM lhs ORDER BY rowid",
                "SELECT b,b IN (SELECT v FROM rhs ORDER BY v LIMIT 2),b NOT IN (SELECT v FROM rhs WHERE v=lhs.t) FROM lhs ORDER BY rowid",
                "SELECT i,i IN (SELECT v FROM bare),i IN (SELECT +v FROM rhs) FROM lhs ORDER BY rowid"
            })
            {
                using var statement = db.Prepare(sql).Statement!;
                for (int repeat = 0; repeat < 2; repeat++)
                {
                    Compare.Rows(Query(native, sql), Read(statement), "ordered"); statement.Reset();
                }
            }
        });
    }

    [TestCase(Durability.Normal, false)]
    [TestCase(Durability.Full, false)]
    [TestCase(Durability.Normal, true)]
    [TestCase(Durability.Full, true)]
    public void UniqueRhsIterationRetainsDescendingKeysAndMutationRestoration(Durability durability, bool withoutRowid)
    {
        WithDatabases(durability, (db, native) =>
        {
            string setup = "CREATE TABLE lhs(id INTEGER PRIMARY KEY,v);" +
                "INSERT INTO lhs VALUES(1,'a'),(2,'b'),(3,'c'),(4,'d'),(7,'g');" +
                "CREATE TABLE rhs(v INTEGER PRIMARY KEY DESC)" + (withoutRowid ? " WITHOUT ROWID" : "") + ";" +
                "INSERT INTO rhs VALUES(1),(2),(3),(7);";
            void Both(string text) { Execute(native, text); db.Execute(text); }
            Both(setup);
            const string sql = "SELECT id,v FROM lhs WHERE id IN (SELECT v FROM rhs)";
            using var statement = db.Prepare(sql).Statement!;
            using var command = native.CreateCommand(); command.CommandText = sql;
            using var reader = command.ExecuteReader();
            Assert.That(reader.Read(), Is.True); Assert.That(statement.Step(), Is.EqualTo(ResultCode.Row));
            Assert.That(statement.GetInt64(0), Is.EqualTo(reader.GetInt64(0)));
            // Both cursors are suspended. Delete their current key and insert
            // a later key; the managed RHS restores by key after image change.
            Both("DELETE FROM rhs WHERE v=1;INSERT INTO rhs VALUES(4)");
            var expected = new List<Cell[]>();
            while (reader.Read()) expected.Add([Cell.From(reader.GetValue(0)), Cell.From(reader.GetValue(1))]);
            Compare.Rows(expected.ToArray(), Read(statement), "ordered");
            reader.Close(); statement.Reset();
            Compare.Rows(Query(native, sql), Read(statement), "ordered"); statement.Reset();
            Both("SAVEPOINT s;DELETE FROM rhs;INSERT INTO rhs VALUES(2)");
            Compare.Rows(Query(native, sql), Read(statement), "ordered"); statement.Reset();
            Both("ROLLBACK TO s;RELEASE s");
            Compare.Rows(Query(native, sql), Read(statement), "ordered");
            foreach (string update in new[]
            {
                "UPDATE lhs SET id=id+20 WHERE id IN (SELECT v FROM rhs)",
                "DELETE FROM rhs WHERE v IN (SELECT v FROM rhs)",
                "PRAGMA integrity_check"
            })
            {
                Both(update);
                foreach (string rows in new[] { "SELECT * FROM lhs ORDER BY id", "SELECT * FROM rhs ORDER BY v", "PRAGMA integrity_check" })
                    Compare.Rows(Query(native, rows), db.Query(rows).Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered");
            }
        });
    }

    private static void Bind(Statement statement, object? value)
    {
        var code = value switch
        {
            null => statement.BindNull(1), long integer => statement.Bind(1, integer),
            double real => statement.Bind(1, real), string text => statement.BindText(1, text),
            byte[] blob => statement.BindBlob(1, blob), _ => throw new ArgumentException("Unknown test value")
        };
        Assert.That(code, Is.EqualTo(ResultCode.Ok));
    }

    private static void WithDatabases(Durability durability, Action<Database, NativeConnection> action)
    {
        string folder = Path.Combine(Path.GetTempPath(), "pumadb-m19-in-index-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            using var db = Database.Open(Path.Combine(folder, "managed.db"), new() { Storage = new() { Durability = durability } });
            using var native = new NativeConnection("Data Source=" + Path.Combine(folder, "native.db") + ";Pooling=False");
            native.Open();
            Execute(native, "PRAGMA journal_mode=WAL;PRAGMA synchronous=" + (durability == Durability.Full ? "FULL" : "NORMAL"));
            action(db, native);
        }
        finally { Directory.Delete(folder, recursive: true); }
    }
}
