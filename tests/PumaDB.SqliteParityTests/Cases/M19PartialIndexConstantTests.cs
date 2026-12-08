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
internal sealed class M19PartialIndexConstantTests
{
    private static IEnumerable<TestCaseData> OriginalPlans()
    {
        using var ledger = JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root,
            "tests/PumaDB.SqliteParityTests/UpstreamM19/manual-equivalents.json")));
        var source = ledger.RootElement.GetProperty("files").EnumerateArray().Single(f =>
            f.GetProperty("owner").GetString()!.EndsWith("/M19PartialIndexConstantTests.cs", StringComparison.Ordinal));
        foreach (var item in source.GetProperty("cases").EnumerateArray())
        foreach (var parameter in item.GetProperty("parameters").EnumerateArray())
            yield return new TestCaseData(source.GetProperty("setupSql").GetString()!, item.GetProperty("sql").GetString()!,
                Enum.Parse<Durability>(parameter.GetProperty("durability").GetString()!))
                .SetName(parameter.GetProperty("managedTest").GetString()!);
    }

    [TestCaseSource(nameof(OriginalPlans))]
    public void OriginalPartialBloomAssertionsKeepTypedRowsAndIndexedWork(string setup, string sql, Durability mode)
    {
        WithDatabases(mode, (db, native) =>
        {
            Both(setup);
            Assert.That(Query(native, "EXPLAIN QUERY PLAN " + sql).Select(r => r[3].ToValue()),
                Has.Some.Contains("BLOOM FILTER ON t2"), "The original native plan golden");
            Cell[][] golden = [new long[] { 1, 1, 1, 1, 5, 1 }.Select(v => Cell.From(v)).ToArray(),
                new long[] { 2, 1, 2, 2, 5, 2 }.Select(v => Cell.From(v)).ToArray()];
            Compare.Rows(golden, Query(native, sql), "ordered");
            using (var statement = db.Prepare(sql).Statement!)
            {
                Compare.Rows(golden, Read(statement), "ordered");
                Assert.That(statement.GetQueryPlan().Select(p => p.Detail), Has.Some.Contains("USING COVERING INDEX t2z"));
                Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
                Compare.Rows(golden, Read(statement), "ordered");
            }
            // Add unmatched outer keys and a larger unrelated inner tail.
            // Index membership must avoid rereading that tail for every key.
            // The LEFT query retains its two-row ON population: pushing its
            // WHERE z IS c into ON would change the nullable-row contract.
            Both("WITH RECURSIVE n(x) AS(VALUES(1000) UNION ALL SELECT x+1 FROM n WHERE x<1191) " +
                "INSERT INTO t1 SELECT x,1,x FROM n;" +
                "WITH RECURSIVE n(x) AS(VALUES(10000) UNION ALL SELECT x+1 FROM n WHERE x<10255) " +
                "INSERT INTO t2 SELECT x,6,x FROM n");
            long indexed = Run(sql);
            Assert.That(indexed, Is.InRange(1L, sql.Contains("LEFT JOIN", StringComparison.Ordinal) ? 582L : 194L));
            Both("PRAGMA automatic_index=OFF");
            long scanned = Run(sql.Replace("FROM t1, t2", "FROM t1 CROSS JOIN t2", StringComparison.Ordinal)
                .Replace(" t2 ", " t2 NOT INDEXED ", StringComparison.Ordinal));
            Assert.That(scanned, Is.GreaterThan(indexed * 20));
            Both("SAVEPOINT s;UPDATE t2 SET y=6 WHERE x=1"); Run(sql);
            Both("ROLLBACK TO s;RELEASE s"); Run(sql);
            long Run(string query)
            {
                using var statement = db.Prepare(query).Statement!;
                Compare.Rows(Query(native, query), Read(statement), "multiset");
                return statement.GetStatus(StatementStatus.FullScanSteps);
            }
            void Both(string text) { Execute(native, text); db.Execute(text); }
        });
    }

    private static IEnumerable<TestCaseData> Cases()
    {
        (string Type, string Literal, bool Covering)[] cases =
        [
            ("TEXT", "2", true), ("TEXT", "'2.0'", true),
            ("NUMERIC", "2.0", true), ("REAL", "'2'", true),
            ("BLOB", "2", false), ("TEXT COLLATE NOCASE", "'two'", false)
        ];
        foreach (var item in cases)
        foreach (bool withoutRowid in new[] { false, true })
        foreach (var mode in new[] { Durability.Normal, Durability.Full })
            yield return new TestCaseData(item.Type, item.Literal, item.Covering, withoutRowid, mode)
                .SetName($"M19PartialConstant[{item.Type}:{item.Literal}:{withoutRowid}:{mode}]");
    }

    [TestCaseSource(nameof(Cases))]
    public void PartialConstantsKeepTypesAndCoveringWorkAcrossConsumers(
        string type, string literal, bool covering, bool withoutRowid, Durability mode)
    {
        WithDatabases(mode, (db, native) =>
        {
            string predicate = "a=" + literal;
            Both("CREATE TABLE t(id INTEGER PRIMARY KEY,a " + type + ",b REAL,c TEXT,extra)" +
                (withoutRowid ? " WITHOUT ROWID" : "") + ";" +
                "INSERT INTO t VALUES(1," + literal + ",3,'c',99),(2," + literal + ",1,'a',98)," +
                "(3," + literal + ",NULL,'n',97),(4,'other',2,'b',96);" +
                "CREATE INDEX ix ON t(b,c) WHERE " + predicate);
            string[] queries =
            [
                "SELECT id,a,typeof(a),b,c FROM t INDEXED BY ix WHERE " + predicate + " ORDER BY b,c,id",
                "SELECT id,a,typeof(a),b,c FROM t INDEXED BY ix WHERE " + predicate + " ORDER BY b DESC,c DESC,id DESC",
                "SELECT id,a,typeof(a),b,c FROM t INDEXED BY ix WHERE " + predicate + " ORDER BY b NULLS LAST,c,id",
                "SELECT a,typeof(a),sum(b),count(*),min(b),max(b) FROM t INDEXED BY ix WHERE " + predicate,
                "SELECT a,typeof(a),median(b) FROM t INDEXED BY ix WHERE " + predicate,
                "SELECT a,typeof(a),sum(b) FROM t INDEXED BY ix WHERE " + predicate + " GROUP BY a",
                "SELECT a,typeof(a),b FROM t INDEXED BY ix WHERE " + predicate + " AND b>=1 ORDER BY b,c,id"
            ];
            foreach (string sql in queries)
            {
                using var statement = db.Prepare(sql).Statement!;
                Assert.That(statement, Is.Not.Null, db.LastError?.Message);
                string nativePlan = string.Join('\n', Query(native, "EXPLAIN QUERY PLAN " + sql).Select(r => r[3].ToValue()));
                Assert.That(nativePlan.Contains("COVERING INDEX ix"), Is.EqualTo(covering), sql + "\n" + nativePlan);
                Assert.That(statement.GetQueryPlan().Any(p => p.Detail.Contains("COVERING INDEX ix")), Is.EqualTo(covering), sql);
                for (int pass = 0; pass < 3; pass++)
                {
                    Compare.Rows(Query(native, sql), Read(statement), "ordered");
                    Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
                    if (pass == 0) Both("SAVEPOINT s;UPDATE t SET a='other' WHERE id=1;" +
                        "INSERT INTO t VALUES(5," + literal + ",4,'new',95)");
                    if (pass == 1) Both("ROLLBACK TO s;RELEASE s");
                }
            }
            Compare.Rows(Query(native, "PRAGMA integrity_check"),
                db.Query("PRAGMA integrity_check").Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered");
            void Both(string sql) { Execute(native, sql); db.Execute(sql); }
        });
    }

    [TestCase(Durability.Normal)]
    [TestCase(Durability.Full)]
    public void PartialConstantsDoNotLeakIntoNullExtendedOuterRows(Durability mode)
    {
        WithDatabases(mode, (db, native) =>
        {
            const string setup = "CREATE TABLE l(x);INSERT INTO l VALUES(1),(2),(3);" +
                "CREATE TABLE r(id INTEGER PRIMARY KEY,a TEXT,b INT);" +
                "INSERT INTO r VALUES(1,'two',1),(2,'other',2);CREATE INDEX ix ON r(b) WHERE a='two'";
            Execute(native, setup); db.Execute(setup);
            foreach (string join in new[] { "LEFT", "RIGHT", "FULL" })
            {
                string sql = "SELECT l.x,r.id,r.a,typeof(r.a) FROM l " + join +
                    " JOIN r ON r.b=l.x AND r.a='two' ORDER BY l.x,r.id";
                using var statement = db.Prepare(sql).Statement!;
                Compare.Rows(Query(native, sql), Read(statement), "ordered");
                Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
                Compare.Rows(Query(native, sql), Read(statement), "ordered");
            }
        });
    }

    [TestCase(Durability.Normal)]
    [TestCase(Durability.Full)]
    public void CallbackDeletionPreservesTheNativePartialConstantRead(Durability mode)
    {
        WithDatabases(mode, (db, native) =>
        {
            const string setup = "CREATE TABLE t(id INTEGER PRIMARY KEY,a TEXT,b INT);" +
                "INSERT INTO t VALUES(1,'two',1),(2,'two',2),(3,'other',3);" +
                "CREATE INDEX ix ON t(b) WHERE a='two'";
            Execute(native, setup); db.Execute(setup);
            var managedCalls = new List<long>(); var nativeCalls = new List<long>();
            using var registration = db.RegisterScalar("remove_row", 1, (context, args) =>
            {
                long id = args[0].ToInteger(); managedCalls.Add(id);
                db.Execute("DELETE FROM t WHERE id=" + id); context.SetResult(0L);
            });
            native.CreateFunction("remove_row", (long id) =>
            {
                nativeCalls.Add(id); Execute(native, "DELETE FROM t WHERE id=" + id); return 0L;
            });
            const string sql = "SELECT id,a,remove_row(id),a,typeof(a),b FROM t INDEXED BY ix WHERE a='two' ORDER BY b";
            using var statement = db.Prepare(sql).Statement!;
            Compare.Rows(Query(native, sql), Read(statement), "ordered");
            Assert.That(managedCalls, Is.EqualTo(nativeCalls));
            Compare.Rows(Query(native, "SELECT * FROM t ORDER BY id"),
                db.Query("SELECT * FROM t ORDER BY id").Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered");
        });
    }
}
