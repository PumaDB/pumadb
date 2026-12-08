using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Tests.Native;

namespace PumaDB.Tests;

public sealed class RtreeOptimizationTests
{
    [TestCase(2)][TestCase(5)]
    public void InternalUnderflowReinsertsSubtreesAtTheirOriginalHeight(int dimensions)
    {
        string path=Path.Combine(Path.GetTempPath(),"puma-rtree-height-"+Guid.NewGuid()+".db"),referencePath=path+"-reference";
        try
        {
            using var db=Database.Open(path,new(){Storage=new(){PageSize=512,CheckpointOnClose=false}});
            using var native=new NativeDatabase(referencePath);
            string columns=string.Join(',',Enumerable.Range(0,dimensions).Select(d=>$"lo{d},hi{d}"));
            string coords=string.Join(',',Enumerable.Range(0,dimensions).Select(d=>$"(x%31)*{d+1},(x%31)*{d+1}+1"));
            string setup=$"CREATE VIRTUAL TABLE r USING rtree(id,{columns},+label);WITH RECURSIVE s(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM s WHERE x<2000) INSERT INTO r SELECT x,{coords},'initial' FROM s";
            db.Execute(setup);native.Execute("PRAGMA page_size=512;PRAGMA journal_mode=WAL;"+setup);
            void Both(string sql)
            {
                db.Execute(sql);native.Execute(sql);
                Assert.That(db.Query("SELECT rtreecheck('r')")[0][0].GetText(),Is.EqualTo("ok"));
                Assert.That(native.Query("SELECT rtreecheck('r')").Rows[0][0].Text,Is.EqualTo("ok"));
                foreach(string condition in new[]{"1","lo0<12 AND hi0>=3","id=1999"})
                {string query="SELECT * FROM r WHERE "+condition+" ORDER BY id";BuiltinFunctionTests.AssertRows(native.Query(query).Rows,db.Query(query));}
            }
            Both("DELETE FROM r WHERE id%4!=0;UPDATE r SET lo0=lo0+100,hi0=hi0+100 WHERE id%12=0");
            Both("BEGIN;SAVEPOINT s;DELETE FROM r WHERE id<1900;UPDATE r SET lo0=lo0-200,hi0=hi0-200;ROLLBACK TO s;RELEASE s;COMMIT");
            Both("DELETE FROM r WHERE id<1980");
            Both($"WITH RECURSIVE s(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM s WHERE x<700) INSERT INTO r SELECT x,{coords},'regrown' FROM s");
            Both("UPDATE OR REPLACE r SET id=2000,label='replacement' WHERE id=100;DELETE FROM r WHERE id%3=0");
        }
        finally{foreach(string file in new[]{path,referencePath})foreach(string suffix in new[]{"","-wal","-shm"})File.Delete(file+suffix);}
    }

    [TestCase("rtree")][TestCase("rtree_i32")]
    public void CellMappingsSurviveSmallPageCollapseRegrowthAndRollback(string module)
    {
        string path=Path.Combine(Path.GetTempPath(),"puma-rtree-owners-"+Guid.NewGuid()+".db");
        try
        {
            using var db=Database.Open(path,new(){Storage=new(){PageSize=512,CheckpointOnClose=false}});
            db.Execute($"CREATE VIRTUAL TABLE r USING {module}(id,x0,x1,y0,y1,z0,z1,u0,u1,v0,v1,+label);WITH RECURSIVE s(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM s WHERE x<700) INSERT INTO r SELECT x,x,x+1,x%13,x%13+1,x,x+2,x%17,x%17+1,x,x+3,'original' FROM s");
            using var native=new NativeDatabase(path);
            void Same()
            {
                Assert.That(db.Query("SELECT rtreecheck('r')")[0][0].GetText(),Is.EqualTo("ok"));
                Assert.That(native.Query("SELECT rtreecheck('r')").Rows[0][0].Text,Is.EqualTo("ok"));
                foreach(string predicate in new[]{"1","x0<50 AND y1>=3","id=699"})
                {
                    string sql="SELECT * FROM r WHERE "+predicate+" ORDER BY id";
                    BuiltinFunctionTests.AssertRows(native.Query(sql).Rows,db.Query(sql));
                }
            }
            Same();
            db.Execute("BEGIN;SAVEPOINT s;DELETE FROM r WHERE id<695;UPDATE r SET x0=x0+1000,x1=x1+1000;ROLLBACK TO s;RELEASE s;COMMIT");Same();
            db.Execute("DELETE FROM r WHERE id<695;WITH RECURSIVE s(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM s WHERE x<400) INSERT INTO r SELECT x,-x,-x+1,x%7,x%7+1,x,x+2,x%11,x%11+1,x,x+3,'regrown' FROM s");Same();
            Assert.That(db.TryExecute("UPDATE r SET x0=CASE WHEN id=2 THEN x1+1 ELSE x0+100 END,x1=CASE WHEN id=2 THEN x1 ELSE x1+100 END WHERE id IN(1,2)"),Is.EqualTo(ResultCode.Constraint));Same();
            db.Execute("UPDATE OR REPLACE r SET id=699,label='moved' WHERE id=400;UPDATE r SET x0=x0-40,x1=x1-40 WHERE id%9=0");Same();
            native.Execute("DELETE FROM r WHERE id=1;UPDATE r SET x0=0,x1=1 WHERE id=699");Same();
        }
        finally{foreach(string suffix in new[]{"","-wal","-shm"})File.Delete(path+suffix);}
    }

    [TestCase("rtree",1)][TestCase("rtree",3)][TestCase("rtree_i32",5)]
    public void ClusteredAndSkewedSplitsKeepBoundsMappingsAndUpdateSemantics(string module,int dimensions)
    {
        string path=Path.Combine(Path.GetTempPath(),"puma-rtree-kernel-"+Guid.NewGuid()+".db");
        try
        {
            using(var db=Database.Open(path))
            {
                string columns=string.Join(',',Enumerable.Range(0,dimensions).Select(d=>$"lo{d},hi{d}"));
                db.Execute($"CREATE VIRTUAL TABLE r USING {module}(id,{columns},+label);BEGIN");
                for(int i=1;i<=1200;i++)
                {
                    string coordinates=string.Join(',',Enumerable.Range(0,dimensions).Select(d=>{int lo=i%3==0?i*(d+1):i%17*(d+1);return $"{lo},{lo+(i%11==0?400:3)}";}));
                    db.Execute($"INSERT INTO r VALUES({i},{coordinates},'row{i}')");
                }
                db.Execute("COMMIT");
                long nodes=db.Query("SELECT count(*) FROM r_node")[0][0].Integer;
                db.Execute("UPDATE r SET label='changed',lo0=lo0,hi0=hi0 WHERE id%7=0");
                Assert.That(db.Query("SELECT count(*) FROM r_node")[0][0].Integer,Is.EqualTo(nodes));
                Assert.That(db.Query("SELECT changes()")[0][0].Integer,Is.EqualTo(1200/7));
                db.Execute("BEGIN;SAVEPOINT s;UPDATE r SET lo0=lo0+10000,hi0=hi0+10000 WHERE id%9=0;DELETE FROM r WHERE id%13=0;ROLLBACK TO s;RELEASE s;COMMIT");
                Assert.That(db.TryExecute("UPDATE r SET lo0=hi0+1 WHERE id=1"),Is.EqualTo(ResultCode.Constraint));
                db.Execute("UPDATE r SET lo0=lo0+100,hi0=hi0+100 WHERE id%11=0;DELETE FROM r WHERE id%17=0");
                Assert.That(db.Query("SELECT rtreecheck('r')")[0][0].GetText(),Is.EqualTo("ok"));
            }
            using(var db=Database.Open(path,new(){Storage=new(){CheckpointOnClose=false}}))using(var native=new NativeDatabase(path))
            {
                Assert.That(native.Query("SELECT rtreecheck('r')").Rows[0][0].Text,Is.EqualTo("ok"));
                foreach(string predicate in new[]{"1","lo0<=10 AND hi0>=5","lo0>100 AND hi0<600","id=1199","lo0='10'","lo0<x'31'"})
                {string sql="SELECT * FROM r WHERE "+predicate+" ORDER BY id";BuiltinFunctionTests.AssertRows(native.Query(sql).Rows,db.Query(sql));}
                // Cached nodes must be invalidated by a different connection.
                native.Execute("UPDATE r SET lo0=0,hi0=1,label='native' WHERE id=1199");
                BuiltinFunctionTests.AssertRows(native.Query("SELECT * FROM r WHERE id=1199").Rows,db.Query("SELECT * FROM r WHERE id=1199"));
                db.Execute("BEGIN;ALTER TABLE r RENAME TO moved;ROLLBACK;UPDATE r SET label='renamed-back' WHERE id=1199");
                Assert.That(native.Query("SELECT rtreecheck('r')").Rows[0][0].Text,Is.EqualTo("ok"));
            }
        }
        finally{foreach(string suffix in new[]{"","-wal","-shm"})File.Delete(path+suffix);}
    }
}
