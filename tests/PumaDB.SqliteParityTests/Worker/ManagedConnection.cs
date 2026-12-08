extern alias Native;
using System.Data;
using System.Data.Common;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Reflection;
using System.Text;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Storage;
using PumaDB.Values;
using NativeCommand = Native::Microsoft.Data.Sqlite.SqliteCommand;
using NativeParameter = Native::Microsoft.Data.Sqlite.SqliteParameter;
namespace PumaDB.SqliteParity;

// Test-only adapter: every managed SQL operation goes through Database.Prepare,
// Statement.Bind/Step/Reset and the public callback/backup/BLOB APIs. No native
// execution, SQL rewriting or expected-result substitution is used by this side.
public sealed class ManagedException(int code, string message) : DbException(message)
{
    public int SqliteErrorCode => code & 255;
    public int SqliteExtendedErrorCode => code;
}
public sealed class ManagedConnection(string connectionString) : DbConnection
{
    private Database? _database;
    public DatabaseOptions Options { get; init; } = new();
    public Database Session => _database ?? throw new InvalidOperationException("Connection is closed");
    private readonly List<ManagedCommand> _commands = [];
    private readonly Dictionary<(string, int), CallbackRegistration> _callbacks = [];
    [AllowNull] public override string ConnectionString { get; set; } = connectionString;
    public override string Database => "main";
    public override string DataSource => (new DbConnectionStringBuilder { ConnectionString = ConnectionString }.TryGetValue("Data Source",out var source)?source.ToString():"")!;
    public override string ServerVersion => EngineInfo.SqliteVersion;
    public override ConnectionState State => _database is null ? ConnectionState.Closed : ConnectionState.Open;
    public override void Open()
    {
        var builder = new DbConnectionStringBuilder { ConnectionString = ConnectionString };
        bool ro = builder.TryGetValue("Mode", out var mode) && mode.ToString() == "ReadOnly";
        var opened = Api.Database.TryOpen(DataSource, Options with { Storage = Options.Storage with { ReadOnly = ro } });
        if (opened.Code != ResultCode.Ok) throw new ManagedException((int)opened.Code, opened.Error?.Message ?? "Open failed");
        _database = opened.Database;
    }
    public override void Close()
    {
        foreach (var command in _commands.ToArray()) command.CloseReader();
        _commands.Clear();
        _database?.Dispose(); _database = null; _callbacks.Clear();
    }
    protected override void Dispose(bool disposing) { if (disposing) Close(); base.Dispose(disposing); }
    public override void ChangeDatabase(string databaseName) => throw new NotSupportedException();
    protected override DbCommand CreateDbCommand() { var command = new ManagedCommand(this); _commands.Add(command); return command; }
    internal void Release(ManagedCommand command) => _commands.Remove(command);
    protected override DbTransaction BeginDbTransaction(IsolationLevel isolationLevel) => new ManagedTransaction(this, isolationLevel);
    public void BackupDatabase(ManagedConnection destination, string destinationSchema = "main", string sourceSchema = "main")
    { try { Session.BackupTo(destination.Session, sourceSchema, destinationSchema); } catch (EngineException e) { throw new ManagedException((int)e.Code,e.Message); } }
    internal static SqlValue Value(object? value) => value switch
    {
        null or DBNull => SqlValue.Null, long n => SqlValue.FromInteger(n), int n => SqlValue.FromInteger(n),
        double n => SqlValue.FromReal(n), string s => SqlValue.FromText(s), byte[] b => SqlValue.FromBlob(b),
        _ => throw new InvalidDataException("Unsupported binding " + value.GetType())
    };
    internal static object Object(SqlValue value) => value.Type switch
    {
        StorageClass.Null => DBNull.Value, StorageClass.Integer => value.ToInteger(), StorageClass.Real => value.ToReal(),
        StorageClass.Text => value.GetText(), StorageClass.Blob => value.Bytes.ToArray(), _ => throw new InvalidDataException("Storage class")
    };
    private void Function(string name, int arity, Delegate? function)
    {
        var key = (name,arity);
        if (_callbacks.Remove(key,out var previous)) previous.Dispose();
        if (function is null) return;
        var types = function.Method.GetParameters().Select(p => p.ParameterType).ToArray();
        _callbacks[key] = Session.RegisterScalar(name,arity,(context,args) =>
        {
            try
            {
                object?[] values = new object?[args.Length];
                for(int i=0;i<values.Length;i++)
                    values[i] = types[i] == typeof(long) ? args[i].ToInteger() : types[i] == typeof(string) ? args[i].GetText() : args[i].Type == StorageClass.Null ? null : Object(args[i]);
                context.SetResult(Value(function.DynamicInvoke(values)));
            }
            catch (TargetInvocationException e) { context.SetError(ResultCode.Error, e.InnerException!.Message); }
        });
    }
    public void CreateFunction<T,R>(string name, Func<T,R>? f) => Function(name,1,f);
    public void CreateFunction<T,U,R>(string name, Func<T,U,R>? f) => Function(name,2,f);
    public void CreateFunction<T,U,V,R>(string name, Func<T,U,V,R>? f) => Function(name,3,f);
    public void CreateFunction<T,U,V,W,X,Y,Z,R>(string name, Func<T,U,V,W,X,Y,Z,R>? f) => Function(name,7,f);
    public void CreateCollation(string name, Comparison<string>? compare)
    {
        var key = (name,-2); if (_callbacks.Remove(key,out var old)) old.Dispose();
        if(compare is not null) _callbacks[key] = Session.RegisterCollation(name,(a,b)=>compare(Encoding.UTF8.GetString(a),Encoding.UTF8.GetString(b)));
    }
    public void CreateAggregate<T,S>(string name, S seed, Func<S,T,S>? accumulate)
    {
        var key=(name,1);if(_callbacks.Remove(key,out var old))old.Dispose();
        if(accumulate is not null)_callbacks[key]=Session.RegisterAggregate(name,1,()=>new Aggregate<T,S>(seed,accumulate));
    }
    private sealed class Aggregate<T,S>(S seed,Func<S,T,S> accumulate) : AggregateFunction
    {
        private S _state=seed;
        public override void Step(FunctionContext context,ReadOnlySpan<SqlValue> args) => _state=accumulate(_state,(T)Object(args[0]));
        public override void Finish(FunctionContext context)=>context.SetResult(Value(_state));
    }
}
internal sealed class ManagedTransaction : DbTransaction
{
    private readonly ManagedConnection _owner; private bool _complete;
    internal ManagedTransaction(ManagedConnection owner,IsolationLevel isolation) { _owner=owner;IsolationLevel=isolation;owner.Session.Execute("BEGIN"); }
    public override IsolationLevel IsolationLevel { get; }
    protected override DbConnection DbConnection => _owner;
    public override void Commit() { _owner.Session.Execute("COMMIT");_complete=true; }
    public override void Rollback() { _owner.Session.Execute("ROLLBACK");_complete=true; }
    protected override void Dispose(bool disposing) { if(disposing&&!_complete){Rollback();}base.Dispose(disposing); }
}
public sealed class ManagedCommand : DbCommand
{
    internal readonly ManagedConnection Owner;
    private readonly NativeCommand _parameters = new();
    internal ManagedReader? Reader;
    internal ManagedCommand(ManagedConnection owner)=>Owner=owner;
    [AllowNull] public override string CommandText { get; set; } = "";
    public override int CommandTimeout { get; set; } = 5;
    public override CommandType CommandType { get; set; } = CommandType.Text;
    public override UpdateRowSource UpdatedRowSource { get; set; }
    public override bool DesignTimeVisible { get; set; }
    protected override DbConnection? DbConnection { get=>Owner;set=>throw new NotSupportedException(); }
    protected override DbTransaction? DbTransaction { get; set; }
    protected override DbParameterCollection DbParameterCollection => _parameters.Parameters;
    protected override DbParameter CreateDbParameter()=>new NativeParameter();
    public override void Cancel()=>Owner.Session.Interrupt();
    public override void Prepare()
    {
        if (Reader is {IsClosed:false})throw new InvalidOperationException("Reader is active");
        var result=Owner.Session.Prepare(CommandText);result.Statement?.Dispose();Check(result.Code);
    }
    internal void Check(ResultCode code)
    { if(code is not (ResultCode.Ok or ResultCode.Row or ResultCode.Done))throw new ManagedException((int)code,Owner.Session.LastError?.Message??code.ToString()); }
    internal void Bind(Statement statement)
    {
        foreach(DbParameter p in Parameters)
        { int index=statement.FindParameter(Encoding.UTF8.GetBytes(p.ParameterName));if(index>0)Check(statement.BindValue(index,ManagedConnection.Value(p.Value))); }
    }
    protected override DbDataReader ExecuteDbDataReader(CommandBehavior behavior)
    {
        if (Reader is {IsClosed:false})throw new InvalidOperationException("Reader is active");
        var reader=new ManagedReader(this,behavior);Reader=reader;
        try { reader.NextResult();return reader; }catch{reader.Close();throw;}
    }
    public override int ExecuteNonQuery()
    { using var reader=ExecuteReader();do{while(reader.Read()) { }}while(reader.NextResult());return reader.RecordsAffected; }
    public override object? ExecuteScalar()
    { using var reader=ExecuteReader();return reader.Read()&&reader.FieldCount>0?reader.GetValue(0):null; }
    internal void CloseReader()=>Reader?.Close();
    protected override void Dispose(bool disposing) { if(disposing){CloseReader();_parameters.Dispose();Owner.Release(this);}base.Dispose(disposing); }
}
internal sealed class ManagedReader : DbDataReader
{
    private readonly ManagedCommand _command;private readonly CommandBehavior _behavior;private readonly byte[] _sql;
    private int _offset;private Statement? _statement;private bool _pending,_done,_hasRows,_closed;private int _affected=-1;
    private object[]? _row;private string[] _names=[];
    internal ManagedReader(ManagedCommand command,CommandBehavior behavior) { _command=command;_behavior=behavior;_sql=Encoding.UTF8.GetBytes(command.CommandText); }
    private void CheckOpen() { if(IsClosed)throw new InvalidOperationException("Reader is closed"); }
    private bool Step()
    {
        var rc=_statement!.Step();_command.Check(rc);
        if(rc==ResultCode.Row){_row=Enumerable.Range(0,_statement.ColumnCount).Select(i=>ManagedConnection.Object(_statement.CopyValue(i))).ToArray();_hasRows=true;return true;}
        _done=true;_row=null;return false;
    }
    public override bool Read()
    {
        CheckOpen();if(_pending){_pending=false;return true;}if(_statement is null||_done)return false;return Step();
    }
    public override bool NextResult()
    {
        CheckOpen();
        if(_statement is not null){while(!_done)Step();if(!_statement.ReadOnly && System.Text.RegularExpressions.Regex.IsMatch(_statement.Sql,@"(?is)^\s*((INSERT|UPDATE|DELETE|REPLACE|WITH)\b|PRAGMA\s+(\w+\.)?journal_mode\s*=)"))_affected=Math.Max(0,_affected)+checked((int)_command.Owner.Session.Changes);_statement.Dispose();_statement=null;}
        _row=null;_pending=false;_done=false;_hasRows=false;_names=[];
        while(_offset<_sql.Length)
        {
            var prepared=_command.Owner.Session.Prepare(_sql.AsSpan(_offset));_command.Check(prepared.Code);
            if(prepared.ConsumedUtf8Bytes<=0)throw new InvalidDataException("Prepare made no progress");
            _offset+=prepared.ConsumedUtf8Bytes;_statement=prepared.Statement;if(_statement is null)continue;
            _command.Bind(_statement);_names=Enumerable.Range(0,_statement.ColumnCount).Select(_statement.GetColumnName).ToArray();
            _done=false;_pending=Step();
            if(_names.Length>0)return true;
            _affected=Math.Max(0,_affected)+checked((int)_command.Owner.Session.Changes);
            _statement.Dispose();_statement=null;
        }
        return false;
    }
    public override void Close()
    { if(_closed)return;try{_statement?.Dispose();}finally{_statement=null;_closed=true;_row=null;_names=[];if((_behavior&CommandBehavior.CloseConnection)!=0)_command.Owner.Close();} }
    protected override void Dispose(bool disposing){if(disposing)Close();base.Dispose(disposing);}
    public override bool IsClosed=>_closed;
    public override int FieldCount=>_names.Length;
    public override bool HasRows=>_hasRows;
    public override int RecordsAffected=>_affected;
    public override int Depth=>0;
    public override object this[int ordinal]=>GetValue(ordinal);
    public override object this[string name]=>GetValue(GetOrdinal(name));
    public override object GetValue(int ordinal)=>_row?[ordinal]??throw new InvalidOperationException("No current row");
    public override int GetValues(object[] values){int n=Math.Min(values.Length,FieldCount);for(int i=0;i<n;i++)values[i]=GetValue(i);return n;}
    public override string GetName(int ordinal)=>_names[ordinal];
    public override int GetOrdinal(string name)=>Array.FindIndex(_names,n=>n.Equals(name,StringComparison.OrdinalIgnoreCase));
    public override bool IsDBNull(int ordinal)=>GetValue(ordinal) is DBNull;
    public override string GetDataTypeName(int ordinal)=>GetFieldType(ordinal).Name;
    public override Type GetFieldType(int ordinal)=>GetValue(ordinal).GetType();
    public override string GetString(int ordinal)=>(string)GetValue(ordinal);
    public override long GetInt64(int ordinal)=>Convert.ToInt64(GetValue(ordinal),CultureInfo.InvariantCulture);
    public override int GetInt32(int ordinal)=>checked((int)GetInt64(ordinal));
    public override short GetInt16(int ordinal)=>checked((short)GetInt64(ordinal));
    public override byte GetByte(int ordinal)=>checked((byte)GetInt64(ordinal));
    public override bool GetBoolean(int ordinal)=>GetInt64(ordinal)!=0;
    public override double GetDouble(int ordinal)=>Convert.ToDouble(GetValue(ordinal),CultureInfo.InvariantCulture);
    public override float GetFloat(int ordinal)=>(float)GetDouble(ordinal);
    public override decimal GetDecimal(int ordinal)=>(decimal)GetDouble(ordinal);
    public override DateTime GetDateTime(int ordinal)=>DateTime.Parse(GetString(ordinal),CultureInfo.InvariantCulture);
    public override Guid GetGuid(int ordinal)=>Guid.Parse(GetString(ordinal));
    public override char GetChar(int ordinal)=>GetString(ordinal)[0];
    public override long GetBytes(int ordinal,long offset,byte[]? buffer,int bufferOffset,int length)
    { byte[] bytes=(byte[])GetValue(ordinal);if(buffer is null)return bytes.Length;int n=Math.Min(length,bytes.Length-(int)offset);Array.Copy(bytes,offset,buffer,bufferOffset,n);return n; }
    public override long GetChars(int ordinal,long offset,char[]? buffer,int bufferOffset,int length)
    { string s=GetString(ordinal);if(buffer is null)return s.Length;int n=Math.Min(length,s.Length-(int)offset);s.CopyTo((int)offset,buffer,bufferOffset,n);return n; }
    public override System.Collections.IEnumerator GetEnumerator()=>new DbEnumerator(this,false);
}
