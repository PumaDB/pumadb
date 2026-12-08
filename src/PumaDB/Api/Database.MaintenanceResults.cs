using PumaDB.Core;
using PumaDB.Storage;

namespace PumaDB.Api;

public readonly record struct BlobOpenResult(ResultCode Code, BlobHandle? Blob, ErrorInfo? Error);
public readonly record struct BackupOpenResult(ResultCode Code, BackupSession? Backup, ErrorInfo? Error);
public sealed partial class Database
{
    internal ResultCode BlobIoResult(ResultCode code)
    {LastError=code==ResultCode.Ok?null:new(code,EngineInfo.ErrorString(code));return code;}
    internal ResultCode PublishBackupResult(ResultCode code)
    {LastError=code==ResultCode.Ok?null:new(code,EngineInfo.ErrorString(code));return code;}
    public BlobOpenResult TryOpenBlob(string table,string column,long rowid,bool writable=false,string schema="main")
    {lock(Gate){try{var blob=OpenBlob(table,column,rowid,writable,schema);LastError=null;return new(ResultCode.Ok,blob,null);}catch(Exception e)when(IsEngineFailure(e)){return new(Capture(e),null,LastError);}}}
    public BackupOpenResult TryBeginBackup(Database destination,string sourceSchema="main",string destinationSchema="main")
    {try{return new(ResultCode.Ok,BeginBackup(destination,sourceSchema,destinationSchema),null);}catch(Exception e)when(IsEngineFailure(e)){lock(destination.Gate){return new(destination.Capture(e),null,destination.LastError);}}}
    public CheckpointResult TryCheckpoint(CheckpointMode mode=CheckpointMode.Passive,string? schema=null)
    {lock(Gate){try{CheckOpen();if(mode is <CheckpointMode.Noop or >CheckpointMode.Truncate)return new(ResultCode.Misuse,0,0);var result=Checkpoint(mode,schema);LastError=result.Code==ResultCode.Ok?null:new(result.Code,EngineInfo.ErrorString(result.Code));return result;}catch(Exception e)when(IsEngineFailure(e)){return new(Capture(e),0,0);}}}
}
public sealed partial class BlobHandle
{
    public ResultCode TryRead(long offset,Span<byte> destination)
    {
        lock(database.Gate){if(disposed)return ResultCode.Misuse;if(offset<0 || offset>valueLength-destination.Length)return IoResult(ResultCode.Error);
            try{Read((int)offset,destination);return IoResult(ResultCode.Ok);}catch(Exception e)when(Database.IsEngineFailure(e)){return IoResult(database.Capture(e));}}
    }
    public ResultCode TryWrite(long offset,ReadOnlySpan<byte> source)
    {
        lock(database.Gate){if(disposed)return ResultCode.Misuse;if(offset<0 || offset>valueLength-source.Length)return IoResult(ResultCode.Error);
            try{Write((int)offset,source);return IoResult(ResultCode.Ok);}catch(Exception e)when(Database.IsEngineFailure(e)){return IoResult(database.Capture(e));}}
    }
    // vdbeblob.c sets the connection result on every read/write, including
    // success, and reports the code's canonical diagnostic. Throwing overloads
    // keep their richer operation-specific exception messages.
    private ResultCode IoResult(ResultCode code)
        => database.BlobIoResult(code);
    public ResultCode TryReopen(long rowid)
    {lock(database.Gate){if(disposed)return ResultCode.Misuse;try{Reopen(rowid);return IoResult(ResultCode.Ok);}catch(Exception e)when(Database.IsEngineFailure(e)){return database.Capture(e);}}}
    public ResultCode Close()
    {lock(database.Gate){try{Dispose();return ResultCode.Ok;}catch(Exception e)when(Database.IsEngineFailure(e)){return database.Capture(e);}}}
}
public sealed partial class BackupSession
{
    private ResultCode _lastResult;
    private bool _stepFailed, _resultClosed;
    public ResultCode TryStep(int pages=-1)
    {
        lock(BackupGate)lock(source.Gate)lock(destination.Gate)
        {
            if (_resultClosed) return ResultCode.Misuse;
            if (disposed) return _stepFailed ? _lastResult : ResultCode.Misuse;
            try { return _lastResult = Step(pages); }
            catch(Exception e) when(Database.IsEngineFailure(e))
            {
                // backup.c retains a fatal result on the backup handle. The
                // destination diagnostic changes only when finish is called.
                destination.CaptureAsyncCleanup(e);
                _stepFailed = true;
                return _lastResult = Database.Error(e).Code;
            }
        }
    }
    public ResultCode Finish()
    {
        lock(BackupGate)lock(source.Gate)lock(destination.Gate)
        {
            _resultClosed = true;
            try
            {
                DisposeCore();
                return destination.PublishBackupResult(_lastResult is ResultCode.Done or ResultCode.Busy or ResultCode.Locked
                    ? ResultCode.Ok : _lastResult);
            }
            catch(Exception e) when(Database.IsEngineFailure(e)) { return destination.Capture(e); }
        }
    }
}
