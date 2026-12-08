using System.Runtime.InteropServices;

internal static partial class M16Native
{
    private const string Library="pumadb_m16_diagnostics";
    internal static string LibraryPath(string root)
    {string frozen=Path.Combine(AppContext.BaseDirectory,(OperatingSystem.IsWindows() ? "pumadb_m16_diagnostics.dll" : OperatingSystem.IsLinux() ? "libpumadb_m16_diagnostics.so" : "libpumadb_m16_diagnostics.dylib"));return File.Exists(frozen)?frozen:Path.Combine(root,(OperatingSystem.IsWindows() ? "artifacts/native/m16-diagnostics/pumadb_m16_diagnostics.dll" : OperatingSystem.IsLinux() ? "artifacts/native/m16-diagnostics/libpumadb_m16_diagnostics.so" : "artifacts/native/m16-diagnostics/libpumadb_m16_diagnostics.dylib"));}
    [LibraryImport(Library,EntryPoint="pumadb_m15_open",StringMarshalling=StringMarshalling.Utf8)] internal static partial int Open(string path,out nint db);
    [LibraryImport(Library,EntryPoint="sqlite3_close")] internal static partial int Close(nint db);
    [LibraryImport(Library,EntryPoint="sqlite3_errmsg")] private static partial nint Error(nint db);
    [LibraryImport(Library,EntryPoint="sqlite3_exec",StringMarshalling=StringMarshalling.Utf8)] private static partial int ExecCore(nint db,string sql,nint callback,nint state,nint error);
    [LibraryImport(Library,EntryPoint="sqlite3_prepare_v2",StringMarshalling=StringMarshalling.Utf8)] private static partial int PrepareCore(nint db,string sql,int length,out nint statement,nint tail);
    [LibraryImport(Library,EntryPoint="sqlite3_step")] internal static partial int Step(nint statement);
    [LibraryImport(Library,EntryPoint="sqlite3_column_text")] private static partial nint ColumnText(nint statement,int column);
    [LibraryImport(Library,EntryPoint="sqlite3_reset")] internal static partial int Reset(nint statement);
    [LibraryImport(Library,EntryPoint="sqlite3_finalize")] internal static partial int Finalize(nint statement);
    [LibraryImport(Library,EntryPoint="sqlite3_serialize",StringMarshalling=StringMarshalling.Utf8)] private static partial nint Serialize(nint db,string schema,out long length,uint flags);
    [LibraryImport(Library,EntryPoint="sqlite3_free")] private static partial void Free(nint pointer);
    [LibraryImport(Library,EntryPoint="pumadb_m16_query_batch")] internal static partial int QueryBatch(nint statement,int operations,out M15Native.QueryMetrics metrics);
    [LibraryImport(Library,EntryPoint="pumadb_m16_exec_batch",StringMarshalling=StringMarshalling.Utf8)] internal static partial int ExecuteBatch(nint db,string sql,int operations,out double elapsed);
    internal static int Query(nint statement,out M15Native.QueryMetrics metrics)=>QueryBatch(statement,1,out metrics);
    internal static void Check(int code,nint db=0){if(code!=0)throw new InvalidOperationException($"SQLite {code}: {(db==0?"":Marshal.PtrToStringUTF8(Error(db)))}");}
    internal static void Exec(nint db,string sql)=>Check(ExecCore(db,sql,0,0,0),db);
    internal static byte[] Image(nint db){nint pointer=Serialize(db,"main",out long length,0);if(pointer==0)throw new InvalidOperationException("Native serialization failed");try{byte[] data=new byte[checked((int)length)];Marshal.Copy(pointer,data,0,data.Length);return data;}finally{Free(pointer);}}
    internal static nint Prepare(nint db,string sql){Check(PrepareCore(db,sql,-1,out var statement,0),db);return statement;}
    internal static string[] Explain(nint db,string sql)
    {
        nint statement=Prepare(db,"EXPLAIN QUERY PLAN "+sql);List<string> lines=[];
        try{int code;while((code=Step(statement))==100)lines.Add(Marshal.PtrToStringUTF8(ColumnText(statement,3))??"");if(code!=101)Check(code,db);return lines.ToArray();}
        finally{Check(Finalize(statement));}
    }
}
