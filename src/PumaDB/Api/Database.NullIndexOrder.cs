using PumaDB.Core;
using PumaDB.Schema;
using PumaDB.Sql;
using PumaDB.Storage;
using PumaDB.Values;
using PumaDB.Vm;

namespace PumaDB.Api;

public sealed partial class Database
{
    private bool TryPrepareNullOrder(QueryAccess path,OrderTerm[] order,SqlRow metadata,out bool reverse)
    {
        reverse=false;
        bool explicitNulls=false;
        foreach(var term in order)if(term.NullsFirst is bool first && first==term.Descending){explicitNulls=true;break;}
        return explicitNulls && TryPreparePrefixOrder(path,order,metadata,splitNull:true,out reverse);
    }

    private bool TryPrepareOrderedPrefixes(QueryAccess path,OrderTerm[] order,SqlRow metadata,out bool reverse)
    {
        reverse=false;
        if(path.SkipColumns==0 && !Array.Exists(path.Equality,static term=>term.Operator=="IN"))return false;
        return TryPreparePrefixOrder(path,order,metadata,splitNull:false,out reverse);
    }

    private bool TryPreparePrefixOrder(QueryAccess path,OrderTerm[] order,SqlRow metadata,bool splitNull,out bool reverse)
    {
        reverse=false;
        if(path.Index is null || path.Table is not {Virtual:null,View:null} table ||
            path.Alternatives is not null || path.Automatic is not null ||
            splitNull && (path.Lower is not null || path.Upper is not null) ||
            path.Lower?.LikeBlobs==true || path.Upper?.LikeBlobs==true ||
            Statistics(table.Schema).Unordered.Contains(path.Index.Name))return false;
        // wherecode.c's WHERE_BIGNULL_SORT splits only the first index key
        // after all equality/IN/skip prefixes. Range bounds and tuple-IN
        // permutations retain their general executor and separate proof.
        foreach(var term in path.Equality)if(term.EnforcedTerm is InExpression {Operand:RowExpression})return false;
        var keys=table.Table.WithoutRowid?IndexLayout(path.Index,table.Table).SearchTerms:path.Index.Terms;
        int split=path.SkipColumns+path.Equality.Length,keyAt=0;
        if(splitNull && split>=keys.Count)return false;
        bool? direction=null;bool splitMatched=false;
        foreach(var term in order)
        {
            if(FixedOrderColumn(path,term.Expression,null,metadata))continue;
            while(keyAt<(path.SkipPrefixConstraints?.Length??0) ||
                keyAt<split && keyAt>=path.SkipColumns && path.Equality[keyAt-path.SkipColumns].Operator!="IN")keyAt++;
            if(keyAt>=keys.Count || !LocalOrder(term.Expression,table,path.Source) ||
                !IndexMatches(keys[keyAt],term.Expression,table,path.Source) ||
                ExpressionRuntime.CollationOf(term.Expression,metadata)!=keys[keyAt].ResolvedCollation)return false;
            direction??=term.Descending^keys[keyAt].Descending;
            if((term.Descending^keys[keyAt].Descending)!=direction.Value)return false;
            if(term.NullsFirst is bool first && first==term.Descending)
            {
                if(!splitNull || keyAt!=split)return false;
                splitMatched=true;
            }
            keyAt++;
        }
        reverse=direction??false;
        return !splitNull || splitMatched;
    }

    private IEnumerable<SqlRow> NullOrderedAccessIterator(QueryAccess path,SqlValue[] bindings,SqlRow? context,
        SqlRow? outer,bool transient,bool reverse,LiveRowRead? live)
    {
        var resolved=path.Table!;var table=resolved.Table;var tree=resolved.Schema.Tree;
        MarkSchemaRead(resolved.Schema);var encoding=tree.Encoding;
        int split=path.SkipColumns+path.Equality.Length;
        bool descending=path.Fields[split].Descending^reverse;
        var reusable=transient?SqlRow.Single(table,0,new SqlValue[path.ValueCount],path.Source.Alias,outer):null;
        SqlValue[]? cells=table.WithoutRowid?null:new SqlValue[path.Fields.Length];
        var indexRow=path.IndexPredicate is null?null:SqlRow.Single(table,0,cells!,path.Source.Alias);
        var cursor=tree.CreateIndexReadCursor(path.Index!.RootPage,path.Fields);
        int bookmarkColumns=table.WithoutRowid && path.Index.PrimaryKey?table.PrimaryKey!.Columns.Count:path.Fields.Length;
        foreach(var prefix in OrderedIndexPrefixes(path,bindings,context,reverse))
        {
            var nullKey=new SqlValue[split+1];prefix.CopyTo(nullKey,0);
            for(int pass=0;pass<2;pass++)
            {
                bool nullPass=pass==(descending?0:1);
                var seek=nullPass || !descending?nullKey:prefix;
                bool skipNulls=!nullPass && !descending;
                if(!(reverse?cursor.SeekReverse(seek,beforePrefix:skipNulls):cursor.Seek(seek,afterPrefix:skipNulls)))continue;
                SqlValue[]? bookmark=null;
                do
                {
                    SqlValue[] record;
                    if(cells is null)record=RecordCodec.Decode(cursor.CurrentRecord(),encoding);
                    else
                    {
                        if(RecordCodec.DecodeIndexInto(cursor.CurrentRecord(),cells,encoding)!=cells.Length)
                            throw new EngineException(ResultCode.Corrupt,"Invalid index record width.");
                        record=cells;
                    }
                    bookmark=record;bool matches=true;
                    for(int i=0;i<split;i++)if(SqlValue.Compare(record[i],prefix[i],path.Fields[i].Collation,ConnectionEncoding)!=0){matches=false;break;}
                    if(!matches || (record[split].Type==StorageClass.Null)!=nullPass)break;
                    Tick();
                    if(path.IndexPredicate is { } predicate && ExpressionRuntime.Truth(predicate.Evaluate(indexRow!,bindings))!=true)continue;
                    long rowid=table.WithoutRowid?0:record[^1].ToInteger();SqlValue[] values;
                    if(table.WithoutRowid && path.Index.PrimaryKey)values=DecodeRowWithExpressions(table,record,0);
                    else if(path.Covering)
                    {
                        values=reusable?.Values??new SqlValue[path.ValueCount];
                        for(int i=0;i<path.IndexColumns.Length;i++)if(path.IndexColumns[i]>=0)values[path.IndexColumns[i]]=record[i];
                        if(path.RequiredColumns is null)
                        {for(int i=0;i<table.Columns.Count;i++)if(table.Columns[i].Affinity==Affinity.Real && values[i].Type==StorageClass.Integer)values[i]=SqlValue.FromReal(values[i].Integer);}
                        else foreach(int i in path.RealColumns)if(values[i].Type==StorageClass.Integer)values[i]=SqlValue.FromReal(values[i].Integer);
                        CopyIndexExpressions(path,record,values);
                    }
                    else if(table.WithoutRowid)
                    {
                        var key=table.PrimaryKey!.Columns.Select(pk=>record[Array.IndexOf(path.IndexColumns,table.RequireColumn(pk.ColumnName!))]).ToArray();
                        var payload=tree.SeekIndex(table.RootPage,key,TableFields(table))??throw new EngineException(ResultCode.Corrupt,"Index entry has no table row.");
                        values=DecodeAccessRow(path,payload,rowid,encoding,reusable?.Values);
                    }
                    else
                    {
                        if(!tree.TryBorrowTableRecord(table.RootPage,rowid,out var payload))throw new EngineException(ResultCode.Corrupt,"Index entry has no table row.");
                        values=DecodeAccessRow(path,payload,rowid,encoding,reusable?.Values);
                    }
                    var row=reusable??SqlRow.Single(table,rowid,values,path.Source.Alias,outer);
                    if(reusable is not null){reusable.Parts[0].RowId=rowid;if(!ReferenceEquals(values,reusable.Values))values.CopyTo(reusable.Values,0);}
                    live?.Activate(row.Parts[0],record);yield return row;
                }while(path.DistinctPrefix>0?
                    (reverse?cursor.SeekReverse(bookmark.AsSpan(0,path.DistinctPrefix),beforePrefix:true):cursor.Seek(bookmark.AsSpan(0,path.DistinctPrefix),afterPrefix:true)):
                    cursor.IsCurrent?(reverse?cursor.Previous():cursor.Next()):
                    reverse?cursor.SeekReverse(bookmark.AsSpan(0,bookmarkColumns),beforePrefix:true):cursor.Seek(bookmark.AsSpan(0,bookmarkColumns),afterPrefix:true));
            }
        }
    }

    // Each IN set is evaluated once and traversed in the physical key
    // direction (wherecode.c/codeINTerm). Skip prefixes use the same order
    // and fixed leading bounds; the existing row iterator owns decoding.
    private IEnumerable<SqlValue[]> OrderedIndexPrefixes(QueryAccess path,SqlValue[] bindings,SqlRow? context,bool reverse)
    {
        var resolved=path.Table!;var table=resolved.Table;var tree=resolved.Schema.Tree;var encoding=tree.Encoding;
        var metadata=SqlRow.Single(table,0,[],path.Source.Alias,context);
        var sets=new EphemeralKeySet?[path.Equality.Length];
        var scalars=new SqlValue[path.Equality.Length];
        var initialized=new bool[path.Equality.Length];
        try{foreach(var prefix in Prefixes())yield return prefix;}
        finally{foreach(var set in sets)set?.Dispose();}

        IEnumerable<SqlValue[]> Prefixes()
        {
            if(path.SkipColumns==0)
            {foreach(var prefix in Expand([],0))yield return prefix;yield break;}
            var cursor=tree.CreateIndexReadCursor(path.Index!.RootPage,path.Fields);
            SqlValue[] start=[];
            if(path.SkipPrefixConstraints is { } fixedTerms)
            {
                start=new SqlValue[fixedTerms.Length];
                for(int i=0;i<start.Length;i++)
                {
                    var term=fixedTerms[i];
                    var affinity=term.KeyAffinity??ExpressionRuntime.AffinityOf(term.Key,metadata)??Affinity.Blob;
                    if(affinity is Affinity.Integer or Affinity.Real)affinity=Affinity.Numeric;
                    start[i]=(term.BoundValue is { } bound && context is not null?bound.Evaluate(context,bindings):
                        ExpressionRuntime.Evaluate(this,term.Values[0],context,bindings)).ApplyAffinity(affinity);
                    if(start[i].Type==StorageClass.Null && term.Operator!="IS")yield break;
                }
            }
            if(!(reverse?cursor.SeekReverse(start):cursor.Seek(start)))yield break;
            do
            {
                var key=RecordCodec.Decode(cursor.CurrentRecord(),encoding)[..path.SkipColumns];
                for(int i=0;i<start.Length;i++)
                    if(SqlValue.Compare(key[i],start[i],path.Fields[i].Collation,encoding)!=0)yield break;
                foreach(var prefix in Expand(key,0))yield return prefix;
                if(!(reverse?cursor.SeekReverse(key,beforePrefix:true):cursor.Seek(key,afterPrefix:true)))break;
            }while(true);
        }
        IEnumerable<SqlValue[]> Expand(SqlValue[] prefix,int at)
        {
            if(at==sets.Length){yield return prefix;yield break;}
            var term=path.Equality[at];
            if(!initialized[at])
            {
                // Like the nested native IN loops, do not evaluate a later
                // source until a preceding skip/IN prefix actually exists.
                // Cache each source only inside this active execution.
                initialized[at]=true;
                var affinity=term.KeyAffinity??ExpressionRuntime.AffinityOf(term.Key,metadata)??Affinity.Blob;
                if(affinity is Affinity.Integer or Affinity.Real)affinity=Affinity.Numeric;
                SqlValue Value(SqlExpression expression)=>(term.BoundValue is { } bound && context is not null?
                    bound.Evaluate(context,bindings):ExpressionRuntime.Evaluate(this,expression,context,bindings)).ApplyAffinity(affinity);
                if(term.Operator!="IN")scalars[at]=Value(term.Values[0]);
                else
                {
                    var values=sets[at]=new([term.Collation],QueryMemoryBytes,Options.Vfs,QuerySpillReporter);
                    if(term.Query is { } query && SqlSemanticValidator.TryGetQuery(query,out var selected))
                    {
                        foreach(var row in InSourceRows(query,selected!,bindings,context))
                        {var value=row[0].ApplyAffinity(affinity);if(value.Type!=StorageClass.Null)values.Add([value]);}
                    }
                    else foreach(var expression in term.Values)
                    {var value=Value(expression);if(value.Type!=StorageClass.Null)values.Add([value]);}
                }
            }
            if(sets[at] is { } set)
            {
                bool descendingKey=path.Fields[path.SkipColumns+at].Descending^reverse;
                foreach(var key in descendingKey?set.ReadReverse():set.Read(ordered:true))
                    foreach(var next in Expand([..prefix,key[0]],at+1))yield return next;
            }
            else if(scalars[at].Type!=StorageClass.Null || term.Operator=="IS")
                foreach(var next in Expand([..prefix,scalars[at]],at+1))yield return next;
        }
    }
}
