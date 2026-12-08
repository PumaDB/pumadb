using PumaDB.Core;
using PumaDB.Schema;
using PumaDB.Sql;
using PumaDB.Storage;
using PumaDB.Values;
using PumaDB.Vm;

namespace PumaDB.Api;

public sealed partial class Database
{
    internal StatementScope? ActiveWriteScope;
    internal StatementScope? ExecutingScope;
    internal readonly List<StatementScope> WriteScopes = [];
    private readonly HashSet<DatabaseSchema> _transactionSchemas = [];
    private DatabaseSchema? _lastTransactionSchema;
    internal bool HasTransactionSnapshot => _transactionSchemas.Count != 0;
    internal long RollbackVersion;
    internal long SchemaRollbackVersion;
    private bool _transactionSchemaChanged;
    internal StatementScope EnterStatement(bool write, bool countChanges = false, bool statementUndo = true)
    {
        if(write && QueryOnly){if(countChanges)Changes=0;throw new EngineException(ResultCode.ReadOnly,"attempt to write a readonly database");}
        return new(this, write, countChanges, statementUndo);
    }
    internal void RetainSchema(DatabaseSchema schema, bool read = false)
    { schema.Owners++; if(read)schema.ReadOwners++; }
    internal void ReleaseSchema(DatabaseSchema schema, bool read = false)
    {
        if (schema.Owners <= 0) throw new InvalidOperationException("Schema reference was already released.");
        schema.Owners--;
        if(read)schema.ReadOwners--;
    }
    internal bool HasSchemaOwners(DatabaseSchema schema) => schema.Owners != 0;
    internal void MarkSchemaRead(DatabaseSchema schema,bool virtualOnly=false)
    {
        // An active scope already retains the schema and prevents DETACH.
        // Transfer that ownership to the transaction once, when the scope ends.
        if (ExecutingScope is { } scope) scope.UseSchema(schema,virtualOnly);
        else PreserveTransactionSchema(schema);
    }
    internal void PreserveTransactionSchema(DatabaseSchema schema)
    {
        if (AutoCommit || ReferenceEquals(schema, _lastTransactionSchema)) return;
        _transactionSchemas.Add(schema); _lastTransactionSchema = schema;
    }
    internal void EnlistWrite(DatabaseSchema schema, bool reserveOnly = false)
    {
        if(QueryOnly)throw new EngineException(ResultCode.ReadOnly,"attempt to write a readonly database");
        if (schema.Pager.TransactionState != PagerTransactionState.Write)
        {
            // btreeBeginTrans does not wait while promoting an existing read.
            // Binding may have opened an unused snapshot, so use retained SQL
            // owners rather than the pager's incidental read state. A read of
            // another attached schema does not suppress this writer's handler.
            if (schema.ReadOwners != 0 || _transactionSchemas.Contains(schema))
                schema.Pager.StatementSavepoint(string.Empty, capture: false, busy: false);
            for (int i = 0; i < Savepoints.Count; i++) schema.Pager.Savepoint(SavepointName(i));
        }
        StatementScope? scope = ActiveWriteScope;
        if(_virtualCallbackDepth==0 && scope is {SchemaOperation:true} && _virtualWriters.Count!=0)
        {
            scope.FlushVirtualSavepoint=true;
            foreach(var table in _virtualWriters.ToArray())scope.EnlistVirtual(table);
        }
        // SQL invoked by xUpdate belongs to the invoking statement as well as
        // its own scope. Capture the parent's undo image before the first write.
        foreach(var parent in _virtualCallbackWriters)if(!ReferenceEquals(parent,scope))parent.Enlist(schema);
        scope?.Enlist(schema, reserveOnly);
        if (schema.Pager.TransactionState != PagerTransactionState.Write) schema.Pager.BeginWrite();
        if(!ReferenceEquals(schema,_main) && schema.Catalog.Entries.Count==0 && schema.EncodingCache!=ConnectionEncoding)
        {schema.Tree.Encoding=ConnectionEncoding;schema.EncodingCache=ConnectionEncoding;}
        _written=true;
        if (scope is null) PreserveTransactionSchema(schema);
    }
    internal void ValidateForeignKeySchema(ResolvedTable target, bool parentMutation, TriggerEvent? action = null)
    {
        if (!ForeignKeys || target.View is not null || SchemaNameValidation) return;
        foreach (var key in target.Table.ForeignKeys)
        {
            _ = BindForeignParent(target.Schema, target.Table, key);
        }
        foreach (var child in target.Schema.Catalog.Tables.Values)
        foreach (var key in child.ForeignKeys)
            if ((parentMutation || key.Deferred || DeferForeignKeys) && SchemaNames.Equal(key.ParentTable, target.Table.Name))
            {
                ValidateForeignKeyTarget(target.Schema, child, key, target.Table);
                if (action is { } kind) ValidateForeignKeyAction(target.Schema, child, key, kind);
            }
    }
    internal void ValidateForeignKeys(bool includeDeferred, bool deferredOnly = false)
    {
        if (!ForeignKeys) return;
        if (includeDeferred && deferredOnly && _foreignAuthorizationState is not null)
        {
            if (HasAuthorizedDeferredForeignKeyViolation()) ForeignKeyFailure();
            return;
        }
        foreach (DatabaseSchema schema in Schemas.Values)
        {
            // BEGIN/COMMIT and empty savepoints never initialize a schema. Such
            // a connection cannot have changed a foreign key (SQLite's deferred
            // counter is zero); do not force a catalog load merely to commit it.
            if (schema.Catalog is null) continue;
            foreach (TableDefinition table in schema.Catalog.Tables.Values)
            foreach (ForeignKeyDefinition key in table.ForeignKeys)
            {
                if ((key.Deferred || DeferForeignKeys) && !includeDeferred || deferredOnly && !(key.Deferred || DeferForeignKeys)) continue;
                List<SqlRow> children = ReadRows(new(schema, table));
                int first = 0;
                while (first < children.Count && RowConstraints.ForeignKeyIsNull(table, children[first].Values, key)) first++;
                if (first == children.Count) continue;
                // A parent dropped within a deferred transaction is an empty
                // parent set, not a new preparation-time schema lookup error.
                if (!schema.Catalog.Tables.TryGetValue(key.ParentTable, out var parentTable)) ForeignKeyFailure();
                var parent = new ResolvedTable(schema, parentTable!);
                ValidateForeignKeyTarget(schema, table, key, parent.Table);
                List<SqlRow> parents = ReadRows(parent);
                bool rowidKey = key.Columns.Count == 1 && parent.Table.RowidAlias >= 0 &&
                    (key.ParentColumns.Count == 0 || SchemaNames.Equal(key.ParentColumns[0], parent.Table.Columns[parent.Table.RowidAlias].Name));
                if (rowidKey)
                {
                    // The current validator checks the entire statement image. Avoid
                    // a quadratic nested scan for INTEGER PRIMARY KEY parents while
                    // keeping that validation scope. Native fkLookupParent uses
                    // OP_MustBeInt: numeric affinity must produce an INTEGER,
                    // including its deliberate exclusion of rounded REAL endpoints.
                    var rowids = new HashSet<long>(parents.Count);
                    foreach (SqlRow parentRow in parents) rowids.Add(parentRow.RowId);
                    int column = table.RequireColumn(key.Columns[0]);
                    for (int i = first; i < children.Count; i++)
                    {
                        SqlValue value = children[i].Values[column];
                        if (value.Type == StorageClass.Null) continue;
                        value = value.ApplyAffinity(parent.Table.Columns[parent.Table.RowidAlias].Affinity);
                        if (value.Type != StorageClass.Integer || !rowids.Contains(value.Integer)) ForeignKeyFailure();
                    }
                }
                else for (int i = first; i < children.Count; i++)
                {
                    SqlRow row = children[i];
                    if (RowConstraints.ForeignKeyIsNull(table, row.Values, key)) continue;
                    bool found = false;
                    foreach (SqlRow candidate in parents)
                        if (RowConstraints.ForeignKeyMatches(table, row.Values, key, parent.Table, candidate.Values)) { found = true; break; }
                    if (!found) ForeignKeyFailure();
                }
            }
        }
    }
    private static void ForeignKeyFailure() => throw new EngineException(ResultCode.ConstraintForeignKey, "FOREIGN KEY constraint failed");
    private static void ValidateForeignKeyTarget(DatabaseSchema schema, TableDefinition child, ForeignKeyDefinition key, TableDefinition parent)
    {
        if (!ForeignKeyTargetIsValid(schema, key, parent))
            throw new EngineException(ResultCode.Error, $"foreign key mismatch - \"{child.Name}\" referencing \"{parent.Name}\"");
    }
    private static bool ForeignKeyTargetIsValid(DatabaseSchema schema, ForeignKeyDefinition key, TableDefinition parent)
    {
        var names = key.ParentColumns.Count == 0 ? parent.PrimaryKey?.Columns.Select(c => c.ColumnName!).ToArray() ?? [] : key.ParentColumns.ToArray();
        bool valid = names.Length == key.Columns.Count && names.All(n => parent.FindColumn(n) >= 0);
        if (valid)
        {
            valid = names.Length == 1 && parent.RowidAlias >= 0 && SchemaNames.Equal(names[0], parent.Columns[parent.RowidAlias].Name)
                || schema.Catalog.Indexes.Values.Any(index => index.Unique && index.WhereSql is null && SchemaNames.Equal(index.TableName, parent.Name)
                    && index.Terms.Count == names.Length && names.All(n => index.Terms.Any(t => t.ColumnName is not null && SchemaNames.Equal(t.ColumnName, n)
                        && SchemaNames.Equal(t.Collation, parent.Columns[parent.RequireColumn(n)].Collation))))
                || parent.WithoutRowid && parent.PrimaryKey is { } primary && primary.Columns.Count == names.Length && names.All(n => primary.Columns.Any(t => SchemaNames.Equal(t.ColumnName!, n) && SchemaNames.Equal(t.Collation, parent.Columns[parent.RequireColumn(n)].Collation)));
        }
        return valid;
    }
    private void CommitTransaction()
    {
        if (ActiveWriteScope is not null || ActiveBlobWriters != 0)
            throw new EngineException(ResultCode.Busy, "cannot commit transaction - SQL statements in progress");
        ValidateForeignKeys(true, deferredOnly: true);
        try { SyncVirtual(); }
        // sqlite3VdbeHalt preserves an explicit COMMIT for retry when xSync
        // returns SQLITE_BUSY. Other sync failures still roll back atomically.
        catch(EngineException error)when(error.Code==ResultCode.Busy){throw;}
        catch { RollbackTransaction(); throw; }
        BeforeCommit();
        // SQLite WAL gives per-file atomicity. No cross-file crash commit guarantee.
        try
        {
            foreach (DatabaseSchema schema in Schemas.Values)
            {
                if (!schema.Pager.AutoCommit) CommitPager(schema);
            }
        }
        catch (Exception failure) when (IsEngineFailure(failure) && ((int)Error(failure).Code & 0xff) != (int)ResultCode.Busy)
        {
            // COMMIT and the outermost RELEASE have no statement scope to
            // undo a failed WAL commit. sqlite3VdbeHalt rolls back the whole
            // transaction here; BUSY instead retains it for a retry.
            try { RollbackTransaction(); }
            catch (Exception cleanup) when (IsEngineFailure(cleanup)) { failure.Data["CleanupFailure"] = cleanup; }
            throw;
        }
        CommitCompleted();
        try{FinishVirtual(true);ReconcileVirtualTables();}
        finally{ExplicitTransaction = false; DeferForeignKeys=false; Savepoints.Clear(); _transactionSchemas.Clear(); _lastTransactionSchema = null; _transactionSchemaChanged=false;}
    }
    internal void RollbackTransaction()
    {
        NotifyRollback();AbandonWriteScopes();
        Exception? failure=null;
        try{FinishVirtual(false);}catch(Exception error){failure=error;}
        foreach(DatabaseSchema schema in Schemas.Values)
        {try{schema.Pager.Rollback();}catch(Exception error){failure??=error;}finally{schema.Invalidate();}}
        try{ReconcileVirtualTables();}catch(Exception error){failure??=error;}
        ExplicitTransaction = false; DeferForeignKeys=false; Savepoints.Clear(); _transactionSchemas.Clear(); _lastTransactionSchema = null;
        EndForeignAuthorizationTransaction();
        _transactionSchemaChanged=false;
        if(failure is not null)System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
    }
    private void AbandonWriteScopes()
    {
        // sqlite3RollbackAll trips read cursors too when schema changes are
        // rolled back. Ordinary data rollback may preserve suspended readers.
        if(_transactionSchemaChanged)
        {
            SchemaRollbackVersion++;
            for(var statement=_statementHead;statement is not null;statement=statement.Next)
                statement.AbortSchemaRollback();
        }
        RollbackVersion++;
        foreach (StatementScope scope in WriteScopes) scope.TransactionRolledBack();
        WriteScopes.Clear(); ActiveWriteScope = null; BlobWriteScope = null; ActiveBlobWriters = 0;
    }
    internal List<SqlValue[]> ExecuteControl(ControlCommand command, SqlValue[] bindings)
    {
        if(command.AuthorizationIgnored)return [];
        var p = new CommandTokens(command.Tokens);
        if (p.Take("ANALYZE")) return Analyze(p.End || p.Is(";") ? null : p.Name()).ToList();
        if (p.Take("BEGIN"))
        {
            if (!AutoCommit) throw new EngineException(ResultCode.Error, "cannot start a transaction within a transaction");
            TransactionMode mode = p.Take("IMMEDIATE") ? TransactionMode.Immediate : p.Take("EXCLUSIVE") ? TransactionMode.Exclusive : TransactionMode.Deferred;
            if (mode == TransactionMode.Deferred) p.Take("DEFERRED");
            EndIdleReads();
            if (mode == TransactionMode.Deferred)
            {
                if (Main.Pager.AutoCommit) Main.Pager.Begin(mode);
            }
            else
            {
                var acquired = new List<(DatabaseSchema Schema, PagerTransactionState Before)>();
                try
                {
                    foreach (DatabaseSchema schema in Schemas.Values)
                    {
                        PagerTransactionState before = schema.Pager.TransactionState;
                        acquired.Add((schema, before));
                        if (schema.Pager.ReadOnly) schema.Pager.BeginRead();
                        else if (schema.Pager.AutoCommit) schema.Pager.Begin(mode);
                        else schema.Pager.BeginWrite(busy: schema.ReadOwners == 0 && !_transactionSchemas.Contains(schema));
                    }
                }
                catch
                {
                    foreach ((DatabaseSchema schema, PagerTransactionState before) in acquired.AsEnumerable().Reverse())
                        if (before != PagerTransactionState.Write)
                        {
                            // A rejected read-to-write upgrade did not acquire
                            // anything. Keep the live cursor's exact snapshot.
                            if (before == PagerTransactionState.Read && schema.Pager.TransactionState == before) continue;
                            schema.Pager.Rollback();
                            if (before == PagerTransactionState.Read && HasSchemaOwners(schema)) schema.Pager.BeginRead();
                        }
                    throw;
                }
                foreach (var schema in Schemas.Values) _transactionSchemas.Add(schema);
            }
            ExplicitTransaction = true; return [];
        }
        if (p.Take("COMMIT") || p.Take("END"))
        {
            if (AutoCommit) throw new EngineException(ResultCode.Error, "cannot commit - no transaction is active");
            CommitTransaction(); return [];
        }
        if (p.Take("ROLLBACK"))
        {
            p.Take("TRANSACTION");
            if (!p.Take("TO"))
            {
                if (AutoCommit) throw new EngineException(ResultCode.Error, "cannot rollback - no transaction is active");
                RollbackTransaction(); return [];
            }
            p.Take("SAVEPOINT"); string name = p.Identifier(); int i = Savepoints.FindLastIndex(s => SchemaNames.Equal(s, name));
            if (i < 0) throw new EngineException(ResultCode.Error, "no such savepoint: " + name);
            foreach (var schema in Schemas.Values.Where(s => s.Pager.TransactionState == PagerTransactionState.Write)) { schema.Pager.RollbackTo(SavepointName(i)); schema.Invalidate(); }
            VirtualSavepoint(i,2);ReconcileVirtualTables();
            RollbackForeignAuthorization(i);
            AbandonWriteScopes();
            Savepoints.RemoveRange(i + 1, Savepoints.Count - i - 1); return [];
        }
        if (p.Take("SAVEPOINT"))
        {
            if (ActiveWriteScope is not null) throw new EngineException(ResultCode.Busy, "cannot open savepoint - SQL statements in progress");
            string name = p.Identifier();
            // OP_Savepoint calls virtual modules before opening pager undo.
            // Their pending writes belong to the state preceding the savepoint.
            VirtualSavepoint(Savepoints.Count,0);
            foreach (var schema in Schemas.Values.Where(s => s.Pager.TransactionState == PagerTransactionState.Write)) schema.Pager.Savepoint(SavepointName(Savepoints.Count));
            SaveForeignAuthorization(); Savepoints.Add(name); return [];
        }
        if (p.Take("RELEASE"))
        {
            p.Take("SAVEPOINT"); string name = p.Identifier(); int i = Savepoints.FindLastIndex(s => SchemaNames.Equal(s, name));
            if (i < 0) throw new EngineException(ResultCode.Error, "no such savepoint: " + name);
            if (ActiveWriteScope is not null) throw new EngineException(ResultCode.Busy, "cannot release savepoint - SQL statements in progress");
            if (i == 0 && !ExplicitTransaction) { CommitTransaction(); return []; }
            foreach (var schema in Schemas.Values.Where(s => s.Pager.TransactionState == PagerTransactionState.Write)) schema.Pager.ReleaseSavepoint(SavepointName(i));
            VirtualSavepoint(i,1);
            ReleaseForeignAuthorization(i);
            Savepoints.RemoveRange(i, Savepoints.Count - i); return [];
        }
        if (p.Take("ATTACH"))
        {
            var arguments=((AttachmentCommand)command).Arguments;
            string filename = AttachmentName(arguments[0], bindings);
            string name = AttachmentName(arguments[1], bindings);
            if(arguments.Length==3)_=ExpressionRuntime.Evaluate(this,arguments[2],null,bindings);
            if (SchemaNames.Equal(name,"temp") || Schemas.ContainsKey(name)) throw new EngineException(ResultCode.Error, "database " + name + " is already in use");
            if (Schemas.Values.Count(s => s.Name is not ("main" or "temp")) >= Limits[LimitCategory.Attached]) throw new EngineException(ResultCode.Error, "too many attached databases - max "+Limits[LimitCategory.Attached]);
            PagePager pager;
            try{pager=OpenPager(filename,Options.Storage,attachment:true);}
            catch(PumaDB.Platform.VfsException error) when((error.ResultCode&255)==(int)ResultCode.CannotOpen)
            {throw new PumaDB.Platform.VfsException(error.ResultCode,error.NativeError,"unable to open database: "+filename)
                {SqlDiagnostic="unable to open database: "+filename};}
            catch(EngineException error) when(error.PrimaryCode==ResultCode.CannotOpen)
            {throw new EngineException(error.Code,"unable to open database: "+filename,error);}
            try { var schema = ConfigureAttached(name,pager); schema.Refresh(); if(schema.Catalog.Entries.Count>0 && schema.Tree.Encoding!=ConnectionEncoding)throw new EngineException(ResultCode.Error,"attached databases must use the same text encoding as main database"); pager.Rollback(); Schemas.Add(name, schema); }
            catch
            {
                try { pager.Dispose(); }
                finally { _interruptPagers = Schemas.Values.Select(s => s.Pager).ToArray(); }
                throw;
            }
            return [];
        }
        if (p.Take("DETACH"))
        {
            string name = AttachmentName(((AttachmentCommand)command).Arguments[0], bindings);
            if (SchemaNames.Equal(name, "main") || SchemaNames.Equal(name, "temp")) throw new EngineException(ResultCode.Error, "cannot detach database " + name);
            if(!Schemas.TryGetValue(name,out DatabaseSchema? schema))throw new EngineException(ResultCode.Error,"no such database: "+name);
            if (HasSchemaOwners(schema) || _transactionSchemas.Contains(schema) || schema.Pager.TransactionState == PagerTransactionState.Write)
                throw new EngineException(ResultCode.Error, "database " + name + " is locked");
            DetachTemporaryTriggers(schema);
            schema.Pager.Dispose(); Schemas.Remove(name);
            // DETACH expires statements without reloading the remaining
            // schemas. In particular, do not unregister retained TEMP triggers.
            _schemaRevisions.Remove(schema); SchemaVersion++;
            _interruptPagers=Schemas.Values.Select(s=>s.Pager).ToArray(); return [];
        }
        return ExecuteSchema(command, bindings).ToList();
    }
    private string AttachmentName(SqlExpression expression, SqlValue[] bindings) => expression is NameExpression name ? name.Parts[^1] : ExpressionRuntime.Evaluate(this, expression, null, bindings).GetText();
    private static string SavepointName(int index) => "pumadb-user-savepoint-" + index;
}

internal sealed class StatementScope
{
    internal long ClockMilliseconds;
    internal Dictionary<CallExpression,SqlValue>? ConstantFunctions;
    internal Dictionary<CallExpression,Database.FunctionInvocation>? FunctionContexts;
    private void ClearFunctionContexts()
    { if (FunctionContexts is not null) foreach (var item in FunctionContexts.Values) { item.Context.Clear();Array.Clear(item.Arguments); } }
    internal List<(SqlValue,PumaDB.Json.JsonBinary)>? JsonCache;
    private readonly Database _database;
    private readonly bool _write, _countChanges, _statementUndo;
    private bool _preserveChangesOnAbort, _mutationStarted;
    internal bool CanRestartInitialWrite => _write && !_mutationStarted && _firstSchema is null && _virtualTables is null;
    internal void PreserveChangesOnAbort()=>_preserveChangesOnAbort=true;
    internal bool PreserveChangesBeforeMutation()
    {
        if (_mutationStarted) return false;
        _preserveChangesOnAbort = true;
        return _countChanges;
    }
    private readonly string _name;
    // vdbeaux.c tracks participating databases without allocating a collection
    // per transaction. Most scopes use one schema; keep that owner directly and
    // allocate the remaining-schema lists only for cross-database statements.
    private List<DatabaseSchema>? _schemas;
    private List<DatabaseSchema>? _usedSchemas;
    private DatabaseSchema? _firstSchema, _firstUsedSchema;
    private bool _virtualRead, _physicalRead;
    internal bool OnlyVirtualReads=>_virtualRead && !_physicalRead;
    internal bool DestroyingVirtualTable;
    internal bool SchemaOperation;
    internal bool FlushVirtualSavepoint,OpeningVirtualSavepoint;
    internal bool ReadsSchema(DatabaseSchema schema)=>!_ended && !DestroyingVirtualTable && !ReferenceEquals(this,_database.ExecutingScope) &&
        (ReferenceEquals(_firstUsedSchema,schema) || _usedSchemas?.Contains(schema)==true);
    private bool _ended;
    internal void TransactionRolledBack() { _ended = true; ClearFunctionContexts(); ReleaseSchemas(); }
    private long _ownChanges;
    private bool _deferredChanges;
    private List<VirtualTable>? _virtualTables;
    internal bool UsesVirtual(VirtualTable table)=>!_ended && _virtualTables?.Contains(table)==true;
    private int _virtualSavepoint;
    internal void EnlistVirtual(VirtualTable table)
    {
        _virtualTables??=[];if(_virtualTables.Contains(table))return;
        _virtualSavepoint=_database.Savepoints.Count+_database.WriteScopes.IndexOf(this);
        _virtualTables.Add(table);
        OpeningVirtualSavepoint=FlushVirtualSavepoint;
        try{_database.VirtualCall(()=>table.Savepoint(_virtualSavepoint),restoreRowId:!FlushVirtualSavepoint);}
        finally{OpeningVirtualSavepoint=false;}
    }
    private List<ForeignKeyRowChange>? _foreignKeyRows;
    internal void RecordForeignKeyRow(ResolvedTable table, SqlRow row, ForeignKeyDefinition? key = null)
    {
        if (_database.HasIgnoredForeignParents)
        {
            if (key is not null) Add(key);
            else foreach (var foreign in table.Table.ForeignKeys) Add(foreign);
            void Add(ForeignKeyDefinition foreign)
            {
                bool ignored = _database.IsForeignParentIgnored(foreign);
                if (ignored) _database.RecordIgnoredForeignInsert(table, row, foreign);
                (_foreignKeyRows ??= []).Add(new(table, row, foreign, table.Schema.Pager.ImageVersion, ignored));
            }
        }
        else (_foreignKeyRows ??= []).Add(new(table, row, key, table.Schema.Pager.ImageVersion));
    }
    internal StatementScope(Database database, bool write, bool countChanges, bool statementUndo)
    {
        _database = database; _write = write; _countChanges = countChanges; _statementUndo = statementUndo;
        // A reused scope cannot overlap its previous execution. One identity
        // per scope is sufficient for independent, interleaved statement undo.
        _name = write && statementUndo ? "pumadb-statement-" + ++database.StatementSequence : string.Empty;
        Start();
    }
    internal void Restart()
    {
        if (!_ended) throw new InvalidOperationException("A statement scope must finish before reuse.");
        JsonCache?.Clear();ConstantFunctions?.Clear();
        _schemas?.Clear(); _usedSchemas?.Clear(); _foreignKeyRows?.Clear(); _ownChanges = 0; _deferredChanges=false;
        _firstSchema = null; _firstUsedSchema = null; _virtualTables?.Clear();
        _virtualRead = _physicalRead = false;
        SchemaOperation=FlushVirtualSavepoint=OpeningVirtualSavepoint=false;
        _ended = false; _preserveChangesOnAbort=false; _mutationStarted=false; Start();
    }
    private void Start()
    {
        if (!_write) { _database.ActiveReaders++; return; }
        if(_database.QueryOnly){if(_countChanges)_database.Changes=0;_ended=true;throw new EngineException(ResultCode.ReadOnly,"attempt to write a readonly database");}
        _database.WriteScopes.Add(this); _database.ActiveWriteScope = this;
    }
    internal void RecordChanges(long count) => _ownChanges += count;
    internal void DeferChanges(long count) {_ownChanges+=count;_deferredChanges=true;}
    internal void ValidateBeforeReturning()=>_database.ValidateChangedForeignKeys(_foreignKeyRows,includeDeferred:false);
    internal void ValidateBeforeFail()=>_database.ValidateChangedForeignKeys(_foreignKeyRows,
        _database.AutoCommit && _database.WriteScopes.Count==1 && _database.ActiveBlobWriters==0);
    internal void UseSchema(DatabaseSchema schema,bool virtualOnly=false)
    {
        if(virtualOnly)_virtualRead=true;else _physicalRead=true;
        if (ReferenceEquals(schema, _firstUsedSchema)) return;
        if (_firstUsedSchema is null) _firstUsedSchema = schema;
        else
        {
            _usedSchemas ??= [];
            if (_usedSchemas.Contains(schema)) return;
            _usedSchemas.Add(schema);
        }
        _database.RetainSchema(schema,read:!_write);
    }
    private void ReleaseSchemas(bool preserveTransaction = false)
    {
        ClearFunctionContexts();
        if (_firstUsedSchema is { } first)
        {
            if (preserveTransaction) _database.PreserveTransactionSchema(first);
            _database.ReleaseSchema(first,read:!_write);
        }
        if (_usedSchemas is not null) foreach (DatabaseSchema schema in _usedSchemas)
        {
            if (preserveTransaction) _database.PreserveTransactionSchema(schema);
            _database.ReleaseSchema(schema,read:!_write);
        }
        _firstUsedSchema = null; _usedSchemas?.Clear();
    }
    internal void Enlist(DatabaseSchema schema, bool reserveOnly = false)
    {
        UseSchema(schema);
        if (schema.Pager.ReadOnly) return;
        if(!reserveOnly)_mutationStarted=true;
        if (ReferenceEquals(schema, _firstSchema)) return;
        // Reserve once, including undo-free statements. Reaching the mutation
        // path is a separate fact: a prior SQL constraint error must preserve
        // the transaction, while a failed storage write cannot do so without
        // undo. The later Enlist call reuses this owner and pager entry.
        if (_firstSchema is null)
        { schema.Pager.StatementSavepoint(_name, _statementUndo); _firstSchema = schema; return; }
        List<DatabaseSchema> schemas = _schemas ??= [];
        if (schemas.Contains(schema)) return;
        schema.Pager.StatementSavepoint(_name, _statementUndo); schemas.Add(schema);
    }
    internal void Complete()
    {
        if (_ended) return;
        if (_write)
        {
            bool commit = _database.AutoCommit && _database.WriteScopes.Count == 1 && _database.ActiveBlobWriters == 0;
            // fkey.c checks changes made by this statement. Schema operations
            // must not retroactively validate unrelated rows inserted while
            // foreign_keys was disabled; CTAS/cascades record their own writes.
            _database.ValidateChangedForeignKeys(_foreignKeyRows, commit);
            if(commit) {_database.SyncVirtual();_database.BeforeCommit();}
            if(_virtualTables is not null) foreach(var table in _virtualTables) _database.VirtualCall(()=>table.Release(_virtualSavepoint));
            if (_firstSchema is not null)
            {
                if (_statementUndo)
                {
                    _firstSchema.Pager.ReleaseStatementSavepoint(_name);
                    if (_schemas is not null) foreach (var schema in _schemas) schema.Pager.ReleaseStatementSavepoint(_name);
                }
                _firstSchema = null; _schemas?.Clear();
            }
            if (commit)
                foreach (var schema in _database.Schemas.Values)
                    if (!schema.Pager.AutoCommit)
                    {
                        _database.CommitPager(schema);
                    }
            if(commit) {_database.CommitCompleted();_database.FinishVirtual(true);_database.ReconcileVirtualTables();_database.DeferForeignKeys=false;}
        }
        else _database.ActiveReaders--;
        if(_deferredChanges){_database.Changes=_ownChanges;_database.TotalChanges+=_ownChanges;_deferredChanges=false;}
        _ended = true;
        ReleaseSchemas(preserveTransaction: true);
        _foreignKeyRows?.Clear();
        _database.CompleteForeignAuthorization(this);
        if (_write) Remove();
        _database.EndIdleReads();
    }
    internal void Abort(bool preserveTransactionReads = true)
    {
        if (_ended) return;
        Exception? failure=null;
        void Cleanup(Action action){try{action();}catch(Exception error){failure??=error;}}
        try
        {
            if (_write)
            {
                // An interrupted older writer can have newer active statements
                // depending on its pages. Abort the transaction rather than leave
                // any such statement attached to an invalid undo snapshot.
                if (_database.ActiveWriteScope != this) { _database.RollbackTransaction(); return; }
                // vdbeaux.c usesStmtJournal is false for a proven single write
                // with no later SQL constraint failure. A storage failure after
                // that write must abort the transaction, as SQLite does for
                // IOERR/NOMEM/FULL/INTERRUPT without a statement journal.
                if (!_statementUndo && _mutationStarted && _firstSchema is not null)
                {
                    if(!_deferredChanges)_database.TotalChanges -= _ownChanges; _ownChanges = 0;
                    if (_countChanges) _database.Changes = 0;
                    _database.RollbackTransaction(); return;
                }
                if(_virtualTables is not null)
                {
                    if(_database.AutoCommit && _database.WriteScopes.Count==1) Cleanup(()=>_database.FinishVirtual(false));
                    else foreach(var table in _virtualTables)
                    {Cleanup(()=>_database.VirtualCall(()=>table.RollbackTo(_virtualSavepoint)));Cleanup(()=>_database.VirtualCall(()=>table.Release(_virtualSavepoint)));}
                }
                if (_statementUndo && _firstSchema is not null) Cleanup(()=>AbortSchema(_firstSchema));
                if (_statementUndo && _schemas is not null) foreach (var schema in _schemas) Cleanup(()=>AbortSchema(schema));
                if (_database.AutoCommit && _database.WriteScopes.Count == 1 && _database.ActiveBlobWriters == 0) _database.NotifyRollback();
                if (_database.AutoCommit && _database.WriteScopes.Count == 1 && _database.ActiveBlobWriters == 0)
                    foreach (var schema in _database.Schemas.Values)
                    {
                        // A failed initial write reservation did not modify the
                        // pager. Other active readers still own its snapshot;
                        // ending it here would make their next row see new data.
                        if (_firstSchema is null && schema.ReadOwners != 0 && schema.Pager.TransactionState == PagerTransactionState.Read) continue;
                        Cleanup(schema.Pager.Rollback); schema.Invalidate();
                    }
                Cleanup(_database.ReconcileVirtualTables);
                if(!_deferredChanges)_database.TotalChanges -= _ownChanges; _ownChanges = 0;
                if (_countChanges && !_preserveChangesOnAbort) _database.Changes = 0;
            }
            else _database.ActiveReaders--;
        }
        finally
        {
            _database.AbortForeignAuthorization(this);
            _ended = true;
            ReleaseSchemas(preserveTransaction: preserveTransactionReads);
            if (_write) Remove();
            _database.EndIdleReads();
        }
        if(failure is not null)System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
    }
    private void Remove()
    {
        int last = _database.WriteScopes.Count - 1;
        if (last >= 0 && ReferenceEquals(_database.WriteScopes[last], this)) _database.WriteScopes.RemoveAt(last);
        else _database.WriteScopes.Remove(this);
        _database.ActiveWriteScope = _database.WriteScopes.Count == 0 ? null : _database.WriteScopes[^1];
    }
    private void AbortSchema(DatabaseSchema schema)
    {
        try { schema.Pager.RollbackTo(_name); schema.Pager.ReleaseStatementSavepoint(_name); }
        catch (EngineException) { schema.Pager.Rollback(); }
        schema.Invalidate();
    }
}
