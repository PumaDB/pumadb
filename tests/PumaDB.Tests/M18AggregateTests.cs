using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Tests.Native;

namespace PumaDB.Tests;

public sealed class M18AggregateTests
{
    [TestCase("ASC", 1024)]
    [TestCase("DESC", 1024)]
    [TestCase("ASC", 65536)]
    public void CoveringOperandsKeepNumericRulesAndCorrelatedFallback(string direction, int budget)
    {
        using var db = Database.Open(":memory:", new() { QueryMemoryBytes = budget, Storage = new() { CachePages = 1 } });
        using var native = new NativeDatabase();
        string setup = "CREATE TABLE t(id INTEGER PRIMARY KEY,k,v,p,s TEXT COLLATE NOCASE);" +
            $"CREATE INDEX ti ON t(k {direction},v,p,s);" +
            "INSERT INTO t VALUES(1,1,10,.25,'a'),(2,1,NULL,.25,'A'),(3,2,3.5,.25,'b')," +
            "(4,2,'7',.25,'B'),(5,3,'bad',.25,'c'),(6,3,x'3132',.25,'C');" +
            "CREATE TABLE u(k);INSERT INTO u VALUES(1),(2),(3),(99),(NULL);";
        db.Execute(setup);
        native.Execute(setup);
        foreach (string sql in new[]
        {
            "SELECT count(*),count(v),sum(v),total(v),avg(v) FROM t INDEXED BY ti",
            $"SELECT k,count(v),sum(v),total(v),avg(v) FROM t INDEXED BY ti GROUP BY k ORDER BY k {direction}",
            "SELECT count(*) FILTER(WHERE v IS NULL),sum(v+1) FILTER(WHERE k<3) FROM t INDEXED BY ti WHERE k>=1",
            // NOCASE-equivalent representatives may differ in spelling when
            // the planner chooses a different scan. Normalize that output.
            "SELECT lower(s),sum(v),count(DISTINCT v),group_concat(v ORDER BY id) FROM t GROUP BY s ORDER BY lower(s)",
            "SELECT median(CAST(v AS REAL)),percentile_cont(CAST(v AS REAL),p) FROM t INDEXED BY ti WHERE k=2",
            // The index cannot supply u.k. Rebinding that operand must leave
            // the ordinary correlated path and its private state intact.
            "SELECT u.k,(SELECT sum(t.v+u.k) FROM t INDEXED BY ti WHERE t.k=u.k) FROM u ORDER BY u.rowid",
            "SELECT u.k,(SELECT count(*),sum(v) FROM t INDEXED BY ti WHERE t.k=u.k) FROM u",
            "SELECT u.k,(SELECT percentile_cont(CAST(t.v AS REAL),.25+u.k*.01) FROM t INDEXED BY ti WHERE t.k=u.k) FROM u ORDER BY u.rowid"
        })
            M18PlanningTests.Compare(db, native, sql);
    }

    [TestCase("9223372036854775807,1")]
    [TestCase("-9223372036854775808,-1")]
    [TestCase("9223372036854775807,1,0.5")]
    [TestCase("'9223372036854775807','1'")]
    [TestCase("1e999,-1e999")]
    public void NumericOverflowAndApproximationMatchNative(string values)
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeDatabase();
        string setup = "CREATE TABLE t(id INTEGER PRIMARY KEY,v);CREATE INDEX ti ON t(v);INSERT INTO t(v) VALUES(" +
            values.Replace(",", "),(") + ")";
        db.Execute(setup);
        native.Execute(setup);
        foreach (string access in new[] { "NOT INDEXED", "INDEXED BY ti" })
        foreach (string function in new[] { "sum", "total", "avg" })
            M18PlanningTests.Compare(db, native, $"SELECT {function}(v) FROM t {access}");
    }
}
