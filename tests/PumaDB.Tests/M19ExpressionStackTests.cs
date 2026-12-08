using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Sql;
using PumaDB.Tests.Native;
using PumaDB.Values;
using PumaDB.Vm;

namespace PumaDB.Tests;

[TestFixture, NonParallelizable]
public sealed class M19ExpressionStackTests
{
    [TestCase(1232)]
    [TestCase(1459)]
    [TestCase(4045)]
    [TestCase(6158)]
    public void OriginalFuzzExpressionsCompleteOnAOneMiBStack(int sqlId)
    {
        string root = RepositoryRoot();
        byte[] sql;
        using (var corpus = new NativeDatabase(Path.Combine(root, "vendor/sqlite/source/test/fuzzdata5.db"), readOnly: true))
            sql = corpus.Query("SELECT CAST(sqltext AS BLOB) FROM xsql WHERE sqlid=?1", NativeValue.From(sqlId)).Rows[0][0].Blob!;

        OnSmallStack(() =>
        {
            using var native = new NativeDatabase();
            using var managed = Database.Open(":memory:");
            // Keep the original bytes, including malformed UTF-8 parameter
            // names and NUL tails. These valid expressions exhausted Debug
            // binding/evaluation frames on the Windows main thread.
            var expected = native.InspectPrepare(sql);
            var actual = managed.Prepare(sql);
            using var statement = actual.Statement;
            Assert.That(expected.Code, Is.Zero);
            Assert.That(actual.Code, Is.EqualTo(ResultCode.Ok));
            Assert.That(statement, Is.Not.Null);
            Assert.That(statement!.ParameterCount, Is.EqualTo(expected.ParameterCount));
            native.Execute(sql.AsSpan());
            ResultCode code;
            while ((code = statement.Step()) == ResultCode.Row) { }
            Assert.That(code, Is.EqualTo(ResultCode.Done));
            Assert.That(managed.Query("SELECT 42")[0][0].Integer, Is.EqualTo(42));
        });
    }

    [TestCase("GLOB", 250)]
    [TestCase("NOTNULL", 250)]
    [TestCase("|", 900)]
    public void DeepOperatorsRetainNativeRowsOnAOneMiBStack(string operation, int terms)
    {
        OnSmallStack(() =>
        {
            using var native = new NativeDatabase();
            using var managed = Database.Open(":memory:");
            string expression = operation switch
            {
                "GLOB" => "'x'" + string.Concat(Enumerable.Repeat(" GLOB trim('x')", terms)),
                "NOTNULL" => "1" + string.Concat(Enumerable.Repeat(" NOTNULL > 0", terms)),
                _ => string.Join('|', Enumerable.Repeat("length('a')", terms))
            };
            string sql = "SELECT " + expression;
            BuiltinFunctionTests.AssertRows(native.Query(sql).Rows, managed.Query(sql));
        });
    }

    [TestCase(8, false), TestCase(80, false)]
    [TestCase(8, true), TestCase(80, true)]
    public void DeepValueChainsRetainRowOverrides(int depth, bool omitted)
    {
        using var db = Database.Open(":memory:");
        // A grouping key or already-proven predicate replaces its complete
        // subtree. Evaluating the original missing name would be an error.
        var replaced = new BinaryExpression("+", new NameExpression(["missing"]), new LiteralExpression(SqlValue.FromInteger(2)));
        SqlExpression expression = replaced;
        for (int i = 0; i < depth; i++)
            expression = new BinaryExpression("+", expression, new LiteralExpression(SqlValue.FromInteger(1)));
        var row = new SqlRow([]);
        if (omitted)
        {
            row.OmittedExpressions = new();
            row.OmittedExpressions.Add(replaced);
        }
        else row.AggregateValues = new() { [replaced] = SqlValue.FromInteger(37) };
        Assert.That(ExpressionRuntime.Evaluate(db, expression, row, []).Integer, Is.EqualTo(depth + (omitted ? 1 : 37)));
    }

    [Test]
    public void DeepValueChainsPreserveCallbackOrderAndNullPropagation()
    {
        using var db = Database.Open(":memory:");
        var seen = new List<long>();
        using var function = db.RegisterScalar("observe", 1, (context, arguments) =>
        {
            long value = arguments[0].Integer;
            seen.Add(value);
            context.SetResult(value == 60 ? SqlValue.Null : SqlValue.FromInteger(value));
        });
        string sql = "SELECT " + string.Join('|', Enumerable.Range(0, 120).Select(i => $"observe({i})"));
        Assert.That(db.Query(sql)[0][0].Type, Is.EqualTo(StorageClass.Null));
        Assert.That(seen, Is.EqualTo(Enumerable.Range(0, 120).Select(i => (long)i)));
    }

    private static void OnSmallStack(Action action)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try { action(); }
            catch (Exception error) { failure = error; }
        }, 1024 * 1024);
        thread.Start();
        Assert.That(thread.Join(TimeSpan.FromSeconds(30)), Is.True);
        if (failure is not null)
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
    }

    private static string RepositoryRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
            if (File.Exists(Path.Combine(directory.FullName, "vendor/sqlite/upstream.json"))) return directory.FullName;
        throw new DirectoryNotFoundException("Repository root not found.");
    }
}
