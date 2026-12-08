using PumaDB.Core;
using PumaDB.Sql;
using PumaDB.Storage;
using PumaDB.Values;
using PumaDB.Vm;
using System.Runtime.CompilerServices;

namespace PumaDB.Api;

public sealed partial class Database
{
    // select.c/updateAccumulator feeds prepared registers to AggStep inside
    // the access loop. These execution-owned states do the same for pure
    // numeric aggregates; DISTINCT, ordered aggregates, callbacks and the
    // min/max bare-row flag keep the general implementation.
    private struct ScanAggregate
    {
        internal string Name;
        internal BoundExpression? Argument, Filter, Fraction;
        internal int Column;
        internal bool Star, ConstantFraction, Count;
        internal SqlValue FractionValue;
        internal PercentileAccumulator? Percentile;
        private SumAccumulator _sum;
        private long _count;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal void Step(SqlRow row, SqlValue[] values, SqlValue[] bindings)
        {
            if (Filter is not null && Filter.Truth(row, bindings) != true) return;
            // countStep receives no operand for COUNT(*). Avoid constructing
            // an unused SQL cell and dispatching its storage class per input.
            if (Star) { _count++; return; }
            SqlValue value = Column >= 0 ? values[Column] : Argument!.Evaluate(row, bindings);
            if (Percentile is not null)
            {
                if (ConstantFraction) Percentile.StepConstant(in value, in FractionValue);
                else Percentile.Step(value, Fraction!.Evaluate(row, bindings));
            }
            else if (Count) { if (value.Type != StorageClass.Null) _count++; }
            else _sum.Step(value);
        }
        internal SqlValue Value() => Percentile is not null ? Percentile.Value() :
            Name == "count" ? SqlValue.FromInteger(_count) : _sum.Value(Name);
        internal void Reset() { _count = 0; _sum = default; Percentile?.ResetGroup(); }
    }

    private static ScanAggregate[]? BindScanAggregates(SelectPlan plan, PreparedAggregates prepared,
        SqlRow metadata, SqlValue[] bindings)
    {
        var calls = prepared.Calls;
        if (calls.Length == 0) return null;
        ScanAggregate[]? result = null;
        for (int i = 0; i < calls.Length; i++)
        {
            var call = calls[i]; string name = call.Name.ToLowerInvariant();
            if (call.Function is not null || call.Distinct || call.AggregateOrder is { Length: > 0 } ||
                name is not ("count" or "sum" or "avg" or "total") && !PercentileAccumulator.IsFunction(name)) return null;
            bool star = name == "count" && (call.Arguments.Count == 0 || call.Arguments[0] is NameExpression { Parts: var parts } && parts[^1] == "*");
            var argument = star ? null : plan.BoundOperands?.GetValueOrDefault(call.Arguments[0]);
            var filter = call.Filter is null ? null : plan.BoundOperands?.GetValueOrDefault(call.Filter);
            if (!star && argument is null || call.Filter is not null && filter is null) return null;
            var fraction = call.Arguments.Count < 2 ? null : plan.BoundOperands?.GetValueOrDefault(call.Arguments[1]);
            bool percentile = PercentileAccumulator.IsFunction(name);
            if (percentile && name != "median" && fraction is null) return null;
            SqlValue p = default;
            bool constant = name == "median" || fraction?.TryConstant(bindings, out p) == true;
            (result ??= new ScanAggregate[calls.Length])[i] = new()
            {
                Name = name, Argument = argument, Column = argument?.SingleColumn(metadata) ?? -1,
                Star = star, Count = name == "count", Filter = filter, Fraction = fraction, ConstantFraction = constant,
                FractionValue = p, Percentile = percentile ? new(name) : null
            };
        }
        return result;
    }

    private static bool CanScanAggregate(QueryAccess path) => path is
        { Virtual: null, Automatic: null, Alternatives: null, SkipColumns: 0, RequiredColumns: not null, Table: { View: null } } &&
        !path.Table.Table.WithoutRowid && (path.Index is null || path.Covering) &&
        path.Lower?.LikeBlobs != true && path.Upper?.LikeBlobs != true &&
        Array.TrueForAll(path.Equality, term => term.Query is null && term.Values.Length == 1);

    private static BoundExpression? BindAggregateIndexOperand(QueryAccess path, SqlExpression expression,
        SqlRow metadata, TextEncoding encoding)
    {
        // Immutable operands belong to the access path, including repeated
        // correlated scans. A static helper keeps path/encoding out of a
        // captured iterator frame used by every subsequent input row.
        var operands = path.IndexOperands;
        if (!operands.TryGetValue(expression, out var bound))
        {
            bound = BoundExpression.TryCreate(expression, metadata, path.IndexColumns, encoding);
            operands.Add(expression, bound);
        }
        return bound;
    }

    private IEnumerable<SqlRow> AggregateScanRows(SelectPlan plan, QueryAccess path, PreparedAggregates prepared,
        ScanAggregate[] states, SqlValue[] bindings, SqlRow metadata, SqlRow? outer, SqlExpression? predicate,
        QueryKeyComparer groups)
    {
        var target = path.Table!; MarkSchemaRead(target.Schema);
        var tree = target.Schema.Tree; var encoding = tree.Encoding;
        var values = new SqlValue[path.ValueCount];
        var row = SqlRow.Single(target.Table, 0, values, path.Source.Alias, outer);
        var key = new SqlValue[plan.GroupBy.Length]; var previous = new SqlValue[key.Length];
        SqlRow? representative = null;

        SqlValue Bound(QueryConstraint term)
        {
            var value = term.BoundValue is { } bound && outer is not null ? bound.Evaluate(outer, bindings) :
                ExpressionRuntime.Evaluate(this, term.Values[0], outer, bindings);
            var affinity = term.KeyAffinity ?? ExpressionRuntime.AffinityOf(term.Key, metadata) ?? Affinity.Blob;
            return value.ApplyAffinity(affinity is Affinity.Integer or Affinity.Real ? Affinity.Numeric : affinity);
        }
        var prefix = new SqlValue[path.Equality.Length]; bool empty = false;
        for (int i = 0; i < prefix.Length; i++)
        { prefix[i] = Bound(path.Equality[i]); empty |= prefix[i].Type == StorageClass.Null && path.Equality[i].Operator != "IS"; }
        SqlValue? lower = path.Lower is null ? null : Bound(path.Lower), upper = path.Upper is null ? null : Bound(path.Upper);
        empty |= lower is { Type: StorageClass.Null } || upper is { Type: StorageClass.Null };
        bool reverse = plan.BindingState?.Properties?.Reverse == true;
        bool descending = path.Index is not null && prefix.Length < path.Index.Terms.Count && path.Index.Terms[prefix.Length].Descending;
        if(reverse)descending=!descending;
        SqlValue? first = descending ? upper : lower, last = descending ? lower : upper;
        var firstTerm = descending ? path.Upper : path.Lower; var lastTerm = descending ? path.Lower : path.Upper;
        var index = path.Index is null ? null : tree.CreateIndexReadCursor(path.Index.RootPage, path.Fields);
        var table = index is null ? tree.CreateReadCursor(target.Table.RootPage) : null;
        var cells = index is null ? [] : new SqlValue[path.Fields.Length];
        // OP_Column addresses the covering cursor directly. Ungrouped pure
        // aggregates need a logical table row only once for bare output values.
        bool indexOperands = index is not null && predicate is null && path.ResidualOn is null && path.ExpressionOutputs is null;
        BoundExpression?[]? indexGroups=null;
        if(indexOperands && key.Length!=0)
        {
            // A capturing Select lambda hoists path/metadata/encoding into a
            // closure for the entire iterator, including ordinary table scans.
            // Keep this grouped-index preparation outside those row accesses.
            indexGroups=new BoundExpression?[key.Length];
            for(int i=0;i<indexGroups.Length;i++)
            {
                indexGroups[i]=BindAggregateIndexOperand(path,plan.GroupBy[i],metadata,encoding);
                if(indexGroups[i] is null)indexOperands=false;
            }
        }
        if(indexOperands)
        {
            for(int i=0;i<states.Length;i++)
            {
                var call=prepared.Calls[i];ref var state=ref states[i];
                if(!state.Star){state.Argument=BindAggregateIndexOperand(path,call.Arguments[0],metadata,encoding);state.Column=state.Argument?.SingleColumn(metadata)??-1;if(state.Argument is null)indexOperands=false;}
                if(call.Filter is not null){state.Filter=BindAggregateIndexOperand(path,call.Filter,metadata,encoding);if(state.Filter is null)indexOperands=false;}
                if(state.Percentile is not null && !state.ConstantFraction){state.Fraction=BindAggregateIndexOperand(path,call.Arguments[1],metadata,encoding);if(state.Fraction is null)indexOperands=false;}
            }
            // The incoming states are private and have not consumed input.
            // Only an operand outside the covering cursor needs restoration;
            // ordinary scans need no speculative accumulator-array clone.
            if(!indexOperands)states=BindScanAggregates(plan,prepared,metadata,bindings)!;
        }
        var indexRow = path.IndexPredicate is null && !indexOperands ? null : SqlRow.Single(target.Table, 0, cells, path.Source.Alias);
        long bookmark = 0;
        bool found = false;
        if (!empty)
        {
            if (index is not null)
            {
                SqlValue[] seek = first is { } start ? [..prefix, start] : prefix;
                found = reverse ? index.SeekReverse(seek, beforePrefix: firstTerm?.Operator is "<" or ">") :
                    index.Seek(seek, afterPrefix: firstTerm?.Operator is "<" or ">");
            }
            else if (prefix.Length == 0) found = table!.SeekPosition(lower is { Type: StorageClass.Integer or StorageClass.Real } lo ? lo.ToInteger() : long.MinValue);
            else
            {
                var value = prefix[0].ApplyAffinity(Affinity.Numeric);
                if (value.Type is StorageClass.Integer or StorageClass.Real && SqlValue.Compare(value, SqlValue.FromInteger(value.ToInteger())) == 0)
                    found = table!.SeekPosition(value.ToInteger());
            }
        }
        SqlRow Finish()
        {
            var result = representative!;
            result.AggregateValues = new(ReferenceEqualityComparer.Instance);
            for (int i = 0; i < states.Length; i++) result.AggregateValues.Add(prepared.Calls[i], states[i].Value());
            foreach (var alias in prepared.Aliases) result.AggregateValues.Add(alias.Duplicate, result.AggregateValues[alias.Original]);
            return result;
        }
        while (found)
        {
            bool include = true; long rowid;
            if (index is not null)
            {
                if (RecordCodec.DecodeIndexInto(index.CurrentRecord(), cells, encoding) != cells.Length)
                    throw new EngineException(ResultCode.Corrupt, "Invalid index record width.");
                bool matches = true;
                for (int i = 0; i < prefix.Length; i++)
                    if (SqlValue.Compare(cells[i], prefix[i], path.Fields[i].Collation, encoding) != 0) { matches = false; break; }
                if (!matches) break;
                if ((first is not null || last is not null) && cells[prefix.Length].Type == StorageClass.Null) include = false;
                if (include && last is { } end)
                {
                    int compared = SqlValue.Compare(cells[prefix.Length], end, path.Fields[prefix.Length].Collation, encoding) * (descending ? -1 : 1);
                    if (compared > 0 || compared == 0 && lastTerm?.Operator is "<" or ">") break;
                }
                rowid = cells[^1].ToInteger();
                if (include)
                {
                    Tick();
                    include = path.IndexPredicate is null || path.IndexPredicate.Truth(indexRow!, bindings) == true;
                    if (include && !indexOperands) CopyPercentileCoveringRow(path, cells, values, rowid);
                }
            }
            else
            {
                var record = table!.CurrentRecord(out rowid); var value = SqlValue.FromInteger(rowid);
                if (prefix.Length != 0 && SqlValue.Compare(value, prefix[0]) != 0) break;
                if (upper is { } hi)
                { int c = SqlValue.Compare(value, hi); if (c > 0 || c == 0 && path.Upper!.Operator == "<") break; }
                if (lower is { } lo)
                { int c = SqlValue.Compare(value, lo); if (c < 0 || c == 0 && path.Lower!.Operator == ">") include = false; }
                if (include)
                {
                    Tick(); var decoded = DecodeAccessRow(path, record, rowid, encoding, values);
                    if (!ReferenceEquals(decoded, values)) decoded.CopyTo(values, 0);
                }
            }
            bookmark = rowid;
            if (include)
            {
                if (!path.Search) Count(StatementStatus.FullScanSteps);
                row.Parts[0].RowId = rowid;
                include = (path.ResidualOn is null || plan.BoundSourceOn!.Truth(row, bindings) == true) &&
                    (predicate is null || plan.BoundPredicate!.Truth(row, bindings) == true);
            }
            if (include)
            {
                for (int i = 0; i < key.Length; i++) key[i] = indexOperands?indexGroups![i]!.Evaluate(indexRow!,bindings):plan.BoundGroup![i]!.Evaluate(row, bindings);
                // An ungrouped accumulator has one lifetime. SQLite's AggStep
                // loop has no key comparison in this case; neither should this
                // path, especially for repeated correlated range aggregates.
                if (representative is null || key.Length!=0 && !groups.Equals(previous, key))
                {
                    if (representative is not null)
                    {
                        yield return Finish();
                        for (int i = 0; i < states.Length; i++) states[i].Reset();
                    }
                    key.CopyTo(previous, 0);
                    if(indexOperands)CopyPercentileCoveringRow(path,cells,values,rowid);
                    representative = SqlRow.Single(target.Table, rowid, (SqlValue[])values.Clone(), path.Source.Alias, outer);
                }
                for (int i = 0; i < states.Length; i++) states[i].Step(indexOperands?indexRow!:row, indexOperands?cells:values, bindings);
            }
            found = index is not null ? index.IsCurrent ? (reverse ? index.Previous() : index.Next()) :
                reverse ? index.SeekReverse(cells, beforePrefix: true) : index.Seek(cells, afterPrefix: true) :
                prefix.Length == 0 && table!.NextAfter(bookmark);
        }
        if (representative is null && key.Length == 0)
            representative = SqlRow.Single(target.Table, 0, new SqlValue[values.Length], path.Source.Alias, outer);
        if (representative is not null) yield return Finish();
    }
}
