using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Tests.Native;
using PumaDB.Values;

namespace PumaDB.Tests;

public sealed class M21PreparationTests
{
    private const string Setup = "CREATE TABLE t(Id INTEGER PRIMARY KEY, Value TEXT COLLATE NOCASE,k INT);" +
        "INSERT INTO t VALUES(1,'Alpha',10),(2,'beta',20);CREATE INDEX ix ON t(Value,k);" +
        "CREATE TABLE u(Id INTEGER PRIMARY KEY,Value TEXT,k INT);INSERT INTO u VALUES(2,'other',20),(3,'third',30);";

    [TestCase("SELECT a.id,a.value,a.rowid FROM t a")]
    [TestCase("SELECT Id,Value FROM t FULL JOIN u USING(Id,Value)")]
    [TestCase("SELECT x.Id,x.Value FROM (t JOIN u USING(Id,Value)) AS x")]
    [TestCase("WITH c AS(SELECT Id,Value FROM t) SELECT a.Id,a.Value FROM c a")]
    [TestCase("SELECT a.Id,(SELECT b.Value FROM u b WHERE b.Id=a.Id) FROM t a")]
    [TestCase("SELECT Value AS declaredAlias,Id FROM t UNION ALL SELECT Value,Id FROM u")]
    [TestCase("SELECT Id,Value,sum(k) OVER(ORDER BY Id) FROM t")]
    public void ResolvedDeclarationLabelsAndRowsMatchNativeAcrossSchemaChanges(string sql)
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeDatabase();
        db.Execute(Setup);
        native.Execute(Setup);
        for (int pass = 0; pass < 2; pass++)
        {
            var expected = native.InspectPrepare(sql);
            var prepared = db.Prepare(sql);
            using var statement = prepared.Statement;
            Assert.That((int)prepared.Code, Is.EqualTo(expected.Code), sql);
            Assert.That(statement, Is.Not.Null);
            Assert.That(Enumerable.Range(0, statement!.ColumnCount).Select(statement.GetColumnName), Is.EqualTo(expected.Columns));
            SqlEngineTests.AssertRows(native.Query(sql).Rows, Read(statement));
            const string change = "ALTER TABLE t ADD COLUMN extra TEXT;CREATE INDEX additional ON t(k);ANALYZE;";
            if (pass == 0) { db.Execute(change); native.Execute(change); }
        }
    }

    [Test]
    public void IndexMembershipFollowsSchemaGenerationsAndIndependentBindings()
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeDatabase();
        db.Execute(Setup);
        native.Execute(Setup);
        const string sql = "SELECT a.Id,a.Value FROM t a WHERE a.Value>=?1 ORDER BY a.Value,a.Id";
        using var first = db.Prepare(sql).Statement!;
        using var second = db.Prepare(sql).Statement!;
        foreach (string change in new[] { "", "DROP INDEX ix;CREATE INDEX ix2 ON t(Value DESC);",
            "ANALYZE;", "DROP INDEX ix2;CREATE INDEX ix ON t(Value) WHERE k>0;",
            "ATTACH ':memory:' AS aux;CREATE TABLE aux.t(Id INTEGER PRIMARY KEY,Value TEXT,k INT);CREATE INDEX aux.ix ON t(Value);",
            "DETACH aux;", "DROP INDEX ix;CREATE INDEX ix ON t(k,Value);" })
        {
            if (change.Length != 0) { db.Execute(change); native.Execute(change); }
            foreach (var (statement, value) in new[] { (first, "a"), (second, "b") })
            {
                statement.BindText(1, value);
                SqlEngineTests.AssertRows(native.Query(sql, NativeValue.From(value)).Rows, Read(statement));
                statement.Reset();
            }
        }
        Assert.That(first.GetStatus(StatementStatus.Reprepares), Is.GreaterThan(0));
        Assert.That(second.GetStatus(StatementStatus.Reprepares), Is.GreaterThan(0));
    }

    [Test]
    public void CatalogFactsDoNotCacheAuthorizerDecisionsOrTriggerBindings()
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeDatabase();
        const string trigger = "CREATE TABLE audit(v);CREATE TRIGGER tr AFTER UPDATE OF Value ON t BEGIN " +
            "INSERT INTO audit SELECT Value FROM t WHERE Id=new.Id;END;";
        db.Execute(Setup + trigger);
        native.Execute(Setup + trigger);
        const string sql = "SELECT Value,Id FROM t WHERE Value>='a' ORDER BY Id";
        foreach (int decision in new[] { 0, 2, 1, 0 })
        {
            db.SetAuthorizer(request => request.Action == "READ" && request.Column == "Value"
                ? (AuthorizationResult)decision : AuthorizationResult.Allow);
            var expected = native.QueryAuthorizing(sql, (action, _, column) => action == 20 && column == "Value" ? decision : 0);
            var prepared = db.Prepare(sql);
            using var statement = prepared.Statement;
            if (expected.ResultCode != 0) Assert.That((int)prepared.Code, Is.EqualTo(expected.ExtendedCode));
            else SqlEngineTests.AssertRows(expected.Rows, Read(statement!));
        }
        db.SetAuthorizer(null);
        const string update = "UPDATE t SET Value=Value||'!' WHERE Id=2;";
        db.Execute(update);
        native.Execute(update);
        SqlEngineTests.AssertRows(native.Query("SELECT v FROM audit").Rows, db.Query("SELECT v FROM audit"));
    }

    private static List<SqlValue[]> Read(Statement statement)
    {
        List<SqlValue[]> rows = [];
        ResultCode code;
        while ((code = statement.Step()) == ResultCode.Row)
            rows.Add(Enumerable.Range(0, statement.ColumnCount).Select(statement.CopyValue).ToArray());
        Assert.That(code, Is.EqualTo(ResultCode.Done));
        return rows;
    }
}
