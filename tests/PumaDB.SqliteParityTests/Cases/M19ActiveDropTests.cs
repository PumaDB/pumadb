extern alias Native;

using NativeConnection = Native::Microsoft.Data.Sqlite.SqliteConnection;
using PumaDB.Api;
using PumaDB.Core;
using static PumaDB.SqliteParityTests.M19PlanAssertions;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19ActiveDropTests
{
    [Test]
    public void VirtualDestroyAllowsItsShadowDropsButRetainsOtherOwners(
        [Values("fts4", "fts5", "rtree")] string module,
        [Values(false, true)] bool write)
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeConnection("Data Source=:memory:");
        native.Open();
        string setup = "CREATE TABLE t(x);INSERT INTO t VALUES(1),(2);CREATE VIRTUAL TABLE f USING " +
            module + (module == "rtree" ? "(id,x0,x1)" : "(body)");
        Execute(native, setup); db.Execute(setup);
        string sql = write ? "INSERT INTO t VALUES(3) RETURNING x" : "SELECT * FROM t";
        Assert.That(SQLitePCL.raw.sqlite3_prepare_v2(native.Handle!, sql, out var nativeActive), Is.Zero);
        using (nativeActive)
        using (var managedActive = db.Prepare(sql).Statement!)
        {
            Assert.That(SQLitePCL.raw.sqlite3_step(nativeActive), Is.EqualTo(100));
            Assert.That(managedActive.Step(), Is.EqualTo(ResultCode.Row));
            Assert.That(SQLitePCL.raw.sqlite3_prepare_v2(native.Handle!, "DROP TABLE f", out var nativeDrop), Is.Zero);
            using (nativeDrop)
            using (var managedDrop = db.Prepare("DROP TABLE f").Statement!)
            {
                Assert.That(SQLitePCL.raw.sqlite3_step(nativeDrop) & 255, Is.EqualTo(6));
                Assert.That(managedDrop.Step(), Is.EqualTo(ResultCode.Locked));
            }
        }
        Execute(native, "DROP TABLE f"); db.Execute("DROP TABLE f");
        Assert.That(Query(native, "SELECT name FROM sqlite_schema WHERE name LIKE 'f%'"), Is.Empty);
        Assert.That(db.Query("SELECT name FROM sqlite_schema WHERE name LIKE 'f%'"), Is.Empty);
    }

    [Test]
    public void OtherProgramsHoldingRootsBlockDropUntilReset(
        [Values("SELECT 1", "SELECT * FROM t", "INSERT INTO t VALUES(3) RETURNING x",
            "UPDATE t SET x=x+1 RETURNING x", "DELETE FROM t RETURNING x")] string active,
        [Values("TABLE aux.target", "INDEX aux.target_index")] string target)
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeConnection("Data Source=:memory:");
        native.Open();
        const string setup = "ATTACH ':memory:' AS aux;CREATE TABLE t(x);INSERT INTO t VALUES(1),(2);" +
            "CREATE TABLE aux.target(x);CREATE INDEX aux.target_index ON target(x)";
        Execute(native, setup); db.Execute(setup);
        Assert.That(SQLitePCL.raw.sqlite3_prepare_v2(native.Handle!, active, out var nativeActive), Is.Zero);
        using (nativeActive)
        using (var managedActive = db.Prepare(active).Statement!)
        {
            Assert.That(SQLitePCL.raw.sqlite3_step(nativeActive), Is.EqualTo(100));
            Assert.That(managedActive.Step(), Is.EqualTo(ResultCode.Row));
            string sql = "DROP " + target;
            Assert.That(SQLitePCL.raw.sqlite3_prepare_v2(native.Handle!, sql, out var nativeDrop), Is.Zero);
            using (nativeDrop)
            using (var managedDrop = db.Prepare(sql).Statement!)
            {
                int expected = active == "SELECT 1" ? 101 : 6;
                Assert.That(SQLitePCL.raw.sqlite3_step(nativeDrop) & 255, Is.EqualTo(expected));
                Assert.That((int)managedDrop.Step() & 255, Is.EqualTo(expected));
            }
        }
        // Finalization closes both read and write programs. The DROP itself
        // must not see its own statement scope as a competing root owner.
        string cleanup = "DROP " + target.Replace(" ", " IF EXISTS ");
        Execute(native, cleanup); db.Execute(cleanup);
    }
}
