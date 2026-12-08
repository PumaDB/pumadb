"""Fail-closed checks for original storage assertion ownership."""
import json
import hashlib
from pathlib import Path
import tempfile
import unittest

from audit_storage import audit, selection
from qualify_storage import assertions, power_loss_evidence, corruption_evidence, thread_evidence
from qualify_fts_faults import fault_blocks, fault_events
from storage_fault_sources import (modern_fault_source, storage_native_blocks, storage_fault_position,
    storage_regular_names, storage_cleanup_positions, storage_io_positions, storage_preparation_rows, checked_native_fault_source,
    storage_required_resources, check_temp_trigger_original)
from storage_corruption import corrupt_c
from backup_fault_schedule import backup_positions, native_backup_blocks
from reconcile_storage import passing_tests
from legacy_storage_faults import native_positions, cleanup_positions
from ioerr2_schedule import (native_positions as ioerr2_native, cleanup_positions as ioerr2_cleanup,
    ROLLBACK_BLOCKS as IOERR2_BLOCKS)
from syscall_schedule import open_evidence
from system_fault_schedule import evidence as system_evidence
from timed_lock_schedules import timed_writer_evidence
from incremental_storage_schedule import progress_evidence
from incremental_vacuum_layout import evidence as incremental_layout_evidence
from shared_fault_schedule import native_cleanup as shared_native_cleanup, cleanup_positions as shared_cleanup
from sql_detail_evidence import SqlDetails
from savepoint_crash_schedule import positions as savepoint_positions
from prefix_crash_schedule import positions as prefix_positions
from sector_crash_schedule import positions as sector_positions
from malloc_storage_schedule import native_cleanup as malloc_native_cleanup, cleanup_positions as malloc_cleanup
from malloc3_storage_schedule import SQL_PCS, TESTS, native_program as malloc3_program, cleanup_positions as malloc3_cleanup
from io_traffic_schedule import evidence as io_traffic_evidence
from pager_fault_schedule import evidence as pager_fault_evidence
from misc_storage_schedule import evidence as misc_storage_evidence, native_descriptor_names
from shared_full_schedule import evidence as shared_storage_evidence
from multi_crash_schedule import evidence as multi_crash_evidence


class StorageContracts(unittest.TestCase):
    def test_original_temp_trigger_control_retains_exact_host_outcomes(self):
        success = dict(complete=True, limit=None, exitCode=0, errors=0)
        posix = dict(success, exitCode=1, errors=2)
        failures = '! temptrigfault-3.x.1 expected: rows\n! temptrigfault-3.x.2 expected: rows\n'
        check_temp_trigger_original(success, '', True)
        check_temp_trigger_original(posix, failures, False)
        invalid = [
            (success, '', False), (posix, failures, True),
            (posix, failures.replace('3.x.2', '3.x.3'), False),
            (posix, '\n'.join(reversed(failures.splitlines())), False),
            (posix, failures.splitlines()[0], False),
            (posix, failures + '! unexpected expected: rows\n', False),
        ]
        for control, log, windows in ((success, '', True), (posix, failures, False)):
            for change in (dict(complete=False), dict(limit='timeout'), dict(exitCode=2),
                           dict(errors=control['errors'] + 1)):
                invalid.append((dict(control, **change), log, windows))
        for control, log, windows in invalid:
            with self.subTest(control=control, log=log, windows=windows):
                with self.assertRaises(AssertionError):
                    check_temp_trigger_original(control, log, windows)

    def test_corruption_contracts_reject_missing_protected_rows_and_ok_diagnostics(self):
        root = Path(__file__).resolve().parents[2]
        sources = [s for s in json.loads((root/'tests/PumaDB.SqliteParityTests/UpstreamM19/storage-schedules.json').read_text())['files']
            if s['path'] in ('test/corruptG.test', 'test/corruptN.test')]
        self.assertEqual(len(sources), 2)
        with tempfile.TemporaryDirectory() as folder:
            target = Path(folder)/'events.jsonl'
            for source in sources:
                for population in source['evidence']['populations']:
                    if not population['profile'].endswith('/puma'): continue
                    records = [json.loads(line) for line in (root/population['events']).read_text().splitlines()]
                    name = Path(source['path']).stem
                    corruption_evidence(root/population['events'], name, 'puma')
                    identity = 'corruptG-1.3' if name == 'corruptG' else 'corruptN-4.2'
                    invalid = []
                    changed = json.loads(json.dumps(records))
                    # Keep start/end metadata consistent so this tests the
                    # corruption contract, independently of protocol checking.
                    for record in changed:
                        if record['id'] == identity and record['kind'] in ('assertion-start', 'assertion-end'):
                            detail = json.loads(record['detail']); detail['expected'] = '0 ok'
                            record['detail'] = json.dumps(detail)
                    invalid.append(changed)
                    if name == 'corruptN':
                        invalid.append([r for r in records if r['kind'] != 'storage-corruption-protected-write'])
                        for detail in ('{1 1 2} {0 0 1}', '{1 1 2 2 2 3 3 3 4 4 5 6} {1 1 1}', '{1 1 2 2 2 3 3 3 4 4 5 6} {0 0 0}'):
                            changed = json.loads(json.dumps(records))
                            next(r for r in changed if r['kind'] == 'storage-corruption-protected-write')['detail'] = detail
                            invalid.append(changed)
                    for changed in invalid:
                        for sequence, record in enumerate(changed, 1): record['sequence'] = sequence
                        target.write_text(''.join(json.dumps(r)+'\n' for r in changed))
                        with self.assertRaises(AssertionError): corruption_evidence(target, name, 'puma')

    def test_windows_qualification_rejects_missing_or_extra_original_host_cases(self):
        from storage_host import guarded, verify_population
        root=Path(__file__).resolve().parents[2]
        ledger=json.loads((root/'tests/PumaDB.SqliteParityTests/UpstreamM19/storage-schedules.json').read_text())
        counts={'trans':76,'avtrans':76,'crash8':18,'exclusive':7,'lock':1,'nockpt':6,
            'shared6':7,'wal2':48,'pager1':508,'io':0,'rollback':0}
        for name,count in counts.items():
            owner=next(o for o in ledger['files'] if o['path']==f'test/{name}.test')
            cases={(c['id'],c['occurrence']):{} for c in owner['cases']}
            selected={k:v for k,v in cases.items() if not guarded(owner['path'],k[0],'Normal/native')}
            self.assertEqual(len(cases)-len(selected),count)
            verify_population(owner,selected,'Normal/native')
            missing=dict(selected);missing.pop(next(iter(missing)))
            with self.assertRaises(AssertionError):verify_population(owner,missing,'Normal/native')
            with self.assertRaises(AssertionError):verify_population(owner,dict(selected,unexpected={}), 'Normal/native')
        owner=next(o for o in ledger['files'] if o['path']=='test/pragma.test')
        original={(c['id'],c['occurrence']):{} for c in owner['cases']+owner['excluded']}
        with self.assertRaises(AssertionError):verify_population(owner,original,'original/native')
        original.update({(f'pragma-20.{i}',1):{} for i in range(1,9)})
        verify_population(owner,original,'original/native')

    def test_windows_optional_vfs_guard_cannot_remove_modern_sql_owners(self):
        from storage_host import verify_population
        root = Path(__file__).resolve().parents[2]
        ledger = json.loads((root/'tests/PumaDB.SqliteParityTests/UpstreamM19/storage-schedules.json').read_text())
        for name, count in (('lock5', 30), ('thread1', 23), ('thread2', 17), ('unixexcl', 26), ('wal64k', 5)):
            owner = next(row for row in ledger['files'] if row['path'] == f'test/{name}.test')
            # Native helper guards cannot remove a managed SQL/thread owner.
            verify_population(owner, {}, 'original/native')
            cases = {(row['id'], row['occurrence']): {} for row in owner['cases']}
            self.assertEqual(len(cases), count)
            with self.assertRaises(AssertionError):
                verify_population(owner, cases, 'original/native')
            for profile in ('Normal/native', 'Full/native', 'Normal/puma', 'Full/puma'):
                empty = (name.startswith('thread') or name == 'wal64k') and profile.endswith('/native')
                verify_population(owner, {} if empty else cases, profile)
                with self.assertRaises(AssertionError):
                    verify_population(owner, cases if empty else {}, profile)
                if not empty:
                    for missing in cases:
                        with self.assertRaises(AssertionError):
                            verify_population(owner, {key: value for key, value in cases.items() if key != missing}, profile)

    def test_linux_optional_flock_guard_preserves_every_portable_wal_owner(self):
        from storage_host import verify_linux_locking_population
        root = Path(__file__).resolve().parents[2]
        ledger = json.loads((root/'tests/PumaDB.SqliteParityTests/UpstreamM19/storage-schedules.json').read_text())
        owner = next(row for row in ledger['files'] if row['path'] == 'test/lock5.test')
        for profile in ('original/native', 'Normal/native', 'Full/native', 'Normal/puma', 'Full/puma'):
            rows = owner['cases'] + (owner['excluded'] if profile == 'original/native' else [])
            population = {(row['id'], row['occurrence']): {} for row in rows
                if profile != 'original/native' or not row['id'].startswith('lock5-flock.')}
            self.assertEqual(len(population), 23 if profile == 'original/native' else 30)
            verify_linux_locking_population(owner, population, profile)
            for missing in population:
                with self.assertRaises(AssertionError):
                    verify_linux_locking_population(owner, {key: value for key, value in population.items() if key != missing}, profile)
            for extra in (('lock5-flock.99', 1), ('lock5-flock.10', 3)):
                with self.assertRaises(AssertionError):
                    verify_linux_locking_population(owner, population | {extra: {}}, profile)
        with self.assertRaises(AssertionError):
            verify_linux_locking_population(owner, {}, 'original/native')

    def test_windows_observation_adjustments_preserve_commands_and_reject_other_goldens(self):
        from storage_host import verify_observation
        command='  puts $fd x\n'
        golden=dict(commandSha256=hashlib.sha256(command.encode()).hexdigest(),expected='0')
        actual=dict(command='  fconfigure $fd -translation lf\n'+command,expected='0')
        verify_observation('test/exclusive.test','exclusive-6.4','Normal/puma',actual,golden)
        for changed in (dict(actual,command=command),dict(actual,expected='1'),dict(actual,command=actual['command']+' ')):
            with self.assertRaises(AssertionError):verify_observation('test/exclusive.test','exclusive-6.4','Normal/puma',changed,golden)
        with self.assertRaises(AssertionError):verify_observation('test/exclusive.test','exclusive-6.5','Normal/puma',actual,golden)
        # Only the native Windows mapping counters have host-specific values.
        # Reject changed SQL, leaked counter overrides and arbitrary counts.
        for case in (1,2,4,5):
            for client in (1,2):
                identity=f'mmap1-1.{case}.{client}.5'
                canonical='9' if case in (1,4) else '155'
                windows='13' if case in (1,4) else '154'
                command=' nRead db '
                golden=dict(commandSha256=hashlib.sha256(command.encode()).hexdigest(),expected=canonical)
                for profile in ('Normal/native','Full/native'):
                    actual=dict(command=command,expected=windows)
                    verify_observation('test/mmap1.test',identity,profile,actual,golden)
                    for changed in (dict(actual,expected=canonical),dict(actual,expected='999'),dict(actual,command=command+' ')):
                        with self.assertRaises(AssertionError):verify_observation('test/mmap1.test',identity,profile,changed,golden)
                for profile in ('original/native','Normal/puma','Full/puma'):
                    actual=dict(command=command,expected=canonical)
                    verify_observation('test/mmap1.test',identity,profile,actual,golden)
                    with self.assertRaises(AssertionError):verify_observation('test/mmap1.test',identity,profile,dict(actual,expected=windows),golden)

    def test_storage_tcl_environment_requires_the_complete_original_host_golden(self):
        from storage_host import verify_observation
        command = "SELECT name, value FROM vars WHERE name MATCH 'tcl_*' ORDER BY name"
        canonical = dict(commandSha256=hashlib.sha256(command.encode()).hexdigest(), expected='historic host')
        original = dict(command=command, expected='tcl_patchLevel 8.6.15 tcl_precision 15 tcl_version 8.6')
        for profile in ('original/native', 'Normal/native', 'Full/native', 'Normal/puma', 'Full/puma'):
            verify_observation('test/vtab2.test', 'vtab2-2.3', profile, original, canonical, original=original)
            for changed in (dict(original, expected=original['expected']+' '), dict(original, command=command+' '),
                            dict(original, expected='tcl_patchLevel 8.5.9 tcl_precision 15 tcl_version 8.5')):
                with self.assertRaises(AssertionError):
                    verify_observation('test/vtab2.test', 'vtab2-2.3', profile, changed, canonical, original=original)
            with self.assertRaises(AssertionError):
                verify_observation('test/vtab2.test', 'vtab2-2.3', profile, original, canonical)
        for missing in ('tcl_patchLevel ', 'tcl_version '):
            changed = dict(original, expected=original['expected'].replace(missing, ''))
            with self.assertRaises(AssertionError):
                verify_observation('test/vtab2.test', 'vtab2-2.3', 'Normal/puma', changed, canonical, original=changed)

    def test_guarded_native_source_still_requires_a_successful_terminal(self):
        with tempfile.TemporaryDirectory() as folder:
            path = Path(folder)/'events.jsonl'
            terminal = dict(sequence=1, kind='complete', id='', detail=0, status='passed')
            path.write_text(json.dumps(terminal)+'\n')
            self.assertEqual(assertions(path, allow_empty=True), {})
            with self.assertRaises(AssertionError): assertions(path)
            for records in ([], [dict(terminal, status='failed')], [terminal, dict(terminal, sequence=2)],
                            [dict(terminal, kind='source-error')]):
                path.write_text(''.join(json.dumps(row)+'\n' for row in records))
                with self.assertRaises(AssertionError): assertions(path, allow_empty=True)

    def test_windows_walmode_keeps_the_original_directory_sync_guard(self):
        from storage_host import verify_observation
        root = Path(__file__).resolve().parents[2]
        source = (root / 'vendor/sqlite/source/test/walmode.test').read_text()
        self.assertIn('set expected_sync_count 3\n  if {$::tcl_platform(os) ne "Windows NT"}', source)
        ledger = json.loads((root / 'tests/PumaDB.SqliteParityTests/UpstreamM19/storage-schedules.json').read_text())
        owner = next(row for row in ledger['files'] if row['path'] == 'test/walmode.test')
        case = next(row for row in owner['cases'] if row['id'] == 'walmode-1.3')
        command = '\n    set sqlite_sync_count\n  '
        for profile, canonical in case['observations'].items():
            expected = '3' if profile == 'original/native' else '0'
            actual = dict(command=command, expected=expected)
            with self.subTest(profile=profile):
                verify_observation(owner['path'], case['id'], profile, actual, canonical)
                for other in ('0', '1', '3', '4', '5'):
                    if other != expected:
                        with self.assertRaises(AssertionError):
                            verify_observation(owner['path'], case['id'], profile,
                                               dict(actual, expected=other), canonical)
                with self.assertRaises(AssertionError):
                    verify_observation(owner['path'], case['id'], profile,
                                       dict(actual, command=command.replace('sync_count', 'fullsync_count')), canonical)
        with self.assertRaises(AssertionError):
            verify_observation(owner['path'], 'walmode-1.4', 'original/native',
                               dict(command=command, expected='3'), case['observations']['original/native'])

    def test_windows_source_edits_require_exact_canonical_inputs_and_preserve_other_hosts(self):
        from storage_host import adapt, CONTRACT
        from storage_schedules import modern_source
        root=Path(__file__).resolve().parents[2]
        for owner in json.loads(CONTRACT.read_text())['files']:
            path=root/'vendor/sqlite/source'/owner['path']
            source,_,_=modern_source(path.stem,path.read_text())
            self.assertEqual(adapt(source,owner['path'],False),source)
            windows=adapt(source,owner['path'],True)
            added_lines = {'test/exclusive.test': 1, 'test/nolock.test': 9}.get(owner['path'], 0)
            self.assertEqual(windows.count('\n'), source.count('\n') + added_lines)
            with self.assertRaises(AssertionError):adapt(source+'\n',owner['path'],True)
        self.assertEqual(adapt('unchanged','test/other.test',True),'unchanged')

    def test_final_selection_cannot_shrink_or_gain_duplicate_or_stale_owners(self):
        from complete_storage import coverage
        rows=[dict(path=f'test/source{i}.test',sourceSha256=str(i),lines=i+1)for i in range(419)]
        selected=dict(files=rows)
        self.assertEqual(len(coverage(selected,dict(ordinary=rows))),419)
        with self.assertRaises(AssertionError):coverage(dict(files=rows[:-1]),dict(ordinary=rows[:-1]))
        with self.assertRaises(AssertionError):coverage(selected,dict(ordinary=rows[:-1]))
        with self.assertRaises(AssertionError):coverage(selected,dict(ordinary=rows+[rows[0]]))
        with self.assertRaises(AssertionError):coverage(selected,dict(ordinary=[dict(rows[0],sourceSha256='changed')]+rows[1:]))

    def test_pager_evidence_rejects_missing_duplicate_and_truncated_populations(self):
        from pager_one_schedule import evidence, expected_evidence, pathname_names
        for managed in (False, True):
            rows=[dict(kind=k[0],id=k[1],detail=v)for k,v in expected_evidence(managed).items()]
            self.assertEqual(evidence(rows,managed)['observations'],236)
            for i in range(len(rows)):
                with self.assertRaises(AssertionError):evidence(rows[:i]+rows[i+1:],managed)
                with self.assertRaises(AssertionError):evidence(rows[:i]+[rows[i]]+rows[i:],managed)
                with self.assertRaises(AssertionError):evidence(rows[:i]+[dict(rows[i],detail='0')]+rows[i+1:],managed)
            windows=[dict(kind=k[0],id=k[1],detail=v)for k,v in expected_evidence(managed,True).items()]
            self.assertEqual(evidence(windows,managed,True)['observations'],108)
            self.assertEqual(evidence(windows,managed,True)['uncommittedCopies'],0)
            with self.assertRaises(AssertionError):evidence(windows,managed)
            with self.assertRaises(AssertionError):evidence(rows,managed,True)
            for i in range(len(windows)):
                with self.assertRaises(AssertionError):evidence(windows[:i]+windows[i+1:],managed,True)
        names=[f'pager1-16.1.{i}'for i in range(103,128)]
        self.assertEqual(pathname_names(names),names)
        for i in range(len(names)):
            with self.assertRaises(AssertionError):pathname_names(names[:i]+names[i+1:])
            with self.assertRaises(AssertionError):pathname_names(names[:i]+[names[i]]+names[i:])

    def test_dynamic_crashes_reject_missing_rounds_partial_images_and_fake_terminals(self):
        from crash_storage_schedule import population as crash_population, evidence as crash_evidence
        names=['crash-1.1']+[f'crash-1.{stage}.{i}'for i in range(10)for stage in(2,3)]+[
            f'crash-1.{i}'for i in range(4,12)]+[f'crash-2.{i}'for i in range(1,7)]+['crash-3.0']+[
            f'crash-3.{i}.{stage}'for i in range(1,100)for stage in(1,2)]+['crash-4.0']+[
            f'crash-4.{phase}.{i}.{stage}'for phase in(1,2)for i in(1,2)for stage in((1,2,3)if i==1 else(1,))]+[
            f'crash-4.3.{i}.{stage}'for i in range(1,5)for stage in(1,2,3)]+[
            f'crash-5.{i}'for i in range(1,6)]+['crash-6.1','crash-6.2','crash-7.1','crash-7.2']
        rows=[dict(kind='assertion-end',id=n)for n in names]
        self.assertEqual(crash_population(rows),[(2,True),(2,True)])
        for i in range(len(rows)):
            with self.assertRaises(AssertionError):crash_population(rows[:i]+rows[i+1:])
            with self.assertRaises(AssertionError):crash_population(rows[:i]+[rows[i]]+rows[i:])
        groups=[f'crash-1.2.{i}'for i in range(10)]+['crash-1.4','crash-1.6','crash-1.8','crash-1.10',
            'crash-2.3','crash-2.5']+[f'crash-3.{i}.1'for i in range(1,100)]+[
            f'crash-4.{phase}.{i}.1'for phase in(1,2)for i in(1,2)]+[
            f'crash-4.3.{i}.1'for i in range(1,5)]+['crash-5.3','crash-6.1','crash-7.1']
        serial=0
        def emit(kind,case,value):rows.append(dict(kind=kind,id=case,detail=json.dumps(value),sequence=len(rows)+1))
        for case in groups:
            phase=int(case[6]);dynamic=case.startswith(('crash-4.1.','crash-4.2.'))
            for position in([int(case.split('.')[2])]if dynamic else(1,2)):
                serial+=1;cut=int(position==1)
                record=dict(ProcessId=serial,ProcessStartTimeUtcTicks=1,Seed=0,SectorSize=4096,Characteristics=0,MatchingSyncs=1,
                    Completed=not cut,PendingEntries=0,Actions=[],Written=0,Omitted=0,Torn=0)
                emit('storage-crash-process',case,record)
                images=[dict(file=file,schema=schema,old='a'*32,prefixes=['b'*32],native='b'*32,warm='b'*32,integrity='ok')
                    for file,schema in([('test.db','main'),('test2.db','aux')]if phase in(4,7)else[('test.db','main')])]
                delay=int(case.split('.')[2])if dynamic else int(case.split('.')[1])%5+1 if phase==3 else(
                    2 if case in('crash-1.6','crash-1.10','crash-2.3')else 3 if case=='crash-1.8'else 1)
                target='test2.db-wal'if case.startswith(('crash-4.2.','crash-4.3.'))else(
                    'test.db'if case in('crash-1.4','crash-1.10','crash-2.5','crash-6.1','crash-7.1')else'test.db-wal')
                count=1 if case=='crash-1.10'else 2 if phase==1 else 1000 if phase==2 else 32000 if phase in(3,4)else 8
                emit('storage-multi-crash-position',case,dict(case=case,position=position,cut=cut,dynamic=int(dynamic),
                    sector=4096,fresh=1,liveParent=0,commitCount=1,seed=0,file=target,originalDelay=delay,rows=count,images=images))
                if(dynamic or not cut)and case not in('crash-1.8','crash-1.10'):emit('storage-crash-restored',case,count)
        proof=crash_evidence(rows,True)
        self.assertEqual(proof['groups'],len(groups))
        self.assertEqual(proof['dynamicLoops'],[(2,True),(2,True)])
        for i,row in enumerate(rows):
            if row['kind']=='assertion-end':continue
            with self.assertRaises(AssertionError):crash_evidence(rows[:i]+rows[i+1:],True)
            with self.assertRaises(AssertionError):crash_evidence(rows[:i]+[row]+rows[i:],True)
        at=next(i for i,r in enumerate(rows)if r['kind']=='storage-multi-crash-position')
        for field,value in [('rows',31999),('fresh',0),('liveParent',1),('commitCount',2),('position',4),('cut',0)]:
            changed=json.loads(json.dumps(rows));record=json.loads(changed[at]['detail']);record[field]=value;changed[at]['detail']=json.dumps(record)
            with self.assertRaises(AssertionError):crash_evidence(changed,True)
        changed=json.loads(json.dumps(rows));record=json.loads(changed[at]['detail']);record['images'][0]['warm']='c'*32;changed[at]['detail']=json.dumps(record)
        with self.assertRaises(AssertionError):crash_evidence(changed,True)

    def test_multi_file_crashes_require_all_warm_cold_prefixes_and_terminal_processes(self):
        cases=['crash8-1.2','crash8.2.1','crash8-4.4','crash8-4.7']+[
            f'crash8-5.{i}.{stage}'for i in range(1,10)for stage in (1,2)]
        rows=[];serial=0
        def emit(kind,identity,detail):rows.append(dict(kind=kind,id=identity,detail=detail,sequence=len(rows)+1))
        for case in cases:
            attached=case.startswith('crash8-4.');repeated=case.startswith('crash8-5.')
            commits=2 if case in cases[:2]else 1
            for position in (1,2):
                serial+=1;cut=int(position==1);seed=serial*1009
                process=dict(ProcessId=serial,ProcessStartTimeUtcTicks=1,Seed=seed,SectorSize=4096,Characteristics=0,MatchingSyncs=1,
                    Completed=not cut,PendingEntries=0,Actions=[],Written=0,Omitted=0,Torn=0)
                emit('storage-crash-process',case,json.dumps(process))
                images=[]
                for file,schema in ([('test.db','main'),('test2.db','aux')]if attached else[('test.db','main')]):
                    # Different complete per-file states are valid during an
                    # attached commit; no global atomicity is claimed.
                    observed='a'*32 if cut and schema=='main'else'c'*32
                    images.append(dict(file=file,schema=schema,old='a'*32,prefixes=['b'*32]*(commits-1)+['c'*32],
                        warm=observed,native=observed,integrity='ok'))
                value=dict(case=case,position=position,cut=cut,seed=seed,sector=4096,commitCount=commits,
                    file='test2.db'if attached else'test.db',rows=7 if attached else 64 if repeated else 6,fresh=1,
                    originalDelay=1 if attached else int(case.split('.')[1])%2+1 if repeated else 2,images=images)
                emit('storage-multi-crash-position',case,json.dumps(value))
            if repeated and case.endswith('.2'):emit('storage-crash8-copy',case,'64 57600')
        self.assertEqual(multi_crash_evidence(rows,True),dict(groups=22,positions=44,cuts=22))
        windows=[row for row in rows if row['id'] in cases[:4]]
        self.assertEqual(multi_crash_evidence(windows,True,True),dict(groups=4,positions=8,cuts=4))
        with self.assertRaises(AssertionError):multi_crash_evidence(rows,True,True)
        with self.assertRaises(AssertionError):multi_crash_evidence(windows,True)
        for i in range(len(windows)):
            with self.assertRaises(AssertionError):multi_crash_evidence(windows[:i]+windows[i+1:],True,True)
        for i in range(len(rows)):
            with self.assertRaises(AssertionError):multi_crash_evidence(rows[:i]+rows[i+1:],True)
            with self.assertRaises(AssertionError):multi_crash_evidence(rows[:i]+[rows[i]]+rows[i:],True)
        import copy
        for key,value in [('fresh',0),('rows',5),('commitCount',1),('originalDelay',3),('seed',1008)]:
            changed=copy.deepcopy(rows);proof=json.loads(changed[1]['detail']);proof[key]=value;changed[1]['detail']=json.dumps(proof)
            with self.assertRaises(AssertionError):multi_crash_evidence(changed,True)
        changed=copy.deepcopy(rows);proof=json.loads(changed[1]['detail']);proof['images'][0]['warm']='d'*32;proof['images'][0]['native']='d'*32;changed[1]['detail']=json.dumps(proof)
        with self.assertRaises(AssertionError):multi_crash_evidence(changed,True)

    def test_shared_storage_keeps_every_cursor_handle_and_close_population(self):
        rows=[dict(kind='storage-shared-'+kind,id=str(av),detail=value)
              for av in (1,2)for kind,value in [('cursors','100 100'),('handles','14 42'),('close','0')]]
        shared_storage_evidence(rows)
        for i in range(len(rows)):
            with self.assertRaises(AssertionError):shared_storage_evidence(rows[:i]+rows[i+1:])
            with self.assertRaises(AssertionError):shared_storage_evidence(rows[:i]+[rows[i]]+rows[i:])
            with self.assertRaises(AssertionError):shared_storage_evidence(rows[:i]+[dict(rows[i],detail='1')]+rows[i+1:])

    def test_descriptor_exhaustion_requires_real_failures_terminal_success_and_recovery(self):
        rows=[]
        def emit(kind,identity='',detail=''):
            rows.append(dict(kind=kind,id=identity,detail=detail,sequence=len(rows)+1,status='passed'))
        for group in (1,2):
            sql=('BEGIN; INSERT INTO abc VALUES(1, 2, 3); INSERT INTO abc VALUES(2, 3, 4); INSERT INTO abc SELECT a+2, b, c FROM abc; COMMIT;'
                 if group==1 else 'PRAGMA temp.cache_size = 1000;')
            proof=dict(pid=group,limit=256,held=220,exhaustedError=24,openFiles=0,integrity='ok',
                       contents=[1,2,3,2,3,4,3,2,3,4,3,4],sqlHex=sql.encode().hex(),attempts=[
                dict(position=1,released=0,openFiles=0,code=14,nativeError=24,stage='open',message='unable to open database file'),
                dict(position=2,released=1,openFiles=0,code=1290,nativeError=24,stage='sql',message='disk I/O error'),
                dict(position=3,released=2,openFiles=0,code=0,nativeError=0,stage='sql',message=None)])
            identity=f'misc7-6.{group}'
            emit('storage-descriptor-exhaustion',identity,json.dumps(proof))
            for i in range(1,4):emit('assertion-end',identity+'.'+str(i))
        emit('storage-misc7-rollback',detail='32')
        emit('storage-misc7-directory',detail='1544 1544 {1 2} ok {1 2 ok} 0')
        self.assertEqual(misc_storage_evidence(rows),6)
        self.assertEqual(misc_storage_evidence([],True),0)
        self.assertEqual(native_descriptor_names(['misc7-1'],True),[])
        with self.assertRaises(AssertionError):native_descriptor_names(['misc7-6.1.1'],True)
        with self.assertRaises(AssertionError):misc_storage_evidence([],False)
        for row in rows:
            if row['kind'].startswith('storage-'):
                with self.assertRaises(AssertionError):misc_storage_evidence([row],True)
        for i in range(len(rows)):
            with self.assertRaises(AssertionError):misc_storage_evidence(rows[:i]+rows[i+1:])
            with self.assertRaises(AssertionError):misc_storage_evidence(rows[:i]+[rows[i]]+rows[i:])
        import copy
        for key,value in [('limit',255),('exhaustedError',13),('openFiles',1),('integrity','bad'),('contents',[1,2,3])]:
            changed=copy.deepcopy(rows);proof=json.loads(changed[0]['detail']);proof[key]=value;changed[0]['detail']=json.dumps(proof)
            with self.assertRaises(AssertionError):misc_storage_evidence(changed)
        for key,value in [('code',0),('nativeError',0),('openFiles',1),('released',2)]:
            changed=copy.deepcopy(rows);proof=json.loads(changed[0]['detail']);proof['attempts'][0][key]=value;changed[0]['detail']=json.dumps(proof)
            with self.assertRaises(AssertionError):misc_storage_evidence(changed)
        names=[f'misc7-6.{group}.{i}'for group in (1,2)for i in range(1,4)]
        self.assertEqual(native_descriptor_names(names),names)
        for i in (0,1,3,4):
            with self.assertRaises(AssertionError):native_descriptor_names(names[:i]+names[i+1:])

    def test_pager_fault_requires_every_reserved_byte_crash_and_resource_proof(self):
        rows=[]
        def emit(kind,identity='',detail=''):
            rows.append(dict(kind=kind,id=identity,detail=detail,sequence=len(rows)+1,status='passed'))
        for seed in range(1,50):
            identity=f'pagerfault-21.crash.{seed}.1'
            for position in (1,2):
                cut=int(position==1)
                receipt=dict(ProcessId=seed*10+position,ProcessStartTimeUtcTicks=1,Seed=seed,SectorSize=4096,Characteristics=0,
                    MatchingSyncs=1,PendingEntries=0,Completed=not cut,Actions=[],Written=0,Omitted=0,Torn=0)
                emit('storage-crash-process',identity,json.dumps(receipt))
                value=dict(case=identity,position=position,seed=seed,sector=4096,file='test.db',originalDelay=1,
                    cut=cut,reservedBytes=16,old='a'*32,candidate='b'*32,native=('a'if cut else'b')*32,
                    managed=('a'if cut else'b')*32,integrity='ok')
                emit('storage-sector-position',identity,json.dumps(value))
        baseline='1862 Botha 1866 Hertzog 1870 Smuts'
        for n,value in zip(('17a','17c','17d','17e','18'),(baseline,baseline,'99 Bradman '+baseline,
            '101 Latham '+baseline,'Herbert Macalister Mackenzie Lilley Palmer Beatty')):
            emit('storage-pager-separable','pagerfault-'+n,value)
        emit('storage-pager-wal-index','pagerfault-28-pre','2048 1638400 1638400 512 98304')
        emit('fts-fault-block-start','pagerfault-14b-oom-transient')
        emit('fts-fault-start',detail='memory 0 1');emit('fts-fault-stop',detail='0 0')
        emit('storage-pager-backup-geometry','pagerfault-14b','0 1024 4096')
        emit('fts-fault-block-end')
        for block in ('pagerfault-29-custom','pagerfault-30-custom'):
            emit('fts-fault-block-start',block)
            emit('fts-fault-start',detail='write-unlock 1 1');emit('fts-fault-stop',detail='1 1')
            emit('fts-fault-block-end')
        self.assertEqual(pager_fault_evidence(rows),105)
        for index,r in enumerate(rows):
            if r['kind'].startswith('storage-'):
                with self.assertRaises((AssertionError,KeyError)):pager_fault_evidence(rows[:index]+rows[index+1:])
        for field,value in (('seed',2),('reservedBytes',0),('candidate','')):
            changed=[r.copy()for r in rows];d=json.loads(changed[3]['detail']);d[field]=value;changed[3]['detail']=json.dumps(d)
            with self.assertRaises(AssertionError):pager_fault_evidence(changed)

    def test_io_traffic_requires_every_device_frame_and_cold_corruption_observation(self):
        devices=[('',512),('sequential',0),('safe_append',512),('safe_append',512)]+[
            ('',512),('',1024),('',2048),('',8192),('',16384),('atomic',512),('atomic512',512),
            ('atomic2K',512),('atomic2K',4096),('atomic2K atomic',512),('atomic64K',512)]+[('atomic',512),('',0)]
        for mode in ('Normal','Full'):
            rows=[dict(kind='storage-io-device',detail=json.dumps(dict(characteristics=c,requestedSector=s,sector=max(512,s)))) for c,s in devices]
            ids=['io-1.1']+4*['io-1.2']+['io-1.3']+3*['io-1.4']+['io-1.5']
            rows += [dict(kind='storage-io-frames',id=i,detail=str(v+(mode=='Full')))
                     for i,v in zip(ids,[2,1,1,1,1,4,1,1,1,3])]
            for n in (1,2):
                identity=f'io-6.2.{n}.3'
                rows.extend([dict(kind='storage-io-cold-corruption',id=identity,sequence=n*2,
                    detail=json.dumps(dict(failed=1,diagnostic='database disk image is malformed'))),
                    dict(kind='assertion-end',id=identity,sequence=n*2+1,status='passed')])
            self.assertEqual(io_traffic_evidence(rows,mode),dict(devices=17,frameObservations=10,coldCorruptionChecks=2))
            for i in range(len(rows)):
                with self.assertRaises((AssertionError,StopIteration)): io_traffic_evidence(rows[:i]+rows[i+1:],mode)
                if rows[i]['kind']!='assertion-end':
                    with self.assertRaises(AssertionError): io_traffic_evidence(rows[:i]+[rows[i]]+rows[i:],mode)

    def test_malloc3_requires_all_program_instructions_and_recovery_proofs(self):
        rows=[];names=[]
        def emit(kind,identity='',detail=''):
            rows.append(dict(kind=kind,id=identity,detail=detail,status='passed'))
        for repeat in (1,0):
            previous=-1
            for number,pc in enumerate(SQL_PCS,1):
                for testpc in range(previous+1,pc):
                    if testpc not in TESTS:continue
                    test,suffixes=TESTS[testpc]
                    for suffix in suffixes:
                        name=f'malloc3-(test {test}).pc={testpc}.iFail=1-test{suffix}'
                        names.append(name);emit('assertion-end',name)
                block=f'malloc3-sql-{repeat}-{number}'
                emit('fts-fault-block-start',block)
                emit('fts-fault-start',detail='memory 0 1');emit('fts-fault-stop',detail='0 0')
                emit('storage-malloc3-position',block,f'{pc} 1 1 1 0 0 0')
                emit('assertion-end',block+'.1')
                name=f'malloc3-(integrity {number}).pc={pc}.iFail=1-sql'
                names.append(name);emit('assertion-end',name)
                emit('storage-malloc3-recovered',block,'1 1');emit('fts-fault-block-end',block,'0')
                previous=pc
        emit('storage-malloc3-cleanup',detail='0')
        blocks,positions=malloc3_program(names)
        self.assertEqual(positions,88);self.assertEqual(fault_blocks(rows,blocks),88)
        self.assertEqual(malloc3_cleanup(rows),88)
        for i,r in enumerate(rows):
            if r['kind'] in ('storage-malloc3-position','storage-malloc3-recovered','storage-malloc3-cleanup') or r['kind']=='assertion-end' and not r['id'].startswith('malloc3-sql-'):
                with self.assertRaises(AssertionError):malloc3_cleanup(rows[:i]+rows[i+1:])
        for index in (0,1,3,len(names)-1):
            with self.assertRaises(AssertionError):malloc3_program(names[:index]+names[index+1:])

    def test_malloc_requires_native_cleanup_and_real_pager_error_before_every_position(self):
        names=[];rows=[]
        for repeat in ('transient','persistent'):
            for number in (23,32,37):
                block=f'malloc-malloc-{number}.{repeat}'
                rows.append(dict(kind='fts-fault-block-start',id=block))
                for position in (1,2):
                    if number==23:
                        rows.append(dict(kind='storage-malloc-pager-error',detail='1 {disk I/O error} 1'))
                    rows.append(dict(kind='fts-fault-start'))
                    identity=block+'.'+str(position)
                    rows.append(dict(kind='assertion-end',id=identity,status='passed'));names.append(identity)
                    if number in (32,37):
                        identity=f'malloc-32.{repeat}.{position}.integrity' if number==32 else f'malloc-36.persistent.{position}.unlocked'
                        rows.append(dict(kind='assertion-end',id=identity,status='passed'));names.append(identity)
                    rows.append(dict(kind='storage-malloc-cleanup',id=block,
                        detail=json.dumps(dict(position=position,files=['test.db'],openFiles=0))))
                rows.append(dict(kind='fts-fault-block-end',id=block))
        self.assertEqual(malloc_cleanup(rows),12)
        self.assertEqual(len(malloc_native_cleanup(names)),8)
        for i,r in enumerate(rows):
            if r['kind'] in ('storage-malloc-pager-error','storage-malloc-cleanup') or r.get('id','').endswith(('.integrity','.unlocked')):
                with self.assertRaises(AssertionError):malloc_cleanup(rows[:i]+rows[i+1:])
        for i,n in enumerate(names):
            if n.endswith(('.integrity','.unlocked')):
                with self.assertRaises(AssertionError):malloc_native_cleanup(names[:i]+names[i+1:])

    def test_sector_crash_requires_every_round_and_native_exit_acknowledgment(self):
        cases=['crash2-1.1']+[f'crash2-1.2.{i}' for i in range(5)]+[
            f'crash2-{phase}.{i}.1' for phase,maximum in ((2,29),(3,9)) for i in range(1,maximum+1)]
        events=[];serial=0
        for case in cases:
            phase=int(case.split('-')[1].split('.')[0]);round=int(case.split('.')[1])
            for position in ([500] if case=='crash2-1.1' else [1,2]):
                serial+=1;cut=int(position==1)
                def emit(kind, detail):
                    events.append(dict(kind=kind,id=case,detail=json.dumps(detail),sequence=len(events)+1))
                emit('storage-sector-native-process',dict(cut=cut,exitCode=255 if cut else 0,pid=serial if cut else 0))
                emit('storage-sector-position',dict(case=case,position=position,
                    sector=2048 if phase==1 else 1024*(1<<(round%4)),
                    file='test.db-wal' if phase==2 else 'test.db',
                    originalDelay=500 if case=='crash2-1.1' else round%5+1 if phase==2 else 1,
                    seed=serial*1009,integrity='ok',cut=cut,old='a'*32,candidate='b'*32,
                    native=('a' if cut else 'b')*32,managed=('a' if cut else 'b')*32))
        self.assertEqual(sector_positions(events,False)['groups'],44)
        for remove in (0,1,3,5):
            with self.assertRaises(AssertionError):sector_positions(events[:remove]+events[remove+1:],False)
        for index,key,value in [(2,'exitCode',1),(3,'sector',4096),(3,'seed',7),(5,'candidate','a'*32)]:
            changed=[e.copy() for e in events];detail=json.loads(changed[index]['detail']);detail[key]=value
            changed[index]['detail']=json.dumps(detail)
            with self.assertRaises(AssertionError):sector_positions(changed,False)

    def test_wal_crash_retains_all_seeds_geometry_commits_and_terminal_positions(self):
        events=[];serial=0;seed=0
        for phase in (1,2,4,5,6,7):
            for round in range(1,100):
                for stage in ((1,4) if phase<3 else (1,)):
                    seed+=1;identity=f'walcrash-{phase}.{round}.{stage}'
                    commits=2 if stage==4 else {1:4,2:4,4:3,5:11,6:12,7:2}[phase]
                    for position in (1,2):
                        serial+=1;cut=int(position==1)
                        events.append(dict(kind='storage-sector-native-process',id=identity,sequence=len(events)+1,
                            detail=json.dumps(dict(cut=cut,exitCode=255 if cut else 0,pid=serial if cut else 0))))
                        value=dict(case=identity,position=position,sector=512 if phase in (6,7) else 4096,
                            file='test.db' if phase==7 else 'test.db-wal',seed=seed,cut=cut,integrity='ok',
                            originalDelay=2 if stage==4 else {1:4,2:5,4:4,5:13,6:14,7:3}[phase],
                            pageSize=(512,1024,2048,4096,8192,16384)[round%6] if phase==7 else 1024,
                            commitCount=commits,prefixes=['b'*32]*commits,old='a'*32,candidate='b'*32,
                            native=('a' if cut else 'b')*32,managed=('a' if cut else 'b')*32)
                        events.append(dict(kind='storage-sector-position',id=identity,sequence=len(events)+1,detail=json.dumps(value)))
        self.assertEqual(sector_positions(events,False,'walcrash')['groups'],792)
        for index in (0,1,len(events)-1,len(events)-4):
            with self.assertRaises(AssertionError):sector_positions(events[:index]+events[index+1:],False,'walcrash')
        for key,value in [('seed',2),('commitCount',3),('prefixes',[]),('pageSize',4096),('file','test.db')]:
            changed=[e.copy() for e in events];detail=json.loads(changed[3]['detail']);detail[key]=value
            changed[3]['detail']=json.dumps(detail)
            with self.assertRaises(AssertionError):sector_positions(changed,False,'walcrash')

    def test_device_and_geometry_crashes_require_every_profile_prefix_and_position(self):
        for source in ('crash3','crash6'):
            cases=([f'crash3-1.{i}.2' for i in range(1,61)]+[
                f'crash3-2.{p}.{i}' for p in range(1,9) for i in range(100)]+[
                f'crash3-3.{i}.crash' for i in range(10)] if source=='crash3' else
                [f'crash6-{p}.{i}.crash' for p in (1,2) for i in range(10)]+[f'crash6-3.{i}.2' for i in range(30)])
            events=[];serial=0
            for case in cases:
                phase=int(case.split('-')[1].split('.')[0]);round=int(case.split('.')[1])
                for position in (1,2):
                    serial+=1;cut=int(position==1)
                    process_id='' if source=='crash3' and phase==3 or source=='crash6' and phase<3 else case
                    events.append(dict(kind='storage-sector-native-process',id=process_id,sequence=len(events)+1,
                        detail=json.dumps(dict(cut=cut,exitCode=255 if cut else 0,pid=serial if cut else 0))))
                    value=dict(case=case,position=position,sector=4096,seed=serial*1009,cut=cut,integrity='ok',
                        old='a'*32,candidate='b'*32,native=('a' if cut else 'b')*32,managed=('a' if cut else 'b')*32)
                    if source=='crash3':value.update(device=1 if phase==1 else 3 if phase==3 else 2 if round in (1,3,6,7) else 4,
                        file='test.db-wal' if phase==1 and round%2 or phase==2 and round>2 else 'test.db',
                        originalDelay=1 if phase!=2 or round<=4 else 2 if round<=6 else 3)
                    else:value.update(pageSize=4096 if phase==1 else 2048 if phase==2 else 1024*(1<<(round%4)),
                        prefixes=['b'*32]*(2 if phase==1 else 1),file='test.db',originalDelay=2 if phase==1 else 1)
                    events.append(dict(kind='storage-sector-position',id=case,sequence=len(events)+1,detail=json.dumps(value)))
            self.assertEqual(sector_positions(events,False,source)['groups'],len(cases))
            for remove in (0,1,len(events)-1,len(events)-4):
                with self.assertRaises(AssertionError):sector_positions(events[:remove]+events[remove+1:],False,source)
            for key,value in ([('device',0),('file','test.db')] if source=='crash3' else [('pageSize',1024),('prefixes',[])]):
                changed=[e.copy() for e in events];detail=json.loads(changed[1]['detail']);detail[key]=value
                changed[1]['detail']=json.dumps(detail)
                with self.assertRaises(AssertionError):sector_positions(changed,False,source)

    def test_native_syscall_receipts_require_errno_hits_and_cold_cleanup(self):
        proof=dict(position=1,persistent=0,mask=1,visited=1,hits=1,
            calls=[1,0,0,0,0,0,0,0],failures=[1,0,0,0,0,0,0,0],errors=[13,0,0,5,13,0,0,0])
        rows=[dict(kind='fts-fault-block-start',id='sysfault-1-vfsfault-transient'),
            dict(kind='fts-fault-start',detail='io 0 1'),
            dict(kind='storage-native-system-fault',detail=json.dumps(proof)),
            dict(kind='fts-fault-stop',detail='1 1'),
            dict(kind='storage-system-cleanup',detail=json.dumps(dict(position=1,files=['test.db'],openFiles=0))),
            dict(kind='assertion-end'),dict(kind='fts-fault-block-end')]
        self.assertEqual(system_evidence(rows),1)
        for omit in (2,4):
            with self.assertRaises(AssertionError):system_evidence(rows[:omit]+rows[omit+1:])
        for key,value in [('mask',16),('errors',[4,0,0,5,13,0,0,0]),('hits',0),('position',2)]:
            changed=[r.copy() for r in rows]
            changed[2]['detail']=json.dumps(dict(proof,**{key:value}))
            with self.assertRaises(AssertionError):system_evidence(changed)

    def test_legacy_ioerr_requires_cold_cleanup_and_new_writer_at_every_position(self):
        rows=[dict(kind='fts-fault-block-start',id='ioerr-1',detail='legacy-ioerr 0')]
        for i in range(1,3):
            rows.extend(dict(kind='assertion-end',id=f'ioerr-1.{i}.{s}',status='passed') for s in (1,2,3,4,5))
        rows.append(dict(kind='fts-fault-block-end',id='ioerr-1'))
        self.assertEqual(storage_io_positions(rows),2)
        for i,r in enumerate(rows):
            if r['kind']=='assertion-end':
                with self.assertRaises(AssertionError):storage_io_positions(rows[:i]+rows[i+1:])

    def test_autocommit_prefix_crashes_require_each_cut_native_prefix_and_terminal(self):
        rows=[]
        for i in range(1,102):
            identity=f'crash4-1.{i}.1'; cut=int(i<101); delay=i//50+1
            process=dict(ProcessId=1000+i,ProcessStartTimeUtcTicks=1,Seed=i,SectorSize=4096,Characteristics=0,
                MatchingSyncs=delay if cut else delay-1,PendingEntries=0)
            if cut: process.update(Actions=[],Written=0,Omitted=0,Torn=0)
            else: process['Completed']=True
            rows.append(dict(sequence=len(rows)+1,kind='storage-crash-process',id=identity,detail=json.dumps(process)))
            position=dict(iteration=i,file='test.db' if i&1 else 'test.db-wal',position=delay,
                seed=i,cut=cut,nativeIntegrity='ok',nativeSignature='a'*32,nativePrefix=0 if cut else 12)
            rows.append(dict(sequence=len(rows)+1,kind='storage-crash-position',id=identity,detail=json.dumps(position)))
        self.assertEqual(prefix_positions(rows,True)['cuts'],100)
        for i in range(len(rows)):
            with self.assertRaises(AssertionError):prefix_positions(rows[:i]+rows[i+1:],True)
        for index,field,value in [(0,'ProcessId',0),(2,'ProcessId',1001),(0,'Seed',5),(0,'MatchingSyncs',0),
                (0,'PendingEntries',1),(0,'Completed',True),(1,'nativePrefix',13),(1,'file','wrong'),
                (1,'nativeSignature','bad'),(1,'nativeIntegrity','bad'),(201,'nativePrefix',0)]:
            changed=[dict(r) for r in rows];detail=json.loads(changed[index]['detail'])
            detail[field]=value;changed[index]['detail']=json.dumps(detail)
            with self.assertRaises(AssertionError):prefix_positions(changed,True)

    def test_savepoint_crashes_require_every_round_terminal_and_matching_process_receipt(self):
        rows = []
        groups = [(1, r, 'test.db-wal') for r in range(1, 26)] + [
            (2, r, f) for r in range(1, 14) for f in ('test.db-wal', 'test.db')]
        for seed, (phase, round_number, file) in enumerate(groups, 1):
            identity = f'savepoint4-{phase}.{round_number}.1.1'
            rows.append(dict(sequence=len(rows)+1,kind='storage-savepoint-process',id=identity,
                detail=json.dumps(dict(ProcessId=seed+1000,ProcessStartTimeUtcTicks=1,Seed=seed,SectorSize=4096,Characteristics=0,
                    MatchingSyncs=0,PendingEntries=0,Completed=True))))
            signature = '256 ' + 'a'*32
            rows.append(dict(sequence=len(rows)+1,kind='storage-savepoint-position',id=identity,
                detail=json.dumps(dict(phase=phase,round=round_number,file=file,position=1,cut=0,
                    old=signature,candidate=signature,observed=signature,native=signature,integrity='ok'))))
        self.assertEqual(savepoint_positions(rows, True)['completed'], 51)
        for index in range(len(rows)):
            with self.assertRaises(AssertionError): savepoint_positions(rows[:index]+rows[index+1:], True)
        for index, field, value in [(0,'ProcessId',0),(2,'ProcessId',1001),(0,'Completed',False),
                (0,'MatchingSyncs',1),(1,'candidate',''),(1,'observed','256 '+'b'*32),
                (1,'native','256 '+'b'*32),(1,'position',2),(1,'cut',1),(1,'integrity','bad')]:
            changed = [dict(r) for r in rows]
            detail = json.loads(changed[index]['detail']); detail[field] = value
            changed[index]['detail'] = json.dumps(detail)
            with self.assertRaises(AssertionError): savepoint_positions(changed, True)
        changed = [dict(r) for r in rows]; changed[0]['sequence'] = 3
        with self.assertRaises(AssertionError): savepoint_positions(changed, True)
        changed = [dict(r) for r in rows]; changed[0]['id'] = 'wrong'
        with self.assertRaises(AssertionError): savepoint_positions(changed, True)

    def test_shared_readers_require_every_cleanup_stage_in_order(self):
        names = []; rows = []
        cases = [('shared_ioerr-1', 'shared_ioerr-1', [1, 2]),
                 ('shared_ioerr-2', 'shared_ioerr-2', [1]),
                 ('shared_ioerr-3', 'shared_ioerr-3', [1, 2, 3]),
                 ('shared_ioerr-3rev', 'shared_ioerr-3rev', [1, 2, 3]),
                 ('shared_err-4.transient', 'shared_malloc-4', [1, 2, 3]),
                 ('shared_err-8.persistent', 'shared_malloc-8', [1, 2])]
        for block, prefix, stages in cases:
            rows.append(dict(kind='fts-fault-block-start', id=block))
            for position in (1, 2):
                rows.append(dict(kind='fts-fault-start'))
                names.append(f'{block}.{position}' + ('.3' if block.startswith('shared_ioerr') else ''))
                for stage in stages:
                    name = f'{prefix}.{position}.cleanup.{stage}'
                    names.append(name)
                    rows.append(dict(kind='assertion-end', id=name, status='passed'))
            rows.append(dict(kind='fts-fault-block-end'))
        self.assertEqual(shared_cleanup(rows), 12)
        self.assertEqual(len(shared_native_cleanup(names)), 28)
        for i, row in enumerate(rows):
            if row['kind'] == 'assertion-end':
                with self.assertRaises(AssertionError): shared_cleanup(rows[:i]+rows[i+1:])
        for i, name in enumerate(names):
            if '.cleanup.' in name and not name.startswith('shared_malloc-4.'):
                with self.assertRaises(AssertionError): shared_native_cleanup(names[:i]+names[i+1:])
        with self.assertRaises(AssertionError): shared_cleanup(list(reversed(rows)))
        with self.assertRaises(AssertionError): shared_native_cleanup(list(reversed(names)))

    def test_large_sql_trace_references_require_prior_exact_payload_definitions(self):
        def row(value, kind='sql-start'):
            return dict(kind=kind, detail=json.dumps(value))
        definition = row(dict(call=1, connection='db', sql='SELECT 1', sqlHex='53454C4543542031', parameters=[], retainedSqlDetailId=1))
        reference = row(dict(call=2, retainedSqlDetailRef=1))
        proof = SqlDetails(); proof.observe(definition); proof.observe(reference)
        self.assertEqual(proof.references, 1)
        bad = [row(dict(call=2, retainedSqlDetailRef=2)),
               row(dict(call=2, retainedSqlDetailRef=1, sql='SELECT 2')),
               row(dict(call=0, retainedSqlDetailRef=1)),
               row(dict(call=2, retainedSqlDetailRef=True)),
               row(dict(call=2, retainedSqlDetailRef=1), 'typed-row'),
               definition, row(dict(retainedSqlDetailId=2))]
        for field in ('call', 'connection', 'sql', 'sqlHex', 'parameters'):
            changed = json.loads(definition['detail']); changed.pop(field); changed['retainedSqlDetailId'] = 2
            bad.append(row(changed))
        for mutation in bad:
            proof = SqlDetails(); proof.observe(definition)
            with self.assertRaises(AssertionError): proof.observe(mutation)
        with self.assertRaises(AssertionError): SqlDetails().observe(reference)

    def test_incremental_vacuum_requires_every_actual_step_and_interleaved_write_position(self):
        rows = [dict(kind='storage-incremental-step', id='incrvacuum-4.3',
            detail=f'{step} {2-step} {1-step} {5-step} {4-step}') for step in range(2)]
        for write in range(1, 17):
            for step in range(16):
                before = 17-step-int(step >= write)
                rows.append(dict(kind='storage-incremental-step', id=f'incrvacuum-7.{write}.2',
                    detail=f'{step} {before} {before-1} {36-step} {35-step}'))
        self.assertEqual(progress_evidence(rows), 258)
        for index in range(len(rows)):
            with self.assertRaises(AssertionError): progress_evidence(rows[:index]+rows[index+1:])
        with self.assertRaises(AssertionError): progress_evidence(list(reversed(rows)))
        changed = [dict(row) for row in rows]
        changed[-1]['detail'] = '15 2 2 21 20'
        with self.assertRaises(AssertionError): progress_evidence(changed)

    def test_incremental_layout_rejects_missing_progress_and_freelist_rewrites(self):
        steps = []
        pages = 4215
        while pages > 3:
            after = pages - 1
            while after == 129 or (after - 2) % 103 == 0:
                after -= 1
            steps.append((pages, after))
            pages = after
        for managed in (False, True):
            for mode in ('Normal', 'Full'):
                count = len(steps)
                rows = [dict(kind='storage-incrvacuum2-start', id='incrvacuum2-4.2', detail=f'4215 {count}')]
                for i, (before, after) in enumerate(steps):
                    changed = 3 if i == 1 else 2
                    unchanged = (21 if i == 1 else 14) if managed else 0
                    duplicates = 7 if managed and mode == 'Full' else 0
                    total = changed + unchanged + duplicates
                    rows.append(dict(kind='storage-incrvacuum2-step',
                        id='incrvacuum2-4.3' if i else 'incrvacuum2-4.2',
                        detail=f'{i} {before} {after} {count-i} {count-i-1} {total} 0 {changed} {unchanged} {duplicates}'))
                rows.append(dict(kind='storage-incrvacuum2-step', id='incrvacuum2-4.3',
                    detail=f'{count} 3 3 0 0 {total} {total} 0 0 0'))
                self.assertEqual(incremental_layout_evidence(rows, managed, mode), count + 1)
                for index in (0, 1, len(rows)//2, len(rows)-1):
                    with self.assertRaises(AssertionError):
                        incremental_layout_evidence(rows[:index]+rows[index+1:], managed, mode)
                    with self.assertRaises(AssertionError):
                        incremental_layout_evidence(rows[:index]+[rows[index]]+rows[index:], managed, mode)
                for field, value in ((0, '10'), (2, '4215'), (3, '0'), (4, '0'), (6, '-1'), (7, '4'), (8, '-1'), (9, '-1')):
                    altered = [dict(r) for r in rows]
                    values = altered[1]['detail'].split(); values[field] = value
                    altered[1]['detail'] = ' '.join(values)
                    with self.assertRaises(AssertionError): incremental_layout_evidence(altered, managed, mode)

    def test_timed_writers_require_both_acknowledgments_and_successful_joins(self):
        rows = []
        for pid, values in ((321, '3, 4'), (456, '7, 8')):
            rows.extend([dict(kind='storage-timed-writer-held', detail=f'pid {pid} before {{BEGIN EXCLUSIVE; INSERT INTO x1 VALUES({values});}} after {{COMMIT}} holdMilliseconds 2000'),
                         dict(kind='storage-timed-writer-joined', detail=f'pid {pid}')])
        self.assertEqual(timed_writer_evidence(rows), 2)
        for i in range(len(rows)):
            with self.assertRaises(AssertionError): timed_writer_evidence(rows[:i] + rows[i+1:])
        with self.assertRaises(AssertionError): timed_writer_evidence([rows[0], rows[3], rows[2], rows[1]])

    def test_syscall_requires_all_real_native_positions_and_terminal_miss(self):
        rows = [dict(kind='storage-native-open-fault', detail=json.dumps(dict(
            position=i, hits=int(i <= 8), visited=8 + int(i <= 8)))) for i in range(1, 20)]
        self.assertEqual(open_evidence(rows), 19)
        for i in range(len(rows)):
            with self.assertRaises(AssertionError): open_evidence(rows[:i] + rows[i+1:])
        for field, value in (('position', 9), ('hits', 0), ('visited', 0)):
            changed = json.loads(rows[0]['detail'])
            changed[field] = value
            with self.assertRaises(AssertionError):
                open_evidence([dict(rows[0], detail=json.dumps(changed))] + rows[1:])

    def test_ioerr2_requires_each_rollback_checksum_integrity_and_owner_cleanup(self):
        names = [f'{block}.{i}.{s}' for block in IOERR2_BLOCKS for i in (1, 2, 3)
                 for s in ('cksum', 'integrity', 'refcnt')] + ['ioerr2-5']
        self.assertEqual(ioerr2_native(names)[0], list(IOERR2_BLOCKS) + ['ioerr2-5'])
        for index in range(len(names)):
            with self.assertRaises(AssertionError): ioerr2_native(names[:index] + names[index+1:])
        for block in (*IOERR2_BLOCKS, 'ioerr2-5'):
            rows = [dict(kind='fts-fault-block-start', id=block)]
            for i in (1, 2):
                rows.append(dict(kind='fts-fault-stop'))
                rows.extend(dict(kind='assertion-end', id=f'{block}.{i}{s}', status='passed')
                            for s in ('', '.cksum', '.integrity', '.refcnt'))
            rows.append(dict(kind='fts-fault-block-end'))
            self.assertEqual(ioerr2_cleanup(rows), 2)
            for index in range(1, len(rows)-1):
                with self.assertRaises(AssertionError): ioerr2_cleanup(rows[:index] + rows[index+1:])

    def test_early_fault_sources_require_every_original_position_and_cleanup(self):
        for path, names in (
            ('test/diskfull.test', ['diskfull-1.3', 'diskfull-1.5'] +
             [f'diskfull-2.{i}.{s}' for i in (2, 3, 4) for s in (1, 2)]),
            ('test/tkt2565.test', [f'tkt2565-1.{i}.{s}' for i in (1, 2, 3) for s in (1, 2)]),
            ('test/tkt-9d68c883.test', [f'tkt-9d68c88-2.{i}' for i in range(100)])):
            blocks, _ = native_positions(path, names)
            for index in range(len(names)):
                with self.assertRaises(AssertionError): native_positions(path, names[:index] + names[index+1:])
            block = blocks[0]
            stages = ('.begin', '', '.reopen') if '2565' in path else ('', '.rollback') if '9d68' in path else ('', '.integrity')
            rows = [dict(kind='fts-fault-block-start', id=block)]
            for i in (1, 2):
                rows.append(dict(kind='fts-fault-stop'))
                rows.extend(dict(kind='assertion-end', id=f'{block}.{i}{s}', status='passed') for s in stages)
            rows.append(dict(kind='fts-fault-block-end', id=block))
            self.assertEqual(cleanup_positions(path, rows), 2)
            for index in range(1, len(rows)-1):
                with self.assertRaises(AssertionError): cleanup_positions(path, rows[:index] + rows[index+1:])

    def test_seh_counterpart_requires_reached_shared_memory_failures(self):
        rows = []
        for number in range(1, 7):
            rows.extend([
                dict(kind='fts-fault-block-start', id=f'walseh1-{number}-seh'),
                dict(kind='fts-fault-start', detail='shm 0 1'),
                dict(kind='fts-fault-stop', detail=f'{0 if number == 5 else 1} 1'),
                dict(kind='fts-fault-block-end')])
        self.assertEqual(len(storage_required_resources('test/walseh1.test', rows)), 5)
        for index in (2, 6, 10, 14, 22):
            changed = [dict(row) for row in rows]
            changed[index]['detail'] = '0 1'
            with self.assertRaises(AssertionError):
                storage_required_resources('test/walseh1.test', changed)

    def test_reconciliation_cannot_credit_a_failed_case_from_a_partly_passing_run(self):
        with tempfile.TemporaryDirectory() as folder:
            path = Path(folder)/'cohort.trx'
            path.write_text('<TestRun><Results><UnitTestResult testName="managed" outcome="Passed"/>'
                '<UnitTestResult testName="observer" outcome="Failed"/></Results></TestRun>')
            with self.assertRaises(AssertionError):
                passing_tests(path)
            self.assertEqual(passing_tests(path, ['observer']), {'managed'})
            with self.assertRaises(AssertionError):
                passing_tests(path, ['another failure'])
            path.write_text(path.read_text().replace('outcome="Passed"','outcome="NotExecuted"'))
            with self.assertRaises(AssertionError):
                passing_tests(path, ['observer'])

    def test_backup_faults_require_full_branches_geometry_and_atomic_image_proofs(self):
        rows = []; names = []
        for n in range(12):
            block = f'backup_ioerr-{n+2}'
            rows.append(dict(kind='fts-fault-block-start', id=block,
                detail=f'backup-ioerr {n//6} {(512,1024,4096)[n%6//2]} {n%2}'))
            for position in (1,2):
                hits = 2-position; stages = (1,2,3,4,5) if hits else (6,17,18,19)
                rows.append(dict(kind='fts-fault-start', detail=f'io {n//6} {position}'))
                for stage in stages:
                    identity = f'{block}.{position}.{stage}'
                    names.append(identity)
                    rows.append(dict(kind='assertion-end',id=identity,status='passed'))
                rows.append(dict(kind='fts-fault-stop', detail=f'{hits} 1'))
                actual = 'empty' if hits else 'a'*32
                code = 'SQLITE_IOERR' if hits else 'SQLITE_OK'
                rows.append(dict(kind='storage-backup-position',id=f'{block}.{position}',
                    detail=f'{code} {hits} {actual} empty {"a"*32}'))
                rows.append(dict(kind='assertion-end',id=f'{block}.{position}',status='passed'))
            rows.append(dict(kind='fts-fault-block-end',id=block))
        self.assertEqual(backup_positions(rows),24)
        self.assertEqual(len(native_backup_blocks(names)),12)
        for index,row in enumerate(rows):
            if row['kind'] not in ('storage-backup-position','assertion-end','fts-fault-block-end'): continue
            with self.assertRaises(AssertionError): backup_positions(rows[:index]+rows[index+1:])
        for index,name in enumerate(names):
            with self.assertRaises(AssertionError): native_backup_blocks(names[:index]+names[index+1:])
        index = next(i for i,r in enumerate(rows) if r['kind']=='storage-backup-position' and r['id'].endswith('.2'))
        with self.assertRaises(AssertionError):
            backup_positions(rows[:index]+[dict(rows[index],detail=f'SQLITE_OK 0 empty empty {"a"*32}')]+rows[index+1:])
        with self.assertRaises(AssertionError):
            backup_positions([dict(rows[0],detail='backup-ioerr 0 1024 0')]+rows[1:])

    def test_wal_recovery_requires_reached_read_and_mapping_failures(self):
        rows = []
        for number, family, resource in [(2,'ioerr','io'),(5,'shmerr','shm'),(6,'shmerr','shm'),
                                        (11,'shmerr','shm'),(12,'ioerr','io'),(12,'shmerr','shm')]:
            for suffix,persistent in [('transient',0),('persistent',1)]:
                rows.extend([dict(kind='fts-fault-block-start',id=f'walfault-{number}-{family}-{suffix}'),
                    dict(kind='fts-fault-start',detail=f'{resource} {persistent} 1'),
                    dict(kind='fts-fault-stop',detail='1 1'),dict(kind='fts-fault-block-end')])
        self.assertEqual(len(storage_required_resources('test/walfault.test',rows)),12)
        for index in range(2,len(rows),4):
            with self.assertRaises(AssertionError):
                storage_required_resources('test/walfault.test',rows[:index]+[dict(rows[index],detail='0 0')]+rows[index+1:])

    def test_thread_admission_rejects_main_thread_execution_and_fake_transfers(self):
        import re
        root = Path(__file__).resolve().parents[2]
        for name in ('thread1', 'thread2'):
            source = (root/'vendor/sqlite/source/test'/(name+'.test')).read_text()
            commands = re.findall(r'^\s*thread_(\w+)\s+([A-Z*])', source, re.MULTILINE)
            live = {}; rows = []; serial = 0
            for method, key in commands:
                result = dict(code=0)
                if method == 'create':
                    serial += 1; live[key] = [serial+1, serial+100]
                if method == 'halt':
                    if key == '*': live.clear()
                    else: del live[key]
                    result['liveThreads'] = len(live)
                elif method == 'swap':
                    first, second = live['A'], live['B']
                    result.update(firstThread=first[0], secondThread=second[0],
                        beforeFirst=first[1], beforeSecond=second[1], afterFirst=second[1], afterSecond=first[1])
                    first[1], second[1] = second[1], first[1]
                else:
                    result.update(threadId=live[key][0], owner=live[key][1], leaderThreadId=1)
                rows.append(dict(kind='storage-thread-operation', detail=json.dumps(dict(method=method,thread=key,result=result))))
            with tempfile.TemporaryDirectory() as folder:
                path = Path(folder)/'events.jsonl'
                def check(events):
                    path.write_text(''.join(json.dumps(row)+'\n' for row in events)); thread_evidence(path, name)
                check(rows)
                for changed in (rows[:-1], rows[1:], rows+rows[-1:], rows[::-1]):
                    with self.assertRaises(AssertionError): check(changed)
                for index, row in enumerate(rows):
                    detail = json.loads(row['detail'])
                    if detail['method'] not in ('create','swap','halt'): continue
                    if detail['method'] == 'create': detail['result']['threadId'] = 1
                    elif detail['method'] == 'swap': detail['result']['afterFirst'] = detail['result']['beforeFirst']
                    else: detail['result']['liveThreads'] += 1
                    with self.assertRaises(AssertionError): check(rows[:index]+[dict(row,detail=json.dumps(detail))]+rows[index+1:])

    def test_block_corruption_admission_requires_every_original_segment(self):
        rows = [dict(kind='storage-corruption-block', detail=f'{i} {i*256} 256') for i in range(1,1539)]
        with tempfile.TemporaryDirectory() as folder:
            path = Path(folder) / 'events.jsonl'
            def check(events):
                path.write_text(''.join(json.dumps(row)+'\n' for row in events))
                corruption_evidence(path, 'corrupt', 'puma')
            check(rows)
            for changed in (rows[:-1], rows[1:], rows + rows[-1:], rows[::-1],
                            [dict(rows[0], detail='1 256 255')] + rows[1:]):
                with self.assertRaises(AssertionError): check(changed)

    def test_random_corruption_admission_requires_the_original_mutation_stream(self):
        import subprocess
        stops = json.loads((Path(__file__).parent / 'fixtures/corruptC-native-stops.json').read_text())
        # Generate independently in Tcl, preserving the original random calls.
        script = '''expr {srand(0)}
proc random {max} {expr {round(rand()*$max)}}
set stops {''' + ' '.join(map(str, stops)) + '''}
for {set tn 0} {$tn<4096} {incr tn} {
 for {set i 1} {$i<=[lindex $stops $tn]} {incr i} {
  if {$i==1} {set roffset $tn} else {set roffset [random 4096]}
  set rbyte [format %02x [random 255]]
  puts [list $tn $i $roffset $rbyte]
 }
}
'''
        from host import fixture, environment
        root=Path(__file__).resolve().parents[2]
        native=fixture(root/'artifacts/native/m19-testfixture')
        with tempfile.TemporaryDirectory() as folder:
            program=Path(folder)/'mutations.tcl'
            program.write_text(script,encoding='utf-8',newline='\n')
            mutations=subprocess.check_output([str(native),str(program)],env=environment(native.parent)).decode().splitlines()
        rows = [dict(kind='storage-corruption-mutation', detail=s) for s in mutations]
        rows.append(dict(kind='storage-corruption-integrity', id='corruptC-2.2', detail='0 {{Invalid B-tree cell offset.}}'))
        with tempfile.TemporaryDirectory() as folder:
            path = Path(folder) / 'events.jsonl'
            def check(events):
                path.write_text(''.join(json.dumps(row)+'\n' for row in events))
                corruption_evidence(path, 'corruptC', 'puma')
            check(rows)
            for changed in (rows[:-1], rows[1:], rows + rows[-1:], rows[:2]+rows[1:],
                            [dict(rows[0], detail='0 1 0 00')] + rows[1:],
                            rows[:-1] + [dict(rows[-1], detail='0 ok')]):
                with self.assertRaises(AssertionError): check(changed)

    def test_random_corruption_keeps_every_original_physical_mutation(self):
        import re
        source = (Path(__file__).resolve().parents[2] / 'vendor/sqlite/source/test/corruptC.test').read_text()
        retained, _ = corrupt_c(source)
        # In particular, adapting the result of 2.2 must not replace the body
        # that restores the image and writes its ten original damaged bytes.
        writes = re.findall(r'^\s*(hexio_write [^\n]+)', source, re.MULTILINE)
        for write in writes:
            self.assertEqual(retained.count(write), source.count(write), write)
        self.assertIn('set roffset $tn', retained)
        self.assertIn('set roffset [random $fsize]', retained)
        self.assertIn('set rbyte [format %02x [random 255]]', retained)
        stops = json.loads((Path(__file__).parent / 'fixtures/corruptC-native-stops.json').read_text())
        self.assertEqual(len(stops), 4096)
        self.assertEqual(sum(stops), 9966)
        for before in ('  db eval {UPDATE t1 SET y=1}', '  sqlite3_db_config db LEGACY_FILE_FORMAT 1'):
            with self.assertRaises(AssertionError): corrupt_c(source.replace(before, '', 1))

    def test_required_spill_faults_cannot_receive_credit_without_reached_io(self):
        rows = [dict(kind='fts-fault-block-start', id='windowfault-9-tmpread'),
            dict(kind='fts-fault-start', detail='temp-read 1 1'),
            dict(kind='fts-fault-stop', detail='1 1'),
            dict(kind='fts-fault-block-end')]
        self.assertEqual(storage_required_resources('test/windowfault.test', rows), {'windowfault-9-tmpread': 1})
        for changed in ([], rows + rows, rows[:2] + rows[3:],
                        rows[:2] + [dict(rows[2], detail='0 0')] + rows[3:],
                        rows[:1] + [dict(rows[1], detail='read 1 1')] + rows[2:]):
            with self.assertRaises(AssertionError): storage_required_resources('test/windowfault.test', changed)
        with self.assertRaises(AssertionError): storage_required_resources('test/indexfault.test', rows)

    def test_index_fault_verdicts_execute_after_fault_injection_stops(self):
        path = 'test/indexfault.test'
        original = (Path(__file__).resolve().parents[2]/'vendor/sqlite/source'/path).read_text()
        checked = checked_native_fault_source(path, original)
        self.assertEqual(checked.count('} -test {'), original.count('} -test {') + 9)
        self.assertEqual(checked.count('faultsim_test_result'), original.count('faultsim_test_result'))
        self.assertEqual(checked.count('faultsim_integrity_check'), original.count('faultsim_integrity_check'))
        with self.assertRaises(AssertionError): checked_native_fault_source(path, original + original)
        with self.assertRaises(AssertionError):
            checked_native_fault_source(path, original.replace('  faultsim_test_result', '  removed_verdict', 1))
        retained, _ = modern_fault_source(path, original)
        self.assertEqual(retained.count('} -test {'), checked.count('} -test {'))
        self.assertIn('m19_fts_fault_start $family 0 $iFail', retained)
        self.assertNotIn('testvfs shmfault -default true', retained)

    def test_large_pager_preparation_requires_all_original_rows_before_every_fault(self):
        # Derive the original Tcl a_string stream independently of the runner.
        digest = hashlib.md5(b'["a","b"]').hexdigest()
        counter = 1
        for _ in range(8192):
            values = []
            for length in (401, 402):
                counter += 1
                value = ((str(counter) + '.') * length)[1:length + 1].encode().hex().upper()
                values.append(dict(Type='text-utf8', Value=value, Bytes=len(value) + 16))
            row = json.dumps(values, separators=(',', ':'))
            digest = hashlib.md5((digest + '\n' + row).encode()).hexdigest()
        self.assertEqual(digest, '9a1c1b2839ba0f9cbdf7aeeb7bfdbd59')
        rows = [dict(kind='fts-fault-block-start', id='pagerfault2-1-oom-transient')]
        for position in range(1, 4):
            rows.extend([dict(kind='storage-prep-row-digest', id='', detail=f'{position} 8192 {digest}'),
                         dict(kind='fts-fault-start')])
        rows.append(dict(kind='fts-fault-block-end'))
        self.assertEqual(storage_preparation_rows('test/pagerfault2.test', rows), 3)
        for at in (1, 3, 5):
            for changed in (rows[:at] + rows[at + 1:], rows[:at] + [rows[at]] + rows[at:]):
                with self.assertRaises(AssertionError): storage_preparation_rows('test/pagerfault2.test', changed)
        for detail in (f'1 8191 {digest}', '1 8192 bad', f'0 8192 {digest}'):
            with self.assertRaises(AssertionError):
                storage_preparation_rows('test/pagerfault2.test', rows[:1] + [dict(rows[1], detail=detail)] + rows[2:])

    def test_power_loss_credit_requires_all_seeds_native_checks_and_actual_cut(self):
        for name in ('walcrash3', 'walcrash4'):
            identities = ([(f'walcrash3-2.{seed}.1', seed) for seed in range(2, 10000)] if name == 'walcrash3' else
                [(f'walcrash4-1.nExtra={n}.i={i}.1', n * 10 + i + 1) for n in range(10) for i in range(10)])
            rows = []
            for identity, seed in identities:
                receipt = dict(Seed=seed, SectorSize=4096, Characteristics=0,
                    PendingEntries=1, Written=0, Omitted=0, Torn=1,
                    MatchingSyncs=2 if name == 'walcrash3' else 0,
                    Actions=[dict(Path='test.db-wal', Offset=32, Bytes=4096, Action='tear')])
                rows.extend([dict(kind='storage-power-loss-native-integrity', id=identity, detail='ok'),
                    dict(kind='storage-power-loss', id=identity, detail=json.dumps(receipt))])
            with tempfile.TemporaryDirectory() as folder:
                path = Path(folder) / 'events.jsonl'
                def check(events):
                    path.write_text(''.join(json.dumps(row) + '\n' for row in events))
                    power_loss_evidence(path, name)
                check(rows)
                for changed in (rows[:-1], rows[:-2] + rows[-1:], rows + rows[-1:]):
                    with self.assertRaises(AssertionError): check(changed)
                for key, value in (('Seed', 0), ('MatchingSyncs', 1), ('Torn', 0),
                                   ('Actions', [dict(Action='unknown')])):
                    changed = json.loads(rows[-1]['detail']); changed[key] = value
                    with self.assertRaises(AssertionError):
                        check(rows[:-1] + [dict(rows[-1], detail=json.dumps(changed))])

    def rows(self):
        detail = json.dumps(dict(command='execsql {SELECT 1}', expected='1', line=1))
        return [dict(sequence=i, kind=kind, id=identity, detail=data, status=status)
                for i, (kind, identity, data, status) in enumerate([
                    ('assertion-start', 'same', detail, ''),
                    ('observation', 'same', '{}', ''),
                    ('assertion-end', 'same', detail, 'passed'),
                    ('complete', '', '0', 'passed')], 1)]

    def inspect(self, rows):
        with tempfile.TemporaryDirectory() as folder:
            path = Path(folder)/'events.jsonl'
            path.write_text(''.join(json.dumps(row)+'\n' for row in rows))
            return assertions(path)

    def test_missing_or_duplicate_events_cannot_receive_completion_credit(self):
        rows = self.rows()
        self.assertEqual(list(self.inspect(rows)), [('same', 1)])
        for at in range(len(rows)):
            with self.assertRaises(AssertionError):
                self.inspect(rows[:at]+rows[at+1:])
        for at in range(len(rows)):
            with self.assertRaises(AssertionError):
                self.inspect(rows[:at]+[rows[at]]+rows[at:])
        missing_observation = rows[:1]+rows[2:]
        for i, row in enumerate(missing_observation, 1): row['sequence'] = i
        with self.assertRaises(AssertionError): self.inspect(missing_observation)

    def test_failures_and_changed_assertions_fail_closed(self):
        for kind in ('source-error', 'unsupported', 'transport-error'):
            rows = self.rows(); rows[1]['kind'] = kind
            with self.assertRaises(AssertionError): self.inspect(rows)
        rows = self.rows(); rows[2]['status'] = 'failed'
        with self.assertRaises(AssertionError): self.inspect(rows)
        rows = self.rows(); rows[2]['detail'] = '{}'
        with self.assertRaises(AssertionError): self.inspect(rows)

    def test_repeated_original_names_retain_distinct_occurrences(self):
        rows = self.rows()[:-1]+self.rows()
        for i, row in enumerate(rows, 1): row['sequence'] = i
        self.assertEqual(list(self.inspect(rows)), [('same', 1), ('same', 2)])

    def test_selection_includes_native_drivers_and_has_no_completion_claim(self):
        selected = selection()
        for source in ('test/waliter.test', 'mptest/config02.test', 'test/tt3_checkpoint.c', 'test/c/malloc1.c'):
            self.assertIn(source, selected)
        ledger = audit()
        self.assertEqual(len(ledger['files']), len(selected))
        self.assertTrue(all('status' not in record for record in ledger['files']))

    def test_fault_credit_requires_every_position_and_successful_terminal(self):
        block = 'storage-ioerr-persistent'
        rows = [dict(kind='fts-fault-block-start', id=block, detail='')]
        for position, hits in ((1, 1), (2, 0)):
            rows.extend([
                dict(kind='fts-fault-start', id='', detail=f'io 1 {position}'),
                dict(kind='fts-fault-stop', id='', detail=f'{hits} 1'),
                dict(kind='assertion-end', id=f'{block}.{position}', status='passed')])
        rows.append(dict(kind='fts-fault-block-end', id=block, detail='0'))
        self.assertEqual(fault_blocks(rows, [block]), 1)
        for at in range(len(rows)):
            with self.assertRaises(ValueError): fault_blocks(rows[:at]+rows[at+1:], [block])
            with self.assertRaises(ValueError): fault_blocks(rows[:at]+[rows[at]]+rows[at:], [block])
        for at, key, value in ((1, 'detail', 'io 1 2'), (4, 'detail', 'io 1 3'),
                               (5, 'detail', '1 2'), (6, 'status', 'failed')):
            changed = [dict(row) for row in rows]
            changed[at][key] = value
            with self.assertRaises(ValueError): fault_blocks(changed, [block])

    def test_fault_protocol_rejects_missing_completion_and_hidden_errors(self):
        with tempfile.TemporaryDirectory() as folder:
            path = Path(folder)/'events.jsonl'
            valid = [dict(sequence=1, kind='complete', status='passed')]
            path.write_text(json.dumps(valid[0])+'\n')
            self.assertEqual(fault_events(path), valid)
            for rows in ([], valid+valid, [dict(sequence=2, kind='complete', status='passed')],
                         [dict(sequence=1, kind='complete', status='failed')]):
                path.write_text(''.join(json.dumps(row)+'\n' for row in rows))
                with self.assertRaises(ValueError): fault_events(path)
            for kind in ('unsupported', 'source-error', 'transport-error'):
                path.write_text(json.dumps(dict(sequence=1, kind=kind))+'\n'+
                               json.dumps(dict(sequence=2, kind='complete', status='passed'))+'\n')
                with self.assertRaises(ValueError): fault_events(path)

    def test_mixed_fault_helpers_keep_repeated_blocks_and_ordinary_assertions(self):
        names = ['malloc-a.transient.0', 'malloc-a.transient.1', 'malloc-a.persistent.0',
                 'malloc-a.persistent.1', 'setup', 'a-oom-transient.1', 'a-oom-transient.2',
                 'malloc-a.transient.0', 'malloc-a.transient.1', 'leak-check']
        self.assertEqual(storage_native_blocks(names), ['malloc-a.transient', 'malloc-a.persistent',
                         'a-oom-transient', 'malloc-a.transient'])
        self.assertEqual([name for name in names if not storage_fault_position(name)], ['setup', 'leak-check'])

    def test_fault_adaptations_fail_on_unreviewed_source_drift(self):
        root = Path(__file__).resolve().parents[2] / 'vendor/sqlite/source'
        for source, marker in [('test/wal4.test', 'if { [file size test.db]!=0 }'),
                               ('test/malloc6.test', 'set sqlite_open_file_count'),
                               ('test/malloc7.test', '$sqlite_open_file_count')]:
            original = (root/source).read_text()
            modern, reason = modern_fault_source(source, original)
            self.assertNotEqual(original, modern)
            self.assertTrue(reason)
            with self.assertRaises(AssertionError): modern_fault_source(source, original.replace(marker, marker[::-1]))
            with self.assertRaises(AssertionError): modern_fault_source(source, original+original)

    def test_per_position_cleanup_cannot_disappear_in_an_allocator_count_mapping(self):
        source = 'test/mallocI.test'
        names = ['mallocI-4.transient.0', 'mallocI-4.0.2', 'mallocI-4.transient.1', 'mallocI-4.1.2', 'setup']
        self.assertEqual(storage_regular_names(source, names), ['setup'])
        for i in (1, 3):
            with self.assertRaises(AssertionError): storage_regular_names(source, names[:i]+names[i+1:])
            with self.assertRaises(AssertionError): storage_regular_names(source, names[:i]+[names[i]]+names[i:])
        rows = [dict(kind='fts-fault-block-start', id='mallocI-4.transient'),
                dict(kind='fts-fault-start', id=''),
                dict(kind='assertion-end', id='mallocI-4.transient.1', status='passed'),
                dict(kind='assertion-end', id='mallocI-4.1.2', status='passed'),
                dict(kind='fts-fault-block-end', id='mallocI-4.transient')]
        self.assertEqual(storage_cleanup_positions(source, rows), 1)
        with self.assertRaises(AssertionError): storage_cleanup_positions(source, rows[:3]+rows[4:])
        with self.assertRaises(AssertionError): storage_cleanup_positions(source, rows[:3]+[rows[3]]+rows[3:])
        rows[3]['status'] = 'failed'
        with self.assertRaises(AssertionError): storage_cleanup_positions(source, rows)

    def test_legacy_io_cannot_claim_a_position_without_setup_arming_and_result(self):
        rows = [dict(kind='fts-fault-block-start', id='3', detail='legacy-ioerr 0 {}'),
                dict(kind='assertion-end', id='3.1.1', status='passed'),
                dict(kind='fts-fault-start', id='3.1.2', detail='io 1 1'),
                dict(kind='assertion-end', id='3.1.2', status='passed'),
                dict(kind='fts-fault-stop', id='', detail='0 0'),
                dict(kind='assertion-end', id='3.1.3', status='passed'),
                dict(kind='fts-fault-block-end', id='3', detail='0')]
        self.assertEqual(fault_blocks(rows, ['3']), 1)
        self.assertEqual(storage_io_positions(rows), 1)
        for i in (1, 3, 5):
            missing = rows[:i] + rows[i+1:]
            with self.assertRaises(AssertionError): storage_io_positions(missing)
            with self.assertRaises(AssertionError): storage_io_positions(rows[:i] + [rows[i]] + rows[i:])
        names = [f'savepointfault-3.{position}.{stage}' for position in (1, 2) for stage in (1, 2, 3)] + ['setup']
        self.assertEqual(storage_native_blocks(names, 'test/savepointfault.test'), ['savepointfault-3'])
        self.assertEqual(storage_regular_names('test/savepointfault.test', names), ['setup'])

    def test_malloc_c_requires_rollback_after_each_reached_fault(self):
        source = 'test/mallocC.test'
        names = ['mallocC-1.1.1', 'mallocC-1.1.2', 'mallocC-1.2.1']
        self.assertEqual(storage_native_blocks(names, source), ['mallocC-1'])
        self.assertEqual(storage_regular_names(source, names + ['setup']), ['setup'])
        for at in range(len(names)):
            with self.assertRaises(AssertionError): storage_regular_names(source, names[:at] + names[at+1:])
            with self.assertRaises(AssertionError): storage_regular_names(source, names[:at] + [names[at]] + names[at:])
        rows = [dict(kind='fts-fault-block-start', id='mallocC-1', detail='legacy-mallocC')]
        for position, hits in ((1, 1), (2, 0)):
            rows.extend([
                dict(kind='fts-fault-start', id='', detail=f'memory 0 {position}'),
                dict(kind='fts-fault-stop', id='', detail=f'{hits} 1'),
                dict(kind='assertion-end', id=f'mallocC-1.{position}.1', status='passed')])
            if hits: rows.append(dict(kind='assertion-end', id=f'mallocC-1.{position}.2', status='passed'))
        rows.append(dict(kind='fts-fault-block-end', id='mallocC-1', detail='0'))
        self.assertEqual(fault_blocks(rows, ['mallocC-1']), 1)
        self.assertEqual(storage_cleanup_positions(source, rows), 1)
        with self.assertRaises(AssertionError): storage_cleanup_positions(source, rows[:4]+rows[5:])
        with self.assertRaises(AssertionError): storage_cleanup_positions(source, rows[:4]+[rows[4]]+rows[4:])
        with self.assertRaises(AssertionError): storage_cleanup_positions(source, rows[:-1])

    def test_incremental_vacuum_keeps_setup_and_every_reopen_integrity_assertion(self):
        source = 'test/incrvacuum_ioerr.test'
        names = ['incrvacuum-ioerr-4.0', 'incrvacuum-ioerr-3.1.1',
                 'incrvacuum-ioerr-2.1.integritycheck', 'incrvacuum-ioerr-3.2.1',
                 'incrvacuum-ioerr-2.2.integritycheck']
        self.assertEqual(storage_regular_names(source, names), ['incrvacuum-ioerr-4.0'])
        for i in (2, 4):
            with self.assertRaises(AssertionError): storage_regular_names(source, names[:i] + names[i+1:])
            with self.assertRaises(AssertionError): storage_regular_names(source, names[:i] + [names[i]] + names[i:])
        block = 'incrvacuum-ioerr-3'
        rows = [dict(kind='fts-fault-block-start', id=block, detail='legacy-ioerr 1 {}')]
        for n, hits in ((1, 1), (2, 0)):
            rows.extend(dict(kind='assertion-end', id=f'{block}.{n}.{stage}', status='passed') for stage in (1, 2))
            rows.append(dict(kind='fts-fault-stop', id='', detail=f'{hits} 1'))
            rows.extend(dict(kind='assertion-end', id=f'{block}.{n}.{stage}', status='passed') for stage in ([3, 6] if hits else [3]))
            rows.append(dict(kind='assertion-end', id=f'incrvacuum-ioerr-2.{n}.integritycheck', status='passed'))
        rows.append(dict(kind='fts-fault-block-end', id=block, detail='0'))
        self.assertEqual(storage_io_positions(rows), 2)
        for i, row in enumerate(rows):
            if row.get('id', '').endswith('integritycheck'):
                with self.assertRaises(AssertionError): storage_io_positions(rows[:i] + rows[i+1:])
                with self.assertRaises(AssertionError): storage_io_positions(rows[:i] + [row] + rows[i:])


if __name__ == '__main__': unittest.main()
