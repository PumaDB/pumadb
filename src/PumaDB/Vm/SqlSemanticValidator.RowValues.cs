using PumaDB.Core;
using PumaDB.Sql;

namespace PumaDB.Vm;

internal static partial class SqlSemanticValidator
{
    private static SqlExpression ValidatePredicateRowValue(SqlExpression expression)
    {
        // whereexpr.c replaces conjunctive vector ==/IS terms with their
        // field comparisons. Nested vectors are therefore valid predicates
        // even though the same nested vector is not a scalar result value.
        if(expression is BinaryExpression {Operator:"AND"} conjunction)
        {
            var left=ValidatePredicateRowValue(conjunction.Left);
            var right=ValidatePredicateRowValue(conjunction.Right);
            return ReferenceEquals(left,conjunction.Left)&&ReferenceEquals(right,conjunction.Right)
                ?conjunction:conjunction with {Left=left,Right=right};
        }
        if(expression is BinaryExpression {Operator:"=" or "==" or "IS",Left:RowExpression lhs,Right:RowExpression rhs} comparison
            && lhs.Values.Count==rhs.Values.Count && (lhs.Values.Any(e=>e is RowExpression) || rhs.Values.Any(e=>e is RowExpression)))
        {
            SqlExpression? predicate=null;
            for(int i=0;i<lhs.Values.Count;i++)
            {
                var term=ValidatePredicateRowValue(new BinaryExpression(comparison.Operator,lhs.Values[i],rhs.Values[i]));
                predicate=predicate is null?term:new BinaryExpression("AND",predicate,term);
            }
            return predicate!;
        }
        ValidateRowValue(expression);
        return expression;
    }
    // expr.c sqlite3ExprCheckIN and vector comparison checks run while
    // compiling, even for branches that execution will never visit.
    private static void ValidateRowValue(SqlExpression expression,int width=1)
    {
        int actual=expression switch {RowExpression row=>row.Values.Count,SubqueryExpression query=>(query.PreparedQuery??throw new InvalidOperationException()).Columns.Length,_=>1};
        if(actual!=width)throw new EngineException(ResultCode.Error,expression is SubqueryExpression
            ?$"sub-select returns {actual} columns - expected {width}":"row value misused");
        static int Width(SqlExpression e)=>e switch {RowExpression r=>r.Values.Count,SubqueryExpression q=>(q.PreparedQuery??throw new InvalidOperationException()).Columns.Length,_=>1};
        static int ResolvedWidth(SqlExpression e)=>e is SubqueryExpression {ResolutionWidth:>0} q?q.ResolutionWidth:Width(e);
        switch(expression)
        {
            case NameExpression:case LiteralExpression:case ParameterExpression:return;
            case SubqueryExpression: case ExistsExpression:return;
            case UnaryExpression unary:ValidateRowValue(unary.Operand);return;
            case CastExpression cast:ValidateRowValue(cast.Operand);return;
            case CollateExpression collate:ValidateRowValue(collate.Operand);return;
            case RowExpression tuple:foreach(var item in tuple.Values)ValidateRowValue(item);return;
            case RowValueElementExpression element:ValidateRowValue(element.Operand,element.Count);return;
            case BinaryExpression binary when binary.Operator is "=" or "==" or "!=" or "<>" or "<" or "<=" or ">" or ">=" or "IS" or "IS NOT":
                int size=Width(binary.Left);
                if(ResolvedWidth(binary.Left)!=ResolvedWidth(binary.Right))throw new EngineException(ResultCode.Error,"row value misused");
                // expr.c chooses codeVectorCompare from the left operand.
                // A scalar LHS instead compiles each operand as a scalar,
                // retaining the RHS subquery's specific width diagnostic.
                if(size>1 && size!=Width(binary.Right))throw new EngineException(ResultCode.Error,"row value misused");
                ValidateRowValue(binary.Left,size);ValidateRowValue(binary.Right,size);return;
            case BetweenExpression between:
                int resolved=ResolvedWidth(between.Operand);
                if(resolved!=ResolvedWidth(between.Lower) || resolved!=ResolvedWidth(between.Upper))throw new EngineException(ResultCode.Error,"row value misused");
                int n=Width(between.Operand);ValidateRowValue(between.Operand,n);ValidateRowValue(between.Lower,n);ValidateRowValue(between.Upper,n);return;
            case BinaryExpression binary:ValidateScalarBinary(binary);return;
            case LikeExpression like:
                ValidateRowValue(like.Operand);ValidateRowValue(like.Pattern);if(like.Escape is not null)ValidateRowValue(like.Escape);return;
            case InExpression included:
                int count=Width(included.Operand);ValidateRowValue(included.Operand,count);
                if(included.Query is not null)
                {
                    int supplied=Width(included.Query);
                    if(supplied!=count)throw new EngineException(ResultCode.Error,$"sub-select returns {supplied} columns - expected {count}");
                    ValidateRowValue(included.Query,count);
                }
                foreach(var value in included.Values)
                {
                    int supplied=Width(value);
                    if(count>1 && supplied!=count)throw new EngineException(ResultCode.Error,$"IN(...) element has {supplied} term{(supplied==1?"":"s")} - expected {count}");
                    ValidateRowValue(value,count);
                }
                return;
            case CaseExpression choice:
                int caseWidth=choice.Operand is null?1:Width(choice.Operand);
                if(choice.Operand is not null)ValidateRowValue(choice.Operand,caseWidth);
                foreach(var arm in choice.Arms){ValidateRowValue(arm.When,caseWidth);ValidateRowValue(arm.Then);}
                if(choice.Else is not null)ValidateRowValue(choice.Else);return;
            case CallExpression call:
                foreach(var argument in call.Arguments)ValidateRowValue(argument);
                if(call.Filter is not null)ValidateRowValue(call.Filter);
                if(call.AggregateOrder is not null)foreach(var order in call.AggregateOrder)ValidateRowValue(order.Expression);
                if(call.WindowSpec is { } spec)
                {foreach(var part in spec.Partition)ValidateRowValue(part);foreach(var order in spec.Order)ValidateRowValue(order.Expression);}
                return;
            default:foreach(var child in Children(expression))ValidateRowValue(child);return;
        }
    }

    private static bool IsScalarBinary(BinaryExpression expression) => expression.Operator is not
        ("=" or "==" or "!=" or "<>" or "<" or "<=" or ">" or ">=" or "IS" or "IS NOT");

    private static void ValidateScalarBinary(BinaryExpression expression,int depth=0)
    {
        if (depth == 32) { ValidateDeepScalarBinary(expression); return; }
        if (expression.Left is BinaryExpression left && IsScalarBinary(left)) ValidateScalarBinary(left,depth+1);
        else ValidateRowValue(expression.Left);
        if (expression.Right is BinaryExpression right && IsScalarBinary(right)) ValidateScalarBinary(right,depth+1);
        else ValidateRowValue(expression.Right);
    }

    private static void ValidateDeepScalarBinary(BinaryExpression expression)
    {
        // Binary arithmetic/logical chains have scalar children. Preserve
        // left-before-right diagnostics without one large validation frame
        // per node at the public expression-depth boundary.
        var pending = new Stack<SqlExpression>();
        pending.Push(expression);
        while (pending.TryPop(out var current))
        {
            if (current is BinaryExpression binary && IsScalarBinary(binary))
            { pending.Push(binary.Right); pending.Push(binary.Left); }
            else ValidateRowValue(current);
        }
    }
}
