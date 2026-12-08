extern alias Native;

using System.Buffers.Binary;
using System.Text;
using System.Text.Json;
using NativeConnection = Native::Microsoft.Data.Sqlite.SqliteConnection;
using NativeException = Native::Microsoft.Data.Sqlite.SqliteException;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.SqliteParity;
using PumaDB.Storage;
using static PumaDB.SqliteParityTests.M19PlanAssertions;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19AlterFormatOriginalTests
{
    private static IEnumerable<TestCaseData> Originals()
    {
        using var ledger = JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root,
            "tests/PumaDB.SqliteParityTests/UpstreamM19/manual-equivalents.json")));
        var file = ledger.RootElement.GetProperty("files").EnumerateArray().Single(f =>
            f.GetProperty("owner").GetString()!.EndsWith("/M19AlterFormatOriginalTests.cs"));
        foreach (var item in file.GetProperty("cases").EnumerateArray())
        foreach (var parameter in item.GetProperty("parameters").EnumerateArray())
            yield return new TestCaseData(item.Clone(), Enum.Parse<Durability>(parameter.GetProperty("durability").GetString()!))
                .SetName(parameter.GetProperty("managedTest").GetString()!);
    }

    [TestCaseSource(nameof(Originals))]
    public void LegacyHeaderAssertionsRetainTheirCompleteSqlInModernWalFiles(JsonElement item, Durability mode)
    {
        Oracle.Load();
        string directory = Path.Combine(Path.GetTempPath(), "pumadb-m19-alter-format-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            string managedPath = Path.Combine(directory, "managed.db"), nativePath = Path.Combine(directory, "native.db");
            using var db = Database.Open(managedPath, new() { Storage = new() { Durability = mode } });
            using var native = new NativeConnection("Data Source=" + nativePath + ";Pooling=False");
            native.Open();
            Execute(native, "PRAGMA journal_mode=WAL;PRAGMA synchronous=" + (mode == Durability.Full ? "FULL" : "NORMAL"));
            foreach (var step in item.GetProperty("steps").EnumerateArray())
            {
                string sql = step.GetProperty("sql").GetString()!;
                string Relocate(string backend) => sql.Replace("'test2.db'", "'" + Path.Combine(directory, backend + "-aux.db").Replace("'", "''") + "'", StringComparison.Ordinal);
                var expectedRows = step.GetProperty("rows").Deserialize<Cell[][]>()!;
                int expectedCode = step.GetProperty("code").GetInt32();
                var nativeRows = new List<Cell[]>();
                int nativeCode = 0;
                try
                {
                    using var command = native.CreateCommand();
                    command.CommandText = Relocate("native");
                    using var reader = command.ExecuteReader();
                    do
                    {
                        while (reader.Read()) nativeRows.Add(Enumerable.Range(0, reader.FieldCount).Select(i => Cell.From(reader.GetValue(i))).ToArray());
                    } while (reader.NextResult());
                }
                catch (NativeException error)
                {
                    nativeCode = error.SqliteExtendedErrorCode;
                    Assert.That(error.Message, Does.Contain(step.GetProperty("error").GetString()!), sql);
                }
                Assert.That(nativeCode, Is.EqualTo(expectedCode), sql);
                Compare.Rows(expectedRows, nativeRows.ToArray(), "ordered", "Original native SQL observation: " + sql);
                var (rows, code) = ReadBatch(db, Relocate("managed"));
                Assert.That((int)code, Is.EqualTo(expectedCode), sql);
                if (code != ResultCode.Ok) Assert.That(db.LastError?.Message, Is.EqualTo(step.GetProperty("error").GetString()), sql);
                Compare.Rows(expectedRows, rows, "ordered", "Original managed SQL observation: " + sql);
                Assert.That((db.Changes, db.TotalChanges, db.LastInsertRowId), Is.EqualTo((
                    step.GetProperty("changes").GetInt64(), step.GetProperty("totalChanges").GetInt64(), step.GetProperty("lastInsertRowId").GetInt64())), sql);
                Compare.Rows(Query(native, "SELECT changes(),total_changes(),last_insert_rowid()"),
                    db.Query("SELECT changes(),total_changes(),last_insert_rowid()").Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered", sql);
            }

            // The original native goldens still assert formats 1/3. This owner
            // explicitly checks the retained modern format after WAL publication.
            foreach (string schema in db.Query("PRAGMA database_list").Select(r => r[1].GetText()).Where(s => s != "temp"))
            {
                string check = $"PRAGMA {schema}.integrity_check";
                Compare.Rows([[Cell.From("ok")]], Query(native, check), "ordered");
                Compare.Rows([[Cell.From("ok")]], db.Query(check).Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered");
                Execute(native, $"PRAGMA {schema}.wal_checkpoint(TRUNCATE)");
                db.Execute($"PRAGMA {schema}.wal_checkpoint(TRUNCATE)");
                string managedFile = schema == "main" ? managedPath : Path.Combine(directory, "managed-aux.db");
                string nativeFile = schema == "main" ? nativePath : Path.Combine(directory, "native-aux.db");
                Assert.That(BinaryPrimitives.ReadInt32BigEndian(M19HostDatabase.ReadLive(managedFile).AsSpan(44, 4)), Is.EqualTo(4));
                Assert.That(BinaryPrimitives.ReadInt32BigEndian(M19HostDatabase.ReadLive(nativeFile).AsSpan(44, 4)), Is.EqualTo(4));
            }
        }
        finally { Directory.Delete(directory, true); }
    }

    private static (Cell[][] Rows, ResultCode Code) ReadBatch(Database db, string sql)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(sql);
        int offset = 0;
        var rows = new List<Cell[]>();
        while (offset < bytes.Length)
        {
            var prepared = db.Prepare(bytes.AsSpan(offset));
            using var statement = prepared.Statement;
            if (prepared.Code != ResultCode.Ok) return (rows.ToArray(), prepared.Code);
            Assert.That(prepared.ConsumedUtf8Bytes, Is.Positive);
            offset += prepared.ConsumedUtf8Bytes;
            if (statement is null) continue;
            ResultCode code;
            while ((code = statement.Step()) == ResultCode.Row)
                rows.Add(Enumerable.Range(0, statement.ColumnCount).Select(i => CellValue(statement.CopyValue(i))).ToArray());
            if (code != ResultCode.Done) return (rows.ToArray(), code);
        }
        return (rows.ToArray(), ResultCode.Ok);
    }
}
