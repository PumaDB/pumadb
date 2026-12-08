using PumaDB.Api;
using PumaDB.Core;
using PumaDB.SqliteParity;
using PumaDB.Storage;
using PumaDB.Values;
using static PumaDB.SqliteParityTests.M19PlanAssertions;
using static PumaDB.SqliteParityTests.M19CteMaterializationPlanTests;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19OrSetSeekTests
{
    [Test]
    public void CompositeSetSeeksPreserveBindingsNullsDuplicatesAndIndexDirection(
        [Values(Durability.Normal, Durability.Full)] Durability mode,
        [Values("", "TEXT", "INTEGER")] string affinity,
        [Values(false, true)] bool reverse)
    {
        M19UnusedJoinTests.WithDatabases(mode, (db, native) =>
        {
            Both("CREATE TABLE t(id INTEGER PRIMARY KEY,a INT,b " + affinity + ",payload);" +
                "CREATE INDEX ab ON t(a,b" + (reverse ? " DESC" : "") + ");" +
                "WITH RECURSIVE n(i) AS(VALUES(1) UNION ALL SELECT i+1 FROM n WHERE i<4096) " +
                "INSERT INTO t SELECT i,1,i,printf('r%d',i) FROM n;" +
                "INSERT INTO t VALUES(5000,1,NULL,'null'),(5001,1,'0123','leading zero'),(5002,1,x'313233','blob')");
            const string sql = "SELECT id,b,payload FROM t WHERE a=1 AND (b=$p OR $q=b OR b==$p OR b=NULL) ORDER BY id";
            using var statement = db.Prepare(sql).Statement!;
            foreach (object first in new object[] { 123L, "0123", DBNull.Value, new byte[] { 49, 50, 51 }, 6000L, 123L })
            {
                var expected = Query(native, sql, new Dictionary<string, object> { ["$p"] = first, ["$q"] = 4096L });
                SqlValue value = first switch { long n => SqlValue.FromInteger(n), string text => SqlValue.FromText(text),
                    byte[] blob => SqlValue.FromBlob(blob), _ => SqlValue.Null };
                Assert.That(statement.BindValue(1, value), Is.EqualTo(ResultCode.Ok));
                Assert.That(statement.Bind(2, 4096), Is.EqualTo(ResultCode.Ok));
                long work = 0;
                db.SetProgressHandler(1, () => { work++; return false; });
                try { Compare.Rows(expected, Read(statement), "ordered"); }
                finally { db.SetProgressHandler(0, null); }
                Assert.That(statement.GetQueryPlan().Select(p => p.Detail), Has.Some.Contains("INDEX ab (a=? AND b=?)"));
                Assert.That(statement.GetStatus(StatementStatus.FullScanSteps, true), Is.Zero);
                Assert.That(work, Is.LessThan(40), "Every bind must seek the few matching b values, including duplicates and NULL");
                Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
            }
            Both("SAVEPOINT s;UPDATE t SET b=NULL WHERE id=123;ROLLBACK TO s;RELEASE s");
            Compare.Rows(Query(native, "SELECT changes(),total_changes(),last_insert_rowid()"),
                M19DeleteLegacyTests.All(db, "SELECT changes(),total_changes(),last_insert_rowid()"), "ordered");
            Compare.Rows(Query(native, "PRAGMA integrity_check"), M19DeleteLegacyTests.All(db, "PRAGMA integrity_check"), "ordered");
            void Both(string command) { Execute(native, command); db.Execute(command); }
        });
    }

    [TestCase(Durability.Normal)]
    [TestCase(Durability.Full)]
    public void FalseLiteralDisjunctsKeepIndexSeeksAndDoNotHideColumns(Durability mode)
    {
        M19UnusedJoinTests.WithDatabases(mode, (db, native) =>
        {
            Both("CREATE TABLE t(x,y);CREATE INDEX tx ON t(x);" +
                "WITH RECURSIVE n(i) AS(VALUES(1) UNION ALL SELECT i+1 FROM n WHERE i<4096) INSERT INTO t SELECT i,i*2 FROM n");
            foreach (string predicate in new[] { "x=1 OR false", "false OR x=1", "(false OR x=1) AND y=2", "x=1 OR 0", "0.0 OR x=1" })
            {
                string sql = "SELECT x,y FROM t WHERE " + predicate;
                using var statement = db.Prepare(sql).Statement!;
                for (int repeat = 0; repeat < 2; repeat++)
                {
                    long work = 0;
                    db.SetProgressHandler(1, () => { work++; return false; });
                    Cell[][] rows;
                    try { rows = Read(statement); }
                    finally { db.SetProgressHandler(0, null); }
                    Compare.Rows(Query(native, sql), rows, "ordered");
                    Assert.That(statement.GetStatus(StatementStatus.FullScanSteps, true), Is.Zero);
                    Assert.That(work, Is.LessThan(32));
                    Assert.That(statement.GetQueryPlan().Any(p => p.Detail.StartsWith("SEARCH t USING INDEX tx", StringComparison.Ordinal)), Is.True);
                    Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
                }
            }
            Both("ALTER TABLE t ADD COLUMN false;UPDATE t SET false=1 WHERE x=4096");
            foreach (string sql in new[] { "SELECT x FROM t WHERE x=1 OR false ORDER BY x", "SELECT x FROM t WHERE false OR x=1 ORDER BY x", "SELECT x FROM t WHERE NOT(x=1 OR false) ORDER BY x" })
                Compare.Rows(Query(native, sql), M19DeleteLegacyTests.All(db, sql), "ordered");
            void Both(string command) { Execute(native, command); db.Execute(command); }
        });
    }

    [Test]
    public void DisjunctsKeepCollationAffinityAndVolatileExpressionBoundaries(
        [Values(Durability.Normal, Durability.Full)] Durability mode)
    {
        M19UnusedJoinTests.WithDatabases(mode, (db, native) =>
        {
            Both("CREATE TABLE t(id INTEGER PRIMARY KEY,a INT,b TEXT COLLATE nocase,c);CREATE INDEX ab ON t(a,b);" +
                "INSERT INTO t VALUES(1,1,'A',1),(2,1,'a',2),(3,1,'B',3),(4,1,'0123',4),(5,1,'123',5)," +
                "(6,1,NULL,6),(7,1,x'41',7),(8,1,'other',8);" +
                "CREATE TABLE numeric_outer(v INTEGER);INSERT INTO numeric_outer VALUES(123),(NULL);" +
                "CREATE TABLE text_outer(v TEXT);INSERT INTO text_outer VALUES('0123'),('hello')");
            using var function = db.RegisterScalar("volatile", 1, (context, values) => context.SetResult(values[0]));
            native.CreateFunction("volatile", (string text) => text);
            string[] queries =
            [
                "SELECT id,b FROM t WHERE a=1 AND (b='A' OR b='a' OR b='B') ORDER BY id",
                "SELECT id,b FROM t WHERE a=1 AND (b='A' COLLATE binary OR b='a' COLLATE nocase) ORDER BY id",
                "SELECT id,b FROM t WHERE a=1 AND ('A' COLLATE binary=b OR b='B') ORDER BY id",
                "SELECT id,b FROM t WHERE a=1 AND (b IS NULL OR b='A') ORDER BY id",
                "SELECT id,b FROM t WHERE a=1 AND (b=volatile('A') OR b='B') ORDER BY id",
                "SELECT id,b FROM t WHERE a=1 AND (b='A' OR c=3) ORDER BY id",
                "SELECT id,b FROM t WHERE a=1 AND (b='A' OR +b='B') ORDER BY id",
                "SELECT id,b FROM numeric_outer CROSS JOIN t WHERE a=1 AND (b=v OR b='A') ORDER BY id",
                "SELECT id,b FROM numeric_outer CROSS JOIN t WHERE a=1 AND (b=+v OR b='A') ORDER BY id",
                "SELECT id,b FROM text_outer CROSS JOIN t WHERE a=1 AND (b=v OR b='A') ORDER BY id",
                "SELECT id,b FROM numeric_outer x CROSS JOIN numeric_outer y CROSS JOIN t WHERE a=1 AND (b=+x.v OR b=-y.v) ORDER BY id"
            ];
            foreach (string sql in queries)
            {
                using var statement = db.Prepare(sql).Statement!;
                Compare.Rows(Query(native, sql), Read(statement), "ordered");
                Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
                Compare.Rows(Query(native, sql), Read(statement), "ordered");
            }
            void Both(string command) { Execute(native, command); db.Execute(command); }
        });
    }
}
