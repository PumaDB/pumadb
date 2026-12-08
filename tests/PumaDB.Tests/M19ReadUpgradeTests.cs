using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Platform;
using PumaDB.Storage;

namespace PumaDB.Tests;

[TestFixture]
public sealed class M19ReadUpgradeTests
{
    [TestCase(Durability.Normal, 0), TestCase(Durability.Full, 0)]
    [TestCase(Durability.Normal, 1), TestCase(Durability.Full, 1)]
    [TestCase(Durability.Normal, 2), TestCase(Durability.Full, 2)]
    [TestCase(Durability.Normal, 3), TestCase(Durability.Full, 3)]
    [TestCase(Durability.Normal, 4), TestCase(Durability.Full, 4)]
    public void ExistingReadDoesNotCallBusyHandlerWhenUpgradingToWriter(Durability mode, int readKind)
    {
        var vfs = new MemoryVfs();
        var options = new DatabaseOptions { Vfs = vfs, Storage = new() { Durability = mode } };
        using var writer = Database.Open("/upgrade.db", options);
        writer.Execute("CREATE TABLE t(x); INSERT INTO t VALUES(1),(2)");
        using var reader = Database.Open("/upgrade.db", options);
        if (readKind == 3) reader.Execute("SAVEPOINT s");
        else if (readKind is not (2 or 4)) reader.Execute("BEGIN");
        using var cursor = readKind is 2 or 4 ? reader.Prepare("SELECT x FROM t").Statement : null;
        if (cursor is not null) Assert.That(cursor.Step(), Is.EqualTo(ResultCode.Row));
        if (readKind is 1 or 3) Assert.That(reader.Query("SELECT x FROM t").Count, Is.EqualTo(2));
        writer.Execute("BEGIN IMMEDIATE");
        var attempts = new List<int>();
        reader.SetBusyHandler(attempt => { attempts.Add(attempt); return attempt < 2; });
        Assert.That(reader.TryExecute(readKind == 4 ? "BEGIN IMMEDIATE" : "UPDATE t SET x=x+10"), Is.EqualTo(ResultCode.Busy));
        Assert.That(attempts, Is.EqualTo(readKind == 0 ? new[] { 0, 1, 2 } : Array.Empty<int>()));
        Assert.That(writer.GetTransactionState(), Is.EqualTo(TransactionState.Write));
        Assert.That(reader.AutoCommit, Is.EqualTo(readKind is 2 or 4));
        if (cursor is not null)
        {
            Assert.That(cursor.GetInt64(0), Is.EqualTo(1));
            Assert.That(cursor.Step(), Is.EqualTo(ResultCode.Row));
            Assert.That(cursor.GetInt64(0), Is.EqualTo(2));
            Assert.That(cursor.Step(), Is.EqualTo(ResultCode.Done));
        }
        Assert.That(reader.Query("SELECT sum(x) FROM t")[0][0].Integer, Is.EqualTo(3));
        writer.Execute("ROLLBACK");
        Assert.That(reader.TryExecute("UPDATE t SET x=x+10"), Is.EqualTo(ResultCode.Ok));
        if (!reader.AutoCommit) reader.Execute(readKind == 3 ? "RELEASE s" : "COMMIT");
        Assert.That(writer.Query("SELECT sum(x) FROM t")[0][0].Integer, Is.EqualTo(23));
        Assert.That(writer.Query("PRAGMA integrity_check")[0][0].GetText(), Is.EqualTo("ok"));
    }

    [TestCase(Durability.Normal), TestCase(Durability.Full)]
    public void ReadOfOneSchemaDoesNotSuppressBusyHandlerForAnotherSchema(Durability mode)
    {
        var vfs = new MemoryVfs();
        var options = new DatabaseOptions { Vfs = vfs, Storage = new() { Durability = mode } };
        using var writer = Database.Open("/aux.db", options);
        writer.Execute("CREATE TABLE t(x); INSERT INTO t VALUES(1)");
        using var db = Database.Open("/main.db", options);
        db.Execute("CREATE TABLE t(x); INSERT INTO t VALUES(2); ATTACH '/aux.db' AS aux; BEGIN; SELECT * FROM main.t");
        writer.Execute("BEGIN IMMEDIATE");
        var attempts = new List<int>();
        db.SetBusyHandler(attempt => { attempts.Add(attempt); return attempt < 1; });
        Assert.That(db.TryExecute("UPDATE aux.t SET x=3"), Is.EqualTo(ResultCode.Busy));
        Assert.That(attempts, Is.EqualTo(new[] { 0, 1 }));
        Assert.That(db.Query("SELECT x FROM main.t")[0][0].Integer, Is.EqualTo(2));
        writer.Execute("ROLLBACK");
        db.Execute("UPDATE aux.t SET x=3; COMMIT");
        Assert.That(writer.Query("SELECT x FROM t")[0][0].Integer, Is.EqualTo(3));
    }
}
