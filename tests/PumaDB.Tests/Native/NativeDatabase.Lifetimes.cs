using System.Runtime.InteropServices;

namespace PumaDB.Tests.Native;

public sealed partial class NativeDatabase
{
    public void Interrupt() => Sqlite.sqlite3_interrupt(_db);
    public NativeResult QueryWithProgress(string sql, int interval, Func<int> progress, bool disableBeforeCallback = false)
    {
        Sqlite.Progress callback = _ =>
        {
            if (disableBeforeCallback) Sqlite.sqlite3_progress_handler(_db, 0, null, 0);
            return progress();
        };
        Sqlite.sqlite3_progress_handler(_db, interval, callback, 0);
        try { return Query(sql); }
        finally { Sqlite.sqlite3_progress_handler(_db, 0, null, 0); GC.KeepAlive(callback); }
    }
    public (int Before, byte[] Bytes, int After) ObserveTextAsBlob(string sql)
    {
        int rc = Sqlite.sqlite3_prepare_v2(_db, sql, -1, out nint statement, 0);
        if (rc != 0) throw new InvalidOperationException("Native conversion prepare failed");
        try
        {
            if (Sqlite.sqlite3_step(statement) != 100) throw new InvalidOperationException("Native conversion row missing");
            int before = Sqlite.sqlite3_column_type(statement, 0);
            nint pointer = Sqlite.sqlite3_column_blob(statement, 0);
            byte[] bytes = new byte[Sqlite.sqlite3_column_bytes(statement, 0)];
            if (bytes.Length != 0) Marshal.Copy(pointer, bytes, 0, bytes.Length);
            return (before, bytes, Sqlite.sqlite3_column_type(statement, 0));
        }
        finally { Sqlite.sqlite3_finalize(statement); }
    }

    public string[] ExecuteTracing(string sql)
    {
        List<string> statements = [];
        Sqlite.Trace callback = (kind, _, _, text) =>
        {
            if (kind == 1) statements.Add(Marshal.PtrToStringUTF8(text)!);
            return 0;
        };
        if (Sqlite.sqlite3_trace_v2(_db, 1, callback, 0) != 0)
            throw new InvalidOperationException("Native trace registration failed");
        try { Execute(sql); return statements.ToArray(); }
        finally { Sqlite.sqlite3_trace_v2(_db, 0, null, 0); GC.KeepAlive(callback); }
    }
    public (int Range,string RangeMessage,int Success,int Busy,string BusyMessage) ObserveBindingErrors()
    {
        if(Sqlite.sqlite3_prepare_v2(_db,"SELECT ?1",-1,out nint statement,0)!=0)
            throw new InvalidOperationException("Native binding fixture prepare failed");
        try
        {
            int range=Sqlite.sqlite3_bind_null(statement,0);
            string message=Marshal.PtrToStringUTF8(Sqlite.sqlite3_errmsg(_db))!;
            int success=Sqlite.sqlite3_bind_int64(statement,1,42);
            if(Sqlite.sqlite3_step(statement)!=100)throw new InvalidOperationException("Native binding fixture step failed");
            int busy=Sqlite.sqlite3_bind_null(statement,1);
            return(range,message,success,busy,Marshal.PtrToStringUTF8(Sqlite.sqlite3_errmsg(_db))!);
        }
        finally{Sqlite.sqlite3_finalize(statement);}
    }
    public int BackupTo(NativeDatabase destination, string sourceSchema = "main", string destinationSchema = "main")
    {
        nint backup=Sqlite.sqlite3_backup_init(destination._db,destinationSchema,_db,sourceSchema);
        if(backup==0)return Sqlite.sqlite3_extended_errcode(destination._db);
        int result=Sqlite.sqlite3_backup_step(backup,-1);
        int finish=Sqlite.sqlite3_backup_finish(backup);
        return result==101?finish:result;
    }
    public NativeResult QueryAcrossMutation(string sql,string mutation)
    {
        int rc=Sqlite.sqlite3_prepare_v2(_db,sql,-1,out nint statement,0);List<NativeValue[]> rows=[];
        try
        {
            if(rc==0){bool first=true;while((rc=Sqlite.sqlite3_step(statement))==100){var row=new NativeValue[Sqlite.sqlite3_column_count(statement)];for(int i=0;i<row.Length;i++)row[i]=Read(statement,i);rows.Add(row);if(first){first=false;Execute(mutation);}}}
            int primary=rc is 101 or 0?0:rc&255;return new(rows.ToArray(),primary,primary==0?0:rc,0,0,true,primary==0?null:Marshal.PtrToStringUTF8(Sqlite.sqlite3_errmsg(_db)));
        }
        finally{Sqlite.sqlite3_finalize(statement);}
    }
    public (NativeResult Result, int CloseCode) QueryWhileStatementActive(string activeSql, string query, bool step = true)
    {
        int code = Sqlite.sqlite3_prepare_v2(_db, activeSql, -1, out nint statement, 0);
        if (code != 0) throw new InvalidOperationException($"Native prepare failed: {code}");
        NativeResult result;
        try
        {
            if (step && (code = Sqlite.sqlite3_step(statement)) != 100) throw new InvalidOperationException($"Native first step failed: {code}");
            result = Query(query);
        }
        catch { Sqlite.sqlite3_finalize(statement); throw; }
        return (result, Sqlite.sqlite3_finalize(statement));
    }

    public (NativeResult Result, int CloseCode) QueryWhileBlobOpen(string schema, bool writable, string query)
    {
        int code = Sqlite.sqlite3_blob_open(_db, schema, "t", "b", 1, writable ? 1 : 0, out nint blob);
        if (code != 0) throw new InvalidOperationException($"Native blob open failed: {code}");
        NativeResult result;
        try { result = Query(query); }
        catch { Sqlite.sqlite3_blob_close(blob); throw; }
        return (result, Sqlite.sqlite3_blob_close(blob));
    }

    public (NativeResult Result, int CloseCode) QueryWhileBackupActive(string schema, string query)
    {
        using var destination = new NativeDatabase();
        nint backup = Sqlite.sqlite3_backup_init(destination._db, "main", _db, schema);
        if (backup == 0) throw new InvalidOperationException("Native backup initialization failed.");
        NativeResult result;
        try
        {
            int code = Sqlite.sqlite3_backup_step(backup, 1);
            if (code != 0) throw new InvalidOperationException($"Native partial backup step failed: {code}");
            result = Query(query);
        }
        catch { Sqlite.sqlite3_backup_finish(backup); throw; }
        return (result, Sqlite.sqlite3_backup_finish(backup));
    }

    public int BackupWithSourceMutation(NativeDatabase destination, string mutation)
    {
        nint backup = Sqlite.sqlite3_backup_init(destination._db, "main", _db, "main");
        if (backup == 0) throw new InvalidOperationException("Native backup initialization failed.");
        try
        {
            int code = Sqlite.sqlite3_backup_step(backup, 1);
            if (code != 0) throw new InvalidOperationException($"Native partial backup failed: {code}");
            Execute(mutation);
            return Sqlite.sqlite3_backup_step(backup, -1);
        }
        finally { Sqlite.sqlite3_backup_finish(backup); }
    }

    public unsafe (int Code, int Bytes, int LaterCode, int PeerCode) ExpiredBlob(string path, bool writable, bool reopen)
    {
        int rc = Sqlite.sqlite3_blob_open(_db, "main", "t", "b", 1, writable ? 1 : 0, out nint blob);
        if (rc != 0) throw new InvalidOperationException("Native blob open: " + rc);
        try
        {
            if (!reopen) Execute("UPDATE t SET b='changed' WHERE rowid=1");
            byte value;
            rc = reopen ? Sqlite.sqlite3_blob_reopen(blob, 99) : Sqlite.sqlite3_blob_read(blob, (nint)(&value), 1, 0);
            int bytes = Sqlite.sqlite3_blob_bytes(blob);
            int later = Sqlite.sqlite3_blob_read(blob, (nint)(&value), 1, 0);
            using var peer = new NativeDatabase(path);
            return (rc, bytes, later, peer.Query("CREATE TABLE other(x)").ResultCode);
        }
        finally { Sqlite.sqlite3_blob_close(blob); }
    }

    public unsafe int[] BlobAcrossRollback(bool writable, bool expireFirst)
    {
        Execute("BEGIN");
        int rc = Sqlite.sqlite3_blob_open(_db, "main", "t", "b", 1, writable ? 1 : 0, out nint blob);
        if (rc != 0) throw new InvalidOperationException("Native blob open: " + rc);
        try
        {
            byte value;
            if (expireFirst)
            {
                Execute("UPDATE t SET b=zeroblob(8)");
                Sqlite.sqlite3_blob_read(blob, (nint)(&value), 1, 0);
            }
            Execute("ROLLBACK");
            int first = Sqlite.sqlite3_blob_read(blob, (nint)(&value), 1, 0);
            int second = Sqlite.sqlite3_blob_read(blob, (nint)(&value), 1, 0);
            int length = Sqlite.sqlite3_blob_bytes(blob);
            int reopen = Sqlite.sqlite3_blob_reopen(blob, 1);
            return [first, second, length, reopen, Sqlite.sqlite3_blob_read(blob, (nint)(&value), 1, 0), Sqlite.sqlite3_blob_bytes(blob)];
        }
        finally { Sqlite.sqlite3_blob_close(blob); }
    }

    public unsafe byte[] BlobReaderAcrossWriterClose(string path)
    {
        int rc = Sqlite.sqlite3_blob_open(_db, "main", "t", "b", 1, 1, out nint writer);
        if (rc != 0) throw new InvalidOperationException("Native writer open: " + rc);
        rc = Sqlite.sqlite3_blob_open(_db, "main", "t", "b", 1, 0, out nint reader);
        if (rc != 0) { Sqlite.sqlite3_blob_close(writer); throw new InvalidOperationException("Native reader open: " + rc); }
        try
        {
            Execute("INSERT INTO t VALUES(zeroblob(8))");
            rc = Sqlite.sqlite3_blob_close(writer);
            writer = 0;
            if (rc != 0) throw new InvalidOperationException("Native writer close: " + rc);
            using var peer = new NativeDatabase(path);
            peer.Execute("UPDATE t SET b=x'0102030405060708' WHERE rowid=1");
            byte[] bytes = new byte[8];
            fixed (byte* data = bytes) rc = Sqlite.sqlite3_blob_read(reader, (nint)data, bytes.Length, 0);
            if (rc != 0) throw new InvalidOperationException("Native retained read: " + rc);
            return bytes;
        }
        finally { Sqlite.sqlite3_blob_close(writer); Sqlite.sqlite3_blob_close(reader); }
    }

    public unsafe byte[] BlobAcrossUnrelatedCreate(bool writable)
    {
        int rc = Sqlite.sqlite3_blob_open(_db, "main", "t", "b", 1, writable ? 1 : 0, out nint blob);
        if (rc != 0) throw new InvalidOperationException("Native BLOB open: " + rc);
        try
        {
            Execute("CREATE TABLE other(x INTEGER PRIMARY KEY,y)");
            byte[] bytes = new byte[10000];
            fixed (byte* data = bytes) rc = Sqlite.sqlite3_blob_read(blob, (nint)data, bytes.Length, 0);
            if (rc != 0) throw new InvalidOperationException("Native BLOB after CREATE: " + rc);
            return bytes;
        }
        finally { Sqlite.sqlite3_blob_close(blob); }
    }

    private static partial class Sqlite
    {
        [LibraryImport(Library)] internal static partial void sqlite3_interrupt(nint db);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        internal delegate int Progress(nint context);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        internal static extern void sqlite3_progress_handler(nint db, int interval, Progress? callback, nint context);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        internal delegate int Trace(uint kind, nint context, nint statement, nint text);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        internal static extern int sqlite3_trace_v2(nint db, uint mask, Trace? callback, nint context);
        [LibraryImport(Library)] internal static partial int sqlite3_extended_errcode(nint db);
        [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)] internal static partial int sqlite3_blob_open(nint db, string schema, string table, string column, long rowid, int writable, out nint blob);
        [LibraryImport(Library)] internal static partial int sqlite3_blob_close(nint blob);
        [LibraryImport(Library)] internal static partial int sqlite3_blob_reopen(nint blob, long rowid);
        [LibraryImport(Library)] internal static partial int sqlite3_blob_bytes(nint blob);
        [LibraryImport(Library)] internal static partial int sqlite3_blob_read(nint blob, nint bytes, int length, int offset);
        [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)] internal static partial nint sqlite3_backup_init(nint destination, string destinationSchema, nint source, string sourceSchema);
        [LibraryImport(Library)] internal static partial int sqlite3_backup_step(nint backup, int pages);
        [LibraryImport(Library)] internal static partial int sqlite3_backup_finish(nint backup);
    }
}
