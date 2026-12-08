using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Sql;
using PumaDB.Values;

namespace PumaDB.SqliteParity;

internal sealed partial class TclWorker
{
    // ext/fts5/fts5_test_tok.c: expose the owned tokenizer's real callback
    // tokens, offsets and colocated positions through the original table API.
    private sealed class FtsTokenizeModule(Database database) : VirtualTableModule
    {
        public override VirtualTable Connect(VirtualTableContext context, IReadOnlyList<string> arguments)
        {
            string[] args = arguments.Select(value => SqlText.UnquoteString(value.Trim())).ToArray();
            try
            {
                return new FtsTokenizeTable(database.CreateFtsTokenizer(args.Length == 0 ? "unicode61" : args[0], args.Skip(1).ToArray()));
            }
            catch (EngineException) { throw new EngineException(ResultCode.Error, "vtable constructor failed: " + context.Name); }
        }
    }

    private sealed class FtsTokenizeTable(FtsTokenizer tokenizer) : VirtualTable
    {
        public override string Declaration => "CREATE TABLE x(input HIDDEN, token, start, end, position)";
        public override void BestIndex(VirtualIndexInfo info)
        {
            foreach (var constraint in info.Constraints)
                if (constraint.Column == 0 && constraint.Operator == VirtualConstraintOperator.Equal && constraint.Usable)
                {
                    constraint.ArgumentIndex = 1;
                    constraint.Omit = true;
                    info.IndexNumber = 1;
                    info.EstimatedCost = 1;
                    return;
                }
            info.EstimatedCost = 1e9;
        }
        public override VirtualTableCursor Open() => new FtsTokenizeCursor(tokenizer);
        public override void Dispose() => tokenizer.Dispose();
    }

    private sealed class FtsTokenizeCursor(FtsTokenizer tokenizer) : VirtualTableCursor
    {
        private readonly List<SqlValue[]> _rows = [];
        private int _at;
        public override bool Eof => _at >= _rows.Count;
        public override long RowId => _at + 1;
        public override SqlValue Column(int ordinal) => _rows[_at][ordinal];
        public override void Next() => _at++;
        public override void Dispose() => _rows.Clear();
        public override void Filter(int indexNumber, string? indexString, IReadOnlyList<VirtualTableArgument> arguments)
        {
            _rows.Clear(); _at = 0;
            if (indexNumber != 1) throw new EngineException(ResultCode.Error, "SQL logic error");
            var value = arguments[0].Value;
            byte[] bytes = value.Type == StorageClass.Null ? [] : value.Cast(Affinity.Text).Bytes.ToArray();
            // The test table's xColumn returns NUL-terminated text, while its
            // tokenizer receives all counted bytes, just like the C fixture.
            static SqlValue Text(ReadOnlySpan<byte> bytes)
            {
                int nul = bytes.IndexOf((byte)0);
                return SqlValue.FromOwnedBytes(StorageClass.Text, (nul < 0 ? bytes : bytes[..nul]).ToArray());
            }
            SqlValue input = Text(bytes);
            int position = -1;
            tokenizer.Tokenize(bytes, new((FtsTokenizeFlags)0), (token, start, end, flags) =>
            {
                if (_rows.Count == 0 || (flags & FtsTokenFlags.Colocated) == 0) position++;
                _rows.Add([input, Text(token), SqlValue.FromInteger(start), SqlValue.FromInteger(end), SqlValue.FromInteger(position)]);
            });
        }
    }
}
