extern alias Native;

using System.Data.Common;
using System.Diagnostics;
using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ReferenceConnection = Native::Microsoft.Data.Sqlite.SqliteConnection;

namespace PumaDB.SqliteParity;

// Full originals execute in source order on two independent databases. Each
// worker owns one file, so labels, failed statements and mutations never leak
// between fixtures. The Python supervisor bounds time, memory and disk use.
public static class SqlLogicCorpus
{
    public static void Run(string source, string mode, string output)
    {
        if (mode is not ("NORMAL" or "FULL")) throw new ArgumentException("WAL durability mode");
        Oracle.Load();
        Directory.CreateDirectory(output);
        string work = Path.Combine(output, "databases");
        Directory.CreateDirectory(work);
        var clock = Stopwatch.StartNew();
        byte[] bytes = File.ReadAllBytes(source);
        string sourceHash = Convert.ToHexStringLower(SHA256.HashData(bytes));
        LogicRecord[] records = SqlLogicGrammar.Parse(Encoding.UTF8.GetString(bytes));
        var lineOffsets = new List<int> { 0 };
        for (int i = 0; i < bytes.Length; i++) if (bytes[i] == '\n') lineOffsets.Add(i + 1);
        using var eventsFile = File.Create(Path.Combine(output, "records.jsonl.gz"));
        using var compressed = new GZipStream(eventsFile, CompressionLevel.Fastest);
        using var events = new StreamWriter(compressed, new UTF8Encoding(false));
        using var coverage = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        int processed = 0, queries = 0, statements = 0, inactive = 0, controls = 0, failed = 0, legacy = 0;
        double nativeMs = 0, pumaMs = 0;
        long values = 0;
        var failures = new List<object>();
        var labels = new[] { new Dictionary<string, string>(StringComparer.Ordinal), new Dictionary<string, string>(StringComparer.Ordinal) };
        string? fatal = null;
        try
        {
            using var native = new ReferenceConnection($"Data Source={Path.Combine(work, "native.db")};Pooling=False");
            using var puma = new ManagedConnection($"Data Source={Path.Combine(work, "puma.db")};Pooling=False");
            native.Open(); puma.Open();
            foreach (DbConnection connection in new DbConnection[] { native, puma })
            {
                using var configure = connection.CreateCommand();
                configure.CommandText = $"PRAGMA journal_mode=WAL; PRAGMA synchronous={mode}; PRAGMA foreign_keys=OFF; PRAGMA recursive_triggers=OFF";
                configure.ExecuteNonQuery();
            }
            using var render = new CorpusRenderer();
            for (int index = 0; index < records.Length; index++)
            {
                var record = records[index];
                string kind = record.Kind is "ok" or "error" ? "statement" : record.Kind;
                coverage.AppendData(Encoding.UTF8.GetBytes($"{index+1}:{record.Start}:{record.End}:{kind}:{(record.Active ? 1 : 0)}\n"));
                string status = "passed";
                string? failure = null, resultHash = null;
                int count = 0;
                try
                {
                    if (!record.Active)
                    {
                        inactive++;
                        // The original verification driver also checks labels
                        // on SQLite-skipped queries against their golden hash.
                        if (record.Disposition != "after-halt" && record.Label is not null && record.Expected.Length != 0)
                            foreach (var state in labels) CheckLabel(state, record.Label, GoldenDigest(record));
                        status = record.Disposition;
                    }
                    else if (record.Kind is "halt" or "hash-threshold") controls++;
                    else
                    {
                        var first = Execute(native, record); nativeMs += first.Milliseconds;
                        var second = Execute(puma, record); pumaMs += second.Milliseconds;
                        if (record.Kind == "query") queries++; else statements++;
                        if (first.ErrorCode != second.ErrorCode || first.ErrorPhase != second.ErrorPhase)
                            throw new ParityMismatch($"Error/phase differs: native={first.ErrorCode}/{first.ErrorPhase} {first.ErrorMessage}; puma={second.ErrorCode}/{second.ErrorPhase} {second.ErrorMessage}");
                        if (record.Kind == "query")
                        {
                            // The historical adapter ignores step errors. This
                            // specific existing empty-result overflow is retained
                            // as an explicit modern error assertion, not masked.
                            bool oldOverflow = Path.GetFileName(source) == "slt_lang_aggfunc.test" && record.Start == 480 &&
                                record.Expected.Length == 0 && first.ErrorCode == 1 && first.ErrorMessage!.Contains("integer overflow") &&
                                second.ErrorMessage!.Contains("integer overflow");
                            if (oldOverflow) legacy++;
                            else if (first.ErrorCode != 0) throw new ParityMismatch("Unexpected query error: " + first.ErrorMessage);
                            if (!oldOverflow && (first.Columns != record.Types.Length || second.Columns != record.Types.Length))
                                throw new ParityMismatch($"Column count: expected={record.Types.Length}, native={first.Columns}, puma={second.Columns}");
                            foreach (var (observed, state) in new[] { (first, labels[0]), (second, labels[1]) })
                            {
                                string[] rendered = SqlLogicGrammar.Sort(observed.Rows.Select(row => row.Select((cell, column) => render.Render(cell, record.Types[column])).ToArray()).ToArray(), record.Sort);
                                SqlLogicGrammar.CheckValues(record, rendered);
                                resultHash = SqlLogicGrammar.Hash(rendered);
                                if (record.Label is not null) CheckLabel(state, record.Label, resultHash);
                                count = rendered.Length;
                            }
                            Compare.Rows(first.Rows, second.Rows, record.Sort == "nosort" ? "ordered" : "multiset", $"{source}:{record.Start}");
                            values += count;
                        }
                        else if ((first.ErrorCode != 0) != (record.Kind == "error"))
                            throw new ParityMismatch($"Statement expected {record.Kind}, native={first.ErrorCode} {first.ErrorMessage}; puma={second.ErrorCode} {second.ErrorMessage}");
                        // Observe side effects after every original mutation,
                        // including an expected error and partial statement work.
                        if (record.Kind is "ok" or "error")
                        {
                            using var counters = native.CreateCommand();
                            counters.CommandText = "SELECT changes(),total_changes(),last_insert_rowid()";
                            using var reader = counters.ExecuteReader(); reader.Read();
                            if (reader.GetInt64(0) != puma.Session.Changes || reader.GetInt64(1) != puma.Session.TotalChanges || reader.GetInt64(2) != puma.Session.LastInsertRowId ||
                                (SQLitePCL.raw.sqlite3_get_autocommit(native.Handle!) != 0) != puma.Session.AutoCommit)
                                throw new ParityMismatch("Statement counters or transaction state differ");
                        }
                    }
                }
                catch (Exception error) when (error is InvalidDataException or ParityMismatch)
                {
                    failed++; status = "failed"; failure = error.Message;
                    failures.Add(new { ordinal = index + 1, line = record.Start, sql = record.Sql, failure });
                    Console.WriteLine(JsonSerializer.Serialize(new { failure, line = record.Start, sql = record.Sql }));
                }
                int spanStart = lineOffsets[record.Start - 1], spanEnd = record.End < lineOffsets.Count ? lineOffsets[record.End] : bytes.Length;
                string spanSha256 = Convert.ToHexStringLower(SHA256.HashData(bytes.AsSpan(spanStart, spanEnd - spanStart)));
                events.WriteLine(JsonSerializer.Serialize(new { ordinal = index + 1, start = record.Start, end = record.End, spanSha256, kind, record.Active, status, values = count, resultHash, failure }));
                processed++;
                if (processed % 100 == 0)
                {
                    events.Flush();
                    File.WriteAllText(Path.Combine(output, "progress.json"), JsonSerializer.Serialize(new { processed, total = records.Length, line = record.Start, queries, statements, failed, elapsedSeconds = clock.Elapsed.TotalSeconds }));
                }
                if (failed >= 25) break; // Failed, incomplete receipt; never admission.
            }
        }
        catch (Exception error) { fatal = error.ToString(); }
        finally { Directory.Delete(work, true); }
        events.Dispose();
        var summary = new
        {
            source, sourceSha256 = sourceHash, nativeSha256 = Oracle.BinarySha256, mode,
            engineSha256 = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(typeof(PumaDB.Api.Database).Assembly.Location))),
            workerSha256 = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(typeof(SqlLogicCorpus).Assembly.Location))),
            eventsSha256 = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(Path.Combine(output, "records.jsonl.gz")))),
            totalRecords = records.Length, processed, queries, statements, inactive, controls, failed, legacy, values,
            coverageSha256 = Convert.ToHexStringLower(coverage.GetHashAndReset()), nativeMilliseconds = nativeMs, pumaMilliseconds = pumaMs,
            elapsedSeconds = clock.Elapsed.TotalSeconds, peakWorkingSet = Process.GetCurrentProcess().PeakWorkingSet64,
            complete = processed == records.Length && failed == 0 && fatal is null, clean = !Directory.Exists(work), failures, fatal
        };
        File.WriteAllText(Path.Combine(output, "summary.json"), JsonSerializer.Serialize(summary, new JsonSerializerOptions { WriteIndented = true }));
        Console.WriteLine(JsonSerializer.Serialize(summary));
        if (!summary.complete) Environment.ExitCode = 1;
    }

    public static void CheckLabel(Dictionary<string, string> labels, string label, string digest)
    {
        if (labels.TryGetValue(label, out string? previous) && previous != digest) throw new InvalidDataException("Observed SLT label disagrees: " + label);
        labels[label] = digest;
    }

    private static string GoldenDigest(LogicRecord record) => record.Expected.Length == 1 && SqlLogicGrammar.HashLine(record.Expected[0]) is { } hash ? hash.Digest : SqlLogicGrammar.Hash(record.Expected);

    private sealed record Outcome(Cell[][] Rows, int Columns, int ErrorCode, string? ErrorPhase, string? ErrorMessage, double Milliseconds);

    private static Outcome Execute(DbConnection connection, LogicRecord record)
    {
        long start = Stopwatch.GetTimestamp();
        var rows = new List<Cell[]>();
        int columns = 0, code = 0;
        string? phase = null, message = null;
        ReadOnlySpan<byte> remaining = Encoding.UTF8.GetBytes(record.Sql);
        // sqlite3_exec prepares and steps each statement before preparing the
        // tail. Preparing an entire script up front breaks CREATE-then-INSERT
        // dependencies and changes the side effects before an expected error.
        while (!remaining.IsEmpty)
        {
            phase = "prepare";
            if (connection is ManagedConnection managed)
            {
                var prepared = managed.Session.Prepare(remaining);
                using var statement = prepared.Statement;
                code = (int)prepared.Code;
                if (code != 0) { message = managed.Session.LastError?.Message; break; }
                if (prepared.ConsumedUtf8Bytes <= 0) throw new InvalidDataException("Managed SQL tail made no progress");
                remaining = remaining[prepared.ConsumedUtf8Bytes..];
                if (statement is null) { phase = null; continue; }
                columns = statement.ColumnCount; phase = "step";
                while ((code = (int)statement.Step()) == SQLitePCL.raw.SQLITE_ROW)
                {
                    if (record.Kind != "query") continue;
                    var row = new Cell[columns];
                    for (int i = 0; i < columns; i++) row[i] = Cell.From(ManagedConnection.Object(statement.CopyValue(i)));
                    Add(row);
                }
                if (code != SQLitePCL.raw.SQLITE_DONE) { message = managed.Session.LastError?.Message; break; }
            }
            else
            {
                var db = ((ReferenceConnection)connection).Handle!;
                code = SQLitePCL.raw.sqlite3_prepare_v2(db, remaining, out var statement, out var tail);
                using (statement)
                {
                    if (code != 0) { code = SQLitePCL.raw.sqlite3_extended_errcode(db); message = SQLitePCL.raw.sqlite3_errmsg(db).utf8_to_string(); break; }
                    if (tail.Length >= remaining.Length) throw new InvalidDataException("Native SQL tail made no progress");
                    remaining = tail;
                    if (statement.IsInvalid) { phase = null; continue; }
                    columns = SQLitePCL.raw.sqlite3_column_count(statement); phase = "step";
                    while ((code = SQLitePCL.raw.sqlite3_step(statement)) == SQLitePCL.raw.SQLITE_ROW)
                    {
                        if (record.Kind != "query") continue;
                        var row = new Cell[columns];
                        for (int i = 0; i < columns; i++) row[i] = Cell.From(SQLitePCL.raw.sqlite3_column_type(statement, i) switch
                        {
                            SQLitePCL.raw.SQLITE_NULL => null,
                            SQLitePCL.raw.SQLITE_INTEGER => (object)SQLitePCL.raw.sqlite3_column_int64(statement, i),
                            SQLitePCL.raw.SQLITE_FLOAT => SQLitePCL.raw.sqlite3_column_double(statement, i),
                            SQLitePCL.raw.SQLITE_TEXT => Encoding.UTF8.GetString(SQLitePCL.raw.sqlite3_column_blob(statement, i)),
                            _ => SQLitePCL.raw.sqlite3_column_blob(statement, i).ToArray()
                        });
                        Add(row);
                    }
                    if (code != SQLitePCL.raw.SQLITE_DONE) { code = SQLitePCL.raw.sqlite3_extended_errcode(db); message = SQLitePCL.raw.sqlite3_errmsg(db).utf8_to_string(); break; }
                }
            }
            phase = null; code = 0;
            // slt_sqlite.c runs only the first statement of a query record.
            if (record.Kind == "query") break;
        }
        return new(rows.ToArray(), columns, code, phase, message, Stopwatch.GetElapsedTime(start).TotalMilliseconds);

        void Add(Cell[] row)
        {
            rows.Add(row);
            if ((long)rows.Count * Math.Max(1, columns) > 1_000_000)
                throw new InvalidDataException("SLT result budget exceeded; incomplete execution");
        }
    }

}

// Cache only conversion results, never query results. Integers dominate this
// corpus; native formatting handles all SQLite coercions and floating rounding.
public sealed class CorpusRenderer : IDisposable
{
    private readonly ReferenceConnection _connection = new("Data Source=:memory:;Pooling=False");
    private readonly Dictionary<(Cell, char), string> _cache = [];
    public CorpusRenderer() => _connection.Open();
    public string Render(Cell cell, char type)
    {
        if (type is not ('I' or 'R' or 'T')) throw new InvalidDataException("SLT rendering type");
        if (cell.Type == "null") return "NULL";
        if (type == 'I' && cell.Type == "integer") return unchecked((int)long.Parse(cell.Value, CultureInfo.InvariantCulture)).ToString(CultureInfo.InvariantCulture);
        if (_cache.TryGetValue((cell, type), out string? cached)) return cached;
        using var command = _connection.CreateCommand();
        command.Parameters.AddWithValue("@v", cell.ToValue());
        command.CommandText = type switch { 'I' => "SELECT CAST(@v AS INTEGER)", 'R' => "SELECT printf('%.3f',CAST(@v AS REAL))", _ => "SELECT CAST(CAST(@v AS TEXT) AS BLOB)" };
        object value = command.ExecuteScalar()!;
        string result;
        if (type == 'I') result = unchecked((int)(long)value).ToString(CultureInfo.InvariantCulture);
        else if (type == 'R') result = (string)value;
        else
        {
            byte[] bytes = (byte[])value; int length = Array.IndexOf(bytes, (byte)0); if (length < 0) length = bytes.Length;
            result = length == 0 ? "(empty)" : new string(bytes.Take(length).Select(b => b is < 32 or > 126 ? '@' : (char)b).ToArray());
        }
        if (_cache.Count >= 8192) _cache.Clear();
        _cache[(cell, type)] = result;
        return result;
    }
    public void Dispose() => _connection.Dispose();
}
