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
internal sealed class M19FixedOrderTests
{
    private static IEnumerable<TestCaseData> Cases()
    {
        (string Name, string Sql, bool Temporary)[] cases =
        [
            ("distinct-abc", "SELECT DISTINCT a,b,c FROM t WHERE a=0", false),
            ("distinct-acb", "SELECT DISTINCT a,c,b FROM t WHERE a=0", false),
            ("distinct-bac", "SELECT DISTINCT b,a,c FROM t WHERE a=0", false),
            ("distinct-bca", "SELECT DISTINCT b,c,a FROM t WHERE a=0", false),
            ("distinct-cab", "SELECT DISTINCT c,a,b FROM t WHERE a=0", false),
            ("distinct-cba", "SELECT DISTINCT c,b,a FROM t WHERE a=0", false),
            ("distinct-collation-filter", "SELECT DISTINCT a,c,b FROM t WHERE a='xyz' COLLATE nocase", true),
            ("distinct-collation-result", "SELECT DISTINCT a COLLATE nocase,c,b FROM t WHERE a='xyz'", true),
            ("distinct-collation-agrees", "SELECT DISTINCT a COLLATE nocase,c,b FROM t WHERE a='xyz' COLLATE nocase", false),
            ("distinct-unary", "SELECT DISTINCT c,b,a FROM t WHERE +a=0", true),
            ("order-first", "SELECT * FROM t WHERE a=0 ORDER BY a,b,c", false),
            ("order-middle", "SELECT * FROM t WHERE a=0 ORDER BY b,a,c", false),
            ("order-last", "SELECT * FROM t WHERE a=0 ORDER BY b,c,a", false),
            ("order-is-null", "SELECT * FROM t WHERE a IS NULL ORDER BY b,a,c", false),
            ("order-unary", "SELECT * FROM t WHERE +a=0 ORDER BY a,b,c", true),
            ("order-wrong-key", "SELECT * FROM t WHERE a=0 ORDER BY a,c,b", true),
            ("order-collation", "SELECT * FROM t WHERE a='xyz' COLLATE nocase ORDER BY a,b,c", true),
            ("order-in", "SELECT * FROM t WHERE a IN(0,1) ORDER BY a,b,c", true),
            ("rowid-suffix", "SELECT a FROM r WHERE b=2 AND c=3 ORDER BY d DESC,e DESC,b,c,a DESC", false),
            ("primary-key-suffix", "SELECT a FROM w WHERE b=2 AND c=3 ORDER BY d DESC,e DESC,b,c,a DESC", false),
            ("join-equality", "SELECT e FROM p,q WHERE p.id=1 AND d=b ORDER BY d,e", false),
            ("join-suffix", "SELECT e FROM p,q WHERE p.id=1 AND d=b ORDER BY e", false),
            ("join-cross", "SELECT e,b FROM p,q WHERE p.id=1 ORDER BY d,e", false),
            ("join-many-outer", "SELECT e,b FROM p CROSS JOIN q ORDER BY d,e", true),
            ("join-in-outer", "SELECT e,b FROM p CROSS JOIN q WHERE p.id IN(1,2) ORDER BY d,e", true),
            ("join-nullable-unique", "SELECT e,b FROM n CROSS JOIN q WHERE n.k IS NULL ORDER BY d,e", true),
            ("join-affinity", "SELECT t.a FROM p CROSS JOIN t WHERE p.id=1 AND p.id=t.a ORDER BY t.a", true)
        ];
        foreach (var mode in new[] { Durability.Normal, Durability.Full })
        foreach (var item in cases)
            yield return new TestCaseData(item.Sql, item.Temporary, mode).SetName($"M19FixedOrder[{item.Name}:{mode}]");
    }

    [TestCaseSource(nameof(Cases))]
    public void ConstantColumnsAndSingletonLoopsPreserveNativeOrdering(string sql, bool temporary, Durability mode)
    {
        WithDatabases(mode, (db, native) =>
        {
            Both("CREATE TABLE t(a,b,c);CREATE INDEX tbc ON t(b,c);" +
                "INSERT INTO t VALUES(0,2,4),(0,1,5),(0,2,4),(0,1,3),(1,1,1)," +
                "('xyz',2,4),('XYZ',1,3),('xyz',1,3),('1',3,1),(' 1',2,2),(NULL,3,1),(NULL,1,2);" +
                "CREATE TABLE r(a INTEGER PRIMARY KEY,b,c,d,e,f);CREATE INDEX rbcde ON r(b,c,d,e);" +
                "INSERT INTO r VALUES(1,2,3,4,5,0),(2,2,3,4,5,0),(3,2,3,4,2,0),(4,2,3,7,8,0),(5,3,3,9,9,0);" +
                "CREATE TABLE w(a INTEGER PRIMARY KEY,b,c,d,e,f) WITHOUT ROWID;CREATE INDEX wbcde ON w(b,c,d,e);" +
                "INSERT INTO w SELECT * FROM r;" +
                "CREATE TABLE p(id INTEGER PRIMARY KEY,b);INSERT INTO p VALUES(1,11),(2,22);" +
                "CREATE TABLE q(d,e,UNIQUE(d,e));INSERT INTO q VALUES(10,'ten'),(11,'eleven'),(12,'twelve'),(11,'oneteen');" +
                "CREATE TABLE n(k UNIQUE,b);INSERT INTO n VALUES(NULL,11),(NULL,22)");
            bool ordered = sql.Contains("ORDER BY", StringComparison.Ordinal);
            using var statement = db.Prepare(sql).Statement!;
            Assert.That(statement, Is.Not.Null, db.LastError?.Message);
            string nativePlan = string.Join('\n', Query(native, "EXPLAIN QUERY PLAN " + sql).Select(r => r[3].ToValue()));
            string managedPlan = string.Join('\n', statement.GetQueryPlan().Select(p => p.Detail));
            Assert.That(nativePlan.Contains("B-TREE"), Is.EqualTo(temporary), nativePlan);
            Assert.That(managedPlan.Contains("B-TREE"), Is.EqualTo(temporary), managedPlan);
            for (int repeat = 0; repeat < 3; repeat++)
            {
                Compare.Rows(Query(native, sql), Read(statement), ordered ? "ordered" : "multiset");
                if (ordered) Assert.That(statement.GetStatus(StatementStatus.Sorts, reset: true), temporary ? Is.GreaterThan(0) : Is.Zero);
                Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
                if (repeat == 0) Both("SAVEPOINT s;INSERT INTO t VALUES(0,1,2);INSERT INTO q VALUES(11,'another')");
                if (repeat == 1) Both("ROLLBACK TO s;RELEASE s");
            }
            Compare.Rows(Query(native, "PRAGMA integrity_check"), db.Query("PRAGMA integrity_check").Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered");
            void Both(string text) { Execute(native, text); db.Execute(text); }
        });
    }

    [TestCase(Durability.Normal)]
    [TestCase(Durability.Full)]
    public void BoundConstantOrdersResetAcrossTypesAndReprepareAfterIndexChanges(Durability mode)
    {
        WithDatabases(mode, (db, native) =>
        {
            Both("CREATE TABLE t(a,b,c);CREATE INDEX tbc ON t(b,c);" +
                "INSERT INTO t VALUES(1,3,1),(1,1,2),('1',2,3),('1',1,4),(NULL,4,5),(NULL,2,6)");
            const string sql = "SELECT a,b,c FROM t WHERE a IS ?1 ORDER BY b,a,c";
            using var statement = db.Prepare(sql).Statement!;
            using var command = native.CreateCommand();
            command.CommandText = sql;
            var parameter = command.Parameters.AddWithValue("?1", DBNull.Value);
            foreach (bool indexed in new[] { true, false, true })
            {
                foreach (object? value in new object?[] { 1L, "1", null, "missing" })
                {
                    parameter.Value = value ?? DBNull.Value;
                    ResultCode bound = value switch
                    {
                        long integer => statement.Bind(1, integer),
                        string text => statement.BindText(1, text),
                        _ => statement.BindNull(1)
                    };
                    Assert.That(bound, Is.EqualTo(ResultCode.Ok));
                    List<Cell[]> expected = [];
                    using (var reader = command.ExecuteReader())
                        while (reader.Read()) expected.Add(Enumerable.Range(0, reader.FieldCount).Select(i => Cell.From(reader.GetValue(i))).ToArray());
                    Compare.Rows(expected.ToArray(), Read(statement), "ordered");
                    if (indexed) Assert.That(statement.GetStatus(StatementStatus.Sorts, reset: true), Is.Zero);
                    else statement.GetStatus(StatementStatus.Sorts, reset: true);
                    Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
                }
                Both(indexed ? "DROP INDEX tbc" : "CREATE INDEX tbc ON t(b,c)");
            }
            void Both(string text) { Execute(native, text); db.Execute(text); }
        });
    }
}
