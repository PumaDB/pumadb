using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace PumaDB.Tests.Native;

public sealed partial class NativeDatabase
{
    // Oracle for a statement retained while a scalar becomes an aggregate and
    // then a scalar again. Native automatic reprepare must preserve its binding.
    public unsafe NativeValue[][][] QueryAcrossFunctionKinds(string sql)
    {
        nint statement=0;var results=new NativeValue[3][][];
        nint scalar=(nint)(delegate* unmanaged[Cdecl]<nint,int,nint*,void>)&RegistrationScalar;
        nint step=(nint)(delegate* unmanaged[Cdecl]<nint,int,nint*,void>)&RegistrationStep;
        nint finish=(nint)(delegate* unmanaged[Cdecl]<nint,void>)&RegistrationFinish;
        try
        {
            for(int pass=0;pass<results.Length;pass++)
            {
                int code=Sqlite.sqlite3_create_function_v2(_db,"m17_kind",1,1,0,
                    pass==1?0:scalar,pass==1?step:0,pass==1?finish:0,0);
                if(code!=0)throw new InvalidOperationException("Native registration failed: "+code);
                if(statement==0)
                {
                    code=Sqlite.sqlite3_prepare_v2(_db,sql,-1,out statement,0);
                    if(code!=0)throw new InvalidOperationException("Native prepare failed: "+code);
                    code=Sqlite.sqlite3_bind_int64(statement,1,7);
                    if(code!=0)throw new InvalidOperationException("Native bind failed: "+code);
                }
                List<NativeValue[]> rows=[];
                while((code=Sqlite.sqlite3_step(statement))==100)
                {
                    var row=new NativeValue[Sqlite.sqlite3_column_count(statement)];
                    for(int i=0;i<row.Length;i++)row[i]=Read(statement,i);
                    rows.Add(row);
                }
                if(code!=101)throw new InvalidOperationException("Native execution failed: "+code);
                results[pass]=rows.ToArray();
                code=Sqlite.sqlite3_reset(statement);
                if(code!=0)throw new InvalidOperationException("Native reset failed: "+code);
            }
            return results;
        }
        finally{Sqlite.sqlite3_finalize(statement);}
    }

    [UnmanagedCallersOnly(CallConvs=[typeof(CallConvCdecl)])]
    private static unsafe void RegistrationScalar(nint context,int count,nint* arguments)
        =>Sqlite.sqlite3_result_int64(context,Sqlite.sqlite3_value_int64(arguments[0])*2);

    [UnmanagedCallersOnly(CallConvs=[typeof(CallConvCdecl)])]
    private static unsafe void RegistrationStep(nint context,int count,nint* arguments)
    {
        var sum=(long*)Sqlite.sqlite3_aggregate_context(context,sizeof(long));
        if(sum!=null)*sum+=Sqlite.sqlite3_value_int64(arguments[0]);
        else Sqlite.sqlite3_result_error_nomem(context);
    }

    [UnmanagedCallersOnly(CallConvs=[typeof(CallConvCdecl)])]
    private static unsafe void RegistrationFinish(nint context)
    {
        var sum=(long*)Sqlite.sqlite3_aggregate_context(context,0);
        if(sum!=null)Sqlite.sqlite3_result_int64(context,*sum);
        else Sqlite.sqlite3_result_null(context);
    }

    private static partial class Sqlite
    {
        [LibraryImport(Library,StringMarshalling=StringMarshalling.Utf8)]
        internal static partial int sqlite3_create_function_v2(nint db,string name,int arity,int encoding,nint user,nint scalar,nint step,nint finish,nint destroy);
        [LibraryImport(Library)] internal static partial int sqlite3_reset(nint statement);
        [LibraryImport(Library)] internal static partial long sqlite3_value_int64(nint value);
        [LibraryImport(Library)] internal static partial void sqlite3_result_int64(nint context,long value);
        [LibraryImport(Library)] internal static partial void sqlite3_result_null(nint context);
        [LibraryImport(Library)] internal static partial void sqlite3_result_error_nomem(nint context);
        [LibraryImport(Library)] internal static partial nint sqlite3_aggregate_context(nint context,int bytes);
    }
}
