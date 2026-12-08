using System.Numerics;
using PumaDB.Sql;
using PumaDB.Vm;

namespace PumaDB.Api;

public sealed partial class Database
{
    private ulong[]? JoinAccessDependencies(SelectPlan plan)
    {
        // SQLite builds WhereLoops once, recording their prerequisite tables.
        // Our access selector depends on which referenced inputs are already
        // available, not on unrelated members of the N-best source set. Keep
        // complete atoms (including OR and vector operands) together so no
        // partial availability proof is shared with a different candidate.
        var dependencies=new ulong[plan.Sources.Length];
        return VisitTerms(plan.Where)?dependencies:null;

        bool VisitTerms(SqlExpression? expression)
        {
            if(expression is null)return true;
            if(expression is BinaryExpression {Operator:"AND"} and)
                return VisitTerms(and.Left)&&VisitTerms(and.Right);
            ulong mask=0;
            if(!Sources(expression,ref mask))return false;
            ulong remaining=mask;
            while(remaining!=0)
            {
                int source=BitOperations.TrailingZeroCount(remaining);
                dependencies[source]|=mask&~(1UL<<source);
                remaining&=remaining-1;
            }
            return true;
        }
        bool Sources(SqlExpression expression,ref ulong mask)
        {
            if(expression is NameExpression name)
            {
                int source=QuerySource(name,plan);
                if(source>=0)mask|=1UL<<source;
                return true;
            }
            // Opaque/correlated scopes keep the complete existing cache key.
            if(expression is SubqueryExpression or ExistsExpression or InExpression {Query:not null} or
                QueryColumnExpression or IndexedValueExpression)return false;
            foreach(var child in QueryChildren(expression))if(!Sources(child,ref mask))return false;
            return true;
        }
    }
}
