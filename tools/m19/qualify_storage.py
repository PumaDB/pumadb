#!/usr/bin/env python3
"""Admit only complete original and two-policy storage schedule populations."""
import argparse
import collections
import ctypes
from tcl_runtime import library as tcl_library
import hashlib
import json
import re

from admission import ROOT, STATE, sha, sha_text
from port_reopened_schedules import patches
from storage_schedules import modern_source
from syscall_schedule import open_evidence
from timed_lock_schedules import timed_writer_evidence
from incremental_storage_schedule import progress_evidence
from incremental_vacuum_layout import evidence as incremental_layout_evidence
from storage_host import adapt as host_source, native_guarded, verify_population, verify_observation

OWNER = 'tests/PumaDB.SqliteParityTests/Cases/M19StorageScheduleTests.cs'


def thread_evidence(path, name):
    if name == 'walsetlk':
        with path.open() as stream: timed_writer_evidence(map(json.loads, stream))
        return
    if name not in ('thread1', 'thread2'): return
    original = (ROOT/'vendor/sqlite/source/test'/(name+'.test')).read_text()
    expected = re.findall(r'^\s*thread_(\w+)\s+([A-Z*])', original, re.MULTILINE)
    with path.open() as stream:
        rows = [json.loads(row['detail']) for row in map(json.loads, stream)
                if row['kind'] == 'storage-thread-operation']
    assert [(row['method'], row['thread']) for row in rows] == expected, 'Missing or reordered thread operation'
    live = {}
    for row in rows:
        method, identity, result = row['method'], row['thread'], row['result']
        assert result['code'] == 0
        if method == 'halt':
            if identity == '*': live.clear()
            else: del live[identity]
            assert result['liveThreads'] == len(live)
        elif method == 'swap':
            first = next(key for key, value in live.items() if value[0] == result['firstThread'])
            second = next(key for key, value in live.items() if value[0] == result['secondThread'])
            assert first == identity and second != first
            assert [result['beforeFirst'], result['beforeSecond']] == [live[first][1], live[second][1]]
            assert [result['afterFirst'], result['afterSecond']] == [live[second][1], live[first][1]]
            live[first], live[second] = (live[first][0], live[second][1]), (live[second][0], live[first][1])
        else:
            assert result['threadId'] != result['leaderThreadId'], 'SQL ran on the leader thread'
            owner = (result['threadId'], result['owner'])
            if method == 'create':
                assert identity not in live and owner[0] not in [v[0] for v in live.values()]
                assert owner[1] not in [v[1] for v in live.values()]
                live[identity] = owner
            assert live[identity] == owner, 'Live connection ownership changed without a swap'
    assert not live, 'Leaked thread or connection'


def corruption_evidence(path, name, backend):
    if name in ('corruptG', 'corruptN'):
        population = assertions(path)
        managed = backend == 'puma'
        if name == 'corruptG':
            assert population.keys() == {(f'corruptG-{i}', 1) for i in ('1.1', '1.2', '1.3', '1.4', '2.1')}
            for identity in ('1.2', '1.3', '1.4', '2.1'):
                expected = ('0 {{t1abc: Invalid record header length.}}' if managed and identity == '1.3'
                    else '1 {database disk image is malformed}')
                assert population[f'corruptG-{identity}', 1]['expected'] == expected
        else:
            assert len(population) == 17
            assert population['corruptN-4.2', 1]['expected'] == ('1 {database disk image is malformed}' if managed else '0 {}')
            with path.open() as stream:
                checks = [(row['id'], row['detail']) for row in map(json.loads, stream)
                    if row['kind'] == 'storage-corruption-protected-write']
            assert checks == ([('corruptN-4.2', '{1 1 2 2 2 3 3 3 4 4 5 6} {0 0 1}')] if managed else [])
        return
    if name == 'corrupt':
        with path.open() as stream:
            blocks = [row['detail'] for row in map(json.loads, stream) if row['kind'] == 'storage-corruption-block']
        assert blocks == [f'{i} {i*256} 256' for i in range(1,1539)], 'Original block-corruption population changed'
        return
    if name != 'corruptC': return
    mutations = []
    checks = []
    with path.open() as stream:
        for row in map(json.loads, stream):
            if row['kind'] == 'storage-corruption-mutation': mutations.append(row['detail'])
            if row['kind'] == 'storage-corruption-integrity': checks.append((row['id'], row['detail']))
    assert len(mutations) == 9966, 'Original random-corruption population changed'
    assert hashlib.sha256(('\n'.join(mutations) + '\n').encode()).hexdigest() == \
        '3f18d96bafcbf604a5bfe157ad64f1edc8d612dda6a8dad3b661c3e396dc932e', 'Mutation stream changed'
    expected = ('0 {{Invalid B-tree cell offset.}}' if backend == 'puma' else
        '0 {{*** in database main ***\nTree 2 page 2 cell 50: Offset 21124 out of range 540..1020} {database disk image is malformed}}')
    assert checks == [('corruptC-2.2', expected)], 'Missing or changed post-update integrity check'


def assertions(path, *, allow_empty=False):
    """Validate the complete nested assertion protocol without retaining SQL rows."""
    population = {}
    occurrences = collections.Counter()
    stack = []
    complete = False
    with path.open() as stream:
        for sequence, line in enumerate(stream, 1):
            event = json.loads(line)
            assert event['sequence'] == sequence and not complete, 'Event gap or event after completion'
            kind = event['kind']
            assert kind not in ('unsupported', 'source-error', 'transport-error'), event
            if kind == 'assertion-start':
                stack.append((event['id'], json.loads(event['detail']), False))
            elif kind == 'observation' and stack and event['id'] == stack[-1][0]:
                identity, detail, observed = stack.pop()
                assert not observed, 'Duplicate assertion result'
                stack.append((identity, detail, True))
            elif kind == 'assertion-end':
                assert stack and event['status'] == 'passed', 'Unstarted or failed assertion'
                identity, detail, observed = stack.pop()
                assert observed and identity == event['id'] and detail == json.loads(event['detail']), 'Changed assertion or missing observation'
                occurrences[identity] += 1
                population[identity, occurrences[identity]] = detail
            elif kind == 'complete':
                assert not stack and event['status'] == 'passed', 'Incomplete assertion/source'
                complete = True
    assert complete and (population or allow_empty), 'Missing completion or empty source'
    return population


def power_loss_evidence(path, name):
    if name == 'tkt-fc62af4523':
        with path.open() as stream:
            cuts = [row for row in map(json.loads, stream) if row['kind'] == 'storage-ticket-cut']
        assert len(cuts) == 1 and cuts[0]['id'] == 'tkt-fc62af4523.5'
        receipt = json.loads(cuts[0]['detail'])
        assert receipt['pid'] > 0 and receipt['lastCommitPages'] == 0
        if 'method' in receipt:
            assert receipt['method']=='TerminateProcess' and receipt['exitCode']==137
        assert receipt['walBytes'] > 32 and (receipt['walBytes'] - 32) % (receipt['pageSize'] + 24) == 0
        assert receipt['rows']['ErrorCode'] == 0 and [[c['Value'] for c in r] for r in receipt['rows']['Rows']] == \
            [['64', '201', '201', '400', '400']]
        assert all(sql in receipt['sql'] for sql in ('PRAGMA cache_size = 10;', 'BEGIN;',
            'UPDATE t1 SET b = randomblob(400);', 'UPDATE t1 SET a = randomblob(201);'))
        return
    if name in ('trans', 'avtrans'):
        expected = [f'{name}-8.1'] + (['trans-8.4'] if name == 'trans' else [])
        with path.open() as stream:
            cuts = [row for row in map(json.loads, stream) if row['kind'] == 'storage-process-cut']
        assert [row['id'] for row in cuts] == expected, 'Missing or repeated abandoned writer'
        processes = set()
        for cut in cuts:
            match = re.fullmatch(r'pid ([1-9][0-9]*) signal (?:SIGKILL|TerminateProcess) flushedWalBytes ([0-9]+) rows \{(.*)\} sql \{(.*)\}',
                                 cut['detail'], re.DOTALL)
            assert match, 'Missing actual process-cut receipt'
            pid, extent, response, sql = match.groups()
            assert pid not in processes and int(extent) > 32
            processes.add(pid)
            response = json.loads(response)
            assert response['ErrorCode'] == 0 and [[(c['Type'], c['Value']) for c in r] for r in response['Rows']] == \
                [[('integer', '0')], [('integer', '1001')]], 'Incomplete abandoned transaction'
            assert 'BEGIN;' in sql and 'CREATE TABLE t3 AS SELECT * FROM t2;' in sql and 'DELETE FROM t2;' in sql
        return
    if name not in ('walcrash3', 'walcrash4'): return
    cuts = {}
    native_checks = []
    with path.open() as stream:
        for row in map(json.loads, stream):
            if row['kind'] == 'storage-power-loss-native-integrity':
                assert row['detail'] == 'ok'
                native_checks.append(row['id'])
            if row['kind'] != 'storage-power-loss': continue
            record = json.loads(row['detail'])
            assert row['id'] not in cuts
            assert record['SectorSize'] == 4096 and record['Characteristics'] == 0
            assert record['PendingEntries'] == len(record['Actions']) == record['Written'] + record['Omitted'] + record['Torn']
            assert record['MatchingSyncs'] == (2 if name == 'walcrash3' else 0), 'Wrong original crash boundary'
            actions = collections.Counter(action['Action'] for action in record['Actions'])
            assert not actions.keys() - {'write', 'omit', 'tear'}
            assert [actions[action] for action in ('write', 'omit', 'tear')] == [record[key] for key in ('Written', 'Omitted', 'Torn')]
            cuts[row['id']] = record
    expected = ({f'walcrash3-2.{seed}.1': seed for seed in range(2, 10000)} if name == 'walcrash3' else
        {f'walcrash4-1.nExtra={n}.i={i}.1': n * 10 + i + 1 for n in range(10) for i in range(10)})
    assert cuts.keys() == expected.keys() and collections.Counter(native_checks) == collections.Counter(expected.keys())
    assert all(cuts[identity]['Seed'] == seed for identity, seed in expected.items())


def qualify(report_path, selected):
    report = json.loads(report_path.read_text())
    assert report['kind'] == 'storage-complete-schedules' and report['completed']
    harness = report_path.parent/'harness'
    for path, digest in report['harnessFiles'].items():
        assert sha(harness/path) == digest, path
    assert sha(harness/'worker/PumaDB.dll') == report['engineSha256']
    profile = harness/'native-profile.json'
    windows = profile.is_file() and json.loads(profile.read_text()).get('platform') == 'Windows'
    if windows:
        assert 'native-profile.json' in report['harnessFiles']
        assert 'storage-windows-contracts.json' in report['harnessFiles']
        contract = harness/'storage-windows-contracts.json'
        canonical = {owner['path']: owner for owner in json.loads((STATE/'storage-schedules.json').read_text())['files']}
    tcl = tcl_library()
    tcl.Tcl_CommandComplete.argtypes = [ctypes.c_char_p]
    tcl.Tcl_CommandComplete.restype = ctypes.c_int
    owners = []
    for path in selected:
        original = (ROOT/'vendor/sqlite/source'/path).read_text()
        name = path.split('/')[-1].removesuffix('.test')
        modern, note, exclusions = modern_source(name, original)
        if windows:
            assert sha_text(original) == canonical[path]['sourceSha256']
            assert sha_text(modern) == canonical[path]['modernSourceSha256']
            modern = host_source(modern, path, True, contract)
        runs = [r for r in report['runs'] if r['path'] == path]
        assert len(runs) == 3 and {r['mode'] for r in runs} == {'original', 'Normal', 'Full'}, path
        populations = {}
        evidence = []
        for run in runs:
            mode = run['mode']
            script = original if mode == 'original' else modern
            assert run['sourceSha256'] == sha_text(script)
            assert [b['backend'] for b in run['backends']] == (['native'] if mode == 'original' else ['native', 'puma'])
            for result in run['backends']:
                key = mode+'/'+result['backend']
                host_guard = windows and native_guarded(path, key)
                assert result['complete'] and result['exitCode'] == 0
                assert result['executed'] == 0 if host_guard else result['executed'] > 0
                assert not any(result.get(k) for k in ('failed', 'unsupported', 'limit', 'protocolError', 'excluded'))
                events = ROOT/result['events']
                assert sha(events) == result['eventsSha256']
                assert sha(events.parent.parent/(name+'.test')) == sha_text(script)
                population = assertions(events, allow_empty=host_guard)
                if result['backend'] == 'puma':
                    power_loss_evidence(events, name)
                    thread_evidence(events, name)
                    if name == 'syscall':
                        with events.open() as stream: open_evidence(map(json.loads, stream))
                if mode != 'original': corruption_evidence(events, name, result['backend'])
                if mode != 'original' and name == 'io':
                    from io_traffic_schedule import evidence as io_evidence
                    with events.open() as stream: io_evidence(list(map(json.loads,stream)),mode)
                if mode != 'original' and name == 'shared':
                    from shared_full_schedule import evidence as shared_evidence
                    with events.open() as stream: shared_evidence(list(map(json.loads,stream)))
                if mode != 'original' and name == 'pager1':
                    from pager_one_schedule import evidence as pager_evidence
                    with events.open() as stream: pager_evidence(list(map(json.loads,stream)), result['backend']=='puma', windows)
                if mode != 'original' and name == 'crash8':
                    from multi_crash_schedule import evidence as multi_evidence
                    with events.open() as stream: multi_evidence(list(map(json.loads,stream)),result['backend']=='puma',windows)
                if mode != 'original' and name in ('crash2','crash3','crash6','crash7','walcrash'):
                    from sector_crash_schedule import positions as sector_positions
                    with events.open() as stream:
                        records=[row for row in map(json.loads,stream) if row['kind'].startswith('storage-')]
                    sector_positions(records, result['backend']=='puma', name)
                    if name=='crash3' and result['backend']=='native':
                        from build_crash_fixture import evidence as helper_evidence
                        helper_evidence(records,harness)
                if mode != 'original' and name == 'incrvacuum':
                    with events.open() as stream: progress_evidence(map(json.loads, stream))
                if mode != 'original' and name == 'incrvacuum2':
                    with events.open() as stream: incremental_layout_evidence(map(json.loads, stream), result['backend']=='puma', mode)
                if windows and mode != 'original' and result['backend'] == 'native' and name in (
                        'savepoint4','crash4','crash2','crash3','crash6','crash7','walcrash','pagerfault','crash8','crash'):
                    from build_crash_fixture import host_evidence
                    with events.open() as stream: host_evidence(map(json.loads, stream), harness)
                assert len(population) == result['executed'] == result['discovered'] == result['passed']
                populations[key] = population
                evidence.append(dict(profile=key, events=result['events'], sha256=result['eventsSha256'], assertions=len(population)))
        if windows:
            owner = canonical[path]
            for key, population in populations.items():
                verify_population(owner, population, key)
                for item in owner['cases']:
                    identity = item['id'], item['occurrence']
                    if identity in population:
                        verify_observation(path, item['id'], key, population[identity], item['observations'][key], contract,
                            original=populations['original/native'].get(identity))
            # A host receipt supplements the portable ledger. In particular, an
            # original Unix-only assertion may have an applicable WAL owner on
            # Windows; do not invent an original execution or discard that owner.
            retained = populations['Normal/puma']
            assert all(p.keys() == retained.keys() for key, p in populations.items()
                if key != 'original/native' and not native_guarded(path, key))
            owners.append(dict(path=path, sourceSha256=sha_text(original), owner=OWNER,
                hostPlatform='Windows', hostContractSha256=sha(contract),
                originalCount=len(populations['original/native']), retainedCount=len(retained),
                nativeUnavailableProfiles=[key for key in populations if native_guarded(path, key)],
                cases=[item for item in owner['cases'] if (item['id'], item['occurrence']) in retained],
                hostExcluded=[dict(id=item['id'], occurrence=item['occurrence'],
                    reason='Explicit non-Windows branch in the pinned original and retained WAL source')
                    for item in owner['cases'] if (item['id'], item['occurrence']) not in retained],
                evidence=dict(report=report_path.relative_to(ROOT).as_posix(), reportSha256=sha(report_path),
                    engineSha256=report['engineSha256'], populations=evidence)))
            continue
        old = populations['original/native']
        if name == 'pager1':
            from pager_one_schedule import pathname_names
            reason = exclusions.pop('@pager1-16.1')
            exclusions.update({identity: reason for identity in pathname_names([identity for identity, _ in old])})
        retained = populations['Normal/native']
        missing = old.keys() - retained.keys()
        assert {identity for identity, _ in missing} == exclusions.keys() and not retained.keys() - old.keys()
        assert all(p.keys() == retained.keys() for key, p in populations.items() if key != 'original/native')
        lines = original.split('\n')
        def span(first, last):
            return dict(startLine=first, endLine=last, sha256=sha_text('\n'.join(lines[first-1:last])+'\n'))
        cases = []
        for identity in retained:
            prior = old[identity]
            first = last = prior['line']
            assert 0 < first <= len(lines), identity
            while not tcl.Tcl_CommandComplete(('\n'.join(lines[first-1:last])+'\n').encode()):
                last += 1
                assert last <= len(lines), identity
            observations = {key: dict(commandSha256=sha_text(p[identity]['command']), expected=p[identity]['expected'])
                            for key, p in populations.items()}
            if name == 'e_vacuum' and identity[0] in ('e_vacuum-1.1.1.3', 'e_vacuum-1.1.3.3'):
                # Random indexed payloads change the original physical extent.
                # Its unchanged Tcl assertion still compares the real freelist
                # against that run's measured file pages minus live/map pages.
                observations['original/native']['expectedExpression'] = '$freelist'
            cases.append(dict(id=identity[0], occurrence=identity[1], span=span(first,last),
                observations=observations,
                parameters=[dict(durability=mode, managedTest=f'M19Storage[{name}/{identity[0]}/{identity[1]}:{mode}]')
                            for mode in ('Normal','Full')]))
        helpers = []
        if name == 'incrvacuum2':
            helper = ROOT/'vendor/sqlite/source/test/wal_common.tcl'
            helpers.append(dict(path='test/wal_common.tcl', sourceSha256=sha(helper), startLine=1,
                endLine=len(helper.read_text().splitlines()), sha256=sha(helper)))
        if name == 'walsetlk':
            helper = ROOT/'vendor/sqlite/source/test/lock_common.tcl'
            helpers.append(dict(path='test/lock_common.tcl', sourceSha256=sha(helper), startLine=1,
                endLine=len(helper.read_text().splitlines()), sha256=sha(helper)))
        if name == 'syscall':
            helper = ROOT/'vendor/sqlite/source/src/test_syscall.c'
            helpers.append(dict(path='src/test_syscall.c', sourceSha256=sha(helper), startLine=1,
                endLine=len(helper.read_text().splitlines()), sha256=sha(helper)))
        if name in ('walcrash3', 'walcrash4'):
            helper = ROOT/'vendor/sqlite/source/src/test6.c'
            helpers.append(dict(path='src/test6.c', sourceSha256=sha(helper), startLine=1,
                endLine=len(helper.read_text().splitlines()), sha256=sha(helper)))
        if name == 'varint':
            helper = ROOT/'vendor/sqlite/source/src/test3.c'
            lines3 = helper.read_text().splitlines(keepends=True)
            helpers.append(dict(path='src/test3.c', sourceSha256=sha(helper), startLine=425,
                endLine=507, sha256=sha_text(''.join(lines3[424:507]))))
        if name in ('thread1', 'thread2'):
            helper = ROOT/'vendor/sqlite/source/src/test4.c'
            helpers.append(dict(path='src/test4.c', sourceSha256=sha(helper), startLine=1,
                endLine=len(helper.read_text().splitlines()), sha256=sha(helper)))
        owners.append(dict(path=path, sourceSha256=sha_text(original), owner=OWNER,
            setup=[span(1,len(original.splitlines()))], helpers=helpers, nativeProfile='sqlite-default',
            originalCount=len(old), retainedCount=len(retained), patches=patches(original,modern),
            # The first complete savepoint6 capture predates lane metadata.
            # Its 4x1000 full schedules used the large lane; retain that bound
            # for replay without modifying the historical capture receipt.
            modernSourceSha256=sha_text(modern), timeoutSeconds=report.get('timeoutSeconds', 14400 if name == 'savepoint6' else 600), adaptation=note, cases=cases,
            excluded=[dict(id=identity[0],occurrence=identity[1],reason=exclusions[identity[0]]) for identity in sorted(missing)],
            evidence=dict(report=report_path.relative_to(ROOT).as_posix(), reportSha256=sha(report_path),
                          engineSha256=report['engineSha256'], populations=evidence)))
    return owners


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('report')
    parser.add_argument('sources', nargs='+')
    parser.add_argument('--admit', action='store_true')
    args = parser.parse_args()
    owners = qualify(ROOT/args.report, args.sources)
    if args.admit:
        assert not any(owner.get('hostPlatform') for owner in owners), 'Host qualification supplements cannot replace the portable source ledger'
        path = STATE/'storage-schedules.json'
        ledger = json.loads(path.read_text()) if path.exists() else dict(schemaVersion=1,files=[])
        for owner in owners:
            ledger['files'] = [r for r in ledger['files'] if r['path'] != owner['path']] + [owner]
        ledger['files'].sort(key=lambda r:r['path'])
        path.write_text(json.dumps(ledger,indent=2)+'\n')
    print(json.dumps(dict(sources=len(owners), originalAssertions=sum(o['originalCount'] for o in owners),
        retainedAssertions=sum(o['retainedCount'] for o in owners), managedPolicyCases=2*sum(o['retainedCount'] for o in owners))))


if __name__ == '__main__':
    main()
