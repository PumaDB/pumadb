using PumaDB.Core;
using PumaDB.Schema;
using PumaDB.Sql;
using PumaDB.Values;
using PumaDB.Vm;

namespace PumaDB.Api;

internal sealed class VirtualBinding(VirtualTableModule module,VirtualTable table)
{
    internal VirtualTableModule Module=module;
    internal VirtualTable Table=table;
    internal bool Destroyed;
}

public sealed partial class Database
{
    private readonly Dictionary<string,VirtualTableModule> _modules=new(SchemaNames.Comparer);
    private static readonly string[] BuiltinModuleNames=["fts4","fts5","fts3tokenize","fts4aux","fts5vocab","rtree","rtree_i32","json_each","json_tree","jsonb_each","jsonb_tree"];
    private readonly HashSet<string> _disabledModules=new(SchemaNames.Comparer);
    private IEnumerable<string> ModuleNames=>_modules.Keys.Concat(BuiltinModuleNames.Where(n=>!_disabledModules.Contains(n))).Distinct(SchemaNames.Comparer);
    private bool FindModule(string name,out VirtualTableModule module)
    {
        if(_modules.TryGetValue(name,out module!))return true;
        if(_disabledModules.Contains(name))return false;
        module=name.ToLowerInvariant() switch
        {
            "fts4"=>new PumaDB.Extensions.FtsModule(false),
            "fts5"=>new PumaDB.Extensions.FtsModule(true),
            "fts3tokenize"=>new PumaDB.Extensions.FtsTokenizeModule(),
            "fts4aux"=>new PumaDB.Extensions.FtsAuxModule(),
            "fts5vocab"=>new PumaDB.Extensions.FtsVocabModule(),
            "rtree"=>new PumaDB.Extensions.RtreeModule(false),
            "rtree_i32"=>new PumaDB.Extensions.RtreeModule(true),
            _=>null!
        };
        if(module is null && PumaDB.Json.JsonTableModule.TryCreate(name,out var json))module=json!;
        if(module is null && PragmaTableModule.TryCreate(name,out var pragma))module=pragma!;
        if(module is null)return false;_modules[name]=module;return true;
    }
    private readonly Dictionary<(DatabaseSchema,string),ResolvedTable> _virtualTables=[];
    private bool _virtualReconcilePending;
    private readonly HashSet<(DatabaseSchema,string)> _connectingVirtual=[];
    private readonly HashSet<VirtualTable> _virtualWriters=new(ReferenceEqualityComparer.Instance);
    private readonly HashSet<VirtualTable> _virtualBeginning=new(ReferenceEqualityComparer.Instance);
    private readonly HashSet<VirtualTable> _retiredVirtual=new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<VirtualTable,int> _virtualReaders=new(ReferenceEqualityComparer.Instance);
    private int _virtualCallbackDepth;
    private long _applicationVirtualPlanGeneration;
    private readonly List<StatementScope> _virtualCallbackWriters=[];
    private bool _virtualSync;
    private Dictionary<string,(VirtualTableModule Module,Action? Destroy,object Identity)>? _moduleOwners;
    public CallbackRegistration RegisterModuleOwned(string name,VirtualTableModule module,Action? destroy=null)
    {
        lock(Gate)
        {
            try{RegisterModule(name,module);}catch{if(destroy is not null)ReleaseCallback(destroy);throw;}
            object identity=new();(_moduleOwners??=new(SchemaNames.Comparer))[name]=(module,destroy,identity);
            return new(()=>{lock(Gate){if(_moduleOwners?.GetValueOrDefault(name).Identity==identity)RegisterModule(name,null);}});
        }
    }
    public void DropModules(IEnumerable<string>? keep=null)
    {
        lock(Gate){CheckOpen();var retained=new HashSet<string>(keep??[],SchemaNames.Comparer);
            foreach(string name in ModuleNames.Where(n=>!retained.Contains(n)).ToArray())RegisterModule(name,null);}
    }
    public CallbackRegistration OverloadFunction(string name,int argumentCount)
        =>RegisterScalar(name,argumentCount,(_,_)=>throw new EngineException(ResultCode.Error,"unable to use function "+name+" in the requested context"));
    public void RegisterModule(string name,VirtualTableModule? module)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        lock(Gate)
        {
            CheckOpen();
            if(_virtualCallbackDepth!=0 || ActiveReaders!=0 || _virtualWriters.Count!=0) throw new EngineException(ResultCode.Locked,"cannot replace a module within its callback");
            foreach(var key in _virtualTables.Where(p=>ReferenceEquals(p.Value.Virtual!.Module,_modules.GetValueOrDefault(name))).Select(p=>p.Key).ToArray())
            {_virtualTables[key].Virtual!.Table.Dispose();_virtualTables.Remove(key);}
            if(_moduleOwners?.Remove(name,out var owner)==true && owner.Destroy is not null)ReleaseCallback(owner.Destroy);
            if(module is null){_modules.Remove(name);_disabledModules.Add(name);}else{_modules[name]=module;_disabledModules.Remove(name);}SchemaVersion++;
        }
    }
    internal T VirtualCall<T>(Func<T> action,bool restoreRowId=true)
    {
        if(++_virtualCallbackDepth>Math.Max(1,Limits[LimitCategory.ParserDepth])) {_virtualCallbackDepth--;throw new EngineException(ResultCode.Error,"virtual table recursion limit");}
        long lastRowId=LastInsertRowId;
        // Native xSavepoint flushes before the B-tree statement undo starts.
        // Those writes belong to the surrounding transaction, not to the new
        // statement's rollback image (vdbe.c OP_Transaction).
        bool writer=ExecutingScope is {OpeningVirtualSavepoint:false} scope && WriteScopes.Contains(scope);
        if(writer)_virtualCallbackWriters.Add(ExecutingScope!);
        try {System.Runtime.CompilerServices.RuntimeHelpers.EnsureSufficientExecutionStack();return action();}
        catch(InsufficientExecutionStackException) {throw new EngineException(ResultCode.Error,"virtual table recursion limit");}
        catch(NotSupportedException error) {throw new EngineException(ResultCode.Error,error.Message);}
        catch(Exception error)when(!IsEngineFailure(error)){throw new EngineException(error is OperationCanceledException?ResultCode.Interrupt:ResultCode.Error,"Virtual table callback failed: "+error.Message,error);}
        finally {if(writer)_virtualCallbackWriters.RemoveAt(_virtualCallbackWriters.Count-1);if(restoreRowId)LastInsertRowId=lastRowId;_virtualCallbackDepth--;}
    }
    internal void VirtualCall(Action action,bool restoreRowId=true) => VirtualCall(()=>{action();return 0;},restoreRowId);
    private ResolvedTable ConnectVirtual(DatabaseSchema schema,VirtualTableDefinition definition,bool create=false)
    {
        if(PreparationOptions.NoVirtualTables)throw new EngineException(ResultCode.Error,"virtual tables prohibited by prepare options")
            {SqlDiagnostic=$"no such table: {schema.Name}.{definition.Name}",VirtualTableProhibited=true};
        // A persistent resource fault may prevent catalog reload during
        // rollback. Retry cleanup before reusing aliases from that schema.
        if(_virtualReconcilePending)ReconcileVirtualTables();
        var key=(schema,definition.Name.ToUpperInvariant());
        if(_virtualTables.TryGetValue(key,out var existing) && !create) return existing;
        if(!FindModule(definition.Module,out var module)) throw new EngineException(ResultCode.Error,"no such module: "+definition.Module);
        if(!_connectingVirtual.Add(key)) throw new EngineException(ResultCode.Locked,"virtual table constructor is recursive");
        try
        {
            var context=new VirtualTableContext(this,schema.Name,definition.Name);
            long createdRowid=LastInsertRowId;
            var instance=VirtualCall(()=>
            {
                var result=create?module.Create(context,definition.Arguments):module.Connect(context,definition.Arguments);
                if(create)createdRowid=LastInsertRowId;
                return result;
            });
            try
            {
                var declared=VirtualDeclaration(instance);
                var table=new TableDefinition {Name=definition.Name,SchemaName=schema.Name,Sql=definition.Sql,Columns=declared.Columns,WithoutRowid=declared.WithoutRowid,PrimaryKey=declared.PrimaryKey};
                var resolved=new ResolvedTable(schema,table) {Virtual=new(module,instance)};
                _virtualTables.Add(key,resolved);
                // xCreate can insert module-owned shadow rows. SQLite exposes
                // the successful constructor's last rowid; ordinary callbacks
                // retain their existing rowid restoration behavior.
                if(create)LastInsertRowId=createdRowid;
                return resolved;
            }
            catch {instance.Dispose();throw;}
        }
        finally {_connectingVirtual.Remove(key);}
    }
    private static TableDefinition VirtualDeclaration(VirtualTable instance)
    {
        var declared=TableDefinition.Parse(instance.Declaration);
        if(declared.WithoutRowid && !instance.ReadOnly && declared.PrimaryKey!.Columns.Count!=1)throw new EngineException(ResultCode.Error,"writable WITHOUT ROWID virtual table requires one primary-key column");
        foreach(var c in declared.Columns) c.RemoveVirtualHiddenTypeModifier();
        return declared;
    }
    private void CreateVirtual(string sql,ref CommandTokens p)
    {
        p.Expect("VIRTUAL");p.Expect("TABLE");bool conditional=p.Take("IF");if(conditional){p.Expect("NOT");p.Expect("EXISTS");}
        int nameStart=p.Position;QualifiedName name=p.Name();var schema=SchemaForCreate(name.Schema,false);
        if((!WritableSchema || Defensive) && name.Name.StartsWith("sqlite_",StringComparison.OrdinalIgnoreCase))
            throw new EngineException(ResultCode.Error,"object name reserved for internal use: "+name.Name);
        sql="CREATE VIRTUAL TABLE "+SliceSql(sql,p.Tokens,nameStart+(name.Schema is null?0:2),p.Tokens.Count).TrimEnd().TrimEnd(';');
        if(schema.Catalog.Entries.Any(e=>e.Type!="trigger" && SchemaNames.Equal(e.Name,name.Name))) {if(conditional)return;throw new EngineException(ResultCode.Error,"table "+name.Name+" already exists");}
        p.Expect("USING");string moduleName=p.Identifier();
        if(!FindModule(moduleName,out var module) || module.EponymousOnly) throw new EngineException(ResultCode.Error,"no such module: "+moduleName);
        EnlistWrite(schema);
        // The catalog above proves that this name is free. A persistent I/O
        // or allocation failure can also prevent rollback's catalog reload,
        // leaving the failed constructor in the connection cache. Detach that
        // obsolete binding before a retry, as native schema reset does.
        if(_virtualTables.Remove((schema,name.Name.ToUpperInvariant()),out var stale))
        {
            stale.Virtual!.Destroyed=true;
            var instance=stale.Virtual.Table;
            if(_virtualWriters.Contains(instance))_retiredVirtual.Add(instance);
            else VirtualCall(instance.Dispose);
        }
        var definition=VirtualTableDefinition.Parse(sql);
        // Like OP_CreateBtree/OP_VCreate, reserve the parent's schema row
        // before xCreate inserts its shadow tables. The statement scope owns
        // rollback of both the parent and any partially created shadows.
        InsertSchemaEntry(schema,"table",name.Name,name.Name,0,sql);
        var resolved=ConnectVirtual(schema,definition,true);EnlistVirtual(resolved.Virtual!.Table);
        SchemaChanged(schema);
    }
    private bool DropVirtual(DatabaseSchema schema,string name)
    {
        if(!schema.Catalog.VirtualTables.TryGetValue(name,out var definition)) return false;
        var resolved=ConnectVirtual(schema,definition);var instance=resolved.Virtual!.Table;
        if(_virtualReaders.GetValueOrDefault(instance)!=0 || WriteScopes.Any(scope=>!ReferenceEquals(scope,ExecutingScope) && scope.UsesVirtual(instance)))
            throw new EngineException(ResultCode.Locked,"database table is locked");
        EnlistVirtual(instance);
        // vdbe.c excludes nVDestroy programs from OP_Destroy's reader count.
        // Permit this owner's shadow DROP while other programs still block.
        var scope=ExecutingScope;bool prior=scope?.DestroyingVirtualTable??false;
        if(scope is not null)scope.DestroyingVirtualTable=true;
        try{VirtualCall(instance.Destroy,restoreRowId:false);}
        finally{if(scope is not null)scope.DestroyingVirtualTable=prior;}
        // OP_VDestroy clears pVtab even while another program still refers to
        // the binding. A later VOpen must fail instead of using that instance.
        resolved.Virtual.Destroyed=true;
        // A transaction may recreate this name before commit. Detach the
        // destroyed binding now, while retaining its transaction finalizer.
        _virtualTables.Remove((schema,name.ToUpperInvariant()));
        _retiredVirtual.Add(instance);
        var entry=schema.Catalog.Entries.Single(e=>e.Type=="table" && SchemaNames.Equal(e.Name,name));schema.Tree.DeleteTable(1,entry.RowId);
        SchemaChanged(schema);return true;
    }
    private bool ShadowTable(DatabaseSchema schema,string name)
    {
        foreach(var definition in schema.Catalog.VirtualTables.Values)
        {
            string prefix=definition.Name+"_";
            if(name.StartsWith(prefix,StringComparison.OrdinalIgnoreCase) && FindModule(definition.Module,out var module) && VirtualCall(()=>module.IsShadowName(name[prefix.Length..]))) return true;
        }
        return false;
    }
    internal void EnlistVirtual(VirtualTable table)
    {
        if(QueryOnly)throw new EngineException(ResultCode.ReadOnly,"attempt to write a readonly database");
        if(_virtualSync) throw new EngineException(ResultCode.Locked,"database table is locked");
        if(!_virtualWriters.Contains(table))
        {
            if(!_virtualBeginning.Add(table))throw new EngineException(ResultCode.Locked,"recursive virtual table transaction");
            try {VirtualCall(table.Begin);_virtualWriters.Add(table);}finally {_virtualBeginning.Remove(table);}
            for(int i=0;i<Savepoints.Count;i++) {int id=i;VirtualCall(()=>table.Savepoint(id));}
        }
        ActiveWriteScope?.EnlistVirtual(table);
    }
    internal void VirtualSavepoint(int id,int operation)
    {
        foreach(var table in _virtualWriters.ToArray()) VirtualCall(()=>{if(operation==0)table.Savepoint(id);else if(operation==1)table.Release(id);else table.RollbackTo(id);},restoreRowId:false);
    }
    internal void SyncVirtual()
    { _virtualSync=true;try {foreach(var table in _virtualWriters.ToArray()) VirtualCall(table.Sync,restoreRowId:false);}finally {_virtualSync=false;} }
    internal void FinishVirtual(bool commit)
    {
        Exception? failure=null;
        foreach(var table in _virtualWriters.ToArray())
            try {VirtualCall(commit?table.Commit:table.Rollback,restoreRowId:false);}
            // vtab.c callFinaliser deliberately ignores SQLite error results
            // from xCommit/xRollback. xSync is the failure/rollback boundary.
            catch(Exception error)when(IsEngineFailure(error)){}
            catch(Exception error){failure??=error;}
        _virtualWriters.Clear();
        foreach(var table in _retiredVirtual)try{VirtualCall(table.Dispose);}catch(Exception error){failure??=error;}
        _retiredVirtual.Clear();
        if(failure is not null)System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
    }
    internal void ReconcileVirtualTables()
    {
        if(_virtualTables.Count==0){_virtualReconcilePending=false;return;}
        _virtualReconcilePending=true;
        foreach(var schema in _virtualTables.Keys.Select(k=>k.Item1).Distinct())schema.EnsureLoaded();
        foreach(var pair in _virtualTables.ToArray())
        {
            if(!pair.Value.Virtual!.Destroyed && (pair.Value.Table.Sql.Length==0 || pair.Key.Item1.Catalog.VirtualTables.ContainsKey(pair.Key.Item2)))continue;
            _virtualTables.Remove(pair.Key);
            var instance=pair.Value.Virtual!.Table;
            if(_virtualTables.Values.Any(t=>ReferenceEquals(t.Virtual!.Table,instance)))continue;
            if(_virtualWriters.Contains(instance))_retiredVirtual.Add(instance);else VirtualCall(instance.Dispose);
        }
        _virtualReconcilePending=false;
    }
    internal void CheckShadowWrite(ResolvedTable table)
    {
        if(table.Table.RootPage==1 && (!WritableSchema || _defensive))throw new EngineException(ResultCode.Error,"table sqlite_master may not be modified");
        if(_defensive && _virtualCallbackDepth==0 && ShadowTable(table.Schema,table.Table.Name))
            throw new EngineException(ResultCode.Error,"table "+table.Table.Name+" may not be modified");
    }
    private void RenameVirtual(ResolvedTable resolved,string name)
    {
        if(resolved.Schema.Catalog.Entries.Any(e=>SchemaNames.Equal(e.Name,name)))throw new EngineException(ResultCode.Error,"there is already another table or index with this name: "+name);
        var instance=resolved.Virtual!.Table;
        if(_virtualReaders.GetValueOrDefault(instance)!=0)throw new EngineException(ResultCode.Locked,"virtual table is being read");
        EnlistVirtual(instance);VirtualCall(()=>instance.Rename(name));
        var old=resolved.Table;var declared=VirtualDeclaration(instance);
        var table=new TableDefinition{Name=name,Sql=RewriteTableReferences(old.Sql,old.Name,name,true),SchemaName=old.SchemaName,Columns=declared.Columns,WithoutRowid=declared.WithoutRowid,PrimaryKey=declared.PrimaryKey};
        var key=(resolved.Schema,name.ToUpperInvariant());
        _virtualTables.Add(key,new(resolved.Schema,table){Virtual=resolved.Virtual});
        try{RenameTable(resolved.Schema,old,name);}
        catch{_virtualTables.Remove(key);throw;}
        _virtualTables.Remove((resolved.Schema,old.Name.ToUpperInvariant()));
    }
    private List<SqlRow> ReadVirtualRows(ResolvedTable target,string? alias,SqlRow? outer,VirtualQueryPlan? plan=null,SqlValue[]? bindings=null,SqlRow? context=null)
        =>VirtualIterator(target,alias,outer,plan,bindings,context).ToList();
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<SqlCommand,VirtualQueryPlan> _virtualDmlPlans=new();
    private IEnumerable<SqlRow> VirtualDmlRows(SqlCommand command,ResolvedTable target,string? alias,SqlExpression? where,SqlValue[] bindings)
    {
        var plan=_virtualDmlPlans.GetValue(command,_=>
        {
            string qualifier=alias??target.Table.Name;
            // DELETE only consumes row identity and its predicate. Asking a
            // module for every column can decode large payloads needlessly.
            var required=command is DeleteCommand
                ?target.Table.WithoutRowid?target.Table.PrimaryKey!.Columns.Select(c=>c.ColumnName!):[]
                :target.Table.Columns.Select(c=>c.Name);
            var columns=required.Select(c=>(SqlExpression)new NameExpression([qualifier,c])).ToArray();
            var source=new SelectSource(new(target.Schema.Name,target.Table.Name),qualifier,"",null){Resolved=target};
            var select=new SelectPlan(columns,[],[source],where,[],null,null,false,[],null);
            var result=PlanVirtual(select,0,where,target,false).Virtual!;result.ReadRowId=!target.Table.WithoutRowid;return result;
        });
        return VirtualIterator(target,alias,null,plan,bindings);
    }
    private IEnumerable<SqlRow> VirtualIterator(ResolvedTable target,string? alias,SqlRow? outer,VirtualQueryPlan? plan=null,SqlValue[]? bindings=null,SqlRow? context=null,bool transient=false)
    {
        // A cached FTS lookup may do no shadow-table read. It still uses the
        // database snapshot, just as a VOpen program retains OP_Transaction.
        MarkSchemaRead(target.Schema,virtualOnly:true);
        return target.Virtual!.Table.ReuseCursor && plan is {ScalarArguments:true} && (plan.Dependent || target.Virtual.Table.ReuseIndependentCursor)
            ?ReusableVirtualIterator(target,alias,outer,plan,bindings??[],context,transient)
            :VirtualCallbackIterator(target,alias,outer,plan,bindings,context,transient);
    }
    private IEnumerable<SqlRow> ReusableVirtualIterator(ResolvedTable target,string? alias,SqlRow? outer,VirtualQueryPlan plan,SqlValue[] bindings,SqlRow? context,bool transient)
    {
        CheckVirtualAccess(target);var table=target.Virtual!.Table;
        var execution=plan.Dependent?QueryContext:null;
        var frame=execution?.RentVirtual(plan,table)??new VirtualCursorFrame(plan,table);
        var cursor=frame.Cursor;_virtualReaders[table]=_virtualReaders.GetValueOrDefault(table)+1;
        try
        {
            VirtualScalarValues(plan,bindings,context,frame.Arguments);
            cursor.FilterValues(plan.Info.IndexNumber,plan.Info.IndexString,frame.Arguments);
            var reusable=transient?frame.Row(target,alias,outer):null;
            ulong used=plan.ReadColumns;
            if(target.Table.Columns.Count<64)used&=(1UL<<target.Table.Columns.Count)-1;
            while(!cursor.Eof)
            {
                Tick();long rowid=target.Table.WithoutRowid || !plan.ReadRowId?0:cursor.RowId;
                var values=reusable?.Values??new SqlValue[target.Table.Columns.Count];
                ulong remaining=used&0x7fff_ffff_ffff_ffff;
                while(remaining!=0)
                {int i=System.Numerics.BitOperations.TrailingZeroCount(remaining);remaining&=remaining-1;values[i]=cursor.Column(i);}
                if((used&(1UL<<63))!=0)for(int i=63;i<values.Length;i++)values[i]=cursor.Column(i);
                var row=reusable??SqlRow.Single(target.Table,rowid,values,alias,outer);
                if(reusable is not null)row.Parts[0].RowId=rowid;
                row.OmittedExpressions=plan.Omitted;yield return row;cursor.Next();
            }
        }
        finally
        {
            try{if(execution is null)frame.Dispose();else execution.ReturnVirtual(plan,frame);}
            finally{if(--_virtualReaders[table]==0)_virtualReaders.Remove(table);}
        }
    }
    private IEnumerable<SqlRow> VirtualCallbackIterator(ResolvedTable target,string? alias,SqlRow? outer,VirtualQueryPlan? plan,SqlValue[]? bindings,SqlRow? context,bool transient)
    {
        var table=target.Virtual!.Table;
        CheckVirtualAccess(target);
        bool callbacks=table.UsesManagedCallbacks;
        var cursor=callbacks?VirtualCall(table.Open):table.Open();_virtualReaders[table]=_virtualReaders.GetValueOrDefault(table)+1;
        try
        {
        IEnumerable<VirtualTableArgument[]> arguments=plan is null?[[]]:VirtualArguments(plan,bindings??[],context);
        // JSON rowids identify positions within one filtered document, not
        // across different IN inputs. The argument list already removes
        // duplicate IN values; equal positions in other documents must survive.
        // A DISTINCT module may project synthetic rowids. Its result columns,
        // not those rowids, own duplicate elimination in the outer query.
        using var seen=!table.FilterLocalRowIds && plan?.Info.DistinctMode is not (2 or 3) && plan?.Info.Constraints.Any(c=>c.IsIn && c.ArgumentIndex>0 && !c.HandleIn)==true?new PumaDB.Storage.EphemeralKeySet(RowIdentityCollations(target.Table),QueryMemoryBytes,Options.Vfs,QuerySpillReporter):null;
        ulong used=plan?.ReadColumns??ulong.MaxValue;
        if(seen is not null && target.Table.WithoutRowid)foreach(var key in target.Table.PrimaryKey!.Columns)used|=1UL<<Math.Min(63,target.Table.RequireColumn(key.ColumnName!));
        var reusable=transient && !callbacks?SqlRow.Single(target.Table,0,new SqlValue[target.Table.Columns.Count],alias,outer):null;
        foreach(var args in arguments)
        {
            if(callbacks)VirtualCall(()=>cursor.Filter(plan?.Info.IndexNumber??0,plan?.Info.IndexString,args));else cursor.Filter(plan?.Info.IndexNumber??0,plan?.Info.IndexString,args);
            while(!(callbacks?VirtualCall(()=>cursor.Eof):cursor.Eof))
            {
                Tick();long rowid=target.Table.WithoutRowid || plan is {ReadRowId:false} && seen is null?0:callbacks?VirtualCall(()=>cursor.RowId):cursor.RowId;
                var values=reusable?.Values??new SqlValue[target.Table.Columns.Count];for(int i=0;i<values.Length;i++){if((used&(1UL<<Math.Min(63,i)))==0)continue;values[i]=callbacks?CallVirtualColumn(cursor,i):cursor.Column(i);}
                var row=reusable??SqlRow.Single(target.Table,rowid,values,alias,outer);if(reusable is not null)row.Parts[0].RowId=rowid;
                if(seen is null || seen.Add(RowIdentity(target.Table,row))){row.OmittedExpressions=plan?.Omitted;yield return row;}
                if(callbacks)VirtualCall(cursor.Next);else cursor.Next();
            }
        }
        }
        finally {try{if(callbacks)VirtualCall(cursor.Dispose);else cursor.Dispose();}finally{if(--_virtualReaders[table]==0)_virtualReaders.Remove(table);}}
    }
    internal void CheckVirtualAccess(ResolvedTable target)
    {
        if(target.Virtual is {Destroyed:true})throw new EngineException(ResultCode.Locked,"database table is locked");
        if(target.Virtual?.Table is { } table && (table.DirectOnly || !_trustedSchema && !table.Innocuous) && (TriggerDepth!=0 || _viewSchema is not null || PreparationOptions.FromDdl))
            throw new EngineException(ResultCode.Error,"unsafe use of virtual table \""+target.Table.Name+"\"");
    }
    // Keep the callback closure out of the built-in column loop: the C#
    // compiler otherwise allocates its capture even on a skipped column.
    private SqlValue CallVirtualColumn(VirtualTableCursor cursor,int column)=>VirtualCall(()=>cursor.Column(column));
    internal VirtualTableFunction? FindVirtualFunction(string name,int count,SqlExpression? argument,SqlNameScope scope)
    {
        if(argument is not NameExpression column)return null;
        // The semantic pass just resolved this argument. Reuse its schema
        // fact; generated/unbound names retain the ordinary lexical lookup.
        var source=column.BoundColumn;
        if(source is null){if(!scope.TryResolve(column,out var resolved))return null;source=resolved.Column;}
        if(source.Table is null || string.IsNullOrEmpty(source.Schema))return null;
        // Derived columns and aliases have no native virtual-table cursor.
        var schema=Schema(source.Schema);
        if(!schema.Catalog.VirtualTables.ContainsKey(source.Table) && !_modules.ContainsKey(source.Table))return null;
        var table=ResolveTable(new(source.Schema,source.Table)).Virtual?.Table;
        return table is null?null:CallVirtualFindFunction(table,name,count);
    }
    // Ordinary scalar functions need neither a virtual callback nor its capture.
    private VirtualTableFunction? CallVirtualFindFunction(VirtualTable table,string name,int count)
        =>VirtualCall(()=>table.FindFunction(name.ToLowerInvariant(),count));
    private bool TryVirtualUpdate(VirtualTable table,VirtualTableUpdate update,out long rowid)
    {
        // OP_VUpdate preserves shadow-write rowids on failure and for DELETE/
        // UPDATE. Successful INSERT assigns the module's returned rowid below.
        try {rowid=VirtualCall(()=>table.Update(update),restoreRowId:false);return true;}
        catch(EngineException error) when(((int)error.Code&255)==(int)ResultCode.Constraint)
        {
            rowid=0;if(update.Conflict==ConflictAction.Ignore)return false;
            error.Data[RowConstraints.ConflictActionDataKey]=update.Conflict;throw;
        }
    }
    private List<SqlValue[]> InsertVirtual(InsertCommand command,InsertBinding prepared,SqlValue[] bindings)
    {
        var target=prepared.Target;var table=target.Virtual!.Table;
        if(!AutoCommit && ActiveWriteScope is { } scope && (command.Select is not null || command.Rows is {Count:>1}))scope.FlushVirtualSavepoint=true;
        EnlistVirtual(table);var output=new List<SqlValue[]>();
        IReadOnlyList<SqlValue[]>? input=null;
        using var selected=command.Select is null?null:
            (prepared.BufferSelect?BufferedInsertRows(command.Select,bindings):QueryIterator(command.Select,bindings)).GetEnumerator();
        if(command.DefaultValues)input=[[]];
        else if(command.Rows is not null)
        {
            // Evaluate the same complete input before entering xUpdate, but
            // do not allocate nested LINQ closures/iterators for each VALUES
            // row. Independent SELECT input follows insert.c's coroutine;
            // reads of the destination and trigger-sensitive input buffer.
            var rows=new SqlValue[command.Rows.Count][];
            for(int i=0;i<rows.Length;i++)
            {
                var expressions=command.Rows[i];var values=new SqlValue[expressions.Length];
                for(int j=0;j<values.Length;j++)values[j]=ExpressionRuntime.Evaluate(this,expressions[j],null,bindings);
                rows[i]=values;
            }
            input=rows;
        }
        bool direct=prepared.Columns.Length==target.Table.Columns.Count;
        if(direct)for(int i=0;i<prepared.Columns.Length;i++)if(prepared.Columns[i]!=i){direct=false;break;}
        int inputIndex=0;
        while(selected is null?inputIndex<input!.Count:selected.MoveNext())
        {
            var row=selected is null?input![inputIndex++]:selected.Current;
            bool reuse=direct && row.Length==prepared.Columns.Length;
            var values=reuse?row:new SqlValue[target.Table.Columns.Count];long? rowid=null;
            if(!reuse)for(int i=0;i<row.Length;i++) {int column=prepared.Columns[i];if(column==-1) rowid=row[i].Type==StorageClass.Null?null:Rowid(row[i]);else if(column>=0) values[column]=row[i];}
            var update=new VirtualTableUpdate(null,rowid,values,command.Conflict);
            if(target.Table.WithoutRowid)update=update with {NewKey=values[target.Table.RequireColumn(target.Table.PrimaryKey!.Columns[0].ColumnName!)]};
            if(!TryVirtualUpdate(table,update,out long id)) continue;
            if(!target.Table.WithoutRowid)LastInsertRowId=id;_pendingChanges++;
            if(command.Returning.Length!=0) output.Add(Project(command.Returning,SqlRow.Single(target.Table,id,values),bindings));
        }
        return output;
    }
    private List<SqlValue[]> UpdateVirtual(UpdateCommand command,UpdateBinding prepared,SqlValue[] bindings)
    {
        var target=prepared.Target;var table=target.Virtual!.Table;var output=new List<SqlValue[]>();
        var aggregate=command.FromPlan is {Aggregate:true}?command.FromPlan:null;
        if(aggregate is not null)
            foreach(var path in QueryPaths(aggregate))
                if(path.Virtual is { } access && ReferenceEquals(path.Table?.Table,target.Table) && SchemaNames.Equal(path.Source.Alias,command.Alias??target.Table.Name))
                    access.ReadRowId=true; // xUpdate needs the representative's identity even if SET reads only declared columns.
        var from=command.FromPlan is null || aggregate is not null?null:QueryInputRows(command.FromPlan,bindings,null);
        var inputRows=aggregate is not null?GeneralAggregateRows(aggregate,bindings,null):VirtualDmlRows(command,target,command.Alias,from is null?command.Where:null,bindings);
        // BestIndex belongs to planning, before the module enters its write
        // transaction. Opening and filtering still happen after Begin.
        if(!AutoCommit && ActiveWriteScope is { } scope &&
            (!_virtualDmlPlans.TryGetValue(command,out var writePlan) || !writePlan.Info.Unique))scope.FlushVirtualSavepoint=true;
        EnlistVirtual(table);
        List<VirtualTableUpdate> updates=[];
        foreach(var input in inputRows)
        {
            var row=input;
            SqlRow evaluation=row;
            if(aggregate is not null)
                row=new([input.Parts.Single(p=>ReferenceEquals(p.Table,target.Table) && SchemaNames.Equal(p.Alias,command.Alias??target.Table.Name))]);
            if(from is not null){var match=from.Select(r=>JoinRows(row,r,null)).LastOrDefault(r=>command.Where is null || ExpressionRuntime.Truth(ExpressionRuntime.Evaluate(this,command.Where,r,bindings))==true);if(match is null)continue;evaluation=match;}
            if(aggregate is null && command.Where is not null && ExpressionRuntime.Truth(ExpressionRuntime.Evaluate(this,command.Where,evaluation,bindings))!=true) continue;
            bool empty=row.Parts[0].NullExtended;
            var assigned=ExpressionRuntime.EvaluateAssignments(this,command.Assignments,evaluation,bindings);var values=(SqlValue[])row.Values.Clone();var unchanged=Enumerable.Repeat(!empty,values.Length).ToArray();long? id=empty?null:row.RowId;
            foreach(var item in assigned) {int column=target.Table.FindColumn(item.Key);if(column<0)id=Rowid(item.Value);else{values[column]=item.Value;unchanged[column]=false;}}
            for(int i=0;i<values.Length;i++)if(unchanged[i])values[i]=values[i].WithNoChange();
            // updateFromSelect uses SRT_Table for virtual targets. Its empty
            // aggregate therefore calls xUpdate with NULL old/new identities,
            // retaining the native module's insertion behavior.
            var update=new VirtualTableUpdate(empty?null:row.RowId,id,values,command.Conflict,unchanged);
            if(target.Table.WithoutRowid){int key=target.Table.RequireColumn(target.Table.PrimaryKey!.Columns[0].ColumnName!);update=update with {OldRowId=null,NewRowId=null,OldKey=row.Values[key],NewKey=values[key]};}
            updates.Add(update);
        }
        foreach(var update in updates)
        {
            if(!TryVirtualUpdate(table,update,out _)) continue;_pendingChanges++;
        }
        return output;
    }
    private List<SqlValue[]> DeleteVirtual(DeleteCommand command,ResolvedTable target,SqlValue[] bindings)
    {
        var table=target.Virtual!.Table;
        var rows=VirtualDmlRows(command,target,command.Alias,command.Where,bindings);
        EnlistVirtual(table);List<VirtualTableUpdate> updates=[];
        foreach(var row in rows)
        {
            if(command.Where is not null && ExpressionRuntime.Truth(ExpressionRuntime.Evaluate(this,command.Where,row,bindings))!=true)continue;
            var update=new VirtualTableUpdate(row.RowId,null,null,ConflictAction.Abort);
            if(target.Table.WithoutRowid)update=update with {OldRowId=null,OldKey=row.Values[target.Table.RequireColumn(target.Table.PrimaryKey!.Columns[0].ColumnName!)]};
            updates.Add(update);
        }
        foreach(var update in updates)
        {
            VirtualCall(()=>table.Update(update),restoreRowId:false);_pendingChanges++;
        }
        return [];
    }
}
