using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Tests.Native;

namespace PumaDB.Tests;

[TestFixture]
public sealed class SqlWriteStorageOptimizationTests
{
    [Test]
    public void BooleanEqualityKeepsFullPredicateEvaluationBesideAColumnIndex()
    {
        const string setup = "CREATE TABLE t(v); CREATE UNIQUE INDEX indexed_value ON t(v); INSERT INTO t VALUES(1);";
        using var managed = Database.Open(":memory:");
        using var native = new NativeDatabase();
        managed.Execute(setup); native.Execute(setup);
        managed.Execute("UPDATE t SET v=2 WHERE TRUE=1"); native.Execute("UPDATE t SET v=2 WHERE TRUE=1");
        SqlEngineTests.AssertRows(native.Query("SELECT v FROM t WHERE TRUE=1").Rows, managed.Query("SELECT v FROM t WHERE TRUE=1"));
    }

    [TestCase("NULL")]
    [TestCase("1")]
    [TestCase("'1.0'")]
    [TestCase("1.0")]
    [TestCase("'1e0'")]
    [TestCase("0")]
    [TestCase("-1")]
    [TestCase("'9223372036854775807'")]
    [TestCase("'-9223372036854775808'")]
    [TestCase("1.5")]
    [TestCase("'1x'")]
    [TestCase("x'31'")]
    [TestCase("9223372036854775808.0")]
    [TestCase("-9223372036854775809.0")]
    [TestCase("-9223372036854775808.0")]
    [TestCase("'9223372036854775807.0'")]
    [TestCase("'-9223372036854775808.0'")]
    public void IntegerParentMembershipPreservesNativeAffinityAndBoundaryEquality(string value)
    {
        const string setup = "PRAGMA foreign_keys=ON; CREATE TABLE p(id INTEGER PRIMARY KEY);" +
            "CREATE TABLE c(value REFERENCES p(id));" +
            "INSERT INTO p VALUES(-9223372036854775808),(-1),(0),(1),(9223372036854775807); BEGIN;";
        using var managed = Database.Open(":memory:");
        using var native = new NativeDatabase();
        managed.Execute(setup); native.Execute(setup);
        string sql = "INSERT INTO c VALUES(" + value + ")";
        var expected = native.Query(sql);
        using var statement = managed.Prepare(sql).Statement!;
        Assert.That(statement.Step(), Is.EqualTo(expected.ResultCode == 0 ? ResultCode.Done : ResultCode.ConstraintForeignKey));
        SqlEngineTests.AssertRows(native.Query("SELECT value FROM c").Rows, managed.Query("SELECT value FROM c"));
    }

    [Test]
    public void DeferredSelfReferencesAndCompositeCollationsStillValidateTheCurrentImage()
    {
        const string setup = "PRAGMA foreign_keys=ON;" +
            "CREATE TABLE p(id INTEGER PRIMARY KEY,parent REFERENCES p(id) DEFERRABLE INITIALLY DEFERRED);" +
            "CREATE TABLE q(a TEXT COLLATE NOCASE,b INT,PRIMARY KEY(a,b)) WITHOUT ROWID;" +
            "CREATE TABLE c(a,b,FOREIGN KEY(a,b) REFERENCES q);" +
            "BEGIN; INSERT INTO p VALUES(1,2); INSERT INTO p VALUES(2,1);" +
            "INSERT INTO q VALUES('A',1); INSERT INTO c VALUES('a','1'); COMMIT;";
        using var managed = Database.Open(":memory:");
        using var native = new NativeDatabase();
        managed.Execute(setup); native.Execute(setup);
        SqlEngineTests.AssertRows(native.Query("SELECT * FROM p ORDER BY id").Rows, managed.Query("SELECT * FROM p ORDER BY id"));
        SqlEngineTests.AssertRows(native.Query("SELECT * FROM c").Rows, managed.Query("SELECT * FROM c"));
        Assert.That(managed.Query("PRAGMA foreign_key_check"), Is.Empty);
    }

    [Test]
    public void ReplacementKeepsExpressionPartialIndexesAndStatementRollback()
    {
        const string setup = "CREATE TABLE t(id INTEGER PRIMARY KEY,v INT,n TEXT UNIQUE);" +
            "CREATE INDEX partial ON t(v+1) WHERE v>0;" +
            "INSERT INTO t VALUES(1,1,'a'),(2,2,'b'),(3,3,'c'); BEGIN;";
        using var managed = Database.Open(":memory:");
        using var native = new NativeDatabase();
        managed.Execute(setup); native.Execute(setup);
        const string update = "UPDATE t SET v=-v WHERE id=1; UPDATE t SET v=100 WHERE id=2;";
        managed.Execute(update); native.Execute(update);
        using (var failed = managed.Prepare("UPDATE t SET n='same'").Statement!)
            Assert.That(failed.Step(), Is.EqualTo(ResultCode.ConstraintUnique));
        Assert.That(native.Query("UPDATE t SET n='same'").ResultCode, Is.Not.Zero);
        managed.Execute("COMMIT"); native.Execute("COMMIT");
        SqlEngineTests.AssertRows(native.Query("SELECT * FROM t ORDER BY id").Rows, managed.Query("SELECT * FROM t ORDER BY id"));
        Assert.That(managed.Query("PRAGMA integrity_check")[0][0].GetText(), Is.EqualTo("ok"));
    }

    [Test]
    public void UnqualifiedResolutionKeepsTempMainAndAttachmentPrecedence()
    {
        const string setup = "ATTACH ':memory:' AS one; ATTACH ':memory:' AS two;" +
            "CREATE TABLE two.t(v); INSERT INTO two.t VALUES(2);" +
            "CREATE TABLE one.t(v); INSERT INTO one.t VALUES(1);";
        using var managed = Database.Open(":memory:");
        managed.Execute(setup);
        Assert.That(managed.Query("SELECT v FROM t")[0][0].Integer, Is.EqualTo(1));
        managed.Execute("CREATE TABLE main.t(v); INSERT INTO main.t VALUES(3)");
        Assert.That(managed.Query("SELECT v FROM t")[0][0].Integer, Is.EqualTo(3));
        managed.Execute("CREATE TEMP TABLE t(v); INSERT INTO temp.t VALUES(4)");
        Assert.That(managed.Query("SELECT v FROM t")[0][0].Integer, Is.EqualTo(4));
        Assert.That(managed.Query("SELECT v FROM one.t")[0][0].Integer, Is.EqualTo(1));
    }
}
