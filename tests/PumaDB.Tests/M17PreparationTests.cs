using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Tests.Native;
using PumaDB.Values;

namespace PumaDB.Tests;

public sealed class M17PreparationTests
{
    private const string Setup="CREATE TABLE t(id INTEGER PRIMARY KEY,k INT,j TEXT);INSERT INTO t VALUES(1,10,'[1,2]'),(2,20,'[3]');"+
        "CREATE TABLE u(id INTEGER PRIMARY KEY,k INT);INSERT INTO u VALUES(1,10),(3,30);";

    [TestCase("SELECT a.id,e.value FROM t a,json_each(a.j) e ORDER BY a.id,e.key")]
    [TestCase("SELECT a.id,e.value+1,e.value+2,e.value+3,e.value+4,e.value+5,e.value+6 FROM t a,json_each(a.j) e ORDER BY a.id,e.key")]
    [TestCase("WITH a AS(SELECT id FROM t),b AS(SELECT id FROM a),c AS(SELECT id FROM b),d AS(SELECT id FROM c),e AS(SELECT id FROM d) SELECT id,(SELECT max(id) FROM t) FROM e ORDER BY id")]
    [TestCase("SELECT a.id,(SELECT b.k FROM t b WHERE b.id=a.id) FROM t a ORDER BY a.id")]
    [TestCase("SELECT id,k FROM t FULL JOIN u USING(id,k) ORDER BY id")]
    [TestCase("WITH c AS(SELECT id,k FROM t) SELECT a.id,sum(a.k) OVER w FROM c a JOIN c b ON a.id=b.id WINDOW w AS(ORDER BY a.id) ORDER BY a.id")]
    [TestCase("WITH c AS(SELECT id FROM t) SELECT a.id,(WITH c AS(SELECT id FROM u) SELECT max(id) FROM c WHERE id>=a.id) FROM c a ORDER BY a.id")]
    [TestCase("SELECT id FROM t a JOIN u b ON a.id=b.id")]
    [TestCase("SELECT e.value FROM json_each(a.j) e CROSS JOIN t a")]
    [TestCase("SELECT a.id,e.value FROM json_each(a.j) e,t a ORDER BY a.id,e.key")]
    [TestCase("SELECT a.id,e.value FROM json_each(substr(a.j,1)) e,t a ORDER BY a.id,e.key")]
    [TestCase("SELECT a.id,e.value,f.value FROM json_each(a.j) e,t a,json_each(a.j) f WHERE e.key=f.key ORDER BY a.id,e.key")]
    [TestCase("SELECT a.id FROM t a LEFT JOIN u b ON c.id=a.id JOIN t c ON c.id=b.id")]
    [TestCase("SELECT abs((id,k)) FROM t")]
    [TestCase("SELECT CASE WHEN id=1 THEN (id,k) ELSE 0 END FROM t")]
    [TestCase("SELECT abs(k) AS value FROM t WHERE sum(value)>0")]
    [TestCase("SELECT abs(k) FROM t a JOIN u b ON (a.id,a.k)=b.id")]
    [TestCase("SELECT abs(sum(k)) FROM t")]
    [TestCase("SELECT abs(k) FROM t HAVING abs(k)>0")]
    [TestCase("SELECT a.k+1,abs(a.k),TRUE FROM t a ORDER BY a.id")]
    [TestCase("SELECT x.id,abs(x.v) FROM (SELECT id,k+1 AS v FROM t) x ORDER BY x.id")]
    [TestCase("SELECT a.id,(SELECT abs(a.k)+b.k FROM u b WHERE b.id=a.id) FROM t a ORDER BY a.id")]
    [TestCase("SELECT a.k,count(*),max(b.id) FROM t a LEFT JOIN u b ON b.k=a.k WHERE a.id<3 GROUP BY a.k HAVING max(b.id)>0 ORDER BY abs(a.k)")]
    [TestCase("SELECT a.id FROM t a WHERE a.k>0 ORDER BY (SELECT max(b.k) FROM u b WHERE b.id=a.id),a.id")]
    [TestCase("SELECT count(*) FROM t a LEFT JOIN u b ON b.k=a.k GROUP BY a.k HAVING sum(a.id)>0 ORDER BY max(b.id)")]
    public void RepeatedLexicalScopesMatchNative(string sql)
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        db.Execute(Setup);native.Execute(Setup);
        for(int i=0;i<3;i++)
        {
            var expected=native.Query(sql);var prepared=db.Prepare(sql);using var statement=prepared.Statement;
            if(statement is null){Assert.That((int)prepared.Code,Is.EqualTo(expected.ExtendedCode),sql);continue;}
            var rows=Read(statement,out var code);
            Assert.That((int)code,Is.EqualTo(expected.ExtendedCode==0?101:expected.ExtendedCode),sql);
            if(expected.ExtendedCode==0)SqlEngineTests.AssertRows(expected.Rows,rows);
        }
    }

    [Test]
    public void AliasMetadataIsBoundedAndReplacedWithTheSchema()
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        db.Execute(Setup);native.Execute(Setup);
        var original=db.ResolveTable(new(null,"t"));
        for(int i=0;i<40;i++)
        {
            string alias="a"+i,sql=$"SELECT {alias}.id,{alias}.k FROM t {alias} ORDER BY {alias}.id";
            SqlEngineTests.AssertRows(native.Query(sql).Rows,db.Query(sql));
            Assert.That(original.AliasSymbols!.Length,Is.LessThanOrEqualTo(67));
            Assert.That(original.AliasSymbols[0].Alias,Is.EqualTo(alias));
            Assert.That(original.AliasSymbols.All(c=>c.Binding is null && c.UnqualifiedBinding is null),Is.True);
        }
        var retained=original.AliasSymbols;
        string longAlias=new('a',65);db.Query($"SELECT {longAlias}.k FROM t {longAlias}");
        Assert.That(original.AliasSymbols,Is.SameAs(retained));
        const string change="DROP TABLE t;CREATE TABLE t(id TEXT,k TEXT);INSERT INTO t VALUES('new','schema')";
        db.Execute(change);native.Execute(change);
        const string query="SELECT a39.id,a39.k FROM t a39";
        SqlEngineTests.AssertRows(native.Query(query).Rows,db.Query(query));
        Assert.That(db.ResolveTable(new(null,"t")),Is.Not.SameAs(original));
    }

    [Test]
    public void SimultaneousPreparedAliasesOwnParametersAndResetState()
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        db.Execute(Setup);native.Execute(Setup);
        const string sql="SELECT a.id,e.value FROM t a,json_each(a.j) e WHERE a.id=?1 ORDER BY e.key";
        using var first=db.Prepare(sql).Statement!;using var second=db.Prepare(sql).Statement!;
        first.Bind(1,1L);second.Bind(1,2L);
        Assert.That(first.Step(),Is.EqualTo(ResultCode.Row));Assert.That(first.GetInt64(0),Is.EqualTo(1));
        SqlEngineTests.AssertRows(native.Query(sql,NativeValue.From(2L)).Rows,Read(second,out var done));
        Assert.That(done,Is.EqualTo(ResultCode.Done));Assert.That(first.GetInt64(0),Is.EqualTo(1));
        first.Reset();first.ClearBindings();first.Bind(1,2L);
        SqlEngineTests.AssertRows(native.Query(sql,NativeValue.From(2L)).Rows,Read(first,out done));
        Assert.That(done,Is.EqualTo(ResultCode.Done));
    }

    [TestCase("SELECT a.id,(SELECT sum(b.k) FROM t b WHERE b.id=a.id)+?1 FROM t a ORDER BY a.id")]
    [TestCase("SELECT a.id FROM t a WHERE (a.id,a.k) IN(SELECT b.id,b.k FROM t b WHERE b.id<=a.id AND b.k>=?1) ORDER BY a.id")]
    public void OwnedSubqueriesRebindAfterSchemaChangesAndKeepSeparateParameters(string sql)
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        db.Execute(Setup);native.Execute(Setup);
        using var first=db.Prepare(sql).Statement!;using var second=db.Prepare(sql).Statement!;
        for(int pass=0;pass<2;pass++)
        {
            if(pass!=0)
            {
                const string change="DROP TABLE t;CREATE TABLE t(id INTEGER PRIMARY KEY,k TEXT COLLATE NOCASE);INSERT INTO t VALUES(1,'30'),(2,'40')";
                db.Execute(change);native.Execute(change);
            }
            foreach(var (statement,value) in new[]{(first,15L),(second,25L)})
            {
                statement.Bind(1,value);
                SqlEngineTests.AssertRows(native.Query(sql,NativeValue.From(value)).Rows,Read(statement,out var code));
                Assert.That(code,Is.EqualTo(ResultCode.Done));statement.Reset();
            }
        }
        Assert.That(first.GetStatus(StatementStatus.Reprepares),Is.GreaterThan(0));
        Assert.That(second.GetStatus(StatementStatus.Reprepares),Is.GreaterThan(0));
    }

    [TestCase("a.k=b.k AND b.k=c.k AND a.k=10")]
    [TestCase("a.k=b.k AND b.k=c.k AND c.k=20")]
    [TestCase("a.k=b.k AND a.id=1 AND b.id=1 AND c.id=2")]
    [TestCase("a.k=b.k AND a.id=1 AND b.id=1 AND c.id=2 AND c.k=20 AND a.k=10")]
    public void ConstantPropagationKeepsConnectedAndUnrelatedConstraints(string predicate)
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        db.Execute(Setup);native.Execute(Setup);
        // Repeated terms exercise the bounded negative proof's general fallback.
        foreach(string extra in new[]{"",string.Concat(Enumerable.Repeat(" AND a.id=1",40))})
        {
            string sql=$"SELECT a.id,b.id,c.id FROM t a,t b,t c WHERE {predicate}{extra} ORDER BY a.id,b.id,c.id";
            SqlEngineTests.AssertRows(native.Query(sql).Rows,db.Query(sql));
        }
    }

    [TestCase(LimitCategory.Column,1,"SELECT a.id,a.k FROM t a")]
    [TestCase(LimitCategory.ExpressionDepth,1,"SELECT abs(a.k)+1 FROM t a")]
    [TestCase(LimitCategory.VariableNumber,1,"SELECT a.k+?2 FROM t a")]
    public void WarmMetadataStillHonorsChangedLimits(LimitCategory category,int limit,string sql)
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        db.Execute(Setup);native.Execute(Setup);
        using(var warm=db.Prepare(sql).Statement)Assert.That(warm,Is.Not.Null);
        int managedBefore=db.Limits.Set(category,limit),nativeBefore=native.Limit((int)category,limit);
        var expected=native.InspectPrepare(sql);var failed=db.Prepare(sql);using var failedStatement=failed.Statement;
        Assert.That(expected.Code,Is.Not.Zero);Assert.That((int)failed.Code,Is.EqualTo(expected.Code));
        db.Limits.Set(category,managedBefore);native.Limit((int)category,nativeBefore);
        var restored=db.Prepare(sql);using var statement=restored.Statement;
        Assert.That((int)restored.Code,Is.EqualTo(native.InspectPrepare(sql).Code));
        Assert.That(statement,Is.Not.Null);
    }

    [Test]
    public void CachedAliasFactsDoNotRetainAuthorizationOrReentrantBindings()
    {
        int decision=0;bool managedNested=false,nativeNested=false;Database? active=null;
        using var db=Database.Open(":memory:",new(){Authorizer=request=>
        {
            if(request.Action!="READ" || request.Column!="k")return AuthorizationResult.Allow;
            if(!managedNested)
            {
                managedNested=true;
                try{Assert.That(active!.Query("SELECT a.id FROM t a WHERE id=2")[0][0].Integer,Is.EqualTo(2));}
                finally{managedNested=false;}
            }
            return (AuthorizationResult)decision;
        }});active=db;
        using var native=new NativeDatabase();db.Execute(Setup);native.Execute(Setup);
        const string sql="SELECT abs(a.k),a.id FROM t a ORDER BY a.id";
        foreach(int next in new[]{0,2,1,0})
        {
            decision=next;
            var expected=native.QueryAuthorizing(sql,(action,table,column)=>
            {
                if(action!=20 || column!="k")return 0;
                if(!nativeNested)
                {
                    nativeNested=true;
                    try{Assert.That(native.Query("SELECT a.id FROM t a WHERE id=2").Rows[0][0].Integer,Is.EqualTo(2));}
                    finally{nativeNested=false;}
                }
                return decision;
            });
            var prepared=db.Prepare(sql);using var statement=prepared.Statement;
            if(expected.ResultCode!=0){Assert.That((int)prepared.Code,Is.EqualTo(expected.ExtendedCode));continue;}
            Assert.That(statement,Is.Not.Null);SqlEngineTests.AssertRows(expected.Rows,Read(statement!,out var code));
            Assert.That(code,Is.EqualTo(ResultCode.Done));
        }
    }

    [Test]
    public void ScalarProofsReprepareWhenRegistrationChangesFunctionKind()
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        db.Execute(Setup);native.Execute(Setup);
        const string sql="SELECT m17_kind(a.k)+?1 FROM t a ORDER BY 1";
        var expected=native.QueryAcrossFunctionKinds(sql);
        using var scalar=db.RegisterScalar("m17_kind",1,(context,args)=>context.SetResult(args[0].ToInteger()*2));
        using var statement=db.Prepare(sql).Statement!;
        statement.Bind(1,7);
        SqlEngineTests.AssertRows(expected[0],Read(statement,out var done));
        Assert.That(done,Is.EqualTo(ResultCode.Done));statement.Reset();
        using var aggregate=db.RegisterAggregate("m17_kind",1,()=>new RegistrationSum());
        SqlEngineTests.AssertRows(expected[1],Read(statement,out done));
        Assert.That(done,Is.EqualTo(ResultCode.Done));statement.Reset();
        using var replacement=db.RegisterScalar("m17_kind",1,(context,args)=>context.SetResult(args[0].ToInteger()*2));
        SqlEngineTests.AssertRows(expected[2],Read(statement,out done));
        Assert.That(done,Is.EqualTo(ResultCode.Done));statement.Reset();
        Assert.That(statement.GetStatus(StatementStatus.Reprepares),Is.EqualTo(2));
    }

    private sealed class RegistrationSum:AggregateFunction
    {
        private long _sum;
        public override void Step(FunctionContext context,ReadOnlySpan<SqlValue> args)=>_sum+=args[0].ToInteger();
        public override void Finish(FunctionContext context)=>context.SetResult(_sum);
    }

    private static List<SqlValue[]> Read(Statement statement,out ResultCode code)
    {
        List<SqlValue[]> rows=[];
        while((code=statement.Step())==ResultCode.Row)
            rows.Add(Enumerable.Range(0,statement.ColumnCount).Select(statement.CopyValue).ToArray());
        return rows;
    }
}
