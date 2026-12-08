using System.Buffers.Binary;
using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using PumaDB.Api;
using PumaDB.Core;
using SQLitePCL;

namespace PumaDB.SqliteParity;

public static partial class SampleCorpus
{
    public static void Run(string name, string mode, string output)
    {
        Oracle.Load();
        if (mode is not ("NORMAL" or "FULL")) throw new ArgumentException("Durability mode");
        using var manifest = JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root, "tests/PumaDB.SqliteParityTests/UpstreamM19/sample-corpus.json")));
        var entry = manifest.RootElement.GetProperty("files").EnumerateArray().Single(f => f.GetProperty("path").GetString() == name);
        string source = Path.Combine(Oracle.Root, manifest.RootElement.GetProperty("root").GetString()!, name);
        if (HashFile(source) != entry.GetProperty("sha256").GetString()) throw new InvalidDataException("Source drift");
        Directory.CreateDirectory(output);
        string work = Path.Combine(output, "databases"); Directory.CreateDirectory(work);
        var results = new List<object>();
        int failed = 0, processed = 0;
        string? fatal = null;
        long started = Stopwatch.GetTimestamp();
        try
        {
            foreach (string engine in new[] { "native", "puma" })
            {
                Directory.CreateDirectory(Path.Combine(work, engine));
                string target = Path.Combine(work, engine, "sample.db");
                File.Copy(source, target);
                if (entry.TryGetProperty("walSha256", out var walHash))
                {
                    if (HashFile(source + "-wal") != walHash.GetString()) throw new InvalidDataException("WAL source drift");
                    File.Copy(source + "-wal", target + "-wal");
                }
            }
            raw.sqlite3_open_v2(Path.Combine(work, "native/sample.db"), out var native, raw.SQLITE_OPEN_READONLY, null);
            using (native)
            using (var puma = Database.Open(Path.Combine(work, "puma/sample.db"), new() { Storage = new() { ReadOnly = true, Durability = mode == "FULL" ? PumaDB.Storage.Durability.Full : PumaDB.Storage.Durability.Normal } }))
            {
                // Read the original WAL first. No initial journal-mode change or
                // checkpoint is allowed to erase the endian-recovery fixture.
                if (entry.TryGetProperty("walSha256", out _))
                {
                    var n = Execute(native, null, "SELECT * FROM sqlite_schema ORDER BY name", true);
                    var p = Execute(null, puma, "SELECT * FROM sqlite_schema ORDER BY name", true);
                    if (n.Code != 0 || p.Code != 0 || n.Hash != p.Hash) throw new InvalidDataException("Original WAL recovery differs");
                }
                // Read-only interoperability also covers old-format database
                // headers without requiring rollback-journal write support.
                raw.sqlite3_exec(native, $"PRAGMA synchronous={mode}");
                puma.TryExecute($"PRAGMA synchronous={mode}");
                foreach (var test in entry.GetProperty("cases").EnumerateArray())
                {
                    string id = test.GetProperty("id").GetString()!, sql = test.GetProperty("sql").GetString()!;
                    File.WriteAllText(Path.Combine(output, "progress.json"), JsonSerializer.Serialize(new { name, mode, id, processed }));
                    if (test.TryGetProperty("op", out var op) && op.GetString() == "memo")
                    { results.Add(new { id, status = "memo" }); processed++; continue; }
                    Match wrapper = HashQuery().Match(sql);
                    bool digest = wrapper.Success || test.TryGetProperty("digest", out var digestValue) && digestValue.GetBoolean();
                    string actualSql = wrapper.Success ? wrapper.Groups[1].Value.Replace("''", "'", StringComparison.Ordinal) : sql;
                    var first = Execute(native, null, actualSql, digest);
                    var second = Execute(null, puma, actualSql, digest);
                    string? failure = null;
                    if (test.TryGetProperty("expectedError", out var expectedError))
                    {
                        if ((first.Code & 255) != expectedError.GetInt32() || (second.Code & 255) != expectedError.GetInt32()) failure = "Expected corruption rejection";
                    }
                    else if (first.Code != 0 || second.Code != 0) failure = "Unexpected SQL error";
                    else if (first.Rows != second.Rows || first.Hash != second.Hash || first.Text != second.Text) failure = "Managed/native result differs";
                    else if (test.TryGetProperty("expected", out var expected) && expected.ValueKind == JsonValueKind.String &&
                        (wrapper.Success ? first.Hash : first.Text) != expected.GetString()) failure = "Original selftest golden differs";
                    if (failure is not null) failed++;
                    results.Add(new { id, sql, status = failure is null ? "passed" : "failed", failure, native = first, puma = second });
                    if (failure is not null) Console.WriteLine(JsonSerializer.Serialize(results[^1]));
                    processed++;
                }
            }
        }
        catch (Exception error) { fatal = error.ToString(); }
        finally { Directory.Delete(work, true); }
        File.WriteAllText(Path.Combine(output, "records.json"), JsonSerializer.Serialize(results, new JsonSerializerOptions { WriteIndented = true }));
        File.WriteAllText(Path.Combine(output, "summary.json"), JsonSerializer.Serialize(new
        {
            source = name, mode, sourceSha256 = HashFile(source), nativeSha256 = Oracle.BinarySha256,
            engineSha256 = HashFile(typeof(Database).Assembly.Location), workerSha256 = HashFile(typeof(SampleCorpus).Assembly.Location),
            recordsSha256 = HashFile(Path.Combine(output, "records.json")), processed, failed, fatal,
            complete = fatal is null && failed == 0 && processed == entry.GetProperty("cases").GetArrayLength(), clean = !Directory.Exists(work),
            elapsedSeconds = Stopwatch.GetElapsedTime(started).TotalSeconds
        }, new JsonSerializerOptions { WriteIndented = true }));
        if (fatal is not null || failed != 0) Environment.ExitCode = 1;
    }

    internal sealed record Outcome(int Code, string? Error, long Rows, string? Hash, string? Text, double Milliseconds);

    internal static Outcome Execute(sqlite3? native, Database? puma, string sql, bool digest)
    {
        long start = Stopwatch.GetTimestamp(), rows = 0;
        int code;
        string? error = null;
        var hash = new CorpusSha3(); var rendered = new StringBuilder();
        byte[] bytes = Encoding.UTF8.GetBytes(sql);
        Span<byte> number = stackalloc byte[9];
        Statement? statement = null; sqlite3_stmt? reference = null;
        if (puma is not null)
        {
            var prepared = puma.Prepare(bytes); code = (int)prepared.Code; statement = prepared.Statement;
            if (statement is not null) bytes = statement.GetSqlUtf8();
        }
        else
        {
            code = raw.sqlite3_prepare_v2(native!, bytes, out reference, out _);
            if (!reference.IsInvalid) bytes = Encoding.UTF8.GetBytes(raw.sqlite3_sql(reference).utf8_to_string());
        }
        try
        {
            if (digest) { hash.Append(Encoding.UTF8.GetBytes($"S{bytes.Length}:")); hash.Append(bytes); }
            if (code == 0 && (statement is not null || reference is { IsInvalid: false }))
            {
                int columns = statement?.ColumnCount ?? raw.sqlite3_column_count(reference!);
                while ((code = statement is not null ? (int)statement.Step() : raw.sqlite3_step(reference!)) == raw.SQLITE_ROW)
                {
                    rows++; if (digest) hash.Append("R"u8);
                    for (int column = 0; column < columns; column++)
                    {
                        int type = statement is not null ? (int)statement.GetColumnType(column) : raw.sqlite3_column_type(reference!, column);
                        if (digest)
                        {
                            if (type == raw.SQLITE_NULL) hash.Append("N"u8);
                            else if (type is raw.SQLITE_INTEGER or raw.SQLITE_FLOAT)
                            {
                                number[0] = type == raw.SQLITE_INTEGER ? (byte)'I' : (byte)'F';
                                long value = type == raw.SQLITE_INTEGER ? statement?.GetInt64(column) ?? raw.sqlite3_column_int64(reference!, column)
                                    : BitConverter.DoubleToInt64Bits(statement?.GetDouble(column) ?? raw.sqlite3_column_double(reference!, column));
                                BinaryPrimitives.WriteInt64BigEndian(number[1..], value); hash.Append(number);
                            }
                            else
                            {
                                // sqlite3_column_blob alone preserves a TEXT
                                // value's UTF-16 encoding. Request UTF-8 first,
                                // then obtain its explicit byte length.
                                if (statement is null && type == raw.SQLITE_TEXT) _ = raw.sqlite3_column_text(reference!, column);
                                ReadOnlySpan<byte> value = statement is not null ? type == raw.SQLITE_TEXT ? statement.GetTextUtf8(column) : statement.GetBlob(column)
                                    : raw.sqlite3_column_blob(reference!, column);
                                hash.Append(Encoding.UTF8.GetBytes($"{(type == raw.SQLITE_TEXT ? 'T' : 'B')}{value.Length}:")); hash.Append(value);
                            }
                        }
                        else
                        {
                            if (rendered.Length != 0) rendered.Append('|');
                            rendered.Append(type == raw.SQLITE_NULL ? "NULL" : statement?.GetText(column) ?? raw.sqlite3_column_text(reference!, column).utf8_to_string());
                        }
                    }
                }
                if (code == raw.SQLITE_DONE) code = 0;
            }
            if (code != 0) error = puma?.LastError?.Message ?? raw.sqlite3_errmsg(native!).utf8_to_string();
        }
        finally { statement?.Dispose(); reference?.Dispose(); }
        return new(code, error, rows, digest ? hash.Finish() : null, digest ? null : rendered.ToString(), Stopwatch.GetElapsedTime(start).TotalMilliseconds);
    }

    internal static string HashFile(string file) { using var stream = File.OpenRead(file); return Convert.ToHexStringLower(SHA256.HashData(stream)); }
    [GeneratedRegex(@"^SELECT hex\(sha3_query\('((?:[^']|'')*)',224\)\)$", RegexOptions.CultureInvariant)]
    private static partial Regex HashQuery();
}
