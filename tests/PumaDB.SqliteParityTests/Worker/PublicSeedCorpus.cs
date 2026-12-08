using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using PumaDB.Api;
using PumaDB.Values;
using SQLitePCL;

namespace PumaDB.SqliteParity;

public static class PublicSeedCorpus
{
    public static void Run(string source, string mode, string output)
    {
        if (mode is not ("NORMAL" or "FULL")) throw new ArgumentException("Durability mode");
        Oracle.Load(); Directory.CreateDirectory(output);
        using var manifest = JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root, "tests/PumaDB.SqliteParityTests/UpstreamM19/public-seeds.json")));
        var entry = manifest.RootElement.GetProperty("files").EnumerateArray().Single(f => f.GetProperty("path").GetString() == source);
        if (SampleCorpus.HashFile(Path.Combine(Oracle.Root, "vendor/sqlite/source", source)) != entry.GetProperty("sha256").GetString()) throw new InvalidDataException("Original seed source drift");
        byte[] image = entry.GetProperty("image").GetString() is { } path ? File.ReadAllBytes(Path.Combine(Oracle.Root, path)) : [];
        if (image.Length != 0 && FuzzCorpus.Hash(image) != entry.GetProperty("imageSha256").GetString()) throw new InvalidDataException("Seed image drift");
        string driver = entry.GetProperty("driver").GetString()!;
        int processed = 0, failed = 0; string? fatal = null;
        long started = Stopwatch.GetTimestamp();
        using var records = new StreamWriter(Path.Combine(output, "records.jsonl"));
        try
        {
            using var native = new FuzzConnection(true, image, false, false, mode, 104_857_600);
            using var managed = new FuzzConnection(false, image, false, false, mode, 104_857_600);
            using var nativeOff = driver == "optfuzz" ? new FuzzConnection(true, image, false, false, mode) : null;
            using var managedOff = driver == "optfuzz" ? new FuzzConnection(false, image, false, false, mode) : null;
            nativeOff?.Optimize(uint.MaxValue); managedOff?.Optimize(uint.MaxValue);
            foreach (var item in entry.GetProperty("cases").EnumerateArray())
            {
                string sql = item.GetProperty("sql").GetString()!;
                if (FuzzCorpus.Hash(Encoding.UTF8.GetBytes(sql)) != item.GetProperty("sha256").GetString()) throw new InvalidDataException("Query drift");
                var expected = Query(native, sql, driver == "dbfuzz2");
                var actual = Query(managed, sql, driver == "dbfuzz2");
                var noNative = nativeOff is null ? expected : Query(nativeOff, sql, false);
                var noManaged = managedOff is null ? actual : Query(managedOff, sql, false);
                QueryResult? controlledNative = null, controlledManaged = null;
                bool nondeterministic = item.TryGetProperty("controlSql", out var control);
                if (nondeterministic)
                {
                    controlledNative = Query(native, control.GetString()!, false);
                    controlledManaged = Query(managed, control.GetString()!, false);
                }
                bool pass = expected.Code == raw.SQLITE_DONE && (nondeterministic || expected.Rows.SequenceEqual(actual.Rows)) && actual.Code == expected.Code &&
                    noNative.Code == expected.Code && expected.Rows.SequenceEqual(noNative.Rows) && noManaged.Code == actual.Code && actual.Rows.SequenceEqual(noManaged.Rows) && (!nondeterministic || controlledNative!.Code == raw.SQLITE_DONE &&
                    controlledManaged!.Code == raw.SQLITE_DONE && controlledNative.Rows.SequenceEqual(controlledManaged.Rows));
                if (!pass) failed++;
                records.WriteLine(JsonSerializer.Serialize(new { id = item.GetProperty("id").GetString(), sql, expected, actual, noNative, noManaged, controlledNative, controlledManaged, passed = pass }));
                records.Flush(); processed++;
            }
            native.VerifyClosedStatements(); managed.VerifyClosedStatements(); nativeOff?.VerifyClosedStatements(); managedOff?.VerifyClosedStatements();
        }
        catch (Exception error) { fatal = error.ToString(); }
        records.Dispose();
        File.WriteAllText(Path.Combine(output, "summary.json"), JsonSerializer.Serialize(new
        {
            source, mode, sourceSha256 = entry.GetProperty("sha256").GetString(), nativeSha256 = Oracle.BinarySha256,
            engineSha256 = SampleCorpus.HashFile(typeof(Database).Assembly.Location), workerSha256 = SampleCorpus.HashFile(typeof(PublicSeedCorpus).Assembly.Location),
            processed, failed, fatal, complete = processed == entry.GetProperty("cases").GetArrayLength() && failed == 0 && fatal is null,
            recordsSha256 = SampleCorpus.HashFile(Path.Combine(output, "records.jsonl")), clean = true, elapsedSeconds = Stopwatch.GetElapsedTime(started).TotalSeconds
        }, new JsonSerializerOptions { WriteIndented = true }));
        if (failed != 0 || fatal is not null) Environment.ExitCode = 1;
    }

    internal sealed record QueryResult(int Code, string[] Rows, string? Error);

    internal static QueryResult Query(FuzzConnection connection, string sql, bool dbfuzz2)
    {
        int callbacks = 0;
        if (dbfuzz2) connection.Progress(10, () => ++callbacks >= 250_000);
        var rows = new List<string>(); int code = 0;
        ReadOnlySpan<byte> remaining = Encoding.UTF8.GetBytes(sql);
        while (!remaining.IsEmpty)
        {
            using var statement = connection.Prepare(remaining, out code, out int consumed);
            if (code != 0) break;
            if (statement is not null)
            {
                while ((code = statement.Step()) == raw.SQLITE_ROW)
                {
                    int count = statement.Managed?.ColumnCount ?? raw.sqlite3_column_count(statement.Native!);
                    var cells = new string[count];
                    for (int i = 0; i < count; i++)
                    {
                        if (statement.Managed is { } p)
                        {
                            var v = p.GetValue(i);
                            cells[i] = v.Type switch
                            {
                                StorageClass.Integer => "I" + v.Integer.ToString(CultureInfo.InvariantCulture),
                                StorageClass.Real => "F" + v.Real.ToString("R", CultureInfo.InvariantCulture),
                                StorageClass.Text => "T" + Convert.ToHexString(v.Reencode(PumaDB.Values.TextEncoding.Utf8).Bytes),
                                StorageClass.Blob => "B" + Convert.ToHexString(v.Bytes), _ => "N"
                            };
                        }
                        else
                        {
                            var n = statement.Native!;
                            cells[i] = raw.sqlite3_column_type(n, i) switch
                            {
                                raw.SQLITE_INTEGER => "I" + raw.sqlite3_column_int64(n, i).ToString(CultureInfo.InvariantCulture),
                                raw.SQLITE_FLOAT => "F" + raw.sqlite3_column_double(n, i).ToString("R", CultureInfo.InvariantCulture),
                                raw.SQLITE_TEXT => Text(n, i),
                                raw.SQLITE_BLOB => "B" + Convert.ToHexString(raw.sqlite3_column_blob(n, i)), _ => "N"
                            };
                        }
                    }
                    rows.Add(string.Join('|', cells));
                }
                if (code != raw.SQLITE_DONE) break;
            }
            if (consumed <= 0) break;
            remaining = remaining[Math.Min(consumed, remaining.Length)..];
        }
        rows.Sort(StringComparer.Ordinal);
        string? error = code is 0 or raw.SQLITE_DONE ? null : connection.Managed?.LastError?.Message ?? raw.sqlite3_errmsg(connection.Native!).utf8_to_string();
        return new(code == 0 ? raw.SQLITE_DONE : code, rows.ToArray(), error);
    }

    private static string Text(sqlite3_stmt statement, int column)
    {
        _ = raw.sqlite3_column_text(statement, column);
        return "T" + Convert.ToHexString(raw.sqlite3_column_blob(statement, column));
    }
}
