using System.Diagnostics;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Platform;
using SQLitePCL;

namespace PumaDB.SqliteParity;

// fuzzcheck's contract accepts SQL/corruption errors; it rejects crashes,
// leaks and invariant failures. It is not an exact error-message oracle for
// randomly damaged database bytes. Original payloads are never rewritten.
public static class FuzzCorpus
{
    public static void Run(string source, int start, int count, string mode, string output)
    {
        if (mode is not ("NORMAL" or "FULL")) throw new ArgumentException("Durability mode");
        if (start < 0 || count <= 0) throw new ArgumentOutOfRangeException(nameof(start));
        Oracle.Load(); Directory.CreateDirectory(output);
        string corpusPath = Path.Combine(Oracle.Root, "tests/PumaDB.SqliteParityTests/UpstreamM19/fuzz-corpus.json.gz");
        using var compressed = new GZipStream(File.OpenRead(corpusPath), CompressionMode.Decompress);
        using var manifest = JsonDocument.Parse(compressed);
        var entry = manifest.RootElement.GetProperty("files").EnumerateArray().Single(f => f.GetProperty("path").GetString() == source);
        string original = Path.Combine(Oracle.Root, "vendor/sqlite/source", source);
        if (SampleCorpus.HashFile(original) != entry.GetProperty("sha256").GetString()) throw new InvalidDataException("Source drift");
        raw.sqlite3_open_v2(original, out var inputs, raw.SQLITE_OPEN_READONLY, null);
        var results = new List<object>(); int failed = 0, processed = 0;
        string? fatal = null;
        using var records = new StreamWriter(Path.Combine(output, "records.jsonl"));
        long started = Stopwatch.GetTimestamp();
        try
        {
            foreach (var item in entry.GetProperty("cases").EnumerateArray().Skip(start).Take(count))
            {
                string id = item.GetProperty("id").GetString()!, driver = item.GetProperty("driver").GetString()!;
                File.WriteAllText(Path.Combine(output, "progress.json"), JsonSerializer.Serialize(new { source, start, processed, id }));
                byte[] payload = Blob(inputs, $"SELECT CAST(sqltext AS BLOB) FROM xsql WHERE sqlid={item.GetProperty("sqlid").GetInt32()}");
                if (Hash(payload) != item.GetProperty("payloadSha256").GetString()) throw new InvalidDataException("SQL payload drift");
                byte[] image = item.GetProperty("dbid").ValueKind == JsonValueKind.Null ? [] : Blob(inputs, $"SELECT dbcontent FROM db WHERE dbid={item.GetProperty("dbid").GetInt32()}");
                byte[] sql = payload;
                FuzzInput.Decoded? decoded = null;
                if (driver == "combined")
                {
                    if (!FuzzInput.IsCombined(payload)) throw new InvalidDataException("Combined classifier mismatch");
                    decoded = FuzzInput.Decode(payload);
                    if (decoded is not null)
                    {
                        if (Hash(decoded.Image) != item.GetProperty("decodedSha256").GetString() || Hash(decoded.Sql) != item.GetProperty("sqlSha256").GetString() || decoded.Offset != item.GetProperty("sqlOffset").GetInt32()) throw new InvalidDataException("Combined decoder mismatch");
                        image = decoded.Image; sql = decoded.Sql;
                    }
                    else if (item.GetProperty("sqlOffset").GetInt32() != -1) throw new InvalidDataException("Combined decoder error mismatch");
                }
                else if (Hash(image) != item.GetProperty("databaseSha256").GetString()) throw new InvalidDataException("Database payload drift");
                string? failure = null;
                object? native = null, puma = null;
                try
                {
                    if (driver != "combined" || decoded is not null && payload.Length >= 10)
                    {
                        native = Execute(true, image, sql, driver, decoded, mode);
                        puma = Execute(false, image, sql, driver, decoded, mode);
                    }
                }
                catch (Exception error)
                {
                    failed++; failure = error.ToString();
                    string reproduction = Path.Combine(output, $"failure-{start + processed:D6}"); Directory.CreateDirectory(reproduction);
                    File.WriteAllBytes(Path.Combine(reproduction, "original.payload"), payload);
                    File.WriteAllBytes(Path.Combine(reproduction, "original.db"), image);
                    File.WriteAllBytes(Path.Combine(reproduction, "original.sql"), sql);
                    File.WriteAllText(Path.Combine(reproduction, "identity.json"), item.GetRawText());
                }
                var result = new { id, item, native, puma, failure, status = failure is null ? "passed" : "failed" };
                records.WriteLine(JsonSerializer.Serialize(result)); records.Flush();
                if (failure is not null) { results.Add(result); Console.WriteLine(JsonSerializer.Serialize(result)); }
                processed++;
                if (GC.GetTotalMemory(false) > 64 * 1024 * 1024) GC.Collect(2, GCCollectionMode.Aggressive, true, true);
            }
        }
        catch (Exception error) { fatal = error.ToString(); }
        finally { inputs.Dispose(); }
        records.Dispose();
        if (processed != count) fatal ??= "Incomplete original input population";
        bool clean = EngineInfo.Shutdown() == ResultCode.Ok;
        if (!clean) fatal ??= "Managed connection leaked after fuzz batch";
        File.WriteAllText(Path.Combine(output, "summary.json"), JsonSerializer.Serialize(new
        {
            source, start, mode, sourceSha256 = SampleCorpus.HashFile(original), nativeSha256 = Oracle.BinarySha256,
            engineSha256 = SampleCorpus.HashFile(typeof(Database).Assembly.Location), workerSha256 = SampleCorpus.HashFile(typeof(FuzzCorpus).Assembly.Location),
            recordsSha256 = SampleCorpus.HashFile(Path.Combine(output, "records.jsonl")), processed, failed, fatal, failures = results,
            complete = processed == count && failed == 0 && fatal is null, clean, elapsedSeconds = Stopwatch.GetElapsedTime(started).TotalSeconds
        }, new JsonSerializerOptions { WriteIndented = true }));
        if (failed != 0 || fatal is not null) Environment.ExitCode = 1;
    }

    internal sealed record Outcome(int Attempts, long Rows, int Errors, int Interrupts, int OpenCode, int Boundaries, double Milliseconds, long Invariants = 0, IReadOnlyList<string>? BoundaryDetails = null);

    internal static Outcome Execute(bool native, byte[] image, byte[] input, string driver, FuzzInput.Decoded? decoded, string mode)
    {
        long started = Stopwatch.GetTimestamp(), rows = 0;
        int attempts = 0, errors = 0, interrupts = 0, boundaries = 0, callbacks = 0;
        int queryFlags = 0;
        var boundaryDetails = new List<string>();
        bool Deny(string reason) { boundaries++; boundaryDetails.Add(reason); return false; }
        long invariants = 0;
        bool combined = driver == "combined", oss = driver == "oss-fuzz";
        int selector = 0xfd;
        if (oss && input.Length < 3) return new(0, 0, 0, 0, 0, 0, 0);
        if (oss && input.Length >= 2 && input[1] == '\n') { selector = input[0]; input = input[2..]; }
        int rowBudget = (selector >> 1) + 1;
        int nul = Array.IndexOf(input, (byte)0); if (nul >= 0) input = input[..nul];
        using var connection = new FuzzConnection(native, image, combined, oss, mode);
        if (connection.OpenCode != 0) return new(0, 0, 1, 0, connection.OpenCode, 0, Stopwatch.GetElapsedTime(started).TotalMilliseconds);
        bool sqlOnly = image.Length == 0;
        int interval = combined || oss ? 10 : 100_000;
        bool Progress() => ++callbacks >= (combined ? 2000 : oss || !sqlOnly ? int.MaxValue : 1) || Stopwatch.GetElapsedTime(started).TotalSeconds >= (combined || oss ? 10 : 120);
        connection.Progress(interval, Progress);
        connection.Limit(0, oss ? 50_000 : combined ? 1_000_000 : 100_000_000);
        connection.Limit(8, oss ? 250 : combined ? 100 : 50);
        if (combined || oss) connection.Limit(5, 25_000);
        if (combined) connection.Limit(3, 500);
        if (oss) connection.Configure(1002, DatabaseSetting.ForeignKeys, (selector & 1) != 0);
        if (combined && decoded is not null) connection.Settings(decoded.Flags, decoded.Optimizations);
        connection.Authorize((action, one, two) =>
        {
            if (action == "SELECT") queryFlags |= 1;
            else if (action == "FUNCTION") { if (FuzzInvariants.BadFunctions.Contains(two ?? one ?? "")) queryFlags |= 4; }
            else if (action != "READ") queryFlags |= 2;
            if (action == "PRAGMA" && one is "hard_heap_limit" or "reverse_unordered_selects") queryFlags |= 8;
            // Both connections use private memory VFS instances. Combined
            // dbsqlfuzz deliberately permits only its original memory ATTACH.
            if (combined && action == "ATTACH" && one != ":memory:" && !(one?.StartsWith("file:", StringComparison.Ordinal) == true && one.EndsWith("?vfs=memdb", StringComparison.Ordinal))) return Deny("combined-driver ATTACH: " + one);
            if (action == "PRAGMA" && (one?.StartsWith("vdbe_", StringComparison.OrdinalIgnoreCase) == true || one is "parser_trace" or "temp_store_directory")) return Deny("driver debug/host PRAGMA: " + one);
            if (action == "PRAGMA" && one is "journal_mode" && two is not null && !two.Equals("wal", StringComparison.OrdinalIgnoreCase)) { return Deny("profile journal PRAGMA: " + two); }
            if (action == "PRAGMA" && one is "hard_heap_limit") { return Deny("process-global heap PRAGMA"); }
            return true;
        });
        foreach (byte[] script in combined ? CompleteStatements(input, Progress) : [input])
        {
            ReadOnlySpan<byte> remaining = script;
            while (!remaining.IsEmpty)
            {
                attempts++;
                queryFlags &= 8;
                using var statement = connection.Prepare(remaining, out int code, out int consumed);
                if (code == 0 && statement is not null)
                {
                    if (combined) statement.BindDebug();
                    int resultRows = 0;
                    while ((code = statement.Step()) == raw.SQLITE_ROW)
                    {
                        rows++; resultRows++;
                        if (oss) { statement.ReadText(); if (rowBudget-- <= 0 || Progress()) { code = raw.SQLITE_ABORT; break; } }
                    }
                    if (combined && code == raw.SQLITE_DONE && queryFlags == 1 && resultRows > 0 && !statement.Sql.TrimStart().StartsWith("EXPLAIN", StringComparison.OrdinalIgnoreCase))
                    {
                        statement.Reset(); int row = 0, corrupt = 0;
                        while (statement.Step() == raw.SQLITE_ROW)
                        {
                            row++;
                            for (int ordinal = 0; ordinal < 99999; ordinal++)
                            {
                                int invariant = FuzzInvariants.Check(connection, statement, ordinal, row, resultRows, ref corrupt, decoded?.Optimizations ?? 0);
                                if (invariant == raw.SQLITE_DONE) break;
                                if (invariant != raw.SQLITE_ERROR) invariants++;
                            }
                        }
                    }
                }
                if (code is not (0 or raw.SQLITE_DONE)) errors++;
                if ((code & 255) == raw.SQLITE_INTERRUPT) interrupts++;
                if (combined || oss && code is not (0 or raw.SQLITE_DONE) || consumed <= 0) break;
                remaining = remaining[Math.Min(consumed, remaining.Length)..];
            }
            if (combined && interrupts != 0) break;
        }
        connection.VerifyClosedStatements();
        return new(attempts, rows, errors, interrupts, 0, boundaries, Stopwatch.GetElapsedTime(started).TotalMilliseconds, invariants, boundaryDetails);
    }

    internal static IEnumerable<byte[]> CompleteStatements(byte[] sql, Func<bool>? afterSemicolon = null)
    {
        int begin = 0;
        for (int i = 0; i < sql.Length; i++)
            if (sql[i] == ';')
            {
                if (raw.sqlite3_complete(Encoding.UTF8.GetString(sql, begin, i + 1 - begin)) != 0)
                { yield return sql[begin..(i + 1)]; begin = i + 1; }
                // fuzzcheck counts every semicolon, including quoted text and
                // incomplete trigger bodies, toward its progress budget.
                if (afterSemicolon?.Invoke() == true) yield break;
            }
        if (begin < sql.Length) yield return sql[begin..];
    }

    private static byte[] Blob(sqlite3 db, string sql)
    {
        if (raw.sqlite3_prepare_v2(db, sql, out var query) != 0) throw new InvalidDataException("Corpus query");
        using (query) { if (raw.sqlite3_step(query) != raw.SQLITE_ROW) throw new InvalidDataException("Missing corpus row"); return raw.sqlite3_column_blob(query, 0).ToArray(); }
    }
    internal static string Hash(ReadOnlySpan<byte> input) => Convert.ToHexStringLower(SHA256.HashData(input));
}

internal sealed unsafe class FuzzConnection : IDisposable
{
    internal sqlite3? Native;
    internal Database? Managed;
    private MemoryVfs? memoryVfs;
    internal int OpenCode;
    private int externalStatements;
    private static nint library;
    private static nint fixture;
    internal static nint Fixture(string name)
    {
        if (fixture == 0) fixture = NativeLibrary.Load(Path.Combine(AppContext.BaseDirectory, OperatingSystem.IsWindows() ? "pumadb_public_fuzz.dll" : OperatingSystem.IsMacOS() ? "libpumadb_public_fuzz.dylib" : "libpumadb_public_fuzz.so"));
        return NativeLibrary.GetExport(fixture, name);
    }
    internal static nint Export(string name)
    {
        if (library == 0) library = NativeLibrary.Load(Path.Combine(Oracle.Root, "artifacts/native/enabled", OperatingSystem.IsWindows() ? "sqlite3.dll" : OperatingSystem.IsMacOS() ? "libsqlite3.dylib" : "libsqlite3.so"));
        return NativeLibrary.GetExport(library, name);
    }
    internal FuzzConnection(bool native, byte[] image, bool combined, bool oss, string mode = "NORMAL", int maximumBytes = 10_000_000)
    {
        if (combined) maximumBytes = 104_857_600;
        if (native)
        {
            raw.sqlite3_open_v2("main.db", out var db, raw.SQLITE_OPEN_READWRITE | raw.SQLITE_OPEN_CREATE, "memdb"); Native = db;
            raw.sqlite3_exec(db, "PRAGMA synchronous=" + (mode == "FULL" ? "FULL" : "NORMAL"));
            ((delegate* unmanaged[Cdecl]<long, long>)Export("sqlite3_hard_heap_limit64"))(oss ? 20_000_000 : combined ? 100_000_000 : 0);
            if (image.Length != 0 && !oss)
            {
                var allocate = (delegate* unmanaged[Cdecl]<ulong, nint>)Export("sqlite3_malloc64");
                nint memory = allocate((ulong)image.Length);
                if (memory == 0) throw new OutOfMemoryException("Native fuzz image allocation");
                Marshal.Copy(image, 0, memory, image.Length);
                if (combined && image.Length > 19 && image[18] == 2 && image[19] == 2) { ((byte*)memory)[18] = 1; ((byte*)memory)[19] = 1; }
                var deserialize = (delegate* unmanaged[Cdecl]<nint, byte*, nint, long, long, uint, int>)Export("sqlite3_deserialize");
                fixed (byte* schema = "main\0"u8) OpenCode = deserialize(db.DangerousGetHandle(), schema, memory, image.Length, image.Length, 3);
            }
            ((delegate* unmanaged[Cdecl]<nint, long, void>)Fixture("pumadb_fuzz_size_limit"))(db.DangerousGetHandle(), maximumBytes);
            ((delegate* unmanaged[Cdecl]<nint, void>)Fixture("pumadb_fuzz_seed"))(db.DangerousGetHandle());
        }
        else
        {
            memoryVfs = MemoryVfs.CreateEphemeral(maximumBytes);
            var options = new DatabaseOptions { Vfs = memoryVfs, Storage = new() { Durability = mode == "FULL" ? PumaDB.Storage.Durability.Full : PumaDB.Storage.Durability.Normal } };
            try
            {
                if (image.Length != 0 && !oss)
                {
                    using var file = memoryVfs.Open("/main.db"); file.Write(0, image);
                    // Same owned-image boundary as the existing Tcl corruption
                    // fixture. Preserve all damaged bytes; only convert a
                    // recognized rollback header for PumaDB's WAL pager.
                    if (image.Length >= 20 && image[18] == 1 && image[19] == 1) file.Write(18, [2, 2]);
                }
                Managed = Database.Open("/main.db", options);
            }
            catch (EngineException error) when (error.PrimaryCode is not (ResultCode.Internal or ResultCode.Misuse)) { OpenCode = (int)error.Code; }
        }
    }
    internal void Limit(int category, int value)
    { if (Managed is not null) Managed.Limits.Set((LimitCategory)category, value); else raw.sqlite3_limit(Native!, category, value); }
    internal void Progress(int interval, Func<bool> handler)
    { if (Managed is not null) Managed.SetProgressHandler(interval, handler); else raw.sqlite3_progress_handler(Native!, interval, _ => handler() ? 1 : 0, null); }
    internal void Authorize(Func<string, string?, string?, bool> callback)
    {
        if (Managed is not null) Managed.SetAuthorizer(r => callback(r.Action, r.Object, r.Column) ? AuthorizationResult.Allow : AuthorizationResult.Deny);
        else raw.sqlite3_set_authorizer(Native!, (_, action, one, two, _, _) => callback(action switch { 24 => "ATTACH", 19 => "PRAGMA", 21 => "SELECT", 20 => "READ", 31 => "FUNCTION", _ => "OTHER" }, one.utf8_to_string(), two.utf8_to_string()) ? raw.SQLITE_OK : raw.SQLITE_DENY, null);
    }
    internal void Configure(int nativeSetting, DatabaseSetting setting, bool value)
    {
        if (Managed is not null) Managed.Configure(setting, value);
        else { int actual; ((delegate* unmanaged[Cdecl]<nint, int, int, int*, int>)Fixture("pumadb_fuzz_config"))(Native!.DangerousGetHandle(), nativeSetting, value ? 1 : 0, &actual); }
    }
    internal void Settings(uint flags, uint optimizations)
    {
        foreach (var (mask, native, managed, defaultValue) in new (uint, int, DatabaseSetting, bool)[]
        { (1,1002,DatabaseSetting.ForeignKeys,false), (2,1003,DatabaseSetting.Triggers,true), (4,1015,DatabaseSetting.Views,true),
          (8,1007,DatabaseSetting.QueryPlannerStability,false), (32,1010,DatabaseSetting.Defensive,false), (64,1011,DatabaseSetting.WritableSchema,false),
          (512,1019,DatabaseSetting.ReverseScanOrder,false), (8192,1017,DatabaseSetting.TrustedSchema,true) })
            if ((flags & mask) != 0) Configure(native, managed, !defaultValue);
        Optimize(optimizations);
    }
    internal void Optimize(uint mask)
    {
        if (Managed is not null) Managed.DisableTestOptimizations((Database.TestOptimizations)mask & Database.TestOptimizations.Supported);
        else ((delegate* unmanaged[Cdecl]<nint, uint, void>)Fixture("pumadb_fuzz_optimizations"))(Native!.DangerousGetHandle(), mask);
    }
    internal FuzzStatement? Prepare(ReadOnlySpan<byte> sql, out int code, out int consumed)
    {
        if (Managed is not null)
        {
            var prepared = Managed.Prepare(sql); code = (int)prepared.Code; consumed = prepared.ConsumedUtf8Bytes;
            return prepared.Statement is { } statement ? new(statement) : null;
        }
        code = raw.sqlite3_prepare_v2(Native!, sql, out var native, out var tail); consumed = sql.Length - tail.Length;
        if (native.IsInvalid) { native.Dispose(); return null; }
        externalStatements++;
        return new(native, () => externalStatements--);
    }
    internal void VerifyClosedStatements()
    {
        // FTS keeps private prepared statements on its connection. Those
        // appear in sqlite3_next_stmt too; sqlite3_close disconnects the
        // module and finalizes them. Track our statements and check close.
        if (Managed is not null && Managed.GetStatements().Count != 0 || externalStatements != 0)
            throw new InvalidDataException("Fuzz statement leak");
    }

    public void Dispose()
    {
        try
        {
            Managed?.Dispose();
            if (Native is not null)
            {
                int code = raw.sqlite3_close(Native);
                if (code != raw.SQLITE_OK) throw new InvalidDataException("Native fuzz connection close: " + code);
            }
        }
        finally
        {
            memoryVfs?.ReleasePrivateStorage();
            if (Native is not null) ((delegate* unmanaged[Cdecl]<long, long>)Export("sqlite3_hard_heap_limit64"))(0);
        }
    }
}

internal sealed class FuzzStatement : IDisposable
{
    internal Statement? Managed;
    internal sqlite3_stmt? Native;
    internal FuzzStatement(Statement managed) => Managed = managed;
    private Action? closed;
    internal FuzzStatement(sqlite3_stmt native, Action? closed = null) { Native = native; this.closed = closed; }
    internal int Step() => Managed is not null ? (int)Managed.Step() : raw.sqlite3_step(Native!);
    internal void Reset() { if (Managed is not null) Managed.Reset(); else raw.sqlite3_reset(Native!); }
    internal string Sql => Managed is not null ? Managed.Sql : raw.sqlite3_sql(Native!).utf8_to_string();
    internal void BindDebug()
    {
        int count = Managed?.ParameterCount ?? raw.sqlite3_bind_parameter_count(Native!);
        for (int i = 1; i <= count; i++)
        {
            string? name = Managed is not null ? Managed.GetParameterName(i) : raw.sqlite3_bind_parameter_name(Native!, i).utf8_to_string();
            if (name?.StartsWith("$int_", StringComparison.Ordinal) == true)
            { int value = DebugInteger(name.AsSpan(5)); if (Managed is not null) Managed.Bind(i, (long)value); else raw.sqlite3_bind_int(Native!, i, value); }
            else if (name?.StartsWith("$text_", StringComparison.Ordinal) == true)
            { if (Managed is not null) Managed.BindText(i, name[6..]); else raw.sqlite3_bind_text(Native!, i, name[6..]); }
        }
    }
    // fuzzcheck uses atoi, including its prefix parsing and unchecked int wrap.
    internal static int DebugInteger(ReadOnlySpan<char> text)
    {
        int at = 0, value = 0, sign = 1;
        while (at < text.Length && text[at] is ' ' or '\t' or '\r' or '\n' or '\v' or '\f') at++;
        if (at < text.Length && text[at] is '+' or '-') { if (text[at] == '-') sign = -1; at++; }
        while (at < text.Length && text[at] is >= '0' and <= '9') value = unchecked(value * 10 + text[at++] - '0');
        return unchecked(value * sign);
    }

    internal void ReadText()
    {
        int count = Managed?.ColumnCount ?? raw.sqlite3_column_count(Native!);
        for (int i = 0; i < count; i++) { if (Managed is not null) _ = Managed.GetText(i); else _ = raw.sqlite3_column_text(Native!, i); }
    }
    public void Dispose() { Managed?.Dispose(); Native?.Dispose(); Interlocked.Exchange(ref closed, null)?.Invoke(); }
}
