using System.Globalization;
using System.Text;
using PumaDB.Api;
using PumaDB.Values;

namespace PumaDB.SqliteParity;

internal sealed partial class TclWorker
{
    // ext/misc/qpvtab.c exposes the actual successful BestIndex proposal as
    // rows. Keeping that snapshot in IndexString gives each cursor its own
    // proposal even when planning considers several alternatives.
    private sealed class QueryPlanFixtureModule : VirtualTableModule
    {
        public override bool EponymousOnly => true;
        public override VirtualTable Connect(VirtualTableContext context, IReadOnlyList<string> arguments) => new QueryPlanFixture();
    }

    private sealed class QueryPlanFixture : VirtualTable
    {
        private static readonly string[] Names = ["vn", "ix", "cn", "op", "ux", "rhs", "a", "b", "c", "d", "e", "flags", ""];
        public override string Declaration => "CREATE TABLE x(vn TEXT,ix INT,cn TEXT,op INT,ux BOOLEAN,rhs TEXT,a,b,c,d,e,flags INT HIDDEN)";
        public override void BestIndex(VirtualIndexInfo info)
        {
            var text = new StringBuilder();
            text.Append(CultureInfo.InvariantCulture, $"nConstraint,{info.Constraints.Count},,,,\n");
            int flags = 0;
            for (int i = 0; i < info.Constraints.Count; i++)
            {
                var c = info.Constraints[i];
                if (c.Column == 11 && c.Usable && c.RightHandSide is { } rhs) flags = (int)rhs.ToInteger();
                int column = c.Operator is VirtualConstraintOperator.Limit or VirtualConstraintOperator.Offset ? 12 : c.Column;
                string name = column < 0 ? "rowid" : Names[column];
                text.Append(CultureInfo.InvariantCulture, $"aConstraint,{i},{name},{Code(c.Operator)},{(c.Usable ? 1 : 0)},{Value(c.RightHandSide)}\n");
            }
            int argument = 0;
            foreach (var c in info.Constraints)
            {
                int column = c.Operator is VirtualConstraintOperator.Limit or VirtualConstraintOperator.Offset ? 12 : c.Column;
                if (column < 6 || !c.Usable) continue;
                c.ArgumentIndex = ++argument;
                c.Omit = column <= 11 || (flags & 4) != 0;
            }
            text.Append(CultureInfo.InvariantCulture, $"nOrderBy,{info.OrderBy.Count},,,,\n");
            for (int i = 0; i < info.OrderBy.Count; i++)
            {
                var o = info.OrderBy[i];
                text.Append(CultureInfo.InvariantCulture, $"aOrderBy,{i},{(o.Column < 0 ? "rowid" : Names[o.Column])},{(o.Descending ? 1 : 0)},,\n");
            }
            info.IndexNumber = flags;
            info.OrderByConsumed = (flags & 2) != 0;
            text.Append(CultureInfo.InvariantCulture, $"sqlite3_vtab_distinct,{info.DistinctMode},,,,\nidxFlags,0,,,,\ncolUsed,{unchecked((int)info.ColumnsUsed)},,,,\nidxNum,{flags},,,,\norderByConsumed,{(info.OrderByConsumed ? 1 : 0)},,,,\n");
            info.IndexString = text.ToString();
            info.EstimatedCost = info.EstimatedRows = 10;
        }
        private static int Code(VirtualConstraintOperator op) => op switch
        {
            VirtualConstraintOperator.Equal => 2, VirtualConstraintOperator.GreaterThan => 4,
            VirtualConstraintOperator.LessOrEqual => 8, VirtualConstraintOperator.LessThan => 16,
            VirtualConstraintOperator.GreaterOrEqual => 32, VirtualConstraintOperator.Match => 64,
            VirtualConstraintOperator.Like => 65, VirtualConstraintOperator.Glob => 66,
            VirtualConstraintOperator.Regexp => 67, VirtualConstraintOperator.NotEqual => 68,
            VirtualConstraintOperator.IsNot => 69, VirtualConstraintOperator.IsNotNull => 70,
            VirtualConstraintOperator.IsNull => 71, VirtualConstraintOperator.Is => 72,
            VirtualConstraintOperator.Limit => 73, VirtualConstraintOperator.Offset => 74,
            _ => (int)op
        };
        private static string Value(SqlValue? value)
        {
            if (value is not { } v) return "";
            return v.Type switch
            {
                StorageClass.Null => "NULL", StorageClass.Integer => v.Integer.ToString(CultureInfo.InvariantCulture),
                StorageClass.Real => SqliteUtilities.Format("%!f", v),
                StorageClass.Blob => "x'" + Convert.ToHexStringLower(v.Bytes) + "'",
                _ => "'" + v.GetText().Split('\0')[0].Replace('\n', ' ').Replace("'", "''", StringComparison.Ordinal) + "'"
            };
        }
        public override VirtualTableCursor Open() => new QueryPlanCursor();
    }

    private sealed class QueryPlanCursor : VirtualTableCursor
    {
        private string[] _rows = [];
        private int _index, _flags, _offset;
        public override bool Eof => _index >= _rows.Length;
        public override long RowId => _offset;
        public override void Filter(int indexNumber, string? indexString, IReadOnlyList<VirtualTableArgument> arguments)
        {
            _rows = indexString!.TrimEnd('\n').Split('\n');
            _index = _offset = 0;
            _flags = indexNumber;
        }
        public override void Next() { _offset += Encoding.UTF8.GetByteCount(_rows[_index++]) + 1; }
        public override SqlValue Column(int ordinal)
        {
            if (ordinal is >= 6 and <= 10)
                return (_flags & 1) != 0 ? SqlValue.FromInteger(ordinal - 5) : SqlValue.FromText(((char)('a' + ordinal - 6)).ToString());
            if (ordinal == 11) return SqlValue.FromInteger(_flags);
            string field = _rows[_index].Split(',', 6)[ordinal];
            if (field.Length == 0) return SqlValue.Null;
            return ordinal is 1 or 3 or 4 ? SqlValue.FromInteger(long.Parse(field, CultureInfo.InvariantCulture)) : SqlValue.FromText(field);
        }
    }
}
