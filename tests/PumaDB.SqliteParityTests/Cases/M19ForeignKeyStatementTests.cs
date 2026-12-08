extern alias Native;

using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.SqliteParity;
using PumaDB.Storage;
using SQLitePCL;
using static PumaDB.SqliteParityTests.M19PlanAssertions;
using static PumaDB.SqliteParityTests.M19UnusedJoinTests;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19ForeignKeyStatementTests
{
    private static readonly Lazy<JsonElement[]> Original = new(() => M19TclAdapterTests.Run(
        File.ReadAllText(Path.Combine(Oracle.Root, "vendor/sqlite/source/test/fkey8.test")),
        "native", sourceFileName: "fkey8.test"));

    private static IEnumerable<TestCaseData> Cases()
    {
        using var ledger = JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root,
            "tests/PumaDB.SqliteParityTests/UpstreamM19/manual-equivalents.json")));
        var source = ledger.RootElement.GetProperty("files").EnumerateArray().Single(f =>
            f.GetProperty("owner").GetString()!.EndsWith("/M19ForeignKeyStatementTests.cs", StringComparison.Ordinal));
        foreach (var item in source.GetProperty("cases").EnumerateArray())
        foreach (var parameter in item.GetProperty("parameters").EnumerateArray())
            yield return new TestCaseData(item.Clone(), Enum.Parse<Durability>(parameter.GetProperty("durability").GetString()!))
                .SetName(parameter.GetProperty("managedTest").GetString()!);
    }

    [TestCaseSource(nameof(Cases))]
    public void OriginalForeignKeyPreparationRetainsActionsAndStatementRollback(JsonElement item, Durability mode)
    {
        string id = item.GetProperty("id").GetString()!;
        var originals = Original.Value.Where(e => e.GetProperty("kind").GetString() == "assertion-end").ToArray();
        Assert.That(originals, Has.Length.EqualTo(37));
        Assert.That(originals.All(e => e.GetProperty("status").GetString() == "passed"), Is.True);
        var original = originals.Single(e => e.GetProperty("id").GetString() == id);
        using var detail = JsonDocument.Parse(original.GetProperty("detail").GetString()!);
        Assert.That(detail.RootElement.GetProperty("expected").GetString(), Is.EqualTo(item.GetProperty("originalExpected").GetString()));
        Assert.That(Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(detail.RootElement.GetProperty("command").GetString()!))),
            Is.EqualTo(item.GetProperty("commandSha256").GetString()));
        var calls = Original.Value.Where(e => e.GetProperty("kind").GetString() == "sql-start" && e.GetProperty("id").GetString() == id)
            .Select(e => { using var d = JsonDocument.Parse(e.GetProperty("detail").GetString()!); return d.RootElement.GetProperty("sql").GetString(); }).ToArray();
        Assert.That(calls, Is.EqualTo(new[] { item.GetProperty("schema").GetString(), item.GetProperty("sql").GetString() }));

        WithDatabases(mode, (db, native) =>
        {
            string schema = item.GetProperty("schema").GetString()!, sql = item.GetProperty("sql").GetString()!;
            Both("PRAGMA foreign_keys=ON;" + schema);
            // The original asserts a private native program flag after prepare,
            // without executing the statement. Preserve that phase separately.
            var prepared = db.Prepare(sql);
            Assert.That(prepared.Code, Is.EqualTo(ResultCode.Ok));
            using (prepared.Statement) { }
            Assert.That(raw.sqlite3_prepare_v2(native.Handle!, sql, out var empty), Is.Zero);
            empty.Dispose();
            Check("SELECT * FROM p1"); Check("SELECT * FROM c1");
            Assert.That(db.TotalChanges, Is.Zero);

            // Reuse the same SQL on populated tables. A later constraint must
            // undo earlier parent/action/trigger writes within this statement.
            bool grandchild = schema.Contains("CREATE TABLE cc1", StringComparison.Ordinal);
            bool secondColumn = schema.Contains(" c)", StringComparison.Ordinal) || schema.Contains("c PRIMARY KEY", StringComparison.Ordinal);
            Both("INSERT INTO p1 VALUES(1),(2);INSERT INTO c1 VALUES" +
                (secondColumn ? "(1,10),(2,20)" : "(1),(2)") + ";" +
                (grandchild ? "INSERT INTO cc1 VALUES(10),(20);" : "") + "SAVEPOINT original_action");
            Assert.That(raw.sqlite3_prepare_v2(native.Handle!, sql, out var ns), Is.Zero);
            using (ns)
            using (var statement = db.Prepare(sql).Statement!)
            {
                if (sql.Contains('?'))
                {
                    Assert.That(raw.sqlite3_bind_int64(ns, 1, 9), Is.Zero);
                    Assert.That(statement.Bind(1, 9), Is.EqualTo(ResultCode.Ok));
                }
                int nativeCode = raw.sqlite3_step(ns);
                int extended = nativeCode == raw.SQLITE_DONE ? nativeCode : raw.sqlite3_extended_errcode(native.Handle!);
                string? error = nativeCode == raw.SQLITE_DONE ? null : raw.sqlite3_errmsg(native.Handle!).utf8_to_string();
                Assert.That((int)statement.Step(), Is.EqualTo(extended), db.LastError?.Message);
                if (error is not null) Assert.That(db.LastError?.Message, Is.EqualTo(error));
                Assert.That(db.AutoCommit, Is.False, "Statement failure must preserve its enclosing savepoint");
            }
            Check("SELECT * FROM p1 ORDER BY rowid"); Check("SELECT * FROM c1 ORDER BY rowid");
            if (grandchild) Check("SELECT * FROM cc1 ORDER BY rowid");
            Compare.Rows(Query(native, "SELECT changes(),total_changes(),last_insert_rowid()"),
                [[Cell.From(db.Changes), Cell.From(db.TotalChanges), Cell.From(db.LastInsertRowId)]], "ordered");
            Check("PRAGMA foreign_key_check");
            Both("ROLLBACK TO original_action;RELEASE original_action");
            Check("SELECT * FROM p1 ORDER BY rowid"); Check("SELECT * FROM c1 ORDER BY rowid");
            if (grandchild) Check("SELECT * FROM cc1 ORDER BY rowid");
            Assert.That(db.AutoCommit, Is.True);
            Check("PRAGMA integrity_check");

            void Both(string text) { Execute(native, text); db.Execute(text); }
            void Check(string text) => Compare.Rows(Query(native, text), M19DeleteLegacyTests.All(db, text), "ordered");
        });
    }
}
