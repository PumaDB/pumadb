using System.Runtime.CompilerServices;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Schema;
using PumaDB.Sql;

namespace PumaDB.Vm;

internal static partial class SqlSemanticValidator
{
    internal sealed record JoinColumn(SqlColumnSymbol Origin,SqlExpression Expression,
        Dictionary<string,string>? QualifiedSources=null);
    private static bool TryJoinColumn(SqlNameScope scope, string name, out SqlExpression expression)
    {
        expression = null!;
        if(scope.SemanticState?.JoinColumns is not { } columns || !columns.TryGetValue(name,out var joined))return false;
        expression=joined.Expression;return true;
    }
    private static bool TryJoinColumn(SqlNameScope scope,SqlColumnSymbol column,out SqlExpression expression)
    {
        expression=null!;
        if(scope.SemanticState?.JoinColumns is not { } columns || !columns.TryGetValue(column.Name,out var joined) ||
            !ReferenceEquals(column,joined.Origin))return false;
        expression=joined.Expression;return true;
    }

    internal sealed record JoinScopeLimit(SelectSource[] Sources,int Last,string Context);
    private static SqlNameScope JoinScope(SqlNameScope original,Dictionary<string,JoinColumn>? merged)
    {
        var scope=new SqlNameScope(original.Parent);scope.AddRange(original.Columns.ToArray());
        if(merged is not null)(scope.SemanticState??=new()).JoinColumns=new(merged,SchemaNames.Comparer);
        if(FindCommonScope(original) is { } common)(scope.SemanticState??=new()).Common=common;
        if(original.SemanticState?.Windows is { } windows)(scope.SemanticState??=new()).Windows=windows;
        return scope;
    }
    private static void CheckJoinName(SqlNameScope scope,ResolvedSqlName resolved)
    {
        for(int depth=0;depth<resolved.CorrelationDepth;depth++)scope=scope.Parent!;
        if(scope.SemanticState?.JoinLimit is not { } limit)return;
        string alias=resolved.Column.Binding is NameExpression binding?binding.Parts[^2]:resolved.Column.Alias??resolved.Column.Table;
        for(int i=limit.Last+1;i<limit.Sources.Length;i++)
            if(SchemaNames.Equal(alias,limit.Sources[i].Alias) || limit.Sources[i].NestedColumns is { } nested && nested.Any(c=>SchemaNames.Equal(alias,c.Alias??c.Table)))
                throw new EngineException(ResultCode.Error,limit.Context+" references tables to its right");
    }

    // select.c sqlite3ProcessJoin synthesizes USING equality predicates while
    // resolve.c hides duplicate output columns and coalesces FULL JOIN names.
    private static SelectPlan BindJoins(Database db, SelectPlan plan, SqlNameScope scope)
    {
        if(plan.Sources.Length==0)return plan;
        if(plan.Sources.Length==1 && plan.Sources[0] is {On:null,IndexHint:null,TableArguments:null,Natural:false,Using.Length:0})return plan;
        return BindJoinsCore(db,plan,scope);
    }
    private static SelectPlan BindJoinsCore(Database db, SelectPlan plan, SqlNameScope scope)
    {
        SelectSource[] sources = plan.Sources;
        Dictionary<string, JoinColumn>? merged = null;
        bool hasRight=sources.Any(s=>s.Join is "RIGHT" or "FULL");
        void SaveOn(int index)
        {
            var source=sources[index];if(source.On is null)return;
            var onScope=JoinScope(scope,merged);
            if(hasRight || source.Join is "LEFT" or "RIGHT" or "FULL")(onScope.SemanticState??=new()).JoinLimit=new(sources,index,"ON clause");
            if(ReferenceEquals(sources,plan.Sources))sources=(SelectSource[])sources.Clone();
            sources[index]=source with {OnScope=onScope};
        }
        for (int i = 0; i < sources.Length; i++)
        {
            SelectSource source = sources[i];
            if (source.IndexHint is { } hint)
            {
                if (source.ResultTable is not null) throw new EngineException(ResultCode.Error, "no such index: " + hint);
                var table = db.ResolveTable(source.Name);
                if (!table.Schema.Catalog.Indexes.Values.Any(index => SchemaNames.Equal(index.Name, hint) && SchemaNames.Equal(index.TableName, table.Table.Name)))
                    throw new EngineException(ResultCode.Error, "no such index: " + hint);
            }
            // Table-function arguments below become internal ON constraints;
            // they are not an explicit ON clause forbidden by NATURAL JOIN.
            if(source.Natural && (source.Using.Length!=0 || source.On is not null))
                throw new EngineException(ResultCode.Error,"a NATURAL join may not have an ON or USING clause");
            if(source.TableArguments is { } arguments)
            {
                // select.c/sqlite3SelectCheckOnClauses limits function inputs
                // at the next outer join. A function on the RHS of LEFT JOIN
                // may still depend on a later comma input, unlike an ON clause.
                var argumentScope=JoinScope(scope,merged);
                int last=-1;
                if(source.Join is "RIGHT" or "FULL" || sources.Skip(i+1).Any(s=>s.Join is "RIGHT" or "FULL"))last=i;
                else for(int j=i+1;j<sources.Length;j++)
                    if(sources[j].Join is "LEFT" or "RIGHT" or "FULL"){last=j-1;break;}
                if(last>=0)(argumentScope.SemanticState??=new()).JoinLimit=new(sources,last,"table-function argument");
                foreach(var argument in arguments)_=Expression(db,argument,argumentScope);
                var resolved=db.ResolveTable(source.Name);
                if(resolved.Virtual is null) throw new EngineException(ResultCode.Error,"'"+source.Name.Name+"' is not a function");
                var hidden=resolved.Table.Columns.Where(c=>c.VirtualHidden).ToArray();
                if(arguments.Length>hidden.Length) throw new EngineException(ResultCode.Error,"too many arguments on "+source.Name.Name+"() - max "+hidden.Length);
                SqlExpression? conditions=source.On;
                var argumentConditions=new SqlExpression[arguments.Length];
                for(int n=0;n<arguments.Length;n++)
                {SqlExpression equal=argumentConditions[n]=new BinaryExpression("=",new NameExpression([source.Alias,hidden[n].Name]),arguments[n]);conditions=conditions is null?equal:new BinaryExpression("AND",conditions,equal);}
                if(ReferenceEquals(sources,plan.Sources))sources=(SelectSource[])sources.Clone();
                sources[i]=source=source with {On=conditions,TableArgumentConditions=argumentConditions};
            }
            if (!source.Natural && source.Using.Length == 0) {SaveOn(i);continue;}
            if (i == 0) throw new EngineException(ResultCode.Error, "a JOIN clause is required before USING");
            TableDefinition right = source.ResultTable ?? db.ResolveTable(source.Name).Table;
            // Explicit USING can name a declared virtual hidden column. The
            // implicit rowid is not a declared column, and NATURAL omits both.
            bool OnLeft(SqlColumnSymbol column) => (!column.Hidden || !source.Natural && column.Ordinal>=0) && !column.QualifiedOnly &&
                sources.Take(i).Any(s => SchemaNames.Equal(s.Alias, column.Binding is NameExpression b?b.Parts[^2]:column.Alias ?? column.Table) || s.NestedColumns is { } nested && nested.Any(n=>SchemaNames.Equal(n.Alias??n.Table,column.Alias??column.Table)));
            string[] rightNames=source.NestedColumns is { } nestedColumns?nestedColumns.Where(c=>(!c.Hidden || !source.Natural && c.Ordinal>=0) && !c.QualifiedOnly).Select(c=>c.Name).ToArray():
                right.Columns.Where(c=>!source.Natural || !c.VirtualHidden).Select(c=>c.Name).ToArray();
            string[] names = source.Natural ? rightNames.Where(c => scope.Columns.Any(s => OnLeft(s) && SchemaNames.Equal(c, s.Name))).ToArray() : source.Using;
            SqlExpression? on = source.On;
            foreach (string name in names)
            {
                if(source.NestedColumns is { } rightColumns && rightColumns.Count(c=>!c.Hidden && !c.QualifiedOnly && SchemaNames.Equal(c.Name,name))>1)
                    throw new EngineException(ResultCode.Error,"ambiguous column name: "+name);
                var left = scope.Columns.FirstOrDefault(c => OnLeft(c) && SchemaNames.Equal(c.Name, name));
                if (left is null || !rightNames.Contains(name,SchemaNames.Comparer)) throw new EngineException(ResultCode.Error, "cannot join using column " + name + " - column not present in both tables");
                if (hasRight && scope.Columns.Any(c => !ReferenceEquals(c, left) && OnLeft(c) && SchemaNames.Equal(c.Name, name)))
                    throw new EngineException(ResultCode.Error, "ambiguous reference to " + name + " in USING()");
                merged ??= new(SchemaNames.Comparer);
                SqlExpression lhs = merged.TryGetValue(name, out var existing) ? existing.Expression : left.UnqualifiedBinding??left.Binding??new NameExpression([left.Alias ?? left.Table, left.Name]);
                var rightSymbol=source.NestedColumns?.FirstOrDefault(c=>!c.QualifiedOnly && SchemaNames.Equal(c.Name,name));
                SqlExpression rhs = rightSymbol?.UnqualifiedBinding??rightSymbol?.Binding??new NameExpression([source.Alias, name]);
                SqlExpression equality = new JoinEqualityExpression(lhs, rhs);
                on = on is null ? equality : new BinaryExpression("AND", on, equality);
                scope.QualifyOnly(source.Alias, name);
                if(source.NestedColumns is { } nested)foreach(var symbol in nested.Where(c=>SchemaNames.Equal(c.Name,name)))scope.QualifyOnly(symbol.Alias??symbol.Table,name);
                SqlExpression value = source.Join switch
                {
                    "RIGHT" => rhs, "FULL" => new CallExpression("coalesce", [lhs, rhs]) {JoinCoalesce=true}, _ => lhs
                };
                // A star expands every visible source column. Only the
                // USING representative is merged; unrelated names stay distinct.
                // Duplicate public qualifiers have private source aliases.
                // lookupName merges only the sources matching the requested
                // qualifier/schema, which can be a subset of this USING chain.
                // Retain join kinds only for that uncommon ambiguity path.
                var qualified=existing?.QualifiedSources;
                if(source.DisplayAlias is not null)
                {
                    qualified=qualified is null?new(SchemaNames.Comparer):new(qualified,SchemaNames.Comparer);
                    qualified[source.Alias]=source.Join;
                }
                merged[name]=new(left,value,qualified);
            }
            if (ReferenceEquals(sources, plan.Sources)) sources = (SelectSource[])sources.Clone();
            sources[i] = source with { On = on, Using = names };SaveOn(i);
        }
        if (merged is not null) (scope.SemanticState??=new()).JoinColumns=merged;
        return ReferenceEquals(sources, plan.Sources) ? plan : plan with { Sources = sources };
    }
}
