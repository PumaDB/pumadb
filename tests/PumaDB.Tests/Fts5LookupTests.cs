using System.Text;
using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Extensions;
using PumaDB.Tests.Native;
using PumaDB.Values;

namespace PumaDB.Tests;

public sealed class Fts5LookupTests
{
    private static string PathForTest()=>Path.Combine(Path.GetTempPath(),"puma-fts-lookup-"+Guid.NewGuid()+".db");
    private static void Delete(string path){foreach(string suffix in new[]{"","-wal","-shm"})File.Delete(path+suffix);}
    private static void Same(Database db,NativeDatabase native,string sql)
    {var expected=native.Query(sql);Assert.That(expected.ResultCode,Is.Zero,sql+": "+expected.Error);BuiltinFunctionTests.AssertRows(expected.Rows,db.Query(sql));}

    [TestCase("full",false),TestCase("full",true)]
    [TestCase("none",false),TestCase("none",true)]
    public void MissingExactTermDoesNotReadAnotherTermsOverflowDoclist(string detail,bool descending)
    {
        string path=PathForTest();
        try
        {
            using var native=new NativeDatabase(path);
            native.Execute("PRAGMA journal_mode=WAL;CREATE VIRTUAL TABLE f USING fts5(a,detail="+detail+");"+
                "INSERT INTO f(f,rank) VALUES('pgsz',128);"+
                "WITH r(i) AS(VALUES(1) UNION ALL SELECT i+1 FROM r WHERE i<10000) "+
                "INSERT INTO f SELECT 'x x x x x x x x x x x x x x x x x x x x' FROM r");
            using var db=Database.Open(path);
            lock (db.Gate)
            {
                var table=(FtsTable)db.ResolveTable(new("main","f")).Virtual!.Table;
                long before=table.Sql.FtsDataReads;
                Same(db,native,"SELECT rowid FROM f('y') ORDER BY rowid "+(descending?"DESC":"ASC"));
                Assert.That(table.Sql.FtsDataReads-before,Is.LessThan(8));
                // A prefix scan must still cross leaves to find later terms.
                Same(db,native,"SELECT count(*) FROM f('x*')");
            }
        }
        finally{Delete(path);}
    }
    [TestCase("full",true)][TestCase("column",true)][TestCase("none",true)][TestCase("full",false)]
    public void RankingCountsAndPerCallWeightsMatchNativeAcrossColdAndWarmQueries(string detail,bool docsize)
    {
        string path=PathForTest();
        try
        {
            using var native=new NativeDatabase(path);
            native.Execute("PRAGMA journal_mode=WAL;CREATE VIRTUAL TABLE f USING fts5(a,b,prefix='2',detail="+detail+",columnsize="+(docsize?1:0)+");WITH RECURSIVE r(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM r WHERE x<900) INSERT INTO f SELECT CASE WHEN x%4=0 THEN 'beta alpha' ELSE 'alpha alpha beta' END,CASE WHEN x%3=0 THEN 'gamma alpha' ELSE 'beta gamma' END FROM r;DELETE FROM f WHERE rowid%17=0");
            List<string> expressions=["alpha","al*","alpha OR beta OR gamma","alpha NOT gamma"];
            if(detail!="none")expressions.Add("a:alpha OR b:gamma");
            if(detail=="full")expressions.AddRange(["^alpha","\"alpha beta\" OR gamma","NEAR(alpha beta,2)"]);
            foreach(string expression in expressions)
            {
                using var db=Database.Open(path,new(){Storage=new(){CheckpointOnClose=false}});
                string tail=$" FROM f WHERE f MATCH '{expression}'";
                Same(db,native,"SELECT rowid"+tail+" ORDER BY rank,rowid LIMIT 13");
                string sql="SELECT rowid,bm25(f),bm25(f,2.0,0.25),bm25(f,0,3),bm25(f,1.0+(rowid%3),0.5)"+tail+" ORDER BY rowid";
                var expected=native.Query(sql);Assert.That(expected.ResultCode,Is.Zero,expected.Error);
                for(int repeat=0;repeat<2;repeat++)
                {
                    var actual=db.Query(sql);Assert.That(actual.Count,Is.EqualTo(expected.Rows.Length));
                    for(int r=0;r<actual.Count;r++)
                    {
                        Assert.That(actual[r][0].Integer,Is.EqualTo(expected.Rows[r][0].Integer));
                        for(int c=1;c<5;c++)Assert.That(actual[r][c].ToReal(),Is.EqualTo(expected.Rows[r][c].Real).Within(1e-12),expression);
                    }
                }
            }
        }
        finally{Delete(path);}
    }

    [TestCase("full")] [TestCase("column")] [TestCase("none")]
    public void PackedReadsRetainReducedDetailRankingAndAuxiliaryContracts(string detail)
    {
        string path=PathForTest();
        try
        {
            using var native=new NativeDatabase(path);native.Execute("PRAGMA journal_mode=WAL;CREATE VIRTUAL TABLE f USING fts5(a,b,prefix='2',detail="+detail+");WITH RECURSIVE r(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM r WHERE x<700) INSERT INTO f(rowid,a,b) SELECT x,'alpha alpha beta','beta alpha' FROM r");
            using var db=Database.Open(path);
            Same(db,native,"SELECT rowid FROM f WHERE f MATCH 'alpha' ORDER BY rowid DESC");
            Same(db,native,"SELECT rowid,bm25(f),highlight(f,0,'[',']') FROM f WHERE f MATCH 'alpha' ORDER BY rowid LIMIT 3");
            Same(db,native,"SELECT rowid,snippet(f,1,'[',']','...',8) FROM f WHERE f MATCH 'al*' AND rowid>=690 ORDER BY rowid");
            if(detail!="none")Same(db,native,"SELECT rowid FROM f WHERE f MATCH 'b:alpha' AND rowid>690 ORDER BY rowid DESC");
        }
        finally{Delete(path);}
    }
    private sealed class TaggedTokenizer(FtsTokenizer inner,Action<FtsTokenizeFlags>? seen=null):FtsTokenizer
    {
        public override void Tokenize(ReadOnlySpan<byte> text,FtsTokenizeContext context,FtsTokenCallback emit)
        {
            seen?.Invoke(context.Flags);
            inner.Tokenize(text,context,(token,start,end,flags)=>
            {emit([..token,0,..Encoding.UTF8.GetBytes((context.Flags&FtsTokenizeFlags.Document)!=0?context.Locale??"stored":"query")],start,end,flags);if(token.SequenceEqual("colour"u8))emit("color\0synonym"u8,start,end,FtsTokenFlags.Colocated);});
        }
        public override void Dispose()=>inner.Dispose();
    }
    [TestCase(false)] [TestCase(true)]
    public void TokenDataPhraseSeeksSkipBroadPostingsAndKeepExactTokenBoundaries(bool descending)
    {
        string path=PathForTest();
        try
        {
            using(var writer=Database.Open(path))
            {
                using var tokenizer=writer.RegisterFtsTokenizer("tagged",_=>new TaggedTokenizer(writer.CreateFtsTokenizer("unicode61")));
                writer.Execute("CREATE VIRTUAL TABLE f USING fts5(x,tokenize='tagged',tokendata=1,locale=1);"+
                    "INSERT INTO f VALUES(fts5_locale('one','color first'));"+
                    "WITH s(i) AS(VALUES(1) UNION ALL SELECT i+1 FROM s WHERE i<9000) "+
                    "INSERT INTO f SELECT fts5_locale('two','color second') FROM s;"+
                    "INSERT INTO f VALUES(fts5_locale('three','color first')),('colorful first');"+
                    "INSERT INTO f(f) VALUES('optimize')");
            }
            using var db=Database.Open(path);
            using var registration=db.RegisterFtsTokenizer("tagged",_=>new TaggedTokenizer(db.CreateFtsTokenizer("unicode61")));
            string order=descending?"DESC":"ASC";
            lock (db.Gate)
            {
                var table=(FtsTable)db.ResolveTable(new("main","f")).Virtual!.Table;
                long before=table.Sql.FtsDataReads;
                long[] expected=descending?[9002,1]:[1,9002];
                Assert.That(db.Query($"SELECT rowid FROM f('color first') ORDER BY rowid {order}").Select(r=>r[0].Integer),Is.EqualTo(expected));
                // The broad token spans many leaves; a phrase needs only the two
                // rare rowids, the variant directory, and their sparse indexes.
                Assert.That(table.Sql.FtsDataReads-before,Is.LessThan(20));
                Assert.That(db.Query($"SELECT rowid FROM f('color first') ORDER BY rowid {order}").Select(r=>r[0].Integer),Is.EqualTo(expected));
                Assert.That(db.Query("SELECT rowid FROM f('colorful first')").Single()[0].Integer,Is.EqualTo(9003));
            }
        }
        finally{Delete(path);}
    }
    [TestCase("full")] [TestCase("column")] [TestCase("none")]
    public void ColdTokenDataSynonymAndPrefixInstanceTokensStayAvailable(string detail)
    {
        string path=PathForTest();
        try
        {
            using(var writer=Database.Open(path))
            {
                using var tokenizer=writer.RegisterFtsTokenizer("tagged",_=>new TaggedTokenizer(writer.CreateFtsTokenizer("unicode61")));
                writer.Execute("CREATE VIRTUAL TABLE f USING fts5(a,tokenize='tagged',tokendata=1,locale=1,prefix='2',detail="+detail+");INSERT INTO f VALUES(fts5_locale('en','colour alpha')),('color beta'),('colorful gamma')");
            }
            List<FtsTokenizeFlags> seen=[];using var db=Database.Open(path);using var registration=db.RegisterFtsTokenizer("tagged",_=>new TaggedTokenizer(db.CreateFtsTokenizer("unicode61"),seen.Add));
            using var inspect=db.RegisterFtsFunction("inspect",(context,args)=>
            {
                Assert.That(context.QueryPhrase(0).Count,Is.EqualTo(args[0].ToInteger()));
                string token=Encoding.UTF8.GetString(context.InstanceToken(0,0));Assert.That(token,Does.StartWith("co").And.Contain("\0"));
                return SqlValue.FromInteger(context.RowId);
            });
            Assert.That(db.Query("SELECT inspect(f,2) FROM f WHERE f MATCH 'color' ORDER BY rowid").Select(r=>r[0].Integer),Is.EqualTo(new long[]{1,2}));
            Assert.That(db.Query("SELECT inspect(f,3) FROM f WHERE f MATCH 'co*' ORDER BY rowid").Select(r=>r[0].Integer),Is.EqualTo(new long[]{1,2,3}));
            if(detail!="full")Assert.That(seen,Does.Contain(FtsTokenizeFlags.Document));
        }
        finally{Delete(path);}
    }
    [TestCase("full",64,false)] [TestCase("full",512,false)] [TestCase("full",4050,false)]
    [TestCase("column",64,false)] [TestCase("none",64,false)]
    [TestCase("full",64,true)] [TestCase("column",64,true)] [TestCase("none",64,true)]
    public void NativeSegmentsSeekTermsAcrossPagesAndMergeNewestRows(string detail,int pageSize,bool contentless)
    {
        string path=PathForTest();
        try
        {
            using var native=new NativeDatabase(path);
            native.Execute("PRAGMA journal_mode=WAL;CREATE VIRTUAL TABLE f USING fts5(a,b,prefix='2 4',detail="+detail+(contentless?",content='',contentless_delete=1":"")+");INSERT INTO f(f,rank) VALUES('automerge',0);INSERT INTO f(f,rank) VALUES('crisismerge',1000);INSERT INTO f(f,rank) VALUES('deletemerge',0);INSERT INTO f(f,rank) VALUES('pgsz',"+pageSize+")");
            long Id(int i)=>i switch{0=>long.MinValue,1=>-1,2=>long.MaxValue,_=>i-3};
            for(int batch=0;batch<3;batch++)
            {
                native.Execute("BEGIN");
                for(int n=0;n<60;n++)
                {
                    int i=batch*60+n;string a=$"token{i:D4} alpha beta café "+string.Join(' ',Enumerable.Repeat("alpha",i%5==0?180:2));
                    Assert.That(native.Query("INSERT INTO f(rowid,a,b) VALUES(?1,?2,?3)",NativeValue.From(Id(i)),NativeValue.From(a),NativeValue.From($"zeta token{i:D4} beta")).ResultCode,Is.Zero);
                }
                native.Execute("COMMIT");
            }
            native.Execute("UPDATE f SET a='replacement alpha',b='gamma beta' WHERE rowid>=20 AND rowid<25;DELETE FROM f WHERE rowid=0 OR rowid=90");
            using var db=Database.Open(path);
            string[] queries=["token0000","token0002","token0179","alpha","aardvark","zzzz","token009*","to*","café*","token0023 OR token0060","alpha NOT replacement","replacement AND beta"];
            foreach(string query in queries)foreach(string order in new[]{"ASC","DESC"})Same(db,native,$"SELECT rowid FROM f WHERE f MATCH '{query}' ORDER BY rowid {order}");
            Same(db,native,"SELECT rowid FROM f WHERE f MATCH 'alpha' AND rowid>=40 AND rowid<71 ORDER BY rowid DESC");
            if(detail!="none")Same(db,native,"SELECT rowid FROM f WHERE f MATCH 'b:token0060' ORDER BY rowid");
            if(detail=="full")
            {
                foreach(string query in new[]{"\"token0060 alpha\"","NEAR(token0060 beta,2)","^token0000","token0060 + al*"})Same(db,native,$"SELECT rowid FROM f WHERE f MATCH '{query}' ORDER BY rowid");
                Same(db,native,"SELECT rowid,bm25(f) FROM f WHERE f MATCH 'token0000 OR token0060' ORDER BY rank,rowid");
                if(!contentless)Same(db,native,"SELECT highlight(f,0,'[',']'),snippet(f,1,'[',']','...',8) FROM f WHERE f MATCH 'token0060'");
            }
            db.Execute("INSERT INTO f(f) VALUES('integrity-check')");
        }
        finally{Delete(path);}
    }
    [Test]
    public void PendingWritesSavepointsAndExternalCommitsInvalidateReadViews()
    {
        string path=PathForTest();
        try
        {
            using var native=new NativeDatabase(path);native.Execute("PRAGMA journal_mode=WAL;CREATE VIRTUAL TABLE f USING fts5(a,content='',contentless_delete=1);INSERT INTO f(rowid,a) VALUES(1,'alpha'),(2,'beta')");
            using var db=Database.Open(path);
            long[] Rows(string term)=>db.Query("SELECT rowid FROM f WHERE f MATCH ?1 ORDER BY rowid",SqlValue.FromText(term)).Select(r=>r[0].Integer).ToArray();
            Assert.That(Rows("alpha"),Is.EqualTo(new long[]{1}));
            native.Execute("INSERT INTO f(rowid,a) VALUES(3,'alpha');DELETE FROM f WHERE rowid=1");Assert.That(Rows("alpha"),Is.EqualTo(new long[]{3}));
            db.Execute("BEGIN");Assert.That(Rows("alpha"),Is.EqualTo(new long[]{3}));native.Execute("INSERT INTO f(rowid,a) VALUES(4,'alpha')");
            Assert.That(Rows("alpha"),Is.EqualTo(new long[]{3}),"A read transaction retains its snapshot.");db.Execute("COMMIT");Assert.That(Rows("alpha"),Is.EqualTo(new long[]{3,4}));
            db.Execute("BEGIN;INSERT INTO f(rowid,a) VALUES(5,'alpha');SAVEPOINT s;DELETE FROM f WHERE rowid=3;UPDATE f SET a='alpha' WHERE rowid=2");Assert.That(Rows("alpha"),Is.EqualTo(new long[]{2,4,5}));
            db.Execute("INSERT INTO f(f) VALUES('flush');ROLLBACK TO s");Assert.That(Rows("alpha"),Is.EqualTo(new long[]{3,4,5}));
            Assert.That(db.TryExecute("INSERT INTO f(rowid,a) VALUES(6,'alpha'),(5,'duplicate')"),Is.EqualTo(ResultCode.Constraint));Assert.That(Rows("alpha"),Is.EqualTo(new long[]{3,4,5}));
            db.Execute("RELEASE s;ROLLBACK");Assert.That(Rows("alpha"),Is.EqualTo(new long[]{3,4}));
            db.Execute("ALTER TABLE f RENAME TO g");Assert.That(db.Query("SELECT count(*) FROM g WHERE g MATCH 'alpha'").Single()[0].Integer,Is.EqualTo(2));
        }
        finally{Delete(path);}
    }
    [Test]
    public void ActiveColdCursorReseeksAfterUpdatesAndKeepsAuxiliaryPostings()
    {
        string path=PathForTest();
        try
        {
            using var native=new NativeDatabase(path);native.Execute("PRAGMA journal_mode=WAL;CREATE VIRTUAL TABLE f USING fts5(a,prefix='2');INSERT INTO f(rowid,a) VALUES(1,'alpha'),(2,'alpha'),(3,'alpha')");
            using var db=Database.Open(path);using var inspect=db.RegisterFtsFunction("inspect",(context,args)=>
            {Assert.That(context.QueryPhrase(0).Count,Is.EqualTo(3));Assert.That(Encoding.UTF8.GetString(context.InstanceToken(0,0)),Is.EqualTo("alpha"));return SqlValue.FromInteger(context.RowId);});
            Assert.That(db.Query("SELECT inspect(f) FROM f WHERE f MATCH 'al*'").Count,Is.EqualTo(3));
            using var statement=db.Prepare("SELECT rowid FROM f WHERE f MATCH 'alpha' ORDER BY rowid").Statement!;
            Assert.That(statement.Step(),Is.EqualTo(ResultCode.Row));Assert.That(statement.GetInt64(0),Is.EqualTo(1));
            db.Execute("DELETE FROM f WHERE rowid=2;INSERT INTO f(rowid,a) VALUES(4,'alpha')");
            List<long> remaining=[];ResultCode code;while((code=statement.Step())==ResultCode.Row)remaining.Add(statement.GetInt64(0));Assert.That(code,Is.EqualTo(ResultCode.Done));Assert.That(remaining,Is.EqualTo(new long[]{3,4}));
        }
        finally{Delete(path);}
    }
    [Test]
    public void ReadCacheBoundsNegativeAndRareEntriesWithoutInvalidatingBorrowers()
    {
        string path=PathForTest();
        try
        {
            using var native=new NativeDatabase(path);native.Execute("PRAGMA journal_mode=WAL;CREATE VIRTUAL TABLE f USING fts5(a);WITH RECURSIVE r(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM r WHERE x<200) INSERT INTO f(rowid,a) SELECT x,'token'||x FROM r");
            using var db=Database.Open(path);
            lock (db.Gate)
            {
                var table=(FtsTable)db.ResolveTable(new("main","f")).Virtual!.Table;
                var cache=new Fts5ReadCache(table.Sql,table.Table,table.Config);var borrowed=cache.Get(new(0,"token1",false));
                for(int i=2;i<400;i++)cache.Get(new(0,"token"+i,false));
                Assert.That(cache.Count,Is.EqualTo(128));Assert.That(cache.EstimatedBytes,Is.LessThanOrEqualTo(Fts5ReadCache.Budget));
                Assert.That(borrowed.Terms[new(0,0,"token1")].Keys,Is.EqualTo(new long[]{1}));Assert.That(cache.Get(new(0,"token1",false)).Terms[new(0,0,"token1")].Keys,Is.EqualTo(new long[]{1}));
            }
        }
        finally{Delete(path);}
    }
    [Test]
    public void OversizedPostingListIsReturnedWithoutRetainingItInCache()
    {
        string path=PathForTest();
        try
        {
            using var native=new NativeDatabase(path);native.Execute("PRAGMA journal_mode=WAL;CREATE VIRTUAL TABLE f USING fts5(a);WITH RECURSIVE r(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM r WHERE x<60000) INSERT INTO f(rowid,a) SELECT x,'alpha' FROM r");
            using var db=Database.Open(path);
            lock (db.Gate)
            {
                var table=(FtsTable)db.ResolveTable(new("main","f")).Virtual!.Table;
                var cache=new Fts5ReadCache(table.Sql,table.Table,table.Config);var result=cache.Get(new(0,"alpha",false));
                Assert.That(result.Terms[new(0,0,"alpha")].Count,Is.EqualTo(60000));Assert.That(cache.Count,Is.Zero);Assert.That(cache.EstimatedBytes,Is.Zero);
                Assert.That(cache.GetForCursor(new(0,"alpha",false),out var packed),Is.Null);
                Assert.That(packed!.Rowids.Length,Is.EqualTo(60000));FtsPosition[] positions=[..packed.RowPositions(Array.BinarySearch(packed.Rowids,43210))];Assert.That(positions,Is.EqualTo(new[]{new FtsPosition(0,0)}));
                Assert.That(cache.Count,Is.EqualTo(1));Assert.That(cache.EstimatedBytes,Is.LessThan(Fts5ReadCache.Budget));
                Assert.That(db.Query("SELECT rowid FROM f WHERE f MATCH 'alpha' ORDER BY rowid DESC LIMIT 2").Select(r=>r[0].Integer),Is.EqualTo(new long[]{60000,59999}));
                Assert.That(db.Query("SELECT count(*) FROM f WHERE f MATCH 'a:^alpha' AND rowid>59000").Single()[0].Integer,Is.EqualTo(1000));
                using var inspect=db.RegisterFtsFunction("inspect",(context,args)=>
                {Assert.That(context.QueryPhrase(0).Count,Is.EqualTo(60000));Assert.That(Encoding.UTF8.GetString(context.InstanceToken(0,0)),Is.EqualTo("alpha"));return SqlValue.FromInteger(context.RowId);});
                Assert.That(db.Query("SELECT inspect(f) FROM f WHERE f MATCH 'alpha' LIMIT 2").Select(r=>r[0].Integer),Is.EqualTo(new long[]{1,2}));
            }
        }
        finally{Delete(path);}
    }
    [Test]
    public void CorruptSelectedLeafIsReportedAndUnrelatedPostingsAreNotScanned()
    {
        string path=PathForTest();
        try
        {
            using var native=new NativeDatabase(path);native.Execute("PRAGMA journal_mode=WAL;CREATE VIRTUAL TABLE f USING fts5(a);INSERT INTO f(f,rank) VALUES('pgsz',64);WITH RECURSIVE r(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM r WHERE x<100) INSERT INTO f(rowid,a) SELECT x,'token'||x FROM r");
            long last=native.Query("SELECT max(id) FROM f_data WHERE id>10").Rows.Single()[0].Integer;
            native.Execute("UPDATE f_data SET block=x'00000001' WHERE id="+last);
            using var db=Database.Open(path);Assert.That(db.Query("SELECT rowid FROM f WHERE f MATCH 'token1'").Single()[0].Integer,Is.EqualTo(1));
            Assert.That(db.TryExecute("SELECT rowid FROM f WHERE f MATCH 'token99'"),Is.EqualTo(ResultCode.CorruptVtab));
            Assert.That(db.TryExecute("INSERT INTO f(f) VALUES('integrity-check')"),Is.EqualTo(ResultCode.CorruptVtab));
        }
        finally{Delete(path);}
    }
}
