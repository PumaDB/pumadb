using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Platform;
using PumaDB.Storage;
using PumaDB.Tests.Native;

namespace PumaDB.Tests;

public sealed class M17FtsMergeTests
{
    [TestCase(false,Durability.Normal)][TestCase(false,Durability.Full)]
    [TestCase(true,Durability.Normal)][TestCase(true,Durability.Full)]
    public void MergePublicationFaultsPreserveNativeReadableContent(bool five,Durability durability)
    {
        DatabaseOptions Options(MemoryVfs fs)=>new(){Vfs=fs,Storage=new(){PageSize=512,CachePages=2,Durability=durability,AutoCheckpointPages=0,CheckpointOnClose=false,UndoMemoryBytes=1024}};
        (MemoryVfs,Database) Fixture()
        {
            var fs=new MemoryVfs();var db=Database.Open("/merge",Options(fs));
            db.Execute(five?"CREATE VIRTUAL TABLE f USING fts5(a,prefix='2 3');INSERT INTO f(f,rank) VALUES('automerge',0);INSERT INTO f(f,rank) VALUES('crisismerge',1000);INSERT INTO f(f,rank) VALUES('pgsz',64)":"CREATE VIRTUAL TABLE f USING fts4(a,prefix='2,3');INSERT INTO f(f) VALUES('automerge=0')");
            for(int batch=0;batch<5;batch++)db.Execute($"WITH RECURSIVE s(x) AS(VALUES({batch*24+1}) UNION ALL SELECT x+1 FROM s WHERE x<{(batch+1)*24}) INSERT INTO f(rowid,a) SELECT x,'common alpha token'||x FROM s");
            db.Execute("DELETE FROM f WHERE rowid%11=0;UPDATE f SET a='replacement common token'||rowid WHERE rowid%13=0");
            Assert.That(db.Checkpoint(CheckpointMode.Truncate).Code,Is.EqualTo(ResultCode.Ok));return(fs,db);
        }
        var (traceFs,traceDb)=Fixture();VfsOperation[] trace;long[] expected;
        using(traceDb)
        {
            expected=traceDb.Query("SELECT rowid FROM f WHERE f MATCH 'common' ORDER BY rowid").Select(r=>r[0].ToInteger()).ToArray();
            traceFs.ClearOperations();traceDb.Execute("INSERT INTO f(f) VALUES('optimize')");
            trace=traceFs.Operations.Where(o=>o.Path==System.IO.Path.GetFullPath("/merge-wal") && o.Kind is VfsOperationKind.Write or VfsOperationKind.Sync).ToArray();
        }
        var writes=Enumerable.Range(0,trace.Length).Where(i=>trace[i].Kind==VfsOperationKind.Write).ToArray();Assert.That(writes,Is.Not.Empty);
        var points=new[]{writes[0],writes[writes.Length/2],writes[^1]}.Concat(Enumerable.Range(0,trace.Length).Where(i=>trace[i].Kind==VfsOperationKind.Sync)).Distinct().ToArray();
        string path=Path.Combine(Path.GetTempPath(),"puma-m17-merge-fault-"+Guid.NewGuid()+".db");
        try
        {
            foreach(int point in points)foreach(bool after in new[]{false,true})
            {
                var (fs,db)=Fixture();var operation=trace[point];int skip=trace.Take(point).Count(o=>o.Kind==operation.Kind);
                fs.EnqueueFault(new(operation.Kind,Skip:skip,After:after,Path:"/merge-wal"));bool faulted=false;
                try{db.Execute("INSERT INTO f(f) VALUES('optimize')");}catch(Exception error)when(error is EngineException or VfsException){faulted=true;}
                Assert.That(faulted,Is.True,$"{five}/{durability}: missed {point}, after={after}");
                fs.ClearFaults();fs.Crash();try{db.Dispose();}catch(IOException){}
                using var recovered=Database.Open("/merge",Options(fs));
                recovered.Execute("INSERT INTO f(f) VALUES('integrity-check')");
                const string query="SELECT rowid FROM f WHERE f MATCH 'common' ORDER BY rowid";
                Assert.That(recovered.Query(query).Select(r=>r[0].ToInteger()),Is.EqualTo(expected));
                File.WriteAllBytes(path,recovered.Serialize());
                using(var native=new NativeDatabase(path)){native.Execute("INSERT INTO f(f) VALUES('integrity-check')");BuiltinFunctionTests.AssertRows(native.Query(query).Rows,recovered.Query(query));}
                foreach(string suffix in new[]{"","-wal","-shm"})File.Delete(path+suffix);
            }
            TestContext.WriteLine($"{points.Length*2} WAL publication failure histories; native integrity checked after recovery.");
        }
        finally{foreach(string suffix in new[]{"","-wal","-shm"})File.Delete(path+suffix);}
    }

    [TestCase(false)][TestCase(true)]
    public void Fts4StreamingMergePreservesLargeDoclistsTombstonesAndRollback(bool descending)
    {
        string path=Path.Combine(Path.GetTempPath(),"puma-m17-fts4-merge-"+Guid.NewGuid()+".db");
        try
        {
            using(var native=new NativeDatabase(path))
            {
                native.Execute("PRAGMA journal_mode=WAL;CREATE VIRTUAL TABLE f USING fts4(a,b,languageid=lid,prefix='2,3',order="+(descending?"DESC":"ASC")+");INSERT INTO f(f) VALUES('automerge=0')");
                for(int batch=0;batch<8;batch++)native.Execute($"WITH RECURSIVE s(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM s WHERE x<90) INSERT OR REPLACE INTO f(rowid,a,b,lid) SELECT x+{batch*71}-100,'common alpha token'||x||' '||replace(printf('%.*c',CASE WHEN x=1 THEN 4000 ELSE 5 END,'x'),'x','common '),'beta common',{batch%2} FROM s");
                native.Execute("DELETE FROM f WHERE rowid IN(-99,0,7,90);INSERT OR REPLACE INTO f(rowid,a,b,lid) VALUES(0,'replacement common','beta',1),(7,'replacement common','beta',0)");
            }
            using(var db=Database.Open(path,new(){Storage=new(){CheckpointOnClose=false}}))
            {
                var expected=new Dictionary<string,List<string>>();
                foreach(int language in new[]{0,1})foreach(string term in new[]{"common","alpha","co*","replacement","\"beta common\""})
                {
                    string sql=$"SELECT rowid,a,b FROM f WHERE f MATCH '{term}' AND lid={language} ORDER BY rowid";
                    expected.Add(sql,db.Query(sql).Select(r=>string.Join('|',r.Select(v=>v.ToString()))).ToList());
                }
                string Geometry()=>string.Join(';',db.Query("SELECT level,idx,start_block,end_block,hex(root) FROM f_segdir ORDER BY level,idx").Select(r=>string.Join('|',r.Select(v=>v.ToString()))));
                string before=Geometry();
                Assert.That(db.TryExecute("INSERT INTO f(f) VALUES('merge=16,2'),('invalid')"),Is.EqualTo(ResultCode.Error));Assert.That(Geometry(),Is.EqualTo(before));
                db.Execute("BEGIN;SAVEPOINT s;INSERT INTO f(f) VALUES('optimize');ROLLBACK TO s;RELEASE s;COMMIT");Assert.That(Geometry(),Is.EqualTo(before));
                for(int step=0;step<12;step++)db.Execute("INSERT INTO f(f) VALUES('merge=16,2')");
                db.Execute("INSERT INTO f(f) VALUES('optimize');INSERT INTO f(f) VALUES('integrity-check')");
                foreach(var (sql,rows) in expected)Assert.That(db.Query(sql).Select(r=>string.Join('|',r.Select(v=>v.ToString()))),Is.EqualTo(rows));
                string completed=Geometry();db.Execute("INSERT INTO f(f) VALUES('optimize')");Assert.That(Geometry(),Is.EqualTo(completed));
                Assert.That(db.TryCheckpoint(CheckpointMode.Truncate).Code,Is.EqualTo(ResultCode.Ok));
            }
            using(var native=new NativeDatabase(path))native.Execute("INSERT INTO f(f) VALUES('integrity-check');INSERT INTO f(rowid,a,b,lid) VALUES(9999,'native common','beta',0);INSERT INTO f(f) VALUES('merge=2,2')");
            using var reopened=Database.Open(path);using var oracle=new NativeDatabase(path);
            const string query="SELECT rowid,a,b FROM f WHERE f MATCH 'common' ORDER BY rowid DESC";
            BuiltinFunctionTests.AssertRows(oracle.Query(query).Rows,reopened.Query(query));
        }
        finally{foreach(string suffix in new[]{"","-wal","-shm"})File.Delete(path+suffix);}
    }
}
