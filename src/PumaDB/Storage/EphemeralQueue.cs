using PumaDB.Core;
using PumaDB.Platform;
using PumaDB.Values;

namespace PumaDB.Storage;

// Recursive SELECT's FIFO/ORDER BY work queue. The stable sequence key makes
// duplicates distinct; UNION's separate rowset controls admission to the queue.
internal sealed class EphemeralQueue : IDisposable
{
    private PriorityQueue<SqlValue[],SqlValue[]>? _memory;
    private Queue<SqlValue[]>? _fifo;
    private KeyField[] _fields;
    private readonly int _payloadOffset;
    private readonly long _budget;
    private readonly IVfs? _vfs;
    private readonly Action<long>? _reportSpill;
    private long _spillBytes;
    private PagePager? _pager;private BtreeDatabase? _tree;private uint _root;private long _bytes,_sequence;
    internal int Count {get;private set;}
    internal EphemeralQueue(KeyField[] fields,long budget,IVfs? vfs,Action<long>? reportSpill=null)
    {
        _fields=[..fields,new()];_payloadOffset=_fields.Length;_budget=Math.Max(1024,budget);_vfs=vfs;_reportSpill=reportSpill;
        if(fields.Length==0)_fifo=new();else _memory=new(Comparer<SqlValue[]>.Create((a,b)=>RecordCodec.Compare(a,b,_fields)));
    }
    internal void Enqueue(SqlValue[] keys,SqlValue[] values)
    {
        if(_fifo is not null)
        {
            _fifo.Enqueue(values);_sequence++;Count++;_bytes+=Size(values);if(_bytes<=_budget)return;
            _fields=new KeyField[values.Length+1];OpenSpill();long sequence=_sequence-_fifo.Count;
            while(_fifo.TryDequeue(out var row))
            {SqlValue[] encoded=[SqlValue.FromInteger(sequence++),..row];Insert(encoded);}
            _fifo=null;return;
        }
        SqlValue[] record=[..keys,SqlValue.FromInteger(_sequence++),..values];Count++;
        if(_fields.Length<record.Length)Array.Resize(ref _fields,record.Length);
        if(_memory is not null)
        {
            _memory.Enqueue(record,record);_bytes+=Size(record);if(_bytes<=_budget)return;
            OpenSpill();
            while(_memory.TryDequeue(out var row,out _))Insert(row);
            _memory=null;return;
        }
        Insert(record);
    }
    internal SqlValue[] Dequeue()
    {
        if(_fifo is not null){var value=_fifo.Dequeue();_bytes-=Size(value);Count--;return value;}
        SqlValue[] row;
        if(_memory is not null){row=_memory.Dequeue();_bytes-=Size(row);}
        else
        {
            var cursor=_tree!.CreateIndexReadCursor(_root,_fields);if(!cursor.Seek([]))throw new InvalidOperationException("Queue is empty.");
            byte[] bytes=cursor.CurrentRecord().ToArray();row=RecordCodec.Decode(bytes);_tree.DeleteIndex(_root,bytes,_fields);
        }
        Count--;return row[_payloadOffset..];
    }
    private void OpenSpill()
    {
        _pager=PagePager.CreateTemporary(new(){CachePages=(int)Math.Clamp(_budget/8192,1,1024),UndoMemoryBytes=_budget/2,AutoCheckpointPages=0},_vfs);
        _tree=new(_pager);_root=_tree.CreateIndex();
    }
    private static long Size(SqlValue[] row)=>48+QueryMemory.ValueBytes(row);
    private void Insert(SqlValue[] row){var record=RecordCodec.Encode(row);_tree!.InsertIndex(_root,record,row,_fields);_spillBytes+=record.Length;}
    public void Dispose(){try{_fifo?.Clear();_memory?.Clear();_pager?.Dispose();}finally{if(_spillBytes>0){_reportSpill?.Invoke(_spillBytes);_spillBytes=0;}}}
}
