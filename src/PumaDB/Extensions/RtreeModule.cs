using System.Buffers.Binary;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Schema;
using PumaDB.Sql;
using PumaDB.Storage;
using PumaDB.Values;
using PumaDB.Vm;

namespace PumaDB.Extensions;

// ext/rtree/rtree.c: fixed-width network-order nodes with the same three shadow
// tables. Split on minimum summed margin, then overlap/area (R*-tree).
internal sealed class RtreeModule(bool integer):VirtualTableModule
{
    public override bool IsShadowName(string suffix)=>suffix.ToLowerInvariant() is "node" or "parent" or "rowid";
    public override VirtualTable Connect(VirtualTableContext context,IReadOnlyList<string> arguments)=>new RtreeTable(context,arguments,integer,false);
    public override VirtualTable Create(VirtualTableContext context,IReadOnlyList<string> arguments)=>new RtreeTable(context,arguments,integer,true);
}
internal sealed partial class RtreeTable:VirtualTable
{
    private readonly Database _db;
    private readonly ShadowStore _sql;
    private readonly PagePager _pager;
    private readonly DatabaseSchema _schemaOwner;
    private SchemaCatalog? _validatedCatalog;
    private readonly string _schema;
    private string _name;
    private string? _transactionName;
    private readonly Dictionary<int,string> _savepointNames=[];
    private readonly string[] _columns;
    private readonly bool _integer;
    private readonly int _dimensions,_cellSize,_nodeSize,_capacity;
    private readonly long _estimatedRows;
    private readonly Dictionary<long,Node> _nodes=[];
    private readonly Dictionary<string,string> _tableNames=new(StringComparer.Ordinal);
    private string? _sqlName;
    private bool _reuseNodes;
    private int[]? _splitOrder,_splitBest;
    private double[]? _splitPrefix,_splitSuffix;
    private ulong _readVersion=ulong.MaxValue;
    private readonly HashSet<long> _dirty=[];
    private long _nextNode;
    private IReadOnlyList<SqlValue>? _newRow;
    private long _newRowId;
    private int _readers;
    private Cursor? _idleCursor;
    private long _rollbackEpoch;
    // The last published owner travels with a cell's immutable geometry. Only moved/new
    // cells need rowidWrite/parentWrite, as in native rtreeInsertCell/SplitNode.
    // Rebuilding a hash of every cell in every loaded node made point changes
    // pay for all of their unchanged siblings on each statement.
    private sealed class Cell(long id,double[] coordinates,long owner=0)
    {
        internal readonly long Id=id;
        internal readonly double[] Coordinates=coordinates;
        // Changed only after a successful mapping write. Mutations exclude
        // readers; failed publication discards the entire decoded cache.
        internal long Owner=owner;
    }
    private sealed class Node(long id,int level)
    {
        internal long Id=id,ParentId;internal int Level=level,EncodedCount,DirtyFrom;
        internal byte[]? WrittenBytes,EncodedBytes;
        internal Cell?[]? EncodedCells;
        internal List<Cell> Cells=[];
    }
    public override bool ReadOnly=>false;
    // Application geometry/query callbacks have their own guarded binding;
    // ordinary cursor operations can use the core's direct built-in path.
    internal override bool UsesManagedCallbacks=>false;
    public override bool Innocuous=>true;
    public override string Declaration=>"CREATE TABLE x("+string.Join(',',_columns.Select((c,i)=>ShadowStore.Quote(c)+(i==0?" INT":i<=2*_dimensions?_integer?" INT":" REAL":"")))+")";
    private string Table(string suffix)
    {if(_sqlName!=_name){_sqlName=_name;_tableNames.Clear();_shadowText=null;}if(!_tableNames.TryGetValue(suffix,out var name))_tableNames.Add(suffix,name=ShadowStore.Name(_schema,_name+"_"+suffix));return name;}
    private static SqlValue I(long n)=>SqlValue.FromInteger(n);
    private static EngineException Corrupt()=>new(ResultCode.CorruptVtab,"malformed RTREE index"){SqlDiagnostic="database disk image is malformed"};
    internal RtreeTable(VirtualTableContext context,IReadOnlyList<string> arguments,bool integer,bool create)
    {
        _db=context.Database;_sql=new(_db);_schema=context.Schema;_name=context.Name;_integer=integer;
        _schemaOwner=_db.Schemas[_schema];_pager=_schemaOwner.Pager;
        var columns=new List<string>();var names=new List<string>();int aux=0,coords=0;
        foreach(var argument in arguments)
        {
            var tokens=SqlTokenizer.Tokenize(argument);bool extra=tokens.Count>0 && tokens[0].Text=="+";
            if(extra && columns.Count==0)throw new EngineException(ResultCode.Error,"near \"+\": syntax error");
            var token=tokens[extra?1:0];names.Add(token.Text);columns.Add(SqlText.UnquoteIdentifier(token.Text));
            if(extra)aux++;else if(aux!=0)throw new EngineException(ResultCode.Error,"Auxiliary rtree columns must be last");else coords++;
        }
        if(columns.Count>100)throw new EngineException(ResultCode.Error,"Too many columns for an rtree table");
        if(coords<3)throw new EngineException(ResultCode.Error,"Too few columns for an rtree table");
        if(coords>11)throw new EngineException(ResultCode.Error,"Too many columns for an rtree table");
        if((coords&1)==0)throw new EngineException(ResultCode.Error,"Wrong number of columns for an rtree table");
        _=SqlParser.ParseForExecution("CREATE TABLE x("+string.Join(',',names)+")");
        _columns=columns.ToArray();_dimensions=(coords-1)/2;_cellSize=8+8*_dimensions;
        try
        {
            if(create)
            {
                int pageSize=(int)_db.Query("PRAGMA "+ShadowStore.Quote(_schema)+".page_size")[0][0].Integer;
                _nodeSize=Math.Min(pageSize-64,4+51*_cellSize);
                _db.Execute("CREATE TABLE "+Table("rowid")+"(rowid INTEGER PRIMARY KEY,nodeno"+string.Concat(Enumerable.Range(0,aux).Select(i=>",a"+i))+");CREATE TABLE "+Table("node")+"(nodeno INTEGER PRIMARY KEY,data);CREATE TABLE "+Table("parent")+"(nodeno INTEGER PRIMARY KEY,parentnode)");
                _sql.WriteModule(new("INSERT INTO "+Table("node")+" VALUES(1,?1)"),SqlValue.FromOwnedBytes(StorageClass.Blob,new byte[_nodeSize]));
            }
            else _nodeSize=_sql.OneModule(new("SELECT length(data) FROM "+Table("node")+" WHERE nodeno=1"))?[0].ToInteger() is long n?(int)n:throw Corrupt();
            if(_nodeSize<448)throw new EngineException(ResultCode.CorruptVtab,$"undersize RTree blobs in \"{_name}_node\"");
            if(_nodeSize>65536)throw Corrupt();_capacity=(_nodeSize-4)/_cellSize;
            // SQLite prepares every shadow write at connect time. Normally our
            // lazy slots avoid unused programs; triggers require the complete
            // dependency check, including writes that this tree has not needed.
            ValidateShadowPrograms();
            // rtreeQueryStat1 uses only this schema's rowid shadow statistics.
            // An absent sqlite_stat1 has a different default from an existing
            // table with no entry. Avoid preparing SQL on the common former path.
            _estimatedRows=ReadRowEstimate();
            ReadPacked(1);Clear();
        }
        catch{_sql.Dispose();throw;}
    }
    private void Clear(){_nodes.Clear();_dirty.Clear();_nextNode=0;_newRow=null;}
    private long ReadRowEstimate()
    {
        // sqlite3_table_column_metadata accepts a virtual table for this
        // existence check. A malformed virtual stat1 must reach the SQL
        // validation below, rather than taking the absent-table default.
        if(!_schemaOwner.Catalog.Tables.TryGetValue("sqlite_stat1",out var table) &&
            !_schemaOwner.Catalog.VirtualTables.ContainsKey("sqlite_stat1"))return 1_048_576;
        var name=SqlValue.FromText(_name+"_rowid");
        // Like the core statistics reader, read the canonical metadata records
        // directly. Keep the SQL path for observable callbacks or a customized
        // stat1 schema, where affinity, collation or index order may matter.
        if(table is not null && _db.Authorizer is null && !_db.TraceEnabled && !_db.HasProgress && !_db.HasApplicationCollations &&
            !table.WithoutRowid && table.Columns.Count==3 &&
            table.Columns[0].Name=="tbl" && table.Columns[1].Name=="idx" && table.Columns[2].Name=="stat" &&
            table.Columns.All(static c=>c.Affinity==Affinity.Blob && c.Collation=="BINARY" && c.GeneratedSql is null) &&
            !_schemaOwner.Catalog.Indexes.Values.Any(static i=>SchemaNames.Equal(i.TableName,"sqlite_stat1")))
        {
            var tree=_schemaOwner.Tree;var cursor=tree.CreateReadCursor(table.RootPage);
            for(bool found=cursor.SeekPosition(long.MinValue);found;found=cursor.NextPosition())
            {
                _db.Tick();
                var values=RecordCodec.Decode(cursor.CurrentRecord(out _),tree.Encoding);
                if(values.Length>=3 && SqlValue.Compare(values[0],name)==0)return Math.Max(100,values[2].ToInteger());
            }
            return 100;
        }
        // rtreeQueryStat1 uses ordinary prepare_v2, unlike the NO_VTAB
        // preparation of real shadow writes in rtreeSqlInit.
        return Math.Max(100,_sql.Scalar("SELECT stat FROM "+ShadowStore.Name(_schema,"sqlite_stat1")+" WHERE tbl=?1",name)?.ToInteger()??100);
    }
    private void ValidateShadowPrograms()
    {
        var catalog=_schemaOwner.Catalog;
        if(ReferenceEquals(_validatedCatalog,catalog))return;
        if(catalog.Triggers.Values.Any(trigger=>SchemaNames.Equal(trigger.TableName,_name+"_node") ||
            SchemaNames.Equal(trigger.TableName,_name+"_parent") || SchemaNames.Equal(trigger.TableName,_name+"_rowid")))
        {
            _sql.Dispose();
            foreach(var statement in new[]{ShadowStatement.WriteNode,ShadowStatement.InsertRow,ShadowStatement.MoveRow,
                ShadowStatement.WriteParent,ShadowStatement.DeleteNode,ShadowStatement.DeleteParent,ShadowStatement.DeleteRow})
            {
                var program=_sql.PrepareModule(ShadowSql(statement));
                var previous=_db.CurrentStatement;
                try
                {
                    _db.CurrentStatement=program;
                    switch(program.Program.Command)
                    {
                        case InsertCommand {Binding:{ } insert}:_db.PrepareDmlTriggers(insert.Target,TriggerEvent.Insert);break;
                        case UpdateCommand {Binding:{ } update}:_db.PrepareDmlTriggers(update.Target,TriggerEvent.Update,update.Names);break;
                        case DeleteCommand delete:_db.PrepareDmlTriggers(_db.ResolveTable(delete.Table),TriggerEvent.Delete);break;
                    }
                }
                finally{_db.CurrentStatement=previous;}
            }
        }
        _validatedCatalog=catalog;
    }
    private void PrepareReadCache()
    {
        var pager=_pager;pager.BeginRead();
        if(pager.ImageVersion!=_readVersion){ClearReadNodes();_readVersion=pager.ImageVersion;}
        while(_readBytes>ReadBudget)RemoveReadNode((_readLeaves.Last??_readBranches.Last!).Id);
    }
    private Node Load(long id,int level=-1)
    {
        if(_nodes.TryGetValue(id,out var found)){if(level>=0 && found.Level!=level)throw Corrupt();return found;}
        if(_reuseNodes && FindReadNode(id,level)?.Decoded is { } cached)
        {
            // rtree.c reuses its cached mutation nodes. Update excludes active
            // spatial readers; cursors retain independent packed snapshots.
            // Failure discards the cache, and pager image changes invalidate
            // it before another mutation can see rolled-back coordinates.
            cached.WrittenBytes=null;_nodes.Add(id,cached);return cached;
        }
        var node=DecodeNode(ReadPacked(id,level));_nodes.Add(id,node);return node;
    }
    private int ParentLevel(long id)
    {
        var seen=new HashSet<long>();long at=id;int distance=0;
        while(at!=1){if(!seen.Add(at) || ++distance>40)throw Corrupt();at=_sql.ScalarModule(ShadowSql(ShadowStatement.Parent),I(at))?.Integer??throw Corrupt();}
        int level=Load(1).Level-distance;if(level<0)throw Corrupt();return level;
    }
    private Node Allocate(int level)
    {
        if(_nextNode==0)_nextNode=_sql.ScalarModule(ShadowSql(ShadowStatement.MaximumNode))?.ToInteger()??0;
        var node=new Node(checked(++_nextNode),level);_nodes.Add(node.Id,node);_dirty.Add(node.Id);return node;
    }
    private void MarkDirty(Node node,int from=0)
    {
        node.DirtyFrom=Math.Min(node.DirtyFrom,from);_dirty.Add(node.Id);
    }
    private void Flush()
    {
        foreach(long id in _dirty)
        {
            var node=_nodes[id];var bytes=node.EncodedBytes??=new byte[_nodeSize];
            var encoded=node.EncodedCells??=new Cell?[_capacity];
            BinaryPrimitives.WriteUInt16BigEndian(bytes,(ushort)(id==1?node.Level:0));BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(2),(ushort)node.Cells.Count);
            // nodeOverwriteCell/nodeInsertCell touch the changed suffix.
            // Earlier slots still have their published identity and owner.
            // A newly decoded node or reordered split starts at zero.
            WorkDiagnostics.Count(WorkCounter.RtreePublicationSlots,node.Cells.Count-node.DirtyFrom);
            for(int i=node.DirtyFrom,at=4+node.DirtyFrom*_cellSize;i<node.Cells.Count;i++,at+=_cellSize)
            {
                var cell=node.Cells[i];
                // nodeOverwriteCell/nodeInsertCell patch changed packed cells.
                // Cached cell geometry is immutable, so identity proves that
                // this position's coordinates and rowid need no re-encoding.
                // A cell unchanged at its published position still belongs
                // to that node. Moving it changes the slot/node identity.
                if(ReferenceEquals(encoded[i],cell))continue;
                WorkDiagnostics.Count(WorkCounter.RtreeEncodedCellBytes,_cellSize);
                BinaryPrimitives.WriteInt64BigEndian(bytes.AsSpan(at),cell.Id);
                for(int j=0;j<cell.Coordinates.Length;j++)BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(at+8+j*4),_integer?(int)cell.Coordinates[j]:BitConverter.SingleToInt32Bits((float)cell.Coordinates[j]));
                if(node.Level==0 && _newRow is not null && _newRowId==cell.Id)
                {
                    // Like native rowidWrite, publish the selected leaf once.
                    // A placeholder mapping to root 1 caused a second write.
                    int auxiliary=_columns.Length-1-2*_dimensions;
                    if(auxiliary==0)_sql.WriteModule(ShadowSql(ShadowStatement.InsertRow),I(cell.Id),I(id));
                    else
                    {
                        var args=new SqlValue[2+auxiliary];args[0]=I(cell.Id);args[1]=I(id);
                        for(int j=0;j<auxiliary;j++)args[j+2]=_newRow[2*_dimensions+1+j];
                        _sql.WriteModule(ShadowSql(ShadowStatement.InsertRow),args);
                    }
                    _newRow=null;cell.Owner=id;
                }
                else if(cell.Owner!=id)
                {
                    if(node.Level==0)_sql.WriteModule(ShadowSql(ShadowStatement.MoveRow),I(id),I(cell.Id));
                    else
                    {
                        _sql.WriteModule(ShadowSql(ShadowStatement.WriteParent),I(cell.Id),I(id));
                        // Native nodeParentIndex retains the acquired parent.
                        // A moved child's cached relationship changes only
                        // after its shadow mapping has been published.
                        if(_nodes.TryGetValue(cell.Id,out var child))child.ParentId=id;
                        else if(_readNodes.TryGetValue(cell.Id,out var cached) && cached.Decoded is { } decoded)decoded.ParentId=id;
                    }
                    cell.Owner=id;
                }
                encoded[i]=node.Cells[i];
            }
            // New buffers start zeroed. Appends leave the unused tail intact;
            // deletions need clear only the cells that ceased to be live.
            if(node.Cells.Count<node.EncodedCount)
            {
                int removed=node.EncodedCount-node.Cells.Count;
                bytes.AsSpan(4+node.Cells.Count*_cellSize,removed*_cellSize).Clear();
                encoded.AsSpan(node.Cells.Count,removed).Clear();
            }
            node.EncodedCount=node.Cells.Count;
            _sql.WriteModule(ShadowSql(ShadowStatement.WriteNode),I(id),SqlValue.BorrowBlob(bytes));
            // A hostile shadow trigger can suppress publication while the SQL
            // statement succeeds. Never publish that unwritten node in cache.
            if(_db.Changes==0)throw Corrupt();
            WorkDiagnostics.Count(WorkCounter.RtreePublishedNodes);
            WorkDiagnostics.Count(WorkCounter.RtreePublishedBytes,_nodeSize);
            node.WrittenBytes=bytes;
            node.DirtyFrom=node.Cells.Count;
        }
        _dirty.Clear();
    }
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static double Area(double[] a)
    {
        // cellArea unrolls fixed-dimensional rectangles. Preserve our existing
        // arithmetic order; the common 2D case needs no loop or running product.
        if(a.Length==4)return (a[1]-a[0])*(a[3]-a[2]);
        double area=1;for(int i=0;i<a.Length;i+=2)area*=a[i+1]-a[i];return area;
    }
    private static double Margin(double[] a){double result=0;for(int i=0;i<a.Length;i+=2)result+=a[i+1]-a[i];return result;}
    private static double[] Union(double[] a,double[] b){var c=new double[a.Length];for(int i=0;i<c.Length;i+=2){c[i]=Math.Min(a[i],b[i]);c[i+1]=Math.Max(a[i+1],b[i+1]);}return c;}
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static double UnionArea(double[] a,double[] b)
    {
        if(a.Length==4)return (Math.Max(a[1],b[1])-Math.Min(a[0],b[0]))*(Math.Max(a[3],b[3])-Math.Min(a[2],b[2]));
        double area=1;for(int i=0;i<a.Length;i+=2)area*=Math.Max(a[i+1],b[i+1])-Math.Min(a[i],b[i]);return area;
    }
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool Contains(double[] a,double[] b)
    {
        if(a.Length==4)return !(a[0]>b[0] || a[1]<b[1] || a[2]>b[2] || a[3]<b[3]);
        for(int i=0;i<a.Length;i+=2)if(a[i]>b[i] || a[i+1]<b[i+1])return false;return true;
    }
    private static double[] Bounds(IEnumerable<Cell> cells){double[]? result=null;foreach(var cell in cells){if(result is null)result=(double[])cell.Coordinates.Clone();else for(int i=0;i<result.Length;i+=2){result[i]=Math.Min(result[i],cell.Coordinates[i]);result[i+1]=Math.Max(result[i+1],cell.Coordinates[i+1]);}}return result??throw Corrupt();}
    private static bool RefreshBounds(Node parent,int at,Node child)
    {
        if(child.Cells.Count==0)throw Corrupt();
        var previous=parent.Cells[at];Span<double> bounds=stackalloc double[10];
        bounds=bounds[..previous.Coordinates.Length];child.Cells[0].Coordinates.CopyTo(bounds);
        for(int i=1;i<child.Cells.Count;i++)
        {
            var coordinates=child.Cells[i].Coordinates;
            for(int j=0;j<bounds.Length;j+=2){bounds[j]=Math.Min(bounds[j],coordinates[j]);bounds[j+1]=Math.Max(bounds[j+1],coordinates[j+1]);}
        }
        // fixBoundingBox computes the same union. A non-boundary deletion
        // need not allocate another immutable cell or publish identical bytes.
        // Continue validating ancestors even when this node is unchanged.
        if(System.Runtime.InteropServices.MemoryMarshal.AsBytes(bounds).SequenceEqual(
            System.Runtime.InteropServices.MemoryMarshal.AsBytes(previous.Coordinates.AsSpan())))
        {WorkDiagnostics.Count(WorkCounter.RtreeUnchangedBounds);return false;}
        parent.Cells[at]=new(child.Id,bounds.ToArray(),previous.Owner);return true;
    }
    private static double Overlap(double[] a,double[] b){double n=1;for(int i=0;i<a.Length;i+=2)n*=Math.Max(0,Math.Min(a[i+1],b[i+1])-Math.Max(a[i],b[i]));return n;}
    private Node? Insert(Node node,Cell cell,int level)
    {
        _db.Tick();
        if(node.Level<level)throw Corrupt();
        if(node.Level==level){MarkDirty(node,node.Cells.Count);node.Cells.Add(cell);}
        else
        {
            if(node.Cells.Count==0)throw Corrupt();int chosen=0;double best=double.PositiveInfinity,area=double.PositiveInfinity;
            // Native ChooseLeaf first chooses the smallest containing cell.
            // Avoid allocating a union rectangle for each candidate.
            bool contained=false;var candidates=CollectionsMarshal.AsSpan(node.Cells);var coordinates=cell.Coordinates;
            WorkDiagnostics.Count(WorkCounter.RtreeChooseCells,candidates.Length);
            // ChooseLeaf scans a stable node. No list mutation occurs until
            // after selection; borrow its cell array for these two passes.
            for(int i=0;i<candidates.Length;i++)
            {
                var bounds=candidates[i].Coordinates;if(!Contains(bounds,coordinates))continue;
                double a=Area(bounds);if(!contained || a<area){contained=true;chosen=i;area=a;}
            }
            if(!contained)
            {
                WorkDiagnostics.Count(WorkCounter.RtreeChooseCells,candidates.Length);
                for(int i=0;i<candidates.Length;i++){var bounds=candidates[i].Coordinates;double a=Area(bounds),growth=UnionArea(bounds,coordinates)-a;if(i==0 || growth<best || growth==best && a<area){chosen=i;best=growth;area=a;}}
            }
            var previous=candidates[chosen];var child=Load(previous.Id,node.Level-1);var sibling=Insert(child,cell,level);
            if(sibling is not null){node.Cells[chosen]=new(child.Id,Bounds(child.Cells),previous.Owner);node.Cells.Add(new(sibling.Id,Bounds(sibling.Cells)));MarkDirty(node,chosen);}
            else if(!Contains(previous.Coordinates,cell.Coordinates)){node.Cells[chosen]=new(child.Id,Union(previous.Coordinates,cell.Coordinates),previous.Owner);MarkDirty(node,chosen);}
        }
        if(node.Cells.Count<=_capacity)return null;
        return Split(node);
    }
    private Node Split(Node node)
    {
        WorkDiagnostics.Count(WorkCounter.RtreeSplits);
        int count=node.Cells.Count,width=2*_dimensions,minimum=Math.Max(1,_capacity/3),splitAt=minimum;double bestMargin=double.PositiveInfinity;
        _splitOrder??=new int[_capacity+1];_splitBest??=new int[_capacity+1];
        _splitPrefix??=new double[(_capacity+1)*width];_splitSuffix??=new double[(_capacity+1)*width];
        // The default format has at most 51 cells. Keep merge scratch local;
        // unusually large imported nodes retain a bounded per-split fallback.
        Span<int> sortScratch=count<=128?stackalloc int[count]:new int[count];
        void Order(int key,Span<int> scratch)
        {
            for(int i=0;i<count;i++)_splitOrder[i]=i;
            // Native SortByDimension sorts once per dimension: lower bound,
            // then upper bound. Its merge selects the right half on a full
            // tie, equivalent to reverse original order for equal rectangles.
            SortByDimension(_splitOrder.AsSpan(0,count),scratch,CollectionsMarshal.AsSpan(node.Cells),key);
            node.Cells[_splitOrder[0]].Coordinates.CopyTo(_splitPrefix,0);
            node.Cells[_splitOrder[count-1]].Coordinates.CopyTo(_splitSuffix,(count-1)*width);
            for(int i=1;i<count;i++)for(int j=0;j<width;j++)
            {
                double a=_splitPrefix[(i-1)*width+j],b=node.Cells[_splitOrder[i]].Coordinates[j];
                _splitPrefix[i*width+j]=(j&1)==0?Math.Min(a,b):Math.Max(a,b);
                int k=count-1-i;a=_splitSuffix[(k+1)*width+j];b=node.Cells[_splitOrder[k]].Coordinates[j];
                _splitSuffix[k*width+j]=(j&1)==0?Math.Min(a,b):Math.Max(a,b);
            }
        }
        // splitNodeStartree evaluates every split in each dimension's order,
        // choosing by overlap/area within the minimum-margin dimension. Reuse
        // bounded prefix/suffix unions rather than rebuilding each rectangle.
        for(int d=0;d<_dimensions;d++)
        {
            Order(2*d,sortScratch);double margin=0,bestOverlap=double.PositiveInfinity,bestArea=double.PositiveInfinity;int selected=minimum;
            for(int n=minimum;n<=count-minimum;n++)
            {
                double overlap=1,a=1,b=1,leftMargin=0,rightMargin=0;
                for(int j=0;j<width;j+=2)
                {
                    int x=(n-1)*width+j,y=n*width+j;double leftExtent=_splitPrefix[x+1]-_splitPrefix[x],rightExtent=_splitSuffix[y+1]-_splitSuffix[y];
                    overlap*=Math.Max(0,Math.Min(_splitPrefix[x+1],_splitSuffix[y+1])-Math.Max(_splitPrefix[x],_splitSuffix[y]));a*=leftExtent;b*=rightExtent;leftMargin+=leftExtent;rightMargin+=rightExtent;
                }
                margin+=leftMargin;margin+=rightMargin;
                double area=a+b;if(n==minimum || overlap<bestOverlap || overlap==bestOverlap && area<bestArea){selected=n;bestOverlap=overlap;bestArea=area;}
            }
            if(d==0 || margin<bestMargin){bestMargin=margin;splitAt=selected;Array.Copy(_splitOrder,_splitBest,count);}
        }
        var right=Allocate(node.Level);List<Cell> left=new(splitAt);
        for(int i=0;i<count;i++)if(i<splitAt)left.Add(node.Cells[_splitBest[i]]);else right.Cells.Add(node.Cells[_splitBest[i]]);
        node.Cells=left;MarkDirty(node);return right;
    }
    private static void SortByDimension(Span<int> indices,Span<int> scratch,ReadOnlySpan<Cell> cells,int key)
    {
        if(indices.Length<=1)return;
        int half=indices.Length/2;
        SortByDimension(indices[..half],scratch,cells,key);
        SortByDimension(indices[half..],scratch,cells,key);
        indices[..half].CopyTo(scratch);
        int left=0,right=half,output=0;
        while(left<half && right<indices.Length)
        {
            var a=cells[scratch[left]].Coordinates;var b=cells[indices[right]].Coordinates;
            if(a[key]<b[key] || a[key]==b[key] && a[key+1]<b[key+1])
                indices[output++]=scratch[left++];
            else indices[output++]=indices[right++];
        }
        // The unconsumed right half is already at its final position.
        scratch.Slice(left,half-left).CopyTo(indices[output..]);
    }
    private void InsertCell(Cell cell,int level=0)
    {
        var root=Load(1);var right=Insert(root,cell,level);if(right is null)return;
        var left=Allocate(root.Level);left.Cells=root.Cells;root.Level++;root.Cells=[new(left.Id,Bounds(left.Cells)),new(right.Id,Bounds(right.Cells))];MarkDirty(root);
    }
    private void DropNode(Node node)
    {_sql.WriteModule(ShadowSql(ShadowStatement.DeleteNode),I(node.Id));_sql.WriteModule(ShadowSql(ShadowStatement.DeleteParent),I(node.Id));_nodes.Remove(node.Id);RemoveReadNode(node.Id);_dirty.Remove(node.Id);}
    private static int CellIndex(Node node,long id)
    {
        for(int i=0;i<node.Cells.Count;i++)if(node.Cells[i].Id==id)return i;
        return -1;
    }
    private void Delete(long rowid,long? leafId=null)
    {
        leafId??=_sql.ScalarModule(ShadowSql(ShadowStatement.Rowid),I(rowid))?.Integer;if(leafId is null)return;
        var leaf=Load(leafId.Value);int index=CellIndex(leaf,rowid);if(leaf.Level!=0 || index<0)throw Corrupt();
        leaf.Cells.RemoveAt(index);MarkDirty(leaf,index);_sql.WriteModule(ShadowSql(ShadowStatement.DeleteRow),I(rowid));
        List<Node>? reinsert=null;var current=leaf;
        while(current.Id!=1)
        {
            long parentId=current.ParentId;
            if(parentId==0)parentId=current.ParentId=_sql.ScalarModule(ShadowSql(ShadowStatement.Parent),I(current.Id))?.Integer??throw Corrupt();
            var parent=Load(parentId);int at=CellIndex(parent,current.Id);if(at<0)throw Corrupt();
            if(current.Cells.Count<Math.Max(1,_capacity/3))
            {parent.Cells.RemoveAt(at);(reinsert??=[]).Add(current);DropNode(current);MarkDirty(parent,at);}
            else if(RefreshBounds(parent,at,current))MarkDirty(parent,at);
            current=parent;
        }
        var root=Load(1);while(root.Level>0 && root.Cells.Count==1){var child=Load(root.Cells[0].Id,root.Level-1);root.Cells=child.Cells;root.Level--;DropNode(child);MarkDirty(root);}
        if(root.Cells.Count==0){root.Level=0;MarkDirty(root);}
        // Native removeNode/reinsertNodeContent retains each removed node's
        // height. Its children stay intact; flattening an internal subtree
        // rewrote every descendant row and discarded the existing geometry.
        if(reinsert is not null)foreach(var node in reinsert)foreach(var cell in node.Cells)
        {WorkDiagnostics.Count(WorkCounter.RtreeReinsertedCells);InsertCell(cell,node.Level);}
    }
    public override long Update(VirtualTableUpdate update)
    {
        ValidateShadowPrograms();
        if(_readers!=0 || _reuseNodes)throw new EngineException(ResultCode.LockedVtab,"database table is locked");Clear();PrepareReadCache();_reuseNodes=true;bool success=false;
        try
        {
            if(update.Delete){Delete(update.OldRowId!.Value);Flush();success=true;return 0;}
            var values=update.Values!;long id=values[0].Type==StorageClass.Null?update.NewRowId??_sql.NewRowId(Table("rowid"),"rowid"):values[0].ToInteger();
            var coords=new double[2*_dimensions];for(int i=0;i<coords.Length;i++)
            {
                var value=values[i+1];if(_integer)coords[i]=Math.Clamp(value.ToInteger(),int.MinValue,int.MaxValue);else{double d=value.ToReal();float f=(float)d;if((i&1)==0 && f>d)f=MathF.BitDecrement(f);if((i&1)==1 && f<d)f=MathF.BitIncrement(f);coords[i]=f;}
            }
            for(int i=0;i<coords.Length;i+=2)if(coords[i]>coords[i+1])throw new EngineException(ResultCode.Constraint,$"rtree constraint failed: {_name}.({_columns[i+1]}<={_columns[i+2]})");
            var mapping=_sql.ScalarModule(ShadowSql(ShadowStatement.Rowid),I(id));bool exists=mapping is not null;
            if(update.OldRowId==id && mapping is not null)
            {
                var leaf=Load(mapping.Value.ToInteger(),0);int at=CellIndex(leaf,id);if(at<0)throw Corrupt();var cell=leaf.Cells[at];
                if(coords.AsSpan().SequenceEqual(cell.Coordinates))
                {
                    int auxiliary=_columns.Length-1-coords.Length;
                    if(auxiliary>0)
                    {
                        SqlValue[] args=new SqlValue[auxiliary+1];args[0]=I(id);
                        for(int i=0;i<auxiliary;i++)args[i+1]=values[coords.Length+1+i];
                        _sql.WriteModule(ShadowSql(ShadowStatement.WriteAuxiliary),args);
                    }
                    success=true;return id;
                }
            }
            if(exists && update.OldRowId!=id){if(update.Conflict!=ConflictAction.Replace)throw new EngineException(ResultCode.Constraint,"UNIQUE constraint failed: "+_name+"."+_columns[0]);Delete(id);Flush();}
            // Mutation-local nodes retain the delete result until insertion.
            // Publish each final node once. A preceding conflicting-row delete
            // still flushes above because it can move the old row's mapping.
            if(update.OldRowId is long old)Delete(old,old==id?mapping?.ToInteger():null);
            // xUpdate's owned input survives this synchronous mutation. Keep
            // it only until rowidWrite; ordinary two-column mappings need no
            // separately allocated argument array.
            _newRow=values;_newRowId=id;
            InsertCell(new(id,coords));Flush();if(_newRow is not null)throw Corrupt();success=true;return id;
        }
        finally
        {
            if(success)
            {
                foreach(var node in _nodes.Values)CacheDecoded(node);
                _readVersion=_pager.ImageVersion;
            }
            else{ClearReadNodes();_readVersion=ulong.MaxValue;}
            _reuseNodes=false;Clear();
        }
    }
    public override void BestIndex(VirtualIndexInfo info)
    {
        ValidateShadowPrograms();
        var selected=new List<string>();int arg=0;bool unique=false;
        foreach(var c in info.Constraints)
        {
            if(!c.Usable || c.IsIn || c.Column>2*_dimensions)continue;
            if(c.Operator==VirtualConstraintOperator.Match || c.Operator is VirtualConstraintOperator.Equal or VirtualConstraintOperator.GreaterThan or VirtualConstraintOperator.GreaterOrEqual or VirtualConstraintOperator.LessThan or VirtualConstraintOperator.LessOrEqual)
            {c.ArgumentIndex=++arg;c.Omit=true;selected.Add(c.Column+":"+(int)c.Operator);unique|=c.Column<=0 && c.Operator==VirtualConstraintOperator.Equal;}
        }
        info.IndexString=string.Join(',',selected);info.Unique=unique;info.EstimatedRows=unique?1:Math.Max(1,_estimatedRows>>(Math.Min(20,arg)));info.EstimatedCost=unique?30:info.EstimatedRows*6.0;
    }
    public override VirtualTableCursor Open()
    {
        WorkDiagnostics.Count(WorkCounter.RtreeCursorReuses,_idleCursor is null?0:1);
        var cursor=_idleCursor??new Cursor(this);_idleCursor=null;cursor.Leased=true;return cursor;
    }
    public override void Rename(string name)
    {
        _sql.Dispose();
        try
        {
            foreach(string suffix in new[]{"node","parent","rowid"})
                _db.Execute("ALTER TABLE "+Table(suffix)+" RENAME TO "+ShadowStore.Quote(name+"_"+suffix));
        }
        // rtreeRename returns the inner result code without setting zErrMsg.
        catch(EngineException e) when(e.Code==ResultCode.Error){throw new EngineException(ResultCode.Error,"SQL logic error");}
        _name=name;Clear();
    }
    public override void Destroy(){_sql.Dispose();foreach(string suffix in new[]{"node","parent","rowid"})_db.Execute("DROP TABLE "+Table(suffix));Clear();}
    public override void Begin(){_transactionName=_name;Clear();}
    public override void Rollback(){_rollbackEpoch++;if(_transactionName is not null && _name!=_transactionName){_sql.Dispose();_name=_transactionName;}_transactionName=null;_savepointNames.Clear();Clear();}
    public override void Commit(){_transactionName=null;_savepointNames.Clear();Clear();}
    public override void RollbackTo(int id)
    {
        _rollbackEpoch++;
        if(_savepointNames.TryGetValue(id,out string? name) && name!=_name){_sql.Dispose();_name=name;}
        foreach(int key in _savepointNames.Keys.Where(k=>k>id).ToArray())_savepointNames.Remove(key);
        // A callback can handle a rejected recursive write. That inner
        // statement cannot mutate this busy tree; its rollback must not
        // discard the outer mutation's nodes or pending publication.
        if(!_reuseNodes)Clear();
    }
    public override void Savepoint(int id)
    {
        _savepointNames[id]=_name;
        // Enlistment precedes xUpdate's busy-tree check. A nested statement
        // must not clear the mutation it is about to be denied access to.
        if(!_reuseNodes)Clear();
    }
    public override void Release(int id){foreach(int key in _savepointNames.Keys.Where(k=>k>=id).ToArray())_savepointNames.Remove(key);}
    public override void Dispose(){_idleCursor=null;Clear();_sql.Dispose();}
}
