using PumaDB.Core;
using PumaDB.Schema;
using PumaDB.Sql;
using PumaDB.Storage;
using PumaDB.Values;
using PumaDB.Vm;

namespace PumaDB.Api;

public sealed partial class Database
{
    internal sealed class QueryVectorBounds(QueryConstraint[]? lower,QueryConstraint[]? upper)
    {
        internal readonly QueryConstraint[]? Lower=lower,Upper=upper;
    }

    private static bool IsVectorBound(QueryConstraint? term)=>
        term?.EnforcedTerm is BinaryExpression {Left:RowExpression,Right:RowExpression} && term.RequiredParts==int.MaxValue;

    private void ExtendVectorBounds(QueryAccess path,SelectPlan plan,int sourceIndex)
    {
        // whereRangeVectorLen extends only consecutive columns of matching
        // direction, comparison affinity and collation. Build the rare vector
        // metadata only for the chosen index, keeping scalar terms unchanged.
        if(path.Lower?.LikeBlobs==true || path.Upper?.LikeBlobs==true)return;
        var lower=Extend(path.Lower);var upper=Extend(path.Upper);
        if(lower is null && upper is null)return;
        path.VectorBounds=new(lower,upper);
        if(!path.Dependent)path.Dependent=Dependent(lower)||Dependent(upper);

        static bool Dependent(QueryConstraint[]? terms)
        {
            if(terms is not null)foreach(var term in terms)if(HasName(term.Values[0]))return true;
            return false;
        }
        QueryConstraint[]? Extend(QueryConstraint? term)
        {
            if(!IsVectorBound(term))return null;
            var expression=(BinaryExpression)term!.EnforcedTerm!;
            var left=(RowExpression)expression.Left;var right=(RowExpression)expression.Right;
            bool commuted=ReferenceEquals(term.Key,right.Values[0]);
            var keys=commuted?right.Values:left.Values;var values=commuted?left.Values:right.Values;
            var target=path.Table!;var layout=IndexLayout(path.Index!,target.Table);
            int first=path.SkipColumns+path.Equality.Length;
            var metadata=QueryMetadata(plan);
            List<QueryConstraint>? components=null;
            for(int i=1;i<keys.Count && first+i<layout.SearchTerms.Count;i++)
            {
                var key=keys[i];var value=values[i];
                if(StripCollation(key) is not NameExpression || !LocalExpression(key,plan,sourceIndex) ||
                    !AvailableThrough(value,plan,sourceIndex-1) || !SimpleVectorValue(value) ||
                    !IndexMatches(layout.SearchTerms[first+i],key,target,path.Source) ||
                    path.Fields[first+i].Descending!=path.Fields[first].Descending)break;
                var collation=ExpressionRuntime.ComparisonCollation(left.Values[i],right.Values[i],metadata);
                if(collation!=path.Fields[first+i].Collation)break;
                var lhs=ExpressionRuntime.AffinityOf(key,metadata);var rhs=ExpressionRuntime.AffinityOf(value,metadata);
                if(rhs is Affinity.Integer or Affinity.Real or Affinity.Numeric && lhs is not (Affinity.Integer or Affinity.Real or Affinity.Numeric) ||
                    rhs==Affinity.Text && lhs is null)break;
                Affinity affinity=lhs is Affinity.Integer or Affinity.Real?Affinity.Numeric:lhs??Affinity.Blob;
                if(lhs==Affinity.Text && rhs is not null && rhs is not (Affinity.Numeric or Affinity.Integer or Affinity.Real))affinity=Affinity.Blob;
                (components??=[term]).Add(new(key,term.Operator,[value]){Collation=collation,KeyAffinity=affinity});
            }
            return components?.ToArray();
        }
    }

    private static bool SimpleVectorValue(SqlExpression value)=>StripCollation(value) is
        LiteralExpression or ParameterExpression or NameExpression or UnaryExpression {Operator:"+" or "-",Operand:LiteralExpression};

    private SqlValue[] VectorBoundValues(QueryConstraint[] terms,SqlValue first,SqlValue[] bindings,SqlRow? context)
    {
        var result=new SqlValue[terms.Length];result[0]=first;
        for(int i=1;i<result.Length;i++)result[i]=ExpressionRuntime.Evaluate(this,terms[i].Values[0],context,bindings)
            .ApplyAffinity(terms[i].KeyAffinity??Affinity.Blob);
        return result;
    }

    private int CompareVectorBound(SqlValue[] record,int start,SqlValue[] bound,KeyField[] fields)
    {
        for(int i=0;i<bound.Length;i++)
        {
            int compared=SqlValue.Compare(record[start+i],bound[i],fields[start+i].Collation,ConnectionEncoding);
            if(compared!=0)return compared;
        }
        return 0;
    }
}
