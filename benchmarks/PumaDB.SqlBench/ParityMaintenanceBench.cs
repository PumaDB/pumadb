using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Storage;

internal static partial class ParityMaintenanceBench
{
    private sealed record Case(string Name,string Kind,int SourceSize,int DestinationSize,int Rows,int BlobSize=512,bool Indexed=true,int ExistingRows=0);
    private static readonly Case[] Cases=
    [
        new("backup_same_4096","backup",4096,4096,2000),
        new("backup_1024_to_4096","backup",1024,4096,2000),
        new("backup_4096_to_512","backup",4096,512,2000),
        new("vacuum_into_4096","vacuum",4096,4096,2000),
        new("vacuum_into_1024","vacuum",4096,1024,2000),
        new("generated_stored_transfer","transfer",4096,4096,10000),
        new("generated_transfer_resident","transfer",4096,4096,1000),
        new("generated_transfer_narrow","transfer",4096,4096,10000,16),
        new("generated_transfer_no_index","transfer",4096,4096,10000,512,false),
        new("generated_transfer_overflow","transfer",4096,4096,1000,8192),
        new("generated_transfer_nonempty","transfer",4096,4096,5000,512,true,1000),
        new("generated_transfer_small_pages","transfer",512,512,10000,128)
    ];
    internal static void Run(string root,string output)
    {
        string directory=Path.Combine(Path.GetTempPath(),"pumadb-parity-maintenance-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(directory);
        var measurements=new List<object>();
        try
        {
            string? only=Environment.GetEnvironmentVariable("PUMADB_PARITY_MAINTENANCE_ONLY");
            foreach(var test in Cases.Where(test=>only is null || only.Split(',').Contains(test.Name)))
            {
                string seed=Path.Combine(directory,"seed.db");nint db=Open(seed);
                try
                {
                    Exec(db,$"PRAGMA page_size={test.SourceSize};PRAGMA journal_mode=WAL;PRAGMA synchronous=NORMAL;"+
                        "CREATE TABLE t(id INTEGER PRIMARY KEY,v BLOB,g AS(length(v)) STORED);"+(test.Indexed?"CREATE INDEX ix ON t(g);":"")+
                        $"WITH RECURSIVE c(i) AS(VALUES(1) UNION ALL SELECT i+1 FROM c WHERE i<{test.Rows}) INSERT INTO t(id,v) SELECT i,zeroblob({test.BlobSize}+i%64) FROM c;"+
                        "CREATE TABLE target(k INTEGER PRIMARY KEY,w BLOB,h AS(length(w)) STORED);"+(test.Indexed?"CREATE INDEX tx ON target(h);":"")+
                        (test.ExistingRows>0?$"WITH RECURSIVE c(i) AS(VALUES(1) UNION ALL SELECT i+1 FROM c WHERE i<{test.ExistingRows}) INSERT INTO target(k,w) SELECT -i,zeroblob({test.BlobSize}+i%64) FROM c;":"")+
                        "PRAGMA wal_checkpoint(TRUNCATE)");
                }
                finally{Check(Close(db));}
                var native=new double[7];var managed=new double[7];var allocation=new long[7];
                var collections=new int[7][];var pauses=new double[7];
                for(int repeat=-3;repeat<7;repeat++)
                {
                    if((repeat&1)==0){NativeRun(repeat);ManagedRun(repeat);}else{ManagedRun(repeat);NativeRun(repeat);}
                }
                double n=Median(native),m=Median(managed);
                measurements.Add(new{workload=test.Name,rows=test.Rows,sourcePageSize=test.SourceSize,destinationPageSize=test.DestinationSize,
                    blobBytes=test.BlobSize,indexed=test.Indexed,existingRows=test.ExistingRows,
                    contract=test.Kind=="backup" && test.SourceSize!=test.DestinationSize?"Equal logical contents. SQLite uses a DELETE-mode destination and adopts source page size; PumaDB retains destination page size and commits through WAL.":"Equal logical contents. Source and same-size backup use WAL/NORMAL; VACUUM outputs use each engine's native file format policy.",
                    timedOperation=test.Kind=="backup"?"BeginBackup/Step/Dispose or sqlite3_backup_init/step/finish":test.Kind=="vacuum"?"PRAGMA page_size and VACUUM INTO":"INSERT INTO target SELECT * FROM t inside explicit transaction",
                    native=new{elapsedMs=n,samplesMs=native},managed=new{elapsedMs=m,samplesMs=managed,allocatedBytesPerRepeat=allocation,gcCollectionsPerRepeat=collections,gcPauseMsPerRepeat=pauses},slowdown=m/n});
                Console.WriteLine($"{test.Name}: native {n:F3} ms; managed {m:F3} ms; {m/n:F3}x");
                File.Delete(seed);

                void NativeRun(int repeat)
                {
                    string path=Path.Combine(directory,$"n-{test.Name}-{repeat}.db"),dest=path+".out";File.Copy(seed,path);
                    nint source=Open(path),destination=0;
                    try
                    {
                        Exec(source,"PRAGMA synchronous=NORMAL;PRAGMA wal_autocheckpoint=0");
                        if(test.Kind=="backup")
                        {
                            destination=Open(dest);Exec(destination,$"PRAGMA page_size={test.DestinationSize};"+(test.SourceSize==test.DestinationSize?"PRAGMA journal_mode=WAL;":"")+"PRAGMA synchronous=NORMAL;CREATE TABLE old(x);INSERT INTO old VALUES(99)");
                        }
                        else if(test.Kind=="transfer")Exec(source,"BEGIN");
                        long start=Stopwatch.GetTimestamp();
                        if(test.Kind=="backup")
                        {
                            nint backup=BackupInit(destination,"main",source,"main");if(backup==0)throw new InvalidOperationException("Native backup init failed");
                            try{Check(BackupStep(backup,-1),101);}finally{Check(BackupFinish(backup));}
                        }
                        else if(test.Kind=="vacuum")Exec(source,$"PRAGMA page_size={test.DestinationSize};VACUUM INTO '{dest}'");
                        else Exec(source,"INSERT INTO target SELECT * FROM t");
                        double ms=Stopwatch.GetElapsedTime(start).TotalMilliseconds;
                        if(repeat>=0)native[repeat]=ms;
                        nint verified=test.Kind=="backup"?destination:test.Kind=="vacuum"?destination=Open(dest):source;
                        VerifyNative(verified,test);
                    }
                    finally{if(destination!=0)Check(Close(destination));Check(Close(source));}
                }
                void ManagedRun(int repeat)
                {
                    string path=Path.Combine(directory,$"m-{test.Name}-{repeat}.db"),dest=path+".out";File.Copy(seed,path);
                    var options=new DatabaseOptions{Storage=new(){PageSize=test.DestinationSize,Durability=Durability.Normal,AutoCheckpointPages=0,CheckpointOnClose=false}};
                    using var source=Database.Open(path,options);Database? destination=null;
                    try
                    {
                        if(test.Kind=="backup"){destination=Database.Open(dest,options);destination.Execute("CREATE TABLE old(x);INSERT INTO old VALUES(99)");}
                        else if(test.Kind=="transfer")source.Execute("BEGIN");
                        int gc0=GC.CollectionCount(0),gc1=GC.CollectionCount(1),gc2=GC.CollectionCount(2);
                        TimeSpan pause=GC.GetTotalPauseDuration();
                        long bytes=GC.GetAllocatedBytesForCurrentThread(),start=Stopwatch.GetTimestamp();
                        if(test.Kind=="backup")source.BackupTo(destination!);
                        else if(test.Kind=="vacuum")source.Execute($"PRAGMA page_size={test.DestinationSize};VACUUM INTO '{dest}'");
                        else source.Execute("INSERT INTO target SELECT * FROM t");
                        double ms=Stopwatch.GetElapsedTime(start).TotalMilliseconds;bytes=GC.GetAllocatedBytesForCurrentThread()-bytes;
                        if(repeat>=0)
                        {
                            managed[repeat]=ms;allocation[repeat]=bytes;
                            collections[repeat]=[GC.CollectionCount(0)-gc0,GC.CollectionCount(1)-gc1,GC.CollectionCount(2)-gc2];
                            pauses[repeat]=(GC.GetTotalPauseDuration()-pause).TotalMilliseconds;
                        }
                        var verified=test.Kind=="backup"?destination!:test.Kind=="vacuum"?destination=Database.Open(dest,options):source;
                        string table=test.Kind=="transfer"?"target":"t",column=test.Kind=="transfer"?"h":"g";
                        var result=verified.Query($"SELECT count(*),sum({column}) FROM {table}")[0];
                        if(result[0].Integer!=test.Rows+test.ExistingRows || result[1].Integer!=ExpectedSum(test.Rows,test.BlobSize)+ExpectedSum(test.ExistingRows,test.BlobSize) || verified.Query("PRAGMA integrity_check")[0][0].GetText()!="ok")throw new InvalidOperationException("Managed final-state mismatch");
                    }
                    finally{destination?.Dispose();}
                }
            }
            File.WriteAllText(output,JsonSerializer.Serialize(new{schemaVersion=1,kind="parity-maintenance",sqliteSourceId=EngineInfo.SqliteSourceId,
                platform=RuntimeInformation.OSDescription,architecture=RuntimeInformation.ProcessArchitecture.ToString(),
                managedAssemblySha256=Hash(typeof(Database).Assembly.Location),harnessSha256=Hash(typeof(ParityMaintenanceBench).Assembly.Location),
                nativeHelperSha256=Hash(Path.Combine(root,(OperatingSystem.IsWindows() ? "artifacts/native/enabled/sqlite3.dll" : OperatingSystem.IsLinux() ? "artifacts/native/enabled/libsqlite3.so" : "artifacts/native/enabled/libsqlite3.dylib"))),warmups=3,repeats=7,measurements},new JsonSerializerOptions{WriteIndented=true})+"\n");
        }
        finally{Directory.Delete(directory,true);}
    }
    private static long ExpectedSum(int count,int blobSize)=>Enumerable.Range(1,count).Sum(i=>(long)blobSize+i%64);
    private static void VerifyNative(nint db,Case test)
    {
        string table=test.Kind=="transfer"?"target":"t",column=test.Kind=="transfer"?"h":"g";
        Check(Prepare(db,$"SELECT count(*),sum({column}) FROM {table}",-1,out nint statement,0));
        try{Check(Step(statement),100);if(ColumnInt64(statement,0)!=test.Rows+test.ExistingRows || ColumnInt64(statement,1)!=ExpectedSum(test.Rows,test.BlobSize)+ExpectedSum(test.ExistingRows,test.BlobSize))throw new InvalidOperationException("Native final-state mismatch");}
        finally{Check(FinalizeStatement(statement));}
        Check(Prepare(db,"PRAGMA integrity_check",-1,out statement,0));
        try{Check(Step(statement),100);if(Marshal.PtrToStringUTF8(ColumnText(statement,0))!="ok")throw new InvalidOperationException("Native integrity check failed");}
        finally{Check(FinalizeStatement(statement));}
    }
    private static double Median(double[] values)=>values.Order().ElementAt(values.Length/2);
    private static string Hash(string path)=>Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(path)));
    private static void Check(int code,int expected=0){if(code!=expected)throw new InvalidOperationException($"Native SQLite result {code}, expected {expected}");}
    private static nint Open(string path){Check(OpenV2(path,out nint db,6,0));return db;}
    private static void Exec(nint db,string sql)
    {int code=Execute(db,sql,0,0,0);if(code!=0)throw new InvalidOperationException($"SQLite {code}: {Marshal.PtrToStringUTF8(Error(db))}");}
    private const string Library="pumadb_parity_native";
    [LibraryImport(Library,EntryPoint="sqlite3_open_v2",StringMarshalling=StringMarshalling.Utf8)] private static partial int OpenV2(string path,out nint db,int flags,nint vfs);
    [LibraryImport(Library,EntryPoint="sqlite3_close")] private static partial int Close(nint db);
    [LibraryImport(Library,EntryPoint="sqlite3_exec",StringMarshalling=StringMarshalling.Utf8)] private static partial int Execute(nint db,string sql,nint callback,nint context,nint error);
    [LibraryImport(Library,EntryPoint="sqlite3_errmsg")] private static partial nint Error(nint db);
    [LibraryImport(Library,EntryPoint="sqlite3_backup_init",StringMarshalling=StringMarshalling.Utf8)] private static partial nint BackupInit(nint dest,string destSchema,nint source,string sourceSchema);
    [LibraryImport(Library,EntryPoint="sqlite3_backup_step")] private static partial int BackupStep(nint backup,int pages);
    [LibraryImport(Library,EntryPoint="sqlite3_backup_finish")] private static partial int BackupFinish(nint backup);
    [LibraryImport(Library,EntryPoint="sqlite3_prepare_v2",StringMarshalling=StringMarshalling.Utf8)] private static partial int Prepare(nint db,string sql,int bytes,out nint statement,nint tail);
    [LibraryImport(Library,EntryPoint="sqlite3_step")] private static partial int Step(nint statement);
    [LibraryImport(Library,EntryPoint="sqlite3_finalize")] private static partial int FinalizeStatement(nint statement);
    [LibraryImport(Library,EntryPoint="sqlite3_column_int64")] private static partial long ColumnInt64(nint statement,int column);
    [LibraryImport(Library,EntryPoint="sqlite3_column_text")] private static partial nint ColumnText(nint statement,int column);
}
