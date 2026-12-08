using PumaDB.Values;
using PumaDB.Vm;

namespace PumaDB.Api;

public sealed partial class Database
{
    // A rowid equality needs SeekRowid and one Column decode. Keep range,
    // prefix expansion and index iterator state out of dependent point probes.
    private IEnumerable<SqlRow> PointAccessIterator(QueryAccess path,SqlValue[] bindings,SqlRow? context,SqlRow? outer,bool transient)
    {
        var target=path.Table!;MarkSchemaRead(target.Schema);
        var term=path.Equality[0];
        var value=(term.BoundValue is { } bound && context is not null?bound.Evaluate(context,bindings):
            ExpressionRuntime.Evaluate(this,term.Values[0],context,bindings)).ApplyAffinity(Affinity.Numeric);
        if(value.Type is not (StorageClass.Integer or StorageClass.Real))yield break;
        long rowid=value.ToInteger();
        if(SqlValue.Compare(value,SqlValue.FromInteger(rowid))!=0)yield break;
        // Reading the encoding may load page 1 and evict a borrowed record in
        // a one-page cache. Resolve it before borrowing the payload.
        var tree=target.Schema.Tree;var encoding=tree.Encoding;
        if(!tree.TryBorrowTableRecord(target.Table.RootPage,rowid,out var record))yield break;
        var execution=QueryContext;var frame=transient && path.Dependent && execution is not null?execution.RentAccess(path):null;
        try
        {
            var row=transient?frame?.Row(path,outer)??SqlRow.Single(target.Table,rowid,new SqlValue[target.Table.Columns.Count],path.Source.Alias,outer):null;
            var values=DecodeAccessRow(path,record,rowid,encoding,row?.Values);
            if(row is null)yield return SqlRow.Single(target.Table,rowid,values,path.Source.Alias,outer);
            else{row.Parts[0].RowId=rowid;if(!ReferenceEquals(values,row.Values))values.CopyTo(row.Values,0);yield return row;}
        }
        finally{if(frame is not null)execution!.ReturnAccess(path,frame);}
    }
}
