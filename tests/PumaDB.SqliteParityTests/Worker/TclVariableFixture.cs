using System.Text.Json;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Values;

namespace PumaDB.SqliteParity;

internal sealed partial class TclWorker
{
    private string TclVariableCall(params string[] arguments)
    {
        var result = Callback(new { kind = "function", callback = "m19_tclvar", args = arguments.Select(Cell.From).ToArray() });
        TclQueryModule.Check(result);
        return TclValue(JsonSerializer.Deserialize<Cell>(result.GetProperty("value"), _json)!).GetText();
    }

    // test_tclvar.c keeps values in the original Tcl interpreter. The module
    // exposes real managed constraints, WITHOUT ROWID keys and xUpdate calls.
    private sealed class TclVariableModule(TclWorker worker) : VirtualTableModule
    {
        public override bool Eponymous => true;
        public override VirtualTable Connect(VirtualTableContext context, IReadOnlyList<string> arguments) => new TclVariableTable(worker);
    }

    private sealed class TclVariableTable(TclWorker worker) : VirtualTable
    {
        public override string Declaration => "CREATE TABLE x(name TEXT,arrayname TEXT,value TEXT,fullname TEXT PRIMARY KEY) WITHOUT ROWID";
        public override bool ReadOnly => false;
        public override VirtualTableCursor Open() => new TclVariableCursor(worker);
        public override void BestIndex(VirtualIndexInfo info)
        {
            string plan = "";
            foreach (var constraint in info.Constraints)
            {
                if (!constraint.Usable) continue;
                char kind = (constraint.Column, constraint.Operator) switch
                {
                    (0, VirtualConstraintOperator.Equal) => 'e',
                    (0, VirtualConstraintOperator.Match) => 'm',
                    (2, VirtualConstraintOperator.Glob) => 'g',
                    (2, VirtualConstraintOperator.Regexp) => 'r',
                    (2, VirtualConstraintOperator.Like) => 'l',
                    _ => '\0'
                };
                if (kind == '\0' || plan.Contains(kind)) continue;
                plan += kind;
                constraint.ArgumentIndex = plan.Length;
                constraint.Omit = kind == 'm' || kind != 'e' && worker.TclVariableCall("omit") == "1";
            }
            info.IndexString = plan;
        }
        public override long Update(VirtualTableUpdate update)
        {
            string? old = update.OldKey?.GetText();
            if (update.Delete) worker.TclVariableCall("unset", old!);
            else
            {
                var values = update.Values!;
                if (values[3].Type != StorageClass.Text)
                    throw new EngineException(ResultCode.Error, "the 'fullname' column must be TEXT");
                string next = values[3].GetText();
                if (old is not null && (old != next || values[2].Type == StorageClass.Null)) worker.TclVariableCall("unset", old);
                if (values[2].Type == StorageClass.Null) worker.TclVariableCall("unset", next);
                else worker.TclVariableCall("set", next, values[2].GetText());
            }
            return 0;
        }
    }

    private sealed class TclVariableCursor(TclWorker worker) : VirtualTableCursor
    {
        private string[][] _names = [];
        private int _at;
        public override bool Eof => _at == _names.Length;
        public override void Filter(int indexNumber, string? indexString, IReadOnlyList<VirtualTableArgument> arguments)
        {
            string json = worker.TclVariableCall(new[] { "filter", indexString ?? "" }.Concat(arguments.Select(a => a.Value.GetText())).ToArray());
            _names = JsonSerializer.Deserialize<string[][]>(json)!;
            _at = 0;
        }
        public override SqlValue Column(int ordinal)
        {
            string[] name = _names[_at];
            if(ordinal==2 && name[3]=="1")return SqlValue.Null;
            return SqlValue.FromText(ordinal switch
            {
                0 => name[0], 1 => name[1], 2 => worker.TclVariableCall("get", name[2]), 3 => name[2],
                _ => throw new ArgumentOutOfRangeException(nameof(ordinal))
            });
        }
        public override void Next() => _at++;
        public override void Dispose() => _names = [];
    }

    // test_schema.c traverses actual database_list/schema/table_info results.
    // Nested statements stay live until their cursor has advanced or closed.
    private sealed class SchemaFixtureModule : VirtualTableModule
    {
        public override VirtualTable Connect(VirtualTableContext context, IReadOnlyList<string> arguments) => new SchemaFixtureTable(context.Database);
    }

    private sealed class SchemaFixtureTable(Database database) : VirtualTable
    {
        public override string Declaration => "CREATE TABLE x(database,tablename,cid,name,type,not_null,dflt_value,pk)";
        public override void BestIndex(VirtualIndexInfo info) { }
        public override VirtualTableCursor Open() => new SchemaFixtureCursor(database);
    }

    private sealed class SchemaFixtureCursor(Database database) : VirtualTableCursor
    {
        private IEnumerator<SqlValue[]>? _rows;
        private SqlValue[]? _row;
        private long _rowid;
        public override bool Eof => _row is null;
        public override long RowId => _rowid;
        public override SqlValue Column(int ordinal) => _row![ordinal];
        public override void Filter(int indexNumber, string? indexString, IReadOnlyList<VirtualTableArgument> arguments)
        {
            Dispose();
            _rowid = 0;
            _rows = Rows().GetEnumerator();
            Next();
        }
        private IEnumerable<SqlValue[]> Rows()
        {
            foreach (var db in Query("PRAGMA database_list"))
            foreach (var table in Query("SELECT name FROM " + Quote(db[1].GetText()) + ".sqlite_schema WHERE type='table'"))
            foreach (var column in Query("PRAGMA " + Quote(db[1].GetText()) + ".table_info(" + Quote(table[0].GetText()) + ")"))
                yield return new[] { db[1], table[0] }.Concat(column).ToArray();
        }
        private IEnumerable<SqlValue[]> Query(string sql)
        {
            var prepared = database.Prepare(sql);
            using var statement = prepared.Statement ?? throw new EngineException(prepared.Code, database.LastError?.Message ?? "Schema prepare failed");
            ResultCode code;
            while ((code = statement.Step()) == ResultCode.Row)
                yield return Enumerable.Range(0, statement.ColumnCount).Select(statement.CopyValue).ToArray();
            if (code != ResultCode.Done) throw new EngineException(code, database.LastError?.Message ?? "Schema step failed");
        }
        public override void Next()
        {
            _row = _rows?.MoveNext() == true ? _rows.Current : null;
            if (_row is not null) _rowid++;
            else Dispose();
        }
        public override void Dispose() { _rows?.Dispose(); _rows = null; _row = null; }
    }
}
