using System.Buffers;
using PumaDB.Core;

namespace PumaDB.Storage;

public sealed partial class BtreeDatabase
{
    // A fresh, independently paged destination permits borrowing the source
    // cursor's record. Unlike table dividers, index interior keys are actual
    // records: remove a divider from its child, then promote its encoded body.
    // Payload retention is one page per level and one overflow-record scratch.
    // The ownership set retains the original reader's duplicate-page checks.
    private void CopyIndexFrom(uint root,BtreeDatabase source,uint sourceRoot,Action? progress)
    {
        if(ReferenceEquals(Pager,source.Pager) || root==1)throw new ArgumentException("A fresh destination index is required.");
        BeginMutation();var initial=ReadNode(root);
        if(initial.Table || !initial.Leaf || initial.Cells.Length!=0)throw Corrupt("Transfer destination is not empty.");
        int usable=UsableSize,maximumLocal=(usable-12)*64/255-23;
        bool autoVacuum=AutoVacuum;uint leafNumber=root;
        var leaf=new IndexTransferPage(Pager.PageSize,usable,true);
        var levels=new List<IndexTransferPage>();
        byte[]? scratch=null,divider=null;var visited=new HashSet<uint>();int sourceUsable=source.UsableSize;
        try{Visit(sourceRoot,0);}
        finally{if(scratch is not null)ArrayPool<byte>.Shared.Return(scratch,clearArray:true);}
        if(divider is not null)
        {
            // One final record followed a full leaf. Move that leaf's last
            // key up instead, and keep the pending record in the final leaf.
            byte[] final=divider;SplitLeaf(Pop(leaf,out _));
            int size=Math.Max(4,final.Length),at=leaf.Content-size;
            final.CopyTo(leaf.Bytes,at);Put16(leaf.Bytes,8,at);leaf.Count=1;leaf.Content=at;
        }
        Publish(leaf,leafNumber);
        if(levels.Count==0)return;
        uint right=leafNumber;
        for(int level=0;level<levels.Count;level++)
        {
            var page=levels[level];
            uint number=level==levels.Count-1?root:AllocatePage();
            Publish(page,number,right);right=number;
        }

        void Visit(uint number,int depth)
        {
            if(depth>64 || !visited.Add(number))throw Corrupt("Cyclic or multiply referenced index B-tree.");
            var node=source.ReadNode(number,sourceUsable);
            WorkDiagnostics.Count(WorkCounter.IndexTransferSourcePages);
            WorkDiagnostics.Maximum(WorkCounter.IndexTransferAncestorBytesPeak,(depth+1L)*source.Pager.PageSize);
            if(node.Table)throw Corrupt("Expected an index B-tree.");
            foreach(var cell in node.Cells)
            {
                if(!node.Leaf)Visit(cell.Child,depth+1);
                int at=cell.Offset+(node.Leaf?0:4);
                SqliteVarint.Read(node.Bytes.AsSpan(at),out int prefix);at+=prefix;
                var local=node.Bytes.AsSpan(at,cell.Local);
                if(cell.Overflow==0){Append(local);continue;}
                if(scratch is null || scratch.Length<cell.PayloadLength)
                {
                    byte[] next=ArrayPool<byte>.Shared.Rent(cell.PayloadLength);
                    if(scratch is not null)ArrayPool<byte>.Shared.Return(scratch,clearArray:true);
                    scratch=next;
                }
                var payload=scratch.AsSpan(0,cell.PayloadLength);local.CopyTo(payload);
                int copied=cell.Local;uint overflow=cell.Overflow;
                while(copied<payload.Length)
                {
                    source.CheckPage(overflow);
                    if(!visited.Add(overflow))throw Corrupt("Cyclic or multiply referenced overflow page.");
                    var bytes=source.Pager.BorrowPage(overflow);
                    int take=Math.Min(sourceUsable-4,payload.Length-copied);
                    WorkDiagnostics.Count(WorkCounter.IndexTransferOverflowBytes,take);
                    bytes.Slice(4,take).CopyTo(payload[copied..]);copied+=take;overflow=U32(bytes,0);
                }
                if(overflow!=0)throw Corrupt("Overflow chain is longer than its payload.");
                Append(payload);
            }
            if(!node.Leaf)Visit(node.Right,depth+1);
        }
        void Append(ReadOnlySpan<byte> record)
        {
            progress?.Invoke();
            WorkDiagnostics.Count(WorkCounter.IndexTransferRecords);
            WorkDiagnostics.Count(WorkCounter.IndexTransferRecordBytes,record.Length);
            WorkDiagnostics.Maximum(WorkCounter.IndexTransferScratchPeak,scratch?.Length??0);
            WorkDiagnostics.Maximum(WorkCounter.IndexTransferOwnershipPeak,visited.Count);
            if(divider is not null){SplitLeaf(divider);divider=null;}
            int size=CellSize(false,0,record.Length,usable);
            if(!leaf.Fits(size))
            {
                if(leaf.Count<2)throw Corrupt("Index transfer cannot divide an empty page.");
                // Retain one encoded divider until the next record proves
                // that a nonempty right leaf exists. Ordinary leaves stay
                // full; only the final single-record tail needs redistribution.
                divider=EncodeCell(leafNumber,false,0,record,usable:usable);
                int local=LocalPayload(record.Length,false,usable);
                int body=SqliteVarint.Length((ulong)record.Length)+local+(local<record.Length?4:0);
                if(body<divider.Length)divider=divider[..body];
                return;
            }
            int at=leaf.Content-size;var cell=leaf.Bytes.AsSpan(at,size);
            if(record.Length<=maximumLocal)
            {
                int prefix=SqliteVarint.Write(cell,(ulong)record.Length);
                record.CopyTo(cell[prefix..]);cell[(prefix+record.Length)..].Clear();
            }
            else EncodeCell(leafNumber,false,0,record,usable:usable).CopyTo(cell);
            Put16(leaf.Bytes,8+leaf.Count++*2,at);leaf.Content=at;
        }
        void SplitLeaf(ReadOnlySpan<byte> separator)
        {
            if(leafNumber==root)leafNumber=AllocatePage();
            Publish(leaf,leafNumber);Feed(0,leafNumber,separator);
            leaf.Clear();leafNumber=AllocatePage();
        }

        byte[] Pop(IndexTransferPage page,out uint child)
        {
            int at=U16(page.Bytes,page.Header+(page.Count-1)*2),body=at+(page.Leaf?0:4);
            child=page.Leaf?0:U32(page.Bytes,at);
            int length=checked((int)SqliteVarint.Read(page.Bytes.AsSpan(body),out int prefix));
            int local=LocalPayload(length,false,usable),bodySize=prefix+local+(local<length?4:0);
            byte[] separator=page.Bytes.AsSpan(body,bodySize).ToArray();
            // Tiny leaf cells are padded to four bytes. Interior bodies must
            // not carry that padding; their child pointer already exceeds it.
            int occupied=Math.Max(4,bodySize+(page.Leaf?0:4));
            page.Bytes.AsSpan(at,occupied).Clear();
            Put16(page.Bytes,page.Header+--page.Count*2,0);
            page.Content=at+occupied;return separator;
        }
        void Feed(int level,uint child,ReadOnlySpan<byte> separator)
        {
            WorkDiagnostics.Count(WorkCounter.IndexTransferPromotions);
            if(level>=64)throw Corrupt("Excessively deep transfer B-tree.");
            if(level==levels.Count)levels.Add(new(Pager.PageSize,usable,false));
            WorkDiagnostics.Maximum(WorkCounter.IndexTransferBufferPeak,(levels.Count+1L)*Pager.PageSize);
            var page=levels[level];int size=4+separator.Length;
            if(!page.Fits(size))
            {
                if(page.Count<2)throw Corrupt("Index transfer cannot divide an empty parent.");
                byte[] promote=Pop(page,out uint finalChild);
                uint parent=AllocatePage();Publish(page,parent,finalChild);
                Feed(level+1,parent,promote);page.Clear();
            }
            int at=page.Content-size;Put32(page.Bytes,at,child);
            separator.CopyTo(page.Bytes.AsSpan(at+4));
            Put16(page.Bytes,12+page.Count++*2,at);page.Content=at;
        }
        void Publish(IndexTransferPage page,uint number,uint right=0)
        {
            page.Bytes[0]=page.Leaf?(byte)10:(byte)2;
            Put16(page.Bytes,3,page.Count);Put16(page.Bytes,5,page.Content);
            if(!page.Leaf)Put32(page.Bytes,8,right);
            Pager.WritePage(number,page.Bytes);
            if(!autoVacuum)return;
            for(int i=0;i<page.Count;i++)
            {
                int at=U16(page.Bytes,page.Header+i*2);
                if(!page.Leaf){PutPointerMap(U32(page.Bytes,at),5,number);at+=4;}
                int length=checked((int)SqliteVarint.Read(page.Bytes.AsSpan(at),out int prefix));
                int local=LocalPayload(length,false,usable);
                if(local<length)PutPointerMap(U32(page.Bytes,at+prefix+local),3,number);
            }
            if(!page.Leaf)PutPointerMap(right,5,number);
        }
    }
    private sealed class IndexTransferPage(int pageSize,int usable,bool leaf)
    {
        internal readonly byte[] Bytes=new byte[pageSize];
        internal readonly bool Leaf=leaf;
        internal readonly int Header=leaf?8:12;
        private readonly int _usable=usable;
        internal int Count,Content=usable;
        internal bool Fits(int size)=>Content-size>=Header+(Count+1)*2;
        internal void Clear(){Bytes.AsSpan().Clear();Count=0;Content=_usable;}
    }
}
