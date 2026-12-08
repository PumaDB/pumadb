using PumaDB.Sql;
using PumaDB.Values;
using PumaDB.Vm;

namespace PumaDB.Api;

public sealed partial class Database
{
    private sealed class StreamingNumericWindow
    {
        internal readonly PreparedWindow Prepared;
        private readonly string _name;
        private readonly PercentileAccumulator? _percentile;
        private readonly SqlValue[] _history;
        private readonly bool _star;
        private readonly int _column;
        private SumAccumulator _sum;
        private long _count;
        private int _position, _filled;

        internal StreamingNumericWindow(PreparedWindow prepared, int history, SqlRow metadata)
        {
            Prepared = prepared; var call = prepared.Call; _name = call.Name.ToLowerInvariant();
            _percentile = PercentileAccumulator.IsFunction(_name) ? new(_name) : null;
            _history = history == 0 ? [] : new SqlValue[history];
            _star = _name == "count" && (call.Arguments.Count == 0 || call.Arguments[0] is NameExpression { Parts: var parts } && parts[^1] == "*");
            _column = _star || prepared.Arguments.Length == 0 ? -1 : prepared.Arguments[0]!.SingleColumn(metadata);
        }
        internal SqlValue Step(SqlRow row, SqlValue[] bindings)
        {
            var call = Prepared.Call;
            bool included = Prepared.Filter is null || ExpressionRuntime.Truth(Prepared.Filter.Evaluate(row, bindings)) == true;
            SqlValue value = included ? _star ? SqlValue.FromInteger(1) : _column >= 0 ? row.Values[_column] : Prepared.Arguments[0]!.Evaluate(row, bindings) : SqlValue.Null;
            if (included && _percentile is not null)
                _percentile.Step(value, call.Arguments.Count == 1 ? SqlValue.Null : Prepared.Arguments[1]!.Evaluate(row, bindings));
            else if (_percentile is null)
            {
                if (_name == "count") { if (value.Type != StorageClass.Null) _count++; }
                else
                {
                    // Retain the numeric input used by sumStep/sumInverse, not
                    // arbitrary-sized TEXT/BLOB arguments in the bounded ring.
                    value = value.NumericAffinity();
                    if (value.Type is not (StorageClass.Integer or StorageClass.Real or StorageClass.Null)) value = SqlValue.FromReal(value.ToReal());
                    _sum.Step(value);
                }
            }
            if (_history.Length != 0)
            {
                // window.c steps the incoming value before removing the value
                // leaving a ROWS frame. Preserve that order for compensated sum.
                if (_filled == _history.Length)
                {
                    var old = _history[_position];
                    if (_percentile is not null) _percentile.Inverse(old);
                    else if (_name == "count") { if (old.Type != StorageClass.Null) _count--; }
                    else _sum.Inverse(old);
                }
                else _filled++;
                _history[_position] = value;
                if (++_position == _history.Length) _position = 0;
            }
            return _percentile is not null ? _percentile.Value(false) : _name == "count" ? SqlValue.FromInteger(_count) : _sum.Value(_name);
        }
    }

    private bool TryStreamingWindows(SelectPlan plan, SqlValue[] bindings, SqlRow? outer,
        out QueryAccess? path, out StreamingNumericWindow[]? states, out BoundExpression? predicate)
    {
        path = null; states = null; predicate = null;
        if (outer is not null || plan.Aggregate || plan.Distinct || plan.Having is not null || plan.Sources.Length != 1 ||
            plan.Compounds.Length != 0 || plan.Values is not null || plan.Order.Length > 1) return false;
        var original = QueryPaths(plan)[0];
        if (original.Table is not { View: null, Virtual: null } target || target.Table.WithoutRowid ||
            original.RequiredColumns is null || original.Search || original.Source.On is not null) return false;
        bool Rowid(SqlExpression expression) => StripCollation(expression) is NameExpression n && IsRowid(target.Table, n.Parts[^1]);
        if (plan.Order.Length == 1 && (plan.Order[0].Descending || !Rowid(plan.Order[0].Expression))) return false;
        var metadata = QueryMetadata(plan);
        predicate = plan.Where is null ? null : BoundExpression.TryCreate(plan.Where, metadata, encoding: ConnectionEncoding, fixedLayout: true);
        if (plan.Where is not null && predicate is null) return false;
        var windows = PrepareWindows(plan, metadata); if (windows.Length == 0) return false;
        int[] history = new int[windows.Length]; long bytes = 256L * windows.Length;
        for (int i = 0; i < windows.Length; i++)
        {
            var prepared = windows[i]; var call = prepared.Call; var spec = call.WindowSpec!;
            string name = call.Name.ToLowerInvariant();
            if (call.Function is not null || spec.Frame != "ROWS" || spec.ExplicitExclude || spec.Partition.Length != 0 ||
                spec.Order.Length != 1 || spec.Order[0].Descending || !Rowid(spec.Order[0].Expression) ||
                spec.End.Direction != 0 || spec.Start.Direction > 0 ||
                name is not ("sum" or "avg" or "total" or "count") && !PercentileAccumulator.IsFunction(name) ||
                call.Filter is not null && prepared.Filter is null) return false;
            bool star = name == "count" && (call.Arguments.Count == 0 || call.Arguments[0] is NameExpression { Parts: var parts } && parts[^1] == "*");
            if (!star && Array.Exists(prepared.Arguments, a => a is null)) return false;
            if (spec.Start.Direction == -2)
            {
                // Unbounded numeric sums have constant state. An unbounded
                // percentile still needs the general partition memory policy.
                if (PercentileAccumulator.IsFunction(name)) return false;
            }
            else
            {
                SqlValue offset = SqlValue.FromInteger(0);
                if (spec.Start.Offset is not null &&
                    BoundExpression.TryCreate(spec.Start.Offset, metadata)?.TryConstant(bindings, out offset) != true) return false;
                offset = offset.ApplyAffinity(Affinity.Numeric); long n = offset.ToInteger();
                // Invalid offsets retain the general path's lazy error behavior,
                // including its empty-input behavior. Nothing is evaluated twice.
                if (offset.Type is not (StorageClass.Integer or StorageClass.Real) || n < 0 || n >= int.MaxValue ||
                    SqlValue.Compare(offset, SqlValue.FromInteger(n)) != 0) return false;
                history[i] = (int)n + 1;
                bytes += history[i] * (PercentileAccumulator.IsFunction(name) ? 64L : 32L);
            }
        }
        if (bytes > QueryMemoryBytes / 2) return false;
        static bool PureOutput(SqlExpression expression)
        {
            if (expression is CallExpression call) return call.IsWindow;
            if (expression is not (NameExpression or LiteralExpression or ParameterExpression or BinaryExpression or UnaryExpression or CollateExpression or CastExpression)) return false;
            foreach (var child in QueryChildren(expression)) if (!PureOutput(child)) return false;
            return true;
        }
        if (!Array.TrueForAll(plan.Columns, PureOutput)) return false;
        states = new StreamingNumericWindow[windows.Length];
        for (int i = 0; i < states.Length; i++) states[i] = new(windows[i], history[i], metadata);
        // The window's rowid order takes precedence over an unordered covering
        // index scan. Both consume the full source; selective plans stay general.
        path = original.Index is null ? original : new(original.Source, target)
        { RequiredColumns = original.RequiredColumns, RealColumns = original.RealColumns };
        return true;
    }

    private IEnumerable<SqlValue[]> StreamNumericWindows(SelectPlan plan, QueryAccess path, StreamingNumericWindow[] states,
        BoundExpression? predicate, SqlValue[] bindings, long limit, long offset)
    {
        long emitted = 0;
        // AccessIterator refreshes its rowid bookmark after a caller mutates
        // the database between Steps. Only result arrays escape this private row.
        foreach (var row in AccessIterator(path, bindings, null, null, transient: true))
        {
            Count(StatementStatus.FullScanSteps);
            if (predicate is not null && ExpressionRuntime.Truth(predicate.Evaluate(row, bindings)) != true) continue;
            row.WindowValues ??= new();
            foreach (var state in states) row.WindowValues[state.Prepared.Call] = state.Step(row, bindings);
            if (offset > 0) { offset--; continue; }
            Tick();
            var values = plan.ExistsResult ? new[] { SqlValue.FromInteger(1) } : Project(plan.Columns, row, bindings);
            yield return values;
            if (limit >= 0 && ++emitted >= limit) yield break;
        }
    }
}
