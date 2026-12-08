using System.Buffers.Binary;
using PumaDB.Core;
using PumaDB.Values;
using System.Runtime.CompilerServices;

namespace PumaDB.Extensions;

internal sealed partial class RtreeTable
{
    // A shadow scalar is owned. Never retain a PageReference span: another
    // shadow lookup can recycle it even before the current SQL row is yielded.
    private sealed record PackedNode(long Id,int Level,int Count,SqlValue Data);
    private sealed class CachedNode(long id,int level,PackedNode? packed,Node? decoded,long charge)
    {
        internal readonly long Id=id;
        internal int Level=level;
        internal PackedNode? Packed=packed;
        internal Node? Decoded=decoded;
        internal long Charge=charge;
        internal CachedNode? Previous,Next;
    }
    // The entry is its own LRU link. Packed snapshots remain independent;
    // cache movement needs neither another object nor LinkedList ownership checks.
    private sealed class ReadQueue
    {
        internal CachedNode? First,Last;
        internal void Clear(){First=Last=null;}
        internal void Remove(CachedNode node)
        {
            if(node.Previous is { } previous)previous.Next=node.Next;else First=node.Next;
            if(node.Next is { } next)next.Previous=node.Previous;else Last=node.Previous;
            node.Previous=node.Next=null;
        }
        internal void AddFirst(CachedNode node)
        {
            node.Next=First;if(First is { } first)first.Previous=node;else Last=node;
            First=node;
        }
    }
    private readonly Dictionary<long,CachedNode> _readNodes=[];
    private readonly ReadQueue _readLeaves=new(),_readBranches=new();
    private long _readBytes;
    // Keep the former 256 fully decoded nodes' conservative byte envelope.
    // This is independent of sorter/query memory and the pager cache_size,
    // as before. Zero/tiny pager caches do not change the RTREE byte allowance.
    private long ReadBudget=>256L*(192+_capacity*(64+16*_dimensions));
    private void ClearReadNodes(){_readNodes.Clear();_readLeaves.Clear();_readBranches.Clear();_readBytes=0;}
    private void RemoveReadNode(long id)
    {
        if(!_readNodes.Remove(id,out var entry))return;
        (entry.Level==0?_readLeaves:_readBranches).Remove(entry);_readBytes-=entry.Charge;
    }
    private CachedNode? FindReadNode(long id,int level)
    {
        if(!_readNodes.TryGetValue(id,out var entry))return null;
        if(level>=0 && level!=entry.Level)throw Corrupt();
        var list=entry.Level==0?_readLeaves:_readBranches;if(list.First!=entry){list.Remove(entry);list.AddFirst(entry);}
        WorkDiagnostics.Count(WorkCounter.RtreeCacheHits);return entry;
    }
    private void CacheNode(long id,int level,PackedNode? packed,Node? decoded)
    {
        long charge=192+(packed?.Data.ByteLength??0)+(decoded is null?0:80+decoded.Cells.Count*(64+16L*_dimensions)+
            (decoded.EncodedCells is { } encoded?24+8L*encoded.Length:0));
        long budget=ReadBudget;
        if(charge>budget){RemoveReadNode(id);return;}
        // Cache entries are private bookkeeping; packed read snapshots are
        // independent of exclusively borrowed mutation nodes. Reuse the entry and LRU link when writes
        // replace a snapshot instead of allocating/removing/re-adding both.
        _readNodes.TryGetValue(id,out var entry);
        if(entry is not null){(entry.Level==0?_readLeaves:_readBranches).Remove(entry);_readBytes-=entry.Charge;}
        while(_readBytes+charge>budget)
        {
            var victim=_readLeaves.Last??_readBranches.Last!;
            RemoveReadNode(victim.Id);WorkDiagnostics.Count(WorkCounter.RtreeCacheEvictions);
        }
        var list=level==0?_readLeaves:_readBranches;
        if(entry is null){entry=new CachedNode(id,level,packed,decoded,charge);_readNodes.Add(id,entry);}
        else
        {
            entry.Level=level;entry.Packed=packed;entry.Decoded=decoded;entry.Charge=charge;
        }
        list.AddFirst(entry);
        _readBytes+=charge;
        WorkDiagnostics.Count(WorkCounter.RtreeCacheAdmissions,charge);WorkDiagnostics.Maximum(WorkCounter.RtreeCachePeak,_readBytes);
    }
    private void CacheDecoded(Node node)
    {
        // Flush already owns these bytes. Retain the last image without a
        // second encoding pass or a per-write dictionary. This also avoids
        // wrappers for intermediate flushes of the same mutation node.
        PackedNode? packed=null;
        if(node.WrittenBytes is { } bytes)packed=new(node.Id,node.Level,node.Cells.Count,SqlValue.FromOwnedBytes(StorageClass.Blob,bytes));
        else
        {
            if(_readNodes.TryGetValue(node.Id,out var previous))
            {
                // Load borrowed a node for possible mutation. If no Flush
                // wrote it, the previously published decoded snapshot is still
                // authoritative; retain it without re-admitting identical owners.
                if(previous.Decoded is not null)return;
                packed=previous.Packed;
            }
            if(node.EncodedBytes is { } retained)
            {
                // A mutation can retain this decoded owner after its packed
                // entry is evicted. Re-admit that same buffer, charging it once,
                // even if a separate packed read was admitted in the meantime.
                packed=new(node.Id,node.Level,node.Cells.Count,SqlValue.FromOwnedBytes(StorageClass.Blob,retained));
            }
        }
        CacheNode(node.Id,node.Level,packed,node);
    }
    private PackedNode ReadPacked(long id,int level=-1)
    {
        var cached=FindReadNode(id,level);
        if(cached?.Packed is { } found)return found;
        SqlValue value;
        if(cached?.Decoded is { } decoded)
        {
            value=SqlValue.FromOwnedBytes(StorageClass.Blob,EncodeNode(decoded));level=decoded.Level;
        }
        else
        {
            try{value=_sql.ScalarModule(ShadowSql(ShadowStatement.Node),I(id))??throw Corrupt();}
            catch(EngineException e) when(e.Code==ResultCode.Error){throw Corrupt();}
        }
        if(value.Type!=StorageClass.Blob || value.ByteLength!=_nodeSize)throw Corrupt();
        var data=value.Bytes;WorkDiagnostics.Count(WorkCounter.RtreeNodeBytes,data.Length);
        int depth=BinaryPrimitives.ReadUInt16BigEndian(data),count=BinaryPrimitives.ReadUInt16BigEndian(data[2..]);
        if(count>_capacity || depth>40 || id==1 && level>=0 && level!=depth)throw Corrupt();
        if(id==1)level=depth;else if(level<0)level=ParentLevel(id);
        // Full validation remains mandatory, including unselected coordinates.
        for(int i=0,at=4;i<count;i++,at+=_cellSize)
            for(int d=0;d<2*_dimensions;d+=2)
            {
                double lo=Coordinate(data,at,d),hi=Coordinate(data,at,d+1);
                if(double.IsNaN(lo) || double.IsNaN(hi) || lo>hi)throw Corrupt();
            }
        var node=new PackedNode(id,level,count,value);CacheNode(id,level,node,cached?.Decoded);return node;
    }
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private double Coordinate(ReadOnlySpan<byte> data,int at,int dimension)
    {
        WorkDiagnostics.Count(WorkCounter.RtreeCoordinateReads);
        int bits=BinaryPrimitives.ReadInt32BigEndian(data[(at+8+dimension*4)..]);
        return _integer?(double)bits:BitConverter.Int32BitsToSingle(bits);
    }
    private Node DecodeNode(PackedNode packed)
    {
        var node=new Node(packed.Id,packed.Level);var bytes=packed.Data.Bytes;
        for(int i=0,at=4;i<packed.Count;i++,at+=_cellSize)
        {
            var coords=new double[2*_dimensions];for(int d=0;d<coords.Length;d++)coords[d]=Coordinate(bytes,at,d);
            WorkDiagnostics.Count(WorkCounter.RtreeCoordinateArrays);
            node.Cells.Add(new(BinaryPrimitives.ReadInt64BigEndian(bytes[at..]),coords,packed.Id));
        }
        return node;
    }
    private byte[] EncodeNode(Node node)
    {
        var bytes=new byte[_nodeSize];BinaryPrimitives.WriteUInt16BigEndian(bytes,(ushort)(node.Id==1?node.Level:0));
        BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(2),(ushort)node.Cells.Count);
        for(int i=0,at=4;i<node.Cells.Count;i++,at+=_cellSize)
        {
            var cell=node.Cells[i];BinaryPrimitives.WriteInt64BigEndian(bytes.AsSpan(at),cell.Id);
            for(int d=0;d<cell.Coordinates.Length;d++)BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(at+8+4*d),
                _integer?(int)cell.Coordinates[d]:BitConverter.SingleToInt32Bits((float)cell.Coordinates[d]));
        }
        return bytes;
    }
}
