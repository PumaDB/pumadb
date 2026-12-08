using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Tests.Native;

namespace PumaDB.Tests;

[TestFixture]
public sealed class M19DefaultBooleanTests
{
    [TestCase("'00:12:34'"), TestCase("'01:00:00'"), TestCase("2"), TestCase("NULL")]
    [TestCase("'é0'"), TestCase("x'00'"), TestCase("CAST('00' AS FALSE)")]
    [TestCase("CASE WHEN true THEN '00:00:00' ELSE '1' END")]
    public void DefaultsRetainNativeIsComparisonInsteadOfSelectTruthConversion(string operand)
    {
        using var native = new NativeDatabase();
        using var managed = Database.Open(":memory:");
        string[] operators = ["IS FALSE", "IS NOT FALSE", "IS TRUE", "IS NOT TRUE"];
        string sql = "CREATE TABLE t(id INTEGER PRIMARY KEY," +
            string.Join(',', operators.Select((op, i) => $"c{i} DEFAULT ({operand} {op})")) + ");";
        native.Execute(sql);
        managed.Execute(sql);
        foreach (string insert in new[] { "INSERT INTO t DEFAULT VALUES", "INSERT INTO t(id) SELECT 10" })
        {
            native.Execute(insert);
            managed.Execute(insert);
        }
        Compare(native, managed, "SELECT quote(c0),quote(c1),quote(c2),quote(c3) FROM t ORDER BY id");
        Compare(native, managed, "SELECT " + string.Join(',', operators.Select(op => $"quote({operand} {op})")));
        Compare(native, managed, "SELECT name,quote(dflt_value) FROM pragma_table_info('t') ORDER BY cid");
    }

    [TestCase(0), TestCase(1), TestCase(23)]
    public void OriginalFuzz4DefaultDoesNotDependOnTheUtcHour(int hour)
    {
        using var managed = Database.Open(":memory:", new DatabaseOptions
        {
            Clock = () => new DateTimeOffset(2026, 11, 1, hour, 12, 34, TimeSpan.Zero)
        });
        managed.Execute("CREATE TABLE t(x NOT NULL DEFAULT (CURRENT_TIME IS NOT FALSE));INSERT INTO t DEFAULT VALUES");
        Assert.That(managed.Query("SELECT x FROM t")[0][0].Integer, Is.EqualTo(1));
        Assert.That(managed.Query("SELECT CURRENT_TIME IS NOT FALSE")[0][0].Integer, Is.EqualTo(hour == 0 ? 0 : 1));
    }

    [Test]
    public void DefaultsDoNotResolveBooleanNamesAgainstSuppliedColumns()
    {
        using var native = new NativeDatabase();
        using var managed = Database.Open(":memory:");
        const string sql = "CREATE TABLE t(\"false\",\"true\",a DEFAULT false,b DEFAULT true);" +
            "INSERT INTO t(\"false\",\"true\") VALUES(41,42)";
        native.Execute(sql);
        managed.Execute(sql);
        Compare(native, managed, "SELECT quote(a),quote(b) FROM t");
    }

    [TestCase(false), TestCase(true)]
    public void ReplacementForeignKeysAndReopeningUseTheSameDefaultRules(bool updateParent)
    {
        string folder = StorageTests.NewDirectory();
        try
        {
            string nativePath = Path.Combine(folder, "native.db"), managedPath = Path.Combine(folder, "managed.db");
            const string setup = "PRAGMA foreign_keys=ON;CREATE TABLE p(id PRIMARY KEY);INSERT INTO p VALUES(0),(1),(2);" +
                "CREATE TABLE c(x DEFAULT(2 IS TRUE) REFERENCES p ON DELETE SET DEFAULT ON UPDATE SET DEFAULT);INSERT INTO c VALUES(2);" +
                "CREATE TABLE t(x NOT NULL DEFAULT(2 IS TRUE),y GENERATED ALWAYS AS (2 IS TRUE));";
            using (var native = new NativeDatabase(nativePath))
            using (var managed = Database.Open(managedPath))
            {
                native.Execute("PRAGMA journal_mode=WAL;" + setup);
                managed.Execute(setup);
            }
            using var reopenedNative = new NativeDatabase(nativePath);
            using var reopenedManaged = Database.Open(managedPath);
            string mutate = "PRAGMA foreign_keys=ON;" +
                (updateParent ? "UPDATE p SET id=3 WHERE id=2;" : "DELETE FROM p WHERE id=2;") +
                "INSERT OR REPLACE INTO t(x) VALUES(NULL);UPDATE OR REPLACE t SET x=NULL";
            reopenedNative.Execute(mutate);
            reopenedManaged.Execute(mutate);
            Compare(reopenedNative, reopenedManaged, "SELECT quote(x) FROM c");
            Compare(reopenedNative, reopenedManaged, "SELECT quote(x),quote(y) FROM t");
        }
        finally { Directory.Delete(folder, recursive: true); }
    }

    [Test]
    public void DefaultNormalizationPreservesFunctionCollationAndQuotedTextNames()
    {
        using var managed = Database.Open(":memory:");
        using var function = managed.RegisterScalar("true", 0, (context, _) => context.SetResult(17));
        using var collation = managed.RegisterCollation("false", (a, b) => a.SequenceCompareTo(b));
        managed.Execute("CREATE TABLE t(a DEFAULT(true()),b DEFAULT('étrue' COLLATE false)," +
            "c DEFAULT(CAST('12' AS FALSE)),d DEFAULT('false'));INSERT INTO t DEFAULT VALUES");
        var row = managed.Query("SELECT a,b,c,d FROM t")[0];
        Assert.That(row[0].Integer, Is.EqualTo(17));
        Assert.That(row[1].GetText(), Is.EqualTo("étrue"));
        Assert.That(row[2].Integer, Is.EqualTo(12));
        Assert.That(row[3].GetText(), Is.EqualTo("false"));
    }

    private static void Compare(NativeDatabase native, Database managed, string sql)
    {
        var expected = native.Query(sql);
        Assert.That(expected.ResultCode, Is.Zero, expected.Error);
        Assert.That(managed.Query(sql).Select(row => row.Select(cell => cell.GetText()).ToArray()),
            Is.EqualTo(expected.Rows.Select(row => row.Select(cell => cell.Text).ToArray())), sql);
    }
}
