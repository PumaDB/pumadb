extern alias Native;

using System.Data.Common;
using System.Diagnostics;
using System.IO.Compression;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using PumaDB.Api;
using PumaDB.Values;
using PumaDB.Sql;
using SQLitePCL;
using NativeConnection = Native::Microsoft.Data.Sqlite.SqliteConnection;

namespace PumaDB.SqliteParity;

// Correctness replay of every expanded public speedtest1 SQL call. Original C
// timings and verification stay separate from this deliberately instrumented run.
public static class SpeedCorpus
{
    public static void Run(string script, string mode, string output)
    {
        Oracle.Load(); Directory.CreateDirectory(output);
        using var capture = JsonDocument.Parse(File.ReadAllText(Path.Combine(Path.GetDirectoryName(script)!,"capture.json")));
        int expectedOpens = capture.RootElement.GetProperty("coldOpens").GetInt32();
        string work = Path.Combine(output,"databases"); Directory.CreateDirectory(work);
        long start = Stopwatch.GetTimestamp();
        int statements = 0, stages = 0, opens = 0, lineNumber = 0;
        long rows = 0; double nativeMs = 0, managedMs = 0;
        string stage = "initialization", lastSql = "";
        string? fatal = null;
        using var file = File.Create(Path.Combine(output,"records.jsonl.gz"));
        using var zip = new GZipStream(file,CompressionLevel.Fastest);
        using var records = new StreamWriter(zip);
        using var coverage = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        try
        {
            using var pair = new Pair(work, mode);
            var sql = new StringBuilder();
            foreach (string line in File.ReadLines(script))
            {
                lineNumber++;
                if (line.StartsWith("-- begin test ", StringComparison.Ordinal))
                {
                    if (sql.ToString().Trim(';',' ','\r','\n').Length != 0) throw new InvalidDataException("Unconsumed SQL before stage");
                    sql.Clear(); stage = line; stages++; pair.ResetRandom();
                    records.WriteLine(JsonSerializer.Serialize(new {kind="stage",ordinal=stages,name=stage}));
                    continue;
                }
                if (line.StartsWith("-- end test ", StringComparison.Ordinal))
                {
                    Check(pair,"PRAGMA integrity_check", false);
                    records.Flush();
                    File.WriteAllText(Path.Combine(output,"progress.json"),JsonSerializer.Serialize(new {stages,stage,statements,rows,lineNumber,nativeMs,managedMs}));
                    continue;
                }
                if (line == "-- m19-open-app") { pair.OpenAuxiliary(); opens++; continue; }
                if (line == "-- m19-close-app") { pair.CloseAuxiliary(); continue; }
                if (line.Trim() == ";" && sql.Length == 0) continue;
                sql.AppendLine(line);
                if (raw.sqlite3_complete(sql.ToString()) == 0) continue;
                lastSql = sql.ToString(); sql.Clear();
                string hash = FuzzCorpus.Hash(Encoding.UTF8.GetBytes(lastSql));
                coverage.AppendData(Encoding.UTF8.GetBytes(hash+"\n"));
                var result = Check(pair,lastSql,true);
                statements++; rows += result.Rows;
                nativeMs += result.NativeMs; managedMs += result.ManagedMs;
                records.WriteLine(JsonSerializer.Serialize(new {kind="sql",ordinal=statements,line=lineNumber,sqlSha256=hash,rows=result.Rows,resultSha256=result.Hash}));
            }
            if (sql.ToString().Trim(';',' ','\r','\n').Length != 0) throw new InvalidDataException("Incomplete final SQL");
            Check(pair,"PRAGMA integrity_check",false);
            if (opens != expectedOpens) throw new InvalidDataException("Missing original cold-open population");
        }
        catch (Exception error) { fatal = error+"\nStage: "+stage+"\nSQL: "+lastSql; }
        finally { Directory.Delete(work,true); }
        records.Dispose();
        var resultReport = new { complete=fatal is null,script,sourceSha256=SampleCorpus.HashFile(script),mode,
            engineSha256=SampleCorpus.HashFile(typeof(Database).Assembly.Location),workerSha256=SampleCorpus.HashFile(typeof(SpeedCorpus).Assembly.Location),
            nativeSha256=Oracle.BinarySha256,processed=stages,statements,stages,opens,rows,lineNumber,nativeMs,managedMs,
            diagnosticSlowdown=managedMs/nativeMs,wallSeconds=Stopwatch.GetElapsedTime(start).TotalSeconds,
            coverageSha256=Convert.ToHexStringLower(coverage.GetHashAndReset()),
            recordsSha256=SampleCorpus.HashFile(Path.Combine(output,"records.jsonl.gz")),clean=true,fatal };
        File.WriteAllText(Path.Combine(output,"summary.json"),JsonSerializer.Serialize(resultReport,new JsonSerializerOptions{WriteIndented=true}));
        Console.WriteLine(JsonSerializer.Serialize(resultReport));
        if (fatal is not null) Environment.ExitCode = 1;
    }

    private static (int Rows, string Hash, double NativeMs, double ManagedMs) Check(Pair pair,string sql,bool measured)
    {
        long before = Stopwatch.GetTimestamp();
        var expected = Read(pair.Native,sql); double native = Stopwatch.GetElapsedTime(before).TotalMilliseconds;
        before = Stopwatch.GetTimestamp();
        var actual = Read(pair.Managed,sql); double managed = Stopwatch.GetElapsedTime(before).TotalMilliseconds;
        CompareResults(sql,expected,actual);
        if(sql=="PRAGMA integrity_check" && (expected.Length!=1 || expected[0].Length!=1 || expected[0][0]!=Cell.From("ok")))
            throw new InvalidDataException("Speed workload integrity check failed");
        return (expected.Length,FuzzCorpus.Hash(JsonSerializer.SerializeToUtf8Bytes(expected)),measured?native:0,measured?managed:0);
    }

    public static void CompareResults(string sql, Cell[][] expected, Cell[][] actual)
    {
        bool ordered=false;
        // Nested/window ordering and quoted text do not impose final result
        // order. Full public companions retain outer ORDER BY observations.
        if(sql.Contains("order",StringComparison.OrdinalIgnoreCase))
        {
            int depth=0;
            var tokens=SqlTokenizer.Tokenize(sql);
            for(int i=0;i<tokens.Count;i++)
            {
                if(tokens[i].Kind==SqlTokenKind.LP)depth++;
                else if(tokens[i].Kind==SqlTokenKind.RP)depth--;
                else if(depth==0 && tokens[i].Kind==SqlTokenKind.ORDER && i+1<tokens.Count && tokens[i+1].Kind==SqlTokenKind.BY)
                    ordered=true;
            }
        }
        Compare.Rows(expected,actual,ordered?"ordered":"multiset",sql);
    }

    private static Cell[][] Read(DbConnection db,string sql)
    {
        using var command = db.CreateCommand(); command.CommandText=sql; command.CommandTimeout=0;
        // speedtest1's sqlite3_exec leaves these Fossil-query parameters
        // unbound (SQL NULL). ADO.NET requires explicit parameter entries.
        if (sql.Contains('$')) foreach (string name in new[]{"$object","$date","$pid"})
            if (sql.Contains(name,StringComparison.Ordinal))
            { var parameter=command.CreateParameter();parameter.ParameterName=name;parameter.Value=DBNull.Value;command.Parameters.Add(parameter); }
        using var reader = command.ExecuteReader();
        var rows = new List<Cell[]>();
        do
        {
            while(reader.Read())
            {
                var row = new Cell[reader.FieldCount];
                for(int i=0;i<row.Length;i++) row[i]=Cell.From(reader.GetValue(i));
                rows.Add(row);
            }
        } while(reader.NextResult());
        return rows.ToArray();
    }

    private sealed class Generator
    {
        private uint x,y;
        internal void Reset() { x=0xad131d0b; y=0x44f9eac8; }
        internal long Next() { unchecked { x=(x>>1)^((1+~(x&1))&0xd0000001); y=y*1103515245+12345; return x^y; } }
        internal byte[] Blob(long count)
        { var bytes=new byte[(int)Math.Max(1,count)]; for(int i=0;i<bytes.Length;i++) bytes[i]=(byte)Next(); return bytes; }
    }

    private sealed class Pair : IDisposable
    {
        private readonly string root,mode;
        private readonly NativeConnection mainNative;
        private readonly ManagedConnection mainManaged;
        private readonly Generator n=new(),p=new();
        private NativeConnection? auxiliaryNative;
        private ManagedConnection? auxiliaryManaged;
        internal NativeConnection Native => auxiliaryNative??mainNative;
        internal ManagedConnection Managed => auxiliaryManaged??mainManaged;
        internal Pair(string root,string mode)
        {
            this.root=root;this.mode=mode;
            mainNative=new("Data Source="+Path.Combine(root,"native.db")+";Pooling=False"); mainNative.Open();
            mainManaged=new("Data Source="+Path.Combine(root,"puma.db")+";Pooling=False"); mainManaged.Open();
            Read(mainNative,"PRAGMA journal_mode=WAL;PRAGMA synchronous="+mode);
            Read(mainManaged,"PRAGMA synchronous="+mode);
            mainNative.CreateFunction("random",()=>n.Next());
            mainNative.CreateFunction<long,byte[]>("randomblob",count=>n.Blob(count));
            mainManaged.Session.RegisterScalar("random",0,(context,args)=>context.SetResult(p.Next()));
            mainManaged.Session.RegisterScalar("randomblob",1,(context,args)=>context.SetBlob(p.Blob(args[0].ToInteger())));
            mainManaged.Session.RegisterRtreeGeometry("xslice",(context,coordinates)=>
                coordinates[3]>=context.Parameters[0].ToReal() && coordinates[2]<=context.Parameters[1].ToReal());
            RegisterGeometry(mainNative); ResetRandom();
        }
        internal void ResetRandom() { n.Reset();p.Reset(); }
        internal void OpenAuxiliary()
        {
            if(auxiliaryNative is not null)throw new InvalidDataException("Nested cold open");
            auxiliaryNative=new("Data Source="+Path.Combine(root,"native.db")+";Pooling=False"); auxiliaryNative.Open();
            auxiliaryManaged=new("Data Source="+Path.Combine(root,"puma.db")+";Pooling=False"); auxiliaryManaged.Open();
            Read(auxiliaryNative,"PRAGMA synchronous="+mode);Read(auxiliaryManaged,"PRAGMA synchronous="+mode);
        }
        internal void CloseAuxiliary()
        {
            if(auxiliaryNative is null)throw new InvalidDataException("Unmatched cold close");
            auxiliaryManaged!.Dispose();auxiliaryNative.Dispose();auxiliaryManaged=null;auxiliaryNative=null;
        }
        public void Dispose() { auxiliaryManaged?.Dispose();auxiliaryNative?.Dispose();mainManaged.Dispose();mainNative.Dispose(); }
    }

    [StructLayout(LayoutKind.Sequential)]
    private unsafe struct Geometry { public nint Context; public int Count; public double* Parameters; public nint User,Destroy; }
    [UnmanagedCallersOnly(CallConvs=[typeof(CallConvCdecl)])]
    private static unsafe int Slice(Geometry* geometry,int count,double* coordinates,int* result)
    { *result=coordinates[3]>=geometry->Parameters[0] && coordinates[2]<=geometry->Parameters[1]?1:0;return 0; }
    private static unsafe void RegisterGeometry(NativeConnection connection)
    {
        string name=OperatingSystem.IsWindows()?"sqlite3.dll":OperatingSystem.IsLinux()?"libsqlite3.so":"libsqlite3.dylib";
        nint library=NativeLibrary.Load(Path.Combine(Oracle.Root,"artifacts/native/enabled",name));
        var register=(delegate* unmanaged[Cdecl]<nint,byte*,delegate* unmanaged[Cdecl]<Geometry*,int,double*,int*,int>,nint,int>)NativeLibrary.GetExport(library,"sqlite3_rtree_geometry_callback");
        fixed(byte* text="xslice\0"u8) if(register(connection.Handle!.DangerousGetHandle(),text,&Slice,0)!=0)throw new InvalidDataException("Geometry registration");
    }
}
