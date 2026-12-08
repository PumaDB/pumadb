using PumaDB.Sql;

namespace PumaDB.Vm;

internal static partial class SqlSemanticValidator
{
    // Preserve the semantic walk's exact child set. Window/aggregate ordering
    // clauses have their own scope rules and are visited separately by binding.
    // Database.QueryChildren also visits those clauses for planner analysis.
    internal readonly struct SemanticChildren(SqlExpression expression)
    {
        private int Count=>expression switch
        {
            BinaryExpression=>2,UnaryExpression or CollateExpression or CastExpression or RowValueElementExpression=>1,
            BetweenExpression=>3,InExpression e=>1+e.Values.Count,RowExpression e=>e.Values.Count,
            LikeExpression e=>e.Escape is null?2:3,
            CallExpression e=>e.Arguments.Count+(e.Filter is null?0:1),
            CaseExpression e=>(e.Operand is null?0:1)+e.Arms.Count*2+(e.Else is null?0:1),_=>0
        };
        private SqlExpression At(int index)
        {
            switch(expression)
            {
                case BinaryExpression e:return index==0?e.Left:e.Right;
                case UnaryExpression e:return e.Operand;
                case CollateExpression e:return e.Operand;
                case CastExpression e:return e.Operand;
                case RowValueElementExpression e:return e.Operand;
                case BetweenExpression e:return index==0?e.Operand:index==1?e.Lower:e.Upper;
                case InExpression e:return index==0?e.Operand:e.Values[index-1];
                case RowExpression e:return e.Values[index];
                case LikeExpression e:return index==0?e.Operand:index==1?e.Pattern:e.Escape!;
                case CallExpression e:return index<e.Arguments.Count?e.Arguments[index]:e.Filter!;
                case CaseExpression e:
                    if(e.Operand is not null){if(index==0)return e.Operand;index--;}
                    if(index<e.Arms.Count*2)return index%2==0?e.Arms[index/2].When:e.Arms[index/2].Then;
                    return e.Else!;
                default:throw new InvalidOperationException("Invalid semantic expression child.");
            }
        }
        internal bool Any(Func<SqlExpression,bool> predicate)
        {foreach(var child in this)if(predicate(child))return true;return false;}
        public Enumerator GetEnumerator()=>new(this);
        public struct Enumerator
        {
            private readonly SemanticChildren _children;
            private readonly int _count;
            private int _index;
            internal Enumerator(SemanticChildren children){_children=children;_count=children.Count;_index=-1;}
            public SqlExpression Current=>_children.At(_index);
            public bool MoveNext()=>++_index<_count;
        }
    }
}
