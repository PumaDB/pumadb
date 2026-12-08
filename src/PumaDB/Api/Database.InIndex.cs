using PumaDB.Core;
using PumaDB.Schema;
using PumaDB.Sql;
using PumaDB.Storage;
using PumaDB.Values;
using PumaDB.Vm;

namespace PumaDB.Api;

public sealed partial class Database
{
    // expr.c/isCandidateForInOpt and sqlite3FindInIndex distinguish membership
    // probes from iteration: only the latter needs a unique RHS key. This
    // descriptor belongs to the execution, with no cached rows or new common
    // SelectPlan fields. Schema reprepare retains its existing ownership.
    private sealed record InIndexSource(ResolvedTable Table,uint Root,KeyField[]? Fields,Affinity Affinity);

    private InIndexSource? FindInIndex(SelectPlan plan,Affinity comparison,BuiltinCollation collation,bool unique)
    {
        if(plan.CorrelationDepth!=0 || plan.Advanced || plan.Aggregate ||
            plan.Where is not null || plan.Limit is not null || plan.Offset is not null ||
            plan.GroupBy.Length!=0 || plan.Having is not null ||
            plan.Columns is not [NameExpression column] ||
            plan.Sources is not [{Resolved:{View:null,Virtual:null} resolved} source] ||
            QuerySource(column,plan)!=0)return null;
        // Without LIMIT, RHS ordering cannot affect membership or the unique
        // key iteration. SQLite ignores it even if sorting would call a user
        // function; resolution/authorization has already validated the clause.
        var table=resolved.Table;
        int ordinal=column.ColumnIn(table);
        if(!table.WithoutRowid && (ordinal<0 || ordinal==table.RowidAlias) && source.IndexHint is null)
            return new(resolved,table.RootPage,null,Affinity.Integer);
        if(ordinal<0)return null;
        // DISTINCT can be omitted only if its equality does not collapse
        // values distinguishable by IN. In particular, a NOCASE DISTINCT
        // must not be erased merely because a BINARY index is available.
        if(plan.Distinct && table.Columns[ordinal].ResolvedCollation!=collation)return null;
        var affinity=table.Columns[ordinal].Affinity;
        if(comparison==Affinity.Text && affinity!=Affinity.Text ||
            comparison is Affinity.Integer or Affinity.Numeric or Affinity.Real &&
            affinity is not (Affinity.Integer or Affinity.Numeric or Affinity.Real))return null;
        if(table.WithoutRowid && source.IndexHint is null && table.PrimaryKey!.Columns[0] is { } primary &&
            primary.ColumnName is { } primaryName && SchemaNames.Equal(primaryName,column.Parts[^1]) &&
            (!unique || table.PrimaryKey.Columns.Count==1) && TableFields(table)[0].Collation==collation)
            return new(resolved,table.RootPage,TableFields(table),affinity);
        if(source.NotIndexed)return null;
        foreach(var index in resolved.Schema.Catalog.Indexes.Values)
        {
            if(!SchemaNames.Equal(index.TableName,table.Name) || index.WhereSql is not null || index.Terms.Count==0 ||
                source.IndexHint is not null && !SchemaNames.Equal(source.IndexHint,index.Name) ||
                index.Terms[0].ColumnName is not { } indexColumn || !SchemaNames.Equal(indexColumn,column.Parts[^1]) ||
                index.Terms[0].ResolvedCollation!=collation || unique && (!index.Unique || index.Terms.Count!=1))continue;
            return new(resolved,index.RootPage,IndexFields(index,table),affinity);
        }
        return null;
    }

    private bool TryInIndexDescription(InExpression included,SelectPlan containing,out string description)
    {
        description="";
        if(included.Query is not {ResultMetadata:[var result]} query ||
            !SqlSemanticValidator.TryGetQuery(query,out var rhs))return false;
        var metadata=QueryMetadata(containing);
        var right=new QueryColumnExpression(result);
        var affinity=ExpressionRuntime.InComparisonAffinity(ExpressionRuntime.AffinityOf(included.Operand,metadata),result.Affinity);
        var collation=ExpressionRuntime.ComparisonCollation(included.Operand,right,metadata);
        var source=FindInIndex(rhs!,affinity,collation,unique:false);
        if(source is null)return false;
        bool SameLoops(QueryAccess path)
        {
            if(path.Alternatives is { } branches && !branches.All(SameLoops))return false;
            foreach(var term in path.Equality)
                if(ReferenceEquals(term.Query,query) &&
                    (FindInIndex(rhs!,term.KeyAffinity??Affinity.Blob,term.Collation,unique:true) is not { } loop ||
                     loop.Root!=source.Root || !ReferenceEquals(loop.Table,source.Table)))return false;
            return true;
        }
        // A nonunique membership index does not prove that a separate IN
        // loop can avoid materialization. Show the direct source only when
        // all actual uses select it under the same proof as execution.
        if(!QueryPaths(containing).All(SameLoops))return false;
        if(source.Fields is null)description="USING ROWID SEARCH ON TABLE "+source.Table.Table.Name+" FOR IN-OPERATOR";
        else
        {
            string? name=source.Table.Schema.Catalog.Indexes.Values.FirstOrDefault(i=>i.RootPage==source.Root)?.Name;
            if(name is null && source.Table.Table.WithoutRowid && source.Root==source.Table.Table.RootPage)
                name=(source.Table.Table.PlannerPrimaryIndex??=SchemaCatalog.AutoIndexes(source.Table.Table).Single(i=>i.PrimaryKey)).Name;
            if(name is null)return false;
            description="USING INDEX "+name+" FOR IN-OPERATOR";
        }
        return true;
    }

    internal ExpressionRuntime.IInSet? TryIndexedInSet(SelectPlan plan,Affinity affinity,BuiltinCollation collation)
    {
        var source=FindInIndex(plan,affinity,collation,unique:false);
        if(source is null)return null;
        MarkSchemaRead(source.Table.Schema);
        return new IndexedInSet(source,affinity);
    }

    private sealed class IndexedInSet : ExpressionRuntime.IInSet
    {
        private readonly InIndexSource _source;
        private readonly Affinity _affinity;
        private readonly BtreeDatabase.IndexReadCursor? _index;
        private readonly BtreeDatabase.TableReadCursor? _table;
        private readonly SqlValue[] _key=new SqlValue[1];
        private bool _hasNull,_empty;
        private ulong _image;

        internal IndexedInSet(InIndexSource source,Affinity affinity)
        {
            _source=source;_affinity=affinity;
            var tree=source.Table.Schema.Tree;
            if(source.Fields is { } fields)_index=tree.CreateIndexReadCursor(source.Root,fields);
            else _table=tree.CreateReadCursor(source.Root);
            RefreshNulls();
        }

        private void RefreshNulls()
        {
            var tree=_source.Table.Schema.Tree;
            // NULL is the lowest value regardless of the index direction.
            // The normal read snapshot keeps this fact valid. A same-connection
            // writer changes ImageVersion, so no stale emptiness/NULL fact is
            // carried into a later callback or interleaved statement.
            if(_index is null){_empty=tree.HasEmptyRoot(_source.Root);_hasNull=false;}
            else
            {
                var encoding=tree.Encoding;
                _empty=!(_source.Fields![0].Descending?_index.SeekReverse([]):_index.Seek([]));
                _hasNull=!_empty && RecordCodec.DecodeColumn(_index.CurrentRecord(),0,encoding,out _).Type==StorageClass.Null;
            }
            _image=tree.Pager.ImageVersion;
        }

        public bool? Contains(SqlValue[] row)
        {
            if(_image!=_source.Table.Schema.Tree.Pager.ImageVersion)RefreshNulls();
            if(_empty)return false;
            var value=row[0];
            if(value.Type==StorageClass.Null)return null;
            if(_table is not null)
            {
                value=value.ApplyAffinity(Affinity.Numeric);
                if(value.Type is not (StorageClass.Integer or StorageClass.Real))return false;
                long id=value.ToInteger();
                return SqlValue.Compare(value,SqlValue.FromInteger(id))==0 &&
                    _table.SeekPosition(id) && _table.CurrentRowid()==id;
            }
            _key[0]=value.ApplyAffinity(_affinity);
            if(_index!.Seek(_key) && _index.ComparePrefix(_key)==0)return true;
            return _hasNull?null:false;
        }

        public void Dispose() { }
    }

    private IEnumerable<SqlValue> ReadInIndex(InIndexSource source,bool ascending)
    {
        MarkSchemaRead(source.Table.Schema);
        var tree=source.Table.Schema.Tree;
        if(source.Fields is null)
        {
            var cursor=tree.CreateReadCursor(source.Root);
            if(cursor.SeekPosition(long.MinValue))do
            {
                long id=cursor.CurrentRowid();Tick();yield return SqlValue.FromInteger(id);
                if(!cursor.NextAfter(id))break;
            }while(true);
            yield break;
        }
        var encoding=tree.Encoding;
        var index=tree.CreateIndexReadCursor(source.Root,source.Fields);
        bool reverse=ascending && source.Fields[0].Descending;
        bool found=reverse?index.SeekReverse([]):index.Seek([]);
        while(found)
        {
            var value=RecordCodec.DecodeColumn(index.CurrentRecord(),0,encoding,out _);
            Tick();
            // A unique SQL index may contain multiple NULLs. They produce
            // no equality probe, so the loop does not need a deduplication set.
            if(value.Type!=StorageClass.Null)yield return source.Affinity==Affinity.Real?value.ApplyAffinity(Affinity.Real):value;
            found=index.IsCurrent?(reverse?index.Previous():index.Next()):
                reverse?index.SeekReverse([value],beforePrefix:true):index.Seek([value],afterPrefix:true);
        }
    }
}
