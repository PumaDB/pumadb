using System.Runtime.InteropServices;
using System.Text;

namespace PumaDB.Tests.Native;

public sealed partial class NativeDatabase
{
    public readonly record struct PrepareInfo(int Code, int Offset, int Tail, int ParameterCount, string?[] Names, string? Error, string[] Columns);
    public unsafe void Execute(ReadOnlySpan<byte> sql)
    {
        byte[] bytes = [..sql, 0];
        fixed (byte* text = bytes)
        {
            int offset = 0;
            while (offset < sql.Length)
            {
                int code = Sqlite.sqlite3_prepare_v2_bytes(_db, (nint)(text + offset), sql.Length - offset, out nint statement, out nint tail);
                try
                {
                    if (code == 0 && statement != 0) while ((code = Sqlite.sqlite3_step(statement)) == 100) { }
                    if (code is not (0 or 101)) throw new InvalidOperationException($"SQLite {code}: {Marshal.PtrToStringUTF8(Sqlite.sqlite3_errmsg(_db))}");
                }
                finally { if (statement != 0) Sqlite.sqlite3_finalize(statement); }
                int next = (int)(tail - (nint)text);
                if (next <= offset) break;
                offset = next;
            }
        }
    }
    public unsafe PrepareInfo InspectPrepare(string sql)
        => InspectPrepare(Encoding.UTF8.GetBytes(sql));
    public unsafe PrepareInfo InspectPrepare(ReadOnlySpan<byte> sql, bool bounded = false)
    {
        byte[] bytes = [..sql, 0];
        fixed (byte* text = bytes)
        {
            int code = Sqlite.sqlite3_prepare_v2_bytes(_db,(nint)text,bounded ? sql.Length : -1,out nint statement,out nint tail);
            int count = statement == 0 ? 0 : Sqlite.sqlite3_bind_parameter_count(statement);
            string?[] names = new string?[count];
            for (int i=0;i<count;i++) names[i] = Marshal.PtrToStringUTF8(Sqlite.sqlite3_bind_parameter_name(statement,i+1));
            string[] columns = new string[statement == 0 ? 0 : Sqlite.sqlite3_column_count(statement)];
            for (int i=0;i<columns.Length;i++) columns[i] = Marshal.PtrToStringUTF8(Sqlite.sqlite3_column_name(statement,i))!;
            var result = new PrepareInfo(code,Sqlite.sqlite3_error_offset(_db),(int)(tail-(nint)text),count,names,code==0?null:Marshal.PtrToStringUTF8(Sqlite.sqlite3_errmsg(_db)),columns);
            if (statement != 0) Sqlite.sqlite3_finalize(statement);
            return result;
        }
    }
    public static long Incomplete(string sql) => Sqlite.sqlite3_incomplete(sql);
    public static bool Complete(string sql) => Sqlite.sqlite3_complete(sql) != 0;
    public static bool IsKeyword(string text) => Sqlite.sqlite3_keyword_check(text, Encoding.UTF8.GetByteCount(text)) != 0;
    public PrepareInfo InspectPrepareDenyingSelect(string sql)
    {
        Sqlite.Authorizer callback = (_, action, _, _, _, _) => action == 21 ? 1 : 0;
        int rc = Sqlite.sqlite3_set_authorizer(_db, callback, 0);
        if (rc != 0) throw new InvalidOperationException("Native authorizer setup failed: " + rc);
        try { return InspectPrepare(sql); }
        finally { Sqlite.sqlite3_set_authorizer(_db, null, 0); GC.KeepAlive(callback); }
    }
    public NativeResult QueryAuthorizing(string sql,Func<int,string?,string?,int> authorize)
    {
        Sqlite.Authorizer callback=(_,action,first,second,_,_)=>authorize(action,Marshal.PtrToStringUTF8(first),Marshal.PtrToStringUTF8(second));
        int rc=Sqlite.sqlite3_set_authorizer(_db,callback,0);
        if(rc!=0)throw new InvalidOperationException("Native authorizer setup failed: "+rc);
        try{return Query(sql);}
        finally{Sqlite.sqlite3_set_authorizer(_db,null,0);GC.KeepAlive(callback);}
    }
    public NativeResult QueryAuthorizing(string sql,Func<int,string?,string?,string?,string?,int> authorize)
    {
        Sqlite.Authorizer callback=(_,action,first,second,schema,source)=>authorize(action,
            Marshal.PtrToStringUTF8(first),Marshal.PtrToStringUTF8(second),
            Marshal.PtrToStringUTF8(schema),Marshal.PtrToStringUTF8(source));
        int rc=Sqlite.sqlite3_set_authorizer(_db,callback,0);
        if(rc!=0)throw new InvalidOperationException("Native authorizer setup failed: "+rc);
        try{return Query(sql);}
        finally{Sqlite.sqlite3_set_authorizer(_db,null,0);GC.KeepAlive(callback);}
    }
    private static partial class Sqlite
    {
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        internal delegate int Authorizer(nint context, int action, nint first, nint second, nint database, nint trigger);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        internal static extern int sqlite3_set_authorizer(nint db, Authorizer? authorizer, nint context);
        [LibraryImport(Library,EntryPoint="sqlite3_prepare_v2")] internal static partial int sqlite3_prepare_v2_bytes(nint db,nint sql,int length,out nint statement,out nint tail);
        [LibraryImport(Library)] internal static partial int sqlite3_error_offset(nint db);
        [LibraryImport(Library)] internal static partial nint sqlite3_bind_parameter_name(nint statement,int index);
        [LibraryImport(Library)] internal static partial nint sqlite3_column_name(nint statement,int index);
        [LibraryImport(Library,StringMarshalling=StringMarshalling.Utf8)] internal static partial long sqlite3_incomplete(string sql);
        [LibraryImport(Library,StringMarshalling=StringMarshalling.Utf8)] internal static partial int sqlite3_complete(string sql);
        [LibraryImport(Library,StringMarshalling=StringMarshalling.Utf8)] internal static partial int sqlite3_keyword_check(string text,int length);
    }
}
