using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Tests.Native;
using PumaDB.Values;

namespace PumaDB.Tests;

public sealed class M17VirtualCursorTests
{
    [TestCase("rtree")][TestCase("rtree_i32")]
    public void DependentSpatialFiltersAndInFallbackKeepOwnedRows(string module)
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        string setup=$"CREATE VIRTUAL TABLE r USING {module}(id,lo,hi,+label);"+
            "WITH RECURSIVE s(x) AS(VALUES(-100) UNION ALL SELECT x+1 FROM s WHERE x<100) INSERT INTO r SELECT x,x,x+2,'row'||x FROM s;"+
            "CREATE TABLE probes(n INTEGER PRIMARY KEY,k);INSERT INTO probes VALUES(1,-90),(2,999),(3,5),(4,-90),(5,NULL)";
        db.Execute(setup);native.Execute(setup);
        foreach(string sql in new[]{
            "SELECT p.n,r.id,r.label FROM probes p CROSS JOIN r WHERE r.lo<=p.k AND r.hi>=p.k ORDER BY p.n,r.id",
            "SELECT p.n,r.id,r.label FROM probes p CROSS JOIN r WHERE r.id=p.k ORDER BY p.n,r.id",
            "SELECT p.n,(SELECT sum(id) FROM r WHERE lo<=p.k AND hi>=p.k) FROM probes p ORDER BY p.n",
            "SELECT p.n,r.id,r.label FROM probes p CROSS JOIN r WHERE r.id IN(p.k,p.k+1,p.k) ORDER BY p.n,r.id"})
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
    public void DependentSpatialCallbacksReleaseEveryFilterAfterCompletionResetAndFailure()
    {
        using var db=Database.Open(":memory:");int created=0,destroyed=0;bool fail=false;
        using var registration=db.RegisterRtreeQuery("observe",(context,coordinates)=>
        {
            if(context.QueryData is null)
            {
                created++;context.QueryData=context.Parameters[0].ToInteger();
                context.DestroyQueryData=value=>{Assert.That(value,Is.EqualTo(context.Parameters[0].ToInteger()));destroyed++;};
            }
            if(fail)throw new InvalidOperationException("spatial filter failure");
            context.Score=Math.Abs(coordinates[0]-context.Parameters[0].ToReal());context.Within=RtreeWithin.Partly;
        });
        db.Execute("CREATE VIRTUAL TABLE r USING rtree(id,lo,hi);INSERT INTO r VALUES(1,0,1),(2,3,4),(3,6,7);CREATE TABLE probes(k);INSERT INTO probes VALUES(0),(6),(3)");
        using var statement=db.Prepare("SELECT p.k,r.id FROM probes p CROSS JOIN r WHERE r.id MATCH observe(p.k)").Statement!;
        int rows=0;while(statement.Step()==ResultCode.Row)rows++;
        Assert.That(rows,Is.EqualTo(9));Assert.That(created,Is.EqualTo(3));Assert.That(destroyed,Is.EqualTo(created));
        statement.Reset();Assert.That(statement.Step(),Is.EqualTo(ResultCode.Row));
        Assert.That(db.TryExecute("INSERT INTO r VALUES(4,8,9)"),Is.EqualTo(ResultCode.LockedVtab));
        statement.Reset();Assert.That(destroyed,Is.EqualTo(created));db.Execute("INSERT INTO r VALUES(4,8,9)");
        fail=true;Assert.That(statement.Step(),Is.EqualTo(ResultCode.Error));statement.Reset();Assert.That(destroyed,Is.EqualTo(created));
        fail=false;Assert.That(statement.Step(),Is.EqualTo(ResultCode.Row));statement.Reset();Assert.That(destroyed,Is.EqualTo(created));
        db.Execute("DELETE FROM r WHERE id=4");
    }

    [Test]
    public void SpatialEarlyResetReleasesReadersAndRollbackInvalidatesActiveCursor()
    {
        using var db=Database.Open(":memory:");
        db.Execute("CREATE VIRTUAL TABLE r USING rtree(id,lo,hi);INSERT INTO r VALUES(1,0,1),(2,3,4);CREATE TABLE probes(k);INSERT INTO probes VALUES(1),(4)");
        using var statement=db.Prepare("SELECT r.id FROM probes p CROSS JOIN r WHERE lo<=p.k AND hi>=p.k").Statement!;
        db.Execute("BEGIN;SAVEPOINT s;UPDATE r SET lo=lo+1,hi=hi+1");
        Assert.That(statement.Step(),Is.EqualTo(ResultCode.Row));
        db.Execute("ROLLBACK TO s");
        Assert.That(statement.Step(),Is.EqualTo(ResultCode.Abort));statement.Reset();db.Execute("RELEASE s;COMMIT");
        Assert.That(statement.Step(),Is.EqualTo(ResultCode.Row));statement.Reset();
        db.Execute("UPDATE r SET lo=lo+10,hi=hi+10");Assert.That(statement.Step(),Is.EqualTo(ResultCode.Done));
    }
}
