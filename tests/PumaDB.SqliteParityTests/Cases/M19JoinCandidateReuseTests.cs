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
internal sealed class M19JoinCandidateReuseTests
{
    [Test]
    public void CandidateReuseRetainsWholePredicateDependencies(
        [Values("star", "expression", "or", "vector", "correlated")] string shape,
        [Values(false, true)] bool reverse,
        [Values(Durability.Normal, Durability.Full)] Durability mode)
    {
        WithDatabases(mode, (db, native) =>
        {
            foreach (string table in new[] { "a", "b", "c", "d", "e" })
                Both($"CREATE TABLE {table}(id INTEGER PRIMARY KEY,k INT,v TEXT);" +
                    $"INSERT INTO {table} VALUES(1,1,'one'),(2,1,'dup'),(3,2,'two'),(4,NULL,'null');" +
                    $"CREATE INDEX {table}k ON {table}(k)");
            Both("ANALYZE");
            string predicate = shape switch
            {
                "star" => "a.k=b.k AND a.k=c.k AND a.k=d.k AND a.k=e.k",
                "expression" => "a.k=b.k AND a.k=c.k AND d.k=b.k+c.k-1 AND e.k=d.k",
                "or" => "a.k=b.k AND a.k=c.k AND (d.k=b.k OR d.k=e.k) AND e.id=1",
                "vector" => "a.k=b.k AND (b.k,c.k)=(d.k,e.k)",
                _ => "a.k=b.k AND a.k=c.k AND d.k=e.k AND EXISTS(SELECT 1 FROM a q WHERE q.id=d.id AND q.k=a.k)"
            };
            string sql = "SELECT a.id,b.id,c.id,d.id,e.id,a.k,b.v FROM " +
                (reverse ? "e,d,c,b,a" : "a,b,c,d,e") + " WHERE " + predicate +
                " AND a.k=?1 ORDER BY a.id,b.id,c.id,d.id,e.id";
            using var statement = db.Prepare(sql).Statement!;
            for (int pass = 0; pass < 3; pass++)
            {
                foreach (long? key in new long?[] { 1, 2, 9, null })
                {
                    if (key is { } value) statement.Bind(1, value); else statement.BindNull(1);
                    Compare.Rows(Query(native, sql, new Dictionary<string, object> { ["?1"] = (object?)key ?? DBNull.Value }),
                        Read(statement), "ordered");
                    Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
                }
                if (pass == 0) Both("SAVEPOINT s;INSERT INTO e VALUES(5,1,'added');UPDATE c SET k=2 WHERE id=1");
                if (pass == 1) Both("ROLLBACK TO s;RELEASE s;DROP INDEX dk");
            }
            void Both(string text) { Execute(native, text); db.Execute(text); }
        });
    }
}
