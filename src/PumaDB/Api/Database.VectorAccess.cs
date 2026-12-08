using PumaDB.Platform;
using PumaDB.Sql;
using PumaDB.Storage;
using PumaDB.Values;
using PumaDB.Vm;

namespace PumaDB.Api;

public sealed partial class Database
{
    private double InCardinality(SubqueryExpression query)
    {
        double estimate=25;
        if(!SqlSemanticValidator.TryGetQuery(query,out var plan))return estimate;
        if(plan!.Limit is LiteralExpression {Value.Type:StorageClass.Integer} limit && limit.Value.Integer>=0)
            estimate=Math.Min(estimate,limit.Value.Integer);
        if(plan.Compounds.Length==0)
        {
            // select.c assigns one output row to an aggregate without GROUP
            // BY. HAVING/LIMIT can remove that row but cannot add more. Using
            // the input-table population here discouraged a single index
            // probe, even for (key,label) IN (SELECT count(*),'label' ...).
            if(plan.Aggregate && plan.GroupBy.Length==0)estimate=1;
            else if(plan.Values is { } values)estimate=Math.Min(estimate,values.Length);
            else if(plan.Sources is [{Resolved:{View:null,Virtual:null} table}])
                estimate=Math.Min(estimate,Statistics(table.Schema).Tables.GetValueOrDefault(table.Table.Name,estimate));
        }
        return Math.Max(1,estimate);
    }

    private IEnumerable<SqlValue[]> VectorInPrefixes(QueryAccess path,IEnumerable<SqlValue[]> prior,
        SqlValue[] bindings,SqlRow? context)
    {
        int skip=path.SkipColumns,width=skip+path.Equality.Length;
        var key=new SqlValue[width];
        var selected=new Dictionary<InExpression,SqlValue[]>(ReferenceEqualityComparer.Instance);
        var columns=new int[path.Equality.Length];
        var collations=new BuiltinCollation[width];
        var order=new OrderTerm[width];
        for(int i=0;i<skip;i++)
        {collations[i]=path.Fields[i].Collation;order[i]=new(new LiteralExpression(SqlValue.Null),path.Fields[i].Descending,null);}
        for(int i=0;i<path.Equality.Length;i++)
        {
            var term=path.Equality[i];bool descending=path.Index is not null && path.Fields[skip+i].Descending;
            if(term.EnforcedTerm is InExpression {Operand:RowExpression tuple} owner)
            {
                columns[i]=-1;
                for(int field=0;field<tuple.Values.Count;field++)if(ReferenceEquals(tuple.Values[field],term.Key)){columns[i]=field;break;}
                // wherecode.c scans an IN tuple's projected ephemeral key in
                // the direction of its first constrained index field.
                for(int j=0;j<i;j++)if(ReferenceEquals(path.Equality[j].EnforcedTerm,owner)){descending=order[skip+j].Descending;break;}
            }
            collations[skip+i]=term.Collation;order[skip+i]=new(term.Key,descending,null);
        }
        using var sorter=new RecordSorter(Options.Vfs??PlatformVfs.Default,QueryMemoryBytes,Limits[Core.LimitCategory.WorkerThreads],
            new QueryOrderComparer(order,collations,ConnectionEncoding));
        var comparer=new QueryKeyComparer(collations,ConnectionEncoding);
        try
        {
            foreach(var prefix in prior)
            {
                prefix.CopyTo(key,0);
                Add(0);
            }
            SqlValue[]? previous=null;
            foreach(var entry in sorter.Read())
            {
                if(previous is not null && comparer.Equals(previous,entry.Keys))continue;
                previous=entry.Keys;yield return entry.Keys;
            }
        }
        finally{Count(StatementStatus.SpillBytes,sorter.SpillBytes);}

        void Add(int at)
        {
            if(at==path.Equality.Length)
            {
                var owned=new SqlValue[key.Length];
                for(int i=0;i<key.Length;i++)owned[i]=key[i].OwnedCopy();
                sorter.Add(owned,[]);return;
            }
            var term=path.Equality[at];
            if(term.EnforcedTerm is InExpression {Operand:RowExpression} owner)
            {
                if(selected.TryGetValue(owner,out var row)){Set(at,term,row[columns[at]]);return;}
                foreach(var values in Tuples(owner))
                {
                    selected.Add(owner,values);
                    try{Set(at,term,values[columns[at]]);}finally{selected.Remove(owner);}
                }
            }
            else if(term.Query is { } query && SqlSemanticValidator.TryGetQuery(query,out var plan))
                foreach(var values in InSourceRows(query,plan!,bindings,context))Set(at,term,values[0]);
            else foreach(var expression in term.Values)Set(at,term,ExpressionRuntime.Evaluate(this,expression,context,bindings));
        }
        void Set(int at,QueryConstraint term,SqlValue value)
        {
            value=value.ApplyAffinity(term.KeyAffinity??Affinity.Blob);
            if(value.Type==StorageClass.Null && term.Operator!="IS")return;
            key[skip+at]=value;Add(at+1);
        }
        IEnumerable<SqlValue[]> Tuples(InExpression included)
        {
            if(included.Query is { } query && SqlSemanticValidator.TryGetQuery(query,out var plan))
            {
                foreach(var row in InSourceRows(query,plan!,bindings,context))yield return row;
                yield break;
            }
            foreach(RowExpression tuple in included.Values)
            {
                var row=new SqlValue[tuple.Values.Count];
                for(int i=0;i<row.Length;i++)row[i]=ExpressionRuntime.Evaluate(this,tuple.Values[i],context,bindings);
                yield return row;
            }
        }
    }
}
