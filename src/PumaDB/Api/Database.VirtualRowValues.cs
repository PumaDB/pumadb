using PumaDB.Sql;
using PumaDB.Storage;
using PumaDB.Values;
using PumaDB.Vm;

namespace PumaDB.Api;

public sealed partial class Database
{
    private SelectPlan ExpandVirtualRowEqualities(SelectPlan plan)
    {
        // whereexpr.c decomposes conjunctive vector equality before xBestIndex.
        // Each scalar term then owns its own omit flag, including when another
        // tuple field has unary '+' and cannot be used as a constraint.
        SqlExpression? Rewrite(SqlExpression? expression)
        {
            if (expression is BinaryExpression { Operator: "AND" } and)
            {
                var left = Rewrite(and.Left)!; var right = Rewrite(and.Right)!;
                return ReferenceEquals(left, and.Left) && ReferenceEquals(right, and.Right)
                    ? and : and with { Left = left, Right = right };
            }
            if (expression is not BinaryExpression { Operator: "=" or "==" or "IS" } comparison) return expression;
            int width = comparison.Left is RowExpression lhs ? lhs.Values.Count :
                comparison.Left is SubqueryExpression { PreparedQuery.CorrelationDepth: 0 } query ? query.PreparedQuery.Columns.Length : 0;
            if (width < 2 || !Fields(comparison.Left, width) || !Fields(comparison.Right, width) ||
                !VirtualColumn(comparison.Left) && !VirtualColumn(comparison.Right)) return expression;
            SqlExpression? result = null;
            for (int i = 0; i < width; i++)
                result = AndExpression(result, new BinaryExpression(comparison.Operator,
                    Field(comparison.Left, i, width), Field(comparison.Right, i, width)));
            return result;
        }
        bool VirtualColumn(SqlExpression expression)
        {
            if (expression is not RowExpression tuple) return false;
            foreach (var field in tuple.Values)
                if (StripCollation(field) is NameExpression name && QuerySource(name, plan) is int source && source >= 0 &&
                    plan.Sources[source].Resolved?.Virtual is not null) return true;
            return false;
        }
        static bool Fields(SqlExpression expression, int width) => expression switch
        {
            RowExpression tuple => tuple.Values.Count == width,
            // Correlated subqueries retain the vector's single evaluation
            // until a per-invocation register owner can be shared by slices.
            SubqueryExpression { PreparedQuery: { CorrelationDepth: 0 } query } => query.Columns.Length == width,
            _ => false
        };
        static SqlExpression Field(SqlExpression expression, int index, int width) => expression is RowExpression tuple
            ? tuple.Values[index] : new RowValueElementExpression(expression, index, width);

        var where = Rewrite(plan.Where);
        var sources = plan.Sources;
        for (int i = 0; i < sources.Length; i++)
        {
            var on = Rewrite(sources[i].On);
            if (ReferenceEquals(on, sources[i].On)) continue;
            if (ReferenceEquals(sources, plan.Sources)) sources = (SelectSource[])sources.Clone();
            sources[i] = sources[i] with { On = on };
        }
        return ReferenceEquals(where, plan.Where) && ReferenceEquals(sources, plan.Sources) ? plan :
            plan with { Where = where, Sources = sources, AccessPaths = null };
    }

    private IEnumerable<VirtualTableArgument[]> VirtualQueryInArguments(VirtualQueryPlan plan,SqlValue[] bindings,SqlRow? context)
    {
        // wherecode.c projects the used fields of one IN row into a shared
        // ephemeral key. Independent per-column loops would invent cross-pairs.
        var args=new VirtualTableArgument[plan.ArgumentTerms.Length];
        var assigned=new bool[args.Length];
        foreach(var result in Visit(0))yield return result;

        IEnumerable<VirtualTableArgument[]> Visit(int at)
        {
            if(at==args.Length){yield return (VirtualTableArgument[])args.Clone();yield break;}
            if(assigned[at]){foreach(var result in Visit(at+1))yield return result;yield break;}
            int index=plan.ArgumentTerms[at];var term=plan.Terms[index];var constraint=plan.Info.Constraints[index];
            if(term.Predicate is InExpression {Query:{PreparedQuery:{ } selected} query} owner &&
                term.Values is [RowValueElementExpression field])
            {
                var positions=new List<int>();var fields=new List<int>();var collations=new List<BuiltinCollation>();
                for(int i=at;i<args.Length;i++)
                {
                    int next=plan.ArgumentTerms[i];
                    if(ReferenceEquals(plan.Terms[next].Predicate,owner) &&
                        plan.Info.Constraints[next].HandleIn==constraint.HandleIn &&
                        plan.Terms[next].Values is [RowValueElementExpression slice])
                    {
                        // All-at-once inputs own separate column collections;
                        // their complete original tuple residual is retained.
                        if(constraint.HandleIn && i!=at)continue;
                        positions.Add(i);fields.Add(slice.Index);
                        collations.Add(ResolveCollation(plan.Info.Constraints[next].Collation));
                    }
                }
                using var keys=new EphemeralKeySet(collations.ToArray(),QueryMemoryBytes,Options.Vfs,QuerySpillReporter);
                foreach(var row in InSourceRows(query,selected,bindings,context))
                {
                    var key=new SqlValue[fields.Count];bool nullKey=false;
                    for(int i=0;i<key.Length;i++){key[i]=row[fields[i]].OwnedCopy();nullKey|=key[i].Type==StorageClass.Null;}
                    if(!nullKey || constraint.HandleIn)keys.Add(key);
                }
                foreach(int position in positions)assigned[position]=true;
                try
                {
                    if(constraint.HandleIn)
                    {
                        args[at]=new(SqlValue.Null,keys.Read(ordered:true).Select(row=>row[0]).ToArray());
                        foreach(var result in Visit(at+1))yield return result;
                    }
                    else foreach(var key in keys.Read(ordered:true))
                    {
                        for(int i=0;i<positions.Count;i++)args[positions[i]]=new(key[i]);
                        foreach(var result in Visit(at+1))yield return result;
                    }
                }
                finally{foreach(int position in positions)assigned[position]=false;}
                yield break;
            }
            var values=term.Values.Select(e=>ExpressionRuntime.Evaluate(this,e,context,bindings)).ToArray();
            if(constraint.Operator is VirtualConstraintOperator.Limit or VirtualConstraintOperator.Offset)
                values=[SqlValue.FromInteger(constraint.Operator==VirtualConstraintOperator.Offset?
                    Math.Max(0,QueryLimit(term.Values[0],0,bindings,context)):QueryLimit(term.Values[0],-1,bindings,context))];
            if(constraint.IsIn)
                values=values.Select(v=>new[]{v}).Distinct(new QueryKeyComparer([ResolveCollation(constraint.Collation)])).Select(v=>v[0]).ToArray();
            if(constraint.IsIn && constraint.HandleIn)
            {
                args[at]=new(SqlValue.Null,values);
                foreach(var result in Visit(at+1))yield return result;
            }
            else
            {
                if(!constraint.IsIn && values.Length==0)values=[SqlValue.Null];
                foreach(var value in values)
                {
                    args[at]=new(value);
                    foreach(var result in Visit(at+1))yield return result;
                }
            }
        }
    }
}
