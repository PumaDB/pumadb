using PumaDB.Schema;
using PumaDB.Sql;
using PumaDB.Values;
using PumaDB.Vm;

namespace PumaDB.Api;

public sealed partial class Database
{
    internal readonly record struct IndexExpressionOutput(SqlExpression Expression,int Key,int Column);
    internal readonly record struct IndexConstantOutput(int Column,SqlValue Value);

    private void PrepareCoveringConstants(QueryAccess path,SelectPlan plan,bool[] required)
    {
        // where.c/wherePartIdxExpr supplies a missing column from an index's
        // membership equality. BINARY comparison and non-BLOB affinity make
        // the stored value unambiguous. Start with literal constants so this
        // proof never moves evaluation errors or callbacks into preparation.
        if(Array.Exists(plan.Sources,s=>s.Join is "RIGHT" or "FULL"))return;
        var table=path.Table!.Table;
        List<IndexConstantOutput>? outputs=null;
        Visit(ParsedExpression(path.Index!.WhereSql!));
        if(outputs is null)return;
        for(int column=0;column<required.Length;column++)
            if(required[column] && Array.IndexOf(path.IndexColumns,column)<0 &&
                !outputs.Exists(output=>output.Column==column))return;
        path.ConstantOutputs=outputs.ToArray();path.Covering=true;

        void Visit(SqlExpression expression)
        {
            if(expression is BinaryExpression {Operator:"AND"} and)
            {Visit(and.Left);Visit(and.Right);return;}
            if(expression is not BinaryExpression {Operator:"=" or "==" or "IS",Left:NameExpression name,Right:LiteralExpression value})return;
            int column=name.ColumnIn(table);
            if(column<0 || column==table.RowidAlias || !required[column] || Array.IndexOf(path.IndexColumns,column)>=0)return;
            var definition=table.Columns[column];
            if(definition.Affinity==Affinity.Blob || definition.ResolvedCollation!=BuiltinCollation.Binary ||
                definition.GeneratedSql is not null)return;
            (outputs??=[]).Add(new(column,value.Value.ApplyAffinity(definition.Affinity)));
        }
    }

    private void PrepareCoveringExpressions(QueryAccess path,SelectPlan plan,int source)
    {
        // where.c/whereIsCoveringIndex prunes a matching stored expression
        // before visiting its source columns. Keep the native conservative
        // boundary for nullable outer inputs and DISTINCT/window rows. Group
        // keys and aggregate operands bind before grouping, while the input
        // row still owns its stored expression cells (sqlite3IndexedExprLookup).
        if(plan.Distinct || HasQueryWindows(plan) || !CanStreamQuery(plan) ||
            Array.Exists(plan.Sources,s=>s.Join is "LEFT" or "RIGHT" or "FULL") ||
            path.Table!.Table.Columns.Any(c=>c.GeneratedSql is not null))return;
        List<IndexExpressionOutput>? outputs=null;
        foreach(var expression in QueryExpressions(plan))if(!Covered(expression))return;
        foreach(var expression in plan.OuterAggregates)if(!Covered(expression))return;
        if(outputs is null)return;
        path.ExpressionOutputs=outputs.ToArray();path.Covering=true;

        bool Covered(SqlExpression expression,bool subtypeArgument=false)
        {
            if(expression is NameExpression name)
            {
                if(name.Parts[^1]=="*" || QuerySource(name,plan)!=source)return true;
                int column=name.ColumnIn(path.Table.Table);
                return column<0 || column==path.Table.Table.RowidAlias || Array.IndexOf(path.IndexColumns,column)>=0;
            }
            if(expression is SubqueryExpression or ExistsExpression or InExpression {Query:not null} ||
                expression is CallExpression {AggregateOrder.Length:>0})return false;
            if(expression is not (LiteralExpression or ParameterExpression))
            {
                for(int i=0;i<path.Index!.Terms.Count;i++)
                {
                    var term=path.Index.Terms[i];
                    if(term.ColumnName is not null ||
                        !SameAggregateExpression(StripCollation(expression),StripCollation(ParsedExpression(term.ExpressionSql)),plan,matchOwner:false) ||
                        !LocalOrder(expression,path.Table,path.Source) ||
                        ExpressionRuntime.CollationOf(expression,null)!=term.ResolvedCollation ||
                        subtypeArgument && CanReturnIndexSubtype(expression))continue;
                    // sqlite3IndexedExprLookup loads the requested key into a
                    // register. Keep our logical row equally compact: unused
                    // index keys must not inflate every GROUP BY sorter record.
                    int column=path.Table.Table.Columns.Count;
                    if(outputs is not null)foreach(var output in outputs)
                    {
                        if(output.Key==i){column=output.Column;break;}
                        column=Math.Max(column,output.Column+1);
                    }
                    (outputs??=[]).Add(new(expression,i,column));return true;
                }
            }
            // A callback outside the stored expression can mutate/read its
            // source row. Keep its original table-backed execution.
            if(expression is CallExpression {Function:not null} or LikeExpression {VirtualFunction:not null})return false;
            foreach(var child in QueryChildren(expression))
                if(!Covered(child,subtypeArgument || expression is CallExpression call && IndexArgumentNeedsSubtype(call)))return false;
            return true;
        }
    }

    private static bool IndexArgumentNeedsSubtype(CallExpression call) => call.Function is { } function
        ? (function.Flags&FunctionFlags.Subtype)!=0
        // resolve.c marks arguments of SQLITE_SUBTYPE functions, then
        // propagates that requirement through enclosing function calls.
        // Numeric aggregates do not consume the JSON subtype of their input.
        : call.Name.Equals("subtype",StringComparison.OrdinalIgnoreCase) ||
          call.Name.StartsWith("json",StringComparison.OrdinalIgnoreCase);

    private static bool CanReturnIndexSubtype(SqlExpression expression)
    {
        // expr.c/sqlite3ExprCanReturnSubtype: on-disk record cells do not
        // retain JSON/application subtypes consumed by an enclosing function.
        if(expression is CallExpression call)
        {
            if(call.Function is { } function)
            {if((function.Flags&FunctionFlags.ResultSubtype)!=0)return true;}
            else if(call.Name.StartsWith("json",StringComparison.OrdinalIgnoreCase) || call.Name=="->")return true;
        }
        else if(expression is BinaryExpression {Operator:"->"})return true;
        else if(expression is not (UnaryExpression {Operator:"+"} or CaseExpression or CastExpression or CollateExpression))return false;
        foreach(var child in QueryChildren(expression))if(CanReturnIndexSubtype(child))return true;
        return false;
    }

    private static Dictionary<SqlExpression,IndexedValueExpression>? StoredExpressionBindings(QueryAccess[] paths)
    {
        Dictionary<SqlExpression,IndexedValueExpression>? result=null;
        foreach(var path in paths)if(path.ExpressionOutputs is { } outputs)
        {
            result??=new(ReferenceEqualityComparer.Instance);
            foreach(var output in outputs)
                result.TryAdd(output.Expression,new(output.Expression,path.Table!.Table,path.Source.Alias,output.Column));
        }
        return result;
    }

    private static void CopyIndexExpressions(QueryAccess path,SqlValue[] cells,SqlValue[] values)
    {
        if(path.ConstantOutputs is { } constants)
            foreach(var output in constants)values[output.Column]=output.Value;
        if(path.ExpressionOutputs is not { } outputs)return;
        foreach(var output in outputs)values[output.Column]=cells[output.Key];
    }

    private static QueryRowLayout AggregateRowLayout(SqlRow metadata, QueryAccess[] paths)
    {
        int[]? widths = null;
        foreach (var path in paths)
        {
            if (path.ExpressionOutputs is null) continue;
            widths ??= metadata.Parts.Select(part => part.Table.Columns.Count).ToArray();
            for (int i = 0; i < widths.Length; i++)
                if (ReferenceEquals(metadata.Parts[i].Table, path.Table!.Table) &&
                    SchemaNames.Equal(metadata.Parts[i].Alias, path.Source.Alias)) widths[i] = path.ValueCount;
        }
        return new(metadata.Parts.ToArray(), widths);
    }

    private BoundExpression? BindStoredExpression(SqlExpression expression,SqlRow metadata,bool fixedLayout,
        Dictionary<SqlExpression,IndexedValueExpression> stored)
    {
        var rewritten=Rewrite(expression);
        var bound=BoundExpression.TryCreate(rewritten,metadata,encoding:ConnectionEncoding,fixedLayout:fixedLayout,database:this);
        return bound??(ReferenceEquals(rewritten,expression)?null:BoundExpression.Interpret(this,rewritten));

        SqlExpression Rewrite(SqlExpression value)
        {
            if(stored.TryGetValue(value,out var register))return register;
            // Accumulator keys remain the original call identities. Their
            // arguments are bound separately before stepping the input loop.
            if(value is CallExpression call && AggregateCall(call) || !Contains(value))return value;
            return value switch
            {
                UnaryExpression u=>u with {Operand=Rewrite(u.Operand)},
                BinaryExpression b=>b with {Left=Rewrite(b.Left),Right=Rewrite(b.Right)},
                CollateExpression c=>c with {Operand=Rewrite(c.Operand)},
                CastExpression c=>c with {Operand=Rewrite(c.Operand)},
                BetweenExpression b=>b with {Operand=Rewrite(b.Operand),Lower=Rewrite(b.Lower),Upper=Rewrite(b.Upper)},
                InExpression i=>i with {Operand=Rewrite(i.Operand),Values=i.Values.Select(Rewrite).ToArray()},
                CallExpression c=>c with {Arguments=c.Arguments.Select(Rewrite).ToArray(),Filter=c.Filter is null?null:Rewrite(c.Filter)},
                CaseExpression c=>c with {Operand=c.Operand is null?null:Rewrite(c.Operand),
                    Arms=c.Arms.Select(a=>new CaseArm(Rewrite(a.When),Rewrite(a.Then))).ToArray(),Else=c.Else is null?null:Rewrite(c.Else)},
                LikeExpression l=>l with {Operand=Rewrite(l.Operand),Pattern=Rewrite(l.Pattern),Escape=l.Escape is null?null:Rewrite(l.Escape)},
                _=>value
            };
        }
        bool Contains(SqlExpression value)
        {
            if(stored.ContainsKey(value))return true;
            if(value is CallExpression call && AggregateCall(call))return false;
            foreach(var child in QueryChildren(value))if(Contains(child))return true;
            return false;
        }
    }
}
