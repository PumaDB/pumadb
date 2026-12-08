using System.Buffers.Binary;
using System.Globalization;
using System.Runtime.CompilerServices;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Values;

namespace PumaDB.Extensions;

internal sealed partial class RtreeTable
{
    private sealed class Cursor(RtreeTable table):VirtualTableCursor
    {
        internal bool Leased;
        private Dictionary<long,int>? _levels;
        private readonly record struct CellReference(PackedNode Node,int Offset)
        {internal long Id=>BinaryPrimitives.ReadInt64BigEndian(Node.Data.Bytes[Offset..]);}
        private readonly List<(PackedNode Node,int Position)> _path=[];
        private readonly record struct SearchPoint(long NodeId,int Level,int Position,double Score,RtreeWithin Within);
        private List<SearchPoint>? _searchHeap;
        private SearchPoint? _searchFront;
        private CellReference? _point;
        private int[] _queueCounts=[];
        private readonly record struct Constraint(int Column,VirtualConstraintOperator Op,SqlValue Value)
        {
            internal readonly double Number=Value.ToReal();
            internal readonly bool Numeric=Value.Type is StorageClass.Real or StorageClass.Integer;
            internal readonly bool Exact=Value.Type==StorageClass.Real || Value.Type==StorageClass.Integer && Value.Integer is >=-9007199254740992 and <=9007199254740992;
        }
        private Constraint[] _constraints=[];
        private readonly List<(RtreeMatch Match,RtreeQueryContext Context)> _callbacks=[];
        private CellReference? _current;
        private SqlValue[]? _aux;
        private bool _active;
        private int _maximumLevel;
        private long _rollbackEpoch;
        private ulong _columnImage;
        public override bool Eof=>_current is null;
        public override long RowId {get{RefreshCurrent();return _current!.Value.Id;}}
        private void RefreshCurrent()
        {
            if(_columnImage==table._pager.ImageVersion)return;
            var current=_current!.Value;
            var node=Read(current.Node.Id,current.Node.Level);
            if((current.Offset-4)/table._cellSize>=node.Count)throw new EngineException(ResultCode.Abort,"query aborted");
            _current=new(node,current.Offset);
        }
        private PackedNode Read(long id,int level=-1)
        {
            // Remember levels independently of cache eviction. A corrupt cycle
            // cannot become a leaf merely because its old node was evicted.
            if(_levels is not null && _levels.TryGetValue(id,out int previous) && level>=0 && previous!=level)throw Corrupt();
            if(table._pager.ImageVersion!=table._readVersion)table.PrepareReadCache();
            var node=table.ReadPacked(id,level);if(_callbacks.Count!=0)(_levels??=[])[id]=node.Level;
            WorkDiagnostics.Count(WorkCounter.RtreeVisits);return node;
        }
        public override void Filter(int indexNumber,string? indexString,IReadOnlyList<VirtualTableArgument> arguments)
        {
            Reset();table.PrepareReadCache();_rollbackEpoch=table._rollbackEpoch;_columnImage=table._pager.ImageVersion;_active=true;table._readers++;
            var layout=table.ConstraintLayout(indexString,arguments.Count);
            if(_constraints.Length!=layout.Length)_constraints=new Constraint[layout.Length];int exactIndex=-1;
            for(int i=0;i<layout.Length;i++)
            {
                var (column,op)=layout[i];var value=arguments[i].Value;
                _constraints[i]=new(column,op,op==VirtualConstraintOperator.Match?value:value.ApplyAffinity(column<=0?Affinity.Integer:Affinity.Numeric));
                if(column<=0 && op==VirtualConstraintOperator.Equal && exactIndex<0)exactIndex=i;
                if(op==VirtualConstraintOperator.Match){var match=value.GetObject<RtreeMatch>()??throw new EngineException(ResultCode.Error,"SQL logic error");_callbacks.Add((match,new(){Parameters=match.Arguments,UserData=match.Binding.UserData}));}
            }
            if(_callbacks.Count!=0)_queueCounts=new int[42];
            var root=Read(1);_maximumLevel=root.Level+1;
            var exact=exactIndex<0?SqlValue.Null:_constraints[exactIndex].Value;
            if(exact.Type!=StorageClass.Null && _callbacks.Count==0)
            {
                var map=table._sql.ScalarModule(table.ShadowSql(ShadowStatement.Rowid),exact);
                if(map is { } node)
                {
                    var leaf=Read(node.ToInteger(),0);long rowid=exact.ToInteger();var bytes=leaf.Data.Bytes;
                    for(int at=4,i=0;i<leaf.Count;i++,at+=table._cellSize)
                    {
                        if(BinaryPrimitives.ReadInt64BigEndian(bytes[at..])!=rowid)continue;
                        // The shadow rowid seek already proved this equality.
                        // Other constraints still pass through the full filter.
                        if(_constraints.Length==1 || Pass(bytes,at,0))_point=new(leaf,at);
                        break;
                    }
                }
            }
            else if(_callbacks.Count==0)_path.Add((root,0));
            else AddSearch(new(1,root.Level+1,0,0,RtreeWithin.Partly));
            Next();
        }
        [MethodImpl(MethodImplOptions.AggressiveOptimization)]
        private bool Pass(ReadOnlySpan<byte> bytes,int offset,int level)
        {
            foreach(ref readonly var c in _constraints.AsSpan())
            {
                if(c.Op==VirtualConstraintOperator.Match)continue;
                if(c.Value.Type==StorageClass.Null)return false;
                if(c.Column<=0){if(level==0 && !Compare(SqlValue.Compare(I(BinaryPrimitives.ReadInt64BigEndian(bytes[offset..])),c.Value),c.Op))return false;continue;}
                int index=c.Column-1;
                if(level==0)
                {
                    double v=table.Coordinate(bytes,offset,index);
                    // rtreeLeafConstraint tests the requested relation
                    // directly. Validated coordinates cannot be NaN; exact
                    // numeric operands need neither a three-way comparison
                    // nor a second operator dispatch.
                    if(c.Exact)
                    {
                        bool pass=c.Op switch
                        {
                            VirtualConstraintOperator.Equal=>v==c.Number,
                            VirtualConstraintOperator.LessThan=>v<c.Number,
                            VirtualConstraintOperator.LessOrEqual=>v<=c.Number,
                            VirtualConstraintOperator.GreaterThan=>v>c.Number,
                            VirtualConstraintOperator.GreaterOrEqual=>v>=c.Number,
                            _=>true
                        };
                        if(!pass)return false;continue;
                    }
                    int compared=!c.Numeric?-1:
                        SqlValue.Compare(table._integer?I((long)v):SqlValue.FromReal(v),c.Value);
                    if(!Compare(compared,c.Op))return false;
                }
                else
                {
                    if(!c.Numeric)continue;
                    // rtreeNonleafConstraint reads only the bounding endpoint
                    // needed by an inequality. Equality needs both endpoints.
                    double n=c.Number;
                    switch(c.Op)
                    {
                        case VirtualConstraintOperator.Equal:
                            if(n<table.Coordinate(bytes,offset,index&~1) ||
                               n>table.Coordinate(bytes,offset,index|1))return false;
                            break;
                        case VirtualConstraintOperator.LessThan:
                            if(table.Coordinate(bytes,offset,index&~1)>=n)return false;break;
                        case VirtualConstraintOperator.LessOrEqual:
                            if(table.Coordinate(bytes,offset,index&~1)>n)return false;break;
                        case VirtualConstraintOperator.GreaterThan:
                            if(table.Coordinate(bytes,offset,index|1)<=n)return false;break;
                        case VirtualConstraintOperator.GreaterOrEqual:
                            if(table.Coordinate(bytes,offset,index|1)<n)return false;break;
                    }
                }
            }
            return true;
        }
        private static bool Compare(int c,VirtualConstraintOperator op)=>op switch{VirtualConstraintOperator.Equal=>c==0,VirtualConstraintOperator.GreaterThan=>c>0,VirtualConstraintOperator.GreaterOrEqual=>c>=0,VirtualConstraintOperator.LessThan=>c<0,VirtualConstraintOperator.LessOrEqual=>c<=0,_=>true};
        private bool EvaluateCell(CellReference cell,int level,SearchPoint parent,out double score,out RtreeWithin within)
        {
            score=-1;within=RtreeWithin.Fully;
            if(!Pass(cell.Node.Data.Bytes,cell.Offset,level))return false;
            Span<double> coordinates=stackalloc double[10];
            for(int d=0;d<2*table._dimensions;d++)coordinates[d]=table.Coordinate(cell.Node.Data.Bytes,cell.Offset,d);
            foreach(var (match,context) in _callbacks)
            {
                // Native iRowid is populated only for a leaf callback. On a
                // later internal-node callback it retains its previous value.
                if(level==0)context.RowId=cell.Id;
                context.Level=level;context.MaximumLevel=_maximumLevel;context.QueueCounts=_queueCounts;
                context.ParentScore=parent.Score;context.ParentWithin=parent.Within;
                context.Score=parent.Score;context.Within=parent.Within;
                match.Binding.Evaluate(context,coordinates[..(2*table._dimensions)]);
                if(context.Within==RtreeWithin.Outside)return false;
                score=score<0?context.Score:Math.Min(score,context.Score);
                within=(RtreeWithin)Math.Min((int)within,(int)context.Within);
            }
            score=Math.Max(0,score);return true;
        }
        private static int CompareSearch(SearchPoint a,SearchPoint b)
        {
            int score=a.Score.CompareTo(b.Score);
            return score!=0?score:a.Level.CompareTo(b.Level);
        }
        private SearchPoint? FirstSearch=>_searchFront??(_searchHeap is {Count:>0}?_searchHeap[0]:null);
        private void ReplaceFirst(SearchPoint point)
        {if(_searchFront is not null)_searchFront=point;else _searchHeap![0]=point;}
        private int PushHeap(SearchPoint point)
        {
            var heap=_searchHeap??=[];int at=heap.Count;heap.Add(point);
            while(at>0)
            {
                int parent=(at-1)/2;if(CompareSearch(point,heap[parent])>=0)break;
                heap[at]=heap[parent];at=parent;
            }
            heap[at]=point;return at;
        }
        private void AddSearch(SearchPoint point)
        {
            _queueCounts[point.Level]++;
            if(FirstSearch is not { } first || CompareSearch(point,first)<0)
            {
                if(_searchFront is { } previous)
                {
                    // rtreeSearchPointNew keeps a separate minimum. Its old
                    // minimum replaces the new placeholder at the heap root.
                    int slot=PushHeap(point);_searchHeap![slot]=previous;
                }
                _searchFront=point;
            }
            else PushHeap(point);
        }
        private void PopSearch()
        {
            var first=FirstSearch!.Value;_queueCounts[first.Level]--;
            if(_searchFront is not null){_searchFront=null;return;}
            var heap=_searchHeap!;var last=heap[^1];heap.RemoveAt(heap.Count-1);
            if(heap.Count==0)return;
            int at=0;
            while(at*2+1<heap.Count)
            {
                int child=at*2+1;
                if(child+1<heap.Count && CompareSearch(heap[child+1],heap[child])<0)child++;
                if(CompareSearch(heap[child],last)>=0)break;
                heap[at]=heap[child];at=child;
            }
            heap[at]=last;
        }
        public override void Next()
        {
            if(_rollbackEpoch!=table._rollbackEpoch)throw new EngineException(ResultCode.Abort,"query aborted");
            if(_callbacks.Count!=0 && _current is not null)PopSearch();
            _current=null;_aux=null;
            if(_callbacks.Count==0){table._db.Tick();NextOrdinary();return;}
            while(FirstSearch is { } parent)
            {
                table._db.Tick();
                var node=Read(parent.NodeId,Math.Max(0,parent.Level-1));
                if(parent.Level==0){_current=new(node,4+parent.Position*table._cellSize);return;}
                bool accepted=false;
                for(int position=parent.Position;position<node.Count;position++)
                {
                    var cell=new CellReference(node,4+position*table._cellSize);
                    if(!EvaluateCell(cell,parent.Level-1,parent,out double score,out var within))continue;
                    int level=parent.Level-1;long child=level==0?node.Id:cell.Id;
                    if(level>0 && (child==parent.NodeId || _searchHeap is not null && _searchHeap.Any(p=>p.Level>0 && p.NodeId==child)))throw Corrupt();
                    if(position+1==node.Count)PopSearch();
                    else ReplaceFirst(parent with{Position=position+1});
                    AddSearch(new(child,level,level==0?position:0,score,within));
                    accepted=true;break;
                }
                if(!accepted)PopSearch();
            }
        }
        [MethodImpl(MethodImplOptions.AggressiveOptimization)]
        private void NextOrdinary()
        {
            if(_point is { } point){_current=point;_point=null;return;}
            while(_path.Count!=0)
            {
                int last=_path.Count-1;var frame=_path[last];bool descended=false;var bytes=frame.Node.Data.Bytes;
                // Like rtreeStepToLeaf, scan rejected cells locally. Retain a
                // continuation only when yielding a leaf or descending a node.
                for(int position=frame.Position;position<frame.Node.Count;position++)
                {
                    var cell=new CellReference(frame.Node,4+table._cellSize*position);
                    if(!Pass(bytes,cell.Offset,frame.Node.Level))continue;
                    _path[last]=(frame.Node,position+1);
                    if(frame.Node.Level==0){_current=cell;return;}
                    foreach(var parent in _path)if(parent.Node.Id==cell.Id)throw Corrupt();
                    table._db.Tick();_path.Add((Read(cell.Id,frame.Node.Level-1),0));descended=true;break;
                }
                if(!descended)_path.RemoveAt(last);
            }
        }
        public override SqlValue Column(int ordinal)
        {
            RefreshCurrent();
            if(ordinal==0)return I(_current!.Value.Id);
            if(ordinal<=2*table._dimensions)
            {var cell=_current!.Value;double coordinate=table.Coordinate(cell.Node.Data.Bytes,cell.Offset,ordinal-1);return table._integer?I((long)coordinate):SqlValue.FromReal(coordinate);}
            _aux??=table._sql.OneModule(table.ShadowSql(ShadowStatement.Auxiliary),I(RowId))??throw Corrupt();return _aux[ordinal-2*table._dimensions+1];
        }
        public override void Dispose()
        {
            if(!Leased)return;
            // Retain one cleared ordinary cursor per table. The public virtual
            // iterator and its ownership/warmup path are unchanged. A nested
            // reader cannot rent this object until its former lease is closed.
            bool reusable=_callbacks.Count==0 && _constraints.Length<=2*table._dimensions+4;
            try{Reset();}
            finally{Leased=false;if(reusable)table._idleCursor??=this;}
        }
        private void Reset()
        {
            try{foreach(var (_,context) in _callbacks)if(context.DestroyQueryData is { } destroy)table._db.ReleaseCallback(()=>destroy(context.QueryData));}
            finally{if(_active){table._readers--;_active=false;}_callbacks.Clear();_levels?.Clear();_path.Clear();_searchHeap?.Clear();_searchFront=null;_point=null;Array.Clear(_queueCounts);Array.Clear(_constraints);_current=null;_aux=null;}
        }
    }
}
