using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Tests.Native;
using PumaDB.Values;

namespace PumaDB.Tests;

[TestFixture]
public sealed class M18ExtensionTests
{
    [TestCase("fts4", "c0a"), TestCase("fts5", "c0")]
    public void PointProbesKeepContentAuthorizationLazy(string module, string column)
    {
        using var db=Database.Open(":memory:");
        db.Execute($"CREATE VIRTUAL TABLE f USING {module}(a);INSERT INTO f(rowid,a) VALUES(1,'alpha')");
        db.SetAuthorizer(request=>request.Action=="READ" && request.Object=="f_content" && request.Column==column
            ? AuthorizationResult.Deny:AuthorizationResult.Allow);
        Assert.That(db.Query("SELECT rowid FROM f WHERE rowid=1")[0][0].Integer,Is.EqualTo(1));
        Assert.That(db.Query("SELECT a FROM f WHERE rowid=99"),Is.Empty);
        Assert.That(db.TryExecute("SELECT a FROM f WHERE rowid=1"),Is.EqualTo(ResultCode.Authorization));
        db.SetAuthorizer(null);
        Assert.That(db.Query("SELECT a FROM f WHERE rowid=1")[0][0].GetText(),Is.EqualTo("alpha"));
    }

    [TestCase(""), TestCase(",matchinfo=fts3")]
    public void Fts4ContentReusePreservesEmptyDocumentsRollbackAndErrors(string options)
    {
        using var db = Database.Open(":memory:"); using var native = new NativeDatabase();
        string setup = "CREATE VIRTUAL TABLE f USING fts4(a,b,prefix='2,3'" + options + ");" +
            "INSERT INTO f(rowid,a,b) VALUES(1,'',''),(2,'alpha beta alpha gamma','beta alpha'),(3,'alpha beta','gamma');";
        db.Execute(setup); native.Execute(setup);
        foreach (string operation in new[] { "UPDATE f SET a='alpha beta' WHERE rowid=1",
            "DELETE FROM f WHERE rowid=3", "SAVEPOINT s;UPDATE f SET a='' WHERE rowid=2;ROLLBACK TO s;RELEASE s",
            "INSERT OR REPLACE INTO f(rowid,a,b) VALUES(1,'','')", "DELETE FROM f WHERE rowid=1" })
        {
            db.Execute(operation); native.Execute(operation);
            foreach (string query in new[] { "SELECT rowid,a,b FROM f ORDER BY rowid",
                "SELECT rowid,offsets(f),snippet(f) FROM f WHERE f MATCH '\"alpha beta\"' ORDER BY rowid",
                "SELECT rowid FROM f WHERE f MATCH '\"al* beta\"' ORDER BY rowid" })
                SqlEngineTests.AssertRows(native.Query(query).Rows, db.Query(query));
        }
        db.Execute("INSERT INTO f(f) VALUES('integrity-check')"); native.Execute("INSERT INTO f(f) VALUES('integrity-check')");
    }

    [TestCase(0, 1), TestCase(1, 2), TestCase(0, 5)]
    public void PackedRtreeLoadsKeepDimensionalBoundsAndMutations(int cachePages, int dimensions)
    {
        using var db = Database.Open(":memory:"); using var native = new NativeDatabase();
        string columns = string.Join(',', Enumerable.Range(0, dimensions).Select(i => $"x{i},y{i}"));
        string values = string.Join(',', Enumerable.Range(0, dimensions).Select(i => $"i-{i}.25,i+{i}.75"));
        string setup = $"PRAGMA cache_size={cachePages};CREATE VIRTUAL TABLE r USING rtree(id,{columns});" +
            $"WITH RECURSIVE n(i) AS(VALUES(1) UNION ALL SELECT i+1 FROM n WHERE i<700) INSERT INTO r SELECT i,{values} FROM n;";
        db.Execute(setup); native.Execute(setup);
        foreach (string change in new[] { "", "UPDATE r SET x0=x0 WHERE id=17", "UPDATE r SET x0=-99 WHERE id=17", "DELETE FROM r WHERE id%19=0" })
        {
            if (change.Length != 0) { db.Execute(change); native.Execute(change); }
            foreach (string query in new[] { "SELECT * FROM r WHERE x0<=400 AND y0>=395 ORDER BY id",
                "SELECT * FROM r WHERE x0<=1000 AND y0>=-1000 ORDER BY id", "SELECT * FROM r WHERE id=17",
                "SELECT count(*) FROM r WHERE x0='text'", "SELECT rtreecheck('r')" })
                SqlEngineTests.AssertRows(native.Query(query).Rows, db.Query(query));
        }
    }

    [TestCase("UTF-8"), TestCase("UTF-16le"), TestCase("UTF-16be")]
    public void ScalarArgumentsStayPrivateAcrossNestedSqlResetAndErrors(string encoding)
    {
        using var db = Database.Open(":memory:");
        db.Execute($"PRAGMA encoding='{encoding}';CREATE TABLE t(a,b);INSERT INTO t VALUES('é😀','one'),('next','two')");
        var retained = new List<SqlValue>(); bool cancel = false;
        using var registration = db.RegisterScalar("capture", 2, (context, arguments) =>
        {
            var first = arguments[0].OwnedCopy();
            Assert.That(context.Database.Query("SELECT 42")[0][0].Integer, Is.EqualTo(42));
            Assert.That(arguments[0].GetText(), Is.EqualTo(first.GetText()));
            retained.Add(first);
            if (cancel) throw new OperationCanceledException();
            context.SetResult(arguments[0]);
        });
        foreach (string projection in new[] { "capture(a,b)", "capture(b,a)", "capture(a||'!',b)" })
        {
            using var statement = db.Prepare("SELECT " + projection + " FROM t").Statement!;
            for (int repeat = 0; repeat < 2; repeat++)
            {
                Assert.That(statement.Step(), Is.EqualTo(ResultCode.Row)); var first = statement.CopyValue(0);
                Assert.That(statement.Step(), Is.EqualTo(ResultCode.Row));
                Assert.That(statement.Step(), Is.EqualTo(ResultCode.Done)); statement.Reset();
                Assert.That(first.GetText(), Is.EqualTo(projection == "capture(b,a)" ? "one" : projection.Contains("||") ? "é😀!" : "é😀"));
            }
            cancel = true; Assert.That(statement.Step(), Is.EqualTo(ResultCode.Interrupt)); statement.Reset(); cancel = false;
            Assert.That(statement.Step(), Is.EqualTo(ResultCode.Row));
        }
        Assert.That(retained[0].GetText(), Is.EqualTo("é😀"));
    }
}
