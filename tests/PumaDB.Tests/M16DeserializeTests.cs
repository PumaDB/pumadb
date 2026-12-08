using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Storage;

namespace PumaDB.Tests;

public sealed class M16DeserializeTests
{
    [TestCase(1,Durability.Normal),TestCase(512,Durability.Full)]
    public void ActualPagerRetainsOptionsAndImagePageSize(int cache,Durability durability)
    {
        using var seed=Database.Open(":memory:",new(){Storage=new(){PageSize=512}});
        seed.Execute("CREATE TABLE t(id INTEGER PRIMARY KEY,b BLOB);INSERT INTO t VALUES(1,zeroblob(1400))");
        byte[] image=seed.Serialize();
        var storage=new PagerOptions{PageSize=4096,CachePages=cache,UndoMemoryBytes=512,Durability=durability,AutoCheckpointPages=0,
            FullFileSync=true,CheckpointFullFileSync=true,DatabaseMmapBytes=4096,JournalSizeLimit=8192};
        using var db=Database.Deserialize(image,new(){Storage=storage,QueryMemoryBytes=4096});Array.Clear(image);
        var live=db.Main.Pager.Options;
        Assert.Multiple(()=>
        {
            Assert.That(live.CachePages,Is.EqualTo(cache));Assert.That(db.Query("PRAGMA cache_size")[0][0].Integer,Is.EqualTo(cache));
            Assert.That(live.PageSize,Is.EqualTo(512));Assert.That(live.UndoMemoryBytes,Is.EqualTo(512));
            Assert.That(live.Durability,Is.EqualTo(durability));Assert.That(live.AutoCheckpointPages,Is.Zero);
            Assert.That(live.FullFileSync,Is.True);Assert.That(live.CheckpointFullFileSync,Is.True);
            Assert.That(live.DatabaseMmapBytes,Is.EqualTo(4096));Assert.That(live.JournalSizeLimit,Is.EqualTo(8192));
            Assert.That(live.CheckpointOnClose,Is.False);Assert.That(db.QueryMemoryBytes,Is.EqualTo(4096));
        });
        db.Execute("BEGIN;UPDATE t SET b=zeroblob(10000);SAVEPOINT s;DELETE FROM t;ROLLBACK TO s;RELEASE s;ROLLBACK");
        Assert.That(db.Query("SELECT length(b) FROM t")[0][0].Integer,Is.EqualTo(1400));
        Assert.That(db.TryCheckpoint(CheckpointMode.Truncate).Code,Is.EqualTo(ResultCode.Ok));
    }
    [TestCase(true,false,false),TestCase(false,true,false),TestCase(false,false,true)]
    public void ReadOnlyAndImmutablePoliciesAreHonored(bool readOnly,bool storageReadOnly,bool immutable)
    {
        using var seed=Database.Open(":memory:");seed.Execute("CREATE TABLE t(a);INSERT INTO t VALUES(7)");
        using var db=Database.Deserialize(seed.Serialize(),new(){Storage=new(){CachePages=3,ReadOnly=storageReadOnly,Immutable=immutable}},readOnly);
        Assert.That(db.Query("SELECT a FROM t")[0][0].Integer,Is.EqualTo(7));
        Assert.That(db.TryExecute("INSERT INTO t VALUES(8)"),Is.EqualTo(ResultCode.ReadOnly));
        Assert.That(db.Main.Pager.Options.CachePages,Is.EqualTo(3));
    }
    [Test]
    public void InvalidOptionsTruncatedImageAndSizeLimitsFailWithoutRetainedConnection()
    {
        using var seed=Database.Open(":memory:");seed.Execute("CREATE TABLE t(a)");byte[] image=seed.Serialize();
        Assert.Throws<ArgumentOutOfRangeException>(()=>Database.Deserialize(image,new(){Storage=new(){CachePages=0}}));
        var size=Assert.Throws<EngineException>(()=>Database.Deserialize(image,maximumBytes:image.Length-1));Assert.That(size!.Code,Is.EqualTo(ResultCode.TooBig));
        Assert.Throws<EngineException>(()=>Database.Deserialize(image.AsSpan(0,511)));
        // A failed image must not invalidate another live connection.
        seed.Execute("INSERT INTO t VALUES(1)");Assert.That(seed.Query("SELECT a FROM t")[0][0].Integer,Is.EqualTo(1));
    }
}
