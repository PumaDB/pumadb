using PumaDB.Core;
using PumaDB.Schema;
using PumaDB.Sql;
using PumaDB.Storage;
using PumaDB.Values;
using PumaDB.Vm;

namespace PumaDB.Api;

public sealed partial class Database
{
    internal sealed record QueryConstraint(SqlExpression Key, string Operator, SqlExpression[] Values)
    {
        internal BuiltinCollation Collation;
        internal Affinity? KeyAffinity;
        internal bool ChangesKeyAffinity;
        internal bool LikeBlobs;
        internal SubqueryExpression? Query;
        // The original term is removable only when every constraint derived
        // from it is enforced by this access path (wherecode.c disableTerm).
        internal SqlExpression? EnforcedTerm;
        internal int RequiredParts=1;
        internal BoundExpression? BoundValue;
    }
    private static readonly SqlValue[][] EmptyQueryPrefixes=[[]];
    internal sealed class QueryAccess(SelectSource source, ResolvedTable? table)
    {
        internal readonly SelectSource Source = source;
        internal readonly ResolvedTable? Table = table;
        internal IndexDefinition? Index;
        internal VirtualQueryPlan? Virtual;
        internal QueryConstraint[]? Automatic;
        // Most candidates are discarded. Keep execution-only transfer facts
        // off their common layout, especially for schemas with many indexes.
        private sealed class TransferFacts
        {
            internal int[]? AutomaticColumns,AutomaticKeys;
            internal int DistinctPrefix;
            internal long[]? RowidSet;
            internal bool SkipInitialNulls,Extremum,ExtremumReverse,CachedAutomatic,SplitNullOrder,OrderedPrefixes;
            internal Dictionary<SqlExpression,BoundExpression?>? IndexOperands;
            internal QueryVectorBounds? VectorBounds;
            internal BoundExpression? InputPredicate;
            internal IReadOnlyList<QueryConstraint>? OrderConstraints;
            internal IndexExpressionOutput[]? ExpressionOutputs;
            internal int ExpressionCells;
            internal IndexConstantOutput[]? ConstantOutputs;
            internal QueryAccess? AutomaticFallback;
            internal QueryConstraint[]? SkipPrefixConstraints;
            internal SqlExpression? EnforcedOrPredicate;
        }
        private TransferFacts? _transfer;
        internal BoundExpression? InputPredicate {get=>_transfer?.InputPredicate;set=>(_transfer??=new()).InputPredicate=value;}
        internal IReadOnlyList<QueryConstraint>? OrderConstraints {get=>_transfer?.OrderConstraints;set=>(_transfer??=new()).OrderConstraints=value;}
        internal IndexExpressionOutput[]? ExpressionOutputs
        {
            get=>_transfer?.ExpressionOutputs;
            set
            {
                var facts=_transfer??=new();facts.ExpressionOutputs=value;
                int first=Table!.Table.Columns.Count,end=first;
                if(value is not null)foreach(var output in value)end=Math.Max(end,output.Column+1);
                facts.ExpressionCells=end-first;
            }
        }
        internal IndexConstantOutput[]? ConstantOutputs {get=>_transfer?.ConstantOutputs;set=>(_transfer??=new()).ConstantOutputs=value;}
        internal int ValueCount=>Table!.Table.Columns.Count+(_transfer?.ExpressionCells??0);
        internal int[]? AutomaticColumns {get=>_transfer?.AutomaticColumns;set=>(_transfer??=new()).AutomaticColumns=value;}
        internal int[]? AutomaticKeys {get=>_transfer?.AutomaticKeys;set=>(_transfer??=new()).AutomaticKeys=value;}
        internal Dictionary<SqlExpression,BoundExpression?> IndexOperands=>(_transfer??=new()).IndexOperands??=new(ReferenceEqualityComparer.Instance);
        internal QueryVectorBounds? VectorBounds {get=>_transfer?.VectorBounds;set=>(_transfer??=new()).VectorBounds=value;}
        internal long[]? RowidSet {get=>_transfer?.RowidSet;set=>(_transfer??=new()).RowidSet=value;}
        internal int DistinctPrefix {get=>_transfer?.DistinctPrefix??0;set=>(_transfer??=new()).DistinctPrefix=value;}
        internal bool SkipInitialNulls {get=>_transfer?.SkipInitialNulls??false;set{if(value || _transfer is not null)(_transfer??=new()).SkipInitialNulls=value;}}
        internal bool SplitNullOrder {get=>_transfer?.SplitNullOrder??false;set=>(_transfer??=new()).SplitNullOrder=value;}
        internal bool OrderedPrefixes {get=>_transfer?.OrderedPrefixes??false;set=>(_transfer??=new()).OrderedPrefixes=value;}
        internal bool Extremum {get=>_transfer?.Extremum??false;set=>(_transfer??=new()).Extremum=value;}
        internal bool ExtremumReverse {get=>_transfer?.ExtremumReverse??false;set=>(_transfer??=new()).ExtremumReverse=value;}
        internal bool CachedAutomatic {get=>_transfer?.CachedAutomatic??false;set=>(_transfer??=new()).CachedAutomatic=value;}
        internal QueryAccess? AutomaticFallback {get=>_transfer?.AutomaticFallback;set=>(_transfer??=new()).AutomaticFallback=value;}
        internal QueryConstraint[]? SkipPrefixConstraints {get=>_transfer?.SkipPrefixConstraints;set=>(_transfer??=new()).SkipPrefixConstraints=value;}
        internal SqlExpression? EnforcedOrPredicate {get=>_transfer?.EnforcedOrPredicate;set=>(_transfer??=new()).EnforcedOrPredicate=value;}
        internal double AutomaticFanout=>AutomaticFallback is not null?Math.Min(20,Math.Max(1,EstimatedRows)):
            Math.Max(1,EstimatedRows/Math.Pow(10,Automatic!.Length));
        internal double AutomaticBuildCost=>AutomaticFallback is not null?
            EstimatedRows*Math.Max(1,Math.Log2(Math.Max(1,EstimatedRows)))*7/3:EstimatedRows;
        internal QueryAccess WithoutAutomatic()
        {
            if(AutomaticFallback is { } fallback)return fallback;
            var copy=(QueryAccess)MemberwiseClone();copy.Automatic=null;return copy;
        }
        internal int SkipColumns;
        internal QueryConstraint[] Equality = [];
        internal QueryConstraint? Lower, Upper;
        internal bool Rowid, Covering, Dependent;
        internal int[] IndexColumns = [];
        internal KeyField[] Fields = [];
        internal QueryAccess[]? Alternatives;
        internal SqlExpression? Filter,OnResidual;
        internal SqlExpression? ResidualWhere,ResidualOn;
        internal BoundExpression? BoundFilter, BoundLocalFilter, BoundOn, IndexPredicate;
        internal bool[]? PlannedColumns, RequiredColumns;
        internal int[] RealColumns=[];
        internal double EstimatedRows = 1_000_000, Cost = 1_000_000;
        internal bool Search => SkipColumns!=0 || Rowid || Equality.Length != 0 || Lower is not null || Upper is not null || Alternatives is not null || Automatic is not null;
        internal string Description => Automatic is not null ? "SEARCH "+DisplayAlias+" USING AUTOMATIC COVERING INDEX"+AutomaticDescription() : Virtual is not null ? "SCAN "+DisplayAlias+" VIRTUAL TABLE INDEX "+Virtual.Info.IndexNumber+":"+Virtual.Info.IndexString : Alternatives is not null ? "MULTI-INDEX OR" : (Search ? "SEARCH " : "SCAN ") + DisplayAlias +
            (Rowid ? " USING INTEGER PRIMARY KEY"+SearchDescription() : Index is null ? "" :
                Index.PrimaryKey && Table!.Table.WithoutRowid ? (Search?" USING PRIMARY KEY"+SearchDescription():"") :
                " USING " + (Covering ? "COVERING " : "") + "INDEX " + Index.Name + SearchDescription()+(SkipColumns!=0?" (SKIP-SCAN)":""));
        private string DisplayAlias=>Source.DisplayAlias??Source.Alias;
        private string AutomaticDescription()=>" ("+string.Join(" AND ",Automatic!.Select(c=>((NameExpression)StripCollation(c.Key)).Parts[^1]+"=?"))+")";
        private string SearchDescription()
        {
            if(!Search)return "";
            // Render only constraints enforced by this access path. Diagnostic
            // strings are built on demand, never while enumerating rows.
            var terms=new List<string>();
            string Key(QueryConstraint term)=>Rowid?"rowid":StripCollation(term.Key) is NameExpression name?name.Parts[^1]:"<expr>";
            for(int i=0;i<SkipColumns;i++)terms.Add("ANY("+(IndexColumns[i]>=0?Table!.Table.Columns[IndexColumns[i]].Name:"<expr>")+")");
            for(int i=0;i<Equality.Length;i++)terms.Add((Index is not null && !Table!.Table.WithoutRowid && i==Index.Terms.Count?"rowid":Key(Equality[i]))+"=?");
            string Bound(QueryConstraint term,QueryConstraint[]? vector,string op)=>vector is null?Key(term)+op+"?":
                "("+string.Join(',',vector.Select(Key))+")"+op+"("+string.Join(',',vector.Select(_=>"?"))+")";
            if(Lower is not null)terms.Add(Bound(Lower,VectorBounds?.Lower,">"));
            if(Upper is not null)terms.Add(Bound(Upper,VectorBounds?.Upper,"<"));
            string detail=terms.Count==0?"":" ("+string.Join(" AND ",terms)+")";
            if(SkipPrefixConstraints is { } prefix)detail+=" (PREFIX "+string.Join(" AND ",prefix.Select(p=>Key(p)+"=?"))+")";
            return detail;
        }
    }

    private List<SqlRow> QueryInputRows(SelectPlan plan, SqlValue[] bindings, SqlRow? outer, int windowReadLimit=0)
    {
        if (plan.Sources.Length == 1)
        {
            if(windowReadLimit>0)
            {
                var source=plan.Sources[0];var target=ResolveTable(source.Name);var existing=QueryPaths(plan)[0];
                var path=existing.Rowid?existing:new QueryAccess(source,target);
                return AccessRows(path,bindings,outer,outer,windowReadLimit,plan.Where);
            }
            return SingleSourceRows(plan,bindings,outer);
        }
        return QueryInputIterator(plan,bindings,outer).ToList();
    }

    private IEnumerable<SqlRow> QueryInputIterator(SelectPlan plan,SqlValue[] bindings,SqlRow? outer,bool transient=false)
    {
        IEnumerable<SqlRow> rows=[new([],outer)];
        var paths=QueryPaths(plan);
        for(int index=0;index<paths.Length;index++)rows=JoinLoop(rows,paths[index],index);
        foreach(var row in rows)yield return row;

        IEnumerable<SqlRow> JoinLoop(IEnumerable<SqlRow> leftRows,QueryAccess path,int index)
        {
            WorkDiagnostics.Count(WorkCounter.JoinFrames);
            SelectSource source=path.Source;TableDefinition table=SourceTable(source);
            bool reverse=((plan.BindingState?.Properties?.ReverseLoops??0)&(1UL<<index))!=0;
            // wherecode.c lets an empty full-scan cursor jump past the outer
            // loops. Check before pulling their first row: a late empty table
            // must not require enumerating a huge Cartesian prefix. LEFT/FULL
            // joins still have to emit their preserved left rows.
            if(index>0 && !path.Search && source.Join is not ("LEFT" or "FULL") &&
                path.Table is {Virtual:null,View:null} target)
            {
                MarkSchemaRead(target.Schema);
                if(target.Schema.Tree.HasEmptyRoot(table.RootPage))yield break;
            }
            using var automatic=path.Automatic is { } terms?new EphemeralLookup(terms.Select(c=>c.Collation).ToArray(),QueryMemoryBytes,Options.Vfs):null;
            bool rightOuter=source.Join is "RIGHT" or "FULL";
            using var matched=rightOuter?new EphemeralKeySet(RowIdentityCollations(table),QueryMemoryBytes,Options.Vfs,QuerySpillReporter):null;
            RowPart[]? joinedParts=null;
            SqlRow? joinedScratch=null;
            RowPart? nullPart=null;
            var probe=automatic is null?null:new SqlValue[path.Automatic!.Length];
            var automaticRow=automatic is not null && transient?SqlRow.Single(table,0,new SqlValue[table.Columns.Count],source.Alias,outer):null;
            SqlValue[] MatchKey(SqlRow row)=>RowIdentity(table,row);
            // A normal access path already is an iterator. Returning it
            // directly avoids another MoveNext/yield layer on every joined row.
            IEnumerable<SqlRow> Candidates(SqlRow left)=>automatic is null?
                AccessIterator(path,bindings,path.Dependent?left:outer,outer,transient:transient,reverseIndex:reverse):AutomaticCandidates(left);
            IEnumerable<SqlRow> AutomaticCandidates(SqlRow left)
            {
                var auto=path.Automatic!;
                for(int i=0;i<auto.Length;i++)
                {
                    var term=auto[i];var value=(term.BoundValue?.Evaluate(left,bindings)??ExpressionRuntime.Evaluate(this,term.Values[0],left,bindings)).ApplyAffinity(term.KeyAffinity??Affinity.Blob);
                    if(value.Type==StorageClass.Null && term.Operator!="IS")yield break;probe![i]=value;
                }
                foreach(var payload in automatic!.Find(probe!))
                {
                    var values=automaticRow?.Values??new SqlValue[table.Columns.Count];
                    if(path.AutomaticColumns is { } columns)for(int i=0;i<columns.Length;i++)values[columns[i]]=payload[i+1];
                    else payload.AsSpan(1).CopyTo(values);
                    if(automaticRow is null)yield return SqlRow.Single(table,payload[0].Integer,values,source.Alias,outer);
                    else{automaticRow.Parts[0].RowId=payload[0].Integer;yield return automaticRow;}
                }
            }
            try
            {
                if(automatic is not null)
                foreach(var row in path.RequiredColumns is null?SourceIterator(source,bindings,outer):AccessIterator(path,bindings,outer,outer,transient:true))
                {
                    var auto=path.Automatic!;var key=new SqlValue[auto.Length];bool skip=false;
                    for(int i=0;i<auto.Length;i++)
                    {
                        key[i]=path.AutomaticKeys is { } keys?keys[i]<0?SqlValue.FromInteger(row.RowId):row.Values[keys[i]]:ExpressionRuntime.Evaluate(this,auto[i].Key,row,bindings);
                        if(key[i].Type==StorageClass.Null && auto[i].Operator!="IS")skip=true;
                    }
                    Count(StatementStatus.AutomaticIndexRows);
                    if(skip)continue;
                    SqlValue[] payload;
                    if(path.AutomaticColumns is { } columns)
                    {payload=new SqlValue[columns.Length+1];payload[0]=SqlValue.FromInteger(row.RowId);for(int i=0;i<columns.Length;i++)payload[i+1]=row.Values[columns[i]];}
                    else payload=[SqlValue.FromInteger(row.RowId),..row.Values];
                    automatic.Add(key,payload);
                }
                foreach(var left in leftRows)
                {
                    bool found=false;
                    var activeLeft=left;
                    long inputVersion=MaintenanceMutationVersion;
                    // Allocate registers only after the outer loop emits a
                    // row. Wide indexed joins must not construct every joined
                    // prefix when the first input is empty. Keep cursor and
                    // automatic-index initialization in its original phase.
                    if(transient && index!=0)
                    {
                        if(joinedScratch is null)
                        {joinedParts=new RowPart[index+1];joinedScratch=new(joinedParts,outer);}
                        for(int i=0;i<activeLeft.Parts.Length;i++)joinedParts![i]=activeLeft.Parts[i];
                    }
                    foreach(var right in Candidates(left))
                    {
                        if(index!=0 && inputVersion!=MaintenanceMutationVersion)
                        {
                            // SQLite restores a live outer cursor after a
                            // nested callback mutates its table. Cached row
                            // values must observe that restoration too.
                            activeLeft=ReloadJoinInput(activeLeft,paths,index);
                            inputVersion=MaintenanceMutationVersion;
                            if(joinedScratch is not null)
                                for(int i=0;i<activeLeft.Parts.Length;i++)joinedParts![i]=activeLeft.Parts[i];
                        }
                        Tick();if(!path.Search)Count(StatementStatus.FullScanSteps);
                        if(path.BoundLocalFilter is { } localFilter && localFilter.Truth(right,bindings)!=true)continue;
                        SqlRow joined;
                        if(activeLeft.Parts.Length==0)joined=right;
                        else if(joinedScratch is not null)
                        {
                            joinedParts![index]=right.Parts[0];joined=joinedScratch;
                        }
                        else joined=JoinRows(activeLeft,right,outer);
                        if(path.Filter is not null && EvaluateBoundTruth(path.BoundFilter,path.Filter,joined,bindings)!=true)continue;
                        if(path.OnResidual is not null && EvaluateBoundTruth(path.BoundOn,path.OnResidual,joined,bindings)!=true)continue;
                        found=true;matched?.Add(MatchKey(right));yield return joined;
                    }
                    if(!found && source.Join is "LEFT" or "FULL")
                    {
                        if(joinedScratch is not null)
                        {
                            // OP_NullRow reuses the right cursor's registers.
                            // Only proven non-retaining consumers use this row.
                            nullPart??=new(table,source.Alias,0,new SqlValue[table.Columns.Count]){NullExtended=true};
                            for(int i=0;i<activeLeft.Parts.Length;i++)joinedParts![i]=activeLeft.Parts[i];
                            joinedParts![index]=nullPart;yield return joinedScratch;
                        }
                        else yield return new(activeLeft.Parts.Concat([new RowPart(table,source.Alias,0,new SqlValue[table.Columns.Count]){NullExtended=true}]).ToArray(),outer);
                    }
                }
                if(rightOuter)
                foreach(var right in path.Virtual?.UnmatchedRight is { } unmatched
                    ? AccessIterator(unmatched, bindings, outer, outer) : SourceIterator(source,bindings,outer))
                {
                    if(matched!.Contains(MatchKey(right)))continue;
                    var missing=new RowPart[index];
                    for(int i=0;i<index;i++){var prior=plan.Sources[i];var t=SourceTable(prior);missing[i]=new(t,prior.Alias,0,new SqlValue[t.Columns.Count]){NullExtended=true};}
                    yield return JoinRows(new(missing,outer),right,outer);
                }
            }
            finally{if(automatic is not null)Count(StatementStatus.SpillBytes,automatic.SpillBytes);}
        }
    }

    private SqlRow ReloadJoinInput(SqlRow row,QueryAccess[] paths,int count)
    {
        RowPart[]? parts=null;
        for(int i=0;i<count;i++)
        {
            var path=paths[i];var part=row.Parts[i];
            if(part.NullExtended || path.Automatic is not null || path.Table is not {Virtual:null,View:null} target
                || !ReferenceEquals(part.Table,target.Table))continue;
            if(part.LiveRead is { } live && live.IsActive(part)){live.Refresh(part);continue;}
            var refreshed=ReloadMutationRow(target,new SqlRow([part]));
            parts??=row.Parts.ToArray();
            parts[i]=refreshed is null
                ?new(part.Table,part.Alias,0,new SqlValue[part.Values.Length]){NullExtended=true}
                :new(part.Table,part.Alias,refreshed.RowId,refreshed.Values);
        }
        return parts is null?row:new(parts,row.Outer);
    }

    private static SqlValue[] RowIdentity(TableDefinition table,SqlRow row)=>!table.WithoutRowid?[SqlValue.FromInteger(row.RowId)]:
        table.PrimaryKey is null?row.Values:table.PrimaryKey.Columns.Select(t=>row.Values[table.RequireColumn(t.ColumnName!)]).ToArray();
    private static BuiltinCollation[] RowIdentityCollations(TableDefinition table)=>!table.WithoutRowid?[BuiltinCollation.Binary]:
        table.PrimaryKey is null?table.Columns.Select(c=>c.ResolvedCollation).ToArray():table.PrimaryKey.Columns.Select(t=>t.ResolvedCollation).ToArray();
    private QueryAccess[] QueryPaths(SelectPlan plan,QueryAccess[]? selected=null,ulong requireSearch=0)
    {
        if (plan.AccessPaths is not null) return plan.AccessPaths;
        // Single-source consumers evaluate ResidualOn/ResidualWhere directly.
        // Join-loop availability partitions are unused for them, including
        // window and aggregate input. Avoid constructing and walking them.
        if(plan.Sources.Length==1)
        {
            var source=plan.Sources[0];
            var windowOrder=!plan.Aggregate && HasQueryWindows(plan)?WindowAccessOrder(plan):null;
            var path=PlanAccess(plan,0,AndExpression(source.On,plan.Where),windowOrder:windowOrder);
            path.ResidualWhere=ResidualPredicate(plan.Where,path);path.ResidualOn=ResidualPredicate(source.On,path);
            return plan.AccessPaths=[path];
        }
        return QueryJoinPaths(plan,selected,requireSearch);
    }
    private QueryAccess[] QueryJoinPaths(SelectPlan plan,QueryAccess[]? selected,ulong requireSearch)
    {
        var paths = selected??new QueryAccess[plan.Sources.Length];
        double? demand=selected is null?EarlyJoinDemand(plan):null;
        bool outerJoin = plan.Sources.Any(s => s.Join is "LEFT" or "RIGHT" or "FULL");
        bool pushOuterWhere=outerJoin && !plan.Sources.Any(s=>s.Join is "RIGHT" or "FULL");
        bool singletonPrefix=plan.Order.Length!=0 && !plan.Aggregate && !plan.Distinct &&
            !HasQueryWindows(plan) && !plan.Sources.Any(s=>s.Join is "RIGHT" or "FULL");
        int innerPrefix=0;
        if(pushOuterWhere)while(innerPrefix<paths.Length && plan.Sources[innerPrefix].Join is not ("LEFT" or "RIGHT" or "FULL"))innerPrefix++;
        // where.c assigns a term to the earliest loop that can evaluate it.
        // Partition once rather than rebuilding LINQ/recursive iterator chains
        // and checking the preceding prefix again for every source.
        SqlExpression?[] whereFilters=plan.Where is null?[]:new SqlExpression?[paths.Length];
        plan.PostJoinFilter=outerJoin?plan.Where:null;
        void AssignWhere(SqlExpression expression)
        {
            if(expression is BinaryExpression {Operator:"AND"} and){AssignWhere(and.Left);AssignWhere(and.Right);return;}
            if(outerJoin)
            {
                for(int i=0;i<innerPrefix;i++)if(AvailableThrough(expression,plan,i,filterSubqueries:true))
                {whereFilters[i]=AndExpression(whereFilters[i],expression);break;}
                return;
            }
            for(int i=0;i<paths.Length;i++)if(AvailableThrough(expression,plan,i,filterSubqueries:true))
            {whereFilters[i]=AndExpression(whereFilters[i],expression);return;}
            // Volatile calls cannot move to an earlier loop, but all input
            // columns exist in the final joined row. Keep them in that loop's
            // original predicate order: a later rejection must not silently
            // skip a preceding callback. Subqueries retain their later phase
            // (wherecode.c's TERM_VARSELECT pass), as do outer-join filters.
            if(paths.Length>0 && !HasSubquery(expression))whereFilters[^1]=AndExpression(whereFilters[^1],expression);
            else plan.PostJoinFilter=AndExpression(plan.PostJoinFilter,expression);
        }
        if(plan.Where is not null)AssignWhere(plan.Where);
        for (int i = 0; i < paths.Length; i++)
        {
            SelectSource source = plan.Sources[i];
            SqlExpression? predicate = source.On;
            bool where=!outerJoin || i<innerPrefix;
            if (where) predicate = AndExpression(predicate, plan.Where);
            if(selected is null || paths[i] is null)
            {
                paths[i] = PlanAccess(plan, i, predicate,joinOrder:singletonPrefix);
                if(paths[i].Automatic is not null && i>0)
                {
                    double probes=1;for(int prior=0;prior<i;prior++)probes=Math.Min(1e150,probes*Math.Max(1,paths[prior].EstimatedRows));
                    double fanout=paths[i].AutomaticFanout;
                    if(i==paths.Length-1 && demand is { } wanted)probes=Math.Min(probes,Math.Max(1,wanted/fanout));
                    if(paths[i].AutomaticBuildCost+probes*(2+fanout*.5)>=probes*paths[i].Cost)paths[i]=paths[i].WithoutAutomatic();
                }
            }
            else if(singletonPrefix && !SingleRowAccess(paths[i]) &&
                !QueryOrderSatisfied(paths[i],plan.Order))
            {
                // The winning outer prefix can prove a single invocation of
                // this loop. Price its ordered index after that proof, without
                // repeating access selection for ordinary unordered joins.
                paths[i]=PlanAccess(plan,i,predicate,joinOrder:true,searchOnly:(requireSearch&(1UL<<i))!=0);
            }
            if(singletonPrefix)singletonPrefix=SingleRowAccess(paths[i]);
            var (onReady,onResidual)=PartitionJoinOn(source.On,plan,i);
            paths[i].Filter=AndExpression(onReady,whereFilters.Length==0?null:whereFilters[i]);
            paths[i].OnResidual=onResidual;
            paths[i].Filter=ResidualPredicate(paths[i].Filter,paths[i]);
            if(!plan.OnlyScalarValues)paths[i].Filter=OrdinaryBeforeCorrelated(paths[i].Filter);
            paths[i].OnResidual=ResidualPredicate(paths[i].OnResidual,paths[i]);
            paths[i].ResidualWhere=ResidualPredicate(plan.Where,paths[i]);
            paths[i].ResidualOn=ResidualPredicate(source.On,paths[i]);
            if (source.Join is "RIGHT" or "FULL" && paths[i].Virtual is { } virtualPlan)
            {
                // wherecode.c's unmatched-right pass retains table-function
                // arguments, but cannot apply the join's ON predicate. Both
                // passes need real rowids to identify previously matched rows.
                virtualPlan.ReadRowId = true;
                SqlExpression? arguments = null;
                if (source.TableArguments is { } values)
                {
                    var hidden = paths[i].Table!.Table.Columns.Where(c => c.VirtualHidden).ToArray();
                    for (int n = 0; n < values.Length; n++)
                        arguments = AndExpression(arguments, new BinaryExpression("=",
                            new NameExpression([source.Alias, hidden[n].Name]), values[n]));
                }
                var unmatched = PlanVirtual(plan, i, arguments, paths[i].Table!, false);
                unmatched.Virtual!.ReadRowId = true;
                virtualPlan.UnmatchedRight = unmatched;
            }
        }
        return plan.AccessPaths = paths;
    }

    private (SqlExpression? Ready,SqlExpression? Residual) PartitionJoinOn(SqlExpression? expression,SelectPlan plan,int source)
    {
        if(expression is null)return (null,null);
        if(expression is BinaryExpression {Operator:"AND"} and)
        {
            var left=PartitionJoinOn(and.Left,plan,source);var right=PartitionJoinOn(and.Right,plan,source);
            return (AndExpression(left.Ready,right.Ready),AndExpression(left.Residual,right.Residual));
        }
        return AvailableThrough(expression,plan,source)?(expression,null):(null,expression);
    }

    private static SqlExpression? AndExpression(SqlExpression? a, SqlExpression? b) => a is null ? b : b is null ? a : new BinaryExpression("AND", a, b);
    private static SqlExpression? CombineTerms(IEnumerable<SqlExpression> terms)
    { SqlExpression? result = null; foreach (var term in terms) result = AndExpression(result, term); return result; }
    private static IEnumerable<SqlExpression> Conjuncts(SqlExpression? expression)
    {
        if (expression is BinaryExpression { Operator: "AND" } and)
        { foreach (var e in Conjuncts(and.Left)) yield return e; foreach (var e in Conjuncts(and.Right)) yield return e; }
        else if (expression is not null) yield return expression;
    }
    private int QuerySource(NameExpression name, SelectPlan plan)
    {
        // resolve.c gives Expr its table/column identity. Reordering a source
        // array changes its position, not that identity. Rewritten/derived
        // expressions without an exact schema match keep lexical lookup.
        if(name.BoundColumn is {Definition:not null} bound)
            for(int i=0;i<plan.Sources.Length;i++)
            {
                var source=plan.Sources[i];
                if(ReferenceEquals(bound.Definition,source.ResultTable??source.Resolved?.Table) &&
                    SchemaNames.Equal(bound.Alias??bound.Table,source.Alias))return i;
            }
        for (int i = 0; i < plan.Sources.Length; i++)
        {
            var source = plan.Sources[i];
            if (name.Parts.Count > 1 && !SchemaNames.Equal(name.Parts[^2], source.Alias)) continue;
            var table = SourceTable(source);
            if (table.FindColumn(name.Parts[^1]) >= 0 || !table.WithoutRowid && name.Parts[^1].ToLowerInvariant() is "rowid" or "_rowid_" or "oid") return i;
        }
        return -1; // A correlated outer reference; semantic resolution already checked it.
    }
    private bool AvailableThrough(SqlExpression expression,SelectPlan plan,int last,bool filterSubqueries=false)=>CheckSources(expression,plan,last,false,filterSubqueries);
    private bool LocalExpression(SqlExpression expression,SelectPlan plan,int source)=>CheckSources(expression,plan,source,true);
    // Resolution already supplied lexical names. Walk directly: allocating a
    // closure, child array and LINQ iterator for each node made preparation of
    // a 64-column register projection allocate tens of kilobytes unnecessarily.
    private bool CheckSources(SqlExpression expression,SelectPlan plan,int source,bool local,bool filterSubqueries=false)
    {
        PreparationDiagnostics.Count("source-expression-visits");
        bool Check(SqlExpression child)=>CheckSources(child,plan,source,local,filterSubqueries);
        switch(expression)
        {
            case LiteralExpression:case ParameterExpression:return true;
            case NameExpression name:int index=QuerySource(name,plan);return local?index==source:index<=source;
            case ExistsExpression exists:return !local && SimpleSubqueryDependencies(exists.Query,plan,out ulong dependencies,allowVolatile:filterSubqueries) &&
                (dependencies & ~(source<0?0UL:source>=63?ulong.MaxValue:(1UL<<(source+1))-1))==0;
            // where.c marks an uncorrelated scalar SELECT as available to a
            // seek. Its value still belongs to execution and the existing
            // once-per-statement scalar cache, including NULL/empty results.
            case SubqueryExpression subquery:return !local &&
                SqlSemanticValidator.TryGetQuery(subquery,out var query) &&
                (query!.CorrelationDepth==0 ||
                 SimpleSubqueryDependencies(subquery,plan,out ulong scalarDependencies,allowAggregate:true,allowVolatile:filterSubqueries) &&
                 (scalarDependencies & ~(source<0?0UL:source>=63?ulong.MaxValue:(1UL<<(source+1))-1))==0);
            case BinaryExpression binary:return Check(binary.Left)&&Check(binary.Right);
            case UnaryExpression unary:return Check(unary.Operand);
            case CastExpression cast:return Check(cast.Operand);
            case CollateExpression collate:return Check(collate.Operand);
            case BetweenExpression between:return Check(between.Operand)&&Check(between.Lower)&&Check(between.Upper);
            case InExpression included:
                if(included.Query is not null || !Check(included.Operand))return false;
                foreach(var value in included.Values)if(!Check(value))return false;return true;
            case RowExpression row:foreach(var value in row.Values)if(!Check(value))return false;return true;
            case RowValueElementExpression element:return Check(element.Operand);
            case LikeExpression like:return Check(like.Operand)&&Check(like.Pattern)&&(like.Escape is null || Check(like.Escape));
            case CaseExpression choice:
                if(choice.Operand is not null && !Check(choice.Operand) || choice.Else is not null && !Check(choice.Else))return false;
                foreach(var arm in choice.Arms)if(!Check(arm.When)||!Check(arm.Then))return false;return true;
            case CallExpression call:
                if(!local && (call.VirtualFunction is not null || call.FunctionInfo is not {Scalar:true,Deterministic:true}))return false;
                foreach(var argument in call.Arguments)if(!Check(argument))return false;
                if(call.Filter is not null && !Check(call.Filter))return false;
                if(call.AggregateOrder is not null)foreach(var order in call.AggregateOrder)if(!Check(order.Expression))return false;
                if(call.WindowSpec is { } window){foreach(var value in window.Partition)if(!Check(value))return false;foreach(var order in window.Order)if(!Check(order.Expression))return false;}
                return true;
            default:return true;
        }
    }
    private static SqlExpression StripCollation(SqlExpression e) => e is CollateExpression c ? StripCollation(c.Operand) : e;
    private static string ReverseComparison(string op) => op switch { ">" => "<", ">=" => "<=", "<" => ">", "<=" => ">=", _ => op };
    private List<QueryConstraint> Constraints(SelectPlan plan, int source, SqlExpression? predicate)
    {
        var constraints = new List<QueryConstraint>();
        var metadata=QueryMetadata(plan);
        QueryConstraint Make(SqlExpression key,string op,SqlExpression[] values,SqlExpression? original=null,int parts=1)
        {
            var lhs=ExpressionRuntime.AffinityOf(key,metadata);
            var term=new QueryConstraint(key,op,values) {Collation=ExpressionRuntime.CollationOf(key,metadata),KeyAffinity=lhs is Affinity.Integer or Affinity.Real?Affinity.Numeric:lhs??Affinity.Blob,EnforcedTerm=original,RequiredParts=parts};
            if(values.Length==1 && op!="IN")
            {
                term.Collation=original is BinaryExpression comparison
                    ? ExpressionRuntime.ComparisonCollation(comparison.Left, comparison.Right, metadata)
                    : ExpressionRuntime.ComparisonCollation(key,values[0],metadata);
                var rhs=ExpressionRuntime.AffinityOf(values[0],metadata);
                if(lhs==Affinity.Text && rhs is not null && rhs is not (Affinity.Numeric or Affinity.Integer or Affinity.Real))term.KeyAffinity=Affinity.Blob;
                term.ChangesKeyAffinity=rhs is Affinity.Integer or Affinity.Real or Affinity.Numeric && lhs is not (Affinity.Integer or Affinity.Real or Affinity.Numeric) || rhs==Affinity.Text && lhs is null;
            }
            return term;
        }
        Visit(predicate);
        return constraints;
        void Visit(SqlExpression? e)
        {
            // whereexpr.c splits AND terms directly, preserving left-to-right
            // order. A recursive yield creates an iterator for every tree node
            // on every access-path candidate, including rejected candidates.
            if(e is null)return;
            if(e is CallExpression && PlannerLikelihood(e,out var operand,out _))
            {
                int first=constraints.Count;Visit(operand);
                // Keep the original call as the enforcement/probability owner
                // for an atomic term. An AND's children retain their own
                // identities, and vector IN keeps its shared tuple owner.
                for(int i=first;i<constraints.Count;i++)
                    if(ReferenceEquals(constraints[i].EnforcedTerm,operand) && constraints[i].RequiredParts!=int.MaxValue)
                        constraints[i].EnforcedTerm=e;
                return;
            }
            if(e is BinaryExpression {Operator:"AND"} and){Visit(and.Left);Visit(and.Right);return;}
            if(e is BinaryExpression {Operator:"OR"} disjunction)
            {
                // expr.c removes a literal false OR operand. Keep the full
                // residual expression, but let its other arm supply seeks.
                // Resolved columns named false and bound values are not
                // literals and retain their ordinary per-row semantics.
                if(FalseLiteral(disjunction.Left))
                    Visit(disjunction.Right);
                else if(FalseLiteral(disjunction.Right))
                    Visit(disjunction.Left);
                else if(!DisjunctionSet(disjunction))CombineDisjuncts(disjunction.Left,disjunction.Right);
                return;
            }
            if(e is BinaryExpression {Operator:"=" or "==" or "IS",Left:RowExpression lhs,Right:RowExpression rhs} equal && lhs.Values.Count==rhs.Values.Count)
            {
                for(int i=0;i<lhs.Values.Count;i++)
                {
                    var collation=ExpressionRuntime.ComparisonCollation(lhs.Values[i],rhs.Values[i],metadata);
                    if(LocalExpression(lhs.Values[i],plan,source) && AvailableThrough(rhs.Values[i],plan,source-1))
                    {var term=Make(lhs.Values[i],equal.Operator,[rhs.Values[i]]);term.Collation=collation;constraints.Add(term);}
                    if(LocalExpression(rhs.Values[i],plan,source) && AvailableThrough(lhs.Values[i],plan,source-1))
                    {var term=Make(rhs.Values[i],equal.Operator,[lhs.Values[i]]);term.Collation=collation;constraints.Add(term);}
                }
            }
            else if(e is LikeExpression {Negated:false} like && LocalExpression(like.Operand,plan,source) &&
                LikeRange(like,out var lower,out var upper))
            {
                // whereexpr.c derives the range collation from the operator,
                // independently of the column's default collation. An index
                // with the matching explicit collation can still serve it.
                // For non-TEXT affinity neither bound may look numeric.
                if(ExpressionRuntime.AffinityOf(like.Operand,metadata)==Affinity.Text ||
                    lower!="-" && SqliteNumeric.ParseReal(System.Text.Encoding.UTF8.GetBytes(lower),out _)<=0 &&
                    SqliteNumeric.ParseReal(System.Text.Encoding.UTF8.GetBytes(upper),out _)<=0)
                {
                    var lo=Make(like.Operand,">=",[new LiteralExpression(SqlValue.FromText(lower))]);
                    var hi=Make(like.Operand,"<",[new LiteralExpression(SqlValue.FromText(upper))]);
                    lo.Collation=hi.Collation=like.Operator=="GLOB"?BuiltinCollation.Binary:BuiltinCollation.NoCase;
                    lo.LikeBlobs=hi.LikeBlobs=!metadata.Parts[source].Table.Strict;
                    constraints.Add(lo);constraints.Add(hi);
                }
            }
            else if (e is BinaryExpression { Operator: "=" or "==" or "IS" or ">" or ">=" or "<" or "<=" } binary)
            {
                if(binary.Operator is ">" or ">=" or "<" or "<=" && RowPrefix(binary.Left,binary.Right,binary.Operator,binary))return;
                // IS TRUE/FALSE tests truth, not equality to integer 1/0.
                if(binary.Operator=="IS" && binary.Right is NameExpression {Parts.Count:1} boolean &&
                    (SchemaNames.Equal(boolean.Parts[0],"true") || SchemaNames.Equal(boolean.Parts[0],"false")))return;
                if (LocalExpression(binary.Left,plan,source) && AvailableThrough(binary.Right,plan,source-1))
                    constraints.Add(Make(binary.Left,binary.Operator,[binary.Right],e));
                if (LocalExpression(binary.Right,plan,source) && AvailableThrough(binary.Left,plan,source-1))
                    constraints.Add(Make(binary.Right,ReverseComparison(binary.Operator),[binary.Left],e));
            }
            else if (e is BetweenExpression { Negated:false } between)
            {
                void Bound(SqlExpression bound,string op)
                {
                    if(RowPrefix(between.Operand,bound,op))return;
                    bool localOperand=LocalExpression(between.Operand,plan,source);
                    QueryConstraint? term=null;
                    if(localOperand && AvailableThrough(bound,plan,source-1))term=Make(between.Operand,op,[bound],e,2);
                    else if(LocalExpression(bound,plan,source) && AvailableThrough(between.Operand,plan,source-1))
                        term=Make(bound,ReverseComparison(op),[between.Operand],e,2);
                    if(term is null)return;
                    // whereexpr.c creates two comparison terms and then
                    // commutes them independently. Collation precedence stays
                    // with the original operands, even for a reversed seek.
                    term.Collation=ExpressionRuntime.ComparisonCollation(between.Operand,bound,metadata);
                    constraints.Add(term);
                }
                Bound(between.Lower,">=");Bound(between.Upper,"<=");
            }
            else if(e is InExpression {Negated:false,Operand:RowExpression} vector)VectorIn(vector);
            else if (e is InExpression { Negated:false, Query:null } included && LocalExpression(included.Operand,plan,source) && included.Values.All(AvailableInKey))
                constraints.Add(Make(included.Operand,"IN",included.Values.ToArray(),e));
            else if(e is InExpression {Negated:false,Operand:NameExpression,Query:{ } subquery} inQuery && LocalExpression(inQuery.Operand,plan,source) &&
                SqlSemanticValidator.TryGetQuery(subquery,out var membershipPlan) && membershipPlan is {CorrelationDepth:0,Columns.Length:1})
            {
                var term=Make(inQuery.Operand,"=",[new QueryColumnExpression(subquery.ResultMetadata![0])],e) with {Operator="IN",Values=[]};
                term.Query=subquery;constraints.Add(term);
            }
            else if (e is UnaryExpression { Operator:"ISNULL" } unary && LocalExpression(unary.Operand,plan,source))
                constraints.Add(Make(unary.Operand,"IS",[new LiteralExpression(SqlValue.Null)],e));
        }
        bool AvailableInKey(SqlExpression value) => AvailableThrough(value,plan,source-1) ||
            value is SubqueryExpression query && SqlSemanticValidator.TryGetQuery(query,out var selected) && selected!.CorrelationDepth==0;
        void VectorIn(InExpression included)
        {
            var tuple=(RowExpression)included.Operand;
            if(included.Query is { } query)
            {
                if(!SqlSemanticValidator.TryGetQuery(query,out var selected) || selected!.CorrelationDepth!=0 ||
                    selected.Columns.Length!=tuple.Values.Count)return;
                for(int i=0;i<tuple.Values.Count;i++)
                {
                    var key=tuple.Values[i];if(!LocalExpression(key,plan,source))continue;
                    var term=Make(key,"=",[new QueryColumnExpression(query.ResultMetadata![i])],included,int.MaxValue)
                        with {Operator="IN",Values=[],Query=query};
                    constraints.Add(term);
                }
                return;
            }
            foreach(var expression in included.Values)
            {
                if(expression is not RowExpression row || row.Values.Count!=tuple.Values.Count)return;
                foreach(var value in row.Values)
                    if(!SimpleOrValue(value) || !AvailableThrough(value,plan,source-1))return;
            }
            for(int i=0;i<tuple.Values.Count;i++)
            {
                var key=tuple.Values[i];if(!LocalExpression(key,plan,source))continue;
                var values=new SqlExpression[included.Values.Count];
                for(int row=0;row<values.Length;row++)values[row]=((RowExpression)included.Values[row]).Values[i];
                // whereexpr.c's vector slices retain their common IN owner.
                // Always retain the original residual, including unindexed fields.
                constraints.Add(Make(key,"IN",values,included,int.MaxValue));
            }
        }
        bool DisjunctionSet(BinaryExpression disjunction)
        {
            // whereexpr.c converts equalities on the same local column to
            // one IN term. This lets an (a,b) index seek both b values after
            // a fixed a, instead of scanning the entire a prefix. Preserve
            // the original comparison affinity and collation requirements.
            SqlExpression? key=null;BuiltinCollation collation=default;
            List<SqlExpression>? values=null;
            if(!Collect(disjunction))return false;
            var term=Make(key!,"IN",values!.ToArray(),disjunction);
            term.Collation=collation;constraints.Add(term);return true;

            bool Collect(SqlExpression expression)
            {
                if(expression is BinaryExpression {Operator:"OR"} or)return Collect(or.Left)&&Collect(or.Right);
                if(expression is not BinaryExpression {Operator:"=" or "=="} comparison ||
                    !OrTerm(comparison,out var column,out var value,out _))return false;
                var affinity=ExpressionRuntime.AffinityOf(column,metadata);
                var rightAffinity=ExpressionRuntime.AffinityOf(value,metadata);
                if(rightAffinity is not null && rightAffinity!=affinity)return false;
                var compared=ExpressionRuntime.ComparisonCollation(comparison.Left,comparison.Right,metadata);
                if(key is not null && (compared!=collation ||
                    !SchemaNames.Equal(((NameExpression)StripCollation(key)).Parts[^1],((NameExpression)StripCollation(column)).Parts[^1])))return false;
                key??=column;collation=compared;(values??=[]).Add(value);return true;
            }
        }
        void CombineDisjuncts(SqlExpression left,SqlExpression right)
        {
            // whereexpr.c/whereCombineDisjuncts adds a virtual bound, e.g.
            // a>p OR (a=p AND b>q) implies a>=p. Keep the complete OR as a
            // residual: its other terms are not implied by this index range.
            if(left is BinaryExpression {Operator:"AND"} a)
            {CombineDisjuncts(a.Left,right);CombineDisjuncts(a.Right,right);return;}
            if(right is BinaryExpression {Operator:"AND"} b)
            {CombineDisjuncts(left,b.Left);CombineDisjuncts(left,b.Right);return;}
            if(left is not BinaryExpression one || right is not BinaryExpression two ||
                !OrTerm(one,out var key,out var value,out var op) ||
                !OrTerm(two,out var otherKey,out var otherValue,out var otherOp) ||
                !SchemaNames.Equal(((NameExpression)StripCollation(key)).Parts[^1],((NameExpression)StripCollation(otherKey)).Parts[^1]) ||
                !SameOrValue(value,otherValue))return;
            string? combined=op==otherOp?op:
                op is "=" or ">" or ">=" && otherOp is "=" or ">" or ">="?">=":
                op is "=" or "<" or "<=" && otherOp is "=" or "<" or "<="?"<=":null;
            if(combined is null)return;
            var collation=ExpressionRuntime.ComparisonCollation(one.Left,one.Right,metadata);
            if(collation!=ExpressionRuntime.ComparisonCollation(two.Left,two.Right,metadata))return;
            var term=Make(key,combined,[value]);term.Collation=collation;constraints.Add(term);
        }
        bool OrTerm(BinaryExpression expression,out SqlExpression key,out SqlExpression value,out string op)
        {
            key=expression.Left;value=expression.Right;op=expression.Operator=="=="?"=":expression.Operator;
            if(op is not ("=" or ">" or ">=" or "<" or "<="))return false;
            if(StripCollation(key) is NameExpression && LocalExpression(key,plan,source) &&
                AvailableThrough(value,plan,source-1) && SimpleOrValue(value))return true;
            key=expression.Right;value=expression.Left;op=ReverseComparison(op);
            return StripCollation(key) is NameExpression && LocalExpression(key,plan,source) &&
                AvailableThrough(value,plan,source-1) && SimpleOrValue(value);
        }
        static bool SimpleOrValue(SqlExpression expression)=>StripCollation(expression) is
            LiteralExpression or ParameterExpression or NameExpression or
            UnaryExpression {Operator:"+" or "-",Operand:LiteralExpression or NameExpression};
        static bool SameOrValue(SqlExpression left,SqlExpression right)
        {
            left=StripCollation(left);right=StripCollation(right);
            if(left is NameExpression a && right is NameExpression b)
            {
                // Index-expression signatures deliberately omit qualifiers;
                // two outer aliases with the same column name are distinct.
                if(!ReferenceEquals(a.BoundColumn?.Definition,b.BoundColumn?.Definition) || a.Parts.Count!=b.Parts.Count)return false;
                for(int i=0;i<a.Parts.Count;i++)if(!SchemaNames.Equal(a.Parts[i],b.Parts[i]))return false;
                return true;
            }
            if(left is LiteralExpression x && right is LiteralExpression y)
                return x.Value.Type==y.Value.Type && (x.Value.Type switch
                {
                    StorageClass.Null=>true,
                    StorageClass.Integer or StorageClass.Real=>x.Value.NumericBits==y.Value.NumericBits,
                    _=>x.Value.Encoding==y.Value.Encoding && x.Value.Bytes.SequenceEqual(y.Value.Bytes)
                });
            if(left is ParameterExpression p && right is ParameterExpression q)return p.Index==q.Index;
            return left is UnaryExpression u && right is UnaryExpression v && u.Operator==v.Operator && SameOrValue(u.Operand,v.Operand);
        }
        bool RowPrefix(SqlExpression left,SqlExpression right,string op,BinaryExpression? original=null)
        {
            if(left is not RowExpression a || right is not RowExpression b || a.Values.Count!=b.Values.Count || a.Values.Count<2)return false;
            // whereexpr.c indexes a vector inequality by its first column.
            // A strict tuple comparison still admits equal first components;
            // retain the complete residual for tail, NULL and collation rules.
            string inclusive=op[0]=='>'?">=":"<=";
            var x=a.Values[0];var y=b.Values[0];
            var collation=ExpressionRuntime.ComparisonCollation(x,y,metadata);
            original??=new BinaryExpression(op,left,right);
            if(LocalExpression(x,plan,source) && AvailableThrough(y,plan,source-1))
            {var term=Make(x,inclusive,[y],original,int.MaxValue);term.Collation=collation;constraints.Add(term);}
            if(LocalExpression(y,plan,source) && AvailableThrough(x,plan,source-1))
            {var term=Make(y,ReverseComparison(inclusive),[x],original,int.MaxValue);term.Collation=collation;constraints.Add(term);}
            return true;
        }
    }
    private bool LikeRange(LikeExpression like,out string lower,out string upper)
    {
        lower=upper="";
        var pattern=StripCollation(like.Pattern);
        SqlValue value=pattern is LiteralExpression literal?literal.Value:
            pattern is ParameterExpression parameter && !_queryPlannerStability && _planningBindings is { } bindings && (uint)(parameter.Index-1)<(uint)bindings.Length?bindings[parameter.Index-1]:SqlValue.Null;
        if(value.Type!=StorageClass.Text || like.Operator is not ("LIKE" or "GLOB"))return false;
        System.Text.Rune? escape=null;
        if(like.Escape is not null)
        {
            if(like.Escape is not LiteralExpression {Value.Type:StorageClass.Text} escaped)return false;
            var runes=escaped.Value.GetText().EnumerateRunes().ToArray();if(runes.Length!=1)return false;escape=runes[0];
        }
        var prefix=new List<System.Text.Rune>();bool quoted=false;
        foreach(var rune in value.GetText().EnumerateRunes())
        {
            // Malformed UTF-8/U+FFFD cannot provide a sound prefix bound.
            // UTF-16LE byte ordering likewise only admits an ASCII prefix.
            if(rune.Value is 0 or 0xfffd || ConnectionEncoding==TextEncoding.Utf16LittleEndian && rune.Value>=128)break;
            if(!quoted && escape==rune){quoted=true;continue;}
            if(!quoted && (like.Operator=="GLOB"?rune.Value is '*' or '?' or '[':rune.Value is '%' or '_'))break;
            quoted=false;prefix.Add(like.Operator=="LIKE" && rune.Value is >= 'A' and <= 'Z'?new(rune.Value+32):rune);
        }
        if(prefix.Count==0 || prefix[^1].Value==0x10ffff)return false;
        lower=string.Concat(prefix);int last=prefix[^1].Value+1;if(last==0xd800)last=0xe000;
        prefix[^1]=new(last);upper=string.Concat(prefix);return true;
    }
    internal readonly record struct CoveringScanCandidate(IndexDefinition Index,IndexStorageLayout Layout,double Rows,double Cost);
    internal sealed class PlannerTableMetadata
    {
        internal IndexDefinition[]? Indexes;
        internal double TableRows;
        internal CoveringScanCandidate[]? Candidates;
    }

    private static IEnumerable<IndexDefinition> PlannerIndexes(ResolvedTable target)
    {
        // SQLite links a table's indexes directly from its schema descriptor.
        // Retain only that immutable membership, never a query-dependent plan.
        // ResolvedTable is replaced on schema/ANALYZE invalidation. Bound the
        // extra catalog storage; unusually large schemas keep enumeration.
        if(target.PlannerMetadata?.Indexes is { } cached)return cached;
        var indexes=target.Schema.Catalog.Indexes;
        if(indexes.Count>2048)return indexes.Values;
        PreparationDiagnostics.Count("schema-index-descriptor-builds");
        List<IndexDefinition>? owned=null;
        foreach(var index in indexes.Values)
            if(SchemaNames.Equal(index.TableName,target.Table.Name))(owned??=[]).Add(index);
        // An unindexed table needs no new owner. In particular, the number
        // of empty-table lookups must not grow retained cache membership.
        if(owned is null)return Array.Empty<IndexDefinition>();
        return (target.PlannerMetadata??=new()).Indexes=owned.ToArray();
    }
    private PlannerTableMetadata CoveringScans(ResolvedTable target)
    {
        // SQLite keeps szIdxRow, colNotIdxed and row estimates on its schema
        // objects. These facts also live for one resolved-schema generation;
        // schema refresh/ANALYZE discards them with ResolvedTables. They contain
        // no query, bindings, result rows or mutable execution state.
        if(target.PlannerMetadata is {Candidates:not null} cached)return cached;
        var table=target.Table;var statistics=Statistics(target.Schema);
        double tableRows=statistics.Tables.GetValueOrDefault(table.Name,1_000_000);
        List<CoveringScanCandidate>? candidates=null;
        foreach(var index in target.Schema.Catalog.Indexes.Values)
        {
            if(index.WhereSql is not null || !SchemaNames.Equal(index.TableName,table.Name) ||
                statistics.Unordered.Contains(index.Name))continue;
            var layout=IndexLayout(index,table);
            double rows=statistics.Indexes.TryGetValue(index.Name,out var estimates)?estimates[0]:tableRows;
            double cost=(3+rows*.5)*StatIndexWidthCost(statistics,table,index,layout.RecordColumns,out bool smaller,coveringScan:true);
            if(smaller && cost<tableRows)(candidates??=[]).Add(new(index,layout,rows,cost));
        }
        var metadata=target.PlannerMetadata??=new();
        metadata.TableRows=tableRows;metadata.Candidates=candidates?.ToArray()??[];
        return metadata;
    }

    private QueryAccess PlanCoveringScan(SelectSource source,ResolvedTable target,bool[] required)
    {
        // TableSelect has already proved a rowid-table projection with no
        // predicates, grouping, ordering or index hint. Only full covering
        // scans can improve it. Reuse the ordinary planner's widths/statistics
        // without rebuilding expression dependencies or discarded candidates.
        var scans=CoveringScans(target);
        var best=new QueryAccess(source,target){Cost=scans.TableRows,EstimatedRows=scans.TableRows};
        var table=target.Table;
        PreparationDiagnostics.Count("access-candidates");
        WorkDiagnostics.Count(WorkCounter.AccessPlans);
        if(!target.PlannerUsed){_plannerUsedTables.Add((target.Schema,table.Name));target.PlannerUsed=true;}
        foreach(var scan in scans.Candidates!)
        {
            if(scan.Cost>=best.Cost)continue;
            var columns=scan.Layout.RecordColumns;
            bool covers=true;
            for(int column=0;column<required.Length;column++)
                if(required[column] && column!=table.RowidAlias && Array.IndexOf(columns,column)<0)
                {covers=false;break;}
            if(!covers)continue;
            best.Index=scan.Index;best.IndexColumns=columns;best.Fields=scan.Layout.Fields;
            best.Covering=true;best.PlannedColumns=required;best.Cost=scan.Cost;best.EstimatedRows=scan.Rows;
        }
        return best;
    }

    private QueryAccess PlanAccess(SelectPlan plan, int sourceIndex, SqlExpression? predicate, bool allowOr = true,OrderTerm[]? windowOrder=null,bool joinOrder=false,bool expressionCovering=true,bool searchOnly=false,bool retainPredicateColumns=false)
    {
        PreparationDiagnostics.Count("access-candidates");
        WorkDiagnostics.Count(WorkCounter.AccessPlans);
        var source = plan.Sources[sourceIndex];
        var table = source.ResultTable is null ? source.Resolved??ResolveTable(source.Name) : null;
        if(table?.Virtual is not null) return PlanVirtualAccess(plan,sourceIndex,predicate,table,allowOr,windowOrder);
        var best = new QueryAccess(source,table);
        if (table is null || table.View is not null)
        {
            // select.c's recursive reference is the single row popped from
            // the work queue. It is distinct from an ordinary consumer of
            // the completed CTE, which may still benefit from an index.
            if(source.RecursiveReference){best.EstimatedRows=best.Cost=1;return best;}
            // select.c caps nSelectRow at a constant positive LIMIT before
            // where.c costs the outer join. A singleton CTE should probe a
            // real index, not build an automatic tree and scan its partner.
            // Unknown bindings and negative/unlimited values stay conservative.
            var query=source.Query??source.CommonTable?.Query;
            if(query?.Limit is LiteralExpression {Value.Type:StorageClass.Integer} limit && limit.Value.Integer>0)
                best.EstimatedRows=best.Cost=Math.Min(best.EstimatedRows,limit.Value.Integer);
            return AutomaticPath(best,plan,sourceIndex,predicate);
        }
        if(!table.PlannerUsed){_plannerUsedTables.Add((table.Schema,table.Table.Name));table.PlannerUsed=true;}
        var statistics=Statistics(table.Schema);
        bool hasUnordered=statistics.Unordered.Count!=0;
        bool hasSizes=statistics.TableSizes is not null || statistics.IndexSizes is not null;
        double rowEstimate=statistics.Tables.GetValueOrDefault(table.Table.Name,1_000_000);
        best.EstimatedRows=best.Cost=rowEstimate;
        var constraints = Constraints(plan,sourceIndex,predicate);
        var shortcut=plan.Aggregate?ShortcutCall(plan):null;
        var orderedAggregate=shortcut??(plan.Aggregate?OrderedAggregateCall(plan):null);
        bool extremum=IsExtremum(plan,orderedAggregate);
        var extremumCollation=extremum?ExpressionRuntime.CollationOf(orderedAggregate!.Arguments[0],QueryMetadata(plan)):BuiltinCollation.Binary;
        bool simpleCount=shortcut is not null && CountStar(shortcut) && predicate is null;
        bool IsRowid(SqlExpression expression) => StripCollation(expression) is NameExpression name &&
            IsLocalSeekColumn(table,source,name) && (name.ColumnIn(table.Table) is int column &&
                (column >= 0 ? column == table.Table.RowidAlias : name.Parts[^1].ToLowerInvariant() is "rowid" or "_rowid_" or "oid"));
        QueryConstraint? equal=null,lower=null,upper=null;bool rowTerm=false;
        if(!table.Table.WithoutRowid)foreach(var constraint in constraints)
        {
            if(!IsRowid(constraint.Key))continue;
            rowTerm=true;
            switch(constraint.Operator)
            {
                case "=":case "==":case "IS":
                    // whereLoopAddBtreeIndex considers both the IN loop and
                    // a scalar equality. Once its dependencies are available,
                    // one rowid probe is cheaper than repeating a multi-value
                    // IN list. Keep the unchosen predicate as a residual.
                    if(equal is null || equal.Operator=="IN" && (equal.Query is not null || equal.Values.Length>1))equal=constraint;
                    break;
                case "IN":equal??=constraint;break;
                case ">":case ">=":lower??=constraint;break;
                case "<":case "<=":upper??=constraint;break;
            }
        }
        // where.c retains the chosen rowid terms directly. No filtered term
        // array or replacement QueryAccess is needed for this candidate.
        if(equal is not null)
        {best.Rowid=true;best.Equality=[equal];best.EstimatedRows=equal.Query is null?equal.Values.Length:25;best.Cost=3+best.EstimatedRows;}
        else if(rowTerm)
        {best.Rowid=true;best.Lower=lower;best.Upper=upper;best.EstimatedRows=best.Cost=EstimateRangeRows(rowEstimate,lower,upper);}
        // whereLoopInsert's pOrSet retains only loops with an enforced term.
        // A cheap full covering scan cannot replace a bounded OR arm: doing
        // so discards the entire union before its combined cost is compared.
        if(searchOnly && !best.Search)best.Cost=double.PositiveInfinity;
        if(equal is {Values.Length:1} && source.IndexHint is null)
        {
            best.Dependent=equal.Values.Any(HasName);
            if(plan.Sources.Length>1)best.EstimatedRows=EstimateResidualRows(best,plan,sourceIndex,predicate,rowEstimate);
            return best;
        }
        if(extremum && SelectExtremum(best,orderedAggregate!,extremumCollation))best.Cost=4;
        // A window partition may reorder the input before the final ORDER BY.
        // Its output order cannot justify preferring a table scan here.
        // Window input order affects access cost, but the original SELECT
        // still owns outer ORDER BY columns needed after window evaluation.
        var accessOrder=windowOrder??plan.Order;
        bool considerOrder=!searchOnly && accessOrder.Length!=0 && (plan.Sources.Length==1 || joinOrder) && !plan.Aggregate && (windowOrder is not null || !HasQueryWindows(plan));
        bool considerPartialOrder=considerOrder && plan.Sources.Length==1 && accessOrder.Length>1 &&
            windowOrder is null && !plan.Distinct && !table.Table.WithoutRowid && CanStreamQuery(plan);
        bool considerGroup=!searchOnly && plan.GroupBy.Length!=0 && plan.Sources.Length==1 && !HasQueryWindows(plan);
        bool considerDistinct=!searchOnly && plan.Distinct && !plan.Aggregate && plan.Sources.Length==1 && !HasQueryWindows(plan);
        var distinctArgument=!searchOnly && !considerGroup && !considerDistinct && sourceIndex==0 && plan.Aggregate?AggregateDistinctOrder(plan):null;
        ReadOnlySpan<SqlExpression> groupOrder=considerGroup?plan.GroupBy:considerDistinct?plan.Columns:
            distinctArgument is not null?[distinctArgument]:[];
        int bestOrderPrefix=considerOrder?QueryOrderPrefixEitherDirection(best,accessOrder,constraints):-1;
        // wherePathSolver prices early LIMIT termination. Without filtering
        // or DISTINCT, an ordered scan visits only LIMIT+OFFSET input rows.
        // Unknown/negative limits and every residual keep the full estimate.
        double orderedRows=double.PositiveInfinity;
        if(considerOrder && plan.Sources.Length==1 && predicate is null && source.On is null &&
            !plan.Aggregate && !plan.Distinct && windowOrder is null &&
            plan.Limit is LiteralExpression {Value.Type:StorageClass.Integer} orderedLimit && orderedLimit.Value.Integer>0 &&
            plan.Offset is null or LiteralExpression {Value.Type:StorageClass.Integer})
            orderedRows=(double)orderedLimit.Value.Integer+(plan.Offset is LiteralExpression skip?Math.Max(0,skip.Value.Integer):0);
        double OrderDiscount(QueryAccess path)=>orderedRows<path.EstimatedRows?.35*orderedRows/Math.Max(1,path.EstimatedRows):.35;
        bool DistinctJoinPrefix(QueryAccess path,int prefix)=>joinOrder && prefix>0 &&
            JoinOrderDistinct(path,accessOrder.AsSpan(0,prefix),QueryMetadata(plan));
        if(considerOrder && (bestOrderPrefix==accessOrder.Length || DistinctJoinPrefix(best,bestOrderPrefix)))best.Cost*=OrderDiscount(best);
        else if(!groupOrder.IsEmpty && QueryGroupContiguous(best,groupOrder,constraints:constraints))best.Cost*=.35;
        var required=new bool[table.Table.Columns.Count];bool coverable=true,declaredEquality=false;
        void Required(SqlExpression expression,bool[] columns)
        {
            if(expression is NameExpression name)
            {if(QuerySource(name,plan)==sourceIndex){int column=name.ColumnIn(table.Table);if(column>=0 && column!=table.Table.RowidAlias)columns[column]=true;}return;}
            if(expression is InExpression {Query:{ } query} included &&
                SqlSemanticValidator.TryGetQuery(query,out var selected) && selected!.CorrelationDepth==0)
            {Required(included.Operand,columns);return;}
            // A resolved independent scalar has its own input cursors. It
            // needs no columns from this row, just like an independent IN.
            if(expression is SubqueryExpression scalar &&
                SqlSemanticValidator.TryGetQuery(scalar,out var scalarPlan) && scalarPlan!.CorrelationDepth==0)return;
            if(expression is SubqueryExpression or ExistsExpression or InExpression {Query:not null}){coverable=false;return;}
            foreach(var child in QueryChildren(expression))Required(child,columns);
        }
        foreach(var expression in QueryExpressions(plan))Required(expression,required);
        foreach(var call in plan.OuterAggregates)Required(call,required);
        bool residualColumns=!retainPredicateColumns && plan.Sources.Length==1 && CanStreamQuery(plan) && !HasQueryWindows(plan) && coverable;
        IEnumerable<IndexDefinition> indexes=PlannerIndexes(table);
        if(table.Table.WithoutRowid)indexes=indexes.Append(table.Table.PlannerPrimaryIndex??=SchemaCatalog.AutoIndexes(table.Table).Single(i=>i.PrimaryKey));
        if (!source.NotIndexed || table.Table.WithoutRowid)
        foreach (IndexDefinition index in indexes)
        {
            if (!SchemaNames.Equal(index.TableName,table.Table.Name) || source.IndexHint is not null && !SchemaNames.Equal(index.Name,source.IndexHint) || source.NotIndexed && !index.PrimaryKey) continue;
            if (index.WhereSql is not null && !PartialIndexImplied(index.WhereSql,predicate,plan,sourceIndex)) continue;
            bool primary=table.Table.WithoutRowid && index.PrimaryKey;
            string statisticsName=primary?table.Table.Name:index.Name;
            bool unordered=hasUnordered && statistics.Unordered.Contains(statisticsName);
            var layout=IndexLayout(index,table.Table);
            var keys=layout.SearchTerms;
            var path = new QueryAccess(source,table) { Index=index, Fields=primary?TableFields(table.Table):layout.Fields };
            List<QueryConstraint>? equality = null;
            // whereLoopAddBtreeIndex can constrain the physical primary-key
            // suffix of a WITHOUT ROWID secondary index as well as its declared
            // terms. The cached layout preserves suffix order and collation.
            for (int term = 0; term < keys.Count; term++)
            {
                IndexTerm key = keys[term];
                QueryConstraint? eq=null;var collation=path.Fields[term].Collation;
                foreach(var constraint in constraints)
                {
                    if(constraint.ChangesKeyAffinity || constraint.Collation!=collation || !IndexMatches(key,constraint.Key,table,source))continue;
                    if(constraint.Operator is "=" or "==" or "IS" or "IN")eq??=constraint;
                    else if(!unordered && constraint.Operator is ">" or ">=")path.Lower??=constraint;
                    else if(!unordered && constraint.Operator is "<" or "<=")path.Upper??=constraint;
                }
                if(eq is not null)
                {
                    // whereLoopAddBtreeIndex compares scanning the M entries
                    // in an existing prefix with K new IN seeks. Once an
                    // independent earlier IN already drives that prefix,
                    // multiplying sparse prefixes can create K*K probes for
                    // only a few actual keys. Keep this term as a residual
                    // when real stat1 estimates favor that bounded scan.
                    if(eq.Operator=="IN" && equality is not null &&
                        statistics.Indexes.TryGetValue(statisticsName,out var inStats) && term<inStats.Length && inStats[0]>2)
                    {
                        double choices=eq.Query is null?eq.Values.Length:25;
                        if(choices>1 && inStats[term]*Math.Log2(choices)*2<choices*Math.Log2(inStats[0]))
                        {
                            bool independent=false;
                            foreach(var prior in equality)
                                if(prior.Operator=="IN" && !ReferenceEquals(prior.EnforcedTerm,eq.EnforcedTerm)){independent=true;break;}
                            if(independent){path.Lower=path.Upper=null;break;}
                        }
                    }
                    (equality??=[]).Add(eq);path.Lower=path.Upper=null;continue;
                }
                if(path.SkipColumns==0 && path.Lower is null && path.Upper is null && statistics.Indexes.TryGetValue(statisticsName,out var skipStats) && skipStats.Length>term+1 && skipStats[term+1]>=18 && !statistics.NoSkipScan.Contains(statisticsName) && OptimizationEnabled(TestOptimizations.SkipScan))
                {
                    int skipped=term+1;
                    while(skipped<keys.Count)
                    {
                        // Match the next physical key in place, as the normal
                        // prefix loop does. Capturing keys/table in a LINQ
                        // predicate allocates closures for every candidate
                        // index even when skip-scan is not considered.
                        var suffixKey=keys[skipped];
                        QueryConstraint? match=null,suffixLower=null,suffixUpper=null;
                        bool hasSuffix=false;
                        foreach(var constraint in constraints)
                        {
                            if(constraint.ChangesKeyAffinity || constraint.Collation!=suffixKey.ResolvedCollation ||
                                !IndexMatches(suffixKey,constraint.Key,table,source))continue;
                            if(constraint.Operator is "=" or "==" or "IS" or "IN")match??=constraint;
                            else if(!unordered && constraint.Operator is ">" or ">=")suffixLower??=constraint;
                            else if(!unordered && constraint.Operator is "<" or "<=")suffixUpper??=constraint;
                            hasSuffix=match is not null || suffixLower is not null || suffixUpper is not null;
                        }
                        if(hasSuffix)
                        {
                            if(term>0)
                            {
                                // whereLoopAddBtreeIndex can skip a gap after
                                // a constrained key too. Compare that alternative
                                // with scanning the existing equality prefix;
                                // all displaced terms remain residual filters.
                                double prefixRows=skipped<skipStats.Length?skipStats[skipped]:1;
                                double groups=skipStats[0]/Math.Max(1,prefixRows);
                                double matches=match is not null?
                                    skipped+1<skipStats.Length?skipStats[skipped+1]:1:prefixRows*.25;
                                double choices=match?.Operator=="IN"?match.Query is null?Math.Max(1,match.Values.Length):25:1;
                                if(groups*(3+2*matches*choices)>=skipStats[term])break;
                                // Keep literal/bound leading keys as an optional
                                // bound on prefix enumeration. In particular,
                                // an absent first key must remain one seek,
                                // rather than probing every skipped prefix.
                                if(equality!.All(e=>e.Operator!="IN" && e.Query is null &&
                                    e.Values is [LiteralExpression or ParameterExpression]))
                                    path.SkipPrefixConstraints=equality!.ToArray();
                                equality!.Clear();
                            }
                            path.SkipColumns=skipped;term=skipped;
                            if(match is not null)(equality??=[]).Add(match);
                            else{path.Lower=suffixLower;path.Upper=suffixUpper;}
                            break;
                        }
                        skipped++;
                    }
                    if(path.SkipColumns!=0 && path.Lower is null && path.Upper is null)continue;
                }
                break;
            }
            // A rowid table's secondary key ends with the rowid. Once every
            // declared key term is fixed, use its equality in the same seek
            // instead of visiting all duplicates (whereLoopAddBtreeIndex).
            bool rowidSuffix=!table.Table.WithoutRowid && equal is not null && equality?.Count==index.Terms.Count;
            if(rowidSuffix)equality!.Add(equal!);
            path.Equality = equality?.ToArray()??[];
            if(searchOnly && !path.Search)continue;
            if(sourceIndex>0 && path.SkipColumns==0 && !declaredEquality)
                foreach(var term in path.Equality)
                    if(term.Operator is "=" or "==" || term.Operator=="IS" && term.Values is not [LiteralExpression {Value.Type:StorageClass.Null}])
                    {declaredEquality=true;break;}
            path.IndexColumns = primary?table.Table.StorageOrder:layout.RecordColumns;
            path.Covering=primary || coverable;
            if(!primary && path.Covering)for(int column=0;column<required.Length;column++)
                if(required[column] && Array.IndexOf(path.IndexColumns,column)<0){path.Covering=false;break;}
            // Most indexes already contain the columns used by their seek
            // terms. Recompute liveness only if it can change a non-covering
            // candidate; doing it for every index regressed schema-heavy prepare.
            if(residualColumns && path.Search && !path.Covering)
            {
                var where=ResidualPredicate(plan.Where,path);var on=ResidualPredicate(source.On,path);
                if(!ReferenceEquals(where,plan.Where) || !ReferenceEquals(on,source.On))
                {
                    var pathRequired=new bool[required.Length];
                    foreach(var column in plan.Columns)Required(column,pathRequired);
                    foreach(var group in plan.GroupBy)Required(group,pathRequired);
                    foreach(var order in plan.Order)Required(order.Expression,pathRequired);
                    foreach(var call in plan.OuterAggregates)Required(call,pathRequired);
                    if(plan.Having is not null)Required(plan.Having,pathRequired);
                    if(where is not null)Required(where,pathRequired);
                    if(on is not null)Required(on,pathRequired);
                    path.PlannedColumns=pathRequired;
                    path.Covering=true;
                    for(int column=0;column<pathRequired.Length;column++)
                        if(pathRequired[column] && Array.IndexOf(path.IndexColumns,column)<0){path.Covering=false;break;}
                }
            }
            if(!path.Covering && coverable && index.WhereSql is not null)
                PrepareCoveringConstants(path,plan,path.PlannedColumns??required);
            if(expressionCovering && !path.Covering && coverable && Array.IndexOf(layout.Columns,-1)>=0)
            {
                // An expression index cannot supply a column absent from
                // all of its expressions. Reject that common case before
                // walking/comparing the complete query expression tree.
                var references=IndexReferencedColumns(index,layout);bool possible=true;
                for(int column=0;column<required.Length;column++)
                    if(required[column] && !references[column]){possible=false;break;}
                if(possible)PrepareCoveringExpressions(path,plan,sourceIndex);
            }
            path.EstimatedRows = statistics.Indexes.TryGetValue(statisticsName,out var estimates) && path.Equality.Length<estimates.Length
                ? estimates[path.Equality.Length] : path.Equality.Length==0?rowEstimate:Math.Max(5,11-path.Equality.Length);
            // build.c/sqlite3DefaultRowEst guesses 10, 9, 8, 7, 6, then 5
            // matches for fixed index prefixes, even without any STAT1 data.
            // Dividing the million-row table default by ten instead made a
            // small IN subquery look more expensive than an entire table scan.
            double seekCost=3;
            // whereLoopAddBtreeIndex adds log2(index rows) for the seek,
            // versus 3*N for a table scan. The usual nominal seek cost is
            // excessive for a known tiny/empty index, even a covering one.
            if(path.Search && estimates is {Length:>0} && estimates[0]<512)
                seekCost=Math.Max(1,Math.Log2(estimates[0]))/3;
            if(path.SkipColumns!=0 && statistics.Indexes.TryGetValue(statisticsName,out var skipEstimates))
            {
                int equalCount=path.SkipColumns+path.Equality.Length;
                // Older/stat1 fixtures may describe declared terms only.
                // Extrapolate appended PK fields from the last supplied
                // estimate instead of indexing beyond that statistics vector.
                double prefixRows=path.SkipColumns<skipEstimates.Length?skipEstimates[path.SkipColumns]:
                    Math.Max(1,skipEstimates[^1]/Math.Pow(10,path.SkipColumns-skipEstimates.Length+1));
                double equalRows=equalCount<skipEstimates.Length?skipEstimates[equalCount]:
                    Math.Max(1,skipEstimates[^1]/Math.Pow(10,equalCount-skipEstimates.Length+1));
                double prefixes=Math.Max(1,skipEstimates[0]/Math.Max(1,prefixRows));
                path.EstimatedRows=prefixes*equalRows;
                // whereLoopAddBtreeIndex multiplies seek work by skip-prefix
                // iterations. Counting only output rows tied a ten-seek scan
                // plus sort with a single ordered range seek on another index.
                seekCost*=prefixes;
            }
            if(index.WhereSql is not null && estimates is null && path.Equality.Length==0)path.EstimatedRows*=.5;
            for(int i=0;i<path.Equality.Length;i++)
            {
                var term=path.Equality[i];
                if(term.EnforcedTerm is not CallExpression || !PlannerLikelihood(term.EnforcedTerm,out _,out double probability))continue;
                // whereLoopAddBtreeIndex replaces this prefix's STAT1/default
                // reduction, not the whole index estimate, with the hint.
                int prefix=path.SkipColumns+i;
                double previous=estimates is not null && prefix<estimates.Length?estimates[prefix]:
                    prefix==0?rowEstimate:Math.Max(5,11-prefix);
                double current=estimates is not null && prefix+1<estimates.Length?estimates[prefix+1]:Math.Max(5,10-prefix);
                double choices=term.Operator=="IN"?(term.Query is null?Math.Max(1,term.Values.Length):25):1;
                path.EstimatedRows*=Math.Max(1,previous)/Math.Max(1,current)*probability/choices;
            }
            if(path.Lower is not null || path.Upper is not null)
                path.EstimatedRows=EstimateRangeRows(path.EstimatedRows,path.Lower,path.Upper);
            if (rowidSuffix || index.Unique && path.Equality.Length >= index.Terms.Count ||
                table.Table.WithoutRowid && path.Equality.Length==keys.Count) path.EstimatedRows = 1;
            for(int i=0;i<path.Equality.Length;i++)
            {
                var eq=path.Equality[i];bool repeatedVector=false;
                if(eq.EnforcedTerm is InExpression {Operand:RowExpression})
                    for(int j=0;j<i;j++)if(ReferenceEquals(path.Equality[j].EnforcedTerm,eq.EnforcedTerm)){repeatedVector=true;break;}
                // A vector supplies N tuples, not N independent choices per key.
                if(!repeatedVector)path.EstimatedRows*=eq.Query is null?Math.Max(1,eq.Values.Length):
                    InCardinality(eq.Query);
            }
            path.Cost = seekCost + path.EstimatedRows * (path.Covering ? .5 : 2);
            bool smaller=true;
            bool coveringScan=path.Covering && !path.Search && !considerOrder && groupOrder.IsEmpty && !extremum && !simpleCount;
            if(!path.Search && index.WhereSql is not null)
            {
                // where.c admits a partial full scan even with table lookups:
                // visiting only its population can beat visiting every row.
                // Normalize the relative-width scan plus one table lookup per
                // index row to the planner's full-table cost of N, not 3*N.
                path.Cost=path.EstimatedRows*(StatIndexWidthCost(statistics,table.Table,index,path.IndexColumns,
                    out smaller,coveringScan:true)+(path.Covering?0:1));
            }
            else if(!primary && path.Search && !path.Covering)
            {
                // whereLoopAddBtreeIndex prices index traversal by relative
                // row width, then adds the table lookup cost separately.
                // A fixed 2*N charge made a known half-population index lose
                // to a table scan, even for a bound absent key. Preserve the
                // no-STAT4 preference for the safer seek without discounting
                // its table lookups. Apply the same width cost to analyzed
                // and unanalyzed candidates so they compete on one scale.
                path.Cost=seekCost+path.EstimatedRows*(1+StatIndexWidthCost(statistics,table.Table,index,
                    path.IndexColumns,out smaller,coveringScan:true));
                // whereLoopAddBtreeIndex adds a 1.375 uncertainty factor
                // for each skipped key. With the traversal-width discount,
                // omitting it incorrectly prefers low-selectivity skip scans.
                if(path.SkipColumns!=0)path.Cost*=Math.Pow(1.375,path.SkipColumns);
            }
            else if(!primary && coveringScan)
            {
                // whereLoopAddBtree prices the complete covering scan as N*K.
                // K is already normalized against the table scan's 3*N by
                // StatIndexWidthCost. Applying the short-seek .5 coefficient
                // again makes a wide full scan beat a union of bounded seeks.
                path.Cost=path.EstimatedRows*StatIndexWidthCost(statistics,table.Table,index,
                    path.IndexColumns,out smaller,coveringScan:true);
            }
            else if(!primary && hasSizes)
                path.Cost*=StatIndexWidthCost(statistics,table.Table,index,path.IndexColumns,out smaller);
            bool extremumOrdered=extremum && SelectExtremum(path,orderedAggregate!,extremumCollation);
            if(extremumOrdered)path.Cost=path.Covering?3:4;
            if(simpleCount)path.Cost+=index.Terms.Count*.001;
            // whereLoopAdjustCost makes estimates monotonic in the enforced
            // WHERE terms. A full index scan cannot cost less or produce fewer
            // rows than an already-chosen covering bounded scan solely because
            // one index has real statistics and the other uses defaults. This
            // is particularly important for WITHOUT ROWID primary scans.
            if(!path.Search && best.Index is not null && best.Search && best.SkipColumns==0 &&
                (!path.Covering || best.Covering))
            {
                path.Cost=Math.Max(path.Cost,best.Cost);
                path.EstimatedRows=Math.Max(path.EstimatedRows,best.EstimatedRows*1.0717734625362931);
            }
            // wherePathSolver includes sorting work when comparing loops.
            // A non-covering ordered scan can avoid an entire result sorter.
            // With no ANALYZE data a range's quarter-table estimate cannot
            // justify replacing a bounded search with an unbounded scan just
            // to avoid sorting. Keep that search; known cardinalities may
            // still favor an ordered scan. Prune candidates that cannot beat
            // the current cost even with the sorting discount before walking
            // their order terms (important for schemas with many indexes).
            // GROUP BY only requires contiguous equal keys; either index
            // direction supplies that order (wherePathSatisfiesOrderBy with
            // WHERE_GROUPBY). Price avoiding the grouping sorter too, even
            // when aggregate arguments require noncovering table reads.
            int orderPrefix=-1;
            double orderDiscount=OrderDiscount(path);
            bool ordered=(considerOrder || !groupOrder.IsEmpty) && path.Cost*orderDiscount<best.Cost &&
                (path.Search || !best.Search || statistics.Tables.ContainsKey(table.Table.Name)) &&
                (!groupOrder.IsEmpty?QueryGroupContiguous(path,groupOrder,constraints:constraints):
                    (orderPrefix=QueryOrderPrefixEitherDirection(path,accessOrder,constraints))==accessOrder.Length ||
                    groupOrder.IsEmpty && DistinctJoinPrefix(path,orderPrefix));
            if(!ordered && considerOrder && groupOrder.IsEmpty && windowOrder is null &&
                !plan.Aggregate && plan.Sources.Length==1 && path.SkipColumns!=0 && path.Cost*.35<best.Cost &&
                TryPrepareOrderedPrefixes(path,accessOrder,QueryMetadata(plan),out _))
            {
                // The executor already traverses skip prefixes in physical
                // key order. Price that proved order before comparing with
                // a table scan plus sort, not only after choosing the path.
                ordered=true;orderPrefix=accessOrder.Length;
            }
            if(ordered && plan.Limit is not null && !path.Search && !path.Covering && predicate is not null)
            {
                // where.c charges table visits needed to test residual terms.
                // An ordered LIMIT scan only gets the sorting discount when
                // rejected rows can be filtered using the index itself.
                var filter=index.WhereSql is null?predicate:PartialIndexResidual(predicate,ParsedExpression(index.WhereSql),plan,sourceIndex);
                var filterColumns=new bool[required.Length];if(filter is not null)Required(filter,filterColumns);
                for(int column=0;column<filterColumns.Length;column++)
                    if(filterColumns[column] && Array.IndexOf(path.IndexColumns,column)<0){ordered=false;break;}
            }
            if(ordered && !path.Search && !path.Covering && !best.Search && best.Index is null &&
                plan.Sources.Length==1 && plan.Order.Length!=0 && windowOrder is null && HasPlannerLikelihood(predicate))
            {
                // whereSortingCost sorts the survivors, whereas a noncovering
                // ordered scan must look up every row to apply its residual.
                // A selective hint can make the former cheaper despite order.
                double output=EstimateResidualRows(best,plan,sourceIndex,predicate,rowEstimate);
                ordered=path.Cost<best.Cost+QuerySortingCost(plan,output);
            }
            if(ordered)path.Cost*=orderDiscount;
            bool partialOrder=false;
            bool? preferPartial=!ordered && considerPartialOrder?PreferPartialOrder(path,best,plan,accessOrder,constraints,ref orderPrefix,bestOrderPrefix,out partialOrder):null;
            if(!path.Search && !primary && !ordered && !partialOrder && !extremumOrdered && source.IndexHint is null && index.WhereSql is null &&
                !OptimizationEnabled(TestOptimizations.CoveringIndexScan))continue;
            if(!path.Search && !primary && source.IndexHint is null && index.WhereSql is null &&
                !ordered && !partialOrder && !extremumOrdered && (unordered || !smaller))continue;
            if (!path.Search && !path.Covering && !extremumOrdered && !ordered && !partialOrder && source.IndexHint is null && index.WhereSql is null) continue;
            // SQLite links newly created indexes first. Our catalog iterates
            // creation order, so the later index wins an equal index cost.
            if ((preferPartial??(path.Cost < best.Cost || path.Cost==best.Cost && best.Index is not null && (path.Search || !best.Search))) ||
                source.IndexHint is not null || table.Table.WithoutRowid && best.Index is null)
            {best=path;bestOrderPrefix=orderPrefix;}
        }
        if (!searchOnly && source.IndexHint is not null && best.Index is null) throw new EngineException(ResultCode.Error,"no query solution");
        // whereLoopAddOr visits every OR term in the conjunction. An earlier
        // group can depend entirely on another table and cannot hide this
        // loop's independently usable OR indexes.
        if (allowOr && FirstOr(predicate) is not null)
        foreach(var candidate in Conjuncts(predicate))
        if(candidate is BinaryExpression {Operator:"OR"} or && !AccessEnforces(best,or) &&
            (plan.Sources.Length==1 || OrUsesSource(or,plan,sourceIndex)))
        {
            var rest=CombineTerms(Conjuncts(predicate).Where(e=>!ReferenceEquals(e,or)));
            // Alternative indexes can put the same stored expression in
            // different key slots. Their residuals use the shared table row,
            // so retain table-backed rows until each arm has its own binding.
            var branches=new QueryAccess[OrLeaves(or)];int at=0;
            bool filterBranches=expressionCovering && plan.Sources.Length==1 && !plan.Aggregate && CanStreamQuery(plan) &&
                !HasQueryWindows(plan) && !HasApplicationCollations && !table.Table.WithoutRowid &&
                source.On is null && BlockPure(predicate!);
            if(FillOrPaths(plan,sourceIndex,or,rest,branches,ref at,filterBranches))
            {
                double cost=0,rows=0;foreach(var branch in branches){cost+=branch.Cost;rows+=branch.EstimatedRows;}
                // A covering scan reuses one cursor and row buffer. An OR
                // union owns a row-identity set and visits overlapping arms.
                // Price that extra work when it competes with the cheap scan;
                // ignoring it doubled measured broad-OR execution time.
                // Per-arm covering removes table fetches, but still pays
                // branch filtering and rowid-set admission. Keep that work in
                // the cost when it competes with a single covering cursor.
                if(best.Covering && !best.Search)cost+=rows*(filterBranches?1.5:.5);
                if(cost<best.Cost)
                {
                    best=new(source,table){Alternatives=branches,Cost=cost,EstimatedRows=rows};
                    if(filterBranches)best.EnforcedOrPredicate=predicate;
                }
            }
        }
        // where.c retains dependency information on its terms. Walking the
        // selected constraints needs no temporary nullable array or iterators.
        if(best.Alternatives is { } alternatives)
        {
            foreach(var alternative in alternatives)if(alternative.Dependent){best.Dependent=true;break;}
        }
        else
        {
            best.Dependent=Depends(best.Lower)||Depends(best.Upper);
            if(!best.Dependent)foreach(var term in best.Equality)if(Depends(term)){best.Dependent=true;break;}
        }
        if(!coverable)Array.Fill(required,true);
        best.PlannedColumns??=required;
        if(best.Index is not null && (IsVectorBound(best.Lower) || IsVectorBound(best.Upper)))ExtendVectorBounds(best,plan,sourceIndex);
        if(plan.Sources.Length>1)AdjustExistsOutput(best,plan,sourceIndex,predicate);
        if(!searchOnly && !best.Search && best.Index is null)best=AutomaticPath(best,plan,sourceIndex,predicate);
        if(plan.Sources.Length>1)best.EstimatedRows=EstimateResidualRows(best,plan,sourceIndex,predicate,rowEstimate);
        if((considerOrder || !groupOrder.IsEmpty) && constraints.Count!=0)best.OrderConstraints=constraints;
        if(sourceIndex>0 && allowOr && !declaredEquality && best.Automatic is null &&
            best.Alternatives is null && source.IndexHint is null && source.Join is not ("RIGHT" or "FULL") && !best.Extremum)
            best=IndexedAutomaticAlternative(best,constraints,required,rowEstimate);
        return best;
        static bool Depends(QueryConstraint? term)
        {
            if(term is not null)foreach(var value in term.Values)if(HasName(value))return true;
            return false;
        }
    }
    // whereLoopAddOr visits every OR leaf. Passing a nested OR to a branch
    // with OR planning disabled incorrectly forced three or more arms to scan.
    // Keep one owned array, shared AND terms, and ordinary row-identity dedup.
    private static int OrLeaves(SqlExpression expression)=>expression is BinaryExpression {Operator:"OR"} or
        ?OrLeaves(or.Left)+OrLeaves(or.Right):1;
    private bool FillOrPaths(SelectPlan plan,int source,SqlExpression expression,SqlExpression? rest,QueryAccess[] paths,ref int at,bool filterBranches)
    {
        if(expression is BinaryExpression {Operator:"OR"} or)
            return FillOrPaths(plan,source,or.Left,rest,paths,ref at,filterBranches) && FillOrPaths(plan,source,or.Right,rest,paths,ref at,filterBranches);
        var predicate=AndExpression(rest,expression);
        // wherecode.c evaluates each arm's residual before admitting its
        // rowid. Only that arm and the output need columns from its index.
        // Callback, join and window paths keep the original shared residual.
        var branchPlan=filterBranches?plan with {Where=predicate}:plan;
        // The shared residual still reads the full WHERE after an unfiltered
        // OR arm yields. A seek in that arm cannot make its input columns dead
        // there (wherecode.c's shared OR subroutine has the same requirement).
        var path=PlanAccess(branchPlan,source,predicate,false,expressionCovering:false,searchOnly:true,retainPredicateColumns:!filterBranches);
        if(!path.Search || plan.Sources[source].IndexHint is not null && path.Index is null)return false;
        path.ResidualWhere=filterBranches?ResidualPredicate(predicate,path):predicate;paths[at++]=path;return true;
    }
    private static BinaryExpression? FirstOr(SqlExpression? expression) => expression switch
    {
        BinaryExpression {Operator:"AND"} and=>FirstOr(and.Left)??FirstOr(and.Right),
        BinaryExpression {Operator:"OR"} or=>or,
        _=>null
    };
    private bool OrUsesSource(SqlExpression expression,SelectPlan plan,int source)
    {
        // SQLite's indexable mask rejects unrelated OR terms before building
        // their candidate loops. Keep the same early rejection on joins;
        // scalar-subquery internals belong to their own input cursors.
        if(expression is NameExpression name)return QuerySource(name,plan)==source;
        foreach(var child in QueryChildren(expression))if(OrUsesSource(child,plan,source))return true;
        return false;
    }
    private static bool FalseLiteral(SqlExpression expression)=>expression is LiteralExpression literal
        ?ExpressionRuntime.Truth(literal.Value)==false:
        expression is NameExpression {BoundColumn:null,Parts.Count:1} name && SchemaNames.Equal(name.Parts[0],"false");
    private QueryAccess IndexedAutomaticAlternative(QueryAccess fallback,
        IReadOnlyList<QueryConstraint> constraints,bool[] required,double tableRows)
    {
        // whereLoopFindLesser lets a range or skip-scan compete with a new
        // equality tree. It only gives unconditional priority to a declared
        // non-skip equality index. Retain the original access for a small
        // probe count; the automatic build must read the complete table, not
        // a range whose bounds depend on one particular outer row.
        if(!_automaticIndexes || fallback.Source.NotIndexed || fallback.Cost<=12)return fallback;
        var terms=AutomaticTerms(constraints);
        if(terms.Length==0)return fallback;
        return new(fallback.Source,fallback.Table)
        {
            Automatic=terms,AutomaticFallback=fallback,Dependent=true,
            PlannedColumns=required,EstimatedRows=tableRows,Cost=fallback.Cost
        };
    }
    private QueryAccess AutomaticPath(QueryAccess path,SelectPlan plan,int source,SqlExpression? predicate)
    {
        if(!_automaticIndexes || path.Source.NotIndexed)return path;
        bool cached=source==0;
        if(cached && (plan.Sources.Length!=1 || plan.CorrelationDepth==0 || path.Source.CommonTable is {Recursive:true} ||
            (path.Source.Query??path.Source.CommonTable?.Query) is not {CorrelationDepth:0}))return path;
        var terms=AutomaticTerms(Constraints(plan,source,predicate));
        if(terms.Length!=0){path.Automatic=terms;path.Dependent=true;if(cached)path.CachedAutomatic=true;}return path;
    }
    private static QueryConstraint[] AutomaticTerms(IReadOnlyList<QueryConstraint> constraints)
    {
        List<QueryConstraint>? terms=null;
        foreach(var term in constraints)
            if(!term.ChangesKeyAffinity && term.Operator is "=" or "==" or "IS" &&
                term.Values.Length==1 && StripCollation(term.Key) is NameExpression && HasName(term.Values[0]))
                (terms??=[]).Add(term);
        return terms?.ToArray()??[];
    }
    private static bool HasName(SqlExpression e) => e is NameExpression ||
        e is SubqueryExpression {PreparedQuery:{CorrelationDepth:>0}} || QueryChildren(e).Any(HasName);
    private bool IndexMatches(IndexTerm key, SqlExpression expression, ResolvedTable table, SelectSource source)
    {
        // Column indexes dominate planning. exprCompare recognizes a column
        // directly; do not allocate normalized SQL and metadata per candidate.
        // Constraints already prove locality; order/extremum callers check it
        // once per expression, rather than once per index/constraint pair.
        if(key.ColumnName is { } column)return StripCollation(expression) is NameExpression name && SchemaNames.Equal(column,name.Parts[^1]);
        return SqlSemanticValidator.SignatureEquals(expression,ParsedExpression(key.ExpressionSql));
    }
    private static bool HasCollate(SqlExpression e)=>e is CollateExpression || QueryChildren(e).Any(HasCollate);
    private SqlExpression? PartialIndexResidual(SqlExpression predicate,SqlExpression membership,SelectPlan plan,int source)
    {
        // whereApplyPartialIndexConstraints marks matching membership terms
        // as already true. Use that proof for the ordered-scan cost; execution
        // still retains its ordinary residual/column ownership. NULL-extended
        // outer rows and differently collated expressions keep the full test.
        if(plan.Sources[source].Join is "LEFT" or "RIGHT" or "FULL")return predicate;
        if(predicate is BinaryExpression {Operator:"AND"} and)
        {
            var left=PartialIndexResidual(and.Left,membership,plan,source);
            var right=PartialIndexResidual(and.Right,membership,plan,source);
            return ReferenceEquals(left,and.Left) && ReferenceEquals(right,and.Right)?and:AndExpression(left,right);
        }
        return LocalExpression(predicate,plan,source) && !HasCollate(predicate) && Matches(membership)?null:predicate;
        bool Matches(SqlExpression truth)=>truth is BinaryExpression {Operator:"AND"} both
            ?Matches(both.Left)||Matches(both.Right):!HasCollate(truth) && SamePartialIndexTerm(truth,predicate);
    }

    private static bool SamePartialIndexTerm(SqlExpression required,SqlExpression term)
    {
        if(SqlSemanticValidator.SignatureEquals(required,term))return true;
        // WHERE 2=b supplies the same native equality term as b=2. Restrict
        // this commutation to a literal and one local column: two differently
        // collated columns do not have interchangeable comparison precedence.
        return required is BinaryExpression {Operator:"=" or "==",Left:NameExpression column,Right:LiteralExpression value} &&
            term is BinaryExpression {Operator:"=" or "==",Left:LiteralExpression otherValue,Right:NameExpression otherColumn} &&
            SqlSemanticValidator.SignatureEquals(column,otherColumn) && SqlSemanticValidator.SignatureEquals(value,otherValue);
    }

    private bool PartialIndexImplied(string sql, SqlExpression? predicate,SelectPlan plan,int source)
    {
        // where.c/expr.c walk the existing predicates. Rebuilding recursive
        // yield iterators, arrays, closures and signatures for every candidate
        // was a substantial preparation allocation even for unrelated indexes.
        return Required(ParsedExpression(sql));
        bool Required(SqlExpression expression)
        {
            if(expression is BinaryExpression {Operator:"AND"} and)return Required(and.Left)&&Required(and.Right);
            if(expression is BinaryExpression {Operator:"OR"} or)return Required(or.Left)||Required(or.Right);
            return !HasCollate(expression) && Matches(predicate,expression);
        }
        bool Matches(SqlExpression? term,SqlExpression required)
        {
            if(term is BinaryExpression {Operator:"AND"} and)return Matches(and.Left,required)||Matches(and.Right,required);
            if(term is BinaryExpression {Operator:"OR"} or)return Matches(or.Left,required)&&Matches(or.Right,required);
            if(term is null || !LocalExpression(term,plan,source) || HasCollate(term))return false;
            if(SamePartialIndexTerm(required,term))return true;
            if(!_queryPlannerStability && BoundPartialIndexTerm(required,term,plan))return true;
            // exprImpliesNotNull: ordinary comparisons cannot be true with
            // a NULL operand. IS/IS NOT and arbitrary expression inversion
            // deliberately do not establish this column-level proof.
            var nonnull=required switch
            {
                UnaryExpression {Operator:"NOTNULL",Operand:NameExpression n}=>n,
                BinaryExpression {Operator:"IS NOT",Left:NameExpression n,Right:LiteralExpression {Value.Type:StorageClass.Null}}=>n,
                _=>null
            };
            return nonnull is not null && term is BinaryExpression {Operator:"=" or "==" or "!=" or "<>" or "<" or "<=" or ">" or ">="} comparison &&
                (SameColumn(comparison.Left,nonnull)||SameColumn(comparison.Right,nonnull));
        }
        static bool SameColumn(SqlExpression operand,NameExpression column)=>operand is NameExpression n && SchemaNames.Equal(n.Parts[^1],column.Parts[^1]);
    }
    private bool BoundPartialIndexTerm(SqlExpression required,SqlExpression term,SelectPlan plan)
    {
        // exprCompareVariable proves a literal using the bound SQL value,
        // without column affinity or text-to-number coercion. Register the
        // dependency even before a value is available so the first Bind and
        // later Reset/Bind executions cannot reuse an ineligible partial path.
        if(term is ParameterExpression parameter && required is LiteralExpression or
            UnaryExpression {Operator:"+" or "-",Operand:LiteralExpression})
        {
            plan.BindingSensitive=true;
            return _planningBindings is { } bindings && (uint)(parameter.Index-1)<(uint)bindings.Length &&
                SqlValue.Compare(bindings[parameter.Index-1],ExpressionRuntime.Evaluate(this,required,null,[]))==0;
        }
        if(required is not BinaryExpression expected || term is not BinaryExpression actual ||
            expected.Operator!=actual.Operator)return false;
        if(SqlSemanticValidator.SignatureEquals(expected.Left,actual.Left) &&
            BoundPartialIndexTerm(expected.Right,actual.Right,plan))return true;
        if(SqlSemanticValidator.SignatureEquals(expected.Right,actual.Right) &&
            BoundPartialIndexTerm(expected.Left,actual.Left,plan))return true;
        // As with the literal proof, only commute a column/value equality.
        // Different column collations do not have interchangeable precedence.
        return expected is {Operator:"=" or "==",Left:NameExpression column} &&
            actual.Right is NameExpression other && SqlSemanticValidator.SignatureEquals(column,other) &&
            BoundPartialIndexTerm(expected.Right,actual.Left,plan);
    }
    private static IEnumerable<SqlExpression> QueryExpressions(SelectPlan plan)
    {
        foreach(var column in plan.Columns)yield return column;
        foreach(var group in plan.GroupBy)yield return group;
        foreach(var order in plan.Order)yield return order.Expression;
        if(plan.Where is not null)yield return plan.Where;
        if(plan.Having is not null)yield return plan.Having;
        foreach(var source in plan.Sources)if(source.On is not null)yield return source.On;
    }
    private bool Covered(SqlExpression e, SelectPlan plan, int source, QueryAccess path)
    {
        if (e is NameExpression n && QuerySource(n,plan)==source)
        { int column=n.ColumnIn(path.Table!.Table); return column<0 || column==path.Table.Table.RowidAlias || path.IndexColumns.Contains(column); }
        if (e is SubqueryExpression or ExistsExpression or InExpression { Query:not null }) return false;
        return QueryChildren(e).All(child=>Covered(child,plan,source,path));
    }

    private List<SqlRow> AccessRows(QueryAccess path, SqlValue[] bindings, SqlRow? context, SqlRow? outer,int maximumRows=0,SqlExpression? earlyFilter=null)
        => AccessIterator(path,bindings,context,outer,maximumRows,earlyFilter).ToList();

    private IEnumerable<SqlRow> AccessIterator(QueryAccess path, SqlValue[] bindings, SqlRow? context, SqlRow? outer,int maximumRows=0,SqlExpression? earlyFilter=null,bool transient=false,bool reverseIndex=false)
    {
        // Select the source once. Virtual/derived rows need no physical cursor
        // state-machine hop for every row; this also isolates them from changes
        // to the table/index iterator's reverse and duplicate-seek states.
        if(path.Virtual is not null)return VirtualIterator(path.Table!,path.Source.Alias,outer,path.Virtual,bindings,context,transient);
        if(path.Alternatives is not null)return AlternativeAccessIterator(path,bindings,context,outer,transient);
        if(path.Automatic is not null && path.CachedAutomatic)return CorrelatedAutomaticIterator(path,bindings,context,outer);
        if(path.Alternatives is null && (path.Table is null || path.Table.View is not null))return SourceIterator(path.Source,bindings,outer);
        var live=HasCustomFunctions?new LiveRowRead(this,path.Table!,path):null;
        IEnumerable<SqlRow> input;
        if(path.SplitNullOrder)
            input=NullOrderedAccessIterator(path,bindings,context,outer,transient,reverseIndex,live);
        else if(reverseIndex && path.Index is null && path.Equality.Length==0 && !path.Table!.Table.WithoutRowid)
            input=ReverseTableAccessIterator(path,bindings,context,outer,maximumRows,earlyFilter,transient,live);
        else if(path.RowidSet is { } keys)input=SortedSetAccessIterator(path,keys,outer,transient);
        else if(path is {Index:null,SkipColumns:0,Table.Table.WithoutRowid:false,Equality:[{Query:null,Values.Length:1}]})
            input=PointAccessIterator(path,bindings,context,outer,transient);
        else if(transient && !reverseIndex && maximumRows==0 && earlyFilter is null && ScalarCoveringAccess(path))
            input=CoveringAccessIterator(path,bindings,context,outer,live);
        else input=PhysicalAccessIterator(path,bindings,context,outer,maximumRows,earlyFilter,transient,reverseIndex,live);
        return live is null?input:LiveAccessIterator(input,live);
    }
    // Keep reverse table scan state out of the common forward/index iterator.
    // The access descriptor still supplies SQLite's affinity and bound rules.
    private IEnumerable<SqlRow> ReverseTableAccessIterator(QueryAccess path,SqlValue[] bindings,SqlRow? context,SqlRow? outer,int maximumRows,SqlExpression? earlyFilter,bool transient,LiveRowRead? live)
    {
        var resolved=path.Table!;var table=resolved.Table;var tree=resolved.Schema.Tree;MarkSchemaRead(resolved.Schema);var encoding=tree.Encoding;
        var execution=QueryContext;var frame=path.Dependent && execution is not null?execution.RentAccess(path):null;
        try
        {
            SqlRow? metadata=null;
            SqlValue Value(QueryConstraint term)
            {
                var affinity=term.KeyAffinity;
                if(affinity is null)
                {
                    affinity=ExpressionRuntime.AffinityOf(term.Key,metadata??=SqlRow.Single(table,0,[],path.Source.Alias,context))??Affinity.Blob;
                    if(affinity is Affinity.Integer or Affinity.Real)affinity=Affinity.Numeric;
                }
                return (term.BoundValue is { } bound && context is not null?bound.Evaluate(context,bindings):ExpressionRuntime.Evaluate(this,term.Values[0],context,bindings)).ApplyAffinity(affinity.Value);
            }
            SqlValue? lower=path.Lower is null?null:Value(path.Lower),upper=path.Upper is null?null:Value(path.Upper);
            if(lower is {Type:StorageClass.Null} || upper is {Type:StorageClass.Null})yield break;
            var reusable=transient?SqlRow.Single(table,0,frame is null?new SqlValue[table.Columns.Count]:frame.Values??=new SqlValue[table.Columns.Count],path.Source.Alias,outer):null;
            var cursor=frame?.TableCursor??tree.CreateReadCursor(table.RootPage);
            bool found=upper is {Type:StorageClass.Integer or StorageClass.Real} end?cursor.SeekPosition(end.ToInteger()):cursor.LastPosition();
            if(!found)found=cursor.LastPosition();if(!found)yield break;
            long bookmark=0;int emitted=0;
            do
            {
                var record=cursor.CurrentRecord(out long id);var key=SqlValue.FromInteger(id);bookmark=id;
                if(upper is { } hi && (SqlValue.Compare(key,hi)>0 || path.Upper!.Operator=="<" && SqlValue.Compare(key,hi)==0))continue;
                if(lower is { } lo && (SqlValue.Compare(key,lo)<0 || path.Lower!.Operator==">" && SqlValue.Compare(key,lo)==0))break;
                Tick();var cells=DecodeAccessRow(path,record,id,encoding,reusable?.Values);
                var row=reusable??SqlRow.Single(table,id,cells,path.Source.Alias,outer);
                if(reusable is not null){reusable.Parts[0].RowId=id;if(!ReferenceEquals(cells,reusable.Values))cells.CopyTo(reusable.Values,0);}
                live?.Activate(row.Parts[0]);
                if(earlyFilter is not null && ExpressionRuntime.Truth(ExpressionRuntime.Evaluate(this,earlyFilter,row,bindings))!=true)continue;
                yield return row;if(maximumRows>0 && ++emitted>=maximumRows)yield break;
            }while(cursor.PreviousBefore(bookmark));
        }
        finally{if(frame is not null)execution!.ReturnAccess(path,frame);}
    }
    private IEnumerable<SqlRow> PhysicalAccessIterator(QueryAccess path, SqlValue[] bindings, SqlRow? context, SqlRow? outer,int maximumRows,SqlExpression? earlyFilter,bool transient,bool reverseIndex,LiveRowRead? live)
    {
        var resolved = path.Table!; var table = resolved.Table; var tree = resolved.Schema.Tree; MarkSchemaRead(resolved.Schema);var encoding=tree.Encoding;
        var execution=QueryContext;
        var frame=path.Dependent && execution is not null?execution.RentAccess(path):null;
        try
        {
        SqlRow? metadata=null;
        var reusable=transient?frame?.Row(path,outer)??SqlRow.Single(table,0,new SqlValue[path.ValueCount],path.Source.Alias,outer):null;
        SqlRow Row(long id,SqlValue[] cells,SqlValue[]? key=null)
        {
            var row=reusable??SqlRow.Single(table,id,cells,path.Source.Alias,outer);
            if(reusable is not null)
            {reusable.Parts[0].RowId=id;if(!ReferenceEquals(cells,reusable.Values))cells.CopyTo(reusable.Values,0);}
            live?.Activate(row.Parts[0],key);return row;
        }
        Affinity KeyAffinity(QueryConstraint term)
        {
            if(term.KeyAffinity is { } affinity)return affinity;
            affinity=ExpressionRuntime.AffinityOf(term.Key,metadata??=SqlRow.Single(table,0,[],path.Source.Alias,context))??Affinity.Blob;
            return affinity is Affinity.Integer or Affinity.Real?Affinity.Numeric:affinity;
        }
        SqlValue Value(QueryConstraint term, SqlExpression e) => (term.BoundValue is { } bound && context is not null?
            bound.Evaluate(context,bindings):ExpressionRuntime.Evaluate(this,e,context,bindings)).ApplyAffinity(KeyAffinity(term));
        var inEarlyOut=CreateInEarlyOut(path);
        IEnumerable<SqlValue[]> prefixes;
        IEnumerable<SqlValue[]> SkipPrefixes()
        {
            var skip=tree.CreateIndexReadCursor(path.Index!.RootPage,path.Fields);
            SqlValue[] start=[];
            if(path.SkipPrefixConstraints is { } fixedTerms)
            {
                start=new SqlValue[fixedTerms.Length];
                for(int i=0;i<start.Length;i++)
                {
                    var term=fixedTerms[i];start[i]=Value(term,term.Values[0]);
                    if(start[i].Type==StorageClass.Null && term.Operator!="IS")yield break;
                }
            }
            if(skip.Seek(start))do
            {
                var key=RecordCodec.Decode(skip.CurrentRecord(),encoding)[..path.SkipColumns];
                for(int i=0;i<start.Length;i++)
                    if(SqlValue.Compare(key[i],start[i],path.Fields[i].Collation,encoding)!=0)yield break;
                yield return key;
                if(!skip.Seek(key,afterPrefix:true))break;
            }while(true);
        }
        IEnumerable<SqlValue[]> ExpandPrefixes(IEnumerable<SqlValue[]> prior,QueryConstraint term)
        {
            if(term.Query is null && term.Values.Length==1)
            {
                var value=Value(term,term.Values[0]);if(value.Type==StorageClass.Null && term.Operator!="IS")yield break;
                foreach(var prefix in prior)yield return [..prefix,value];yield break;
            }
            // sqlite3FindInIndex(IN_INDEX_LOOP) may iterate an existing RHS
            // key only if that key is unique under the comparison rules.
            // NULLs never probe an equality path. Numeric rowid probes keep
            // ascending key order even when the RHS index is descending.
            if(term.Query is { } directQuery && SqlSemanticValidator.TryGetQuery(directQuery,out var directPlan) &&
                FindInIndex(directPlan!,KeyAffinity(term),term.Collation,unique:true) is { } direct)
            {
                foreach(var prefix in prior)
                    foreach(var value in ReadInIndex(direct,ascending:path.Rowid))yield return [..prefix,value];
                yield break;
            }
            IEnumerable<SqlValue> Values()
            {
                if(term.Query is { } query && SqlSemanticValidator.TryGetQuery(query,out var plan))
                {
                    var affinity=KeyAffinity(term);
                    foreach(var row in InSourceRows(query,plan!,bindings,context))yield return row[0].ApplyAffinity(affinity is Affinity.Real or Affinity.Integer?Affinity.Numeric:affinity);
                }
                else foreach(var expression in term.Values)yield return Value(term,expression);
            }
            foreach(var prefix in prior)
            {
                using var seen=new EphemeralKeySet([term.Collation],QueryMemoryBytes,Options.Vfs,QuerySpillReporter);
                // expr.c evaluates a scalar subquery in an IN-key input
                // before publishing any loop result, even if an earlier key
                // would already match. Preserve that callback/error boundary
                // when the uncorrelated subquery can drive an index seek.
                bool materialize=path.Rowid;
                if(!materialize)foreach(var expression in term.Values)
                    if(expression is SubqueryExpression){materialize=true;break;}
                foreach(var value in Values())
                    if(!(value.Type==StorageClass.Null && term.Operator!="IS") && seen.Add([value]) && !materialize)
                    {
                        inEarlyOut?.Begin(prefix.Length);
                        yield return [..prefix,value];
                        if(inEarlyOut is not null && !inEarlyOut.MayMatch(prefix))break;
                    }
                // Native rowid IN probes enumerate the materialized integer
                // set in key order, after evaluating all RHS values.
                if(materialize)foreach(var key in seen.Read(ordered:true))yield return [..prefix,key[0]];
            }
        }
        bool scalarPrefix=path.SkipColumns==0;
        foreach(var term in path.Equality)if(term.Query is not null || term.Values.Length!=1){scalarPrefix=false;break;}
        if(path.OrderedPrefixes)prefixes=OrderedIndexPrefixes(path,bindings,context,reverseIndex);
        else if(scalarPrefix)
        {
            if(path.Equality.Length==0)prefixes=EmptyQueryPrefixes;
            else
            {
                var key=frame?.Prefix??new SqlValue[path.Equality.Length];
                for(int i=0;i<key.Length;i++)
                {var term=path.Equality[i];key[i]=Value(term,term.Values[0]);if(key[i].Type==StorageClass.Null && term.Operator!="IS")yield break;}
                prefixes=frame?.Prefixes??[key];
            }
        }
        else
        {
            prefixes=path.SkipColumns==0?EmptyQueryPrefixes:SkipPrefixes();
            if(Array.Exists(path.Equality,term=>term.EnforcedTerm is InExpression {Operand:RowExpression}))
                prefixes=VectorInPrefixes(path,prefixes,bindings,context);
            else foreach(var term in path.Equality)prefixes=ExpandPrefixes(prefixes,term);
        }
        SqlValue? lower = path.Lower is null ? null : Value(path.Lower,path.Lower.Values[0]);
        SqlValue? upper = path.Upper is null ? null : Value(path.Upper,path.Upper.Values[0]);
        SqlValue[]? lowerVector=path.VectorBounds?.Lower is { } lowerTerms?VectorBoundValues(lowerTerms,lower!.Value,bindings,context):null;
        SqlValue[]? upperVector=path.VectorBounds?.Upper is { } upperTerms?VectorBoundValues(upperTerms,upper!.Value,bindings,context):null;
        int emitted=0;
        if (lower is { Type:StorageClass.Null } || upper is { Type:StorageClass.Null }) yield break;
        if (path.Index is null)
        {
            foreach (var prefix in prefixes)
            {
                if (prefix.Length != 0)
                {
                    SqlValue key = prefix[0].ApplyAffinity(Affinity.Numeric);
                    if (key.Type is not (StorageClass.Integer or StorageClass.Real) || SqlValue.Compare(key,SqlValue.FromInteger(key.ToInteger()))!=0) continue;
                    long rowid=key.ToInteger();
                    if(tree.TryBorrowTableRecord(table.RootPage,rowid,out var record))
                        yield return Row(rowid,DecodeAccessRow(path,record,rowid,encoding,reusable?.Values));
                    continue;
                }
                var cursor = frame?.TableCursor??tree.CreateReadCursor(table.RootPage);
                long start = lower is { Type:StorageClass.Integer or StorageClass.Real } l ? l.ToInteger() : long.MinValue;
                if (!cursor.SeekPosition(start)) continue;
                long bookmark=0;
                do
                {
                    var record = cursor.CurrentRecord(out long rowid); var key = SqlValue.FromInteger(rowid);
                    bookmark=rowid;
                    if (upper is { } hi && (SqlValue.Compare(key,hi)>0 || path.Upper!.Operator=="<" && SqlValue.Compare(key,hi)==0)) break;
                    if (lower is { } lo && (SqlValue.Compare(key,lo)<0 || path.Lower!.Operator==">" && SqlValue.Compare(key,lo)==0)) continue;
                    Tick(); var row=Row(rowid,DecodeAccessRow(path,record,rowid,encoding,reusable?.Values));
                    if(earlyFilter is not null && ExpressionRuntime.Truth(ExpressionRuntime.Evaluate(this,earlyFilter,row,bindings))!=true)continue;
                    yield return row;if(maximumRows>0 && ++emitted>=maximumRows) yield break;
                } while (cursor.NextAfter(bookmark));
            }
            yield break;
        }
        // Index cells are copied into owned logical rows before yielding. The
        // cursor's decode scratch can therefore be reused across entries.
        SqlValue[]? indexCells=table.WithoutRowid?null:frame?.IndexCells??new SqlValue[path.Fields.Length];
        var indexRow=path.IndexPredicate is null?null:SqlRow.Single(table,0,indexCells!,path.Source.Alias);
        var indexCursor=frame?.IndexCursor;
        int distinctPrefix=path.DistinctPrefix;
        int bookmarkColumns=table.WithoutRowid && path.Index.PrimaryKey?table.PrimaryKey!.Columns.Count:path.Fields.Length;
        foreach (var prefix in prefixes)
        {
            bool singleKey=UniqueIndexPrefix(path,prefix);
            bool descending = prefix.Length < path.Fields.Length && path.Fields[prefix.Length].Descending;
            if(reverseIndex)descending=!descending;
            // Like SQLite's two-pass LIKE loop, retain the text-prefix seek
            // and also visit BLOBs. BLOB values use binary ordering even for a
            // NOCASE index, so their LIKE matches require a separate range.
            bool blobPasses=path.Lower?.LikeBlobs==true || path.Upper?.LikeBlobs==true;
            for(int pass=0;pass<(blobPasses?2:1);pass++)
            {
            bool blobs=blobPasses && pass==(descending?0:1);
            SqlValue? lo=blobs && (path.Lower?.LikeBlobs==true || lower is null || lower.Value.Type!=StorageClass.Blob)?SqlValue.FromBlob([]):lower,hi=blobs && path.Upper?.LikeBlobs==true?null:upper;
            SqlValue? first = descending ? hi : lo, last = descending ? lo : hi;
            QueryConstraint? firstTerm = descending?path.Upper:path.Lower;if(blobs && firstTerm?.LikeBlobs==true)firstTerm=null;
            QueryConstraint? lastTerm = descending?path.Lower:path.Upper;if(blobs && lastTerm?.LikeBlobs==true)lastTerm=null;
            SqlValue[]? firstVector=descending?upperVector:lowerVector,lastVector=descending?lowerVector:upperVector;
            SqlValue[] seek = firstVector is not null?[..prefix,..firstVector]:first is { } beginning ? [..prefix,beginning] : prefix;
            bool skipNulls=path.SkipInitialNulls && first is null;
            if(skipNulls)seek=[..prefix,SqlValue.Null];
            var cursor = indexCursor??=tree.CreateIndexReadCursor(path.Index.RootPage,path.Fields);
            // OP_SeekGT/SeekLT skips the entire equal prefix for an exclusive
            // start, instead of testing that same bound on every result row.
            if (!(reverseIndex?cursor.SeekReverse(seek,beforePrefix:skipNulls || firstTerm?.Operator is "<" or ">"):
                cursor.Seek(seek,afterPrefix:skipNulls || firstTerm?.Operator is "<" or ">"))) continue;
            SqlValue[]? bookmark=null;
            do
            {
                SqlValue[] record;
                if(indexCells is null)record=RecordCodec.Decode(cursor.CurrentRecord(),encoding);
                else
                {
                    int count=RecordCodec.DecodeIndexInto(cursor.CurrentRecord(),indexCells,encoding);
                    if(count!=indexCells.Length)throw new EngineException(ResultCode.Corrupt,"Invalid index record width.");
                    record=indexCells;
                }
                bookmark=record;
                // The decoded cells already contain the prefix. Comparing
                // them avoids parsing the same record header/payload twice.
                bool matches=true;
                for(int i=0;i<prefix.Length;i++)if(SqlValue.Compare(record[i],prefix[i],path.Fields[i].Collation,ConnectionEncoding)!=0)
                {
                    // This actual entry proves the equal leading fields even
                    // when a later field misses. Reuse that positive evidence
                    // before considering a separate shorter-prefix probe.
                    if(inEarlyOut is not null)inEarlyOut.SeekHit=Math.Max(inEarlyOut.SeekHit,i);
                    matches=false;break;
                }
                if(!matches)break;
                if(inEarlyOut is not null)inEarlyOut.SeekHit=prefix.Length;
                if((first is not null || last is not null) && record[prefix.Length].Type==StorageClass.Null)continue;
                if (last is { } ending)
                {
                    int compared = lastVector is not null?CompareVectorBound(record,prefix.Length,lastVector,path.Fields):
                        SqlValue.Compare(record[prefix.Length],ending,path.Fields[prefix.Length].Collation,ConnectionEncoding);
                    compared *= descending ? -1 : 1;
                    if (compared>0 || compared==0 && lastTerm?.Operator is "<" or ">") break;
                }
                Tick();
                if(path.IndexPredicate is { } indexPredicate && ExpressionRuntime.Truth(indexPredicate.Evaluate(indexRow!,bindings))!=true)continue;
                long rowid = table.WithoutRowid?0:record[^1].ToInteger(); SqlValue[] values;
                if(table.WithoutRowid && path.Index.PrimaryKey)values=DecodeRowWithExpressions(table,record,0);
                else if (path.Covering)
                {
                    values = reusable?.Values??new SqlValue[path.ValueCount];
                    for (int i=0;i<path.IndexColumns.Length;i++) if (path.IndexColumns[i]>=0) values[path.IndexColumns[i]]=record[i];
                    if(path.RequiredColumns is null)
                    {for(int i=0;i<table.Columns.Count;i++)if(table.Columns[i].Affinity==Affinity.Real && values[i].Type==StorageClass.Integer)values[i]=SqlValue.FromReal(values[i].Integer);}
                    else foreach(int i in path.RealColumns)if(values[i].Type==StorageClass.Integer)values[i]=SqlValue.FromReal(values[i].Integer);
                    CopyIndexExpressions(path,record,values);
                }
                else
                {
                    if(table.WithoutRowid)
                    {
                        var key=table.PrimaryKey!.Columns.Select(pk=>record[Array.IndexOf(path.IndexColumns,table.RequireColumn(pk.ColumnName!))]).ToArray();
                        var payload=tree.SeekIndex(table.RootPage,key,TableFields(table));
                        // wherecode.c's WITHOUT ROWID lookup uses OP_NotFound
                        // to advance a dangling secondary entry. Mutation
                        // conflict checks independently require a real target.
                        if(payload is null)continue;
                        values=DecodeAccessRow(path,payload,rowid,encoding,reusable?.Values);
                    }
                    else
                    {
                        if(!tree.TryBorrowTableRecord(table.RootPage,rowid,out var payload))throw new EngineException(ResultCode.Corrupt,"Index entry has no table row.");
                        values=DecodeAccessRow(path,payload,rowid,encoding,reusable?.Values);
                    }
                }
                yield return Row(rowid,values,record);
                if(singleKey)break;
            } while (distinctPrefix>0?(reverseIndex?cursor.SeekReverse(bookmark.AsSpan(0,distinctPrefix),beforePrefix:true):cursor.Seek(bookmark.AsSpan(0,distinctPrefix),afterPrefix:true)):cursor.IsCurrent?(reverseIndex?cursor.Previous():cursor.Next()):
                reverseIndex?cursor.SeekReverse(bookmark.AsSpan(0,bookmarkColumns),beforePrefix:true):cursor.Seek(bookmark.AsSpan(0,bookmarkColumns),afterPrefix:true));
            }
        }
        yield break;
        }
        finally {if(frame is not null)execution!.ReturnAccess(path,frame);}
    }
}
