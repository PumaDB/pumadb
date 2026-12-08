using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Storage;
using PumaDB.Tests.Native;
using PumaDB.Values;
namespace PumaDB.Tests;

public sealed class ExtensionOptionsTests
{
    [TestCase("fts4","")] [TestCase("fts5","")] [TestCase("fts5",",content=''")] [TestCase("fts5",",content='docs'")]
    public void RowidLookupsAndRangesPreserveAffinity(string module,string options)
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();string setup="CREATE TABLE docs(a);INSERT INTO docs(rowid,a) VALUES(-2,'alpha'),(1,'beta'),(3,'gamma');CREATE VIRTUAL TABLE f USING "+module+"(a"+options+");INSERT INTO f(rowid,a) SELECT rowid,a FROM docs";db.Execute(setup);native.Execute(setup);
        foreach(string predicate in new[]{"rowid=1","rowid='1'","rowid=1.5","rowid=NULL","rowid=x'31'","rowid='word'","rowid>0.5 AND rowid<'3'","rowid>='-2' AND rowid<=2.5","rowid<'word'"})
        {string sql="SELECT rowid FROM f WHERE "+predicate+" ORDER BY rowid";BuiltinFunctionTests.AssertRows(native.Query(sql).Rows,db.Query(sql));}
    }
    [TestCase("fts4")] [TestCase("fts5")]
    public void PendingTermsUndoSurvivesFlushRebuildAndNestedRollback(string module)
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        string setup="CREATE VIRTUAL TABLE f USING "+module+"(a);BEGIN;INSERT INTO f(rowid,a) VALUES(1,'alpha'),(2,'beta');SAVEPOINT outer_save;INSERT INTO f(rowid,a) VALUES(3,'gamma');SAVEPOINT inner_save";db.Execute(setup);native.Execute(setup);
        void Same(string sql){db.Execute(sql);native.Execute(sql);}
        void Matches(){foreach(string term in new[]{"alpha","beta","gamma","delta","epsilon"})BuiltinFunctionTests.AssertRows(native.Query("SELECT rowid FROM f WHERE f MATCH ?1 ORDER BY rowid",NativeValue.From(term)).Rows,db.Query("SELECT rowid FROM f WHERE f MATCH ?1 ORDER BY rowid",SqlValue.FromText(term)));}
        Same("UPDATE f SET a='delta' WHERE rowid=1;INSERT INTO f(f) VALUES('flush');INSERT INTO f(rowid,a) VALUES(4,'epsilon');INSERT INTO f(f) VALUES('rebuild');ROLLBACK TO inner_save");Matches();
        Same("DELETE FROM f WHERE rowid=2;INSERT INTO f(f) VALUES('flush');ROLLBACK TO inner_save");Matches();
        Same("RELEASE inner_save;INSERT INTO f(f) VALUES('optimize');ROLLBACK TO outer_save");Matches();
        Same("UPDATE f SET a='epsilon' WHERE rowid=2;RELEASE outer_save;COMMIT;INSERT INTO f(f) VALUES('integrity-check')");Matches();
    }
    [Test]
    public void AuxiliaryArgumentErrorsAndRepeatedPrefixOptionsMatchNative()
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();const string setup="CREATE VIRTUAL TABLE f USING fts5(a,prefix='2',prefix='3');INSERT INTO f VALUES('alpha beta')";db.Execute(setup);native.Execute(setup);
        foreach(string sql in new[]{"SELECT highlight(f) FROM f WHERE f MATCH 'alpha'","SELECT snippet(f,0) FROM f WHERE f MATCH 'alpha'","SELECT fts5_get_locale(f) FROM f WHERE f MATCH 'alpha'"})Assert.That((int)db.TryExecute(sql)&255,Is.EqualTo(native.Query(sql).ResultCode));
        foreach(string term in new[]{"al*","alp*"})BuiltinFunctionTests.AssertRows(native.Query("SELECT rowid FROM f WHERE f MATCH ?1",NativeValue.From(term)).Rows,db.Query("SELECT rowid FROM f WHERE f MATCH ?1",SqlValue.FromText(term)));
        using(var registration=db.RegisterFtsFunction("catalog_aux",(context,args)=>SqlValue.Null))Assert.That(db.Query("SELECT name,narg FROM pragma_function_list WHERE name='catalog_aux'").Select(r=>(r[0].GetText(),r[1].ToInteger())),Is.EqualTo(new[]{("catalog_aux",-1L)}));
        Assert.That(db.Query("SELECT name FROM pragma_function_list WHERE name='catalog_aux'"),Is.Empty);
    }
    [TestCase("fts4")] [TestCase("fts5")]
    public void MaintenanceCommandsAndInvalidUtf8AuxiliaryOutputMatchNative(string module)
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();string setup="CREATE VIRTUAL TABLE f USING "+module+"(a,prefix='2,2,3');INSERT INTO f VALUES('alpha beta');INSERT INTO f VALUES('alpha gamma')";db.Execute(setup);native.Execute(setup);
        if(module=="fts4")
        {
            for(int i=0;i<2;i++)BuiltinFunctionTests.AssertRows(native.Query("SELECT optimize(f) FROM f LIMIT 1").Rows,db.Query("SELECT optimize(f) FROM f LIMIT 1"));
        }
        foreach(string command in module=="fts4"?new[]{"FLUSH","automerge=0","merge=10,2","OPTIMIZE","REBUILD","integrity-check"}:new[]{"FLUSH","OPTIMIZE","REBUILD","integrity-check"}){string sql="INSERT INTO f(f) VALUES('"+command+"')";native.Execute(sql);db.Execute(sql);}
        byte[] text=[.."alpha "u8,0xff,0x80,.." café beta"u8];db.Query("INSERT INTO f VALUES(?1)",SqlValue.FromText(text));native.Query("INSERT INTO f VALUES(?1)",NativeValue.FromUtf8(text));
        string query=module=="fts4"?"SELECT snippet(f,'[',']','...',0,64) FROM f WHERE f MATCH 'alpha' ORDER BY rowid":"SELECT highlight(f,0,'[',']'),snippet(f,0,'[',']','...',64) FROM f WHERE f MATCH 'alpha' ORDER BY rowid";
        BuiltinFunctionTests.AssertRows(native.Query(query).Rows,db.Query(query));
    }
    [Test]
    public void InferredExternalColumnsAndDefensiveShadowProtection()
    {
        using var db=Database.Open(":memory:",new(){Defensive=true});using var native=new NativeDatabase();string setup="CREATE TABLE content(a,b,lid);INSERT INTO content VALUES('alpha beta','gamma',1);CREATE VIRTUAL TABLE f USING fts4(content=content,languageid=lid,notindexed=b);INSERT INTO f(f) VALUES('rebuild')";db.Execute(setup);native.Execute(setup);
        const string query="SELECT rowid,* FROM f WHERE f MATCH 'alpha' AND lid=1";BuiltinFunctionTests.AssertRows(native.Query(query).Rows,db.Query(query));
        Assert.That(db.TryExecute("DELETE FROM f_segdir"),Is.EqualTo(ResultCode.Error));db.Execute("INSERT INTO f(f) VALUES('optimize')");
        Assert.That(db.Prepare("SELECT * FROM f",new(NoVirtualTables:true)).Code,Is.EqualTo(ResultCode.Error));
        using var authorizer=Database.Open(":memory:",new(){Authorizer=r=>r.Action=="CREATE_TABLE" && r.Object=="g_idx"?AuthorizationResult.Deny:AuthorizationResult.Allow});
        Assert.That(authorizer.TryExecute("CREATE VIRTUAL TABLE g USING fts5(a)"),Is.EqualTo(ResultCode.Authorization));Assert.That(authorizer.Query("SELECT name FROM sqlite_schema WHERE name LIKE 'g%'"),Is.Empty);
        db.Execute("CREATE TABLE f_data(a);INSERT INTO f_data VALUES(1);CREATE VIRTUAL TABLE g USING fts5(a);CREATE TABLE g_segments(a);INSERT INTO g_segments VALUES(1)");
        Assert.That(db.Query("SELECT type FROM pragma_table_list WHERE name IN('f_data','g_segments')").Select(r=>r[0].GetText()),Is.EqualTo(new[]{"table","table"}));
    }
    [TestCase("fts4","a,b,notindexed=b,prefix='1,2,4',order=desc,languageid=lid")]
    [TestCase("fts4","a,b,matchinfo=fts3")]
    [TestCase("fts4","a,b,compress=hex,uncompress=unhex")]
    [TestCase("fts5","a,b UNINDEXED,columnsize=0,prefix='1 2 4'")]
    [TestCase("fts5","a,b UNINDEXED,content='',contentless_delete=1,contentless_unindexed=1")]
    [TestCase("fts5","a,b,content='',columnsize=0,detail=none")]
    public void StorageOptionsRetainNativeValuesAndMatches(string module,string options)
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();string setup="CREATE VIRTUAL TABLE f USING "+module+"("+options+")";db.Execute(setup);native.Execute(setup);
        bool language=options.Contains("languageid");string insert="INSERT INTO f(rowid,a,b"+(language?",lid":"")+") VALUES(?1,?2,?3"+(language?",?4":"")+")";
        for(int i=1;i<=9;i++){var values=new List<SqlValue>{SqlValue.FromInteger(i),SqlValue.FromText("école café alpha "+i),SqlValue.FromText("beta beta")};var args=new List<NativeValue>{NativeValue.From(i),NativeValue.From("école café alpha "+i),NativeValue.From("beta beta")};if(language){values.Add(SqlValue.FromInteger(i%3));args.Add(NativeValue.From(i%3));}db.Query(insert,values.ToArray());Assert.That(native.Query(insert,args.ToArray()).ResultCode,Is.Zero);}
        foreach(string word in new[]{"école","é*","caf*","alpha","beta"})
        {
            string sql="SELECT rowid FROM f WHERE f MATCH ?1"+(language?" AND lid=1":"")+" ORDER BY rowid DESC";BuiltinFunctionTests.AssertRows(native.Query(sql,NativeValue.From(word)).Rows,db.Query(sql,SqlValue.FromText(word)));
        }
        if(!options.Contains("content='',columnsize=0"))BuiltinFunctionTests.AssertRows(native.Query("SELECT rowid,a,b FROM f ORDER BY rowid").Rows,db.Query("SELECT rowid,a,b FROM f ORDER BY rowid"));
        string check="INSERT INTO f(f) VALUES('integrity-check')";Assert.That(db.TryExecute(check),Is.EqualTo((ResultCode)native.Query(check).ExtendedCode),db.LastError?.Message);
    }
    [TestCase("simple","")] [TestCase("simple","','")] [TestCase("simple","'ignored',','")] [TestCase("simple","'ignored',''")]
    [TestCase("unicode61","'remove_diacritics=0','tokenchars=-_'")] [TestCase("porter","'ignored'")]
    public void LegacyTokenizerArgumentsAndByteOffsetsMatchNative(string name,string options)
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();string setup="CREATE VIRTUAL TABLE t USING fts3tokenize("+name+(options.Length>0?","+options:"")+")";db.Execute(setup);native.Execute(setup);
        foreach(byte[] bytes in new[]{System.Text.Encoding.UTF8.GetBytes("Hello,world café test-word_a 42"),new byte[]{65,0,66,32,0xff,0x80,67}})
        {var expected=native.Query("SELECT token,start,end,position FROM t WHERE input=?1",NativeValue.FromUtf8(bytes));BuiltinFunctionTests.AssertRows(expected.Rows,db.Query("SELECT token,start,end,position FROM t WHERE input=?1",SqlValue.FromText(bytes)));}
    }
    [TestCase("fts5","UPDATE f_data SET block=x'00' WHERE id=10")]
    [TestCase("fts5","UPDATE f_data SET block=x'00' WHERE id>10")]
    [TestCase("fts5","UPDATE f_docsize SET sz=x'80'")]
    [TestCase("fts5","UPDATE f_content SET c0='corrupted different content'")]
    [TestCase("fts5","UPDATE f_idx SET pgno=9223372036854775807")]
    [TestCase("fts4","UPDATE f_segdir SET root=x'00'")]
    [TestCase("fts4","UPDATE f_docsize SET size=x'80'")]
    [TestCase("fts4","UPDATE f_content SET c0a='corrupted different content'")]
    public void IntegrityCheckRejectsMalformedAndInconsistentShadows(string module,string damage)
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();string setup="CREATE VIRTUAL TABLE f USING "+module+"(a);INSERT INTO f VALUES('alpha beta gamma')";db.Execute(setup);native.Execute(setup);db.Execute(damage);native.Execute(damage);
        const string check="INSERT INTO f(f) VALUES('integrity-check')";
        // Native FTS4 does not inspect docsize, and native FTS5's checksum can
        // bypass the seek directory. The managed structural checks cover both.
        bool stricter=module=="fts4" && damage.Contains("docsize") || damage.Contains("f_idx");
        Assert.That(native.Query(check).ResultCode,Is.EqualTo(stricter?0:11));Assert.That((int)db.TryExecute(check)&255,Is.EqualTo(11),db.LastError?.Message);
    }
    [Test]
    public void RtreeMalformedNodesAndMappingsAreRejected()
    {
        foreach(string damage in new[]{"UPDATE r_node SET data=x'0000'", "UPDATE r_rowid SET nodeno=999"})
        {
            using var db=Database.Open(":memory:");using var native=new NativeDatabase();const string setup="CREATE VIRTUAL TABLE r USING rtree(id,x0,x1);INSERT INTO r VALUES(1,2,3)";db.Execute(setup);native.Execute(setup);db.Execute(damage);native.Execute(damage);
            Assert.That(db.Query("SELECT rtreecheck('r')")[0][0].GetText(),Is.Not.EqualTo("ok"));var result=native.Query("SELECT rtreecheck('r')");Assert.That(result.ResultCode!=0 || result.Rows[0][0].Text!="ok",Is.True);
        }
    }
    [Test]
    public void NativeContentlessDeleteTombstonesAndConfigurationRoundTrip()
    {
        string path=Path.Combine(Path.GetTempPath(),"puma-fts-origins-"+Guid.NewGuid()+".db");
        try
        {
            using(var n=new NativeDatabase(path))
            {
                n.Execute("PRAGMA journal_mode=WAL;CREATE VIRTUAL TABLE f USING fts5(a,b UNINDEXED,content='',contentless_delete=1,contentless_unindexed=1,prefix='2 3');INSERT INTO f(f,rank) VALUES('automerge',0);INSERT INTO f(f,rank) VALUES('crisismerge',100)");
                for(int batch=0;batch<12;batch++){n.Execute("BEGIN");for(int i=0;i<25;i++)n.Query("INSERT INTO f(rowid,a,b) VALUES(?1,?2,?3)",NativeValue.From(batch*25+i),NativeValue.From("alpha beta token"+i),NativeValue.From("stored"+i));n.Execute("COMMIT");}n.Execute("DELETE FROM f WHERE rowid%4=0;INSERT INTO f(f) VALUES('integrity-check');PRAGMA wal_checkpoint(TRUNCATE)");
            }
            using(var db=Database.Open(path))using(var native=new NativeDatabase(path))
            {
                foreach(string query in new[]{"SELECT rowid,b FROM f WHERE f MATCH 'alpha' ORDER BY rowid","SELECT rowid,b FROM f WHERE f MATCH 'tok*' ORDER BY rowid"})BuiltinFunctionTests.AssertRows(native.Query(query).Rows,db.Query(query));
                db.Execute("UPDATE f SET a='changed gamma' WHERE rowid=1;DELETE FROM f WHERE rowid=2;INSERT INTO f(f,rank) VALUES('secure-delete',1);INSERT INTO f(f) VALUES('optimize');INSERT INTO f(f) VALUES('integrity-check')");native.Execute("INSERT INTO f(f) VALUES('integrity-check')");
                BuiltinFunctionTests.AssertRows(native.Query("SELECT rowid,b FROM f WHERE f MATCH 'gamma'").Rows,db.Query("SELECT rowid,b FROM f WHERE f MATCH 'gamma'"));
            }
        }
        finally{foreach(string suffix in new[]{"","-wal","-shm"})File.Delete(path+suffix);}
    }
    private sealed class FailingTokenizer(Action disposed):FtsTokenizer
    {public override void Tokenize(ReadOnlySpan<byte> text,FtsTokenizeContext context,FtsTokenCallback emit)=>throw new OperationCanceledException("tokenizer cancellation");public override void Dispose()=>disposed();}
    [Test]
    public void CallbackFailuresReleaseStatementsAuxDataAndModuleOwners()
    {
        var db=Database.Open(":memory:");int disposed=0,destroyed=0;using var tokenizer=db.RegisterFtsTokenizer("failing",_=>new FailingTokenizer(()=>disposed++),()=>destroyed++);
        db.Execute("CREATE VIRTUAL TABLE f USING fts5(a,tokenize='failing')");Assert.That(db.TryExecute("INSERT INTO f VALUES('alpha')"),Is.EqualTo(ResultCode.Interrupt));db.Execute("DROP TABLE f");Assert.That(disposed,Is.EqualTo(1));
        db.Execute("CREATE VIRTUAL TABLE f USING fts5(a);INSERT INTO f VALUES('alpha')");int aux=0;using var function=db.RegisterFtsFunction("fail",(context,args)=>{context.SetAuxData(new object(),_=>aux++);throw new InvalidOperationException("failure");});
        Assert.That(db.TryExecute("SELECT fail(f) FROM f WHERE f MATCH 'alpha'"),Is.EqualTo(ResultCode.Error));Assert.That(aux,Is.EqualTo(1));db.Execute("CREATE VIRTUAL TABLE r USING rtree(id,x0,x1);INSERT INTO r VALUES(1,0,1)");int query=0;
        using var geometry=db.RegisterRtreeQuery("fail_rtree",(context,coords)=>{context.QueryData=new object();context.DestroyQueryData=_=>query++;throw new InvalidOperationException("failure");});Assert.That(db.TryExecute("SELECT id FROM r WHERE id MATCH fail_rtree()"),Is.EqualTo(ResultCode.Error));Assert.That(query,Is.EqualTo(1));
        db.Execute("INSERT INTO r VALUES(2,2,3)");Assert.That(db.TryClose(),Is.EqualTo(ResultCode.Ok));Assert.That(destroyed,Is.EqualTo(1));
    }
}
