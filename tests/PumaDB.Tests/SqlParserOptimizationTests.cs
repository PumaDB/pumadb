using System.Collections;
using System.Text;
using NUnit.Framework;
using PumaDB.Core;
using PumaDB.Sql;
using PumaDB.Tests.Native;
using PumaDB.Values;

namespace PumaDB.Tests;

[TestFixture]
public sealed class SqlParserOptimizationTests
{
    [TestCase("SELECT window(?1), over, filter FROM t; SELECT ?0")]
    [TestCase("SELECT ?1 AS window, ?2 AS over, ?3 AS filter")]
    [TestCase("SELECT sum(?1) FILTER (WHERE ?2) OVER (PARTITION BY ?3 ORDER BY ?4)")]
    [TestCase("SELECT row_number() OVER w FROM t WINDOW w AS (ORDER BY ?1)")]
    [TestCase("SELECT ?65,sum(:p) FILTER (WHERE :p>0) OVER (ORDER BY ?65),?066,?")]
    [TestCase("SELECT FROM t WINDOW w AS (ORDER BY ?0)")]
    [TestCase("SELECT sum(1) FILTER (WHERE +),?0")]
    [TestCase("SELECT sum(1) OVER (ORDER BY #bad)")]
    public void StreamingGrammarDefersContextKeywordsWithoutChangingTokensOrErrorPriority(string sql)
        => CompareParsers(sql, new EngineLimits());

    [TestCase(0), TestCase(160)]
    public void StreamingContextLookaheadKeepsPooledStackGrowthAndDepthErrors(int limit)
    {
        var limits = new EngineLimits(); limits.Set(LimitCategory.ParserDepth, limit);
        string sql = "SELECT " + new string('(', 180) +
            "sum(?1) FILTER (WHERE ?2) OVER (ORDER BY ?3)" + new string(')', 180);
        CompareParsers(sql, limits);
        Assert.That(SqlParser.ParseForExecution("SELECT ?2 AS window", limits).ParameterCount, Is.EqualTo(2));
    }

    private static void CompareParsers(string sql, EngineLimits limits)
    {
        ParsedSqlStatement? expected = null; SqlParseException? error = null;
        try { expected = SqlParser.Parse(sql, limits); }
        catch (SqlParseException failure) { error = failure; }
        if (error is not null)
        {
            var actual = Assert.Throws<SqlParseException>(() => SqlParser.ParseForExecution(sql, limits))!;
            Assert.That(actual.Code, Is.EqualTo(error.Code));
            Assert.That(actual.ErrorOffset, Is.EqualTo(error.ErrorOffset));
            Assert.That(actual.Message, Is.EqualTo(error.Message));
        }
        else
        {
            var actual = SqlParser.ParseForExecution(sql, limits);
            Assert.That(actual.Tokens, Is.EqualTo(expected!.Tokens));
            Assert.That(actual.TailOffset, Is.EqualTo(expected.TailOffset));
            Assert.That(actual.ParameterCount, Is.EqualTo(expected.ParameterCount));
            Assert.That(actual.Parameters, Is.EquivalentTo(expected.Parameters));
            Assert.That(actual.Syntax, Is.Null);
        }
    }

    [TestCase(0), TestCase(1), TestCase(40), TestCase(500)]
    public void OwnedTokenVectorKeepsInitializedStoragePrivateAcrossGrowthAndLaterParses(int parameters)
    {
        string sql = parameters == 0 ? " --empty" :
            "SELECT " + string.Join(',', Enumerable.Range(1, parameters).Select(i => "?" + i)) + "; SELECT 'tail'";
        var parsed = SqlParser.ParseForExecution(sql);
        SqlToken[] original = parsed.Tokens.ToArray();
        Assert.That(parsed.Tokens, Is.EqualTo(SqlParser.Parse(sql).Tokens));
        Assert.That(parsed.ParameterCount, Is.EqualTo(parameters));
        Assert.That(original.Length, Is.EqualTo(parameters == 0 ? 0 : parameters * 2 + 1));
        var list = (IList<SqlToken>)parsed.Tokens;
        Assert.That(list.IsReadOnly, Is.True);
        Assert.Throws<NotSupportedException>(() => list.Add(default));
        Assert.Throws<NotSupportedException>(() => list[0] = default);
        Assert.Throws<NotSupportedException>(() => list.Clear());
        _ = SqlParser.ParseForExecution("SELECT " + string.Join(',', Enumerable.Repeat("'different'", 700)));
        Assert.That(parsed.Tokens, Is.EqualTo(original));
        using var iterator = parsed.Tokens.GetEnumerator();
        for (int i = 0; i < original.Length; i++)
        {
            Assert.That(iterator.MoveNext(), Is.True);
            Assert.That(iterator.Current, Is.EqualTo(original[i]));
        }
        Assert.That(iterator.MoveNext(), Is.False);
        Assert.That(iterator.MoveNext(), Is.False);
        Assert.Throws<InvalidOperationException>(() => _ = iterator.Current);
    }

    [TestCase("SELECT value renamed FROM t x WHERE x.id=2 ORDER BY renamed DESC NULLS LAST LIMIT 1 OFFSET 0")]
    [TestCase("SELECT x.value \"where\" FROM main.t x WHERE x.id=1; SELECT 99")]
    [TestCase("SELECT 1 AS \"from\", 2 'where', 3 [order]")]
    [TestCase("SELECT CASE WHEN id=1 THEN value ELSE 0 END result FROM t x WHERE x.id=1")]
    [TestCase("SELECT x.value value FROM t x INNER JOIN t y ON x.id=y.id WHERE x.id=2")]
    [TestCase("SELECT x.value value FROM t x CROSS JOIN t y WHERE x.id=2 AND y.id=1")]
    [TestCase("SELECT \"left\".value FROM t AS \"left\" WHERE \"left\".id=1")]
    [TestCase("select value renamed from t x where x.id=3 order by renamed asc limit 1")]
    [TestCase("SELECT value ſet FROM t WHERE id=1")]
    [TestCase("SELECT value \"NULLS\" FROM t WHERE id=1")]
    public void ImplicitAliasesAndClauseKeywordsKeepNativeNamesValuesAndTails(string sql)
    {
        using var db = Api.Database.Open(":memory:"); using var native = new NativeDatabase();
        const string schema = "CREATE TABLE t(id INTEGER PRIMARY KEY,value INT); INSERT INTO t VALUES(1,7),(2,11),(3,19)";
        db.Execute(schema); native.Execute(schema);
        var metadata = native.InspectPrepare(sql); var expected = native.Query(sql);
        Assert.That(metadata.Code, Is.Zero, metadata.Error); Assert.That(expected.ResultCode, Is.Zero, expected.Error);
        var result = db.Prepare(sql);
        Assert.That(result.Code, Is.EqualTo(ResultCode.Ok), db.LastError?.Message);
        using var statement = result.Statement!;
        Assert.That(result.ConsumedUtf8Bytes, Is.EqualTo(metadata.Tail));
        Assert.That(Enumerable.Range(0, statement.ColumnCount).Select(statement.GetColumnName), Is.EqualTo(metadata.Columns));
        foreach (var row in expected.Rows)
        {
            Assert.That(statement.Step(), Is.EqualTo(ResultCode.Row), db.LastError?.Message);
            for (int i = 0; i < row.Length; i++) ValueTests.AssertEquivalent(statement.CopyValue(i), row[i], sql);
        }
        Assert.That(statement.Step(), Is.EqualTo(ResultCode.Done), db.LastError?.Message);
    }

    [TestCase(2), TestCase(16), TestCase(17), TestCase(33), TestCase(129)]
    public void WideProjectionMetadataAndValuesSurviveOtherPreparations(int count)
    {
        using var db = Api.Database.Open(":memory:"); using var native = new NativeDatabase();
        const string schema = "CREATE TABLE t(DeclaredName INT); INSERT INTO t VALUES(7)";
        db.Execute(schema); native.Execute(schema);
        string sql = "SELECT " + string.Join(",", Enumerable.Range(0, count).Select(i => (i % 3) switch
        {
            0 => "DECLAREDNAME",
            1 => $"?1+{i} AS c{i}",
            _ => "'π'"
        })) + " FROM t";
        var expectedMetadata = native.InspectPrepare(sql);
        var result = db.Prepare(sql);
        Assert.That(result.Code, Is.EqualTo(ResultCode.Ok), db.LastError?.Message);
        using var statement = result.Statement!;
        for (int repeat = 0; repeat < 4; repeat++)
        {
            string otherSql = "SELECT " + string.Join(",", Enumerable.Range(0, count).Select(i => $"{i + repeat} AS other{i}"));
            using var other = db.Prepare(otherSql).Statement!;
            Assert.That(other.Step(), Is.EqualTo(ResultCode.Row));
        }
        Assert.That(Enumerable.Range(0, count).Select(statement.GetColumnName), Is.EqualTo(expectedMetadata.Columns));
        Assert.That(statement.Bind(1, 100L), Is.EqualTo(ResultCode.Ok));
        Assert.That(statement.Step(), Is.EqualTo(ResultCode.Row));
        var expected = native.Query(sql, NativeValue.From(100L)).Rows[0];
        for (int i = 0; i < count; i++) ValueTests.AssertEquivalent(statement.CopyValue(i), expected[i], $"column {i}");
        Assert.That(statement.Step(), Is.EqualTo(ResultCode.Done));
    }

    [TestCase("SELECT ?1+?2*3")]
    [TestCase("SELECT (1+2), 3  *\t4, 5 /* inside */ + 6")]
    [TestCase("SELECT 'π'||'β', 1 -- line\n +2, abs(-3)")]
    [TestCase("; ; SELECT ((-9223372036854775808)), x'01ff'; SELECT 8")]
    [TestCase("SELECT value, t.value, +value, value COLLATE nocase FROM t")]
    [TestCase("SELECT value, value AS v, value AS V, VALUE, [value], \"value\" FROM t")]
    [TestCase("SELECT value AS \"π\", value AS [π], value AS \"a\"\"b\", value AS \"a\"\"b\" FROM t")]
    [TestCase("SELECT *, t.VALUE, _rowid_, OID, VALUE AS VALUE FROM t")]
    [TestCase("INSERT INTO t VALUES(1) RETURNING VALUE, t.VALUE, _rowid_")]
    [TestCase("UPDATE t SET value=2 RETURNING *, VALUE AS VALUE, VALUE, oid")]
    [TestCase("DELETE FROM t RETURNING VALUE")]
    [TestCase("INSERT INTO t VALUES(1) RETURNING value+1, 'π' || value")]
    [TestCase("UPDATE t SET value=2 RETURNING (value*3), value AS explicit_name")]
    [TestCase("DELETE FROM t RETURNING value /* keep */ +1")]
    public void UnaliasedColumnNamesPreserveNativeExpressionSpans(string sql)
    {
        using var db = Api.Database.Open(":memory:"); using var native = new NativeDatabase();
        db.Execute("CREATE TABLE t(value INT)"); native.Execute("CREATE TABLE t(value INT)");
        var expected = native.InspectPrepare(sql);
        Assert.That(expected.Code, Is.Zero, expected.Error);
        var result = db.Prepare(sql);
        Assert.That(result.Code, Is.EqualTo(ResultCode.Ok), db.LastError?.Message);
        using var statement = result.Statement!;
        Assert.That(Enumerable.Range(0, statement.ColumnCount).Select(statement.GetColumnName), Is.EqualTo(expected.Columns));
        Assert.That(result.ConsumedUtf8Bytes, Is.EqualTo(expected.Tail));
    }

    [Test]
    public void RowidResultNamesUseTheDeclaredPrimaryKeyName()
    {
        using var db = Api.Database.Open(":memory:"); using var native = new NativeDatabase();
        const string schema = "CREATE TABLE t(KeyName INTEGER PRIMARY KEY,value INT)";
        db.Execute(schema); native.Execute(schema);
        foreach (string sql in new[] { "SELECT KEYNAME, _rowid_, t.OID, rowid AS ROWID FROM t",
            "INSERT INTO t VALUES(1,2) RETURNING KEYNAME, _rowid_, OID, rowid AS ROWID" })
        {
            var expected = native.InspectPrepare(sql); var actual = db.Prepare(sql);
            Assert.That(expected.Code, Is.Zero, expected.Error);
            Assert.That(actual.Code, Is.EqualTo(ResultCode.Ok), db.LastError?.Message);
            using var statement = actual.Statement!;
            Assert.That(Enumerable.Range(0, statement.ColumnCount).Select(statement.GetColumnName), Is.EqualTo(expected.Columns), sql);
        }
    }

    [Test]
    public void EveryAsciiTokenStartPreservesNativeAliasSyntaxAndOffsets()
    {
        using var native = new NativeDatabase();
        for (int character = 0; character < 128; character++)
        {
            string sql = "SELECT 1 AS " + (char)character + "alias; SELECT 2;";
            var expected = native.InspectPrepare(sql);
            if (expected.Code == 0)
            {
                var parsed = SqlParser.ParseForExecution(sql);
                Assert.That(parsed.TailOffset, Is.EqualTo(expected.Tail), $"U+{character:X4}");
            }
            else
            {
                var error = Assert.Throws<SqlParseException>(() => SqlParser.ParseForExecution(sql), $"U+{character:X4}")!;
                Assert.That(error.ErrorOffset, Is.EqualTo(expected.Offset), $"U+{character:X4}");
            }
        }
    }

    [TestCase("\v SELECT 1"), TestCase(" \v SELECT 1"), TestCase("SELECT $x(a\vb)")]
    public void VerticalTabMatchesNativeWhitespaceRunAndParameterRules(string sql)
    {
        using var native = new NativeDatabase();
        var expected = native.InspectPrepare(sql);
        if (expected.Code == 0) Assert.That(SqlParser.ParseForExecution(sql).TailOffset, Is.EqualTo(expected.Tail));
        else Assert.That(Assert.Throws<SqlParseException>(() => SqlParser.ParseForExecution(sql))!.ErrorOffset, Is.EqualTo(expected.Offset));
    }

    [TestCase(1), TestCase(2), TestCase(3), TestCase(15), TestCase(16), TestCase(17), TestCase(48)]
    [TestCase(31), TestCase(32), TestCase(33)]
    [TestCase(126), TestCase(127), TestCase(128), TestCase(129), TestCase(200)]
    public void ParameterNameAliasesMatchNativeAcrossTheCompactLookupBoundary(int namedCount)
    {
        string sql = "SELECT " + string.Join(',', Enumerable.Range(0, namedCount).Select(i => ":p" + i)) +
            ",?01,?1,:p0,?100,?0100,?,?99,@tail";
        using var native = new NativeDatabase();
        var expected = native.InspectPrepare(sql);
        var parsed = SqlParser.ParseForExecution(sql);
        Assert.That(expected.Code, Is.Zero, expected.Error);
        Assert.That(parsed.ParameterCount, Is.EqualTo(expected.ParameterCount));
        foreach (var pair in parsed.Parameters) Assert.That(expected.Names[pair.Value - 1], Is.EqualTo(pair.Key));
        Assert.That(parsed.Parameters.Count, Is.EqualTo(expected.Names.Count(name => name is not null)));
    }

    [Test]
    public void PublishedParameterNamesSupportConcurrentLookupsWithoutChangingEnumeration()
    {
        string sql = "SELECT " + string.Join(',', Enumerable.Range(1, 96).Select(i => "?" + i));
        var parsed = SqlParser.ParseForExecution(sql);
        var before = parsed.Parameters.ToArray();
        Parallel.For(0, 768, i =>
        {
            int index = i % 96 + 1;
            Assert.That(parsed.Parameters.TryGetValue("?" + index, out int value), Is.True);
            Assert.That(value, Is.EqualTo(index));
            Assert.That(parsed.Parameters.ContainsKey(":absent"), Is.False);
        });
        Assert.That(parsed.Parameters, Is.EqualTo(before));
        Assert.That(parsed.Parameters.Keys, Is.EqualTo(before.Select(pair => pair.Key)));
        Assert.That(parsed.Parameters.Values, Is.EqualTo(before.Select(pair => pair.Value)));
    }

    [Test]
    public void NamingPreviouslyAnonymousSlotsAcrossBitmapBoundaryMatchesNative()
    {
        string sql = "SELECT " + string.Join(',', Enumerable.Repeat("?", 130)) +
            ",?01,?1,?63,?063,?64,?064,?127,?0127,?128,?0128,?129,?0129,:last,?131";
        using var native = new NativeDatabase();
        var expected = native.InspectPrepare(sql);
        var parsed = SqlParser.ParseForExecution(sql);
        Assert.That(expected.Code, Is.Zero, expected.Error);
        Assert.That(parsed.ParameterCount, Is.EqualTo(expected.ParameterCount));
        foreach (var pair in parsed.Parameters) Assert.That(expected.Names[pair.Value - 1], Is.EqualTo(pair.Key));
        Assert.That(parsed.Parameters.Count, Is.EqualTo(expected.Names.Count(name => name is not null)));
    }

    [TestCaseSource(typeof(SqlParserTests), nameof(SqlParserTests.GrammarFamilies))]
    public void ExecutionValidationMatchesLosslessParser(string sql)
    {
        var full = SqlParser.Parse(sql);
        var execution = SqlParser.ParseForExecution(sql);
        Assert.Multiple(() =>
        {
            Assert.That(execution.Tokens, Is.EqualTo(full.Tokens));
            Assert.That(execution.TailOffset, Is.EqualTo(full.TailOffset));
            Assert.That(execution.ParameterCount, Is.EqualTo(full.ParameterCount));
            Assert.That(execution.Parameters, Is.EqualTo(full.Parameters));
            Assert.That(execution.IsEmpty, Is.False);
            Assert.That(execution.Syntax, Is.Null);
            Assert.That(full.Syntax?.Symbol, Is.EqualTo("input"));
        });
    }

    [TestCase("")]
    [TestCase("; ; -- tail")]
    [TestCase("/* only a comment */\0 SELECT !")]
    [TestCase(" ; SELECT ?0002, ?2, ?, :é, :é, ?1; SELECT ?999")]
    [TestCase("; /* 😀 */ SELECT window, over, filter FROM t; SELECT !")]
    [TestCase("SELECT count(*) FILTER /* ignored ; */ (WHERE 1) OVER window FROM t WINDOW window AS (); SELECT !")]
    [TestCase("CREATE TEMP TRIGGER tr AFTER INSERT ON t BEGIN SELECT CASE WHEN 1 THEN ';' END; SELECT 2; END; SELECT !")]
    public void FirstStatementAndEmptyTailsRetainNativeOffsets(string sql)
    {
        using var native = new NativeDatabase();
        native.Execute("CREATE TABLE t(window, over, filter)");
        var expected = native.InspectPrepare(sql);
        var full = SqlParser.Parse(sql);
        var execution = SqlParser.ParseForExecution(sql);
        Assert.Multiple(() =>
        {
            Assert.That(expected.Code, Is.Zero, expected.Error);
            Assert.That(full.TailOffset, Is.EqualTo(expected.Tail));
            Assert.That(execution.Tokens, Is.EqualTo(full.Tokens));
            Assert.That(execution.IsEmpty, Is.EqualTo(full.IsEmpty));
            Assert.That(execution.ParameterCount, Is.EqualTo(expected.ParameterCount));
        });
        foreach (var pair in execution.Parameters)
            Assert.That(expected.Names[pair.Value - 1], Is.EqualTo(pair.Key));
    }

    [TestCase("SELECT 'unterminated")]
    [TestCase("SELECT x'123'")]
    [TestCase("SELECT 1__2")]
    [TestCase("SELECT ?0")]
    [TestCase("SELECT ?32767")]
    [TestCase("SELECT 'é😀', FROM t")]
    [TestCase("CREATE TABLE t(a,)")]
    [TestCase("SELECT (1+")]
    [TestCase("SELECT FROM ?999999")]
    [TestCase("SELECT ) \u0001")]
    [TestCase("SELECT ) #bad")]
    [TestCase("SELECT ) 1__2")]
    public void ExecutionValidationPreservesGrammarErrors(string sql)
    {
        var full = Assert.Throws<SqlParseException>(() => SqlParser.Parse(sql))!;
        var execution = Assert.Throws<SqlParseException>(() => SqlParser.ParseForExecution(sql))!;
        Assert.Multiple(() =>
        {
            Assert.That(execution.Code, Is.EqualTo(full.Code));
            Assert.That(execution.ErrorOffset, Is.EqualTo(full.ErrorOffset));
            Assert.That(execution.Message, Is.EqualTo(full.Message));
        });
    }

    [TestCase(12)]
    [TestCase(256)]
    [TestCase(0)]
    public void ParameterErrorsRetainPriorityAfterGrammarFailureOrStackGrowth(int parserDepth)
    {
        var limits = new EngineLimits();
        limits.Set(LimitCategory.ParserDepth, parserDepth);
        limits.Set(LimitCategory.VariableNumber, 2);
        foreach (string sql in new[]
        {
            "SELECT ) ?1, ?2, ?3",
            "SELECT " + new string('(', 300) + "?0" + new string(')', 300)
        })
        {
            var expected = Assert.Throws<SqlParseException>(() => SqlParser.Parse(sql, limits))!;
            var actual = Assert.Throws<SqlParseException>(() => SqlParser.ParseForExecution(sql, limits))!;
            Assert.Multiple(() =>
            {
                Assert.That(actual.Code, Is.EqualTo(expected.Code));
                Assert.That(actual.ErrorOffset, Is.EqualTo(expected.ErrorOffset));
                Assert.That(actual.Message, Is.EqualTo(expected.Message));
                Assert.That(actual.Message, Does.Contain("variable"));
            });
            // The preceding failure may have rented a larger Lemon stack.
            // A subsequent parse must start with independent state.
            Assert.That(SqlParser.ParseForExecution("SELECT ?2", limits).ParameterCount, Is.EqualTo(2));
        }
    }

    [Test]
    public void ExecutionValidationRetainsDepthAndWholeInputLengthLimits()
    {
        var limits = new EngineLimits();
        limits.Set(LimitCategory.ParserDepth, 20);
        string sql = "SELECT " + new string('(', 50) + "1" + new string(')', 50);
        var full = Assert.Throws<SqlParseException>(() => SqlParser.Parse(sql, limits))!;
        var execution = Assert.Throws<SqlParseException>(() => SqlParser.ParseForExecution(sql, limits))!;
        Assert.That(execution.ErrorOffset, Is.EqualTo(full.ErrorOffset));
        limits.Set(LimitCategory.SqlLength, 10);
        Assert.That(Assert.Throws<SqlParseException>(() => SqlParser.ParseForExecution("SELECT 1; ignored trailing sql", limits))!.Code,
            Is.EqualTo(ResultCode.TooBig));
        Assert.That(SqlParser.ParseForExecution("SELECT 1\0 ignored trailing sql", limits).TailOffset, Is.EqualTo(8));
    }

    [Test]
    public void StateStackGrowthAndFailureRetainLemonDepthSemantics()
    {
        foreach (int depth in new[] { 127, 128, 255, 256, 1100 })
        {
            string sql = "SELECT " + new string('(', depth) + "?3" + new string(')', depth);
            var limits = new EngineLimits(); limits.Set(LimitCategory.ParserDepth, 0);
            var full = SqlParser.Parse(sql, limits); var execution = SqlParser.ParseForExecution(sql, limits);
            Assert.That(execution.Tokens, Is.EqualTo(full.Tokens));
            Assert.That(execution.ParameterCount, Is.EqualTo(full.ParameterCount));
            // Grow the pooled stack, then fail during a later push. A subsequent
            // parse must not see any retained state or skip the depth check.
            limits.Set(LimitCategory.ParserDepth, depth / 2);
            var expected = Assert.Throws<SqlParseException>(() => SqlParser.Parse(sql, limits))!;
            var actual = Assert.Throws<SqlParseException>(() => SqlParser.ParseForExecution(sql, limits))!;
            Assert.That(actual.ErrorOffset, Is.EqualTo(expected.ErrorOffset));
            Assert.That(actual.Message, Is.EqualTo(expected.Message));
            Assert.That(SqlParser.ParseForExecution("SELECT 1", limits).ParameterCount, Is.Zero);
        }
    }

    [Test]
    public void ExecutionValidationAvoidsLosslessTreeAllocationsAndTrailingTokenObjects()
    {
        const string sql = "select case when ?1 > 0 then abs(?1 + 2 * 3) else 0 end, cast('é' as text) collate nocase;";
        string tail = string.Concat(Enumerable.Repeat(" select ignored_identifier, 'unused' ;", 4096));
        string withTail = sql + tail;
        for (int i = 0; i < 16; i++) { _ = SqlParser.Parse(sql); _ = SqlParser.ParseForExecution(sql); _ = SqlParser.ParseForExecution(withTail); }
        long full = Allocations(() => SqlParser.Parse(sql));
        long execution = Allocations(() => SqlParser.ParseForExecution(sql));
        long trailing = Allocations(() => SqlParser.ParseForExecution(withTail));
        Assert.Multiple(() =>
        {
#if DEBUG
            Assert.That(execution, Is.LessThan(full), "Debug still omits the unused lossless reduction tree.");
#else
            Assert.That(execution, Is.LessThan(full / 2), "Execution should not allocate the unused lossless reduction tree.");
#endif
            Assert.That(trailing - execution, Is.LessThan(512L), "An unparsed tail must not require an encoded copy or token objects.");
            Assert.That(SqlTokenizer.Tokenize(withTail).Count, Is.GreaterThan(4096), "Public tokenization must still visit the complete input.");
        });

        static long Allocations(Func<ParsedSqlStatement> parse)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            var parsed = parse();
            long result = GC.GetAllocatedBytesForCurrentThread() - before;
            GC.KeepAlive(parsed);
            return result;
        }
    }

    [Test]
    public void KeywordTextIsOwnedOnceWithoutChangingAsciiOnlyMatchingOrContext()
    {
        const string sql = "SeLeCt ſelect, ıN, [select], `window`, \"over\", 'filter', é😀, window, over, filter";
        var tokens = SqlTokenizer.Tokenize(sql);
        Assert.That(tokens[0].Kind, Is.EqualTo(SqlTokenKind.SELECT));
        foreach (var token in tokens.Where(t => t.Kind != SqlTokenKind.COMMA).Skip(1))
            Assert.That(token.Kind, Is.EqualTo(token.Text == "'filter'" ? SqlTokenKind.STRING : SqlTokenKind.ID), token.Text);
        foreach (var token in tokens)
            Assert.That(SqlText.SliceUtf8(sql, token.Start, token.Length), Is.EqualTo(token.Text));
        Assert.That(SqlTokenizer.Tokenize("window", includeTrivia: true)[0].Kind, Is.EqualTo(SqlTokenKind.WINDOW));
        Assert.That(SqlTokenizer.Tokenize("window")[0].Kind, Is.EqualTo(SqlTokenKind.ID));
        Assert.That(SqlTokenizer.Tokenize("select \ud800")[1].Text, Is.EqualTo("\ufffd"));
    }

    [TestCase("\ufeff SELECT 'é😀''日' AS \"a😀\", $é::日(suffix), ?2; /* ignored */")]
    [TestCase("-- 😀\n; /* 日 */ select x'0aff', 0x7f_ff, 1_234.5_6e+2, .25 AS [é]")]
    [TestCase("SELECT 1 AS é\ufeff, 2 AS \"quoted\"\"name\", 3 AS `a``b`;")]
    [TestCase("SELECT '😀', 12é")]
    [TestCase("SELECT '😀', !")]
    [TestCase("SELECT '😀', x'é'")]
    [TestCase("SELECT 'a\ud800b', '\udc00';\0 trailing")]
    public void DirectTextTokenizationPreservesNativeByteOffsetsAndExactSpelling(string sql)
    {
        string normalized = Encoding.UTF8.GetString(Encoding.UTF8.GetBytes(sql));
        var all = SqlTokenizer.Tokenize(sql, includeTrivia: true);
        foreach (SqlToken token in all)
            Assert.That(SqlText.SliceUtf8(normalized, token.Start, token.Length), Is.EqualTo(token.Text));
        int nul = normalized.IndexOf('\0');
        Assert.That(all.Sum(t => t.Length), Is.EqualTo(Encoding.UTF8.GetByteCount(nul < 0 ? normalized : normalized[..nul])));
        using var native = new NativeDatabase();
        var expected = native.InspectPrepare(normalized);
        if (expected.Code == 0)
        {
            var parsed = SqlParser.ParseForExecution(sql);
            Assert.That(parsed.TailOffset, Is.EqualTo(expected.Tail));
            Assert.That(parsed.ParameterCount, Is.EqualTo(expected.ParameterCount));
        }
        else
        {
            var error = Assert.Throws<SqlParseException>(() => SqlParser.ParseForExecution(sql))!;
            Assert.That(error.ErrorOffset, Is.EqualTo(expected.Offset));
        }
    }

    [Test]
    public void SharedKeywordSpellingsPreserveEveryKeywordAndMixedCaseFallback()
    {
        foreach (var keyword in SqlGrammar.Keywords)
        foreach (string text in new[] { keyword.Key, keyword.Key.ToLowerInvariant(), keyword.Key[0] + keyword.Key[1..].ToLowerInvariant() })
        {
            SqlToken token = SqlTokenizer.Tokenize(text, includeTrivia: true).Single();
            Assert.That(token.Kind, Is.EqualTo(keyword.Value), text);
            Assert.That(token.Text, Is.EqualTo(text));
        }
    }

    [Test]
    public void GeneratedKeywordHashRejectsCollisionsAndIdentifierExtensionsLikeNative()
    {
        var inputs = new List<string> { "s", "_", "ſelect", "SELECT界", "ıNDEX", "select0", "select_" };
        foreach (string word in SqlGrammar.Keywords.Keys)
        {
            inputs.Add(word); inputs.Add(word.ToLowerInvariant()); inputs.Add(word[0] + word[1..].ToLowerInvariant());
            inputs.Add("_" + word); inputs.Add(word + "_"); inputs.Add(word + "0"); inputs.Add(word[..^1]);
        }
        var random = new Random(1072);
        const string alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz_0123456789";
        for (int i = 0; i < 3000; i++)
        {
            var chars = new char[random.Next(2, 21)]; chars[0] = (char)('a' + random.Next(26));
            for (int j = 1; j < chars.Length; j++) chars[j] = alphabet[random.Next(alphabet.Length)];
            inputs.Add(new string(chars));
        }
        foreach (string text in inputs)
        {
            SqlToken token = SqlTokenizer.Tokenize(text, includeTrivia: true).Single();
            Assert.That(token.Kind != SqlTokenKind.ID, Is.EqualTo(NativeDatabase.IsKeyword(text)), text);
            Assert.That(token.Text, Is.EqualTo(text));
        }
    }

    [TestCase("a or b and not c=2", "OR")]
    [TestCase("a == b", "==")]
    [TestCase("a <> b", "<>")]
    [TestCase("a != b", "!=")]
    [TestCase("a ->> '$.x'", "->>")]
    [TestCase("a is not distinct from b", "IS")]
    [TestCase("a is distinct from b", "IS NOT")]
    public void CanonicalOperatorLookaheadPreservesPrecedenceAndSpelling(string text, string expected)
    {
        var tokens = SqlParser.ParseForExecution("select " + text).Tokens;
        int index = 1;
        var expression = (BinaryExpression)ExpressionParser.Parse(tokens, ref index);
        Assert.Multiple(() =>
        {
            Assert.That(expression.Operator, Is.EqualTo(expected));
            Assert.That(index, Is.EqualTo(tokens.Count));
        });
        if (expected == "OR")
        {
            var and = (BinaryExpression)expression.Right;
            Assert.That(and.Operator, Is.EqualTo("AND"));
            Assert.That(((UnaryExpression)and.Right).Operator, Is.EqualTo("NOT"));
        }
    }

    [TestCase("a nOt LiKe 'x%'", "LIKE")]
    [TestCase("a nOt gLoB 'x*'", "GLOB")]
    [TestCase("a nOt ReGeXp 'x'", "REGEXP")]
    [TestCase("a nOt MaTcH 'x'", "MATCH")]
    public void MixedCaseNegatedPatternOperatorsRemainOwnedCanonicalNames(string text, string expected)
    {
        var tokens = SqlParser.ParseForExecution("select " + text).Tokens;
        int index = 1;
        var expression = (LikeExpression)ExpressionParser.Parse(tokens, ref index);
        Assert.Multiple(() =>
        {
            Assert.That(expression.Operator, Is.EqualTo(expected));
            Assert.That(expression.Negated, Is.True);
            Assert.That(index, Is.EqualTo(tokens.Count));
        });
    }

    [Test]
    public void ParsedSingleNamesKeepListDeconstructionAndRecordCopyBehavior()
    {
        var tokens = SqlParser.ParseForExecution("SELECT \"a\"\"b\"").Tokens;
        int index = 1;
        var name = (NameExpression)ExpressionParser.Parse(tokens, ref index);
        name.Deconstruct(out var parts);
        Assert.That(parts, Is.EqualTo(new[] { "a\"b" }));
        Assert.That(((IEnumerable)parts).Cast<string>(), Is.EqualTo(parts));
        Assert.Throws<ArgumentOutOfRangeException>(() => _ = parts[-1]);
        Assert.Throws<ArgumentOutOfRangeException>(() => _ = parts[1]);
        Assert.That(name.ToString(), Does.Contain("a\"b"));
        var copy = name with { };
        Assert.That(copy.Parts, Is.EqualTo(parts));
        Assert.That(copy.ToString(), Is.EqualTo(name.ToString()));
        var qualified = name with { Parts = new[] { "t", "other" } };
        Assert.That(qualified.Parts, Is.EqualTo(new[] { "t", "other" }));
        Assert.That(name.Parts, Is.EqualTo(new[] { "a\"b" }));
    }

    [Test]
    public void CallerNameListsRemainObservableAfterConstructionAndRecordCopy()
    {
        var parts = new List<string> { "a" };
        var name = new NameExpression(Parts: parts);
        var scope = new SqlNameScope();
        scope.Add(new("main", "t", null, "a", 0));
        scope.Add(new("main", "t", null, "b", 1));
        Assert.That(scope.Resolve(name).Column.Ordinal, Is.Zero);
        parts[0] = "b";
        Assert.That(scope.Resolve(name).Column.Ordinal, Is.EqualTo(1));
        var copy = NameExpression.FromSingle("a") with { Parts = parts };
        Assert.That(scope.Resolve(copy).Column.Ordinal, Is.EqualTo(1));
        parts.Insert(0, "t");
        Assert.That(scope.Resolve(name).Column.Ordinal, Is.EqualTo(1));
        Assert.That(scope.Resolve(copy).Column.Ordinal, Is.EqualTo(1));
        Assert.That(name.Parts, Is.SameAs(parts));
    }

    [TestCase(0), TestCase(1), TestCase(2)]
    public void ParsedSingleNamesKeepCheckingAmbiguityWhenScopeColumnsChange(int mutation)
    {
        var scope = new SqlNameScope();
        SqlColumnSymbol[] symbols = [new("main", "t", null, "a", 0), new("main", "t", null, "b", 1)];
        scope.AddRange(symbols);
        var name = NameExpression.FromSingle("a");
        Assert.That(scope.Resolve(name).Column.Ordinal, Is.Zero);
        var duplicate = new SqlColumnSymbol("main", "other", null, "a", 1);
        if (mutation == 0) scope.Add(duplicate);
        else if (mutation == 1) scope.AddRange([duplicate]);
        else ((SqlColumnSymbol[])scope.Columns)[1] = duplicate;
        Assert.That(Assert.Throws<SqlParseException>(() => scope.Resolve(name))!.Message, Does.Contain("ambiguous"));
    }

    [Test]
    public void NestedMetadataVisitsResolvedNameOnceAndKeepsCorrelationAndCollation()
    {
        var outer = new SqlNameScope();
        outer.Add(new("main", "t", null, "a", 0, Affinity.Integer, BuiltinCollation.NoCase));
        var inner = new SqlNameScope(outer);
        var parts = new CountingNameParts();
        SqlExpression expression = new NameExpression(parts);
        for (int i = 0; i < 24; i++)
            expression = (i % 3) switch
            {
                0 => new UnaryExpression("+", expression),
                1 => new CastExpression(expression, "TEXT"),
                _ => new CollateExpression(expression, "RTRIM")
            };
        var metadata = inner.Describe(expression);
        Assert.Multiple(() =>
        {
            Assert.That(metadata, Is.EqualTo(new SqlExpressionMetadata(Affinity.Text, BuiltinCollation.RTrim, true, 1)));
            Assert.That(parts.Reads, Is.EqualTo(1), "A wrapper must not recursively resolve the same operand multiple times.");
        });
    }

    [TestCase("'a''b'", "a'b")]
    [TestCase("\"a\"\"b\"", "a\"b")]
    [TestCase("`a``b`", "a`b")]
    [TestCase("[a''b]", "a''b")]
    public void IdentifierUnquotingPreservesDoubledDelimiters(string text, string expected)
        => Assert.That(SqlText.UnquoteIdentifier(text), Is.EqualTo(expected));

    private sealed class CountingNameParts : IReadOnlyList<string>
    {
        public int Reads { get; private set; }
        public int Count => 1;
        public string this[int index] { get { if (index != 0) throw new IndexOutOfRangeException(); Reads++; return "a"; } }
        public IEnumerator<string> GetEnumerator() { yield return "a"; }
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
