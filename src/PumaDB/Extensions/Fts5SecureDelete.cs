using System.Buffers;
using System.Buffers.Binary;
using PumaDB.Values;

namespace PumaDB.Extensions;

internal static partial class Fts5Index
{
    // fts5FlushSecureDelete finds the visible stored posting before publishing
    // pending replacements. A bounded write-through leaf cache publishes each
    // erasure before the next lookup, including compressed-term movements.
    internal static void SecureDelete(ShadowStore sql,Func<string,string> table,FtsConfig config,
        List<(FtsKey Key,long Rowid)> deletions)
    {
        var structure=ReadStructure(sql,table);
        // Sparse bounds remain valid after erasure; indexed seeks skip empty
        // leaves as fts5SegIterGotoPage does. Reuse metadata and current leaves.
        var reader=new Reader(sql,table,config,cachePages:true,structure:structure);
        foreach(var (key,rowid) in deletions.Distinct().OrderBy(d=>d.Key.Index)
            .ThenBy(d=>d.Key.Term,StringComparer.Ordinal).ThenBy(d=>d.Rowid))
        {
            try
            {
                var cursor=reader.Open(new(key.Index,key.Term,false),false);
                if(!cursor.Eof && cursor.Current.Rowid<rowid)cursor.Seek(rowid);
                if(!cursor.Eof && cursor.Current.Rowid==rowid)cursor.Current.Erase(sql,table);
            }
            catch(PumaDB.Core.EngineException error)when(error.Code==PumaDB.Core.ResultCode.CorruptVtab && error.Message=="database disk image is malformed")
            {throw new PumaDB.Core.EngineException(error.Code,"fts5: corruption in table \""+ErrorTableName(table("data"))+"\"");}
        }
    }

    internal sealed partial class SegmentCursor
    {
        private long LeafId(int page)=>((long)Segment.Id<<37)+page;

        private void WriteErasedLeaf(ShadowStore sql,Func<string,string> table,int page,byte[] bytes)
        {
            long id=LeafId(page);
            sql.Write("INSERT OR REPLACE INTO "+table("data")+" VALUES(?1,?2)",
                I(id),SqlValue.FromOwnedBytes(StorageClass.Blob,bytes));
            _source.Written(id,bytes);
        }

        private void RemoveEmptySplit(ShadowStore sql,Func<string,string> table,int page)
        {
            // Page one's empty split key must continue identifying the segment.
            if(page!=1)
            {
                sql.Write("DELETE FROM "+table("idx")+" WHERE segid=?1 AND pgno/2=?2",I(Segment.Id),I(page));
                _source.SplitsChanged();
            }
        }

        private (int FirstRow,int Footer,List<int> Terms) EraseLayout(ReadOnlySpan<byte> bytes,int page,bool orphan=false)
        {
            if(bytes.Length<4 || bytes.Length>65536)throw _source.MissingBlob(LeafId(page));
            int first=BinaryPrimitives.ReadUInt16BigEndian(bytes),footer=BinaryPrimitives.ReadUInt16BigEndian(bytes[2..]);
            if(footer<4 || footer>bytes.Length || first!=0 && (first<4 || first>=footer))
                throw _source.MissingBlob(LeafId(page));
            List<int> terms=[];int at=footer,offset=0;
            while(at<bytes.Length)
            {
                int delta=FtsVarint.Int(bytes,ref at,true);
                if(delta<=0 || delta>=footer-offset)throw orphan?FtsVarint.Corrupt():_source.MissingBlob(LeafId(page));
                offset+=delta;if(offset<4)throw _source.MissingBlob(LeafId(page));terms.Add(offset);
            }
            return(first,footer,terms);
        }

        private static byte[] ErasedPage(ReadOnlySpan<byte> payload,int firstRow,IEnumerable<int> offsets)
        {
            // Only the small footer needs a growable buffer. The leaf payload
            // is copied directly into its final owned allocation.
            var footer=new ArrayBufferWriter<byte>();
            int previous=0;
            foreach(int offset in offsets)
            {
                if(offset<=previous || offset<4 || offset>=payload.Length)throw FtsVarint.Corrupt();
                FtsVarint.Write(footer,(uint)(offset-previous),true);previous=offset;
            }
            byte[] bytes=new byte[payload.Length+footer.WrittenCount];
            payload.CopyTo(bytes);footer.WrittenSpan.CopyTo(bytes.AsSpan(payload.Length));
            BinaryPrimitives.WriteUInt16BigEndian(bytes,(ushort)firstRow);
            BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(2),(ushort)payload.Length);
            return bytes;
        }

        // fts5SecureDeleteOverflow erases only the leading continuation bytes,
        // stopping at the next literal rowid or term. Empty leaves stay owned
        // by the segment so its persisted page and doclist indexes remain valid.
        private bool EraseOverflow(ShadowStore sql,Func<string,string> table)
        {
            for(int page=Page+1;page<=Segment.Last;page++)
            {
                var bytes=_source.Read(LeafId(page)).Span;var layout=EraseLayout(bytes,page);
                int next=layout.FirstRow!=0?layout.FirstRow:layout.Terms.Count>0?layout.Terms[0]:0;
                if(next==0)
                {
                    if(_config.Detail!="none")WriteErasedLeaf(sql,table,page,[0,0,0,4]);
                    continue;
                }
                if(_config.Detail!="none")
                {
                    if(layout.Terms.Count>0 && layout.Terms[0]<next)throw _source.MissingBlob(LeafId(page));
                    int shift=next-4;byte[] payload=new byte[layout.Footer-shift];
                    bytes[..4].CopyTo(payload);bytes[next..layout.Footer].CopyTo(payload.AsSpan(4));
                    WriteErasedLeaf(sql,table,page,ErasedPage(payload,layout.FirstRow==0?0:4,layout.Terms.Select(t=>t-shift)));
                }
                return layout.FirstRow==0;
            }
            return true;
        }

        private void EraseOrphanTerm(ShadowStore sql,Func<string,string> table)
        {
            int page=Page-1;
            for(;page>TermPage;page--)if(_source.Read(LeafId(page)).Length!=4)return;
            if(page!=TermPage)return;
            var bytes=_source.Read(LeafId(page)).Span;var layout=EraseLayout(bytes,page,orphan:true);
            if(layout.Footer!=TermOffset)return;
            if(layout.Terms.Count==0)throw FtsVarint.Corrupt();
            int end=layout.Terms[^1];layout.Terms.RemoveAt(layout.Terms.Count-1);
            WriteErasedLeaf(sql,table,page,ErasedPage(bytes[..end],layout.FirstRow,layout.Terms));
            if(layout.Terms.Count==0)RemoveEmptySplit(sql,table,page);
        }

        internal void Erase(ShadowStore sql,Func<string,string> table)
        {
            var bytes=_leaf.Span;int start=Page==TermPage?TermOffset:_firstRow;
            if(start<4 || start>=_footer)throw FtsVarint.Corrupt();
            int scan=start;ulong delta=FtsVarint.Read(bytes[.._footer],ref scan,true);
            // Locate the selected rowid header without adding state to the hot
            // read iterator. Secure deletion alone scans this leaf prefix.
            while(scan<_rowHeader)
            {
                if(_config.Detail=="none")
                {if(scan<_footer && bytes[scan]==0)scan++;if(scan<_footer && bytes[scan]==0)scan++;}
                else
                {
                    ulong size=FtsVarint.Read(bytes[.._footer],ref scan,true)>>1;
                    if(size>(ulong)(_footer-scan))throw FtsVarint.Corrupt();scan+=(int)size;
                }
                start=scan;delta=FtsVarint.Read(bytes[.._footer],ref scan,true);
            }
            // On damaged input the iterator may have read continuation bytes
            // as a rowid before this page's first literal row. Native locates
            // the deletion from that literal header and bounds the rewrite;
            // equality with the iterator's earlier offset is only an assert.
            int positions=_at;
            if(scan!=_rowHeader)
            {
                positions=scan;
                if(_config.Detail!="none")_=FtsVarint.Read(bytes[.._footer],ref positions,true);
                else if(positions<Boundary && bytes[positions]==0)
                {positions++;if(positions<Boundary && bytes[positions]==0)positions++;}
            }
            long after=(long)positions+(_config.Detail=="none"?0:PositionBytes);
            bool last=after>=_footer && EraseOverflow(sql,table);
            int next=(int)Math.Min(after,_footer),firstRow=_firstRow,deletedTerm=0;
            if(!Delete)
            {
                if(next!=_footer && _terms.Contains(next))last=true;
                if(firstRow==start && (last || next==_footer))firstRow=0;
            }
            var replacement=new ArrayBufferWriter<byte>();
            if(Delete)
            {
                // Keep suppression of older segments when removing a posting
                // that already carries an update/delete marker.
                FtsVarint.Write(replacement,delta,true);
                FtsVarint.Write(replacement,_config.Detail=="none"?0UL:1UL,true);
            }
            else if(!last)
            {
                if(next!=_footer)
                {ulong following=ReadErasureDelta(bytes[.._footer],ref next);FtsVarint.Write(replacement,unchecked(delta+following),true);}
            }
            else if(Page==TermPage && start==TermOffset)
            {
                int keyIndex=_terms.FindLastIndex(t=>t<=start);if(keyIndex<0)throw FtsVarint.Corrupt();
                start=deletedTerm=_terms[keyIndex];
                if(next!=_footer)
                {
                    deletedTerm=next;
                    int nextPrefix=FtsVarint.Int(bytes[.._footer],ref next,true);
                    int nextSuffix=FtsVarint.Int(bytes[.._footer],ref next,true);
                    int keyAt=start,currentPrefix=keyIndex==0?0:FtsVarint.Int(bytes[.._footer],ref keyAt,true);
                    _=FtsVarint.Int(bytes[.._footer],ref keyAt,true);
                    int prefix=Math.Min(currentPrefix,nextPrefix);
                    if(nextPrefix>_termLength || nextSuffix>_footer-next || nextPrefix-prefix>int.MaxValue-nextSuffix)
                        throw FtsVarint.Corrupt();
                    if(keyIndex!=0)FtsVarint.Write(replacement,(uint)prefix,true);
                    FtsVarint.Write(replacement,(uint)(nextPrefix+nextSuffix-prefix),true);
                    FtsVarint.Put(replacement,Term.Slice(prefix,nextPrefix-prefix));
                    FtsVarint.Put(replacement,bytes.Slice(next,nextSuffix));next+=nextSuffix;
                }
            }
            else if(start==4)EraseOrphanTerm(sql,table);
            int writeEnd=start+replacement.WrittenCount,shift=next-writeEnd;
            int length=_footer-shift;
            if(shift<0 || start<4 || length<4 || length>_footer)throw FtsVarint.Corrupt();
            byte[] payload=new byte[length];bytes[..Math.Min(start,length)].CopyTo(payload);
            if(start<length)replacement.WrittenSpan[..Math.Min(replacement.WrittenCount,length-start)].CopyTo(payload.AsSpan(start));
            if(next<_footer)bytes[next.._footer].CopyTo(payload.AsSpan(writeEnd));
            var offsets=_terms.Where(t=>t!=deletedTerm).Select(t=>t-(t>writeEnd?shift:0)).ToArray();
            WriteErasedLeaf(sql,table,Page,ErasedPage(payload,firstRow,offsets));
            if(offsets.Length==0 && _terms.Count>0)RemoveEmptySplit(sql,table,Page);
        }

        // Native FTS pages own eight zero padding bytes. Only the damaged
        // final rowid of a secure rewrite can consume them; ordinary bounded
        // decoding remains strict and valid pages use the allocation-free path.
        private static ulong ReadErasureDelta(ReadOnlySpan<byte> bytes,ref int at)
        {
            if((uint)at>=(uint)bytes.Length)throw FtsVarint.Corrupt();
            if(PumaDB.Core.SqliteVarint.TryRead(bytes[at..],out ulong value,out int size))
            {at+=size;return value;}
            Span<byte> padded=stackalloc byte[9];padded.Clear();
            bytes[at..].CopyTo(padded);
            if(!PumaDB.Core.SqliteVarint.TryRead(padded,out value,out size))throw FtsVarint.Corrupt();
            at+=size;return value;
        }
    }
}
