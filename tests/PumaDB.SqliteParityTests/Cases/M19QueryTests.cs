using PumaDB.SqliteParity;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19QueryTests
{
    [TestCase("FULL")]
    [TestCase("RIGHT")]
    public void NestedJoinAliasResolvesTheMergedUsingColumn(string outerJoin)
    {
        var scenario = new Scenario("m19-nested-join-alias-" + outerJoin, [
            new("CREATE TABLE a(id);CREATE TABLE b(id);CREATE TABLE c(id);" +
                "INSERT INTO a VALUES(2),(4);INSERT INTO b VALUES(1),(2);INSERT INTO c VALUES(3),(4)", "nonquery"),
            new($"SELECT coalesce(a.id,j.id),a.id,j.id FROM a {outerJoin} JOIN " +
                "(b FULL JOIN c USING(id)) AS j ON a.id=j.id ORDER BY 1")
        ]);
        Check(scenario, 1, [[I(1), Cell.From(null), I(1)], [I(2), I(2), I(2)],
            [I(3), Cell.From(null), I(3)], [I(4), I(4), I(4)]]);
    }

    [Test]
    public void DeclaredRowidInNestedJoinTakesPrecedenceOverImplicitRowids()
        => Check(new Scenario("m19-nested-declared-rowid", [
            new("CREATE TABLE a(x);CREATE TABLE b(y);CREATE TABLE c(id PRIMARY KEY,rowid) WITHOUT ROWID;" +
                "INSERT INTO a VALUES(1);INSERT INTO b VALUES(2);INSERT INTO c VALUES(3,'declared')", "nonquery"),
            new("SELECT rowid,a.rowid,b.rowid,c.rowid FROM a JOIN (b JOIN c)")
        ]), 1, [[Cell.From("declared"), I(1), I(1), Cell.From("declared")]]);

    [TestCase("UTF-8", "312E3233", "INTEGER", 1L)]
    [TestCase("UTF-16le", "31002E0032003300", "REAL", 1.23)]
    [TestCase("UTF-16be", "002D003100320033", "INTEGER", -123L)]
    [TestCase("UTF-16le", "310032003300", "NUMERIC", 123L)]
    public void BlobNumericCastUsesTheConnectionEncoding(string encoding,string bytes,string type,object expected)
        =>Check(new Scenario("m19-blob-cast-"+encoding+type,[
            new("PRAGMA encoding='"+encoding+"'","nonquery"),new($"SELECT CAST(X'{bytes}' AS {type})")]),1,[[Cell.From(expected)]]);

    [TestCase("", "real", 3.0)]
    [TestCase(" LIMIT 1", "real", 3.0)]
    [TestCase(" LIMIT 0", "null", null)]
    [TestCase(" LIMIT 1 OFFSET 0", "integer", 1L)]
    public void ScalarUnionUsesLiteralLimitAndPreservesTheWinningStorageClass(string suffix,string type,object? expected)
    {
        // expr.c supplies literal LIMIT 1 to a scalar without a LIMIT. The
        // UNION short circuit takes the first arm; OFFSET keeps set ordering.
        string query="SELECT 3.0 UNION SELECT 1"+suffix;
        Check(new Scenario("m19-scalar-union-"+suffix,[new($"SELECT typeof(({query})),({query})")]),
            0,[[Cell.From(type),Cell.From(expected)]]);
    }

    [Test]
    public void MixedCompoundAppendsUnorderedUnionAllSuffix()
        =>Check(new Scenario("m19-mixed-union-suffix",[new("SELECT 2 AS x UNION SELECT 3 UNION SELECT 1 UNION ALL SELECT 1")]),
            0,[[I(1)],[I(2)],[I(3)],[I(1)]]);

    [TestCase("a COLLATE nocase", "a")]
    [TestCase("a COLLATE nocase AS explicit_name", "explicit_name")]
    [TestCase("*,a COLLATE nocase", "a:1")]
    public void DerivedCollatedColumnsKeepDeclaredNamesAndExplicitAliases(string projection,string column)
    {
        var scenario=new Scenario("m19-collate-derived-"+projection,[
            new("CREATE TABLE t(a);INSERT INTO t VALUES('ABC')","nonquery"),
            new("SELECT "+projection+" FROM t"),
            new("SELECT \""+column+"\" FROM (SELECT "+projection+" FROM t)")]);
        Check(scenario,2,[[Cell.From("ABC")]]);
    }

    [TestCase("TRUE", "0.5",1)]
    [TestCase("FALSE", "0.0",1)]
    [TestCase("TRUE", "NULL",0)]
    public void CollationDoesNotRemoveBooleanIsSemantics(string boolean,string value,long expected)
        =>Check(new Scenario("m19-is-collate-"+boolean+value,[new($"SELECT {value} IS {boolean} COLLATE NOCASE")]),0,[[I(expected)]]);

    [TestCase("SELECT 123 AS x ORDER BY (SELECT x ORDER BY 1)",123)]
    [TestCase("SELECT a AS x FROM t AS q WHERE EXISTS(SELECT 1 FROM t AS q WHERE q.a=2 AND x=1) ORDER BY x",1)]
    [TestCase("SELECT a AS x FROM t AS q WHERE EXISTS(SELECT 1 WHERE x=2) ORDER BY x",2)]
    public void EnclosingProjectionAliasKeepsItsLexicalSource(string sql,long expected)
    {
        var scenario=new Scenario("m19-outer-alias-"+sql,[
            new("CREATE TABLE t(a); INSERT INTO t VALUES(1),(2)","nonquery"),new(sql)]);
        Check(scenario,1,[[I(expected)]]);
    }

    [TestCase(1)]
    [TestCase(2)]
    [TestCase(5)]
    public void ParenthesizedInSubqueryRetainsEveryResult(int parentheses)
    {
        // in-22.1..22.4: parentheses do not turn the SELECT into a scalar.
        string query = new string('(', parentheses) + "SELECT a FROM t2" + new string(')', parentheses);
        var scenario = new Scenario("m19-in-22-" + parentheses, [
            new("CREATE TABLE t1(x INT PRIMARY KEY,y INT);" +
                "WITH RECURSIVE c(x) AS (VALUES(1) UNION ALL SELECT x+1 FROM c WHERE x<8) INSERT INTO t1 SELECT x,x*100 FROM c;" +
                "CREATE TABLE t2(a INT); INSERT INTO t2 VALUES(2),(4),(6)", "nonquery"),
            new("SELECT * FROM t1 WHERE x IN (" + query + ") ORDER BY x")
        ]);
        Check(scenario, 1, [[I(2), I(200)], [I(4), I(400)], [I(6), I(600)]]);
    }

    [TestCase(false, false)]
    [TestCase(true, false)]
    [TestCase(true, true)]
    public void JoinSearchPreservesLeftOperandCollation(bool automatic, bool index)
    {
        // join-11.5..11.7, plus indexed and automatic-index controls. A
        // commuted lookup predicate must keep the original comparison collation.
        var scenario = new Scenario($"m19-join-collation-{automatic}-{index}", [
            new($"PRAGMA automatic_index={(automatic ? 1 : 0)};" +
                "CREATE TABLE t1(a COLLATE nocase,b); CREATE TABLE t2(a,b);" +
                "INSERT INTO t1 VALUES('ONE',1),('two',2); INSERT INTO t2 VALUES('one',1),('two',2);" +
                (index ? "CREATE INDEX t2a ON t2(a);" : ""), "nonquery"),
            new("SELECT * FROM t1 NATURAL JOIN t2 ORDER BY b"),
            new("SELECT * FROM t2 NATURAL JOIN t1 ORDER BY b")
        ]);
        using var worker = new WorkerClient();
        var response = Run(worker, scenario);
        foreach (var result in new[] { response.Native!, response.Puma! })
        {
            Compare.Rows([[Cell.From("ONE"), I(1)], [Cell.From("two"), I(2)]], result.Observations[1].Results[0].Rows, "ordered");
            Compare.Rows([[Cell.From("two"), I(2)]], result.Observations[2].Results[0].Rows, "ordered");
        }
    }

    [TestCase("RIGHT", "[\"a\",\"b\",null]")]
    [TestCase("FULL", "[\"a\",\"b\",null]")]
    [TestCase("RIGHT", "[]")]
    [TestCase("FULL", "[]")]
    public void VirtualOuterJoinRetainsUnmatchedRowsAndNullDuplicates(string join, string left)
    {
        // join-23.23/23.25 plus empty-left and FULL companions. The native
        // multiset and explicit golden both retain unmatched NULL occurrences.
        var scenario = new Scenario("m19-virtual-outer-" + join + left, [
            new($"SELECT a.value,b.value FROM json_each('{left}') a {join} JOIN json_each('[\"a\",\"c\",null]') b ON a.value=b.value", Order: "multiset")
        ]);
        var expected = left == "[]"
            ? new Cell[][] { [N(), Cell.From("a")], [N(), Cell.From("c")], [N(), N()] }
            : join == "RIGHT"
                ? [[Cell.From("a"), Cell.From("a")], [N(), Cell.From("c")], [N(), N()]]
                : [[Cell.From("a"), Cell.From("a")], [Cell.From("b"), N()], [N(), N()], [N(), Cell.From("c")], [N(), N()]];
        Check(scenario, 0, expected, "multiset");
    }

    [TestCase("RIGHT")]
    [TestCase("FULL")]
    public void NestedUsingKeepsMergedAndQualifiedColumnsSeparate(string join)
    {
        // joinC-34: t2.a is NULL on an unmatched right row, while USING(a)
        // exposes t3.a through each enclosing parenthesized join.
        var scenario = new Scenario("m19-nested-using-" + join, [
            new("CREATE TABLE t1(a); CREATE TABLE t2(a); CREATE TABLE t3(a);" +
                "INSERT INTO t1 VALUES(11),(15); INSERT INTO t2 VALUES(15); INSERT INTO t3 VALUES(11),(15)", "nonquery"),
            new($"SELECT a AS merged,t1.a AS left_a,t2.a AS middle_a,t3.a AS right_a FROM t1 JOIN (t2 {join} JOIN (t3) USING(a)) USING(a) ORDER BY 1")
        ]);
        Check(scenario, 1, [[I(11), I(11), N(), I(11)], [I(15), I(15), I(15), I(15)]]);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void RowValueSearchPreservesOriginalOperandCollations(bool indexed)
    {
        var scenario = new Scenario("m19-row-search-collation-" + indexed, [
            new("PRAGMA automatic_index=OFF; CREATE TABLE a(x COLLATE nocase,y); CREATE TABLE b(x,y);" +
                "INSERT INTO a VALUES('ONE',1),('two',2); INSERT INTO b VALUES('one',1),('two',2);" +
                (indexed ? "CREATE INDEX bx ON b(x,y);" : ""), "nonquery"),
            new("SELECT a.x FROM a CROSS JOIN b WHERE (a.x,a.y)=(b.x,b.y) ORDER BY a.y")
        ]);
        Check(scenario, 1, [[Cell.From("ONE")], [Cell.From("two")]]);
    }

    [TestCase("+1")]
    [TestCase("-(-1)")]
    public void CompoundOrderAcceptsSignedOrdinals(string ordinal)
        => Check(new Scenario("m19-compound-ordinal-" + ordinal,
            [new("SELECT 2 AS a UNION ALL SELECT 1 ORDER BY " + ordinal)]), 0, [[I(1)], [I(2)]]);

    [TestCase(false)]
    [TestCase(true)]
    public void CreateTableAsCompoundRetainsMixedAffinity(bool ordered)
    {
        var scenario = new Scenario("m19-ctas-compound-" + ordered, [
            new("CREATE TABLE integers(id INT); CREATE TABLE strings(id TEXT);" +
                "INSERT INTO integers VALUES(1); INSERT INTO strings VALUES('4');" +
                "CREATE VIEW v AS SELECT id FROM integers UNION SELECT id FROM strings;" +
                "CREATE TABLE copy AS SELECT * FROM v" + (ordered ? " ORDER BY id" : ""), "nonquery"),
            new("SELECT typeof(id),id FROM copy ORDER BY id"),
            new("SELECT count(*) FROM copy WHERE id='1'")
        ]);
        Check(scenario, 1, [[Cell.From("integer"), I(1)], [Cell.From("text"), Cell.From("4")]]);
        Check(scenario, 2, [[I(0)]]);
    }

    [Test]
    public void WindowOutputReusesPartitionOrderBeforeLimit()
        => Check(new Scenario("m19-window-output-order", [
            new("CREATE TABLE t(p,n); INSERT INTO t VALUES(2,3),(1,2),(2,1),(1,4)", "nonquery"),
            new("SELECT p,n,row_number() OVER(PARTITION BY p ORDER BY n) AS position FROM t LIMIT 3")
        ]), 1, [[I(1), I(2), I(1)], [I(1), I(4), I(2)], [I(2), I(1), I(1)]]);

    [Test]
    public void ViewDuplicateColumnsRemainIndividuallyAddressable()
        => Check(new Scenario("m19-view-duplicate-columns", [
            new("CREATE VIEW v AS SELECT 1 AS x,2 AS x,3 AS x", "nonquery"),
            new("SELECT x,\"x:1\",\"x:2\" FROM v")
        ]), 1, [[I(1), I(2), I(3)]]);

    private static Cell I(long value) => Cell.From(value);
    private static Cell N() => Cell.From(null);
    private static Response Run(WorkerClient worker, Scenario scenario)
    {
        var response = worker.Run(scenario);
        Assert.That(response.Failure, Is.Null);
        Compare.Runs(scenario, response.Native!, response.Puma!);
        Assert.That(response.Puma!.Observations.All(o => o.Error is null), Is.True);
        return response;
    }
    private static void Check(Scenario scenario, int step, Cell[][] expected, string order = "ordered")
    {
        using var worker = new WorkerClient();
        var response = Run(worker, scenario);
        foreach (var result in new[] { response.Native!, response.Puma! })
            Compare.Rows(expected, result.Observations[step].Results[0].Rows, order);
    }
}
