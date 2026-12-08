using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Storage;
using PumaDB.Tests.Native;

namespace PumaDB.Tests;

public sealed class M19LockingModeTests
{
    [TestCase(Durability.Normal), TestCase(Durability.Full)]
    public void ColdExclusiveReadPreservesContentionAndCanRetryInNormalMode(Durability mode)
    {
        string directory = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "puma-lock-cold-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        string nativePath = System.IO.Path.Combine(directory, "native.db"), path = System.IO.Path.Combine(directory, "puma.db");
        try
        {
            using (var native = new NativeDatabase(nativePath))
                native.Execute($"PRAGMA journal_mode=WAL;PRAGMA synchronous={mode};CREATE TABLE t(v);INSERT INTO t VALUES(7)");
            using (var db = Database.Open(path, new() { Storage = new() { Durability = mode } }))
                db.Execute("CREATE TABLE t(v);INSERT INTO t VALUES(7)");
            using var nativePeer = new NativeDatabase(nativePath);
            using var peer = Database.Open(path);
            nativePeer.Query("SELECT * FROM t"); peer.Query("SELECT * FROM t");
            using var connection = new NativeDatabase(nativePath);
            using var owned = Database.Open(path, new() { Storage = new() { Durability = mode } });
            connection.Execute("PRAGMA locking_mode=exclusive"); owned.Execute("PRAGMA locking_mode=exclusive");
            Assert.That(connection.Query("SELECT * FROM t").ResultCode, Is.EqualTo(5));
            Assert.That(owned.TryExecute("SELECT * FROM t"), Is.EqualTo(ResultCode.Busy));
            // Failed exclusive acquisition must drop its temporary PENDING
            // lock and keep the mode request available for a normal retry.
            BuiltinFunctionTests.AssertRows(nativePeer.Query("SELECT * FROM t").Rows, peer.Query("SELECT * FROM t"));
            connection.Execute("PRAGMA locking_mode=normal"); owned.Execute("PRAGMA locking_mode=normal");
            BuiltinFunctionTests.AssertRows(connection.Query("SELECT * FROM t").Rows, owned.Query("SELECT * FROM t"));
        }
        finally { Directory.Delete(directory, true); }
    }

    [Test]
    public void NormalModeDefersUnlockUntilTheDatabaseTransactionFinishes(
        [Values(Durability.Normal, Durability.Full)] Durability mode, [Values(false, true)] bool activeRead)
    {
        string directory = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "puma-lock-release-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        string nativePath = System.IO.Path.Combine(directory, "native.db"), path = System.IO.Path.Combine(directory, "puma.db");
        try
        {
            using var native = new NativeDatabase(nativePath);
            using var db = Database.Open(path, new() { Storage = new() { Durability = mode } });
            native.Execute($"PRAGMA journal_mode=WAL;PRAGMA synchronous={mode}");
            const string setup = "CREATE TABLE t(v);INSERT INTO t VALUES(1),(2);" +
                "PRAGMA locking_mode=exclusive;INSERT INTO t VALUES(3)";
            native.Execute(setup); db.Execute(setup);
            Busy();
            if (activeRead)
            {
                native.Execute("BEGIN;SELECT * FROM t");
                db.Execute("BEGIN;SELECT * FROM t");
            }
            native.Execute("PRAGMA locking_mode=normal"); db.Execute("PRAGMA locking_mode=normal");
            Busy();
            // Connection-only and literal SQL must not unlock a database by
            // accidentally loading its schema during preparation.
            native.Execute("SELECT 1;PRAGMA locking_mode"); db.Execute("SELECT 1;PRAGMA locking_mode");
            Busy();
            if (activeRead)
            {
                native.Execute("SELECT * FROM t"); db.Execute("SELECT * FROM t");
                Busy();
                native.Execute("COMMIT"); db.Execute("COMMIT");
            }
            else
            {
                native.Execute("SELECT * FROM t"); db.Execute("SELECT * FROM t");
            }
            using var nativePeer = new NativeDatabase(nativePath);
            using var peer = Database.Open(path);
            BuiltinFunctionTests.AssertRows(nativePeer.Query("SELECT * FROM t").Rows, peer.Query("SELECT * FROM t"));
            Assert.That(peer.Query("SELECT count(*) FROM t")[0][0].ToInteger(), Is.EqualTo(3));

            void Busy()
            {
                using var reference = new NativeDatabase(nativePath);
                Assert.That(reference.Query("SELECT * FROM t").ResultCode, Is.EqualTo(5), "Native peer must still be blocked");
                var result = Database.TryOpen(path);
                using var managed = result.Database;
                Assert.That(managed is null ? result.Code : managed.TryExecute("SELECT * FROM t"),
                    Is.EqualTo(ResultCode.Busy), "Owned peer must still be blocked");
            }
        }
        finally { Directory.Delete(directory, true); }
    }

    [TestCase(Durability.Normal), TestCase(Durability.Full)]
    public void FileDatabaseDefaultSurvivesChangingMainAndTemporaryLocking(Durability mode)
    {
        string directory = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "pumadb-locking-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            using var db = Database.Open(System.IO.Path.Combine(directory, "puma.db"), new() { Storage = new() { Durability = mode } });
            using var native = new NativeDatabase(System.IO.Path.Combine(directory, "native.db"));
            foreach (string sql in new[]
            {
                "PRAGMA locking_mode", "PRAGMA locking_mode=exclusive", "PRAGMA main.locking_mode=normal",
                "PRAGMA locking_mode", "PRAGMA locking_mode=invalid", "PRAGMA main.locking_mode",
                "PRAGMA temp.locking_mode=normal", "PRAGMA locking_mode", "PRAGMA locking_mode=normal",
                "PRAGMA temp.locking_mode", "PRAGMA locking_mode"
            })
            {
                TestContext.WriteLine(sql);
                BuiltinFunctionTests.AssertRows(native.Query(sql).Rows, db.Query(sql));
            }
        }
        finally { Directory.Delete(directory, true); }
    }

    [TestCase(Durability.Normal), TestCase(Durability.Full)]
    public void DefaultLockingModeIsIndependentOfMainAndInheritedByAttachments(Durability mode)
    {
        using var db = Database.Open(":memory:", new() { Storage = new() { Durability = mode } });
        using var native = new NativeDatabase();
        // exclusive.test 1.7-1.13: changing main alone must not change the
        // default used by either the unqualified getter or a later ATTACH.
        foreach (string sql in new[]
        {
            "PRAGMA locking_mode=exclusive", "ATTACH ':memory:' AS aux",
            "PRAGMA main.locking_mode=normal", "PRAGMA locking_mode",
            "PRAGMA locking_mode=invalid", "ATTACH ':memory:' AS aux2",
            "PRAGMA aux2.locking_mode", "PRAGMA aux.locking_mode=normal",
            "PRAGMA aux2.locking_mode", "PRAGMA locking_mode=normal",
            "PRAGMA main.locking_mode", "PRAGMA aux.locking_mode", "PRAGMA aux2.locking_mode"
        })
        {
            TestContext.WriteLine(sql);
            BuiltinFunctionTests.AssertRows(native.Query(sql).Rows, db.Query(sql));
        }
    }

    [TestCase(Durability.Normal), TestCase(Durability.Full)]
    public void TemporaryDatabaseAlwaysRetainsExclusiveLocking(Durability mode)
    {
        using var db = Database.Open(":memory:", new() { Storage = new() { Durability = mode } });
        using var native = new NativeDatabase();
        foreach (string sql in new[]
        {
            "PRAGMA temp.locking_mode", "PRAGMA temp.locking_mode=normal",
            "CREATE TEMP TABLE t(v)", "INSERT INTO temp.t VALUES(42)",
            "PRAGMA locking_mode=exclusive", "PRAGMA locking_mode=normal",
            "PRAGMA temp.locking_mode", "PRAGMA temp.locking_mode=invalid",
            "SELECT v FROM temp.t"
        })
        {
            TestContext.WriteLine(sql);
            BuiltinFunctionTests.AssertRows(native.Query(sql).Rows, db.Query(sql));
        }
    }
}
