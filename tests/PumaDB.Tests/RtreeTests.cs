using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Storage;
using PumaDB.Tests.Native;
using PumaDB.Values;
namespace PumaDB.Tests;
public sealed class RtreeTests
{
    [TestCase("rtree")] [TestCase("rtree_i32")]
    public void NativeFormatsSurviveSplitDeleteSavepointsAndReopen(string module)
    {
        string path=Path.Combine(Path.GetTempPath(),"puma-rtree-"+Guid.NewGuid()+".db");
        try
        {
            using(var m=Database.Open(path))
            {
                m.Execute($"CREATE VIRTUAL TABLE spatial USING {module}(id,x0,x1,y0,y1,+label);BEGIN");
                using var insert=m.Prepare("INSERT INTO spatial VALUES(?1,?2,?3,?4,?5,?6)").Statement!;
                var random=new Random(113);for(int i=1;i<=400;i++){int x=random.Next(-1000,1000),y=random.Next(-1000,1000);insert.Bind(1,i);insert.Bind(2,x+.123);insert.Bind(3,x+5.456);insert.Bind(4,y+.123);insert.Bind(5,y+9.456);insert.BindText(6,"row"+i);Assert.That(insert.Step(),Is.EqualTo(ResultCode.Done),m.LastError?.Message);insert.Reset();}
                m.Execute("COMMIT");Assert.That(m.Query("SELECT rtreecheck('spatial')")[0][0].GetText(),Is.EqualTo("ok"));
                Assert.That(m.Query("SELECT rtreedepth(data) FROM spatial_node WHERE nodeno=1")[0][0].Integer,Is.GreaterThan(0));m.TryCheckpoint(CheckpointMode.Truncate);
            }
            using(var n=new NativeDatabase(path)){Assert.That(n.Query("SELECT rtreecheck('spatial')").Rows[0][0].Text,Is.EqualTo("ok"));n.Execute("BEGIN;DELETE FROM spatial WHERE id%3=0;INSERT INTO spatial VALUES(999,1,2,3,4,'native');COMMIT;PRAGMA wal_checkpoint(TRUNCATE)");}
            using(var m=Database.Open(path))using(var n=new NativeDatabase(path))
            {
                foreach(string query in new[]{"SELECT * FROM spatial ORDER BY id","SELECT id,label FROM spatial WHERE x0>=-100 AND x1<600 AND y1>0 ORDER BY id","SELECT * FROM spatial WHERE id=999"})BuiltinFunctionTests.AssertRows(n.Query(query).Rows,m.Query(query));
                m.Execute("BEGIN;SAVEPOINT s;DELETE FROM spatial WHERE id<350;ROLLBACK TO s;RELEASE s;COMMIT");
                BuiltinFunctionTests.AssertRows(n.Query("SELECT * FROM spatial ORDER BY id").Rows,m.Query("SELECT * FROM spatial ORDER BY id"));
                m.Execute("DELETE FROM spatial WHERE id<350;UPDATE spatial SET label='updated',x0=0,x1=10 WHERE id=999");
                Assert.That(m.Query("SELECT rtreecheck('spatial')")[0][0].GetText(),Is.EqualTo("ok"));
                Assert.That(n.Query("SELECT rtreecheck('spatial')").Rows[0][0].Text,Is.EqualTo("ok"));
                m.Execute("DELETE FROM spatial");Assert.That(m.Query("SELECT rtreecheck('spatial')")[0][0].GetText(),Is.EqualTo("ok"));
                m.Execute("ALTER TABLE spatial RENAME TO renamed;DROP TABLE renamed");Assert.That(m.Query("SELECT name FROM sqlite_schema WHERE name LIKE 'renamed%'").Count,Is.Zero);
            }
        }
        finally{foreach(string suffix in new[]{"","-wal","-shm"})File.Delete(path+suffix);}
    }
    [Test]
    public void GeometryAndScoredQueriesHaveOwnedArgumentsAndDeterministicCleanup()
    {
        using var db=Database.Open(":memory:");db.Execute("CREATE VIRTUAL TABLE r USING rtree(id,x0,x1);INSERT INTO r VALUES(1,0,1),(2,3,4),(3,6,7)");
        List<string> seen=[];using var geometry=db.RegisterRtreeGeometry("intersects",(c,a)=>{seen.Add(string.Join(',',a.ToArray())+" / "+c.Parameters[0].GetText());return a[0]<=c.Parameters[0].ToReal() && a[1]>=c.Parameters[0].ToReal();});
        Assert.That(db.Query("SELECT id FROM r WHERE id MATCH intersects(3.5)").Select(r=>r[0].Integer),Is.EqualTo(new long[]{2}),string.Join(';',seen));
        int freed=0;using var query=db.RegisterRtreeQuery("nearest",(c,a)=>{c.QueryData??=new object();c.DestroyQueryData=_=>freed++;c.Score=Math.Abs(a[0]-c.Parameters[0].ToReal());c.Within=RtreeWithin.Partly;});
        Assert.That(db.Query("SELECT id FROM r WHERE id MATCH nearest(7)").Select(r=>r[0].Integer),Is.EqualTo(new long[]{3,2,1}));Assert.That(freed,Is.EqualTo(1));
        using var s=db.Prepare("SELECT * FROM r").Statement!;Assert.That(s.Step(),Is.EqualTo(ResultCode.Row));Assert.That(db.TryExecute("INSERT INTO r VALUES(4,8,9)"),Is.EqualTo(ResultCode.LockedVtab));s.Reset();db.Execute("INSERT INTO r VALUES(4,8,9)");
        Assert.That(db.TryExecute("INSERT INTO r VALUES(5,9,8)"),Is.EqualTo(ResultCode.Constraint));
    }
}
