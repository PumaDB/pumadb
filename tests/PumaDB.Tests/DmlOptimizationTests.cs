using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Tests.Native;
using PumaDB.Values;

namespace PumaDB.Tests;

[TestFixture]
public sealed class DmlOptimizationTests
{
    [TestCase("INSERT INTO t(a,a,id,id) VALUES('first','last',3,4); INSERT INTO t DEFAULT VALUES; INSERT INTO t(b) VALUES(8);")]
    [TestCase("INSERT INTO t(id,rowid,_rowid_,oid,a) VALUES(3,4,5,6,'aliases'); INSERT INTO t(id,id,a) VALUES(9,NULL,'automatic');")]
    [TestCase("INSERT INTO t(b,a) VALUES(8,'ordered'),(9,'second'); INSERT INTO t(id,a) VALUES(NULL,'null');")]
    public void InsertColumnMappingAndIntegerPrimaryKeyDefaultsMatchNative(string inserts)
    {
        const string setup="CREATE TABLE t(id INTEGER PRIMARY KEY DEFAULT 99,a TEXT DEFAULT 'default',b INT DEFAULT 7);";
        Compare(setup+inserts,"SELECT id,a,b FROM t ORDER BY id");
    }

    [Test]
    public void PhysicalRowidColumnShadowsOnlyItsOwnPseudoName()
    {
        Compare("CREATE TABLE t(rowid TEXT,a INT DEFAULT 5); INSERT INTO t(rowid,rowid,_rowid_) VALUES('first','last',7); INSERT INTO t(rowid) VALUES('next');",
            "SELECT _rowid_,rowid,a FROM t ORDER BY _rowid_");
    }

    [Test]
    public void ReorderedAndImplicitInsertMapsKeepDefaultsGeneratedColumnsAndChecks()
    {
        Compare("CREATE TABLE t(id INTEGER PRIMARY KEY,a INT DEFAULT 3,b TEXT DEFAULT 'default',g INT GENERATED ALWAYS AS(a*2) STORED,CHECK(g>0)) STRICT; INSERT INTO t(b,a) VALUES('first',4),('second',5); INSERT INTO t DEFAULT VALUES; INSERT INTO t VALUES(10,7,'implicit');",
            "SELECT id,a,b,g FROM t ORDER BY id");
    }

    [Test]
    public void GeneratedColumnsObserveTheAssignedIntegerPrimaryKeyAndDependencyOrder()
    {
        Compare("CREATE TABLE t(id INTEGER PRIMARY KEY DEFAULT 99,a INT DEFAULT 3,g INT GENERATED ALWAYS AS(id+a) STORED,h INT GENERATED ALWAYS AS(g*2) VIRTUAL,CHECK(h>0)); INSERT INTO t DEFAULT VALUES; INSERT INTO t(a) VALUES(4),(5); INSERT INTO t(id,a) VALUES(10,7);",
            "SELECT id,a,g,h FROM t ORDER BY id");
    }

    [TestCase("CREATE TABLE t(id INTEGER PRIMARY KEY,a INT DEFAULT 3,g INT GENERATED ALWAYS AS(id+a) STORED,CHECK(g>0)); INSERT INTO t(id,a) VALUES(0,7),(2,8);", "SELECT id,a,g FROM t ORDER BY id")]
    [TestCase("CREATE TABLE t(k TEXT PRIMARY KEY,a INT DEFAULT 3,g INT GENERATED ALWAYS AS(a*2) STORED,CHECK(g>0)) WITHOUT ROWID; INSERT INTO t(k,a) VALUES('a',7),('b',8); INSERT INTO t(k) VALUES('c');", "SELECT k,a,g FROM t ORDER BY k")]
    public void GeneratedAndConstraintEvaluatorsExistWithoutMissingDefaultsAndWithZeroRowid(string setup,string query)
        => Compare(setup,query);

    [TestCase("id=2")]
    [TestCase("id=99")]
    [TestCase("id=1.5")]
    [TestCase("id='2'")]
    [TestCase("id='invalid'")]
    [TestCase("id=NULL")]
    [TestCase("id=x'32'")]
    [TestCase("2=id")]
    [TestCase("id=1+1")]
    [TestCase("selected.id=2")]
    [TestCase("id>=2 AND id<3")]
    [TestCase("2<=selected.id AND 3>selected.id AND v<>'one'")]
    [TestCase("id>1.5 AND id<=2.5")]
    [TestCase("id>='2' AND id<'3'")]
    [TestCase("id>='invalid' AND id<=3")]
    [TestCase("id>=NULL AND id<3")]
    [TestCase("id>=x'32' AND id<3")]
    [TestCase("id>=3 AND id<=2")]
    [TestCase("id>=1 AND id>=2 AND id<=3 AND id<3")]
    [TestCase("id>=2 AND (v='two' OR v='one')")]
    [TestCase("id>=3 OR id<=1")]
    public void UpdateAndDeleteCandidateSelectionRetainsFullWhereSemantics(string predicate)
    {
        using var db=Database.Open(":memory:"); using var native=new NativeDatabase();
        const string setup="CREATE TABLE t(id INTEGER PRIMARY KEY,v TEXT UNIQUE); INSERT INTO t VALUES(1,'one'),(2,'two'),(3,'three');";
        db.Execute(setup); native.Execute(setup);
        foreach(string action in new[]{"UPDATE t AS selected SET v=v||'!' WHERE "+predicate,"DELETE FROM t AS selected WHERE "+predicate})
        {
            var expected=native.Query(action); Assert.That(expected.ResultCode,Is.Zero,expected.Error);
            SqlEngineTests.AssertRows(expected.Rows,db.Query(action));
            Assert.That(db.Changes,Is.EqualTo(expected.Changes));
            SqlEngineTests.AssertRows(native.Query("SELECT id,v FROM t ORDER BY id").Rows,db.Query("SELECT id,v FROM t ORDER BY id"));
        }
    }

    [Test]
    public void BoundCandidateSeekCanRestartWithChangedKeysAndNoMatch()
    {
        using var db=Database.Open(":memory:"); using var native=new NativeDatabase();
        const string setup="CREATE TABLE t(id INTEGER PRIMARY KEY,v INT); INSERT INTO t VALUES(1,10),(2,20),(3,30);";
        db.Execute(setup); native.Execute(setup);
        foreach(long key in new long[]{2,99,1,3,2})
        {
            const string action="UPDATE t SET v=v+1 WHERE id=?1 RETURNING id,v";
            var expected=native.Query(action,NativeValue.From(key));
            Assert.That(expected.ResultCode,Is.Zero,expected.Error);
            SqlEngineTests.AssertRows(expected.Rows,db.Query(action,SqlValue.FromInteger(key)));
            Assert.That(db.Changes,Is.EqualTo(expected.Changes));
        }
    }

    [Test]
    public void BoundRowidRangesRetainSignedEndpointsResidualsAndRebinding()
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        const string setup="CREATE TABLE t(id INTEGER PRIMARY KEY,v INT);INSERT INTO t VALUES(-9223372036854775808,0),(-3,0),(-2,0),(-1,0),(0,0),(1,0),(2,0),(3,0),(9223372036854775807,0);";
        db.Execute(setup);native.Execute(setup);
        const string action="UPDATE t SET v=v+1 WHERE id>=?1 AND id<=?2 AND id<>0 RETURNING id,v";
        using var statement=db.Prepare(action).Statement!;
        foreach(var (lo,hi) in new(double,double)[]{(-2.5,2.5),(4,2),(double.MinValue,-3),(-1,1),(3,double.MaxValue)})
        {
            statement.Bind(1,lo);statement.Bind(2,hi);List<SqlValue[]> rows=[];ResultCode result;
            while((result=statement.Step())==ResultCode.Row)rows.Add([statement.CopyValue(0),statement.CopyValue(1)]);
            Assert.That(result,Is.EqualTo(ResultCode.Done));
            var expected=native.Query(action,NativeValue.From(lo),NativeValue.From(hi));Assert.That(expected.ResultCode,Is.Zero,expected.Error);
            SqlEngineTests.AssertRows(expected.Rows,rows);statement.Reset();
        }
        SqlEngineTests.AssertRows(native.Query("SELECT id,v FROM t ORDER BY id").Rows,db.Query("SELECT id,v FROM t ORDER BY id"));
    }

    [Test]
    public void SameAndChangedRowidUpdatesMaintainIndexesAndTriggerRows()
    {
        const string setup="CREATE TABLE t(id INTEGER PRIMARY KEY,v TEXT UNIQUE,n INT); CREATE INDEX ix ON t(lower(v)) WHERE n>0; CREATE TABLE audit(phase TEXT,id INT,v TEXT); CREATE TRIGGER before_update BEFORE UPDATE ON t BEGIN INSERT INTO audit VALUES('before',old.id,old.v); END; CREATE TRIGGER after_update AFTER UPDATE ON t BEGIN INSERT INTO audit VALUES('after',new.id,new.v); END; INSERT INTO t VALUES(1,'one',1),(2,'two',0); UPDATE t SET v='ONE',n=0 WHERE id=1; UPDATE t SET id=4,v='FOUR',n=1 WHERE id=2;";
        Compare(setup,"SELECT id,v,n FROM t ORDER BY id","SELECT phase,id,v FROM audit ORDER BY rowid");
    }

    [TestCase("UPDATE t SET v=v+1 WHERE id<=2")]
    [TestCase("DELETE FROM t WHERE id<=2")]
    public void QueuedMutationsReloadRowsAfterEarlierTriggerChanges(string action)
    {
        const string setup="CREATE TABLE t(id INTEGER PRIMARY KEY,v INT); INSERT INTO t VALUES(1,10),(2,20); CREATE TABLE audit(id INT); CREATE TRIGGER bu BEFORE UPDATE ON t WHEN old.id=1 BEGIN DELETE FROM t WHERE id=2; INSERT INTO t VALUES(5,50); END; CREATE TRIGGER bd BEFORE DELETE ON t WHEN old.id=1 BEGIN DELETE FROM t WHERE id=2; INSERT INTO t VALUES(6,60); END; CREATE TRIGGER au AFTER UPDATE ON t BEGIN INSERT INTO audit VALUES(new.id); END; CREATE TRIGGER ad AFTER DELETE ON t BEGIN INSERT INTO audit VALUES(old.id); END;";
        Compare(setup+action+";","SELECT id,v FROM t ORDER BY id","SELECT id FROM audit ORDER BY rowid");
    }

    [Test]
    public void UpdateFromAndWithoutRowidKeepTheirGeneralMutationPaths()
    {
        Compare("CREATE TABLE t(k TEXT PRIMARY KEY,v INT) WITHOUT ROWID; CREATE TABLE u(k TEXT,v INT); INSERT INTO t VALUES('a',1),('b',2); INSERT INTO u VALUES('a',10),('b',20); UPDATE t SET v=u.v FROM u WHERE t.k=u.k; UPDATE t SET k='c' WHERE k='b'; DELETE FROM t WHERE k='a';",
            "SELECT k,v FROM t ORDER BY k");
    }

    [TestCase("UPDATE target SET v=v+1 WHERE new.id=1")]
    [TestCase("DELETE FROM target WHERE new.id=1")]
    [TestCase("INSERT INTO audit SELECT id FROM target WHERE new.id=1")]
    public void TriggerRowQualifiersDoNotNarrowTargetCandidates(string body)
    {
        Compare("CREATE TABLE source(id INTEGER PRIMARY KEY); CREATE TABLE target(id INTEGER PRIMARY KEY,v INT); CREATE TABLE audit(id INT); INSERT INTO target VALUES(1,10),(2,20),(3,30); CREATE TRIGGER tr AFTER INSERT ON source BEGIN "+body+"; END; INSERT INTO source VALUES(1);",
            "SELECT id,v FROM target ORDER BY id","SELECT id FROM audit ORDER BY id");
    }

    [TestCase("INSERT","old","INSERT INTO source VALUES(2)")]
    [TestCase("DELETE","new","DELETE FROM source WHERE id=1")]
    public void MissingTriggerPseudoRowsCannotBeHiddenByAnEmptyCandidateSeek(string triggerEvent,string unavailable,string action)
    {
        using var db=Database.Open(":memory:");
        db.Execute($"CREATE TABLE source(id INTEGER PRIMARY KEY); INSERT INTO source VALUES(1); CREATE TABLE {unavailable}(id INTEGER PRIMARY KEY,v INT); INSERT INTO {unavailable} VALUES(2,10); CREATE TRIGGER tr AFTER {triggerEvent} ON source BEGIN UPDATE {unavailable} SET v=v+1 WHERE {unavailable}.id=99; END;");
        using var statement=db.Prepare(action).Statement!;
        Assert.That(statement.Step(),Is.EqualTo(ResultCode.Error));
        Assert.That(db.LastError?.Message,Does.Contain("no such column: "+unavailable+".id"));
        Assert.That(db.Query($"SELECT v FROM {unavailable}")[0][0].Integer,Is.EqualTo(10));
    }

    [Test]
    public void ReusedTriggerTokensStillAuthorizeAndFollowSchemaRollback()
    {
        bool deny=false; int triggerAuthorizations=0;
        using var db=Database.Open(":memory:",new(){Authorizer=request=>
        {
            if(request.Action=="FUNCTION" && request.Column=="abs")
            { triggerAuthorizations++; if(deny) return AuthorizationResult.Deny; }
            return AuthorizationResult.Allow;
        }});
        db.Execute("CREATE TABLE t(id INTEGER PRIMARY KEY); CREATE TABLE audit(v INT); CREATE TRIGGER tr AFTER INSERT ON t BEGIN INSERT INTO audit VALUES(abs(new.id)); END;");
        db.Execute("INSERT INTO t VALUES(1)"); int allowed=triggerAuthorizations;
        deny=true;
        using(var insert=db.Prepare("INSERT INTO t VALUES(2)").Statement!)
            Assert.That(insert.Step(),Is.EqualTo(ResultCode.Error));
        Assert.That(triggerAuthorizations,Is.GreaterThan(allowed));
        Assert.That(db.Query("SELECT count(*) FROM t")[0][0].Integer,Is.EqualTo(1));
        deny=false;
        db.Execute("BEGIN; DROP TRIGGER tr; CREATE TRIGGER tr AFTER INSERT ON t BEGIN INSERT INTO audit VALUES(new.id+100); END; INSERT INTO t VALUES(2); ROLLBACK; INSERT INTO t VALUES(3); DROP TRIGGER tr; CREATE TRIGGER tr AFTER INSERT ON t BEGIN INSERT INTO audit VALUES(new.id+200); END; INSERT INTO t VALUES(4);");
        Assert.That(db.Query("SELECT v FROM audit ORDER BY rowid").Select(row=>row[0].Integer),Is.EqualTo(new long[]{1,3,204}));
    }

    private static void Compare(string setup,params string[] queries)
    {
        using var db=Database.Open(":memory:"); using var native=new NativeDatabase();
        native.Execute(setup); db.Execute(setup);
        foreach(string query in queries)
        {
            var expected=native.Query(query); Assert.That(expected.ResultCode,Is.Zero,expected.Error);
            SqlEngineTests.AssertRows(expected.Rows,db.Query(query));
        }
    }
}
