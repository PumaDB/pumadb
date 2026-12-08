using PumaDB.Core;

namespace PumaDB.Storage;

public sealed partial class BtreeDatabase
{
    // An empty leaf root proves the whole table empty without decoding rows or
    // allocating a cursor. An interior root may have a right child even with
    // no separator cells, so it does not provide the same proof.
    internal bool HasEmptyRoot(uint root)
    {
        Pager.BeginRead();CheckPage(root);
        var bytes=ReadCursorPage(root,UsableSize).Span;int h=root==1?100:0;
        return bytes[h] is 10 or 13 && U16(bytes,h+3)==0;
    }

    // sqlite3BtreeCount: count cells per page, not decoded records or overflow
    // pages. Interior index cells are entries; table separators are not.
    internal long CountEntries(uint root, Action tick)
    {
        Pager.BeginRead();int usable=UsableSize;
        Span<uint> parents=stackalloc uint[64];Span<int> children=stackalloc int[64];
        uint page=root;int depth=0;long result=0,visited=0;bool? index=null;
        while(true)
        {
            tick();CheckPage(page);
            if(++visited>Pager.PageCount)throw Corrupt("Repeated B-tree pages while counting.");
            for(int i=0;i<depth;i++)if(parents[i]==page)throw Corrupt("Cyclic B-tree while counting.");
            var bytes=ReadCursorPage(page,usable).Span;int h=page==1?100:0;byte flags=bytes[h];
            bool isIndex=flags is 2 or 10,leaf=flags is 10 or 13;
            if(index.HasValue && index.Value!=isIndex)throw Corrupt("Mixed B-tree page kinds while counting.");
            index=isIndex;int count=U16(bytes,h+3);
            if(count==0 && page!=root)throw Corrupt("Empty non-root B-tree page.");
            WorkDiagnostics.Count(WorkCounter.CountPages);
            if(leaf || isIndex)result=checked(result+count);
            if(!leaf)
            {
                if(depth==parents.Length)throw Corrupt("Excessively deep B-tree while counting.");
                parents[depth]=page;children[depth++]=0;
                page=count==0?U32(bytes,h+8):U32(bytes,U16(bytes,h+12));continue;
            }
            while(true)
            {
                if(depth==0)return result;
                page=parents[depth-1];bytes=ReadCursorPage(page,usable).Span;h=page==1?100:0;count=U16(bytes,h+3);
                int child=++children[depth-1];
                if(child<=count){page=child==count?U32(bytes,h+8):U32(bytes,U16(bytes,h+12+child*2));break;}
                depth--;
            }
        }
    }
}
