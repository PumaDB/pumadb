using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Tests.Native;

namespace PumaDB.Tests;

// Adapted SQL/invariants from supplied M28ConstraintTests/M28BoundaryTests;
// compare current native-style APIs with this repository's SQLite 3.54.0 oracle.
[TestFixture]
public sealed class M16CheckDependencyTests
{
    [Test]
    public void CachedCheckProgramsHavePrivateRegistersAndObserveCustomCollation()
    {
        using var db=Database.Open(":memory:");db.Execute("CREATE TABLE t(id INTEGER PRIMARY KEY,a,b,CHECK(a>0));INSERT INTO t VALUES(1,1,0)");
        using var one=db.Prepare("UPDATE t SET a=?1 WHERE id=1").Statement!;using var two=db.Prepare("UPDATE t SET a=?1 WHERE id=1").Statement!;
        one.Bind(1,2);two.Bind(1,-1);Assert.That(one.Step(),Is.EqualTo(ResultCode.Done));Assert.That(two.Step(),Is.EqualTo(ResultCode.ConstraintCheck));
        one.Reset();one.Bind(1,3);Assert.That(one.Step(),Is.EqualTo(ResultCode.Done));Assert.That(db.Query("SELECT a FROM t")[0][0].Integer,Is.EqualTo(3));
        using var fold=db.RegisterCollation("fold",(a,b)=>PumaDB.Values.SqliteText.Compare(a,b,PumaDB.Values.BuiltinCollation.NoCase));
        db.Execute("CREATE TABLE c(id INTEGER PRIMARY KEY,a TEXT COLLATE fold,b,CHECK(a='a'));INSERT INTO c VALUES(1,'A',0)");
        Assert.That(db.TryExecute("UPDATE c SET a='A' WHERE id=1"),Is.EqualTo(ResultCode.Ok));
        using var replacement=db.RegisterCollation("fold",(a,b)=>a.SequenceCompareTo(b));
        Assert.That(db.TryExecute("UPDATE c SET b=1 WHERE id=1"),Is.EqualTo(ResultCode.Ok));
        Assert.That(db.TryExecute("UPDATE c SET a=a WHERE id=1"),Is.EqualTo(ResultCode.ConstraintCheck));
    }
    [TestCase("b=1"),TestCase("a=a"),TestCase("a=1"),TestCase("id=id"),TestCase("id=2")]
    public void ExistingInvalidRowsUseAssignedColumns(string assignment)
    {
        foreach(bool general in new[]{false,true})foreach(bool generated in new[]{false,true})
        {
            using var db=Database.Open(":memory:",new(){Progress=general?static()=>false:null});using var native=new NativeDatabase();
            string setup="CREATE TABLE t(id INTEGER PRIMARY KEY,a INT,b INT"+
                (generated?",g INT AS(a+1),h INT AS(g+1) STORED,CHECK(h>2)":",CHECK(a>0)")+
                ");PRAGMA ignore_check_constraints=ON;INSERT INTO t(id,a,b) VALUES(1,-1,0);PRAGMA ignore_check_constraints=OFF;BEGIN;SAVEPOINT s;";
            db.Execute(setup);native.Execute(setup);
            Compare(db,native,"UPDATE t SET "+assignment+" WHERE id=1");
            SqlEngineTests.AssertRows(native.Query("SELECT * FROM t").Rows,db.Query("SELECT * FROM t"));
            db.Execute("ROLLBACK TO s;RELEASE s;COMMIT");native.Execute("ROLLBACK TO s;RELEASE s;COMMIT");
        }
    }
    [TestCase("rowid=rowid"),TestCase("id=id"),TestCase("oid=oid"),TestCase("_rowid_=_rowid_")]
    public void ShadowedRowidNamesAreDistinctDependencies(string assignment)
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        const string setup="CREATE TABLE t(id INTEGER PRIMARY KEY CHECK(id>0),rowid INT);PRAGMA ignore_check_constraints=ON;INSERT INTO t VALUES(-1,5);PRAGMA ignore_check_constraints=OFF";
        db.Execute(setup);native.Execute(setup);Compare(db,native,"UPDATE t SET "+assignment);
        SqlEngineTests.AssertRows(native.Query("SELECT * FROM t").Rows,db.Query("SELECT * FROM t"));
    }
    [Test]
    public void ChecksObservePragmasCallbacksAndStatementReuse()
    {
        using var db=Database.Open(":memory:");int calls=0;
        using var registration=db.RegisterScalar("check_a",1,(context,args)=>{calls++;context.SetResult(args[0].Integer>0?1L:0L);});
        db.Execute("CREATE TABLE c(id INTEGER PRIMARY KEY,a,b,CHECK(check_a(a)));INSERT INTO c VALUES(1,1,2)");calls=0;
        db.Execute("UPDATE c SET b=b WHERE id=1");Assert.That(calls,Is.Zero);
        db.Execute("UPDATE c SET a=a WHERE id=1");Assert.That(calls,Is.EqualTo(1));
        db.Execute("CREATE TABLE p(id INTEGER PRIMARY KEY,a INT CHECK(a>0));INSERT INTO p VALUES(1,1)");
        using var statement=db.Prepare("UPDATE p SET a=?1 WHERE id=1").Statement!;
        db.Execute("PRAGMA ignore_check_constraints=ON");statement.Bind(1,-1);Assert.That(statement.Step(),Is.EqualTo(ResultCode.Done));statement.Reset();
        db.Execute("PRAGMA ignore_check_constraints=OFF");Assert.That(statement.Step(),Is.EqualTo(ResultCode.ConstraintCheck));statement.Reset();
        statement.BindNull(1);Assert.That(statement.Step(),Is.EqualTo(ResultCode.Done));statement.Reset();
        db.Execute("ALTER TABLE p ADD COLUMN b");statement.Bind(1,2);Assert.That(statement.Step(),Is.EqualTo(ResultCode.Done));
    }
    [TestCase("OR ABORT"),TestCase("OR FAIL"),TestCase("OR IGNORE"),TestCase("OR REPLACE")]
    public void ConflictAndUpsertKeepCheckAssignmentSemantics(string policy)
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        const string setup="CREATE TABLE t(id INTEGER PRIMARY KEY,a INT CHECK(a>0),b);CREATE TABLE audit(v);CREATE TRIGGER tu AFTER UPDATE ON t BEGIN INSERT INTO audit VALUES(new.b);END;PRAGMA ignore_check_constraints=ON;INSERT INTO t VALUES(1,-1,0);PRAGMA ignore_check_constraints=OFF;";
        db.Execute(setup);native.Execute(setup);
        Compare(db,native,$"UPDATE {policy} t SET b=1 WHERE id=1");
        Compare(db,native,"INSERT INTO t VALUES(1,1,2) ON CONFLICT(id) DO UPDATE SET b=excluded.b");
        Compare(db,native,$"UPDATE {policy} t SET a=a WHERE id=1");
        foreach(string sql in new[]{"SELECT * FROM t","SELECT * FROM audit ORDER BY rowid"})SqlEngineTests.AssertRows(native.Query(sql).Rows,db.Query(sql));
    }
    private static void Compare(Database db,NativeDatabase native,string sql)
    {
        var expected=native.Query(sql);var result=db.Prepare(sql);using var s=result.Statement;
        ResultCode code=s is null?result.Code:s.Step();
        Assert.That((int)code,Is.EqualTo(expected.ExtendedCode==0?(int)ResultCode.Done:expected.ExtendedCode),sql);
        Assert.That(db.Changes,Is.EqualTo(expected.Changes),sql);
    }
}
