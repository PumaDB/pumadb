namespace PumaDB.Extensions;

internal sealed partial class FtsTable
{
    private sealed class PendingSavepoint(int undo,long[]? totals,bool dirty,string name,List<Fts5Index.Deletion> deletes,int deleteCount,long pendingRows,bool empty,bool pendingDelete,List<(FtsKey Key,long Rowid)>? secureDeletes)
    {
        internal int Undo=undo;
        internal readonly long[]? Totals=totals;
        internal readonly bool Dirty=dirty;
        internal readonly string Name=name;
        internal readonly List<Fts5Index.Deletion> Deletes=deletes;
        internal readonly int DeleteCount=deleteCount;
        internal readonly long PendingRows=pendingRows;
        internal readonly bool PendingDelete=pendingDelete;
        internal readonly bool Empty=empty;
        internal readonly List<(FtsKey Key,long Rowid)>? SecureDeletes=secureDeletes;
        internal readonly int SecureDeleteCount=secureDeletes?.Count??0;
        internal FtsIndex? Snapshot;
    }
    private Dictionary<(FtsKey Key,long Id),int>? _pendingLast;
    private void ClearPendingUndo(){_pendingUndo.Clear();_pendingLast=null;}
    private void ReindexPendingUndo()
    {
        _pendingLast??=[];_pendingLast.Clear();
        for(int i=0;i<_pendingUndo.Count;i++){var entry=_pendingUndo[i];var key=(entry.Key,entry.Id);int previous=_pendingLast.GetValueOrDefault(key,-1);_pendingUndo[i]=entry with{Previous=previous};_pendingLast[key]=i;}
    }
    private void LogPending(FtsKey key,long id,List<FtsPosition>? before)
    {
        int start=-1,checkpoints=0;foreach(var saved in _savepoints.Values)if(saved.Snapshot is null){start=Math.Max(start,saved.Undo);checkpoints++;}
        if(start<0)return; // Every remaining checkpoint owns its pre-flush view.
        // Short ordinary statements keep the cheap append-only journal. Long
        // statements and nested savepoints coalesce repeated changes to a row.
        if(_pendingLast is null && (_pendingUndo.Count>=1024 || checkpoints>1))ReindexPendingUndo();
        int previous=_pendingLast?.GetValueOrDefault((key,id),-1)??-1;
        if(previous>=start)return;
        if(_pendingLast is not null)_pendingLast[(key,id)]=_pendingUndo.Count;
        _pendingUndo.Add(new(key,id,before,previous));
    }
    private static FtsIndex CopyPending(FtsIndex index)
    {var copy=new FtsIndex();foreach(var (key,docs) in index.Terms)copy.Terms.Add(key,new(docs));return copy;}
    private static void RestorePending(FtsIndex index,PendingUndo undo)
    {
        if(!index.Terms.TryGetValue(undo.Key,out var docs)){if(undo.Before is null)return;index.Terms[undo.Key]=docs=[];}
        if(undo.Before is null){docs.Remove(undo.Id);if(docs.Count==0)index.Terms.Remove(undo.Key);}else docs[undo.Id]=undo.Before;
    }
    private void CapturePendingSavepoints()
    {
        // Native xSavepoint flushes pending terms into pager undo. Our cheap
        // statement savepoints instead retain only each checkpoint's original
        // pending image. Completed batches no longer remain chained in undo.
        foreach(var saved in _savepoints.Values)if(saved.Snapshot is null)
        {
            var snapshot=saved.Empty?new FtsIndex():CopyPending(_pending);
            if(!saved.Empty)for(int i=_pendingUndo.Count-1;i>=saved.Undo;i--)RestorePending(snapshot,_pendingUndo[i]);
            saved.Snapshot=snapshot;saved.Undo=0;
        }
        ClearPendingUndo();
    }
    private void ReleasePending(int id)
    {
        int first=_pendingUndo.Count;
        foreach(int key in _savepoints.Keys.Where(k=>k>=id).ToArray())
        {var saved=_savepoints[key];if(saved.Snapshot is null)first=Math.Min(first,saved.Undo);_savepoints.Remove(key);}
        int parent=-1;foreach(var saved in _savepoints.Values)if(saved.Snapshot is null)parent=Math.Max(parent,saved.Undo);
        if(parent<0){ClearPendingUndo();return;}
        if(_pendingLast is null)ReindexPendingUndo();
        // Restore the key map at the child's start, then retain only the first
        // change needed by its parent. Work is proportional to the child, not
        // all the earlier statements in an outer transaction/savepoint.
        for(int i=_pendingUndo.Count-1;i>=first;i--)
        {var entry=_pendingUndo[i];if(entry.Previous<0)_pendingLast!.Remove((entry.Key,entry.Id));else _pendingLast![(entry.Key,entry.Id)]=entry.Previous;}
        int write=first,count=_pendingUndo.Count;
        for(int i=first;i<count;i++)
        {
            var entry=_pendingUndo[i];var key=(entry.Key,entry.Id);int previous=_pendingLast!.GetValueOrDefault(key,-1);
            if(previous>=parent)continue;
            _pendingUndo[write]=entry with{Previous=previous};_pendingLast![key]=write++;
        }
        if(write<count)_pendingUndo.RemoveRange(write,count-write);
    }
}
