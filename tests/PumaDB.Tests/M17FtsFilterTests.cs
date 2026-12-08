using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Tests.Native;

namespace PumaDB.Tests;

public sealed class M17FtsFilterTests
{
    [TestCase("full",false)] [TestCase("full",true)]
    [TestCase("column",false)] [TestCase("column",true)]
    [TestCase("none",false)] [TestCase("none",true)]
    public void ReboundQueriesRetainPositionAndRowidFiltersAcrossColdAndWarmStreams(string detail,bool descending)
    {
        string path=Path.Combine(Path.GetTempPath(),"puma-m17-fts-filter-"+Guid.NewGuid()+".db");
        try
        {
            using var native=new NativeDatabase(path);
            native.Execute("PRAGMA journal_mode=WAL;CREATE VIRTUAL TABLE f USING fts5(a,b,prefix=2,detail="+detail+");"+
                "INSERT INTO f(f,rank) VALUES('pgsz',128);"+
                "WITH RECURSIVE r(x) AS(VALUES(-350) UNION ALL SELECT x+1 FROM r WHERE x<350) " +
                "INSERT INTO f(rowid,a,b) SELECT x*3,CASE WHEN x%2=0 THEN 'alpha beta' ELSE 'beta alpha' END,"+
                "CASE WHEN x%3=0 THEN 'alpha' ELSE 'beta' END FROM r;DELETE FROM f WHERE rowid%17=0");
            foreach(bool bounded in new[]{false,true})
            {
                using var db=Database.Open(path);
                string sql="SELECT rowid FROM f WHERE f MATCH ?1"+(bounded?" AND rowid>=?2 AND rowid<=?3":"")+
                    " ORDER BY rowid "+(descending?"DESC":"ASC");
                using var statement=db.Prepare(sql).Statement!;
                string[] terms=detail=="full"?["alpha","b:alpha","a:^alpha","alpha OR beta","al*","missing","alpha"]:
                    detail=="column"?["alpha","b:alpha","alpha OR beta","al*","missing","alpha"]:
                    ["alpha","alpha OR beta","al*","missing","alpha"];
                foreach(string term in terms)
                {
                    // A different native pager revision forces a cold stream;
                    // the repeated completion below also exercises its cache.
                    native.Execute("INSERT OR REPLACE INTO f(rowid,a,b) VALUES(1001,'alpha','beta')");
                    var args=bounded?new[]{NativeValue.From(term),NativeValue.From(-99L),NativeValue.From(99L)}:[NativeValue.From(term)];
                    var expected=native.Query(sql,args);Assert.That(expected.ResultCode,Is.Zero,expected.Error);
                    statement.BindText(1,term);if(bounded){statement.Bind(2,-99L);statement.Bind(3,99L);}
                    var first=statement.Step();
                    Assert.That(first,Is.EqualTo(expected.Rows.Length==0?ResultCode.Done:ResultCode.Row));
                    if(first==ResultCode.Row)Assert.That(statement.GetInt64(0),Is.EqualTo(expected.Rows[0][0].Integer));
                    statement.Reset();
                    for(int repeat=0;repeat<2;repeat++)
                    {
                        List<long> ids=[];ResultCode code;
                        while((code=statement.Step())==ResultCode.Row)ids.Add(statement.GetInt64(0));
                        Assert.That(code,Is.EqualTo(ResultCode.Done),db.LastError?.Message);
                        Assert.That(ids,Is.EqualTo(expected.Rows.Select(row=>row[0].Integer)));
                        statement.Reset();
                    }
                }
            }
        }
        finally{foreach(string suffix in new[]{"","-wal","-shm"})File.Delete(path+suffix);}
    }
}
