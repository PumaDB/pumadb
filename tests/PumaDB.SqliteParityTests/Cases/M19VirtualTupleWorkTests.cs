extern alias Native;

using System.Text.Json;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.SqliteParity;
using PumaDB.Storage;
using PumaDB.Values;
using static PumaDB.SqliteParityTests.M19PlanAssertions;
using static PumaDB.SqliteParityTests.M19CteMaterializationPlanTests;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19VirtualTupleWorkTests
{
    private static readonly Lazy<JsonElement[]> Original = new(() => M19TclAdapterTests.Run(
        File.ReadAllText(Path.Combine(Oracle.Root, "vendor/sqlite/source/test/rowvaluevtab.test")),
        "native", sourceFileName: "rowvaluevtab.test"));

    private static IEnumerable<TestCaseData> Cases()
    {
        using var ledger = JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root,
            "tests/PumaDB.SqliteParityTests/UpstreamM19/manual-equivalents.json")));
        var file = ledger.RootElement.GetProperty("files").EnumerateArray().Single(f =>
            f.GetProperty("owner").GetString()!.EndsWith("/M19VirtualTupleWorkTests.cs", StringComparison.Ordinal));
        string setup = file.GetProperty("cases")[0].GetProperty("sql").GetString()!;
        foreach (var item in file.GetProperty("cases").EnumerateArray())
        foreach (var parameter in item.GetProperty("parameters").EnumerateArray())
            yield return new TestCaseData(item.Clone(), setup, Enum.Parse<Durability>(parameter.GetProperty("durability").GetString()!))
                .SetName(parameter.GetProperty("managedTest").GetString()!);
    }

    [TestCaseSource(nameof(Cases))]
    public void OriginalTupleCasesPreserveNativeVFilterAndManagedBoundedWork(JsonElement item, string setup, Durability mode)
    {
        string id = item.GetProperty("id").GetString()!, sql = item.GetProperty("sql").GetString()!;
        int occurrence = item.GetProperty("occurrence").GetInt32();
        var original = Original.Value.Where(e => e.GetProperty("kind").GetString() == "assertion-end" &&
            e.GetProperty("id").GetString() == id).ElementAt(occurrence - 1);
        Assert.That(original.GetProperty("status").GetString(), Is.EqualTo("passed"));
        using var detail = JsonDocument.Parse(original.GetProperty("detail").GetString()!);
        Assert.That(Words(detail.RootElement.GetProperty("expected").GetString()!), Is.EqualTo(Words(item.GetProperty("originalGolden").GetString()!)));

        M19UnusedJoinTests.WithDatabases(mode, (db, native) =>
        {
            const string declaration = "CREATE VIRTUAL TABLE e1 USING echo(t1);";
            Execute(native, setup.Replace(declaration, "CREATE VIEW e1 AS SELECT rowid,* FROM t1", StringComparison.Ordinal));
            var module = new TclWorker.SchemaEchoModule(indexed: true);
            var filters = new List<(string? Sql, SqlValue[] Values)>();
            int read = 0;
            module.Filtered = (_, text, arguments) => filters.Add((text, arguments.Select(a => a.Value).ToArray()));
            module.RowRead = () => read++;
            db.RegisterModule("echo", module);
            db.Execute(setup);
            Assert.That(db.Query("SELECT count(*) FROM t1")[0][0].Integer, Is.EqualTo(10009));
            if (id.EndsWith(".0", StringComparison.Ordinal))
            {
                Compare.Rows(Query(native, "SELECT rowid,a,b,c FROM t1 ORDER BY rowid"),
                    db.Query("SELECT rowid,a,b,c FROM t1 ORDER BY rowid").Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered");
                return;
            }
            bool work = id.EndsWith('f');
            string? filter = work ? item.GetProperty("originalGolden").GetString()!.Trim().Trim('{', '}') : null;
            using var statement = db.Prepare(sql).Statement!;
            Assert.That(statement, Is.Not.Null, db.LastError?.Message);
            if (work) Assert.That(statement.GetQueryPlan().Single(p => p.Detail.Contains("VIRTUAL TABLE INDEX")).Detail, Does.EndWith(":" + filter));
            Run(null);
            if (sql.Contains('?'))
                foreach (var binding in new long?[][] { [2, 2], [2, 3], [1, 2], [99, 1], [null, 2], [2, 2] }) Run(binding);
            Execute(native, "SAVEPOINT s;UPDATE t1 SET a='changed' WHERE b=2 AND c=2");
            db.Execute("SAVEPOINT s;UPDATE t1 SET a='changed' WHERE b=2 AND c=2");
            Run(sql.Contains('?') ? [2, 2] : null);
            Execute(native, "ROLLBACK TO s;RELEASE s"); db.Execute("ROLLBACK TO s;RELEASE s");
            Run(sql.Contains('?') ? [2, 2] : null);

            void Run(long?[]? binding)
            {
                if (binding is not null)
                    for (int i = 0; i < binding.Length; i++)
                        if (binding[i] is { } value) statement.Bind(i + 1, value); else statement.BindNull(i + 1);
                string nativeSql = sql;
                foreach (long? value in binding ?? [null, null])
                {
                    int at = nativeSql.IndexOf('?');
                    if (at >= 0) nativeSql = nativeSql[..at] + (value?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "NULL") + nativeSql[(at + 1)..];
                }
                filters.Clear(); read = 0;
                Compare.Rows(Query(native, nativeSql), Read(statement), "ordered");
                Assert.That(read, Is.LessThanOrEqualTo(9), "Actual indexed filter excludes the 10,000 unrelated NULL rows");
                if (work)
                {
                    Assert.That(filters, Has.Count.EqualTo(1));
                    Assert.That(filters[0].Sql, Is.EqualTo(filter));
                    long?[] expected = binding is not null ? [binding[0]] :
                        filter!.Contains("AND b <=", StringComparison.Ordinal) ? [1, 2] : sql.Contains('?') ? [null] : [2];
                    Assert.That(filters[0].Values.Select(v => v.Type == StorageClass.Null ? (long?)null : v.Integer), Is.EqualTo(expected));
                }
                Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
            }
        });
    }
}
