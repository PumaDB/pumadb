using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Schema;
using PumaDB.Sql;
using PumaDB.Values;

namespace PumaDB.Vm;

internal static partial class SqlSemanticValidator
{
    // expr.c/sqlite3ExprIsConstantOrFunction does not resolve functions at
    // CREATE TABLE. A missing or aggregate function can be stored in a default
    // that is never used. FILTER and OVER still make the syntax non-constant.
    private static bool ConstantDefault(Database db,SqlExpression expression,int depth=0)
    {
        int limit=db.Limits[LimitCategory.ExpressionDepth];
        if(limit>0 && depth>=limit)ThrowExpressionDepth(limit);
        if(expression is InExpression {Values.Count:0,Query:null} empty && !ContainsSyntaxFunction(empty.Operand))return true;
        if(expression is NameExpression name)
            return !name.IsQuoted && name.Parts.Count==1 && (SchemaNames.Equal(name.Parts[0],"true") || SchemaNames.Equal(name.Parts[0],"false"));
        if(expression is ParameterExpression or SubqueryExpression or ExistsExpression or RaiseExpression ||
            expression is InExpression {Query:not null})return false;
        if(expression is CallExpression call)
        {
            int arity=FunctionStar(call)?0:call.Arguments.Count;
            if(arity>db.Limits[LimitCategory.FunctionArguments])
                throw new EngineException(ResultCode.Error,"too many arguments on function "+call.Name);
            if(call.IsWindow || call.Window.Count!=0 || call.Filter is not null)return false;
            if(call.OrderBy.Count!=0)
            {
                var order=new CommandTokens(call.OrderBy);
                do
                {
                    if(!ConstantDefault(db,order.Expression(),depth+1))return false;
                    if(!order.Take("DESC"))order.Take("ASC");
                    if(order.Take("NULLS") && !order.Take("FIRST"))order.Expect("LAST");
                }while(order.Take(","));
            }
            if(FunctionStar(call))return true;
        }
        foreach(var child in Children(expression))if(!ConstantDefault(db,child,depth+1))return false;
        return true;
    }

    private static bool FunctionStar(CallExpression call)=>call.Arguments is [NameExpression {Parts:var parts}] && parts.Count==1 && parts[0]=="*";

    // Default expressions go straight to native expression code generation,
    // without SELECT's aggregate resolver. Keep this cold walk out of ordinary
    // query binding. In particular, unused IN() operands are not compiled, and
    // scalar DEFAULT calls ignore DISTINCT/ORDER BY after constant validation.
    private static SqlExpression DefaultForUse(Database db,SqlExpression expression,bool temporary=false)
        =>expression is LiteralExpression or NameExpression?expression:RewriteDefaultForUse(db,expression,temporary);

    private static SqlExpression RewriteDefaultForUse(Database db,SqlExpression expression,bool temporary)
    {
        SqlExpression Rewrite(SqlExpression value)=>DefaultForUse(db,value,temporary);
        if(expression is CallExpression call)
        {
            bool star=FunctionStar(call);
            int arity=star?0:call.Arguments.Count;
            if(!db.SchemaNameValidation && db.FunctionInfo(call.Name,arity) is not {Scalar:true})
                throw new EngineException(ResultCode.Error,"unknown function: "+call.Name+"()");
            if(!temporary && !db.SchemaNameValidation && db.FindFunction(call.Name,arity) is { } registered &&
                ((registered.Flags & FunctionFlags.DirectOnly)!=0 || !db.TrustedSchema && (registered.Flags & FunctionFlags.Innocuous)==0))
                throw new EngineException(ResultCode.Error,"unsafe use of "+call.Name+"()");
            return call with {Arguments=star?[]:call.Arguments.Select(Rewrite).ToArray(),Distinct=false,OrderBy=[]};
        }
        return expression switch
        {
            InExpression {Values.Count:0,Query:null} e=>new LiteralExpression(SqlValue.FromInteger(e.Negated?1:0)),
            BinaryExpression e=>e with {Left=Rewrite(e.Left),Right=Rewrite(e.Right)},
            UnaryExpression e=>e with {Operand=Rewrite(e.Operand)},
            CollateExpression e=>e with {Operand=Rewrite(e.Operand)},
            CastExpression e=>e with {Operand=Rewrite(e.Operand)},
            BetweenExpression e=>e with {Operand=Rewrite(e.Operand),Lower=Rewrite(e.Lower),Upper=Rewrite(e.Upper)},
            InExpression e=>e with {Operand=Rewrite(e.Operand),Values=e.Values.Select(Rewrite).ToArray()},
            RowExpression e=>e with {Values=e.Values.Select(Rewrite).ToArray()},
            LikeExpression e=>e with {Operand=Rewrite(e.Operand),Pattern=Rewrite(e.Pattern),Escape=e.Escape is null?null:Rewrite(e.Escape)},
            CaseExpression e=>e with {Operand=e.Operand is null?null:Rewrite(e.Operand),Else=e.Else is null?null:Rewrite(e.Else),
                Arms=e.Arms.Select(a=>new CaseArm(Rewrite(a.When),Rewrite(a.Then))).ToArray()},
            _=>expression
        };
    }
}
