using System.Text;
using System.Runtime.InteropServices;
using PumaDB.Core;
using PumaDB.Schema;
using PumaDB.Sql;
using PumaDB.Storage;
using PumaDB.Values;
using PumaDB.Vm;

namespace PumaDB.Api;

public readonly record struct TableColumnMetadata(string DeclaredType, string Collation, bool NotNull, bool PrimaryKey, bool AutoIncrement);
public readonly record struct ColumnMetadata(string Name, string? DeclaredType, string? Schema, string? Table, string? Origin);
public readonly record struct DatabaseFileInfo(string Schema, string Filename, string? WalFilename, bool ReadOnly, int PageSize);

public sealed partial class Database
{
    private Dictionary<string,(object Value,Action<object>? Destroy)>? _clientData;
    public IReadOnlyList<Statement> GetStatements()
    { lock(Gate){List<Statement> result=[];for(var s=_statementHead;s is not null;s=s.Next)result.Add(s);return result;} }
    public Statement? NextStatement(Statement? previous = null)
    { lock(Gate){if(previous is not null && previous.Database!=this)throw new ArgumentException("Statement belongs to another database.");return previous is null?_statementHead:previous.Next;} }
    public IReadOnlyList<DatabaseFileInfo> GetDatabases()
    {lock(Gate){CheckOpen();return Schemas.Values.Select(s=>new DatabaseFileInfo(s.Name,s.Pager.Ephemeral?"":s.Pager.Path,s.Pager.Ephemeral?null:s.Pager.Path+"-wal",s.Pager.ReadOnly,s.Pager.PageSize)).ToArray();}}
    public string? GetDatabaseName(int index) {lock(Gate){CheckOpen();return index<0?null:index==0?Main.Name:index==1?"temp":Schemas.Keys.Where(n=>n!="main"&&n!="temp").ElementAtOrDefault(index-2);}}
    public int DatabaseReadOnly(string schema) {lock(Gate){CheckOpen();return Schemas.TryGetValue(schema,out var value)?value.Pager.ReadOnly?1:0:-1;}}
    public void SetLastInsertRowId(long rowid) {lock(Gate){CheckOpen();LastInsertRowId=rowid;}}
    public void SetError(ResultCode code, string? message = null, int sqlByteOffset = -1)
    {lock(Gate){CheckOpen();LastError=code==ResultCode.Ok?null:new(code,message??EngineInfo.ErrorString(code),sqlByteOffset);}}
    public ResultCode ErrorCode => (ResultCode)((int)(LastError?.Code??ResultCode.Ok)&255);
    public ResultCode ExtendedErrorCode => LastError?.Code??ResultCode.Ok;
    public void SetClientData<T>(string name, T? value, Action<T>? destroy = null) where T:class
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        lock(Gate){CheckOpen();
            if(value is not null && destroy is null)
            {
                _clientData??=new(StringComparer.Ordinal);
                // The ref stays inside this callback-free block. Destructors
                // retain remove-before-callback behavior and may reenter below.
                ref var slot=ref CollectionsMarshal.GetValueRefOrAddDefault(_clientData,name,out bool exists);
                if(!exists || slot.Destroy is null){slot=(value,null);return;}
            }
            if(_clientData?.Remove(name,out var old)==true && old.Destroy is not null)DestroyClientData(old.Value,old.Destroy);
            if(value is not null)(_clientData??=new(StringComparer.Ordinal))[name]=(value,destroy is null?null:AdaptDestructor(destroy));}
    }
    private static Action<object> AdaptDestructor<T>(Action<T> destroy) where T:class => item=>destroy((T)item);
    private void DestroyClientData(object value,Action<object> destroy)=>ReleaseCallback(()=>destroy(value));
    public T? GetClientData<T>(string name) where T:class {lock(Gate){CheckOpen();return _clientData?.GetValueOrDefault(name).Value as T;}}
    private void ClearClientData()
    {if(_clientData is null)return;var values=_clientData.Values.ToArray();_clientData.Clear();foreach(var value in values)if(value.Destroy is not null)ReleaseCallback(()=>value.Destroy(value.Value));}
    /// <summary>Describes a table column. A null column checks table existence,
    /// following sqlite3_table_column_metadata; views are not tables.</summary>
    public TableColumnMetadata GetTableColumnMetadata(string table, string? column, string? schema = null)
    {
        lock(Gate)
        {
            CheckOpen();try
            {
                var target=ResolveTable(new(schema,table));if(target.View is not null)throw new EngineException(ResultCode.Error,"no such table column: "+table+"."+column);
                if(column is null)return new("INTEGER","BINARY",false,true,false);
                int index=target.Table.FindColumn(column);bool rowid=IsRowid(target.Table,column);
                if(index<0 && !rowid)throw new EngineException(ResultCode.Error,"no such table column: "+table+"."+column);
                if(index<0)index=target.Table.RowidAlias;
                if(index<0)return new("INTEGER","BINARY",false,true,false);
                var definition=target.Table.Columns[index];
                return new(definition.DeclaredType,definition.Collation,definition.NotNull,definition.PrimaryKeyPosition!=0,rowid && target.Table.AutoIncrement);
            }
            finally{if(AutoCommit && ActiveReaders==0)EndIdleReads();}
        }
    }
    internal ColumnMetadata DescribeColumn(SqlProgram program, int column)
    {
        SqlExpression? expression=null;SelectSource[] sources=[];
        if(program.Command is SelectCommand select){expression=select.Plan.Columns.ElementAtOrDefault(column);sources=select.Plan.Sources;}
        else if(program.Command is InsertCommand insert){expression=insert.Returning.ElementAtOrDefault(column);sources=[new(insert.Table,insert.Table.Name,"",null)];}
        else if(program.Command is UpdateCommand update){expression=update.Returning.ElementAtOrDefault(column);sources=[new(update.Table,update.Alias??update.Table.Name,"",null)];}
        else if(program.Command is DeleteCommand delete){expression=delete.Returning.ElementAtOrDefault(column);sources=[new(delete.Table,delete.Alias??delete.Table.Name,"",null)];}
        return DescribeExpression(program.ColumnNames[column],expression,sources,null);
    }
    private ColumnMetadata DescribeExpression(string label,SqlExpression? expression,SelectSource[] sources,IReadOnlyList<SelectSource[]>? outer)
    {
        // select.c columnType follows scalar SELECT results, retaining the
        // enclosing name context for correlated and nested FROM references.
        if(expression is SubqueryExpression {PreparedQuery:{Columns.Length:>0} scalarQuery})
        {
            List<SelectSource[]> scopes=outer is null?[]:new(outer);
            scopes.Add(sources);
            return DescribeSelectColumn(scalarQuery,0,scopes) with {Name=label};
        }
        if(expression is NameExpression name)foreach(var source in sources)
        {
            if(name.Parts.Count>1 && !SchemaNames.Equal(name.Parts[^2],source.Alias))continue;
            if((source.Query??source.CommonTable?.Query) is { } query)
            {
                // Materialization changes ownership, not column origin. A
                // named CTE may rename outputs, so resolve its exposed ordinal
                // before following that column into the definition.
                int index=source.ResultTable?.FindColumn(name.Parts[^1])??Array.FindIndex(query.Names,n=>SchemaNames.Equal(n,name.Parts[^1]));
                if(index>=0)return DescribeSelectColumn(query,index,outer) with{Name=label};
                continue;
            }
            var target=source.Resolved??ResolveTable(source.Name);int ordinal=target.Table.FindColumn(name.Parts[^1]);
            if(ordinal>=0)return new(label,target.Table.Columns[ordinal].DeclaredType,target.Schema.Name,target.Table.Name,target.Table.Columns[ordinal].Name);
            if(IsRowid(target.Table,name.Parts[^1]))return new(label,"INTEGER",target.Schema.Name,target.Table.Name,target.Table.RowidAlias<0?"rowid":target.Table.Columns[target.Table.RowidAlias].Name);
        }
        if(outer is {Count:>0})
        {
            var enclosing=outer[^1];
            return DescribeExpression(label,expression,enclosing,outer.Take(outer.Count-1).ToArray());
        }
        return new(label,null,null,null,null);
    }
    private ColumnMetadata DescribeSelectColumn(SelectPlan plan,int column,IReadOnlyList<SelectSource[]>? outer=null)
        => DescribeExpression(plan.Names[column],plan.Columns[column],plan.Sources,outer);
    public ResultCode TryExecute(string sql, Func<IReadOnlyList<SqlValue>,IReadOnlyList<string>,bool>? rowCallback = null)
        => TryExecute(Encoding.UTF8.GetBytes(sql),rowCallback);
    public ResultCode TryExecute(ReadOnlySpan<byte> sqlUtf8, Func<IReadOnlyList<SqlValue>,IReadOnlyList<string>,bool>? rowCallback = null)
    {
        lock(Gate)
        {
            int offset=0;
            try
            {
                CheckOpen();CheckCallbackAccess();
                while(offset<sqlUtf8.Length)
                {
                    var prepared=Prepare(sqlUtf8[offset..]);if(prepared.Code!=ResultCode.Ok)return prepared.Code;
                    using var statement=prepared.Statement;
                    if(statement is not null)
                    {
                        ResultCode code;string[]? names=null;
                        while((code=statement.Step())==ResultCode.Row)if(rowCallback is not null)
                        {
                            names??=Enumerable.Range(0,statement.ColumnCount).Select(statement.GetColumnName).ToArray();
                            var row=Enumerable.Range(0,statement.ColumnCount).Select(statement.CopyValue).ToArray();
                            bool proceed;
                            try{proceed=rowCallback(row,names);}catch(Exception e){throw new EngineException(ResultCode.Abort,"Execution callback failed: "+e.Message,e);}
                            if(!proceed)throw new EngineException(ResultCode.Abort,"query aborted");
                        }
                        if(code!=ResultCode.Done)return code;
                    }
                    if(prepared.ConsumedUtf8Bytes<=0)break;
                    offset+=prepared.ConsumedUtf8Bytes;
                }
                return ResultCode.Ok;
            }
            catch(Exception e)when(IsEngineFailure(e)){return Capture(e);}
        }
    }
    public void Execute(ReadOnlySpan<byte> sqlUtf8)
    {ResultCode code=TryExecute(sqlUtf8);if(code!=ResultCode.Ok)throw new EngineException(code,LastError?.Message??"Execution failed.");}
    public ResultCode FlushCache()
    {lock(Gate){try{CheckOpen();foreach(var schema in Schemas.Values)schema.Pager.Spill();return ResultCode.Ok;}catch(Exception e)when(IsEngineFailure(e)){return Capture(e);}}}
    public long ReleaseMemory()
    {lock(Gate){CheckOpen();long before=Schemas.Values.Sum(s=>s.Pager.CachedBytes);foreach(var schema in Schemas.Values)schema.Pager.ReleaseCache();return before-Schemas.Values.Sum(s=>s.Pager.CachedBytes);}}
    public ResultCode SetLockTimeout(int milliseconds, int flags = 0)
    {lock(Gate){CheckOpen();return ResultCode.Ok;}} // Pinned default lacks SQLITE_ENABLE_SETLK_TIMEOUT: native no-op.
}

public sealed partial class Statement
{
    private ColumnMetadata[]? _metadata;
    private ParsedSqlStatement? _explainParsed;
    internal ParsedSqlStatement ExecutionParsed=>_explainParsed??Parsed;
    internal void InvalidateMetadata()=>_metadata=null;
    public int ExplainMode => Program.Command is ExplainCommand e?e.QueryPlan?2:1:0;
    public ResultCode SetExplainMode(int mode)
    {
        lock(_database.Gate)
        {
            if(_disposed || _machine is not null || _database.RestrictedCallback || mode is <0 or >2)return ResultCode.Misuse;
            var tokens=Parsed.Tokens;int skip=tokens.Count>0 && tokens[0].Is("EXPLAIN")?tokens.Count>2 && tokens[1].Is("QUERY")?3:1:0;
            string body=SqlUtf8.GetString(SqlUtf8.GetBytes(Parsed.Sql).AsSpan(skip==0?0:tokens[skip].Start,Parsed.TailOffset-(skip==0?0:tokens[skip].Start)));
            try{var parsed=SqlParser.ParseForExecution((mode==0?"":mode==1?"EXPLAIN ":"EXPLAIN QUERY PLAN ")+body,_database.Limits);Program=_database.CompilePrepared(parsed,RequiresSchema,Options);_explainParsed=parsed;SchemaVersion=_database.SchemaVersion;_metadata=null;return ResultCode.Ok;}
            catch(Exception e)when(Database.IsEngineFailure(e)){return _database.Capture(e);}
        }
    }
    public ColumnMetadata GetColumnMetadata(int column)
    {lock(_database.Gate){ObjectDisposedException.ThrowIf(_disposed,this);if((uint)column>=(uint)ColumnCount)throw new ArgumentOutOfRangeException(nameof(column));_metadata??=Enumerable.Range(0,ColumnCount).Select(c=>_database.DescribeColumn(Program,c)).ToArray();return _metadata[column];}}
    public string? GetDeclaredType(int column) => GetColumnMetadata(column).DeclaredType;
    public int GetInt32(int column) => unchecked((int)GetInt64(column));
    public ReadOnlySpan<byte> GetText(int column, TextEncoding encoding)
    {
        SqliteText.Validate(encoding);var value=Value(column);if(value.Type==StorageClass.Null)return [];
        // sqlite3_value_text16 converts a BLOB's UTF-8 representation. SQL
        // CAST instead interprets raw bytes in the connection encoding, so
        // do not reuse that reinterpretation for the column conversion API.
        if(value.Type==StorageClass.Blob && encoding!=TextEncoding.Utf8)value=value.Cast(Affinity.Text);
        _row![column]=value.Cast(Affinity.Text,encoding);return _row[column].Bytes;
    }
    public int GetByteCount(int column, TextEncoding encoding = TextEncoding.Utf8)
        => Value(column).Type==StorageClass.Blob && encoding==TextEncoding.Utf8?Value(column).ByteLength:GetText(column,encoding).Length;
    public SqlValue GetValue(int column) => Value(column);
    public ResultCode BindText(int index, ReadOnlySpan<byte> text, TextEncoding encoding) => Set(index,SqlValue.FromText(text,encoding));
    public ResultCode BindObject<T>(int index,T value) where T:class => BindValue(index,SqlValue.FromObject(value));
    public string ExpandedSql
    {
        get
        {
            lock(_database.Gate)
            {
                ObjectDisposedException.ThrowIf(_disposed,this);byte[] sql=SqlUtf8.GetBytes(Parsed.Sql);var output=new StringBuilder();int offset=0;
                foreach(var token in Parsed.Tokens)if(token.ParameterIndex>0)
                {output.Append(Encoding.UTF8.GetString(sql.AsSpan(offset,token.Start-offset)));output.Append(SqlLiteral(Bindings[token.ParameterIndex-1]));offset=token.End;}
                output.Append(Encoding.UTF8.GetString(sql.AsSpan(offset,Parsed.TailOffset-offset)));return output.ToString();
            }
        }
    }
    private static string SqlLiteral(SqlValue value)=>value.Type switch
    {
        StorageClass.Null=>"NULL",StorageClass.Blob=>"x'"+Convert.ToHexString(value.Bytes)+"'",
        StorageClass.Text=>value.Bytes.Contains((byte)0)?"CAST(x'"+Convert.ToHexString(value.Reencode(TextEncoding.Utf8).Bytes)+"' AS TEXT)":"'"+value.GetText().Replace("'","''",StringComparison.Ordinal)+"'",
        _=>value.GetText()
    };
}
