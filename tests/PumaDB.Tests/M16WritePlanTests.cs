using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Tests.Native;

namespace PumaDB.Tests;

[TestFixture]
public sealed class M16WritePlanTests
{
    [TestCase("UTF-16le"),TestCase("UTF-16be")]
    public void SharedSchemaProgramsRetainDatabaseBinaryComparisonEncoding(string encoding)
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        string setup=$"PRAGMA encoding='{encoding}';CREATE TABLE t(id INTEGER PRIMARY KEY,a TEXT,g INT AS(a<'𐀀') STORED,CHECK(a>''));CREATE INDEX i ON t(g+1) WHERE a<'𐀀';INSERT INTO t(id,a) VALUES(1,'a');CREATE TABLE c(id INTEGER PRIMARY KEY,a TEXT,CHECK(a<'𐀀'));INSERT INTO c VALUES(1,'');";
        db.Execute(setup);native.Execute(setup);
        using var update=db.Prepare("UPDATE t SET a=?1 WHERE id=1").Statement!;
        foreach(string value in new[]{"a","Ā","","𐀀",""})
        {
            update.BindText(1,value);var expected=native.Query("UPDATE t SET a=?1 WHERE id=1",NativeValue.From(value));
            Assert.That(update.Step(),Is.EqualTo(expected.ExtendedCode==0?ResultCode.Done:(ResultCode)expected.ExtendedCode));update.Reset();
            CompareRows(db,native,"SELECT * FROM t");CompareRows(db,native,"SELECT g+1 FROM t INDEXED BY i WHERE a<'𐀀'");
            CompareExecute(db,native,"UPDATE c SET a='"+value+"' WHERE id=1");
        }
        const string trigger="CREATE TABLE audit(v);CREATE TRIGGER tu AFTER UPDATE ON t BEGIN INSERT INTO audit VALUES(new.a<'𐀀');END;UPDATE t SET a='Ā';UPDATE t SET a='';";
        db.Execute(trigger);native.Execute(trigger);CompareRows(db,native,"SELECT * FROM audit ORDER BY rowid");
        Assert.That(db.Query("PRAGMA integrity_check")[0][0].GetText(),Is.EqualTo("ok"));
    }

    [TestCase(false, false), TestCase(false, true), TestCase(true, false), TestCase(true, true)]
    public void GeneratedAndPartialExpressionKeysKeepConstraintOrderAndUndo(bool stored, bool strict)
    {
        using var db = Database.Open(":memory:"); using var native = new NativeDatabase();
        string setup = "CREATE TABLE t(id INTEGER PRIMARY KEY,a INT,b INT,g INT AS(a+1) " + (stored ? "STORED" : "VIRTUAL") +
            ",h INT AS(g*2) STORED,CHECK(h>0),CHECK(a<50))" + (strict ? " STRICT" : "") +
            ";CREATE UNIQUE INDEX ti ON t(h+1) WHERE b>0;CREATE INDEX plain ON t(g);INSERT INTO t(id,a,b) VALUES(1,1,1),(2,2,0),(3,3,1);";
        db.Execute(setup); native.Execute(setup);
        using var update = db.Prepare("UPDATE t SET a=?1,b=?2 WHERE id=2").Statement!;
        foreach (var (a,b) in new[] { (5,1), (1,1), (-1,1), (2,0), (3,0), (3,1), (7,1) })
        {
            update.Bind(1,a); update.Bind(2,b);
            var expected = native.Query($"UPDATE t SET a={a},b={b} WHERE id=2");
            Assert.That(update.Step(), Is.EqualTo(expected.ExtendedCode == 0 ? ResultCode.Done : (ResultCode)expected.ExtendedCode));
            update.Reset(); CompareRows(db,native,"SELECT * FROM t ORDER BY id");
            CompareRows(db,native,"SELECT h+1 FROM t INDEXED BY ti WHERE b>0 ORDER BY h+1");
        }
        foreach (string sql in new[] { "SAVEPOINT s", "UPDATE t SET a=a+2 WHERE id=2", "ROLLBACK TO s", "RELEASE s",
            "ALTER TABLE t ADD COLUMN extra INT DEFAULT 9", "UPDATE t SET a=8 WHERE id=2", "UPDATE OR IGNORE t SET a=-1 WHERE id=2" })
        { db.Execute(sql); native.Execute(sql); }
        CompareRows(db,native,"SELECT * FROM t ORDER BY id");
        Assert.That(db.Query("PRAGMA integrity_check")[0][0].GetText(),Is.EqualTo("ok"));
    }

    [TestCase(false, "CASCADE"), TestCase(true, "CASCADE"), TestCase(false, "RESTRICT"), TestCase(true, "RESTRICT"),
     TestCase(false, "NO ACTION"), TestCase(true, "NO ACTION"), TestCase(false, "SET NULL"), TestCase(true, "SET NULL")]
    public void CompositeChildProbesMatchParentSemanticsAndSavepoints(bool withoutRowid, string action)
    {
        using var db = Database.Open(":memory:",new(){Storage=new(){CachePages=1}}); using var native = new NativeDatabase();
        string setup = "PRAGMA foreign_keys=ON;CREATE TABLE p(a TEXT COLLATE NOCASE,b INT,PRIMARY KEY(b,a)) WITHOUT ROWID;" +
            "CREATE TABLE c(id INTEGER PRIMARY KEY,x TEXT,y INT,z TEXT,FOREIGN KEY(x,y) REFERENCES p(a,b) ON DELETE " + action + " ON UPDATE " + action + ")" +
            (withoutRowid ? " WITHOUT ROWID" : "") + ";CREATE INDEX ci ON c(y DESC,x COLLATE NOCASE);" +
            "INSERT INTO p VALUES('Alpha',1),('Other',2);INSERT INTO c VALUES(1,'alpha',1,'one'),(2,'other',2,'two'),(3,NULL,1,'nil');";
        db.Execute(setup); native.Execute(setup);
        foreach (string sql in new[] { "SAVEPOINT s", "UPDATE p SET b=3 WHERE b=1", "DELETE FROM p WHERE b=2", "ROLLBACK TO s", "RELEASE s",
            "DROP INDEX ci", "CREATE INDEX ci ON c(x COLLATE NOCASE,y)", "DELETE FROM p WHERE b=1" }) CompareExecute(db,native,sql);
        CompareRows(db,native,"SELECT * FROM c ORDER BY id"); CompareRows(db,native,"SELECT * FROM p ORDER BY b,a");
        Assert.That(db.Query("PRAGMA integrity_check")[0][0].GetText(),Is.EqualTo("ok"));
    }

    [TestCase("TEXT", "BINARY"), TestCase("BLOB", "NOCASE"), TestCase("INT", "NOCASE")]
    public void IncompatibleChildAffinityOrCollationKeepsFallback(string affinity, string collation)
    {
        using var db = Database.Open(":memory:"); using var native = new NativeDatabase();
        string setup = "PRAGMA foreign_keys=ON;CREATE TABLE p(k TEXT COLLATE NOCASE PRIMARY KEY);CREATE TABLE c(id INTEGER PRIMARY KEY,k " + affinity +
            " REFERENCES p ON DELETE CASCADE);CREATE INDEX ci ON c(k COLLATE " + collation + ");INSERT INTO p VALUES('1'),('Hello');INSERT INTO c VALUES(1,1),(2,'hello');DELETE FROM p;";
        db.Execute(setup); native.Execute(setup); CompareRows(db,native,"SELECT * FROM c");
    }

    [Test]
    public void SelfReferencesNestedCascadesAndDeferredRepairSurviveCachedProbes()
    {
        using var db = Database.Open(":memory:"); using var native = new NativeDatabase();
        const string setup = "PRAGMA foreign_keys=ON;CREATE TABLE t(id INTEGER PRIMARY KEY,p INT REFERENCES t ON DELETE CASCADE DEFERRABLE INITIALLY DEFERRED);CREATE INDEX ti ON t(p);" +
            "INSERT INTO t VALUES(1,1),(2,1),(3,2);BEGIN;SAVEPOINT s;DELETE FROM t WHERE id=1;ROLLBACK TO s;RELEASE s;INSERT INTO t VALUES(4,9);INSERT INTO t VALUES(9,NULL);COMMIT;";
        db.Execute(setup); native.Execute(setup); CompareRows(db,native,"SELECT * FROM t ORDER BY id");
        CompareExecute(db,native,"DELETE FROM t WHERE id=1"); CompareRows(db,native,"SELECT * FROM t ORDER BY id");
    }

    [Test]
    public void OldAndNewIndexScratchRemainsPrivateToEachPreparedStatement()
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        const string setup="CREATE TABLE t(id INTEGER PRIMARY KEY,a INT,b INT,g INT AS(a+1));CREATE UNIQUE INDEX i ON t(g*2) WHERE b>0;INSERT INTO t(id,a,b) VALUES(1,1,1),(2,2,1)";
        db.Execute(setup);native.Execute(setup);
        using var one=db.Prepare("UPDATE t SET a=?1,b=?2 WHERE id=1").Statement!;
        using var two=db.Prepare("UPDATE t SET a=?1,b=?2 WHERE id=2").Statement!;
        foreach(var (id,a,b) in new[]{(1,5,1),(2,5,1),(1,6,0),(2,5,1),(1,5,1),(1,7,1),(2,8,0)})
        {
            var statement=id==1?one:two;statement.Bind(1,a);statement.Bind(2,b);
            var expected=native.Query($"UPDATE t SET a={a},b={b} WHERE id={id}");
            Assert.That(statement.Step(),Is.EqualTo(expected.ExtendedCode==0?ResultCode.Done:(ResultCode)expected.ExtendedCode));
            statement.Reset();CompareRows(db,native,"SELECT * FROM t ORDER BY id");
            CompareRows(db,native,"SELECT g*2 FROM t INDEXED BY i WHERE b>0 ORDER BY g*2");
        }
    }

    [Test]
    public void SharedCheckScratchHasIndependentStatementsAndOrderedFailures()
    {
        using var db = Database.Open(":memory:");
        db.Execute("CREATE TABLE t(id INTEGER PRIMARY KEY,a INT,b TEXT,CHECK(a>0),CONSTRAINT upper_bound CHECK(a+7<20),CHECK(b='ok'));INSERT INTO t VALUES(1,1,'ok')");
        using var one = db.Prepare("UPDATE t SET a=?1,b=?2 WHERE id=1").Statement!;
        using var two = db.Prepare("UPDATE t SET a=?1,b=?2 WHERE id=1").Statement!;
        one.Bind(1,2); one.BindText(2,"ok"); two.Bind(1,20); two.BindText(2,"bad");
        Assert.That(one.Step(),Is.EqualTo(ResultCode.Done)); Assert.That(two.Step(),Is.EqualTo(ResultCode.ConstraintCheck));
        Assert.That(db.LastError!.Value.Message,Does.Contain("upper_bound"));
        one.Reset(); one.Bind(1,3); Assert.That(one.Step(),Is.EqualTo(ResultCode.Done));
        Assert.That(db.Query("SELECT a FROM t")[0][0].Integer,Is.EqualTo(3));
    }

    private static void CompareExecute(Database db,NativeDatabase native,string sql)
    { var expected=native.Query(sql); Assert.That(db.TryExecute(sql),Is.EqualTo(expected.ExtendedCode==0?ResultCode.Ok:(ResultCode)expected.ExtendedCode),sql); }
    private static void CompareRows(Database db,NativeDatabase native,string sql) => SqlEngineTests.AssertRows(native.Query(sql).Rows,db.Query(sql));
}
