extern alias Native;
using System.Data.Common;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using PumaDB.Core;
using PumaDB.Storage;
using ReferenceConnection = Native::Microsoft.Data.Sqlite.SqliteConnection;

namespace PumaDB.SqliteParity;

// Complete Tcl walthread workloads. Each role owns its connection on one
// dedicated thread or in one acknowledged child process; no pool is involved.
internal static class WalThreadSource
{
    internal sealed record Result(int ProcessId, int ThreadId, string Role, int Ordinal,
        long Iterations, long Reads, long Writes, long Checkpoints, long BusyCalls, long ElapsedMs);

    internal static void Child(string path, string engine, string mode, int stage, string role, int ordinal)
    {
        Oracle.Load();
        Console.WriteLine("ready");
        if (Console.ReadLine() != "go") throw new InvalidDataException("Missing worker start acknowledgement");
        Console.WriteLine(JsonSerializer.Serialize(Work(path, engine, mode, stage, role, ordinal)));
    }

    internal static Result Work(string path, string engine, string mode, int stage, string role, int ordinal)
    {
        var clock = Stopwatch.StartNew();
        int duration = stage == 5 ? 1000 : 20000;
        long iterations = 0, reads = 0, writes = 0, checkpoints = 0, busy = 0;
        bool Retry() { Interlocked.Increment(ref busy); Thread.Sleep(10); return clock.ElapsedMilliseconds < duration + 180000; }
        using var first = new Session(path, engine, mode, Retry);
        first.Execute($"SELECT randomblob({ordinal * 5})");
        if (stage == 2) first.Dispose(); // Original churn closes the initial handle.
        if (stage is 3 or 4 && role != "r")
            first.Hook(frames =>
            {
                if (frames <= (stage == 3 ? 10 : 15)) return;
                try { first.Execute("PRAGMA wal_checkpoint"); checkpoints++; }
                catch (DbException error) when (stage == 3 && (Executor.Error(error, "checkpoint").Extended & 255) == 5) { }
            });
        long next = ordinal;
        int row = 1;
        do
        {
            switch (stage)
            {
                case 1 when role == "ckpt":
                    first.Execute("PRAGMA wal_checkpoint"); checkpoints++;
                    Thread.Sleep(500);
                    break;
                case 1:
                    first.Execute("BEGIN");
                    first.Integrity();
                    string before = first.Digest(excludeLast: true);
                    Require(before == first.Scalar("SELECT x FROM t1 WHERE rowid=(SELECT max(rowid) FROM t1)")?.ToString(), "Stored MD5 history differs");
                    Require(before == first.Digest(excludeLast: true), "Held reader snapshot changed");
                    first.Execute("COMMIT"); reads++;
                    first.Execute($"BEGIN;INSERT INTO t1 VALUES(randomblob({101 + ordinal}));INSERT INTO t1 VALUES(randomblob({101 + ordinal}))");
                    first.Execute($"INSERT INTO t1 VALUES('{first.Digest()}');COMMIT"); writes++;
                    break;
                case 2:
                    using (var db = new Session(path, engine, mode, Retry))
                    {
                        db.Execute("SELECT * FROM sqlite_master"); reads++;
                        // Both original churn roles retain their distinct BLOB
                        // lengths; the rollback selector is outside this port.
                        db.Execute("PRAGMA journal_mode=WAL");
                        db.Execute($"BEGIN;INSERT INTO t1 VALUES(NULL,randomblob({(role == "RB" ? 100 : 110) + ordinal}))");
                        Require(!File.Exists(path + "-journal") && File.Exists(path + "-wal"), "Unexpected transaction sidecars");
                        db.Execute("COMMIT"); writes++;
                        db.Integrity();
                    }
                    break;
                case 3:
                    while (first.Number("SELECT max(cnt) FROM t1") != next - 1 && clock.ElapsedMilliseconds < duration) Thread.Yield();
                    if (clock.ElapsedMilliseconds < duration)
                    {
                        long sum1 = first.Number("SELECT sum(cnt) FROM t1"), sum2 = first.Number("SELECT sum(sum1) FROM t1");
                        first.Execute($"INSERT INTO t1 VALUES({next},{sum1},{sum2})");
                        writes++; next += 10;
                        first.Integrity(); reads++;
                    }
                    break;
                case 4 when role == "r":
                    first.Integrity(); reads++;
                    break;
                case 4:
                    first.Execute($"REPLACE INTO t1 VALUES({row},randomblob(300))");
                    writes++; if (++row == 10) row = 1;
                    break;
                case 5:
                    Require(first.Number("SELECT count(*) FROM t1") == 65536, "Incomplete large-WAL population");
                    Require(first.Number("SELECT sum(length(x)) FROM t1") == 65536L * 900, "Incomplete large-WAL payload");
                    reads++;
                    break;
                default: throw new ArgumentOutOfRangeException(nameof(stage));
            }
            iterations++;
        } while (stage != 5 && clock.ElapsedMilliseconds < duration);
        return new(Environment.ProcessId, Environment.CurrentManagedThreadId, role, ordinal,
            iterations, reads, writes, checkpoints, busy, clock.ElapsedMilliseconds);
    }

    internal static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidDataException(message);
    }

    internal sealed class Session : IDisposable
    {
        private readonly DbConnection _db;
        private readonly List<Delegate> _callbacks = [];
        private bool _disposed;
        private Exception? _callbackError;
        private static readonly nint Library = NativeLibrary.Load(Path.Combine(Oracle.Root, "artifacts/native/enabled",
            OperatingSystem.IsWindows() ? "sqlite3.dll" : OperatingSystem.IsMacOS() ? "libsqlite3.dylib" : "libsqlite3.so"));
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int BusyCallback(nint context, int attempts);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int WalCallback(nint context, nint db, nint name, int frames);

        internal unsafe Session(string path, string engine, string mode, Func<bool>? retry = null)
        {
            retry ??= () => false;
            _db = engine == "native" ? new ReferenceConnection($"Data Source={path};Pooling=False;Default Timeout=0") :
                new ManagedConnection($"Data Source={path}") { Options = new() { Storage = new()
                { PageSize = 1024, AutoCheckpointPages = 0, BusyHandler = _ => retry() } } };
            try
            {
                while (true)
                {
                    try { _db.Open(); break; }
                    catch (DbException error) when ((Executor.Error(error, "open").Extended & 255) == 5 && retry()) { }
                }
                if (_db is ManagedConnection managed) managed.Session.SetBusyHandler(_ => retry());
                else
                {
                    BusyCallback callback = (_, _) => retry() ? 1 : 0;
                    _callbacks.Add(callback);
                    var install = (delegate* unmanaged[Cdecl]<nint, nint, nint, int>)NativeLibrary.GetExport(Library, "sqlite3_busy_handler");
                    NativeCheck(install(((ReferenceConnection)_db).Handle!.DangerousGetHandle(), Marshal.GetFunctionPointerForDelegate(callback), 0));
                }
                Execute($"PRAGMA page_size=1024;PRAGMA journal_mode=WAL;PRAGMA synchronous={mode};PRAGMA wal_autocheckpoint=0");
            }
            catch { _db.Dispose(); throw; }
        }

        internal unsafe void Hook(Action<int> onCommit)
        {
            void Invoke(int frames)
            {
                try { onCommit(frames); }
                catch (Exception error) { _callbackError = error; }
            }
            if (_db is ManagedConnection managed)
                managed.Session.SetWalHook((_, _, frames) => { Invoke(checked((int)frames)); return ResultCode.Ok; });
            else
            {
                WalCallback callback = (_, _, _, frames) => { Invoke(frames); return 0; };
                _callbacks.Add(callback);
                var install = (delegate* unmanaged[Cdecl]<nint, nint, nint, nint>)NativeLibrary.GetExport(Library, "sqlite3_wal_hook");
                install(((ReferenceConnection)_db).Handle!.DangerousGetHandle(), Marshal.GetFunctionPointerForDelegate(callback), 0);
            }
        }

        internal void Execute(string sql)
        {
            if (_db is ReferenceConnection native) NativeCheck(SQLitePCL.raw.sqlite3_exec(native.Handle, sql));
            else { using var command = _db.CreateCommand(); command.CommandText = sql; command.ExecuteNonQuery(); }
            if (_callbackError is not null) throw new InvalidDataException("WAL callback failed", _callbackError);
        }
        internal object? Scalar(string sql) => Rows(sql).FirstOrDefault()?.FirstOrDefault();
        internal long Number(string sql) => Convert.ToInt64(Scalar(sql), CultureInfo.InvariantCulture);
        internal void Integrity() => Require(Scalar("PRAGMA integrity_check")?.ToString() == "ok", "Integrity check failed");
        internal string Digest(bool excludeLast = false)
        {
            // test_md5.c hashes raw sqlite3_value_text bytes up to the first
            // NUL, including BLOB arguments. HEX transports those bytes through
            // both public APIs without lossy .NET UTF-8 decoding.
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.MD5);
            foreach (var row in Rows("SELECT hex(x) FROM t1" +
                (excludeLast ? " WHERE rowid!=(SELECT max(rowid) FROM t1)" : "") + " ORDER BY rowid"))
            {
                byte[] bytes = Convert.FromHexString((string)row[0]!);
                int nul = Array.IndexOf(bytes, (byte)0);
                hash.AppendData(bytes.AsSpan(0, nul < 0 ? bytes.Length : nul));
            }
            return Convert.ToHexStringLower(hash.GetHashAndReset());
        }
        internal IEnumerable<object?[]> Rows(string sql)
        {
            if (_db is ReferenceConnection native)
            {
                NativeCheck(SQLitePCL.raw.sqlite3_prepare_v2(native.Handle, sql, out var statement));
                using (statement)
                {
                    int code;
                    while ((code = SQLitePCL.raw.sqlite3_step(statement)) == 100)
                    {
                        var row = new object?[SQLitePCL.raw.sqlite3_column_count(statement)];
                        for (int i = 0; i < row.Length; i++) row[i] = SQLitePCL.raw.sqlite3_column_type(statement, i) switch
                        {
                            1 => SQLitePCL.raw.sqlite3_column_int64(statement, i),
                            2 => SQLitePCL.raw.sqlite3_column_double(statement, i),
                            3 => SQLitePCL.raw.sqlite3_column_text(statement, i).utf8_to_string(),
                            4 => SQLitePCL.raw.sqlite3_column_blob(statement, i).ToArray(),
                            _ => null
                        };
                        yield return row;
                    }
                    NativeCheck(code == 101 ? 0 : code);
                }
            }
            else
            {
                using var command = _db.CreateCommand(); command.CommandText = sql;
                using var reader = command.ExecuteReader();
                while (reader.Read()) yield return Enumerable.Range(0, reader.FieldCount).Select(reader.GetValue).ToArray();
            }
        }
        private void NativeCheck(int code)
        {
            if (code != 0) throw new Native::Microsoft.Data.Sqlite.SqliteException(
                SQLitePCL.raw.sqlite3_errmsg(((ReferenceConnection)_db).Handle).utf8_to_string(), code & 255, code);
        }
        public void Dispose()
        {
            if (_disposed) return;
            _db.Dispose(); _callbacks.Clear(); _disposed = true;
        }
    }
}
