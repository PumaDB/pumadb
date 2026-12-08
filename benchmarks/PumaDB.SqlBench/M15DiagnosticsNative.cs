using System.Runtime.InteropServices;
using PumaDB.Platform;

internal static partial class M15Native
{
    private const string Library="pumadb_m15_diagnostics";
    [StructLayout(LayoutKind.Sequential)] internal struct QueryMetrics
    { public double First,Total;public long Rows;public ulong Hash;public long Peak,Steps; }
    [LibraryImport(Library,EntryPoint="pumadb_m15_open",StringMarshalling=StringMarshalling.Utf8)] internal static partial int Open(string path,out nint db);
    [LibraryImport(Library,EntryPoint="sqlite3_open_v2",StringMarshalling=StringMarshalling.Utf8)] private static partial int OpenPlainCore(string path,out nint db,int flags,nint vfs);
    internal static int OpenPlain(string path,out nint db)=>OpenPlainCore(path,out db,6,0);
    [LibraryImport(Library,EntryPoint="sqlite3_close")] internal static partial int Close(nint db);
    [LibraryImport(Library,EntryPoint="sqlite3_errmsg")] private static partial nint Error(nint db);
    [LibraryImport(Library,EntryPoint="sqlite3_exec",StringMarshalling=StringMarshalling.Utf8)] private static partial int ExecCore(nint db,string sql,nint callback,nint state,nint error);
    [LibraryImport(Library,EntryPoint="sqlite3_prepare_v2",StringMarshalling=StringMarshalling.Utf8)] private static partial int PrepareCore(nint db,string sql,int length,out nint statement,nint tail);
    [LibraryImport(Library,EntryPoint="sqlite3_step")] internal static partial int Step(nint statement);
    [LibraryImport(Library,EntryPoint="sqlite3_blob_open",StringMarshalling=StringMarshalling.Utf8)] internal static partial int BlobOpen(nint db,string schema,string table,string column,long rowid,int writable,out nint blob);
    [LibraryImport(Library,EntryPoint="sqlite3_blob_read")] internal static unsafe partial int BlobRead(nint blob,byte* bytes,int length,int offset);
    [LibraryImport(Library,EntryPoint="sqlite3_blob_write")] internal static unsafe partial int BlobWrite(nint blob,byte* bytes,int length,int offset);
    [LibraryImport(Library,EntryPoint="sqlite3_blob_close")] internal static partial int BlobClose(nint blob);
    [LibraryImport(Library,EntryPoint="sqlite3_finalize")] internal static partial int Finalize(nint statement);
    [LibraryImport(Library,EntryPoint="sqlite3_column_int64")] internal static partial long Int64(nint statement,int column);
    [LibraryImport(Library,EntryPoint="sqlite3_column_text")] private static partial nint Text(nint statement,int column);
    [LibraryImport(Library,EntryPoint="sqlite3_serialize",StringMarshalling=StringMarshalling.Utf8)] private static partial nint Serialize(nint db,string schema,out long length,uint flags);
    [LibraryImport(Library,EntryPoint="sqlite3_free")] private static partial void Free(nint pointer);
    [LibraryImport(Library,EntryPoint="sqlite3_backup_init",StringMarshalling=StringMarshalling.Utf8)] internal static partial nint Backup(nint destination,string destinationSchema,nint source,string sourceSchema);
    [LibraryImport(Library,EntryPoint="sqlite3_backup_step")] internal static partial int BackupStep(nint backup,int pages);
    [LibraryImport(Library,EntryPoint="sqlite3_backup_finish")] internal static partial int BackupFinish(nint backup);
    [LibraryImport(Library,EntryPoint="pumadb_m15_query")] internal static partial int Query(nint statement,out QueryMetrics metrics);
    [LibraryImport(Library,EntryPoint="pumadb_m15_metrics")] private static unsafe partial void ReadIo(long* counts,int reset);
    internal static unsafe long[] Io(bool reset=false){long[] values=new long[8];fixed(long* p=values)ReadIo(p,reset?1:0);return values;}
    internal static void Check(int code,nint db=0){if(code!=0)throw new InvalidOperationException($"SQLite {code}: {(db==0?"":Marshal.PtrToStringUTF8(Error(db)))}");}
    internal static void Exec(nint db,string sql)=>Check(ExecCore(db,sql,0,0,0),db);
    internal static byte[] Image(nint db){nint pointer=Serialize(db,"main",out long length,0);if(pointer==0)throw new InvalidOperationException("Native serialization failed");try{byte[] data=new byte[checked((int)length)];Marshal.Copy(pointer,data,0,data.Length);return data;}finally{Free(pointer);}}
    internal static nint Prepare(nint db,string sql){Check(PrepareCore(db,sql,-1,out var statement,0),db);return statement;}
    internal static long Scalar(nint db,string sql){var statement=Prepare(db,sql);try{if(Step(statement)!=100)throw new InvalidOperationException(sql);return Int64(statement,0);}finally{Check(Finalize(statement));}}
    internal static string ScalarText(nint db,string sql){var statement=Prepare(db,sql);try{if(Step(statement)!=100)throw new InvalidOperationException(sql);return Marshal.PtrToStringUTF8(Text(statement,0))??"";}finally{Check(Finalize(statement));}}
}

// Diagnostic counters retain the actual vector-write and database-lock calls.
// These are VFS bytes/calls, not claimed physical disk or kernel syscall counts.
internal sealed class M15CountingVfs(IVfs inner,bool timeIo=false):IVfs
{
    internal readonly long[] Counts=new long[8];internal long DirectorySyncs;
    internal long IoTicks;
    public VfsCapabilities Capabilities=>inner.Capabilities;
    public DateTimeOffset UtcNow=>inner.UtcNow;
    public IVfsFile Open(string path,bool readOnly=false,bool create=true)=>new File(this,inner.Open(path,readOnly,create));
    public bool Exists(string path)=>inner.Exists(path);
    public void Delete(string path)=>inner.Delete(path);
    public void SyncDirectory(string path){DirectorySyncs++;long start=Start();try{inner.SyncDirectory(path);}finally{End(start);}}
    public void FillRandom(Span<byte> bytes)=>inner.FillRandom(bytes);
    internal void Reset(){Array.Clear(Counts);DirectorySyncs=0;IoTicks=0;}
    private long Start()=>timeIo?System.Diagnostics.Stopwatch.GetTimestamp():0;
    private void End(long start){if(timeIo)IoTicks+=System.Diagnostics.Stopwatch.GetTimestamp()-start;}
    private sealed class File(M15CountingVfs owner,IVfsFile inner):IVfsFile
    {
        private readonly bool _wal=inner.Path.EndsWith("-wal",StringComparison.Ordinal);
        public string Path=>inner.Path;public bool HasMoved=>inner.HasMoved;public long Length=>inner.Length;
        public int SectorSize=>inner.SectorSize;
        public bool PowerSafeOverwrite=>inner.PowerSafeOverwrite;
        public int Read(long offset,Span<byte> data){owner.Counts[0]++;owner.Counts[1]+=data.Length;long start=owner.Start();try{return inner.Read(offset,data);}finally{owner.End(start);}}
        private void Written(int length){owner.Counts[2]++;owner.Counts[3]+=length;if(_wal)owner.Counts[6]+=length;}
        public void Write(long offset,ReadOnlySpan<byte> data){Written(data.Length);long start=owner.Start();try{inner.Write(offset,data);}finally{owner.End(start);}}
        public void WriteGathered(long offset,ReadOnlySpan<byte> first,ReadOnlySpan<byte> second){Written(first.Length+second.Length);long start=owner.Start();try{inner.WriteGathered(offset,first,second);}finally{owner.End(start);}}
        public void Truncate(long length){owner.Counts[7]++;long start=owner.Start();try{inner.Truncate(length);}finally{owner.End(start);}}
        public void Sync(bool fullSync=false){owner.Counts[4]++;if(fullSync)owner.Counts[5]++;long start=owner.Start();try{inner.Sync(fullSync);}finally{owner.End(start);}}
        public bool TryLock(long offset,long length,bool exclusive)=>inner.TryLock(offset,length,exclusive);
        public bool TryLockDatabaseShared()=>inner.TryLockDatabaseShared();
        public VfsLockKind QueryLock(long offset,long length)=>inner.QueryLock(offset,length);
        public void Unlock(long offset,long length)=>inner.Unlock(offset,length);
        public IVfsMapping Map(long offset,int length,bool writable)=>inner.Map(offset,length,writable);
        public void Dispose()=>inner.Dispose();
    }
}
