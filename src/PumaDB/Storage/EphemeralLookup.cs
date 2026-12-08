using PumaDB.Platform;
using PumaDB.Core;
using PumaDB.Values;
using PumaDB.Vm;

namespace PumaDB.Storage;

// where.c automatic covering indexes: equality keys followed by a unique row
// sequence and the owned payload. Migrate the initial hash table at the budget.
internal sealed class EphemeralLookup(BuiltinCollation[] collations,long memoryBytes,IVfs? vfs):IDisposable
{
    private Dictionary<SqlValue[],List<SqlValue[]>>? _memory=new(new QueryKeyComparer(collations));
    private readonly KeyField[] _fields=[..collations.Select(c=>new KeyField(c)),new()];
    private PagePager? _pager;private BtreeDatabase? _tree;private uint _root;private long _bytes,_sequence;
    internal long SpillBytes {get;private set;}
    internal void Add(SqlValue[] key,SqlValue[] payload)
    {
        WorkDiagnostics.Count(WorkCounter.HashAdmissions);
        WorkDiagnostics.Count(WorkCounter.OwnedKeys);
        WorkDiagnostics.Count(WorkCounter.AutomaticPayloadBytes,QueryMemory.ValueBytes(payload));
        if(_memory is not null)
        {
            if(!_memory.TryGetValue(key,out var bucket))_memory.Add(key,bucket=[]);bucket.Add(payload);
            _bytes+=80+QueryMemory.ValueBytes(key)+QueryMemory.ValueBytes(payload);
            if(_bytes<=Math.Max(1024,memoryBytes))return;
            // A sub-page undo budget cannot retain even one dirty image and
            // writes through for every insertion. Use a valid smaller SQLite
            // page so both the read cache and one dirty page fit tiny budgets.
            // Ordinary budgets retain the existing 4 KiB layout and limits.
            int pageSize=512;
            while(pageSize<4096 && (long)pageSize*4<=memoryBytes)pageSize*=2;
            _pager=PagePager.CreateTemporary(new(){PageSize=pageSize,CachePages=(int)Math.Clamp(memoryBytes/8192,1,1024),UndoMemoryBytes=Math.Max(0,memoryBytes/2),AutoCheckpointPages=0},vfs);
            _tree=new(_pager);_root=_tree.CreateIndex();
            foreach(var entry in _memory)foreach(var row in entry.Value)Insert(entry.Key,row);
            _memory=null;return;
        }
        Insert(key,payload);
    }
    private void Insert(SqlValue[] key,SqlValue[] payload)
    {
        SqlValue[] values=[..key,SqlValue.FromInteger(_sequence++),..payload];byte[] record=RecordCodec.Encode(values);
        _tree!.InsertIndex(_root,record,values,_fields);SpillBytes+=record.Length;
    }
    internal IEnumerable<SqlValue[]> Find(SqlValue[] key)
    {
        if(_memory is not null)
        {if(_memory.TryGetValue(key,out var rows))foreach(var row in rows)yield return row;yield break;}
        var cursor=_tree!.CreateIndexReadCursor(_root,_fields);if(!cursor.Seek(key))yield break;
        do {if(cursor.ComparePrefix(key)!=0)break;yield return RecordCodec.Decode(cursor.CurrentRecord())[(key.Length+1)..];}while(cursor.Next());
    }
    public void Dispose(){_memory?.Clear();_pager?.Dispose();}
}
