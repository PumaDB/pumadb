using System.Text;
using PumaDB.Core;
using PumaDB.Platform;
using PumaDB.Schema;
using PumaDB.Sql;
using PumaDB.Storage;
using PumaDB.Values;
using PumaDB.Vm;

namespace PumaDB.Api;

/// <summary>Managed SQLite-compatible connection. Each connection serializes operations.</summary>
public sealed partial class Database : IDisposable
{
    private readonly object _gate = new();
    internal object Gate
    {
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        get { CheckAsyncAccess(); return _gate; }
    }
    internal readonly DatabaseOptions Options;
    internal readonly Dictionary<string, DatabaseSchema> Schemas = new(SchemaNames.Comparer);
    private Statement? _statementHead;
    private bool _closing, _closed;
    private int _interrupt, _steps;
    internal bool ExplicitTransaction;
    internal readonly List<string> Savepoints = [];
    internal int ActiveReaders;
    internal int TriggerDepth;
    internal SqlRow? TriggerOld, TriggerNew;
    internal string? TriggerSchema;
    internal (TableDefinition Table, TriggerEvent Event)? TriggerBinding;
    internal bool SchemaNameValidation;
    internal bool ForeignKeys, RecursiveTriggers;
    internal long StatementSequence;
    public EngineLimits Limits { get; } = new();
    public ErrorInfo? LastError { get; private set; }
    public long Changes { get; internal set; }
    public long TotalChanges { get; internal set; }
    public long LastInsertRowId { get; internal set; }
    public bool AutoCommit => !ExplicitTransaction && Savepoints.Count == 0;
    private readonly Dictionary<DatabaseSchema, long> _schemaRevisions = [];
    private long _mainRevision = -1;
    private DatabaseSchema _main;
    internal long SchemaVersion { get; private set; }
    private bool _bindingLoadedSchema;
    internal PrepareOptions PreparationOptions;
    internal DatabaseSchema Main => _main;

    private Database(string filename, DatabaseOptions options, PagePager? suppliedPager = null)
    {
        // Mutable callback fields own these roots, so replacing a handler also
        // releases a handler originally supplied through open options.
        Options = options.Progress is not null || options.Authorizer is not null || options.Storage.BusyHandler is not null
            ? options with{Progress=null,Authorizer=null,Storage=options.Storage with{BusyHandler=null}}:options;
        ForeignKeys = options.ForeignKeys; RecursiveTriggers = options.RecursiveTriggers;
        _defensive=options.Defensive;_trustedSchema=options.TrustedSchema;
        _progress=options.Progress;_progressInterval=Math.Max(1,options.ProgressInterval);Authorizer=options.Authorizer;
        _busy=options.Storage.BusyHandler;
        PagePager pager = suppliedPager ?? OpenPager(filename,Options.Storage);
        if (suppliedPager is not null && _busy is not null) InstallBusy(pager);
        try { _main = new("main", pager, this); Schemas.Add("main", _main); _interruptPagers=[pager]; }
        catch { pager.Dispose(); throw; }
    }
    public static Database Open(string filename, DatabaseOptions? options = null)
    {var configured=EngineInfo.OpenOptions(options);try{return new(filename,configured);}catch{EngineInfo.Closed();throw;}}
    public static OpenResult TryOpen(string filename, DatabaseOptions? options = null)
    {
        try { return new(ResultCode.Ok, Open(filename, options), null); }
        catch (Exception e) when (IsEngineFailure(e)) { var error = Error(e); return new(error.Code, null, error); }
    }
    public PrepareResult Prepare(string sql, PrepareOptions options = default)
    {
        ArgumentNullException.ThrowIfNull(sql);
        return PrepareCore(sql, default, options);
    }
    public PrepareResult Prepare(ReadOnlySpan<byte> sqlUtf8, PrepareOptions options = default)
        => PrepareCore(null, sqlUtf8, options);
    private PrepareResult PrepareCore(string? sql, ReadOnlySpan<byte> sqlUtf8, PrepareOptions options)
    {
        lock (Gate)
        {
            if (_closing || _closed || _restrictedCallback!=0) return new(ResultCode.Misuse, null, 0);
            if (BackupDestinationActive)
            {
                LastError = new(ResultCode.Busy, "destination database is in use");
                return new(ResultCode.Busy, null, 0);
            }
            ClearIdleInterrupt();
            PreparationDiagnostics.Begin(sql is null);
            int consumed = 0;
            try
            {
                // Three bytes per UTF-16 code unit bounds even replacement
                // characters; avoid scanning an entire unused string tail when
                // this proves the full input fits the configured byte limit.
                int byteLength = sql is null ? sqlUtf8.Length :
                    sql.Length <= Limits[LimitCategory.SqlLength] / 3 ? 0 : Encoding.UTF8.GetByteCount(sql);
                if (byteLength > Limits[LimitCategory.SqlLength]) throw new EngineException(ResultCode.TooBig, "statement too long");
                // Byte preparation preserves the original byte length even for
                // malformed UTF-8. String preparation has its own UTF-16 bound.
                int validatedLength = byteLength;
                bool invalidUtf8=false;
                sql = sql is null ? DecodeSqlSource(sqlUtf8,out invalidUtf8) : SqlTokenizer.NormalizeSqlText(sql);
                PreparationDiagnostics.Source(sql);
                PreparationDiagnostics.Mark("tokenize-grammar-parameters");
                if(!CommentsEnabled && SqlTokenizer.Tokenize(sql,includeTrivia:true).Any(t=>t.Kind==SqlTokenKind.COMMENT))throw new EngineException(ResultCode.Error,"comments are disabled");
                ParsedSqlStatement parsed = SqlParser.ParseForExecution(sql, Limits, validatedLength, normalized: true);
                consumed = parsed.TailOffset;
                PreparationDiagnostics.Mark("schema");
                if (parsed.IsEmpty) return new(ResultCode.Ok, null, parsed.TailOffset);
                bool requiresSchema = RequiresSchema(parsed);
                if (requiresSchema) RefreshSchemas(loadOnly: Limits[LimitCategory.Schema] == EngineLimits.MaximumSchemaObjects);
                SqlProgram program = CompilePrepared(parsed, requiresSchema,options);
                PreparationDiagnostics.Mark("statement-ownership");
                if(Limits.ValueLength<1_000_000_000)CheckColumnNameLengths(program);
                // A failed prepare must not leave an unreturned statement
                // linked to the connection (prepare.c finalizes that VDBE).
                EndIdleReads();
                var statement = new Statement(this, parsed, program, requiresSchema,options,invalidUtf8);
                // vdbeaux.c links prepared VDBEs directly to their connection.
                // No hash or separate collection entry is needed for ownership.
                statement.Next = _statementHead;
                if (_statementHead is not null) _statementHead.Previous = statement;
                _statementHead = statement;
                LastError = null; return new(ResultCode.Ok, statement, parsed.TailOffset);
            }
            catch (Exception e) when (IsEngineFailure(e))
            {
                ResultCode code = Capture(e);
                if(!options.DontLog)ReportLog(code,e.Message);
                EndIdleReads();
                return new(code, null, consumed != 0 ? consumed : e is SqlParseException { TailOffset: >= 0 } parseError ?
                    parseError.TailOffset : LastError?.SqlByteOffset >= 0 ? LastError.Value.SqlByteOffset : 0);
            }
#if PUMADB_PREPARATION_DIAGNOSTICS
            finally { PreparationDiagnostics.End(); }
#endif
        }
    }
    internal SqlProgram CompilePrepared(ParsedSqlStatement parsed, bool requiresSchema, PrepareOptions options=default)
    {
        // prepare.c reuses an initialized schema. OP_Transaction verifies its
        // cookie at execution; schemaIsValid retries a failed name resolution.
        // Keep this scope separate from execution/trigger binding and reentrant
        // authorizer callbacks, which may themselves prepare statements.
        bool previous = _bindingLoadedSchema; _bindingLoadedSchema = true;
        var priorOptions=PreparationOptions;PreparationOptions=options;
        try
        {
            try { return SqlCompiler.Compile(this, parsed); }
            catch (Exception e) when (requiresSchema &&
                (e is EngineException { Code: ResultCode.Error } or SqlParseException { Code: ResultCode.Error }))
            {
                long version = SchemaVersion;
                RefreshSchemas();
                if (version == SchemaVersion) throw;
                return SqlCompiler.Compile(this, parsed);
            }
        }
        finally { _bindingLoadedSchema = previous;PreparationOptions=priorOptions; }
    }
    private bool RequiresSchema(ParsedSqlStatement parsed)
    {
        // Transaction-control opcodes do not resolve schema objects. In
        // particular, a savepoint and its rollback must remain available when
        // the statement between them encounters a malformed catalog.
        if(IsTransactionControl(parsed))
        {
            // A corrupt catalog must not prevent recovery, but a failed pager
            // still permits only a full rollback (not ROLLBACK TO).
            if(!IsFullRollback(parsed))foreach(var schema in Schemas.Values)schema.Pager.CheckState();
            return false;
        }
        // Native preparation loads schema when resolving a source. This narrow
        // proof keeps literal/function SELECTs independent of database reads.
        // IN table is shorthand for a source-bearing subquery without FROM.
        if(parsed.Tokens[0].Kind!=SqlTokenKind.SELECT)
        {
            if(parsed.Tokens[0].Kind!=SqlTokenKind.PRAGMA)return true;
            int name=parsed.Tokens.Count>3 && parsed.Tokens[2].Kind==SqlTokenKind.DOT?3:1;
            // These connection switches do not inspect the catalog. They
            // remain available before loading a deliberately malformed schema.
            return !parsed.Tokens[name].Is("writable_schema") && !parsed.Tokens[name].Is("foreign_keys") &&
                !parsed.Tokens[name].Is("wal_checkpoint") && !parsed.Tokens[name].Is("locking_mode");
        }
        if (Limits[LimitCategory.Schema] != EngineLimits.MaximumSchemaObjects) return true;
        foreach (ref readonly SqlToken token in SqlTokenList.AsSpan(parsed.Tokens))
            if (token.Kind is SqlTokenKind.FROM or SqlTokenKind.WITH or SqlTokenKind.IN) return true;
        return false;
    }
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private void CheckColumnNameLengths(SqlProgram program)
    {
        foreach(string column in program.ColumnNames)
            if(Encoding.UTF8.GetByteCount(column)>Limits.ValueLength)throw new EngineException(ResultCode.TooBig,"string or blob too big");
    }
    private static bool IsTransactionControl(ParsedSqlStatement parsed) => parsed.Tokens.Count>0 &&
        parsed.Tokens[0].Kind is SqlTokenKind.BEGIN or SqlTokenKind.COMMIT or SqlTokenKind.END or
            SqlTokenKind.ROLLBACK or SqlTokenKind.SAVEPOINT or SqlTokenKind.RELEASE;
    private static bool IsFullRollback(ParsedSqlStatement parsed)
    {
        if(parsed.Tokens.Count==0 || parsed.Tokens[0].Kind!=SqlTokenKind.ROLLBACK)return false;
        int next=1;
        if(next<parsed.Tokens.Count && parsed.Tokens[next].Kind==SqlTokenKind.TRANSACTION)next++;
        return next>=parsed.Tokens.Count || parsed.Tokens[next].Kind!=SqlTokenKind.TO;
    }
    public void Execute(string sql)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(sql); int offset = 0;
        while (offset < bytes.Length)
        {
            var result = Prepare(bytes.AsSpan(offset));
            if (result.Code != ResultCode.Ok) throw new EngineException(result.Code, LastError?.Message ?? "Prepare failed.");
            using Statement? statement = result.Statement;
            if (statement is not null)
            {
                ResultCode code; do { code = statement.Step(); } while (code == ResultCode.Row);
                if (code != ResultCode.Done) throw new EngineException(code, LastError?.Message ?? "Execution failed.");
            }
            if (result.ConsumedUtf8Bytes <= 0) break;
            offset += result.ConsumedUtf8Bytes;
        }
    }
    public IReadOnlyList<SqlValue[]> Query(string sql, params SqlValue[] parameters)
    {
        var result = Prepare(sql);
        if (result.Code != ResultCode.Ok) throw new EngineException(result.Code, LastError?.Message ?? "Prepare failed.");
        using Statement statement = result.Statement ?? throw new EngineException(ResultCode.Error, "Expected a statement.");
        if (parameters.Length != statement.ParameterCount) throw new ArgumentException("Provide every numbered binding.", nameof(parameters));
        for (int i = 0; i < parameters.Length; i++)
        {
            ResultCode bind = statement.BindValue(i + 1, parameters[i]);
            if (bind != ResultCode.Ok) throw new EngineException(bind, EngineInfo.ErrorString(bind));
        }
        List<SqlValue[]> rows = [];
        ResultCode code;
        while ((code = statement.Step()) == ResultCode.Row)
        {
            var row = new SqlValue[statement.ColumnCount];
            for (int i = 0; i < row.Length; i++) row[i] = statement.CopyValue(i);
            rows.Add(row);
        }
        if (code != ResultCode.Done) throw new EngineException(code, LastError?.Message ?? "Execution failed.");
        return rows;
    }
    public TransactionState GetTransactionState(string? schema = null)
    {
        lock (Gate) return (schema is null ? Schemas.Values.Max(s => (int)s.Pager.TransactionState) : (int)Schema(schema).Pager.TransactionState) switch
        { 1 => TransactionState.Read, 2 => TransactionState.Write, _ => TransactionState.None };
    }
    public CheckpointResult Checkpoint(CheckpointMode mode = CheckpointMode.Passive, string? schema = null)
    {
        lock(Gate)
        {
            CheckOpen();
            // A TEMP-only cursor does not own main's schema-cookie read.
            // EndIdleReads retains actual schema owners and transaction reads.
            EndIdleReads();
            try
            {
                if(schema is not null && schema.Length!=0)
                {
                    if(!Schemas.TryGetValue(schema,out var selected))
                    {
                        if(SchemaNames.Equal(schema,"temp"))return new(ResultCode.Ok,0,0);
                        throw new EngineException(ResultCode.Error,"unknown database: "+schema);
                    }
                    return selected.Pager.Ephemeral?new(ResultCode.Ok,0,0):selected.Pager.Checkpoint(mode);
                }
                // main.c sqlite3Checkpoint reports the first schema's counters,
                // then visits every attached database. BUSY allows later schemas
                // to progress; a harder error terminates the operation.
                CheckpointResult result=default;
                bool first=true;
                foreach(var item in Schemas.Values)
                {
                    var current=item.Pager.Ephemeral?new CheckpointResult(ResultCode.Ok,0,0):item.Pager.Checkpoint(mode);
                    if(first){result=current;first=false;}
                    else if(current.Code!=ResultCode.Ok)result=result with{Code=current.Code};
                    if(current.Code is not (ResultCode.Ok or ResultCode.Busy))break;
                }
                return result;
            }
            finally
            {
                // main.c sqlite3_wal_checkpoint_v2 expires interruption only
                // when no statement is active. A nested checkpoint must still
                // interrupt its outer SELECT on the next step.
                ClearIdleInterrupt();
            }
        }
    }
    public void Interrupt()
    {
        // Publish the connection flag last: an idle reset observing it must
        // also see every pager flag, rather than leave a late pager interrupted.
        foreach(var pager in Volatile.Read(ref _interruptPagers))pager.Interrupt();
        Volatile.Write(ref _interrupt, 1);
    }
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private void ClearIdleInterrupt()
    {
        // Like vdbeapi.c sqlite3Step, interruption expires after all running
        // statements finish. Prepare can read schema pages before Step runs.
        if(IsInterrupted && !StatementsBusy())
        { Volatile.Write(ref _interrupt, 0); foreach(var pager in _interruptPagers)pager.ClearInterrupt(); }
    }
    internal void Tick()
    {
        if (Volatile.Read(ref _interrupt) != 0) throw new EngineException(ResultCode.Interrupt, "interrupted");
        if (_progress is not null && ++_steps >= _progressInterval)
        {
            _steps = 0; bool stop;
            try { stop = InvokeHook(_progress); }
            catch (Exception error) { throw new EngineException(ResultCode.Error, "Progress callback failed: " + error.Message); }
            if (stop) throw new EngineException(ResultCode.Interrupt, "interrupted");
        }
    }
    internal void Reprepare(Statement statement)
    {
        ClearIdleInterrupt();
        if(statement.Program.Command is ControlCommand {TemporaryTriggerTarget: {Schema.Name:not "temp"}})
        {
            // Native CREATE TEMP TRIGGER retains its prepared external target.
            // Refresh the catalogs for subsequent work without rebinding that
            // target against a different connection's newer schema cookie.
            RefreshSchemas();
            statement.SchemaVersion=SchemaVersion;statement.BindingsChanged=false;
            return;
        }
        if ((statement.RequiresSchema || Limits[LimitCategory.Schema] != EngineLimits.MaximumSchemaObjects) && !IsTransactionControl(statement.Parsed)) RefreshSchemas();
        if (statement.SchemaVersion != SchemaVersion || statement.BindingsChanged && !_queryPlannerStability)
        {
            var prior=_planningBindings;_planningBindings=_queryPlannerStability?null:statement.Bindings;
            try {statement.Program = CompilePrepared(statement.ExecutionParsed,statement.RequiresSchema,statement.Options);statement.InvalidateMetadata();statement.SchemaVersion = SchemaVersion;statement.Count(StatementStatus.Reprepares);}
            finally{_planningBindings=prior;}
        }
        statement.BindingsChanged=false;
    }
    internal void Authorize(string action, string? name = null, string? column = null, string schema = "main")
    {
        if (Authorizer is null) return;
        if (InvokeAuthorizer(new(action, name, column, schema)) == AuthorizationResult.Deny)
            throw new EngineException(ResultCode.Authorization, "not authorized");
    }
    internal AuthorizationResult InvokeAuthorizer(AuthorizationRequest request)
    {
        if(SchemaNameValidation)return AuthorizationResult.Allow;
        if(request.Context is null && AuthorizationContext is not null)request=request with {Context=AuthorizationContext};
        AuthorizationResult result;
        try { result=Authorizer?.Invoke(request) ?? AuthorizationResult.Allow; }
        catch (Exception error) { throw new EngineException(ResultCode.Error, "Authorizer callback failed: " + error.Message); }
        if(result is not (AuthorizationResult.Allow or AuthorizationResult.Deny or AuthorizationResult.Ignore))
            throw new EngineException(ResultCode.Error,"authorizer malfunction");
        return result;
    }
    internal string? AuthorizationContext;
    internal bool AuthorizingDefault;
    internal bool AuthorizingImplicitJoin;
    internal string? TriggerAuthorizationSchema;
    internal DatabaseSchema Schema(string name)
    {
        if(!Schemas.TryGetValue(name,out var schema))throw new EngineException(ResultCode.Error,$"unknown database {name}");
        schema.ValidateEncoding();return schema;
    }
    internal void RefreshSchemas(bool loadOnly = false)
    {
        PreparationDiagnostics.Count("schema-refresh-requests");
        if (Schemas.Count == 1)
        {
            RefreshSchema(_main, loadOnly);
            if (_schemaRevisions.Count == 1 && _mainRevision == _main.Revision) return;
            _schemaRevisions.Clear(); _schemaRevisions.Add(_main, _main.Revision);
            _mainRevision = _main.Revision; SchemaVersion++; return;
        }
        bool changed = _schemaRevisions.Count != Schemas.Count;
        foreach (var schema in Schemas.Values)
        {
            RefreshSchema(schema, loadOnly);
            if (!_schemaRevisions.TryGetValue(schema, out long revision) || revision != schema.Revision) changed = true;
        }
        if (!changed) return;
        if(Schemas.TryGetValue("temp",out var temporary) && temporary.Catalog is not null &&
            temporary.Catalog.Entries.Any(entry=>entry.Type=="trigger"))
        {temporary.Invalidate();temporary.Refresh();}
        _schemaRevisions.Clear();
        foreach (var schema in Schemas.Values) _schemaRevisions.Add(schema, schema.Revision);
        _mainRevision = _main.Revision;
        SchemaVersion++;
    }
    private void RefreshSchema(DatabaseSchema schema, bool loadOnly)
    {
        if (loadOnly) { schema.Pager.CheckState(); schema.EnsureLoaded(); } else schema.Refresh();
        if (schema.Catalog.ObjectCount > Limits[LimitCategory.Schema])
            throw new EngineException(ResultCode.Error, "too many schema objects");
    }
    internal void EndIdleReads()
    {
        // Schema-cookie reads during preparation are not OP_Transaction reads.
        // A scalar-only outer statement is not a B-tree reader either. Check
        // actual schema owners even while another statement is executing.
        // Retain only schemas actually used by the explicit transaction; an
        // unrelated ATTACH must not acquire its snapshot before its first read.
        foreach (var schema in Schemas.Values)
            if (!HasSchemaOwners(schema) && schema.Pager.TransactionState == PagerTransactionState.Read &&
                (AutoCommit || !ReferenceEquals(schema,_lastTransactionSchema) && !_transactionSchemas.Contains(schema)))
                schema.Pager.Rollback();
    }
    internal static bool IsEngineFailure(Exception e) => e is EngineException or SqlParseException or VfsException or IOException or OverflowException or OutOfMemoryException;
    internal static ErrorInfo Error(Exception e) => e switch
    {
        EngineException engine => new(engine.Code, engine.SqlDiagnostic ?? engine.Message),
        SqlParseException parse => new(parse.Code, parse.Message, parse.ErrorOffset),
        VfsException io => new((ResultCode)io.ResultCode, io.SqlDiagnostic ?? EngineInfo.ErrorString((ResultCode)io.ResultCode), NativeError: io.NativeError),
        OutOfMemoryException => new(ResultCode.NoMemory, "Out of memory."),
        OverflowException => new(ResultCode.TooBig, "Value exceeds the supported limit."),
        _ => new(ResultCode.IoError, e.Message)
    };
    internal ResultCode Capture(Exception e) { CaptureAsyncCleanup(e); LastError = Error(e); return LastError.Value.Code; }
    internal void RestoreStatementError(Exception? error) => LastError = error is null ? null : Error(error);
    internal ResultCode BindingResult(ResultCode code)
    {
        LastError = code == ResultCode.Ok ? null : new ErrorInfo(code, code switch
        {
            ResultCode.Range => "column index out of range",
            ResultCode.TooBig => "string or blob too big",
            _ => "bad parameter or other API misuse"
        });
        return code;
    }
    internal void Release(Statement statement)
    {
        if(statement.ModuleOwned)return;
        if (statement.Previous is { } previous) previous.Next = statement.Next;
        else _statementHead = statement.Next;
        if (statement.Next is { } next) next.Previous = statement.Previous;
        statement.Previous = statement.Next = null;
        if (_closing && _statementHead is null && MaintenanceChildren == 0) CloseCore();
    }
    internal void OwnShadowStatement(Statement statement)
    {Release(statement);statement.ModuleOwned=true;}
    public ResultCode TryClose()
    {
        lock (Gate)
        {
            if (_closed) return ResultCode.Ok;
            if (_statementHead is not null || MaintenanceChildren != 0 || CallbackDepth!=0)
            {
                LastError = new(ResultCode.Busy, "unable to close due to unfinalized statements or unfinished backups");
                return ResultCode.Busy;
            }
            _closing = true;
            try{CloseCore();return ResultCode.Ok;}catch(Exception e)when(IsEngineFailure(e)){return Capture(e);}
        }
    }
    public void Dispose()
    { lock (Gate) { _closing = true; if (_statementHead is null && MaintenanceChildren == 0) CloseCore(); } }
    private void CloseCore()
    {
        if (_closed) return;
        _closed=true;_sqlSourceCache=null;Exception? failure=null;
        void Cleanup(Action action){try{action();}catch(Exception e){failure??=e;}}
        try
        {
            NotifyRollback();if(TraceEnabled)ReleaseCallback(()=>Trace(TraceEvents.Close,null));Cleanup(()=>FinishVirtual(false));
            foreach(var table in _virtualTables.Values)Cleanup(table.Virtual!.Table.Dispose);_virtualTables.Clear();
            foreach(var schema in Schemas.Values){Cleanup(schema.Pager.Rollback);Cleanup(schema.Pager.Dispose);}
        }
        finally { ReleaseApiResources(); EngineInfo.Closed(); }
        if(failure is not null)System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
    }
}

internal sealed class DatabaseSchema(string name, PagePager pager, Database? owner = null)
{
    internal int Owners, ReadOwners;
    internal string Name => name;
    internal PagePager Pager { get; } = owner?.ObserveAsyncPager(name, pager) ?? pager;
    internal BtreeDatabase Tree { get; } = new(pager);
    internal SchemaCatalog Catalog = null!;
    internal Database.PlannerStatistics? PlannerStatistics;
    internal readonly Dictionary<TableDefinition, ResolvedTable> ResolvedTables = new(ReferenceEqualityComparer.Instance);
    internal ResolvedTable? SchemaTable;
    internal int? RequestedAutoVacuum;
    internal int? RequestedPageSize;
    internal byte RequestedReservedBytes;
    internal bool IgnoreMalformedSql;
    private bool _encodingMismatch;
    internal void ValidateEncoding()
    {if(_encodingMismatch)throw new EngineException(ResultCode.Error,"attached databases must use the same text encoding as main database");}
    internal TextEncoding EncodingCache=pager.InitialTextEncoding;
    internal int CacheSize=pager.Options.CachePages==483?-2000:pager.Options.CachePages,SpillPages,SecureDelete;
    private uint _cookie;
    private bool _invalidated = true;
    private bool _cacheConfigured;
    internal long Revision { get; private set; }
    internal void Refresh(bool reparseForDropColumn=false)
    {
        uint cookie = Tree.SchemaCookie;
        if (_invalidated || Catalog is null || cookie != _cookie)
        {
            // prepare.c fixes the connection encoding after loading a schema
            // object. A backup through another connection must not silently
            // change it while TEMP/attached schemas or prepared SQL survive.
            // Standalone managed backups intentionally support an encoding
            // replacement (including page-size conversion). Once a TEMP or
            // attached schema exists, its encoding must remain compatible.
            bool mismatch=owner is {EncodingFixed:true} && owner.Schemas.Count>1 &&
                (name!="temp" || Catalog?.Entries.Count>0) && Tree.GetMeta(5)!=0 && Tree.Encoding!=owner.ConnectionEncoding;
            // A failed name lookup retries when the schema state changes.
            // An incompatible replacement also changes that state, even
            // though its catalog cannot be published to this connection.
            if(mismatch!=_encodingMismatch){_encodingMismatch=mismatch;Revision++;}
            // A loaded TEMP table remains readable when main is replaced.
            // Defer the error until this schema is actually referenced.
            if(_encodingMismatch && Catalog is not null)return;
            ValidateEncoding();
            var catalog=SchemaCatalog.Load(Tree,IgnoreMalformedSql,owner?.TestSkipExtraSchemaChecks==true,reparseForDropColumn);
            if(name=="temp")foreach(var table in catalog.Tables.Values)table.TemporarySchema=true;
            if(name!="temp" && !IgnoreMalformedSql)Database.ValidateStoredSchemaReferences(catalog,name);
            var previousCatalog=Catalog;
            Catalog = catalog; ResolvedTables.Clear(); SchemaTable=null; PlannerStatistics=null; _cookie = cookie; _invalidated = false; Revision++;
            if(name=="temp")owner?.BindTemporaryTriggers(this,previousCatalog);
            owner?.BindSchemaCollations(this);
            EncodingCache=Tree.Encoding;
            if(owner is not null && catalog.Entries.Count!=0)owner.EncodingFixed=true;
            if(!_cacheConfigured)
            {
                _cacheConfigured=true;long stored=Math.Abs((long)unchecked((int)Tree.GetMeta(3)));
                if(CacheSize==-2000 && stored!=0){CacheSize=(int)Math.Min(int.MaxValue,stored);Database.SetCacheSize(this);}
            }
        }
    }
    internal void EnsureLoaded() { if (_invalidated || Catalog is null) Refresh(); }
    internal void Invalidate() => _invalidated = true;
}
