using PumaDB.Core;
using PumaDB.Values;
using PumaDB.Vm;

namespace PumaDB.Api;

public sealed partial class Database
{
    // WHERE_ONEROW also applies at execution time to a bound UNIQUE key.
    // NULLs remain nonunique unless the complete physical key is supplied.
    private static bool UniqueIndexPrefix(QueryAccess path,ReadOnlySpan<SqlValue> prefix)
    {
        if(prefix.Length==path.Fields.Length)return true;
        if(!path.Index!.Unique || prefix.Length<path.Index.Terms.Count)return false;
        for(int i=0;i<path.Index.Terms.Count;i++)if(prefix[i].Type==StorageClass.Null)return false;
        return true;
    }

    private static bool ScalarCoveringAccess(QueryAccess path)=>path is
        {Index:not null,SkipColumns:0,DistinctPrefix:0,RequiredColumns:not null,Table.Table.WithoutRowid:false} &&
        path.VectorBounds is null &&
        path.Lower?.LikeBlobs!=true && path.Upper?.LikeBlobs!=true &&
        Array.TrueForAll(path.Equality,term=>term.Query is null && term.Values.Length==1);

    // wherecode.c emits one Seek/Idx comparison loop for a scalar covering
    // range, with a table lookup only when the index does not cover the row.
    // Keep OR/IN expansion and reverse/LIKE passes in the general iterator;
    // this private row is consumed before its next advance.
    private IEnumerable<SqlRow> CoveringAccessIterator(QueryAccess path,SqlValue[] bindings,SqlRow? context,SqlRow? outer,LiveRowRead? live)
    {
        var target=path.Table!;MarkSchemaRead(target.Schema);var tree=target.Schema.Tree;var encoding=tree.Encoding;
        var execution=QueryContext;var frame=path.Dependent && execution is not null?execution.RentAccess(path):new QueryAccessFrame(path);
        try
        {
            var row=frame.Row(path,outer);var cells=frame.IndexCells;var prefix=frame.Prefix;
            SqlRow? metadata=null;
            SqlValue Bound(QueryConstraint term)
            {
                var value=term.BoundValue is { } bound && context is not null?bound.Evaluate(context,bindings):
                    ExpressionRuntime.Evaluate(this,term.Values[0],context,bindings);
                var affinity=term.KeyAffinity??ExpressionRuntime.AffinityOf(term.Key,metadata??=SqlRow.Single(target.Table,0,[],path.Source.Alias,context))??Affinity.Blob;
                return value.ApplyAffinity(affinity is Affinity.Integer or Affinity.Real?Affinity.Numeric:affinity);
            }
            for(int i=0;i<prefix.Length;i++)
            {prefix[i]=Bound(path.Equality[i]);if(prefix[i].Type==StorageClass.Null && path.Equality[i].Operator!="IS")yield break;}
            bool singleKey=UniqueIndexPrefix(path,prefix);
            SqlValue? lower=path.Lower is null?null:Bound(path.Lower),upper=path.Upper is null?null:Bound(path.Upper);
            if(lower is {Type:StorageClass.Null} || upper is {Type:StorageClass.Null})yield break;
            bool descending=prefix.Length<path.Index!.Terms.Count && path.Index.Terms[prefix.Length].Descending;
            SqlValue? first=descending?upper:lower,last=descending?lower:upper;
            var firstTerm=descending?path.Upper:path.Lower;var lastTerm=descending?path.Lower:path.Upper;
            bool skipNulls=path.SkipInitialNulls && first is null;
            SqlValue[] seek=first is { } start?[..prefix,start]:skipNulls?[..prefix,SqlValue.Null]:prefix;
            var cursor=frame.IndexCursor!;
            var indexRow=path.IndexPredicate is null?null:SqlRow.Single(target.Table,0,cells,path.Source.Alias);
            if(!cursor.Seek(seek,afterPrefix:skipNulls || firstTerm?.Operator is "<" or ">"))yield break;
            do
            {
                if(RecordCodec.DecodeIndexInto(cursor.CurrentRecord(),cells,encoding)!=cells.Length)
                    throw new EngineException(ResultCode.Corrupt,"Invalid index record width.");
                for(int i=0;i<prefix.Length;i++)
                    if(SqlValue.Compare(cells[i],prefix[i],path.Fields[i].Collation,encoding)!=0)yield break;
                if((first is not null || last is not null) && cells[prefix.Length].Type==StorageClass.Null)continue;
                if(last is { } end)
                {
                    int compared=SqlValue.Compare(cells[prefix.Length],end,path.Fields[prefix.Length].Collation,encoding)*(descending?-1:1);
                    if(compared>0 || compared==0 && lastTerm?.Operator is "<" or ">")yield break;
                }
                Tick();
                if(path.IndexPredicate is { } predicate && predicate.Truth(indexRow!,bindings)!=true)continue;
                long rowid=cells[^1].ToInteger();
                if(path.Covering)CopyPercentileCoveringRow(path,cells,row.Values,rowid);
                else
                {
                    if(!tree.TryBorrowTableRecord(target.Table.RootPage,rowid,out var record))
                        throw new EngineException(ResultCode.Corrupt,"Index entry has no table row.");
                    var values=DecodeAccessRow(path,record,rowid,encoding,row.Values);
                    if(!ReferenceEquals(values,row.Values))values.CopyTo(row.Values,0);
                }
                row.Parts[0].RowId=rowid;
                live?.Activate(row.Parts[0],cells);
                yield return row;
                if(singleKey)yield break;
                // Another statement may change or evict the image between
                // Steps. The complete owned key restores the original cursor.
            }while(cursor.IsCurrent?cursor.Next():cursor.Seek(cells,afterPrefix:true));
        }
        finally{if(path.Dependent && execution is not null)execution.ReturnAccess(path,frame);}
    }
}
