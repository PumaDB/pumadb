using PumaDB.Core;
using PumaDB.Schema;
using PumaDB.Sql;
using PumaDB.Values;
using PumaDB.Vm;

namespace PumaDB.Api;

public sealed partial class Database
{
    internal List<SqlValue[]> SelectFirst(SelectPlan plan,SqlValue[] bindings,SqlRow? outer,bool exists)
    {
        // expr.c's SRT_Mem/SRT_Exists destination stops after the first row.
        // EXISTS discards the result expressions, DISTINCT and output ordering.
        // Keep literal 0/1 exactly as expr.c does. The literal 1 also enables
        // select.c's UNION short circuit; replacing it with a generic bound
        // changes which representation of equal INTEGER/REAL values wins.
        SqlExpression? limit=(exists?plan.ExistsPlan:plan.FirstRowPlan)is not null?null:
            plan.Limit is null?new LiteralExpression(SqlValue.FromInteger(1)):
            plan.Limit is LiteralExpression {Value.Type:StorageClass.Integer,Value.Integer:0 or 1}?plan.Limit:
            new BinaryExpression("<>",plan.Limit,new CastExpression(new LiteralExpression(SqlValue.FromInteger(0)),"NUMERIC"));
        var query=exists ? plan.ExistsPlan??=plan with {FirstRowOnly=true,ExistsResult=true,Limit=limit,Order=[],Distinct=false,ProjectionTemplate=null,ProjectionPrepared=true} :
            plan.FirstRowPlan??=plan with {FirstRowOnly=true,Limit=limit};
        // A scalar subquery's implicit limit is visible to xBestIndex. A
        // previously prepared unlimited virtual access cannot be reused for
        // this destination; retain the newly selected path across executions.
        if(limit is not null && plan.Sources is [{Resolved.Virtual:not null}])
        {query.AccessPaths=null;query.BindingState=null;}
        bool owner=QueryContext is null;QueryContext??=new(this);
        try
        {
            QueryExecution.ScalarResult? cached=null;
            if(plan.CorrelationDepth==0)
            {
                if(!QueryContext.ScalarResults.TryGetValue(plan,out cached))QueryContext.ScalarResults.Add(plan,cached=new());
                if(exists?cached.HasExists:cached.HasFirst)return (exists?cached.Exists:cached.First) is { } found?[found]:[];
            }
            SqlValue[]? first=null;foreach(var row in QueryIterator(query,bindings,outer)){first=row;break;}
            if(cached is not null){if(exists){cached.HasExists=true;cached.Exists=first;}else{cached.HasFirst=true;cached.First=first;}}
            return first is null?[]:[first];
        }
        finally{if(owner){QueryContext.Dispose();QueryContext=null;}}
    }
    internal List<SqlValue[]> SelectRows(SelectPlan plan, SqlValue[] bindings, SqlRow? outer = null)
        => QueryIterator(plan,bindings,outer).ToList();

    private List<SqlRow> SingleSourceRows(SelectPlan plan, SqlValue[] bindings, SqlRow? outer)
    {
        SelectSource source = plan.Sources[0];
        if (source.ResultTable is not null)
        {
            var path=QueryPaths(plan)[0];
            return path.CachedAutomatic?AccessRows(path,bindings,outer,outer):SourceRows(source,bindings,outer);
        }
        ResolvedTable table = ResolveTable(source.Name);
        MarkSchemaRead(table.Schema,virtualOnly:table.Virtual is not null);
        var rows = AccessRows(QueryPaths(plan)[0], bindings, outer, outer);
        int kept = 0;
        for (int i = 0; i < rows.Count; i++)
        {
            Tick(); SqlRow row = rows[i];
            if (source.On is null || ExpressionRuntime.Truth(ExpressionRuntime.Evaluate(this, source.On, row, bindings)) == true)
                rows[kept++] = row;
        }
        if (kept != rows.Count) rows.RemoveRange(kept, rows.Count - kept);
        if (rows.Count == 0 && source.Join == "LEFT")
            rows.Add(SqlRow.Single(table.Table, 0, new SqlValue[table.Table.Columns.Count], source.Alias, outer));
        return rows;
    }
    private static SqlRow JoinRows(SqlRow left, SqlRow right, SqlRow? outer)
    {
        var parts = new RowPart[left.Parts.Length + right.Parts.Length];
        for (int i = 0; i < left.Parts.Length; i++) parts[i] = left.Parts[i];
        for (int i = 0; i < right.Parts.Length; i++) parts[left.Parts.Length + i] = right.Parts[i];
        var joined=new SqlRow(parts,outer);
        if(left.OmittedExpressions is not null || right.OmittedExpressions is not null)
        {joined.OmittedExpressions=new();if(left.OmittedExpressions is not null)joined.OmittedExpressions.UnionWith(left.OmittedExpressions);if(right.OmittedExpressions is not null)joined.OmittedExpressions.UnionWith(right.OmittedExpressions);}
        return joined;
    }
    private List<SqlRow> SeekCandidates(ResolvedTable table, SelectSource source, SqlExpression? where, SqlValue[] bindings, SqlRow? outer,bool identityOnly=false)
    {
        if (table.View is null && !table.Table.WithoutRowid && where is BinaryExpression { Operator: "=" or "==", Left: NameExpression name } equal &&
            (equal.Right is LiteralExpression or ParameterExpression) && IsLocalSeekColumn(table, source, name))
        {
            SqlValue value = ExpressionRuntime.Evaluate(this, equal.Right, outer, bindings);
            string column = name.Parts[^1]; int ordinal = table.Table.FindColumn(column);
            if (ordinal == table.Table.RowidAlias && ordinal >= 0 || ordinal < 0 && (SchemaNames.Equal(column, "rowid") || SchemaNames.Equal(column, "_rowid_") || SchemaNames.Equal(column, "oid")))
            {
                var found = table.Schema.Tree.SeekTable(table.Table.RootPage, value.ToInteger());
                return found is { } row ? [SqlRow.Single(table.Table, row.RowId, DecodeRow(table.Table, row.Record, row.RowId, table.Schema.Tree.Encoding), source.Alias, outer)] : [];
            }
            if (ordinal < 0) return ReadRows(table, source.Alias, outer);
            IndexDefinition? index = table.Schema.Catalog.Indexes.Values.FirstOrDefault(i => i.Unique && i.Terms.Count == 1 && i.WhereSql is null && i.Terms[0].ColumnName is string n && SchemaNames.Equal(n, column) && SchemaNames.Equal(i.TableName, table.Table.Name) && SchemaNames.Equal(i.Terms[0].Collation, table.Table.Columns[ordinal].Collation));
            if (index is not null && value.Type != StorageClass.Null)
            {
                SqlValue key = value.ApplyAffinity(table.Table.Columns[ordinal].Affinity);
                byte[]? record = table.Schema.Tree.SeekIndex(index.RootPage, [key], IndexFields(index, table.Table));
                if (record is null) return [];
                long rowid = RecordCodec.Decode(record, table.Schema.Tree.Encoding)[^1].ToInteger();
                // A matching unique index entry is a promise that its target
                // exists. delete.c's deferred row seek reports corruption;
                // treating the broken reference as an absent key hides it.
                var found = table.Schema.Tree.SeekTable(table.Table.RootPage, rowid)
                    ?? throw new EngineException(ResultCode.Corrupt, "database disk image is malformed");
                return [SqlRow.Single(table.Table, found.RowId, DecodeRow(table.Table, found.Record, found.RowId, table.Schema.Tree.Encoding), source.Alias, outer)];
            }
        }
        // delete.c/update.c use the same bounded rowid traversal as SELECT.
        // Keep the owned candidate queue and the full residual WHERE check:
        // triggers may move or remove rows before their queued turn.
        if (table.View is null && !table.Table.WithoutRowid && where is BinaryExpression { Operator: "AND" or ">" or ">=" or "<" or "<=" })
        {
            QueryConstraint? lower=null,upper=null;
            foreach(var term in Conjuncts(where))
            {
                if(term is not BinaryExpression {Operator: ">" or ">=" or "<" or "<="} bound)continue;
                var key=bound.Left;var value=bound.Right;string op=bound.Operator;
                if(value is NameExpression && key is LiteralExpression or ParameterExpression)
                {(key,value)=(value,key);op=op switch{">"=>"<",">="=>"<=","<"=>">",_=>">="};}
                if(key is not NameExpression rangeName || value is not (LiteralExpression or ParameterExpression) || !IsLocalSeekColumn(table,source,rangeName))continue;
                int ordinal=table.Table.FindColumn(rangeName.Parts[^1]);
                if(ordinal>=0?ordinal!=table.Table.RowidAlias:!IsRowid(table.Table,rangeName.Parts[^1]))continue;
                var constraint=new QueryConstraint(key,op,[value]){KeyAffinity=Affinity.Numeric};
                if(op is ">" or ">=")lower??=constraint;else upper??=constraint;
            }
            if(lower is not null || upper is not null)
                return AccessRows(new(source,table){Rowid=true,Lower=lower,Upper=upper},bindings,outer,outer);
        }
        // General DML uses the same index bounds as SELECT. Retain the direct
        // point/range paths above and the owned mutation queue at the caller.
        if(where is not null && table.View is null)
            return MutationAccessRows(PlanMutationAccess(table,source,where,identityOnly:identityOnly),bindings,outer);
        return ReadRows(table, source.Alias, outer);
    }
    private bool IsLocalSeekColumn(ResolvedTable table, SelectSource source, NameExpression name)
    {
        if (name.Parts.Count == 1) return true;
        if (name.Parts.Count > 3) return false;
        string qualifier = name.Parts[^2];
        // OLD/NEW belong to the firing row, not the table being searched.
        if (TriggerDepth > 0 && (SchemaNames.Equal(qualifier, "old") || SchemaNames.Equal(qualifier, "new"))) return false;
        return (SchemaNames.Equal(qualifier, source.Alias) || SchemaNames.Equal(qualifier, table.Table.Name)) &&
            (name.Parts.Count == 2 || SchemaNames.Equal(name.Parts[0], table.Schema.Name));
    }
    internal SqlValue[] Project(SqlExpression[] expressions, SqlRow row, SqlValue[] bindings, IReadOnlyList<SqlRow>? group = null)
    {
        foreach (SqlExpression expression in expressions)
            if (expression is NameExpression { Parts: var parts } && parts[^1] == "*")
                return ProjectWithStar(expressions, row, bindings, group);
        var projected = new SqlValue[expressions.Length];
        for (int i = 0; i < expressions.Length; i++) projected[i] = ExpressionRuntime.Evaluate(this, expressions[i], row, bindings, group);
        return projected;
    }
    private SqlValue[] ProjectWithStar(SqlExpression[] expressions, SqlRow row, SqlValue[] bindings, IReadOnlyList<SqlRow>? group)
    {
        List<SqlValue> values = [];
        foreach (SqlExpression expression in expressions)
        {
            if (expression is NameExpression { Parts: var parts } && parts[^1] == "*")
            {
                for (int i = 0; i < row.Parts.Length; i++)
                {
                    RowPart part = row.Parts[i];
                    if (parts.Count == 1 || SchemaNames.Equal(parts[^2], part.Alias)) values.AddRange(part.Values);
                }
            }
            else values.Add(ExpressionRuntime.Evaluate(this, expression, row, bindings, group));
        }
        return values.ToArray();
    }
    private static BuiltinCollation ExpressionCollation(SqlExpression expression, SqlRow row) => expression switch
    {
        CollateExpression c => c.ResolvedCollation, NameExpression n => row.GetCollation(n.Parts), _ => BuiltinCollation.Binary
    };
    internal static bool IsAggregate(SqlExpression expression)
    {
        switch(expression)
        {
            case CallExpression call:
                if(AggregateCall(call))return true;
                foreach(var argument in call.Arguments)if(IsAggregate(argument))return true;
                // A window's partition/order expressions belong to its input
                // SELECT. resolve.c marks that SELECT aggregate even when the
                // only aggregate appears inside one of these clauses.
                if(call.WindowSpec is { } window)
                {
                    foreach(var part in window.Partition)if(IsAggregate(part))return true;
                    foreach(var order in window.Order)if(IsAggregate(order.Expression))return true;
                }
                return false;
            case BinaryExpression b:return IsAggregate(b.Left)||IsAggregate(b.Right);
            case UnaryExpression u:return IsAggregate(u.Operand);
            case CollateExpression c:return IsAggregate(c.Operand);
            case CastExpression c:return IsAggregate(c.Operand);
            case CaseExpression c:
                if(c.Operand is not null && IsAggregate(c.Operand) || c.Else is not null && IsAggregate(c.Else))return true;
                foreach(var arm in c.Arms)if(IsAggregate(arm.When)||IsAggregate(arm.Then))return true;return false;
            case BetweenExpression b:return IsAggregate(b.Operand)||IsAggregate(b.Lower)||IsAggregate(b.Upper);
            case LikeExpression l:return IsAggregate(l.Operand)||IsAggregate(l.Pattern)||l.Escape is not null && IsAggregate(l.Escape);
            case InExpression i:if(IsAggregate(i.Operand))return true;foreach(var v in i.Values)if(IsAggregate(v))return true;return false;
            case RowExpression r:foreach(var v in r.Values)if(IsAggregate(v))return true;return false;
            default:return false;
        }
    }
}
