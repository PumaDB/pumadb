using PumaDB.Api;
using PumaDB.Core;
namespace PumaDB.SqliteParity;
public sealed class ManagedBlob : Stream
{
    private readonly BlobHandle _handle;private readonly bool _readOnly,_rawApi;private long _position;
    public ManagedBlob(ManagedConnection connection,string schema,string table,string column,long rowid,bool readOnly,bool rawApi=false)
    { _readOnly=readOnly;_rawApi=rawApi;try{_handle=connection.Session.OpenBlob(table,column,rowid,!readOnly,schema);}catch(EngineException e){throw Error(e);} }
    private static ManagedException Error(EngineException e)=>new((int)e.Code,e.Message);
    private static void CheckRaw(ResultCode code)
    {if(code!=ResultCode.Ok)throw new ManagedException((int)code,EngineInfo.ErrorString(code));}
    public void Reopen(long rowid){try{_handle.Reopen(rowid);_position=0;}catch(EngineException e){throw Error(e);}}
    public override bool CanRead=>true;
    public override bool CanSeek=>true;
    public override bool CanWrite=>!_readOnly;
    public override long Length=>_handle.Length;
    public override long Position {get=>_position;set=>Seek(value,SeekOrigin.Begin);}
    public override long Seek(long offset,SeekOrigin origin)
    {long next=checked(offset+(origin==SeekOrigin.Begin?0:origin==SeekOrigin.Current?_position:Length));if(next<0)throw new IOException();return _position=next;}
    public override int Read(byte[] buffer,int offset,int count)
    {
        int n=_rawApi?count:(int)Math.Min(count,Math.Max(0,Length-_position));
        try{if(_rawApi)CheckRaw(_handle.TryRead(_position,buffer.AsSpan(offset,n)));else _handle.Read(checked((int)_position),buffer.AsSpan(offset,n));_position+=n;return n;}catch(EngineException e){throw Error(e);}
    }
    public override void Write(byte[] buffer,int offset,int count)
    {
        // ReopenOracleBlob invokes sqlite3_blob_write directly. In that API
        // its retained original size determines ERROR versus ABORT. Stream
        // Length becomes zero on expiry and must not replace that API check.
        if(!_rawApi && (_readOnly || _position>Length-count))throw new NotSupportedException();
        try{if(_rawApi)CheckRaw(_handle.TryWrite(_position,buffer.AsSpan(offset,count)));else _handle.Write(checked((int)_position),buffer.AsSpan(offset,count));_position+=count;}catch(EngineException e){throw Error(e);}
    }
    public override void Flush(){}
    public override void SetLength(long value)=>throw new NotSupportedException();
    protected override void Dispose(bool disposing){if(disposing)_handle.Dispose();base.Dispose(disposing);}
}
