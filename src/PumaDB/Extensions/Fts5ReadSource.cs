using PumaDB.Values;

namespace PumaDB.Extensions;

internal static partial class Fts5Index
{
    // Native fts5DataRead reuses its blob handle and pager buffers. Retain a
    // small owned encoded working set here instead of repeating shadow SQL and
    // BLOB ownership copies for every limited query. A Reader belongs to one
    // pager image/revision; active cursors may retain its immutable old pages.
    internal sealed class ReadSource
    {
        internal const int PageBudget=64*1024,PageCount=8;
        private readonly ShadowStore _sql;
        private readonly string _dataSql,_splitSql;
        private readonly Dictionary<long,ReadOnlyMemory<byte>>? _pages;
        private readonly Queue<long>? _pageOrder;
        private readonly Dictionary<int,long>? _splits;
        private byte[]? _term;
        private int _bytes;
        internal sealed record ReverseLeaf(long LastRowid,int[] Offsets);
        private Dictionary<(long Id,int Start,int End),ReverseLeaf>? _reverse;
        private Queue<(long Id,int Start,int End)>? _reverseOrder;
        private int _reverseBytes;
        internal ReadSource(ShadowStore sql,Func<string,string> table,bool cache)
        {
            // fts5DataRead uses sqlite3_blob_open's physical rowid, even if
            // a damaged declaration no longer makes id an INTEGER PK alias.
            _sql=sql;_dataSql="SELECT block FROM "+table("data")+" WHERE rowid=?1";
            _splitSql="SELECT pgno FROM "+table("idx")+" WHERE segid=?1 AND term<=?2 ORDER BY term DESC LIMIT 1";
            if(cache){_pages=new(PageCount);_pageOrder=new(PageCount);_splits=[];}
        }
        internal ReadOnlyMemory<byte> Read(long id)
        {
            if(_pages is not null && _pages.TryGetValue(id,out var found))return found;
            _sql.FtsDataReads++;
            var value=_sql.Scalar(_dataSql,I(id))??throw MissingBlob(id);
            if(value.Type is not (StorageClass.Blob or StorageClass.Text))throw MissingBlob(id);var bytes=value.ByteMemory;
            if(_pages is not null && bytes.Length<=PageBudget)
            {
                while(_pages.Count>=PageCount || _bytes+bytes.Length>PageBudget)
                {long old=_pageOrder!.Dequeue();_bytes-=_pages[old].Length;_pages.Remove(old);}
                _pages.Add(id,bytes);_pageOrder!.Enqueue(id);_bytes+=bytes.Length;
            }
            return bytes;
        }
        // A secure-delete writer owns this short-lived reader. Publish the
        // newly owned leaf after each successful write so subsequent erasures
        // reuse it without a shadow SELECT or a second BLOB ownership copy.
        internal void Written(long id,ReadOnlyMemory<byte> bytes)
        {
            if(_pages is null)return;
            if(_pages.TryGetValue(id,out var old))_bytes-=old.Length;
            else _pageOrder!.Enqueue(id);
            _pages[id]=bytes;_bytes+=bytes.Length;
            while(_pages.Count>PageCount || _bytes>PageBudget)
            {
                long evicted=_pageOrder!.Dequeue();
                _bytes-=_pages[evicted].Length;_pages.Remove(evicted);
            }
        }
        internal void SplitsChanged()=>_splits?.Clear();
        // Resolve diagnostic names only on the cold error path; ordinary
        // readers allocate no additional table-name strings or callbacks.
        private string ErrorTable()=>_dataSql["SELECT block FROM ".Length.._dataSql.LastIndexOf(" WHERE ",StringComparison.Ordinal)];
        internal PumaDB.Core.EngineException MissingBlob(long id)=>CorruptBlob(ErrorTable(),id);
        internal PumaDB.Core.EngineException BadPage(int page,int segment)=>CorruptPage(ErrorTable(),page,segment);
        internal PumaDB.Core.EngineException BadIndex()=>CorruptIndex(ErrorTable());
        internal long Split(int segment,byte[] term)
        {
            // Retain just one bounded search key and at most 64 split results.
            // No decoded posting list or active cursor state is shared.
            bool cache=_splits is not null && term.Length<=2048;
            if(cache)
            {
                if(_term is null || !term.AsSpan().SequenceEqual(_term)){_term=term;_splits!.Clear();}
                if(_splits!.TryGetValue(segment,out long found))return found;
            }
            long value=_sql.Scalar(_splitSql,I(segment),SqlValue.FromOwnedBytes(StorageClass.Blob,term))?.ToInteger()??2;
            if(cache && _splits!.Count<64)_splits.Add(segment,value);return value;
        }
        internal long? NextSplit(int segment,ReadOnlySpan<byte> term)
            =>_sql.Scalar(_splitSql.Replace("term<=?2 ORDER BY term DESC","term>?2 ORDER BY term ASC",StringComparison.Ordinal),
                I(segment),SqlValue.FromBlob(term))?.ToInteger();
        internal ReverseLeaf? Reverse(long id,int start,int end)=>_reverse?.GetValueOrDefault((id,start,end));
        internal ReverseLeaf? RememberReverse(long id,int start,int end,long rowid,List<int> offsets)
        {
            // Native reverse iteration retains a leaf's rowid offsets. Share
            // immutable offsets for repeated LIMIT setup within this snapshot;
            // full scans keep reusing their private scratch list on later pages.
            // Encoded pages and these offsets have separate 8-entry/64 KiB caps.
            // Tiny leaves cost less to scan than to retain and manage. This
            // also avoids adding cache objects to rare-term/small-page reads.
            int bytes=offsets.Count*sizeof(int);if(_pages is null || offsets.Count<32 || bytes>PageBudget)return null;
            _reverse??=new(PageCount);_reverseOrder??=new(PageCount);
            while(_reverse.Count>=PageCount || _reverseBytes+bytes>PageBudget)
            {var old=_reverseOrder.Dequeue();_reverseBytes-=_reverse[old].Offsets.Length*sizeof(int);_reverse.Remove(old);}
            var key=(id,start,end);var value=new ReverseLeaf(rowid,offsets.ToArray());
            _reverse.Add(key,value);_reverseOrder.Enqueue(key);_reverseBytes+=bytes;return value;
        }
    }
}
