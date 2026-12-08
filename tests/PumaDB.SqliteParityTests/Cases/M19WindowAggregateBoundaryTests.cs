extern alias Native;

using NativeConnection = Native::Microsoft.Data.Sqlite.SqliteConnection;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.SqliteParity;
using static PumaDB.SqliteParityTests.M19PlanAssertions;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19WindowAggregateBoundaryTests
{
    [TestCase("ntile((SELECT sum(x))) OVER(ORDER BY x),min(x) OVER(ORDER BY x)", true)]
    [TestCase("min(x) OVER(ORDER BY x),ntile((SELECT sum(x))) OVER(ORDER BY x)", false)]
    [TestCase("ntile((SELECT sum(x))) OVER(ORDER BY x),row_number() OVER(ORDER BY x)", true)]
    [TestCase("ntile((SELECT sum(x))) OVER(ORDER BY x)", false)]
    [TestCase("sum((SELECT sum(x))) OVER(ORDER BY x)", false)]
    [TestCase("sum((SELECT sum(x))) OVER(ORDER BY x),min(x) OVER(ORDER BY x)", false)]
    [TestCase("sum((SELECT sum(x))) OVER(ORDER BY x),min(x) OVER(ORDER BY t1.x NULLS FIRST)", false)]
    [TestCase("sum((SELECT sum(x))) OVER(ORDER BY x),min(x) OVER(ORDER BY x DESC)", true)]
    [TestCase("ntile((SELECT sum(x))) OVER(ORDER BY x),min(x) OVER(ORDER BY x),ntile(3) OVER(ORDER BY x)", true)]
    [TestCase("min(x) OVER(ORDER BY x),ntile((SELECT sum(x))) OVER(ORDER BY x),min(x) OVER(ORDER BY x)", false)]
    [TestCase("sum((SELECT sum(x))) OVER(ORDER BY x ROWS BETWEEN CURRENT ROW AND UNBOUNDED FOLLOWING),ntile(3) OVER(ORDER BY x)", false)]
    [TestCase("sum((SELECT sum(x))) OVER(ORDER BY x ROWS BETWEEN CURRENT ROW AND UNBOUNDED FOLLOWING EXCLUDE NO OTHERS),ntile(3) OVER(ORDER BY x)", true)]
    [TestCase("sum(sum(x)) OVER(ORDER BY x)", false)]
    [TestCase("ntile(sum(x)) OVER(ORDER BY x)", false)]
    [TestCase("ntile((SELECT sum(x))) OVER(ORDER BY x),sum(x)", false)]
    [TestCase("ntile((SELECT sum(y) FROM (SELECT 3 AS y))) OVER(ORDER BY x)", false)]
    [TestCase("lag((SELECT sum(x))) OVER(ORDER BY x)", false)]
    [TestCase("sum(x) OVER(ORDER BY (SELECT sum(x)))", false)]
    [TestCase("(SELECT sum(x)),min(x) OVER(ORDER BY x)", true)]
    [TestCase("(SELECT sum(x)),sum(x) OVER()", true)]
    [TestCase("sum(x) OVER(),(SELECT sum(x))", true)]
    [TestCase("(SELECT sum(x)),sum(x),sum(x) OVER()", true)]
    [TestCase("(SELECT sum(y) FROM (SELECT 3 AS y)),min(x) OVER()", false)]
    public void CorrelatedAggregatesRetainNativeWindowRewriteBoundaries(string projection, bool invalid)
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeConnection("Data Source=:memory:"); native.Open();
        const string setup = "CREATE TABLE t1(x INTEGER PRIMARY KEY);INSERT INTO t1 VALUES(123),(234)";
        Execute(native, setup); db.Execute(setup);
        string sql = "SELECT " + projection + " FROM t1";
        int nativeCode = SQLitePCL.raw.sqlite3_prepare_v2(native.Handle!, sql, out var ns);
        using (ns)
        {
            Assert.That(nativeCode, Is.EqualTo(invalid ? 1 : 0), "Independent native boundary golden");
            var result = db.Prepare(sql);
            using var statement = result.Statement;
            Assert.That(result.Code, Is.EqualTo((ResultCode)nativeCode), sql);
            if (invalid)
            {
                const string message = "misuse of aggregate: sum()";
                Assert.That(SQLitePCL.raw.sqlite3_errmsg(native.Handle!).utf8_to_string(), Is.EqualTo(message));
                Assert.That(db.LastError?.Message, Is.EqualTo(message));
            }
            else
            {
                var expected = Query(native, sql);
                Compare.Rows(expected, M19CteMaterializationPlanTests.Read(statement!), "ordered");
                Assert.That(statement!.Reset(), Is.EqualTo(ResultCode.Ok));
                Compare.Rows(expected, M19CteMaterializationPlanTests.Read(statement), "ordered");
            }
        }
    }
}
