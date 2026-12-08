using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Storage;
using PumaDB.Tests.Native;
namespace PumaDB.Tests;

[NonParallelizable,Category("Interop"),Category("ProcessCrash")]
public sealed class ExtensionRecoveryTests
{
    [TestCase(Durability.Normal,"uncommitted",false)][TestCase(Durability.Full,"uncommitted",false)]
    [TestCase(Durability.Normal,"frame-header-written",false)][TestCase(Durability.Full,"frame-header-written",false)]
    [TestCase(Durability.Normal,"commit-published",true)][TestCase(Durability.Full,"commit-synced",true)]
    public void ManagedDoclistIndexesRecoverWithTheirSegmentAndDirectory(Durability mode,string stage,bool committed)
    {
        string directory=StorageTests.NewDirectory();var options=new DatabaseOptions{Storage=new(){Durability=mode,AutoCheckpointPages=0,CheckpointOnClose=false}};
        try
        {
            string path=Path.Combine(directory,"original.db");
            using(var db=Database.Open(path,options)){db.Execute("CREATE VIRTUAL TABLE f USING fts5(a,prefix='2');INSERT INTO f(f,rank) VALUES('pgsz',64);INSERT INTO f VALUES('original')");Assert.That(db.Checkpoint(CheckpointMode.Truncate).Code,Is.EqualTo(ResultCode.Ok));}
            StorageProcessTests.KillAtStage(path,mode,"fts-doclist",stage);
            string managed=StorageProcessTests.CopyImage(path,Path.Combine(directory,"managed")),native=StorageProcessTests.CopyImage(path,Path.Combine(directory,"native"));
            using var db2=Database.Open(managed,options);using var n=new NativeDatabase(native);
            foreach(string sql in new[]{"SELECT count(*) FROM f","SELECT rowid FROM f WHERE f MATCH 'common' AND rowid>=2990 ORDER BY rowid LIMIT 4","SELECT rowid FROM f WHERE f MATCH 'co*' ORDER BY rowid DESC LIMIT 4"})
            {var result=n.Query(sql);Assert.That(result.ResultCode,Is.Zero,result.Error);BuiltinFunctionTests.AssertRows(result.Rows,db2.Query(sql));}
            Assert.That(db2.Query("SELECT count(*) FROM f")[0][0].Integer,Is.EqualTo(committed?3001:1));
            Assert.That(db2.Query("SELECT count(*) FROM f_idx WHERE (pgno&1)!=0")[0][0].Integer>0,Is.EqualTo(committed));
            n.Execute("INSERT INTO f(f) VALUES('integrity-check')");db2.Execute("INSERT INTO f(f) VALUES('integrity-check')");
            Assert.That(db2.Query("PRAGMA integrity_check")[0][0].GetText(),Is.EqualTo("ok"));
        }
        finally{Directory.Delete(directory,true);}
    }
    [TestCase(Durability.Normal,"uncommitted",false)] [TestCase(Durability.Full,"uncommitted",false)]
    [TestCase(Durability.Normal,"frame-header-written",false)] [TestCase(Durability.Full,"frame-header-written",false)]
    [TestCase(Durability.Normal,"commit-published",true)] [TestCase(Durability.Full,"commit-synced",true)]
    [TestCase(Durability.Normal,"acknowledged",true)] [TestCase(Durability.Full,"acknowledged",true)]
    public void ProcessTerminationRecoversAllExtensionsAtomically(Durability mode,string stage,bool committed)
    {
        string directory=StorageTests.NewDirectory();var options=new DatabaseOptions{Storage=new PagerOptions{Durability=mode,AutoCheckpointPages=0,CheckpointOnClose=false}};
        try
        {
            string path=Path.Combine(directory,"original.db");
            using(var db=Database.Open(path,options)){db.Execute("CREATE VIRTUAL TABLE f4 USING fts4(body);CREATE VIRTUAL TABLE f5 USING fts5(body);CREATE VIRTUAL TABLE f5c USING fts5(body,content='',contentless_delete=1);INSERT INTO f5c(f5c,rank) VALUES('automerge',0);INSERT INTO f5c(f5c,rank) VALUES('deletemerge',0);CREATE VIRTUAL TABLE r USING rtree(id,x0,x1);INSERT INTO f4 VALUES('original engine');INSERT INTO f5 VALUES('original engine');INSERT INTO f5c VALUES('original engine');INSERT INTO r VALUES(1,1,2)");Assert.That(db.TryCheckpoint(CheckpointMode.Truncate).Code,Is.EqualTo(ResultCode.Ok));}
            StorageProcessTests.KillAtStage(path,mode,"extensions",stage);
            string managed=StorageProcessTests.CopyImage(path,Path.Combine(directory,"managed")),native=StorageProcessTests.CopyImage(path,Path.Combine(directory,"native"));
            using var db2=Database.Open(managed,options);using var n=new NativeDatabase(native);
            foreach(string table in new[]{"f4","f5","f5c"})
            {
                string query="SELECT rowid,body FROM "+table+" WHERE "+table+" MATCH '"+(committed?"wal":"original")+"' ORDER BY rowid";var expected=n.Query(query);Assert.That(expected.ResultCode,Is.Zero,expected.Error);Assert.That(expected.Rows.Length,Is.EqualTo(committed?2:1));BuiltinFunctionTests.AssertRows(expected.Rows,db2.Query(query));
                string absent="SELECT rowid FROM "+table+" WHERE "+table+" MATCH '"+(committed?"original":"wal")+"'";Assert.That(n.Query(absent).Rows,Is.Empty);Assert.That(db2.Query(absent),Is.Empty);
                n.Execute("INSERT INTO "+table+"("+table+") VALUES('integrity-check')");db2.Execute("INSERT INTO "+table+"("+table+") VALUES('integrity-check')");
            }
            Assert.That(db2.Query("SELECT count(*) FROM f5c_data WHERE id>=9007199254740992").Single()[0].ToInteger()>0,Is.EqualTo(committed));
            BuiltinFunctionTests.AssertRows(n.Query("SELECT * FROM r ORDER BY id").Rows,db2.Query("SELECT * FROM r ORDER BY id"));Assert.That(db2.Query("SELECT rtreecheck('r')")[0][0].GetText(),Is.EqualTo("ok"));Assert.That(n.Query("SELECT rtreecheck('r')").Rows[0][0].Text,Is.EqualTo("ok"));
            Assert.That(db2.Query("PRAGMA integrity_check")[0][0].GetText(),Is.EqualTo("ok"));
        }
        finally{Directory.Delete(directory,true);}
    }
}
