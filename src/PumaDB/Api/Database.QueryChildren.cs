using System.Collections;
using PumaDB.Sql;

namespace PumaDB.Api;

public sealed partial class Database
{
    // Planner/binder traversals visit the same AST many times. Enumerate its
    // existing child fields directly, without arrays or LINQ iterator chains.
    private static QueryChildEnumerable QueryChildren(SqlExpression expression)=>new(expression);
    private readonly struct QueryChildEnumerable(SqlExpression expression):IEnumerable<SqlExpression>
    {
        private int Count=>expression switch
        {
            BinaryExpression=>2,UnaryExpression or CollateExpression or CastExpression=>1,BetweenExpression=>3,
            InExpression e=>1+e.Values.Count,
            CallExpression e=>e.Arguments.Count+(e.Filter is null?0:1)+(e.AggregateOrder?.Length??0)+(e.WindowSpec?.Partition.Length??0)+(e.WindowSpec?.Order.Length??0),
            RowExpression e=>e.Values.Count,LikeExpression e=>e.Escape is null?2:3,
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
                case BetweenExpression e:return index==0?e.Operand:index==1?e.Lower:e.Upper;
                case InExpression e:return index==0?e.Operand:e.Values[index-1];
                case RowExpression e:return e.Values[index];
                case LikeExpression e:return index==0?e.Operand:index==1?e.Pattern:e.Escape!;
                case CallExpression e:
                    if(index<e.Arguments.Count)return e.Arguments[index];index-=e.Arguments.Count;
                    if(e.Filter is not null){if(index==0)return e.Filter;index--;}
                    if(e.AggregateOrder is { } order){if(index<order.Length)return order[index].Expression;index-=order.Length;}
                    if(e.WindowSpec is { } window){if(index<window.Partition.Length)return window.Partition[index];return window.Order[index-window.Partition.Length].Expression;}
                    break;
                case CaseExpression e:
                    if(e.Operand is not null){if(index==0)return e.Operand;index--;}
                    if(index<e.Arms.Count*2)return index%2==0?e.Arms[index/2].When:e.Arms[index/2].Then;
                    return e.Else!;
            }
            throw new InvalidOperationException("Invalid query expression child.");
        }
        public Enumerator GetEnumerator()=>new(this);
        // LINQ through IEnumerable boxes both this struct and its enumerator.
        // These hot recursive predicates can keep the traversal on the stack.
        internal bool Any(Func<SqlExpression,bool> predicate)
        {foreach(var child in this)if(predicate(child))return true;return false;}
        internal bool All(Func<SqlExpression,bool> predicate)
        {foreach(var child in this)if(!predicate(child))return false;return true;}
        IEnumerator<SqlExpression> IEnumerable<SqlExpression>.GetEnumerator()=>GetEnumerator();
        IEnumerator IEnumerable.GetEnumerator()=>GetEnumerator();
        public struct Enumerator: IEnumerator<SqlExpression>
        {
            private readonly QueryChildEnumerable _children;
            private readonly int _count;
            private int _index;
            internal Enumerator(QueryChildEnumerable children){_children=children;_count=children.Count;_index=-1;}
            public SqlExpression Current=>_children.At(_index);
            object IEnumerator.Current=>Current;
            public bool MoveNext()=>++_index<_count;
            public void Dispose(){}
            public void Reset()=>_index=-1;
        }
    }
}
