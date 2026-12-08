using System.Data;
using System.Data.Common;

namespace PumaDB.SqliteParity;

public static partial class Executor
{
    private static void ValidateStatement(Step step)
    {
        if (step.Kind != "statement")
        {
            if (step.Statement is not null) throw new InvalidDataException("Statement payload on a different step kind");
            return;
        }
        var op = step.Statement ?? throw new InvalidDataException("Missing statement payload");
        if (!Identifier(op.Command) || !Identifier(op.Reader) || step.Prepare || step.Callback is not null ||
            op.Behavior is not ("Default" or "CloseConnection" or "SingleRow" or "SingleResult" or "SequentialAccess" or "SchemaOnly" or "KeyInfo") ||
            op.Operation is not ("command-create" or "command-bind" or "command-prepare" or "command-execute-reader" or
                "command-execute-scalar" or "command-execute-nonquery" or "command-cancel" or "command-dispose" or
                "reader-read" or "reader-current" or "reader-next-result" or "reader-dispose" or "reader-finish"))
            throw new InvalidDataException("Invalid named statement operation");
        if (op.Operation != "command-create" && step.Sql.Length != 0 ||
            op.Operation is not ("command-create" or "command-bind") && step.Parameters is not null ||
            op.Operation != "command-execute-reader" && op.Behavior != "Default")
            throw new InvalidDataException("Unexpected named statement arguments");
    }

    private sealed class StatementHandles : IDisposable
    {
        private sealed record CommandHandle(DbConnection Owner, DbCommand Command);
        private sealed record ReaderHandle(DbConnection Owner, DbDataReader Reader);
        private readonly Dictionary<string, CommandHandle> _commands = new(StringComparer.Ordinal);
        private readonly Dictionary<string, ReaderHandle> _readers = new(StringComparer.Ordinal);

        internal Observation Execute(Step step, Dictionary<string, DbConnection> connections, string folder, int maxRows, long maxBytes)
        {
            if (!connections.TryGetValue(step.Connection, out var connection)) throw new InvalidDataException("Missing statement connection");
            var op = step.Statement!;
            DbCommand Command()
            {
                if (!_commands.TryGetValue(op.Command, out var handle)) throw new InvalidDataException("Missing command handle");
                if (!ReferenceEquals(handle.Owner, connection)) throw new InvalidDataException("Command belongs to another connection");
                return handle.Command;
            }
            DbDataReader Reader()
            {
                if (!_readers.TryGetValue(op.Reader, out var handle)) throw new InvalidDataException("Missing reader handle");
                if (!ReferenceEquals(handle.Owner, connection)) throw new InvalidDataException("Reader belongs to another connection");
                return handle.Reader;
            }
            static void Bind(DbCommand command, Binding[]? bindings)
            {
                command.Parameters.Clear();
                foreach (var binding in bindings ?? [])
                {
                    var parameter = command.CreateParameter(); parameter.ParameterName = binding.Name;
                    parameter.Value = binding.Value.ToValue(); command.Parameters.Add(parameter);
                }
            }
            var results = new List<RowSet>(); SqlError? error = null; string? apiError = null, apiPhase = null;
            string phase = "execute"; int affected = -1; DbDataReader? reader = null; bool? advanced = null;
            void Result(bool row)
            {
                var columns = Enumerable.Range(0, reader!.FieldCount).Select(reader.GetName).ToArray();
                results.Add(new(columns, row ? [Enumerable.Range(0, reader.FieldCount).Select(i => Cell.From(reader.GetValue(i))).ToArray()] : []));
            }
            try
            {
                switch (op.Operation)
                {
                    case "command-create":
                        if (_commands.Count >= 32 || _commands.ContainsKey(op.Command)) throw new InvalidDataException("Duplicate/excess command handle");
                        var created = connection.CreateCommand();
                        try { created.CommandText = OwnedSql(step.Sql, folder); created.CommandTimeout = step.CommandTimeoutSeconds; Bind(created, step.Parameters); }
                        catch { created.Dispose(); throw; }
                        _commands.Add(op.Command, new(connection, created)); break;
                    case "command-bind": phase = "bind"; Bind(Command(), step.Parameters); break;
                    case "command-prepare": phase = "prepare"; Command().Prepare(); break;
                    case "command-execute-reader":
                        if (_readers.Count >= 32 || _readers.ContainsKey(op.Reader)) throw new InvalidDataException("Duplicate/excess reader handle");
                        reader = Command().ExecuteReader(Enum.Parse<CommandBehavior>(op.Behavior));
                        _readers.Add(op.Reader, new(connection, reader)); Result(false); break;
                    case "command-execute-scalar":
                        results.Add(new(["value"], [[Cell.From(Command().ExecuteScalar())]])); break;
                    case "command-execute-nonquery": affected = Command().ExecuteNonQuery(); break;
                    case "command-cancel": phase = "cancel"; Command().Cancel(); break;
                    case "command-dispose":
                        phase = "dispose"; Command().Dispose(); _commands.Remove(op.Command); break;
                    case "reader-read":
                        phase = "read"; reader = Reader(); advanced = reader.Read(); Result(advanced.Value); break;
                    case "reader-finish":
                        // Tcl db eval owns/finalizes its statement on both success
                        // and error. A caught error discards its accumulated list.
                        phase = "read"; reader = Reader();
                        try
                        {
                            var columns = Enumerable.Range(0, reader.FieldCount).Select(reader.GetName).ToArray();
                            var rows = new List<Cell[]>(); long bytes = 0;
                            while (reader.Read())
                            {
                                var row = Enumerable.Range(0, reader.FieldCount).Select(i => Cell.From(reader.GetValue(i))).ToArray();
                                bytes += row.Sum(c => c.Bytes);
                                if (rows.Count >= maxRows || bytes > maxBytes) throw new InvalidDataException("Result budget exceeded");
                                rows.Add(row);
                            }
                            results.Add(new(columns, rows.ToArray()));
                        }
                        finally { reader.Dispose(); _readers.Remove(op.Reader); }
                        break;
                    case "reader-current": phase = "value"; reader = Reader(); Result(true); break;
                    case "reader-next-result":
                        phase = "next-result"; reader = Reader(); advanced = reader.NextResult(); if (advanced.Value) Result(false); break;
                    case "reader-dispose":
                        phase = "dispose"; reader = Reader(); reader.Dispose(); _readers.Remove(op.Reader); break;
                    default: throw new InvalidDataException("Unknown named statement operation");
                }
            }
            catch (DbException e) { error = Error(e, phase); }
            catch (Exception e) when (e is ArgumentException or NotSupportedException or OperationCanceledException || e is InvalidOperationException && e is not InvalidDataException)
            { apiError = e.GetType().Name; apiPhase = phase; }
            ReaderObservation? state = reader is null ? null : new(reader.IsClosed, !reader.IsClosed && reader.HasRows,
                reader.IsClosed ? 0 : reader.FieldCount, reader.RecordsAffected, advanced);
            bool open = connection.State == ConnectionState.Open;
            return new(results.ToArray(), reader?.RecordsAffected ?? affected, error, open ? Counters(connection) : [],
                step.ProbeTransaction && open ? InTransaction(connection) : null, connection.State.ToString(), apiError, state, apiPhase);
        }

        internal void CloseOwner(DbConnection owner)
        {
            var readers = _readers.Where(p => ReferenceEquals(p.Value.Owner, owner)).ToArray();
            var commands = _commands.Where(p => ReferenceEquals(p.Value.Owner, owner)).ToArray();
            try { DisposeOwned(readers.Select(p => (IDisposable)p.Value.Reader).Concat(commands.Select(p => p.Value.Command))); }
            finally { foreach (var p in readers) _readers.Remove(p.Key); foreach (var p in commands) _commands.Remove(p.Key); }
        }
        public void Dispose()
        {
            try { DisposeOwned(_readers.Values.Select(p => (IDisposable)p.Reader).Concat(_commands.Values.Select(p => p.Command))); }
            finally { _readers.Clear(); _commands.Clear(); }
        }
    }
}
