extern alias Native;

using NativeConnection = Native::Microsoft.Data.Sqlite.SqliteConnection;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.SqliteParity;
using static PumaDB.SqliteParityTests.M19PlanAssertions;
using static PumaDB.SqliteParityTests.M19CteMaterializationPlanTests;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19UsingAmbiguityTests
{
    [Test]
    public void RightOrFullJoinRejectsUnmergedDuplicateLeftNames(
        [Values("LEFT", "RIGHT", "FULL")] string first,
        [Values("LEFT", "RIGHT", "FULL")] string second,
        [Values(false, true)] bool natural,
        [Values(false, true)] bool merged)
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeConnection("Data Source=:memory:"); native.Open();
        const string setup = "CREATE TABLE t1(a);CREATE TABLE t2(a);CREATE TABLE t3(a);" +
            "INSERT INTO t1 VALUES(1),(2);INSERT INTO t2 VALUES(2),(3);INSERT INTO t3 VALUES(3),(4)";
        db.Execute(setup); Execute(native, setup);
        string sql = $"SELECT * FROM t1 {first} JOIN t2 " + (merged ? "USING(a) " : "ON t2.a<>0 ") +
            (natural ? $"NATURAL {second} JOIN t3" : $"{second} JOIN t3 USING(a)");
        bool invalid = !merged && (first != "LEFT" || second != "LEFT");
        Assert.That(SQLitePCL.raw.sqlite3_prepare_v2(native.Handle!, sql, out var ns), Is.EqualTo(invalid ? 1 : 0));
        ns?.Dispose();
        var result = db.Prepare(sql); using var statement = result.Statement;
        Assert.That(result.Code, Is.EqualTo(invalid ? ResultCode.Error : ResultCode.Ok));
        if (invalid)
        {
            Assert.That(SQLitePCL.raw.sqlite3_errmsg(native.Handle!).utf8_to_string(), Is.EqualTo("ambiguous reference to a in USING()"));
            Assert.That(db.LastError?.Message, Is.EqualTo("ambiguous reference to a in USING()"));
        }
        else Compare.Rows(Query(native, sql), Read(statement!), "multiset");
    }
}
