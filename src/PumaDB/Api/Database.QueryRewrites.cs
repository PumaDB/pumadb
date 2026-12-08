using PumaDB.Core;
using PumaDB.Schema;
using PumaDB.Sql;
using PumaDB.Vm;
using PumaDB.Values;

namespace PumaDB.Api;

public sealed partial class Database
{
    // select.c flattenSubquery: never cross DISTINCT/aggregate/window/LIMIT or
    // outer-join barriers. Preserve names/affinities from semantic resolution.
    internal SelectPlan OptimizeQuery(SelectPlan plan)
    {
        if(SchemaNameValidation)return plan;
        if(plan.Sources.Length>64)throw new EngineException(ResultCode.Error,"at most 64 tables in a join");
        foreach(var source in plan.Sources)
            if(source.Resolved?.Virtual is not null){plan=ExpandVirtualRowEqualities(plan);break;}
        if(plan.Having is not null)plan=PushHavingGroupFilters(plan);
        if(plan.Sources.Length==0 || plan.Sources.Length==1 && plan.Sources[0].Query is null)return plan;
        plan=ReduceOuterJoins(plan);
        foreach(var input in plan.Sources)
            if(input.Query is {Sources.Length:>1} child && child.Sources.Any(s=>s.Join=="LEFT"))
            {
                plan=OmitUnusedSubqueryColumns(plan,leftJoinInputsOnly:true);
                if(plan.Sources.Length==1)plan=FlattenLeftJoinProjection(plan);
                break;
            }
        plan=OmitUnusedLeftJoins(plan);
        bool inner=plan.Sources.All(s=>s.Join is "INNER" or "COMMA");
        bool noOuter=plan.Sources.All(s=>s.Join is "INNER" or "COMMA" or "CROSS");
        if(OptimizationEnabled(TestOptimizations.QueryFlattener))
        for(int i=0;i<plan.Sources.Length;i++)
        {
            var source=plan.Sources[i];var query=source.Query;
            bool left=source.Join=="LEFT";
            if(!inner && (!left || plan.Distinct || HasQueryWindows(plan) || plan.Sources.Any(s=>s.Join is "RIGHT" or "FULL")))continue;
            if(query is null || query.NestedFrom || query.Advanced || query.Sources.Length!=1 || query.Distinct || query.GroupBy.Length!=0 || query.Having is not null || query.Order.Length!=0 || query.Limit is not null || query.Aggregate || HasQueryWindows(query) ||
                QueryExpressions(query).Any(UnsafeRewrite) || QueryExpressions(plan).Any(HasSubquery))continue;
            var origin=query.Sources[0];
            // select.c/flattenSubquery and substExpr: a direct base column
            // already becomes NULL on an unmatched LEFT row. Expressions
            // need a separate IfNullRow owner and keep the existing path.
            if(left && (origin.Resolved is not {View:null,Virtual:null} || origin.Query is not null || origin.CommonTable is not null ||
                query.Columns.Any(e=>e is not NameExpression name || QuerySource(name,query)!=0)))continue;
            if(plan.Sources.Where((_,n)=>n!=i).Any(s=>SchemaNames.Equal(s.Alias,origin.Alias)))
            {
                if(!left)continue;
                origin=origin with {Alias=source.Alias,DisplayAlias=origin.DisplayAlias??origin.Alias};
            }
            SqlExpression Qualify(SqlExpression e)=>MapExpression(e,n=>QuerySource(n,query)==0?
                new NameExpression([origin.Alias,n.Parts[^1]]){BoundColumn=n.BoundColumn is { } bound &&
                    !SchemaNames.Equal(bound.Alias??bound.Table,origin.Alias)?bound with {Alias=origin.Alias}:n.BoundColumn}:n);
            SqlExpression Replace(NameExpression name)
            {
                int owner=QuerySource(name,plan);
                if(owner!=i)
                {
                    // substExpr preserves resolved source identities. A view
                    // hides its base rowid and unprojected columns; flattening
                    // must not make another source's bound name ambiguous.
                    if(owner>=0 && name.Parts.Count==1)
                    {
                        var baseTable=SourceTable(origin);string columnName=name.Parts[^1];
                        if(baseTable.FindColumn(columnName)>=0 || !baseTable.WithoutRowid && IsRowid(baseTable,columnName))
                            return new NameExpression([plan.Sources[owner].Alias,columnName]){BoundColumn=name.BoundColumn};
                    }
                    return name;
                }
                int column=source.ResultTable!.FindColumn(name.Parts[^1]);
                if(column<0)return name;
                var replacement=Qualify(query.Columns[column]);
                if(replacement is NameExpression {Parts.Count:1} boolean && boolean.Parts[0].ToUpperInvariant() is "TRUE" or "FALSE")
                    replacement=new LiteralExpression(SqlValue.FromInteger(SchemaNames.Equal(boolean.Parts[0],"true")?1:0));
                return DerivedColumnCollation(replacement,source.ResultTable.Columns[column]);
            }
            SqlExpression Rewrite(SqlExpression e)=>MapExpression(e,Replace);
            var sources=plan.Sources.Select(s=>s with {On=s.On is null?null:Rewrite(s.On)}).ToArray();
            var filter=query.Where is null?null:Qualify(query.Where);
            var on=AndExpression(sources[i].On,origin.On);
            // Native EP_OuterON keeps the view filter inside the join. Moving
            // it into the outer WHERE would discard unmatched rows.
            sources[i]=origin with {Join=source.Join,On=left?AndExpression(on,filter):on};
            plan=plan with {Sources=sources,Columns=plan.Columns.Select(Rewrite).ToArray(),Where=AndExpression(plan.Where is null?null:Rewrite(plan.Where),left?null:filter),
                Order=plan.Order.Select(o=>o with {Expression=Rewrite(o.Expression)}).ToArray(),GroupBy=plan.GroupBy.Select(Rewrite).ToArray(),Having=plan.Having is null?null:Rewrite(plan.Having),AccessPaths=null,
                BindingSensitive=plan.BindingSensitive || query.BindingSensitive};
        }
        if(noOuter && plan.Sources.Length>1)
        {
            var predicate=plan.Where;SelectSource[] sources=plan.Sources;
            for(int i=0;i<sources.Length;i++)if(sources[i].On is { } on)
            {
                predicate=AndExpression(predicate,on);
                if(ReferenceEquals(sources,plan.Sources))sources=(SelectSource[])sources.Clone();
                sources[i]=sources[i] with {On=null};
            }
            if(!ReferenceEquals(sources,plan.Sources))plan=plan with {Sources=sources,Where=predicate,AccessPaths=null};
            if(OptimizationEnabled(TestOptimizations.Transitive))plan=PropagateEqualities(plan);
            if(inner)plan=OrderQueryLoops(plan);
        }
        if(noOuter)
        {if(OptimizationEnabled(TestOptimizations.PushDown))plan=PushQueryPredicates(plan);}
        else if(plan.Sources.Length>2 && !plan.Sources.Any(s=>s.Join is "RIGHT" or "FULL"))
        {
            // where.c allows earlier inner inputs to be reordered even when
            // a later source is an outer-join barrier. Keep the entire suffix
            // fixed. Inner-prefix ON terms are unconditional filters; collect
            // them with WHERE, including synthesized table-function arguments.
            // The outer suffix keeps each ON at its original join boundary.
            int prefix=0;
            while(prefix<plan.Sources.Length && plan.Sources[prefix].Join is "INNER" or "COMMA")prefix++;
            if(prefix>1)
            {
                var sources=plan.Sources;var predicate=plan.Where;
                for(int i=0;i<prefix;i++)if(sources[i].On is { } on)
                {
                    if(ReferenceEquals(sources,plan.Sources))sources=(SelectSource[])sources.Clone();
                    sources[i]=sources[i] with {On=null};predicate=AndExpression(predicate,on);
                }
                if(!ReferenceEquals(sources,plan.Sources))plan=plan with {Sources=sources,Where=predicate,AccessPaths=null};
                plan=OrderQueryLoops(plan,prefix);
            }
        }
        if(!noOuter)plan=OrderOuterTableArguments(plan);
        if(plan.Sources.Length>1)plan=MaterializeJoinInputs(plan);
        plan=OmitUnusedSubqueryColumns(plan);
        if(OptimizationEnabled(TestOptimizations.QueryFlattener))plan=FlattenCompoundProjection(plan);
        return plan;
    }
    private SelectPlan OrderOuterTableArguments(SelectPlan plan)
    {
        // where.c permits an independent comma input to precede the RHS of a
        // LEFT JOIN when a table-function argument requires it. Retain the
        // normal planner for all joins without this uncommon forward dependency.
        bool forward=false;
        for(int i=0;i<plan.Sources.Length;i++)
            if(plan.Sources[i] is {Join:"LEFT",TableArguments:{ } inputs} &&
                inputs.Any(e=>!VirtualArgumentAvailable(e,plan,i-1,true))) {forward=true;break;}
        if(!forward || plan.Sources.Any(s=>s.Join is "RIGHT" or "FULL" or "CROSS"))return plan;
        var sources=new SelectSource[plan.Sources.Length];ulong used=0;
        for(int depth=0;depth<sources.Length;depth++)
        {
            bool found=false;
            for(int i=0;i<sources.Length;i++)
            {
                ulong bit=1UL<<i;if((used&bit)!=0)continue;
                var source=plan.Sources[i];ulong before=bit-1;
                if(source.Join=="LEFT" && (used&before)!=before)continue;
                sources[depth]=source;int next=depth+1;
                for(int j=0;j<sources.Length;j++)if(j!=i && (used&(1UL<<j))==0)sources[next++]=plan.Sources[j];
                var candidate=plan with {Sources=sources,AccessPaths=null};
                if(source.TableArguments is { } arguments && arguments.Any(e=>!VirtualArgumentAvailable(e,candidate,depth-1,true)))continue;
                if(source.On is { } on && !AvailableThrough(on,candidate,depth))continue;
                used|=bit;found=true;break;
            }
            if(!found)throw new EngineException(ResultCode.Error,"no query solution");
        }
        return plan with {Sources=sources,AccessPaths=null};
    }
    private static SelectPlan MaterializeJoinInputs(SelectPlan plan)
    {
        // select.c/isSelfJoinView reuses a materialized view only when neither
        // copy has a pushed predicate. Use the existing execution-owned CTE
        // store and its independent readers, spill budget and reset lifetime.
        // A source still pointing to its resolved view plan is unchanged.
        SelectSource[]? sources=null;
        bool earlyLimit=plan.Limit is not null and not LiteralExpression {Value.Type:StorageClass.Integer,Value.Integer:<0} and
            not UnaryExpression {Operator:"-",Operand:LiteralExpression {Value.Type:StorageClass.Integer,Value.Integer:>0}} &&
            plan.Order.Length==0 && !plan.Aggregate && !plan.Distinct;
        for(int i=0;i<plan.Sources.Length;i++)
        {
            var first=(sources??plan.Sources)[i];
            if(!Eligible(first))
            {
                if(first.CommonTable is {Materialized:false,ShareMaterialization:false,Uses:>1} cte &&
                    cte.Query.CorrelationDepth==0 && RequiresSeparateInput(cte.Query))
                {
                    // isSelfJoinView also covers a nonflattenable CTE. NOT
                    // MATERIALIZED permits this choice; it is not a prohibition.
                    for(int j=i+1;j<plan.Sources.Length;j++)
                        if(ReferenceEquals(plan.Sources[j].CommonTable,cte)){cte.ShareMaterialization=true;break;}
                }
                else if(i>0 && !earlyLimit && first.Query is {CorrelationDepth:0} query && RequiresSeparateInput(query))
                {
                    // fromClauseTermCanBeCoroutine: inner LIMIT/aggregate/
                    // DISTINCT/window inputs should not rerun for every outer
                    // row. Preserve streaming for an early outer LIMIT, where
                    // eager filling can do more work than the current executor.
                    sources??=(SelectSource[])plan.Sources.Clone();
                    sources[i]=first with {Query=null,CommonTable=new(first.Name.Name,null,query,true)
                        {Bound=true,Synthetic=true,Table=first.ResultTable,Uses=1}};
                }
                continue;
            }
            CommonTable? owner=null;
            for(int j=i+1;j<plan.Sources.Length;j++)
            {
                var next=(sources??plan.Sources)[j];
                if(!Eligible(next) || !ReferenceEquals(first.Query,first.Resolved!.ViewQuery) ||
                    !ReferenceEquals(next.Query,next.Resolved!.ViewQuery) || !ReferenceEquals(first.Resolved.View,next.Resolved.View) ||
                    !ReferenceEquals(first.Resolved.Schema,next.Resolved.Schema))continue;
                if(owner is null)
                {
                    owner=new(first.Name.Name,null,first.Query!,true){Bound=true,Synthetic=true,Table=first.ResultTable,Uses=1};
                    sources??=(SelectSource[])plan.Sources.Clone();
                    sources[i]=first with {Query=null,CommonTable=owner};
                }
                owner.Uses++;
                sources![j]=next with {Query=null,CommonTable=owner};
            }
            // A filtered copy cannot share another alias's result, but its
            // aggregate must still run only once when an inner loop reopens
            // it. The outermost unshared input already executes once.
            if(owner is null && i>0)
            {
                owner=new(first.Name.Name,null,first.Query!,true){Bound=true,Synthetic=true,Table=first.ResultTable,Uses=1};
                sources??=(SelectSource[])plan.Sources.Clone();
                sources[i]=first with {Query=null,CommonTable=owner};
            }
        }
        return sources is null?plan:plan with {Sources=sources,AccessPaths=null,BindingState=null};

        static bool Eligible(SelectSource source)=>source.Resolved?.View is not null &&
            source.Query is {CorrelationDepth:0} query && (query.Aggregate || query.GroupBy.Length!=0);
        static bool RequiresSeparateInput(SelectPlan query)=>query.Values is not null || query.Aggregate ||
            query.GroupBy.Length!=0 || query.Limit is not null || query.Distinct || HasQueryWindows(query);
    }
    private SelectPlan OmitUnusedSubqueryColumns(SelectPlan plan,bool leftJoinInputsOnly=false)
    {
        SelectSource[]? rewritten=null;
        for(int sourceIndex=0;sourceIndex<plan.Sources.Length;sourceIndex++)
        {
            var source=plan.Sources[sourceIndex];
            if(source.Query is not { } query)continue;
            if(leftJoinInputsOnly)
            {
                if(!CanOmitSimple(query) || query.Compounds.Length!=0 || !query.Sources.Any(s=>s.Join=="LEFT"))continue;
            }
            else if(!CanOmit(query))continue;
            var required=new bool[query.Columns.Length];bool all=false;
            void Visit(SqlExpression expression)
            {
                if(all)return;
                if(expression is NameExpression name)
                {
                    if(name.Parts[^1]=="*"){all=true;return;}
                    if(QuerySource(name,plan)==sourceIndex && source.ResultTable!.FindColumn(name.Parts[^1]) is int column && column>=0)required[column]=true;
                    return;
                }
                // Correlated subqueries can reference this source at any
                // depth. Keep their columns until that liveness is proved.
                if(expression is SubqueryExpression or ExistsExpression or InExpression {Query:not null}){all=true;return;}
                foreach(var child in QueryChildren(expression))
                    if(expression is not CallExpression call || !CountStar(call) || child is not NameExpression {Parts:var parts} || parts[^1]!="*")Visit(child);
            }
            foreach(var expression in QueryExpressions(plan))Visit(expression);
            foreach(var aggregate in plan.OuterAggregates)Visit(aggregate);
            if(all)continue;
            // Compound ORDER BY uses output ordinals; its unprojected sort
            // keys still have to be evaluated in every UNION ALL arm.
            foreach(var order in query.Order)
            {
                int column=order.ResultColumn;
                if(column<0 && StripCollation(order.Expression) is LiteralExpression {Value.Type:StorageClass.Integer} ordinal)
                    column=checked((int)ordinal.Value.Integer)-1;
                if(column<0 && query.Compounds.Length==0)continue;
                if(column<0 || column>=required.Length){all=true;break;}
                required[column]=true;
            }
            if(all || required.All(v=>v))continue;
            SelectPlan Rewrite(SelectPlan arm)
            {
                var columns=(SqlExpression[])arm.Columns.Clone();
                for(int column=0;column<columns.Length;column++)if(!required[column])columns[column]=new LiteralExpression(SqlValue.Null);
                return arm with {Columns=columns,Compounds=arm.Compounds.Select(t=>t with {Query=Rewrite(t.Query)}).ToArray(),
                    AccessPaths=null,BindingState=null,ProjectionTemplate=null,ProjectionPrepared=false};
            }
            rewritten??=(SelectSource[])plan.Sources.Clone();
            var replacement=Rewrite(query);
            rewritten[sourceIndex]=source with {Query=leftJoinInputsOnly?OmitUnusedLeftJoins(replacement):replacement};
        }
        return rewritten is null?plan:plan with {Sources=rewritten,AccessPaths=null,BindingState=null};
        static bool CanOmit(SelectPlan query)=>!query.Distinct && !query.Aggregate && query.GroupBy.Length==0 && query.Having is null &&
            query.With.Length==0 && query.Values is null && !HasQueryWindows(query) && query.Compounds.Length!=0 &&
            query.Compounds.All(t=>t.Operator=="UNION ALL" && !t.Query.Distinct && !t.Query.Aggregate && t.Query.GroupBy.Length==0 &&
                t.Query.Having is null && t.Query.With.Length==0 && t.Query.Values is null && !HasQueryWindows(t.Query) && t.Query.Compounds.Length==0);
        static bool CanOmitSimple(SelectPlan query)=>!query.Distinct && !query.Aggregate && query.GroupBy.Length==0 && query.Having is null &&
            query.With.Length==0 && query.Values is null && !HasQueryWindows(query) && query.OuterAggregates.Length==0;
    }
    private SelectPlan FlattenCompoundProjection(SelectPlan plan)
    {
        // select.c transfers an outer ORDER/LIMIT into a compound subquery
        // when the wrapper is an identity projection. Keep every evaluation,
        // grouping and row-count barrier on the conservative path.
        if(plan.Sources.Length!=1 || plan.Sources[0].Query is not {Compounds.Length:>0,Limit:null,Offset:null,With.Length:0} query ||
            plan.Where is not null || plan.Distinct || plan.Aggregate || plan.GroupBy.Length!=0 || plan.Having is not null ||
            plan.Compounds.Length!=0 || plan.With.Length!=0 || plan.Columns.Length!=query.Columns.Length || HasQueryWindows(plan))return plan;
        var source=plan.Sources[0];
        for(int i=0;i<plan.Columns.Length;i++)
            if(plan.Columns[i] is not NameExpression name || source.ResultTable!.FindColumn(name.Parts[^1])!=i)return plan;
        if(plan.Order.Any(o=>o.ResultColumn<0))return plan;
        var order=new OrderTerm[plan.Order.Length];
        var metadata=QueryMetadata(plan);
        for(int i=0;i<order.Length;i++)
        {
            var term=plan.Order[i];var collation=ExpressionRuntime.CollationOf(term.Expression,metadata);
            order[i]=term with {Expression=new CollateExpression(new LiteralExpression(SqlValue.FromInteger(term.ResultColumn+1)),
                CollationCallbacks.Name(collation)){BoundCollation=collation}};
        }
        return query with {Names=plan.Names,Order=order.Length==0?query.Order:order,Limit=plan.Limit,Offset=plan.Offset,
            FirstRowOnly=plan.FirstRowOnly,ExistsResult=plan.ExistsResult,BindingState=null,AccessPaths=null};
    }
    private SelectPlan PropagateEqualities(SelectPlan plan)
    {
        Dictionary<(int,int),SqlExpression>? constants=null;
        Dictionary<(int,int),List<(string Operator,SqlExpression Value)>>? ranges=null;
        // SQLite folds ASCII identifiers only. Unicode case folding can
        // conflate distinct columns (for example é and É) during propagation.
        (int,int) Key(NameExpression name)
        {int source=QuerySource(name,plan);return(source,source<0?-1:name.ColumnIn(SourceTable(plan.Sources[source])));}
        // where.c only propagates constants along column equality edges.
        // A literal constraint on an unrelated column (notably JSON ROOT/KEY)
        // cannot propagate. Avoid building a map and revisiting every source
        // for those negative proofs.
        int proofBudget=32;
        bool Connected((int,int) key,SqlExpression? term)
        {
            if(proofBudget--<=0)return true; // Wide predicates retain the general pass.
            if(term is BinaryExpression {Operator:"AND"} and)return Connected(key,and.Left)||Connected(key,and.Right);
            return term is BinaryExpression {Operator:"=" or "==",Left:NameExpression left,Right:NameExpression right} &&
                (Key(left)==key || Key(right)==key);
        }
        void Add(NameExpression name,SqlExpression value)
        {
            var key=Key(name);
            if(key.Item1>=0 && Connected(key,plan.Where))(constants??=[]).TryAdd(key,value);
        }
        void Range(NameExpression name,string op,SqlExpression value)
        {
            var key=Key(name);
            if(key.Item1<0 || !Connected(key,plan.Where))return;
            ranges??=[];
            if(!ranges.TryGetValue(key,out var bounds))ranges.Add(key,bounds=[]);
            bounds.Add((op,value));
        }
        void Literals(SqlExpression? term)
        {
            if(term is BinaryExpression {Operator:"AND"} and){Literals(and.Left);Literals(and.Right);return;}
            if(term is BinaryExpression {Operator:">" or ">=" or "<" or "<="} range)
            {
                if(range.Left is NameExpression key && range.Right is LiteralExpression or ParameterExpression)Range(key,range.Operator,range.Right);
                if(range.Right is NameExpression other && range.Left is LiteralExpression or ParameterExpression)Range(other,ReverseComparison(range.Operator),range.Left);
                return;
            }
            if(term is not BinaryExpression {Operator:"=" or "=="} equal)return;
            if(equal.Left is NameExpression left && PropagatableConstant(equal.Right))Add(left,equal.Right);
            if(equal.Right is NameExpression right && PropagatableConstant(equal.Left))Add(right,equal.Left);
        }
        Literals(plan.Where);
        if(constants is null && ranges is null)return plan;
        var terms=Conjuncts(plan.Where).ToArray();
        var metadata=QueryMetadata(plan);
        var where=plan.Where;
        for(int pass=0;pass<plan.Sources.Length;pass++)
        {
            bool changed=false;
            foreach(var term in terms)
            {
                if(term is not BinaryExpression {Operator:"=" or "==",Left:NameExpression left,Right:NameExpression right})continue;
                var leftKey=Key(left);var rightKey=Key(right);
                if(leftKey.Item1<0 || rightKey.Item1<0 ||
                    ExpressionRuntime.CollationOf(left,metadata)!=BuiltinCollation.Binary || ExpressionRuntime.CollationOf(right,metadata)!=BuiltinCollation.Binary)continue;
                var leftAffinity=ExpressionRuntime.AffinityOf(left,metadata);
                var rightAffinity=ExpressionRuntime.AffinityOf(right,metadata);
                bool sameAffinity=leftAffinity==rightAffinity;
                void Copy((int,int) from,(int,int) toKey,NameExpression to,Affinity? affinity)
                {
                    if(from==toKey)return;
                    // select.c keeps the substituted column's affinity. Our
                    // added residual can cross affinity only into a numeric
                    // comparison; TEXT/BLOB destinations need equal affinity.
                    // Otherwise e.g. BLOB 5.0 -> TEXT '5.0' could become '5'.
                    if((sameAffinity || affinity is Affinity.Integer or Affinity.Real or Affinity.Numeric) &&
                        constants?.TryGetValue(from,out var value)==true && constants.TryAdd(toKey,value))
                    {where=AndExpression(where,new BinaryExpression("=",to,value));changed=true;}
                    // whereScanNext follows compatible column equalities for
                    // ranges as well as equality seeks. Keep original terms;
                    // only immutable literals/bindings cross these inner-join
                    // edges, with identical affinity and BINARY collation.
                    if(!sameAffinity || ranges is null || !ranges.TryGetValue(from,out var bounds))return;
                    if(!ranges.TryGetValue(toKey,out var copied))ranges.Add(toKey,copied=[]);
                    foreach(var bound in bounds)
                        if(!copied.Any(b=>b.Operator==bound.Operator && ReferenceEquals(b.Value,bound.Value)))
                        {copied.Add(bound);where=AndExpression(where,new BinaryExpression(bound.Operator,to,bound.Value));changed=true;}
                }
                Copy(leftKey,rightKey,right,rightAffinity);Copy(rightKey,leftKey,left,leftAffinity);
            }
            if(!changed)break;
        }
        return ReferenceEquals(where,plan.Where)?plan:plan with {Where=where,AccessPaths=null};
    }
    private static bool PropagatableConstant(SqlExpression expression)=>expression switch
    {
        // constInsert rejects values with expression affinity or subtype.
        // Retain application callbacks, collation/cast operands and volatile
        // calls at their original evaluation boundary.
        LiteralExpression literal=>literal.Value.Type!=StorageClass.Null,
        ParameterExpression=>true,
        UnaryExpression unary=>PropagatableConstant(unary.Operand),
        BinaryExpression binary when binary.Operator is not ("->" or "->>")=>
            PropagatableConstant(binary.Left)&&PropagatableConstant(binary.Right),
        CallExpression {ConstantFunction:true,Function:null,VirtualFunction:null,IsWindow:false} call=>
            call.FunctionInfo is {Scalar:true,Deterministic:true} &&
            !call.Name.StartsWith("json",StringComparison.OrdinalIgnoreCase) && call.Arguments.All(PropagatableConstant),
        _=>false
    };
    private SelectPlan PushQueryPredicates(SelectPlan plan)
    {
        var sources=plan.Sources;
        for(int i=0;i<sources.Length;i++)
        {
            var source=sources[i];var query=source.Query;
            if(query is null && source.CommonTable is {Recursive:false} common && (common.Materialized==false || common.Materialized is null && common.Uses==1))query=common.Query;
            if(query is null || query.Limit is not null || query.Offset is not null || query.Values is not null || query.With.Length!=0 || query.NestedFrom)continue;
            bool windows=HasQueryWindows(query);
            if(windows && query.Compounds.Length!=0)continue;
            if(plan.Where is null && query.Compounds.Length==0)continue;
            var local=Conjuncts(plan.Where).Where(e=>query.Compounds.Length!=0?LocalPushdownPredicate(e,plan,i):
                LocalExpression(e,plan,i) && !UnsafeRewrite(e)).ToArray();
            if(query.Compounds.Length!=0)
            {
                if(!TryPushCompound(plan,i,source,query,local,out var union))continue;
                if(ReferenceEquals(sources,plan.Sources))sources=(SelectSource[])sources.Clone();
                sources[i]=source with {Query=union,CommonTable=null};continue;
            }
            if(local.Length==0)continue;
            SqlExpression Replace(NameExpression name)
            {int column=source.ResultTable!.FindColumn(name.Parts[^1]);return column>=0?DerivedColumnCollation(query.Columns[column],source.ResultTable.Columns[column]):name;}
            var mapped=local.Select(e=>MapExpression(e,Replace));
            var pushed=windows?PushWindowPartitionTerms(query,mapped):CombineTerms(mapped);
            if(pushed is null)continue;
            bool aggregate=query.Aggregate;
            var inner=query with {Where=aggregate?query.Where:AndExpression(query.Where,pushed),Having=aggregate?AndExpression(query.Having,pushed):query.Having,AccessPaths=null};
            if(aggregate)inner=PushHavingGroupFilters(inner);
            if(ReferenceEquals(sources,plan.Sources))sources=(SelectSource[])sources.Clone();sources[i]=source with {Query=inner,CommonTable=null};
        }
        return ReferenceEquals(sources,plan.Sources)?plan:plan with {Sources=sources,AccessPaths=null};
    }
    private static SqlExpression DerivedColumnCollation(SqlExpression expression,ColumnDefinition column)
    {
        // select.c/substExpr preserves the view column's implicit collation
        // and clears EP_Collate on the replacement. An explicit COLLATE inside
        // a view must not acquire precedence over the caller's left column.
        if(expression is NameExpression && ExpressionRuntime.CollationOf(expression,null)==column.ResolvedCollation)return expression;
        return new CollateExpression(expression,column.Collation){BoundCollation=column.ResolvedCollation,Implicit=true};
    }
    private static bool HasSubquery(SqlExpression e)=>e is SubqueryExpression or ExistsExpression or InExpression {Query:not null} || QueryChildren(e).Any(HasSubquery);
    private static bool UnsafeRewrite(SqlExpression e)=>HasSubquery(e) || e is BinaryExpression {Operator:"->"} || e is CallExpression c && (c.VirtualFunction is not null || c.Name.StartsWith("json",StringComparison.OrdinalIgnoreCase) || c.FunctionInfo is not {Scalar:true,Deterministic:true}) || QueryChildren(e).Any(UnsafeRewrite);
    internal static SqlExpression MapExpression(SqlExpression e,Func<NameExpression,SqlExpression> map)=>e switch
    {
        NameExpression name=>map(name),
        BinaryExpression b=>b with {Left=MapExpression(b.Left,map),Right=MapExpression(b.Right,map)},
        UnaryExpression u=>u with {Operand=MapExpression(u.Operand,map)},
        CollateExpression c=>c with {Operand=MapExpression(c.Operand,map)},
        CastExpression c=>c with {Operand=MapExpression(c.Operand,map)},
        BetweenExpression b=>b with {Operand=MapExpression(b.Operand,map),Lower=MapExpression(b.Lower,map),Upper=MapExpression(b.Upper,map)},
        InExpression i=>i with {Operand=MapExpression(i.Operand,map),Values=i.Values.Select(v=>MapExpression(v,map)).ToArray()},
        CallExpression c=>c with {Arguments=c.Arguments.Select(a=>MapExpression(a,map)).ToArray(),Filter=c.Filter is null?null:MapExpression(c.Filter,map),
            AggregateOrder=c.AggregateOrder?.Select(o=>o with {Expression=MapExpression(o.Expression,map)}).ToArray(),
            WindowSpec=c.WindowSpec is null?null:c.WindowSpec with {Partition=c.WindowSpec.Partition.Select(e=>MapExpression(e,map)).ToArray(),Order=c.WindowSpec.Order.Select(o=>o with {Expression=MapExpression(o.Expression,map)}).ToArray()}},
        RowExpression r=>r with {Values=r.Values.Select(v=>MapExpression(v,map)).ToArray()},
        RowValueElementExpression r=>r with {Operand=MapExpression(r.Operand,map)},
        LikeExpression l=>l with {Operand=MapExpression(l.Operand,map),Pattern=MapExpression(l.Pattern,map),Escape=l.Escape is null?null:MapExpression(l.Escape,map)},
        CaseExpression c=>c with {Operand=c.Operand is null?null:MapExpression(c.Operand,map),Else=c.Else is null?null:MapExpression(c.Else,map),Arms=c.Arms.Select(a=>new CaseArm(MapExpression(a.When,map),MapExpression(a.Then,map))).ToArray()},
        _=>e
    };
    private sealed record LoopOrder(int[] Sources,ulong Used,double Cost,double Rows,QueryAccess? Path,LoopOrder? Previous,
        double UnsortedCost=0,int OrderState=1);
    private static double? EarlyJoinDemand(SelectPlan plan)
    {
        // where.c nQueryLoop/LIMIT costing: only a pure unordered result can
        // stop before all join probes. Unknown bindings and output fences keep
        // the conservative full-input estimate. This changes cost, not SQL.
        if(plan.Order.Length!=0 || plan.Distinct || plan.Aggregate || plan.Compounds.Length!=0 ||
            plan.Limit is not LiteralExpression {Value.Type:StorageClass.Integer} limit || limit.Value.Integer<=0 ||
            plan.Offset is not null and not LiteralExpression {Value.Type:StorageClass.Integer})return null;
        foreach(var source in plan.Sources)
            if(source.ResultTable is not null || source.Resolved is not {Virtual:null,View:null})return null;
        foreach(var expression in QueryExpressions(plan))if(!BlockPure(expression))return null;
        double offset=plan.Offset is LiteralExpression skip?Math.Max(0,skip.Value.Integer):0;
        return limit.Value.Integer+offset;
    }
    private SelectPlan OrderQueryLoops(SelectPlan plan,int prefix=0,bool unorderedOnly=false,ulong requireSearch=0,
        Dictionary<(ulong,int,bool,bool,bool),QueryAccess>? sharedCandidates=null)
    {
        // where.c's bounded N-best search avoids factorial join enumeration.
        // A prefix ends before its outer/CROSS barrier; its suffix stays fixed.
        bool considerOrder=!unorderedOnly && plan.Order.Length!=0 && !plan.Aggregate && OptimizationEnabled(TestOptimizations.OrderByIndexJoin) &&
            !HasQueryWindows(plan) && !plan.Sources.Any(s=>s.Join is "RIGHT" or "FULL");
        var distinctArgument=prefix==0 && plan.Aggregate?AggregateDistinctOrder(plan):null;
        ReadOnlySpan<SqlExpression> distinctOrder=distinctArgument is not null?[distinctArgument]:[];
        List<LoopOrder> best=[new([],0,0,1,null,null,OrderState:considerOrder || !distinctOrder.IsEmpty?-1:1)];int count=prefix==0?plan.Sources.Length:prefix;
        double? demand=prefix==0?EarlyJoinDemand(plan):null;
        var metadata=QueryMetadata(plan);
        var starScans=prefix==0?StarScanCosts(plan,metadata):null;
        var candidates=sharedCandidates??(count>2 && plan.Sources.All(s=>s.ResultTable is null && s.Resolved is {Virtual:null,View:null})?new Dictionary<(ulong,int,bool,bool,bool),QueryAccess>():null);
        var dependencies=candidates is not null && count>=4 && prefix==0?JoinAccessDependencies(plan):null;
        bool initialEquality=false;
        for(int depth=0;depth<count;depth++)
        {
            var next=new List<LoopOrder>(8);
            foreach(var previous in best)
            for(int source=0;source<count;source++)
            {
                ulong bit=1UL<<source;if((previous.Used&bit)!=0)continue;
                ulong used=previous.Used|bit;
                bool joinOrder=previous.OrderState<0;
                ulong available=dependencies is null?previous.Used:previous.Used&dependencies[source];
                bool searchOnly=(requireSearch&bit)!=0;
                var cacheKey=(available,source,joinOrder,depth!=0,searchOnly);
                QueryAccess? path=null;
                bool reused=candidates is not null && candidates.TryGetValue(cacheKey,out path);
                if(!reused && searchOnly && candidates is not null &&
                    candidates.TryGetValue((available,source,false,depth!=0,false),out var unorderedPath) &&
                    unorderedPath.Search && unorderedPath.Automatic is null)
                {
                    // Reuse the constrained unordered winner. It was priced
                    // without the ordering discount, as searchOnly requires.
                    path=unorderedPath;reused=true;
                }
                if(!reused)
                {
                    // where.c rejects unavailable table-function inputs before
                    // costing a loop. A plain column proves this without a
                    // reordered plan/metadata allocation; complex inputs keep
                    // the complete availability proof below.
                    bool unavailable=false;
                    if(plan.Sources[source].TableArguments is { } inputs)
                        foreach(var input in inputs)if(input is NameExpression name)
                        {int dependency=QuerySource(name,plan);if(dependency>=0 && (previous.Used&(1UL<<dependency))==0){unavailable=true;break;}}
                    if(unavailable)continue;
                    bool originalOrder=source==depth;
                    for(int i=0;originalOrder && i<depth;i++)originalOrder=previous.Sources[i]==i;
                    var candidate=plan;
                    if(!originalOrder)
                    {
                        var sources=new SelectSource[plan.Sources.Length];var parts=new RowPart[plan.Sources.Length];
                        for(int i=0;i<depth;i++){int prior=previous.Sources[i];sources[i]=plan.Sources[prior];parts[i]=metadata.Parts[prior];}
                        sources[depth]=plan.Sources[source];parts[depth]=metadata.Parts[source];int remaining=depth+1;
                        for(int i=0;i<count;i++)if((used&(1UL<<i))==0){sources[remaining]=plan.Sources[i];parts[remaining++]=metadata.Parts[i];}
                        for(int i=count;i<sources.Length;i++){sources[i]=plan.Sources[i];parts[i]=metadata.Parts[i];}
                        candidate=plan with {Sources=sources,AccessPaths=null,BindingState=new(){MetadataSources=sources,Metadata=new(parts)}};
                    }
                    if(candidate.Sources[depth].TableArguments is { } arguments && arguments.Any(e=>!VirtualArgumentAvailable(e,candidate,depth-1,true)))continue;
                    try{path=PlanAccess(candidate,depth,plan.Where,joinOrder:joinOrder,searchOnly:searchOnly);}
                    catch(EngineException error)when(((int)error.Code&255)==(int)ResultCode.Constraint){continue;}
                    // A rejected loop can become the winner after a binding
                    // changes. Its selectivity dependency belongs to the plan.
                    plan.BindingSensitive|=candidate.BindingSensitive;
                    if(candidates is not null && candidates.Count<2048)candidates.Add(cacheKey,path);
                }
                else PreparationDiagnostics.Count("reused-access-candidates");
                System.Diagnostics.Debug.Assert(path is not null);
                if((requireSearch&bit)!=0 && !path.Search)continue;
                if(considerOrder && depth==0 && path.Equality.Length!=0 && path.Table is {Virtual:null,View:null})initialEquality=true;
                // wherePathSolver adds LogEst nOut values, including negative
                // ones. A filtered one-row input can emit less than one row
                // on average; rounding it up overprices every following probe.
                double rows=Math.Max(0,path.EstimatedRows),run=path.Cost,probes=previous.Rows;
                double build=0;
                if(path.Automatic is not null)
                {
                    // Pay build once, then probe plus estimated fanout. A
                    // singleton outer input cannot amortize an automatic tree.
                    double fanout=path.AutomaticFanout;
                    if(depth==count-1 && demand is { } wanted)probes=Math.Min(probes,Math.Max(1,wanted/fanout));
                    build=path.AutomaticBuildCost;run=2+fanout*.5;
                    if(build+probes*run>=probes*path.Cost)
                    {path=path.WithoutAutomatic();build=0;run=path.Cost;rows=Math.Max(0,path.EstimatedRows);}
                    else rows=fanout;
                }
                if(starScans is not null && !path.Search)run=Math.Max(run,starScans[source]);
                double unsorted=previous.UnsortedCost+build+probes*run;
                double outputRows=Math.Min(1e150,previous.Rows*rows),cost=unsorted;
                int orderState=previous.OrderState;
                if(orderState<0)
                {
                    // Share the execution proof, including a distinct outer
                    // prefix completed by an ordered inner lookup.
                    orderState=!distinctOrder.IsEmpty?QueryGroupContiguous(path,distinctOrder,metadata)?1:0:
                        AdvanceJoinOrder(plan,path,plan.Order,orderState,metadata,out _,out _);
                }
                if(orderState==0 || orderState< -1)
                {
                    // wherePathSolver/whereSortingCost prices the result
                    // sorter as well as the loop work. Keep that charge out
                    // of the accumulated scan cost at the next depth.
                    double sortedRows=outputRows,sortWidth=Math.Max(2,(plan.Columns.Length+59)/30);
                    if(plan.Limit is LiteralExpression {Value.Type:StorageClass.Integer} limit && limit.Value.Integer>0 &&
                        plan.Offset is null or LiteralExpression {Value.Type:StorageClass.Integer})
                    {
                        double offset=plan.Offset is LiteralExpression skip?Math.Max(0,skip.Value.Integer):0;
                        sortedRows=Math.Min(sortedRows,limit.Value.Integer+offset);sortWidth*=2;
                    }
                    cost+=sortWidth*outputRows*Math.Max(1,Math.Log2(sortedRows));
                }
                // wherePathSolver merges equivalent source sets before
                // applying its N-best bound. Otherwise cheap permutations of
                // the same dimension tables can evict every fact-first path.
                // Preserve our finer unfinished order-prefix states; their
                // next loop can prove different amounts of the ORDER BY.
                bool dominated=false;
                if(count>2 && depth>0)
                for(int i=0;i<next.Count;i++)
                {
                    var prior=next[i];
                    if(prior.Used!=used || depth!=count-1 && prior.OrderState!=orderState)continue;
                    dominated=prior.Cost<cost || prior.Cost==cost &&
                        (prior.Rows<outputRows || prior.Rows==outputRows && prior.UnsortedCost<=unsorted);
                    if(!dominated)next.RemoveAt(i);
                    break;
                }
                if(dominated)continue;
                // wherePathSolver keeps only N best paths. Insert stably so
                // equal-cost plans retain the original source enumeration order.
                int position=0;while(position<next.Count && next[position].Cost<=cost)position++;
                if(position<8)
                {
                    int[] order=new int[depth+1];previous.Sources.CopyTo(order,0);order[depth]=source;
                    if(next.Count==8)next.RemoveAt(7);
                    next.Insert(position,new(order,used,cost,outputRows,path,previous,unsorted,orderState));
                }
            }
            if(next.Count==0)throw new EngineException(ResultCode.Error,"no query solution");
            best=next;
        }
        if(considerOrder && requireSearch==0 && initialEquality)
        {
            ulong scans=0;
            for(var loop=best[0];loop.Path is not null;loop=loop.Previous!)
                if(!loop.Path.Search)scans|=1UL<<loop.Sources[^1];
            if(scans!=0)
            {
                // whereInterstageHeuristic protects an equality-search prefix
                // from becoming a full scan just to avoid sorting. Derive the
                // unordered proof only when an ordered winner could make that
                // tradeoff; ordinary scan/probe joins need no second solve.
                var unordered=OrderQueryLoops(plan with {AccessPaths=null},prefix,unorderedOnly:true,sharedCandidates:candidates);
                plan.BindingSensitive|=unordered.BindingSensitive;
                ulong protectedSources=0;
                for(int i=0;i<count;i++)
                {
                    var path=unordered.AccessPaths![i];
                    if(path.Table is not {Virtual:null,View:null} || path.Equality.Length==0)break;
                    for(int source=0;source<count;source++)
                        if(ReferenceEquals(plan.Sources[source],path.Source)){protectedSources|=1UL<<source;break;}
                }
                if((protectedSources&scans)!=0)
                    return OrderQueryLoops(plan,prefix,requireSearch:protectedSources,sharedCandidates:candidates);
            }
        }
        int[] chosen=best[0].Sources;
        bool reordered=false;for(int i=0;i<chosen.Length;i++)reordered|=chosen[i]!=i;
        var result=plan;
        if(reordered)
        {
            var sources=(SelectSource[])plan.Sources.Clone();for(int i=0;i<count;i++)sources[i]=plan.Sources[chosen[i]];
            result=plan with {Sources=sources,AccessPaths=null};
        }
        // wherePathSolver retains the selected WhereLoop objects. Their
        // constraints depend on the preceding source set, which is identical
        // in this winning chain. Re-running index selection for the final
        // order repeated metadata/constraint analysis and xBestIndex calls.
        var paths=new QueryAccess[plan.Sources.Length];var winner=best[0];
        for(int i=count-1;i>=0;i--){paths[i]=winner.Path!;winner=winner.Previous!;}
        if(unorderedOnly)return result with {AccessPaths=paths};
        ulong protectedLoops=0;
        if(requireSearch!=0)for(int i=0;i<count;i++)
            if((requireSearch&(1UL<<chosen[i]))!=0)protectedLoops|=1UL<<i;
        _=QueryPaths(result,paths,protectedLoops);
        return result;
    }
}
