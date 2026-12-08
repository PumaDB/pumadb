extern alias Native;

using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using NativeConnection = Native::Microsoft.Data.Sqlite.SqliteConnection;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.SqliteParity;
using PumaDB.Storage;
using PumaDB.Values;
using static PumaDB.SqliteParityTests.M19PlanAssertions;
using static PumaDB.SqliteParityTests.M19CteMaterializationPlanTests;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteSlow"), Category("M19")]
internal sealed class M19WhereWorkTests
{
    private static readonly Lazy<JsonElement[]> Sources = new(() =>
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root,
            "tests/PumaDB.SqliteParityTests/UpstreamM19/manual-equivalents.json")));
        return document.RootElement.GetProperty("files").EnumerateArray().Where(f =>
            f.GetProperty("owner").GetString()!.EndsWith("/M19WhereWorkTests.cs", StringComparison.Ordinal)).Select(f => f.Clone()).ToArray();
    });
    private readonly Dictionary<string, JsonElement[]> _originals = [];

    private static IEnumerable<TestCaseData> Cases()
    {
        foreach (var source in Sources.Value)
        foreach (var item in source.GetProperty("cases").EnumerateArray())
        foreach (var parameter in item.GetProperty("parameters").EnumerateArray())
            yield return new TestCaseData(source, item.Clone(), Enum.Parse<Durability>(parameter.GetProperty("durability").GetString()!))
                .SetName(parameter.GetProperty("managedTest").GetString()!);
    }

    [TestCaseSource(nameof(Cases))]
    public void OriginalWhereQueriesKeepTypedRowsAndActualAccessWork(JsonElement source, JsonElement item, Durability mode)
    {
        CheckOriginal(source, item);
        string id = item.GetProperty("id").GetString()!, kind = item.GetProperty("kind").GetString()!;
        string sql = Modern(item.GetProperty("sql").GetString()!);
        M19UnusedJoinTests.WithDatabases(mode, (db, native) =>
        {
            // Replay every preceding expanded call and its original typed Tcl
            // bindings. This retains the 100/1,000-row loops and all transaction
            // boundaries, rather than substituting a small similar fixture.
            foreach (var call in source.GetProperty("sqlCalls").EnumerateArray().Take(item.GetProperty("setupEndCall").GetInt32()))
            {
                string setup = Modern(call.GetProperty("sql").GetString()!)
                    .Replace("synchronous=NORMAL", "synchronous=" + mode, StringComparison.Ordinal);
                var bindings = call.GetProperty("bindings");
                if (call.GetProperty("error").ValueKind == JsonValueKind.Null)
                {
                    NativeSql(native, setup, bindings);
                    ManagedSql(db, setup, bindings, out _, out _);
                }
                else
                {
                    var expected = Assert.Throws<Native::Microsoft.Data.Sqlite.SqliteException>(() => NativeSql(native, setup, bindings));
                    var actual = Assert.Throws<EngineException>(() => ManagedSql(db, setup, bindings, out _, out _));
                    Assert.That(actual!.Message, Is.EqualTo(call.GetProperty("error").GetString()));
                    Assert.That(expected!.SqliteExtendedErrorCode, Is.EqualTo((int)actual.Code));
                }
            }

            if (kind == "graph") Assert.That(Words(NativeGraph(native, sql)), Is.EqualTo(Words(item.GetProperty("nativeGraph").GetString()!)));
            bool mutation = kind == "legacy" || Regex.IsMatch(sql, @"^\s*(BEGIN|UPDATE|DELETE)\b", RegexOptions.IgnoreCase);
            if (mutation)
            {
                var expected = NativeSql(native, sql);
                long work = 0;
                db.SetProgressHandler(1, () => { work++; return false; });
                Cell[][] actual; long scans, sorts;
                try { actual = ManagedSql(db, sql, default, out scans, out sorts); }
                finally { db.SetProgressHandler(0, null); }
                Compare.Rows(expected, actual, "ordered");
                if (kind == "legacy")
                    Compare.Rows(new[] { 1L, 2, 1, 2 }.Select(n => new[] { Cell.From(n) }).ToArray(), expected, "ordered");
                else
                {
                    CheckRecordedRows(expected);
                    Assert.That(scans, Is.EqualTo(item.GetProperty("managedScanVisits").GetInt64()));
                    Assert.That(sorts, Is.EqualTo(item.GetProperty("sorts").GetInt64()));
                }
                Assert.That(work, Is.LessThan(1024));
                CheckState();
                if (!db.AutoCommit) { Both("ROLLBACK"); CheckState(); }
                return;
            }

            using var statement = db.Prepare(sql).Statement;
            Assert.That(statement, Is.Not.Null, db.LastError?.Message);
            Check(original: true); Check(original: true);
            Both("SAVEPOINT original_where");
            if (id.StartsWith("where2-2.", StringComparison.Ordinal)) Both("UPDATE x1 SET b=2 WHERE a=25");
            else if (id.StartsWith("where2-6.12", StringComparison.Ordinal) || id is "where2-6.21" or "where2-6.22" or "where2-6.23")
                Both("INSERT INTO t2249a(a) VALUES('hello')");
            else if (id == "where2-9.2") Both("INSERT INTO t10 VALUES(1,1001,1001)");
            else if (id.StartsWith("where2-", StringComparison.Ordinal)) Both("UPDATE t1 SET y=y+3 WHERE w=6");
            else if (id.StartsWith("where7-", StringComparison.Ordinal)) Both("UPDATE t1 SET b=3,c=6 WHERE a=1");
            else Both("UPDATE t1 SET b=NULL WHERE a=1");
            Check(original: false);
            Both("ROLLBACK TO original_where;RELEASE original_where"); Check(original: true);

            if (kind == "program" && sql.Contains("random()", StringComparison.Ordinal))
            {
                // A non-deterministic callback makes the original random()
                // opcode's per-row obligation directly observable on both APIs.
                long managedCalls = 0, nativeCalls = 0;
                using var callback = db.RegisterScalar("m19_order", 0, (context, _) => context.SetResult(SqlValue.FromInteger(--managedCalls)));
                native.CreateFunction("m19_order", () => --nativeCalls);
                string observed = sql.Replace("random()", "m19_order()", StringComparison.Ordinal);
                using var probe = db.Prepare(observed).Statement!;
                for (int repeat = 0; repeat < 2; repeat++)
                {
                    managedCalls = nativeCalls = 0;
                    Compare.Rows(Query(native, observed), Read(probe), "ordered");
                    Assert.That(nativeCalls, Is.EqualTo(-50));
                    Assert.That(managedCalls, Is.EqualTo(nativeCalls));
                    Assert.That(probe.GetStatus(StatementStatus.Sorts, true), Is.EqualTo(1));
                    Assert.That(probe.Reset(), Is.EqualTo(ResultCode.Ok));
                }
            }
            CheckState();

            void Check(bool original)
            {
                var expected = Query(native, sql);
                if (original) CheckRecordedRows(expected);
                long work = 0;
                db.SetProgressHandler(1, () => { work++; return false; });
                Cell[][] actual;
                try { actual = Read(statement!); }
                finally { db.SetProgressHandler(0, null); }
                string ordering = kind == "program" || !sql.Contains("ORDER BY", StringComparison.OrdinalIgnoreCase) ? "multiset" : "ordered";
                Compare.Rows(expected, actual, ordering);
                long scans = statement!.GetStatus(StatementStatus.FullScanSteps, true);
                if (item.TryGetProperty("managedScanVisits", out var visits)) Assert.That(scans, Is.EqualTo(visits.GetInt64()));
                else Assert.That(scans, Is.LessThanOrEqualTo(kind == "program" ? 51 : 2));
                Assert.That(statement.GetStatus(StatementStatus.Sorts, true), Is.EqualTo(item.GetProperty("sorts").GetInt64()));
                Assert.That(work, Is.LessThan(id == "where2-9.2" ? 32 : id.StartsWith("where7-", StringComparison.Ordinal) ? 32 : 512));
                if (item.TryGetProperty("expectedAccess", out var access))
                {
                    string[] expectedAccess = access.EnumerateArray().Select(a => a[0].GetString() + " " + a[1].GetString()).Order(StringComparer.Ordinal).ToArray();
                    Assert.That(Access(statement.GetQueryPlan().Select(p => p.Detail)), Is.EqualTo(expectedAccess));
                    Assert.That(Access(Query(native, "EXPLAIN QUERY PLAN " + sql).Select(r => (string)r[3].ToValue()!)), Is.EqualTo(expectedAccess));
                }
                if (kind == "graph")
                {
                    Assert.That(statement.GetQueryPlan().Count(p => p.Detail.StartsWith("MULTI-INDEX OR", StringComparison.Ordinal)), Is.EqualTo(1));
                    Assert.That(statement.GetQueryPlan().Count(p => p.Detail.StartsWith("SEARCH t2 ", StringComparison.Ordinal)), Is.EqualTo(2));
                    Assert.That(work, Is.LessThan(32), "Both original joins must use bounded OR searches");
                }
                Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
            }

            void CheckRecordedRows(Cell[][] expected)
            {
                if (item.TryGetProperty("nativeRows", out var rows))
                    Compare.Rows(rows.EnumerateArray().Select(r => r.EnumerateArray().Select(OriginalCell).ToArray()).ToArray(), expected,
                        sql.Contains("ORDER BY", StringComparison.OrdinalIgnoreCase) ? "ordered" : "multiset", "Immutable original typed rows");
            }
            void CheckState()
            {
                Compare.Rows(Query(native, "SELECT changes(),total_changes(),last_insert_rowid()"),
                    M19DeleteLegacyTests.All(db, "SELECT changes(),total_changes(),last_insert_rowid()"), "ordered");
                foreach (var row in Query(native, "SELECT name FROM sqlite_schema WHERE type='table' AND name NOT LIKE 'sqlite_%' ORDER BY name"))
                {
                    string query = "SELECT rowid,* FROM \"" + ((string)row[0].ToValue()!).Replace("\"", "\"\"", StringComparison.Ordinal) + "\" ORDER BY rowid";
                    Compare.Rows(Query(native, query), M19DeleteLegacyTests.All(db, query), "ordered");
                }
                Compare.Rows(Query(native, "PRAGMA integrity_check"), M19DeleteLegacyTests.All(db, "PRAGMA integrity_check"), "ordered");
            }
            void Both(string text) { Execute(native, text); db.Execute(text); }
        });
    }

    private void CheckOriginal(JsonElement source, JsonElement item)
    {
        string path = source.GetProperty("path").GetString()!;
        if (!_originals.TryGetValue(path, out var events))
        {
            byte[] bytes = File.ReadAllBytes(Path.Combine(Oracle.Root, "vendor/sqlite/source", path));
            Assert.That(Convert.ToHexStringLower(SHA256.HashData(bytes)), Is.EqualTo(source.GetProperty("sourceSha256").GetString()));
            events = M19TclAdapterTests.Run(Encoding.UTF8.GetString(bytes), "native", sourceFileName: Path.GetFileName(path), timeoutSeconds: 120);
            var assertions = events.Where(e => e.GetProperty("kind").GetString() == "assertion-end").ToArray();
            Assert.That(assertions, Has.Length.EqualTo(source.GetProperty("originalCount").GetInt32()));
            Assert.That(assertions.All(e => e.GetProperty("status").GetString() == "passed"), Is.True);
            var calls = events.Where(e => e.GetProperty("kind").GetString() == "sql-start").ToArray();
            var setup = source.GetProperty("sqlCalls");
            for (int i = 0; i < setup.GetArrayLength(); i++)
            {
                using var detail = JsonDocument.Parse(calls[i].GetProperty("detail").GetString()!);
                Assert.That(detail.RootElement.GetProperty("sql").GetString(), Is.EqualTo(setup[i].GetProperty("sql").GetString()));
                Assert.That(JsonNode.DeepEquals(JsonNode.Parse(detail.RootElement.GetProperty("parameters").GetRawText()),
                    JsonNode.Parse(setup[i].GetProperty("bindings").GetRawText())), Is.True);
            }
            _originals.Add(path, events);
        }
        var entry = events.Where(e => e.GetProperty("kind").GetString() == "assertion-end" &&
            e.GetProperty("id").GetString() == item.GetProperty("id").GetString()).ElementAt(item.GetProperty("occurrence").GetInt32() - 1);
        using var golden = JsonDocument.Parse(entry.GetProperty("detail").GetString()!);
        Assert.That(golden.RootElement.GetProperty("expected").GetString(), Is.EqualTo(item.GetProperty("originalExpected").GetString()));
        Assert.That(Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(golden.RootElement.GetProperty("command").GetString()!))),
            Is.EqualTo(item.GetProperty("commandSha256").GetString()));
    }

    private static string[] Access(IEnumerable<string> details) => details.Select(detail =>
    {
        var match = Regex.Match(detail, @"^(?:SCAN|SEARCH) (?:\w+ AS )?(\w+)(?: USING.*? INDEX (\w+))?");
        return match.Success ? match.Groups[1].Value + " " + (match.Groups[2].Success ? match.Groups[2].Value : "*") : null;
    }).Where(s => s is not null).Select(s => s!).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();

    private static string Modern(string sql) => Regex.Replace(sql, @"PRAGMA\s+count_changes\s*=\s*(ON|OFF)\s*;", "", RegexOptions.IgnoreCase);

    private static Cell[][] NativeSql(NativeConnection db, string sql, JsonElement bindings = default)
    {
        using var command = db.CreateCommand(); command.CommandText = sql;
        if (bindings.ValueKind == JsonValueKind.Array)
            foreach (var binding in bindings.EnumerateArray())
                command.Parameters.AddWithValue(binding.GetProperty("Name").GetString()!,
                    OriginalCell(binding.GetProperty("Value")).ToValue());
        using var reader = command.ExecuteReader(); var rows = new List<Cell[]>();
        do { while (reader.Read()) rows.Add(Enumerable.Range(0, reader.FieldCount).Select(i => Cell.From(reader.GetValue(i))).ToArray()); }
        while (reader.NextResult());
        return rows.ToArray();
    }

    private static Cell[][] ManagedSql(Database db, string sql, JsonElement bindings, out long scans, out long sorts)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(sql); var rows = new List<Cell[]>(); int offset = 0;
        scans = sorts = 0;
        while (offset < bytes.Length)
        {
            var prepared = db.Prepare(bytes.AsSpan(offset)); using var statement = prepared.Statement;
            if (prepared.Code != ResultCode.Ok) throw new EngineException(prepared.Code, db.LastError?.Message ?? "Preparation failed");
            Assert.That(prepared.ConsumedUtf8Bytes, Is.Positive); offset += prepared.ConsumedUtf8Bytes;
            if (statement is null) continue;
            if (bindings.ValueKind == JsonValueKind.Array)
                foreach (var binding in bindings.EnumerateArray())
                {
                    int index = statement.FindParameter(Encoding.UTF8.GetBytes(binding.GetProperty("Name").GetString()!));
                    if (index == 0) continue;
                    object? value = OriginalCell(binding.GetProperty("Value")).ToValue();
                    SqlValue cell = value switch { null or DBNull => SqlValue.Null, long n => SqlValue.FromInteger(n), double n => SqlValue.FromReal(n),
                        byte[] blob => SqlValue.FromBlob(blob), string text => SqlValue.FromText(text), _ => throw new AssertionException("Unexpected original binding") };
                    Assert.That(statement.BindValue(index, cell), Is.EqualTo(ResultCode.Ok));
                }
            ResultCode code;
            while ((code = statement.Step()) == ResultCode.Row)
                rows.Add(Enumerable.Range(0, statement.ColumnCount).Select(i => CellValue(statement.CopyValue(i))).ToArray());
            if (code != ResultCode.Done) throw new EngineException(code, db.LastError?.Message ?? "Execution failed");
            scans += statement.GetStatus(StatementStatus.FullScanSteps);
            sorts += statement.GetStatus(StatementStatus.Sorts);
        }
        return rows.ToArray();
    }

    private static Cell OriginalCell(JsonElement value)
    {
        string type = value.GetProperty("Type").GetString()!, text = value.GetProperty("Value").GetString()!;
        return type == "text-utf8" ? Cell.From(Encoding.UTF8.GetString(Convert.FromHexString(text))) : new(type, text);
    }
}
