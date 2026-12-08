using System.Buffers;
using PumaDB.Values;

namespace PumaDB.Extensions;

internal static partial class Fts5Index
{
    // fts5WriteDlidxAppend/FlushDlidx: one current node per height, with
    // page/rowid deltas (zero denotes a continuation page without rowids).
    // The index belongs to the last term on its starting leaf. It is optional
    // until that doclist has at least four termless continuation leaves.
    // Nodes normally follow pgsz; one oversized position list may append
    // rowless-page markers past that threshold until the next rowid.
    private sealed class DoclistWriter(ShadowStore sql,Func<string,string> table,int segment,int pageSize)
    {
        private sealed class Level
        {
            internal readonly ArrayBufferWriter<byte> Bytes=new();
            internal int Page;
            internal long First,Previous;
            internal bool Valid;
            internal void Clear(){Bytes.ResetWrittenCount();Valid=false;}
        }
        private readonly List<Level> _levels=[];
        private int _termPage,_empty;
        private ReadOnlyMemory<byte> _splitKey;
        private int _splitPage;
        private readonly List<(long Id,byte[] Bytes)> _nodes=[];
        private int _nodeBytes;
        private Level At(int height)
        {if(height>=32)throw FtsVarint.Corrupt();while(_levels.Count<=height)_levels.Add(new());return _levels[height];}
        private void Write(int height,Level level,bool nonRoot=false)
        {
            byte[] bytes=level.Bytes.WrittenSpan.ToArray();if(nonRoot)bytes[0]=1;
            long id=((long)segment<<37)+(1L<<36)+((long)height<<31)+level.Page;
            // Doclist rowids are above leaf rowids. A bounded deferred batch
            // keeps sequential leaf insertion from repeatedly becoming a
            // middle-of-tree insertion after each completed broad term.
            if(_nodeBytes+bytes.Length>65536)Drain();
            // One giant document may produce a larger native node. Do not
            // admit that node into the bounded deferred batch.
            if(bytes.Length>65536)
            {sql.Write("INSERT INTO "+table("data")+" VALUES(?1,?2)",I(id),SqlValue.FromOwnedBytes(StorageClass.Blob,bytes));return;}
            _nodes.Add((id,bytes));_nodeBytes+=bytes.Length;
        }
        internal void Term(int page)
        {
            Finish();_termPage=page;
            if(_levels.Count>0)_levels[0].Page=page;
        }
        internal void Row(int page,long rowid)
        {
            for(int height=0;;height++)
            {
                var level=At(height);if(height==0 && level.Bytes.WrittenCount==0)level.Page=_termPage;
                bool carry=level.Bytes.WrittenCount>=Math.Clamp(pageSize,32,65536);
                if(carry)
                {
                    Write(height,level,true);var parent=At(height+1);
                    if(parent.Bytes.WrittenCount==0)
                    {
                        parent.Page=level.Page;FtsVarint.Write(parent.Bytes,0,true);
                        FtsVarint.Write(parent.Bytes,(uint)level.Page,true);FtsVarint.Write(parent.Bytes,unchecked((ulong)level.First),true);
                        parent.First=parent.Previous=level.First;parent.Valid=true;
                    }
                    level.Clear();level.Page++;
                }
                if(!level.Valid)
                {
                    FtsVarint.Write(level.Bytes,carry?1UL:0UL,true);
                    FtsVarint.Write(level.Bytes,(uint)(height==0?page:_levels[height-1].Page),true);
                    FtsVarint.Write(level.Bytes,unchecked((ulong)rowid),true);level.First=rowid;
                }
                else FtsVarint.Write(level.Bytes,unchecked((ulong)rowid-(ulong)level.Previous),true);
                level.Previous=rowid;level.Valid=true;
                if(!carry)return;
            }
        }
        internal void Leaf(bool noTerms,bool noRows)
        {
            if(!noTerms)return;_empty++;
            if(noRows && _levels.Count>0 && _levels[0].Bytes.WrittenCount>0)FtsVarint.Write(_levels[0].Bytes,0,true);
        }
        internal void SplitKey(int page,ReadOnlyMemory<byte> key)
        {
            if(_splitPage!=0 || page!=_termPage)throw FtsVarint.Corrupt();
            _splitPage=page;_splitKey=key;
        }
        internal void Finish()
        {
            bool write=_empty>=4 && _levels.Count>0 && _levels[0].Bytes.WrittenCount>0;
            for(int height=0;height<_levels.Count;height++)
            {var level=_levels[height];if(level.Bytes.WrittenCount==0)break;if(write)Write(height,level);level.Clear();}
            // fts5WriteFlushDlidx publishes the directory entry only once its
            // last term is complete. Avoid a placeholder followed by a costly
            // general UPDATE/REPLACE of the WITHOUT ROWID shadow table.
            if(_splitPage!=0)
            {
                sql.Write("INSERT INTO "+table("idx")+" VALUES(?1,?2,?3)",I(segment),SqlValue.FromBlob(_splitKey.Span),I(((long)_splitPage<<1)|(write?1L:0L)));
                _splitPage=0;_splitKey=default;
            }
            _empty=0;
        }
        private void Drain()
        {
            _nodes.Sort(static(a,b)=>a.Id.CompareTo(b.Id));
            foreach(var node in _nodes)sql.Write("INSERT INTO "+table("data")+" VALUES(?1,?2)",I(node.Id),SqlValue.FromOwnedBytes(StorageClass.Blob,node.Bytes));
            _nodes.Clear();_nodeBytes=0;
        }
        internal void Complete(){Finish();Drain();}
    }
}
