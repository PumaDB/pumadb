using PumaDB.Storage;
using PumaDB.Values;
using PumaDB.Vm;

namespace PumaDB.Api;

public sealed partial class Database
{
    // VDBE OpenRead cursors and seek registers survive nested-loop iterations.
    // Keep the same lifetime here, scoped to an execution, never to a shared
    // plan. A stack per access path permits nested/reentrant uses of the plan.
    internal sealed class QueryAccessFrame
    {
        internal readonly BtreeDatabase.IndexReadCursor? IndexCursor;
        internal readonly BtreeDatabase.TableReadCursor? TableCursor;
        internal readonly SqlValue[] Prefix,IndexCells;
        internal readonly SqlValue[][] Prefixes;
        internal SqlValue[]? Values;
        private SqlRow? _row;
        internal SqlRow Row(QueryAccess path,SqlRow? outer)
        {
            Values??=new SqlValue[path.ValueCount];
            if(_row is null || !ReferenceEquals(_row.Outer,outer))
                _row=SqlRow.Single(path.Table!.Table,0,Values,path.Source.Alias,outer);
            return _row;
        }
        internal QueryAccessFrame(QueryAccess path)
        {
            var tree=path.Table!.Schema.Tree;
            if(path.Index is { } index)IndexCursor=tree.CreateIndexReadCursor(index.RootPage,path.Fields);
            else if(path.Equality.Length==0)TableCursor=tree.CreateReadCursor(path.Table.Table.RootPage);
            Prefix=new SqlValue[path.Equality.Length];Prefixes=[Prefix];
            IndexCells=path.Index is not null && !path.Table.Table.WithoutRowid?new SqlValue[path.Fields.Length]:[];
        }
        internal void Clear(){SqlValue.ClearRegisters(Prefix);SqlValue.ClearRegisters(IndexCells);if(Values is not null)SqlValue.ClearRegisters(Values);if(_row?.Outer is not null)_row=null;}
    }
}
