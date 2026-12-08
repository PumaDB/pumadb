using PumaDB.Core;
using PumaDB.Schema;
using PumaDB.Sql;
using PumaDB.Values;
using PumaDB.Vm;

namespace PumaDB.Api;

public sealed partial class Database
{
    internal readonly record struct VirtualTerm(SqlExpression Predicate,SqlExpression[] Values);
    internal sealed class VirtualQueryPlan(VirtualIndexInfo info)
    {
        internal VirtualIndexInfo Info=info;
        // Only virtual RIGHT/FULL joins need a separately bound unmatched pass.
        // Keep this optional state off every ordinary B-tree access candidate.
        internal QueryAccess? UnmatchedRight;
        internal bool ReadRowId;
        internal ulong ReadColumns;
        internal int[] ArgumentTerms=[];
        internal bool ScalarArguments;
        internal bool Dependent;
        internal BoundExpression?[]? BoundArguments;
        internal VirtualTerm[] Terms=[];
        internal readonly SmallReferenceSet<SqlExpression> Omitted=new();
    }
    private QueryAccess PlanVirtualAccess(SelectPlan plan,int sourceIndex,SqlExpression? predicate,ResolvedTable target,bool allowOr,OrderTerm[]? inputOrder)
    {
        QueryAccess? best=null;
        EngineException? rejected=null;
        try { best=PlanVirtual(plan,sourceIndex,predicate,target,inputOrder:inputOrder); }
        catch(EngineException error)when(((int)error.Code&255)==(int)ResultCode.Constraint){rejected=error;}
        // whereLoopAddVirtual also prices a plan with scalar IN constraints
        // unavailable. A module may prefer one scan to repeated xFilter calls.
        if(best?.Virtual?.Info.Constraints.Any(c=>c.ArgumentIndex!=0 && c.IsIn && !c.HandleIn)==true)
        {
            try
            {
                var alternative=PlanVirtual(plan,sourceIndex,predicate,target,inputOrder:inputOrder,excludeIn:true);
                if(alternative.Cost<best.Cost)best=alternative;
            }
            catch(EngineException error)when(((int)error.Code&255)==(int)ResultCode.Constraint){ }
        }
        // whereLoopAddOr gives each branch its own xBestIndex/xFilter plan
        // and deduplicates identities after checking that branch's residual.
        // A filter-local rowid (JSON) cannot identify rows across inputs.
        if(allowOr && plan.Sources.Length==1 && !target.Virtual!.Table.FilterLocalRowIds && FirstOr(predicate) is not null)
            foreach(var candidate in Conjuncts(predicate))
                if(candidate is BinaryExpression {Operator:"OR"} or && !ContainsCollation(or))
                {
                    var rest=CombineTerms(Conjuncts(predicate).Where(e=>!ReferenceEquals(e,or)));
                    var branches=new QueryAccess[OrLeaves(or)];int at=0;
                    bool Branch(SqlExpression expression)
                    {
                        if(expression is BinaryExpression {Operator:"OR"} either)return Branch(either.Left)&&Branch(either.Right);
                        var condition=AndExpression(rest,expression);
                        QueryAccess branch;
                        try { branch=PlanVirtual(plan,sourceIndex,condition,target,false,[]); }
                        catch(EngineException error)when(((int)error.Code&255)==(int)ResultCode.Constraint){return false;}
                        // An unconstrained scan is no useful OR alternative.
                        if(!branch.Virtual!.Info.Constraints.Any(c=>c.Usable && c.ArgumentIndex>0))return false;
                        branch.Virtual.ReadRowId=!target.Table.WithoutRowid;
                        if(target.Table.WithoutRowid)
                            foreach(var key in target.Table.PrimaryKey!.Columns)branch.Virtual.ReadColumns|=1UL<<Math.Min(63,target.Table.RequireColumn(key.ColumnName!));
                        branch.ResidualWhere=condition;branches[at++]=branch;return true;
                    }
                    if(!Branch(or))continue;
                    double cost=0,rows=0;bool dependent=false;
                    foreach(var branch in branches){cost+=branch.Cost;rows+=branch.EstimatedRows;dependent|=branch.Dependent;}
                    if(best is null || cost<best.Cost)
                        best=new(plan.Sources[sourceIndex],target){Alternatives=branches,Cost=cost,EstimatedRows=rows,Dependent=dependent,EnforcedOrPredicate=predicate};
                }
        if(best is not null)return best;
        if(plan.Sources.Length==1)throw new EngineException(ResultCode.Error,"no query solution");
        throw rejected!;
        static bool ContainsCollation(SqlExpression expression)=>expression is CollateExpression || QueryChildren(expression).Any(ContainsCollation);
    }
    private QueryAccess PlanVirtual(SelectPlan plan,int sourceIndex,SqlExpression? predicate,ResolvedTable target,bool allowLimit=true,OrderTerm[]? inputOrder=null,bool excludeIn=false)
    {
        var source=plan.Sources[sourceIndex];var constraints=new List<VirtualConstraint>();var terms=new List<VirtualTerm>();
        var metadata=QueryMetadata(plan);
        bool unavailableOuterMatch=false;
        void Add(SqlExpression expression,SqlExpression key,string op,SqlExpression? value=null,IReadOnlyList<SqlExpression>? many=null)
        {
            if(StripCollation(key) is not NameExpression name || QuerySource(name,plan)!=sourceIndex) return;
            int column=name.ColumnIn(target.Table);
            VirtualConstraintOperator? operation=op switch {"=" or "==" or "IN"=>VirtualConstraintOperator.Equal,">"=>VirtualConstraintOperator.GreaterThan,">="=>VirtualConstraintOperator.GreaterOrEqual,"<"=>VirtualConstraintOperator.LessThan,"<="=>VirtualConstraintOperator.LessOrEqual,"IS"=>VirtualConstraintOperator.Is,"IS NOT"=>VirtualConstraintOperator.IsNot,"!=" or "<>"=>VirtualConstraintOperator.NotEqual,"ISNULL"=>VirtualConstraintOperator.IsNull,"NOTNULL"=>VirtualConstraintOperator.IsNotNull,"LIKE"=>VirtualConstraintOperator.Like,"GLOB"=>VirtualConstraintOperator.Glob,"MATCH"=>VirtualConstraintOperator.Match,"REGEXP"=>VirtualConstraintOperator.Regexp,_=>null};
            if (operation is null && expression is CallExpression { Arguments.Count: 2 } function)
            {
                int code = VirtualCall(() => target.Virtual!.Table.FindFunctionConstraint(function.Name.ToLowerInvariant(), 2));
                if (code != 0 && code is < 150 or > 255) throw new EngineException(ResultCode.Error, "invalid virtual table function constraint code");
                if (code != 0) operation = (VirtualConstraintOperator)code;
            }
            if(operation is null) return;
            // whereexpr.c exposes IS NULL/IS NOT NULL as unary constraints.
            // Passing a NULL argv instead changes a module's selected SQL.
            if (value is LiteralExpression { Value.Type: StorageClass.Null } && op is "IS" or "IS NOT" &&
                expression is BinaryExpression original && ReferenceEquals(original.Left, key))
            { operation = op == "IS" ? VirtualConstraintOperator.IsNull : VirtualConstraintOperator.IsNotNull; value = null; }
            // whereexpr.c retains operands only for usable column terms. In
            // particular, the reversed side of a comparison commonly fails
            // the column/source test and needs no one-element argv array.
            SqlExpression[] values=value is not null?[value]:many?.ToArray()??[];
            BuiltinCollation collation=expression is BinaryExpression comparison
                ? ExpressionRuntime.ComparisonCollation(comparison.Left,comparison.Right,metadata)
                : values.Length==1?ExpressionRuntime.ComparisonCollation(key,values[0],metadata):ExpressionRuntime.CollationOf(key,metadata);
            if(expression is InExpression {Query.ResultMetadata:{ } result} && values is [RowValueElementExpression field])
                collation=ExpressionRuntime.ComparisonCollation(key,new QueryColumnExpression(result[field.Index]),metadata);
            // RTREE MATCH constructors are intentionally not SQL deterministic.
            // Like whereexpr.c, evaluate their parameters at xFilter, before
            // scanning this virtual source. The callback executes during search.
            bool usable=!unavailableOuterMatch;
            foreach(var input in values)if(!VirtualArgumentAvailable(input,plan,sourceIndex-1,operation==VirtualConstraintOperator.Match)){usable=false;break;}
            // where.c does not expose a table-function argument as an input
            // before its source loop exists. Preserve explicit unusable WHERE
            // constraints, which xBestIndex may reject; only the synthesized
            // hidden-column equality is absent at this loop position.
            if(!usable && source.TableArguments is { } arguments && column>=0 && target.Table.Columns[column].VirtualHidden &&
                operation==VirtualConstraintOperator.Equal && values.Length==1 && arguments.Any(a=>ReferenceEquals(a,values[0]) || SqlSemanticValidator.Signature(a)==SqlSemanticValidator.Signature(values[0])))
            {
                // A table-function argument is evaluated at xFilter. Unlike a
                // reusable WHERE search key it may contain volatile functions;
                // it still cannot depend on a source to this loop's right.
                usable=VirtualArgumentAvailable(values[0],plan,sourceIndex-1,true);
                if(!usable)return;
            }
            if(excludeIn && many is not null)usable=false;
            constraints.Add(new(column,operation.Value,usable,CollationCallbacks.Name(collation),values.Length==1 && values[0] is LiteralExpression l?l.Value:null,many is not null));
            terms.Add(new(expression,values));
        }
        AddTerms(predicate);
        // whereexpr.c still reports MATCH on the preserved side of a later
        // outer join, but it cannot restrict that side before the join. FTS5
        // must see the unusable constraint and reject the plan even when the
        // joined table is empty. Unary + intentionally suppresses this rule.
        unavailableOuterMatch=true;
        int beforeOuterMatch=constraints.Count;
        for(int joined=sourceIndex+1;joined<plan.Sources.Length;joined++)
            if(plan.Sources[joined].Join is "LEFT" or "FULL")
                foreach(var term in Conjuncts(plan.Sources[joined].On))
                    if(term is LikeExpression {Operator:"MATCH"} || term is CallExpression call && call.Name.Equals("MATCH",StringComparison.OrdinalIgnoreCase))
                        AddTerms(term);
        unavailableOuterMatch=false;
        bool hasUnavailableOuterMatch=constraints.Count!=beforeOuterMatch;
        void AddTerms(SqlExpression? expression)
        {
            switch(expression)
            {
                case BinaryExpression {Operator:"AND"} and:AddTerms(and.Left);AddTerms(and.Right);break;
                case BinaryExpression binary:
                    if(binary.Operator is ">" or ">=" or "<" or "<=" &&
                        binary.Left is RowExpression lhs && binary.Right is RowExpression rhs && lhs.Values.Count==rhs.Values.Count)
                    {
                        // A tuple's strict bound only implies an inclusive
                        // first-field bound. The synthetic term cannot omit
                        // its original tuple residual, even if the module asks.
                        string op=binary.Operator[0]=='>'?">=":"<=";
                        var prefix=new BinaryExpression(op,lhs.Values[0],rhs.Values[0]);
                        Add(prefix,prefix.Left,op,prefix.Right);
                        Add(prefix,prefix.Right,ReverseComparison(op),prefix.Left);
                        break;
                    }
                    Add(expression,binary.Left,binary.Operator,binary.Right);Add(expression,binary.Right,ReverseComparison(binary.Operator),binary.Left);break;
                case InExpression {Query:null,Negated:false} included:Add(expression,included.Operand,"IN",many:included.Values);break;
                case InExpression {Query:{PreparedQuery:{CorrelationDepth:0} selected} query,Negated:false} included:
                    if(HasQueryWindows(selected))break;
                    int width=included.Operand is RowExpression tuple?tuple.Values.Count:1;
                    if(width!=selected.Columns.Length)break;
                    for(int field=0;field<width;field++)
                        Add(expression,included.Operand is RowExpression row?row.Values[field]:included.Operand,"IN",
                            many:[new RowValueElementExpression(query,field,width)]);
                    break;
                // whereexpr.c gives BETWEEN two virtual range children. Keep
                // their shared parent until both bounds are implemented.
                case BetweenExpression {Negated:false} between:
                    if(between.Operand is RowExpression operand && between.Lower is RowExpression lower &&
                        between.Upper is RowExpression upper && operand.Values.Count==lower.Values.Count && operand.Values.Count==upper.Values.Count)
                    {
                        // Both first-field bounds are necessary, but neither
                        // proves the tuple tails. Keep the original residual.
                        AddTerms(new BinaryExpression(">=",operand,lower));
                        AddTerms(new BinaryExpression("<=",operand,upper));
                        break;
                    }
                    Add(expression,between.Operand,">=",between.Lower);
                    Add(expression,between.Operand,"<=",between.Upper);
                    // A spatial join often puts the virtual columns on the
                    // bounds (point BETWEEN min AND max). Offer the commuted
                    // terms too, as whereexpr.c does. Keep the parent residual:
                    // accepting one bound alone cannot prove the BETWEEN.
                    var lowerBound=new BinaryExpression("<=",between.Lower,between.Operand);
                    var upperBound=new BinaryExpression(">=",between.Upper,between.Operand);
                    Add(lowerBound,lowerBound.Left,"<=",lowerBound.Right);
                    Add(upperBound,upperBound.Left,">=",upperBound.Right);break;
                case UnaryExpression unary:Add(expression,unary.Operand,unary.Operator);break;
                case LikeExpression {Negated:false} like:
                    // whereexpr.c offers prefix bounds to virtual modules as
                    // well as the original operator. A numeric-looking bound
                    // is unsafe even when a virtual column declares TEXT.
                    if(LikeRange(like,out var prefixLower,out var prefixUpper) && prefixLower!="-" &&
                        SqliteNumeric.ParseReal(System.Text.Encoding.UTF8.GetBytes(prefixLower),out _)<=0 &&
                        SqliteNumeric.ParseReal(System.Text.Encoding.UTF8.GetBytes(prefixUpper),out _)<=0)
                    {
                        if(like.Operator=="LIKE")prefixLower=string.Create(prefixLower.Length,prefixLower,static (span,text)=>
                        {for(int i=0;i<span.Length;i++)span[i]=text[i] is >= 'a' and <= 'z'?(char)(text[i]-32):text[i];});
                        var key=new CollateExpression(like.Operand,like.Operator=="LIKE"?"NOCASE":"BINARY");
                        var low=new BinaryExpression(">=",key,new LiteralExpression(SqlValue.FromText(prefixLower)));
                        var high=new BinaryExpression("<",key,new LiteralExpression(SqlValue.FromText(prefixUpper)));
                        Add(low,key,">=",low.Right);Add(high,key,"<",high.Right);
                    }
                    if(like.Escape is null)Add(expression,like.Operand,like.Operator,like.Pattern);break;
                case CallExpression { Arguments.Count:2 } call when call.Name.Equals("LIKE",StringComparison.OrdinalIgnoreCase) ||
                    call.Name.Equals("GLOB",StringComparison.OrdinalIgnoreCase) || call.Name.Equals("REGEXP",StringComparison.OrdinalIgnoreCase) ||
                    call.Name.Equals("MATCH",StringComparison.OrdinalIgnoreCase):
                    // An application override still has a usable operator
                    // constraint, but cannot promise the built-in prefix range.
                    Add(expression,call.Arguments[1],call.Name.ToUpperInvariant(),call.Arguments[0]);break;
                case CallExpression { Arguments.Count: 2, VirtualFunction: not null } call:
                    Add(expression, call.Arguments[0], "FUNCTION", call.Arguments[1]); break;
            }
        }
        VirtualOrderTerm[] order=[];
        int distinctMode = plan.GroupBy.Length != 0 ? GroupOrderMatches(plan, metadata) ? 0 : 1
            : plan.Distinct ? plan.Order.Length != 0 ? 3 : 2 : 0;
        bool distinctUnique = false;
        if (plan.Distinct && plan.GroupBy.Length == 0 && plan.Sources.Length == 1 && target.Table.PrimaryKey is { } primary)
        {
            distinctUnique = primary.Columns.All(k => k.ColumnName is { } column &&
                (target.Table.WithoutRowid || target.Table.Columns[target.Table.RequireColumn(column)].NotNull) &&
                plan.Columns.Any(e => StripCollation(e) is NameExpression n && QuerySource(n, plan) == sourceIndex &&
                    SchemaNames.Equal(n.Parts[^1], column)));
            if (distinctUnique) distinctMode = 0;
        }
        var requestedOrder = inputOrder ?? (plan.GroupBy.Length != 0 && !GroupOrderMatches(plan, metadata)
            ? plan.GroupBy.Select(e => new OrderTerm(e, false, null)).ToArray()
            : plan.Order.Length == 0 && plan.Distinct && !distinctUnique
                ? plan.Columns.Select(e => new OrderTerm(e, false, null)).ToArray() : plan.Order);
        bool extremum = false;
        if (inputOrder is null && plan.Aggregate && plan.Sources.Length == 1 && !target.Table.WithoutRowid)
        {
            var aggregate = OrderedAggregateCall(plan);
            // select.c/minMaxQuery supplies this order to xBestIndex too.
            // Rowids cannot be NULL; a module consuming the order permits the
            // existing aggregate loop to stop at its first qualifying input.
            if (IsExtremum(plan, aggregate) && StripCollation(aggregate!.Arguments[0]) is NameExpression name &&
                QuerySource(name, plan) == sourceIndex && name.ColumnIn(target.Table) < 0)
            {
                requestedOrder = [new(aggregate.Arguments[0], SchemaNames.Equal(aggregate.Name, "max"), null)];
                extremum = true;
            }
        }
        if(requestedOrder.Length!=0)
        {
            order=new VirtualOrderTerm[requestedOrder.Length];
            for(int i=0;i<order.Length;i++)
            {
                var term=requestedOrder[i];
                if(StripCollation(term.Expression) is not NameExpression name || QuerySource(name,plan)!=sourceIndex ||
                    term.NullsFirst is bool first && first==term.Descending){order=[];break;}
                order[i]=new(name.ColumnIn(target.Table),term.Descending);
            }
        }
        int predicateCount=constraints.Count;
        bool limitEligible=allowLimit && plan.Compounds.Length==0 && plan.Limit is not null && plan.Sources.Length==1 && plan.GroupBy.Length==0 && !plan.Distinct && !plan.Aggregate && !HasQueryWindows(plan) && order.Length==plan.Order.Length &&
            Conjuncts(predicate).All(e=>terms.Any(t=>ReferenceEquals(t.Predicate,e) && t.Values.All(v=>!HasName(v))));
        if(limitEligible)
        {
            void Limit(SqlExpression expression,VirtualConstraintOperator op)
            {constraints.Add(new(0,op,true,"BINARY",expression is LiteralExpression l?l.Value:null,false));terms.Add(new(expression,[expression]));}
            if(plan.Offset is not null)Limit(plan.Offset,VirtualConstraintOperator.Offset);
            Limit(plan.Limit!,VirtualConstraintOperator.Limit);
        }
        ulong used=0;bool rowidUsed=false;SmallReferenceSet<SqlExpression>? omitted=null;
        void Used(SqlExpression expression)
        {
            PreparationDiagnostics.Count("virtual-demand-expression-visits");
            if(omitted?.Contains(expression)==true)return;
            if(expression is SubqueryExpression or ExistsExpression or InExpression {Query:not null}){used=ulong.MaxValue;rowidUsed=true;}
            if(expression is NameExpression n && QuerySource(n,plan)==sourceIndex){int column=n.ColumnIn(target.Table);if(column>=0)used|=1UL<<Math.Min(63,column);else rowidUsed=true;}
            foreach(var child in QueryChildren(expression))Used(child);
        }
        foreach(var e in QueryExpressions(plan))Used(e);
        ulong declaredUsed=used;
        // where.c includes the WITHOUT ROWID primary key in colUsed even
        // when no result expression names it. Modules may need it for row
        // identity during OR unions and outer joins.
        if(target.Table.WithoutRowid)
            foreach(var key in target.Table.PrimaryKey!.Columns)
                declaredUsed|=1UL<<Math.Min(63,target.Table.RequireColumn(key.ColumnName!));
        var info=new VirtualIndexInfo(constraints,order,distinctMode,declaredUsed);
        PreparationDiagnostics.Count("virtual-best-index-calls");
        if(target.Virtual!.Table.UsesManagedCallbacks)_applicationVirtualPlanGeneration++;
        try{VirtualCall(()=>target.Virtual!.Table.BestIndex(info));}
        catch(EngineException error)when(hasUnavailableOuterMatch && error.PrimaryCode==ResultCode.Constraint)
        {throw new EngineException(ResultCode.Error,"no query solution");}
        bool scalarIn=constraints.Any(c=>c.ArgumentIndex!=0 && c.IsIn && !c.HandleIn);
        if(scalarIn){info.OrderByConsumed=false;info.Unique=false;}
        // whereLoopAddVirtualOne requires every preceding constraint to be
        // used, including OFFSET before LIMIT. Otherwise the module's LIMIT
        // would truncate rows that the outer executor still needs to skip.
        if(limitEligible)
            for(int i=predicateCount;i<constraints.Count;i++)
                if(constraints[i].ArgumentIndex!=0 && (scalarIn || constraints.Take(i).Any(c=>c.ArgumentIndex==0)))
                    return PlanVirtual(plan,sourceIndex,predicate,target,false,inputOrder,excludeIn);
        // xBestIndex supplies a dense, one-based argvIndex. Build that direct
        // map once instead of sorting two temporary vectors of the same terms.
        int argumentCount=0;
        foreach(var constraint in constraints)if(constraint.ArgumentIndex!=0)argumentCount++;
        int[] argumentTerms=argumentCount==0?[]:new int[argumentCount];
        Array.Fill(argumentTerms,-1);
        bool scalarArguments=true,dependent=false;
        for(int i=0;i<constraints.Count;i++)
        {
            var constraint=constraints[i];if(constraint.ArgumentIndex==0)continue;
            int index=constraint.ArgumentIndex-1;
            if(!constraint.Usable || (uint)index>=(uint)argumentCount || argumentTerms[index]!=-1 || constraint.HandleIn && !constraint.IsIn)
                throw new EngineException(ResultCode.Error,target.Table.Name+".xBestIndex malfunction");
            argumentTerms[index]=i;
            scalarArguments&=!constraint.IsIn && terms[i].Values.Length==1 && constraint.Operator is not (VirtualConstraintOperator.Limit or VirtualConstraintOperator.Offset);
            foreach(var value in terms[i].Values)dependent|=HasName(value);
        }
        if(double.IsNaN(info.EstimatedCost) || info.EstimatedCost<0 || info.EstimatedRows<0) throw new EngineException(ResultCode.Error,"invalid virtual table cost estimate");
        var query=new VirtualQueryPlan(info){ReadRowId=rowidUsed,ReadColumns=used};
        query.ArgumentTerms=argumentTerms;query.ScalarArguments=scalarArguments;
        if(scalarArguments)
        {
            query.BoundArguments=argumentCount==0?[]:new BoundExpression?[argumentCount];
            for(int i=0;i<argumentCount;i++)query.BoundArguments[i]=BoundExpression.TryCreate(terms[argumentTerms[i]].Values[0],metadata,encoding:ConnectionEncoding);
        }
        for(int i=0;i<constraints.Count;i++) if(constraints[i].Omit && constraints[i].Usable && constraints[i].ArgumentIndex!=0)
        {
            var expression=terms[i].Predicate;
            if(expression is InExpression {Operand:RowExpression tuple})
            {
                // A subset of tuple columns cannot establish membership of
                // the complete row. All-at-once column sets also lose pairing.
                int supplied=0;
                for(int j=0;j<constraints.Count;j++)if(ReferenceEquals(terms[j].Predicate,expression) &&
                    constraints[j] is {Omit:true,Usable:true,ArgumentIndex:>0,HandleIn:false})supplied++;
                if(supplied!=tuple.Values.Count)continue;
            }
            if(expression is BetweenExpression)
            {
                bool both=true;
                for(int j=0;j<constraints.Count;j++)if(ReferenceEquals(terms[j].Predicate,expression) &&
                    (!constraints[j].Omit || !constraints[j].Usable || constraints[j].ArgumentIndex==0)){both=false;break;}
                if(!both)continue;
            }
            query.Omitted.Add(expression);
        }
        if(query.Omitted.Count!=0 && !target.Virtual!.Table.UsesManagedCallbacks)
        {omitted=query.Omitted;used=0;rowidUsed=false;foreach(var e in QueryExpressions(plan))Used(e);query.ReadColumns=used;query.ReadRowId=rowidUsed;}
        // These terms have exactly the plan's lifetime. Direct ownership avoids
        // weak handles, identity hashes and finalizer work during preparation.
        query.Terms=terms.ToArray();
        query.Dependent=dependent;
        return new(source,target) {Virtual=query,Cost=info.EstimatedCost,EstimatedRows=info.EstimatedRows,Dependent=query.Dependent,
            Extremum=extremum && info.OrderByConsumed};
    }
    private bool VirtualArgumentAvailable(SqlExpression value,SelectPlan plan,int last,bool match)
    {
        if(value is RowValueElementExpression {Operand:SubqueryExpression {PreparedQuery.CorrelationDepth:0}})return true;
        if(AvailableThrough(value,plan,last))return true;
        if(!match)return false;
        if(value is CallExpression call && (call.IsWindow || IsAggregate(call)))return false;
        if(value is not (CallExpression or UnaryExpression or BinaryExpression or CastExpression or CollateExpression or CaseExpression or LikeExpression))return false;
        foreach(var argument in QueryChildren(value))if(!VirtualArgumentAvailable(argument,plan,last,true))return false;
        return true;
    }
    private void VirtualScalarValues(VirtualQueryPlan plan,SqlValue[] bindings,SqlRow? context,Span<SqlValue> values)
    {
        var terms=plan.Terms;
        for(int i=0;i<values.Length;i++)values[i]=context is not null && plan.BoundArguments![i] is { } bound?bound.Evaluate(context,bindings):ExpressionRuntime.Evaluate(this,terms[plan.ArgumentTerms[i]].Values[0],context,bindings);
    }
    private IEnumerable<VirtualTableArgument[]> VirtualArguments(VirtualQueryPlan plan,SqlValue[] bindings,SqlRow? context)
    {
        var terms=plan.Terms;
        var indexes=plan.ArgumentTerms;
        if(plan.ScalarArguments)
        {
            var args=new VirtualTableArgument[indexes.Length];
            for(int i=0;i<args.Length;i++)args[i]=new(context is not null && plan.BoundArguments![i] is { } bound?bound.Evaluate(context,bindings):ExpressionRuntime.Evaluate(this,terms[indexes[i]].Values[0],context,bindings));
            yield return args;yield break;
        }
        foreach(int index in indexes)
            if(terms[index].Predicate is InExpression {Query:not null})
            {
                foreach(var args in VirtualQueryInArguments(plan,bindings,context))yield return args;
                yield break;
            }
        var choices=new VirtualTableArgument[indexes.Length][];
        for(int at=0;at<indexes.Length;at++)
        {
            int i=indexes[at];var term=terms[i];var constraint=plan.Info.Constraints[i];
            var values=term.Values.Select(e=>ExpressionRuntime.Evaluate(this,e,context,bindings)).ToArray();
            if(constraint.Operator is VirtualConstraintOperator.Limit or VirtualConstraintOperator.Offset)
            {
                long amount=constraint.Operator==VirtualConstraintOperator.Offset?Math.Max(0,QueryLimit(term.Values[0],0,bindings,context)):QueryLimit(term.Values[0],-1,bindings,context);
                // whereexpr.c exposes the original LIMIT and OFFSET as
                // independent arguments, whether or not OFFSET is omitted.
                values=[SqlValue.FromInteger(amount)];
            }
            if(constraint.IsIn)values=values.Select(v=>new[]{v}).Distinct(new QueryKeyComparer([ResolveCollation(constraint.Collation)])).Select(v=>v[0]).ToArray();
            choices[at]=constraint.IsIn && constraint.HandleIn ? [new(SqlValue.Null,values)] : constraint.IsIn ? values.Select(v=>new VirtualTableArgument(v)).ToArray() : [new(values.Length==0?SqlValue.Null:values[0])];
            if(choices[at].Length==0)yield break;
        }
        var positions=new int[choices.Length];
        while(true)
        {
            var args=new VirtualTableArgument[choices.Length];for(int i=0;i<args.Length;i++)args[i]=choices[i][positions[i]];yield return args;
            int at=positions.Length-1;
            while(at>=0 && ++positions[at]==choices[at].Length){positions[at]=0;at--;}
            if(at<0)yield break;
        }
    }
}
