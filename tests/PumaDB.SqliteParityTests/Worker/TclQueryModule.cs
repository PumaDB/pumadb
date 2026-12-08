using System.Globalization;
using System.Text.Json;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Sql;
using PumaDB.Values;

namespace PumaDB.SqliteParity;

internal sealed partial class TclWorker
{
    // test_bestindex.c's Tcl callbacks remain the owners of planning and
    // filter SQL. Only the native index-info handle is replaced by transport.
    private sealed class TclQueryModule(TclWorker worker, string? defaultCallback = null) : VirtualTableModule
    {
        public override bool Eponymous => true;
        public override VirtualTable Connect(VirtualTableContext context, IReadOnlyList<string> arguments)
        {
            if (arguments.Count != 1 && (arguments.Count != 0 || defaultCallback is null))
                throw new EngineException(ResultCode.Error, "wrong number of arguments");
            string callback = arguments.Count == 0 ? defaultCallback! : SqlText.UnquoteIdentifier(arguments[0]);
            var answer = worker.Callback(new { kind = "function", callback, args = new[] { Cell.From("xConnect") } });
            Check(answer);
            string declaration = TclValue(JsonSerializer.Deserialize<Cell>(answer.GetProperty("value"), worker._json)!).GetText();
            // test_bestindex.c reports sqlite3_declare_vtab failures with
            // this prefix. Validate through the same managed schema parser
            // that the engine uses; no SQL is executed by the adapter.
            try { _ = PumaDB.Schema.TableDefinition.Parse(declaration); }
            catch (Exception error) when (error is EngineException or SqlParseException)
            {
                // sqlite3_declare_vtab rejects valid non-table statements as
                // syntax errors, and a CTAS with no declared columns as
                // SQLITE_ERROR without a parser diagnostic (vtab.c).
                var tokens = SqlTokenizer.Tokenize(declaration);
                bool table = tokens.Count > 1 && tokens[0].Kind == SqlTokenKind.CREATE && tokens[1].Kind == SqlTokenKind.TABLE;
                bool ctas = table && tokens.Any(t => t.Kind == SqlTokenKind.AS) && !tokens.Any(t => t.Kind == SqlTokenKind.LP);
                string message = ctas ? "SQL logic error" : !table ? "syntax error" : error.Message;
                throw new EngineException(ResultCode.Error,"declare_vtab: "+message);
            }
            return new TclQueryTable(worker, context.Database, callback, declaration, defaultCallback is not null);
        }

        internal static void Check(JsonElement answer)
        {
            if (answer.TryGetProperty("error", out var error)) throw new EngineException(ResultCode.Error, error.GetString()!);
        }
    }

    private sealed class TclQueryTable(TclWorker worker, Database database, string callback, string declaration, bool writable) : VirtualTable
    {
        public override string Declaration => declaration;
        public override bool ReadOnly => !writable;
        private int FunctionCode(string name, int count)
        {
            var answer = worker.Callback(new { kind = "function", callback,
                args = new[] { Cell.From("xFindFunction"), Cell.From((long)count), Cell.From(name) } });
            if (answer.TryGetProperty("error", out _)) return 0;
            return int.TryParse(TclValue(JsonSerializer.Deserialize<Cell>(answer.GetProperty("value"), worker._json)!).GetText(),
                NumberStyles.Integer, CultureInfo.InvariantCulture, out int code) ? code : 0;
        }
        public override int FindFunctionConstraint(string name, int count) => FunctionCode(name, count) is >= 150 and <= 255 and var code ? code : 0;
        public override VirtualTableFunction? FindFunction(string name, int argumentCount)
        {
            if (FunctionCode(name, argumentCount) <= 0) return null;
            return values =>
            {
                var args = new[] { Cell.From("function"), Cell.From(name) }.Concat(values.Select(v => Cell.From(v.GetText()))).ToArray();
                var answer = worker.Callback(new { kind = "function", callback, args });
                // test_bestindex.c returns the Tcl result as text even when
                // the Tcl function itself reports an error.
                return SqlValue.FromText(answer.TryGetProperty("error", out var error) ? error.GetString()! :
                    TclValue(JsonSerializer.Deserialize<Cell>(answer.GetProperty("value"), worker._json)!).GetText());
            };
        }
        public override long Update(VirtualTableUpdate update)
        {
            var answer = worker.Callback(new { kind = "function", callback, args = new[] { Cell.From("xUpdate") } });
            TclQueryModule.Check(answer);
            return long.Parse(TclValue(JsonSerializer.Deserialize<Cell>(answer.GetProperty("value"), worker._json)!).GetText(), CultureInfo.InvariantCulture);
        }
        public override VirtualTableCursor Open() => new TclQueryCursor(worker, database, callback);
        public override void BestIndex(VirtualIndexInfo info)
        {
            var answer = worker.Callback(new
            {
                kind = "vtab-query", method = "xBestIndex", callback,
                constraints = info.Constraints.Select(c => new { column = c.Column, usable = c.Usable ? 1 : 0,
                    op = Operation(c.Operator), isIn = c.IsIn ? 1 : 0, collation = c.Collation,
                    hasRhs = c.RightHandSide.HasValue ? 1 : 0, rhs = c.RightHandSide?.GetText() ?? "" }).ToArray(),
                orderby = info.OrderBy.Select(o => new { column = o.Column, desc = o.Descending ? 1 : 0 }).ToArray(),
                mask = unchecked((long)info.ColumnsUsed), distinct = info.DistinctMode
            });
            TclQueryModule.Check(answer);
            int argument = 1;
            foreach (var pair in answer.GetProperty("entries").EnumerateArray())
            {
                string key = pair[0].GetString()!, value = pair[1].GetString()!;
                switch (key.ToLowerInvariant())
                {
                    case "idxstr": info.IndexString = value; break;
                    case "idxnum": info.IndexNumber = int.Parse(value, CultureInfo.InvariantCulture); break;
                    case "cost": info.EstimatedCost = double.Parse(value, CultureInfo.InvariantCulture); break;
                    case "rows": info.EstimatedRows = long.Parse(value, CultureInfo.InvariantCulture); break;
                    case "orderby": info.OrderByConsumed = int.Parse(value, CultureInfo.InvariantCulture) != 0; break;
                    case "m19-in":
                        string[] parts = value.Split(' ');
                        info.Constraints[int.Parse(parts[0], CultureInfo.InvariantCulture)].HandleIn = parts[1] == "1";
                        break;
                    case "use": case "omit":
                        int index = int.Parse(value, CultureInfo.InvariantCulture);
                        if ((uint)index >= (uint)info.Constraints.Count) throw new EngineException(ResultCode.Error, "unexpected: " + value);
                        info.Constraints[index].ArgumentIndex = argument++;
                        info.Constraints[index].Omit = key.Equals("omit", StringComparison.OrdinalIgnoreCase);
                        break;
                    case "constraint": throw new EngineException(ResultCode.Constraint, value);
                    default: throw new InvalidDataException("Unmapped Tcl BestIndex result: " + key);
                }
            }
        }

        private static string Operation(VirtualConstraintOperator operation) => operation switch
        {
            VirtualConstraintOperator.Equal => "eq", VirtualConstraintOperator.NotEqual => "ne",
            VirtualConstraintOperator.LessThan => "lt", VirtualConstraintOperator.LessOrEqual => "le",
            VirtualConstraintOperator.GreaterThan => "gt", VirtualConstraintOperator.GreaterOrEqual => "ge",
            VirtualConstraintOperator.Is => "is", VirtualConstraintOperator.IsNot => "isnot",
            VirtualConstraintOperator.IsNull => "isnull", VirtualConstraintOperator.IsNotNull => "isnotnull",
            VirtualConstraintOperator.Match => "match", VirtualConstraintOperator.Like => "like",
            VirtualConstraintOperator.Glob => "glob", VirtualConstraintOperator.Regexp => "regexp",
            VirtualConstraintOperator.Limit => "limit", VirtualConstraintOperator.Offset => "offset",
            >= VirtualConstraintOperator.Function => ((int)operation).ToString(CultureInfo.InvariantCulture),
            _ => throw new InvalidDataException("Unmapped virtual constraint")
        };
    }

    private sealed class TclQueryCursor(TclWorker worker, Database database, string callback) : VirtualTableCursor
    {
        private Statement? _statement;
        public override bool Eof => _statement is null;
        public override long RowId => _statement!.GetInt64(0);
        public override SqlValue Column(int ordinal) => _statement!.CopyValue(ordinal + 1);
        public override void Filter(int indexNumber, string? indexString, IReadOnlyList<VirtualTableArgument> arguments)
        {
            Dispose();
            object[] text = new object[arguments.Count];
            for (int i = 0; i < text.Length; i++)
            {
                text[i] = arguments[i].InValues is { } values
                    ? new { isIn = 1, values = values.Select(Text).ToArray() } : (object)new { isIn = 0, value = Text(arguments[i].Value) };
            }
            var answer = worker.Callback(new { kind = "vtab-query", method = "xFilter", callback, indexNumber, indexString = indexString ?? "", arguments = text });
            TclQueryModule.Check(answer);
            var entries = answer.GetProperty("entries");
            if (entries.GetArrayLength() == 0) return;
            if (entries.GetArrayLength() != 1 || entries[0][0].GetString() != "sql")
                throw new InvalidDataException("Unmapped Tcl filter result");
            var prepared = database.Prepare(entries[0][1].GetString()!);
            _statement = prepared.Statement ?? throw new EngineException(prepared.Code, database.LastError?.Message ?? "Tcl filter preparation failed");
            Next();
        }
        private static string Text(SqlValue value)
        {
            string text = value.Type == StorageClass.Null ? "" : value.GetText();
            int nul = text.IndexOf('\0');
            return nul < 0 ? text : text[..nul]; // Tcl_NewStringObj(-1), including IN-list cells.
        }
        public override void Next()
        {
            if (_statement is null) return;
            var result = _statement.Step();
            if (result == ResultCode.Row) return;
            string? message = database.LastError?.Message;
            Dispose();
            if (result != ResultCode.Done) throw new EngineException(result, message ?? "Tcl filter execution failed");
        }
        public override void Dispose() { _statement?.Dispose(); _statement = null; }
    }
}
