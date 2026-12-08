"""Pin complete process/C-driver owners without duplicating helper assertions."""
import json
import re
import xml.etree.ElementTree as ET

from admission import ROOT, sha


def selected_names(trx, class_name, count):
    rows = ET.parse(trx).findall('.//{*}TestMethod')
    names = sorted(row.attrib['name'] for row in rows
                   if row.attrib['className'] == 'PumaDB.SqliteParityTests.' + class_name)
    assert len(names) == len(set(names)) == count, class_name
    return names


def native_control(folder, source, binary, logs):
    folder = ROOT/'artifacts/m19-storage'/folder
    path = folder/'report.json'
    report = json.loads(path.read_text())
    assert report.get('completed', report.get('complete', False))
    if 'exitCode' in report:
        assert report['exitCode'] == 0
    if 'runs' in report:
        assert report['runs'] and all(r['exitCode'] == 0 for r in report['runs'])
    sources = report.get('sourceHashes', report.get('sources', {}))
    if 'sourceSha256' in report:
        sources[source] = report['sourceSha256']
    if 'driverSha256' in report:
        sources['mptest/mptest.c'] = report['driverSha256']
    for run in report.get('runs', []):
        if 'sourceSha256' in run:
            sources[run['source']] = run['sourceSha256']
    assert source in sources
    for relative, digest in sources.items():
        assert sha(ROOT/'vendor/sqlite/source'/relative) == digest
    assert sha(ROOT/binary) == report['binarySha256']
    expected = ([report['logSha256']] if 'logSha256' in report else
                [r['logSha256'] for r in report['runs']])
    actual = [sha(folder/log) for log in logs]
    assert sorted(actual) == sorted(expected)
    return dict(path=path.relative_to(ROOT).as_posix(), sha256=sha(path),
                binary=dict(path=binary, sha256=report['binarySha256']),
                logs=[dict(path=(folder/log).relative_to(ROOT).as_posix(),sha256=sha(folder/log)) for log in logs])


def process_records(trx, passed, passing_tests):
    records = []

    def add(path, owner_files, names, review, controls=(), source_trx=trx, count=None):
        source = ROOT/'vendor/sqlite/source'/path
        assert set(names) <= (passed if source_trx == trx else passing_tests(source_trx))
        records.append(dict(path=path, sourceSha256=sha(source),
            reviewedSpan=dict(startLine=1,endLine=len(source.read_bytes().splitlines()),sha256=sha(source)),
            disposition='reconciled-complete-process-owner', review=review,
            owners=[dict(path=owner,sha256=sha(ROOT/owner)) for owner in owner_files],
            namedPolicyCases=len(names) if count is None else count, passingAssertionsAdded=0,
            nativeControls=list(controls),
            validation=dict(path=source_trx.relative_to(ROOT).as_posix(),sha256=sha(source_trx),names=names)))

    prefix = 'tests/PumaDB.SqliteParityTests/Cases/'
    names = selected_names(trx, 'M19WalThreadTests', 60)
    owner_files = [prefix+name+'.cs' for name in ('M19WalThreadTests','M19ThreadMoreOperations',
        'M19StorageThreadOperations','M19ThreadStressOperations')]
    controls = []
    for run in ('132','147','171'):
        folder = 'native-thread3-'+run
        controls.append(native_control(folder, 'test/threadtest3.c',
            'artifacts/m19-storage/'+folder+'/threadtest3', ['run.log']))
    all_executed = []
    for control in controls:
        text = (ROOT/control['logs'][0]['path']).read_text()
        executed = re.findall(r'Running (\w+) for \d+ seconds', text)
        assert re.search(r'\b0 errors out of '+str(len(executed))+r' tests\b', text)
        all_executed += executed
    original = (ROOT/'vendor/sqlite/source/test/threadtest3.c').read_text()
    schedules = re.findall(r'\{\s*\w+,\s*"(\w+)",\s*\d+\s*\}', original)
    assert sorted(all_executed) == sorted(schedules), 'Missing original C-driver schedule'
    add('test/threadtest3.c', owner_files, names,
        'Complete C driver and all six included tt3 helpers. All fifteen original schedules retain worker counts, full data populations and 10/20/60-second durations. Private WAL caches and NORMAL/FULL replace shared-cache/synchronous-OFF controls; the unchanged native controls independently execute every driver entry. Checkpoint starvation, hash recovery, digest readers, all sixteen dynamic triggers, schema/index churn, 10000-row CGT, nested WITHOUT ROWID reads, rollback, concurrent VACUUM and all fourteen retained stress2 roles remain. Only obsolete journal selectors and the optional allocator arena are outside the managed contract.', controls)
    for name in ('checkpoint','index','lookaside1','shared','stress','vacuum'):
        add('test/tt3_'+name+'.c', owner_files, names,
            'Complete included C workload reviewed and executed by the threadtest3 owner above. Its source hash is also checked by all three original native driver reports. Reuse those named tests without counting them again.', controls, count=0)

    folder='native-thread4-233'
    controls=[native_control(folder,'test/threadtest4.c','artifacts/m19-storage/'+folder+'/threadtest4',
        [f'{n}-{mode}/run.log' for n in (2,10) for mode in ('multithread','serialized')])]
    add('test/threadtest4.c',[prefix+'M19AttachedThreadTests.cs'],
        selected_names(trx,'M19AttachedThreadTests',8),
        'Both two- and ten-worker populations retain all six attachment orders, N-by-N rounds, 400 rows of 3000-byte payloads, rollback, VACUUM, early finalization of the unbounded join and alternating transactional deletes. Actual dedicated threads own independent WAL connections. Native controls separately retain both MULTITHREAD/SERIALIZED modes and shared caches, with zero errors.',controls)
    folder='native-thread5-213'
    controls=[native_control(folder,'test/threadtest5.c','artifacts/m19-storage/'+folder+'/threadtest5',['run.log'])]
    add('test/threadtest5.c',[prefix+'M19ThreadScheduleTests.cs'],
        selected_names(trx,'M19ThreadScheduleTests',8),
        'All hundred tasks, four dedicated threads and 10000 candidates retain both EXCEPT checks and the exact 1230-prime population, including the original treatment of one. Both engines explicitly wait for task 52 population before dependent deletes: the original separate CREATE/INSERT commits allow table visibility before data readiness, reproducible with native SQLite. Both retain the original two-second busy timeout per attempt and record plain-BUSY retries within a 120-second completion deadline, preserving every operation instead of dropping work when slower FULL storage exhausts an attempt. BUSY_SNAPSHOT and other errors are not retried by this fixture. File and shared-memory permutations run on both engines and both policies. Native memdb uses MEMORY; named managed MemoryVfs uses WAL, without any physical durability claim. The original default-memory C driver independently completes.',controls)

    mptest = selected_names(trx,'M19MultiProcessScheduleTests',16)
    controls=[native_control('native-mptest-216','mptest/mptest.c','artifacts/native/m19-mptest/mptest',
        ['config01/run.log','config02/run.log'])]
    for name in ('multiwrite01','crash01','config01','config02'):
        names=[n for n in mptest if f'("{name}.test",' in n]
        assert len(names)==4
        add('mptest/'+name+'.test',[prefix+'M19MultiProcessScheduleTests.cs'],names,
            'Complete source-interpreted schedule with six acknowledged OS processes, every original task/wait/match and 1/2/5-ms delay. Crash01 retains nine real cuts and config02 all seven workload/crash rounds. Config01 retains 8192/16384-byte geometry; config02 retains all six 512–16384-byte conversions through quiesced VACUUM INTO, complete catalog comparison and six-process reopen. Native config controls execute their full included multiwrite/crash sources. Only four rollback-mode selectors are excluded.',controls)
    for path in ('mptest/mptest.c','mptest/crash02.subtest'):
        add(path,[prefix+'M19MultiProcessScheduleTests.cs'],mptest,
            'Complete driver/subtest review. The owned interpreter preserves task dispatch, process acknowledgments, matches, waits, timeout bounds and ungraceful crashes; original native C configurations retain their interpreter implementation. All invocations belong to the four source owners above and add no duplicate assertion credit.',controls,count=0)

    folder='native-rollback-238'
    controls=[native_control(folder,'tool/rollback-test.c','artifacts/m19-storage/'+folder+'/rollback-test',
        [f'{encoding}-{i}.log' for encoding in ('utf8','utf16le','utf16be') for i in range(4)])]
    add('tool/rollback-test.c',[prefix+'M19WalCrashEncodingTests.cs'],
        selected_names(trx,'M19WalCrashEncodingTests',12),
        'Complete WAL new/check/crash/check workflow in UTF-8, UTF-16LE and UTF-16BE, all 1024 indexed alphabet rows, real spilled uncommitted frames and acknowledged process termination. Both engines reopen and check the complete original values and integrity. Native separately executes all twelve operations. The original misspelled pagesize PRAGMA is retained as actual observed geometry; rollback-journal crash selection remains excluded.',controls)

    names=selected_names(trx,'M19StorageFaultTests',38)
    assert set(names)=={f'M19StorageFault[mmap2:map-{i}:{mode}]' for mode in ('Normal','Full') for i in range(1,20)}
    native=['OriginalMmapSystemCallMatricesFinishEveryPosition']
    add('test/mmap2.test',[prefix+'M19StorageFaultTests.cs',prefix+'M19NativeStorageControlsTests.cs'],names+native,
        'Complete 64-row UNIQUE input, all six growth inserts and all positions 1–19 under each policy. Inject actual managed Map failures, require logged positional-read fallback and check full persisted native integrity. The unchanged native Tcl source independently executes all 152 mmap/mremap assertions; macOS mremap positions are explicit original no-hit results. Actual Linux mremap execution belongs to M19.14.',count=38)
    old=ROOT/'artifacts/m19-storage/tests-295/abandoned-writers-295.trx'
    names=selected_names(old,'M19WalAbandonedWriterTests',4)
    add('test/walcrash2.test',[prefix+'M19WalAbandonedWriterTests.cs'],names,
        'All 1023 acknowledged child cuts retain seven tables, all six inserts (actually 19 rows), at least eight real abandoned WAL entries at each cut, unchanged committed prefix and bounded reopen with both engines plus native integrity. Explicit cache flush preserves the WAL/hash exposure instead of silently testing only private undo. The unchanged original independently executes all 1025 assertions and exact 8/16-frame sizes. FULL padding is retained. These are actual process cuts, not power-loss simulation.',source_trx=old)
    return records


def legacy_thread_records(passing_tests):
    """The SQLite-2-era drivers need explicit, independently hashed adaptations."""
    from run_native_legacy_threads import modern_driver
    folder = ROOT/'artifacts/m19-storage/native-legacy-707'
    report_path = folder/'report.json'
    report = json.loads(report_path.read_text())
    assert report['completed'] and len(report['runs']) == 2
    assert sha(ROOT/'artifacts/native/enabled/libsqlite3.dylib') == report['nativeSha256']
    assert sha(folder/'sqlite.h') == report['compatibilityHeaderSha256']
    validation = ROOT/'artifacts/m19-storage/tests-710/parity.trx'
    passed = passing_tests(validation)
    assert len(passed) == 8
    owner = 'tests/PumaDB.SqliteParityTests/Cases/M19LegacyThreadTests.cs'
    records = []
    for number, method, review in (
        (1, 'Threadtest1RetainsTenWorkersAllQueriesAndFiveDatabasePairs',
         'All ten dedicated workers retain five database pairs, ten iterations each, 100 autocommit inserts, count and both real-valued AVG checks, fifty two-column point reads and DROP/close. All five persisted images receive independent native integrity checks. The native SQLite-2 header and frees are modernized, AVG text is 101.0/51.0 and all workers are joined. Receipt 706 retains a genuine native read BUSY failure with the original ~2.5-ms budget; receipt 707 uses the same callback with a bounded two-second allowance. Private WAL policy runs use a two-second busy timeout, observed BUSY retries and a 240-second overall deadline. No thread or data population is reduced.'),
        (2, 'Threadtest2RetainsAllFiftyThousandOpenInsertCloseAttempts',
         'All five dedicated workers execute 10000 complete open/INSERT/close attempts each, without retrying INSERT or imposing a busy timeout. Record actual success/BUSY counts, reject other errors, verify final rows equal successful attempts, all payloads, and independent persisted native integrity. Only actual eager-open/configuration BUSY is retried within the overall deadline. NORMAL/FULL replace original OFF; original native OFF control remains separate. Native pointer casts are width-safe. Its commented-out integrity callback is not counted as an original assertion.')
    ):
        path = f'test/threadtest{number}.c'
        source = ROOT/'vendor/sqlite/source'/path
        run = next(r for r in report['runs'] if r['source'] == path)
        assert run['completed'] and run['exitCode'] == 0 and sha(source) == run['sourceSha256']
        modern = folder/f'threadtest{number}.c'
        assert modern.read_text() == modern_driver(number, source.read_text())
        assert sha(modern) == run['modernSourceSha256']
        binary = folder/f'threadtest{number}'
        log = folder/f'run-{number}/run.log'
        assert sha(binary) == run['binarySha256'] and sha(log) == run['logSha256']
        names = [f'{method}("{engine}","{mode}")' for engine in ('native','puma') for mode in ('Normal','Full')]
        assert set(names) <= passed
        records.append(dict(path=path, sourceSha256=sha(source),
            reviewedSpan=dict(startLine=1,endLine=len(source.read_bytes().splitlines()),sha256=sha(source)),
            disposition='reconciled-complete-concurrency-owner', review=review,
            owner=owner, ownerSha256=sha(ROOT/owner), namedPolicyCases=4, passingAssertionsAdded=0,
            validation=dict(path=validation.relative_to(ROOT).as_posix(),sha256=sha(validation),names=names),
            nativeControl=dict(path=report_path.relative_to(ROOT).as_posix(),sha256=sha(report_path),
                binarySha256=sha(binary), logSha256=sha(log), modernSourceSha256=sha(modern))))
    return records
