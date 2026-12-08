using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Tests.Native;
using PumaDB.Values;

namespace PumaDB.Tests;

[TestFixture]
public sealed class M19LikePlannerTests
{
    [TestCase("UTF-8"), TestCase("UTF-16le"), TestCase("UTF-16be")]
    public void PrefixBoundsPreserveNumericAndMalformedTextSemantics(string encoding)
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeDatabase();
        foreach (string affinity in new[] { "", "TEXT", "INTEGER", "REAL", "NUMERIC" })
        {
            string setup = $"PRAGMA encoding='{encoding}';DROP TABLE IF EXISTS t;CREATE TABLE t(x {affinity});" +
                "INSERT INTO t VALUES('/abc'),(123),(-234),('+/'),('./'),('.1%'),(-1),(' 1x'),(' 1-')," +
                "('abc'),('ABC'),('み'),(CAST(x'FF' AS TEXT)),('abc'||CAST(x'FFBF' AS TEXT)),(x'616263'),(NULL);" +
                "CREATE INDEX binary_x ON t(x);CREATE INDEX nocase_x ON t(x COLLATE nocase);";
            db.Execute(setup); native.Execute(setup);
            foreach (string predicate in new[] {
                "x LIKE '/%'", "x LIKE '/a%'", "x GLOB '/*'", "x GLOB '/a*'", "x GLOB '-*'",
                "x LIKE '^12%' ESCAPE '^'", "x LIKE '^-2%' ESCAPE '^'", "x LIKE '+/'", "x LIKE './'",
                "x LIKE '.1%'", "x LIKE ' 1%'", "x LIKE ' 1-'", "x LIKE 'ab%' COLLATE binary",
                "x GLOB 'み*'", "x LIKE CAST(x'FF' AS TEXT)||'%'", "x LIKE 'abc'||CAST(x'FFBF' AS TEXT)||'%'" })
            {
                string sql = "SELECT rowid,quote(x),typeof(x) FROM t WHERE " + predicate + " ORDER BY rowid";
                var expected = native.Query(sql);
                Assert.That(expected.ResultCode, Is.Zero, sql);
                Assert.That(db.Query(sql).Count, Is.EqualTo(expected.Rows.Length), encoding+" / "+affinity+" / "+sql);
                BuiltinFunctionTests.AssertRows(expected.Rows, db.Query(sql));
            }
        }
    }

    [Test]
    public void OperatorCollationChoosesMatchingIndexAndRebindingInvalidatesBounds()
    {
        using var db = Database.Open(":memory:");
        db.Execute("CREATE TABLE t(x TEXT);CREATE INDEX nx ON t(x COLLATE nocase);" +
            "INSERT INTO t VALUES('abc'),('ABC'),('xyz');");
        Assert.That(db.Query("EXPLAIN QUERY PLAN SELECT x FROM t WHERE x LIKE 'a%'")[0][3].GetText(), Does.Contain("SEARCH").And.Contain("nx"));
        using var statement = db.Prepare("SELECT x FROM t WHERE x LIKE ?1 ORDER BY x").Statement!;
        foreach (var (pattern, expected) in new[] { ("a%", new[] { "ABC", "abc" }), ("%z", new[] { "xyz" }), ("x%", new[] { "xyz" }) })
        {
            Assert.That(statement.BindText(1, pattern), Is.EqualTo(ResultCode.Ok));
            var rows = new List<string>();
            while (statement.Step() == ResultCode.Row) rows.Add(statement.GetText(0));
            Assert.That(rows, Is.EqualTo(expected));
            statement.Reset();
        }
        // A user NOCASE comparator has no built-in LIKE ordering guarantee.
        using var replacement = db.RegisterCollation("nocase", (a, b) => -a.SequenceCompareTo(b));
        Assert.That(db.Query("EXPLAIN QUERY PLAN SELECT x FROM t WHERE x LIKE 'a%'")[0][3].GetText(), Does.Contain("SCAN"));
        Assert.That(db.Query("SELECT count(*) FROM t WHERE x LIKE 'a%'")[0][0].Integer, Is.EqualTo(2));
    }
}
