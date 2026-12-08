extern alias Native;
using SQLitePCL;
using ReferenceConnection=Native::Microsoft.Data.Sqlite.SqliteConnection;
namespace PumaDB.SqliteParity;
// Microsoft.Data.Sqlite has no public Reopen. This test-only adapter invokes the
// pinned SQLite API for the PumaDB extension, retaining the same native handle.
internal sealed class ReopenOracleBlob : Stream
{
    private readonly ReferenceConnection _connection;
    private readonly sqlite3_blob _handle;
    private readonly bool _readOnly;
    private long _position;
    public ReopenOracleBlob(ReferenceConnection connection,ApiOperation a)
    {
        _connection=connection;_readOnly=a.ReadOnly;
        int rc=raw.sqlite3_blob_open(connection.Handle,a.Schema,a.Table,a.Column,a.RowId,a.ReadOnly?0:1,out _handle);
        Check(rc);
    }
    private void Check(int rc)
    { if(rc!=0) throw new Native::Microsoft.Data.Sqlite.SqliteException(raw.sqlite3_errmsg(_connection.Handle).utf8_to_string(),rc&255,rc); }
    internal void Reopen(long rowid) { Check(raw.sqlite3_blob_reopen(_handle,rowid));_position=0; }
    public override bool CanRead=>true;
    public override bool CanSeek=>true;
    public override bool CanWrite=>!_readOnly;
    public override long Length=>raw.sqlite3_blob_bytes(_handle);
    public override long Position { get=>_position;set=>Seek(value,SeekOrigin.Begin); }
    public override long Seek(long offset,SeekOrigin origin)
    { long next=checked(offset+(origin==SeekOrigin.Begin?0:origin==SeekOrigin.Current?_position:Length));if(next<0)throw new IOException();return _position=next; }
    public override int Read(byte[] buffer,int offset,int count)
    { Check(raw.sqlite3_blob_read(_handle,buffer.AsSpan(offset,count),checked((int)_position)));_position+=count;return count; }
    public override void Write(byte[] buffer,int offset,int count)
    { Check(raw.sqlite3_blob_write(_handle,buffer.AsSpan(offset,count),checked((int)_position)));_position+=count; }
    public override void Flush() { }
    public override void SetLength(long value)=>throw new NotSupportedException();
    protected override void Dispose(bool disposing) { if(disposing)_handle.Dispose();base.Dispose(disposing); }
}
