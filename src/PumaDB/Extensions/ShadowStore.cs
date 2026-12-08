using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Values;

namespace PumaDB.Extensions;

// Like the extension's prepared sqlite3_stmt array: reuse nested SQL programs,
// while letting the core own authorizers, indexes, transactions and savepoints.
internal sealed class ShadowStore(Database database,PrepareOptions options=default,bool corruptPreparation=false) : IDisposable
{
    private readonly Dictionary<string,Statement> _statements=new(StringComparer.Ordinal);
    private ulong _moduleGeneration;
    internal long FtsDataReads;
    internal sealed class ModuleQuery(string sql)
    {
        internal readonly string Sql=sql;
        internal Statement? Prepared;
        internal ulong Generation;
    }
    internal static string Quote(string name)=>"\""+name.Replace("\"","\"\"",StringComparison.Ordinal)+"\"";
    internal static string Name(string schema,string name)=>Quote(schema)+"."+Quote(name);
    private Statement Bind(string sql,ReadOnlySpan<SqlValue> values,out bool newlyPrepared)
    {
        if(!_statements.TryGetValue(sql,out var s))
        {
            newlyPrepared=true;
            var prepared=database.Prepare(sql,options);
            if(prepared.Statement is null && corruptPreparation && prepared.Code==ResultCode.Error)
                throw new EngineException(ResultCode.Corrupt,"database disk image is malformed");
            s=prepared.Statement??throw new EngineException(prepared.Code,
                options.FromDdl && prepared.Code==ResultCode.Error?"SQL logic error":database.LastError?.Message??"shadow statement preparation failed");
            database.OwnShadowStatement(s);
            _statements.Add(sql,s);
        }
        else newlyPrepared=false;
        // Every execution resets and clears in its finally block. Repeating
        // both operations here adds two API/lifetime transitions per lookup.
        // FTS callbacks, like RTREE callbacks, already own the connection
        // gate. Module bindings live only through this execution and reset;
        // do not enter the same lock separately for every key component.
        try{Check(s.BindModuleValues(values));}
        catch{s.ResetModule();throw;}
        return s;
    }
    internal List<SqlValue[]> Read(string sql,params ReadOnlySpan<SqlValue> values)
    {
        var s=Bind(sql,values,out bool newlyPrepared);List<SqlValue[]> rows=[];
        try{ResultCode code;while((code=s.Step())==ResultCode.Row){var row=new SqlValue[s.ColumnCount];for(int i=0;i<row.Length;i++)row[i]=s.CopyValue(i);rows.Add(row);}Check(code,s,newlyPrepared);return rows;}
        finally{s.ResetModule();}
    }
    internal SqlValue[]? One(string sql,params ReadOnlySpan<SqlValue> values)
    {
        var s=Bind(sql,values,out bool newlyPrepared);
        try{var code=s.Step();if(code==ResultCode.Done)return null;Check(code,s,newlyPrepared);var row=new SqlValue[s.ColumnCount];for(int i=0;i<row.Length;i++)row[i]=s.CopyValue(i);return row;}
        finally{s.ResetModule();}
    }
    // An owned scalar avoids parameter/result arrays on extension point reads.
    // The normal statement still owns authorization and transaction handling.
    internal SqlValue? Scalar(string sql,params ReadOnlySpan<SqlValue> values)
    {
        var s=Bind(sql,values,out bool newlyPrepared);
        try{var code=s.Step();if(code==ResultCode.Done)return null;Check(code,s,newlyPrepared);return s.CopyValue(0);}
        finally{s.ResetModule();}
    }
    internal long Write(string sql,params ReadOnlySpan<SqlValue> values)
    {
        var s=Bind(sql,values,out bool newlyPrepared);try{Check(s.Step(),s,newlyPrepared);return database.LastInsertRowId;}finally{s.ResetModule();}
    }
    // RTREE's module entry points already own the connection gate. Keep this
    // explicit path separate from the FTS hot methods and their runtime history.
    private Statement BindModule(ModuleQuery query,ReadOnlySpan<SqlValue> values)
    {
        var statement=query.Prepared;
        if(statement is null || query.Generation!=_moduleGeneration)statement=PrepareModule(query);
        try{Check(statement.BindModuleValues(values));}
        catch{statement.ResetModule();throw;}
        return statement;
    }
    internal Statement PrepareModule(ModuleQuery query)
    {
        if(!_statements.TryGetValue(query.Sql,out var statement))
        {
            // rtreeSqlInit uses PERSISTENT | NO_VTAB, including trigger
            // dependencies. User statements invoked by callbacks keep their
            // own prepare options and the module's busy-write guard.
            var prepared=database.Prepare(query.Sql,new(Persistent:true,NoVirtualTables:true));statement=prepared.Statement??throw new EngineException(prepared.Code,database.LastError?.Message??"shadow statement preparation failed");
            database.OwnShadowStatement(statement);_statements.Add(query.Sql,statement);
        }
        query.Prepared=statement;query.Generation=_moduleGeneration;return statement;
    }
    internal SqlValue? ScalarModule(ModuleQuery sql,params ReadOnlySpan<SqlValue> values)
    {
        WorkDiagnostics.Count(WorkCounter.RtreeShadowReads);
        var statement=BindModule(sql,values);
        try{var code=statement.Step();if(code==ResultCode.Done)return null;Check(code);return statement.CopyValue(0);}
        finally{statement.ResetModule();}
    }
    internal SqlValue[]? OneModule(ModuleQuery sql,params ReadOnlySpan<SqlValue> values)
    {
        WorkDiagnostics.Count(WorkCounter.RtreeShadowReads);
        var statement=BindModule(sql,values);
        try
        {
            var code=statement.Step();if(code==ResultCode.Done)return null;Check(code);
            var row=new SqlValue[statement.ColumnCount];for(int i=0;i<row.Length;i++)row[i]=statement.CopyValue(i);return row;
        }
        finally{statement.ResetModule();}
    }
    internal long WriteModule(ModuleQuery sql,params ReadOnlySpan<SqlValue> values)
    {
        WorkDiagnostics.Count(WorkCounter.RtreeShadowWrites);
        var statement=BindModule(sql,values);
        try{Check(statement.Step());return database.LastInsertRowId;}
        finally{statement.ResetModule();}
    }
    internal long NewRowId(string table,string column)
    {
        // Native's rowid allocator visits the last B-tree entry. A wrapped
        // MAX aggregate can fall back to a full scan with a progress handler.
        long max=Scalar("SELECT "+column+" FROM "+table+" ORDER BY "+column+" DESC LIMIT 1")?.ToInteger()??0;
        if(max<long.MaxValue)return max+1;
        return RandomRowId(table,column);
    }
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private long RandomRowId(string table,string column)
    {
        // Match OP_NewRowid's 62-bit range and the connection's selected VFS.
        var vfs=database.Options.Vfs??PumaDB.Platform.PlatformVfs.Default;
        Span<byte> bytes=stackalloc byte[8];
        for(int i=0;i<100;i++)
        {
            vfs.FillRandom(bytes);
            long id=(System.Buffers.Binary.BinaryPrimitives.ReadInt64LittleEndian(bytes)&(long.MaxValue>>1))+1;
            if(One("SELECT 1 FROM "+table+" WHERE "+column+"=?1",SqlValue.FromInteger(id)) is null)return id;
        }
        throw new EngineException(ResultCode.Full,"database or disk is full");
    }
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private void Check(ResultCode code,Statement? statement=null,bool newlyPrepared=false)
    {
        if(code is not (ResultCode.Ok or ResultCode.Row or ResultCode.Done))Throw(code,statement,newlyPrepared);
    }
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private void Throw(ResultCode code,Statement? statement,bool newlyPrepared)
    {
        string message=database.LastError?.Message??"shadow statement failed";
        // fts3 returns the internal prepare/step code without installing the
        // backing statement's diagnostic in sqlite3_vtab.zErrMsg.
        if(options.FromDdl && code==ResultCode.Error)
            throw new EngineException(ResultCode.Error,"SQL logic error");
        // FTS5 propagates the backing statement's result code without its
        // private UNIQUE diagnostic. Keep the extended code for the C# API.
        if(corruptPreparation && ((int)code&255)==(int)ResultCode.Constraint)
            throw new EngineException(code,"constraint failed");
        // Trigger dependencies can be prepared on the first Step. FTS5 maps
        // an initial NO_VTAB prepare failure to corruption; automatic reprepare
        // of a cached statement instead returns SQLITE_ERROR. Keep the cause
        // separate from the public "no such table" diagnostic.
        if(corruptPreparation && code==ResultCode.Error && statement?.VirtualTableProhibited==true)
        {
            // A failed native prepare never enters FTS5's statement cache.
            // Discard our deferred prepare too, so retries retain that contract.
            if(newlyPrepared)
            {
                _statements.Remove(statement.Parsed.Sql);
                statement.Dispose();
            }
            throw new EngineException(newlyPrepared?ResultCode.Corrupt:ResultCode.Error,
                newlyPrepared?"database disk image is malformed":"SQL logic error");
        }
        throw new EngineException(code,message);
    }
    public void Dispose(){_moduleGeneration++;foreach(var s in _statements.Values)s.Dispose();_statements.Clear();}
}
