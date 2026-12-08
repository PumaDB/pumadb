extern alias Native;
using System.Data.Common;
using System.Text.Json;
using System.Runtime.InteropServices;
using PumaDB.Api;
using ReferenceConnection = Native::Microsoft.Data.Sqlite.SqliteConnection;
namespace PumaDB.SqliteParity;
public sealed record ActorRequest(string Sql, string? Cut = null, bool FlushCache = false);
public sealed record ActorReply(Cell[][] Rows, int ErrorCode = 0, string? Error = null);
public static class Actor
{
    public static void Run(string path,string engine,int? pageSize=null)
    {
        if (pageSize.HasValue && !PumaDB.Core.DatabaseConstants.IsPageSize(pageSize.Value))
            throw new ArgumentOutOfRangeException(nameof(pageSize));
        Oracle.Load();string? cut=null;
        using DbConnection connection=engine=="native"?new ReferenceConnection($"Data Source={path};Pooling=False;Default Timeout=0"):
            new ManagedConnection($"Data Source={path}") { Options=new() { Storage=new() { AutoCheckpointPages=0,
                // Native defers recovery until SQL has installed its timeout.
                // Puma's eager Open needs the same bounded startup allowance;
                // the zero-timeout command below restores the actor contract.
                BusyHandler=attempt=>{if(attempt>=1000)return false;Thread.Sleep(10);return true;},
                PageSize=pageSize ?? PumaDB.Core.DatabaseConstants.DefaultPageSize,
                Observer=stage=>{if(cut==stage){Console.WriteLine("paused");Console.Out.Flush();Thread.Sleep(Timeout.Infinite);}} } } };
        connection.Open();
        if (pageSize.HasValue)
        {
            var geometry = Execute(connection, $"PRAGMA page_size={pageSize.Value}");
            if (geometry.ErrorCode != 0) throw new IOException(geometry.Error);
        }
        Execute(connection,"PRAGMA journal_mode=WAL;PRAGMA synchronous=FULL;PRAGMA busy_timeout=0");
        Console.WriteLine("ready");
        while(Console.ReadLine() is {} line)
        {
            var request=JsonSerializer.Deserialize<ActorRequest>(line)!;cut=request.Cut;
            var reply=Execute(connection,request.Sql);
            if(request.FlushCache && reply.ErrorCode==0)
            {
                int code=Flush(connection);
                if(code!=0)reply=reply with {ErrorCode=code,Error="Cache flush failed"};
            }
            Console.WriteLine(JsonSerializer.Serialize(reply));cut=null;
        }
    }
    private static unsafe int Flush(DbConnection connection)
    {
        if(connection is ManagedConnection managed)return (int)managed.Session.FlushCache();
        nint library=NativeLibrary.Load(Path.Combine(Oracle.Root,"artifacts/native/enabled",
            OperatingSystem.IsWindows()?"sqlite3.dll":OperatingSystem.IsMacOS()?"libsqlite3.dylib":"libsqlite3.so"));
        try
        {
            var flush=(delegate* unmanaged[Cdecl]<nint,int>)NativeLibrary.GetExport(library,"sqlite3_db_cacheflush");
            return flush(((ReferenceConnection)connection).Handle!.DangerousGetHandle());
        }
        finally {NativeLibrary.Free(library);}
    }
    public static ActorReply Execute(DbConnection connection,string sql)
    {
        var rows=new List<Cell[]>();
        try
        {
            using var command=connection.CreateCommand();command.CommandText=sql;command.CommandTimeout=1;
            using var reader=command.ExecuteReader();
            do {while(reader.Read()){if(rows.Count>=10000)throw new InvalidDataException("Actor row budget");rows.Add(Enumerable.Range(0,reader.FieldCount).Select(i=>Cell.From(reader.GetValue(i))).ToArray());}}while(reader.NextResult());
            return new(rows.ToArray());
        }
        catch(DbException e){var error=Executor.Error(e,"execute");return new(rows.ToArray(),error.Extended,error.Message);}
    }
}
