using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Schema;
using PumaDB.Sql;
using PumaDB.Values;
using PumaDB.Vm;

namespace PumaDB.Tests;

[TestFixture]
public sealed class SchemaPreparationOptimizationTests
{
    [TestCase("SELECT value FROM absent")]
    [TestCase("SELECT * FROM absent")]
    [TestCase("SELECT value FROM t")]
    [TestCase("SELECT * FROM t")]
    public void SelectAuthorizationPrecedesSourceResolutionLikeNative(string sql)
    {
        using var native = new Native.NativeDatabase();
        using var db = Database.Open(":memory:", new()
        {
            Authorizer = request => request.Action == "SELECT" ? AuthorizationResult.Deny : AuthorizationResult.Allow
        });
        native.Execute("CREATE TABLE t(value)"); db.Execute("CREATE TABLE t(value)");
        Assert.That((int)db.Prepare(sql).Code, Is.EqualTo(native.InspectPrepareDenyingSelect(sql).Code));
    }

    [Test]
    public void SharedSchemaTokenRangesPreserveUnicodeNestedExpressionsAndQuotedCommas()
    {
        const string sql = "CREATE TABLE \"café表\" (\"clé\" INTEGER PRIMARY KEY, \"label,λ\" TEXT DEFAULT ('déjà,日'||substr('abc',1,2)), n INT CHECK(n IN(1,2,3)), g TEXT AS(printf('%s,%s',\"label,λ\",n)) STORED, UNIQUE(\"label,λ\" COLLATE NOCASE,n DESC))";
        TableDefinition table = TableDefinition.Parse(sql);
        Assert.Multiple(() =>
        {
            Assert.That(table.Name, Is.EqualTo("café表"));
            Assert.That(table.Columns.Select(column => column.Name), Is.EqualTo(new[] { "clé", "label,λ", "n", "g" }));
            Assert.That(table.Columns[1].DefaultSql, Is.EqualTo("'déjà,日'||substr('abc',1,2)"));
            Assert.That(table.Checks[0].ExpressionSql, Is.EqualTo("n IN(1,2,3)"));
            Assert.That(table.Columns[3].GeneratedSql, Is.EqualTo("printf('%s,%s',\"label,λ\",n)"));
            Assert.That(table.UniqueConstraints[0].Columns[0].ColumnName, Is.EqualTo("label,λ"));
            Assert.That(table.UniqueConstraints[0].Columns[0].Collation, Is.EqualTo("NOCASE"));
            Assert.That(table.UniqueConstraints[0].Columns[1].Descending, Is.True);
        });
        IndexDefinition index = IndexDefinition.Parse("CREATE INDEX \"λix\" ON \"café表\" (substr(\"label,λ\",1,2) COLLATE NOCASE DESC,n) WHERE n IN(1,2)");
        Assert.That(index.Terms[0].ExpressionSql, Is.EqualTo("substr(\"label,λ\",1,2)"));
        Assert.That(index.WhereSql, Is.EqualTo("n IN(1,2)"));
        TriggerDefinition trigger = TriggerDefinition.Parse("CREATE TRIGGER \"λtr\" AFTER INSERT ON \"café表\" BEGIN UPDATE \"café表\" SET n=1 WHERE \"clé\"=new.\"clé\"; SELECT '日,λ'; END");
        Assert.That(trigger.Statements, Is.EqualTo(new[] { "UPDATE \"café表\" SET n=1 WHERE \"clé\"=new.\"clé\"", "SELECT '日,λ'" }));
    }

    [Test]
    public void AutomaticIndexReuseStaysWithinOneCatalogAndKeepsDistinctRootBindings()
    {
        using var db = Database.Open(":memory:");
        db.Execute("CREATE TABLE t(a TEXT COLLATE NOCASE UNIQUE,b INT UNIQUE,c TEXT,PRIMARY KEY(c),UNIQUE(a,b));CREATE TABLE w(a INT,b TEXT UNIQUE,c TEXT UNIQUE,PRIMARY KEY(a,b)) WITHOUT ROWID");
        var tree = db.Schemas["main"].Tree;
        SchemaCatalog first = SchemaCatalog.Load(tree), second = SchemaCatalog.Load(tree);
        Assert.That(first.Indexes.Count, Is.EqualTo(6));
        Assert.That(first.Indexes.Values.Select(index => index.RootPage).Distinct().Count(), Is.EqualTo(6));
        Assert.That(first.Indexes["sqlite_autoindex_t_1"].Terms[0].Collation, Is.EqualTo("NOCASE"));
        foreach (SchemaEntry entry in first.Entries.Where(entry => entry.Type == "index"))
        {
            Assert.That(first.Indexes[entry.Name].RootPage, Is.EqualTo(entry.RootPage));
            Assert.That(first.Indexes[entry.Name], Is.Not.SameAs(second.Indexes[entry.Name]));
        }
        first.Indexes["sqlite_autoindex_t_1"].RootPage = 0;
        Assert.That(second.Indexes["sqlite_autoindex_t_1"].RootPage, Is.Not.Zero);
    }

    [Test]
    public void ReusingUnchangedSyntaxStillAuthorizesEveryPrepareAndDoesNotRetainIgnoreRewrites()
    {
        bool ignore = false, denyFunction = false;
        var requests = new List<AuthorizationRequest>();
        using var db = Database.Open(":memory:", new()
        {
            Authorizer = request =>
            {
                requests.Add(request);
                if (denyFunction && request.Action == "FUNCTION") return AuthorizationResult.Deny;
                return ignore && request.Action == "READ" && request.Column == "secret" ? AuthorizationResult.Ignore : AuthorizationResult.Allow;
            },
        });
        db.Execute("CREATE TABLE t(secret)");
        const string sql = "SELECT -secret+1,CAST(secret AS TEXT),secret COLLATE NOCASE,secret BETWEEN 1 AND 2,secret IN(1,2),CASE secret WHEN 1 THEN secret ELSE 0 END,secret LIKE 'a%' ESCAPE '!', (secret,1)=(1,2),abs(secret),EXISTS(SELECT secret) FROM t";
        var tokens = new CommandTokens(SqlParser.Parse(sql).Tokens);
        var raw = new SelectCommand(SqlCompiler.Select(ref tokens));
        requests.Clear();
        var allowed = (SelectCommand)SqlSemanticValidator.Validate(db, raw);
        AuthorizationRequest[] expected = requests.ToArray();
        for (int i = 0; i < raw.Plan.Columns.Length; i++)
            Assert.That(allowed.Plan.Columns[i], Is.SameAs(raw.Plan.Columns[i]));

        ignore = true; requests.Clear();
        var ignored = (SelectCommand)SqlSemanticValidator.Validate(db, raw);
        Assert.That(requests, Is.EqualTo(expected));
        var changed = (BinaryExpression)ignored.Plan.Columns[0];
        Assert.That(((UnaryExpression)changed.Left).Operand, Is.TypeOf<LiteralExpression>());
        Assert.That(((UnaryExpression)((BinaryExpression)raw.Plan.Columns[0]).Left).Operand, Is.TypeOf<NameExpression>());
        var subquery = ((ExistsExpression)ignored.Plan.Columns[^1]).Query;
        Assert.That(SqlSemanticValidator.TryGetQuery(subquery, out SelectPlan? ignoredQuery), Is.True);
        Assert.That(ignoredQuery!.Columns[0], Is.TypeOf<LiteralExpression>());

        ignore = false; requests.Clear();
        var allowedAgain = (SelectCommand)SqlSemanticValidator.Validate(db, raw);
        Assert.That(requests, Is.EqualTo(expected));
        for (int i = 0; i < raw.Plan.Columns.Length; i++)
            Assert.That(allowedAgain.Plan.Columns[i], Is.SameAs(raw.Plan.Columns[i]));
        Assert.That(SqlSemanticValidator.TryGetQuery(subquery, out SelectPlan? allowedQuery), Is.True);
        Assert.That(allowedQuery!.Columns[0], Is.TypeOf<NameExpression>());

        denyFunction = true;
        Assert.That(Assert.Throws<EngineException>(() => SqlSemanticValidator.Validate(db, raw))!.Code, Is.EqualTo(ResultCode.Error));
        denyFunction = false; db.Limits.Set(LimitCategory.ExpressionDepth, 1);
        Assert.That(Assert.Throws<EngineException>(() => SqlSemanticValidator.Validate(db, raw))!.Code, Is.EqualTo(ResultCode.Error));
    }
}
