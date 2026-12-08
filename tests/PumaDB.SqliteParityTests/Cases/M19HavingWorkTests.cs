extern alias Native;

using NativeConnection = Native::Microsoft.Data.Sqlite.SqliteConnection;
using PumaDB.Api;
using PumaDB.SqliteParity;
using static PumaDB.SqliteParityTests.M19PlanAssertions;
using static PumaDB.SqliteParityTests.M19CteMaterializationPlanTests;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19HavingWorkTests
{
    [TestCase("a", "a=?1")]
    [TestCase("a COLLATE binary", "a=?1")]
    [TestCase("a+1", "a+1=?1")]
    public void BinaryGroupFiltersRunBeforeAggregateArguments(string group, string having)
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeConnection("Data Source=:memory:"); native.Open();
        int nativeCalls = 0, managedCalls = 0;
        native.CreateFunction("observe", (long x) => { nativeCalls++; return x; });
        using var callback = db.RegisterScalar("observe", 1, (context, args) => { managedCalls++; context.SetResult(args[0]); });
        const string setup = "CREATE TABLE t(a,b);CREATE INDEX ta ON t(a);" +
            "WITH RECURSIVE n(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<1024) INSERT INTO t SELECT x%16,x FROM n";
        db.Execute(setup); Execute(native, setup);
        string sql = $"SELECT {group},sum(observe(b)) FROM t GROUP BY {group} HAVING {having} AND sum(b)>0";
        using var statement = db.Prepare(sql).Statement!;
        using var command = native.CreateCommand(); command.CommandText = sql;
        var parameter = command.Parameters.AddWithValue("?1", 7L);
        foreach (long key in new[] { 7L, 9L, 40L, 7L })
        {
            managedCalls = nativeCalls = 0; statement.Reset(); statement.Bind(1, key); parameter.Value = key;
            var expected = new List<Cell[]>();
            using (var reader = command.ExecuteReader()) while (reader.Read()) expected.Add([Cell.From(reader.GetValue(0)), Cell.From(reader.GetValue(1))]);
            Compare.Rows(expected.ToArray(), Read(statement), "ordered");
            Assert.That(nativeCalls, Is.EqualTo(key == 40 ? 0 : 64));
            Assert.That(managedCalls, Is.EqualTo(nativeCalls), "Only the surviving group may evaluate aggregate arguments");
        }
    }

    [TestCase("NOCASE")]
    [TestCase("RTRIM")]
    public void NonBinaryGroupsKeepHavingAfterGrouping(string collation)
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeConnection("Data Source=:memory:"); native.Open();
        string setup = "CREATE TABLE t(a,b);INSERT INTO t VALUES('A',1),('" + (collation == "NOCASE" ? "a" : "A ") + "',2),('B',3)";
        db.Execute(setup); Execute(native, setup);
        string sql = $"SELECT a,sum(b) FROM t GROUP BY a COLLATE {collation} HAVING a='A'";
        var expected = Query(native, sql);
        Compare.Rows([[Cell.From("A"),Cell.From(3L)]], expected, "ordered");
        Compare.Rows(expected, db.Query(sql).Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered");
    }

    [Test]
    public void VolatileHavingRunsOncePerGroupAndEmptyGlobalAggregatesKeepTheirRow()
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeConnection("Data Source=:memory:"); native.Open();
        int managedCalls = 0, nativeCalls = 0;
        using var callback = db.RegisterScalar("nondeter", 1, (context, args) => context.SetResult(PumaDB.Values.SqlValue.FromInteger(++managedCalls % 2)));
        native.CreateFunction("nondeter", (long x) => ++nativeCalls % 2);
        const string setup = "CREATE TABLE t(a,b);INSERT INTO t VALUES(1,1),(1,2),(1,3),(2,1),(2,2),(2,3)";
        db.Execute(setup); Execute(native, setup);
        const string sql = "SELECT a,sum(b) FROM t GROUP BY a HAVING nondeter(a)";
        Compare.Rows(Query(native, sql), db.Query(sql).Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered");
        Assert.That(nativeCalls, Is.EqualTo(2)); Assert.That(managedCalls, Is.EqualTo(nativeCalls));
        db.Execute("DELETE FROM t"); Execute(native, "DELETE FROM t");
        foreach (string query in new[] { "SELECT count(*) FROM t HAVING 1", "SELECT count(*) FROM t HAVING 0", "SELECT count(*) FROM t GROUP BY a HAVING 1" })
            Compare.Rows(Query(native, query), db.Query(query).Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered");
    }
}
