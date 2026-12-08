using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Tests.Native;
using PumaDB.Values;

namespace PumaDB.Tests;

public sealed class M17FtsReadTests
{
    [TestCase(32,"full",false)][TestCase(64,"full",false)][TestCase(4050,"full",false)]
    [TestCase(32,"column",false)][TestCase(64,"none",false)]
    [TestCase(64,"full",true)][TestCase(4050,"full",true)]
    public void ShortPostingAdvanceKeepsLiteralRowsBoundariesAndPositions(int pageSize,string detail,bool managedWriter)
    {
        string path=Path.Combine(Path.GetTempPath(),"puma-m17-postings-"+Guid.NewGuid()+".db");
        try
        {
            string setup=$"PRAGMA journal_mode=WAL;CREATE VIRTUAL TABLE f USING fts5(a,b,detail={detail});INSERT INTO f(f,rank) VALUES('pgsz',{pageSize});"+
                "WITH RECURSIVE s(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM s WHERE x<640) INSERT INTO f(rowid,a,b) SELECT x-301+(x/113)*1000,replace(printf('%.*c',CASE x%6 WHEN 0 THEN 0 WHEN 1 THEN 2 WHEN 2 THEN 20 WHEN 3 THEN 63 WHEN 4 THEN 64 ELSE 128 END,'x'),'x','x ')||'alpha',CASE x%3 WHEN 0 THEN 'alpha' ELSE 'beta' END FROM s;"+
                "INSERT INTO f(rowid,a,b) VALUES(-9223372036854775808,'alpha','alpha'),(9223372036854775807,'alpha','beta');";
            if(managedWriter){using var writer=Database.Open(path);writer.Execute(setup);}
            else{using var writer=new NativeDatabase(path);writer.Execute(setup);}
            using var native=new NativeDatabase(path);using var db=Database.Open(path);
            foreach(string order in new[]{"ASC","DESC"})
            {
                string query="SELECT rowid FROM f WHERE f MATCH 'alpha' ORDER BY rowid "+order;
                BuiltinFunctionTests.AssertRows(native.Query(query).Rows,db.Query(query));
                BuiltinFunctionTests.AssertRows(native.Query(query).Rows,db.Query(query));
                if(detail=="full")
                {
                    query="SELECT rowid,highlight(f,0,'[',']') FROM f WHERE f MATCH '\"x alpha\"' ORDER BY rowid "+order;
                    BuiltinFunctionTests.AssertRows(native.Query(query).Rows,db.Query(query));
                }
            }
            db.Execute("INSERT INTO f(f,rank) VALUES('merge',16);INSERT INTO f(f) VALUES('optimize')");
            native.Execute("INSERT INTO f(f) VALUES('integrity-check')");
        }
        finally{foreach(string suffix in new[]{"","-wal","-shm"})File.Delete(path+suffix);}
    }

    [TestCase("fts4")][TestCase("fts5")]
    public void DependentCursorReuseRetainsIndependentFiltersAndOwnedRows(string module)
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        string setup="CREATE VIRTUAL TABLE f USING "+module+"(a);INSERT INTO f(rowid,a) VALUES(1,'alpha beta'),(2,'beta'),(3,'gamma alpha');CREATE TABLE terms(id INTEGER PRIMARY KEY,t);INSERT INTO terms VALUES(1,'alpha'),(2,'absent'),(3,'beta'),(4,'alpha')";
        native.Execute(setup);db.Execute(setup);
        foreach(string sql in new[]{
            "SELECT terms.id,f.rowid,f.a FROM terms CROSS JOIN f WHERE f MATCH terms.t ORDER BY terms.id,f.rowid",
            "SELECT terms.id,f.rowid FROM terms CROSS JOIN f WHERE f.rowid=terms.id ORDER BY terms.id",
            "SELECT terms.id,(SELECT sum(rowid) FROM f WHERE f MATCH terms.t) FROM terms ORDER BY terms.id",
            "SELECT terms.id,f.rowid FROM terms CROSS JOIN f WHERE f MATCH terms.t ORDER BY terms.id LIMIT 1"})
        {
            using var statement=db.Prepare(sql).Statement!;
            for(int pass=0;pass<3;pass++)
            {
                List<SqlValue[]> rows=[];while(statement.Step()==ResultCode.Row)rows.Add(Enumerable.Range(0,statement.ColumnCount).Select(statement.CopyValue).ToArray());
                BuiltinFunctionTests.AssertRows(native.Query(sql).Rows,rows);statement.Reset();
            }
        }
    }

    [Test]
    public void ReusedFts5FiltersReleaseAuxiliaryStateAtEachBoundary()
    {
        using var db=Database.Open(":memory:");int created=0,destroyed=0;
        using var registration=db.RegisterFtsFunction("observe",(context,_)=>
        {
            if(context.GetAuxData<object>() is null){created++;context.SetAuxData(new object(),_=>destroyed++);}
            return SqlValue.FromInteger(context.RowId);
        });
        db.Execute("CREATE VIRTUAL TABLE f USING fts5(a);INSERT INTO f VALUES('alpha beta'),('beta');CREATE TABLE terms(t);INSERT INTO terms VALUES('alpha'),('absent'),('beta'),('alpha')");
        using var s=db.Prepare("SELECT observe(f) FROM terms CROSS JOIN f WHERE f MATCH terms.t").Statement!;
        while(s.Step()==ResultCode.Row){}Assert.That(created,Is.EqualTo(3));Assert.That(destroyed,Is.EqualTo(created));
        s.Reset();Assert.That(s.Step(),Is.EqualTo(ResultCode.Row));s.Reset();Assert.That(destroyed,Is.EqualTo(created));
    }

    [TestCase("fts4(a,b)")]
    [TestCase("fts4(a,b,languageid=lang)")]
    [TestCase("fts5(a,b)")]
    [TestCase("fts5(a,b,content='',contentless_delete=1)")]
    [TestCase("fts5(a,b,content='docs')")]
    [TestCase("fts5(a,b,content='docs',content_rowid='id')")]
    public void PointLookupRetainsAffinityBoundsResetAndRename(string definition)
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        void Both(string sql){native.Execute(sql);db.Execute(sql);}
        Both("CREATE TABLE docs(id INTEGER PRIMARY KEY,a,b);INSERT INTO docs VALUES(-9,'negative','n'),(0,'zero','z'),(7,'seven','s');CREATE VIRTUAL TABLE f USING "+definition+";INSERT INTO f(rowid,a,b) SELECT id,a,b FROM docs");
        foreach(string key in new[]{"-9","0","7","99","'7'","'7.0'","7.5","'abc'","NULL","x'37'","9223372036854775807","-9223372036854775808"})
        foreach(string suffix in new[]{""," AND rowid<0"," AND rowid>=0 ORDER BY rowid DESC"," AND rowid IS NOT NULL LIMIT 1"})
        {
            string sql="SELECT rowid,a,b FROM f WHERE rowid="+key+suffix;
            BuiltinFunctionTests.AssertRows(native.Query(sql).Rows,db.Query(sql));
        }
        if(definition.Contains("languageid",StringComparison.Ordinal))
        {
            Both("INSERT INTO f(rowid,a,b,lang) VALUES(11,'other','x',2)");
            foreach(int language in new[]{0,2,3})
            {
                string sql="SELECT rowid,a,b FROM f WHERE rowid=11 AND lang="+language;
                BuiltinFunctionTests.AssertRows(native.Query(sql).Rows,db.Query(sql));
            }
        }
        Both("ALTER TABLE f RENAME TO renamed");
        const string renamed="SELECT rowid,a FROM renamed WHERE rowid=7";
        BuiltinFunctionTests.AssertRows(native.Query(renamed).Rows,db.Query(renamed));
        foreach(string term in new[]{"seven","missing"})
        {
            string sql="SELECT rowid FROM renamed WHERE renamed MATCH '"+term+"' AND rowid=7";
            BuiltinFunctionTests.AssertRows(native.Query(sql).Rows,db.Query(sql));
        }
    }
}
