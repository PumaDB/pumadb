using System.Runtime.CompilerServices;
using System.Text;

namespace PumaDB.Data.Sqlite.Internal;

// The ADO.NET implementation retains the reference provider's call boundaries.
// These calls delegate to the public managed engine; there is no native fallback.
internal static class EngineAdapter
{
    private static readonly ConditionalWeakTable<Database, SqliteConnectionInternal> PoolOwners = new();
    internal static void TrackPooledHandle(Database db, SqliteConnectionInternal owner) => PoolOwners.Add(db, owner);
    internal static void PoisonPooledHandle(Database db)
    { if (PoolOwners.TryGetValue(db, out var owner)) owner.DoNotPool(); }
    internal const int SQLITE_OK = 0, SQLITE_BUSY = 5, SQLITE_LOCKED = 6, SQLITE_FULL = 13,
        SQLITE_LOCKED_SHAREDCACHE = 262, SQLITE_ROW = 100, SQLITE_DONE = 101,
        SQLITE_INTEGER = 1, SQLITE_FLOAT = 2, SQLITE_TEXT = 3, SQLITE_BLOB = 4, SQLITE_NULL = 5,
        SQLITE_DETERMINISTIC = 0x800, SQLITE_DBCONFIG_ENABLE_LOAD_EXTENSION = 1005;

    internal static string sqlite3_libversion() => EngineInfo.SqliteVersion;
    internal static int sqlite3_libversion_number() => EngineInfo.SqliteVersionNumber;
    internal static string utf8_to_string(this string? value) => value!;
    internal static string sqlite3_errstr(int code) => EngineInfo.ErrorString((ResultCode)code);
    internal static int sqlite3_errcode(Database db) => (int)db.ErrorCode & 255;
    internal static int sqlite3_extended_errcode(Database db) => (int)db.ExtendedErrorCode;
    internal static string sqlite3_errmsg(Database db) => TerminatedText(db.LastError?.Message ?? EngineInfo.ErrorString(db.ErrorCode));
    internal static string? sqlite3_db_filename(Database db, string schema)
        => db.GetDatabases().FirstOrDefault(d => d.Schema == schema).Filename;
    internal static int sqlite3_changes(Database db) => checked((int)db.Changes);
    internal static int sqlite3_step(Statement statement) => (int)statement.Step() & 255;
    internal static int sqlite3_reset(Statement statement) => (int)statement.Reset() & 255;
    internal static int sqlite3_prepare_v2(Database db, ReadOnlySpan<byte> sql, out Statement statement, out ReadOnlySpan<byte> tail)
    {
        var result = db.Prepare(sql);
        statement = result.Statement!;
        tail = sql[result.ConsumedUtf8Bytes..];
        return (int)result.Code & 255;
    }
    internal static int sqlite3_bind_parameter_count(Statement s) => s.ParameterCount;
    internal static string? sqlite3_bind_parameter_name(Statement s, int index) => s.GetParameterName(index);
    internal static int sqlite3_bind_parameter_index(Statement s, string name) => s.FindParameter(Encoding.UTF8.GetBytes(name));
    internal static int sqlite3_bind_blob(Statement s, int index, ReadOnlySpan<byte> value) => (int)s.BindBlob(index, value);
    internal static int sqlite3_bind_text(Statement s, int index, string value) => (int)s.BindText(index, value);
    internal static int sqlite3_bind_int64(Statement s, int index, long value) => (int)s.Bind(index, value);
    internal static int sqlite3_bind_double(Statement s, int index, double value) => (int)s.Bind(index, value);
    internal static int sqlite3_bind_null(Statement s, int index) => (int)s.BindNull(index);
    internal static int Statement_readonly(Statement s) => s.ReadOnly ? 1 : 0;
    internal static int Statement_isexplain(Statement s) => s.ExplainMode;
    internal static int sqlite3_column_count(Statement s) => s.ColumnCount;
    internal static int sqlite3_data_count(Statement s) => s.DataCount;
    internal static int sqlite3_column_type(Statement s, int ordinal)
        => s.DataCount == 0 || (uint)ordinal >= (uint)s.ColumnCount ? SQLITE_NULL : (int)s.GetColumnType(ordinal);
    internal static long sqlite3_column_int64(Statement s, int ordinal) => s.GetInt64(ordinal);
    internal static double sqlite3_column_double(Statement s, int ordinal) => s.GetDouble(ordinal);
    internal static string sqlite3_column_text(Statement s, int ordinal) => s.GetText(ordinal);
    internal static ReadOnlySpan<byte> sqlite3_column_blob(Statement s, int ordinal) => s.GetBlob(ordinal);
    internal static string sqlite3_column_name(Statement s, int ordinal)
        => (uint)ordinal < (uint)s.ColumnCount ? TerminatedText(s.GetColumnName(ordinal)) : null!;
    internal static string? sqlite3_column_decltype(Statement s, int ordinal)
    {
        if ((uint)ordinal >= (uint)s.ColumnCount) return null;
        string? type = s.GetDeclaredType(ordinal);
        return string.IsNullOrEmpty(type) ? null : type;
    }
    internal static string? sqlite3_column_database_name(Statement s, int ordinal) => s.GetColumnMetadata(ordinal).Schema;
    internal static string? sqlite3_column_table_name(Statement s, int ordinal) => s.GetColumnMetadata(ordinal).Table;
    internal static string? sqlite3_column_origin_name(Statement s, int ordinal) => s.GetColumnMetadata(ordinal).Origin;
    internal static int sqlite3_table_column_metadata(Database db, string schema, string table, string column,
        out string declaredType, out string collation, out int notNull, out int primaryKey, out int autoIncrement)
    {
        declaredType = collation = "";
        notNull = primaryKey = autoIncrement = 0;
        try
        {
            var metadata = db.GetTableColumnMetadata(table, column, schema);
            declaredType = metadata.DeclaredType;
            collation = metadata.Collation;
            notNull = metadata.NotNull ? 1 : 0;
            primaryKey = metadata.PrimaryKey ? 1 : 0;
            autoIncrement = metadata.AutoIncrement ? 1 : 0;
            return SQLITE_OK;
        }
        catch (EngineException error) { throw Translate(error); }
    }

    internal static BackupSession sqlite3_backup_init(Database destination, string destinationSchema, Database source, string sourceSchema)
    {
        var result = source.TryBeginBackup(destination, sourceSchema, destinationSchema);
        SqliteException.ThrowExceptionForRC((int)result.Code & 255, destination);
        return result.Backup!;
    }
    internal static int sqlite3_backup_step(BackupSession backup, int pages) => (int)backup.TryStep(pages) & 255;
    internal static int sqlite3_blob_open(Database db, string schema, string table, string column, long rowid, int writable, out BlobHandle blob)
    {
        var result = db.TryOpenBlob(table, column, rowid, writable != 0, schema);
        blob = result.Blob!; return (int)result.Code & 255;
    }
    internal static int sqlite3_blob_bytes(BlobHandle blob) => blob.Length;
    internal static int sqlite3_blob_read(BlobHandle blob, Span<byte> value, int offset)
        => (int)blob.TryRead(offset, value) & 255;
    internal static int sqlite3_blob_write(BlobHandle blob, ReadOnlySpan<byte> value, int offset)
        => (int)blob.TryWrite(offset, value) & 255;
    internal static SqliteException Translate(EngineException error)
        => new($"SQLite Error {(int)error.Code & 255}: '{TerminatedText(error.Message)}'.", (int)error.Code & 255, (int)error.Code);

    internal static int sqlite3_keyword_count() => SqliteUtilities.Keywords.Count;
    internal static int sqlite3_keyword_name(int index, out string keyword)
    { keyword = SqliteUtilities.Keywords[index]; return SQLITE_OK; }
    internal static int sqlite3_enable_load_extension(Database db, int enabled)
    {
        if (enabled != 0) throw new NotSupportedException("PUMA_NATIVE_EXTENSION_UNSUPPORTED: native SQLite extensions cannot run in the managed engine.");
        return SQLITE_OK;
    }
    internal static int sqlite3_db_config(Database db, int operation, int value, out int result)
    { result = 0; return sqlite3_enable_load_extension(db, value); }
    internal static void sqlite3_rollback_hook(Database db, Action<object?>? callback, object? state)
        => db.SetRollbackHook(callback is null ? null : () => callback(state));

    private sealed class Registrations
    {
        internal readonly Dictionary<string, CallbackRegistration> Collations = new(StringComparer.OrdinalIgnoreCase);
        internal readonly Dictionary<(string, int), CallbackRegistration> Functions = [];
    }
    private static readonly ConditionalWeakTable<Database, Registrations> RegistrationsByDatabase = new();
    internal static int sqlite3_create_collation(Database db, string name, object? state, strdelegate_collation? callback)
    {
        name = TerminatedText(name);
        var registrations = RegistrationsByDatabase.GetOrCreateValue(db).Collations;
        try
        {
            if (callback is null)
            {
                // Unregister may fail while a statement is active. Retain the
                // token until release succeeds so a later removal can retry.
                if (registrations.TryGetValue(name, out var old)) { old.Dispose(); registrations.Remove(name); }
            }
            else
            {
                var token = db.RegisterCollation(name, (left, right) => callback(state!, Encoding.UTF8.GetString(left), Encoding.UTF8.GetString(right)));
                if (registrations.Remove(name, out var old)) old.Dispose();
                registrations.Add(name, token);
            }
            return SQLITE_OK;
        }
        catch (EngineException error) { throw Translate(error); }
    }
    internal static int sqlite3_create_function(Database db, string name, int arity, object? state, delegate_function_scalar? callback)
        => sqlite3_create_function(db, name, arity, 0, state, callback);
    internal static int sqlite3_create_function(Database db, string name, int arity, int flags, object? state, delegate_function_scalar? callback)
        => Register(db, name, arity, callback is null ? null : () => db.RegisterScalar(TerminatedText(name), arity,
            (context, values) => callback(new CallbackContext(context), state!, values.ToArray()), (FunctionFlags)flags));
    internal static int sqlite3_create_function(Database db, string name, int arity, object? state,
        delegate_function_aggregate_step? step, delegate_function_aggregate_final? final)
        => sqlite3_create_function(db, name, arity, 0, state, step, final);
    internal static int sqlite3_create_function(Database db, string name, int arity, int flags, object? state,
        delegate_function_aggregate_step? step, delegate_function_aggregate_final? final)
        => Register(db, name, arity, step is null ? null : () => db.RegisterAggregate(TerminatedText(name), arity,
            () => new ProviderAggregate(state, step, final), (FunctionFlags)flags));
    private static int Register(Database db, string name, int arity, Func<CallbackRegistration>? register)
    {
        var registrations = RegistrationsByDatabase.GetOrCreateValue(db).Functions;
        var key = (TerminatedText(name).ToUpperInvariant(), arity);
        try
        {
            var token = register?.Invoke();
            if (registrations.TryGetValue(key, out var old)) { old.Dispose(); registrations.Remove(key); }
            if (token is not null) registrations.Add(key, token);
            return SQLITE_OK;
        }
        catch (EngineException error) { throw Translate(error); }
    }
    private sealed class ProviderAggregate(object? state, delegate_function_aggregate_step? step, delegate_function_aggregate_final? final) : AggregateFunction
    {
        private CallbackContext? _context;
        public override void Step(FunctionContext context, ReadOnlySpan<SqlValue> arguments)
        { _context ??= new(context); _context.Engine = context; step?.Invoke(_context, state!, arguments.ToArray()); }
        public override void Finish(FunctionContext context)
        { _context ??= new(context); _context.Engine = context; final?.Invoke(_context, state!); }
    }
    internal static int sqlite3_value_type(SqlValue value) => value.Type switch
    { StorageClass.Integer => SQLITE_INTEGER, StorageClass.Real => SQLITE_FLOAT, StorageClass.Text => SQLITE_TEXT, StorageClass.Blob => SQLITE_BLOB, _ => SQLITE_NULL };
    internal static long sqlite3_value_int64(SqlValue value) => value.ToInteger();
    internal static double sqlite3_value_double(SqlValue value) => value.ToReal();
    // SQLitePCL's callback text boundary is zero-terminated, unlike its
    // length-bearing column/binding APIs. Preserve that observable distinction.
    internal static string sqlite3_value_text(SqlValue value) => TerminatedText(value.GetText());
    internal static ReadOnlySpan<byte> sqlite3_value_blob(SqlValue value) => value.Type == StorageClass.Blob ? value.Bytes : Encoding.UTF8.GetBytes(value.GetText());
    internal static void sqlite3_result_blob(CallbackContext context, byte[] value) => context.Engine.SetBlob(value);
    internal static void sqlite3_result_text(CallbackContext context, string value) => context.Engine.SetText(TerminatedText(value));
    private static string TerminatedText(string value)
    { int end = value.IndexOf('\0'); return end < 0 ? value : value[..end]; }
    internal static void sqlite3_result_int64(CallbackContext context, long value) => context.Engine.SetResult(value);
    internal static void sqlite3_result_double(CallbackContext context, double value) => context.Engine.SetResult(value);
    internal static void sqlite3_result_null(CallbackContext context) => context.Engine.SetNull();
    internal static void sqlite3_result_error(CallbackContext context, string message)
    { context.Error = message; context.Engine.SetError(ResultCode.Error, message); }
    internal static void sqlite3_result_error_code(CallbackContext context, int code) => context.Engine.SetError((ResultCode)code, context.Error!);
}

internal sealed class CallbackContext(FunctionContext engine)
{
    internal FunctionContext Engine = engine;
    internal object? state;
    internal string? Error;
}
internal delegate int strdelegate_collation(object state, string left, string right);
internal delegate void delegate_function_scalar(CallbackContext context, object state, SqlValue[] values);
internal delegate void delegate_function_aggregate_step(CallbackContext context, object state, SqlValue[] values);
internal delegate void delegate_function_aggregate_final(CallbackContext context, object state);
