using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using PumaDB.Api;
using PumaDB.Core;

namespace PumaDB.SqliteParity;

internal static class FtsLargeBoundary
{
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int Open([MarshalAs(UnmanagedType.LPUTF8Str)] string path, out nint db, int flags, nint vfs);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int Prepare(nint db, [MarshalAs(UnmanagedType.LPUTF8Str)] string sql, int length, out nint statement, nint tail);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int Bind(nint statement, int index, nint bytes, ulong length, nint destroy, byte encoding);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int Unary(nint handle);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int Column(nint statement, int column);

    // Companion to the *unmodified* fts5bigtok2 Tcl schedule. Tclsqlite ignores
    // the oversized bind return code, then inserts NULL. This explicit API
    // owner verifies that boundary at its actual 1.08 GB length on both engines.
    internal static void Run()
    {
        const int length = 1_080_000_000;
        byte[] input = GC.AllocateUninitializedArray<byte>(length);
        input.AsSpan().Fill((byte)'a');
        string libraryPath = Path.Combine(Oracle.Root, "artifacts/native/enabled", OperatingSystem.IsWindows() ? "sqlite3.dll" : OperatingSystem.IsLinux() ? "libsqlite3.so" : "libsqlite3.dylib");
        nint library = NativeLibrary.Load(libraryPath);
        T Symbol<T>(string name) where T : Delegate => Marshal.GetDelegateForFunctionPointer<T>(NativeLibrary.GetExport(library, name));
        var close = Symbol<Unary>("sqlite3_close");
        var finalize = Symbol<Unary>("sqlite3_finalize");
        nint native = 0, statement = 0;
        var watch = Stopwatch.StartNew();
        try
        {
            Check(Symbol<Open>("sqlite3_open_v2") (":memory:", out native, 6, 0), 0);
            var prepare = Symbol<Prepare>("sqlite3_prepare_v2");
            var step = Symbol<Unary>("sqlite3_step");
            Check(prepare(native, "CREATE VIRTUAL TABLE f USING fts5(x)", -1, out statement, 0), 0);
            Check(step(statement), 101); Check(finalize(statement), 0); statement = 0;
            Check(prepare(native, "INSERT INTO f VALUES(?1)", -1, out statement, 0), 0);
            var pinned = GCHandle.Alloc(input, GCHandleType.Pinned);
            int nativeBind;
            try { nativeBind = Symbol<Bind>("sqlite3_bind_text64")(statement, 1, pinned.AddrOfPinnedObject(), length, 0, 1); }
            finally { pinned.Free(); }
            Check(nativeBind, 18);
            Check(step(statement), 101); Check(finalize(statement), 0); statement = 0;
            Check(prepare(native, "SELECT x IS NULL FROM f", -1, out statement, 0), 0);
            Check(step(statement), 100); Check(Symbol<Column>("sqlite3_column_int")(statement, 0), 1);
            Check(finalize(statement), 0); statement = 0;

            using var db = Database.Open(":memory:");
            db.Execute("CREATE VIRTUAL TABLE f USING fts5(x)");
            using var insert = db.Prepare("INSERT INTO f VALUES(?1)").Statement!;
            Check((int)insert.BindText(1, "old"), 0);
            long before = GC.GetAllocatedBytesForCurrentThread();
            var code = insert.BindText(1, input);
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            Check((int)code, 18);
            if (allocated > 4096) throw new InvalidDataException("Oversized text binding copied its input.");
            Check((int)insert.Step(), (int)ResultCode.Done);
            if (db.Query("SELECT x IS NULL FROM f")[0][0].Integer != 1) throw new InvalidDataException("Failed bind retained an earlier value.");
            Console.WriteLine(JsonSerializer.Serialize(new { length, nativeBind, managedBind = (int)code, insertedNull = true, managedBindingAllocatedBytes = allocated, seconds = watch.Elapsed.TotalSeconds }));
            GC.KeepAlive(input);
        }
        finally
        {
            if (statement != 0) finalize(statement);
            if (native != 0) close(native);
            NativeLibrary.Free(library);
        }
    }

    private static void Check(int actual, int expected)
    {
        if (actual != expected) throw new InvalidDataException($"Large boundary returned {actual}, expected {expected}.");
    }
}
