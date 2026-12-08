using PumaDB.Values;
using PumaDB.Vm;

namespace PumaDB.Api;

public sealed partial class Database
{
    // VOpen survives VFilter in SQLite's nested loops. The cursor, argument
    // registers and private input row have the same execution lifetime here.
    internal sealed class VirtualCursorFrame(VirtualQueryPlan plan,VirtualTable table):IDisposable
    {
        internal readonly ReusableVirtualTableCursor Cursor=(ReusableVirtualTableCursor)table.Open();
        internal readonly SqlValue[] Arguments=new SqlValue[plan.ArgumentTerms.Length];
        private SqlRow? _row;
        internal SqlRow Row(ResolvedTable target,string? alias,SqlRow? outer)
        {
            if(_row is null || !ReferenceEquals(_row.Outer,outer))_row=SqlRow.Single(target.Table,0,new SqlValue[target.Table.Columns.Count],alias,outer);
            return _row;
        }
        internal void Clear()
        {
            Cursor.Reset();SqlValue.ClearRegisters(Arguments);
            if(_row is not null){SqlValue.ClearRegisters(_row.Values);_row.OmittedExpressions=null;if(_row.Outer is not null)_row=null;}
        }
        public void Dispose(){Cursor.Dispose();SqlValue.ClearRegisters(Arguments);_row=null;}
    }
}
