extern alias Native;

using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using PumaDB.Api;
using PumaDB.SqliteParity;
using PumaDB.Storage;
using NativeConnection = Native::Microsoft.Data.Sqlite.SqliteConnection;
using static PumaDB.SqliteParityTests.M19PlanAssertions;
using static PumaDB.SqliteParityTests.M19DeleteLegacyTests;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteSlow"), Category("M19")]
internal sealed class M19SchemaClientTests
{
    private static readonly Lazy<JsonElement[]> Original = new(() => M19TclAdapterTests.Run(
        File.ReadAllText(Path.Combine(Oracle.Root, "vendor/sqlite/source/test/schema3.test")),
        "native", sourceFileName: "schema3.test"));
    private readonly HashSet<(Durability, bool)> _completed = [];

    [TestCase("CREATE INDEX main.\"索引\" ON t(a)  ")]
    [TestCase("CREATE UNIQUE INDEX i ON t(a) WHERE a>0 /* tail */ ;")]
    [TestCase("CREATE TABLE s(a INT) STRICT  ")]
    [TestCase("CREATE TABLE s(a PRIMARY KEY) WITHOUT ROWID /* tail */ ")]
    [TestCase("CREATE TABLE s(a INT PRIMARY KEY) STRICT, WITHOUT ROWID  ;")]
    [TestCase("CREATE TABLE s(a)  ")]
    [TestCase("CREATE VIEW v AS SELECT * FROM t  ")]
    [TestCase("CREATE TRIGGER tr AFTER INSERT ON t BEGIN SELECT 1; END  ")]
    public void SchemaSqlRetainsTheOriginalClosingTokenBoundary(string sql)
    {
        M19UnusedJoinTests.WithDatabases(Durability.Normal, (db, native) =>
        {
            Execute(native,"CREATE TABLE t(a)"); db.Execute("CREATE TABLE t(a)");
            Execute(native,sql); db.Execute(sql);
            const string inspect="SELECT name,sql FROM sqlite_schema ORDER BY name";
            Compare.Rows(All(native,inspect),All(db,inspect),"ordered");
            Execute(native,"VACUUM"); db.Execute("VACUUM");
            Compare.Rows(All(native,inspect),All(db,inspect),"ordered");
        });
    }

    private static IEnumerable<TestCaseData> Cases()
    {
        using var ledger = JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root,
            "tests/PumaDB.SqliteParityTests/UpstreamM19/manual-equivalents.json")));
        var source = ledger.RootElement.GetProperty("files").EnumerateArray().Single(f =>
            f.GetProperty("owner").GetString()!.EndsWith("/M19SchemaClientTests.cs", StringComparison.Ordinal));
        foreach (var item in source.GetProperty("cases").EnumerateArray())
        foreach (var parameter in item.GetProperty("parameters").EnumerateArray())
            yield return new TestCaseData(source.Clone(), item.Clone(), Enum.Parse<Durability>(parameter.GetProperty("durability").GetString()!))
                .SetName(parameter.GetProperty("managedTest").GetString()!);
    }

    [TestCaseSource(nameof(Cases))]
    public void OriginalSchemaTransitionsRefreshSameProcessAndChildCaches(JsonElement source, JsonElement item, Durability mode)
    {
        var assertions = Original.Value.Where(e => e.GetProperty("kind").GetString() == "assertion-end").ToArray();
        Assert.That(assertions, Has.Length.EqualTo(44));
        Assert.That(assertions.All(e => e.GetProperty("status").GetString() == "passed"), Is.True);
        var original = assertions.Single(e => e.GetProperty("id").GetString() == item.GetProperty("id").GetString());
        using var detail = JsonDocument.Parse(original.GetProperty("detail").GetString()!);
        Assert.That(detail.RootElement.GetProperty("expected").GetString(), Is.EqualTo(item.GetProperty("originalExpected").GetString()));
        Assert.That(Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(detail.RootElement.GetProperty("command").GetString()!))),
            Is.EqualTo(item.GetProperty("commandSha256").GetString()));
        bool child = item.GetProperty("process").GetBoolean();
        // Each complete stateful schedule runs once. A failed schedule is never
        // cached, so it cannot qualify later assertion owners.
        if (!_completed.Contains((mode, child)))
        {
            RunSchedule(source, mode, child);
            _completed.Add((mode, child));
        }
    }

    private static void RunSchedule(JsonElement source, Durability mode, bool child)
    {
        Oracle.Load();
        string folder = Path.Combine(Path.GetTempPath(), "pumadb-m19-schema-clients-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            string mp = Path.Combine(folder, "managed.db"), np = Path.Combine(folder, "native.db");
            using var db = Database.Open(mp, new() { Storage = new() { PageSize = 1024, Durability = mode } });
            using var native = new NativeConnection("Data Source=" + np + ";Pooling=False"); native.Open();
            string policy = "PRAGMA synchronous=" + (mode == Durability.Full ? "FULL" : "NORMAL");
            Execute(native, "PRAGMA page_size=1024;PRAGMA journal_mode=WAL;" + policy);
            if (child)
            {
                using var managedReader = new SqlActor(mp, "puma"); using var nativeReader = new SqlActor(np, "native");
                // lock_common also opens a third client before the schedule.
                using var managedIdle = new SqlActor(mp, "puma"); using var nativeIdle = new SqlActor(np, "native");
                managedReader.Success(policy); nativeReader.Success(policy); managedIdle.Success(policy); nativeIdle.Success(policy);
                Run(managedReader.Success, nativeReader.Success);
                Compare.Rows(nativeIdle.Success("SELECT name FROM sqlite_schema ORDER BY name"),
                    managedIdle.Success("SELECT name FROM sqlite_schema ORDER BY name"), "ordered");
                managedReader.CloseGracefully(); nativeReader.CloseGracefully(); managedIdle.CloseGracefully(); nativeIdle.CloseGracefully();
            }
            else
            {
                using var managedReader = Database.Open(mp, new() { Storage = new() { Durability = mode } });
                using var managedIdle = Database.Open(mp, new() { Storage = new() { Durability = mode } });
                using var nativeReader = new NativeConnection("Data Source=" + np + ";Pooling=False"); nativeReader.Open();
                using var nativeIdle = new NativeConnection("Data Source=" + np + ";Pooling=False"); nativeIdle.Open();
                Execute(nativeReader, policy); Execute(nativeIdle, policy);
                Run(sql => All(managedReader, sql), sql => All(nativeReader, sql));
                Compare.Rows(All(nativeIdle, "SELECT name FROM sqlite_schema ORDER BY name"),
                    All(managedIdle, "SELECT name FROM sqlite_schema ORDER BY name"), "ordered");
            }

            void Run(Func<string, Cell[][]> managedReader, Func<string, Cell[][]> nativeReader)
            {
                Compare.Rows(All(native, "SELECT * FROM sqlite_master"), All(db, "SELECT * FROM sqlite_master"), "ordered");
                Compare.Rows(nativeReader("SELECT * FROM sqlite_master"), managedReader("SELECT * FROM sqlite_master"), "ordered");
                foreach (var step in source.GetProperty("schedule").EnumerateArray())
                {
                    string writer = step.GetProperty("writerSql").GetString()!, reader = step.GetProperty("readerSql").GetString()!;
                    Assert.That(All(native, writer), Is.Empty); Assert.That(All(db, writer), Is.Empty);
                    Assert.That(nativeReader(reader), Is.Empty); Assert.That(managedReader(reader), Is.Empty,
                        "Original empty result at schema transition " + step.GetProperty("step").GetInt32());
                    const string counters = "SELECT changes(),total_changes(),last_insert_rowid()";
                    Compare.Rows(All(native, counters), All(db, counters), "ordered");
                    Compare.Rows(nativeReader(counters), managedReader(counters), "ordered");
                }
                const string schema = "SELECT type,name,tbl_name,sql FROM sqlite_schema ORDER BY name";
                Compare.Rows(All(native, schema), All(db, schema), "ordered");
                Compare.Rows(nativeReader(schema), managedReader(schema), "ordered");
                Compare.Rows(nativeReader("PRAGMA integrity_check"), managedReader("PRAGMA integrity_check"), "ordered");
            }
        }
        finally { Directory.Delete(folder, true); }
    }
}
