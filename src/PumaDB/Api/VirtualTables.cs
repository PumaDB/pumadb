using PumaDB.Schema;
using PumaDB.Values;

namespace PumaDB.Api;

/// <summary>Managed equivalent of sqlite3_module. Callbacks run on the owning connection.</summary>
public abstract class VirtualTableModule
{
    public virtual bool Eponymous => false;
    public virtual bool EponymousOnly => false;
    public abstract VirtualTable Connect(VirtualTableContext context,IReadOnlyList<string> arguments);
    public virtual VirtualTable Create(VirtualTableContext context,IReadOnlyList<string> arguments) => Connect(context,arguments);
    public virtual bool IsShadowName(string suffix) => false;
}
public sealed record VirtualTableContext(Database Database,string Schema,string Name);
public delegate SqlValue VirtualTableFunction(IReadOnlyList<SqlValue> arguments);
public abstract class VirtualTable : IDisposable
{
    // Built-in cursors cannot re-enter application code. External modules keep
    // the callback lifetime, recursion and last-rowid guards on every call.
    internal virtual bool UsesManagedCallbacks=>true;
    // Only built-ins with an explicit reset contract opt into execution-local
    // cursor reuse. Application modules retain their public callback lifetime.
    internal virtual bool ReuseCursor=>false;
    // Some built-ins only pool private cursors for dependent loop filters.
    internal virtual bool ReuseIndependentCursor=>true;
    internal virtual bool FilterLocalRowIds=>false;
    public abstract string Declaration { get; }
    public virtual bool ReadOnly => true;
    public virtual bool DirectOnly => false;
    public virtual bool Innocuous => false;
    public abstract void BestIndex(VirtualIndexInfo info);
    public abstract VirtualTableCursor Open();
    /// <summary>Optional scalar overload for calls whose first argument is this table's column.</summary>
    public virtual VirtualTableFunction? FindFunction(string name,int argumentCount) => null;
    /// <summary>Optional xFindFunction constraint code (150–255) for a two-argument overload; zero leaves ordinary expression evaluation.</summary>
    public virtual int FindFunctionConstraint(string name,int argumentCount) => 0;
    /// <summary>Return integrity errors; an empty sequence means success. Called by both integrity PRAGMAs.</summary>
    public virtual IEnumerable<string> IntegrityCheck(bool quick) => [];
    public virtual long Update(VirtualTableUpdate update) => throw new NotSupportedException("Virtual table is read-only.");
    public virtual void Begin() { }
    public virtual void Sync() { }
    public virtual void Commit() { }
    public virtual void Rollback() { }
    public virtual void Savepoint(int id) { }
    public virtual void Release(int id) { }
    public virtual void RollbackTo(int id) { }
    public virtual void Rename(string name) => throw new NotSupportedException("Virtual table does not support renaming.");
    public virtual void Destroy() { }
    public virtual void Dispose() { }
}
public abstract class VirtualTableCursor : IDisposable
{
    public abstract void Filter(int indexNumber,string? indexString,IReadOnlyList<VirtualTableArgument> arguments);
    public abstract bool Eof { get; }
    public virtual long RowId => throw new NotSupportedException("A rowid cursor must implement RowId.");
    public abstract SqlValue Column(int ordinal);
    public abstract void Next();
    public virtual void Dispose() { }
}
public sealed record VirtualTableArgument(SqlValue Value,IReadOnlyList<SqlValue>? InValues=null);
internal abstract class ReusableVirtualTableCursor:VirtualTableCursor
{
    internal abstract void FilterValues(int indexNumber,string? indexString,ReadOnlySpan<SqlValue> arguments);
    internal abstract void Reset();
    public sealed override void Filter(int indexNumber,string? indexString,IReadOnlyList<VirtualTableArgument> arguments)
    {
        var values=new SqlValue[arguments.Count];for(int i=0;i<values.Length;i++)values[i]=arguments[i].Value;
        FilterValues(indexNumber,indexString,values);
    }
    public sealed override void Dispose()=>Reset();
}
public sealed record VirtualTableUpdate(long? OldRowId,long? NewRowId,IReadOnlyList<SqlValue>? Values,
    ConflictAction Conflict,IReadOnlyList<bool>? Unchanged=null)
{
    public bool Delete => Values is null;
    /// <summary>Rowid, or the single declared primary key for a writable WITHOUT ROWID virtual table.</summary>
    public SqlValue? OldKey { get; init; } = OldRowId is long old?SqlValue.FromInteger(old):null;
    public SqlValue? NewKey { get; init; } = NewRowId is long current?SqlValue.FromInteger(current):null;
}
public enum VirtualConstraintOperator { Equal,GreaterThan,GreaterOrEqual,LessThan,LessOrEqual,NotEqual,Is,IsNot,IsNull,IsNotNull,Like,Glob,Match,Regexp,Limit,Offset,Function=150 }
public sealed class VirtualConstraint(int column,VirtualConstraintOperator operation,bool usable,string collation,SqlValue? rightHandSide,bool isIn)
{
    public int Column { get; }=column;
    public VirtualConstraintOperator Operator { get; }=operation;
    public bool Usable { get; }=usable;
    public string Collation { get; }=collation;
    public SqlValue? RightHandSide { get; }=rightHandSide;
    public bool IsIn { get; }=isIn;
    public int ArgumentIndex { get; set; }
    public bool Omit { get; set; }
    public bool HandleIn { get; set; }
}
public sealed record VirtualOrderTerm(int Column,bool Descending);
public sealed class VirtualIndexInfo(IReadOnlyList<VirtualConstraint> constraints,IReadOnlyList<VirtualOrderTerm> orderBy,int distinctMode,ulong columnsUsed)
{
    public IReadOnlyList<VirtualConstraint> Constraints { get; }=constraints;
    public IReadOnlyList<VirtualOrderTerm> OrderBy { get; }=orderBy;
    public int DistinctMode { get; }=distinctMode;
    public ulong ColumnsUsed { get; }=columnsUsed;
    public int IndexNumber { get; set; }
    public string? IndexString { get; set; }
    public bool OrderByConsumed { get; set; }
    public bool Unique { get; set; }
    public double EstimatedCost { get; set; }=1_000_000;
    public long EstimatedRows { get; set; }=1_000_000;
}
