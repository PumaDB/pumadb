using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using PumaDB.Core;
using PumaDB.Platform;
using PumaDB.Values;

namespace PumaDB.Storage;

// vdbesort.c: bounded sorted runs (PMAs), followed by a bounded-fan-in merge.
// Comparers see decoded owned cells; spill files use SQLite record encoding.
internal sealed class RecordSorter : IDisposable
{
    internal sealed class Entry(SqlValue[] keys,SqlValue[] values,long sequence)
    {
        internal readonly SqlValue[] Keys=keys,Values=values;
        internal long Sequence=sequence;
    }
    private readonly record struct Run(string Path,long Start,long End);
    private readonly IVfs _vfs;
    private readonly IComparer<Entry> _comparer;
    private long _budget;
    private int _workers;
    private readonly List<Entry> _memory=[];
    private readonly List<string> _files=[];
    private readonly List<Run> _runs=[];
    private readonly Queue<Task<(Run Run,long Bytes)>> _pending=[];
    private IVfsFile? _spool;
    private long _spoolOffset;
    private long _resident,_sequence;
    private bool _finished;
    private int _maximumRows;
    private PriorityQueue<Entry,Entry>? _top;
    internal long SpillBytes {get;private set;}
    internal long PeakResidentBytes {get;private set;}
    internal RecordSorter(IVfs vfs,long memoryBytes,int workers,IComparer<Entry> comparer,int maximumRows=0)
    {
        _vfs=vfs;_budget=Math.Max(1024,memoryBytes);
        // Each run needs at least 1 KiB. WorkerThreads is an upper bound;
        // tiny budgets cannot reserve that minimum for every requested worker.
        _workers=Math.Min(Math.Clamp(workers,0,8),(int)Math.Min(8,_budget/1024-1));_comparer=comparer;
        _maximumRows=maximumRows;
        if(maximumRows>0)_top=new(Comparer<Entry>.Create((a,b)=>comparer.Compare(b,a)));
    }
    // sqlite3VdbeSorterReset retains the sorter's allocation between ORDER BY
    // prefix groups. Read's enumerator must be retired before resetting; owned
    // result arrays stay immutable, while lists and their capacity can be reused.
    internal void Reset(long memoryBytes,int workers,int maximumRows=0)
    {
        Dispose();
        _budget=Math.Max(1024,memoryBytes);
        _workers=Math.Min(Math.Clamp(workers,0,8),(int)Math.Min(8,_budget/1024-1));
        _maximumRows=maximumRows;
        _resident=_sequence=_spoolOffset=SpillBytes=PeakResidentBytes=0;_finished=false;
        if(maximumRows>0)_top=new(Comparer<Entry>.Create((a,b)=>_comparer.Compare(b,a)));
    }
    private static long Size(Entry entry)=>96+QueryMemory.ValueBytes(entry.Keys)+QueryMemory.ValueBytes(entry.Values);
    internal void Add(SqlValue[] keys,SqlValue[] values)=>AddEntry(new(keys,values,_sequence++));
    // Compare the borrowed registers once, then recycle an evicted survivor.
    // No reader or PMA worker has seen a resident top-N entry. Its arrays may
    // be overwritten only after removal from the comparison heap.
    internal void AddCandidate(Entry candidate,ReadOnlySpan<SqlValue> values)
    {
        Entry entry;
        if(_top is not null && _top.Count==_maximumRows)
        {
            var worst=_top.Peek();if(_comparer.Compare(candidate,worst)>=0)return;
            _top.Dequeue();_resident-=Size(worst);
            if(worst.Keys.Length==candidate.Keys.Length && worst.Values.Length==values.Length)
            {
                entry=worst;candidate.Keys.CopyTo(entry.Keys,0);
                values.CopyTo(entry.Values);entry.Sequence=_sequence++;
            }
            else entry=new((SqlValue[])candidate.Keys.Clone(),values.ToArray(),_sequence++);
        }
        else entry=new((SqlValue[])candidate.Keys.Clone(),values.ToArray(),_sequence++);
        AddEntry(entry);
    }
    // Projected ORDER BY keys address the retained result array. Recycle an
    // evicted survivor only before Read has exposed any result or PMA worker.
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    internal void AddProjected(ReadOnlySpan<SqlValue> values,Entry? candidate=null)
    {
        Entry entry;
        if(candidate is not null && _top is not null && _top.Count==_maximumRows)
        {
            var worst=_top.Peek();if(_comparer.Compare(candidate,worst)>=0)return;
            _top.Dequeue();_resident-=Size(worst);
            if(worst.Keys.Length==0 && worst.Values.Length==values.Length)
            {entry=worst;values.CopyTo(entry.Values);entry.Sequence=_sequence++;}
            else entry=new([],values.ToArray(),_sequence++);
        }
        else entry=new([],values.ToArray(),_sequence++);
        AddEntry(entry);
    }
    private void AddEntry(Entry entry)
    {
        WorkDiagnostics.Count(WorkCounter.SortAdmissions);
        if(_finished)throw new InvalidOperationException("Sorter is already reading.");
        long size=Size(entry),chunk=Math.Max(1024,_budget/(_workers+1));
        if(_top is not null)
        {
            if(_top.Count==_maximumRows)
            {
                var worst=_top.Peek();if(_comparer.Compare(entry,worst)>=0)return;
                _top.Dequeue();_resident-=Size(worst);
            }
            if(_resident+size<=chunk)
            {
                _top.Enqueue(entry,entry);_resident+=size;PeakResidentBytes=Math.Max(PeakResidentBytes,_resident);WorkDiagnostics.Maximum(WorkCounter.SortResidentPeak,PeakResidentBytes);return;
            }
            DrainTop();
        }
        if(_memory.Count!=0 && _resident+size>chunk)Flush();
        _memory.Add(entry);_resident+=size;
        PeakResidentBytes=Math.Max(PeakResidentBytes,_resident*(1+_pending.Count));
        WorkDiagnostics.Maximum(WorkCounter.SortResidentPeak,PeakResidentBytes);
    }
    // The caller may compare borrowed scratch before constructing owned
    // payloads. Sequence must sort after existing ties. This never retains
    // the candidate, and stops rejecting once the heap falls back to PMAs.
    internal bool CanDiscard(Entry candidate)=>_top is not null && _top.Count==_maximumRows && _comparer.Compare(candidate,_top.Peek())>=0;
    // A block boundary holds the next input while this run is consumed. Charge
    // that frame before exposing results, spilling resident entries if needed.
    internal void ReserveLookahead(long bytes)
    {
        if(_resident+bytes>_budget){DrainTop();Flush();while(_pending.Count!=0)Collect();}
    }
    private void DrainTop()
    {
        if(_top is null)return;
        foreach(var item in _top.UnorderedItems)_memory.Add(item.Element);
        _top.Clear();_top=null;
    }
    private string NewPath()
    {string path=Path.Combine(Path.GetTempPath(),"pumadb-sort-"+Guid.NewGuid().ToString("N"));_files.Add(path);return path;}
    private void Collect()
    {var result=_pending.Dequeue().GetAwaiter().GetResult();_runs.Add(result.Run);SpillBytes+=result.Bytes;}
    private void Flush()
    {
        if(_memory.Count==0)return;
        Entry[] rows=_memory.ToArray();_memory.Clear();_resident=0;
        if(_workers==0)
        {
            // vdbesort.c appends PMAs to one private file and retains their
            // extents. Creating/unlinking a file for every tiny run dominated
            // forced-spill queries. No reader sees an unfinished extent.
            Array.Sort(rows,_comparer);_spool??=_vfs.Open(NewPath());long start=_spoolOffset;
            foreach(var row in rows)WriteEntry(_spool,ref _spoolOffset,row);
            _runs.Add(new(_spool.Path,start,_spoolOffset));SpillBytes+=_spoolOffset-start;
        }
        else
        {
            string path=NewPath();
            (Run,long) Write()
            {Array.Sort(rows,_comparer);using var file=_vfs.Open(path);long offset=0;foreach(var row in rows)WriteEntry(file,ref offset,row);return(new(path,0,offset),offset);}
            if(_pending.Count>=_workers)Collect();_pending.Enqueue(Task.Run(Write));
        }
    }
    internal IEnumerable<Entry> Read()
    {
        if(_finished)throw new InvalidOperationException("Sorter can be read only once.");_finished=true;
        DrainTop();
        if(_runs.Count==0 && _pending.Count==0)
        {_memory.Sort(_comparer);foreach(var entry in _memory)yield return entry;yield break;}
        Flush();_spool?.Dispose();_spool=null;while(_pending.Count!=0)Collect();
        const int fanIn=16;
        while(_runs.Count>fanIn)
        {
            var next=new List<Run>();
            for(int at=0;at<_runs.Count;at+=fanIn)
            {
                var inputs=_runs.Skip(at).Take(fanIn).ToArray();string output=NewPath();long size=0;
                using(var file=_vfs.Open(output))foreach(var row in Merge(inputs))WriteEntry(file,ref size,row);
                SpillBytes+=size;next.Add(new(output,0,size));
            }
            // Several extents can share the same spool. Retire a file only
            // after the whole merge pass has consumed every one of its runs.
            foreach(string input in _runs.Select(run=>run.Path).Distinct())_vfs.Delete(input);
            _runs.Clear();_runs.AddRange(next);
        }
        foreach(var entry in Merge(_runs))yield return entry;
    }
    private IEnumerable<Entry> Merge(IReadOnlyList<Run> runs)
    {
        var readers=new List<RunReader>();var heap=new PriorityQueue<RunReader,Entry>(_comparer);
        try
        {
            foreach(var run in runs)
            {var reader=new RunReader(_vfs.Open(run.Path,readOnly:true,create:false),run.Start,run.End);readers.Add(reader);if(reader.Next())heap.Enqueue(reader,reader.Current!);}
            while(heap.TryDequeue(out var reader,out var entry))
            {yield return entry;if(reader.Next())heap.Enqueue(reader,reader.Current!);}
        }
        finally {foreach(var reader in readers)reader.Dispose();}
    }
    private static void WriteEntry(IVfsFile file,ref long offset,Entry entry)
    {
        SqlValue[] values=[SqlValue.FromInteger(entry.Sequence),SqlValue.FromInteger(entry.Keys.Length),..entry.Keys,..entry.Values];
        if(Array.Exists(values,v=>v.Subtype!=0))
        {
            // OP_GetSubtype/OP_SetSubtype preserve aggregate ORDER BY inputs.
            // The private run envelope carries tags; SQLite records themselves
            // deliberately remain subtype-free for stored tables/subqueries.
            var subtypes=new byte[values.Length-2];for(int i=2;i<values.Length;i++)subtypes[i-2]=values[i].Subtype;
            values[1]=SqlValue.FromInteger(~entry.Keys.Length);values=[..values,SqlValue.FromOwnedBytes(StorageClass.Blob,subtypes)];
        }
        byte[] bytes=RecordCodec.Encode(values);Span<byte> length=stackalloc byte[4];BinaryPrimitives.WriteInt32LittleEndian(length,bytes.Length);
        file.WriteGathered(offset,length,bytes);offset+=4L+bytes.Length;
    }
    private sealed class RunReader(IVfsFile file,long start,long end):IDisposable
    {
        private long _offset=start;
        internal Entry? Current;
        internal bool Next()
        {
            // PmaReader.iEof belongs to this sealed run, not to a growing file.
            // This also removes two fstat calls for every decoded record.
            if(_offset==end)return false;
            if(end-_offset<4)throw new EngineException(ResultCode.IoErrorShortRead,"Truncated sorter run.");
            Span<byte> header=stackalloc byte[4];if(file.Read(_offset,header)!=4)throw new EngineException(ResultCode.IoErrorShortRead,"Truncated sorter run.");
            int length=BinaryPrimitives.ReadInt32LittleEndian(header);
            if(length<2 || length>end-_offset-4 || length>DatabaseConstants.MaximumAllocationSize)throw new EngineException(ResultCode.Corrupt,"Invalid sorter record.");
            byte[] bytes=new byte[length];if(file.Read(_offset+4,bytes)!=length)throw new EngineException(ResultCode.IoErrorShortRead,"Truncated sorter record.");
            _offset+=4L+length;var values=RecordCodec.Decode(bytes);int keys=checked((int)values[1].Integer);
            if(keys<0)
            {
                keys=~keys;ReadOnlySpan<byte> tags=values[^1].Bytes;
                if(values[^1].Type!=StorageClass.Blob || tags.Length!=values.Length-3)throw new EngineException(ResultCode.Corrupt,"Invalid sorter subtype record.");
                for(int i=2;i<values.Length-1;i++)if(tags[i-2]!=0)values[i]=values[i].WithMetadata(tags[i-2]);
                values=values[..^1];
            }
            if(keys<0 || keys>values.Length-2)throw new EngineException(ResultCode.Corrupt,"Invalid sorter key count.");
            Current=new(values[2..(2+keys)],values[(2+keys)..],values[0].Integer);return true;
        }
        public void Dispose()=>file.Dispose();
    }
    public void Dispose()
    {
        Exception? failure=null;
        // Drain every worker even when one run fails, before deleting its files.
        while(_pending.Count!=0)
            try {Collect();} catch(Exception error) {failure??=error;}
        try{_spool?.Dispose();}catch(Exception error){failure??=error;}finally{_spool=null;}
        _memory.Clear();
        _top?.Clear();_top=null;
        foreach(string file in _files)
            try {if(_vfs.Exists(file))_vfs.Delete(file);} catch(Exception error) {failure??=error;}
        _files.Clear();_runs.Clear();
        if(failure is not null)System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
    }
}
