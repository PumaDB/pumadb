extern alias Native;

using PumaDB.Api;
using PumaDB.Core;
using PumaDB.SqliteParity;
using PumaDB.Storage;
using static PumaDB.SqliteParityTests.M19PlanAssertions;
using static PumaDB.SqliteParityTests.M19CteMaterializationPlanTests;
using static PumaDB.SqliteParityTests.M19UnusedJoinTests;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19StoredIndexExpressionTests
{
    private static IEnumerable<TestCaseData> Cases()
    {
        (string Name, string Sql, bool Covering)[] cases =
        [
            ("length", "SELECT length(a) FROM t INDEXED BY ixlen ORDER BY length(a)", true),
            ("reverse", "SELECT length(a),id FROM t INDEXED BY ixlen ORDER BY length(a) DESC,id DESC", true),
            ("arithmetic", "SELECT length(a)+1,length(a)*2 FROM t INDEXED BY ixlen ORDER BY length(a),id", true),
            ("function", "SELECT printf('%d',length(a)) FROM t INDEXED BY ixlen ORDER BY length(a),id", true),
            ("integer-program", "SELECT length(a)*2+3-length(a)*4+5-length(a)*6+7,id FROM t INDEXED BY ixlen ORDER BY length(a),id", true),
            ("format-top", "SELECT printf('%02d',length(a)),id FROM t INDEXED BY ixlen ORDER BY printf('%02d',length(a)) DESC,id LIMIT 3", true),
            ("format-block", "SELECT printf('%02d',length(a)),id FROM t INDEXED BY ixlen ORDER BY length(a),id+1 DESC", true),
            ("null", "SELECT length(a) IS NULL,typeof(length(a)) FROM t INDEXED BY ixlen ORDER BY length(a),id", true),
            ("filter", "SELECT length(a),id FROM t INDEXED BY ixlen WHERE length(a)>1 ORDER BY length(a),id", true),
            ("bound", "SELECT length(a),id FROM t INDEXED BY ixlen WHERE length(a)>=?1 ORDER BY length(a),id", true),
            ("inner", "SELECT q.k,substr(t.a,2,2) FROM q JOIN t INDEXED BY ixsub ON substr(t.a,2,2)=q.k ORDER BY q.k,t.id", true),
            ("left", "SELECT q.k,substr(t.a,2,2) FROM q LEFT JOIN t INDEXED BY ixsub ON substr(t.a,2,2)=q.k ORDER BY q.k,t.id", false),
            ("json-sum", "SELECT sum(j->>'x') FROM t WHERE c=5", true),
            ("json-extract-sum", "SELECT sum(json_extract(j,'$.x')) FROM t INDEXED BY ixextract", true),
            ("json-case", "SELECT c,sum(1),sum(CASE WHEN j->>'x'=1 THEN b END) FROM t INDEXED BY ixmix", true),
            ("json-min", "SELECT min(j->>'x') FROM t INDEXED BY ixjson WHERE c=5", true),
            ("distinct", "SELECT DISTINCT length(a) FROM t INDEXED BY ixlen ORDER BY length(a)", false),
            ("real", "SELECT b+0.5,typeof(b+0.5) FROM t INDEXED BY ixreal ORDER BY b+0.5,id", true),
            ("collation", "SELECT lower(a) COLLATE binary FROM t INDEXED BY ixlower ORDER BY lower(a) COLLATE binary,id", false),
            ("not-same", "SELECT length(a||'') FROM t INDEXED BY ixlen ORDER BY id", false),
            ("uncovered", "SELECT a,length(a) FROM t INDEXED BY ixlen ORDER BY id", false)
        ];
        foreach (var mode in new[] { Durability.Normal, Durability.Full })
        foreach (var item in cases)
            yield return new TestCaseData(item.Sql, item.Covering, mode).SetName($"M19StoredIndex[{item.Name}:{mode}]");
    }

    [TestCaseSource(nameof(Cases))]
    public void StoredExpressionProjectionRetainsTypesOrderAndReset(string sql, bool covering, Durability mode)
    {
        WithDatabases(mode, (db, native) =>
        {
            const string setup = "CREATE TABLE t(id INTEGER PRIMARY KEY,a TEXT,b REAL,c INT,d INT,j TEXT);" +
                "INSERT INTO t VALUES(1,'ABC',2,5,3,'{\"x\":1}'),(2,'abC',3.5,5,4,'{\"x\":2}')," +
                "(3,NULL,NULL,5,5,'{}'),(4,'a',4,6,6,'{\"x\":null}'),(5,'ABCDE',5,5,7,'{\"x\":1}');" +
                "CREATE INDEX ixlen ON t(length(a));CREATE INDEX ixsub ON t(substr(a,2,2));" +
                "CREATE INDEX ixjson ON t(c,j->>'x');CREATE INDEX ixmix ON t(d,c,j->>'x',b);" +
                "CREATE INDEX ixextract ON t(json_extract(j,'$.x'));" +
                "CREATE INDEX ixreal ON t(b+0.5);CREATE INDEX ixlower ON t(lower(a) COLLATE nocase);" +
                "CREATE TABLE q(k);INSERT INTO q VALUES('BC'),('bC'),('missing')";
            Both(setup);
            var parameters = new Dictionary<string, object>();
            if (sql.Contains("?1", StringComparison.Ordinal)) parameters["?1"] = 2L;
            using var statement = db.Prepare(sql).Statement!;
            Assert.That(statement, Is.Not.Null, db.LastError?.Message);
            if (parameters.Count != 0) statement.Bind(1, 2L);
            string nativePlan = string.Join('\n', Query(native, "EXPLAIN QUERY PLAN " + sql, parameters).Select(r => r[3].ToValue()));
            string managedPlan = string.Join('\n', statement.GetQueryPlan().Select(p => p.Detail));
            Assert.That(nativePlan.Contains("COVERING INDEX"), Is.EqualTo(covering), nativePlan);
            Assert.That(managedPlan.Contains("COVERING INDEX"), Is.EqualTo(covering), managedPlan);
            for (int pass = 0; pass < 3; pass++)
            {
                Compare.Rows(Query(native, sql, parameters), Read(statement), "ordered");
                Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
                if (pass == 0) Both("SAVEPOINT s;INSERT INTO t VALUES(9,'new',9,5,9,'{\"x\":3}')");
                if (pass == 1) Both("ROLLBACK TO s;RELEASE s");
            }
            Compare.Rows(Query(native, "PRAGMA integrity_check"), db.Query("PRAGMA integrity_check").Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered");
            void Both(string text) { Execute(native, text); db.Execute(text); }
        });
    }

    [TestCase(Durability.Normal)]
    [TestCase(Durability.Full)]
    public void IndexedDeterministicFunctionIsNotReinvokedForProjection(Durability mode)
    {
        WithDatabases(mode, (db, native) =>
        {
            int nativeCalls = 0, managedCalls = 0;
            native.CreateFunction("observed", (long value) => { nativeCalls++; return value * 2; }, isDeterministic: true);
            using var registration = db.RegisterScalar("observed", 1,
                (context, args) => { managedCalls++; context.SetResult(args[0].Integer * 2); }, FunctionFlags.Deterministic);
            const string setup = "CREATE TABLE t(a);INSERT INTO t VALUES(1),(2),(3);CREATE INDEX ix ON t(observed(a))";
            Execute(native, setup); db.Execute(setup);
            const string sql = "SELECT observed(a),observed(a)+1 FROM t INDEXED BY ix ORDER BY observed(a)";
            using var statement = db.Prepare(sql).Statement!;
            for (int pass = 0; pass < 2; pass++)
            {
                nativeCalls = managedCalls = 0;
                Compare.Rows(Query(native, sql), Read(statement), "ordered");
                Assert.That((nativeCalls, managedCalls), Is.EqualTo((0, 0)), "Read the stored index cell, not the function's source column");
                Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
            }
        });
    }

    private static IEnumerable<TestCaseData> Subtypes()
    {
        foreach (var mode in new[] { Durability.Normal, Durability.Full })
        foreach (string expression in new[] { "json(j)", "coalesce(NULL,json(j))", "ifnull(NULL,json(j))",
            "iif(1,json(j),123)", "nullif(json(j),8)", "min('~',json(j))", "max('...',json(j))",
            "json_extract(j,'$.x')", "+json_extract(j,'$.x')", "++json_extract(j,'$.x')",
            "CASE WHEN id=1 THEN json(j) END" })
            yield return new TestCaseData(expression, mode).SetName($"M19StoredIndexSubtype[{expression}:{mode}]");
    }

    [TestCaseSource(nameof(Subtypes))]
    public void ScalarArgumentsRetainSubtypesThatCannotBeStoredInAnIndex(string expression, Durability mode)
    {
        WithDatabases(mode, (db, native) =>
        {
            string setup = "CREATE TABLE t(id INTEGER PRIMARY KEY,j TEXT);" +
                "INSERT INTO t VALUES(1,'{\"b\":5,\"x\":[1,2]}');CREATE INDEX ix ON t(" + expression + ")";
            Execute(native, setup); db.Execute(setup);
            string sql = "SELECT json_array(" + expression + ") FROM t INDEXED BY ix";
            Compare.Rows(Query(native, sql), db.Query(sql).Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered");
        });
    }

    [TestCase(Durability.Normal)]
    [TestCase(Durability.Full)]
    public void StoredExpressionBindingsReprepareAcrossIndexDropAndRecreation(Durability mode)
    {
        WithDatabases(mode, (db, native) =>
        {
            Both("CREATE TABLE t(id INTEGER PRIMARY KEY,a TEXT);INSERT INTO t VALUES(1,'a'),(2,'abc'),(3,NULL);CREATE INDEX ix ON t(length(a))");
            const string sql = "SELECT length(a),id FROM t WHERE length(a)>=?1 ORDER BY length(a),id";
            using var statement = db.Prepare(sql).Statement!;
            foreach (bool indexed in new[] { true, false, true })
            {
                foreach (object? value in new object?[] { 1L, 3L, "2", null, 9L })
                {
                    if (value is long number) statement.Bind(1, number);
                    else if (value is string text) statement.BindText(1, text);
                    else statement.BindNull(1);
                    Compare.Rows(Query(native, sql, new Dictionary<string, object> { ["?1"] = value ?? DBNull.Value }), Read(statement), "ordered");
                    Assert.That(statement.GetQueryPlan().Any(p => p.Detail.Contains("COVERING INDEX")), Is.EqualTo(indexed));
                    Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
                }
                Both(indexed ? "DROP INDEX ix" : "CREATE INDEX ix ON t(length(a))");
            }
            void Both(string text) { Execute(native, text); db.Execute(text); }
        });
    }

    [TestCase(Durability.Normal)]
    [TestCase(Durability.Full)]
    public void AlternativeExpressionIndexesRetainTheirSharedResidualAndProjection(Durability mode)
    {
        WithDatabases(mode, (db, native) =>
        {
            const string setup = "CREATE TABLE t(id INTEGER PRIMARY KEY,a TEXT,b INT);" +
                "WITH RECURSIVE n(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<1000) " +
                "INSERT INTO t SELECT x,printf('%d',x),x FROM n;" +
                "CREATE INDEX ia ON t(length(a),b*2);CREATE INDEX ib ON t(b*2,length(a))";
            Execute(native, setup); db.Execute(setup);
            const string sql = "SELECT id,length(a),b*2 FROM t WHERE length(a)=?1 OR b*2=?2 ORDER BY id";
            using var statement = db.Prepare(sql).Statement!;
            foreach (var (length, doubled) in new[] { (1L, 20L), (3L, 18L), (9L, 4L) })
            {
                statement.Bind(1, length); statement.Bind(2, doubled);
                Compare.Rows(Query(native, sql, new Dictionary<string, object> { ["?1"] = length, ["?2"] = doubled }), Read(statement), "ordered");
                Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
            }
        });
    }

    [TestCase(Durability.Normal)]
    [TestCase(Durability.Full)]
    public void MutationCandidatesRetainColumnsForTheirOriginalResidual(Durability mode)
    {
        WithDatabases(mode, (db, native) =>
        {
            Both("CREATE TABLE t(a,b,c);CREATE INDEX ix ON t(a IN(0,1));INSERT INTO t VALUES(0,1,2),(2,3,4),(5,6,7)");
            foreach (string sql in new[] { "UPDATE t SET b=99 WHERE (a IN(0,1))=0",
                "UPDATE t INDEXED BY ix SET b=88 WHERE (a IN(0,1))=1",
                "UPDATE t SET c=c+1 WHERE (a IN(0,1))=0 OR (a IN(0,1))=1",
                "DELETE FROM t INDEXED BY ix WHERE (a IN(0,1))=1" })
            {
                Both("SAVEPOINT s"); Both(sql);
                Check("SELECT rowid,* FROM t ORDER BY rowid");
                Check("SELECT changes(),total_changes(),last_insert_rowid()");
                Both("ROLLBACK TO s;RELEASE s");
                Check("SELECT rowid,* FROM t ORDER BY rowid");
            }
            Check("PRAGMA integrity_check");
            void Both(string text) { Execute(native, text); db.Execute(text); }
            void Check(string text) => Compare.Rows(Query(native, text), db.Query(text).Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered");
        });
    }
}
