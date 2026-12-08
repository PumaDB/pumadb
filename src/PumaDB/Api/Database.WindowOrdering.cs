using PumaDB.Sql;
using PumaDB.Vm;

namespace PumaDB.Api;

public sealed partial class Database
{
    private OrderTerm[] WindowInputOrder(SelectPlan plan, WindowSpec window)
    {
        // sqlite3WindowRewrite orders its input by PARTITION followed by ORDER
        // BY, omitting repeated expressions. The outer SELECT's order is a
        // separate requirement and cannot determine this input traversal.
        if (window.Partition.Length == 0) return window.Order;
        var order = new OrderTerm[window.Partition.Length + window.Order.Length];
        int count = 0;
        foreach (var expression in window.Partition) order[count++] = new(expression, false, null);
        foreach (var term in window.Order)
        {
            bool duplicate = false;
            for (int i = 0; i < count; i++)
                if (SameAggregateExpression(order[i].Expression, term.Expression, plan)) { duplicate = true; break; }
            if (!duplicate) order[count++] = term;
        }
        if (count != order.Length) Array.Resize(ref order, count);
        return order;
    }

    private OrderTerm[] WindowAccessOrder(SelectPlan plan)
    {
        var windows = PrepareWindows(plan, QueryMetadata(plan));
        return windows.Length == 0 ? [] : windows[^1].InputOrder;
    }

    private bool WindowOrderPrefix(SelectPlan plan, OrderTerm[] available, OrderTerm[] required)
    {
        if (required.Length > available.Length) return false;
        for (int i = 0; i < required.Length; i++)
            if (available[i].Descending != required[i].Descending || available[i].NullsFirst != required[i].NullsFirst ||
                !SameAggregateExpression(available[i].Expression, required[i].Expression, plan)) return false;
        return true;
    }

    private bool PrepareWindowOrdering(SelectPlan plan, PreparedWindow[] windows, QueryAccess? input)
    {
        if (windows.Length == 0) return false;
        var first = windows[^1].InputOrder;
        bool ordered = first.Length == 0, reverse = false;
        if (!ordered && !plan.Aggregate && plan.Sources.Length == 1 && input is not null)
        {
            ordered = QueryOrderSatisfied(input, first);
            if (!ordered && input.Virtual is null)
                ordered = reverse = QueryOrderSatisfied(input, first, reverseIndex: true);
        }
        for (int i = windows.Length - 1; i >= 0; i--)
        {
            windows[i].NeedsSort = i == windows.Length - 1 ? !ordered :
                !WindowOrderPrefix(plan, windows[i + 1].InputOrder, windows[i].InputOrder);
        }
        return reverse;
    }

    private bool WindowOutputOrdered(SelectPlan plan, PreparedWindow[] windows) =>
        windows.Length != 0 && WindowOrderPrefix(plan, windows[0].InputOrder, plan.Order);
}
