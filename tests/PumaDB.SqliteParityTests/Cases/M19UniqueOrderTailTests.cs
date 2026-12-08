using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Storage;
using PumaDB.SqliteParity;
using static PumaDB.SqliteParityTests.M19PlanAssertions;
using static PumaDB.SqliteParityTests.M19CteMaterializationPlanTests;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19UniqueOrderTailTests
{
    private static IEnumerable<TestCaseData> Cases()
    {
        (string Name, string Sql, bool Sorts)[] cases =
        [
            ("rowid", "SELECT id,a,b FROM t NOT INDEXED ORDER BY rowid,b DESC LIMIT 3", false),
            ("reverse", "SELECT id,a,b FROM t NOT INDEXED ORDER BY _rowid_ DESC,b ASC LIMIT 3", false),
            ("expression", "SELECT id,a,b FROM t NOT INDEXED ORDER BY id,a+b,id||b LIMIT 3 OFFSET 2", false),
            ("collation", "SELECT id,a,b FROM t NOT INDEXED ORDER BY id,b COLLATE nocase DESC NULLS FIRST LIMIT 3", false),
            ("range", "SELECT id,a,b FROM t NOT INDEXED WHERE id>4 ORDER BY id,b DESC LIMIT 3", false),
            ("singleton", "SELECT id,a,b FROM t WHERE id=8 ORDER BY a,b DESC", false),
            ("singleton-null", "SELECT id,a,b FROM t WHERE id IS NULL ORDER BY a,b DESC", false),
            ("singleton-random", "SELECT id,a,b FROM t WHERE id=8 ORDER BY random()", false),
            ("unique-random", "SELECT id,a,b FROM t WHERE a=8 ORDER BY random()", false),
            ("unique", "SELECT id,a,b FROM t INDEXED BY ta ORDER BY a,b DESC LIMIT 3", false),
            ("unique-reverse", "SELECT id,a,b FROM t INDEXED BY ta ORDER BY a DESC,b ASC LIMIT 3", false),
            ("unique-singleton", "SELECT id,a,b FROM t WHERE a=8 ORDER BY b,id DESC", false),
            ("index-rowid", "SELECT id,a,b FROM t INDEXED BY tb ORDER BY b,id,a DESC LIMIT 3", false),
            ("join-local", "SELECT x.id,y.id FROM t x CROSS JOIN u y ON y.id=x.id ORDER BY x.id,x.b DESC,y.id LIMIT 3", false),
            ("join-inner", "SELECT x.id,y.id FROM t x CROSS JOIN u y ON y.id=x.id ORDER BY x.id,y.b DESC LIMIT 3", false),
            ("unqualified-inner", "SELECT y FROM t8,t9 WHERE a=1 ORDER BY a,y", true),
            ("unqualified-first", "SELECT y FROM t9 CROSS JOIN t8 WHERE a=1 ORDER BY a,y", true),
            ("nullable-unique", "SELECT id,a,b FROM n INDEXED BY na ORDER BY a,b DESC", true),
            ("nullable-is", "SELECT id,a,b FROM n INDEXED BY na WHERE a IS NULL ORDER BY b DESC", true),
            ("nonunique", "SELECT id,a,b FROM t INDEXED BY tb ORDER BY b,a DESC LIMIT 3", true),
            ("mixed-index", "SELECT id,a,b FROM t INDEXED BY tb ORDER BY b,id DESC LIMIT 3", true),
            ("inner-unordered", "SELECT x.id,y.id FROM t x CROSS JOIN u y ORDER BY x.id,y.b DESC LIMIT 3", true)
        ];
        foreach (var mode in new[] { Durability.Normal, Durability.Full })
        foreach (var c in cases)
            yield return new TestCaseData(c.Sql, c.Sorts, mode).SetName($"M19UniqueOrderTail[{c.Name}:{mode}]");
    }

    [TestCaseSource(nameof(Cases))]
    public void UniquePrefixPreservesRowsAndAvoidsOnlyUnnecessarySorting(string sql, bool sorts, Durability mode)
    {
        M19UnusedJoinTests.WithDatabases(mode, (db, native) =>
        {
            Both("CREATE TABLE t(id INTEGER PRIMARY KEY,a INTEGER NOT NULL,b);CREATE UNIQUE INDEX ta ON t(a);CREATE INDEX tb ON t(b);" +
                "WITH RECURSIVE s(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM s WHERE x<1000) INSERT INTO t SELECT x,1001-x,CASE WHEN x%7=0 THEN NULL ELSE x%5 END FROM s;" +
                "CREATE TABLE u(id INTEGER PRIMARY KEY,b);INSERT INTO u SELECT id,1001-id FROM t;" +
                "CREATE TABLE n(id INTEGER PRIMARY KEY,a,b);CREATE UNIQUE INDEX na ON n(a);INSERT INTO n VALUES(1,NULL,3),(2,NULL,1),(3,NULL,2),(4,4,4);" +
                "CREATE TABLE t8(a UNIQUE,b,c);INSERT INTO t8 VALUES(1,2,3),(2,3,4);" +
                "CREATE TABLE t9(x,y);INSERT INTO t9 VALUES(2,4),(2,3)");
            using var statement = db.Prepare(sql).Statement!;
            Check(); Check();
            Both("SAVEPOINT s;UPDATE t SET b=999 WHERE id=2;UPDATE n SET b=99 WHERE id=2"); Check();
            Both("ROLLBACK TO s;RELEASE s"); Check();
            CheckRows("PRAGMA integrity_check");

            void Check()
            {
                Compare.Rows(Query(native, sql), Read(statement), "ordered");
                Assert.That(statement.GetStatus(StatementStatus.Sorts, true), sorts ? Is.GreaterThan(0) : Is.Zero,
                    "Actual sorter work, including reset/reprepare after mutation");
                Assert.That(SQLitePCL.raw.sqlite3_prepare_v2(native.Handle!, sql, out var original), Is.Zero);
                using (original)
                {
                    int code;
                    while ((code = SQLitePCL.raw.sqlite3_step(original)) == 100) { }
                    Assert.That(code, Is.EqualTo(101));
                    Assert.That(SQLitePCL.raw.sqlite3_stmt_status(original, 2, 0), sorts ? Is.GreaterThan(0) : Is.Zero,
                        "Pinned SQLite's independent work invariant");
                }
                Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
            }
            void CheckRows(string query) => Compare.Rows(Query(native, query), M19DeleteLegacyTests.All(db, query), "ordered");
            void Both(string command) { Execute(native, command); db.Execute(command); }
        });
    }
}
