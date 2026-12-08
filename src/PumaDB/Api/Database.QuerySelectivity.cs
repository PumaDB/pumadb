using PumaDB.Schema;
using PumaDB.Sql;
using PumaDB.Values;
using PumaDB.Vm;

namespace PumaDB.Api;

public sealed partial class Database
{
    private static bool PlannerLikelihood(SqlExpression? expression,out SqlExpression operand,out double probability)
    {
        operand=expression!;probability=0;
        if(expression is not CallExpression {Function:null,VirtualFunction:null} call)return false;
        double value;
        if(call.Arguments.Count==1 && SchemaNames.Equal(call.Name,"likely"))value=.9375;
        else if(call.Arguments.Count==1 && SchemaNames.Equal(call.Name,"unlikely"))value=.0625;
        else if(call.Arguments is [_,LiteralExpression {Value.Type:StorageClass.Real} literal] &&
            SchemaNames.Equal(call.Name,"likelihood") && literal.Value.Real is >=0 and <=1)value=literal.Value.Real;
        else return false;
        operand=call.Arguments[0];
        // whereexpr.c stores LogEst(probability*2^27)-270. Match util.c's
        // quantization at index-choice boundaries instead of using raw p.
        ulong scaled=(ulong)(value*134217728);int estimate=40;
        if(scaled<2)estimate=0;
        else
        {
            while(scaled<8){estimate-=10;scaled<<=1;}
            int shift=System.Numerics.BitOperations.Log2(scaled)-3;
            estimate+=shift*10;scaled>>=shift;
            ReadOnlySpan<byte> fraction=[0,2,3,5,6,7,8,9];
            estimate+=fraction[(int)(scaled&7)]-10;
        }
        probability=Math.Pow(2,(estimate-270)*.1);
        return true;
    }

    private static double EstimateRangeRows(double rows,QueryConstraint? lower,QueryConstraint? upper)
    {
        double lo=0,hi=0;
        bool lowerHint=lower?.EnforcedTerm is CallExpression && PlannerLikelihood(lower.EnforcedTerm,out _,out lo);
        bool upperHint=upper?.EnforcedTerm is CallExpression && PlannerLikelihood(upper.EnforcedTerm,out _,out hi);
        double factor=(lower is null?1:lowerHint?lo:.25)*(upper is null?1:upperHint?hi:.25);
        // whereRangeScanEst applies a further quarter for a closed range
        // without explicit probabilities, while retaining a two-row floor.
        if(lower is not null && upper is not null && !lowerHint && !upperHint)factor*=.25;
        double cap=rows*(lower is null?1:.9375)*(upper is null?1:.9375);
        return Math.Min(cap,Math.Max(2,rows*factor));
    }

    private static bool HasPlannerLikelihood(SqlExpression? expression)=>expression is BinaryExpression {Operator:"AND"} and
        ?HasPlannerLikelihood(and.Left)||HasPlannerLikelihood(and.Right)
        :expression is CallExpression && PlannerLikelihood(expression,out _,out _);

    private double EstimateResidualRows(QueryAccess path,SelectPlan plan,int source,SqlExpression? predicate,double tableRows)
    {
        // where.c/whereLoopOutputAdjust reduces nOut, not the cost of reading
        // the input. An unindexed local filter still reads the whole table,
        // but its rejected rows must not multiply the next loop's cost.
        // Automatic/virtual inputs and correlated EXISTS have separate proofs.
        if(path.Automatic is not null || path.Alternatives is not null || path.Virtual is not null)return path.EstimatedRows;
        double cap=tableRows,rows=path.EstimatedRows;
        Visit(predicate,ref rows,ref cap);
        return Math.Min(rows,cap);

        void Visit(SqlExpression? expression,ref double rows,ref double cap)
        {
            if(expression is null)return;
            if(expression is BinaryExpression {Operator:"AND"} and){Visit(and.Left,ref rows,ref cap);Visit(and.Right,ref rows,ref cap);return;}
            if(AccessEnforces(path,expression))return;
            var operand=expression;double probability=0;
            bool hinted=expression is CallExpression && PlannerLikelihood(expression,out operand,out probability);
            if(hinted)
            {
                // whereSplit removes wrappers before splitting AND. The
                // compound hint is not a probability for every child.
                while(PlannerLikelihood(operand,out var nested,out _))operand=nested;
                if(operand is BinaryExpression {Operator:"AND"} conjunction)
                {Visit(conjunction.Left,ref rows,ref cap);Visit(conjunction.Right,ref rows,ref cap);return;}
                expression=operand;
            }
            bool own=false;
            if(!Available(expression,ref own) || !own)return;
            if(hinted){rows*=probability;return;}
            rows*=.9375;
            if(expression is BinaryExpression {Operator:"=" or "==" or "IS"} equality)
            {
                bool common=CommonValue(equality.Left)||CommonValue(equality.Right);
                cap=Math.Min(cap,tableRows*(common?.5:.25));
            }
        }
        bool Available(SqlExpression expression,ref bool own)
        {
            if(expression is NameExpression name)
            {
                int dependency=ConstraintSource(name,plan);
                own|=dependency==source;return dependency<=source;
            }
            if(expression is CallExpression or SubqueryExpression or ExistsExpression or InExpression {Query:not null} or RaiseExpression ||
                expression is LikeExpression {VirtualFunction:not null})return false;
            foreach(var child in QueryChildren(expression))if(!Available(child,ref own))return false;
            return true;
        }
        bool CommonValue(SqlExpression expression)
        {
            // expr.c/sqlite3ExprIsInteger observes a directly bound integer,
            // without affinity conversion or looking through unary operators.
            // Register even an unbound value so the first Bind replans too.
            if(expression is ParameterExpression parameter && !_queryPlannerStability)
            {
                plan.BindingSensitive=true;
                return _planningBindings is { } bindings && (uint)(parameter.Index-1)<(uint)bindings.Length &&
                    bindings[parameter.Index-1] is {Type:StorageClass.Integer,Integer:>=0 and <=1};
            }
            return expression is LiteralExpression {Value.Type:StorageClass.Integer,Value.Integer:>=-1 and <=1} ||
                expression is UnaryExpression {Operator:"+" or "-",Operand:LiteralExpression {Value.Type:StorageClass.Integer,Value.Integer:>=-1 and <=1}};
        }
    }
}
