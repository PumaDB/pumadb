using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Tests.Native;
using PumaDB.Values;

namespace PumaDB.Tests;

public sealed class M16FrontEndTests
{
    [Test]
    public void SinglePhysicalUpdateRetainsTriggerTargetsReturningAndLateFailure()
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        const string setup="CREATE TABLE t(id INTEGER PRIMARY KEY,v INT);CREATE TABLE audit(id PRIMARY KEY,v);"+
            "CREATE TRIGGER tu AFTER UPDATE ON t BEGIN INSERT INTO audit VALUES(old.id,new.v);INSERT OR IGNORE INTO t VALUES(9,100);END;";
        db.Execute(setup);native.Execute(setup);
        foreach(string sql in new[]{"UPDATE t SET v=v+1 RETURNING *","INSERT INTO t VALUES(1,10)",
            "SAVEPOINT s","UPDATE t SET id=id+1,v=v+1 RETURNING *","SELECT * FROM t ORDER BY id",
            "SELECT * FROM audit ORDER BY id","ROLLBACK TO s","RELEASE s", "DROP TRIGGER tu",
            "CREATE TRIGGER tf AFTER UPDATE ON t BEGIN INSERT INTO audit VALUES(old.id,new.v);SELECT RAISE(ABORT,'late');END"})
            SqlEngineTests.AssertRows(native.Query(sql).Rows,db.Query(sql));
        var failed=native.Query("UPDATE t SET v=v+1");
        Assert.That((int)db.TryExecute("UPDATE t SET v=v+1"),Is.EqualTo(failed.ExtendedCode));
        foreach(string sql in new[]{"SELECT * FROM t","SELECT * FROM audit","DROP TRIGGER tf",
            "INSERT INTO t VALUES(2,20)","UPDATE t SET v=v+1 RETURNING *","SELECT * FROM t ORDER BY id"})
            SqlEngineTests.AssertRows(native.Query(sql).Rows,db.Query(sql));
    }

    [TestCase(false),TestCase(true)]
    public void CompositeAndViewQueuesRetainAssignmentsWhenTriggersRemoveLaterTargets(bool view)
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        const string setup="CREATE TABLE w(a TEXT,b INT,v INT,PRIMARY KEY(a,b)) WITHOUT ROWID;INSERT INTO w VALUES('a',1,10),('a',2,20),('b',1,30);"+
            "CREATE TABLE src(a TEXT,b INT,n INT);INSERT INTO src VALUES('a',1,40),('a',2,50),('b',1,60);"+
            "CREATE TRIGGER wu AFTER UPDATE ON w WHEN new.a='a' AND new.b=11 BEGIN DELETE FROM w WHERE a='b';END;"+
            "CREATE VIEW vw AS SELECT a,b,v FROM w;CREATE TRIGGER vu INSTEAD OF UPDATE ON vw BEGIN UPDATE w SET a=new.a,b=new.b,v=new.v WHERE a=old.a AND b=old.b;END;"+
            "CREATE TRIGGER vd INSTEAD OF DELETE ON vw BEGIN DELETE FROM w WHERE a=old.a AND b=old.b;END;";
        db.Execute(setup);native.Execute(setup);string target=view?"vw":"w";
        foreach(string sql in new[]{
            $"UPDATE {target} SET b={target}.b+10,v=src.n FROM src WHERE {target}.a=src.a AND {target}.b=src.b RETURNING a,b,v",
            "SELECT * FROM w ORDER BY a,b",
            $"DELETE FROM {target} WHERE v>0 RETURNING a,b,v",
            $"UPDATE {target} SET v=0 WHERE v<0"})
            SqlEngineTests.AssertRows(native.Query(sql).Rows,db.Query(sql));
    }

    [Test]
    public void ScalarAggregateDeleteTargetUsesFreshImageAcrossResetAndTriggerCalls()
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        const string setup="CREATE TABLE t(id INTEGER PRIMARY KEY,v TEXT);CREATE INDEX ti ON t(v);INSERT INTO t VALUES(-9,'a'),(0,'b'),(2,'c'),(5,'d');CREATE TABLE src(x);CREATE TABLE feed(x);INSERT INTO feed VALUES(1),(2);CREATE TRIGGER si AFTER INSERT ON src BEGIN DELETE FROM t WHERE id=(SELECT min(id) FROM t);END;";
        db.Execute(setup);native.Execute(setup);
        foreach(string sql in new[]{"INSERT INTO src SELECT x FROM feed","SAVEPOINT s","DELETE FROM t WHERE id=(SELECT max(id) FROM t) RETURNING *","ROLLBACK TO s","RELEASE s"})
            SqlEngineTests.AssertRows(native.Query(sql).Rows,db.Query(sql));
        using var statement=db.Prepare("DELETE FROM t WHERE id=(SELECT min(id) FROM t) RETURNING *").Statement!;
        for(int i=0;i<4;i++)
        {
            var expected=native.Query("DELETE FROM t WHERE id=(SELECT min(id) FROM t) RETURNING *");
            List<SqlValue[]> actual=[];ResultCode code;while((code=statement.Step())==ResultCode.Row)actual.Add([statement.CopyValue(0),statement.CopyValue(1)]);
            Assert.That(code,Is.EqualTo(ResultCode.Done));statement.Reset();SqlEngineTests.AssertRows(expected.Rows,actual);
        }
        const string correlated="INSERT INTO t VALUES(1,'a'),(3,'b'),(7,'c');DELETE FROM t AS d WHERE id=(SELECT min(id) FROM t WHERE id>=d.id)";
        db.Execute(correlated);native.Execute(correlated);SqlEngineTests.AssertRows(native.Query("SELECT * FROM t").Rows,db.Query("SELECT * FROM t"));
    }

    [TestCase("json_each"),TestCase("json_tree")]
    public void TableAndScalarJsonCachePreservesCompleteValidationAndInputOwnership(string module)
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        string sql=$"SELECT e.key,e.value,json_extract(?1,'$.a') FROM {module}(?1) e WHERE e.key='a'";
        foreach(string document in new[]{"{a:1,a:2,escaped:'yes',}","{\"\\u0061\":3,\"a\":4}","{\"a\":5,\"tail\":[1,2]}","{\"a\":6} garbage","{\"a\":7,\"tail\":[1,}"})
        {
            var expected=native.Query(sql,NativeValue.From(document));byte[] input=System.Text.Encoding.UTF8.GetBytes(document);
            using var statement=db.Prepare(sql).Statement!;statement.BindValue(1,SqlValue.BorrowText(input));Array.Clear(input);
            List<SqlValue[]> rows=[];ResultCode code;while((code=statement.Step())==ResultCode.Row)rows.Add(Enumerable.Range(0,statement.ColumnCount).Select(statement.CopyValue).ToArray());
            Assert.That(code,Is.EqualTo(expected.ExtendedCode==0?ResultCode.Done:(ResultCode)expected.ExtendedCode));
            if(expected.ExtendedCode==0)SqlEngineTests.AssertRows(expected.Rows,rows);
        }
    }
    [Test]
    public void IdentityReplayKeepsHalloweenProtectionFromAssignmentsAndTriggers()
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        const string setup="CREATE TABLE t(id INTEGER PRIMARY KEY,k INT,p BLOB);CREATE INDEX ti ON t(k);INSERT INTO t VALUES(1,1,zeroblob(8192)),(2,2,zeroblob(8192)),(3,3,zeroblob(8192));"+
            "CREATE TABLE src(id INTEGER PRIMARY KEY,v INT);INSERT INTO src VALUES(1,4),(2,5),(3,6);CREATE TABLE audit(id INT,k INT);CREATE TRIGGER tu AFTER UPDATE ON t BEGIN INSERT INTO audit VALUES(old.id,new.k);END;";
        db.Execute(setup);native.Execute(setup);
        foreach(string sql in new[]{"UPDATE t SET k=k+1 WHERE k<4 RETURNING id,k", "UPDATE t SET id=t.id+10,k=src.v FROM src WHERE t.id=src.id RETURNING id,k", "DELETE FROM t WHERE id=12 RETURNING id,k", "DELETE FROM t WHERE k>=4 RETURNING id,k"})
            SqlEngineTests.AssertRows(native.Query(sql).Rows,db.Query(sql));
        SqlEngineTests.AssertRows(native.Query("SELECT * FROM audit ORDER BY rowid").Rows,db.Query("SELECT * FROM audit ORDER BY rowid"));
    }
}
