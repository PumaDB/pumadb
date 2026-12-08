#!/usr/bin/env python3
"""Pin every WASM/JNI test group to an engine counterpart or a foreign-ABI boundary."""
import argparse
import hashlib
import json
import re
from admission import ROOT, STATE, sha

PARITY='tests/PumaDB.SqliteParityTests/Cases/'
ENGINE='tests/PumaDB.Tests/'
OWNERS={
    'rows':(PARITY+'M19BindingSourceTests.cs','WasmTableResultsBindingsAndReturningRetainOriginalValues'),
    'bind':(PARITY+'M19BindingSourceTests.cs','JniOriginalBindingVectorsAndUtf8TailsRetainTheirValues'),
    'stmt':(PARITY+'M19BindingSourceTests.cs','WasmStatementConversionsMetadataAndResetKeepOwnedResults'),
    'scalar':(PARITY+'M19BindingSourceTests.cs','WasmScalarAggregateAndCollationCallbacksRetainOriginalQueries'),
    'window':(PARITY+'M19BindingSourceTests.cs','WasmWindowCallbackRetainsEveryOriginalFrame'),
    'module':(PARITY+'M19BindingSourceTests.cs','WasmTemplateModulesRetainAllTenRowsAndLimitVariants'),
    'ro':(PARITY+'M19BindingSourceTests.cs','WasmReadonlyWriteFailureLeavesConnectionReadable'),
    'fts-delete':(PARITY+'M19BindingSourceTests.cs','WasmFtsDeleteSubqueryRetainsTheOriginalRegression'),
    'fts-api':(PARITY+'M19JniFtsTests.cs','EveryOriginalAuxiliaryQueryRetainsItsGolden'),
    'fts-lifetime':(PARITY+'M19JniFtsTests.cs','OriginalAuxiliaryUserDataAndDestructorHaveOwnedLifetimes'),
    'attach':(PARITY+'M19BindingSourceTests.cs','WasmAttachmentCallbacksAndCreateWriteControlsRetainOriginalSequence'),
    'txn-limit-multi':(PARITY+'M19BindingSourceTests.cs','JniTransactionStatesAndLimitRoundtripRetainOriginalSequence'),
    'blob':(PARITY+'M19BindingSourceTests.cs','JniIncrementalBlobVectorsAndBufferSlicesRetainEveryByte'),
    'utility':(ENGINE+'ManagedApiEdgeTests.cs','UtilitiesAndPrimaryDiagnosticsMatchPinnedHeader'),
    'configuration':(ENGINE+'ManagedApiContractsTests.cs','TypedConfigurationStatusAndUtf8Convenience'),
    'lifetime':(ENGINE+'ManagedApiContractsTests.cs','DeferredCloseRetainsCallbacksAndClientDataUntilLastChild'),
    'explain':(ENGINE+'ManagedApiEdgeTests.cs','PrepareFlagsExplainAndMetadataSurviveRecompilation'),
    'metadata':(ENGINE+'ManagedApiContractsTests.cs','MetadataBindingEncodingExpandedSqlAndOwnedValues'),
    'hooks':(ENGINE+'ManagedApiContractsTests.cs','CommitVetoRollbackAndWalErrorsRespectPublication'),
    'callback':(ENGINE+'ManagedApiContractsTests.cs','TraceProgressAuthorizerAndInterruptAcrossNestedFunctions'),
    'callback-error':(ENGINE+'ManagedApiTests.cs','CallbackExceptionsAndReentrancyDoNotDestroyExecutingStatement'),
    'object':(ENGINE+'ManagedApiTests.cs','ScalarAuxdataMetadataObjectsAndCallbackLifetime'),
    'backup':(ENGINE+'ManagedApiEdgeTests.cs','MaintenanceResultsAndOwnedImages'),
    'busy':(ENGINE+'ManagedApiEdgeTests.cs','BusyAutoVacuumAndFileControls'),
    'collation':(ENGINE+'ManagedApiContractsTests.cs','CollationsApplyToIndexesGroupingForeignKeysAndStayConnectionLocal'),
    'trace':(ENGINE+'M19PublicApiBoundaryTests.cs','TraceSqlOwnsExecutedUnicodeTextAndTriggerStepsWithoutTail'),
}
JS={
 'sqlite3_config()':'configuration','strglob/strlike':'utility','Create db':'configuration',
 'oo1.DB/Stmt.wrapDbHandle()':'lifetime','sqlite3_db_config() and sqlite3_status()':'configuration',
 'DB.Stmt':'stmt','Table t':'rows','sqlite3_set_authorizer()':'callback',
 'sqlite3_table_column_metadata()':'metadata','selectArray/Object()':'rows','selectArrays/Objects()':'rows',
 'selectArray/Object/Values() via INSERT/UPDATE...RETURNING':'rows','sqlite3_js_db_export()':'backup',
 'sqlite3_js_posix_create_file()':'backup','Scalar UDFs':'scalar','Aggregate UDFs':'scalar','Aggregate UDFs (64-bit)':'scalar',
 'Window UDFs':'window','ATTACH':'attach','Read-only':'ro',
 'virtual table #1: eponymous w/ manual exception handling':'module',
 'virtual table #2: non-eponymous w/ automated exception wrapping':'module','Custom collation':'scalar','Close db':'lifetime',
 'sqlite3_commit/rollback/update_hook()':'hooks','Backup API sanity checks':'backup','bind_parameter_...':'stmt',
 'locked-by-exec() APIs':'callback-error','Misc. stmt_...':'stmt','interrupt':'callback','sqlite3_set_errmsg()':'utility',
 'Delete via bound parameter in subquery':'fts-delete','r/o connection recovery from write op error':'ro',
 'sqlite3_set_auxdata() binding signature':'object',
}
JS_BOUNDARY={
 'JS wasm-side allocator':'WASM malloc/realloc/free and pointer addressability, not CLR allocation.',
 'Namespace object checks':'JS namespace/constant/object installation and WebAssembly pointer width.',
 'sqlite3.wasm namespace':'WebAssembly memory, xWrap signatures, stack scopes, UTF byte bridge and JS-call trampolines.',
 'sqlite3.StructBinder (jaccwabyt🐇)':'Generated JS C-struct memory offsets, setters, destructors and pointer ownership.',
 'sqlite3.wasm.pstack':'WASM pseudo-stack address alignment, allocation failure and restoration.',
 'To memory buffer':'WASM/browser buffer transport; public serialized images have separate backup owners.',
 'To byte array':'JS buffer type conversion and exact array identity; owned managed bytes have bind owners.',
 'sqlite3_js_...()':'WASM VFS enumeration/unlink and implementation-specific utilities.',
 'C-side WASM tests':'WASM-exported C compiler/ABI probe functions and JS pointer/value transport.',
 'kvvfs':'Browser key/value VFS availability.', 'kvvfs v1 API availability':'Browser localStorage/sessionStorage API registration.',
 'kvvfs sessionStorage':'Browser sessionStorage VFS persistence and cleanup.', 'transient kvvfs':'Browser transient key/value store identity/lifecycle.',
 'concurrent transient kvvfs':'Browser shared transient key/value VFS and JS event ordering.',
 'kvvfs listeners (experiment)':'Experimental browser storage listener callbacks.', 'kvvfs vtab':'Optional key/value-store inspection virtual table.',
 'kvvfs SEE encryption in sessionStorage':'Proprietary SEE plus browser sessionStorage.',
 'sqlite3_preupdate_hook()':'SQLITE_ENABLE_PREUPDATE_HOOK is disabled in the retained product.',
 'Auto-extension sanity checks.':'Process-global native auto-extension registration and WASM function pointers; owned per-connection modules are independent.',
 'Session API sanity checks':'Optional SQLITE_ENABLE_SESSION changeset/rebase module.',
 '@vfsName@ db sanity checks':'Browser OPFS/SAH VFS registration; ordinary SQL is setup for browser storage.',
 '@vfsName@ import/export':'Browser OPFS directory and ArrayBuffer transport; library image ownership has separate backup owners.',
 '(Internal-use) OPFS utility APIs':'Browser-only directory traversal, file handles and async OPFS proxy.',
 '@vfsName@ with SEE encryption':'Proprietary SEE and browser VFS integration.',
 'SAH sanity checks':'Browser synchronous-access-handle pool management, pause/resume and import APIs.',
 'OPFS SAHPool with SEE encryption':'Proprietary SEE and browser synchronous-access-handle pool.',
}
JAVA={
 'test1':'utility','testCompileOption':'utility','testOpenDb1':'configuration','testOpenDb2':'lifetime',
 'testPrepare123':'bind','testPrepare1':'stmt','testBindFetchInt':'bind','testBindFetchInt64':'bind','testBindFetchDouble':'bind',
 'testBindFetchText':'bind','testBindFetchBlob':'bind','testBindByteBuffer':'bind','testSql':'bind','testCollation':'collation',
 'testToUtf8':'bind','testStatus':'configuration','testUdf1':'scalar','testUdfScalar':'scalar','testUdfThrows':'callback-error',
 'testUdfJavaObject':'object','testUdfAggregate':'scalar','testUdfWindow':'window','testTrace':'trace','testBusy':'busy',
 'testProgress':'callback','testCommitHook':'hooks','testUpdateHook':'hooks','testRollbackHook':'hooks','testFts5':'fts-api',
 'testAuthorizer':'callback','testColumnMetadata':'metadata','testTxnState':'txn-limit-multi','testExplain':'explain',
 'testLimit':'txn-limit-multi','testComplete':'utility','testKeyword':'utility','testBackup':'backup','testRandomness':'utility',
 'testBlobOpen':'blob','testPrepareMulti':'txn-limit-multi','testSetErrmsg':'utility','testSleep':'utility',
}
JAVA_BOUNDARY={
 'testPreUpdateHook':'Optional native SQLITE_ENABLE_PREUPDATE_HOOK, excluded by product profile.',
 'testAutoExtension':'Process-global native/JNI auto-extension API and JVM callback singleton; managed registration is per connection.',
 'testFail':'Deliberately failing tester-control method, selected only by the runner fail switch. It is not a passing engine test.',
}


def generate():
    files=[]
    paths=['ext/wasm/tester1.c-pp.js','ext/jni/src/org/sqlite/jni/capi/Tester1.java',
        'ext/jni/src/org/sqlite/jni/wrapper1/Tester2.java','ext/jni/src/org/sqlite/jni/fts5/TesterFts5.java']
    for path in paths:
        body=(ROOT/'vendor/sqlite/source'/path).read_text()
        js=path.endswith('.js');fts=path.endswith('TesterFts5.java')
        pattern=(r'(?m)^  \.t\(' if js else
                 r'(?m)^  (?:private )?(?:static )?(?:synchronized )?void (test\w*)\(')
        matches=list(re.finditer(pattern,body));cases=[]
        for i,match in enumerate(matches):
            end=matches[i+1].start() if i+1<len(matches) else len(body)
            content=body[match.start():end]
            if js:
                label=re.search(r"(?:^  \.t\(|\bname:\s*)(['\"])(.*?)\1",content[:400])
                assert label,content[:400]
                name=label.group(2)
            else:name=match.group(1)
            begin=body[:match.start()].count('\n')+1
            topic=('fts-lifetime' if name=='test1' else 'fts-api') if fts else (JS if js else JAVA).get(name)
            boundary=(JS_BOUNDARY if js else JAVA_BOUNDARY).get(name)
            assert topic or boundary,('Unreviewed binding group',path,name)
            record=dict(id=name,startLine=begin,endLine=begin+content.count('\n'),sha256=hashlib.sha256(content.encode()).hexdigest(),
                assertions=[dict(line=begin+j,text=line.strip()) for j,line in enumerate(content.splitlines())
                    if re.search(r'\b(?:affirm|assert|mustThrow\w*)\s*\(',line)],
                expansions=[dict(line=begin+j,text=line.strip()) for j,line in enumerate(content.splitlines())
                    if re.search(r'\b(?:for|while|predicate)\b',line) and not line.lstrip().startswith('//')],
                originalAssertionCredit=0)
            if topic:
                owner,method=OWNERS[topic]
                assert method+'(' in (ROOT/owner).read_text(),(owner,method)
                record.update(disposition='public-contract-counterpart',owner=owner,methods=[method],
                    remainingBoundary='JS/JVM object identity, boxing, native pointer/struct fields, language-specific overload validation and buffer classes are foreign binding contracts. Native process-global status/allocator counts, optional MAINDBNAME, deprecated prepare ABI and optional compile options are not managed API assertions. Public SQL/value/lifetime behavior maps to the named owned API; this is not a claim that the original foreign-language suite ran.',
                    review='Complete group and all source assertion/loop sites pinned. '+('All original FTS SQL/golden/error cases are extracted in jni-fts.json; test1 retains actual auxiliary lifetime.' if fts else 'Named modern public contract retains the applicable engine behavior; compiler and wrapper-only branches remain explicit above.'))
            else:record.update(disposition='excluded-foreign-binding-contract',reason=boundary)
            cases.append(record)
        assert len({c['id'] for c in cases})==len(cases)
        if js:
            assert len(matches)==len(re.findall(r'(?m)^  \.t\(',body)), 'Missing JS group extraction'
        files.append(dict(path=path,sourceSha256=sha(ROOT/'vendor/sqlite/source'/path),reviewedLines=len(body.splitlines()),
            disposition='case-reviewed-foreign-binding',cases=cases))
    return dict(schemaVersion=1,files=files,boundary='Whole native-language files are not blanket skips. Every named test group is pinned with all static assertion/expansion sites and a concrete public contract or precise foreign/optional ABI boundary. Runtime assertion counts are not inferred from static sites. Only actual C# tests and original Tcl/native receipts receive execution credit.')


if __name__=='__main__':
    p=argparse.ArgumentParser();p.add_argument('--write',action='store_true');args=p.parse_args();result=generate();path=STATE/'binding-source-reviews.json'
    if args.write:path.write_text(json.dumps(result,indent=2)+'\n')
    else:assert result==json.loads(path.read_text())
    print(sum(len(f['cases']) for f in result['files']),'complete binding groups')
