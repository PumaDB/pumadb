using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Tests.Native;
using PumaDB.Values;

namespace PumaDB.Tests;

public sealed class M18PlanningTests
{
    private const string Setup = "CREATE TABLE t(id INTEGER PRIMARY KEY,k INT,j TEXT);" +
        "INSERT INTO t VALUES(1,10,'[1,2]'),(2,20,'[]'),(3,NULL,'[3]');";

    [TestCase("SELECT min(k),max(k),count(*),sum(k),avg(k),total(k) FROM t")]
    [TestCase("SELECT min(k,15),max(k,15),abs(k) FROM t ORDER BY id")]
    [TestCase("SELECT id,sum(k) OVER(ORDER BY id),min(k) OVER(ORDER BY id ROWS 1 PRECEDING) FROM t")]
    [TestCase("SELECT id,(SELECT sum(t.k) FROM (SELECT 1)) FROM t")]
    [TestCase("SELECT count(*) FROM t HAVING abs(sum(k))>0")]
    [TestCase("SELECT median(k) FILTER(WHERE id>1),percentile_cont(k,.25) FROM t")]
    [TestCase("SELECT sum(min(k,15)) FROM t")]
    [TestCase("SELECT sum(max(k)) FROM t")]
    [TestCase("SELECT abs(k) FILTER(WHERE k>0) FROM t")]
    [TestCase("SELECT row_number() FROM t")]
    [TestCase("SELECT sum(k) FROM t WHERE sum(k)>0")]
    [TestCase("SELECT min(k,15) FROM t HAVING count(*)>0")]
    public void FunctionKindsAndErrorsMatchNative(string sql)
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeDatabase();
        db.Execute(Setup);
        native.Execute(Setup);
        Compare(db, native, sql);
    }

    [TestCase("SELECT t.id,e.value FROM json_each(substr(t.j,1)) e,t ORDER BY t.id,e.key")]
    [TestCase("SELECT t.id,e.value FROM t LEFT JOIN json_each(CASE WHEN k IS NULL THEN '[]' ELSE t.j END) e ON e.value>1 ORDER BY t.id,e.key")]
    [TestCase("SELECT t.id,e.value,f.value FROM t,json_each(t.j) e,json_each(json_array(e.value,t.k)) f ORDER BY t.id,e.key,f.key")]
    [TestCase("SELECT t.id,(SELECT sum(e.value) FROM json_each(t.j) e WHERE e.value>t.id) FROM t ORDER BY t.id")]
    [TestCase("SELECT e.value FROM json_each(substr(t.j,1)) e CROSS JOIN t")]
    public void VirtualDependenciesAndNullExtensionSurviveReprepare(string sql)
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeDatabase();
        db.Execute(Setup);
        native.Execute(Setup);
        Compare(db, native, sql);
        const string change = "CREATE INDEX tk ON t(k);UPDATE t SET j='[8,9]' WHERE id=2";
        db.Execute(change);
        native.Execute(change);
        Compare(db, native, sql);
    }

    [TestCase("SELECT id FROM t WHERE j LIKE ?1 ORDER BY id")]
    [TestCase("SELECT a.id,b.id FROM t a LEFT JOIN t b ON b.j LIKE ?1 AND a.id=b.id ORDER BY a.id")]
    [TestCase("SELECT x.id FROM (SELECT id,j FROM t WHERE j LIKE ?1) x,t u WHERE x.id=u.id ORDER BY x.id")]
    [TestCase("SELECT id,(SELECT count(*) FROM t b WHERE b.j LIKE ?1 AND b.id<=a.id) FROM t a ORDER BY id")]
    [TestCase("SELECT id FROM t WHERE j LIKE ?1 UNION ALL SELECT id FROM t WHERE j LIKE ?1")]
    [TestCase("WITH c AS MATERIALIZED(SELECT id,j FROM t ORDER BY j LIKE ?1,id) SELECT id FROM c")]
    public void ParameterSensitiveFactsSurviveAliasesFlatteningAndOuterScopes(string sql)
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeDatabase();
        db.Execute(Setup + "CREATE INDEX tj ON t(j COLLATE NOCASE)");
        native.Execute(Setup + "CREATE INDEX tj ON t(j COLLATE NOCASE)");
        using var statement = db.Prepare(sql).Statement!;
        foreach (string pattern in new[] { "[1%", "[3%", "%", "missing%", "[%" })
        {
            statement.BindText(1, pattern);
            var rows = new List<SqlValue[]>();
            ResultCode code;
            while ((code = statement.Step()) == ResultCode.Row)
                rows.Add(Enumerable.Range(0, statement.ColumnCount).Select(statement.CopyValue).ToArray());
            Assert.That(code, Is.EqualTo(ResultCode.Done));
            SqlEngineTests.AssertRows(native.Query(sql, NativeValue.From(pattern)).Rows, rows);
            statement.Reset();
            statement.ClearBindings();
        }
        Assert.That(statement.GetStatus(StatementStatus.Reprepares), Is.GreaterThanOrEqualTo(4));
    }

    internal static void Compare(Database db, NativeDatabase native, string sql)
    {
        var expected = native.Query(sql);
        var result = db.Prepare(sql);
        using var statement = result.Statement;
        if (statement is null)
        {
            Assert.That((int)result.Code, Is.EqualTo(expected.ExtendedCode), sql);
            return;
        }
        for (int pass = 0; pass < 2; pass++)
        {
            var rows = new List<SqlValue[]>();
            ResultCode code;
            while ((code = statement.Step()) == ResultCode.Row)
                rows.Add(Enumerable.Range(0, statement.ColumnCount).Select(statement.CopyValue).ToArray());
            Assert.That((int)code, Is.EqualTo(expected.ExtendedCode == 0 ? 101 : expected.ExtendedCode), sql);
            if (expected.ExtendedCode == 0) SqlEngineTests.AssertRows(expected.Rows, rows);
            statement.Reset();
        }
    }
}
