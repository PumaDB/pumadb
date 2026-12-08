using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Tests.Native;
using PumaDB.Values;

namespace PumaDB.Tests;

[TestFixture, NonParallelizable]
public sealed class PreparationLifetimeTests
{
    [Test]
    public void IndexExpressionComparisonKeepsOperandsAndLiteralDelimitersDistinct()
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        const string setup="CREATE TABLE t(id INTEGER PRIMARY KEY,k TEXT,n INT,v TEXT);"+
            "INSERT INTO t VALUES(1,'%s',1,'A'),(2,'%s%s',2,'B'),(3,'%s',-1,'a');"+
            "CREATE INDEX expression_key ON t(printf(k,'a,L:Text:b'));"+
            "CREATE INDEX partial_key ON t(n) WHERE n>0 AND v='A'";
        db.Execute(setup);native.Execute(setup);
        // These printf trees have identical old comma-delimited signatures,
        // but different argument counts and results. Native compares the trees.
        foreach(string sql in new[]{
            "SELECT id FROM t WHERE printf(k,'a','b')='a' ORDER BY id",
            "SELECT id FROM t WHERE printf(k,'a,L:Text:b')='a,L:Text:b' ORDER BY id",
            "SELECT id FROM t INDEXED BY partial_key WHERE n>0 AND v='A' ORDER BY id",
            "SELECT id FROM t WHERE n<0 AND v='a' ORDER BY id",
            "SELECT id FROM t WHERE n>0 AND v='a' ORDER BY id",
            "SELECT id FROM t WHERE n>0 AND v=x'41' ORDER BY id"})
        {
            var expected=native.Query(sql);Assert.That(expected.ResultCode,Is.Zero,expected.Error);
            SqlEngineTests.AssertRows(expected.Rows,db.Query(sql));
        }
    }

    [TestCase("WITH c(v) AS (VALUES(1),(2)) SELECT v,(WITH c(v) AS (VALUES(7)) SELECT sum(v) FROM c) FROM c ORDER BY v")]
    [TestCase("WITH c(v) AS (VALUES(1),(2),(3)) SELECT v,sum(v) OVER w FROM c WINDOW w AS (ORDER BY v ROWS 1 PRECEDING) ORDER BY v")]
    [TestCase("SELECT a.k,b.k,c.k FROM a LEFT JOIN b USING(k) LEFT JOIN c USING(k) ORDER BY a.k,b.k,c.k")]
    [TestCase("SELECT k FROM a FULL JOIN b USING(k) FULL JOIN c USING(k) ORDER BY k")]
    [TestCase("SELECT a.k,j.value FROM a,json_each('[10,20]') j WHERE j.value>a.k ORDER BY a.k,j.value")]
    public void LexicalContextsRemainIndependentAcrossPreparationAndSchemaReplacement(string sql)
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        const string setup="CREATE TABLE a(k INT);CREATE TABLE b(k INT);CREATE TABLE c(k INT);"+
            "INSERT INTO a VALUES(1),(2);INSERT INTO b VALUES(2),(3);INSERT INTO c VALUES(3),(4)";
        db.Execute(setup);native.Execute(setup);
        using var statement=db.Prepare(sql).Statement!;
        var expected=native.Query(sql);Assert.That(expected.ResultCode,Is.Zero,expected.Error);
        for(int pass=0;pass<3;pass++)
        {
            // Reuse CTE/window/alias spellings with different lexical meanings.
            _=db.Query("WITH c(v) AS (VALUES(100),(200)) SELECT sum(v) OVER w FROM c WINDOW w AS (ORDER BY v DESC)");
            var invalid=db.Prepare("SELECT a.k FROM a LEFT JOIN b ON c.k=a.k JOIN c ON 1");
            using var invalidStatement=invalid.Statement;
            Assert.That(invalid.Code,Is.EqualTo(ResultCode.Error));
            if(pass!=0)db.Execute("DROP INDEX IF EXISTS ak;CREATE INDEX ak ON a(k DESC)");
            SqlEngineTests.AssertRows(expected.Rows,Read(statement));statement.Reset();
        }
        Assert.That(statement.GetStatus(StatementStatus.Reprepares),Is.GreaterThanOrEqualTo(2));
    }

    [Test]
    public void FunctionTemplatesKeepCollationsAndExecutionFramesIndependent()
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        const string setup="CREATE TABLE t(id INTEGER PRIMARY KEY,a TEXT COLLATE NOCASE,v INT);INSERT INTO t VALUES(1,'Ab',7),(2,'ab ',9)";
        db.Execute(setup);native.Execute(setup);
        foreach(string sql in new[]{
            "SELECT min(x.a,'B'),max(x.a,'B'),nullif(x.a,'AB'),lower(x.a) FROM t x",
            "SELECT nullif(x.a COLLATE RTRIM,'ab'),min(x.a COLLATE BINARY,'B'),length(x.a) FROM t x"})
            SqlEngineTests.AssertRows(native.Query(sql).Rows,db.Query(sql));
        using var function=db.RegisterScalar("app_pair",2,(context,args)=>
        {
            long a=args[0].Integer,b=args[1].Integer;
            Assert.That(context.Database.Query("SELECT length(a) FROM t WHERE id=1")[0][0].Integer,Is.EqualTo(2));
            Assert.That(args[0].Integer,Is.EqualTo(a));Assert.That(args[1].Integer,Is.EqualTo(b));
            context.SetResult(a*100+b);
        });
        const string query="SELECT app_pair(v,?1),upper(a) FROM t WHERE id=?2";
        using var first=db.Prepare(query).Statement!;using var second=db.Prepare(query).Statement!;
        for(int pass=0;pass<2;pass++)
        {
            first.Bind(1,11+pass);first.Bind(2,1);second.Bind(1,21+pass);second.Bind(2,2);
            Assert.That(first.Step(),Is.EqualTo(ResultCode.Row));Assert.That(second.Step(),Is.EqualTo(ResultCode.Row));
            Assert.That(first.GetInt64(0),Is.EqualTo(711+pass));Assert.That(second.GetInt64(0),Is.EqualTo(921+pass));
            first.Reset();second.Reset();
        }
        using var replacement=db.RegisterScalar("app_pair",2,(context,args)=>context.SetResult(args[0].Integer+args[1].Integer));
        Assert.That(first.Step(),Is.EqualTo(ResultCode.Row));Assert.That(first.GetInt64(0),Is.EqualTo(19));
        Assert.That(second.Step(),Is.EqualTo(ResultCode.Row));Assert.That(second.GetInt64(0),Is.EqualTo(31));
        Assert.That(first.GetStatus(StatementStatus.Reprepares),Is.GreaterThan(0));
        first.Reset();second.Reset();
    }

    [TestCase(false), TestCase(true)]
    public void IndexMapsAndJoinBindingsSurviveOtherPlansAndIndexReplacement(bool withoutRowid)
    {
        using var db=Database.Open(":memory:",new(){Storage=new(){CachePages=1}});
        using var native=new NativeDatabase();
        string setup="CREATE TABLE t(a TEXT COLLATE NOCASE,b INT,c INT,PRIMARY KEY(a,b DESC))"+
            (withoutRowid?" WITHOUT ROWID":"")+";CREATE INDEX tc ON t(c,a);"+
            "CREATE TABLE u(k INT,v TEXT);CREATE INDEX uk ON u(k);CREATE TABLE w(k INT);"+
            "INSERT INTO t VALUES('A',2,7),('a',1,7),('B',3,9);INSERT INTO u VALUES(7,'seven'),(9,'nine');INSERT INTO w VALUES(7),(9);";
        db.Execute(setup);native.Execute(setup);
        const string query="SELECT t.a,t.b,u.v FROM w JOIN u ON w.k=u.k JOIN t INDEXED BY tc ON t.c=u.k WHERE w.k=7 ORDER BY t.b";
        using var statement=db.Prepare(query).Statement!;
        var expected=native.Query(query).Rows;
        for(int pass=0;pass<3;pass++)
        {
            // Different source order and independent JSON argument bindings.
            _=db.Query("SELECT t.b,j.value FROM t,json_each('[10,20]') j WHERE t.c=9 ORDER BY j.key");
            if(pass!=0)db.Execute("DROP INDEX tc;CREATE INDEX tc ON t(c DESC,b,a)");
            SqlEngineTests.AssertRows(expected,Read(statement));
            statement.Reset();
        }
        Assert.That(statement.GetStatus(StatementStatus.Reprepares),Is.GreaterThanOrEqualTo(2));
        Assert.That(db.Query("PRAGMA integrity_check")[0][0].GetText(),Is.EqualTo("ok"));
    }

    [Test]
    public void VirtualArgumentMapsAreStatementOwnedAcrossReentrantPreparation()
    {
        using var db=Database.Open(":memory:");var module=new ArgumentModule();db.RegisterModule("argument_map",module);
        using var first=db.Prepare("SELECT a,b FROM argument_map WHERE a=?1 AND b=?2").Statement!;
        using var second=db.Prepare("SELECT b,a FROM argument_map WHERE b=?1 AND a=?2").Statement!;
        int prepared=module.Calls;
        for(int pass=0;pass<3;pass++)
        {
            first.Bind(1,11+pass);first.Bind(2,21+pass);
            second.Bind(1,31+pass);second.Bind(2,41+pass);
            Assert.That(first.Step(),Is.EqualTo(ResultCode.Row));
            Assert.That(second.Step(),Is.EqualTo(ResultCode.Row));
            Assert.That(new[]{first.GetInt64(0),first.GetInt64(1),second.GetInt64(0),second.GetInt64(1)},
                Is.EqualTo(new long[]{11+pass,21+pass,31+pass,41+pass}));
            Assert.That(first.Step(),Is.EqualTo(ResultCode.Done));Assert.That(second.Step(),Is.EqualTo(ResultCode.Done));
            first.Reset();second.Reset();
        }
        Assert.That(module.Calls,Is.EqualTo(prepared));
        Assert.That(module.ReentrantPreparations,Is.EqualTo(prepared));
    }

    [TestCase(-1), TestCase(1), TestCase(3), TestCase(int.MinValue), TestCase(int.MaxValue)]
    public void InvalidVirtualArgumentMapsStillFailDuringPrepare(int secondIndex)
    {
        using var db=Database.Open(":memory:");var module=new ArgumentModule{SecondIndex=secondIndex};db.RegisterModule("argument_map",module);
        var prepared=db.Prepare("SELECT a,b FROM argument_map WHERE a=1 AND b=2");
        using var statement=prepared.Statement;
        Assert.That(prepared.Code,Is.EqualTo(ResultCode.Error));Assert.That(statement,Is.Null);
    }

    private static List<SqlValue[]> Read(Statement statement)
    {
        var result=new List<SqlValue[]>();ResultCode code;
        while((code=statement.Step())==ResultCode.Row)
        {var row=new SqlValue[statement.ColumnCount];for(int i=0;i<row.Length;i++)row[i]=statement.GetValue(i);result.Add(row);}
        Assert.That(code,Is.EqualTo(ResultCode.Done));return result;
    }

    private sealed class ArgumentModule:VirtualTableModule
    {
        internal int Calls,ReentrantPreparations;
        internal int SecondIndex=2;
        public override bool EponymousOnly=>true;
        public override VirtualTable Connect(VirtualTableContext context,IReadOnlyList<string> arguments)=>new Table(this,context.Database);
        private sealed class Table(ArgumentModule module,Database database):VirtualTable
        {
            public override string Declaration=>"CREATE TABLE x(a,b)";
            public override void BestIndex(VirtualIndexInfo info)
            {
                module.Calls++;
                using var nested=database.Prepare("SELECT 17").Statement!;
                Assert.That(nested.Step(),Is.EqualTo(ResultCode.Row));module.ReentrantPreparations++;
                foreach(var constraint in info.Constraints)
                    if(constraint.Usable && constraint.Operator==VirtualConstraintOperator.Equal)
                    {constraint.ArgumentIndex=constraint.Column==0?module.SecondIndex:1;constraint.Omit=true;}
                info.EstimatedCost=1;info.EstimatedRows=1;
            }
            public override VirtualTableCursor Open()=>new Cursor();
        }
        private sealed class Cursor:VirtualTableCursor
        {
            private SqlValue _a,_b;private bool _done;
            public override void Filter(int number,string? text,IReadOnlyList<VirtualTableArgument> arguments)
            {_a=arguments[1].Value;_b=arguments[0].Value;_done=false;}
            public override bool Eof=>_done;
            public override long RowId=>1;
            public override SqlValue Column(int ordinal)=>ordinal==0?_a:_b;
            public override void Next()=>_done=true;
        }
    }
}
