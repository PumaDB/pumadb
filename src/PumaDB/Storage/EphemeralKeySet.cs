using PumaDB.Core;
using PumaDB.Platform;
using PumaDB.Values;
using PumaDB.Vm;

namespace PumaDB.Storage;

// DISTINCT/compound membership starts as an in-memory rowset, then migrates to
// the same managed index B-tree used by persistent SQLite-compatible indexes.
internal sealed class EphemeralKeySet:IDisposable
{
    private HashSet<SqlValue[]>? _memory;
    private SortedSet<SqlValue[]>? _ordered;
    private readonly KeyField[] _fields;
    private readonly long _memoryBytes;
    private readonly IVfs? _vfs;
    private readonly Action<long>? _reportSpill;
    internal EphemeralKeySet(BuiltinCollation[] collations,long memoryBytes,IVfs? vfs=null,Action<long>? reportSpill=null)
    {
        _memoryBytes=memoryBytes;_vfs=vfs;_reportSpill=reportSpill;
        _fields=collations.Select(c=>new KeyField(c)).ToArray();
        var comparer=new QueryKeyComparer(collations);
        // Arbitrary collation callbacks supply ordering, not a compatible hash.
        // A constant text hash made DISTINCT quadratic. SQLite's ephemeral
        // index uses comparisons; retain logarithmic lookup in memory too.
        if(comparer.HasCustom)_ordered=new(comparer);else _memory=new(comparer);
    }
    private PagePager? _pager;private BtreeDatabase? _tree;private uint _root;private long _bytes;
    internal bool Spilled=>_tree is not null;
    private long _spillBytes;
    internal bool Add(SqlValue[] key,bool replace=false)
    {
        WorkDiagnostics.Count(WorkCounter.HashAdmissions);
        WorkDiagnostics.Count(WorkCounter.OwnedKeys);
        if(_memory is not null)
        {
            if(_memory.TryGetValue(key,out var old))
            {if(replace){_bytes+=QueryMemory.ValueBytes(key)-QueryMemory.ValueBytes(old);_memory.Remove(old);_memory.Add(key);if(_bytes>Math.Max(1024,_memoryBytes))Spill();}return false;}
            _memory.Add(key);_bytes+=48+QueryMemory.ValueBytes(key);
            if(_bytes>Math.Max(1024,_memoryBytes))Spill();return true;
        }
        if(_ordered is not null)
        {
            // A non-replacing DISTINCT admission needs one tree descent.
            // TryGetValue followed by Add repeated every collation callback
            // for a new key. SortedSet.Add already reports that admission.
            if(!replace)
            {
                if(!_ordered.Add(key))return false;
                _bytes+=48+QueryMemory.ValueBytes(key);
                if(_bytes>Math.Max(1024,_memoryBytes))Spill();return true;
            }
            bool exists=_ordered.TryGetValue(key,out var old);
            if(exists && !replace)return false;
            if(exists){_ordered.Remove(old!);_bytes-=48+QueryMemory.ValueBytes(old!);}
            _ordered.Add(key);_bytes+=48+QueryMemory.ValueBytes(key);
            if(_bytes>Math.Max(1024,_memoryBytes))Spill();return !exists;
        }
        byte[]? prior=_tree!.SeekIndex(_root,key,_fields);
        if(prior is not null) {if(!replace)return false;_tree.DeleteIndex(_root,prior,_fields);}
        Insert(key);return prior is null;
    }
    internal bool Contains(SqlValue[] key)=>_memory?.Contains(key)??_ordered?.Contains(key)??_tree!.SeekIndex(_root,key,_fields)is not null;
    internal bool Remove(SqlValue[] key)
    {
        if(_ordered is not null)
        {if(!_ordered.TryGetValue(key,out var previous))return false;_bytes-=48+QueryMemory.ValueBytes(previous);return _ordered.Remove(previous);}
        if(_memory is null)return _tree!.DeleteIndex(_root,key,_fields);
        if(!_memory.TryGetValue(key,out var old))return false;
        _bytes-=48+QueryMemory.ValueBytes(old);return _memory.Remove(old);
    }
    internal IEnumerable<SqlValue[]> Read(bool ordered=false)
    {
        if(_memory is not null)
        {
            if(ordered)
            {
                // SQLite scans the compound query's ephemeral index in key
                // order, including before LIMIT/OFFSET. DISTINCT admissions
                // keep their existing streaming hash path.
                var keys=_memory.ToArray();
                Array.Sort(keys,(QueryKeyComparer)_memory.Comparer);
                foreach(var key in keys)yield return key;
            }
            else foreach(var key in _memory)yield return key;
            yield break;
        }
        if(_ordered is not null){foreach(var key in _ordered)yield return key;yield break;}
        var cursor=_tree!.CreateIndexReadCursor(_root,_fields);if(!cursor.Seek([]))yield break;
        do {yield return RecordCodec.Decode(cursor.CurrentRecord());}while(cursor.Next());
    }
    // Reverse IN-key traversal must stay bounded after a spill; Enumerable
    // Reverse would buffer the entire temporary index. Keep this uncommon
    // iterator separate from ordinary DISTINCT/IN reads.
    internal IEnumerable<SqlValue[]> ReadReverse()
    {
        if(_memory is not null)
        {
            var keys=_memory.ToArray();Array.Sort(keys,(QueryKeyComparer)_memory.Comparer);
            for(int i=keys.Length-1;i>=0;i--)yield return keys[i];
            yield break;
        }
        if(_ordered is not null){foreach(var key in _ordered.Reverse())yield return key;yield break;}
        var cursor=_tree!.CreateIndexReadCursor(_root,_fields);if(!cursor.SeekReverse([]))yield break;
        do {yield return RecordCodec.Decode(cursor.CurrentRecord());}while(cursor.Previous());
    }
    private void Spill()
    {
        _pager=PagePager.CreateTemporary(new(){CachePages=(int)Math.Clamp(_memoryBytes/8192,1,1024),UndoMemoryBytes=Math.Max(0,_memoryBytes/2),AutoCheckpointPages=0,Durability=Durability.Normal},_vfs);
        _tree=new(_pager);_root=_tree.CreateIndex();
        if(_memory is not null)foreach(var key in _memory)Insert(key);
        else foreach(var key in _ordered!)Insert(key);
        _memory=null;_ordered=null;
    }
    private void Insert(SqlValue[] key){var record=RecordCodec.Encode(key);_tree!.InsertIndex(_root,record,key,_fields);_spillBytes+=record.Length;}
    public void Dispose(){try{_memory?.Clear();_ordered?.Clear();_pager?.Dispose();}finally{if(_spillBytes>0){_reportSpill?.Invoke(_spillBytes);_spillBytes=0;}}}
}
