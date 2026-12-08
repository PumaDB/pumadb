using System.Buffers;
using System.Text;
using PumaDB.Core;
using PumaDB.Values;
namespace PumaDB.Extensions;

internal readonly record struct FtsPosition(int Column,int Position);
internal readonly record struct FtsKey(int Language,int Index,string Term);
// Terms use a one-to-one byte/string mapping: ordinal ordering is SQLite's UTF-8
// byte ordering, including custom tokenizer output that is not valid UTF-8.
internal sealed class FtsIndex
{
    internal readonly Dictionary<FtsKey,SortedDictionary<long,List<FtsPosition>>> Terms=[];
    internal readonly Dictionary<long,HashSet<FtsKey>> Documents=[];
    internal static string Key(ReadOnlySpan<byte> token)=>token.Length==1?SingleByteKeys.Values[token[0]]:Encoding.Latin1.GetString(token);
    private static class SingleByteKeys
    {
        // The native pending hash borrows the token bytes for lookup. Avoid
        // allocating the same one-byte key 150 million times in bigpl (and
        // for ordinary one-letter terms); arbitrary tokenizer bytes are valid.
        internal static readonly string[] Values=Enumerable.Range(0,256).Select(c=>new string((char)c,1)).ToArray();
    }
    internal static byte[] Bytes(string key)=>Encoding.Latin1.GetBytes(key);
    internal void Set(FtsKey key,long id,List<FtsPosition> positions)
    {
        if(!Terms.TryGetValue(key,out var docs))Terms[key]=docs=[];
        if(positions.Count==0){docs.Remove(id);if(docs.Count==0)Terms.Remove(key);if(Documents.TryGetValue(id,out var old)){old.Remove(key);if(old.Count==0)Documents.Remove(id);}}
        else{docs[id]=positions;if(!Documents.TryGetValue(id,out var keys))Documents[id]=keys=[];keys.Add(key);}
    }
    internal void Delete(long id){if(!Documents.Remove(id,out var keys))return;foreach(var key in keys){var docs=Terms[key];docs.Remove(id);if(docs.Count==0)Terms.Remove(key);}}
    internal void Add(FtsKey key,long id,FtsPosition position,bool preserveDuplicates=false)
    {
        if(!Terms.TryGetValue(key,out var docs))Terms[key]=docs=[];
        if(!docs.TryGetValue(id,out var positions)){docs[id]=positions=[];if(!Documents.TryGetValue(id,out var keys))Documents[id]=keys=[];keys.Add(key);}
        if(preserveDuplicates || positions.Count==0 || positions[^1]!=position)
        {
            if(positions.Count==positions.Capacity && positions.Count>=1024*1024)GrowLargePositions(positions);
            positions.Add(position);
        }
    }
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static void GrowLargePositions(List<FtsPosition> positions)
    {
        // Doubling the 150-million-position upstream fixture requires an
        // otherwise unused extra gigabyte plus the old array during copying.
        // Ordinary documents keep List's normal growth policy.
        positions.Capacity=checked(positions.Count+positions.Count/4);
    }
}
internal static class FtsVarint
{
    internal static EngineException Corrupt()=>new(ResultCode.CorruptVtab,"database disk image is malformed");
    internal static ulong Read(ReadOnlySpan<byte> bytes,ref int at,bool fts5=false)
    {
        if((uint)at>=(uint)bytes.Length)throw Corrupt();
        if(fts5){if(!SqliteVarint.TryRead(bytes[at..],out ulong result,out int n))throw Corrupt();at+=n;return result;}
        // sqlite3Fts3GetVarintU consumes at most ten bytes and truncates the
        // high bits of byte ten, including its continuation bit. Keep the
        // input bound: native callers rely on padded buffers instead.
        ulong value=0;for(int i=0;i<10;i++){if(at>=bytes.Length)throw Corrupt();byte b=bytes[at++];value|=(ulong)(b&127)<<(7*i);if(b<128)return value;}return value;
    }
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static int Int(ReadOnlySpan<byte> bytes,ref int at,bool fts5=false)
    {
        // Both native formats keep one-byte position/column deltas inline.
        // Isolate the bounded long decoder and its format-specific overflow
        // rule so ordinary postings do not pay a second call for every delta.
        if((uint)at<(uint)bytes.Length && bytes[at]<128)return bytes[at++];
        return IntLong(bytes,ref at,fts5);
    }
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static int IntLong(ReadOnlySpan<byte> bytes,ref int at,bool fts5)
    {
        ulong n=Read(bytes,ref at,fts5);
        // sqlite3Fts5GetVarint32 deliberately masks the long fallback to 31
        // bits. Keep this separate from the FTS3/4 little-endian decoder.
        return fts5?(int)(n&0x7fffffff):n>int.MaxValue?throw Corrupt():(int)n;
    }
    internal static void Write(ArrayBufferWriter<byte> b,ulong value,bool fts5=false)
    {
        // Position deltas and column markers usually use one byte in both
        // formats. Keep their append independent of the multi-byte encoder.
        if(value<128){b.GetSpan(1)[0]=(byte)value;b.Advance(1);return;}
        WriteLong(b,value,fts5);
    }
    private static void WriteLong(ArrayBufferWriter<byte> b,ulong value,bool fts5)
    {
        if(fts5){b.Advance(SqliteVarint.Write(b.GetSpan(9),value));return;}
        do{byte v=(byte)(value&127);value>>=7;b.GetSpan(1)[0]=(byte)(v|(value>0?128:0));b.Advance(1);}while(value>0);
    }
    internal static void Put(ArrayBufferWriter<byte> b,ReadOnlySpan<byte> value){value.CopyTo(b.GetSpan(value.Length));b.Advance(value.Length);}
    internal static byte[] Numbers(IEnumerable<long> values,bool fts5=false){var b=new ArrayBufferWriter<byte>();foreach(long n in values)Write(b,unchecked((ulong)n),fts5);return b.WrittenSpan.ToArray();}
}
internal static partial class Fts4Index
{
    internal static FtsIndex Load(ShadowStore sql,Func<string,string> table,int indexes,bool descending,bool integrity=false,Fts4Lookup? lookup=null,
        HashSet<(long Level,long Index)>? selectedSegments=null,bool preserveDeletes=false,IReadOnlyList<SqlValue[]>? directory=null)
    {
        var result=new FtsIndex();
        // Within each language/prefix index, higher levels are older. Later idx
        // entries replace earlier entries, including empty-position tombstones.
        foreach(var row in directory??ReadDirectory(sql,table))
        {
            if(selectedSegments is not null && !selectedSegments.Contains((row[0].ToInteger(),row[1].ToInteger())))continue;
            long level=row[0].ToInteger();if(level<0 || level/1024/indexes>int.MaxValue)throw FtsVarint.Corrupt();int language=(int)(level/1024/indexes),index=(int)(level/1024%indexes);
            if(lookup is {} selected && (selected.Language!=language || selected.Lookup.Index!=index))continue;
            long first=row[2].ToInteger(),last=row[3].ToInteger();
            if(first==0)Leaf(row[4].Bytes,language,index);
            else
            {
                if(first<0 || last<first)throw FtsVarint.Corrupt();
                if(lookup is {} wanted)
                {
                    (first,last)=LookupLeaves(sql,table,row,wanted.Lookup);
                }
                long expected=first;
                if(integrity)
                {
                    HashSet<long> visited=[];long leaf=first;
                    void Interior(ReadOnlySpan<byte> bytes,int expectedHeight=-1)
                    {
                        int at=0;int height=FtsVarint.Int(bytes,ref at);if(height<1 || height>64 || expectedHeight>=0 && height!=expectedHeight)throw FtsVarint.Corrupt();
                        ulong child=FtsVarint.Read(bytes,ref at);if(child==0 || child>long.MaxValue)throw FtsVarint.Corrupt();int children=1;byte[] previous=[];
                        while(at<bytes.Length){int prefix=children==1?0:FtsVarint.Int(bytes,ref at),suffix=FtsVarint.Int(bytes,ref at);if(prefix>previous.Length || suffix==0 || suffix>bytes.Length-at)throw FtsVarint.Corrupt();byte[] term=new byte[prefix+suffix];previous.AsSpan(0,prefix).CopyTo(term);bytes.Slice(at,suffix).CopyTo(term.AsSpan(prefix));if(previous.Length>0 && previous.AsSpan().SequenceCompareTo(term)>=0)throw FtsVarint.Corrupt();previous=term;at+=suffix;children++;}
                        for(int i=0;i<children;i++){long id=(long)child+i;if(id<=0 || !visited.Add(id))throw FtsVarint.Corrupt();if(height==1){if(id!=leaf++ || id>last)throw FtsVarint.Corrupt();}else{var block=sql.One("SELECT block FROM "+table("segments")+" WHERE blockid=?1",SqlValue.FromInteger(id))??throw FtsVarint.Corrupt();Interior(block[0].Bytes,height-1);}}
                    }
                    Interior(row[4].Bytes);if(leaf!=last+1)throw FtsVarint.Corrupt();
                }
                foreach(var block in sql.Read("SELECT blockid,block FROM "+table("segments")+" WHERE blockid>=?1 AND blockid<=?2 ORDER BY blockid",SqlValue.FromInteger(first),SqlValue.FromInteger(last)))
                {if(block[0].Integer!=expected++)throw FtsVarint.Corrupt();Leaf(block[1].Bytes,language,index);}if(expected!=last+1)throw FtsVarint.Corrupt();
            }
        }
        return result;
        void Leaf(ReadOnlySpan<byte> bytes,int language,int index)
        {
            int at=0;if(FtsVarint.Read(bytes,ref at)!=0)throw FtsVarint.Corrupt();byte[] previous=[];
            while(at<bytes.Length)
            {
                int prefix=previous.Length==0?0:FtsVarint.Int(bytes,ref at),suffix=FtsVarint.Int(bytes,ref at);
                if(prefix>previous.Length || suffix>bytes.Length-at || suffix==0)throw FtsVarint.Corrupt();byte[] term=new byte[prefix+suffix];previous.AsSpan(0,prefix).CopyTo(term);bytes.Slice(at,suffix).CopyTo(term.AsSpan(prefix));at+=suffix;
                if(previous.Length!=0 && previous.AsSpan().SequenceCompareTo(term)>=0)throw FtsVarint.Corrupt();previous=term;
                int size=FtsVarint.Int(bytes,ref at);if(size==0 || size>bytes.Length-at)throw FtsVarint.Corrupt();var doclist=bytes.Slice(at,size);at+=size;
                var key=new FtsKey(language,index,FtsIndex.Key(term));
                if(lookup is {} wanted && !wanted.Lookup.Includes(key))continue;
                // fts3SegReaderFirstDocid accepts a single zero byte as
                // rowid zero with an empty list in the node's zero padding.
                // Keep that exact empty/tombstone case without accepting
                // other truncated rowids, column numbers or position lists.
                if(size==1 && doclist[0]==0)
                {
                    if(preserveDeletes)
                    {if(!result.Terms.TryGetValue(key,out var docs))result.Terms[key]=docs=[];docs[0]=[];}
                    else result.Set(key,0,[]);
                    continue;
                }
                int p=0;long id=0;bool first=true;
                while(p<doclist.Length)
                {
                    ulong delta=FtsVarint.Read(doclist,ref p);long next=first?unchecked((long)delta):descending?unchecked(id-(long)delta):unchecked(id+(long)delta);
                    if(!first && (descending?next>=id:next<=id))throw FtsVarint.Corrupt();first=false;id=next;
                    List<FtsPosition> positions=[];int column=0,position=0;
                    while(true)
                    {
                        int markerAt=p;ulong n=FtsVarint.Read(doclist,ref p);int marker=doclist[markerAt];if(marker==0)break;
                        // Match the shared reader/fts4aux column bound before
                        // an empty position list can discard a corrupt marker.
                        if(marker==1){int c=FtsVarint.Int(doclist,ref p);if(c<=column || c>32767)throw FtsVarint.Corrupt();column=c;position=0;continue;}
                        // FTS3 tests the literal marker byte, not the decoded
                        // varint. Overlong encodings of 0/1 are negative
                        // position deltas, not delimiters or column changes.
                        if(n<2)throw FtsVarint.Corrupt();
                        if(n-2>(ulong)(int.MaxValue-position))throw FtsVarint.Corrupt();position+=(int)n-2;positions.Add(new(column,position));
                    }
                    if(preserveDeletes && positions.Count==0)
                    {
                        if(!result.Terms.TryGetValue(key,out var docs))result.Terms[key]=docs=[];
                        docs[id]=positions;
                    }
                    else result.Set(key,id,positions);
                }
            }
        }
    }
    internal static List<SqlValue[]> ReadDirectory(ShadowStore sql,Func<string,string> table)
        =>sql.Read("SELECT level,idx,start_block,leaves_end_block,root FROM "+table("segdir")+" ORDER BY level DESC,idx");
    internal static (long First,long Last) LookupLeaves(ShadowStore sql,Func<string,string> table,SqlValue[] row,Fts5Lookup lookup)
    {
        long lower=FindLeaf(sql,table,row[4].Bytes,FtsIndex.Bytes(lookup.Term)),upper=lower;
        if(lookup.Prefix)
        {
            byte[] bound=FtsIndex.Bytes(lookup.Term);int end=bound.Length-1;while(end>=0 && bound[end]==255)end--;
            if(end<0)upper=row[3].ToInteger();else{bound[end]++;upper=FindLeaf(sql,table,row[4].Bytes,bound.AsSpan(0,end+1));}
        }
        if(lower<row[2].ToInteger() || upper>row[3].ToInteger() || upper<lower)throw FtsVarint.Corrupt();
        return(lower,upper);
    }
    internal static long FindLeaf(ShadowStore sql,Func<string,string> table,ReadOnlySpan<byte> bytes,ReadOnlySpan<byte> target,int expectedHeight=-1)
    {
        int at=0,height=FtsVarint.Int(bytes,ref at);if(height<1 || height>64 || expectedHeight>=0 && height!=expectedHeight)throw FtsVarint.Corrupt();
        ulong id=FtsVarint.Read(bytes,ref at);if(id==0 || id>long.MaxValue)throw FtsVarint.Corrupt();byte[] previous=[];
        while(at<bytes.Length)
        {
            int prefix=previous.Length==0?0:FtsVarint.Int(bytes,ref at),suffix=FtsVarint.Int(bytes,ref at);
            if(prefix>previous.Length || suffix==0 || suffix>bytes.Length-at)throw FtsVarint.Corrupt();byte[] term=new byte[prefix+suffix];previous.AsSpan(0,prefix).CopyTo(term);bytes.Slice(at,suffix).CopyTo(term.AsSpan(prefix));at+=suffix;
            if(previous.Length>0 && previous.AsSpan().SequenceCompareTo(term)>=0)throw FtsVarint.Corrupt();previous=term;
            if(term.AsSpan().SequenceCompareTo(target)>0)break;if(++id>long.MaxValue)throw FtsVarint.Corrupt();
        }
        if(height==1)return (long)id;
        var block=sql.Scalar("SELECT block FROM "+table("segments")+" WHERE blockid=?1",SqlValue.FromInteger((long)id))??throw FtsVarint.Corrupt();
        return FindLeaf(sql,table,block.Bytes,target,height-1);
    }
    internal static long Save(ShadowStore sql,Func<string,string> table,FtsIndex index,int indexes,bool descending,bool replace=true,int levelOffset=0,int nodeSize=2048)
    {
        long writtenLeaves=0;
        if(replace){sql.Write("DELETE FROM "+table("segments"));sql.Write("DELETE FROM "+table("segdir"));}
        long blockId=replace?0:sql.One("SELECT coalesce(max(blockid),0) FROM "+table("segments"))![0].Integer;
        foreach(var group in index.Terms.Where(p=>p.Value.Count>0).GroupBy(p=>(p.Key.Language,p.Key.Index)).OrderBy(p=>p.Key))
        {
            long level=((long)group.Key.Language*indexes+group.Key.Index)*1024+levelOffset;
            bool? preserveDeletes=null;
            List<(byte[] First,byte[] Blob)> leaves=[];var leaf=new ArrayBufferWriter<byte>();FtsVarint.Write(leaf,0);byte[] previous=[],first=[];
            // One scratch doclist per language/prefix group, bounded by its
            // largest term. Only the written prefix enters an owned leaf.
            var docs=new ArrayBufferWriter<byte>();
            foreach(var item in group.OrderBy(p=>p.Key.Term,StringComparer.Ordinal))
            {
                byte[] term=FtsIndex.Bytes(item.Key.Term);docs.ResetWrittenCount();long id=0;bool initial=true;
                IEnumerable<KeyValuePair<long,List<FtsPosition>>> ordered=descending?item.Value.Reverse():item.Value;
                foreach(var row in ordered)
                {
                    if(row.Value.Count==0)
                    {
                        // A coalesced insert/delete need not publish a marker
                        // when this is the oldest segment of its index. Like
                        // FTS3_SEGMENT_IGNORE_EMPTY, never erase an older row.
                        preserveDeletes??=!replace && sql.Scalar("SELECT 1 FROM "+table("segdir")+
                            " WHERE level>=?1 AND level<?2 LIMIT 1",SqlValue.FromInteger(level/1024*1024),
                            SqlValue.FromInteger((level/1024+1)*1024)) is not null;
                        if(!preserveDeletes.Value)continue;
                    }
                    FtsVarint.Write(docs,unchecked((ulong)(initial?row.Key:descending?id-row.Key:row.Key-id)));id=row.Key;initial=false;int column=0,position=0;
                    // Tokenization and validated leaf decoding already retain
                    // column/position order, including colocated synonyms.
                    foreach(var pos in row.Value)
                    {if(pos.Column!=column){FtsVarint.Write(docs,1);FtsVarint.Write(docs,(uint)pos.Column);column=pos.Column;position=0;}FtsVarint.Write(docs,(uint)(pos.Position-position+2));position=pos.Position;}
                    FtsVarint.Write(docs,0);
                }
                if(docs.WrittenCount==0)continue;
                int common=0;
                while(common<Math.Min(term.Length,previous.Length) && term[common]==previous[common])common++;
                long required=VarintLength(common)+VarintLength(term.Length-common)+(long)term.Length-common+VarintLength(docs.WrittenCount)+docs.WrittenCount;
                if(previous.Length>0 && leaf.WrittenCount+required>nodeSize)
                {
                    leaves.Add((first,leaf.WrittenSpan.ToArray()));leaf.ResetWrittenCount();FtsVarint.Write(leaf,0);
                    first=term.AsSpan(0,common+1).ToArray();previous=[];common=0;
                }
                if(previous.Length==0){if(first.Length==0)first=term;FtsVarint.Write(leaf,(uint)term.Length);}
                else{FtsVarint.Write(leaf,(uint)common);FtsVarint.Write(leaf,(uint)(term.Length-common));}
                FtsVarint.Put(leaf,term.AsSpan(common));FtsVarint.Write(leaf,(uint)docs.WrittenCount);FtsVarint.Put(leaf,docs.WrittenSpan);previous=term;
            }
            if(previous.Length==0)continue;
            leaves.Add((first,leaf.WrittenSpan.ToArray()));byte[] root;long start=0,end=0;
            if(leaves.Count==1)root=leaves[0].Blob;
            else
            {
                start=blockId+1;foreach(var part in leaves)sql.Write("INSERT INTO "+table("segments")+" VALUES(?1,?2)",SqlValue.FromInteger(++blockId),SqlValue.FromBlob(part.Blob));end=blockId;
                var tree=new InteriorWriter(nodeSize);
                foreach(var part in leaves.Skip(1))tree.Add(part.First);
                root=tree.Finish(sql,"INSERT INTO "+table("segments")+" VALUES(?1,?2)",start,ref blockId);
            }
            long idx=replace?0:sql.One("SELECT coalesce(max(idx),-1)+1 FROM "+table("segdir")+" WHERE level=?1",SqlValue.FromInteger(level))![0].Integer;
            long leafBytes=leaves.Sum(l=>(long)l.Blob.Length);
            sql.Write("INSERT INTO "+table("segdir")+" VALUES(?1,?2,?3,?4,?5,?6)",SqlValue.FromInteger(level),SqlValue.FromInteger(idx),SqlValue.FromInteger(start),SqlValue.FromInteger(end),SqlValue.FromText((start==0?0:blockId)+" "+leafBytes),SqlValue.FromBlob(root));
            if(!replace)PromoteSegments(sql,table,level,leafBytes);
            writtenLeaves+=leaves.Count;
        }
        return writtenLeaves;
    }
}
