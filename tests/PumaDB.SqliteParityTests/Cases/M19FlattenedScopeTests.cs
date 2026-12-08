extern alias Native;

using PumaDB.Api;
using PumaDB.Core;
using PumaDB.SqliteParity;
using PumaDB.Storage;
using SQLitePCL;
using static PumaDB.SqliteParityTests.M19PlanAssertions;
using static PumaDB.SqliteParityTests.M19CteMaterializationPlanTests;
using static PumaDB.SqliteParityTests.M19UnusedJoinTests;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19FlattenedScopeTests
{
    [Test]
    public void FlatteningKeepsOtherSourcesBoundWhenBaseColumnsBecomeVisible(
        [Values(Durability.Normal, Durability.Full)] Durability mode,
        [Values] bool viewFirst,
        [Values("rowid", "_rowid_", "oid", "hidden")] string column)
    {
        WithDatabases(mode, (db, native) =>
        {
            Both("CREATE TABLE t1(x,hidden);CREATE TABLE t3(z,hidden);" +
                "INSERT INTO t1(rowid,x,hidden) VALUES(1,1,100);INSERT INTO t3(rowid,z,hidden) VALUES(3,3,30);" +
                "CREATE VIEW v1 AS SELECT x FROM t1;CREATE VIEW vr AS SELECT rowid AS r FROM t1");
            string sources = viewFirst ? "v1,t3" : "t3,v1";
            foreach (string sql in new[] {
                $"SELECT {column} FROM {sources}",
                $"SELECT {column}+0,v1.x FROM {sources} WHERE {column}>=?1 ORDER BY {column}",
                $"SELECT {column},count(*) FROM {sources} GROUP BY {column} HAVING {column}>=?1 ORDER BY {column} DESC",
                $"SELECT {column},vr.r FROM t3,vr WHERE {column}>=?1 ORDER BY {column},vr.r"
            })
            {
                var prepared = db.Prepare(sql); using var statement = prepared.Statement;
                Assert.That(prepared.Code, Is.EqualTo(ResultCode.Ok), db.LastError?.Message);
                foreach (long bound in new long[] { 0, 1000, 0 })
                {
                    var bindings = sql.Contains("?1", StringComparison.Ordinal) ? new Dictionary<string, object> { ["?1"] = bound } : null;
                    if (bindings is not null) statement!.Bind(1, bound);
                    Compare.Rows(Query(native, sql, bindings), Read(statement!), "ordered");
                    Assert.That(statement!.Reset(), Is.EqualTo(ResultCode.Ok));
                }
                Both("SAVEPOINT s;INSERT INTO t1(rowid,x,hidden) VALUES(7,7,700);INSERT INTO t3(rowid,z,hidden) VALUES(8,8,80)");
                var zero = sql.Contains("?1", StringComparison.Ordinal) ? new Dictionary<string, object> { ["?1"] = 0L } : null;
                Compare.Rows(Query(native, sql, zero), Read(statement!), sql.Contains("ORDER BY", StringComparison.Ordinal) ? "ordered" : "multiset");
                Assert.That(statement!.Reset(), Is.EqualTo(ResultCode.Ok));
                Both("ROLLBACK TO s;RELEASE s");
            }
            foreach (string invalid in new[] { "SELECT v1.rowid FROM t3,v1", "SELECT rowid FROM t1,t3", "SELECT hidden FROM t1,t3" })
            {
                int code = raw.sqlite3_prepare_v2(native.Handle!, invalid, out var original); original?.Dispose();
                Assert.That(code, Is.EqualTo(raw.SQLITE_ERROR));
                string error = raw.sqlite3_errmsg(native.Handle!).utf8_to_string();
                var rejected = db.Prepare(invalid); using var statement = rejected.Statement;
                Assert.That(rejected.Code, Is.EqualTo(ResultCode.Error));
                Assert.That(db.LastError?.Message, Is.EqualTo(error));
            }
            void Both(string sql) { Execute(native, sql); db.Execute(sql); }
        });
    }
}
