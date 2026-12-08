"""Exact Windows adaptations of already reviewed, complete WAL schedules.

Canonical source/patch ledgers remain portable. This separate host contract
pins their input and describes each additional Windows fixture change.
"""
import hashlib
import json
import re
from pathlib import Path

CONTRACT = Path(__file__).resolve().parents[2]/'tests/PumaDB.SqliteParityTests/UpstreamM19/storage-windows-contracts.json'


def adapt(source, path, windows, contract=CONTRACT):
    if not windows:
        return source
    owner = next((item for item in json.loads(contract.read_text())['files'] if item['path'] == path), None)
    if owner is None:
        return source
    assert hashlib.sha256(source.encode()).hexdigest() == owner['modernSourceSha256'], 'Windows storage input drift'
    for patch in owner['patches']:
        assert source.count(patch['old']) == patch['count'], 'Windows storage patch population drift'
        source = source.replace(patch['old'], patch['new'])
    return source


def guarded(path, identity, profile):
    patterns = {
        'test/avtrans.test': r'^avtrans-9\.\d+\.[45]-\d+$',
        'test/trans.test': r'^trans-9\.\d+\.[45]-\d+$',
        'test/crash8.test': r'^crash8-5\.[1-9]\.[12]$',
        'test/exclusive.test': r'^exclusive-3\.[0-6]$',
        'test/lock.test': r'^lock-1\.22$',
        'test/nockpt.test': r'^nockpt-2\.[0-5]$',
        'test/shared6.test': r'^shared6-2\.(?:[1-5]|X)$',
        'test/wal2.test': r'^wal2-1[23]\.',
        'test/pager1.test': r'^pager1-(?:13\.[12]\.2\.\d+\.[1-4]|13\.2\.1|31\.1|33\.[12])$',
    }
    if re.search(patterns.get(path, r'(?!)'), identity):
        return True
    if profile == 'original/native':
        return bool(re.search({
            'test/pager1.test': r'^pager1\.4\.2\.[2-5]$',
            'test/io.test': r'^io-4\.2\.2$',
            'test/rollback.test': r'^rollback-2\.[1-4]$',
        }.get(path, r'(?!)'), identity))
    return False


def native_guarded(path, profile):
    """Windows-only native helpers; never remove the managed counterparts."""
    return ((path in ('test/lock5.test', 'test/unixexcl.test') and profile == 'original/native') or
            (path in ('test/thread1.test', 'test/thread2.test', 'test/wal64k.test') and profile.endswith('/native')))


def verify_linux_locking_population(owner, population, profile):
    """The default Linux native reference lacks only the optional flock branch."""
    assert owner['path'] == 'test/lock5.test'
    expected = {(case['id'], case['occurrence']) for case in owner['cases']}
    if profile == 'original/native':
        expected.update((case['id'], case['occurrence']) for case in owner['excluded'])
        guarded = {(f'lock5-flock.{i}', 1) for i in range(1, 13)} | {('lock5-flock.10', 2)}
        assert len(expected) == 36 and guarded <= expected
        expected -= guarded
    else:
        assert profile in ('Normal/native', 'Full/native', 'Normal/puma', 'Full/puma')
        assert len(expected) == 30
    assert population.keys() == expected, ('Linux locking population drift', profile,
        sorted(expected - population.keys())[:10], sorted(population.keys() - expected)[:10])


def verify_population(owner, population, profile):
    """Project only reviewed original host guards, never observed omissions."""
    path = owner['path']
    expected = {(case['id'], case['occurrence']) for case in owner['cases']}
    if profile == 'original/native':
        expected.update((case['id'], case['occurrence']) for case in owner['excluded'])
        if path == 'test/pragma.test':
            expected.update((f'pragma-20.{i}', 1) for i in range(1, 9))
        if path == 'test/pager1.test':
            from pager_one_schedule import pathname_names
            expected = {key for key in expected if not key[0].startswith('pager1-16.1.')}
            actual = {key for key in population if key[0].startswith('pager1-16.1.')}
            assert len(actual) == 25 and all(key[1] == 1 for key in actual)
            assert set(pathname_names([key[0] for key in actual])) == {key[0] for key in actual}
            expected.update(actual)
    # Windows lacks the original Unix VFS, syscall and legacy thread helpers.
    # Execute the native guards, but preserve every managed WAL/thread owner.
    if native_guarded(path, profile):
        expected.clear()
    expected = {key for key in expected if not guarded(path, key[0], profile)}
    assert population.keys() == expected, ('Windows storage population drift', path, profile,
        sorted(expected - population.keys())[:10], sorted(population.keys() - expected)[:10])


def verify_observation(path, identity, profile, actual, canonical, contract=CONTRACT, original=None):
    command, expected = actual['command'], canonical['expected']
    owner = next((item for item in json.loads(contract.read_text())['files'] if item['path'] == path), None)
    matches = [] if owner is None else [item for item in owner['assertions']
        if item['id'] == identity and profile in item['profiles']]
    assert len(matches) <= 1
    if matches:
        change = matches[0]
        expected = change.get('expected', expected)
        if 'commandRemove' in change:
            assert command.count(change['commandRemove']) == 1
            command = command.replace(change['commandRemove'], '')
    if path == 'test/walcrash4.test' and identity.endswith('.1'):
        assert expected == '1 {child process exited abnormally}'
        expected = '1 {child killed: unknown signal}'
    assert hashlib.sha256(command.encode()).hexdigest() == canonical['commandSha256'], (path, identity, profile)
    if path == 'test/vtab2.test' and identity == 'vtab2-2.3':
        # Every host/backend must match the complete golden computed by the
        # pinned original from the same host's Tcl variables.
        assert original is not None
        expected = original['expected']
        assert 'tcl_patchLevel ' in expected and 'tcl_version ' in expected
        assert actual['expected'] == expected, (path, identity, profile)
    elif 'expectedExpression' in canonical:
        assert (path, profile, identity, canonical['expectedExpression']) in (
            ('test/e_vacuum.test', 'original/native', 'e_vacuum-1.1.1.3', '$freelist'),
            ('test/e_vacuum.test', 'original/native', 'e_vacuum-1.1.3.3', '$freelist'))
        assert int(actual['expected']) > 0
    else:
        assert actual['expected'] == expected, (path, identity, profile, actual['expected'], expected)
