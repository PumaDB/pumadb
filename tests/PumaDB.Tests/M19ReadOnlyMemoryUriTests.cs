using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Storage;
using PumaDB.Tests.Native;

namespace PumaDB.Tests;

[TestFixture, NonParallelizable]
public sealed class M19ReadOnlyMemoryUriTests
{
    [TestCase(Durability.Normal), TestCase(Durability.Full)]
    public void AttachCreateRestrictionIsAppliedAfterUriModeWithoutRejectingExistingFiles(Durability mode)
    {
        string folder = StorageTests.NewDirectory();
        try
        {
            string existing = Path.Combine(folder, "existing.db");
            string missing = Path.Combine(folder, "missing.db");
            using (var seed = Database.Open(existing)) seed.Execute("CREATE TABLE retained(x)");
            using var db = Database.Open(":memory:", new() { Uri = true, Storage = new() { Durability = mode } });
            db.Configure(DatabaseSetting.AttachCreate, false);
            db.Execute("ATTACH 'file:" + existing.Replace("'", "''") + "?mode=rwc' AS aux;INSERT INTO aux.retained VALUES(77);DETACH aux");
            Assert.That(db.TryExecute("ATTACH 'file:" + missing.Replace("'", "''") + "?mode=rwc' AS aux"), Is.EqualTo(ResultCode.CannotOpen));
            Assert.That(File.Exists(missing), Is.False);
            db.Execute("ATTACH 'file:owned?mode=memory&cache=private' AS aux;CREATE TABLE aux.t(x);INSERT INTO aux.t VALUES(55)");
            Assert.That(db.Query("SELECT x FROM aux.t")[0][0].Integer, Is.EqualTo(55));
            using var native = new NativeDatabase(existing);
            Assert.That(native.Query("SELECT x FROM retained").Rows[0][0].Integer, Is.EqualTo(77));
        }
        finally { Directory.Delete(folder, true); }
    }

    [TestCase(Durability.Normal, false, false), TestCase(Durability.Full, false, false)]
    [TestCase(Durability.Normal, true, false), TestCase(Durability.Full, true, false)]
    [TestCase(Durability.Normal, false, true), TestCase(Durability.Full, false, true)]
    [TestCase(Durability.Normal, true, true), TestCase(Durability.Full, true, true)]
    public void MemoryUriReplacesReadonlyFlagsButLiteralMemoryRetainsThem(Durability mode, bool attached, bool memoryUri)
    {
        string folder = StorageTests.NewDirectory();
        string path = Path.Combine(folder, "main.db");
        string memory = memoryUri ? "file:owned?mode=memory&cache=private" : ":memory:";
        try
        {
            using (var seed = new NativeDatabase(path))
                seed.Execute("PRAGMA journal_mode=WAL;CREATE TABLE retained(x);INSERT INTO retained VALUES(77)");
            using var native = new NativeDatabase(attached ? path : memory, readOnly: true, uri: true);
            using var managed = Database.Open(attached ? path : memory,
                new() { Uri = true, Storage = new() { Durability = mode, ReadOnly = true } });
            if (attached)
            {
                string sql = $"ATTACH '{memory}' AS aux";
                native.Execute(sql);
                managed.Execute(sql);
            }
            string schema = attached ? "aux" : "main";
            string create = $"CREATE TABLE {schema}.t(x)";
            NativeResult expected = native.Query(create);
            Assert.That(expected.ExtendedCode, Is.EqualTo(memoryUri ? 0 : (int)ResultCode.ReadOnly));
            Assert.That((int)managed.TryExecute(create), Is.EqualTo(expected.ExtendedCode));
            Assert.That(managed.DatabaseReadOnly(schema), Is.EqualTo(memoryUri ? 0 : 1));
            if (memoryUri)
            {
                managed.Execute($"INSERT INTO {schema}.t VALUES(55),(66)");
                Assert.That(managed.Query($"SELECT x FROM {schema}.t ORDER BY x").Select(r => r[0].Integer), Is.EqualTo(new long[] { 55,66 }));
                using var independent = Database.Open(memory, new() { Uri = true });
                Assert.That(independent.TryExecute("SELECT * FROM t"), Is.EqualTo(ResultCode.Error));
            }
            if (attached)
            {
                Assert.That(managed.TryExecute("INSERT INTO retained VALUES(88)"), Is.EqualTo(ResultCode.ReadOnly));
                Assert.That(managed.Query("SELECT x FROM retained")[0][0].Integer, Is.EqualTo(77));
            }
        }
        finally { Directory.Delete(folder, true); }
    }

    [TestCase(Durability.Normal, false), TestCase(Durability.Full, false)]
    [TestCase(Durability.Normal, true), TestCase(Durability.Full, true)]
    public void ExplicitAttachWriteRestrictionAppliesAfterUriMode(Durability mode, bool memory)
    {
        string folder = StorageTests.NewDirectory();
        try
        {
            string path = Path.Combine(folder, "attached.db");
            using (var seed = Database.Open(path)) seed.Execute("CREATE TABLE retained(x)");
            using var db = Database.Open(":memory:", new() { Uri = true, Storage = new() { Durability = mode } });
            db.Configure(DatabaseSetting.AttachWrite, false);
            string uri = memory ? "file:owned?mode=memory&cache=private" : "file:" + path + "?mode=rwc";
            db.Execute("ATTACH '" + uri.Replace("'", "''") + "' AS aux");
            Assert.That(db.DatabaseReadOnly("aux"), Is.EqualTo(1));
            Assert.That(db.TryExecute("CREATE TABLE aux.denied(x)"), Is.EqualTo(ResultCode.ReadOnly));
            db.Execute("DETACH aux");
            db.Configure(DatabaseSetting.AttachWrite, true);
            db.Execute("ATTACH '" + uri.Replace("'", "''") + "' AS aux;CREATE TABLE aux.allowed(x)");
            Assert.That(db.DatabaseReadOnly("aux"), Is.Zero);
        }
        finally { Directory.Delete(folder, true); }
    }
}
