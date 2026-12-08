using PumaDB.Core;
using PumaDB.Schema;
using PumaDB.Storage;
using PumaDB.Sql;
using PumaDB.Values;
using PumaDB.Vm;

namespace PumaDB.Api;

public sealed partial class Database
{
    internal sealed class QueryExecution(Database db) : IDisposable
    {
        internal sealed class ScalarResult {internal bool HasFirst,HasExists;internal SqlValue[]? First,Exists;}
        internal readonly Dictionary<InExpression,ExpressionRuntime.IInSet> InSets=new(ReferenceEqualityComparer.Instance);
        internal readonly Dictionary<SubqueryExpression,EphemeralRowStore> InSources=new(ReferenceEqualityComparer.Instance);
        internal readonly Dictionary<SelectPlan,ScalarResult> ScalarResults=new(ReferenceEqualityComparer.Instance);
        internal readonly Dictionary<(CommonTable, SqlRow?), EphemeralRowStore> Materialized = [];
        internal readonly Dictionary<CommonTable, List<SqlValue[]>> RecursiveRows = [];
        internal Dictionary<QueryAccess,EphemeralLookup>? CorrelatedIndexes;
        private readonly Dictionary<SelectPlan,Stack<ProjectionProgram>> _projections=new(ReferenceEqualityComparer.Instance);
        private Dictionary<QueryAccess,Stack<QueryAccessFrame>>? _accessFrames;
        private Dictionary<VirtualQueryPlan,Stack<VirtualCursorFrame>>? _virtualFrames;
        internal VirtualCursorFrame RentVirtual(VirtualQueryPlan plan,VirtualTable table)
        {
            _virtualFrames??=new(ReferenceEqualityComparer.Instance);
            if(!_virtualFrames.TryGetValue(plan,out var free))_virtualFrames.Add(plan,free=new());
            return free.TryPop(out var frame)?frame:new(plan,table);
        }
        internal void ReturnVirtual(VirtualQueryPlan plan,VirtualCursorFrame frame){frame.Clear();_virtualFrames![plan].Push(frame);}
        internal QueryAccessFrame RentAccess(QueryAccess path)
        {
            _accessFrames??=new(ReferenceEqualityComparer.Instance);
            if(!_accessFrames.TryGetValue(path,out var free))_accessFrames.Add(path,free=new());
            return free.TryPop(out var frame)?frame:new(path);
        }
        internal void ReturnAccess(QueryAccess path,QueryAccessFrame frame){frame.Clear();_accessFrames![path].Push(frame);}
        internal ProjectionProgram? RentProjection(SelectPlan plan,TableDefinition table)
        {
            if(!plan.ProjectionPrepared){plan.ProjectionTemplate=ProjectionProgram.TryCreate(plan.Columns,table,database:db);plan.ProjectionPrepared=true;}
            if(plan.ProjectionTemplate is null)return null;
            if(!_projections.TryGetValue(plan,out var free))_projections.Add(plan,free=new());
            return free.TryPop(out var program)?program:plan.ProjectionTemplate.CloneRegisters();
        }
        internal void ReturnProjection(SelectPlan plan,ProjectionProgram program){program.Clear();_projections[plan].Push(program);}
        public void Dispose(){try{foreach(var store in Materialized.Values){db.Count(StatementStatus.SpillBytes,store.SpillBytes);store.Dispose();}foreach(var store in InSources.Values){db.Count(StatementStatus.SpillBytes,store.SpillBytes);store.Dispose();}foreach(var set in InSets.Values)set.Dispose();if(CorrelatedIndexes is not null)foreach(var index in CorrelatedIndexes.Values){db.Count(StatementStatus.SpillBytes,index.SpillBytes);index.Dispose();}}finally{if(_virtualFrames is not null){foreach(var free in _virtualFrames.Values)foreach(var frame in free)frame.Dispose();_virtualFrames.Clear();}Materialized.Clear();RecursiveRows.Clear();CorrelatedIndexes?.Clear();_projections.Clear();_accessFrames?.Clear();ScalarResults.Clear();InSets.Clear();InSources.Clear();}}
    }
    internal QueryExecution? QueryContext;
    internal IEnumerable<SqlValue[]> InSourceRows(SubqueryExpression expression,SelectPlan plan,SqlValue[] bindings,SqlRow? outer)
    {
        if(plan.CorrelationDepth!=0 || QueryContext is null)return QueryIterator(plan,bindings,outer);
        if(!QueryContext.InSources.TryGetValue(expression,out var rows))
        {
            rows=new(QueryMemoryBytes,Options.Vfs);QueryContext.InSources.Add(expression,rows);
            foreach(var row in QueryIterator(plan,bindings,outer))rows.Add(row);
        }
        return rows;
    }

    private TableDefinition SourceTable(SelectSource source) => source.ResultTable ?? (source.Resolved??ResolveTable(source.Name)).Table;
    private List<SqlRow> SourceRows(SelectSource source,SqlValue[] bindings,SqlRow? outer)=>SourceIterator(source,bindings,outer).ToList();
    internal IEnumerable<SqlValue[]> QueryIterator(SelectPlan query,SqlValue[] bindings,SqlRow? outer=null)
    {
        bool owner=QueryContext is null;QueryContext??=new(this);
        try{foreach(var row in CanStreamQuery(query)?StreamQuery(query,bindings,outer):StreamCompound(query,bindings,outer))yield return row;}
        finally{if(owner){QueryContext.Dispose();QueryContext=null;}}
    }
    private IEnumerable<SqlRow> SourceIterator(SelectSource source,SqlValue[] bindings,SqlRow? outer)
    {
        IEnumerable<SqlValue[]> values;
        if(source.CommonTable is { } cte)
        {
            var execution=QueryContext??throw new EngineException(ResultCode.Internal,"Missing query execution scope.");
            if(execution.RecursiveRows.TryGetValue(cte,out var recursive))values=recursive;
            else if(!cte.ShareMaterialization && cte.Materialized!=true && (cte.Materialized==false || cte.Uses<=1))
                values=cte.Recursive?RecursiveRows(cte,bindings,outer):QueryIterator(cte.Query,bindings,outer);
            else
            {
                // select.c emits OP_Once for a noncorrelated definition, even
                // when its consumer is a correlated scalar subquery.
                var key=(cte,cte.Query.CorrelationDepth==0?null:outer);
                if(!execution.Materialized.TryGetValue(key,out var store))
                {
                    store=new(QueryMemoryBytes,Options.Vfs);execution.Materialized.Add(key,store);
                    foreach(var row in cte.Recursive?RecursiveRows(cte,bindings,outer):QueryIterator(cte.Query,bindings,outer))store.Add(row);
                }
                values=store;
            }
        }
        else if(source.Query is not null)values=QueryIterator(source.Query,bindings,outer);
        else
        {
            var resolved=source.Resolved??ResolveTable(source.Name);MarkSchemaRead(resolved.Schema,virtualOnly:resolved.Virtual is not null);
            if(resolved.Virtual is not null){foreach(var row in VirtualIterator(resolved,source.Alias,outer))yield return row;yield break;}
            if(resolved.View is not null){foreach(var row in ReadRows(resolved,source.Alias,outer))yield return row;yield break;}
            var definition=resolved.Table;var tree=resolved.Schema.Tree;var encoding=tree.Encoding;
            if(definition.WithoutRowid)
            {var cursor=tree.CreateIndexReadCursor(definition.RootPage,TableFields(definition));if(cursor.Seek([]))do{Tick();yield return SqlRow.Single(definition,0,DecodeRow(definition,cursor.CurrentRecord(),0,encoding),source.Alias,outer);}while(cursor.Next());}
            else
            {var cursor=tree.CreateReadCursor(definition.RootPage);if(cursor.SeekPosition(long.MinValue))do{Tick();var record=cursor.CurrentRecord(out long id);yield return SqlRow.Single(definition,id,DecodeRow(definition,record,id,encoding),source.Alias,outer);}while(cursor.NextPosition());}
            yield break;
        }
        var table=SourceTable(source);long rowid=0;
        foreach(var valuesRow in values)yield return SqlRow.Single(table,++rowid,WithoutSubtypes(valuesRow),source.Alias,outer);
    }

    private static SqlValue[] WithoutSubtypes(SqlValue[] row)
    {
        SqlValue[]? copy=null;for(int i=0;i<row.Length;i++)if(row[i].Subtype!=0){copy??=(SqlValue[])row.Clone();copy[i]=row[i].WithoutSubtype();}return copy??row;
    }

    private IEnumerable<SqlValue[]> RecursiveRows(CommonTable cte, SqlValue[] bindings, SqlRow? outer)
    {
        SelectPlan query = cte.Query;var execution=QueryContext!;
        int firstRecursive = Array.FindIndex(query.Compounds, t => t.Query.Sources.Any(s => ReferenceEquals(s.CommonTable, cte)));
        if (firstRecursive < 0) throw new EngineException(ResultCode.Error, "circular reference: " + cte.Name);
        long limit = QueryLimit(query.Limit, -1, bindings, outer), offset = Math.Max(0, QueryLimit(query.Offset, 0, bindings, outer));
        long output=0;if(limit==0)yield break;
        var anchor = query with { Compounds = query.Compounds[..firstRecursive], Order = [], Limit = null, Offset = null };
        BuiltinCollation[] collations=ResultCollations(query);
        var orderColumns=query.Order.Select(o=>checked((int)((LiteralExpression)StripCollation(o.Expression)).Value.Integer-1)).ToArray();
        var fields=query.Order.Select((o,i)=>new KeyField(o.Expression is CollateExpression c?c.ResolvedCollation:collations[orderColumns[i]],o.Descending,o.NullsFirst is bool first && first==o.Descending)).ToArray();
        using var queue=new EphemeralQueue(fields,QueryMemoryBytes,Options.Vfs,QuerySpillReporter);
        using EphemeralKeySet? seen = query.Compounds[firstRecursive].Operator == "UNION" ? new(ResultCollations(query),QueryMemoryBytes,Options.Vfs,QuerySpillReporter) : null;
        // The recursive co-routine resumes the same registers for each queue
        // row. Do not reopen its projection/sort/distinct pipeline per yield.
        var steps=new ProjectionProgram?[query.Compounds.Length-firstRecursive];
        for(int i=0;i<steps.Length;i++)
        {
            var step=query.Compounds[firstRecursive+i].Query;
            if(step.Sources.Length!=1 || !ReferenceEquals(step.Sources[0].CommonTable,cte) || step.Compounds.Length!=0 || step.Values is not null || step.Distinct ||
                step.Order.Length!=0 || step.Limit is not null || step.Offset is not null || step.GroupBy.Length!=0 || step.Having is not null || QueryExpressions(step).Any(e=>!LocalExpression(e,step,0)))continue;
            var condition=AndExpression(step.Sources[0].On,step.Where)??new LiteralExpression(SqlValue.FromInteger(1));
            steps[i]=ProjectionProgram.TryCreate([condition,..step.Columns],cte.Table);steps[i]?.Start(bindings);
        }
        void Enqueue(SqlValue[] row)
        {
            if (seen is not null && !seen.Add(row)) return;
            queue.Enqueue(orderColumns.Length==0?[]:orderColumns.Select(i=>row[i]).ToArray(),row);
        }
        foreach (SqlValue[] row in QueryIterator(anchor, bindings, outer)) Enqueue(row);
        try
        {
            while(queue.Count!=0)
            {
                Tick();SqlValue[] current=queue.Dequeue();
                if(offset>0)offset--;else{yield return current;output++;}
                if(limit>=0 && output>=limit)yield break;
                for (int i = firstRecursive; i < query.Compounds.Length; i++)
                {
                    if(steps[i-firstRecursive] is { } registers)
                    {
                        current.AsSpan().CopyTo(registers.Columns);var result=registers.EvaluateValues();
                        if(ExpressionRuntime.Truth(result[0])==true)Enqueue(result[1..].ToArray());
                    }
                    else
                    {
                        execution.RecursiveRows[cte] = [current];
                        foreach (SqlValue[] row in QueryIterator(query.Compounds[i].Query, bindings, outer)) Enqueue(row);
                    }
                }
            }
        }
        finally { execution.RecursiveRows.Remove(cte);foreach(var registers in steps)registers?.Clear(); }
    }

    private BuiltinCollation[] ResultCollations(SelectPlan plan)
    {
        var result = new BuiltinCollation[plan.Columns.Length];
        var found = new bool[result.Length];
        foreach (SelectPlan term in new[] { plan }.Concat(plan.Compounds.Select(t => t.Query)))
        {
            var metadata = new SqlRow(term.Sources.Select(s => new RowPart(SourceTable(s), s.Alias, 0, [])).ToArray());
            for (int i = 0; i < result.Length; i++)
                if (!found[i] && ResultCollation(term.Columns[i], metadata) is { } collation) { result[i] = collation; found[i] = true; }
        }
        return result;
    }
    private static BuiltinCollation? ResultCollation(SqlExpression expression, SqlRow metadata) => expression switch
    {
        NameExpression n => metadata.GetCollation(n.Parts), CollateExpression c => c.ResolvedCollation,
        UnaryExpression u => ResultCollation(u.Operand, metadata), CastExpression c => ResultCollation(c.Operand, metadata), _ => null
    };
    private int CompareOutput(SqlValue[] a, SqlValue[] b, SelectPlan plan, BuiltinCollation[] collations)
    {
        for (int i = 0; i < plan.Order.Length; i++)
        {
            OrderTerm term = plan.Order[i]; SqlExpression expression = term.Expression is CollateExpression c ? c.Operand : term.Expression;
            int ordinal = expression is LiteralExpression { Value.Type: StorageClass.Integer } l ? checked((int)l.Value.Integer - 1) :
                expression is NameExpression n ? Array.FindIndex(plan.Names, name => SchemaNames.Equal(name, n.Parts[^1])) : -1;
            if ((uint)ordinal >= (uint)a.Length) throw new EngineException(ResultCode.Error, "ORDER BY term does not match result column");
            SqlValue x = a[ordinal], y = b[ordinal];
            BuiltinCollation collation = term.Expression is CollateExpression explicitCollation ? explicitCollation.ResolvedCollation : collations[ordinal];
            int compared = SqlValue.Compare(x, y, collation,ConnectionEncoding);
            if (term.Descending) compared = -compared;
            if (term.NullsFirst is bool first && x.Type != y.Type && (x.Type == StorageClass.Null || y.Type == StorageClass.Null))
                compared = x.Type == StorageClass.Null ? (first ? -1 : 1) : (first ? 1 : -1);
            if (compared != 0) return compared;
        }
        return 0;
    }
    internal long QueryLimit(SqlExpression? expression, long missing, SqlValue[] bindings, SqlRow? outer)
    {
        if (expression is null) return missing;
        SqlValue value = ExpressionRuntime.Evaluate(this, expression, outer, bindings).ApplyAffinity(Affinity.Numeric);
        if (value.Type == StorageClass.Integer) return value.Integer;
        if (value.Type == StorageClass.Real && value.Real >= long.MinValue && value.Real < 9223372036854775808d && value.Real == Math.Truncate(value.Real)) return (long)value.Real;
        throw new EngineException(ResultCode.Mismatch, "datatype mismatch");
    }
}
