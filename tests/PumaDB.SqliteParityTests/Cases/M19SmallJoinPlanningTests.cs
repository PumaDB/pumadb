extern alias Native;

using PumaDB.Api;
using PumaDB.Core;
using PumaDB.SqliteParity;
using PumaDB.Storage;
using static PumaDB.SqliteParityTests.M19PlanAssertions;
using static PumaDB.SqliteParityTests.M19CteMaterializationPlanTests;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19SmallJoinPlanningTests
{
    [TestCase(false, Durability.Normal)]
    [TestCase(true, Durability.Normal)]
    [TestCase(false, Durability.Full)]
    [TestCase(true, Durability.Full)]
    public void FilteredSingletonPreservesFractionalFanoutBeforePrimaryKeyProbe(bool reverse, Durability mode)
    {
        M19UnusedJoinTests.WithDatabases(mode, (db, native) =>
        {
            Both("CREATE TABLE t301(a INTEGER PRIMARY KEY,b,c);CREATE INDEX t301c ON t301(c);" +
                "INSERT INTO t301 VALUES(1,2,3),(2,2,3);CREATE TABLE t302(x,y);INSERT INTO t302 VALUES(4,5);ANALYZE");
            string sql="SELECT * FROM "+(reverse?"t301,t302":"t302,t301")+" WHERE t302.x=5 AND t301.a=t302.y";
            string[] original=["SCAN t302","SEARCH t301 USING INTEGER PRIMARY KEY (rowid=?)"];
            Assert.That(Query(native,"EXPLAIN QUERY PLAN "+sql).Select(r=>(string)r[3].ToValue()!),Is.EqualTo(original));
            using var statement=db.Prepare(sql).Statement!;
            Assert.That(statement.GetQueryPlan().Select(p=>p.Detail),Is.EqualTo(original),"Original where3-3.0a/3.1 access-order golden");
            for(int repeat=0;repeat<3;repeat++)
            {
                statement.GetStatus(StatementStatus.FullScanSteps,reset:true);
                Compare.Rows(Query(native,sql),Read(statement),"ordered");
                Assert.That(statement.GetStatus(StatementStatus.FullScanSteps),Is.LessThanOrEqualTo(1),"Scan the filtered singleton once");
                Assert.That(statement.GetStatus(StatementStatus.AutomaticIndexRows),Is.Zero);
                Assert.That(statement.Reset(),Is.EqualTo(ResultCode.Ok));
                if(repeat==0)Both("SAVEPOINT changed;UPDATE t302 SET x=5,y=1");
                if(repeat==1)Both("ROLLBACK TO changed;RELEASE changed");
            }
            void Both(string text){Execute(native,text);db.Execute(text);}
        });
    }
}
