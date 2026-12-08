#!/usr/bin/env python3
"""Reconcile explicitly reviewed earlier owners; inventory presence is not credit."""
import argparse
import collections
import hashlib
import json
from pathlib import Path
import xml.etree.ElementTree as ET

from admission import ROOT, STATE, sha
from reconcile_storage_processes import process_records, legacy_thread_records
from reconcile_storage_images import image_records, reset_record
from reconcile_storage_crashes import savepoint_record, prefix_record
from reconcile_storage_final import walthread_record

REVIEWS = {
    'cache': 'All 189 assertions: requested main/unqualified cache sizes 0 through 19, all ten lock/read cycles and peer writer ownership. Private pager page counts have actual bounded managed cache-byte counterparts.',
    'cacheflush': 'All 42 occurrences, including duplicate identities, pinned readers, attached/memory databases and nested savepoints. Real cache flush keeps uncommitted WAL rows invisible; independent readers verify before/after commit and rollback.',
    'backup2': 'All fifteen backup/restore assertions, all five original randstr(8000,8000) calls (native helper clamps to 999 bytes), 256 indexed rows, view, trigger, ANALYZE, TEMP transfers, failure diagnostics and full logical checksums.',
    'backup4': 'All eleven assertions, empty-file geometry and live destination cache invalidation. Native rollback backup can replace page geometry; the owned WAL counterpart retains destination geometry and repacks the same empty catalog. This physical contract difference remains explicit.',
    'backup5': 'All nineteen assertions, active destination reads, prepared-statement invalidation, attachment ownership and backup finish. Owned backup pins its destination schema and rejects DETACH; the original native detach/step failure remains independently checked.',
    'shared4': 'All four live connections/databases, twelve attachments and twelve UNION ALL orderings, sixteen updates and four final results. Modern runs use private WAL caches; native original retains its shared-cache mutex protocol.',
    'sharedB': 'All 100 close/reopen/indexed-NOCASE iterations and the original setup assertion. Preserve the exact result 14 on every reopen; no shared cache implementation is claimed.',
    'dataversion1': 'All eight main/TEMP/attached data-version assertions. Own commits, peer commits and the required real read before external-version observation remain; counters are compared relationally, never equated across engines.',
    'memsubsys1': 'All five full 8192-row rebalancing populations, ten count/integrity assertions and the 2048-byte page-size assertion. Native global heap/scratch/page-pool configuration and its twelve private allocator-counter assertions have no managed ABI equivalent. The native retained control executes all ordinary SQL; it is not an unchanged allocator-control run.',
    'filectrl': 'All four public unknown-control/schema/last-OS-error assertions on main/TEMP/memory. Remaining lock-proxy configuration, sqlite3_malloc-owned temporary filenames and Win32 raw-handle assertions are excluded native ABI/profile contracts, not passing managed cases.',
}


def canonical(value):
    return hashlib.sha256(json.dumps(value, sort_keys=True, separators=(',', ':')).encode()).hexdigest()


def passing_tests(trx, allowed_failures=()):
    document = ET.parse(trx)
    rows = document.findall('.//{*}UnitTestResult')
    assert rows and all(row.attrib['outcome'] in ('Passed', 'Failed') for row in rows), 'Incomplete validation'
    failed = {row.attrib['testName'] for row in rows if row.attrib['outcome'] == 'Failed'}
    assert failed == set(allowed_failures), 'Unexpected failing validation: ' + str(failed)
    names = [row.attrib['testName'] for row in rows]
    assert len(set(names)) == len(names), 'Duplicate named result'
    # A failed cohort can prove only its explicitly passing named cases. The
    # retained native observer failure has a separate complete fixed rerun.
    return set(names) - failed


def mixed_storage_reviews(mappings):
    """Reconcile complete mixed-source reviews without treating module SQL as a pass."""
    records = []
    reviews = [
        ('test/intarray.test', '667', ['intarray-1.0'],
         'Reviewed all 116 lines. The independent 1.0 assertion retains all 999 autocommit bound inserts, the copied t2 and all four ordered IN values. Every later assertion (1.1, 1.1b, 1.2-1.6, 2.1-2.2) creates, binds, queries or checks the optional test_intarray module, including mutations whose predicate is that module. There is no fault block or independent later storage assertion. Those native pointer/module contracts remain excluded.'),
        ('test/closure01.test', '667', ['closure01-1.1-cte','closure01-1.2-cte','closure01-1.3-cte','closure01-1.5-cte','closure01-1.6-cte','closure01-1.10-cte','closure01-7.1'],
         'Reviewed all 348 lines, including the 2026 regressions. All six independent recursive CTE results retain the complete 4096-row indexed tree; 7.1 retains its two-column row after reset. Remaining results, constructor errors, quoted-column regressions, self-reference and maximum-depth cases require transitive_closure, an optional extension. Their setup tables are module inputs, not independent retained assertion goldens. No allocation or storage fault schedule is present.'),
        ('test/dbdata.test', '667', ['dbdata-1.0','dbdata-1.4','dbdata-2.0'],
         'Reviewed all 115 lines. Keep all three independent ordinary SQL setup assertions: explicit rowids, the 5050-byte random BLOB and ten 900-byte indexed BLOBs. Every other result reads sqlite_dbdata or sqlite_dbptr, including the 6000-byte overflow decoding and exact root/child page lists. These require the optional dbdata/dbpage extension; no public SQL corruption or fault assertion is independent of that module.'),
        ('test/dbpage.test', '667', ['dbpage-100','dbpage-500','dbpage-610','dbpage-700','dbpage-800'],
         'Reviewed all 269 lines and both earlier owner records. Keep all five independent ordinary fixtures, including the 100 generated rows, four 4000-byte payloads/page count, main/attached schema, three 2000-byte payloads and empty x1. Every remaining observation depends on sqlite_dbpage reads or writes. In particular 210/230/250/270 integrity follows module page corruption/restoration, 520/640 follows module page replacement, and 720 follows module truncation/savepoint writes; they are not independent normal-engine assertions. ENABLE_DBPAGE_VTAB remains outside the default-feature API.'),
        ('test/stat.test', '667', ['stat-1.0','stat-1.4','stat-2.3','stat-7.1','stat-7.2.2','stat-7.2.4','stat-9.1','stat-10.0','stat-10.1'],
         'Reviewed all 345 lines. Keep the nine independent SQL, tokenizer/error, page-count and drop/vacuum assertions. The 2.3 setup retains all 32 a_string rows and the 700-byte overflow update before drop/VACUUM. Other results require optional dbstat schema, aggregate mode or exact byte/page statistics. 9.1 retains the ordinary missing-schema error separately from the optional eponymous-table diagnostic. No further fault or process schedule is present.'),
        ('test/loadext.test', '669', ['loadext-1.1','loadext-1.2','loadext-1.3','loadext-1.4','loadext-1.5','loadext-3.1','loadext-3.4'],
         'Reviewed all 302 lines. All seven independent half-function, registration and connection-lifetime assertions pass; 3.1/3.4 restore the previously omitted integer argument 5 and 2.5 result. Native setup loads the original test_loadext.c; managed setup uses the public per-connection scalar API. 2.1-2.4 and 3.2/3.3/4.1-4.4 are loader/authorization/DLL contracts, 3.5-3.8 wrap native sqlite3_status in the test extension, and fault blocks 5/6 target global sqlite3_auto_extension and dlopen-backed sqlite3_load_extension. Neither loader/global registry exists in the managed API, so those faults have no managed resource position to claim.'),
        ('ext/jni/src/tests/000-000-sanity.test', '666', ['1.0','json-1','tableresult-1','json-block-1','col-names-on','col-names-off'],
         'Reviewed all 53 lines and the actual Java directive implementation. All six independent SQL contracts have both policy owners. SQLTester.java dispatches --oom to NoopCommand; its process method performs no injection, and the specification explicitly allows ignoring it. There is no original OOM schedule. Rendering annotations and JVM ABI remain outside engine parity, with no JVM execution credit.'),
    ]
    for path, run, identities, review in reviews:
        rows = [row for row in mappings if row['path'] == path]
        assert rows
        cases = [case for row in rows for case in row['cases']]
        assert sorted(case['id'] for case in cases) == sorted(identities), path
        names = [p['managedTest'] for case in cases for p in case['parameters']]
        assert len(set(names)) == len(names) == 2 * len(identities)
        trx = ROOT/f'artifacts/m19-storage/tests-{run}/parity.trx'
        assert set(names) <= passing_tests(trx), path
        original = ROOT/'vendor/sqlite/source'/path
        owners = []
        helpers = []
        for row in rows:
            assert sha(original) == row['sourceSha256']
            owners.append(dict(path=row['owner'], sha256=sha(ROOT/row['owner']), mappingSha256=canonical(row)))
            for helper in row.get('helpers', []):
                data = (ROOT/'vendor/sqlite/source'/helper.get('path', path)).read_bytes()
                assert hashlib.sha256(data).hexdigest() == helper.get('sourceSha256', row['sourceSha256'])
                span = b''.join(data.splitlines(keepends=True)[helper['startLine']-1:helper['endLine']])
                assert hashlib.sha256(span).hexdigest() == helper['sha256']
                helpers.append(helper)
        records.append(dict(path=path, sourceSha256=sha(original),
            reviewedSpan=dict(startLine=1,endLine=len(original.read_bytes().splitlines()),sha256=sha(original)),
            disposition='reconciled-complete-mixed-source-owner', review=review, owners=owners,
            helpers=helpers, namedPolicyCases=len(names), passingAssertionsAdded=0,
            validation=dict(path=trx.relative_to(ROOT).as_posix(),sha256=sha(trx),names=names)))
    return records


def storage_api_reviews(mappings):
    """Close reviewed mixed API/storage sources with exact passing owners."""
    trx = ROOT/'artifacts/m19-storage/tests-732/parity.trx'
    passed = passing_tests(trx)
    records = []
    for path, owners, names, review, mapping in [
        ('test/main.test',
         ['tests/PumaDB.SqliteParityTests/Cases/M19ReopenedScheduleTests.cs',
          'tests/PumaDB.SqliteParityTests/Cases/M19BuiltinApiAdapterTests.cs'],
         [p['managedTest'] for r in mappings if r['path']=='test/main.test'
          for c in r['cases'] for p in c['parameters']] +
         [f'CorruptFileOpenHasExplicitEagerAndDeferredValidation("{mode}")' for mode in ('Normal','Full')],
         'Reviewed all 481 lines. The earlier complete SQL/API owner retains all 93 completeness, binding, tokenizer, numeric and quoting assertions, including repeated identities. The remaining main-2.0 storage assertion creates the exact four bytes hi! plus newline: the two explicit corruption owners check unchanged bytes and diagnostic, native successful open followed by NOTADB at first SQL, and managed eager-open NOTADB. The version banner is unasserted product identity, not missing SQL coverage. No fault or process tail remains.',
         [dict(owner=r['owner'], recordSha256=canonical(r)) for r in mappings if r['path']=='test/main.test']),
        ('test/lookaside.test',
         ['tests/PumaDB.SqliteParityTests/Cases/M19LookasideBoundaryTests.cs'],
         ['OriginalNativeLookasideConfigurationAndStatusSourceCompletes'] +
         [f'InvalidStatusAndConfigurationVerbsHaveExplicitTypedApiRejections({reset})' for reset in ('False','True')],
         'Reviewed all 157 lines and test_malloc.c sqlite3_config_error. An allocation-free native recorder executes all 20 original assertions. The retained 1.1/3.1 invalid per-connection verbs check native ERROR and zero status output, managed ArgumentOutOfRangeException with exact parameter names, unchanged valid status and continued SQL use, with both reset flags. Preserve both original DDL statements. All arena sizes, allocation hit/miss/peak counts, flush/reconfiguration BUSY and negative arena arguments (1.2-2.6), and the global shutdown/configure verb (4.1), are native allocator/global ABI contracts absent from the managed API. Their native success is not managed allocator coverage.',
         [])]:
        original = ROOT/'vendor/sqlite/source'/path
        assert len(names) == len(set(names)) == (188 if path=='test/main.test' else 3)
        assert set(names) <= passed, path
        records.append(dict(path=path, sourceSha256=sha(original),
            reviewedSpan=dict(startLine=1,endLine=len(original.read_bytes().splitlines()),sha256=sha(original)),
            disposition='reconciled-complete-api-storage-owner', review=review,
            owners=[dict(path=owner,sha256=sha(ROOT/owner)) for owner in owners], mappings=mapping,
            namedPolicyCases=len(names), passingAssertionsAdded=0,
            validation=dict(path=trx.relative_to(ROOT).as_posix(),sha256=sha(trx),names=names)))
    return records


def column_allocation_review():
    path = 'test/malloc4.test'
    source = ROOT/'vendor/sqlite/source'/path
    trx = ROOT/'artifacts/m19-storage/tests-844/parity.trx'
    names = ['NativeColumnAllocationScheduleRetainsEveryPositionAndAccessor(False)',
             'NativeColumnAllocationScheduleRetainsEveryPositionAndAccessor(True)'] + [
        f'OwnedColumnMetadataAndTextSurviveAlternatingPublicConversions({mode})' for mode in ('Normal', 'Full')]
    assert set(names) <= passing_tests(trx)
    owner = 'tests/PumaDB.SqliteParityTests/Cases/M19ColumnAllocationBoundaryTests.cs'
    return dict(path=path, sourceSha256=sha(source),
        reviewedSpan=dict(startLine=1, endLine=len(source.read_bytes().splitlines()), sha256=sha(source)),
        disposition='reconciled-complete-column-api-owner',
        review='All 194 lines reviewed. The unchanged native original retains all fourteen accessor stages and its actual terminal iteration, including name8/name16/name8, text8/text16/text8, all three numeric conversions, final step and finalize. In this build lookaside satisfies those conversions, so the original terminates at position zero without reaching a heap fault. A separately labelled native supplement disables lookaside before any SQL statement is cached, checks configuration success and requires multiple complete consecutive fault positions through terminal success. Disabling lookaside after cached DDL returns BUSY and cannot establish that coverage; failed receipts 837/838 are retained. Both managed durability owners keep the exact long name/type/value and complete successful public conversion sequence, additionally proving owned names/text survive finalization. Native NULL pointers on allocation failure, encoding buffers and sqlite3_malloc fault counts have no CLR allocator-hook or pointer ABI counterpart; no managed heap-injection coverage is claimed.',
        owner=owner, ownerSha256=sha(ROOT/owner), nativeOriginalAssertions=14,
        namedPolicyCases=4, passingAssertionsAdded=0,
        validation=dict(path=trx.relative_to(ROOT).as_posix(), sha256=sha(trx), names=names))


def reviewed_capi_storage(mappings):
    trx = ROOT/'artifacts/m19-storage/tests-855/parity.trx'
    passed = passing_tests(trx)
    owner = 'tests/PumaDB.SqliteParityTests/Cases/M19CapiStorageTests.cs'
    shared = sorted(n for n in passed if n.startswith((
        'FileFormatAndNullCatalogRowsHaveExplicitOpenAndQueryErrors(',
        'CatalogResourceFailuresPreserveOwnedErrorTextAndRecover(')))
    assert len(shared) == 10
    records = []
    for name, retained, native, faults in [('capi3', 234, 248, 6), ('capi3c', 278, 290, 3)]:
        path = 'test/' + name + '.test'
        source = ROOT/'vendor/sqlite/source'/path
        mapping, = [r for r in mappings if r['path'] == path]
        names = [p['managedTest'] for c in mapping['cases'] for p in c['parameters']]
        assert len(names) == 2 * retained
        names += [f'CompleteNativeApiSourceRetainsCorruptionAndAllocatorDiagnostics("{name}.test",{native},{faults})'] + shared
        assert set(names) <= passed
        records.append(dict(path=path, sourceSha256=sha(source),
            reviewedSpan=dict(startLine=1, endLine=len(source.read_bytes().splitlines()), sha256=sha(source)),
            disposition='reconciled-complete-api-storage-owner',
            review='Complete source re-review joins the earlier binding, stepping, reset/finalize, metadata, encoding, ownership and error schedules with every storage/fault tail. An allocation-free recorder now runs the unchanged native original, including all seven schema-format/corruption assertions and every original malloc diagnostic observation. Both managed policies retain format 5 and both NULL catalog variants on real disk images: native lazy query errors and managed eager format rejection are explicit, and no input bytes may change. Both catalog SELECT forms enumerate actual memory-resource failures through terminal success, retain owned error text across subsequent calls and verify integrity and zero leaked handles. Raw sqlite3_malloc positions and UTF-16 error pointers have no CLR allocator/pointer ABI counterpart. Native deprecated prepare behavior remains separately checked; owned equivalents use the current automatic-reprepare API. The older failed-open adapter is corrected to check the canonical CANTOPEN message and actual ENOENT separately; its failed replay 853 is preserved. Ten supplemental managed cases jointly cover the identical tails in both sources and receive named-case credit only once.',
            mapping=dict(ledger='manual-equivalents', recordSha256=canonical(mapping)),
            owners=[dict(path=p,sha256=sha(ROOT/p)) for p in (mapping['owner'], owner)],
            nativeOriginalAssertions=native, namedPolicyCases=len(names) - (10 if name == 'capi3c' else 0),
            sharedNamedCases=10 if name == 'capi3c' else 0, passingAssertionsAdded=0,
            validation=dict(path=trx.relative_to(ROOT).as_posix(), sha256=sha(trx), names=names)))
    return records


def reviewed_format_and_savepoint(mappings):
    trx = ROOT/'artifacts/m19-storage/tests-851/parity.trx'
    passed = passing_tests(trx)
    supplemental = ROOT/'artifacts/m19-storage/tests-850/parity.trx'
    extra = passing_tests(supplemental)
    assert len(extra) == 12 and all(n.startswith('OriginalLongFormatPreservesCapacityFailureResetAndOwnership(') for n in extra)
    records = []
    for path, count, review in [
        ('test/printf.test', 1434,
         'Review all 3948 lines together with the complete earlier formatter owner. All 1434 ordinary formatting assertions, including the post-fault 3.54 J/j cases, retain both policy owners. The original native run keeps all 1438 assertions, including both repeat policies and every reached sqlite3_mprintf allocator position through success in the four printf-malloc observations. C malloc failure and a NULL output pointer have no owned CLR allocator/pointer ABI. The supplemental public API tests preserve the exact 360-A format, two integer ones and 5000-B argument (5362-byte result), twelve meaningful byte capacities, UTF-8 terminator/sentinel bounds, sticky TooBig state, reset, finish/disposal and independent returned-string ownership. These are explicit bounded-resource contracts, not fabricated CLR heap failure positions; no later formatting assertion is removed.'),
        ('test/savepoint.test', 115,
         'Review all 1058 lines and every earlier exact adaptation. Retain all 115 applicable assertions under both policies: nested/repeated names and autocommit, schema drop/recreate/rollback, incremental BLOB writes and held handles, all 1024 three-column random rows and ten-page cache, overflow growth/shrink/incremental vacuum, both authorization outcomes, every main/aux1/aux2 mutation and snapshot, FULL auto-vacuum table/index rollback, conflict rollback, both original multi-client permutations in section 16 with separate child processes and callback-interleaved writes, and the final t6 catalog reset. Sections 3/10 retain their SQL and observe actual public transaction states instead of native RESERVED lock strings; 5.4 executes the original successful WAL branch. The native reference separately executes all 139 original assertions. Exactly 24 assertions in journal-OFF section 13 and rollback-reader-blocked commit sections 14/15 are excluded mode-specific contracts; no later ordinary savepoint, fault block or workload is hidden by that boundary.')]:
        mapping = next(row for row in mappings if row['path'] == path)
        assert mapping['retainedCount'] == count
        names = [p['managedTest'] for case in mapping['cases'] for p in case['parameters']]
        assert len(names) == 2*count and len(set(names)) == len(names) and set(names) <= passed
        original = ROOT/'vendor/sqlite/source'/path
        assert sha(original) == mapping['sourceSha256']
        owners = [mapping['owner']]
        validation = [dict(path=trx.relative_to(ROOT).as_posix(), sha256=sha(trx), names=names)]
        if path == 'test/printf.test':
            owners.append('tests/PumaDB.SqliteParityTests/Cases/M19FormattingResourceTests.cs')
            validation.append(dict(path=supplemental.relative_to(ROOT).as_posix(), sha256=sha(supplemental), names=sorted(extra)))
            names += sorted(extra)
        records.append(dict(path=path, sourceSha256=sha(original),
            reviewedSpan=dict(startLine=1, endLine=len(original.read_bytes().splitlines()), sha256=sha(original)),
            disposition='reconciled-complete-reviewed-owner', review=review,
            mapping=dict(ledger='manual-equivalents', recordSha256=canonical(mapping)),
            owners=[dict(path=owner, sha256=sha(ROOT/owner)) for owner in owners],
            namedPolicyCases=len(names), passingAssertionsAdded=0, validation=validation))
    return records


def reviewed_os_errors():
    source = ROOT/'vendor/sqlite/source/test/oserror.test'
    trx = ROOT/'artifacts/m19-storage/tests-878/parity.trx'
    names = ['CompleteNativeOsErrorSourceIncludesDescriptorExhaustionAndEveryLog']
    for mode in ('Normal', 'Full'):
        names.extend(f'{name}({mode})' for name in (
            'AllTwentyThousandOpenAttemptsOrTheActualOsLimitReleaseEveryOwner',
            'FailedPathOpensRetainCanonicalErrorsNativeErrnoAndNoHandles',
            'DirectoryAtOrphanWalPathFailsDeleteBeforePublishingAnEmptyHeader'))
    assert set(names) <= passing_tests(trx)
    owners = ('tests/PumaDB.SqliteParityTests/Cases/M19OsErrorTests.cs',
              'tests/PumaDB.SqliteParityTests/Worker/OsErrorOpenLoop.cs',
              'tools/m19/run_os_errors.py')
    return dict(path='test/oserror.test', sourceSha256=sha(source),
        reviewedSpan=dict(startLine=1, endLine=len(source.read_bytes().splitlines()), sha256=sha(source)),
        disposition='reconciled-complete-os-error-owner',
        review='Complete source review retains the unchanged Unix native original, all open/unlink diagnostics and real os_unix.c logging. ENABLE_MISUSE explicitly activates its original 20000-readonly-open loop in an isolated process; the actual descriptor limit or all 20000 successes and the conditional logger assertion are required. Both managed policies independently execute the same 20000-owner bound, with actual ENFILE/EMFILE, canonical CANTOPEN, zero leaked files/connections and successful catalog/integrity reopen. The owned API eagerly rejects an empty read-only database; this contract is checked before initializing its valid empty WAL catalog for the descriptor loop. The native empty-file original is unchanged. Owned-directory, absent-parent and nontraversable-parent paths retain real errno 21/2/13 separately from the public diagnostic, replacing the original external /root pathname with a private permission fixture. The WAL-as-directory case retains actual IOERR_DELETE, native errno, unchanged empty main file and successful retry after removing the obstruction. Native source-line logger text is an ABI-only control; immutable ErrorInfo owns the managed OS error. The new tests exposed File.Exists silently ignoring directories; one existence operation now admits them to the actual file-operation error, without publishing a header first.',
        owners=[dict(path=path, sha256=sha(ROOT/path)) for path in owners],
        namedPolicyCases=len(names), passingAssertionsAdded=0,
        validation=dict(path=trx.relative_to(ROOT).as_posix(), sha256=sha(trx), names=names))


def reviewed_expert(mappings):
    path = 'ext/expert/expert1.test'
    source = ROOT/'vendor/sqlite/source'/path
    mapping, = [row for row in mappings if row['path'] == path]
    assert mapping['retainedCount'] == 11
    trx = ROOT/'artifacts/m19-storage/tests-899/parity.trx'
    names = [p['managedTest'] for case in mapping['cases'] for p in case['parameters']]
    names += [f'ExpertMissingCollationRetainsExactCatalogTenRowsAndReopen("{mode}")' for mode in ('Normal', 'Full')]
    assert set(names) == passing_tests(trx)
    return dict(path=path, sourceSha256=sha(source),
        reviewedSpan=dict(startLine=1, endLine=len(source.read_bytes().splitlines()), sha256=sha(source)),
        disposition='reconciled-complete-mixed-source-owner',
        review='All 671 source lines reviewed. Eleven independent ordinary SQL assertions retain both policies: 5.0/5.3/5.4/5.5/6.0/7.0/7.2/7.3/7.6/8.0/9.0. Both complete 100-row populations, every STAT1 row, real tcl virtual-table callbacks/rows, generated-function index and exact malformed FTS shadow bytes/catalog entry remain. The missing-collation fixture retains all ten v0..v9/d0..d9 rows, writable catalog replacement and close/reopen. Two supplemental owners independently compare the exact catalog SQL, missing-collation diagnostic, full table scan, successful indexed lookup after registering that exact unusual collation name, and integrity with native SQLite. The four recommendation interfaces and do_candidates_test only return proposed index/plan/sample reports from the optional expert tool; their surrounding helper setup is not an independent SQL oracle. Native expert handles, CLI output, expert-only callbacks/errors in 7.5/8.1/9.1 and disabled if-0 proposals are explicitly excluded, without claiming optional-tool execution. Every independent engine assertion is retained and passed. Failed receipt 898 records an overly restrictive supplemental INDEXED BY query whose implicit BINARY collation did not match the deliberately altered index; the corrected query explicitly requests the original collation name.',
        mapping=dict(ledger='manual-equivalents', recordSha256=canonical(mapping)),
        owners=[dict(path=p, sha256=sha(ROOT/p)) for p in (mapping['owner'], 'tests/PumaDB.SqliteParityTests/Cases/M19ExpertStorageTests.cs')],
        namedPolicyCases=len(names), passingAssertionsAdded=0,
        validation=dict(path=trx.relative_to(ROOT).as_posix(), sha256=sha(trx), names=names))


def reviewed_crash_and_recovery():
    records = []
    for path, run, owner, helper, names, review in (
        ('test/writecrash.test', '912', 'M19WriteCrashTests', 'TclWriteCrash',
         [f'EveryOriginalWriteCrashPositionPreservesLiveAndReopenedIntegrity("{mode}","{engine}")'
          for mode, engine in [('original', 'native'), ('Normal', 'native'), ('Normal', 'puma'), ('Full', 'native'), ('Full', 'puma')]],
         'Reviewed every source line and test_devsym.c writecrashWrite. Unchanged native original reaches all 331 write positions including its terminal no-cut iteration (994 assertions). Both retained WAL controls execute all original setup SQL, 100 UNIQUE 900-byte BLOBs, every 899-byte update of the 33 divisible-by-three rowids, and both live-owner/reopen integrity assertions after every position. Native WAL reaches 166 positions/499 assertions per policy; managed NORMAL reaches 88/265 and FULL 89/268. These actual operation counts are independent, not forced equal: gathered writes differ from native calls. Each managed child records its distinct PID and exact real write boundary before exiting without cleanup; every cut is reached in order and exactly one terminal successful child follows. Both original journal and retained WAL controls run; actual Windows guard remains outside this Unix-only source. The aborted diagnostic 911 retained a callback signature error; 912 fixes it and fails fast on an unacknowledged child instead of repeating a broken loop.'),
        ('test/walsetlk_recover.test', '914', 'M19RecoveryTimeoutTests', 'TclRecoveryHold',
         ['NativeOriginalRecoveryTimeoutRetainsEveryTimingAndSleepAssertion'] +
         [f'AcknowledgedRecoveryReaderRetainsLockAcrossHalfSecondBusyTimeout({mode})' for mode in ('Normal', 'Full')],
         'Reviewed every source line. The unchanged native source executes all five assertions, including actual xSleep calls, its 500ms timeout and original 400ms..2s bound. Each managed policy preserves all three original rows in a real WAL, discards stale SHM only after terminating the seed owner, and starts a distinct process that pauses at the first actual WAL recovery read. Parent acknowledges the child and verifies its real exclusive recovery lock before and after a 500ms retry budget, requires canonical BUSY_RECOVERY and the original elapsed bound, then releases and joins the recovery owner. All six cells must survive in the child, managed reopen and independent native reopen. Eager managed admission receives the bounded public PagerOptions.BusyHandler before Open; native lazy admission receives db timeout before SELECT. IVfs has no xSleep method, so actual ordered callback attempts replace only that private count, never a synthetic syscall observation. The startup sleep is replaced by a real read-boundary acknowledgment; no scheduling guess receives coverage credit.'),
    ):
        source = ROOT/'vendor/sqlite/source'/path
        trx = ROOT/f'artifacts/m19-storage/tests-{run}/parity.trx'
        assert set(names) == passing_tests(trx)
        owners = (f'tests/PumaDB.SqliteParityTests/Cases/{owner}.cs',
                  f'tests/PumaDB.SqliteParityTests/Worker/{helper}.cs')
        records.append(dict(path=path, sourceSha256=sha(source),
            reviewedSpan=dict(startLine=1, endLine=len(source.read_bytes().splitlines()), sha256=sha(source)),
            disposition='reconciled-complete-process-owner', review=review,
            owners=[dict(path=p, sha256=sha(ROOT/p)) for p in owners], namedPolicyCases=len(names), passingAssertionsAdded=0,
            validation=dict(path=trx.relative_to(ROOT).as_posix(), sha256=sha(trx), names=names)))
    return records


def reviewed_shared_a():
    path = 'test/sharedA.test'
    source = ROOT/'vendor/sqlite/source'/path
    trx = ROOT/'artifacts/m19-storage/tests-973/parity.trx'
    names = ['OriginalNativeThreadSourceCompletes("sharedA.test",8)'] + [
        f'SharedARetainsCloseRollbackAndPreparedSchemaWriterLifetimes("{engine}","{mode}")'
        for engine in ('native','puma') for mode in ('Normal','Full')]
    assert set(names) <= passing_tests(trx)
    owner = 'tests/PumaDB.SqliteParityTests/Cases/M19TclThreadTests.cs'
    return dict(path=path, sourceSha256=sha(source),
        reviewedSpan=dict(startLine=1,endLine=len(source.read_bytes().splitlines()),sha256=sha(source)),
        disposition='reconciled-complete-concurrency-owner',
        review='All 198 lines reviewed. The unchanged native original executes all eight assertions, including the actual rollback-journal xRead callback, spawned thread and legacy SQLITE_SCHEMA result. Four retained WAL owners preserve the complete 64-row 100-byte fixture, index drop, peer close, doubled insert and rollback; the separate row-123 indexed read/close rollback; and both attached three-row B-trees. A statement is prepared on an actual dedicated peer thread before the owner creates its uncommitted index and inserts value! in the attachment. Explicit acknowledgments require real BUSY/reset before rollback and DONE after rollback, with distinct thread IDs, bounded joins, all original rows, the resulting peer index and independent persisted native integrity checks. Private WAL caches do not implement the native shared-schema mutex or legacy prepare ABI, so the before/after atomicity counterpart is explicitly distinct from the original internal rollback-window race.',
        owner=owner, ownerSha256=sha(ROOT/owner), namedPolicyCases=len(names),
        nativeOriginalAssertions=8, passingAssertionsAdded=0,
        validation=dict(path=trx.relative_to(ROOT).as_posix(),sha256=sha(trx),names=names))


def reviewed_backcompat():
    path = 'test/backcompat.test'
    source = ROOT/'vendor/sqlite/source'/path
    trx = ROOT/'artifacts/m19-storage/tests-931/parity.trx'
    names = [f'AllOriginalInteroperabilityWorkloadsRunInBothWriterDirections("{mode}","{engine}")'
             for mode in ('Normal', 'Full') for engine in ('native', 'puma')]
    assert set(names) == passing_tests(trx)
    mapping = STATE/'storage-backcompat.json'
    owners = ['tests/PumaDB.SqliteParityTests/Cases/M19BackcompatTests.cs',
              'tools/m19/backcompat_schedule.py']
    helpers = ['test/bc_common.tcl', 'test/lock_common.tcl', 'test/genesis.tcl']
    return dict(path=path, sourceSha256=sha(source),
        reviewedSpan=dict(startLine=1, endLine=len(source.read_bytes().splitlines()), sha256=sha(source)),
        disposition='reconciled-complete-interoperability-owner',
        review='Review all 524 source lines. All 142 original assertion occurrences, including repeated FTS query names, execute under each policy with native/native and PumaDB/native peers. Eight acknowledged distinct child processes per execution preserve both writer directions across table/index growth, committed and uncommitted WAL image transfer/recovery, FTS4 queries/offsets/optimization/incremental merges and all RTREE queries. Preserve the 48-row indexed growth fixture, all 2304 initial FTS documents and 900 fourteen-token inserts, all six Genesis copies and all 200 rectangles. No historical binary is available; current-native interchange is an explicit counterpart, never historical-version coverage. The original lexical 3.7.0 guard incorrectly omits the WAL block for 3.54.0; the counterpart uses version comparison and requires all eight WAL assertions. Both peers use production 1-GiB lock/reserved-page offsets: the unchanged Tcl tester relocates its lock page to 64 KiB, which caused the false corruption recorded in 920/923/924. Retained live/reopened native integrity passes after correcting the fixture, with no product format change. The managed 1-MiB object budget flushes twelve initial Genesis segments versus six native packed segments; exact dual counts preserve the ordinary budget and all alternating merge operations still produce the original completed level and pass both engines integrity checks. Receipt 930 preserves the physical-count mismatch; 931 passes all four complete owners.',
        owners=[dict(path=p, sha256=sha(ROOT/p)) for p in owners],
        helpers=[dict(path=p, sourceSha256=sha(ROOT/'vendor/sqlite/source'/p)) for p in helpers],
        mapping=dict(path=mapping.relative_to(ROOT).as_posix(), sha256=sha(mapping)),
        namedPolicyCases=4, passingAssertionsAdded=0,
        validation=dict(path=trx.relative_to(ROOT).as_posix(), sha256=sha(trx), names=names))


def reviewed_optional_vfs(mappings):
    trx = ROOT/'artifacts/m19-storage/tests-983/parity.trx'
    passed = passing_tests(trx)
    faults = json.loads((STATE/'storage-resource-faults.json').read_text())['files']
    records = []
    for stem, review in (
        ('quota', 'Review all 532 lines. The four independent prefix SQL assertions retain all four live connections and both files. Other prefix observations depend on the optional quota registry, limits, callbacks, group accounting, glob patterns and arbitrary non-database files. The newly admitted fault owner retains all open/delete resource schedules 5.1/5.2/5.3, the FULL-auto-vacuum 1200-byte BLOB preparation and real directory-open failure 5.4.1. Only 5.5/5.6 fault the optional registry itself. The complete unchanged native source passes 1263 checks, including its actual quota failures; managed resource positions are independent. No ordinary engine or fault tail remains unowned.'),
        ('multiplex', 'Review all 615 lines. The earlier ordinary prefix retains every independent SQL assertion, all five original selector iterations and nineteen sizes 151..7693, their rounded 65536-byte BLOBs, both peers and all four multi-file connections. Native chunk controls, enabled/filecount/chunksize PRAGMAs, physical chunk extents and registry lifetimes remain optional VFS contracts. The newly admitted tail retains all three open/delete resource schedules, the 1200-byte FULL-auto-vacuum BLOB, directory-open failure, both original 65536-byte VACUUM payloads and successful VACUUM. Only fault 5.5 targets optional registry initialization. The unchanged native source passes all 1860 checks. No optional multiplex implementation or rollback-mode execution is claimed by the ordinary WAL counterparts.')):
        path = f'test/{stem}.test'
        source = ROOT/'vendor/sqlite/source'/path
        mapping, = [r for r in mappings if r['path'] == path]
        fault, = [r for r in faults if r['path'] == path]
        names = [p['managedTest'] for c in mapping['cases'] for p in c['parameters']]
        fault_names = [f'M19StorageResourceFault[{path}:{mode}]' for mode in ('Normal', 'Full')]
        assert len(names) == len(set(names)) and set(names + fault_names) <= passed
        owners = [mapping['owner'], fault['owner'], 'tools/m19/optional_vfs_storage.py']
        records.append(dict(path=path, sourceSha256=sha(source),
            reviewedSpan=dict(startLine=1,endLine=len(source.read_bytes().splitlines()),sha256=sha(source)),
            disposition='reconciled-complete-optional-vfs-owner', review=review,
            mappings=[dict(ledger='manual-equivalents',recordSha256=canonical(mapping)),
                      dict(ledger='storage-resource-faults',recordSha256=canonical(fault))],
            owners=[dict(path=p,sha256=sha(ROOT/p)) for p in owners],
            namedPolicyCases=len(names), sharedNamedCases=2, passingAssertionsAdded=0,
            validation=dict(path=trx.relative_to(ROOT).as_posix(),sha256=sha(trx),names=names+fault_names)))
    return records


def reconcile(trx):
    passed = passing_tests(trx)
    all_mappings = json.loads((STATE/'manual-equivalents.json').read_text())['files']
    mappings = {row['path']: row for row in all_mappings}
    records = []
    for name, review in REVIEWS.items():
        path = 'test/' + name + '.test'
        original = ROOT/'vendor/sqlite/source'/path
        mapping = mappings[path]
        assert sha(original) == mapping['sourceSha256']
        names = [parameter['managedTest'] for case in mapping['cases'] for parameter in case['parameters']]
        assert len(names) == len(set(names)) == mapping['retainedCount'] * 2
        assert set(names) <= passed, 'Missing source-policy validation: ' + path
        records.append(dict(path=path, sourceSha256=sha(original),
            reviewedSpan=dict(startLine=1, endLine=len(original.read_bytes().splitlines()), sha256=sha(original)),
            disposition='reconciled-earlier-complete-owner', review=review,
            mapping=dict(ledger='manual-equivalents', recordSha256=canonical(mapping)),
            owner=mapping['owner'], ownerSha256=sha(ROOT/mapping['owner']),
            namedPolicyCases=len(names), passingAssertionsAdded=0))
    path = 'test/c/snprintf1.c'
    source = ROOT/'vendor/sqlite/source'/path
    names = {f'OriginalSnprintfFloatingBufferCapacitiesPreserveTheGoldenAndBounds({capacity})' for capacity in (16,17)}
    assert names <= passed
    owner = 'tests/PumaDB.SqliteParityTests/Cases/M19SnprintfTests.cs'
    records.append(dict(path=path, sourceSha256=sha(source),
        reviewedSpan=dict(startLine=1,endLine=18,sha256=sha(source)),
        disposition='reconciled-earlier-complete-owner',
        review='Complete unchanged native C executable and both public formatting calls with capacities 17/16; managed 32-byte storage additionally checks every trailing sentinel. No C pointer alias identity is claimed.',
        owner=owner, ownerSha256=sha(ROOT/owner), namedPolicyCases=2, passingAssertionsAdded=0))
    thread_trx = ROOT/'artifacts/m19-storage/tests-665/parity.trx'
    observer_failure = 'OriginalNativeThreadSourceCompletes("thread001.test",51)'
    thread_passed = passing_tests(thread_trx, [observer_failure])
    native_thread_trx = ROOT/'artifacts/m19-storage/tests-674/parity.trx'
    native_thread_passed = passing_tests(native_thread_trx)
    for name, count, method, review in [
        ('thread001', 51, 'Thread001RetainsAllThreeTenThreadDigestWorkloads',
         'All three ten-worker, hundred-insertion digest chains and 1001-row final tables remain. The first group serializes actual shared-handle use on dedicated threads; the other two use independent WAL handles. Actual eager-open/SQL BUSY errors retry at the original 200 ms cadence with bounded deadlines, never accepting arbitrary errors. Native original separately retains shared cache and raw cross-thread handles.'),
        ('thread002', 14, 'Thread002RetainsTenWorkersSixAttachmentOrdersAndEveryMutation',
         'All ten workers, six attachment orders and hundred iterations retain three INSERT/SELECT-sum mutations and all CREATE/DROP operations per iteration, with the exact 1001-row final population in each database. Only actual BUSY/SCHEMA retries are allowed; eager-open and ATTACH contention have bounded retries. Original native separately retains shared-cache mutex ownership.'),
        ('thread003', 9, 'Thread003RetainsBoth5000RowImagesAndAllThirtySecondPhases',
         'Retain both 5000-row images with two 200-byte columns and composite indexes at 1024-byte pages, exceeding 2000 KiB. Each of the three original phases runs thirty seconds on actual concurrent threads. Preserve the contradictory UPDATE predicate, which intentionally changes zero rows; managed per-connection reclamation replaces optional native global cache reclamation. Original native separately checks that native mechanism.'),
        ('thread3', 3, 'Thread3RetainsAll250ReturningWriterAndReaderPairs',
         'Complete 250 reader/writer pairs, each on two distinct dedicated live threads with acknowledged starts; retain the 100 ms writer timeout, every INSERT RETURNING value, final 250 rows and payload. Only actual BUSY results may retry. The original DELETE selector becomes WAL. Native original separately retains its dynamic busy-count assertion. Fresh SQLite checks the persisted image.'),
        ('thread004', 2, 'Thread004RetainsTwentySecondsOfChurnAndColumnMetadata',
         'Retain the full 20-second open/close worker and held-connection metadata worker, actual concurrent dedicated threads, all metadata fields and zero errors. Private WAL caches do not claim native shared-cache invalidation. The separate unchanged native source retains that original mechanism. Fresh SQLite checks the persisted image.'),
        ('thread005', 502, 'Thread005Retains498OpenRacesAndAttachedTransactionVisibility',
         'Retain all 498 simultaneous two-thread open races and connection ownership transfers, then five seconds of real attached transaction/read concurrency. Both rows and both non-NULL values remain checked during DELETE/INSERT/UPDATE cycles. Private WAL snapshot behavior is distinct from native shared-cache LOCKED. The unchanged native source checks all 502 parent assertions through a thread-safe direct recorder.')]:
        names = [f'{method}("{engine}","{mode}")' for engine in ('native','puma') for mode in ('Normal','Full')]
        assert set(names) <= thread_passed, 'Incomplete thread workload validation: ' + name
        native_name = f'OriginalNativeThreadSourceCompletes("{name}.test",{count})'
        assert native_name in native_thread_passed
        path = 'test/' + name + '.test'; source = ROOT/'vendor/sqlite/source'/path
        owner = 'tests/PumaDB.SqliteParityTests/Cases/M19TclThreadTests.cs'
        records.append(dict(path=path, sourceSha256=sha(source),
            reviewedSpan=dict(startLine=1,endLine=len(source.read_bytes().splitlines()),sha256=sha(source)),
            disposition='reconciled-complete-concurrency-owner', review=review,
            owner=owner, ownerSha256=sha(ROOT/owner), namedPolicyCases=4,
            nativeOriginalAssertions=count, nativeOriginalOwners=1, passingAssertionsAdded=0,
            validation=[dict(path=thread_trx.relative_to(ROOT).as_posix(),sha256=sha(thread_trx),names=names,
                unrelatedFailureRetained=observer_failure),
                dict(path=native_thread_trx.relative_to(ROOT).as_posix(),sha256=sha(native_thread_trx),names=[native_name])]))
    for name, review in [
        ('wal_common.tcl', 'Complete 129-line review: checksum/endian, WAL-header and two-copy shared-memory-header helpers only; no standalone assertion or invoked SQL fixture. Definition and source hashes are pinned here. Each consumer retains its own execution obligations; this does not claim every helper branch has run.'),
        ('lock_common.tcl', 'Complete 207-line review: multi-client fixture, acknowledged child-pipe protocols, nonblocking completion and child main-loop definitions only. The top-level assignment initializes a helper flag, not a database fixture. Complete consumers retain their separate process and assertion owners; this helper record adds no execution credit.')]:
        path = 'test/' + name; source = ROOT/'vendor/sqlite/source'/path
        # A helper is not an excluded or passing test source. Pin its complete
        # definition and the actual consumers without closing those consumers.
        consumers = []
        for original in sorted((ROOT/'vendor/sqlite/source/test').glob('*.test')):
            if ('source $testdir/' + name) in original.read_text():
                consumers.append(dict(path=original.relative_to(ROOT/'vendor/sqlite/source').as_posix(),sha256=sha(original)))
        assert consumers
        records.append(dict(path=path, sourceSha256=sha(source),
            reviewedSpan=dict(startLine=1,endLine=len(source.read_bytes().splitlines()),sha256=sha(source)),
            disposition='reviewed-helper-definitions', review=review, consumers=consumers,
            namedPolicyCases=0, passingAssertionsAdded=0))
    records.extend(mixed_storage_reviews(all_mappings))
    records.extend(storage_api_reviews(all_mappings))
    records.append(column_allocation_review())
    records.extend(reviewed_capi_storage(all_mappings))
    records.extend(reviewed_format_and_savepoint(all_mappings))
    records.append(reviewed_os_errors())
    records.append(reviewed_expert(all_mappings))
    records.extend(reviewed_crash_and_recovery())
    records.append(reviewed_backcompat())
    records.append(reviewed_shared_a())
    records.extend(reviewed_optional_vfs(all_mappings))
    records.extend(image_records(passing_tests, canonical))
    records.append(reset_record(passing_tests, canonical))
    records.append(savepoint_record(passing_tests))
    records.append(prefix_record(passing_tests))
    records.extend(process_records(thread_trx, thread_passed, passing_tests))
    records.extend(legacy_thread_records(passing_tests))
    records.append(walthread_record(passing_tests))
    return dict(schemaVersion=1, milestone='M19.10', files=records,
        validation=dict(path=trx.relative_to(ROOT).as_posix(), sha256=sha(trx),
            reconciledNamedCases=sum(row['namedPolicyCases'] for row in records)),
        boundary='Explicit complete-source reviews only. Earlier owners and their named passing tests are reused, never counted as new assertions. All unlisted selected sources remain unresolved unless separately qualified.')


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--trx', type=Path)
    parser.add_argument('--check', action='store_true')
    args = parser.parse_args()
    path = STATE/'storage-reconciliation.json'
    if args.check:
        prior = json.loads(path.read_text())
        trx = ROOT/prior['validation']['path']
        assert sha(trx) == prior['validation']['sha256']
        assert reconcile(trx) == prior, 'Source/owner/mapping drift reopens storage reconciliation'
        result = prior
    else:
        assert args.trx
        result = reconcile((ROOT/args.trx).resolve())
        path.write_text(json.dumps(result, indent=2)+'\n')
    print(json.dumps(dict(reconciledSources=len(result['files']), **result['validation'])))


if __name__ == '__main__': main()
