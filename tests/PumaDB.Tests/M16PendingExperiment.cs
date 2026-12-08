using System.Diagnostics;
using System.Text.Json;
using NUnit.Framework;
using PumaDB.Extensions;

namespace PumaDB.Tests;

// Test-only feasibility model. Production keeps its pending index and undo
// ownership. Native fts5_hash.c appends encoded positions; arbitrary replacement
// and managed statement savepoints additionally need the latest-offset map here.
[TestFixture,NonParallelizable]
public sealed class M16PendingExperiment
{
    private interface IPending
    {
        void Set(long id,List<FtsPosition> positions);
        void SetSpan(long id,ReadOnlySpan<FtsPosition> positions);
        void Save();void Rollback();
        long Charge{get;}
        SortedDictionary<long,List<FtsPosition>> Materialize();
    }
    private sealed class Graph:IPending
    {
        private readonly SortedDictionary<long,List<FtsPosition>> _rows=[];
        private readonly List<(long Id,List<FtsPosition>? Before)> _undo=[];
        private int _saved=-1;private long _charge;
        public long Charge=>_charge;
        public void Set(long id,List<FtsPosition> positions)
        {
            _rows.TryGetValue(id,out var old);if(_saved>=0)_undo.Add((id,old));
            _charge+=(old is null?24: -8L*old.Count)+8L*positions.Count;_rows[id]=positions;
        }
        public void SetSpan(long id,ReadOnlySpan<FtsPosition> positions)=>Set(id,Own(positions));
        public void Save()=>_saved=_undo.Count;
        public void Rollback()
        {
            for(int i=_undo.Count-1;i>=_saved;i--)
            {var (id,old)=_undo[i];_charge-=24+8L*_rows[id].Count;if(old is null)_rows.Remove(id);else{_rows[id]=old;_charge+=24+8L*old.Count;}}
            _undo.RemoveRange(_saved,_undo.Count-_saved);_saved=-1;
        }
        // Existing flush can consume its graph directly; do not charge a copy.
        public SortedDictionary<long,List<FtsPosition>> Materialize()=>_rows;
    }
    private sealed class Packed:IPending
    {
        private readonly record struct Entry(int Offset,int Count);
        private readonly Dictionary<long,Entry> _latest=[];
        private readonly List<(long Id,Entry? Before)> _undo=[];
        private byte[] _bytes=new byte[256];private int _length,_saved=-1,_savedLength;private long _last,_savedLast;
        public long Charge=>_length+24L*_latest.Count; // Logical encoded bytes, not allocated capacity.
        internal int Capacity=>_bytes.Length;
        private void Write(ulong value)
        {do{if(_length==_bytes.Length)Array.Resize(ref _bytes,_bytes.Length*2);byte b=(byte)(value&127);value>>=7;_bytes[_length++]=(byte)(b|(value==0?0:128));}while(value!=0);}
        private ulong Read(ref int offset)
        {ulong value=0;int shift=0;byte b;do{b=_bytes[offset++];value|=(ulong)(b&127)<<shift;shift+=7;}while(b>=128);return value;}
        public void Set(long id,List<FtsPosition> positions)=>SetSpan(id,System.Runtime.InteropServices.CollectionsMarshal.AsSpan(positions));
        public void SetSpan(long id,ReadOnlySpan<FtsPosition> positions)
        {
            if(_saved>=0)_undo.Add((id,_latest.TryGetValue(id,out var old)?old:null));
            long delta=unchecked(id-_last);Write(unchecked((ulong)((delta<<1)^(delta>>63))));_last=id;
            Write((ulong)positions.Length);int offset=_length,previousColumn=0,previousPosition=0;
            foreach(var p in positions)
            {
                Write((ulong)(p.Column-previousColumn));if(p.Column!=previousColumn)previousPosition=0;
                Write((ulong)(p.Position-previousPosition));previousColumn=p.Column;previousPosition=p.Position;
            }
            _latest[id]=new(offset,positions.Length);
        }
        public void Save(){_saved=_undo.Count;_savedLength=_length;_savedLast=_last;}
        public void Rollback()
        {
            for(int i=_undo.Count-1;i>=_saved;i--){var (id,old)=_undo[i];if(old is {} entry)_latest[id]=entry;else _latest.Remove(id);}
            _undo.RemoveRange(_saved,_undo.Count-_saved);_length=_savedLength;_last=_savedLast;_saved=-1;
        }
        public SortedDictionary<long,List<FtsPosition>> Materialize()
        {
            SortedDictionary<long,List<FtsPosition>> rows=[];
            foreach(var (id,entry) in _latest)
            {
                int at=entry.Offset,column=0,position=0;var list=new List<FtsPosition>(entry.Count);
                for(int i=0;i<entry.Count;i++){int dc=(int)Read(ref at);if(dc!=0)position=0;column+=dc;position+=(int)Read(ref at);list.Add(new(column,position));}
                rows[id]=list;
            }
            return rows;
        }
    }
    private static readonly FtsPosition[] Positions=[new(0,1),new(0,3),new(1,0),new(1,2)];
    private static long Checksum(SortedDictionary<long,List<FtsPosition>> rows)
    {long sum=0;foreach(var (id,positions) in rows){sum=unchecked(sum*31+id);foreach(var p in positions)sum=unchecked(sum*31+p.Column*17+p.Position);}return sum;}
    [TestCase(false),TestCase(true)]
    public void PackedPendingPreservesReplacementTombstonesChargeAndRollback(bool ownedInput)
    {
        IPending graph=new Graph(),packed=new Packed();
        foreach(var index in new[]{graph,packed})
        {
            foreach(long id in new[]{long.MaxValue,0,-1,long.MinValue,8,2,8})Apply(index,id,ownedInput,false);
            long charge=index.Charge;index.Save();Apply(index,8,ownedInput,true);Apply(index,99,ownedInput,false);index.Rollback();
            Assert.That(index.Charge,Is.EqualTo(charge));Apply(index,2,ownedInput,true);
        }
        Assert.That(Checksum(packed.Materialize()),Is.EqualTo(Checksum(graph.Materialize())));
        Assert.That(packed.Materialize()[2],Is.Empty);
    }
    private static void Apply(IPending index,long id,bool ownedInput,bool delete)
    {
        ReadOnlySpan<FtsPosition> value=delete?[]:Positions;
        if(ownedInput)index.Set(id,Own(value));else index.SetSpan(id,value);
    }
    private static List<FtsPosition> Own(ReadOnlySpan<FtsPosition> value)
    {var result=new List<FtsPosition>(value.Length);foreach(var position in value)result.Add(position);return result;}
    [Test,Explicit("Serial pending-posting feasibility experiment, separate from SQL/native acceptance")]
    public void MeasureAppendUndoAndExistingFlushBoundary()
    {
        string output=Environment.GetEnvironmentVariable("PUMADB_M16_PENDING_OUTPUT")??throw new InvalidOperationException("Set output path");
        Assert.That(File.Exists(output),Is.False);List<object> measurements=[];
        foreach(string order in new[]{"ascending","permuted","reused"})foreach(bool ownedInput in new[]{true,false})
        for(int repeat=0;repeat<4;repeat++)
        {
            long? expected=null;
            foreach(bool compact in repeat%2==0?new[]{false,true}:new[]{true,false})
            {
                long allocated=GC.GetAllocatedBytesForCurrentThread(),start=Stopwatch.GetTimestamp();IPending index=compact?new Packed():new Graph();
                for(int i=0;i<8192;i++){long id=order=="ascending"?i:order=="permuted"?(i*4051)%8192-4096:i%1024;Apply(index,id,ownedInput,i%19==0);}
                double append=Stopwatch.GetElapsedTime(start).TotalMilliseconds;long appendBytes=GC.GetAllocatedBytesForCurrentThread()-allocated;
                long undoStart=Stopwatch.GetTimestamp();index.Save();for(int i=0;i<512;i++)Apply(index,i,ownedInput,i%7==0);index.Rollback();
                double undo=Stopwatch.GetElapsedTime(undoStart).TotalMilliseconds;long flushStart=Stopwatch.GetTimestamp();var materialized=index.Materialize();
                double flush=Stopwatch.GetElapsedTime(flushStart).TotalMilliseconds,total=Stopwatch.GetElapsedTime(start).TotalMilliseconds;
                long bytes=GC.GetAllocatedBytesForCurrentThread()-allocated,checksum=Checksum(materialized);expected??=checksum;Assert.That(checksum,Is.EqualTo(expected));
                if(repeat>0)measurements.Add(new{order,ownedInput,repeat,compact,appendMs=append,undoMs=undo,materializeMs=flush,totalMs=total,appendAllocatedBytes=appendBytes,allocatedBytes=bytes,logicalCharge=index.Charge,capacity=index is Packed p?p.Capacity:0,checksum});
            }
        }
        File.WriteAllText(output,JsonSerializer.Serialize(new{kind="m16-pending-prototype",method="One term, 8192 writes/four positions, ascending/permuted/reused IDs, tombstones, 512 savepoint writes/rollback. One warmup and three reversed pairs. ownedInput=true models current tokenizer-owned List boundary; false is an aspirational span producer. Production graph is consumed directly by flush; prototype must materialize for current consumers. Charges are logical estimates, separate from actual allocations/capacity. Not a native or whole-engine slowdown result; no production integration.",measurements},new JsonSerializerOptions{WriteIndented=true})+"\n");
    }
}
