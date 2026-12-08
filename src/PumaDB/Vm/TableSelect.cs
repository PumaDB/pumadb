using PumaDB.Api;
using PumaDB.Schema;
using PumaDB.Sql;
using PumaDB.Storage;
using PumaDB.Values;
using PumaDB.Core;

namespace PumaDB.Vm;

// Streaming rowid-table reads with bound projection registers. Joins, aggregates,
// other ordering/filter plans and noninteger seek bindings keep the general path.
internal sealed class TableSelect
{
    internal sealed record Binding(ResolvedTable Target,ProjectionProgram Projection,SqlExpression? Key,bool Descending,DeferredRecordProjection? Deferred)
    {
        internal Database.QueryAccess? Index;
    }
    private readonly Database _database;
    private readonly SelectPlan _plan;
    private readonly ResolvedTable _target;
    private readonly ProjectionProgram _projection;
    private readonly DeferredRecordProjection? _deferred;
    private readonly SqlValue[]? _deferredOutput;
    private readonly SqlExpression? _key;
    private readonly bool _descending;
    private readonly BtreeDatabase.TableReadCursor? _scan;
    private readonly BtreeDatabase.IndexReadCursor? _indexScan;
    private readonly SqlValue[]? _indexCells;
    private readonly int[]? _indexColumns;
    private readonly int[] _realColumns;
    private readonly int _rowidAlias;
    private bool _started;
    private long _bookmark;
    private TextEncoding _encoding;
    private SqlValue[] _bindings = [];
    private List<SqlValue[]>? _fallback;
    private int _fallbackPosition;
    private readonly Database.LiveRowRead? _liveRead;
    private readonly SqlRow? _liveRow;
    internal bool IsScan=>_scan is not null || _indexScan is not null;

    private TableSelect(Database database, SelectPlan plan, ResolvedTable target, ProjectionProgram projection, SqlExpression? key, bool descending,DeferredRecordProjection? deferred,Database.QueryAccess? index)
    {
        _database = database; _plan = plan; _target = target; _projection = projection; _key = key; _descending = descending;
        _deferred=index is null?deferred:null;_deferredOutput=_deferred is null?null:new SqlValue[plan.Columns.Length];
        if(index is not null)
        {
            _indexScan=target.Schema.Tree.CreateIndexReadCursor(index.Index!.RootPage,index.Fields);
            _indexCells=new SqlValue[index.IndexColumns.Length];
            _indexColumns=index.IndexColumns;
        }
        else if (key is null) _scan = target.Schema.Tree.CreateReadCursor(target.Table.RootPage);
        _realColumns = Enumerable.Range(0, target.Table.Columns.Count).Where(i => projection.RequiredColumns[i] && target.Table.Columns[i].Affinity == Affinity.Real).ToArray();
        _rowidAlias = target.Table.RowidAlias >= 0 && projection.RequiredColumns[target.Table.RowidAlias] ? target.Table.RowidAlias : -1;
        if(projection.HasApplicationFunctions)
        {
            _liveRead=new(database,target,index);
            _liveRow=SqlRow.Single(target.Table,0,new SqlValue[target.Table.Columns.Count],plan.Sources[0].Alias);
        }
    }

    internal static TableSelect? TryCreate(Database database, SelectPlan plan,Binding? binding=null)
    {
        binding??=TryBind(database,plan);
        return binding is null?null:new(database,plan,binding.Target,binding.Projection.CloneRegisters(),binding.Key,binding.Descending,binding.Deferred,binding.Index);
    }
    internal static Binding? TryBind(Database database, SelectPlan plan)
    {
        if (plan.Advanced || plan.Sources.Length != 1 || plan.Sources[0].On is not null || plan.Sources[0].Join == "LEFT" ||
            plan.Distinct || plan.GroupBy.Length != 0 || plan.Having is not null || plan.Limit is not null || plan.Offset is not null || plan.Order.Length > 1)
            return null;
        ResolvedTable target = plan.Sources[0].Resolved??database.ResolveTable(plan.Sources[0].Name);
        if (plan.Sources[0].NotIndexed || plan.Sources[0].IndexHint is not null || target.Virtual is not null || target.View is not null || target.Table.WithoutRowid || target.Table.Columns.Any(c => c.GeneratedSql is not null)) return null;
        bool Rowid(SqlExpression expression) => expression is NameExpression name &&
            (name.Parts.Count==1 || SchemaNames.Equal(name.Parts[^2],plan.Sources[0].Alias)) &&
            (target.Table.FindColumn(name.Parts[^1]) is int column && column >= 0 ? column == target.Table.RowidAlias :
                SchemaNames.Equal(name.Parts[^1], "rowid") || SchemaNames.Equal(name.Parts[^1], "oid") || SchemaNames.Equal(name.Parts[^1], "_rowid_"));
        SqlExpression? key = null;
        if (plan.Where is not null)
        {
            if (plan.Where is not BinaryExpression { Operator: "=" or "==", Right: LiteralExpression or ParameterExpression } equal || !Rowid(equal.Left)) return null;
            key = equal.Right;
        }
        if (plan.Order.Length != 0 && !Rowid(plan.Order[0].Expression)) return null;
        ProjectionProgram? projection = database.SingleSourceProjectionLocal(plan)?ProjectionProgram.TryCreate(plan.Columns, target.Table,template:true,database:database):null;
        return projection is null ? null : new(target, projection, key, plan.Order.Length != 0?plan.Order[0].Descending:database.ReverseUnorderedSelects,DeferredRecordProjection.TryCreate(plan.Columns,target.Table));
    }

    internal void Start(SqlValue[] bindings)
    {
        _database.MarkSchemaRead(_target.Schema);
        _encoding = _target.Schema.Tree.Encoding; _bindings = bindings;
        _started = false; _fallback = null; _fallbackPosition = 0; _projection.Start(bindings);
    }

    internal SqlValue[]? Next()
    {
        if(_indexScan is not null)return NextIndex();
        if (_fallback is not null) return _fallbackPosition < _fallback.Count ? _fallback[_fallbackPosition++] : null;
        long rowid;
        ReadOnlySpan<byte> record;
        if (_key is not null)
        {
            if (_started) return null;
            _started = true;
            SqlValue key = ExpressionRuntime.Evaluate(_database, _key, null, _bindings);
            if (key.Type != StorageClass.Integer)
            { _fallback = _database.SelectRows(_plan, _bindings); return Next(); }
            rowid = key.Integer;
            if (!_target.Schema.Tree.TryBorrowTableRecord(_target.Table.RootPage, rowid, out record)) return null;
        }
        else
        {
            bool found;
            if (!_started) found = _descending ? _scan!.LastPosition() : _scan!.SeekPosition(long.MinValue);
            else if (_scan!.IsCurrent) found = _descending ? _scan.PreviousPosition() : _scan.NextPosition();
            else if (_descending)
            {
                if (_bookmark == long.MinValue) return null;
                found = _scan.SeekPosition(_bookmark);
                found = found ? _scan.PreviousPosition() : _scan.LastPosition();
            }
            else found = _bookmark != long.MaxValue && _scan.SeekPosition(_bookmark + 1);
            _started = true;
            if (!found) return null;
            if(_deferred is not null)
            {
                var prefix=_scan!.CurrentRecordPrefix(out rowid,out int length);_bookmark=rowid;
                if(length>_database.Limits.ValueLength)throw new EngineException(ResultCode.TooBig,"string or blob too big");
                if(_deferred.Evaluate(prefix,rowid,_encoding,_deferredOutput!,length))return _deferredOutput;
            }
            record = _scan!.CurrentRecord(out rowid); _bookmark = rowid;
        }
        Span<SqlValue> columns = _projection.Columns;
        if(record.Length>_database.Limits.ValueLength)throw new PumaDB.Core.EngineException(PumaDB.Core.ResultCode.TooBig,"string or blob too big");
        if(_deferred is not null && _deferred.Evaluate(record,rowid,_encoding,_deferredOutput!))return _deferredOutput;
        int stored = RecordCodec.DecodeInto(record, columns, _encoding, _projection.RequiredColumns);
        if (stored != columns.Length)
        {
            // ALTER ADD COLUMN may leave old short records. Materialize the
            // rare default/mapping case before any expression reads other pages.
            SqlValue[] decoded = _database.DecodeRow(_target.Table, record.ToArray(), rowid, _encoding);
            for (int i = 0; i < columns.Length; i++)
                if (_projection.RequiredColumns[i]) columns[i] = decoded[i];
        }
        else
        {
            foreach (int i in _realColumns)
                if (columns[i].Type == StorageClass.Integer)
                    columns[i] = SqlValue.FromReal(columns[i].Integer);
            if (_rowidAlias >= 0) columns[_rowidAlias] = SqlValue.FromInteger(rowid);
        }
        _projection.SetRowid(rowid); return Evaluate(rowid);
    }

    private SqlValue[]? NextIndex()
    {
        var cursor=_indexScan!;bool found;
        if(!_started)found=_descending?cursor.SeekReverse([]):cursor.Seek([]);
        else if(cursor.IsCurrent)found=_descending?cursor.Previous():cursor.Next();
        else found=_descending?cursor.SeekReverse(_indexCells!,beforePrefix:true):cursor.Seek(_indexCells!,afterPrefix:true);
        _started=true;if(!found)return null;
        var record=cursor.CurrentRecord();
        if(record.Length>_database.Limits.ValueLength)throw new EngineException(ResultCode.TooBig,"string or blob too big");
        // Own the complete key before returning a row or invoking a callback.
        // It restores the cursor if an intervening write changes its pages.
        if(RecordCodec.DecodeIndexInto(record,_indexCells!,_encoding)!=_indexCells!.Length)
            throw new EngineException(ResultCode.Corrupt,"Invalid index record width.");
        long rowid=_indexCells[^1].ToInteger();
        var columns=_projection.Columns;
        for(int i=0;i<_indexColumns!.Length;i++)
            if(_indexColumns[i]>=0)columns[_indexColumns[i]]=_indexCells[i];
        foreach(int column in _realColumns)
            if(columns[column].Type==StorageClass.Integer)columns[column]=SqlValue.FromReal(columns[column].Integer);
        if(_rowidAlias>=0)columns[_rowidAlias]=SqlValue.FromInteger(rowid);
        _projection.SetRowid(rowid);return Evaluate(rowid);
    }

    private SqlValue[] Evaluate(long rowid)
    {
        if(_liveRead is null)return _projection.Evaluate();
        _projection.Columns.CopyTo(_liveRow!.Values);_liveRow.Parts[0].RowId=rowid;
        _liveRead.Activate(_liveRow.Parts[0],_indexCells);_projection.ReadRow=_liveRow;
        try{return _projection.Evaluate();}
        finally{_liveRead.Deactivate();_projection.ReadRow=null;}
    }

    internal void Clear() { _projection.Clear();if(_deferredOutput is not null)SqlValue.ClearRegisters(_deferredOutput);if(_indexCells is not null)SqlValue.ClearRegisters(_indexCells); _fallback = null; _bindings = []; }
}
