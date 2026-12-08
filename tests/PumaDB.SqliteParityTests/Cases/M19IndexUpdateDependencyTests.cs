extern alias Native;

using PumaDB.Api;
using PumaDB.Core;
using PumaDB.SqliteParity;
using PumaDB.Storage;
using static PumaDB.SqliteParityTests.M19PlanAssertions;
using static PumaDB.SqliteParityTests.M19UnusedJoinTests;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19IndexUpdateDependencyTests
{
    [TestCase(Durability.Normal)]
    [TestCase(Durability.Full)]
    public void OnlyAssignedIndexInputsInvokeDeterministicExpressions(Durability mode)
    {
        WithDatabases(mode, (db, native) =>
        {
            int managedCalls = 0, nativeCalls = 0;
            native.CreateFunction("refcnt", (long x) => { nativeCalls++; return x; }, isDeterministic: true);
            using var registration = db.RegisterScalar("refcnt", 1,
                (context, values) => { managedCalls++; context.SetResult(values[0]); }, FunctionFlags.Deterministic);
            const string setup = "CREATE TABLE t(id INTEGER PRIMARY KEY,a,b,c,d,e,f,g AS(a+b),h AS(g*2) STORED);" +
                "INSERT INTO t(id,a,b,c,d,e,f) VALUES(1,1,2,3,4,5,6),(2,2,3,4,5,6,7);" +
                "CREATE INDEX ix ON t(refcnt(a+b+c));CREATE INDEX ig ON t(refcnt(g));" +
                "CREATE INDEX ip ON t(refcnt(a)) WHERE d>0;CREATE INDEX ic ON t(1)";
            Both(setup);
            foreach (string sql in new[]
            {
                "UPDATE t SET e=e+1", "UPDATE t SET b=b+1", "UPDATE t SET a=a",
                "UPDATE t SET d=-d", "UPDATE t SET id=id+10", "UPDATE t SET e=e+1 WHERE id=1",
                "UPDATE t SET b=b+1 WHERE id=1"
            })
            {
                Both("SAVEPOINT s");
                nativeCalls = managedCalls = 0;
                Both(sql);
                Assert.That(managedCalls, Is.EqualTo(nativeCalls), sql);
                Check();
                Both("ROLLBACK TO s;RELEASE s"); Check();
            }
            // A schema reprepare must not reuse the previous index's input set.
            Both("DROP INDEX ix;CREATE INDEX ix ON t(refcnt(e))");
            nativeCalls = managedCalls = 0;
            Both("UPDATE t SET e=e+1");
            Assert.That((nativeCalls, managedCalls), Is.EqualTo((4, 4)));
            Check();

            void Both(string sql) { Execute(native, sql); db.Execute(sql); }
            void Check()
            {
                foreach (string sql in new[] { "SELECT * FROM t ORDER BY id", "SELECT changes(),total_changes(),last_insert_rowid()", "PRAGMA integrity_check" })
                    Compare.Rows(Query(native, sql), db.Query(sql).Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered");
            }
        });
    }

    [TestCase(false, Durability.Normal)]
    [TestCase(false, Durability.Full)]
    [TestCase(true, Durability.Normal)]
    [TestCase(true, Durability.Full)]
    public void UnaffectedUniqueAndPartialIndexesNeedNoCallbackOrKeyCheck(bool point, Durability mode)
    {
        WithDatabases(mode, (db, native) =>
        {
            int managedCalls = 0, nativeCalls = 0;
            native.CreateFunction("refcnt", (long x) => { nativeCalls++; return x; }, isDeterministic: true);
            using var registration = db.RegisterScalar("refcnt", 1,
                (context, values) => { managedCalls++; context.SetResult(values[0]); }, FunctionFlags.Deterministic);
            const string setup = "CREATE TABLE t(id INTEGER PRIMARY KEY,a,b,c);INSERT INTO t VALUES(1,1,2,3),(2,2,3,4);" +
                "CREATE UNIQUE INDEX iu ON t(refcnt(a));CREATE INDEX ip ON t(a) WHERE refcnt(b)>0";
            Execute(native, setup); db.Execute(setup);
            string sql = "UPDATE t SET c=c+1" + (point ? " WHERE id=?1" : "");
            using var statement = db.Prepare(sql).Statement!;
            for (int pass = 1; pass <= 2; pass++)
            {
                nativeCalls = managedCalls = 0;
                if (point) statement.Bind(1, (long)pass);
                using (var command = native.CreateCommand())
                {
                    command.CommandText = sql;
                    if (point) command.Parameters.AddWithValue("?1", pass);
                    command.ExecuteNonQuery();
                }
                Assert.That(statement.Step(), Is.EqualTo(ResultCode.Done), db.LastError?.Message);
                Assert.That((nativeCalls, managedCalls), Is.EqualTo((0, 0)));
                Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
                foreach (string query in new[] { "SELECT * FROM t ORDER BY id", "SELECT changes(),total_changes(),last_insert_rowid()", "PRAGMA integrity_check" })
                    Compare.Rows(Query(native, query), db.Query(query).Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered");
            }
        });
    }
}
