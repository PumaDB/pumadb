using System.Text;
using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Storage;
using PumaDB.Tests.Native;
using PumaDB.Values;
namespace PumaDB.Tests;
public sealed class FtsTests
{
    [TestCase("fts4")] [TestCase("fts5")]
    public void ExternalContentTriggersRebuildAndRepeatedSavepoints(string module)
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        string setup="CREATE TABLE docs(id INTEGER PRIMARY KEY,a,b);INSERT INTO docs VALUES(1,'alpha beta','gamma'),(2,'delta gamma','beta');CREATE VIRTUAL TABLE f USING "+module+"(a,b,content='docs');INSERT INTO f(f) VALUES('rebuild')";
        db.Execute(setup);native.Execute(setup);
        string remove=module=="fts4"?"DELETE FROM f WHERE rowid=old.id;":"INSERT INTO f(f,rowid,a,b) VALUES('delete',old.id,old.a,old.b);";
        string triggers="CREATE TRIGGER ai AFTER INSERT ON docs BEGIN INSERT INTO f(rowid,a,b) VALUES(new.id,new.a,new.b);END;CREATE TRIGGER ad BEFORE DELETE ON docs BEGIN "+remove+" END;CREATE TRIGGER au BEFORE UPDATE ON docs BEGIN "+remove+"END;CREATE TRIGGER au2 AFTER UPDATE ON docs BEGIN INSERT INTO f(rowid,a,b) VALUES(new.id,new.a,new.b);END";db.Execute(triggers);native.Execute(triggers);
        string edit="BEGIN;INSERT INTO docs VALUES(3,'epsilon alpha','zeta');SAVEPOINT s;UPDATE docs SET a='changed' WHERE id=1;ROLLBACK TO s;UPDATE docs SET a='again' WHERE id=2;ROLLBACK TO s;RELEASE s;DELETE FROM docs WHERE id=2;COMMIT;INSERT INTO f(f) VALUES('integrity-check')";db.Execute(edit);native.Execute(edit);
        foreach(string word in new[]{"alpha","beta","gamma","epsilon","changed","again"})BuiltinFunctionTests.AssertRows(native.Query("SELECT rowid,a,b FROM f WHERE f MATCH ?1 ORDER BY rowid",NativeValue.From(word)).Rows,db.Query("SELECT rowid,a,b FROM f WHERE f MATCH ?1 ORDER BY rowid",SqlValue.FromText(word)));
    }
    [Test]
    public void Fts5RankMappingAndTableArgumentsMatchNative()
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();string setup="CREATE VIRTUAL TABLE f USING fts5(a,b);INSERT INTO f VALUES('alpha beta','gamma'),('beta gamma','alpha alpha'),('delta','alpha');INSERT INTO f(f,rank) VALUES('rank','bm25(2.0,0.5)')";db.Execute(setup);native.Execute(setup);
        foreach(string sql in new[]{"SELECT rowid FROM f WHERE f MATCH 'alpha' ORDER BY rank","SELECT rowid FROM f('alpha') ORDER BY rank","SELECT rowid FROM f('alpha','bm25(0.5,2.0)') ORDER BY rank","SELECT rowid FROM f WHERE f MATCH 'alpha' AND rank MATCH 'bm25(0.5,2.0)' ORDER BY rank"})BuiltinFunctionTests.AssertRows(native.Query(sql).Rows,db.Query(sql));
    }
    private sealed class AnnotatingTokenizer(FtsTokenizer inner,Action dispose,Action<FtsTokenizeContext> seen):FtsTokenizer
    {
        public override void Tokenize(ReadOnlySpan<byte> text,FtsTokenizeContext context,FtsTokenCallback emit)
        {seen(context);inner.Tokenize(text,context,(token,start,end,flags)=>{byte[] bytes=[..token,0,..Encoding.UTF8.GetBytes(context.Locale??"default")];emit(bytes,start,end,flags);if(token.SequenceEqual("colour"u8))emit("color\0synonym"u8,start,end,FtsTokenFlags.Colocated);});}
        public override void Dispose(){inner.Dispose();dispose();}
    }
    [Test]
    public void ManagedFtsTokenizersAndAuxiliariesOwnCallbacksAndExposeMatches()
    {
        var db=Database.Open(":memory:");int instances=0,factories=0,auxiliary=0;List<FtsTokenizeContext> contexts=[];
        using var registration=db.RegisterFtsTokenizer("annotated",_=>new AnnotatingTokenizer(db.CreateFtsTokenizer("unicode61"),()=>instances++,contexts.Add),()=>factories++);
        db.Execute("CREATE VIRTUAL TABLE f USING fts5(body,tokenize='annotated',tokendata=1,locale=1);INSERT INTO f VALUES(fts5_locale('en','colour world')),('color hello')");
        FtsFunctionContext? escaped=null;
        using var function=db.RegisterFtsFunction("inspect",(context,args)=>
        {
            escaped=context;Assert.That(context.ColumnCount,Is.EqualTo(1));Assert.That(context.PhraseCount,Is.EqualTo(1));Assert.That(context.RowCount,Is.EqualTo(2));Assert.That(context.PhraseSize(0),Is.EqualTo(1));Assert.That(context.ColumnSize(),Is.EqualTo(2));Assert.That(context.ColumnTotalSize(),Is.EqualTo(4));Assert.That(context.QueryPhrase(0).Count,Is.EqualTo(2));
            Assert.That(context.Instances[0].TokenOffset,Is.Zero);Assert.That(Encoding.UTF8.GetString(context.InstanceToken(0,0)),Does.StartWith("color\0"));Assert.That(Encoding.UTF8.GetString(context.QueryToken(0,0)),Is.EqualTo("color\0default"));
            if(context.GetAuxData<object>() is null)context.SetAuxData(new object(),_=>auxiliary++);
            return SqlValue.FromInteger(context.RowId);
        });
        Assert.That(db.Query("SELECT inspect(f) FROM f WHERE f MATCH 'color' ORDER BY rowid").Select(r=>r[0].Integer),Is.EqualTo(new long[]{1,2}));Assert.That(auxiliary,Is.EqualTo(1));Assert.Throws<InvalidOperationException>(()=>_ = escaped!.RowId);
        Assert.That(contexts.Any(c=>c.Flags==FtsTokenizeFlags.Document && c.Locale=="en"),Is.True);
        registration.Dispose();Assert.That(factories,Is.Zero);Assert.That(db.TryClose(),Is.EqualTo(ResultCode.Ok));Assert.That(instances,Is.EqualTo(1));Assert.That(factories,Is.EqualTo(1));
    }
    [TestCase("ascii")] [TestCase("unicode61 remove_diacritics 0")] [TestCase("unicode61 remove_diacritics 2")]
    [TestCase("porter")] [TestCase("porter ascii")] [TestCase("trigram")] [TestCase("trigram case_sensitive 1")] [TestCase("trigram remove_diacritics 1")]
    public void Fts5TokenizersAndPrefixVocabularyMatchNative(string tokenizer)
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();string setup="CREATE VIRTUAL TABLE f USING fts5(body,tokenize='"+tokenizer+"',prefix='2 3');CREATE VIRTUAL TABLE v USING fts5vocab(f,instance)";db.Execute(setup);native.Execute(setup);
        string[] texts=["Hello, WORLD café CAFÉS!","caresses ponies ties cats feed agreed disabled matting mating meeting milling messing meetings", "relational conditional rational valenci hesitanci digitizer triplicate formative formalize electriciti electrical hopeful goodness", "École Ångström Æther Straße İstanbul ǟ ́cat Ελληνικά中文 U00010400x", "42 abc12345678901234567890 a_b hello-world",new string('a',72)+"résumé"];
        foreach(string text in texts){db.Query("INSERT INTO f VALUES(?1)",SqlValue.FromText(text));var r=native.Query("INSERT INTO f VALUES(?1)",NativeValue.From(text));Assert.That(r.ResultCode,Is.Zero);}
        BuiltinFunctionTests.AssertRows(native.Query("SELECT * FROM v").Rows,db.Query("SELECT * FROM v"));
        foreach(string match in new[]{"café","world","mat*"})BuiltinFunctionTests.AssertRows(native.Query("SELECT rowid FROM f WHERE f MATCH ?1 ORDER BY rowid",NativeValue.From(match)).Rows,db.Query("SELECT rowid FROM f WHERE f MATCH ?1 ORDER BY rowid",SqlValue.FromText(match)));
    }
    [TestCase("fts4")] [TestCase("fts5")]
    public void FailedStatementPreservesEarlierPendingTerms(string module)
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();string setup="CREATE VIRTUAL TABLE f USING "+module+"(body);BEGIN;INSERT INTO f(rowid,body) VALUES(1,'alpha');INSERT INTO f(rowid,body) VALUES(2,'beta')";db.Execute(setup);native.Execute(setup);
        const string bad="INSERT INTO f(rowid,body) VALUES(3,'gamma'),(1,'duplicate')";Assert.That(db.TryExecute(bad),Is.Not.EqualTo(ResultCode.Ok));Assert.Throws<InvalidOperationException>(()=>native.Execute(bad));
        db.Execute("COMMIT");native.Execute("COMMIT");foreach(string word in new[]{"alpha","beta","gamma","duplicate"})BuiltinFunctionTests.AssertRows(native.Query("SELECT rowid FROM f WHERE f MATCH ?1",NativeValue.From(word)).Rows,db.Query("SELECT rowid FROM f WHERE f MATCH ?1",SqlValue.FromText(word)));
    }
    [TestCase("fts4", ",content=''",false)] [TestCase("fts5", ",content=''",false)] [TestCase("fts5", ",content='',contentless_delete=1",true)]
    public void ContentlessIndexesMatchAndEnforceMutationContracts(string module,string options,bool deletable)
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();string setup="CREATE VIRTUAL TABLE f USING "+module+"(a,b"+options+");INSERT INTO f(rowid,a,b) VALUES(1,'alpha beta','gamma'),(2,'beta gamma','alpha')";db.Execute(setup);native.Execute(setup);
        string columns=module=="fts4"?"rowid":"rowid,a,b";
        foreach(string q in new[]{"alpha","beta","gamma"})BuiltinFunctionTests.AssertRows(native.Query("SELECT "+columns+" FROM f WHERE f MATCH ?1 ORDER BY rowid",NativeValue.From(q)).Rows,db.Query("SELECT "+columns+" FROM f WHERE f MATCH ?1 ORDER BY rowid",SqlValue.FromText(q)));
        if(module=="fts4"){Assert.That(native.Query("SELECT a FROM f WHERE f MATCH 'alpha'").ResultCode,Is.EqualTo(1));Assert.That(db.TryExecute("SELECT a FROM f WHERE f MATCH 'alpha'"),Is.EqualTo(ResultCode.Error));}
        if(deletable){db.Execute("UPDATE f SET a='delta',b='epsilon' WHERE rowid=1;DELETE FROM f WHERE rowid=2");native.Execute("UPDATE f SET a='delta',b='epsilon' WHERE rowid=1;DELETE FROM f WHERE rowid=2");}
        else if(module=="fts5"){db.Execute("INSERT INTO f(f,rowid,a,b) VALUES('delete',1,'alpha beta','gamma')");native.Execute("INSERT INTO f(f,rowid,a,b) VALUES('delete',1,'alpha beta','gamma')");}
        foreach(string q in new[]{"alpha","beta","delta"})BuiltinFunctionTests.AssertRows(native.Query("SELECT rowid FROM f WHERE f MATCH ?1 ORDER BY rowid",NativeValue.From(q)).Rows,db.Query("SELECT rowid FROM f WHERE f MATCH ?1 ORDER BY rowid",SqlValue.FromText(q)));
    }
    [TestCase("full")] [TestCase("column")] [TestCase("none")]
    public void Fts5QueriesAuxiliariesVocabularyAndLocale(string detail)
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();string setup="CREATE VIRTUAL TABLE f USING fts5(a,b,locale=1,detail="+detail+");INSERT INTO f VALUES(fts5_locale('fr','one database engine with wal commit café'),'engine text database'),('search text engine database','database engine'),('wal database engine wal transaction','engine');CREATE VIRTUAL TABLE vr USING fts5vocab(f,row);CREATE VIRTUAL TABLE vc USING fts5vocab(f,col);CREATE VIRTUAL TABLE vi USING fts5vocab(f,instance)";db.Execute(setup);native.Execute(setup);
        foreach(string table in new[]{"vr","vc","vi"})BuiltinFunctionTests.AssertRows(native.Query("SELECT * FROM "+table).Rows,db.Query("SELECT * FROM "+table));
        var queries=new List<string>{"database","database AND engine","database OR wal","database NOT wal","trans*","(wal OR café) AND database"};
        if(detail!="none")queries.AddRange(["a:database","{a b}:database","-b:database"]);
        if(detail=="full")queries.AddRange(["\"database engine\"","database + engine","NEAR(database engine,2)","^database"]);
        foreach(string match in queries)
        {
            TestContext.WriteLine(detail+" / "+match);
            foreach(string expression in new[]{"a,b","highlight(f,0,'[',']')","snippet(f,-1,'[',']','...',4)","fts5_get_locale(f,0)"})
            {string sql="SELECT rowid,"+expression+" FROM f WHERE f MATCH ?1 ORDER BY rowid";BuiltinFunctionTests.AssertRows(native.Query(sql,NativeValue.From(match)).Rows,db.Query(sql,SqlValue.FromText(match)));}
            string rank="SELECT bm25(f),bm25(f,2.0,0.5) FROM f WHERE f MATCH ?1 ORDER BY rowid";var expected=native.Query(rank,NativeValue.From(match)).Rows;var actual=db.Query(rank,SqlValue.FromText(match));Assert.That(actual.Count,Is.EqualTo(expected.Length));for(int r=0;r<actual.Count;r++)for(int c=0;c<2;c++)Assert.That(actual[r][c].ToReal(),Is.EqualTo(expected[r][c].Real).Within(1e-12));
        }
        db.Execute("UPDATE f SET b='modified' WHERE rowid=1");native.Execute("UPDATE f SET b='modified' WHERE rowid=1");BuiltinFunctionTests.AssertRows(native.Query("SELECT fts5_get_locale(f,0) FROM f WHERE rowid=1").Rows,db.Query("SELECT fts5_get_locale(f,0) FROM f WHERE rowid=1"));
    }
    [TestCase("", "database engine")]
    [TestCase(",detail=column", "database")]
    [TestCase(",detail=none", "database")]
    [TestCase(",tokenize='porter unicode61'", "databases")]
    public void Fts5NativeRoundTripPagesAndDeletes(string options,string query)
    {
        string path=Path.Combine(Path.GetTempPath(),"puma-fts5-"+Guid.NewGuid()+".db");
        try
        {
            using(var db=Database.Open(path))
            {
                db.Execute("CREATE VIRTUAL TABLE f USING fts5(a,b,prefix='2 3'"+options+");BEGIN");
                using(var s=db.Prepare("INSERT INTO f(rowid,a,b) VALUES(?1,?2,?3)").Statement!)for(int i=1;i<=900;i++){s.Bind(1,i);s.BindText(2,i%3==0?"database engine transaction wal commit café":"search database text token "+i);s.BindText(3,"engine database query");Assert.That(s.Step(),Is.EqualTo(ResultCode.Done),db.LastError?.Message);s.Reset();}
                db.Execute("COMMIT");db.TryCheckpoint(CheckpointMode.Truncate);Assert.That(db.TryClose(),Is.EqualTo(ResultCode.Ok));
            }
            using(var native=new NativeDatabase(path))native.Execute("INSERT INTO f(f) VALUES('integrity-check');BEGIN;DELETE FROM f WHERE rowid%5=0;INSERT INTO f(rowid,a,b) VALUES(999,'native database engine café','wal commit');INSERT INTO f(f) VALUES('optimize');COMMIT;PRAGMA wal_checkpoint(TRUNCATE)");
            using(var db=Database.Open(path))using(var native=new NativeDatabase(path))
            {
                foreach(string match in new[]{query,"wal OR search","trans*","café"})BuiltinFunctionTests.AssertRows(native.Query("SELECT rowid,a,b FROM f WHERE f MATCH ?1 ORDER BY rowid",NativeValue.From(match)).Rows,db.Query("SELECT rowid,a,b FROM f WHERE f MATCH ?1 ORDER BY rowid",SqlValue.FromText(match)));
                db.Execute("BEGIN;SAVEPOINT s;DELETE FROM f WHERE f MATCH 'wal';ROLLBACK TO s;RELEASE s;COMMIT");
                BuiltinFunctionTests.AssertRows(native.Query("SELECT * FROM f ORDER BY rowid").Rows,db.Query("SELECT * FROM f ORDER BY rowid"));
                db.Execute("UPDATE f SET a='replacement database engine' WHERE rowid=999;DELETE FROM f WHERE rowid<20;INSERT INTO f(f) VALUES('optimize')");native.Execute("INSERT INTO f(f) VALUES('integrity-check')");
                foreach(string match in new[]{query,"wal OR search","trans*"})BuiltinFunctionTests.AssertRows(native.Query("SELECT rowid FROM f WHERE f MATCH ?1 ORDER BY rowid",NativeValue.From(match)).Rows,db.Query("SELECT rowid FROM f WHERE f MATCH ?1 ORDER BY rowid",SqlValue.FromText(match)));
            }
        }
        finally{foreach(string suffix in new[]{"","-wal","-shm"})File.Delete(path+suffix);}
    }
    [Test]
    public void Fts4AuxiliariesAndOptionsMatchNative()
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        string setup="CREATE VIRTUAL TABLE f USING fts4(a,b,tokenize=unicode61,prefix='2,3');INSERT INTO f VALUES('one database engine with wal commit café','engine text database'),('search text engine database','database engine'),('wal database engine wal transaction','engine');CREATE VIRTUAL TABLE vocab USING fts4aux(f);CREATE VIRTUAL TABLE tok USING fts3tokenize(unicode61)";
        db.Execute(setup);native.Execute(setup);
        foreach(string match in new[]{"database","\"database engine\"","database OR wal","database engine","database -wal","database NEAR/2 engine"})
        foreach(string expression in new[]{"offsets(f)","snippet(f)","snippet(f,'[',']','...',-1,4)","hex(matchinfo(f))","hex(matchinfo(f,'pcnalxybs'))"})
        {
            string sql="SELECT rowid,"+expression+" FROM f WHERE f MATCH ?1 ORDER BY rowid";
            TestContext.WriteLine(sql+" / "+match);
            using(Assert.EnterMultipleScope()){BuiltinFunctionTests.AssertRows(native.Query(sql,NativeValue.From(match)).Rows,db.Query(sql,SqlValue.FromText(match)));}
        }
        BuiltinFunctionTests.AssertRows(native.Query("SELECT * FROM vocab").Rows,db.Query("SELECT * FROM vocab"));
        BuiltinFunctionTests.AssertRows(native.Query("SELECT * FROM tok WHERE input='Café WORLD'").Rows,db.Query("SELECT * FROM tok WHERE input='Café WORLD'"));
    }
    [TestCase("simple")] [TestCase("porter")] [TestCase("unicode61")]
    public void Fts4TokensMatchNative(string name)
    {
        using var db=Database.Open(":memory:");using var tokenizer=db.OpenTokenizer(name,[],false);using var native=new NativeDatabase();native.Execute("CREATE VIRTUAL TABLE tokens USING fts3tokenize("+name+")");
        foreach(string text in new[]{"","Hello, WORLD café cafés!","caresses ponies ties cats feed agreed disabled matting mating meeting milling messing meetings","relational conditional rational valenci hesitanci digitizer triplicate formative formalize electriciti electrical hopeful goodness","École Ångström Æther Straße İstanbul ǟ ́cat Ελληνικά中文 U00010400x","42 abc12345678901234567890 a_b hello-world"})
        {
            List<SqlValue[]> actual=[];int position=0;tokenizer.Tokenize(Encoding.UTF8.GetBytes(text),new(FtsTokenizeFlags.Document),(token,start,end,flags)=>actual.Add([SqlValue.FromText(token),SqlValue.FromInteger(start),SqlValue.FromInteger(end),SqlValue.FromInteger(position++)]));
            BuiltinFunctionTests.AssertRows(native.Query("SELECT token,start,end,position FROM tokens WHERE input=?1",NativeValue.From(text)).Rows,actual);
        }
    }
    [TestCase("simple")] [TestCase("porter")] [TestCase("unicode61")]
    public void Fts4NativeRoundTripSegmentsQueriesAndTransactions(string tokenizer)
    {
        string path=Path.Combine(Path.GetTempPath(),"puma-fts4-"+Guid.NewGuid()+".db");
        string[] queries=["database","database engine","\"database engine\"","wal OR search","database -wal","database NEAR/3 commit","trans*","a:database","café"];
        try
        {
            using(var db=Database.Open(path))
            {
                db.Execute("CREATE VIRTUAL TABLE f USING fts4(a,b,tokenize="+tokenizer+",prefix='2,3');BEGIN");
                using(var s=db.Prepare("INSERT INTO f(rowid,a,b) VALUES(?1,?2,?3)").Statement!)for(int i=1;i<=160;i++){s.Bind(1,i);s.BindText(2,i%3==0?"database engine transaction wal commit café":"search database text token "+i);s.BindText(3,"engine database query");Assert.That(s.Step(),Is.EqualTo(ResultCode.Done),db.LastError?.Message);s.Reset();}
                db.Execute("COMMIT");db.TryCheckpoint(CheckpointMode.Truncate);
                Assert.That(db.TryClose(),Is.EqualTo(ResultCode.Ok));
            }
            using(var native=new NativeDatabase(path))
            {
                native.Execute("INSERT INTO f(f) VALUES('integrity-check');BEGIN;DELETE FROM f WHERE rowid%5=0;INSERT INTO f(rowid,a,b) VALUES(999,'native database engine café','wal commit');COMMIT;PRAGMA wal_checkpoint(TRUNCATE)");
            }
            using(var db=Database.Open(path))using(var native=new NativeDatabase(path))
            {
                foreach(string query in queries)BuiltinFunctionTests.AssertRows(native.Query("SELECT rowid,a,b FROM f WHERE f MATCH ?1 ORDER BY rowid",NativeValue.From(query)).Rows,db.Query("SELECT rowid,a,b FROM f WHERE f MATCH ?1 ORDER BY rowid",SqlValue.FromText(query)));
                db.Execute("BEGIN;SAVEPOINT s;DELETE FROM f WHERE f MATCH 'wal';ROLLBACK TO s;RELEASE s;COMMIT");
                BuiltinFunctionTests.AssertRows(native.Query("SELECT * FROM f ORDER BY rowid").Rows,db.Query("SELECT * FROM f ORDER BY rowid"));
                db.Execute("UPDATE f SET a='replacement database engine' WHERE rowid=999;DELETE FROM f WHERE rowid<20;INSERT INTO f(f) VALUES('optimize')");
                native.Execute("INSERT INTO f(f) VALUES('integrity-check')");
                foreach(string query in queries)BuiltinFunctionTests.AssertRows(native.Query("SELECT rowid FROM f WHERE f MATCH ?1 ORDER BY rowid",NativeValue.From(query)).Rows,db.Query("SELECT rowid FROM f WHERE f MATCH ?1 ORDER BY rowid",SqlValue.FromText(query)));
            }
        }
        finally{foreach(string suffix in new[]{"","-wal","-shm"})File.Delete(path+suffix);}
    }
}
