using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Tests.Native;
using PumaDB.Values;

namespace PumaDB.Tests;

[TestFixture]
public sealed class SqlDmlGrammarTests
{
    [TestCase("CREATE TABLE t(a INT UNIQUE,b INT UNIQUE,c INT);INSERT INTO t VALUES(1,2,0);INSERT INTO t VALUES(3,2,8) ON CONFLICT(a) DO UPDATE SET c=1 ON CONFLICT(b) DO UPDATE SET c=2;", "SELECT * FROM t")]
    [TestCase("CREATE TABLE t(a INT UNIQUE,b INT UNIQUE,c INT);INSERT INTO t VALUES(1,2,0);INSERT INTO t VALUES(1,2,8) ON CONFLICT(a) DO UPDATE SET c=1 ON CONFLICT(b) DO UPDATE SET c=2;", "SELECT * FROM t")]
    [TestCase("CREATE TABLE t(a INT UNIQUE,b INT UNIQUE,c INT);INSERT INTO t VALUES(1,10,100),(2,20,200);INSERT INTO t VALUES(1,20,300) ON CONFLICT(a) DO UPDATE SET c=101 ON CONFLICT(b) DO UPDATE SET c=202;", "SELECT * FROM t ORDER BY a")]
    [TestCase("CREATE TABLE t(a INT UNIQUE,b INT UNIQUE,c INT);INSERT INTO t VALUES(1,10,100);INSERT INTO t VALUES(2,10,200) ON CONFLICT(a) DO NOTHING ON CONFLICT DO UPDATE SET c=excluded.c;", "SELECT * FROM t")]
    [TestCase("CREATE TABLE t(a TEXT,b INT);CREATE UNIQUE INDEX ix ON t(lower(a)) WHERE b>0;INSERT INTO t VALUES('A',1);INSERT INTO t VALUES('a',1) ON CONFLICT(lower(a)) WHERE b>0 DO UPDATE SET b=b+1;", "SELECT * FROM t")]
    [TestCase("CREATE TABLE t(a TEXT,b INT);CREATE UNIQUE INDEX ix ON t(a COLLATE NOCASE);INSERT INTO t VALUES('A',1);INSERT INTO t VALUES('a',2) ON CONFLICT(a COLLATE NOCASE) DO UPDATE SET b=excluded.b;", "SELECT * FROM t")]
    [TestCase("CREATE TABLE t(a INT,b INT,c INT,UNIQUE(a,b));INSERT INTO t VALUES(1,2,0);INSERT INTO t VALUES(1,2,3) ON CONFLICT(b,a) DO UPDATE SET c=excluded.c;", "SELECT * FROM t")]
    [TestCase("CREATE TABLE t(a INT,b INT,c INT,PRIMARY KEY(a,b)) WITHOUT ROWID;INSERT INTO t VALUES(1,2,0);INSERT INTO t VALUES(1,2,3) ON CONFLICT(a,b) DO UPDATE SET c=excluded.c;", "SELECT * FROM t")]
    [TestCase("CREATE TABLE t(a,b);INSERT INTO t VALUES(1,2),(3,4);UPDATE t SET(a,b)=(b,a);", "SELECT * FROM t ORDER BY a")]
    [TestCase("CREATE TABLE t(a,b);INSERT INTO t VALUES(1,2),(3,4);UPDATE t SET(a,b)=(SELECT b+10,a+10);", "SELECT * FROM t ORDER BY a")]
    [TestCase("CREATE TABLE t(a,b);INSERT INTO t VALUES(1,2);UPDATE t SET(a,b)=(SELECT 3,4 WHERE 0);", "SELECT * FROM t")]
    [TestCase("CREATE TABLE t(a INT UNIQUE,b,c);INSERT INTO t VALUES(1,2,3);INSERT INTO t VALUES(1,4,5) ON CONFLICT(a) DO UPDATE SET(b,c)=(excluded.c,excluded.b);", "SELECT * FROM t")]
    public void ExtendedDmlMatchesNative(string setup,string query)
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();native.Execute(setup);db.Execute(setup);
        var expected=native.Query(query);var actual=db.Query(query);Assert.That(expected.ResultCode,Is.Zero,expected.Error);Assert.That(actual.Count,Is.EqualTo(expected.Rows.Length));
        for(int i=0;i<actual.Count;i++)for(int j=0;j<actual[i].Length;j++)
        {
            var value=actual[i][j];var want=expected.Rows[i][j];
            Assert.That(value.Type,Is.EqualTo(want.StorageClass switch {1=>StorageClass.Integer,2=>StorageClass.Real,3=>StorageClass.Text,4=>StorageClass.Blob,_=>StorageClass.Null}));
            if(value.Type==StorageClass.Integer)Assert.That(value.Integer,Is.EqualTo(want.Integer));else if(value.Type==StorageClass.Text)Assert.That(value.GetText(),Is.EqualTo(want.Text));
        }
        Assert.That(db.Query("PRAGMA integrity_check")[0][0].GetText(),Is.EqualTo("ok"));
    }
    [TestCase("CREATE TABLE t(a,b);CREATE UNIQUE INDEX ix ON t(a) WHERE b>0;", "INSERT INTO t VALUES(1,1) ON CONFLICT(a) DO NOTHING")]
    [TestCase("CREATE TABLE t(a,b);CREATE UNIQUE INDEX ix ON t(a COLLATE NOCASE);", "INSERT INTO t VALUES(1,1) ON CONFLICT(a COLLATE BINARY) DO NOTHING")]
    [TestCase("CREATE TABLE t(a,b);", "INSERT INTO t VALUES(1,1) ON CONFLICT(a) DO NOTHING")]
    [TestCase("CREATE TABLE t(a,b);", "UPDATE t SET(a,b)=(SELECT 1)")]
    [TestCase("CREATE TABLE t(a,b);", "UPDATE t SET(a,b)=(1,2,3)")]
    public void InvalidConflictTargetsAndTupleAritiesFailAtPrepare(string setup,string sql)
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();db.Execute(setup);native.Execute(setup);
        Assert.That(native.InspectPrepare(sql).Code,Is.Not.Zero);var actual=db.Prepare(sql);actual.Statement?.Dispose();Assert.That(actual.Code,Is.EqualTo(ResultCode.Error));
    }
    [Test]
    public void DoNothingDoesNotSwallowAConflictOutsideItsTarget()
    {
        using var db=Database.Open(":memory:");db.Execute("CREATE TABLE t(a UNIQUE,b UNIQUE);INSERT INTO t VALUES(1,10)");
        using var statement=db.Prepare("INSERT INTO t VALUES(2,10) ON CONFLICT(a) DO NOTHING").Statement!;
        Assert.That(statement.Step(),Is.EqualTo(ResultCode.ConstraintUnique));Assert.That(db.Query("SELECT count(*) FROM t")[0][0].Integer,Is.EqualTo(1));
    }
}
