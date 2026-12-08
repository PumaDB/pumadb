using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Tests.Native;

namespace PumaDB.Tests;

public sealed class Fts4SelectiveLookupTests
{
    [Test]
    public void BorrowedSimpleRowsPreserveLanguagePrefixAndMutationInvalidation()
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        void Both(string sql){native.Execute(sql);db.Execute(sql);}
        void Same()
        {
            foreach(int language in new[]{0,1})foreach(string term in new[]{"common","co*","other","absent"})
                foreach(string tail in new[]{""," AND rowid>=11 ORDER BY rowid DESC LIMIT 5 OFFSET 2"})
                {
                    string sql=$"SELECT rowid FROM f WHERE f MATCH '{term}' AND lang={language}"+tail;
                    BuiltinFunctionTests.AssertRows(native.Query(sql).Rows,db.Query(sql));
                    BuiltinFunctionTests.AssertRows(native.Query(sql).Rows,db.Query(sql));
                }
        }
        Both("CREATE VIRTUAL TABLE f USING fts4(a,languageid=lang,prefix='2');WITH RECURSIVE s(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM s WHERE x<100) INSERT INTO f(docid,a,lang) SELECT x,'common token'||x,x%2 FROM s");
        Same();Both("BEGIN;SAVEPOINT s;DELETE FROM f WHERE docid=13;INSERT OR REPLACE INTO f(docid,a,lang) VALUES(15,'other',0),(101,'common',1)");Same();
        Both("ROLLBACK TO s;RELEASE s;COMMIT");Same();
        Both("INSERT INTO f(docid,a,lang) VALUES(102,'other common',1)");Same();
    }

    [TestCase(false)][TestCase(true)]
    public void NativeSegmentsUseTermAndLanguageBoundsWithPendingChanges(bool descending)
    {
        string path=Path.Combine(Path.GetTempPath(),"puma-fts4-seek-"+Guid.NewGuid()+".db");
        try
        {
            using(var native=new NativeDatabase(path))
            {
                native.Execute("PRAGMA journal_mode=WAL;CREATE VIRTUAL TABLE f USING fts4(a,b,prefix='2,3',languageid=lang,order="+(descending?"DESC":"ASC")+")");
                for(int batch=0;batch<3;batch++)native.Execute($"WITH RECURSIVE s(x) AS(VALUES({batch*4000+1}) UNION ALL SELECT x+1 FROM s WHERE x<{batch*4000+4000}) INSERT INTO f(docid,a,b,lang) SELECT x,'common café token'||printf('%08d',x)||'longtermtoproducenativeinteriorpages','common other',x%2 FROM s");
            }
            using var reference=new NativeDatabase(path);using var db=Database.Open(path,new(){Storage=new(){CheckpointOnClose=false}});
            void Same()
            {
                foreach(int language in new[]{0,1})foreach(string term in new[]{"common","absent","token00005000longtermtoproducenativeinteriorpages","token00005*","ca*","café*","common -other","common OR other","\"common café\"","common NEAR/2 café"})
                {
                    string sql=$"SELECT docid FROM f WHERE f MATCH '{term}' AND lang={language} ORDER BY docid DESC LIMIT 11 OFFSET 3";
                    var result=reference.Query(sql);Assert.That(result.ResultCode,Is.Zero,result.Error);BuiltinFunctionTests.AssertRows(result.Rows,db.Query(sql));
                }
            }
            Same();
            const string changes="BEGIN;SAVEPOINT a;DELETE FROM f WHERE docid=5000;INSERT OR REPLACE INTO f(docid,a,b,lang) VALUES(5001,'common café changed','other',0);SAVEPOINT b;INSERT INTO f(docid,a,b,lang) VALUES(15000,'common café added','other',1)";
            // Each connection receives the same changes on its own copied file
            // below; concurrent writes to a single WAL would lock correctly.
            reference.Dispose();string copy=path+".copy";db.Checkpoint(PumaDB.Storage.CheckpointMode.Truncate);File.Copy(path,copy);
            try
            {
                using var expected=new NativeDatabase(copy);expected.Execute(changes);db.Execute(changes);
                foreach(string suffix in new[]{"","ROLLBACK TO b","ROLLBACK TO a","RELEASE a;COMMIT"})
                {
                    if(suffix.Length>0){expected.Execute(suffix);db.Execute(suffix);}
                    foreach(int language in new[]{0,1}){string sql=$"SELECT docid FROM f WHERE f MATCH 'common' AND lang={language} ORDER BY docid";BuiltinFunctionTests.AssertRows(expected.Query(sql).Rows,db.Query(sql));}
                }
            }
            finally{foreach(string suffix in new[]{"","-wal","-shm"})File.Delete(copy+suffix);}
        }
        finally{foreach(string suffix in new[]{"","-wal","-shm"})File.Delete(path+suffix);}
    }
}
