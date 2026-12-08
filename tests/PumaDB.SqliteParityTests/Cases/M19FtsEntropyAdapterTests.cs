using System.Text.Json;
using System.Text.Json.Nodes;
using PumaDB.SqliteParity;

namespace PumaDB.SqliteParityTests;

[TestFixture, Category("ParityHarness"), Category("SqliteFast"), Category("M19"), Category("M19Fts")]
internal sealed class M19FtsEntropyAdapterTests
{
    [TestCase("native")]
    [TestCase("puma")]
    public void CorruptionBlobInputsPreserveAllNativeBytesAndRejectIncompleteConsumption(string backend)
    {
        const string fixture = """
            m19_fts5_blob_inputs db 31.1
            do_test incomplete {catch {m19_fts5_blob_inputs_done}} 1
            do_test wrong_owner {catch {m19_fts5_original_blob 2829}} 1
            do_test fts5corrupt3-31.1 {
              set rejected [catch {m19_fts5_original_blob 3000}]
              db eval {
                CREATE TABLE blobs(v);
                WITH RECURSIVE c(x) AS (VALUES(1) UNION ALL SELECT x+1 FROM c WHERE x<72)
                  INSERT INTO blobs SELECT randomblob(2829) FROM c;
                WITH RECURSIVE c(x) AS (VALUES(1) UNION ALL SELECT x+1 FROM c WHERE x<10)
                  INSERT INTO blobs SELECT randomblob(3000) FROM c;
              }
              set bytes [binary format H* {}]
              set count 0
              db eval {SELECT typeof(v) AS type, hex(v) AS bytes FROM blobs ORDER BY rowid} r {
                if {$r(type) ne "blob"} {error {Original byte array changed SQL type}}
                append bytes [binary format H* $r(bytes)]
                incr count
              }
              binary scan $bytes H* hex
              list $rejected $count [string length $bytes] [md5 $hex] [catch {m19_fts5_original_blob 3000}]
            } {1 82 233688 58fd4b43a50e3c4f8369878e0c1f01e3 1}
            m19_fts5_blob_inputs_done
            finish_test
            """;
        var rows = M19TclAdapterTests.Run(fixture, backend, sourceFileName: "fts5corrupt3.test");
        Assert.That(rows.Count(e => e.GetProperty("kind").GetString() == "assertion-end"), Is.EqualTo(3));
    }

    [Test]
    public void RandomRowIdsKeepAllSixInsertionsTheirRowsAndReadOnlyContinuations()
    {
        var rows = Read("fts5aa-random-rowid-control.jsonl");
        var normalized = M19FtsContracts.RandomRowIds(rows);
        Assert.That(normalized.Count(e => e.GetProperty("detail").GetString()!.Contains("${FTS_RANDOM_ROWID}", StringComparison.Ordinal)), Is.EqualTo(12));
        foreach (var invalid in new[] { rows[1..], rows[..^3], rows.Concat(rows[^3..]).ToArray() })
            Assert.Throws<AssertionException>(() => M19FtsContracts.RandomRowIds(invalid));
        foreach (var (index, field, value) in new (int, string, object)[]
        {
            (0, "sqlHex", "00"), (0, "connection", "other"), (0, "parameters", new[] { 1 }),
            (1, "columns", new[] { "changed" }), (1, "row", new[] { new { Type = "integer", Value = "258" } }),
            (2, "lastInsertRowId", 0L), (2, "lastInsertRowId", 256L), (2, "lastInsertRowId", (1L << 62) + 1),
            (2, "changes", 0L), (2, "extended", 19), (2, "error", "unexpected"), (5, "lastInsertRowId", 400L)
        })
        {
            var invalid = rows.ToArray();
            invalid[index] = Change(invalid[index], field, value);
            Assert.Throws<AssertionException>(() => M19FtsContracts.RandomRowIds(invalid), field);
        }
    }

    [Test]
    public void NativePointerHashRequiresBothOriginalLookupsAndSuccessfulRegistration()
    {
        var rows = Read("fts3atoken2-native-pointer-control.jsonl");
        var normalized = M19FtsContracts.NativeTokenizerPointer(rows);
        Assert.That(normalized.Count(e => e.GetProperty("detail").ValueKind == JsonValueKind.String &&
            e.GetProperty("detail").GetString()!.Contains("${NATIVE_FTS3_SIMPLE_POINTER}", StringComparison.Ordinal)), Is.EqualTo(2));
        // The executed SQL, typed pointer bytes and every other event stay raw.
        for (int i = 0; i < rows.Length; i++)
            if (rows[i].GetProperty("id").GetString() != "fts3atoken2-1.4.1" ||
                rows[i].GetProperty("kind").GetString() is not ("assertion-start" or "assertion-end"))
                Assert.That(normalized[i].GetRawText(), Is.EqualTo(rows[i].GetRawText()));
        int first = Find("sql-start", 5), blob = Find("typed-row", 6), lookup = Find("typed-row", 13);
        int sql = Find("sql-start", 15), finish = Find("sql-end", 15);
        foreach (var invalid in new[] { rows.Where((_, i) => i != first).ToArray(),
            rows.Where((_, i) => i != lookup).ToArray(), rows.Concat(rows[first..(first + 1)]).ToArray() })
            Assert.Throws<AssertionException>(() => M19FtsContracts.NativeTokenizerPointer(invalid));
        foreach (var (index, field, value) in new (int, string, object)[]
        {
            (first, "sql", "SELECT 1"), (first, "sqlHex", "00"), (first, "parameters", Array.Empty<int>()),
            (blob, "row", new[] { new { Type = "blob", Value = "0000000000000000" } }),
            (lookup, "row", new[] { new { Type = "text-utf8", Value = Convert.ToHexString(System.Text.Encoding.UTF8.GetBytes("X'0000000000000000'")) } }),
            (sql, "sql", "SELECT typeof(fts3_tokenizer('different'))"), (finish, "extended", 1)
        })
        {
            var invalid = rows.ToArray();
            invalid[index] = Change(invalid[index], field, value);
            Assert.Throws<AssertionException>(() => M19FtsContracts.NativeTokenizerPointer(invalid), field);
        }
        int Find(string kind, int call) => Array.FindIndex(rows, e => e.GetProperty("kind").GetString() == kind &&
            JsonSerializer.Deserialize<JsonElement>(e.GetProperty("detail").GetString()!).GetProperty("call").GetInt32() == call);
    }

    private static JsonElement[] Read(string filename) => File.ReadLines(Path.Combine(Oracle.Root,
        "tests/PumaDB.SqliteParityTests/UpstreamM19", filename)).Select(line => JsonSerializer.Deserialize<JsonElement>(line)).ToArray();

    private static JsonElement Change(JsonElement row, string field, object value)
    {
        var e = JsonNode.Parse(row.GetRawText())!;
        var d = JsonNode.Parse(e["detail"]!.GetValue<string>())!;
        d[field] = JsonSerializer.SerializeToNode(value);
        e["detail"] = d.ToJsonString();
        return JsonSerializer.SerializeToElement(e);
    }
}
