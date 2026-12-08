using System.Text;
using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Storage;
using PumaDB.Tests.Native;
using PumaDB.Values;
namespace PumaDB.Tests;

public sealed class ExtensionCompatibilityTests
{
    [Test]
    public void Fts5ActiveCursorReseeksAfterMutation()
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();const string setup="CREATE VIRTUAL TABLE f USING fts5(a);INSERT INTO f VALUES('alpha one'),('alpha two'),('alpha three')";db.Execute(setup);native.Execute(setup);
        const string sql="SELECT rowid,a FROM f WHERE f MATCH 'alpha' ORDER BY rowid",mutation="UPDATE f SET a='beta' WHERE rowid=2;DELETE FROM f WHERE rowid=3;INSERT INTO f(rowid,a) VALUES(4,'alpha four')";
        var expected=native.QueryAcrossMutation(sql,mutation);Assert.That(expected.ResultCode,Is.Zero,expected.Error);
        using var s=db.Prepare(sql).Statement!;List<SqlValue[]> rows=[];Assert.That(s.Step(),Is.EqualTo(ResultCode.Row));rows.Add([s.CopyValue(0),s.CopyValue(1)]);db.Execute(mutation);ResultCode code;while((code=s.Step())==ResultCode.Row)rows.Add([s.CopyValue(0),s.CopyValue(1)]);Assert.That(code,Is.EqualTo(ResultCode.Done),db.LastError?.Message);BuiltinFunctionTests.AssertRows(expected.Rows,rows);
    }
    [TestCase("fts4")] [TestCase("fts5")] [TestCase("rtree")]
    public void RenameCommitRollbackAndSavepointsKeepModuleMetadata(string module)
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        string setup=module=="rtree"?"CREATE VIRTUAL TABLE f USING rtree(id,x0,x1);INSERT INTO f VALUES(1,2,3)":"CREATE VIRTUAL TABLE f USING "+module+"(body);INSERT INTO f VALUES('alpha beta')";
        db.Execute(setup);native.Execute(setup);
        foreach(string transaction in new[]{"BEGIN;ALTER TABLE f RENAME TO g;ROLLBACK", "BEGIN;SAVEPOINT s;ALTER TABLE f RENAME TO g;ROLLBACK TO s;RELEASE s;COMMIT", "ALTER TABLE f RENAME TO g"})
        {
            db.Execute(transaction);native.Execute(transaction);string table=transaction.StartsWith("ALTER")?"g":"f";
            string query=module=="rtree"?"SELECT * FROM "+table:"SELECT rowid,body FROM "+table+" WHERE "+table+" MATCH 'alpha'";
            BuiltinFunctionTests.AssertRows(native.Query(query).Rows,db.Query(query));
        }
        string update=module=="rtree"?"UPDATE g SET x1=4 WHERE id=1":"UPDATE g SET body='changed alpha' WHERE g MATCH 'alpha'";db.Execute(update);native.Execute(update);
        BuiltinFunctionTests.AssertRows(native.Query("SELECT * FROM g").Rows,db.Query("SELECT * FROM g"));
        db.Execute("DROP TABLE g");Assert.That(db.Query("SELECT name FROM sqlite_schema WHERE name LIKE 'g%'"),Is.Empty);
    }
    [Test]
    public void DefaultModuleListingRemovalAndDefensiveShadowWrites()
    {
        using var db=Database.Open(":memory:");var names=db.Query("PRAGMA module_list").Select(r=>r[0].GetText()).ToArray();
        Assert.That(names,Does.Contain("fts4").And.Contain("fts5").And.Contain("rtree"));Assert.That(names,Does.Not.Contain("fts3").And.Not.Contain("geopoly"));
        Assert.That(EngineInfo.CompileOptionUsed("ENABLE_FTS4") && EngineInfo.CompileOptionUsed("ENABLE_FTS5") && EngineInfo.CompileOptionUsed("ENABLE_RTREE"),Is.True);
        using(var native=new NativeDatabase()){const string functions="SELECT name,builtin,type,enc,narg,flags FROM pragma_function_list WHERE name IN('bm25','fts5_locale','fts5_source_id','snippet','highlight','matchinfo','offsets','optimize','rtreecheck','rtreenode','rtreedepth') ORDER BY name,narg,enc";BuiltinFunctionTests.AssertRows(native.Query(functions).Rows,db.Query(functions));}
        db.RegisterModule("fts5",null);Assert.That(db.TryExecute("CREATE VIRTUAL TABLE f USING fts5(a)"),Is.EqualTo(ResultCode.Error));
        db.DropModules(["rtree"]);Assert.That(db.TryExecute("CREATE VIRTUAL TABLE f USING fts4(a)"),Is.EqualTo(ResultCode.Error));db.Execute("CREATE VIRTUAL TABLE r USING rtree(id,x,y)");
    }
    [TestCase("fts4")] [TestCase("fts5")]
    public void DenseNearBooleanColumnAndMultipleMatchQueriesAgreeWithNative(string module)
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();string setup="CREATE VIRTUAL TABLE f USING "+module+"(a,b)";db.Execute(setup);native.Execute(setup);
        var random=new Random(117);string[] terms=["a","b","c","d","unknown"];
        for(int i=0;i<90;i++){string a=string.Join(' ',Enumerable.Range(0,20).Select(_=>terms[random.Next(terms.Length)]));string b=string.Join(' ',Enumerable.Range(0,8).Select(_=>terms[random.Next(terms.Length)]));db.Query("INSERT INTO f VALUES(?1,?2)",SqlValue.FromText(a),SqlValue.FromText(b));native.Query("INSERT INTO f VALUES(?1,?2)",NativeValue.From(a),NativeValue.From(b));}
        string[] queries=module=="fts5"?["NEAR(a b c,0)","NEAR(a b c,1)","NEAR(\"a b\" c d,0)","NEAR(a a a,0)","NEAR(a b,0)","a NOT b c","a OR b AND c","a : (b OR c)","{a b}:NEAR(a b,1)","-a:c","^a","a + b*","(a OR b) AND (c OR d)"]:["a NEAR/0 b NEAR/0 c","\"a b\" NEAR/0 c NEAR/1 d","a NEAR/0 a NEAR/0 a","a OR b c","a -b","a:b","unknown:foo","\"a* b*\""];
        foreach(string query in queries)
        {
            string projection=module=="fts5"?"rowid,highlight(f,0,'[',']'),highlight(f,1,'[',']')":"rowid,offsets(f),hex(matchinfo(f,'pcxys'))";
            string sql="SELECT "+projection+" FROM f WHERE f MATCH ?1 ORDER BY rowid";var expected=native.Query(sql,NativeValue.From(query));Assert.That(expected.ResultCode,Is.Zero,query+": "+expected.Error);
            try{BuiltinFunctionTests.AssertRows(expected.Rows,db.Query(sql,SqlValue.FromText(query)));}catch(Exception e){Assert.Fail(query+": "+e);}
        }
        string multiple="SELECT rowid,"+(module=="fts5"?"highlight(f,0,'[',']')":"offsets(f)")+" FROM f WHERE a MATCH 'a' AND b MATCH 'b' ORDER BY rowid";
        var result=native.Query(multiple);if(result.ResultCode==0)BuiltinFunctionTests.AssertRows(result.Rows,db.Query(multiple));
        string edit="UPDATE f SET a="+(module=="fts5"?"highlight(f,0,'[',']')":"snippet(f,'[',']','...',0)")+" WHERE f MATCH 'd'";db.Execute(edit);native.Execute(edit);
        BuiltinFunctionTests.AssertRows(native.Query("SELECT * FROM f ORDER BY rowid").Rows,db.Query("SELECT * FROM f ORDER BY rowid"));
    }
    [TestCase("rtree")] [TestCase("rtree_i32")]
    public void CoordinatesAndMixedMutationsMatchIndependentNativeTree(string module)
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();string setup="CREATE VIRTUAL TABLE r USING "+module+"(id,x0,x1,y0,y1,+label)";db.Execute(setup);native.Execute(setup);var random=new Random(402);
        db.Execute("BEGIN");native.Execute("BEGIN");
        for(int i=1;i<=1400;i++)
        {
            double x=(random.NextDouble()-.5)*1e8,y=(random.NextDouble()-.5)*1e8;
            string sql="INSERT INTO r VALUES(?1,?2,?3,?4,?5,?6)";
            db.Query(sql,SqlValue.FromInteger(i),SqlValue.FromReal(x),SqlValue.FromReal(x+13.071),SqlValue.FromReal(y),SqlValue.FromReal(y+7.809),SqlValue.FromText("r"+i));native.Query(sql,NativeValue.From(i),NativeValue.From(x),NativeValue.From(x+13.071),NativeValue.From(y),NativeValue.From(y+7.809),NativeValue.From("r"+i));
        }
        foreach(string edit in new[]{"COMMIT","DELETE FROM r WHERE id%3=0","UPDATE r SET x0=-1.25,x1=1.25,label='x' WHERE id%7=0","UPDATE r SET id=id+10000 WHERE id%11=0"}){db.Execute(edit);native.Execute(edit);}
        foreach(string sql in new[]{"SELECT * FROM r ORDER BY id","SELECT id FROM r WHERE x0<'abc' AND y1>0 ORDER BY id","SELECT id FROM r WHERE x0>=-100 AND x1<=100 ORDER BY id"})BuiltinFunctionTests.AssertRows(native.Query(sql).Rows,db.Query(sql));
        Assert.That(db.Query("SELECT rtreecheck('r')")[0][0].GetText(),Is.EqualTo("ok"));db.Execute("DELETE FROM r WHERE id<10000");Assert.That(db.Query("SELECT rtreecheck('r')")[0][0].GetText(),Is.EqualTo("ok"));
    }
    [TestCase(32)] [TestCase(512)] [TestCase(65536)]
    public void Fts5PageSizesAndLargeTermsRoundTripNative(int pageSize)
    {
        string path=Path.Combine(Path.GetTempPath(),"puma-fts-pages-"+Guid.NewGuid()+".db");
        try
        {
            using(var db=Database.Open(path))
            {
                db.Execute("CREATE VIRTUAL TABLE f USING fts5(body,prefix='2 4');INSERT INTO f(f,rank) VALUES('pgsz',"+pageSize+");BEGIN");
                for(int i=1;i<=30;i++)db.Query("INSERT INTO f VALUES(?1)",SqlValue.FromText(string.Join(' ',Enumerable.Repeat("alpha beta ",200))+new string('x',i*100)));
                db.Execute("COMMIT");db.TryCheckpoint(CheckpointMode.Truncate);
            }
            using(var native=new NativeDatabase(path)){native.Execute("INSERT INTO f(f) VALUES('integrity-check');INSERT INTO f(f) VALUES('optimize')");}
            using(var db=Database.Open(path))using(var native=new NativeDatabase(path))foreach(string match in new[]{"alpha","beta","alp*",new string('x',100)})BuiltinFunctionTests.AssertRows(native.Query("SELECT rowid FROM f WHERE f MATCH ?1 ORDER BY rowid",NativeValue.From(match)).Rows,db.Query("SELECT rowid FROM f WHERE f MATCH ?1 ORDER BY rowid",SqlValue.FromText(match)));
        }
        finally{foreach(string suffix in new[]{"","-wal","-shm"})File.Delete(path+suffix);}
    }
}
