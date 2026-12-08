using PumaDB.Api;
using PumaDB.Values;

namespace PumaDB.SqliteParity;

internal sealed partial class TclWorker
{
    // ext/misc/wholenumber.c is a native test-input module, not a production
    // extension. Preserve its integer coercions, bound selection and rowids.
    private sealed class WholeNumberFixtureModule : VirtualTableModule
    {
        public override VirtualTable Connect(VirtualTableContext context, IReadOnlyList<string> arguments)
            => new WholeNumberFixtureTable();
    }

    private sealed class WholeNumberFixtureTable : VirtualTable
    {
        public override string Declaration => "CREATE TABLE x(value)";
        public override bool Innocuous => true;
        public override void BestIndex(VirtualIndexInfo info)
        {
            VirtualConstraint? lower = null, upper = null;
            int mask = 0;
            foreach (var constraint in info.Constraints)
            {
                if (!constraint.Usable) continue;
                if (lower is null && constraint.Operator is VirtualConstraintOperator.GreaterThan or VirtualConstraintOperator.GreaterOrEqual)
                {
                    lower = constraint;
                    mask |= constraint.Operator == VirtualConstraintOperator.GreaterThan ? 1 : 2;
                }
                if (upper is null && constraint.Operator is VirtualConstraintOperator.LessThan or VirtualConstraintOperator.LessOrEqual)
                {
                    upper = constraint;
                    mask |= constraint.Operator == VirtualConstraintOperator.LessThan ? 4 : 8;
                }
            }
            int argument = 1;
            if (lower is not null) { lower.ArgumentIndex = argument++; lower.Omit = true; }
            if (upper is not null) { upper.ArgumentIndex = argument; upper.Omit = true; }
            info.IndexNumber = mask;
            info.EstimatedCost = upper is null ? 1e99 : lower is null ? 5 : 1;
            info.OrderByConsumed = info.OrderBy.Count == 1 && !info.OrderBy[0].Descending;
        }
        public override VirtualTableCursor Open() => new WholeNumberFixtureCursor();
    }

    private sealed class WholeNumberFixtureCursor : VirtualTableCursor
    {
        private long _current, _last;
        public override bool Eof => _current > _last || _current == 0;
        public override long RowId => _current;
        public override SqlValue Column(int ordinal) => ordinal == 0
            ? SqlValue.FromInteger(_current) : throw new InvalidDataException("Unknown wholenumber column");
        public override void Next() => _current++;
        public override void Filter(int number, string? text, IReadOnlyList<VirtualTableArgument> arguments)
        {
            _current = 1; _last = uint.MaxValue;
            int position = 0;
            long Input()
            {
                var argument = arguments[position++];
                if (argument.InValues is not null) throw new InvalidDataException("wholenumber requires ordinary range arguments");
                return argument.Value.ToInteger();
            }
            if ((number & 3) != 0)
            {
                long value = Input();
                if (value <= _last && (number & 1) != 0) value++;
                if (value > _current && value <= _last) _current = value;
            }
            if ((number & 12) != 0)
            {
                long value = Input();
                if (value > 0 && (number & 4) != 0) value--;
                if (value >= _current && value < _last) _last = value;
            }
        }
    }
}
