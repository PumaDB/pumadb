using System.Text;
using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Platform;
using PumaDB.Storage;

namespace PumaDB.Tests;

[TestFixture]
public sealed class RollbackRecoveryTests
{
    [TestCase("ROLLBACK",false)]
    [TestCase("ROLLBACK TRANSACTION",true)]
    [TestCase("ROLLBACK TRANSACTION ignored;",false)]
    [TestCase("; /* recovery */ ROLLBACK TRANSACTION \"TO\";",true)]
    public void FullRollbackCanBePreparedAfterPagerFailure(string sql,bool utf8)
    {
        var vfs=new MemoryVfs(); using var db=Open(vfs);
        using var blob=db.OpenBlob("t","b",1,writable:true);
        FailWrite(vfs,blob);
        db.Limits.Set(LimitCategory.Schema,0);
        var prepared=utf8?db.Prepare(Encoding.UTF8.GetBytes(sql)):db.Prepare(sql);
        Assert.That(prepared.Code,Is.EqualTo(ResultCode.Ok),db.LastError?.Message);
        using var rollback=prepared.Statement!;
        Assert.That(rollback.Step(),Is.EqualTo(ResultCode.Done),db.LastError?.Message);
        AssertRecovered(db,blob);
    }

    [Test]
    public void PreviouslyPreparedRollbackCanStepAfterPagerFailureAndLoweredSchemaLimit()
    {
        var vfs=new MemoryVfs(); using var db=Open(vfs);
        using var rollback=db.Prepare("ROLLBACK").Statement!;
        using var blob=db.OpenBlob("t","b",1,writable:true);
        FailWrite(vfs,blob);
        db.Limits.Set(LimitCategory.Schema,0);
        Assert.That(rollback.Step(),Is.EqualTo(ResultCode.Done),db.LastError?.Message);
        AssertRecovered(db,blob);
    }

    [Test]
    public void RecoveryBypassRetainsSyntaxSqlLengthOpcodeLimitsAndRollbackToBoundary()
    {
        var vfs=new MemoryVfs(); using var db=Open(vfs);
        db.Execute("SAVEPOINT keep");
        using var blob=db.OpenBlob("t","b",1,writable:true);
        FailWrite(vfs,blob);
        Assert.That(db.Prepare("ROLLBACK TO").Code,Is.EqualTo(ResultCode.Error));
        Assert.That(db.Prepare("ROLLBACK TO keep").Code,Is.EqualTo(ResultCode.AbortRollback));
        int sqlLimit=db.Limits.Set(LimitCategory.SqlLength,3);
        Assert.That(db.Prepare("ROLLBACK").Code,Is.EqualTo(ResultCode.TooBig));
        db.Limits.Set(LimitCategory.SqlLength,sqlLimit);
        int operationLimit=db.Limits.Set(LimitCategory.VdbeOperations,3);
        Assert.That(db.Prepare("ROLLBACK").Code,Is.EqualTo(ResultCode.NoMemory));
        db.Limits.Set(LimitCategory.VdbeOperations,operationLimit);
        Assert.That(db.AutoCommit,Is.False);
        db.Execute("ROLLBACK");
        AssertRecovered(db,blob);
        using var noTransaction=db.Prepare("ROLLBACK").Statement!;
        Assert.That(noTransaction.Step(),Is.EqualTo(ResultCode.Error));
        Assert.That(db.LastError?.Message,Does.Contain("no transaction is active"));
    }

    private static Database Open(MemoryVfs vfs)
    {
        var db=Database.Open("/rollback-recovery.db",new()
        {
            Vfs=vfs,
            Storage=new(){PageSize=512,CachePages=2,UndoMemoryBytes=0,Durability=Durability.Normal,AutoCheckpointPages=0,CheckpointOnClose=false}
        });
        db.Execute("CREATE TABLE t(id INTEGER PRIMARY KEY,b BLOB); INSERT INTO t VALUES(1,zeroblob(16000)); BEGIN");
        return db;
    }

    private static void FailWrite(MemoryVfs vfs,BlobHandle blob)
    {
        vfs.ClearOperations(); vfs.EnqueueFault(new(VfsOperationKind.Write));
        try { Assert.Throws<VfsException>(()=>blob.Write(7000,[7,8,9])); }
        finally { vfs.ClearFaults(); }
        Assert.That(vfs.Operations.Single(operation=>operation.Kind==VfsOperationKind.Write).Path,Does.Contain("-puma-undo-"));
        Assert.That(Assert.Throws<EngineException>(()=>blob.ReadAll())!.Code,Is.EqualTo(ResultCode.AbortRollback));
    }

    private static void AssertRecovered(Database db,BlobHandle expired)
    {
        Assert.That(db.AutoCommit,Is.True);
        // Rollback trips the surviving writer with the extended abort code.
        Assert.That(Assert.Throws<EngineException>(()=>expired.ReadAll())!.Code,Is.EqualTo(ResultCode.AbortRollback));
        db.Limits.Set(LimitCategory.Schema,EngineLimits.MaximumSchemaObjects);
        Assert.That(db.Query("SELECT b FROM t")[0][0].Bytes.ToArray(),Is.EqualTo(new byte[16000]));
    }
}
