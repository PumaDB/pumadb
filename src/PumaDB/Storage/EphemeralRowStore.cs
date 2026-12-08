using PumaDB.Core;
using PumaDB.Platform;
using PumaDB.Values;

namespace PumaDB.Storage;

internal sealed class EphemeralRowStore(long memoryBytes,IVfs? vfs):IReadOnlyList<SqlValue[]>,IDisposable
{
    private List<SqlValue[]>? _rows=[];
    private PagePager? _pager;private BtreeDatabase? _tree;private uint _root;private long _bytes;
    private byte[]? _record;
    public int Count {get;private set;}
    internal bool Spilled=>_tree is not null;
    internal long SpillBytes {get;private set;}
    internal void Add(SqlValue[] row)
    {
        if(_rows is not null)
        {
            _rows.Add(row);Count++;_bytes+=48+QueryMemory.ValueBytes(row);
            if(_bytes<=Math.Max(1024,memoryBytes))return;
            _pager=PagePager.CreateTemporary(new(){CachePages=(int)Math.Clamp(memoryBytes/8192,1,1024),UndoMemoryBytes=Math.Max(0,memoryBytes/2),AutoCheckpointPages=0},vfs);
            _tree=new(_pager);_root=_tree.CreateTable();
            for(int i=0;i<_rows.Count;i++)Write(i,_rows[i]);
            _rows=null;return;
        }
        Write(Count,row);Count++;
    }
    internal void Set(int index,SqlValue[] values)
    {
        if((uint)index>=(uint)Count)throw new ArgumentOutOfRangeException(nameof(index));
        if(_rows is not null){_rows[index]=values;return;}
        Write(index,values);
    }
    private void Write(int index,SqlValue[] values)
    {
        // Like OP_MakeRecord, reuse the private encoding buffer only until
        // the B-tree copies it. Do not retain an oversized record as scratch.
        try
        {
            int length=RecordCodec.EncodeBuffer(values,TextEncoding.Utf8,1_000_000_000,ref _record);
            _tree!.UpsertTable(_root,index,_record.AsSpan(0,length));SpillBytes+=length;
        }
        finally {if(_record is not null && _record.Length>Math.Clamp(memoryBytes/8,1024,65536))_record=null;}
    }
    public SqlValue[] this[int index]=>_rows is not null?_rows[index]:index<0 || index>=Count?throw new ArgumentOutOfRangeException(nameof(index)):RecordCodec.Decode(_tree!.SeekTable(_root,index)!.Value.Record);
    public IEnumerator<SqlValue[]> GetEnumerator()
    {
        if(_rows is not null){foreach(var row in _rows)yield return row;yield break;}
        var cursor=_tree!.CreateReadCursor(_root);if(!cursor.SeekPosition(0))yield break;
        do{yield return RecordCodec.Decode(cursor.CurrentRecord(out _));}while(cursor.NextPosition());
    }
    System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator()=>GetEnumerator();
    public void Dispose(){_rows?.Clear();_record=null;_pager?.Dispose();}
}
