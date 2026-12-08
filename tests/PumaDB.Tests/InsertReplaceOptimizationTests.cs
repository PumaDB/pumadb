using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Tests.Native;
using PumaDB.Values;

namespace PumaDB.Tests;

public sealed class InsertReplaceOptimizationTests
{
    [TestCase(512)][TestCase(4096)]
    public void PreparedReplacementPreservesPayloadOwnershipHooksAndRollback(int pageSize)
    {
        using var db=Database.Open(":memory:",new(){Storage=new(){PageSize=pageSize}});
        using var native=new NativeDatabase();
        const string setup="CREATE TABLE t(id INTEGER PRIMARY KEY,b BLOB,n INT DEFAULT 7)";
        db.Execute(setup);native.Execute(setup);List<UpdateEvent> events=[];db.SetUpdateHook(events.Add);
        const string sql="INSERT OR REPLACE INTO t(id,b) VALUES(?1,?2)";
        using var statement=db.Prepare(sql).Statement!;
        foreach(var (id,length) in new (long,int)[]{(1,80),(1,80),(1,6000),(1,6000),(1,21),(long.MinValue,80),(long.MaxValue,200),(1,0)})
        {
            byte[] blob=Enumerable.Range(0,length).Select(i=>(byte)(i+events.Count)).ToArray();
            statement.Bind(1,id);statement.BindBlob(2,blob);
            Assert.That(statement.Step(),Is.EqualTo(ResultCode.Done),db.LastError?.Message);statement.Reset();
            var result=native.Query(sql,NativeValue.From(id),NativeValue.From(blob));Assert.That(result.ResultCode,Is.Zero,result.Error);
            Assert.That(db.Changes,Is.EqualTo(1));Assert.That(db.LastInsertRowId,Is.EqualTo(id));
            Assert.That(events[^1],Is.EqualTo(new UpdateEvent(UpdateOperation.Insert,"main","t",id)));
            BuiltinFunctionTests.AssertRows(native.Query("SELECT * FROM t ORDER BY id").Rows,db.Query("SELECT * FROM t ORDER BY id"));
        }
        Assert.That(events.Count,Is.EqualTo(8));
        byte[] original=Enumerable.Repeat((byte)0x5a,6000).ToArray();db.Query(sql,SqlValue.FromInteger(1),SqlValue.FromBlob(original));
        var owned=db.Query("SELECT b FROM t WHERE id=1")[0][0];
        db.Execute("BEGIN;SAVEPOINT s;INSERT OR REPLACE INTO t VALUES(1,zeroblob(6000),99);ROLLBACK TO s;RELEASE s;COMMIT");
        Assert.That(db.Query("SELECT b FROM t WHERE id=1")[0][0].Bytes.ToArray(),Is.EqualTo(original));
        Assert.That(owned.Bytes.ToArray(),Is.EqualTo(original));
    }

    [TestCase("CREATE TABLE t(id INTEGER PRIMARY KEY,v TEXT NOT NULL DEFAULT 'fallback',CHECK(length(v)>0));", "INSERT OR REPLACE INTO t VALUES(1,NULL)")]
    [TestCase("CREATE TABLE t(id INTEGER PRIMARY KEY,v TEXT UNIQUE);INSERT INTO t VALUES(2,'second');", "INSERT OR REPLACE INTO t VALUES(1,'second')")]
    [TestCase("CREATE TABLE t(id INTEGER PRIMARY KEY,v TEXT);CREATE TABLE child(id REFERENCES t ON DELETE CASCADE);", "INSERT INTO child VALUES(1);INSERT OR REPLACE INTO t VALUES(1,'new')")]
    [TestCase("CREATE TABLE t(id INTEGER PRIMARY KEY,v TEXT);CREATE TABLE audit(v TEXT);CREATE TRIGGER td AFTER DELETE ON t BEGIN INSERT INTO audit VALUES(old.v);END;", "INSERT OR REPLACE INTO t VALUES(1,'new')")]
    public void ReplacementRetainsConstraintsIndexesForeignKeysAndDeleteTriggers(string schema,string change)
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        string setup="PRAGMA foreign_keys=ON;PRAGMA recursive_triggers=ON;"+schema+"INSERT INTO t VALUES(1,'old')";
        db.Execute(setup);native.Execute(setup);db.Execute(change);native.Execute(change);
        BuiltinFunctionTests.AssertRows(native.Query("SELECT * FROM t ORDER BY id").Rows,db.Query("SELECT * FROM t ORDER BY id"));
        if(schema.Contains("CREATE TABLE child",StringComparison.Ordinal))Assert.That(db.Query("SELECT count(*) FROM child")[0][0].Integer,Is.Zero);
        if(schema.Contains("CREATE TABLE audit",StringComparison.Ordinal))BuiltinFunctionTests.AssertRows(native.Query("SELECT * FROM audit").Rows,db.Query("SELECT * FROM audit"));
    }

    [Test]
    public void PreparedReplacementRecompilesWhenDeleteDependenciesAreAdded()
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        const string setup="PRAGMA foreign_keys=ON;PRAGMA recursive_triggers=ON;CREATE TABLE t(id INTEGER PRIMARY KEY,v TEXT);CREATE TABLE audit(v TEXT);INSERT INTO t VALUES(1,'old')";
        db.Execute(setup);native.Execute(setup);
        const string replace="INSERT OR REPLACE INTO t VALUES(1,'new')";using var s=db.Prepare(replace).Statement!;
        Assert.That(s.Step(),Is.EqualTo(ResultCode.Done));s.Reset();native.Execute(replace);
        const string dependency="CREATE TRIGGER td AFTER DELETE ON t BEGIN INSERT INTO audit VALUES(old.v);END;CREATE TABLE child(id REFERENCES t ON DELETE CASCADE);INSERT INTO child VALUES(1)";
        db.Execute(dependency);native.Execute(dependency);
        Assert.That(s.Step(),Is.EqualTo(ResultCode.Done));s.Reset();native.Execute(replace);
        foreach(string query in new[]{"SELECT * FROM t","SELECT * FROM audit","SELECT * FROM child"})BuiltinFunctionTests.AssertRows(native.Query(query).Rows,db.Query(query));
    }
}
