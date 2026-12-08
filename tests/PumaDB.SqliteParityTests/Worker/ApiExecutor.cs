extern alias Native;
using System.Data.Common;
using System.Text.RegularExpressions;
using SqliteConnection = PumaDB.SqliteParity.ManagedConnection;
using SqliteException = PumaDB.SqliteParity.ManagedException;
using SqliteBlob = PumaDB.SqliteParity.ManagedBlob;
using ReferenceConnection = Native::Microsoft.Data.Sqlite.SqliteConnection;
namespace PumaDB.SqliteParity;
public static partial class Executor
{
    private static void DisposeOwned(IEnumerable<IDisposable> resources)
    {
        Exception? failure=null;
        foreach(var resource in resources) try { resource.Dispose(); } catch(Exception e) { failure ??= e; }
        if(failure is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
    }
    private static bool Identifier(string value) => Regex.IsMatch(value, @"\A[a-zA-Z][a-zA-Z0-9_-]{0,39}\z");
    private static string OwnedFile(string name,string folder)
    {
        if (name is ":memory:" or "") return name;
        if (!Regex.IsMatch(name,@"\A[a-zA-Z][a-zA-Z0-9_-]{0,39}\.db\z")) throw new InvalidDataException("Invalid owned file name");
        return Path.Combine(folder,name);
    }
    private static string OwnedSql(string sql,string folder) => Regex.Replace(sql,@"\{\{file:([^}]+)\}\}",m=>OwnedFile(m.Groups[1].Value,folder).Replace("'","''",StringComparison.Ordinal));
    private static void ValidateApi(Step step)
    {
        if (!Identifier(step.Connection)) throw new InvalidDataException("Invalid connection identifier");
        // Validate substitutions before opening any connection or executing SQL.
        _ = OwnedSql(step.Sql,"owned");
        if (step.Kind != "api") { if (step.Api is not null) throw new InvalidDataException("API payload on SQL step"); return; }
        var a=step.Api ?? throw new InvalidDataException("Missing API payload");
        if (step.Sql.Length != 0 || step.Parameters is not null || step.ProbeTransaction || !Identifier(a.Handle) || !Identifier(a.Destination) || a.Count is < 0 or > 1024*1024 || a.Data.Length > 2*1024*1024 || a.Origin is not ("Begin" or "Current" or "End") ||
            a.Operation is not ("open" or "close" or "backup" or "file-read" or "blob-open" or "blob-close" or "blob-read" or "blob-write" or "blob-seek" or "blob-length" or "blob-reopen")) throw new InvalidDataException("Invalid bounded API operation");
        _ = OwnedFile(a.FileName,"owned");
        if(a.Operation=="file-read" && (a.FileName is "" or ":memory:" || a.Offset is <0 or >64*1024*1024)) throw new InvalidDataException("Invalid owned-file read");
        if (a.Operation == "blob-write") _ = Convert.FromHexString(a.Data);
    }
    private static void CheckFiles(string folder,Scenario scenario)
    {
        if (Directory.EnumerateFiles(folder,"*",SearchOption.AllDirectories).Sum(f=>new FileInfo(f).Length)>scenario.MaxFileBytes) throw new InvalidDataException("Owned file budget exceeded");
    }
    private static void CloseBlobs(string owner,Dictionary<string,(string Owner,Stream Stream)> blobs)
    {
        foreach (var key in blobs.Where(b=>b.Value.Owner==owner).Select(b=>b.Key).ToArray()) { blobs[key].Stream.Dispose(); blobs.Remove(key); }
    }
    private static Observation ExecuteApi(Step step,Dictionary<string,DbConnection> connections,Dictionary<string,(string Owner,Stream Stream)> blobs,string folder,Func<string,bool,DbConnection> open)
    {
        var a=step.Api!; var results=new List<RowSet>(); SqlError? error=null; string? apiError=null;
        void Value(object value)=>results.Add(new(["value"],[[Cell.From(value)]]));
        try
        {
            if (a.Operation=="open")
            {
                if (connections.ContainsKey(step.Connection) || connections.Count>=16) throw new InvalidDataException("Duplicate/excess connection");
                connections.Add(step.Connection,open(OwnedFile(a.FileName,folder),a.ReadOnly));
                using var config=connections[step.Connection].CreateCommand();config.CommandText="PRAGMA foreign_keys=OFF;PRAGMA recursive_triggers=OFF";config.ExecuteNonQuery();
            }
            else
            {
                var connection=connections[step.Connection];
                Stream Blob()
                {
                    var item=blobs[a.Handle];
                    if(item.Owner!=step.Connection) throw new InvalidDataException("BLOB belongs to another connection");
                    return item.Stream;
                }
                switch(a.Operation)
                {
                    case "close": CloseBlobs(step.Connection,blobs);connection.Dispose();break;
                    case "file-read":
                        using(var file=new FileStream(OwnedFile(a.FileName,folder),FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete))
                        { file.Position=a.Offset;byte[] data=new byte[a.Count];file.ReadExactly(data);Value(data); }
                        break;
                    case "backup":
                        var destination=connections[a.Destination];
                        if (connection is SqliteConnection p) p.BackupDatabase((SqliteConnection)destination,a.DestinationSchema,a.Schema);
                        else ((ReferenceConnection)connection).BackupDatabase((ReferenceConnection)destination,a.DestinationSchema,a.Schema);
                        break;
                    case "blob-open":
                        if (blobs.Count>=128 || blobs.ContainsKey(a.Handle)) throw new InvalidDataException("Duplicate/excess BLOB handle");
                        Stream stream=connection is SqliteConnection pc ? new SqliteBlob(pc,a.Schema,a.Table,a.Column,a.RowId,a.ReadOnly,a.ReopenOracle) : a.ReopenOracle ? new ReopenOracleBlob((ReferenceConnection)connection,a) : new Native::Microsoft.Data.Sqlite.SqliteBlob((ReferenceConnection)connection,a.Schema,a.Table,a.Column,a.RowId,a.ReadOnly);
                        blobs.Add(a.Handle,(step.Connection,stream));break;
                    case "blob-reopen":
                        if (Blob() is SqliteBlob pb) pb.Reopen(a.RowId);
                        else if(Blob() is ReopenOracleBlob nb) nb.Reopen(a.RowId);
                        else throw new InvalidDataException("Reopen requires the explicit native API oracle");
                        break;
                    case "blob-close": Blob().Dispose();blobs.Remove(a.Handle);break;
                    case "blob-read":
                        byte[] buffer=new byte[a.Count];int count=Blob().Read(buffer,0,buffer.Length);Value(buffer[..count]);break;
                    case "blob-write": Blob().Write(Convert.FromHexString(a.Data));break;
                    case "blob-seek": Value(Blob().Seek(a.Offset,Enum.Parse<SeekOrigin>(a.Origin)));break;
                    case "blob-length": Value(Blob().Length);break;
                    default: throw new InvalidDataException("Unknown API operation");
                }
            }
        }
        catch(DbException e) { error=Error(e,"execute"); }
        catch(Exception e) when (e is ArgumentException or NotSupportedException or IOException or InvalidOperationException && e is not InvalidDataException)
        { apiError=e.GetType().Name; }
        var current=connections.GetValueOrDefault(step.Connection);
        return new(results.ToArray(),0,error,current?.State==System.Data.ConnectionState.Open ? Counters(current) : [],null,current?.State.ToString() ?? "Closed",apiError);
    }
}
