"""Concrete M10 API families. Unknown functions/types fail inventory generation."""
import re


def mapping(managed, source, tests, ownership="Managed values/owner-scoped resources", result="SQLite result codes or documented throwing convenience", decision="managed adaptation", milestone="M10"):
    return dict(classification=decision, managed=managed, ownership=ownership, result=result,
                verification=tests, implementation=source, milestone=milestone)


def classify(entry, original):
    n, kind = entry['name'], entry['kind']
    if n == "SQLITE_DBCONFIG_RESET_DATABASE":
        return mapping(
            "No in-place corrupt-database reset setting; M19.10 owns resetdb.test recovery and active-owner schedules",
            "docs/testing/m19-storage-implementation.md",
            "M19BuiltinsApiScheduleTests retains the four ordinary SQL fixtures; recovery is not credited",
            ownership="No replacement for active owners", result="Unsupported configuration",
            decision="deferred", milestone="M19.10")
    if n.startswith('sqlite3_rtree'):
        return mapping("Database.RegisterRtreeGeometry/RegisterRtreeQuery; RtreeGeometryContext/RtreeQueryContext; span coordinates, typed parameters and queued-level counts", "src/PumaDB/Api/RtreeCallbacks.cs", "RtreeTests / ExtensionCompatibilityTests / ExtensionOptionsTests", ownership="Connection-owned registration; cursor-owned query data with deterministic destructor; callback-scoped coordinates", milestone="M11")
    if n.startswith(('FTS5_TOKEN', 'fts5_tokenizer', 'Fts5Tokenizer')):
        return mapping("Database.RegisterFtsTokenizer/CreateFtsTokenizer; FtsTokenizer/FtsTokenizeContext/FtsTokenizeFlags/FtsTokenFlags; UTF-8 span token callback including locale and colocated synonyms", "src/PumaDB/Api/FtsTokenizers.cs", "FtsTests / ExtensionOptionsTests", ownership="Owned IDisposable tokenizer lease; replaced factory retained until its final live instance is disposed", milestone="M11")
    if n.startswith(('FTS5_', 'Fts5', 'fts5_')):
        return mapping("Database.RegisterFtsFunction/RegisterFtsTokenizer/CreateFtsTokenizer; FtsFunctionContext sizes/text/locale, Instances, QueryPhrase, QueryToken/InstanceToken, Tokenize and auxdata; owned collections replace native iterators", "src/PumaDB/Api/FtsFunctions.cs; src/PumaDB/Api/FtsTokenizers.cs", "FtsTests / ExtensionOptionsTests / ExtensionRecoveryTests", ownership="Registration retained by connection; callback context expires on return; cursor owns auxdata/destructors; returned byte arrays and match collections are owned", milestone="M11")
    if n.startswith(('SQLITE_CARRAY_', 'SQLITE_SELFORDER1')):
        return mapping("None: compile-disabled CARRAY/ordered-set aggregate API", "docs/design/design.md", "Native export/compile-option inventory", decision="excluded", milestone="excluded")
    if original[0] == 'excluded':
        return dict(zip(('classification','managed','ownership','result','verification'),original), implementation="docs/design/design.md", milestone="excluded")
    families = [
        (r'sqlite3_(open.*|close.*)', 'Database.Open/TryOpen/TryClose/Dispose', 'src/PumaDB/Api/Database.cs', 'SqlEngineTests / SqlTransactionTests / ManagedApiTests'),
        (r'sqlite3_(prepare.*|step|reset|finalize|stmt_.*|sql|expanded_sql|next_stmt|db_handle|data_count)', 'Database.Prepare/GetStatements/NextStatement; Statement.Step/Reset/FinalizeStatement/Sql/ExpandedSql/Busy/ExplainMode/SetExplainMode/GetStatus/Database/DataCount', 'src/PumaDB/Api/Statement.cs; src/PumaDB/Api/Database.Introspection.cs', 'SqlEngineTests / StatementOptimizationTests / ManagedApiTests / QueryPlannerTests'),
        (r'sqlite3_bind_.*|sqlite3_clear_bindings', 'Statement.Bind/BindNull/BindValue/BindText/BindBlob/BindZeroBlob/BindObject; ParameterCount/FindParameter/GetParameterName/ClearBindings', 'src/PumaDB/Api/Statement.cs', 'SqlEngineTests / ManagedApiTests'),
        (r'sqlite3_column_.*|sqlite3_table_column_metadata', 'Statement.GetValue/CopyValue/GetColumnType/GetInt32/GetInt64/GetDouble/GetText/GetTextUtf8/GetBlob/GetByteCount/GetColumnName/GetDeclaredType/GetColumnMetadata; Database.GetTableColumnMetadata', 'src/PumaDB/Api/Statement.cs; src/PumaDB/Api/Database.Introspection.cs', 'SqlEngineTests / ManagedApiTests'),
        (r'sqlite3_value_.*', 'SqlValue.Type/ToInteger/ToReal/Cast/Bytes/ByteLength/Encoding/OwnedCopy/WithNumericType/FromBind/NoChange/Subtype/GetObject; immutable owned values replace free', 'src/PumaDB/Values/SqlValue.cs', 'PrimitiveTests / ValueTests / ManagedApiTests / VirtualTableContractTests'),
        (r'sqlite3_result_.*', 'FunctionContext.SetResult/SetNull/SetText/SetBlob/SetZeroBlob/SetObject/SetSubtype/SetError/SetString (Copy/Transfer/Finish)', 'src/PumaDB/Api/Functions.cs', 'ManagedApiTests'),
        (r'sqlite3_(create_function.*|create_window_function|aggregate_context|get_auxdata|set_auxdata|user_data|context_db_handle)', 'Database.RegisterScalar/RegisterAggregate/RegisterWindow; AggregateFunction/WindowFunction; FunctionContext.UserData/Database/GetAuxData/SetAuxData', 'src/PumaDB/Api/Database.Functions.cs; src/PumaDB/Api/ManagedAggregate.cs', 'ManagedApiTests'),
        (r'sqlite3_(create_collation.*|collation_needed.*)', 'Database.RegisterCollation/SetCollationNeeded; UTF-8 span comparisons; callback captures replace native userdata', 'src/PumaDB/Api/Database.Collations.cs', 'ManagedApiTests'),
        (r'sqlite3_(busy_.*|progress_handler|interrupt|is_interrupted|set_authorizer|trace_v2|update_hook|commit_hook|rollback_hook|wal_hook|autovacuum_pages)', 'Database.SetBusyHandler/SetBusyTimeout/SetProgressHandler/Interrupt/IsInterrupted/SetAuthorizer/SetTrace/SetUpdateHook/SetCommitHook/SetRollbackHook/SetWalHook/SetAutoVacuumHandler', 'src/PumaDB/Api/Database.Callbacks.cs', 'ManagedApiTests / SqlEngineTests / VfsContractTests'),
        (r'sqlite3_(create_module.*|declare_vtab|drop_modules|overload_function|vtab_.*)', 'Database.RegisterModule/RegisterModuleOwned/DropModules/OverloadFunction; VirtualTableModule/Table/Cursor; VirtualIndexInfo/VirtualConstraint/VirtualTableArgument/VirtualTableUpdate', 'src/PumaDB/Api/VirtualTables.cs; src/PumaDB/Api/Database.VirtualTables.cs', 'VirtualTableTests / VirtualTableContractTests / ManagedApiModuleTests'),
        (r'sqlite3_(backup_.*|blob_.*|serialize|deserialize)', 'Database.BeginBackup/TryBeginBackup/OpenBlob/TryOpenBlob/Serialize/Deserialize; BackupSession.Step/TryStep/Finish/Remaining/PageCount; BlobHandle.Read/Write/TryRead/TryWrite/Reopen/TryReopen/Close/Length', 'src/PumaDB/Api/Database.Maintenance.cs; src/PumaDB/Api/Database.MaintenanceResults.cs', 'SqlSchemaMaintenanceTests / SqlTransactionTests / ManagedApiTests'),
        (r'sqlite3_(get_autocommit|txn_state|wal_checkpoint.*|wal_autocheckpoint|db_cacheflush|db_release_memory|file_control|db_filename|db_name|db_readonly|setlk_timeout)', 'Database.AutoCommit/GetTransactionState/Checkpoint/TryCheckpoint/SetAutoCheckpoint/FlushCache/ReleaseMemory/ControlFile/GetDatabases/GetDatabaseName/DatabaseReadOnly/SetLockTimeout (default-build no-op)', 'src/PumaDB/Api/Database.Controls.cs; src/PumaDB/Api/Database.Introspection.cs', 'ManagedApiTests / SqlSchemaMaintenanceTests / StorageTests'),
        (r'sqlite3_(errcode|extended_errcode|extended_result_codes|errmsg.*|error_offset|system_errno|set_errmsg|changes.*|total_changes.*|last_insert_rowid|set_last_insert_rowid)', 'Database.LastError/ErrorCode/ExtendedErrorCode/SetError/Changes/TotalChanges/LastInsertRowId/SetLastInsertRowId; extended codes always returned, primary mask available', 'src/PumaDB/Api/Database.cs; src/PumaDB/Api/Database.Introspection.cs', 'ManagedApiTests / SqlEngineTests / SqlDmlGrammarTests / SqlParserTests / VfsFaultTests'),
        (r'sqlite3_(get_clientdata|set_clientdata)', 'Database.GetClientData<T>/SetClientData<T>; deterministic replacement/close destructor', 'src/PumaDB/Api/Database.Introspection.cs', 'ManagedApiTests'),
        (r'sqlite3_(libversion.*|sourceid|compileoption_.*|errstr|threadsafe|initialize|shutdown|config|log|memory_.*|soft_heap_limit64|hard_heap_limit64|status.*)', 'EngineInfo.SqliteVersion/SqliteVersionNumber/SqliteSourceId/CompileOptions/CompileOptionUsed/ErrorString/ThreadSafe/Initialize/Shutdown/Configure/Log/GetMemoryStatus/SetSoftBufferLimit/SetHardBufferLimit; see M10 configuration adaptations', 'src/PumaDB/Api/EngineInfo.cs', 'ManagedApiTests / RuntimeConfigurationTests / MemoryTests'),
        (r'sqlite3_(db_config|db_status.*|limit)', 'Database.Configure/GetStatus/Limits; typed managed controls and sampled counters, see M10 configuration adaptations', 'src/PumaDB/Api/Database.Controls.cs; src/PumaDB/Core/EngineLimits.cs', 'ManagedApiTests / RuntimeConfigurationTests / RuntimeConfigurationTests'),
        (r'sqlite3_(exec|get_table|free_table)', 'Database.Execute/TryExecute/Query; owned SqlValue rows, GC-owned row arrays replace sqlite3_free_table', 'src/PumaDB/Api/Database.Introspection.cs; src/PumaDB/Api/Database.cs', 'SqlEngineTests / ManagedApiTests / ApiExamplesTests'),
        (r'sqlite3_(keyword_.*|complete.*|incomplete|stricmp|strnicmp|strglob|strlike|randomness|sleep|mprintf|snprintf|vmprintf|vsnprintf)', 'SqliteUtilities.Keywords/IsKeyword/Complete/Incomplete/CompareIgnoreCase/Glob/Like/Randomness/Sleep/Format; bounded spans replace strnicmp length and SQL values replace varargs', 'src/PumaDB/Api/SqliteUtilities.cs', 'ManagedApiTests / BuiltinFunctionTests / SqlParserTests'),
        (r'sqlite3_str_.*', 'SqlTextBuilder.Append/AppendFormat/Append(byte,count)/Truncate/Reset/Value/Length/ErrorCode/Finish/Dispose', 'src/PumaDB/Api/SqliteUtilities.cs', 'ManagedApiTests'),
        (r'sqlite3_(uri_.*|filename_database|filename_wal|create_filename|free_filename)', 'SqliteFilename.Database/Wal/Parameters/Parameter/Boolean/Int64; immutable owned URI metadata', 'src/PumaDB/Api/SqliteFilename.cs', 'ManagedApiTests / RuntimeConfigurationTests'),
        (r'sqlite3_(malloc.*|realloc.*|free|msize|release_memory|mutex_.*|db_mutex|vfs_.*|os_init|os_end|database_file_object)', 'CLR allocation/Monitor; DatabaseOptions.Vfs/IVfs/IFile; ResourceBudget/BufferPool; EngineInfo buffer limits and Database.ReleaseMemory; no raw mutex/file/allocator pointer escape', 'src/PumaDB/Memory; src/PumaDB/Platform; src/PumaDB/Api/EngineInfo.cs', 'MemoryTests / PrimitiveTests / VfsContractTests / ManagedApiTests'),
    ]
    if kind == 'function':
        if n in ('sqlite3_test_control','sqlite3_filename_journal'):
            return mapping('None: internal testing ABI or excluded persistent rollback-journal filename', 'docs/design/design.md', 'Native scope audit', decision='excluded', milestone='excluded')
        for pattern, managed, source, tests in families:
            if re.fullmatch(pattern,n): return mapping(managed,source,tests)
        raise ValueError('Unclassified function: '+n)
    if kind == 'variable':
        if n=='sqlite3_version':return mapping('EngineInfo.SqliteVersion','src/PumaDB/Api/EngineInfo.cs','ManagedApiTests')
        return mapping('None: deprecated global native directory configuration; IVfs owns temporary storage','src/PumaDB/Platform','VfsContractTests',decision='excluded',milestone='excluded')
    if kind == 'type':
        types = {
            'sqlite3':'Database','sqlite3_backup':'BackupSession','sqlite3_blob':'BlobHandle','sqlite3_callback':'TryExecute row delegate',
            'sqlite3_context':'FunctionContext','sqlite3_destructor_type':'Action<T>/CallbackRegistration/IDisposable','sqlite3_filename':'SqliteFilename',
            'sqlite3_index_constraint':'VirtualConstraint','sqlite3_index_constraint_usage':'VirtualConstraint.ArgumentIndex/Omit',
            'sqlite3_index_info':'VirtualIndexInfo','sqlite3_index_orderby':'VirtualOrderTerm','sqlite3_module':'VirtualTableModule',
            'sqlite3_stmt':'Statement','sqlite3_str':'SqlTextBuilder','sqlite3_value':'SqlValue','sqlite3_vtab':'VirtualTable','sqlite3_vtab_cursor':'VirtualTableCursor',
            'sqlite3_int64':'long','sqlite3_uint64':'ulong','sqlite_int64':'long','sqlite_uint64':'ulong',
            'sqlite3_file':'IFile','sqlite3_io_methods':'IFile','sqlite3_vfs':'IVfs','sqlite3_syscall_ptr':'internal native platform imports',
            'sqlite3_mem_methods':'CLR/ResourceBudget/BufferPool','sqlite3_mutex':'Monitor','sqlite3_mutex_methods':'Monitor',
            'sqlite3_pcache':'PageCache','sqlite3_pcache_methods':'PageCache','sqlite3_pcache_methods2':'PageCache','sqlite3_pcache_page':'PageLease',
        }
        if n=='sqlite3_api_routines':return mapping('None: loadable C extension ABI excluded','docs/design/design.md','ScopePolicyTests',decision='excluded',milestone='excluded')
        if n not in types:raise ValueError('Unclassified type: '+n)
        return mapping(types[n], 'src/PumaDB/Api; src/PumaDB/Platform; src/PumaDB/Memory; src/PumaDB/Storage', 'ManagedApiTests / VirtualTableContractTests / PrimitiveTests / VfsContractTests')
    # Every constant is assigned to a real subsystem, rather than invented Database methods.
    settings={'ENABLE_FKEY':'ForeignKeys','ENABLE_TRIGGER':'Triggers','ENABLE_VIEW':'Views','ENABLE_QPSG':'QueryPlannerStability','DEFENSIVE':'Defensive','WRITABLE_SCHEMA':'WritableSchema','TRUSTED_SCHEMA':'TrustedSchema','REVERSE_SCANORDER':'ReverseScanOrder','ENABLE_ATTACH_CREATE':'AttachCreate','ENABLE_ATTACH_WRITE':'AttachWrite','ENABLE_COMMENTS':'Comments','NO_CKPT_ON_CLOSE':'CheckpointOnClose (inverted)'}
    if n.startswith('SQLITE_DBCONFIG_') and n[16:] in settings:
        return mapping('Database.Configure(DatabaseSetting.'+settings[n[16:]]+')','src/PumaDB/Api/Database.Controls.cs','RuntimeConfigurationTests / ManagedApiTests',decision='retained')
    if original[1].startswith('PumaDB.Core.ResultCode'):return dict(zip(('classification','managed','ownership','result','verification'),original),implementation='src/PumaDB/Core/ResultCode.cs',milestone='M1')
    if n.startswith(('SQLITE_TESTCTRL_','SQLITE_GET_LOCKPROXYFILE','SQLITE_SET_LOCKPROXYFILE','SQLITE_WIN32_','SQLITE_WASI')):
        return mapping('None: internal test ABI or excluded/deferred platform-specific ABI','docs/design/design.md','ScopePolicyTests',decision='excluded',milestone='excluded')
    constants = [
        (r'SQLITE_(?:CONFIG|DBCONFIG)_.*', 'EngineConfiguration/DatabaseOptions/PagerOptions/DatabaseSetting; explicit per-control adaptations in milestones-m10.md (native allocator/mutex/cache ABI replaced)', 'Api', 'ManagedApiTests / RuntimeConfigurationTests'),
        (r'SQLITE_(?:DBSTATUS|STATUS)_.*', 'EngineMemoryStatus/DatabaseStatus: managed buffer bytes, object counts, sampled peaks; native allocator-specific counters have no fabricated equivalent', 'Api', 'ManagedApiTests / MemoryTests'),
        (r'SQLITE_(?:STMTSTATUS)_.*', 'StatementStatus/GetStatus: managed VM work counters; VM step/memory accounting is implementation-specific', 'Api', 'QueryPlannerTests / AdvancedQueryTests'),
        (r'SQLITE_(?:FCNTL)_.*|SQLITE_LAST_ERRNO', 'FileControl/ControlFile; supported controls typed, unknown device controls return NotFound; remaining controls are internal IVfs/LockCoordinator operations', 'Api; src/PumaDB/Platform', 'ManagedApiTests / VfsContractTests / StorageTests'),
        (r'SQLITE_(?:LIMIT)_.*', 'LimitCategory/EngineLimits; exact limit IDs', 'Core', 'PrimitiveTests / RuntimeConfigurationTests'),
        (r'SQLITE_(?:INDEX|VTAB)_.*', 'VirtualConstraintOperator/VirtualIndexInfo/VirtualConstraint/VirtualTable properties; module declaration and typed options replace C varargs', 'Api', 'VirtualTableTests / VirtualTableContractTests'),
        (r'SQLITE_(?:TRACE)_.*', 'TraceEvents (exact masks)', 'Api', 'ManagedApiTests'),
        (r'SQLITE_(?:PREPARE)_.*', 'PrepareOptions: Persistent lifetime hint, NoVirtualTables, DontLog, FromDdl; NORMALIZE is default-build no-op', 'Api', 'ManagedApiTests / SqlParserTests'),
        (r'SQLITE_(?:OPEN|ACCESS|IOCAP|LOCK|SHM|SYNC|CHECKPOINT|TXN)_.*|SQLITE_SETLK_BLOCK_ON_CONNECT', 'DatabaseOptions/PagerOptions/TransactionState/CheckpointMode/IVfs flags; serialized managed connections, WAL-only persistent files; no C numeric flag API', 'Api; src/PumaDB/Storage; src/PumaDB/Platform', 'ScopePolicyTests / StorageTests / ManagedApiTests'),
        (r'SQLITE_(?:DESERIALIZE|SERIALIZE)_.*', 'Database.Serialize/Deserialize: owned snapshot copies; readOnly supported; NOCOPY/raw-buffer transfer replaced by safe ownership', 'Api', 'SqlSchemaMaintenanceTests / SqlTransactionTests / ManagedApiTests'),
        (r'SQLITE_(?:VERSION.*|SOURCE_ID|SCM_.*|THREADSAFE)', 'EngineInfo.SqliteVersion/SqliteVersionNumber/SqliteSourceId/ThreadSafe; vendor manifest owns upstream provenance', 'Api', 'ManagedApiTests / BaselineTests'),
        (r'SQLITE_(?:DETERMINISTIC|DIRECTONLY|SUBTYPE|INNOCUOUS|RESULT_SUBTYPE|COPY|XFER|FINISH)', 'FunctionFlags/StringResultMode (exact numeric values)', 'Api', 'ManagedApiTests'),
        (r'SQLITE_(?:INTEGER|FLOAT|TEXT|BLOB|NULL|UTF.*|ANY)|SQLITE3_TEXT', 'ColumnType/StorageClass/TextEncoding; encoding/alignment overloads replaced by CLR strings or explicit spans', 'Values; src/PumaDB/Api', 'PrimitiveTests / ValueTests / ManagedApiTests'),
        (r'SQLITE_(?:CREATE_.*|DROP_.*|ALTER_TABLE|ANALYZE|ATTACH|DETACH|DELETE|INSERT|UPDATE|READ|SELECT|PRAGMA|TRANSACTION|SAVEPOINT|FUNCTION|RECURSIVE|REINDEX|DENY|IGNORE|REPLACE|ROLLBACK|FAIL)', 'AuthorizationRequest/AuthorizationResult/UpdateOperation/ConflictAction; string action names and typed conflict enum', 'Api; src/PumaDB/Schema', 'SqlEngineTests / SqlDmlGrammarTests / ManagedApiTests'),
        (r'SQLITE_MUTEX_.*|SQLITE_(?:API|APICALL|CALLBACK|CDECL|DEPRECATED|EXPERIMENTAL|EXTERN|STATIC|TRANSIENT|STDCALL|SYSAPI)', 'C# visibility/calling convention and copied/owned managed buffers; no C binary ABI or destructor sentinels', 'Api; src/PumaDB/Values', 'ManagedApiTests / ScopePolicyTests'),
    ]
    for pattern, managed, source, tests in constants:
        if re.fullmatch(pattern,n):return mapping(managed,'src/PumaDB/'+source,tests,ownership='Value/internal contract')
    raise ValueError('Unclassified constant: '+n)
