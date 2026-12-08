extern alias Native;
using System.Security.Cryptography;
using System.Text.Json;
using PumaDB.Api;
using PumaDB.SqliteParity;
using NativeConnection = Native::Microsoft.Data.Sqlite.SqliteConnection;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19Storage")]
internal sealed class M19LookasideBoundaryTests
{
    private static string Original()
    {
        string path = Path.Combine(Oracle.Root, "vendor/sqlite/source/test/lookaside.test");
        using var selection = JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root,
            "tests/PumaDB.SqliteParityTests/UpstreamM19/storage-selection.json")));
        Assert.That(Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(path))), Is.EqualTo(selection.RootElement
            .GetProperty("files").EnumerateArray().Single(r => r.GetProperty("path").GetString() == "test/lookaside.test")
            .GetProperty("sourceSha256").GetString()));
        return File.ReadAllText(path);
    }

    [Test]
    public void OriginalNativeLookasideConfigurationAndStatusSourceCompletes()
    {
        var events = M19TclAdapterTests.Run(Original(), "native", sourceFileName: "lookaside.test",
            nativeProfile: "sqlite-default", retainSqlTrace: false);
        var cases = M19OriginalSchedule.Assertions(events);
        Assert.That(cases, Has.Count.EqualTo(20));
        Assert.That(cases.Keys.Select(k => k.Item1), Does.Contain("lookaside-1.1")
            .And.Contain("lookaside-3.1").And.Contain("lookaside-4.1"));
    }

    [TestCase(false), TestCase(true)]
    public void InvalidStatusAndConfigurationVerbsHaveExplicitTypedApiRejections(bool reset)
    {
        _ = Original();
        using var native = new NativeConnection("Data Source=:memory:;Pooling=False");
        native.Open();
        Assert.That(SQLitePCL.raw.sqlite3_db_status(native.Handle, 99999, out int current, out int peak, reset ? 1 : 0),
            Is.EqualTo(1));
        Assert.That((current, peak), Is.EqualTo((0, 0)));
        Assert.That(SQLitePCL.raw.sqlite3_db_config(native.Handle, 99999, 0, out _), Is.EqualTo(1));
        using var db = Database.Open(":memory:");
        db.Execute("CREATE TABLE t1(w,x,y,z); CREATE TABLE t2(x)");
        var before = db.GetStatus(DatabaseStatus.SchemaObjects);
        var status = Assert.Throws<ArgumentOutOfRangeException>(() => db.GetStatus((DatabaseStatus)99999, reset));
        Assert.That(status!.ParamName, Is.EqualTo("status"));
        var config = Assert.Throws<ArgumentOutOfRangeException>(() => db.Configure((DatabaseSetting)99999, false));
        Assert.That(config!.ParamName, Is.EqualTo("setting"));
        Assert.That(db.GetStatus(DatabaseStatus.SchemaObjects), Is.EqualTo(before));
        Assert.That(db.Query("SELECT 1")[0][0].Integer, Is.EqualTo(1));
        // Lookaside arena sizes, hit/miss counters and native global config
        // have no managed API. These checks own only 1.1/3.1's invalid verbs.
    }
}
