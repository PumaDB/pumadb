using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Sql;
using PumaDB.Values;
namespace PumaDB.Extensions;
internal sealed class FtsTokenizeModule:VirtualTableModule
{
    public override VirtualTable Connect(VirtualTableContext context,IReadOnlyList<string> arguments)
        =>new TokenTable(context.Database.OpenTokenizer(arguments.Count==0?"simple":SqlText.UnquoteIdentifier(arguments[0]),arguments.Skip(1).Select(SqlText.UnquoteString).ToArray(),false));
    private sealed class TokenTable(FtsTokenizer tokenizer):VirtualTable
    {
        public override string Declaration=>"CREATE TABLE x(input,token,start,end,position)";
        public override bool Innocuous=>true;
        public override void BestIndex(VirtualIndexInfo info)
        {var c=info.Constraints.FirstOrDefault(c=>c.Usable && c.Column==0 && c.Operator==VirtualConstraintOperator.Equal);if(c is not null){c.ArgumentIndex=1;c.Omit=true;info.IndexNumber=1;info.EstimatedCost=1;info.EstimatedRows=100;}else info.EstimatedCost=1e99;}
        public override VirtualTableCursor Open()=>new TokenCursor(tokenizer);
        public override void Dispose()=>tokenizer.Dispose();
    }
    private sealed class TokenCursor(FtsTokenizer tokenizer):VirtualTableCursor
    {
        private readonly List<SqlValue[]> _rows=[];private int _at;
        public override bool Eof=>_at>=_rows.Count;
        public override long RowId=>_at+1;
        public override SqlValue Column(int ordinal)=>_rows[_at][ordinal];
        public override void Next()=>_at++;
        public override void Filter(int indexNumber,string? indexString,IReadOnlyList<VirtualTableArgument> args)
        {
            _rows.Clear();_at=0;if(indexNumber==0)throw FtsConfig.Error("SQL logic error");var input=args[0].Value.Cast(Affinity.Text).OwnedCopy();int position=-1;
            tokenizer.Tokenize(input.Bytes,new(FtsTokenizeFlags.Auxiliary),(token,start,end,flags)=>{if((flags&FtsTokenFlags.Colocated)==0)position++;_rows.Add([input,SqlValue.FromText(token),SqlValue.FromInteger(start),SqlValue.FromInteger(end),SqlValue.FromInteger(position)]);});
        }
        public override void Dispose()=>_rows.Clear();
    }
}
internal sealed class FtsAuxModule : VirtualTableModule
{
    public override VirtualTable Connect(VirtualTableContext context, IReadOnlyList<string> arguments)
    {
        if (arguments.Count != 1 && (arguments.Count != 2 || !context.Schema.Equals("temp", StringComparison.OrdinalIgnoreCase)))
            throw FtsConfig.Error("invalid arguments to fts4aux constructor");
        return new AuxTable(context.Database, arguments.Count == 1 ? context.Schema : SqlText.UnquoteString(arguments[0]),
            SqlText.UnquoteString(arguments[^1]));
    }

    private sealed class AuxTable(Database db, string schema, string name) : VirtualTable
    {
        public override string Declaration => "CREATE TABLE x(term,col,documents,occurrences,languageid HIDDEN)";

        public override void BestIndex(VirtualIndexInfo info)
        {
            VirtualConstraint? equal = null, lower = null, upper = null, language = null, column = null;
            foreach (var constraint in info.Constraints)
            {
                if (!constraint.Usable || constraint.IsIn || !constraint.Collation.Equals("BINARY", StringComparison.OrdinalIgnoreCase)) continue;
                if (constraint.Column == 0)
                {
                    switch (constraint.Operator)
                    {
                        case VirtualConstraintOperator.Equal: equal = constraint; break;
                        case VirtualConstraintOperator.GreaterThan or VirtualConstraintOperator.GreaterOrEqual: lower = constraint; break;
                        case VirtualConstraintOperator.LessThan or VirtualConstraintOperator.LessOrEqual: upper = constraint; break;
                    }
                }
                else if (constraint.Operator == VirtualConstraintOperator.Equal)
                {
                    if (constraint.Column == 4) language = constraint;
                    if (constraint.Column == 1) column = constraint;
                }
            }
            int argument = 0;
            info.EstimatedCost = 20000;
            if (equal is not null)
            {
                equal.ArgumentIndex = ++argument; info.IndexNumber = 1; info.EstimatedCost = 5;
            }
            else
            {
                if (lower is not null) { lower.ArgumentIndex = ++argument; info.IndexNumber |= 2; info.EstimatedCost /= 2; }
                if (upper is not null) { upper.ArgumentIndex = ++argument; info.IndexNumber |= 4; info.EstimatedCost /= 2; }
            }
            // As in fts3auxBestIndexMethod, keep SQL residuals: range probes
            // include their boundary and language arguments can be nonnumeric.
            if (language is not null) { language.ArgumentIndex = ++argument; info.EstimatedCost--; }
            if (column is not null) column.ArgumentIndex = ++argument;
            info.IndexString = (language is null ? "" : "l") + (column is null ? "" : "c");
            info.OrderByConsumed = info.OrderBy.Count == 1 && info.OrderBy[0].Column == 0 && !info.OrderBy[0].Descending;
        }

        public override VirtualTableCursor Open() => new AuxCursor(db, schema, name);
    }

    private sealed class AuxCursor(Database db, string schema, string name) : VirtualTableCursor
    {
        private readonly List<SqlValue[]> _rows = [];
        private int _at;
        public override bool Eof => _at >= _rows.Count;
        public override long RowId => _at + 1;
        public override SqlValue Column(int ordinal) => _rows[_at][ordinal];
        public override void Next() => _at++;

        public override void Filter(int indexNumber, string? indexString, IReadOnlyList<VirtualTableArgument> args)
        {
            _rows.Clear(); _at = 0;
            FtsTable table;
            try
            {
                table = db.ResolveTable(new(schema, name)).Virtual?.Table as FtsTable ?? throw FtsConfig.Error("SQL logic error");
                if (table.Config.Five) throw FtsConfig.Error("SQL logic error");
            }
            catch (EngineException error) when (error.Code == ResultCode.Error) { throw FtsConfig.Error("SQL logic error"); }
            int argument = 0;
            SqlValue? equal = null, lower = null, upper = null, column = null;
            if (indexNumber == 1) equal = args[argument++].Value;
            else
            {
                if ((indexNumber & 2) != 0) lower = args[argument++].Value;
                if ((indexNumber & 4) != 0) upper = args[argument++].Value;
            }
            int language = indexString?.Contains('l') == true ? Math.Max(0, unchecked((int)args[argument++].Value.ToInteger())) : 0;
            if (indexString?.Contains('c') == true) column = args[argument++].Value;
            var index = table.Index();
            if (equal is { Type: StorageClass.Text } value)
            {
                string key = FtsIndex.Key(value.Bytes);
                if (index.Terms.TryGetValue(new(language, 0, key), out var documents)) Append(key, documents);
                return;
            }
            foreach (var entry in index.Terms.Where(t => t.Key.Language == language && t.Key.Index == 0 && t.Value.Count > 0)
                .OrderBy(t => t.Key.Term, StringComparer.Ordinal))
            {
                var term = SqlValue.FromText(FtsIndex.Bytes(entry.Key.Term));
                if (lower is { Type: StorageClass.Text } lo && SqlValue.Compare(term, lo) < 0) continue;
                if (upper is { Type: StorageClass.Text } hi && SqlValue.Compare(term, hi) > 0) break;
                Append(entry.Key.Term, entry.Value);
            }

            void Append(string key, SortedDictionary<long, List<FtsPosition>> documents)
            {
                if (documents.Count == 0) return;
                var term = SqlValue.FromText(FtsIndex.Bytes(key));
                var allColumns = SqlValue.FromText("*");
                if (column is null || SqlValue.Compare(column.Value, allColumns) == 0)
                    _rows.Add([term, allColumns, I(documents.Count), I(documents.Values.Sum(p => p.Count)), I(language)]);
                for (int col = 0; col < table.Count; col++)
                {
                    if (column is not null && SqlValue.Compare(column.Value, I(col)) != 0) continue;
                    int count = documents.Values.Sum(p => p.Count(p => p.Column == col));
                    if (count > 0) _rows.Add([term, I(col), I(documents.Values.Count(p => p.Any(p => p.Column == col))), I(count), I(language)]);
                }
            }
        }

        private static SqlValue I(long value) => SqlValue.FromInteger(value);
        public override void Dispose() => _rows.Clear();
    }
}
