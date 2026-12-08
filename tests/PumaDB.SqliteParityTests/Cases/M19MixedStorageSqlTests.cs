extern alias Native;

using System.Globalization;
using System.Text;
using System.Text.Json;
using NativeConnection = Native::Microsoft.Data.Sqlite.SqliteConnection;
using NativeException = Native::Microsoft.Data.Sqlite.SqliteException;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.SqliteParity;
using PumaDB.Storage;
using PumaDB.Values;
using static PumaDB.SqliteParityTests.M19PlanAssertions;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19MixedStorageSqlTests
{
    private static IEnumerable<TestCaseData> Originals()
    {
        using var ledger = JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root,
            "tests/PumaDB.SqliteParityTests/UpstreamM19/manual-equivalents.json")));
        foreach (var file in ledger.RootElement.GetProperty("files").EnumerateArray().Where(f =>
            f.GetProperty("owner").GetString()!.EndsWith("/M19MixedStorageSqlTests.cs")))
        foreach (var item in file.GetProperty("cases").EnumerateArray())
        foreach (var parameter in item.GetProperty("parameters").EnumerateArray())
            yield return new TestCaseData(item.Clone(), Enum.Parse<Durability>(parameter.GetProperty("durability").GetString()!))
                .SetName(parameter.GetProperty("managedTest").GetString()!);
    }

    [TestCaseSource(nameof(Originals))]
    public void OrdinarySqlInsideOptionalModuleSourcesKeepsItsOriginalContract(JsonElement item, Durability mode)
    {
        Oracle.Load();
        string folder = Path.Combine(Path.GetTempPath(), "pumadb-m19-mixed-storage-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            // Page-count originals require 1024-byte pages before WAL starts.
            using var db = Database.Open(Path.Combine(folder, "managed.db"), new() { Storage = new() { Durability = mode, PageSize = 1024 } });
            using var native = new NativeConnection("Data Source=" + Path.Combine(folder, "native.db") + ";Pooling=False");
            native.Open();
            Execute(native, "PRAGMA page_size=1024;PRAGMA journal_mode=WAL;PRAGMA synchronous=" + (mode == Durability.Full ? "FULL" : "NORMAL"));
            int managedSequence = 1, nativeSequence = 1;
            using var function = db.RegisterScalar("a_string", 1, (context, arguments) =>
                context.SetResult(SqlValue.FromText(OriginalString(ref managedSequence, checked((int)arguments[0].Integer)))));
            native.CreateFunction("a_string", (long length) => OriginalString(ref nativeSequence, checked((int)length)));

            string identity = item.GetProperty("id").GetString()!;
            int setupIndex = 0;
            foreach (var setup in item.GetProperty("setupSql").EnumerateArray())
            {
                Both(setup.GetString()!);
                if (identity == "stat-2.3" && setupIndex++ == 0)
                {
                    Check("SELECT count(*) FROM t3", [[Cell.From(32L)]]);
                    Check("SELECT rowid,a,b FROM t3 ORDER BY rowid");
                    Assert.That(managedSequence, Is.EqualTo(65));
                    Assert.That(nativeSequence, Is.EqualTo(65));
                }
            }
            string sql = item.GetProperty("sql").GetString()!;
            if (item.TryGetProperty("error", out var error))
            {
                string expected = error.GetString()!;
                var nativeError = Assert.Throws<NativeException>(() => ReadBatch(native, Relocate(sql, "native")))!;
                Assert.That(nativeError.SqliteErrorCode, Is.EqualTo(1));
                Assert.That(nativeError.Message, Does.Contain(expected));
                var failure = ReadBatch(db, Relocate(sql, "managed"), expectError: true);
                Assert.That(failure, Is.Empty, "No result rows before the original error");
                Assert.That(db.LastError?.Code, Is.EqualTo(ResultCode.Error));
                Assert.That(db.LastError?.Message, Is.EqualTo(expected));
            }
            else
            {
                Cell[][] golden = item.GetProperty("expectedRows").Deserialize<Cell[][]>()!;
                Compare.Rows(golden, ReadBatch(native, Relocate(sql, "native")), "ordered", "Original native golden");
                Compare.Rows(golden, ReadBatch(db, Relocate(sql, "managed")), "ordered", "Original managed golden");
            }
            foreach (var check in item.GetProperty("checks").EnumerateArray()) Check(check.GetString()!);
            Check("SELECT changes(),total_changes(),last_insert_rowid()");
            Check("PRAGMA integrity_check", [[Cell.From("ok")]]);
            Check("PRAGMA page_size", [[Cell.From(1024L)]]);
            Check("PRAGMA journal_mode", [[Cell.From("wal")]]);

            string Relocate(string text, string backend) => text.Replace("'test.db2'", "'" + Path.Combine(folder, backend + "-aux.db").Replace("'", "''") + "'", StringComparison.Ordinal);
            void Both(string text)
            {
                Execute(native, Relocate(text, "native"));
                db.Execute(Relocate(text, "managed"));
            }
            void Check(string text, Cell[][]? golden = null)
            {
                Cell[][] rows = Query(native, text);
                if (golden is not null) Compare.Rows(golden, rows, "ordered", "Native companion");
                Compare.Rows(rows, db.Query(text).Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered", text);
            }
        }
        finally { Directory.Delete(folder, true); }
    }

    private static string OriginalString(ref int sequence, int length)
    {
        string piece = (++sequence).ToString(CultureInfo.InvariantCulture) + ".";
        // Tcl: string range [string repeat [incr ::asc]. $n] 1 $n.
        return string.Concat(Enumerable.Repeat(piece, length)).Substring(1, length);
    }

    [TestCase(Durability.Normal)]
    [TestCase(Durability.Full)]
    public void MissingDropSchemaUsesObjectDiagnosticsAndIfExistsIsHarmless(Durability mode)
    {
        M19UnusedJoinTests.WithDatabases(mode, (db, native) =>
        {
            const string setup = "CREATE TABLE t(a);INSERT INTO t VALUES(7);CREATE INDEX i ON t(a);" +
                "CREATE VIEW v AS SELECT * FROM t;CREATE TRIGGER tr AFTER INSERT ON t BEGIN SELECT 1;END;";
            Execute(native, setup); db.Execute(setup);
            foreach (var (kind, name) in new[] { ("TABLE", "t"), ("VIEW", "v"), ("INDEX", "i"), ("TRIGGER", "tr"),
                ("TABLE", "sqlite_schema"), ("VIEW", "sqlite_schema") })
            foreach (bool conditional in new[] { false, true })
            {
                string sql = "DROP " + kind + (conditional ? " IF EXISTS " : " ") + "nosuchdb." + name;
                if (conditional)
                {
                    Compare.Rows([], ReadBatch(native, sql), "ordered");
                    Compare.Rows([], ReadBatch(db, sql), "ordered");
                }
                else
                {
                    string message = "no such " + kind.ToLowerInvariant() + ": nosuchdb." + name;
                    var error = Assert.Throws<NativeException>(() => ReadBatch(native, sql))!;
                    Assert.That(error.SqliteErrorCode, Is.EqualTo(1));
                    Assert.That(error.Message, Does.Contain(message));
                    Compare.Rows([], ReadBatch(db, sql, expectError: true), "ordered");
                    Assert.That(db.LastError?.Message, Is.EqualTo(message));
                }
                foreach (string check in new[] { "SELECT type,name,sql FROM sqlite_schema ORDER BY name",
                    "SELECT * FROM t", "SELECT changes(),total_changes(),last_insert_rowid()", "PRAGMA integrity_check" })
                    Compare.Rows(Query(native, check), db.Query(check).Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered");
            }
        });
    }

    private static Cell[][] ReadBatch(NativeConnection db, string sql)
    {
        using var command = db.CreateCommand();
        command.CommandText = sql;
        using var reader = command.ExecuteReader();
        var rows = new List<Cell[]>();
        do
        {
            while (reader.Read()) rows.Add(Enumerable.Range(0, reader.FieldCount).Select(i => Cell.From(reader.GetValue(i))).ToArray());
        } while (reader.NextResult());
        return rows.ToArray();
    }

    private static Cell[][] ReadBatch(Database db, string sql, bool expectError = false)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(sql);
        int offset = 0;
        var rows = new List<Cell[]>();
        while (offset < bytes.Length)
        {
            var prepared = db.Prepare(bytes.AsSpan(offset));
            using var statement = prepared.Statement;
            if (prepared.Code != ResultCode.Ok)
            {
                Assert.That(expectError, Is.True, db.LastError?.Message);
                return rows.ToArray();
            }
            Assert.That(prepared.ConsumedUtf8Bytes, Is.Positive);
            offset += prepared.ConsumedUtf8Bytes;
            if (statement is not null) rows.AddRange(M19CteMaterializationPlanTests.Read(statement));
        }
        Assert.That(expectError, Is.False, "Expected the original preparation error");
        return rows.ToArray();
    }
}
