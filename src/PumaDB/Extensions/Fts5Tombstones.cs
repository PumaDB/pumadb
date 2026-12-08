using System.Buffers.Binary;
using PumaDB.Core;
using PumaDB.Values;

namespace PumaDB.Extensions;

internal static partial class Fts5Index
{
    internal readonly record struct Deletion(long Origin,long Rowid);
    // SQLite fts5_index.c: sqlite3Fts5IndexGetOrigin(),
    // fts5IndexTombstoneAddToPage/Rebuild() and sqlite3Fts5IndexContentlessDelete().
    private static ulong NextOrigin(Structure structure)
    {
        ulong maximum=0;foreach(var segment in structure.Segments)maximum=Math.Max(maximum,segment.Origin2);
        if(maximum>=long.MaxValue)throw FtsVarint.Corrupt();return maximum+1;
    }
    internal static long NextOrigin(ShadowStore sql,Func<string,string> table)=>(long)NextOrigin(ReadStructure(sql,table));
    private static long TombstoneId(int segment,int page)=>((long)(segment+65536)<<37)+page;
    private static byte[] ReadTombstonePage(ShadowStore sql,Func<string,string> table,int segment,int page)
    {
        sql.FtsDataReads++;
        var row=sql.One("SELECT block FROM "+table("data")+" WHERE rowid=?1",I(TombstoneId(segment,page)))??throw FtsVarint.Corrupt();var bytes=row[0].Bytes;
        if(bytes.Length<8 || bytes[0] is not (4 or 8) || (bytes.Length-8)%bytes[0]!=0 || bytes[1]>1 || page!=0 && bytes[1]!=0)throw FtsVarint.Corrupt();
        return bytes.ToArray();
    }
    private static ulong ReadKey(ReadOnlySpan<byte> page,int slot)=>page[0]==4?BinaryPrimitives.ReadUInt32BigEndian(page[(8+slot*4)..]):BinaryPrimitives.ReadUInt64BigEndian(page[(8+slot*8)..]);
    private static HashSet<long> ReadTombstones(ShadowStore sql,Func<string,string> table,Segment segment,bool integrity)
    {
        CheckTombstoneBudget(segment);
        HashSet<long> result=[];
        for(int p=0;p<segment.Tombstones;p++)
        {
            byte[] page=ReadTombstonePage(sql,table,segment.Id,p);int slots=(page.Length-8)/page[0],count=0;
            if(page[1]!=0)result.Add(0);
            for(int slot=0;slot<slots;slot++)
            {
                ulong key=ReadKey(page,slot);if(key==0)continue;count++;
                bool unique=result.Add(unchecked((long)key));
                if(integrity)
                {
                    if(!unique || key%(uint)segment.Tombstones!=(uint)p)throw FtsVarint.Corrupt();
                    int probe=(int)(key/(uint)segment.Tombstones%(uint)slots);
                    for(int n=0;probe!=slot;n++,probe=(probe+1)%slots)if(n==slots || ReadKey(page,probe)==0)throw FtsVarint.Corrupt();
                }
            }
            if(integrity && count!=BinaryPrimitives.ReadUInt32BigEndian(page.AsSpan(4)))throw FtsVarint.Corrupt();
        }
        return result;
    }
    private static void CheckTombstoneBudget(Segment segment)
    {
        // Native allocates a pointer per tombstone page and rejects this
        // allocation at its maximum malloc extent. Reject the same corrupt
        // request before following arbitrary page numbers or allocating it.
        if(((long)segment.Tombstones+1)*IntPtr.Size+32>=0x7fffff00)
            throw new EngineException(ResultCode.NoMemory,"out of memory");
    }
    // False requests a key-width upgrade or a rehash. All arithmetic on rowids
    // is unsigned, including negative SQL rowids and Int64.MinValue.
    private static bool AddToPage(Span<byte> page,int pages,ulong rowid,bool force=false)
    {
        int keySize=page[0],slots=(page.Length-8)/keySize;
        if(keySize==4 && rowid>uint.MaxValue)return false;
        if(rowid==0){page[1]=1;return true;}
        uint count=BinaryPrimitives.ReadUInt32BigEndian(page[4..]);if(!force && count>=(uint)(slots/2))return false;
        if(slots==0)return false;
        BinaryPrimitives.WriteUInt32BigEndian(page[4..],unchecked(count+1));
        int slot=(int)(rowid/(uint)pages%(uint)slots);
        for(int n=0;n<slots;n++,slot=(slot+1)%slots)
        {
            ulong key=ReadKey(page,slot);if(key!=0)continue;
            if(keySize==4)BinaryPrimitives.WriteUInt32BigEndian(page[(8+slot*4)..],(uint)rowid);else BinaryPrimitives.WriteUInt64BigEndian(page[(8+slot*8)..],rowid);
            return true;
        }
        // Native bounds collision probing even when a corrupt count claims
        // a full page is sparse. It leaves that page for integrity checking.
        return true;
    }
    private sealed class TombstoneWriter(ShadowStore sql,Func<string,string> table)
    {
        private readonly Dictionary<(int Segment,int Page),byte[]> _pages=[];
        private readonly HashSet<(int Segment,int Page)> _dirty=[];
        internal byte[] Read(int segment,int page)
        {
            var key=(segment,page);if(!_pages.TryGetValue(key,out var bytes))_pages[key]=bytes=ReadTombstonePage(sql,table,segment,page);return bytes;
        }
        internal void Write(int segment,int page,byte[] bytes){var key=(segment,page);_pages[key]=bytes;_dirty.Add(key);}
        internal void Flush()
        {
            foreach(var key in _dirty.OrderBy(k=>k.Segment).ThenBy(k=>k.Page))sql.Write("INSERT OR REPLACE INTO "+table("data")+" VALUES(?1,?2)",I(TombstoneId(key.Segment,key.Page)),SqlValue.FromOwnedBytes(StorageClass.Blob,_pages[key]));
        }
    }
    private static int AddTombstone(TombstoneWriter writer,Segment segment,ulong rowid,int pageSize)
    {
        int selected=segment.Tombstones==0?-1:(int)(rowid%(uint)segment.Tombstones);
        byte[]? current=selected<0?null:writer.Read(segment.Id,selected);
        void Write(int page,byte[] bytes)=>writer.Write(segment.Id,page,bytes);
        if(current is not null && AddToPage(current,segment.Tombstones,rowid)){Write(selected,current);return segment.Tombstones;}
        int keySize=rowid>uint.MaxValue?8:current?[0]??4;
        int slotsPerPage=Math.Max(32,(pageSize-8)/keySize),pages=1,slots=32;
        if(segment.Tombstones==1 && BinaryPrimitives.ReadUInt32BigEndian(current!.AsSpan(4))<=(uint)(slotsPerPage/4))slots=Math.Max(32,(int)BinaryPrimitives.ReadUInt32BigEndian(current.AsSpan(4))*4);
        else if(segment.Tombstones!=0){pages=segment.Tombstones*2+1;slots=slotsPerPage;}
        byte[][] old=new byte[segment.Tombstones][];
        for(int p=0;p<old.Length;p++)old[p]=p==selected?current!:writer.Read(segment.Id,p);
        while(true)
        {
            if(pages>65535)throw new EngineException(ResultCode.Full,"too many fts tombstone pages");
            byte[][] output=new byte[pages][];for(int p=0;p<pages;p++){output[p]=new byte[8+slots*keySize];output[p][0]=(byte)keySize;}
            bool fits=true;
            foreach(byte[] input in old)
            {
                int n=(input.Length-8)/input[0];
                for(int slot=0;slot<n;slot++){ulong key=ReadKey(input,slot);if(key!=0 && !AddToPage(output[key%(uint)pages],pages,key)){fits=false;break;}}
                if(!fits)break;
            }
            if(fits)
            {
                if(old.Length>0)output[0][1]=old[0][1];AddToPage(output[rowid%(uint)pages],pages,rowid,true);
                for(int p=0;p<pages;p++)Write(p,output[p]);return pages;
            }
            pages=pages*2+1;slots=slotsPerPage;
        }
    }
    private static int ContentlessDelete(ShadowStore sql,Func<string,string> table,ref Structure structure,IReadOnlyList<Deletion> deletions,int pageSize)
    {
        if(!structure.V2)throw FtsVarint.Corrupt();var writer=new TombstoneWriter(sql,table);int work=0;
        // During a native incremental merge an origin can occur in both an
        // input segment and its output. Delete from both; count the row once.
        foreach(var (origin,rowid) in deletions)
        {
            if(origin<=0)throw FtsVarint.Corrupt();bool counted=false;
            for(int i=structure.Segments.Count-1;i>=0;i--)
            {
                var segment=structure.Segments[i];if((ulong)origin<segment.Origin1 || (ulong)origin>segment.Origin2)continue;
                int pages=AddTombstone(writer,segment,unchecked((ulong)rowid),pageSize);
                work++;
                structure.Segments[i]=segment with{Tombstones=pages,Deleted=segment.Deleted+(counted?0UL:1UL)};counted=true;
            }
        }
        writer.Flush();return work;
    }
}
