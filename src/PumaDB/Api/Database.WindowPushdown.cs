using PumaDB.Sql;
using PumaDB.Values;
using PumaDB.Vm;

namespace PumaDB.Api;

public sealed partial class Database
{
    private SqlExpression? PushWindowPartitionTerms(SelectPlan query, IEnumerable<SqlExpression> predicates)
    {
        // select.c/pushDownWindowCheck filters whole partitions. Moving a
        // row predicate past a window would change ranks and frame contents.
        var calls = QueryExpressions(query).SelectMany(WindowCalls).ToArray();
        var partition = calls[0].WindowSpec!.Partition;
        if (partition.Length == 0) return null;
        for (int i = 1; i < calls.Length; i++)
            if (!SameAggregateArguments(partition, calls[i].WindowSpec!.Partition, query)) return null;
        var metadata = QueryMetadata(query);
        bool ConstantWithinPartition(SqlExpression expression)
        {
            foreach (var key in partition)
                if (SameAggregateExpression(expression, key, query) &&
                    ExpressionRuntime.CollationOf(key, metadata) == BuiltinCollation.Binary) return true;
            // expr.c/IsConstantOrGroupBy only trusts BINARY partition keys.
            // A finer comparison on a NOCASE/custom key could split a group.
            if (expression is LiteralExpression or ParameterExpression) return true;
            if (expression is NameExpression or SubqueryExpression or ExistsExpression or InExpression { Query: not null }) return false;
            if (expression is CallExpression call && (call.IsWindow || call.VirtualFunction is not null ||
                call.FunctionInfo is not { Scalar: true, Deterministic: true })) return false;
            foreach (var child in QueryChildren(expression)) if (!ConstantWithinPartition(child)) return false;
            return true;
        }
        SqlExpression? result = null;
        foreach (var predicate in predicates)
            if (ConstantWithinPartition(predicate)) result = AndExpression(result, predicate);
        return result;
    }
}
