using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Tests.Native;

namespace PumaDB.Tests;

public sealed class FtsWriteOptimizationTests
{
    [TestCase(false)][TestCase(true)]
    public void Fts4DocsizeForEmptyRowsDoesNotInventHistoricalPostings(bool external)
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        void Both(string sql){native.Execute(sql);db.Execute(sql);}
        Both("CREATE TABLE content(a);CREATE VIRTUAL TABLE f USING fts4(a,content='"+(external?"content":"")+"');INSERT INTO content(rowid,a) VALUES(1,'');INSERT INTO f(rowid,a) VALUES(1,'');INSERT INTO f(rowid,a) VALUES(1,'')");
        Both("UPDATE content SET a='added' WHERE rowid=1;INSERT INTO f(rowid,a) VALUES(1,'added')");
        const string sql="SELECT rowid FROM f WHERE f MATCH 'added'";
        BuiltinFunctionTests.AssertRows(native.Query(sql).Rows,db.Query(sql));
        Both("INSERT INTO f(f) VALUES('integrity-check')");
    }

    [TestCase("fts4",false)][TestCase("fts4",true)][TestCase("fts5",false)]
    public void ColdLegacyAndExternalInsertsUseDocsizeWithoutHistoricalPostings(string module,bool external)
    {
        string path=Path.Combine(Path.GetTempPath(),"puma-fts-insert-"+Guid.NewGuid()+".db"),copy=path+".copy";
        try
        {
            using(var seed=new NativeDatabase(path))
            {
                seed.Execute("PRAGMA journal_mode=WAL;CREATE TABLE content(a);CREATE VIRTUAL TABLE f USING "+module+"(a,content='"+(external?"content":"")+"',prefix='2');WITH RECURSIVE s(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM s WHERE x<500) INSERT INTO content(rowid,a) SELECT x,'original token'||x FROM s;INSERT INTO f(rowid,a) SELECT rowid,a FROM content");
            }
            File.Copy(path,copy);using var native=new NativeDatabase(path);using var db=Database.Open(copy);
            void Both(string sql){native.Execute(sql);db.Execute(sql);}
            void Same()
            {
                foreach(string term in new[]{"original","added","ad*","discarded"})
                {string sql="SELECT rowid FROM f WHERE f MATCH '"+term+"' ORDER BY rowid";BuiltinFunctionTests.AssertRows(native.Query(sql).Rows,db.Query(sql));}
                Both("INSERT INTO f(f) VALUES('integrity-check')");
            }
            Both("BEGIN;INSERT INTO content(rowid,a) VALUES(501,'added row');INSERT INTO f(rowid,a) VALUES(501,'added row');SAVEPOINT s;INSERT INTO content(rowid,a) VALUES(502,'discarded row');INSERT INTO f(rowid,a) VALUES(502,'discarded row')");
            var table=db.ResolveTable(new("main","f")).Virtual!.Table;
            Assert.That(typeof(PumaDB.Extensions.FtsTable).GetField("_partial5",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance)!.GetValue(table),Is.True);
            Same();Both("ROLLBACK TO s;RELEASE s;COMMIT");Same();
            Both("BEGIN;INSERT INTO content(rowid,a) VALUES(503,'discarded row');INSERT INTO f(rowid,a) VALUES(503,'discarded row');ROLLBACK");Same();
        }
        finally{foreach(string file in new[]{path,copy})foreach(string suffix in new[]{"","-wal","-shm"})File.Delete(file+suffix);}
    }

    [TestCase(1)][TestCase(0)]
    public void ExternalInsertsKeepPendingViewsAndReplacementRollback(int columnSize)
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        void Both(string sql){native.Execute(sql);db.Execute(sql);}
        void Same()
        {
            foreach(string term in new[]{"original","added","changed","again"})
            {string sql="SELECT rowid FROM f WHERE f MATCH '"+term+"' ORDER BY rowid";BuiltinFunctionTests.AssertRows(native.Query(sql).Rows,db.Query(sql));}
            Both("INSERT INTO f(f) VALUES('integrity-check')");
        }
        Both("CREATE TABLE content(id INTEGER PRIMARY KEY,a);CREATE VIRTUAL TABLE f USING fts5(a,content='content',content_rowid='id',columnsize="+columnSize+");INSERT INTO f(f,rank) VALUES('automerge',0);WITH RECURSIVE s(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM s WHERE x<500) INSERT INTO content SELECT x,'original token'||x FROM s;INSERT INTO f(rowid,a) SELECT id,a FROM content");
        Both("INSERT INTO content VALUES(501,'added row');INSERT INTO f(rowid,a) VALUES(501,'added row')");
        if(columnSize==1)
        {
            var table=db.ResolveTable(new("main","f")).Virtual!.Table;
            Assert.That(typeof(PumaDB.Extensions.FtsTable).GetField("_partial5",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance)!.GetValue(table),Is.True);
        }
        Same();
        Both("BEGIN;SAVEPOINT s;INSERT OR REPLACE INTO f(rowid,a) VALUES(501,'changed row');ROLLBACK TO s;RELEASE s;COMMIT");Same();
        // External content can already have changed when a delete command
        // supplies its old indexed text. Historical removal stays correct.
        Both("UPDATE content SET a='again row' WHERE id=501;INSERT INTO f(f,rowid,a) VALUES('delete',501,'added row');INSERT INTO f(rowid,a) VALUES(501,'again row')");Same();
    }

    [TestCase("fts4(a,b,notindexed=b,prefix='2,3')")]
    [TestCase("fts4(a,b,notindexed=b,prefix='2',languageid=lang,order=DESC)")]
    [TestCase("fts5(a,b UNINDEXED,prefix='2 3')")]
    [TestCase("fts5(a,b UNINDEXED,prefix='2',columnsize=0)")]
    public void OwnedContentRetokenizationPreservesRollbackAndPendingReplacements(string module)
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        void Both(string sql){db.Execute(sql);native.Execute(sql);}
        void Same()
        {
            foreach(string term in new[]{"alpha","beta","gamma","al*","gam*","token129","\"alpha beta\""})
            {
                string sql="SELECT rowid,a,b FROM f WHERE f MATCH '"+term+"' ORDER BY rowid";
                BuiltinFunctionTests.AssertRows(native.Query(sql).Rows,db.Query(sql));
            }
            Both("INSERT INTO f(f) VALUES('integrity-check')");
        }
        Both("CREATE VIRTUAL TABLE f USING "+module+";BEGIN;WITH RECURSIVE r(i) AS(VALUES(1) UNION ALL SELECT i+1 FROM r WHERE i<400) INSERT INTO f(rowid,a,b) SELECT i,'alpha beta token'||i,'keep'||i FROM r;COMMIT");
        // Mutate persisted rows before asking for the historical posting view.
        Both("BEGIN;UPDATE f SET a='gamma alpha' WHERE rowid%11=0;DELETE FROM f WHERE rowid%13=0;SAVEPOINT s;INSERT OR REPLACE INTO f(rowid,a,b) VALUES(129,'beta','changed'),(900,'gamma','new');DELETE FROM f WHERE rowid=900;INSERT INTO f(rowid,a,b) VALUES(900,'alpha beta','again');ROLLBACK TO s;RELEASE s;COMMIT");
        Same();
        // A read promotes a view; later writes and a failing multi-row statement
        // must still overlay and roll back exactly the affected pending entries.
        Both("BEGIN;INSERT OR REPLACE INTO f(rowid,a,b) VALUES(129,'gamma','new');SAVEPOINT s;DELETE FROM f WHERE rowid=129;ROLLBACK TO s;RELEASE s");
        Same();Both("ROLLBACK");Same();
        const string fail="INSERT INTO f(rowid,a,b) VALUES(901,'gamma','x'),(1,'duplicate','y')";
        Assert.That(db.TryExecute(fail),Is.EqualTo(ResultCode.Constraint));
        Assert.That(native.Query(fail).ResultCode,Is.Not.Zero);Same();
        Both("ALTER TABLE f RENAME TO renamed;INSERT INTO renamed(rowid,a,b) VALUES(902,'gamma','renamed')");
        const string renamed="SELECT rowid,a,b FROM renamed WHERE renamed MATCH 'gamma' ORDER BY rowid";
        BuiltinFunctionTests.AssertRows(native.Query(renamed).Rows,db.Query(renamed));
    }
}
