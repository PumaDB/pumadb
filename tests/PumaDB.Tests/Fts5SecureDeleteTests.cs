using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Storage;
using PumaDB.Tests.Native;

namespace PumaDB.Tests;

public sealed class Fts5SecureDeleteTests
{
    [TestCase(false),TestCase(true)]
    public void SecureDeleteDoesNotVisitUnusedDamage(bool none)
    {
        string path=Path.Combine(Path.GetTempPath(),"puma-fts5-damage-"+Guid.NewGuid()+".db");
        try
        {
            using(var native=new NativeDatabase(path))
            {
                native.Execute("PRAGMA journal_mode=WAL;CREATE VIRTUAL TABLE t USING fts5(content"+(none?",detail=none":"")+");"+
                    "INSERT INTO t(t,rank) VALUES('secure-delete',1);BEGIN");
                string value=none?"aaa":string.Join(' ',Enumerable.Repeat("aaa",500));
                for(int i=0;i<(none?8000:50);i++)native.Execute("INSERT INTO t(content) VALUES('"+value+"')");
                native.Execute("COMMIT;INSERT INTO t(t) VALUES('optimize')");
                if(none)native.Execute("UPDATE t_data SET block=X'00040f7d9f49"+string.Concat(Enumerable.Repeat("01",3958))+"80' WHERE id=137438953474");
                else native.Execute("UPDATE t_data SET block=X'00000009043061616104ffffffff07' WHERE id=(SELECT (segid<<37)+(pgno>>1) FROM t_idx LIMIT 1)");
            }
            // Both engines receive identical bytes, including the damaged
            // footer/rowid. The corruption is outside the requested deletion.
            File.Copy(path,path+".oracle");
            using var oracle=new NativeDatabase(path+".oracle");using var db=Database.Open(path);
            string delete="DELETE FROM t WHERE rowid="+(none?7999:3);
            oracle.Execute(delete);db.Execute(delete);
            BuiltinFunctionTests.AssertRows(oracle.Query("SELECT rowid,content FROM t ORDER BY rowid").Rows,
                db.Query("SELECT rowid,content FROM t ORDER BY rowid"));
        }
        finally{foreach(string name in new[]{path,path+".oracle"})foreach(string suffix in new[]{"","-wal","-shm"})File.Delete(name+suffix);}
    }

    private static string Setup(string detail,int pageSize,bool priorUpdates=true) =>
        "CREATE VIRTUAL TABLE f USING fts5(a,b,prefix='2,3',detail="+detail+");"+
        "INSERT INTO f(f,rank) VALUES('automerge',0),('crisismerge',1000),('pgsz',"+pageSize+");"+
        "WITH n(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<600) " +
        "INSERT INTO f(rowid,a,b) SELECT x,printf('alpha alps word%03d',x%13),"+
        "CASE WHEN x%19=0 THEN replace(hex(zeroblob(300)),'00','alpha ') ELSE 'beta' END FROM n;"+
        (priorUpdates?"UPDATE f SET a=a||' updated' WHERE rowid%5=0;":"")+
        "INSERT INTO f(f,rank) VALUES('secure-delete',1)";

    [TestCase("full",32),TestCase("full",128)]
    [TestCase("column",32),TestCase("column",128)]
    [TestCase("none",32),TestCase("none",128)]
    public void ErasedPostingsKeepOverflowPrefixAndSavepointContracts(string detail,int pageSize)
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        void Execute(string sql)
        {
            native.Execute(sql);
            try{db.Execute(sql);}
            catch
            {
                TestContext.WriteLine(sql);
                foreach(var row in db.Query("SELECT id,hex(substr(block,1,48)) FROM f_data WHERE id>10 AND id%137438953472=1"))
                    TestContext.WriteLine(row[0].ToInteger()+" "+row[1].GetText());
                throw;
            }
        }
        void Check()
        {
            foreach(string term in new[]{"alpha","al*","word00*","updated","beta"})
            foreach(string direction in new[]{"ASC","DESC"})
            {
                string query="SELECT rowid,a,b FROM f WHERE f MATCH '"+term+"' ORDER BY rowid "+direction;
                var expected=native.Query(query);
                Assert.That(expected.ResultCode,Is.Zero,query);
                var actual=db.Query(query);
                Assert.That(actual.Count,Is.EqualTo(expected.Rows.Length),query);
                BuiltinFunctionTests.AssertRows(expected.Rows,actual);
            }
            Execute("INSERT INTO f(f) VALUES('integrity-check')");
        }
        // The pinned native detail=none writer has a separate regression for
        // pre-existing update markers (covered below). Exercise its successful
        // replacement path after secure mode has been enabled here.
        Execute(Setup(detail,pageSize,priorUpdates:detail!="none"));
        if(detail=="none")Execute("UPDATE f SET a=a||' updated' WHERE rowid%5=0");
        Execute("BEGIN;SAVEPOINT original;DELETE FROM f WHERE rowid%3=0;INSERT INTO f(f) VALUES('flush')");
        Check();
        Execute("ROLLBACK TO original;RELEASE original;COMMIT");
        Check();
        // Multiple replacements in one pending batch must retain delete intent
        // even when its final positions replace the empty deletion entry.
        Execute("BEGIN;UPDATE f SET a='alpha changed' WHERE rowid=1;"+
            "UPDATE f SET a='alpha final' WHERE rowid=1;DELETE FROM f WHERE rowid%3=0;COMMIT");
        Check();
        Execute("DELETE FROM f;INSERT INTO f(f) VALUES('integrity-check')");
        Assert.That(db.Query("SELECT rowid FROM f WHERE f MATCH 'alpha'"),Is.Empty);
        Assert.That(db.Query("SELECT count(*) FROM f")[0][0].Integer,Is.Zero);
    }

    [Test]
    public void DetailNoneSecureDeletionKeepsOlderUpdateSuppression()
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        string setup=Setup("none",32);
        db.Execute(setup);native.Execute(setup);
        const string delete="DELETE FROM f WHERE rowid%3=0";
        db.Execute(delete);native.Execute(delete);
        const string query="SELECT rowid,a,b FROM f WHERE f MATCH 'alpha' ORDER BY rowid";
        // The pinned fts5DoSecureDelete writes 0x01 when retaining a delete
        // marker, including detail=none, whose marker is actually 0x00.
        // Record the native defect explicitly; preserve the valid format here.
        Assert.That(native.Query(query).ResultCode,Is.EqualTo(11));
        var expected=Enumerable.Range(1,600).Where(i=>i%3!=0).Select(i=>(long)i).ToArray();
        Assert.That(db.Query(query).Select(r=>r[0].Integer),Is.EqualTo(expected));
        db.Execute("INSERT INTO f(f) VALUES('integrity-check')");
    }

    [TestCase(false,Durability.Normal),TestCase(true,Durability.Normal)]
    [TestCase(false,Durability.Full),TestCase(true,Durability.Full)]
    public void BothEnginesContinueSecureDeletesOnTheSameFile(bool nativeStarts,Durability durability)
    {
        string path=Path.Combine(Path.GetTempPath(),"puma-fts5-erase-"+Guid.NewGuid()+".db");
        DatabaseOptions options=new(){Storage=new(){Durability=durability}};
        try
        {
            if(nativeStarts)
            {using var native=new NativeDatabase(path);native.Execute("PRAGMA journal_mode=WAL;"+Setup("full",64));}
            else
            {using var db=Database.Open(path,options);db.Execute(Setup("full",64));}
            using(var db=Database.Open(path,options))
                db.Execute("DELETE FROM f WHERE rowid%3=0;INSERT INTO f(f) VALUES('integrity-check')");
            using(var native=new NativeDatabase(path))
            {
                native.Execute("PRAGMA synchronous="+durability.ToString().ToUpperInvariant());
                native.Execute("INSERT INTO f(f) VALUES('integrity-check');DELETE FROM f WHERE rowid%5=0");
            }
            using(var db=Database.Open(path,options))
            {
                db.Execute("INSERT INTO f(f) VALUES('integrity-check')");
                Assert.That(db.Query("SELECT count(*) FROM f WHERE f MATCH 'alpha'")[0][0].Integer,Is.EqualTo(320));
                db.Execute("UPDATE f SET a='survivor' WHERE rowid=1");
            }
            using var oracle=new NativeDatabase(path);
            oracle.Execute("INSERT INTO f(f) VALUES('integrity-check')");
            Assert.That(oracle.Query("SELECT rowid FROM f WHERE f MATCH 'survivor'").Rows[0][0].Integer,Is.EqualTo(1));
        }
        finally{foreach(string suffix in new[]{"","-wal","-shm"})File.Delete(path+suffix);}
    }
}
