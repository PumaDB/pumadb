using PumaDB.Schema;
using PumaDB.Sql;
using PumaDB.Vm;

namespace PumaDB.Api;

public sealed partial class Database
{
    // expr.c's aggregate analysis shares identical calls, including calls with
    // volatile arguments. SQL normalization that drops collations, qualifiers,
    // FILTER or DISTINCT is not a safe key for this comparison.
    internal bool SameAggregateExpression(SqlExpression? left,SqlExpression? right,SelectPlan plan,bool matchOwner=true)
    {
        if(ReferenceEquals(left,right))return true;
        return (left,right) switch
        {
            (LiteralExpression a,LiteralExpression b)=>a.Value.Type==b.Value.Type && a.Value.NumericBits==b.Value.NumericBits && a.Value.Encoding==b.Value.Encoding && a.Value.Bytes.SequenceEqual(b.Value.Bytes),
            (NameExpression a,NameExpression b)=>SameAggregateColumn(a,b,plan),
            (ParameterExpression a,ParameterExpression b)=>a.Index==b.Index,
            (UnaryExpression a,UnaryExpression b)=>a.Operator==b.Operator && SameAggregateExpression(a.Operand,b.Operand,plan),
            (BinaryExpression a,BinaryExpression b)=>a.Operator==b.Operator && SameAggregateExpression(a.Left,b.Left,plan) && SameAggregateExpression(a.Right,b.Right,plan),
            (CollateExpression a,CollateExpression b)=>SchemaNames.Equal(a.Collation,b.Collation) && SameAggregateExpression(a.Operand,b.Operand,plan),
            (CastExpression a,CastExpression b)=>SchemaNames.Equal(a.TypeName,b.TypeName) && SameAggregateExpression(a.Operand,b.Operand,plan),
            (CallExpression a,CallExpression b)=>!a.IsWindow && !b.IsWindow && a.Distinct==b.Distinct && (!matchOwner || a.AggregateOwnerDepth==b.AggregateOwnerDepth) &&
                ReferenceEquals(a.VirtualFunction,b.VirtualFunction) && SchemaNames.Equal(a.Name,b.Name) && SameAggregateArguments(a.Arguments,b.Arguments,plan) &&
                SameAggregateExpression(a.Filter,b.Filter,plan) && SameAggregateOrder(a.AggregateOrder,b.AggregateOrder,plan),
            (RowExpression a,RowExpression b)=>SameAggregateArguments(a.Values,b.Values,plan),
            (RowValueElementExpression a,RowValueElementExpression b)=>a.Index==b.Index && a.Count==b.Count && SameAggregateExpression(a.Operand,b.Operand,plan),
            (BetweenExpression a,BetweenExpression b)=>a.Negated==b.Negated && SameAggregateExpression(a.Operand,b.Operand,plan) && SameAggregateExpression(a.Lower,b.Lower,plan) && SameAggregateExpression(a.Upper,b.Upper,plan),
            (InExpression a,InExpression b)=>a.Negated==b.Negated && SameAggregateExpression(a.Operand,b.Operand,plan) && SameAggregateArguments(a.Values,b.Values,plan) && SameAggregateExpression(a.Query,b.Query,plan),
            (LikeExpression a,LikeExpression b)=>a.Negated==b.Negated && a.Operator==b.Operator && ReferenceEquals(a.VirtualFunction,b.VirtualFunction) && SameAggregateExpression(a.Operand,b.Operand,plan) && SameAggregateExpression(a.Pattern,b.Pattern,plan) && SameAggregateExpression(a.Escape,b.Escape,plan),
            (ExistsExpression a,ExistsExpression b)=>SameAggregateExpression(a.Query,b.Query,plan),
            // sqlite3ExprCompare treats independently bound SELECTs as
            // different, even when their text is identical.
            (CaseExpression a,CaseExpression b)=>SameAggregateCase(a,b,plan),
            _=>false
        };
    }
    private bool SameAggregateColumn(NameExpression left,NameExpression right,SelectPlan plan)
    {
        // The resolver already owns these short name vectors. Comparing them
        // directly avoids enumerators for each window order/partition pair.
        bool same=left.Parts.Count==right.Parts.Count;
        for(int i=0;same && i<left.Parts.Count;i++)same=SchemaNames.Equal(left.Parts[i],right.Parts[i]);
        if(same)return true;
        int a=QuerySource(left,plan),b=QuerySource(right,plan);
        if(a<0 || a!=b)return false;
        var table=SourceTable(plan.Sources[a]);
        int Column(NameExpression name)
        {
            int column=name.ColumnIn(table);
            if(column>=0)return column;
            return !table.WithoutRowid && (SchemaNames.Equal(name.Parts[^1],"rowid") || SchemaNames.Equal(name.Parts[^1],"oid") || SchemaNames.Equal(name.Parts[^1],"_rowid_"))?table.RowidAlias:-2;
        }
        int ordinal=Column(left);return ordinal>=-1 && ordinal==Column(right);
    }
    private bool SameAggregateArguments(IReadOnlyList<SqlExpression> a,IReadOnlyList<SqlExpression> b,SelectPlan plan)
    {if(a.Count!=b.Count)return false;for(int i=0;i<a.Count;i++)if(!SameAggregateExpression(a[i],b[i],plan))return false;return true;}
    private bool SameAggregateOrder(OrderTerm[]? a,OrderTerm[]? b,SelectPlan plan)
    {
        if(ReferenceEquals(a,b))return true;if(a is null || b is null || a.Length!=b.Length)return false;
        for(int i=0;i<a.Length;i++)if(a[i].Descending!=b[i].Descending || a[i].NullsFirst!=b[i].NullsFirst || !SameAggregateExpression(a[i].Expression,b[i].Expression,plan))return false;
        return true;
    }
    private bool SameAggregateCase(CaseExpression a,CaseExpression b,SelectPlan plan)
    {
        if(a.Arms.Count!=b.Arms.Count || !SameAggregateExpression(a.Operand,b.Operand,plan) || !SameAggregateExpression(a.Else,b.Else,plan))return false;
        for(int i=0;i<a.Arms.Count;i++)if(!SameAggregateExpression(a.Arms[i].When,b.Arms[i].When,plan) || !SameAggregateExpression(a.Arms[i].Then,b.Arms[i].Then,plan))return false;
        return true;
    }
}
