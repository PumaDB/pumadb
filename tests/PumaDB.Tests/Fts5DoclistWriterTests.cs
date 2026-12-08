using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Tests.Native;
using PumaDB.Values;

namespace PumaDB.Tests;

public sealed class Fts5DoclistWriterTests
{
    [TestCase(false)][TestCase(true)]
    public void LeafSplitKeysUseTheShortestDistinguishingPrefix(bool merge)
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        string setup="CREATE VIRTUAL TABLE f USING fts5(a);INSERT INTO f(f,rank) VALUES('pgsz',32);"+
            "INSERT INTO f VALUES('aa bb cc dd ee');";
        if(merge)setup+="INSERT INTO f VALUES('aa bb cc dd ee');INSERT INTO f(f) VALUES('optimize');";
        db.Execute(setup);native.Execute(setup);
        const string directory="SELECT pgno,hex(term) FROM f_idx ORDER BY segid,term";
        var expected=native.Query(directory);Assert.That(expected.ResultCode,Is.Zero,expected.Error);
        // fts5WriteAppendTerm retains the previous term across leaf flushes.
        // A separator may end inside a token; storing the full token wastes space.
        Assert.That(expected.Rows.Skip(1).Any(row=>row[1].Text!.Length<6),Is.True);
        BuiltinFunctionTests.AssertRows(expected.Rows,db.Query(directory));
        foreach(string term in new[]{"aa","bb","cc","dd","ee","a*","d*","absent"})
        {
            string query=$"SELECT rowid FROM f WHERE f MATCH '{term}' ORDER BY rowid";
            BuiltinFunctionTests.AssertRows(native.Query(query).Rows,db.Query(query));
        }
        db.Execute("INSERT INTO f(f) VALUES('integrity-check')");
    }

    [TestCase("full",32,false)][TestCase("full",127,false)][TestCase("full",65536,false)]
    [TestCase("column",32,false)][TestCase("none",32,false)][TestCase("full",32,true)]
    public void PendingFlushPreservesDenseLeafBoundariesAndSignedRowids(string detail,int pageSize,bool contentless)
    {
        string path=Path.Combine(Path.GetTempPath(),"puma-pending-leaf-"+Guid.NewGuid()+".db");
        try
        {
            using var db=Database.Open(path,new(){Storage=new(){CheckpointOnClose=false}});
            db.Execute("CREATE VIRTUAL TABLE f USING fts5(a,b,prefix='2',detail="+detail+(contentless?",content='',contentless_delete=1":"")+");INSERT INTO f(f,rank) VALUES('pgsz',"+pageSize+");INSERT INTO f(f,rank) VALUES('automerge',0);INSERT INTO f(f,rank) VALUES('crisismerge',1000)");
            string text="alpha "+string.Join(' ',Enumerable.Repeat("gap",300))+" alpha beta";
            long[] ids=[long.MinValue,-129,-1,0,127,16384,long.MaxValue];
            db.Execute("BEGIN");
            foreach(long id in ids)db.Query("INSERT INTO f(rowid,a,b) VALUES(?1,?2,'alpha beta')",SqlValue.FromInteger(id),SqlValue.FromText(text));
            db.Execute("COMMIT");
            using var native=new NativeDatabase(path);
            void Same()
            {
                native.Execute("INSERT INTO f(f) VALUES('integrity-check')");
                db.Execute("INSERT INTO f(f) VALUES('integrity-check')");
                foreach(string term in new[]{"alpha","al*","gap","replacement"})
                foreach(string order in new[]{"ASC","DESC"})
                {
                    string sql=$"SELECT rowid FROM f WHERE f MATCH '{term}' ORDER BY rowid {order}";
                    var expected=native.Query(sql);Assert.That(expected.ResultCode,Is.Zero,expected.Error);
                    BuiltinFunctionTests.AssertRows(expected.Rows,db.Query(sql));
                }
                if(detail=="full")BuiltinFunctionTests.AssertRows(native.Query("SELECT rowid FROM f WHERE f MATCH '\"alpha beta\"' ORDER BY rowid").Rows,db.Query("SELECT rowid FROM f WHERE f MATCH '\"alpha beta\"' ORDER BY rowid"));
            }
            Same();
            db.Execute("BEGIN;SAVEPOINT s;UPDATE f SET a='replacement',b='alpha' WHERE rowid=-1;INSERT INTO f(f,rank) VALUES('merge',-1);ROLLBACK TO s;RELEASE s;COMMIT");Same();
            db.Execute("UPDATE f SET a='replacement',b='alpha' WHERE rowid=-1;DELETE FROM f WHERE rowid=127");Same();
            native.Execute("INSERT INTO f(f) VALUES('optimize')");Same();
        }
        finally{foreach(string suffix in new[]{"","-wal","-shm"})File.Delete(path+suffix);}
    }

    [TestCase("full",32,false)][TestCase("column",64,false)]
    [TestCase("none",512,false)][TestCase("full",4050,false)][TestCase("full",64,true)]
    public void ManagedDoclistIndexesSupportNativeSeeksAndMergeResume(string detail,int pageSize,bool contentless)
    {
        string path=Path.Combine(Path.GetTempPath(),"puma-dlidx-write-"+Guid.NewGuid()+".db");
        try
        {
            using(var db=Database.Open(path))
            {
                db.Execute("CREATE VIRTUAL TABLE f USING fts5(a,b,prefix='2',detail="+detail+(contentless?",content='',contentless_delete=1":"")+");INSERT INTO f(f,rank) VALUES('automerge',0);INSERT INTO f(f,rank) VALUES('crisismerge',1000);INSERT INTO f(f,rank) VALUES('pgsz',"+pageSize+");BEGIN");
                int count=pageSize>=4050?10000:2500;
                using var insert=db.Prepare("INSERT INTO f(rowid,a,b) VALUES(?1,?2,'common')").Statement!;
                for(int i=0;i<count;i++)
                {
                    insert.Bind(1,i-100L);insert.BindText(2,"common token"+i);
                    Assert.That(insert.Step(),Is.EqualTo(ResultCode.Done),db.LastError?.Message);insert.Reset();
                }
                db.Execute("COMMIT");
                Assert.That(db.Query("SELECT count(*) FROM f_idx WHERE (pgno & 1)!=0")[0][0].Integer,Is.GreaterThan(0));
                if(pageSize<=64)Assert.That(db.Query("SELECT count(*) FROM f_data WHERE (id & 68719476736)!=0 AND (id & 66571993088)!=0")[0][0].Integer,Is.GreaterThan(0),"Large doclists need more than one index height.");
            }
            using(var db=Database.Open(path,new(){Storage=new(){CheckpointOnClose=false}}))using(var native=new NativeDatabase(path))
            {
                void Same()
                {
                    foreach(string term in new[]{"common","co*","token11"})
                    foreach(string order in new[]{"ASC","DESC"})
                    foreach(long bound in new[]{long.MinValue,-99L,0L,501L,1999L,long.MaxValue})
                    {
                        string sql=$"SELECT rowid FROM f WHERE f MATCH '{term}' AND rowid{(order=="ASC"?">=":"<=")}{bound} ORDER BY rowid {order} LIMIT 7";
                        var expected=native.Query(sql);Assert.That(expected.ResultCode,Is.Zero,expected.Error);BuiltinFunctionTests.AssertRows(expected.Rows,db.Query(sql));
                    }
                    native.Execute("INSERT INTO f(f) VALUES('integrity-check')");db.Execute("INSERT INTO f(f) VALUES('integrity-check')");
                }
                Same();
                db.Execute("DELETE FROM f WHERE rowid%19=0;INSERT OR REPLACE INTO f(rowid,a,b) VALUES(0,'replacement common','common'),(30001,'common added','common');INSERT INTO f(f,rank) VALUES('merge',-1)");
                Same();native.Execute("INSERT INTO f(f,rank) VALUES('merge',2)");Same();
                db.Execute("BEGIN;SAVEPOINT s;INSERT INTO f(f) VALUES('optimize');ROLLBACK TO s;RELEASE s;COMMIT");Same();
                db.Execute("INSERT INTO f(f) VALUES('optimize')");Same();
                // The native optional-index-free format remains a valid fallback.
                native.Execute("UPDATE f_idx SET pgno=pgno&-2;DELETE FROM f_data WHERE (id & 68719476736)!=0 AND id<9007199254740992");Same();
            }
        }
        finally{foreach(string suffix in new[]{"","-wal","-shm"})File.Delete(path+suffix);}
    }

    [Test]
    public void PositionOnlyLeavesAndLargePositionDeltasKeepNativeBoundaries()
    {
        string path=Path.Combine(Path.GetTempPath(),"puma-dlidx-overflow-"+Guid.NewGuid()+".db");
        try
        {
            using(var db=Database.Open(path))
            {
                db.Execute("CREATE VIRTUAL TABLE f USING fts5(a);INSERT INTO f(f,rank) VALUES('pgsz',32);BEGIN");
                string body="alpha "+string.Join(' ',Enumerable.Repeat("gap",600))+" alpha "+string.Join(' ',Enumerable.Repeat("gap",900))+" alpha";
                for(int i=0;i<40;i++)db.Query("INSERT INTO f(rowid,a) VALUES(?1,?2)",SqlValue.FromInteger(i),SqlValue.FromText(body));
                db.Execute("COMMIT;INSERT INTO f(f) VALUES('optimize')");
            }
            using var native=new NativeDatabase(path);native.Execute("INSERT INTO f(f) VALUES('integrity-check')");
            using var managed=Database.Open(path,new(){Storage=new(){CheckpointOnClose=false}});
            foreach(string query in new[]{"SELECT rowid FROM f WHERE f MATCH 'alpha' AND rowid>=17 ORDER BY rowid DESC LIMIT 3","SELECT rowid FROM f WHERE f MATCH '\"gap alpha\"' ORDER BY rowid"})
                BuiltinFunctionTests.AssertRows(native.Query(query).Rows,managed.Query(query));
        }
        finally{foreach(string suffix in new[]{"","-wal","-shm"})File.Delete(path+suffix);}
    }

    [TestCase(false)][TestCase(true)]
    public void OversizedContinuationIndexRemainsNativeReadable(bool nativeWriter)
    {
        string path=Path.Combine(Path.GetTempPath(),"puma-dlidx-large-"+Guid.NewGuid()+".db");
        try
        {
            // Native permits a doclist node to exceed pgsz while a single
            // position list appends rowless-page markers. This is distinct
            // from the 16-bit offsets that limit ordinary leaf pages.
            string text=string.Concat(Enumerable.Repeat("alpha ",1_900_000));
            string setup="PRAGMA journal_mode=WAL;CREATE VIRTUAL TABLE f USING fts5(a);INSERT INTO f(f,rank) VALUES('pgsz',32);INSERT INTO f(f,rank) VALUES('automerge',0);INSERT INTO f(f,rank) VALUES('hashsize',10000000);BEGIN";
            // Keep the leading rows and oversized row in one statement.
            // A second batch opens a native savepoint and flushes the prefix,
            // leaving no preceding rowids in the oversized row's segment.
            const string insert="WITH RECURSIVE s(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM s WHERE x<42) " +
                "INSERT INTO f(rowid,a) SELECT CASE WHEN x=41 THEN 1000 WHEN x=42 THEN 2000 ELSE x END," +
                "CASE WHEN x=41 THEN ?1 ELSE 'alpha' END FROM s";
            if(nativeWriter)
            {
                using var native=new NativeDatabase(path);native.Execute(setup);
                var inserted=native.Query(insert,new NativeValue(3,Text:text));
                Assert.That(inserted.ResultCode,Is.Zero,inserted.Error);native.Execute("COMMIT");
            }
            else
            {
                using var managed=Database.Open(path);managed.Execute(setup);
                managed.Query(insert,SqlValue.FromText(text));managed.Execute("COMMIT");
            }
            using var reference=new NativeDatabase(path);
            if(!nativeWriter)Assert.That(reference.Query("SELECT max(length(block)) FROM f_data WHERE (id&68719476736)!=0").Rows[0][0].Integer,Is.GreaterThan(65536));
            reference.Execute("INSERT INTO f(f) VALUES('integrity-check')");
            using var db=Database.Open(path,new(){Storage=new(){CheckpointOnClose=false}});
            foreach(string query in new[]{"SELECT rowid FROM f WHERE f MATCH 'alpha' AND rowid>=2000 ORDER BY rowid LIMIT 1","SELECT rowid FROM f WHERE f MATCH 'alpha' ORDER BY rowid DESC LIMIT 1"})
                BuiltinFunctionTests.AssertRows(reference.Query(query).Rows,db.Query(query));
        }
        finally{foreach(string suffix in new[]{"","-wal","-shm"})File.Delete(path+suffix);}
    }
}
