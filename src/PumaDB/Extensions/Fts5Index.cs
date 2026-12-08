using System.Buffers;
using System.Buffers.Binary;
using PumaDB.Core;
using PumaDB.Values;
namespace PumaDB.Extensions;

internal static partial class Fts5Index
{
    internal sealed record Segment(int Level,int Id,int First,int Last,ulong Origin1=0,ulong Origin2=0,int Tombstones=0,ulong Deleted=0,ulong Entries=0);
    internal sealed record Structure(uint Cookie,bool V2,ulong Writes,List<Segment> Segments,int[]? Merges=null);
    private static SqlValue I(long value)=>SqlValue.FromInteger(value);
    private static string ErrorTableName(string table)
    {
        string name=PumaDB.Sql.SqlText.UnquoteIdentifier(PumaDB.Sql.SqlTokenizer.Tokenize(table).Last(t=>t.Text.Length!=0).Text);
        return name[..^5]; // The qualified name identifies the actual _data table.
    }
    internal static EngineException CorruptBlob(string table,long id)=>new(ResultCode.CorruptVtab,
        "fts5: corruption found reading blob "+id+" from table \""+ErrorTableName(table)+"\"");
    internal static EngineException CorruptPage(string table,int page,int segment)=>new(ResultCode.CorruptVtab,
        "fts5: corruption on page "+page+", segment "+segment+", table \""+ErrorTableName(table)+"\"");
    internal static EngineException CorruptIndex(string table)=>new(ResultCode.CorruptVtab,
        "fts5: corruption in table \""+ErrorTableName(table)+"\"");
    private static Structure ReadStructure(ShadowStore sql,Func<string,string> table)
    {
        WorkDiagnostics.Count(WorkCounter.FtsStructureReads);
        sql.FtsDataReads++;
        var row=sql.Scalar("SELECT block FROM "+table("data")+" WHERE rowid=10")??throw FtsVarint.Corrupt();return DecodeStructure(row.Bytes);
    }
    internal static Structure DecodeStructure(ReadOnlySpan<byte> bytes)
    {
        if(bytes.Length<7)throw FtsVarint.Corrupt();
        uint cookie=BinaryPrimitives.ReadUInt32BigEndian(bytes);int at=4;bool v2=bytes[4..].StartsWith((ReadOnlySpan<byte>)[255,0,0,1]);if(v2)at+=4;
        int levels=FtsVarint.Int(bytes,ref at,true),count=FtsVarint.Int(bytes,ref at,true);ulong writes=FtsVarint.Read(bytes,ref at,true);if(levels>64 || count>2000)throw FtsVarint.Corrupt();List<Segment> segments=[];HashSet<int> ids=[];int[] merges=new int[levels];
        for(int level=0;level<levels;level++)
        {
            int merge=FtsVarint.Int(bytes,ref at,true),n=FtsVarint.Int(bytes,ref at,true);if(n<merge || n>count-segments.Count)throw FtsVarint.Corrupt();merges[level]=merge;
            for(int i=0;i<n;i++)
            {
                int id=FtsVarint.Int(bytes,ref at,true),first=FtsVarint.Int(bytes,ref at,true),last=FtsVarint.Int(bytes,ref at,true);ulong o1=0,o2=0,deleted=0,entries=0;int tombstones=0;
                if(v2){o1=FtsVarint.Read(bytes,ref at,true);o2=FtsVarint.Read(bytes,ref at,true);tombstones=FtsVarint.Int(bytes,ref at,true);deleted=FtsVarint.Read(bytes,ref at,true);entries=FtsVarint.Read(bytes,ref at,true);}
                if(id<=0 || id>65535 || !ids.Add(id) || first<0 || last<first || last>0x7fffff00)throw FtsVarint.Corrupt();segments.Add(new(level,id,first,last,o1,o2,tombstones,deleted,entries));
            }
        }
        if(segments.Count!=count || at!=bytes.Length)throw FtsVarint.Corrupt();return new(cookie,v2,writes,segments,merges);
    }
    internal static FtsIndex Load(ShadowStore sql,Func<string,string> table,FtsConfig config,bool integrity=false,bool vocabularyRows=false,bool secureFormat=false)
    {
        var structure=ReadStructure(sql,table);var result=new FtsIndex();
        if(integrity)
        {
            var source=new ReadSource(sql,table,cache:false);
            foreach(var row in sql.Read("SELECT segid,term,pgno FROM "+table("idx")))
            {
                var segment=structure.Segments.FirstOrDefault(s=>s.Id==row[0].ToInteger());long page=row[2].ToInteger()>>1;
                if(segment is null || row[1].Type!=StorageClass.Blob || page<1)throw FtsVarint.Corrupt();
                // fts5TrimSegments leaves obsolete %_idx entries behind while
                // moving pgnoFirst. Native integrity checking skips these too.
                if(segment.First==0 || page<segment.First)continue;
                if(page>segment.Last)throw FtsVarint.Corrupt();
                sql.FtsDataReads++;
                long id=((long)segment.Id<<37)+page;
                var data=sql.One("SELECT block FROM "+table("data")+" WHERE rowid=?1",I(id))??throw CorruptBlob(table("data"),id);var bytes=data[0].Bytes;
                // fts5IndexIntegrityCheckSegment retains the empty page-one
                // split entry after secure deletion, and only in format 5.
                if(secureFormat && page==1 && row[1].ByteLength==0 && bytes.SequenceEqual((ReadOnlySpan<byte>)[0,0,0,4]))continue;
                if(bytes.Length<5)throw CorruptBlob(table("data"),id);
                int footer=BinaryPrimitives.ReadUInt16BigEndian(bytes[2..]);
                if(footer<4 || footer>=bytes.Length)throw CorruptBlob(table("data"),id);
                int at=footer,offset=FtsVarint.Int(bytes,ref at,true);
                // fts5IndexIntegrityCheckSegment reports these split/leaf
                // mismatches through FTS5_CORRUPT_ROWID, including the blob id.
                if(offset<4 || offset>=footer || BinaryPrimitives.ReadUInt16BigEndian(bytes)>=offset)
                    throw CorruptBlob(table("data"),id);
                at=offset;int length=FtsVarint.Int(bytes[..footer],ref at,true);
                if(length<1 || length>footer-at || row[1].Bytes.SequenceCompareTo(bytes.Slice(at,length))>0)
                    throw CorruptBlob(table("data"),id);
                if((row[2].ToInteger()&1)!=0)CheckDoclistIntegrity(source,segment,(int)page,secureFormat);
            }
        }
        foreach(var segment in structure.Segments.OrderByDescending(s=>s.Level))
        {
            if(segment.First==0)continue;HashSet<long> removed=ReadTombstones(sql,table,segment,integrity);
            byte[]? term=null;byte[] lastTerm=[];var doclist=new ArrayBufferWriter<byte>();HashSet<int> literals=[];
            void Finish()
            {
                if(term is null)return;if(term.Length<2 || term[0]<'0' || term[0]>'0'+config.Prefix.Length)throw FtsVarint.Corrupt();var key=new FtsKey(0,term[0]-'0',FtsIndex.Key(term.AsSpan(1)));
                var bytes=doclist.WrittenSpan;int at=0;long id=0;bool first=true;
                while(at<bytes.Length)
                {
                    bool literal=first || literals.Contains(at);ulong value=FtsVarint.Read(bytes,ref at,true);long next=literal?unchecked((long)value):unchecked(id+(long)value);if(!first && next<=id)throw FtsVarint.Corrupt();id=next;first=false;
                    List<FtsPosition> positions=[];
                    if(config.Detail=="none")
                    {
                        // A zero literal rowid at the next leaf's first-row
                        // boundary is a document, not this row's delete flag.
                        bool deleted=false;if(at<bytes.Length && bytes[at]==0 && !literals.Contains(at)){at++;deleted=true;if(at<bytes.Length && bytes[at]==0 && !literals.Contains(at)){at++;deleted=false;}}
                        if(!deleted)positions.Add(new(0,0));
                    }
                    else
                    {
                        ulong size=FtsVarint.Read(bytes,ref at,true)>>1;if(size>(ulong)(bytes.Length-at))throw FtsVarint.Corrupt();int end=at+(int)size,col=0,pos=0;
                        if(size>=1024*1024)positions=new(CountLargePositions(bytes[at..end],config.Detail));
                        while(at<end)
                        {
                            int n=FtsVarint.Int(bytes[..end],ref at,true);
                            if(config.Detail=="column"){if(n<2 || n-2>int.MaxValue-col)throw FtsVarint.Corrupt();col+=n-2;positions.Add(new(col,0));}
                            else if(n==1){int c=FtsVarint.Int(bytes[..end],ref at,true);if(c<=col)throw FtsVarint.Corrupt();col=c;pos=0;}
                            else{if(n<2 || n-2>int.MaxValue-pos)throw FtsVarint.Corrupt();pos+=n-2;positions.Add(new(col,pos));}
                            if(!vocabularyRows && col>=config.Columns.Length)throw FtsVarint.Corrupt();
                        }
                    }
                    if(!removed.Contains(id))result.Set(key,id,positions);
                }
                doclist.Clear();literals.Clear();
            }
            void Append(ReadOnlySpan<byte> bytes,int start,int end,int firstRow)
            {if(term is null || end<=start)return;if(firstRow>=start && firstRow<end)literals.Add(doclist.WrittenCount+firstRow-start);FtsVarint.Put(doclist,bytes[start..end]);}
            long expected=segment.First;
            foreach(var row in sql.Read("SELECT rowid,block FROM "+table("data")+" WHERE rowid>=?1 AND rowid<=?2 ORDER BY rowid",I(((long)segment.Id<<37)+segment.First),I(((long)segment.Id<<37)+segment.Last)))
            {
                sql.FtsDataReads++;
                long id=((long)segment.Id<<37)+expected++;
                if(row[0].Integer!=id)throw CorruptBlob(table("data"),id);var bytes=row[1].Bytes;if(bytes.Length<4 || bytes.Length>65536)throw CorruptBlob(table("data"),id);
                int firstRow=BinaryPrimitives.ReadUInt16BigEndian(bytes),footer=BinaryPrimitives.ReadUInt16BigEndian(bytes[2..]);if(footer<4 || footer>bytes.Length)throw CorruptBlob(table("data"),id);
                // fts5IndexIntegrityCheckSegment identifies a bad rowid
                // offset by leaf page and segment, not as metadata damage.
                if(firstRow!=0 && (firstRow<4 || firstRow>=footer))throw CorruptPage(table("data"),(int)(expected-1),segment.Id);
                List<int> offsets=[];int at=footer,offset=0;while(at<bytes.Length){int delta=FtsVarint.Int(bytes,ref at,true);if(delta==0 || delta>footer-offset)throw FtsVarint.Corrupt();offset+=delta;if(offset<4 || offset>=footer)throw FtsVarint.Corrupt();offsets.Add(offset);}
                Append(bytes,4,offsets.Count==0?footer:offsets[0],firstRow);
                byte[] previous=[];
                for(int t=0;t<offsets.Count;t++)
                {
                    Finish();at=offsets[t];int end=t+1<offsets.Count?offsets[t+1]:footer;int prefix=t==0?0:FtsVarint.Int(bytes[..end],ref at,true),suffix=FtsVarint.Int(bytes[..end],ref at,true);
                    if(prefix>previous.Length || suffix==0 || suffix>end-at)throw FtsVarint.Corrupt();term=new byte[prefix+suffix];previous.AsSpan(0,prefix).CopyTo(term);bytes.Slice(at,suffix).CopyTo(term.AsSpan(prefix));at+=suffix;
                    if(lastTerm.Length>0 && lastTerm.AsSpan().SequenceCompareTo(term)>=0)throw FtsVarint.Corrupt();lastTerm=term;previous=term;Append(bytes,at,end,0);
                }
            }
            if(expected!=segment.Last+1)throw CorruptBlob(table("data"),((long)segment.Id<<37)+expected);Finish();
        }
        return result;
    }
    private static int CountLargePositions(ReadOnlySpan<byte> bytes,string detail)
    {
        // The encoded length is not a safe allocation count: column markers
        // and multi-byte deltas do not each represent a position. Count large
        // lists once so decoding never doubles a multi-gigabyte array.
        int at=0,count=0;
        while(at<bytes.Length)
        {
            int n=FtsVarint.Int(bytes,ref at,true);
            if(detail=="full" && n==1)_=FtsVarint.Int(bytes,ref at,true);
            else count++;
        }
        return count;
    }
    internal static void Initialize(ShadowStore sql,Func<string,string> table,bool v2)
    {sql.Write("INSERT INTO "+table("data")+" VALUES(1,x'')");WriteStructure(sql,table,new(0,v2,0,[]));}
    internal static void Reset(ShadowStore sql,Func<string,string> table,bool v2)
    {
        // sqlite3Fts5IndexReinit replaces even a missing/corrupt structure.
        // Rebuild must not decode the index it is supposed to recover.
        sql.Write("DELETE FROM "+table("data"));sql.Write("DELETE FROM "+table("idx"));
        Initialize(sql,table,v2);
    }
    internal static void ConfigChanged(ShadowStore sql,Func<string,string> table,Api.Database database,string schema,string name)
    {
        // sqlite3Fts5IndexSetCookie changes just the four-byte prefix. A SQL
        // REPLACE rewrites the full structure and invents an extra row change.
        using var blob=database.OpenBlob(name+"_data","block",10,true,schema);
        // The native setter ignores sqlite3_blob_write's short-blob error.
        // This permits changing pgsz before rebuilding an empty/corrupt index.
        if(blob.Length>=4)
        {
            // Read only the prefix that changes. Loading the complete block
            // through SQL adds a second seek, ownership copy and data read.
            Span<byte> cookie=stackalloc byte[4];blob.Read(0,cookie);
            BinaryPrimitives.WriteUInt32BigEndian(cookie,unchecked(BinaryPrimitives.ReadUInt32BigEndian(cookie)+1));
            blob.Write(0,cookie);
        }
    }
    internal static int SegmentCount(ShadowStore sql,Func<string,string> table)=>ReadStructure(sql,table).Segments.Count;
    private static void WriteStructure(ShadowStore sql,Func<string,string> table,Structure structure)
    {
        var b=new ArrayBufferWriter<byte>();Span<byte> header=stackalloc byte[4];BinaryPrimitives.WriteUInt32BigEndian(header,structure.Cookie);FtsVarint.Put(b,header);if(structure.V2)FtsVarint.Put(b,[255,0,0,1]);
        int levels=Math.Max(structure.Merges?.Length??0,structure.Segments.Count==0?0:structure.Segments.Max(s=>s.Level)+1);FtsVarint.Write(b,(uint)levels,true);FtsVarint.Write(b,(uint)structure.Segments.Count,true);FtsVarint.Write(b,structure.Writes,true);
        for(int level=0;level<levels;level++)
        {
            var segments=structure.Segments.Where(s=>s.Level==level).ToArray();FtsVarint.Write(b,(uint)(level<(structure.Merges?.Length??0)?structure.Merges![level]:0),true);FtsVarint.Write(b,(uint)segments.Length,true);
            foreach(var segment in segments)
            {
                FtsVarint.Write(b,(uint)segment.Id,true);FtsVarint.Write(b,(uint)segment.First,true);FtsVarint.Write(b,(uint)segment.Last,true);
                if(structure.V2){FtsVarint.Write(b,segment.Origin1,true);FtsVarint.Write(b,segment.Origin2,true);FtsVarint.Write(b,(uint)segment.Tombstones,true);FtsVarint.Write(b,segment.Deleted,true);FtsVarint.Write(b,segment.Entries,true);}
            }
        }
        sql.Write("INSERT OR REPLACE INTO "+table("data")+" VALUES(10,?1)",SqlValue.FromBlob(b.WrittenSpan));
    }
    internal static int Save(ShadowStore sql,Func<string,string> table,FtsIndex index,FtsConfig config,bool replace,int pageSize=4050,long contentlessEntries=-1)
    {
        var structure=ReadStructure(sql,table);
        int pages=Save(sql,table,index,config,ref structure,replace,pageSize,contentlessEntries);
        WriteStructure(sql,table,structure);return pages;
    }
    private static int Save(ShadowStore sql,Func<string,string> table,FtsIndex index,FtsConfig config,ref Structure structure,bool replace,int pageSize,long contentlessEntries,bool mayReplace=true)
    {
        int doclistPageSize=pageSize;pageSize=Math.Clamp(pageSize,32,65000);
        ulong origin=NextOrigin(structure);
        if(replace){sql.Write("DELETE FROM "+table("data")+" WHERE id>10");sql.Write("DELETE FROM "+table("idx"));structure=structure with{Segments=[],Merges=null};}
        if(index.Terms.Count==0)return 0;
        int segid=1;var used=structure.Segments.Select(s=>s.Id).ToHashSet();while(used.Contains(segid))segid++;if(segid>65535)throw FtsConfig.Error("too many fts segments");
        int pgno=0;HashSet<long> entries=[];
        var doclistIndex=new DoclistWriter(sql,table,segid,doclistPageSize);
        var page=new ArrayBufferWriter<byte>();var encoded=new ArrayBufferWriter<byte>();var directory=new ArrayBufferWriter<byte>();int termCount=0,lastOffset=0;byte[] previousTerm=[];ReadOnlyMemory<byte> firstTerm=default;int firstRow=0;
        FtsVarint.Put(page,[0,0,0,0]);
        // fts5WriteAppendTerm/Rowid/PoslistData: charge the actual footer,
        // and finish the varint crossing a leaf boundary. Reserving a worst-
        // case row and three bytes per term wastes most of a small leaf.
        int PageLimit()=>pageSize-directory.WrittenCount;
        void WritePage()
        {
            if(page.WrittenCount==4)return;
            doclistIndex.Leaf(termCount==0,firstRow==0);
            int footer=page.WrittenCount;
            byte[] bytes=new byte[footer+directory.WrittenCount];page.WrittenSpan.CopyTo(bytes);directory.WrittenSpan.CopyTo(bytes.AsSpan(footer));
            BinaryPrimitives.WriteUInt16BigEndian(bytes,(ushort)firstRow);BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(2),(ushort)footer);
            sql.Write("INSERT INTO "+table("data")+" VALUES(?1,?2)",I(((long)segid<<37)+ ++pgno),SqlValue.FromOwnedBytes(StorageClass.Blob,bytes));
            if(termCount>0)doclistIndex.SplitKey(pgno,pgno==1?default:firstTerm);
            page.ResetWrittenCount();FtsVarint.Put(page,[0,0,0,0]);directory.ResetWrittenCount();termCount=0;lastOffset=0;firstTerm=default;firstRow=0;
        }
        foreach(var item in index.Terms.Where(t=>t.Value.Count>0 && (!config.ContentlessDelete || t.Value.Any(d=>d.Value.Count>0))).OrderBy(t=>t.Key.Index).ThenBy(t=>t.Key.Term,StringComparer.Ordinal))
        {
            byte[] term=[(byte)('0'+item.Key.Index),..FtsIndex.Bytes(item.Key.Term)];
            if(page.WrittenCount>4 && page.WrittenCount+term.Length+2>=PageLimit())WritePage();
            doclistIndex.Term(pgno+1);
            int prefix=0;if(termCount>0){while(prefix<Math.Min(term.Length,previousTerm.Length) && term[prefix]==previousTerm[prefix])prefix++;}
            FtsVarint.Write(directory,(uint)(page.WrittenCount-lastOffset),true);lastOffset=page.WrittenCount;
            if(termCount++>0)FtsVarint.Write(page,(uint)prefix,true);else firstTerm=SplitTerm(previousTerm,term);
            FtsVarint.Write(page,(uint)(term.Length-prefix),true);FtsVarint.Put(page,term.AsSpan(prefix));previousTerm=term;
            long previous=0;bool firstDoc=true;
            foreach(var (id,positions) in item.Value)
            {
                // Contentless deletion is represented by origin tombstones.
                // An empty pending entry only cancels an unflushed insertion.
                if(config.ContentlessDelete && positions.Count==0)continue;
                encoded.ResetWrittenCount();
                if(config.Detail!="none")
                {
                    int col=0,pos=0;
                    if(config.Detail=="column"){foreach(var p in positions){FtsVarint.Write(encoded,(uint)(p.Column-col+2),true);col=p.Column;}}
                    else foreach(var p in positions){if(p.Column!=col){FtsVarint.Write(encoded,1,true);FtsVarint.Write(encoded,(uint)p.Column,true);col=p.Column;pos=0;}FtsVarint.Write(encoded,(uint)(p.Position-pos+2),true);pos=p.Position;}
                }
                if(page.WrittenCount>=PageLimit())WritePage();
                bool literal=firstDoc || firstRow==0 && termCount==0;if(firstRow==0 && termCount==0){firstRow=page.WrittenCount;doclistIndex.Row(pgno+1,id);}
                FtsVarint.Write(page,unchecked((ulong)(literal?id:id-previous)),true);firstDoc=false;previous=id;
                if(positions.Count>0 && config.ContentlessDelete && contentlessEntries<0)entries.Add(id);
                // Ordinary inserts have no older posting to suppress. Native
                // fts5HashWrite emits delete markers only after a deletion;
                // unconditional markers triple detail=none rowid storage.
                bool deleted=positions.Count==0 || mayReplace && !replace && !config.ContentlessDelete;
                if(config.Detail=="none"){if(deleted){FtsVarint.Write(page,0,true);if(positions.Count>0)FtsVarint.Write(page,0,true);}}
                else
                {
                    FtsVarint.Write(page,(uint)(encoded.WrittenCount*2+(deleted?1:0)),true);
                    int at=0;while(at<encoded.WrittenCount)
                    {
                        int available=PageLimit()-page.WrittenCount;if(available<=0){WritePage();continue;}
                        int n=Math.Min(available,encoded.WrittenCount-at);
                        while(at+n<encoded.WrittenCount && (encoded.WrittenSpan[at+n-1]&0x80)!=0)n++;
                        FtsVarint.Put(page,encoded.WrittenSpan.Slice(at,n));at+=n;if(page.WrittenCount>=PageLimit())WritePage();
                    }
                }
            }
        }
        WritePage();doclistIndex.Complete();
        if(pgno>0)
        {
            // A compacted segment retains every old document origin. Rewriting
            // docsize origins would turn each commit into an O(document-count) write.
            structure.Segments.Add(new(0,segid,1,pgno,replace?1:origin,origin,0,0,(ulong)(contentlessEntries>=0?contentlessEntries:entries.Count)));
        }
        return pgno;
    }
    // fts5WriteAppendTerm: retain the previous segment term across leaves and
    // store only the shortest prefix greater than it. A resumed merge with no
    // previous term uses the complete key, as SQLite does.
    private static ReadOnlyMemory<byte> SplitTerm(ReadOnlySpan<byte> previous,byte[] term)
    {
        if(previous.IsEmpty)return term;
        int prefix=0;while(prefix<Math.Min(previous.Length,term.Length) && previous[prefix]==term[prefix])prefix++;
        return prefix+1<term.Length?term.AsMemory(0,prefix+1):term;
    }
}
