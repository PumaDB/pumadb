using PumaDB.Core;
using PumaDB.Values;

namespace PumaDB.Extensions;

internal static partial class Fts4Index
{
    // fts3PromoteSegments: only known, complete segments may move down to
    // join a newer segment of comparable size. Preserve oldest-to-newest idx
    // order through the native transient level -1 to avoid key collisions.
    private static void PromoteSegments(ShadowStore sql,Func<string,string> table,long level,long bytes)
    {
        long last=(level/1024+1)*1024-1;
        var older=sql.Read("SELECT level,idx,end_block FROM "+table("segdir")+
            " WHERE level>?1 AND level<=?2 ORDER BY level DESC,idx",I(level),I(last));
        if(older.Count==0)return;
        long limit=bytes>long.MaxValue/3?long.MaxValue:bytes*3/2;
        foreach(var row in older)
        {
            string text=row[2].Cast(Affinity.Text).GetText();int space=text.IndexOf(' ');
            if(space<0 || !long.TryParse(text.AsSpan(space+1),System.Globalization.NumberStyles.Integer,
                System.Globalization.CultureInfo.InvariantCulture,out long size) || size<=0 || size>limit)return;
        }
        var current=sql.Read("SELECT level,idx,end_block FROM "+table("segdir")+" WHERE level=?1 ORDER BY idx",I(level));
        older.AddRange(current);
        for(int i=0;i<older.Count;i++)
            sql.Write("UPDATE "+table("segdir")+" SET level=-1,idx=?1 WHERE level=?2 AND idx=?3",I(i),older[i][0],older[i][1]);
        sql.Write("UPDATE "+table("segdir")+" SET level=?1 WHERE level=-1",I(level));
    }

    internal static void ValidateMergeHints(ShadowStore sql,Func<string,string> table,int indexes)
    {
        var value=sql.Scalar("SELECT value FROM "+table("stat")+" WHERE id=1");
        if(value is null)return;
        // fts3IncrmergeHintPop consumes pairs of level/input-count varints.
        // Empty hints are valid. Never accept an incomplete or out-of-range
        // level merely because this index currently has nothing to merge.
        var bytes=value.Value.Cast(Affinity.Blob).Bytes;int at=0;
        while(at<bytes.Length)
        {
            ulong level=FtsVarint.Read(bytes,ref at,false);
            _=FtsVarint.Read(bytes,ref at,false);
            if(level>((ulong)indexes*1024<<32))throw FtsVarint.Corrupt();
        }
    }

    internal static long AutoCompact(ShadowStore sql,Func<string,string> table,int indexes,bool descending,int minimum,int nodeSize)
    {
        // fts3AllocateSegdirIdx merges the full older level when the next
        // segment arrives. Keep that newest segment separate. Re-encoding
        // the entire write view merged it too early and included pending rows.
        long leaves=0;
        while(Compact(sql,table,indexes,descending,minimum,long.MaxValue,out int written,nodeSize))leaves+=written;
        return leaves;
    }

    // fts3.c merges the oldest siblings into the next level. Keep unrelated
    // levels/languages/prefix indexes intact, including their older tombstones.
    // This bounds the batch to 16 segments, not the size of one oversized term;
    // finer term continuation requires a persisted format/progress proof.
    private static bool Compact(ShadowStore sql,Func<string,string> table,int indexes,bool descending,int minimum,long budgetBytes,out int writtenLeaves,int nodeSize=2048)
    {
        writtenLeaves=0;
        var selected=sql.One("SELECT level,max(idx) FROM "+table("segdir")+" GROUP BY level HAVING max(idx)>=?1 ORDER BY level%1024,level LIMIT 1",SqlValue.FromInteger(minimum-1));
        if(selected is null)return false;
        var rows=sql.Read("SELECT level,idx,start_block,leaves_end_block,end_block,root FROM "+table("segdir")+" WHERE level=?1 ORDER BY idx LIMIT 16",selected[0]);
        // Our just-published sibling must stay outside the old-segment merge,
        // including sparse directories with fewer than sixteen old entries.
        long pendingBytes=0;
        if(rows.Count>0 && rows[^1][1].ToInteger()==selected[1].ToInteger())
        {
            var newest=rows[^1];string size=newest[4].Cast(Affinity.Text).GetText();int space=size.IndexOf(' ');
            if(space>=0)long.TryParse(size.AsSpan(space+1),System.Globalization.NumberStyles.Integer,
                System.Globalization.CultureInfo.InvariantCulture,out pendingBytes);
            rows.RemoveAt(rows.Count-1);
        }
        for(int first=0;first<rows.Count;)
        {
            long level=rows[first][0].ToInteger();int end=first+1;
            while(end<rows.Count && rows[end][0].ToInteger()==level)end++;
            if(level%1024==1023)throw FtsVarint.Corrupt();
            int stop=first;long bytes=0;
            while(stop<end && stop-first<16)
            {
                var row=rows[stop];long start=row[2].ToInteger(),last=row[4].ToInteger();
                long size=start==0?row[5].ByteLength:Math.Max(0,last-start+1)*4096;
                if(stop-first>=2 && bytes+size>budgetBytes)break;
                bytes+=size;stop++;
            }
            bool preserveDeletes=sql.Scalar("SELECT 1 FROM "+table("segdir")+
                " WHERE level>?1 AND level<?2 LIMIT 1",I(level),I((level/1024+1)*1024)) is not null;
            writtenLeaves=MergeSelected(sql,table,rows.GetRange(first,stop-first),indexes,descending,level+1,preserveDeletes,nodeSize);
            // Our pending segment is already published. Native allocates its
            // slot only after merging the old siblings, so it starts at zero.
            sql.Write("UPDATE "+table("segdir")+" SET idx=idx-?1 WHERE level=?2",I(rows[stop-1][1].ToInteger()+1),I(level));
            // Native publishes the new sibling after its allocation merge.
            // A sparse old level can be small enough to promote immediately.
            if(pendingBytes>0)PromoteSegments(sql,table,level,pendingBytes);
            WorkDiagnostics.Count(WorkCounter.Fts4MergeSegments,stop-first);
            WorkDiagnostics.Count(WorkCounter.Fts4MergeInputEstimate,bytes);
            return true;
        }
        return false;
    }
}
