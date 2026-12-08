using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Storage;
using PumaDB.Values;

namespace PumaDB.Tests;

public sealed class PrivateMemoryDatabaseTests
{
    [TestCase(false,Durability.Normal)] [TestCase(false,Durability.Full)]
    [TestCase(true,Durability.Normal)] [TestCase(true,Durability.Full)]
    public void PrivateImagesRetainSpilledUndoAndCheckpointedData(bool deserialize,Durability mode)
    {
        var options=new DatabaseOptions{Storage=new(){PageSize=512,CachePages=2,UndoMemoryBytes=512,Durability=mode,AutoCheckpointPages=0,CheckpointOnClose=false}};
        using var seed=Database.Open(":memory:",options);seed.Execute("CREATE TABLE t(id INTEGER PRIMARY KEY,v BLOB);CREATE VIRTUAL TABLE f USING fts5(a,content='',contentless_delete=1);INSERT INTO f(rowid,a) VALUES(1,'alpha')");
        using var db=deserialize?Database.Deserialize(seed.Serialize(),options):Database.Open(":memory:",options);
        if(!deserialize)db.Execute("CREATE TABLE t(id INTEGER PRIMARY KEY,v BLOB);CREATE VIRTUAL TABLE f USING fts5(a,content='',contentless_delete=1);INSERT INTO f(rowid,a) VALUES(1,'alpha')");
        db.Execute("BEGIN");for(int i=1;i<=200;i++)db.Query("INSERT INTO t VALUES(?1,zeroblob(1500))",SqlValue.FromInteger(i));db.Execute("COMMIT;BEGIN;UPDATE t SET v=x'010203';SAVEPOINT s;UPDATE t SET v=zeroblob(2500);DELETE FROM f;INSERT INTO f(rowid,a) VALUES(2,'beta');ROLLBACK TO s;RELEASE s;ROLLBACK");
        Assert.That(db.Query("SELECT count(*),sum(length(v)) FROM t").Single().Select(v=>v.ToInteger()),Is.EqualTo(new long[]{200,300000}));Assert.That(db.Query("SELECT rowid FROM f WHERE f MATCH 'alpha'").Single()[0].ToInteger(),Is.EqualTo(1));
        Assert.That(db.TryCheckpoint(CheckpointMode.Truncate).Code,Is.EqualTo(ResultCode.Ok));db.Execute("UPDATE t SET v=x'0405' WHERE id=100;UPDATE f SET a='gamma' WHERE rowid=1");
        using var copy=Database.Deserialize(db.Serialize(),readOnly:true);
        Assert.That(copy.Query("SELECT length(v) FROM t WHERE id=100").Single()[0].ToInteger(),Is.EqualTo(2));Assert.That(copy.Query("SELECT rowid FROM f WHERE f MATCH 'gamma'").Single()[0].ToInteger(),Is.EqualTo(1));Assert.That(copy.Query("PRAGMA integrity_check").Single()[0].GetText(),Is.EqualTo("ok"));
        Assert.That(copy.TryExecute("DELETE FROM t"),Is.EqualTo(ResultCode.ReadOnly));
    }
}
