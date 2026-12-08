using System.Runtime.InteropServices;

namespace PumaDB.Tests.Native;

public sealed partial class NativeDatabase
{
    public static string ErrorString(int code)=>Marshal.PtrToStringUTF8(Sqlite.sqlite3_errstr(code))!;
    public static string[] Keywords()=>Enumerable.Range(0,Sqlite.sqlite3_keyword_count()).Select(i=>
    {Sqlite.sqlite3_keyword_name(i,out nint text,out int length);return Marshal.PtrToStringUTF8(text,length)!;}).ToArray();
    private static partial class Sqlite
    {
        [LibraryImport(Library)] internal static partial nint sqlite3_errstr(int code);
        [LibraryImport(Library)] internal static partial int sqlite3_keyword_count();
        [LibraryImport(Library)] internal static partial int sqlite3_keyword_name(int index,out nint text,out int length);
    }
}
