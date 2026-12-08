using System.Buffers;
using System.Buffers.Binary;
using PumaDB.Values;

namespace PumaDB.Extensions;

internal static partial class Fts5Index
{
    // Native fts5WriteAppendTerm/Rowid/PoslistData and optional doclist indexes.
    // Resume at a fresh leaf; a merge always pauses between terms.
    private sealed class MergeWriter(ShadowStore sql,Func<string,string> table,int segment,int lastPage,int pageSize,string detail)
    {
        private readonly ArrayBufferWriter<byte> _page=new();
        private readonly ArrayBufferWriter<byte> _directory=new();
        private readonly DoclistWriter _doclistIndex=new(sql,table,segment,pageSize);
        private int _termCount,_lastOffset;
        private byte[] _term=[],_pageTerm=[];
        private ReadOnlyMemory<byte> _firstTerm;
        private long _rowid;
        private bool _firstDoc;
        private int _firstRow;
        private readonly int _initialPage=lastPage;
        internal int LastPage{get;private set;}=lastPage;
        internal int Written=>LastPage-_initialPage;
        // Native charges the actual footer and allows the last row/position
        // varint to cross pgsz. Keep headroom for 16-bit leaf offsets.
        private int Limit=>Math.Clamp(pageSize,32,65000)-_directory.WrittenCount;
        private void Start(){if(_page.WrittenCount==0)FtsVarint.Put(_page,[0,0,0,0]);}
        internal void Append(byte[] term,SegmentCursor source,bool newTerm)
        {
            PumaDB.Core.WorkDiagnostics.Count(PumaDB.Core.WorkCounter.FtsMergedRows);
            Start();
            if(newTerm)
            {
                if(_page.WrittenCount>4 && _page.WrittenCount+term.Length+2>=Limit)Flush();
                _doclistIndex.Term(LastPage+1);
                int prefix=0;if(_termCount>0)while(prefix<Math.Min(term.Length,_pageTerm.Length) && term[prefix]==_pageTerm[prefix])prefix++;
                FtsVarint.Write(_directory,(uint)(_page.WrittenCount-_lastOffset),true);_lastOffset=_page.WrittenCount;
                if(_termCount++>0)FtsVarint.Write(_page,(uint)prefix,true);else _firstTerm=SplitTerm(_term,term);
                FtsVarint.Write(_page,(uint)(term.Length-prefix),true);FtsVarint.Put(_page,term.AsSpan(prefix));_term=term;_pageTerm=_term;_firstDoc=true;
            }
            var positions=source.Positions();
            if(_page.WrittenCount>=Limit)Flush();
            bool literal=_firstDoc || _firstRow==0 && _termCount==0;
            if(_firstRow==0 && _termCount==0){_firstRow=_page.WrittenCount;_doclistIndex.Row(LastPage+1,source.Rowid);}
            ulong delta=unchecked((ulong)(literal?source.Rowid:source.Rowid-_rowid));_rowid=source.Rowid;_firstDoc=false;
            if(detail=="none")
            {FtsVarint.Write(_page,delta,true);if(source.Delete){FtsVarint.Write(_page,0,true);if(source.Live)FtsVarint.Write(_page,0,true);}}
            else
            {
                ulong size=(ulong)positions.Length*2+(source.Delete?1UL:0);
                // Ordinary rowid deltas and short position lists need two
                // bytes. Reserve/advance the existing leaf once for that pair.
                if(delta<128 && size<128)
                {var header=_page.GetSpan(2);header[0]=(byte)delta;header[1]=(byte)size;_page.Advance(2);}
                else{FtsVarint.Write(_page,delta,true);FtsVarint.Write(_page,size,true);}
                int at=0;
                while(at<positions.Length)
                {
                    int available=Limit-_page.WrittenCount;
                    if(available<=0){Flush();continue;}
                    int n=Math.Min(available,positions.Length-at);
                    // SQLite fills through the varint containing the page
                    // boundary instead of leaving it on the following leaf.
                    while(at+n<positions.Length && (positions[at+n-1]&0x80)!=0)n++;
                    FtsVarint.Put(_page,positions.Slice(at,n));at+=n;
                    if(_page.WrittenCount>=Limit)Flush();
                }
            }
        }
        internal void Flush()
        {
            if(_page.WrittenCount<=4)return;int footer=_page.WrittenCount;
            _doclistIndex.Leaf(_termCount==0,_firstRow==0);
            var directory=_directory;
            byte[] bytes=new byte[footer+directory.WrittenCount];_page.WrittenSpan.CopyTo(bytes);directory.WrittenSpan.CopyTo(bytes.AsSpan(footer));
            BinaryPrimitives.WriteUInt16BigEndian(bytes,(ushort)_firstRow);BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(2),(ushort)footer);
            PumaDB.Core.WorkDiagnostics.Count(PumaDB.Core.WorkCounter.MergeOutputBytes,bytes.Length);
            sql.Write("INSERT INTO "+table("data")+" VALUES(?1,?2)",I(((long)segment<<37)+ ++LastPage),SqlValue.FromOwnedBytes(StorageClass.Blob,bytes));
            if(_termCount>0)_doclistIndex.SplitKey(LastPage,LastPage==1?default:_firstTerm);
            _page.ResetWrittenCount();FtsVarint.Put(_page,[0,0,0,0]);_directory.ResetWrittenCount();_termCount=0;_lastOffset=0;_pageTerm=[];_firstTerm=default;_firstRow=0;
        }
        internal void Finish(){Flush();_doclistIndex.Complete();}
    }
    private static Structure Levels(Structure structure,int count)
    {
        if(count>64)throw FtsVarint.Corrupt();
        if((structure.Merges?.Length??0)>=count)return structure;
        int[] merges=new int[count];structure.Merges?.CopyTo(merges,0);return structure with{Merges=merges};
    }
    private static void RemoveSegment(ShadowStore sql,Func<string,string> table,Segment segment)
    {
        long first=(long)segment.Id<<37;
        sql.Write("DELETE FROM "+table("data")+" WHERE id>=?1 AND id<=?2",I(first),I(first+(1L<<37)-1));
        first=TombstoneId(segment.Id,0);sql.Write("DELETE FROM "+table("data")+" WHERE id>=?1 AND id<=?2",I(first),I(first+(1L<<37)-1));
        sql.Write("DELETE FROM "+table("idx")+" WHERE segid=?1",I(segment.Id));
    }
    // fts5TrimSegments: replace the first remaining leaf with a complete term
    // header and its unchanged doclist. Old split keys below pgnoFirst may stay.
    private static Segment Trim(ShadowStore sql,Func<string,string> table,SegmentCursor cursor)
    {
        var segment=cursor.Segment;if(cursor.Eof)return segment with{First=0,Last=0};
        long id=((long)segment.Id<<37)+cursor.TermPage;
        sql.FtsDataReads++;
        var old=(sql.One("SELECT block FROM "+table("data")+" WHERE rowid=?1",I(id))??throw FtsVarint.Corrupt())[0].Bytes;
        int footer=BinaryPrimitives.ReadUInt16BigEndian(old[2..]);if(cursor.TermOffset>footer)throw FtsVarint.Corrupt();
        var page=new ArrayBufferWriter<byte>();FtsVarint.Put(page,[0,0,0,0]);FtsVarint.Write(page,(uint)cursor.Term.Length,true);FtsVarint.Put(page,cursor.Term);
        int shift=page.WrittenCount-cursor.TermOffset;FtsVarint.Put(page,old[cursor.TermOffset..footer]);int newFooter=page.WrittenCount;
        FtsVarint.Write(page,4,true);int at=footer,offset=0,previous=4;
        while(at<old.Length)
        {
            offset+=FtsVarint.Int(old,ref at,true);
            if(offset<=cursor.TermOffset)continue;
            int next=offset+shift;if(next<=previous || next>=newFooter)throw FtsVarint.Corrupt();FtsVarint.Write(page,(uint)(next-previous),true);previous=next;
        }
        byte[] bytes=page.WrittenSpan.ToArray();if(newFooter>ushort.MaxValue)throw FtsVarint.Corrupt();BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(2),(ushort)newFooter);
        sql.Write("DELETE FROM "+table("data")+" WHERE id>=?1 AND id<?2",I(((long)segment.Id<<37)+1),I(id));
        sql.Write("INSERT OR REPLACE INTO "+table("data")+" VALUES(?1,?2)",I(id),SqlValue.FromOwnedBytes(StorageClass.Blob,bytes));
        return segment with{First=cursor.TermPage};
    }
    private static bool CachedMergeFits(FtsIndex index,int? budget,int pageSize)
    {
        // Only use an already-complete cache when the entire output fits this
        // request. With small records/terms every non-final output leaf is at
        // least half full; charge worst-case varints and three footer bytes per
        // term. Large records and tight budgets retain the streaming path.
        int usable=Math.Clamp(pageSize-8,24,65000)-12,small=usable/4;
        if(small<32 || budget is <=1)return false;
        long maximum=budget is int pages?(long)(pages-1)*usable/2:long.MaxValue,bytes=0;
        foreach(var (key,docs) in index.Terms)
        {
            if(docs.Count==0)continue;
            int term=key.Term.Length+1; // FtsKey uses one Latin-1 character per byte.
            if(term+32>small)return false;bytes+=term+32;
            foreach(var positions in docs.Values)
            {
                if(positions.Count==0)continue;
                long row=18+positions.Count*11L;if(row>small)return false;bytes+=row;
                if(bytes>maximum)return false;
            }
            if(bytes>maximum)return false;
        }
        return true;
    }
    private static int MergeLevel(ShadowStore sql,Func<string,string> table,FtsConfig config,ref Structure structure,int level,int? budget,int pageSize,FtsIndex? complete=null)
    {
        structure=Levels(structure,level+2);int pending=structure.Merges![level];
        var inputs=structure.Segments.Where(s=>s.Level==level).Take(pending==0?int.MaxValue:pending).ToArray();if(inputs.Length==0)throw FtsVarint.Corrupt();
        if(complete is not null && pending==0 && inputs.Length==structure.Segments.Count && CachedMergeFits(complete,budget,pageSize))
        {
            // A write view may already own the complete live
            // index. Reuse it for a provably complete merge instead of decoding
            // those same postings and probing their tombstones again.
            Int128 entries=0;foreach(var input in inputs)entries+=(Int128)input.Entries-input.Deleted;
            if(entries<0 || entries>long.MaxValue)throw FtsVarint.Corrupt();int levels=structure.Merges.Length;
            int written=Save(sql,table,complete,config,ref structure,true,pageSize,(long)entries);
            if(structure.Segments.Count>0)structure.Segments[0]=structure.Segments[0] with{Level=level+1,Origin1=inputs[0].Origin1,Origin2=inputs[^1].Origin2};
            structure=Levels(structure,levels);return written;
        }
        Segment output;
        if(pending>0)output=structure.Segments.LastOrDefault(s=>s.Level==level+1)??throw FtsVarint.Corrupt();
        else
        {
            var used=structure.Segments.Select(s=>s.Id).ToHashSet();int id=1;while(used.Contains(id))id++;if(id>65535)throw FtsConfig.Error("too many fts segments");
            output=new(level+1,id,1,0,inputs[0].Origin1,inputs[^1].Origin2);structure.Segments.Add(output);
        }
        bool oldest=structure.Segments.Count(s=>s.Level==level+1)==1 && structure.Segments.All(s=>s.Level<=level+1);
        var reader=new Reader(sql,table,config,structure:structure);var cursor=new MergeCursor(sql,table,config,reader,inputs,null,true);
        var writer=new MergeWriter(sql,table,output.Id,output.Last,pageSize,config.Detail);byte[] term=[];bool termWritten=false;
        while(!cursor.Eof)
        {
            var current=cursor.Current;
            if(!current.Term.SequenceEqual(term))
            {
                if(budget is int remaining && writer.Written>remaining)break;
                term=current.Term.ToArray();termWritten=false;
            }
            // Like native bTermWritten, reuse the caller's term-boundary
            // decision. Suppressed rows must not publish a new term header.
            if(current.Live || !oldest && current.Delete){writer.Append(term,current,!termWritten);termWritten=true;}
            cursor.Next();
        }
        writer.Finish();var updated=output with{Last=writer.LastPage};
        if(cursor.Eof)
        {
            Int128 entries=output.Entries;
            foreach(var input in inputs){entries+=(Int128)input.Entries-input.Deleted;RemoveSegment(sql,table,input);structure.Segments.Remove(input);}
            if(entries<0 || entries>ulong.MaxValue)throw FtsVarint.Corrupt();updated=updated with{Entries=(ulong)entries};structure.Merges[level]=0;
        }
        else
        {
            foreach(var input in cursor.Segments){int at=structure.Segments.IndexOf(input.Segment);structure.Segments[at]=Trim(sql,table,input);}
            structure.Merges[level]=inputs.Length;
        }
        int outputAt=structure.Segments.IndexOf(output);
        if(updated.Last==0){structure.Segments.RemoveAt(outputAt);RemoveSegment(sql,table,output);}else structure.Segments[outputAt]=updated;
        return writer.Written;
    }
    private static int DeleteLevel(Structure structure,long threshold)
    {
        if(threshold<0)threshold=10;if(!structure.V2 || threshold==0 || threshold>100)return -1;
        int best=-1;UInt128 maximum=0;
        for(int level=0;level<(structure.Merges?.Length??0);level++)
        {
            UInt128 entries=0,deleted=0;foreach(var segment in structure.Segments.Where(s=>s.Level==level)){entries+=segment.Entries;deleted+=segment.Deleted;}
            if(entries>0){UInt128 percent=deleted*100/entries;if(percent>maximum && percent>=(ulong)threshold){maximum=percent;best=level;}}
            if(structure.Merges![level]>0)break;
        }
        return best;
    }
    private static void Promote(Structure structure,int level)
    {
        if(structure.Merges!.Length==1)return;
        var newest=structure.Segments.LastOrDefault(s=>s.Level==level);if(newest is null)return;
        int target=level,size=newest.Last-newest.First+1,previous=level-1;
        while(previous>=0 && !structure.Segments.Any(s=>s.Level==previous))previous--;
        if(previous>=0)
        {
            int largest=structure.Segments.Where(s=>s.Level==previous).Max(s=>s.Last-s.First+1);
            if(largest>=size){target=previous;size=largest;}
        }
        if(structure.Merges![target]>0)return;
        for(int source=target+1;source<structure.Merges.Length;source++)
        {
            if(structure.Merges[source]>0)return;
            foreach(var segment in structure.Segments.Where(s=>s.Level==source).Reverse().ToArray())
            {
                if(segment.Last-segment.First+1>size)return;
                structure.Segments.Remove(segment);int before=structure.Segments.FindIndex(s=>s.Level==target);
                if(before<0)before=structure.Segments.Count;structure.Segments.Insert(before,segment with{Level=target});
            }
        }
    }
    private static bool MergeWork(ShadowStore sql,Func<string,string> table,FtsConfig config,ref Structure structure,long pages,int minimum,int pageSize,long deleteThreshold,FtsIndex? complete=null)
    {
        bool changed=false;
        while(pages>0 && structure.Segments.Count>0)
        {
            int best=0,count=0;
            for(int level=0;level<structure.Merges!.Length;level++)
            {
                int merging=structure.Merges[level];
                if(merging>0){if(merging>count){best=level;count=minimum;}break;}
                int n=structure.Segments.Count(s=>s.Level==level);if(n>count){best=level;count=n;}
            }
            if(count<minimum)best=DeleteLevel(structure,deleteThreshold);if(best<0)break;
            changed=true;pages-=MergeLevel(sql,table,config,ref structure,best,(int)Math.Min(pages,int.MaxValue),pageSize,complete);
            if(structure.Merges![best]==0)Promote(structure,best+1);if(minimum==1)minimum=2;
        }
        return changed;
    }
    private static Structure? OptimizeStructure(Structure structure)
    {
        int count=structure.Segments.Count;if(count==0)return null;
        for(int level=0;level<structure.Merges!.Length;level++)
        {
            int n=structure.Segments.Count(s=>s.Level==level);
            if(n>0 && (n==count || n==count-1 && structure.Merges[level]==n))
            {if(count==1 && structure.Segments[0].Tombstones==0)return null;return structure;}
        }
        int target=Math.Min(structure.Merges.Length,62);
        return structure with{Segments=structure.Segments.OrderByDescending(s=>s.Level).Select(s=>s with{Level=target}).ToList(),Merges=new int[target+1]};
    }
    internal static void Merge(ShadowStore sql,Func<string,string> table,FtsConfig config,long pages,int minimum,int pageSize,long deleteThreshold,bool optimize=false)
    {
        var structure=ReadStructure(sql,table);structure=Levels(structure,structure.Segments.Count==0?0:structure.Segments.Max(s=>s.Level)+1);
        if(optimize || pages<0)
        {
            var arranged=OptimizeStructure(structure);if(arranged is null)return;structure=arranged;
            if(optimize)
            {
                int level=structure.Segments.Min(s=>s.Level);
                while(structure.Segments.Any(s=>s.Level==level))MergeLevel(sql,table,config,ref structure,level,1000,pageSize);
                WriteStructure(sql,table,structure);return;
            }
            pages=pages==long.MinValue?long.MaxValue:-pages;minimum=1;
        }
        if(MergeWork(sql,table,config,ref structure,pages,minimum,pageSize,deleteThreshold))WriteStructure(sql,table,structure);
    }
    internal static bool Flush(ShadowStore sql,Func<string,string> table,FtsConfig config,FtsIndex pending,IReadOnlyList<Deletion> deletions,long entries,int automatic,int crisis,int pageSize,long deleteThreshold,FtsIndex? complete,bool mayReplace)
    {
        // fts5IndexFlush retains its structure while appending tombstones,
        // flushing pending terms and scheduling work, then publishes it once.
        var structure=ReadStructure(sql,table);bool empty=structure.Segments.Count==0;
        // fts5IndexFlush does not publish an unchanged directory when an
        // empty document changed only content/docsize and average statistics.
        if(pending.Terms.Count==0 && deletions.Count==0)return empty;
        int work=deletions.Count==0?0:ContentlessDelete(sql,table,ref structure,deletions,pageSize);
        int leaves=Save(sql,table,pending,config,ref structure,false,pageSize,entries,mayReplace);
        ScheduleMerge(sql,table,config,ref structure,leaves,work,automatic,crisis,pageSize,deleteThreshold,complete);
        WriteStructure(sql,table,structure);return empty;
    }
    private static void ScheduleMerge(ShadowStore sql,Func<string,string> table,FtsConfig config,ref Structure structure,int leaves,int deletions,int automatic,int crisis,int pageSize,long deleteThreshold,FtsIndex? complete)
    {
        structure=Levels(structure,structure.Segments.Count==0?0:structure.Segments.Max(s=>s.Level)+1);
        if(leaves>0)Promote(structure,0);
        if(automatic>0)
        {
            ulong before=structure.Writes,work=(ulong)leaves+(uint)deletions;structure=structure with{Writes=before+work};
            long pages=(long)UInt128.Min((UInt128)((before+work)/64-before/64)*64*(uint)structure.Merges!.Length,(UInt128)long.MaxValue);
            MergeWork(sql,table,config,ref structure,pages,automatic,pageSize,deleteThreshold,complete);
        }
        for(int level=0;level<structure.Merges!.Length && structure.Segments.Count(s=>s.Level==level)>=crisis;level++)
        {MergeLevel(sql,table,config,ref structure,level,null,pageSize,complete);Promote(structure,level+1);}
    }
}
