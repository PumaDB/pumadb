using System.Buffers;
using PumaDB.Core;
using PumaDB.Values;

namespace PumaDB.Extensions;

internal static partial class Fts4Index
{
    // fts3SegReaderNext/NextDocid: one encoded leaf per selected input, one
    // reusable term buffer, and borrowed position bytes for the current row.
    // Unlike Load(), compaction needs no document/position object graph.
    private sealed class MergeInput
    {
        private readonly ShadowStore _sql;
        private readonly string _readSql;
        private readonly bool _descending;
        private readonly long _last;
        private long _page;
        private ReadOnlyMemory<byte> _leaf;
        private byte[] _term=new byte[64];
        private int _length,_nextTerm,_docAt,_docEnd,_positions,_positionEnd;
        private bool _firstTerm;
        internal readonly int Age;
        internal bool Eof { get; private set; }
        internal long Rowid { get; private set; }
        internal ReadOnlySpan<byte> Term=>_term.AsSpan(0,_length);
        internal ReadOnlySpan<byte> Positions=>_leaf.Span[_positions.._positionEnd];
        internal bool Live{get;private set;}

        internal MergeInput(ShadowStore sql,string readSql,SqlValue[] row,bool descending,int age)
        {
            _sql=sql;_readSql=readSql;_descending=descending;Age=age;
            _page=row[2].ToInteger();_last=row[3].ToInteger();
            if(_page<0 || _last<_page)throw FtsVarint.Corrupt();
            Load(_page==0?row[5].ByteMemory:ReadPage());NextTerm();
        }
        private ReadOnlyMemory<byte> ReadPage()
        {
            var block=_sql.Scalar(_readSql,SqlValue.FromInteger(_page))??throw FtsVarint.Corrupt();
            if(block.Type!=StorageClass.Blob)throw FtsVarint.Corrupt();return block.ByteMemory;
        }
        private void Load(ReadOnlyMemory<byte> leaf)
        {
            _leaf=leaf;_nextTerm=0;_firstTerm=true;
            if(FtsVarint.Read(leaf.Span,ref _nextTerm)!=0)throw FtsVarint.Corrupt();
        }
        internal void NextTerm()
        {
            while(true)
            {
                if(_nextTerm==_leaf.Length)
                {
                    if(_page==0 || _page==_last){Eof=true;return;}
                    _page++;Load(ReadPage());
                }
                var bytes=_leaf.Span;int at=_nextTerm;
                int prefix=_firstTerm?0:FtsVarint.Int(bytes,ref at),suffix=FtsVarint.Int(bytes,ref at);
                if(prefix>_length || suffix<=0 || suffix>bytes.Length-at ||
                    _length>0 && bytes.Slice(at,suffix).SequenceCompareTo(Term[prefix..])<=0)throw FtsVarint.Corrupt();
                int length=checked(prefix+suffix);if(length>_term.Length)Array.Resize(ref _term,Math.Max(length,_term.Length*2));
                bytes.Slice(at,suffix).CopyTo(_term.AsSpan(prefix));_length=length;at+=suffix;_firstTerm=false;
                int size=FtsVarint.Int(bytes,ref at);if(size>bytes.Length-at)throw FtsVarint.Corrupt();
                _docAt=at;_docEnd=_nextTerm=at+size;
                if(size==0)continue;ReadRow(true);return;
            }
        }
        private void ReadRow(bool first)
        {
            var bytes=_leaf.Span[.._docEnd];int at=_docAt;
            ulong delta=FtsVarint.Read(bytes,ref at);
            long id=first?unchecked((long)delta):_descending?unchecked(Rowid-(long)delta):unchecked(Rowid+(long)delta);
            if(!first && (_descending?id>=Rowid:id<=Rowid))throw FtsVarint.Corrupt();Rowid=id;
            _positions=at;int column=0,position=0;Live=false;
            while(true)
            {
                int markerAt=at;ulong value=FtsVarint.Read(bytes,ref at);int marker=bytes[markerAt];if(marker==0)break;
                if(marker==1){int next=FtsVarint.Int(bytes,ref at);if(next<=column)throw FtsVarint.Corrupt();column=next;position=0;}
                else{if(value-2>(ulong)(int.MaxValue-position))throw FtsVarint.Corrupt();position+=(int)(value-2);Live=true;}
            }
            _positionEnd=_docAt=at;
        }
        internal bool NextRow(){if(_docAt==_docEnd)return false;ReadRow(false);return true;}
    }

    // Publish sequential leaf pages as soon as a second leaf proves that the
    // segment cannot live entirely in segdir.root. No complete leaf list stays
    // resident. One oversized term/doclist remains an explicit working bound.
    private sealed class MergeOutput
    {
        private readonly ShadowStore _sql;
        private readonly Func<string,string> _table;
        private readonly string _insertPage,_insertDirectory,_nextIndex;
        private readonly long _level;
        private readonly int _nodeSize;
        private readonly ArrayBufferWriter<byte> _leaf=new(2048);
        private InteriorWriter? _tree;
        private byte[] _previous=[],_first=[];
        private byte[]? _single;
        private long _block,_start,_bytes;
        private bool _hasTerms;
        internal int WrittenLeaves { get; private set; }
        internal MergeOutput(ShadowStore sql,Func<string,string> table,long level,int nodeSize)
        {
            _sql=sql;_table=table;_level=level;_nodeSize=nodeSize;
            _insertPage="INSERT INTO "+table("segments")+" VALUES(?1,?2)";
            _insertDirectory="INSERT INTO "+table("segdir")+" VALUES(?1,?2,?3,?4,?5,?6)";
            _nextIndex="SELECT coalesce(max(idx),-1)+1 FROM "+table("segdir")+" WHERE level=?1";
            _block=sql.Scalar("SELECT coalesce(max(blockid),0) FROM "+table("segments"))!.Value.ToInteger();
            FtsVarint.Write(_leaf,0);
        }
        internal void Append(byte[] term,ReadOnlySpan<byte> docs)
        {
            int prefix=0;while(prefix<Math.Min(term.Length,_previous.Length) && term[prefix]==_previous[prefix])prefix++;
            long required=VarintLength(prefix)+VarintLength(term.Length-prefix)+(long)term.Length-prefix+VarintLength(docs.Length)+docs.Length;
            if(_previous.Length>0 && _leaf.WrittenCount+required>_nodeSize)
            {Flush();_first=term.AsSpan(0,prefix+1).ToArray();prefix=0;}
            if(_previous.Length==0){if(_first.Length==0)_first=term;FtsVarint.Write(_leaf,(uint)term.Length);FtsVarint.Put(_leaf,term);}
            else
            {
                FtsVarint.Write(_leaf,(uint)prefix);FtsVarint.Write(_leaf,(uint)(term.Length-prefix));FtsVarint.Put(_leaf,term.AsSpan(prefix));
            }
            FtsVarint.Write(_leaf,(uint)docs.Length);FtsVarint.Put(_leaf,docs);_previous=term;_hasTerms=true;
        }
        private void Page(byte[] bytes)
        {
            if(_block==long.MaxValue)throw FtsVarint.Corrupt();
            _sql.Write(_insertPage,SqlValue.FromInteger(++_block),SqlValue.FromOwnedBytes(StorageClass.Blob,bytes));
            WorkDiagnostics.Count(WorkCounter.MergeOutputBytes,bytes.Length);
        }
        private void Flush()
        {
            if(_previous.Length==0)return;byte[] bytes=_leaf.WrittenSpan.ToArray();_bytes+=bytes.Length;WrittenLeaves++;
            if(_single is null && _start==0)_single=bytes;
            else
            {
                if(_start==0)
                {
                    if(_block==long.MaxValue)throw FtsVarint.Corrupt();_start=_block+1;Page(_single!);_single=null;
                    _tree=new(_nodeSize);
                }
                _tree!.Add(_first);Page(bytes);
            }
            _leaf.ResetWrittenCount();FtsVarint.Write(_leaf,0);_previous=[];_first=[];
        }
        internal void Finish()
        {
            if(!_hasTerms)return;Flush();long end=_start==0?0:_block;
            byte[] root=_start==0?_single!:_tree!.Finish(_sql,_insertPage,_start,ref _block,measure:true);
            long index=_sql.Scalar(_nextIndex,SqlValue.FromInteger(_level))!.Value.ToInteger();
            _sql.Write(_insertDirectory,SqlValue.FromInteger(_level),SqlValue.FromInteger(index),SqlValue.FromInteger(_start),SqlValue.FromInteger(end),SqlValue.FromText((_start==0?0:_block)+" "+_bytes),SqlValue.FromOwnedBytes(StorageClass.Blob,root));
            PromoteSegments(_sql,_table,_level,_bytes);
        }
    }

    private sealed class MergeOrder:IComparer<MergeInput>
    {
        public int Compare(MergeInput? a,MergeInput? b)
        {
            int n=a!.Term.SequenceCompareTo(b!.Term);
            return n==0?b.Age.CompareTo(a.Age):n;
        }
    }
    private readonly record struct RowPriority(long Rowid,int Age);
    private sealed class RowOrder(bool descending):IComparer<RowPriority>
    {
        public int Compare(RowPriority a,RowPriority b)
        {int n=descending?b.Rowid.CompareTo(a.Rowid):a.Rowid.CompareTo(b.Rowid);return n==0?b.Age.CompareTo(a.Age):n;}
    }
    private static byte[] MergeTerm(PriorityQueue<MergeInput,MergeInput> heap,List<MergeInput> active,
        PriorityQueue<MergeInput,RowPriority> postings,ArrayBufferWriter<byte> docs,bool descending,bool preserveDeletes)
    {
        byte[] term=heap.Peek().Term.ToArray();docs.ResetWrittenCount();long previous=0;bool first=true;
        active.Clear();while(heap.TryPeek(out var input,out _) && input.Term.SequenceEqual(term))active.Add(heap.Dequeue());
        void Append(MergeInput winner)
        {
            if(preserveDeletes || winner.Live)
            {
                long rowid=winner.Rowid;
                FtsVarint.Write(docs,unchecked((ulong)(first?rowid:descending?previous-rowid:rowid-previous)));
                FtsVarint.Put(docs,winner.Positions);previous=rowid;first=false;
                WorkDiagnostics.Count(WorkCounter.FtsMergedRows);
            }
        }
        if(active.Count==1){var input=active[0];do{Append(input);}while(input.NextRow());}
        else
        {
            foreach(var input in active)postings.Enqueue(input,new(input.Rowid,input.Age));
            while(postings.TryDequeue(out var winner,out _))
            {
                long rowid=winner.Rowid;Append(winner);
                while(postings.TryPeek(out var older,out _) && older.Rowid==rowid)
                {postings.Dequeue();if(older.NextRow())postings.Enqueue(older,new(older.Rowid,older.Age));}
                if(winner.NextRow())postings.Enqueue(winner,new(winner.Rowid,winner.Age));
            }
        }
        foreach(var input in active){input.NextTerm();if(!input.Eof)heap.Enqueue(input,input);}
        return term;
    }
    // Rows are oldest to newest; equal (term,rowid) keys select the newest
    // input, including its empty-position tombstone. Once every input is
    // consumed, retire its directory entry before assigning the output index.
    // The enclosing statement undo covers both halves of the transition.
    private static int MergeSelected(ShadowStore sql,Func<string,string> table,IReadOnlyList<SqlValue[]> rows,int indexes,bool descending,long outputLevel,bool preserveDeletes,int nodeSize)
    {
        foreach(var row in rows){long level=row[0].ToInteger();if(level<0 || level/1024/indexes>int.MaxValue)throw FtsVarint.Corrupt();}
        string read="SELECT block FROM "+table("segments")+" WHERE blockid=?1";
        var heap=new PriorityQueue<MergeInput,MergeInput>(rows.Count,new MergeOrder());
        for(int i=0;i<rows.Count;i++){var input=new MergeInput(sql,read,rows[i],descending,i);if(!input.Eof)heap.Enqueue(input,input);}
        var output=new MergeOutput(sql,table,outputLevel,nodeSize);var docs=new ArrayBufferWriter<byte>();
        var active=new List<MergeInput>(rows.Count);var postings=new PriorityQueue<MergeInput,RowPriority>(rows.Count,new RowOrder(descending));
        while(heap.Count>0)
        {
            byte[] term=MergeTerm(heap,active,postings,docs,descending,preserveDeletes);
            // fts3SegReaderStep gathers equal terms once, then compares only
            // rowids. Most vocabulary entries have a single selected source.
            if(docs.WrittenCount>0)output.Append(term,docs.WrittenSpan);
        }
        string deleteBlocks="DELETE FROM "+table("segments")+" WHERE blockid>=?1 AND blockid<=?2";
        string deleteDirectory="DELETE FROM "+table("segdir")+" WHERE level=?1 AND idx=?2";
        foreach(var row in rows)
        {
            long start=row[2].ToInteger(),last=row[4].ToInteger();
            if(start>0)sql.Write(deleteBlocks,SqlValue.FromInteger(start),SqlValue.FromInteger(last));
            sql.Write(deleteDirectory,row[0],row[1]);
        }
        output.Finish();
        return output.WrittenLeaves;
    }

    internal static void Optimize(ShadowStore sql,Func<string,string> table,int indexes,bool descending,int nodeSize=2048)
    {
        var rows=sql.Read("SELECT level,idx,start_block,leaves_end_block,end_block,root FROM "+table("segdir")+" ORDER BY level DESC,idx");
        foreach(var group in rows.GroupBy(r=>r[0].ToInteger()/1024))
        {
            var inputs=group.ToArray();if(inputs.Length<=1)continue;
            MergeSelected(sql,table,inputs,indexes,descending,inputs.Max(row=>row[0].ToInteger()),false,nodeSize);
        }
    }
}
