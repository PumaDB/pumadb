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
internal sealed class M19PredicateOrderTests
{
    [TestCase(Durability.Normal), TestCase(Durability.Full)]
    public void IndexedRestrictionsRunBeforeTableRestrictionsWithoutRepeatingCallbacks(Durability mode)
    {
        WithDatabases(mode, (db, native) =>
        {
            Both("CREATE TABLE t(a INTEGER PRIMARY KEY,b,c REAL);INSERT INTO t VALUES(1,'one',1),(2,'two',2),(3,NULL,NULL),(4,'four','text')");
            var managedCalls = new List<Cell>(); var nativeCalls = new List<Cell>(); long accepted = 0;
            using var function = db.RegisterScalar("f", 1, (context, args) => { managedCalls.Add(CellValue(args[0])); context.SetResult(accepted); });
            native.CreateFunction("f", (object? value) => { nativeCalls.Add(Cell.From(value)); return accepted; });
            foreach (string index in new[] { "c", "b" })
            {
                Both($"CREATE INDEX ix ON t(a,{index})");
                foreach (string predicate in new[] { "f(b) AND f(c)", "f(c) AND f(b)", "f(c) OR f(b)" })
                foreach (long result in new long[] { 0, 1 })
                {
                    accepted = result;
                    string sql = "SELECT a,b,c FROM t INDEXED BY ix WHERE a=?1 AND " + (predicate.Contains(" OR ") ? "(" + predicate + ")" : predicate);
                    using var statement = db.Prepare(sql).Statement!;
                    foreach (long key in new long[] { 1, 3, 4, 2, 99, 1 })
                    {
                        nativeCalls.Clear(); managedCalls.Clear(); statement.Bind(1, key);
                        Compare.Rows(Query(native, sql, new Dictionary<string, object> { ["?1"] = key }), Read(statement), "ordered");
                        Compare.Rows([nativeCalls.ToArray()], [managedCalls.ToArray()], "ordered", "Exact original evaluation order, storage classes and callback multiplicity");
                        Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
                    }
                }
                Both("DROP INDEX ix");
            }
            void Both(string sql) { Execute(native, sql); db.Execute(sql); }
        });
    }

    [TestCase(Durability.Normal), TestCase(Durability.Full)]
    public void SimpleRestrictionsPrecedeCorrelatedSubqueries(Durability mode)
    {
        WithDatabases(mode, (db, native) =>
        {
            const string setup = "CREATE TABLE u1(a,b,c);CREATE TABLE u2(x,y,z);INSERT INTO u1 VALUES('a1','b1','c1');INSERT INTO u2 VALUES('a1','b1','c1')";
            Execute(native, setup); db.Execute(setup);
            var nativeCalls = new List<string>(); var managedCalls = new List<string>();
            native.CreateFunction("f", (string value) => { nativeCalls.Add(value); return 0L; });
            using var function = db.RegisterScalar("f", 1, (context, args) => { managedCalls.Add(args[0].GetText()); context.SetResult(0L); });
            foreach (string sql in new[]
            {
                "SELECT * FROM u1 WHERE f('one')=123 AND 123=(SELECT x FROM u2 WHERE x=a AND f('two'))",
                "SELECT * FROM u1 WHERE 123=(SELECT x FROM u2 WHERE x=a AND f('two')) AND f('three')=123",
                "SELECT * FROM u1 WHERE EXISTS(SELECT x FROM u2 WHERE x=a AND f('two')) AND f('three')=123",
                "SELECT * FROM u1 WHERE a IN(SELECT x FROM u2 WHERE x=a AND f('two')) AND f('three')=123"
            })
            {
                using var statement = db.Prepare(sql).Statement!;
                for (int run = 0; run != 2; run++)
                {
                    nativeCalls.Clear(); managedCalls.Clear();
                    Compare.Rows(Query(native, sql), Read(statement), "ordered");
                    Assert.That(managedCalls, Is.EqualTo(nativeCalls));
                    Assert.That(managedCalls.Count, Is.EqualTo(1));
                    Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
                }
            }
        });
    }
}
