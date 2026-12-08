using System.Text;
using NUnit.Framework;
using PumaDB.Core;
using PumaDB.Sql;
using PumaDB.Tests.Native;
using PumaDB.Values;

namespace PumaDB.Tests;

[TestFixture]
public sealed class SqlParserTests
{
    public static IEnumerable<string> GrammarFamilies =>
    [
        "SELECT 1;", "EXPLAIN SELECT 1;", "EXPLAIN QUERY PLAN SELECT * FROM t;",
        "BEGIN DEFERRED TRANSACTION;", "BEGIN IMMEDIATE;", "BEGIN EXCLUSIVE;", "COMMIT;", "END TRANSACTION;", "ROLLBACK;",
        "SAVEPOINT abc;", "RELEASE SAVEPOINT abc;", "ROLLBACK TRANSACTION TO SAVEPOINT abc;",
        "CREATE TABLE q(a INTEGER PRIMARY KEY AUTOINCREMENT,b TEXT NOT NULL DEFAULT 'a',c INT GENERATED ALWAYS AS(a+1) STORED,CHECK(a>0),UNIQUE(b));",
        "CREATE TEMP TABLE IF NOT EXISTS q(a INTEGER,b ANY) STRICT;",
        "CREATE TABLE q(a,b,PRIMARY KEY(a,b)) WITHOUT ROWID;",
        "CREATE TABLE q(a REFERENCES t(a) ON DELETE CASCADE ON UPDATE SET NULL DEFERRABLE INITIALLY DEFERRED);",
        "CREATE TABLE q AS SELECT * FROM t;", "DROP TABLE IF EXISTS t;",
        "CREATE UNIQUE INDEX qi ON t(b COLLATE NOCASE DESC, a+1) WHERE a>0;", "DROP INDEX IF EXISTS qi;", "REINDEX;", "ANALYZE;",
        "CREATE VIEW v(x,y) AS SELECT a,b FROM t;", "DROP VIEW IF EXISTS v;",
        "ALTER TABLE t RENAME TO tt;", "ALTER TABLE t RENAME COLUMN b TO c;", "ALTER TABLE t ADD COLUMN c TEXT DEFAULT 'x';", "ALTER TABLE t DROP COLUMN b;",
        "INSERT INTO t(a,b) VALUES(1,'x'),(2,'y') RETURNING a,b;", "REPLACE INTO t VALUES(1,'x');",
        "INSERT OR IGNORE INTO t DEFAULT VALUES;", "INSERT INTO t SELECT * FROM t;",
        "INSERT INTO t VALUES(1,'x') ON CONFLICT(a) DO UPDATE SET b=excluded.b WHERE a>0 RETURNING *;",
        "INSERT INTO t VALUES(1,'x') ON CONFLICT DO NOTHING;",
        "UPDATE OR ABORT t SET (a,b)=(2,'b') WHERE a=1 RETURNING *;",
        "UPDATE t SET b=s.b FROM t s WHERE t.a=s.a;", "DELETE FROM t WHERE a=1 RETURNING b;",
        "CREATE TRIGGER tr BEFORE UPDATE OF a,b ON t FOR EACH ROW WHEN old.a>0 BEGIN SELECT RAISE(ABORT,'bad'); UPDATE t SET b='y' WHERE a=old.a; END;",
        "DROP TRIGGER IF EXISTS tr;", "CREATE VIRTUAL TABLE vt USING fts5(body,tokenize='unicode61');",
        "ATTACH DATABASE ':memory:' AS extra;", "DETACH DATABASE extra;", "VACUUM;", "VACUUM INTO 'out.db';",
        "PRAGMA main.user_version=5;", "PRAGMA table_info(t);",
        "SELECT DISTINCT a,b FROM t INDEXED BY ti WHERE a BETWEEN 1 AND 5 GROUP BY a HAVING count(*)>0 ORDER BY b DESC NULLS LAST LIMIT 2 OFFSET 1;",
        "SELECT * FROM t AS x LEFT OUTER JOIN t AS y USING(a);",
        "SELECT * FROM t x NATURAL FULL JOIN t y;", "SELECT * FROM t x RIGHT JOIN t y ON x.a=y.a;",
        "SELECT a FROM t UNION ALL SELECT a FROM t INTERSECT SELECT a FROM t EXCEPT SELECT a FROM t;",
        "WITH RECURSIVE c(x) AS NOT MATERIALIZED(VALUES(1) UNION ALL SELECT x+1 FROM c WHERE x<3) SELECT * FROM c;",
        "SELECT count(DISTINCT a),group_concat(b ORDER BY a) FILTER(WHERE a>0) FROM t;",
        "SELECT row_number() OVER w,sum(a) OVER(ORDER BY a ROWS BETWEEN 1 PRECEDING AND CURRENT ROW EXCLUDE TIES) FROM t WINDOW w AS(PARTITION BY b ORDER BY a);",
        "SELECT sum(a) OVER(ORDER BY a RANGE BETWEEN UNBOUNDED PRECEDING AND UNBOUNDED FOLLOWING),sum(a) OVER(ORDER BY a GROUPS CURRENT ROW EXCLUDE NO OTHERS) FROM t;",
        "SELECT CASE a WHEN 1 THEN 'one' ELSE 'other' END,CAST(a AS TEXT),a IS NOT DISTINCT FROM 1,a NOT IN(2,3),a NOT BETWEEN 2 AND 3 FROM t;",
        "SELECT EXISTS(SELECT 1 FROM t), (SELECT a FROM t), (1,2) IN((1,2)),b LIKE 'a%' ESCAPE '#' FROM t;",
        "SELECT 'abc' -> '$.x', x'0123', 0xff, 1_000, .25e+2, ~1 << 2, 'a'||'b', 1 ISNULL;",
        "SELECT window,filter,over FROM (SELECT 1 AS window,2 AS filter,3 AS over);",
        "SELECT `a`,[b],\"a\" FROM t;"
    ];

    [TestCaseSource(nameof(GrammarFamilies))]
    public void PinnedGrammarFamiliesProduceOwnedSyntax(string sql)
    {
        var parsed=SqlParser.Parse(sql);
        Assert.Multiple(() => { Assert.That(parsed.Syntax?.Symbol,Is.EqualTo("input")); Assert.That(parsed.TailOffset,Is.EqualTo(Encoding.UTF8.GetByteCount(sql))); });
    }

    [Test]
    public void NativePrepareAgreementForGrammarFamiliesWithAvailableSchema()
    {
        using var native=new NativeDatabase();
        native.Execute("CREATE TABLE t(a INTEGER PRIMARY KEY,b TEXT); CREATE INDEX ti ON t(a);");
        foreach(string sql in GrammarFamilies)
        {
            var oracle=native.InspectPrepare(sql);
            var parsed=SqlParser.Parse(sql);
            // Native semantic failures (e.g. DETACH unknown database) are later semantic-layer work;
            // every fixture must nevertheless be admitted by native syntax.
            Assert.That(oracle.Error ?? "",Does.Not.Contain("syntax error"),sql);
            if(oracle.Code==0) Assert.That(parsed.TailOffset,Is.EqualTo(oracle.Tail),sql);
        }
    }

    [TestCase("SELECT 'unterminated")]
    [TestCase("SELECT x'123'")]
    [TestCase("SELECT 1__2")]
    [TestCase("SELECT 1_")]
    [TestCase("SELECT 123xyz")]
    [TestCase("SELECT !")]
    [TestCase("SELECT (1+")]
    [TestCase("SELECT FROM")]
    [TestCase("CREATE TABLE t(a,)")]
    [TestCase("SELECT 'é', FROM t")]
    [TestCase("SELECT ?0")]
    [TestCase("SELECT ?32767")]
    public void MalformedInputHasNativeErrorOffset(string sql)
    {
        using var native=new NativeDatabase();
        var expected=native.InspectPrepare(sql);
        var error=Assert.Throws<SqlParseException>(()=>SqlParser.Parse(sql));
        Assert.Multiple(() => { Assert.That(expected.Code,Is.Not.Zero); Assert.That(error!.ErrorOffset,Is.EqualTo(expected.Offset),expected.Error); });
    }

    [TestCase("SELECT 1\0ignored ! trailing sql")]
    [TestCase("SELECT ?2,:name,:name,?,@name,$x::member(suffix),?1; SELECT ?999")]
    [TestCase("SELECT ?0002,?2,?,:é,@é; SELECT 2")]
    [TestCase(" /* é */ ; SELECT 'é😀',1; invalid ! trailing sql")]
    [TestCase("CREATE TRIGGER tr AFTER INSERT ON t BEGIN SELECT CASE WHEN 1 THEN 2 END; SELECT 3; END; SELECT 4")]
    public void ParametersAndTailMatchNative(string sql)
    {
        using var native=new NativeDatabase(); native.Execute("CREATE TABLE t(x);");
        var expected=native.InspectPrepare(sql); var actual=SqlParser.Parse(sql);
        Assert.Multiple(()=> { Assert.That(expected.Code,Is.Zero,expected.Error); Assert.That(actual.TailOffset,Is.EqualTo(expected.Tail)); Assert.That(actual.ParameterCount,Is.EqualTo(expected.ParameterCount)); });
        foreach(var pair in actual.Parameters) Assert.That(expected.Names[pair.Value-1],Is.EqualTo(pair.Key));
        foreach(var token in actual.Tokens) Assert.That(SqlText.SliceUtf8(sql,token.Start,token.Length),Is.EqualTo(token.Text));
    }

    [TestCase("")][TestCase(" ")][TestCase(";")][TestCase("SELECT 1")][TestCase("SELECT 1;")]
    [TestCase("SELECT 'a;';")][TestCase("SELECT 'a")][TestCase("SELECT ((1")][TestCase("SELECT 1); ")]
    [TestCase("SELECT 1; --comment")][TestCase("--comment")][TestCase("/* comment */")][TestCase("SELECT 1; /* open")]
    [TestCase("CREATE TRIGGER tr AFTER INSERT ON t BEGIN SELECT 1;")]
    [TestCase("CREATE TRIGGER tr AFTER INSERT ON t BEGIN SELECT 1; END;")]
    [TestCase("CREATE TRIGGER tr AFTER INSERT ON t BEGIN SELECT 1; END")]
    [TestCase("SELECT [abc")][TestCase("SELECT `abc")][TestCase("SELECT \"abc")]
    [TestCase("EXPLAIN CREATE TEMP TRIGGER tr AFTER INSERT ON t BEGIN SELECT 1; END;")]
    public void CompletenessPackedStatusMatches354(string sql)
    {
        Assert.Multiple(()=> { Assert.That(SqlCompleteness.Incomplete(sql),Is.EqualTo(NativeDatabase.Incomplete(sql))); Assert.That(SqlCompleteness.IsComplete(sql),Is.EqualTo(NativeDatabase.Complete(sql))); });
    }

    [Test]
    public void LimitsAndParameterNumberingAreConnectionLocal()
    {
        var limits=new EngineLimits(); limits.Set(LimitCategory.VariableNumber,3);
        Assert.Throws<SqlParseException>(()=>SqlParser.Parse("SELECT ?4",limits));
        Assert.That(SqlParser.Parse("SELECT ?3,?1,?3",limits).ParameterCount,Is.EqualTo(3));
        limits.Set(LimitCategory.SqlLength,8); Assert.That(Assert.Throws<SqlParseException>(()=>SqlParser.Parse("SELECT 12",limits))!.Code,Is.EqualTo(ResultCode.TooBig));
        limits.Set(LimitCategory.SqlLength,1000); limits.Set(LimitCategory.ParserDepth,20);
        Assert.Throws<SqlParseException>(()=>SqlParser.Parse("SELECT "+new string('(',50)+"1"+new string(')',50),limits));
    }

    [Test]
    public void ExpressionActionsPreservePrecedenceAndRepresentAllCoreNodes()
    {
        var expressions=Expressions("1+2*3, NOT 1=2 AND 3, -9223372036854775808, (1,2), a COLLATE nocase, CASE a WHEN 1 THEN 2 ELSE 3 END, CAST(a AS DECIMAL(10,2)), a NOT BETWEEN 1 AND 2, a NOT IN(1,NULL), b LIKE 'x%' ESCAPE '#', EXISTS(SELECT 1), RAISE(ABORT,'bad')");
        Assert.Multiple(()=>
        {
            Assert.That(expressions[0],Is.TypeOf<BinaryExpression>()); Assert.That(((BinaryExpression)expressions[0]).Right,Is.TypeOf<BinaryExpression>());
            Assert.That(((BinaryExpression)expressions[1]).Left,Is.TypeOf<UnaryExpression>());
            Assert.That(((LiteralExpression)expressions[2]).Value.Integer,Is.EqualTo(long.MinValue));
            Assert.That(expressions[3],Is.TypeOf<RowExpression>()); Assert.That(expressions[4],Is.TypeOf<CollateExpression>());
            Assert.That(expressions[5],Is.TypeOf<CaseExpression>()); Assert.That(expressions[6],Is.TypeOf<CastExpression>());
            Assert.That(((BetweenExpression)expressions[7]).Negated,Is.True); Assert.That(((InExpression)expressions[8]).Negated,Is.True);
            Assert.That(expressions[9],Is.TypeOf<LikeExpression>()); Assert.That(expressions[10],Is.TypeOf<ExistsExpression>()); Assert.That(expressions[11],Is.TypeOf<RaiseExpression>());
        });
    }
    private static List<SqlExpression> Expressions(string sql)
    {
        var tokens=SqlParser.Parse("SELECT "+sql).Tokens; int i=1; var result=new List<SqlExpression>();
        while(i<tokens.Count) { result.Add(ExpressionParser.Parse(tokens,ref i)); if(i<tokens.Count && tokens[i].Is(",")) i++; else break; }
        Assert.That(i,Is.EqualTo(tokens.Count)); return result;
    }
}
