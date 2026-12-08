using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Tests.Native;

namespace PumaDB.Tests;

public sealed class M16FtsSeekTests
{
    [TestCase(64),TestCase(512)]
    public void LocalPhraseAdvancePreservesIndexedGapsOverflowAndSignedBounds(int pageSize)
    {
        string path=Path.Combine(Path.GetTempPath(),"pumadb-m16-fts-seek-"+Guid.NewGuid()+".db");
        try
        {
            using var native=new NativeDatabase(path);
            native.Execute($"PRAGMA journal_mode=WAL;CREATE VIRTUAL TABLE f USING fts5(a,b,prefix='2');INSERT INTO f(f,rank) VALUES('pgsz',{pageSize});INSERT INTO f(f,rank) VALUES('automerge',0);"+
                "WITH RECURSIVE n(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<3000) INSERT INTO f(rowid,a,b) SELECT x*3-4500,CASE WHEN x%23=0 THEN replace(hex(zeroblob(300)),'00','alpha ')||'beta' WHEN x%7=0 THEN 'alpha gap beta' ELSE 'alpha beta' END,'beta alpha' FROM n;"+
                "DELETE FROM f WHERE rowid%29=0;INSERT INTO f(rowid,a,b) VALUES(-9223372036854775808,'alpha beta','beta'),(9223372036854775807,'alpha beta','beta')");
            foreach(string expression in new[]{"\"alpha beta\"","alpha AND beta","NEAR(alpha beta,0)","al* AND beta"})
            foreach(string suffix in new[]{"ORDER BY rowid","AND rowid>=1111 ORDER BY rowid LIMIT 37","AND rowid<-3000 ORDER BY rowid DESC LIMIT 19"})
            {
                using var db=Database.Open(path,new(){Storage=new(){CachePages=1,CheckpointOnClose=false}});
                string sql=$"SELECT rowid FROM f WHERE f MATCH '{expression}' {suffix}";
                BuiltinFunctionTests.AssertRows(native.Query(sql).Rows,db.Query(sql));
                BuiltinFunctionTests.AssertRows(native.Query(sql).Rows,db.Query(sql));
            }
        }
        finally{foreach(string suffix in new[]{"","-wal","-shm"})File.Delete(path+suffix);}
    }
}
