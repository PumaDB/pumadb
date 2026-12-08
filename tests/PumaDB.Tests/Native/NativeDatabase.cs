using System.Runtime.InteropServices;
using System.Text;

namespace PumaDB.Tests.Native;

// Test/benchmark oracle only. This file is never included by the production project.
public readonly record struct NativeValue(int StorageClass, long Integer = 0, double Real = 0, string? Text = null, byte[]? Blob = null, byte[]? Utf8 = null)
{
    public static NativeValue Null => new(5);
    public static NativeValue From(long value) => new(1, Integer: value);
    public static NativeValue From(double value) => double.IsNaN(value) ? Null : new(2, Real: value);
    public static NativeValue From(string value) => new(3, Text: value, Utf8: Encoding.UTF8.GetBytes(value));
    public static NativeValue FromUtf8(byte[] value) => new(3, Text: Encoding.UTF8.GetString(value), Utf8: value);
    public static NativeValue From(byte[] value) => new(4, Blob: value);

    public bool ContentEquals(NativeValue other) => StorageClass == other.StorageClass && StorageClass switch
    {
        1 => Integer == other.Integer,
        2 => Real.Equals(other.Real),
        3 => (Utf8 ?? Encoding.UTF8.GetBytes(Text!)).AsSpan().SequenceEqual(other.Utf8 ?? Encoding.UTF8.GetBytes(other.Text!)),
        4 => (Blob ?? []).AsSpan().SequenceEqual(other.Blob ?? []),
        5 => true,
        _ => false,
    };
}

public sealed record NativeResult(NativeValue[][] Rows, int ResultCode, int ExtendedCode, long Changes,
    long LastInsertRowId, bool AutoCommit, string? Error)
{
    // Unordered mode preserves duplicate multiplicity and exact storage classes.
    public bool EquivalentTo(NativeResult other, bool ordered = true)
    {
        if (ResultCode != other.ResultCode || ExtendedCode != other.ExtendedCode || Changes != other.Changes ||
            LastInsertRowId != other.LastInsertRowId || AutoCommit != other.AutoCommit || Rows.Length != other.Rows.Length)
            return false;
        static bool Equal(NativeValue[] a, NativeValue[] b) => a.Length == b.Length && a.Zip(b).All(p => p.First.ContentEquals(p.Second));
        if (ordered) return Rows.Zip(other.Rows).All(p => Equal(p.First, p.Second));
        var used = new bool[Rows.Length];
        foreach (var row in Rows)
        {
            int found = -1;
            for (int i = 0; i < other.Rows.Length; i++)
                if (!used[i] && Equal(row, other.Rows[i])) { found = i; break; }
            if (found < 0) return false;
            used[found] = true;
        }
        return true;
    }
}

public sealed partial class NativeDatabase : IDisposable
{
    private nint _db;
    public static string SourceId => Marshal.PtrToStringUTF8(Sqlite.sqlite3_sourceid())!;
    public int Limit(int category,int value)=>Sqlite.sqlite3_limit(_db,category,value);

    public NativeDatabase(string path = ":memory:", bool readOnly = false, bool uri = false)
    {
        int rc = Sqlite.sqlite3_open_v2(path, out _db, (readOnly ? 1 : 2 | 4) | (uri ? 0x40 : 0), 0);
        if (rc != 0)
        {
            string error = Marshal.PtrToStringUTF8(Sqlite.sqlite3_errmsg(_db)) ?? "sqlite3_open_v2 failed";
            Dispose();
            throw new InvalidOperationException(error);
        }
        Sqlite.sqlite3_extended_result_codes(_db, 1);
    }

    public void Execute(string sql)
    {
        ObjectDisposedException.ThrowIf(_db == 0, this);
        int rc = Sqlite.sqlite3_exec(_db, sql, 0, 0, out nint error);
        if (rc == 0) return;
        string message = Marshal.PtrToStringUTF8(error) ?? "Native execution failed";
        Sqlite.sqlite3_free(error);
        throw new InvalidOperationException($"SQLite {rc}: {message}");
    }

    public NativeResult Query(string sql, params NativeValue[] parameters)
    {
        ObjectDisposedException.ThrowIf(_db == 0, this);
        int rc = Sqlite.sqlite3_prepare_v2(_db, sql, -1, out nint statement, 0);
        var rows = new List<NativeValue[]>();
        try
        {
            if (rc == 0 && statement != 0)
            {
                if (Sqlite.sqlite3_bind_parameter_count(statement) != parameters.Length)
                    throw new ArgumentException("Every native parameter must have an explicit typed binding.", nameof(parameters));
                for (int i = 0; i < parameters.Length && rc == 0; i++)
                    rc = Bind(statement, i + 1, parameters[i]);
                if (rc == 0)
                {
                    while ((rc = Sqlite.sqlite3_step(statement)) == 100)
                    {
                        var row = new NativeValue[Sqlite.sqlite3_column_count(statement)];
                        for (int i = 0; i < row.Length; i++) row[i] = Read(statement, i);
                        rows.Add(row);
                    }
                }
            }
            int primary = rc is 101 or 0 ? 0 : rc & 255;
            return new(rows.ToArray(), primary, primary == 0 ? 0 : rc, Sqlite.sqlite3_changes64(_db),
                Sqlite.sqlite3_last_insert_rowid(_db), Sqlite.sqlite3_get_autocommit(_db) != 0,
                primary == 0 ? null : Marshal.PtrToStringUTF8(Sqlite.sqlite3_errmsg(_db)));
        }
        finally
        {
            if (statement != 0) Sqlite.sqlite3_finalize(statement);
        }
    }

    private static int Bind(nint statement, int index, NativeValue value) => value.StorageClass switch
    {
        5 => Sqlite.sqlite3_bind_null(statement, index),
        1 => Sqlite.sqlite3_bind_int64(statement, index, value.Integer),
        2 => Sqlite.sqlite3_bind_double(statement, index, value.Real),
        3 => BindBytes(statement, index, value.Utf8 ?? Encoding.UTF8.GetBytes(value.Text!), text: true),
        4 => BindBytes(statement, index, value.Blob!, text: false),
        _ => throw new ArgumentOutOfRangeException(nameof(value)),
    };

    private static unsafe int BindBytes(nint statement, int index, byte[] bytes, bool text)
    {
        byte sentinel = 0;
        fixed (byte* data = bytes)
        {
            byte* pointer = bytes.Length == 0 ? &sentinel : data;
            return text
                ? Sqlite.sqlite3_bind_text(statement, index, (nint)pointer, bytes.Length, -1)
                : Sqlite.sqlite3_bind_blob(statement, index, (nint)pointer, bytes.Length, -1);
        }
    }

    private static NativeValue Read(nint statement, int index)
    {
        int kind = Sqlite.sqlite3_column_type(statement, index);
        if (kind == 1) return NativeValue.From(Sqlite.sqlite3_column_int64(statement, index));
        if (kind == 2) return NativeValue.From(Sqlite.sqlite3_column_double(statement, index));
        if (kind == 5) return NativeValue.Null;
        nint data = kind == 3 ? Sqlite.sqlite3_column_text(statement, index) : Sqlite.sqlite3_column_blob(statement, index);
        int length = Sqlite.sqlite3_column_bytes(statement, index);
        var bytes = new byte[length];
        if (length != 0) Marshal.Copy(data, bytes, 0, length);
        return kind == 3 ? NativeValue.FromUtf8(bytes) : NativeValue.From(bytes);
    }

    public void Dispose()
    {
        if (_db == 0) return;
        int rc = Sqlite.sqlite3_close_v2(_db);
        _db = 0;
        if (rc != 0) throw new InvalidOperationException($"Native close returned {rc}");
    }

    private static partial class Sqlite
    {
        private const string Library = "pumadb_native_oracle";

        static Sqlite()
        {
            NativeLibrary.SetDllImportResolver(typeof(Sqlite).Assembly, (name, _, _) =>
            {
                if (name != Library) return 0;
                string? configured = Environment.GetEnvironmentVariable("PUMADB_NATIVE_LIBRARY");
                if (configured is not null) return NativeLibrary.Load(Path.GetFullPath(configured));
                for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory != null; directory = directory.Parent)
                {
                    string path = Path.Combine(directory.FullName, "artifacts/native/enabled", OperatingSystem.IsWindows() ? "sqlite3.dll" : OperatingSystem.IsLinux() ? "libsqlite3.so" : "libsqlite3.dylib");
                    if (File.Exists(path)) return NativeLibrary.Load(path);
                }
                throw new DllNotFoundException("Run python3 tools/native/build.py before native oracle tests.");
            });
        }

        [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)] internal static partial int sqlite3_open_v2(string path, out nint db, int flags, nint vfs);
        [LibraryImport(Library)] internal static partial int sqlite3_close_v2(nint db);
        [LibraryImport(Library)] internal static partial int sqlite3_limit(nint db,int category,int value);
        [LibraryImport(Library)] internal static partial nint sqlite3_sourceid();
        [LibraryImport(Library)] internal static partial nint sqlite3_errmsg(nint db);
        [LibraryImport(Library)] internal static partial int sqlite3_extended_result_codes(nint db, int enabled);
        [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)] internal static partial int sqlite3_exec(nint db, string sql, nint callback, nint context, out nint error);
        [LibraryImport(Library)] internal static partial void sqlite3_free(nint pointer);
        [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)] internal static partial int sqlite3_prepare_v2(nint db, string sql, int length, out nint statement, nint tail);
        [LibraryImport(Library)] internal static partial int sqlite3_step(nint statement);
        [LibraryImport(Library)] internal static partial int sqlite3_finalize(nint statement);
        [LibraryImport(Library)] internal static partial int sqlite3_bind_parameter_count(nint statement);
        [LibraryImport(Library)] internal static partial int sqlite3_bind_null(nint statement, int index);
        [LibraryImport(Library)] internal static partial int sqlite3_bind_int64(nint statement, int index, long value);
        [LibraryImport(Library)] internal static partial int sqlite3_bind_double(nint statement, int index, double value);
        [LibraryImport(Library)] internal static partial int sqlite3_bind_text(nint statement, int index, nint value, int length, nint destructor);
        [LibraryImport(Library)] internal static partial int sqlite3_bind_blob(nint statement, int index, nint value, int length, nint destructor);
        [LibraryImport(Library)] internal static partial int sqlite3_column_count(nint statement);
        [LibraryImport(Library)] internal static partial int sqlite3_column_type(nint statement, int index);
        [LibraryImport(Library)] internal static partial long sqlite3_column_int64(nint statement, int index);
        [LibraryImport(Library)] internal static partial double sqlite3_column_double(nint statement, int index);
        [LibraryImport(Library)] internal static partial nint sqlite3_column_text(nint statement, int index);
        [LibraryImport(Library)] internal static partial nint sqlite3_column_blob(nint statement, int index);
        [LibraryImport(Library)] internal static partial int sqlite3_column_bytes(nint statement, int index);
        [LibraryImport(Library)] internal static partial long sqlite3_changes64(nint db);
        [LibraryImport(Library)] internal static partial long sqlite3_last_insert_rowid(nint db);
        [LibraryImport(Library)] internal static partial int sqlite3_get_autocommit(nint db);
    }
}
