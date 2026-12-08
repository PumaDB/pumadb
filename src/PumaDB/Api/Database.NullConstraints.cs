using PumaDB.Core;
using PumaDB.Schema;
using PumaDB.Sql;
using PumaDB.Values;
using PumaDB.Vm;

namespace PumaDB.Api;

public sealed partial class Database
{
    private SelectPlan ReduceOuterJoins(SelectPlan plan)
    {
        if(plan.Where is null || !OptimizationEnabled(TestOptimizations.SimplifyJoin))return plan;
        SelectSource[]? sources=null;
        for(int i=1;i<plan.Sources.Length;i++)
        {
            var source=plan.Sources[i];
            if(source.Join is not ("LEFT" or "RIGHT" or "FULL"))continue;
            bool right=source.Join is "LEFT" or "FULL" && RejectsNullRow(plan.Where,plan,i);
            bool left=false;
            if(source.Join is "RIGHT" or "FULL")
                for(int j=0;j<i && !left;j++)left=RejectsNullRow(plan.Where,plan,j);
            string join=source.Join switch
            {
                "LEFT" when right=>"INNER", "RIGHT" when left=>"INNER",
                "FULL" when left && right=>"INNER", "FULL" when left=>"LEFT",
                "FULL" when right=>"RIGHT", _=>source.Join
            };
            if(join==source.Join)continue;
            sources??=(SelectSource[])plan.Sources.Clone();sources[i]=source with {Join=join};
        }
        return sources is null?plan:plan with {Sources=sources,AccessPaths=null,BindingState=null};
    }

    // select.c tag-select-0220 / expr.c sqlite3ExprImpliesNonNullRow.
    // Only WHERE supplies a proof: ON is tested before NULL-extension. A
    // virtual constraint may omit an equality even for a NULL argument.
    private bool RejectsNullRow(SqlExpression expression,SelectPlan plan,int source)
    {
        switch(expression)
        {
            case CollateExpression c:return RejectsNullRow(c.Operand,plan,source);
            case BinaryExpression {Operator:"AND"} b:return RejectsNullRow(b.Left,plan,source)||RejectsNullRow(b.Right,plan,source);
            case BinaryExpression {Operator:"OR"} b:return RejectsNullRow(b.Left,plan,source)&&RejectsNullRow(b.Right,plan,source);
            case UnaryExpression {Operator:"NOTNULL"} u:return NullWhenSourceMissing(u.Operand,plan,source);
            case BinaryExpression {Operator:"IS NOT",Right:LiteralExpression {Value.Type:StorageClass.Null}} b:
                return NullWhenSourceMissing(b.Left,plan,source);
            case BinaryExpression {Operator:"=" or "==" or "!=" or "<>" or "<" or "<=" or ">" or ">="} b:
                return !VirtualOperand(b.Left) && !VirtualOperand(b.Right) &&
                    (NullWhenSourceMissing(b.Left,plan,source)||NullWhenSourceMissing(b.Right,plan,source));
            default:return false;
        }
        bool VirtualOperand(SqlExpression e)=>StripCollation(e) is NameExpression n &&
            ConstraintSource(n,plan) is int index && index>=0 && plan.Sources[index].Resolved?.Virtual is not null;
    }

    private bool NullWhenSourceMissing(SqlExpression expression,SelectPlan plan,int source)=>expression switch
    {
        NameExpression name=>ConstraintSource(name,plan)==source,
        CollateExpression c=>NullWhenSourceMissing(c.Operand,plan,source),
        CastExpression c=>NullWhenSourceMissing(c.Operand,plan,source),
        UnaryExpression {Operator:"+" or "-" or "~"} u=>NullWhenSourceMissing(u.Operand,plan,source),
        _=>false
    };

    private int ConstraintSource(NameExpression name,SelectPlan plan)
    {
        // An outer column with the same spelling as a local column is not a
        // local schema fact. Rewrites without a bound symbol use qualified
        // lexical lookup; resolved symbols must match their source identity.
        if(name.BoundColumn is not {Definition:not null} column)return QuerySource(name,plan);
        string alias=column.Binding is NameExpression {Parts.Count:>=2} binding?binding.Parts[^2]:column.Alias??column.Table;
        for(int i=0;i<plan.Sources.Length;i++)
            if(ReferenceEquals(column.Definition,plan.Sources[i].ResultTable??plan.Sources[i].Resolved?.Table) &&
                SchemaNames.Equal(alias,plan.Sources[i].Alias))return i;
        return -1;
    }

    internal SelectPlan SimplifyNullConstraints(SelectPlan plan)
    {
        if(SchemaNameValidation || plan.Where is null)return plan;
        plan=ReduceOuterJoins(plan);
        var predicate=Rewrite(plan.Where!);
        return ReferenceEquals(predicate,plan.Where)?plan:plan with {Where=predicate,AccessPaths=null,BindingState=null};

        SqlExpression Rewrite(SqlExpression expression)
        {
            switch(expression)
            {
                case UnaryExpression unary:
                {
                    if(unary.Operator is "ISNULL" or "NOTNULL" && AlwaysNonNull(unary.Operand,plan))
                        return Boolean(unary.Operator=="NOTNULL");
                    var operand=Rewrite(unary.Operand);
                    var result=ReferenceEquals(operand,unary.Operand)?unary:unary with {Operand=operand};
                    if(operand is LiteralExpression)
                        try{return new LiteralExpression(ExpressionRuntime.Evaluate(this,result,null,[]));}catch(EngineException){}
                    return result;
                }
                case BinaryExpression binary:
                {
                    if(binary.Operator is "IS" or "IS NOT" &&
                        (binary.Right is LiteralExpression {Value.Type:StorageClass.Null} && AlwaysNonNull(binary.Left,plan) ||
                         binary.Left is LiteralExpression {Value.Type:StorageClass.Null} && AlwaysNonNull(binary.Right,plan)))
                        return Boolean(binary.Operator=="IS NOT");
                    var left=Rewrite(binary.Left);var right=Rewrite(binary.Right);
                    var result=ReferenceEquals(left,binary.Left)&&ReferenceEquals(right,binary.Right)?binary:binary with {Left=left,Right=right};
                    if(left is LiteralExpression && right is LiteralExpression)
                        try{return new LiteralExpression(ExpressionRuntime.Evaluate(this,result,null,[]));}catch(EngineException){}
                    if(binary.Operator=="AND" && PureConstraint(result) &&
                        (left is LiteralExpression l && ExpressionRuntime.Truth(l.Value)==false ||
                         right is LiteralExpression r && ExpressionRuntime.Truth(r.Value)==false))return Boolean(false);
                    return result;
                }
                case CollateExpression collate:
                {
                    var operand=Rewrite(collate.Operand);
                    return ReferenceEquals(operand,collate.Operand)?collate:collate with {Operand=operand};
                }
                default:return expression;
            }
        }
        static LiteralExpression Boolean(bool value)=>new(SqlValue.FromInteger(value?1:0));
    }

    // expr.c sqlite3ExprCanBeNull: a false proof would change answers. Keep
    // projections untouched (empty global aggregates synthesize NULL rows),
    // and never import a NOT NULL declaration across an outer-join boundary.
    private bool AlwaysNonNull(SqlExpression expression,SelectPlan plan)
    {
        switch(expression)
        {
            case LiteralExpression literal:return literal.Value.Type!=StorageClass.Null;
            case CollateExpression c:return AlwaysNonNull(c.Operand,plan);
            case CastExpression c:return AlwaysNonNull(c.Operand,plan);
            case UnaryExpression {Operator:"+" or "-" or "~"} u:return AlwaysNonNull(u.Operand,plan);
            case NameExpression name:
                int index=ConstraintSource(name,plan);
                if(index<0)return false;
                var source=plan.Sources[index];
                if(source.Join is "LEFT" or "FULL")return false;
                for(int i=index+1;i<plan.Sources.Length;i++)if(plan.Sources[i].Join is "RIGHT" or "FULL")return false;
                var table=SourceTable(source);int column=name.ColumnIn(table);
                if(source.Query is { } query)
                    return column>=0 && column<query.Columns.Length && !query.Aggregate && query.Compounds.Length==0 &&
                        query.Values is null && AlwaysNonNull(query.Columns[column],query);
                if(source.CommonTable is not null || source.Resolved is not {View:null,Virtual:null})return false;
                return column<0?!table.WithoutRowid:column==table.RowidAlias || table.Columns[column].NotNull;
            default:return false;
        }
    }

    private static bool PureConstraint(SqlExpression expression)
    {
        if(expression is CallExpression or SubqueryExpression or ExistsExpression or InExpression {Query:not null} or RaiseExpression)return false;
        foreach(var child in QueryChildren(expression))if(!PureConstraint(child))return false;
        return true;
    }

    private void PrepareOuterInputPredicate(SelectPlan plan,QueryAccess[] paths,SqlRow? outer)
    {
        if(paths.Length==0 || plan.Aggregate || HasQueryWindows(plan) || !CanStreamQuery(plan))return;
        SqlExpression? predicate=null;
        // where.c's False-WHERE-Term-Bypass runs deterministic row-independent
        // terms even when the first indexed key is missing. For ordinary
        // queries, inspect only the first loop's already-partitioned residual.
        var residual=outer is not null?plan.Where:paths.Length>1?paths[0].Filter:paths[0].ResidualWhere;
        if(residual is null)return;
        foreach(var term in Conjuncts(residual))
            if(outer is null?BoundExpression.NonRetainingConstant(term):PureConstraint(term) && AvailableThrough(term,plan,-1))
                predicate=AndExpression(predicate,term);
        if(predicate is not null && BoundExpression.TryCreate(predicate,outer??EmptyInputRow,encoding:ConnectionEncoding,database:this) is { } bound)
            paths[0].InputPredicate=bound;
    }
}
