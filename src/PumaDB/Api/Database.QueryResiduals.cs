using PumaDB.Sql;
using PumaDB.Vm;

namespace PumaDB.Api;

public sealed partial class Database
{
    private static bool AccessEnforces(QueryAccess path,SqlExpression expression)
    {
        if(ReferenceEquals(path.EnforcedOrPredicate,expression))return true;
        // OR unions, automatic indexes and virtual modules keep their own
        // residual contracts. A term from one OR branch proves nothing about
        // the rows returned by the other branch.
        if(path.Alternatives is not null || path.Automatic is not null)return false;
        if(path.Virtual is { } v)return !path.Table!.Virtual!.Table.UsesManagedCallbacks && v.Omitted.Contains(expression);
        int matched=0,required=1;
        void Match(QueryConstraint? constraint)
        {
            if(constraint is not null && !constraint.ChangesKeyAffinity && ReferenceEquals(constraint.EnforcedTerm,expression))
            {matched++;required=constraint.RequiredParts;}
        }
        foreach(var equality in path.Equality)Match(equality);
        Match(path.Lower);Match(path.Upper);
        return matched>=required;
    }

    private static SqlExpression? ResidualPredicate(SqlExpression? expression,QueryAccess path)
    {
        if(expression is null)return null;
        if(ReferenceEquals(path.EnforcedOrPredicate,expression))return null;
        if(expression is BinaryExpression {Operator:"AND"} and)
        {
            var left=ResidualPredicate(and.Left,path);var right=ResidualPredicate(and.Right,path);
            return ReferenceEquals(left,and.Left) && ReferenceEquals(right,and.Right)?and:AndExpression(left,right);
        }
        return AccessEnforces(path,expression)?null:expression;
    }

    // Only the streaming pipeline consumes these residuals. Window/materialized
    // paths still evaluate their original expressions and need their columns.
    private static SqlExpression? QueryPredicate(SelectPlan plan,QueryAccess[] paths)
        =>paths.Length==1?paths[0].ResidualWhere:paths.Length==0?plan.Where:plan.PostJoinFilter;
}
