using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Tests.Native;

namespace PumaDB.Tests;

[TestFixture]
public sealed class M19FinalDiagnosticTests
{
    [TestCase("main", false), TestCase("temp", false), TestCase("missing", false)]
    [TestCase("main", true), TestCase("temp", true), TestCase("missing", true)]
    public void QualifiedTemporaryTriggerRetainsItsOwnPrepareDiagnostic(string schema, bool conditional)
    {
        using var native = new NativeDatabase();
        using var managed = Database.Open(":memory:");
        const string setup = "CREATE TABLE t(x); CREATE TEMP TRIGGER r1 AFTER INSERT ON t BEGIN SELECT 1; END";
        native.Execute(setup);
        managed.Execute(setup);
        string sql = $"CREATE TEMP TRIGGER {(conditional ? "IF NOT EXISTS " : "")}{schema}.r1 AFTER INSERT ON t BEGIN SELECT 1; END";
        var expected = native.Query(sql);
        Assert.That(expected.Error, Is.EqualTo("temporary trigger may not have qualified name"));
        var actual = managed.Prepare(sql);
        actual.Statement?.Dispose();
        Assert.That(actual.Code, Is.EqualTo(ResultCode.Error));
        Assert.That(managed.LastError?.Message, Is.EqualTo(expected.Error));
        Assert.That(managed.Query("SELECT count(*) FROM sqlite_temp_schema WHERE type='trigger'")[0][0].Integer,
            Is.EqualTo(1));
    }

    [TestCase("config", false), TestCase("docsize", false), TestCase("content", false)]
    [TestCase("data", false), TestCase("idx", false)]
    [TestCase("config", true), TestCase("docsize", true), TestCase("content", true)]
    [TestCase("data", true), TestCase("idx", true)]
    public void Fts5RecursiveShadowTriggerRetainsCorruptionAfterDeferredPreparation(string shadow, bool warmed)
    {
        string folder = StorageTests.NewDirectory();
        try
        {
            string nativePath = Path.Combine(folder, "native.db");
            string managedPath = Path.Combine(folder, "managed.db");
            // fts5circref closes its seed first. Reopening clears constructor
            // statements; the warmed cases separately cover automatic reprepare.
            using (var seed = new NativeDatabase(nativePath))
                seed.Execute("PRAGMA journal_mode=WAL; CREATE VIRTUAL TABLE tt USING fts5(a)");
            using (var seed = Database.Open(managedPath))
                seed.Execute("CREATE VIRTUAL TABLE tt USING fts5(a)");
            using var native = new NativeDatabase(nativePath);
            using var managed = Database.Open(managedPath);
            string setup = (warmed ? "INSERT INTO tt VALUES('seed');" : "") +
                $"CREATE TRIGGER tr1 AFTER INSERT ON tt_{shadow} BEGIN SELECT * FROM tt; END";
            native.Execute(setup);
            managed.Execute(setup);
            string sql = shadow == "config" ? "INSERT INTO tt(tt,rank) VALUES('usermerge',4)"
                : "INSERT INTO tt(a) VALUES('one two three')";
            for (int attempt = 0; attempt < 2; attempt++)
            {
                var expected = native.Query(sql);
                Assert.That(expected.ExtendedCode, Is.EqualTo((int)(warmed && shadow != "config" ? ResultCode.Error : ResultCode.Corrupt)));
                Assert.That(managed.TryExecute(sql), Is.EqualTo((ResultCode)expected.ExtendedCode));
                Assert.That(managed.LastError?.Message, Is.EqualTo(expected.Error));
                Assert.That(managed.AutoCommit, Is.EqualTo(expected.AutoCommit));
            }

            // A rejected shadow statement must leave the table usable after the
            // malicious trigger is removed, including cached-statement owners.
            native.Execute("DROP TRIGGER tr1; INSERT INTO tt VALUES('recovered')");
            managed.Execute("DROP TRIGGER tr1; INSERT INTO tt VALUES('recovered')");
            Assert.That(managed.Query("SELECT count(*) FROM tt")[0][0].Integer,
                Is.EqualTo(native.Query("SELECT count(*) FROM tt").Rows[0][0].Integer));
        }
        finally { Directory.Delete(folder, recursive: true); }
    }
}
