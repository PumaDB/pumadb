using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace PumaDB.Tests.Native;

public sealed partial class NativeDatabase
{
    internal unsafe IDisposable AuditCallbacks(List<string> events)
    {
        var handle=GCHandle.Alloc(events);
        int code=Sqlite.sqlite3_create_window_function(_db,"m17_audit",1,1,GCHandle.ToIntPtr(handle),
            (nint)(delegate* unmanaged[Cdecl]<nint,int,nint*,void>)&AuditStep,
            (nint)(delegate* unmanaged[Cdecl]<nint,void>)&AuditFinish,
            (nint)(delegate* unmanaged[Cdecl]<nint,void>)&AuditValue,
            (nint)(delegate* unmanaged[Cdecl]<nint,int,nint*,void>)&AuditInverse,0);
        if(code!=0){handle.Free();throw new InvalidOperationException("Native window registration failed: "+code);}
        return new AuditRegistration(this,handle);
    }
    private sealed class AuditRegistration(NativeDatabase database,GCHandle handle):IDisposable
    {
        private bool _disposed;
        public void Dispose()
        {
            if(_disposed)return;
            int code=Sqlite.sqlite3_create_function_v2(database._db,"m17_audit",1,1,0,0,0,0,0);
            if(code!=0)throw new InvalidOperationException("Native callback removal failed: "+code);
            _disposed=true;handle.Free();
        }
    }
    private static List<string> AuditEvents(nint context)=>(List<string>)GCHandle.FromIntPtr(Sqlite.sqlite3_user_data(context)).Target!;
    [UnmanagedCallersOnly(CallConvs=[typeof(CallConvCdecl)])]
    private static unsafe void AuditStep(nint context,int count,nint* arguments)
    {
        long value=Sqlite.sqlite3_value_int64(arguments[0]);AuditEvents(context).Add("S:"+value);
        var sum=(long*)Sqlite.sqlite3_aggregate_context(context,sizeof(long));
        if(sum!=null)*sum+=value;else Sqlite.sqlite3_result_error_nomem(context);
    }
    [UnmanagedCallersOnly(CallConvs=[typeof(CallConvCdecl)])]
    private static unsafe void AuditInverse(nint context,int count,nint* arguments)
    {
        long value=Sqlite.sqlite3_value_int64(arguments[0]);AuditEvents(context).Add("I:"+value);
        var sum=(long*)Sqlite.sqlite3_aggregate_context(context,sizeof(long));
        if(sum!=null)*sum-=value;else Sqlite.sqlite3_result_error_nomem(context);
    }
    private static unsafe void AuditResult(nint context,string operation)
    {
        AuditEvents(context).Add(operation);var sum=(long*)Sqlite.sqlite3_aggregate_context(context,0);
        Sqlite.sqlite3_result_int64(context,sum==null?0:*sum);
    }
    [UnmanagedCallersOnly(CallConvs=[typeof(CallConvCdecl)])]
    private static void AuditValue(nint context)=>AuditResult(context,"V");
    [UnmanagedCallersOnly(CallConvs=[typeof(CallConvCdecl)])]
    private static void AuditFinish(nint context)=>AuditResult(context,"F");
    private static partial class Sqlite
    {
        [LibraryImport(Library,StringMarshalling=StringMarshalling.Utf8)]
        internal static partial int sqlite3_create_window_function(nint db,string name,int arity,int encoding,nint user,nint step,nint finish,nint value,nint inverse,nint destroy);
        [LibraryImport(Library)] internal static partial nint sqlite3_user_data(nint context);
    }
}
