using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Sql;
using PumaDB.Values;

namespace PumaDB.Tests;

[TestFixture]
public sealed class SqlSemanticTests
{
    [Test]
    public void SchemaLookupKeepsUnicodeCaseDistinctWhileFoldingAscii()
    {
        using var db = Database.Open(":memory:"); using var native = new PumaDB.Tests.Native.NativeDatabase();
        string[] endings = ["é", "É", "i", "İ", "ı", "k", "K", "s", "ſ", "σ", "Σ", "ς", "😀"];
        for (int i = 0; i < endings.Length; i++)
        {
            string suffix = endings[i];
            string setup = $"CREATE TABLE \"identifier_with_shared_prefix_{suffix}\"(\"value_{suffix}\" INTEGER);" +
                $"INSERT INTO \"identifier_with_shared_prefix_{suffix}\" VALUES({i});";
            db.Execute(setup); native.Execute(setup);
        }
        foreach (string suffix in endings)
        {
            string sql = $"SELECT \"VALUE_{suffix}\" FROM \"IDENTIFIER_WITH_SHARED_PREFIX_{suffix}\"";
            SqlEngineTests.AssertRows(native.Query(sql).Rows, db.Query(sql));
        }
    }

    [TestCase(15), TestCase(16), TestCase(17), TestCase(40)]
    public void LazyProjectionAliasesKeepFirstDuplicateAndSourceColumnPrecedence(int width)
    {
        using var db = Database.Open(":memory:"); using var native = new PumaDB.Tests.Native.NativeDatabase();
        const string setup = "CREATE TABLE t(a); INSERT INTO t VALUES(1),(2),(3);";
        db.Execute(setup); native.Execute(setup);
        string columns = string.Join(',', Enumerable.Range(0, width).Select(i => $"a+{i} AS c{i}"));
        foreach (string sql in new[]
        {
            $"SELECT {columns},a+10 AS duplicate,a+20 AS DUPLICATE FROM t WHERE duplicate=12 AND c{width-1}={width+1} ORDER BY c0",
            $"SELECT {columns},a+100 AS a FROM t WHERE a=2 ORDER BY c0",
        }) SqlEngineTests.AssertRows(native.Query(sql).Rows, db.Query(sql));
    }

    [Test]
    public void ScopesResolveAmbiguityAliasesCorrelationAndMetadata()
    {
        var outer=new SqlNameScope();outer.Add(new("main","parent",null,"outerValue",0,Affinity.Integer,BuiltinCollation.NoCase));
        var inner=new SqlNameScope(outer);inner.Add(new("main","t","x","a",0,Affinity.Text));inner.Add(new("main","u","y","a",0,Affinity.Real));
        Assert.Multiple(()=>
        {
            Assert.That(inner.Resolve(new NameExpression(["x","a"])).Column.Affinity,Is.EqualTo(Affinity.Text));
            Assert.That(inner.Resolve(new NameExpression(["outerValue"])).CorrelationDepth,Is.EqualTo(1));
            Assert.That(inner.Describe(new CollateExpression(new NameExpression(["x","a"]),"RTRIM")).ExplicitCollation,Is.True);
            Assert.That(inner.Describe(new UnaryExpression("+",new NameExpression(["x","a"]))).Affinity,Is.Null);
            Assert.Throws<SqlParseException>(()=>inner.Resolve(new NameExpression(["a"])));
            Assert.Throws<SqlParseException>(()=>inner.Resolve(new NameExpression(["t","a"])));
        });
    }
    [TestCase("SELECT missing FROM t")]
    [TestCase("SELECT a FROM t x JOIN t y ON x.a=y.a")]
    [TestCase("SELECT t.a FROM t x")]
    [TestCase("SELECT a COLLATE does_not_exist FROM t")]
    [TestCase("INSERT INTO t(missing) VALUES(1)")]
    [TestCase("UPDATE t SET missing=1")]
    public void InvalidObjectResolutionFailsDuringPrepare(string sql)
    {
        using var db=Database.Open(":memory:");db.Execute("CREATE TABLE t(a)");
        var result=db.Prepare(sql);Assert.That(result.Code,Is.Not.EqualTo(ResultCode.Ok),sql);Assert.That(result.Statement,Is.Null);
    }
    [Test]
    public void ProjectionAliasesAndCorrelatedNamesAreBound()
    {
        using var db=Database.Open(":memory:");db.Execute("CREATE TABLE t(a);INSERT INTO t VALUES(1),(2)");
        var rows=db.Query("SELECT a+1 AS b,(SELECT a+10) AS c FROM t WHERE b>2 ORDER BY b");
        Assert.That(rows.Count,Is.EqualTo(1));Assert.That(rows[0][0].Integer,Is.EqualTo(3));Assert.That(rows[0][1].Integer,Is.EqualTo(12));
    }
    [Test]
    public void ReadAuthorizationIgnoreRewritesNamedAndStarColumnsAtPrepare()
    {
        bool ignore=false;var calls=new List<AuthorizationRequest>();
        using var db=Database.Open(":memory:",new(){Authorizer=request=>{calls.Add(request);return ignore && request.Action=="READ" && request.Column=="secret"?AuthorizationResult.Ignore:AuthorizationResult.Allow;}});
        db.Execute("CREATE TABLE t(a,secret);INSERT INTO t VALUES(1,'hidden')");ignore=true;calls.Clear();
        var prepared=db.Prepare("SELECT * FROM t");Assert.That(prepared.Code,Is.EqualTo(ResultCode.Ok));
        Assert.That(calls.Any(c=>c.Action=="READ" && c.Column=="secret"),Is.True);
        using var statement=prepared.Statement!;Assert.That(statement.Step(),Is.EqualTo(ResultCode.Row));Assert.That(statement.CopyValue(1).Type,Is.EqualTo(StorageClass.Null));
    }
    [Test]
    public void FunctionsInsideDefaultExpressionsAreAuthorizedDuringInsertPrepare()
    {
        bool deny=false;
        using var db=Database.Open(":memory:",new(){Authorizer=request=>deny && request.Action=="FUNCTION" && request.Column=="abs"?AuthorizationResult.Deny:AuthorizationResult.Allow});
        db.Execute("CREATE TABLE t(a DEFAULT(abs(-2)))");deny=true;
        var result=db.Prepare("INSERT INTO t DEFAULT VALUES");Assert.That(result.Code,Is.Not.EqualTo(ResultCode.Ok));Assert.That(result.Statement,Is.Null);
        Assert.That(db.Query("SELECT count(*) FROM t")[0][0].Integer,Is.Zero);
    }
    [Test]
    public void ParameterAndExpressionLimitsApplyBeforeExecution()
    {
        using var db=Database.Open(":memory:");db.Limits.Set(LimitCategory.VariableNumber,2);
        Assert.That(db.Prepare("SELECT ?3").Code,Is.EqualTo(ResultCode.Error));
        db.Limits.Set(LimitCategory.ExpressionDepth,3);
        Assert.That(db.Prepare("SELECT 1+(2+(3+(4+5)))").Code,Is.EqualTo(ResultCode.Error));
    }
    [Test]
    public void TriggerStepAndManagedProgramLimitsApplyBeforeExecution()
    {
        using var db=Database.Open(":memory:");db.Execute("CREATE TABLE t(a)");
        db.Limits.Set(LimitCategory.TriggerSteps,1);
        var tooMany=db.Prepare("CREATE TRIGGER tr AFTER INSERT ON t BEGIN SELECT 1;SELECT 2;END");
        Assert.That(tooMany.Code,Is.EqualTo(ResultCode.Error));Assert.That(tooMany.Statement,Is.Null);
        using(var one=db.Prepare("CREATE TRIGGER tr AFTER INSERT ON t BEGIN SELECT 1;END").Statement)
            Assert.That(one,Is.Not.Null);
        db.Limits.Set(LimitCategory.VdbeOperations,9);
        Assert.That(db.Prepare("SELECT 1").Code,Is.EqualTo(ResultCode.NoMemory));
        db.Limits.Set(LimitCategory.VdbeOperations,10);
        using var permitted=db.Prepare("SELECT 1").Statement;Assert.That(permitted,Is.Not.Null);
    }
    [TestCase("CREATE TABLE q(a DEFAULT(?1))")]
    [TestCase("CREATE TABLE q(a DEFAULT((SELECT 1)))")]
    [TestCase("CREATE TABLE q(a,b GENERATED ALWAYS AS(random()))")]
    [TestCase("CREATE TABLE q(a,b GENERATED ALWAYS AS(sum(a)))")]
    [TestCase("CREATE TABLE q(a,b GENERATED ALWAYS AS((SELECT 1)))")]
    [TestCase("CREATE TABLE q(a,b GENERATED ALWAYS AS(rowid+1))")]
    [TestCase("CREATE TABLE q(a CHECK(a>?1))")]
    [TestCase("CREATE TABLE q(a CHECK(a>(SELECT 1)))")]
    [TestCase("CREATE INDEX ix ON t(random())")]
    [TestCase("CREATE INDEX ix ON t(rowid)")]
    [TestCase("CREATE INDEX ix ON t(missing+1)")]
    [TestCase("CREATE INDEX ix ON t(a) WHERE random()>0")]
    [TestCase("CREATE INDEX ix ON t(a) WHERE a>?1")]
    [TestCase("SELECT missing_function(1)")]
    [TestCase("SELECT abs(1,2)")]
    public void SchemaExpressionRestrictionsMatchNativePrepare(string sql)
    {
        using var db=Database.Open(":memory:");using var native=new PumaDB.Tests.Native.NativeDatabase();
        db.Execute("CREATE TABLE t(a)");native.Execute("CREATE TABLE t(a)");
        var expected=native.InspectPrepare(sql);Assert.That(expected.Code,Is.Not.Zero,sql);
        var actual=db.Prepare(sql);actual.Statement?.Dispose();Assert.That(actual.Code,Is.EqualTo(ResultCode.Error),sql);
    }

    [TestCase("CREATE VIEW v AS SELECT * FROM v")]
    [TestCase("CREATE VIEW v AS SELECT * FROM u;CREATE VIEW u AS SELECT * FROM v")]
    public void CircularViewsFailPrepareWithoutPoisoningTheConnection(string ddl)
    {
        using var db=Database.Open(":memory:");db.Execute(ddl);
        for(int i=0;i<2;i++)
        {
            var prepare=db.Prepare("SELECT * FROM v");prepare.Statement?.Dispose();
            Assert.That(prepare.Code,Is.EqualTo(ResultCode.Error));Assert.That(db.LastError?.Message,Does.Contain("circularly defined"));
            Assert.That(db.Query("SELECT 1")[0][0].Integer,Is.EqualTo(1));
        }
        db.Execute("DROP VIEW v;CREATE VIEW v AS SELECT 7 AS x");
        Assert.That(db.Query("SELECT x FROM v")[0][0].Integer,Is.EqualTo(7));
    }

    [Test]
    public void PersistentViewsBindTheirOwnSchemaAndPreserveColumnAffinity()
    {
        using var db=Database.Open(":memory:");
        db.Execute("CREATE TABLE t(a INTEGER,b TEXT COLLATE NOCASE);INSERT INTO t VALUES(1,'A');CREATE VIEW v AS SELECT a,b FROM t;CREATE TEMP TABLE t(a,b);INSERT INTO temp.t VALUES(99,'Z')");
        var main=db.Query("SELECT a,a='1',b='a' FROM v")[0];
        Assert.Multiple(()=>{Assert.That(main[0].Integer,Is.EqualTo(1));Assert.That(main[1].Integer,Is.EqualTo(1));Assert.That(main[2].Integer,Is.EqualTo(1));});
        db.Execute("ATTACH ':memory:' AS aux;CREATE TABLE aux.t(a INTEGER);INSERT INTO aux.t VALUES(7);CREATE VIEW aux.v AS SELECT a FROM t");
        Assert.That(db.Query("SELECT a,a='7' FROM aux.v")[0].Select(v=>v.Integer),Is.EqualTo(new long[]{7,1}));
        db.Execute("CREATE TEMP VIEW tv AS SELECT a FROM t");Assert.That(db.Query("SELECT a FROM tv")[0][0].Integer,Is.EqualTo(99));
        db.Execute("DROP TABLE temp.t");Assert.That(db.Query("SELECT a FROM tv")[0][0].Integer,Is.EqualTo(1));
    }

}
