extern alias Native;

using NativeConnection = Native::Microsoft.Data.Sqlite.SqliteConnection;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.SqliteParity;
using static PumaDB.SqliteParityTests.M19PlanAssertions;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19ReturningMetadataTests
{
    [Test]
    public void ImmediateForeignKeysFailBeforeReturningRowsButDeferredKeysKeepTheirBoundary(
        [Values("INSERT INTO c VALUES(2,123) RETURNING id", "UPDATE c SET parent=123 RETURNING id", "DELETE FROM p RETURNING id")] string sql,
        [Values(false, true)] bool deferred, [Values(false, true)] bool transaction)
    {
        using var managed = Database.Open(":memory:");
        using var native = new NativeConnection("Data Source=:memory:"); native.Open();
        string setup = "PRAGMA foreign_keys=ON;CREATE TABLE p(id PRIMARY KEY);CREATE TABLE c(id INTEGER PRIMARY KEY,parent REFERENCES p(id)" +
            (deferred ? " DEFERRABLE INITIALLY DEFERRED" : "") + ");INSERT INTO p VALUES(1);INSERT INTO c VALUES(1,1);" +
            (transaction ? "BEGIN" : "");
        managed.Execute(setup); Execute(native, setup);
        Assert.That(SQLitePCL.raw.sqlite3_prepare_v2(native.Handle!, sql, out var prepared), Is.Zero);
        using (prepared)
        using (var statement = managed.Prepare(sql).Statement!)
        {
            int nativeFirst = SQLitePCL.raw.sqlite3_step(prepared) & 255;
            int managedFirst = (int)statement.Step() & 255;
            Assert.That(nativeFirst, Is.EqualTo(deferred ? 100 : 19));
            Assert.That(managedFirst, Is.EqualTo(nativeFirst));
            if (deferred)
            {
                int nativeEnd = SQLitePCL.raw.sqlite3_step(prepared) & 255;
                Assert.That(nativeEnd, Is.EqualTo(transaction ? 101 : 19));
                Assert.That((int)statement.Step() & 255, Is.EqualTo(nativeEnd));
            }
        }
        Compare.Rows(Query(native, "SELECT * FROM c ORDER BY id"), managed.Query("SELECT * FROM c ORDER BY id").Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered");
        Compare.Rows(Query(native, "SELECT changes(),total_changes(),last_insert_rowid()"),
            managed.Query("SELECT changes(),total_changes(),last_insert_rowid()").Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered");
        if (transaction) { managed.Execute("ROLLBACK"); Execute(native, "ROLLBACK"); }
    }

    [TestCase("sqlite_schema", "sqlite_schema")]
    [TestCase("sqlite_master", "sqlite_master")]
    [TestCase("sqlite_schema", "sqlite_master")]
    [TestCase("sqlite_temp_schema", "sqlite_temp_schema")]
    [TestCase("sqlite_temp_master", "sqlite_temp_master")]
    [TestCase("sqlite_temp_master", "sqlite_temp_schema")]
    public void WritableSchemaReturningResolvesTheNativeCatalogAliases(string target, string qualifier)
    {
        // returning1-21.0/21.1, plus legacy spelling companions. Roll back
        // the deliberately invalid catalog record before refreshing schema.
        var scenario = new Scenario("m19-catalog-returning-" + target + qualifier, [
            new("CREATE TEMP TABLE temp_seed(x);PRAGMA writable_schema=ON;BEGIN", "nonquery"),
            new($"INSERT INTO {target} DEFAULT VALUES RETURNING {qualifier}.name"),
            new("ROLLBACK;PRAGMA writable_schema=OFF", "nonquery"), new("PRAGMA integrity_check")]);
        var response = Run(scenario);
        foreach (var result in new[] { response.Native!, response.Puma! })
            Compare.Rows([[Cell.From(null)]], result.Observations[1].Results[0].Rows, "ordered");
    }

    [TestCase("fts4")]
    [TestCase("fts5")]
    public void VirtualInsertReturningStarOmitsOnlyVirtualHiddenColumns(string module)
    {
        var scenario = new Scenario("m19-virtual-returning-star-" + module, [
            new($"CREATE VIRTUAL TABLE ft USING {module}(content)", "nonquery"),
            new("INSERT INTO ft VALUES('hello world') RETURNING *,content AS duplicate"),
            new("INSERT INTO ft VALUES('second') RETURNING content AS before,*,content AS after"),
            new("SELECT content FROM ft ORDER BY rowid"),
            new("CREATE TABLE t(a INTEGER,b AS(a+1),c AS(a+2) STORED)", "nonquery"),
            new("INSERT INTO t(a) VALUES(7) RETURNING *,b AS duplicate")]);
        var response = Run(scenario);
        foreach (var result in new[] { response.Native!, response.Puma! })
        {
            Assert.That(result.Observations[1].Results[0].Columns, Is.EqualTo(new[] { "content", "duplicate" }));
            Compare.Rows([[Cell.From("hello world"), Cell.From("hello world")]], result.Observations[1].Results[0].Rows, "ordered");
            Assert.That(result.Observations[2].Results[0].Columns, Is.EqualTo(new[] { "before", "content", "after" }));
            Compare.Rows([[Cell.From(7L), Cell.From(8L), Cell.From(9L), Cell.From(8L)]], result.Observations[5].Results[0].Rows, "ordered");
        }
    }

    private static Response Run(Scenario scenario)
    {
        using var worker = new WorkerClient();
        var response = worker.Run(scenario);
        Assert.That(response.Failure, Is.Null);
        Compare.Runs(scenario, response.Native!, response.Puma!);
        foreach (var result in new[] { response.Native!, response.Puma! })
            Assert.That(result.Observations.All(o => o.Error is null), Is.True);
        return response;
    }
}
