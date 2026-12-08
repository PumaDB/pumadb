using PumaDB.Sql;
using PumaDB.Vm;

namespace PumaDB.Api;

public sealed partial class Database
{
    private void PrepareJoinLocalFilter(SelectPlan plan,QueryAccess path,int source)
    {
        if(HasApplicationCollations || path.Table is not {View:null,Virtual:null} target ||
            path.Filter is not BinaryExpression {Operator:"AND"} || !PureBoundJoinPredicate(path.Filter))return;
        // wherecode.c tests cursor-local restrictions before constructing
        // output registers. Only pure terms may cross another predicate; calls
        // and subqueries retain their callback, short-circuit and error order.
        SqlExpression? local=null,joined=null;
        foreach(var term in Conjuncts(path.Filter))
            if(LocalExpression(term,plan,source))local=AndExpression(local,term);
            else joined=AndExpression(joined,term);
        if(local is null || joined is null)return;
        var metadata=SqlRow.Single(target.Table,0,[],path.Source.Alias);
        if(BoundExpression.TryCreate(local,metadata,encoding:ConnectionEncoding,fixedLayout:true) is not { } bound)return;
        path.BoundLocalFilter=bound;path.Filter=joined;
    }

    private static bool PureBoundJoinPredicate(SqlExpression expression)=>expression switch
    {
        // This is a reordering proof, not just a column-dependency check.
        // LIKE can throw or call a registered overload; application collations
        // can also call user code. Neither may be crossed by a later rejection.
        LiteralExpression or ParameterExpression or NameExpression=>true,
        CollateExpression collate=>PureBoundJoinPredicate(collate.Operand),
        UnaryExpression {Operator:"+" or "-" or "NOT" or "ISNULL" or "NOTNULL" or "~"} unary=>
            PureBoundJoinPredicate(unary.Operand),
        BinaryExpression {Operator:"+" or "-" or "*" or "/" or "%" or "AND" or "OR" or
            "=" or "==" or "!=" or "<>" or "<" or "<=" or ">" or ">=" or "IS" or "IS NOT"} binary=>
            PureBoundJoinPredicate(binary.Left)&&PureBoundJoinPredicate(binary.Right),
        BetweenExpression between=>PureBoundJoinPredicate(between.Operand)&&
            PureBoundJoinPredicate(between.Lower)&&PureBoundJoinPredicate(between.Upper),
        InExpression {Query:null} included=>PureBoundJoinPredicate(included.Operand)&&included.Values.All(PureBoundJoinPredicate),
        _=>false
    };

    private void PrepareResidualPredicates(SelectPlan plan,QueryAccess path,SqlRow metadata)
    {
        if(path.ResidualWhere is not { } residual || path.Alternatives is not null || path.ResidualOn is not null ||
            path.Table is not {View:null,Virtual:null} target)return;
        // wherecode.c emits index-covered terms, then ordinary restrictions,
        // then correlated subqueries. Keep the order inside each class and
        // within OR/CASE expressions; no predicate is duplicated.
        bool indexAvailable=path.Index is not null && path.RequiredColumns is not null && !target.Table.WithoutRowid;
        if(!indexAvailable && (plan.OnlyScalarValues || !HasCorrelatedPredicate(residual)))return;
        // Preserve the allocation-light complete numeric predicate path.
        if(indexAvailable && BoundExpression.TryCreate(residual,metadata,path.IndexColumns,ConnectionEncoding) is { } complete)
        {path.IndexPredicate=complete;path.ResidualWhere=null;return;}
        SqlExpression? indexed=null,ordinary=null,correlated=null;
        foreach(var term in Conjuncts(residual))
            if(indexAvailable && Covered(term))indexed=AndExpression(indexed,term);
            else if(!plan.OnlyScalarValues && HasCorrelatedPredicate(term))correlated=AndExpression(correlated,term);
            else ordinary=AndExpression(ordinary,term);
        // Pure prefix terms can reject an index entry before its table seek.
        // Callbacks retain the existing owned-row/live-cursor machinery: they
        // may recursively change the row or index. Preserve their relative
        // order instead of moving later pure terms across such a callback.
        SqlExpression? prefix=null,remaining=null;bool canPush=true;
        foreach(var term in Conjuncts(indexed))
        {
            if(canPush && BoundExpression.TryCreate(term,metadata,path.IndexColumns,ConnectionEncoding) is not null)
                prefix=AndExpression(prefix,term);
            else {canPush=false;remaining=AndExpression(remaining,term);}
        }
        if(prefix is not null)path.IndexPredicate=BoundExpression.TryCreate(prefix,metadata,path.IndexColumns,ConnectionEncoding);
        path.ResidualWhere=AndExpression(AndExpression(remaining,ordinary),correlated);

        bool Covered(SqlExpression expression)
        {
            if(expression is SubqueryExpression or ExistsExpression or InExpression {Query:not null})return false;
            if(expression is NameExpression name)
            {
                if(!IsLocalSeekColumn(target,path.Source,name))return false;
                int column=name.ColumnIn(target.Table);
                return column<0 || column==target.Table.RowidAlias || Array.IndexOf(path.IndexColumns,column)>=0;
            }
            foreach(var child in QueryChildren(expression))if(!Covered(child))return false;
            return true;
        }
    }

    private static SqlExpression? OrdinaryBeforeCorrelated(SqlExpression? predicate)
    {
        if(predicate is not BinaryExpression {Operator:"AND"} || !HasCorrelatedPredicate(predicate))return predicate;
        // wherecode.c's TERM_VARSELECT pass runs after ordinary residuals
        // at this same loop. Keep the earliest eligible loop and the order
        // within each class; do not defer an outer-only query past an inner
        // join or reorder terms inside OR/CASE.
        SqlExpression? ordinary=null,correlated=null;
        foreach(var term in Conjuncts(predicate))
            if(HasCorrelatedPredicate(term))correlated=AndExpression(correlated,term);
            else ordinary=AndExpression(ordinary,term);
        return ordinary is null || correlated is null?predicate:AndExpression(ordinary,correlated);
    }

    private static bool HasCorrelatedPredicate(SqlExpression expression)
    {
        if(expression is ExistsExpression exists)return HasCorrelatedPredicate(exists.Query);
        // IN sources belong to the access loop's membership machinery;
        // SQLite can populate those before ordinary residual restrictions.
        if(expression is SubqueryExpression query && SqlSemanticValidator.TryGetQuery(query,out var plan))return plan!.CorrelationDepth>0;
        foreach(var child in QueryChildren(expression))if(HasCorrelatedPredicate(child))return true;
        return false;
    }
}
