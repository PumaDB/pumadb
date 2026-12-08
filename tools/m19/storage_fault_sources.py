"""Reviewed originals for the independent managed storage resource model."""
import re
from ioerr2_schedule import (modern_source as ioerr2_source, native_positions as ioerr2_native,
    cleanup_positions as ioerr2_cleanup, EXCLUDED as IOERR2_EXCLUDED, ROLLBACK_BLOCKS as IOERR2_BLOCKS)
from backup_fault_schedule import backup_ioerr, native_backup_blocks, backup_positions
from legacy_storage_faults import (SOURCES as EARLY_STORAGE, native_positions as early_native_positions,
    modern_source as early_storage_source, cleanup_positions as early_cleanup_positions)
from vacuum3_storage import vacuum_three
import optional_vfs_storage
import shared_fault_schedule
import ioerr_storage_schedule
import system_fault_schedule
import malloc_storage_schedule
import malloc3_storage_schedule
import pager_fault_schedule
import misc_storage_schedule

LEGACY_STORAGE = tuple('test/'+name+'.test' for name in (
    'malloc', 'malloc3', 'malloc6', 'malloc7', 'malloc8', 'malloc9', 'mallocA', 'mallocB',
    'mallocE', 'mallocF', 'mallocG', 'mallocH', 'wherefault',
    'mallocD', 'mallocI', 'mallocJ', 'altermalloc', 'attachmalloc', 'vtab_err', 'savepointfault',
    'fkey_malloc', 'incrblob_err', 'mallocK', 'backup_malloc', 'mallocC', 'autovacuum_ioerr2', 'ioerr3', 'incrvacuum_ioerr', 'ioerr4', 'tableapi'))

LEGACY_IO_BLOCKS = {
    misc_storage_schedule.PATH: misc_storage_schedule.BLOCKS,
    'test/vtab_err.test': ('vtab_err-1',),
    'test/savepointfault.test': ('savepointfault-3',),
    'test/incrblob_err.test': tuple('incrblob_err-' + str(n) for n in range(4, 9)),
    'test/autovacuum_ioerr2.test': tuple('autovacuum-ioerr2-' + str(n) for n in range(1, 5)),
    'test/ioerr3.test': ('ioerr3-1', 'ioerr3-2'),
    'test/ioerr4.test': ('ioerr4-2',),
    'test/ioerr2.test': ('ioerr2-7',),
    'test/incrvacuum_ioerr.test': tuple('incrvacuum-ioerr-' + str(n) for n in range(1, 5)),
    'test/vacuum3.test': tuple('vacuum3-ioerr-' + str(n) for n in range(1, 5)),
    shared_fault_schedule.PATH: shared_fault_schedule.IO_BLOCKS,
    ioerr_storage_schedule.PATH: ioerr_storage_schedule.BLOCKS,
}

# This list enables discovery/execution, not completion credit. Native allocator
# schedules must pass independently, and every managed fault block must reach
# its terminal successful iteration before a source receives an owner.
SOURCES = tuple('test/'+name+'.test' for name in (
    'aggfault', 'checkfault', 'existsfault', 'exprfault2', 'filterfault',
    'insertfault', 'notnullfault', 'schemafault', 'valuesfault', 'pragmafault',
    'mmapfault', 'collate1', 'backup_ioerr',
    'alterfault', 'cffault', 'exprfault', 'incrblobfault',
    'returningfault', 'rollbackfault', 'rowvaluefault', 'unionallfault',
    'upfromfault', 'upsertfault', 'zeroblobfault',
    'gcfault', 'instrfault', 'tempfault', 'withM', 'walrofault', 'walseh1',
    'mallocL', 'mallocM', 'wal4',
    'altermalloc2', 'altermalloc3', 'btreefault', 'walfault', 'walfault2', 'tkt-313723c356', 'tkt-9f2eb3abac', 'pagerfault', 'misc7', 'pagerfault2', 'sortfault', 'windowfault', 'indexfault',
)) + LEGACY_STORAGE + EARLY_STORAGE + ('test/temptrigfault.tes', 'test/ioerr2.test', 'test/vacuum3.test', shared_fault_schedule.PATH, ioerr_storage_schedule.PATH, system_fault_schedule.PATH) + optional_vfs_storage.SOURCES


def check_temp_trigger_original(control, log, windows):
    """Retain the unchanged original's reviewed allocator-dependent host result."""
    expected = [] if windows else ['temptrigfault-3.x.1', 'temptrigfault-3.x.2']
    failed = re.findall(r'^! ([^ ]+) expected:', log, re.MULTILINE)
    assert (control['complete'] and not control['limit'] and
            control['exitCode'] == (1 if expected else 0) and
            control['errors'] == len(expected) and failed == expected), \
        'Original native failure changed; re-review allocation-neutral expectation'


def storage_fault_position(name, source=None):
    if source == 'test/backup_ioerr.test':
        return bool(re.fullmatch(r'backup_ioerr-(?:[2-9]|1[0-3])\.\d+\.\d+', name))
    io = LEGACY_IO_BLOCKS.get(source, ())
    if any(name.startswith(block + '.') for block in io):
        return any(re.fullmatch(re.escape(block) + r'\.\d+\.[1-6]', name) for block in io)
    return bool(re.fullmatch(r'.+-(?:oom|ioerr|shmerr|seh|full|fullerr|cantopen|interrupt|tmpread|custom|vfsfault)[\w-]*\.\d+', name) or
                source == 'test/mallocC.test' and re.fullmatch(r'mallocC-1\.\d+\.[12]', name) or
                re.fullmatch(r'.+\.(?:transient|persistent|ridiculous)\.\d+(?:\.\d+)?', name) or
                any(re.fullmatch(re.escape(block) + r'\.\d+\.[1-6]', name) for block in LEGACY_IO_BLOCKS.get(source, ())))


def storage_native_blocks(names, source=None):
    """Keep repeated block invocations and mixed old/new helper populations."""
    if source == 'test/backup_ioerr.test': return native_backup_blocks(names)
    if source in EARLY_STORAGE: return early_native_positions(source, names)[0]
    if source == malloc3_storage_schedule.PATH: return malloc3_storage_schedule.native_program(names)[0]
    result = []
    previous = None
    for name in names:
        if source == 'test/mallocC.test':
            if name == 'mallocC-1.1.1': result.append('mallocC-1')
            continue
        io = next((match for block in LEGACY_IO_BLOCKS.get(source, ())
                   if (match := re.fullmatch('(' + re.escape(block) + r')\.(\d+)\.1', name))), None)
        if io:
            block, position = io[1], int(io[2])
            if previous is None or previous[0] != block or position <= previous[1]: result.append(block)
            previous = (block, position)
            continue
        legacy = re.fullmatch(r'(.+\.(?:transient|persistent|ridiculous))\.(\d+)', name)
        if legacy:
            block, position = legacy[1], int(legacy[2])
            if previous is None or previous[0] != block or position <= previous[1]: result.append(block)
            previous = (block, position)
        else:
            modern = re.fullmatch(r'(.+-(?:oom|ioerr|shmerr|seh|full|fullerr|cantopen|interrupt|tmpread|custom|vfsfault)[\w-]*)\.1', name)
            if modern:
                result.append(modern[1])
                previous = None
    if source == 'test/ioerr2.test': result = ioerr2_native(names)[0] + result
    return result


def storage_excluded_fault_blocks(source, blocks):
    if source == pager_fault_schedule.PATH: return pager_fault_schedule.excluded_blocks(blocks)
    if source == malloc_storage_schedule.PATH: return malloc_storage_schedule.excluded_blocks(blocks)
    if source == ioerr_storage_schedule.PATH:
        return {b:ioerr_storage_schedule.EXCLUDED[b] for b in blocks if b in ioerr_storage_schedule.EXCLUDED}
    if source == shared_fault_schedule.PATH:
        return {block: 'Native shared-cache global selector and deprecated thread cleanup; no managed cache registry or resource equivalent.'
                for block in blocks if block.startswith('shared_err-6.')}
    if source in optional_vfs_storage.SOURCES:
        return optional_vfs_storage.excluded_blocks(source, blocks)
    if source != 'test/walfault.test': return {}
    return {block: 'The complete body only switches an exclusive WAL database to rollback journal DELETE; journal-mode switching is outside the product scope. Adjacent exclusive-locking SQL, recovery and writes remain retained.'
            for block in blocks if block.startswith('walfault-13.2-')}


def storage_regular_names(source, names, windows=False):
    """Validate per-position cleanup separately from native allocation counts."""
    if source == misc_storage_schedule.PATH:
        descriptors=set(misc_storage_schedule.native_descriptor_names(names,windows))
        names=[n for n in names if n not in descriptors and n not in misc_storage_schedule.EXCLUDED]
    if source in EARLY_STORAGE:
        _, positions = early_native_positions(source, names)
        return [name for name in names if name not in positions]
    if source == 'test/ioerr2.test':
        _, selected = ioerr2_native(names)
        names = [name for name in names if name not in selected and name not in IOERR2_EXCLUDED]
    if source == malloc3_storage_schedule.PATH:
        malloc3_storage_schedule.native_program(names)
        return []
    cleanup = set()
    if source == malloc_storage_schedule.PATH: cleanup.update(malloc_storage_schedule.native_cleanup(names))
    if source == 'test/incrvacuum_ioerr.test':
        positions = [int(m[1]) for name in names if (m := re.fullmatch(r'incrvacuum-ioerr-3\.(\d+)\.1', name))]
        cleanups = [(i, int(m[1])) for i, name in enumerate(names)
                    if (m := re.fullmatch(r'incrvacuum-ioerr-2\.(\d+)\.integritycheck', name))]
        assert positions and positions == list(range(1, len(positions) + 1))
        assert [n for _, n in cleanups] == positions, 'Missing or duplicate native incremental-vacuum cleanup'
        cleanup.update(i for i, _ in cleanups)
    if source == 'test/mallocC.test':
        positions = [n for n in names if re.fullmatch(r'mallocC-1\.\d+\.[12]', n)]
        count = (len(positions) + 1) // 2
        expected = [f'mallocC-1.{n}.{stage}' for n in range(1, count + 1)
                    for stage in ((1, 2) if n < count else (1,))]
        assert count > 1 and positions == expected, 'Missing or extra native mallocC cleanup position'
    if source == 'test/mallocI.test':
        for i, name in enumerate(names):
            match = re.fullmatch(r'mallocI-4\.(?:transient|persistent)\.(\d+)', name)
            if match:
                assert i + 1 < len(names) and names[i + 1] == f'mallocI-4.{match[1]}.2', 'Missing native cleanup assertion'
                cleanup.add(i + 1)
            if re.fullmatch(r'mallocI-4\.\d+\.2', name):
                assert i in cleanup, 'Extra native cleanup assertion'
        assert cleanup, 'No native cleanup positions'
    if source == shared_fault_schedule.PATH:
        cleanup.update(shared_fault_schedule.native_cleanup(names))
    ordinary = [name for i, name in enumerate(names) if i not in cleanup and not storage_fault_position(name, source)]
    if source in optional_vfs_storage.SOURCES:
        return [name for name in ordinary if optional_vfs_storage.regular_boundary(source, name) is None]
    return ordinary


def storage_excluded_regular(source, names):
    if source == misc_storage_schedule.PATH: return {n:r for n,r in misc_storage_schedule.EXCLUDED.items() if n in names}
    if source == 'test/ioerr2.test': return IOERR2_EXCLUDED
    if source in optional_vfs_storage.SOURCES:
        return {name: reason for name in names if not storage_fault_position(name, source)
                and (reason := optional_vfs_storage.regular_boundary(source, name)) is not None}
    return {}


def storage_io_positions(rows):
    """Legacy I/O setup, arming and result checks must all survive translation."""
    active = None
    stages = []
    checksum = False
    hits = 0
    position = 0
    count = 0
    def expected_stages():
        return ([1, 2, 3, 6] if checksum and hits else [1, 2, 3]) + (['cleanup'] if active == 'incrvacuum-ioerr-3' else
            [4,5] if active in ioerr_storage_schedule.BLOCKS else [])
    for row in rows:
        kind, identity = row['kind'], row.get('id', '')
        if kind == 'fts-fault-block-start':
            active = identity if row.get('detail', '').startswith('legacy-ioerr ') else None
            if active:
                checksum = row['detail'].split()[1] == '1'
                stages = []; position = 0
        elif active and kind == 'fts-fault-stop':
            hits = int(row['detail'].split()[0])
        elif active and kind == 'assertion-end':
            if active in shared_fault_schedule.IO_BLOCKS and shared_fault_schedule.cleanup_identity(identity):
                # The independent shared-reader validator checks every one of
                # these cleanup stages after this generic three-stage protocol.
                assert row['status'] == 'passed'
                continue
            if active == 'incrvacuum-ioerr-3' and identity == f'incrvacuum-ioerr-2.{position}.integritycheck':
                assert row['status'] == 'passed' and stages == expected_stages()[:-1], 'Invalid incremental-vacuum cleanup order'
                stages.append('cleanup')
                continue
            match = re.fullmatch(re.escape(active) + r'\.(\d+)\.([1-6])', identity)
            assert match and row['status'] == 'passed', 'Unowned or failed legacy I/O assertion'
            n, stage = int(match[1]), int(match[2])
            if stage == 1:
                if position: assert stages == expected_stages()
                assert n == position + 1
                position = n; stages = []
                count += 1
            assert n == position and stage not in stages
            stages.append(stage)
        elif active and kind == 'fts-fault-block-end':
            assert position and stages == expected_stages(), 'Missing legacy I/O stage'
            active = None
    assert active is None, 'Unfinished legacy I/O block'
    return count


def storage_cleanup_positions(source, rows, windows=False):
    if source == misc_storage_schedule.PATH: return misc_storage_schedule.evidence(rows,windows)
    if source == pager_fault_schedule.PATH: return pager_fault_schedule.evidence(rows)
    if source == malloc3_storage_schedule.PATH: return malloc3_storage_schedule.cleanup_positions(rows)
    if source == malloc_storage_schedule.PATH: return malloc_storage_schedule.cleanup_positions(rows)
    if source == system_fault_schedule.PATH: return system_fault_schedule.evidence(rows)
    if source == shared_fault_schedule.PATH: return shared_fault_schedule.cleanup_positions(rows)
    if source in EARLY_STORAGE: return early_cleanup_positions(source, rows)
    if source == 'test/ioerr2.test': return ioerr2_cleanup(rows)
    if source == 'test/backup_ioerr.test': return backup_positions(rows)
    if source == 'test/mallocC.test':
        active = False
        expected = None
        hits = 0
        count = 0
        for row in rows:
            kind, identity = row['kind'], row.get('id', '')
            if kind == 'fts-fault-block-start':
                assert identity == 'mallocC-1' and not active
                active = True
            elif kind == 'fts-fault-stop':
                hits = int(row['detail'].split()[0])
            elif kind == 'assertion-end' and active:
                assert row['status'] == 'passed'
                if expected is not None:
                    assert identity == expected, 'Missing managed mallocC rollback assertion'
                    expected = None
                    count += 1
                else:
                    match = re.fullmatch(r'mallocC-1\.(\d+)\.1', identity)
                    assert match, 'Extra managed mallocC cleanup assertion'
                    if hits: expected = f'mallocC-1.{match[1]}.2'
            elif kind in ('fts-fault-start', 'fts-fault-block-end', 'complete'):
                assert expected is None, 'Managed mallocC rollback omitted'
                if kind == 'fts-fault-block-end': active = False
        assert not active and expected is None and count > 0, 'Missing mallocC fault cleanup population'
        return count
    if source != 'test/mallocI.test':
        return 0
    active = None
    expected = None
    count = 0
    for row in rows:
        kind, identity = row['kind'], row.get('id', '')
        if kind == 'fts-fault-block-start':
            assert expected is None
            active = identity if identity in ('mallocI-4.transient', 'mallocI-4.persistent') else None
        elif kind == 'assertion-end':
            if expected is not None:
                assert identity == expected and row['status'] == 'passed', 'Missing or failed managed cleanup assertion'
                expected = None
                count += 1
            elif active and identity.startswith(active + '.'):
                position = int(identity[len(active) + 1:])
                assert row['status'] == 'passed'
                expected = f'mallocI-4.{position}.2'
            elif re.fullmatch(r'mallocI-4\.\d+\.2', identity):
                raise AssertionError('Extra managed cleanup assertion')
        elif kind in ('fts-fault-start', 'fts-fault-block-end', 'complete'):
            assert expected is None, 'Cleanup omitted before next fault position or completion'
            if kind == 'fts-fault-block-end': active = None
    assert count > 0 and expected is None, 'Missing cleanup population'
    return count


def storage_preparation_rows(source, rows):
    if source != 'test/pagerfault2.test': return 0
    active = False
    pending = False
    count = 0
    # Independently derive this digest from a_string's counter 2..16385,
    # 401/402-character strings, uppercase UTF-8 hex and the typed-row schema.
    expected = '9a1c1b2839ba0f9cbdf7aeeb7bfdbd59'
    for row in rows:
        kind = row['kind']
        if kind == 'fts-fault-block-start':
            active = row['id'] == 'pagerfault2-1-oom-transient'
        elif kind == 'storage-prep-row-digest':
            assert active and not pending and row['id'] == '', 'Unexpected/duplicate preparation digest'
            call, size, digest = row['detail'].split()
            assert int(call) > 0 and size == '8192' and digest == expected, 'Incomplete or altered large pager preparation'
            pending = True
        elif active and kind == 'fts-fault-start':
            assert pending, 'Fault position lacks its complete 8192-row preparation'
            pending = False
            count += 1
        elif kind in ('fts-fault-block-end', 'complete'):
            assert not pending, 'Preparation without a fault position'
            active = False
    assert count > 0
    return count


def storage_required_resources(source, rows):
    required = ({'windowfault-9-tmpread': ('temp-read', '1')} if source == 'test/windowfault.test' else
        {'indexfault-3.1-custom': ('open-io', '0'), 'indexfault-3.3-custom': ('temp-write', '0'),
         'indexfault-4.2-custom': ('temp-read', '0')} if source == 'test/indexfault.test' else {})
    if source == 'test/sysfault.test':
        required = {f'sysfault-4-vfsfault-{suffix}': ('io', persistent)
            for suffix,persistent in [('transient','0'),('persistent','1')]}
    if source == 'test/walfault.test':
        required = {f'walfault-{number}-{native}-{suffix}': (resource, persistent)
            for number, native, resource in [(2,'ioerr','io'), (5,'shmerr','shm'), (6,'shmerr','shm'),
                                             (11,'shmerr','shm'), (12,'ioerr','io'), (12,'shmerr','shm')]
            for suffix,persistent in [('transient','0'),('persistent','1')]}
    if source == 'test/walseh1.test':
        # ROLLBACK (block 5) only releases resources already held. The other
        # bodies must actually reach mapping/SHM-lock failures before success.
        required = {f'walseh1-{number}-seh': ('shm', '0') for number in (1, 2, 3, 4, 6)}
    if source == 'test/diskfull.test':
        required = {block: ('full', '1') for block in ('diskfull-1.3', 'diskfull-1.5', 'diskfull-2')}
    if source == 'test/tkt2565.test': required = {'tkt2565-1': ('io', '1')}
    if source == 'test/tkt-9d68c883.test': required = {'tkt-9d68c88-2': ('memory', '0')}
    if source == 'test/ioerr2.test':
        required = {block: ('io', str(i%2)) for i, block in enumerate(IOERR2_BLOCKS)}
        required.update({'ioerr2-5': ('io', '0'), 'ioerr2-7': ('io', '0')})
    active = None
    observed = {}
    for row in rows:
        kind = row['kind']
        if kind == 'fts-fault-block-start':
            active = row['id'] if row['id'] in required else None
            if active:
                assert active not in observed, 'Duplicate required resource block'
                observed[active] = 0
        elif active and kind == 'fts-fault-start':
            assert tuple(row['detail'].split()[:2]) == required[active], 'Wrong required fault resource'
        elif active and kind == 'fts-fault-stop':
            observed[active] += int(row['detail'].split()[0]) > 0
        elif kind == 'fts-fault-block-end':
            active = None
    assert observed.keys() == required.keys() and all(observed.values()), 'Required spill/open failure was never reached'
    return observed


def checked_native_fault_source(path, original):
    if path != 'test/indexfault.test':
        raise ValueError('Unreviewed native assertion repair')
    # The original puts verdict helpers inside -body, where their undefined
    # testrc error is caught and then ignored by an empty -test callback.
    pattern = r'(\} -body \{\n[ \t]*execsql \{ CREATE INDEX [^}]+\}\n)([ \t]*faultsim_test_result)'
    result, count = re.subn(pattern, r'\1} -test {\n\2', original)
    assert count == 9, 'Index fault verdict placement changed'
    return result


def modern_fault_source(path, original):
    if path == misc_storage_schedule.PATH: return misc_storage_schedule.modern_source(original)
    if path == pager_fault_schedule.PATH: return pager_fault_schedule.modern_source(original)
    if path == malloc3_storage_schedule.PATH: return malloc3_storage_schedule.modern_source(original)
    if path == system_fault_schedule.PATH: return system_fault_schedule.modern_source(original)
    if path == ioerr_storage_schedule.PATH: return ioerr_storage_schedule.modern_source(original)
    if path == shared_fault_schedule.PATH: return shared_fault_schedule.modern_source(original)
    if path in optional_vfs_storage.SOURCES: return optional_vfs_storage.modern_source(path, original)
    if path == 'test/vacuum3.test': return vacuum_three(original)
    if path == 'test/ioerr2.test': return ioerr2_source(original)
    if path in EARLY_STORAGE: return early_storage_source(path, original)
    if path == 'test/walseh1.test':
        modern = original
        first = modern.index('set ::seh_countdown 0')
        last = modern.index('set FAULTSIM(seh)', first)
        modern = modern[:first] + '''# Real managed mapping/SHM-lock failures replace the platform SEH hook.
# Keep the original errno formula and public system-errno assertion.
set ::seh_errno 10
proc seh_injectinstall {} {}
proc seh_injectuninstall {} {}
proc seh_injectstart {iFail} {
  set ::seh_errno [expr 2+$iFail*10]
  m19_fts_fault_start shm 0 $iFail $::seh_errno
}
proc seh_injectstop {} {m19_fts_fault_stop}

''' + modern[last:]
        return modern, ('Retain all six original preparation/body/result/cleanup blocks, both live connections, '
            'read, insertion, PASSIVE/TRUNCATE checkpoint, rollback and the full fifty-row pair of 500-byte '
            'random BLOBs with a five-page cache. Enumerate actual Map/SHM-lock failures, preserve the original '
            '2+position*10 native-error formula and public system-errno checks, and reach terminal success '
            'without equating these resource positions to native SEH memory accesses. Rollback may release '
            'its already-held resources without reaching a new mapping/lock failure; any such zero-hit block '
            'is recorded explicitly. The original fault-650 SEH hook is inactive on macOS; its original '
            'successful no-hit blocks are reference execution, not Windows exception coverage. Actual '
            'MSVC/Windows SEH execution remains in M19.14.')
    if path == 'test/tableapi.test':
        from port_builtins_api_schedules import modern_source
        modern, _ = modern_source('tableapi', original)
        marker = '# Exact allocator-fault population remains M19.10.\nfinish_test\n'
        assert modern.count(marker) == 1
        tail = original[original.index('do_malloc_test tableapi-7'):]
        assert tail.count('sqlite3_get_table_printf db') == 1
        tail = tail.replace('sqlite3_get_table_printf db', 'm19_owned_get_table_printf db')
        modern = modern.replace(marker, tail)
        return modern, ('Retain all 28 ordinary API assertions and the complete tableapi-7 allocation schedule: '
            'all eight preparation rows, three columns, result extent, transient/persistent restart permutations, '
            'actual managed resource failures through terminal success and zero leaked owners. The existing '
            'owned formatter/result adapter retains all original values and labels, including 100 columns, '
            'NULLs, empty-result metadata and incompatible-query diagnostics. The unchanged native control '
            'independently retains C get_table allocation positions. Managed resource positions do not claim '
            'equivalence with native output-buffer heap allocations.')
    if path == 'test/backup_ioerr.test': return backup_ioerr(original)
    """Exact reviewed adaptations; original native allocator input is unchanged."""
    if path == 'test/walfault.test':
        modern = original
        for before, after in (
            ('faultsim_test_result {0 {wal 0 5 5 a b}}',
             'faultsim_test_result [expr {$::env(M19_SCHEDULE_DURABILITY) eq "Full" ? {0 {wal 0 8 8 a b}} : {0 {wal 0 5 5 a b}}}]'),
            ('faultsim_test_result {0 {0 9 9}}',
             'faultsim_test_result [expr {$::env(M19_SCHEDULE_DURABILITY) eq "Full" ? {0 {0 12 12}} : {0 {0 9 9}}}]')):
            assert modern.count(before) == 1
            modern = modern.replace(before, after)
        first = modern.index('do_faultsim_test walfault-13.2 ')
        last = modern.index('do_test walfault-13-pre-2', first)
        modern = modern[:first] + '# Rollback-only mode transition 13.2 is separately excluded.\n\n' + modern[last:]
        modern = modern.replace('  shmfault filter xShmMap', '  # The managed shm resource family injects actual Map operations.')
        modern = modern.replace('sqlite3 db2 test.db -vfs shmfault', 'sqlite3 db2 test.db')
        before = '''  if {[info commands shmfault] == ""} {
    testvfs shmfault -default true
  }'''
        assert modern.count(before) == 1
        modern = modern.replace(before, '  # All managed opens already use the owned-resource VFS.')
        before = '  shmfault shm test.db [string repeat "\\000" 40]'
        assert modern.count(before) == 1
        modern = modern.replace(before, '''  set file [open test.db-shm r+]
  fconfigure $file -translation binary -encoding binary
  puts -nonewline $file [string repeat "\\000" 96]
  close $file''')
        before = '  if {[file exists test.db-shm]} { error "Not using heap-memory mode" }'
        assert modern.count(before) == 2
        modern = modern.replace(before, '  if {![file exists test.db-shm]} {error {Missing owned WAL-index mapping}}')
        # Open eagerly reads/reconstructs the WAL in PumaDB. Put that genuine
        # recovery under the injector, then reopen the same image for cleanup
        # if constructor failure prevented returning an owned connection.
        for number in (2,6,7,11):
            first = modern.index(f'do_faultsim_test walfault-{number} ')
            last = modern.find('\n#------', first)
            if last < 0: last = len(modern)
            block = modern[first:last]
            assert block.count('faultsim_restore_and_reopen') == 1
            block = block.replace('faultsim_restore_and_reopen', 'catch {db close}\n  faultsim_restore')
            block = block.replace('} -body {\n', '} -body {\n  sqlite3 db test.db\n', 1)
            block = block.replace('} -test {\n', '} -test {\n  if {[info commands db] eq ""} {sqlite3 db test.db}\n', 1)
            modern = modern[:first] + block + modern[last:]
        # Preserve the three explicit 512-byte fixture populations. The
        # public constructor chooses geometry before WAL initialization.
        for match in list(re.finditer(r'do_test walfault-(\d+)-pre[-\w]* \{\n', modern))[::-1]:
            size = 512 if int(match[1]) in (5,6,7) else 1024
            modern = modern[:match.end()] + f'  set ::m19_open_page_size {size}\n' + modern[match.end():]
        return modern, ('Retain all ordinary assertions, both 16384-row/400-byte populations, the 4096-row/1500-byte '
            'multi-block WAL, all savepoint/rollback mutations and held prepared cursors. The sole excluded fault '
            'family 13.2 switches to rollback journaling. Owned exclusive locking still uses its mapped WAL index, '
            'so verify that actual sidecar instead of asserting native heap-index allocation. Clear both real '
            'WAL-index header copies for checkpoint recovery. Exact FULL sector padding produces 8 rather than 5 '
            'frames in block 4 and 12 rather than 9 in block 14; row and integrity goldens are unchanged. Recovery blocks 2/6/7/11 move eager owned Open '
            'inside the fault body, retain the original close-before-restore preparation, and reopen the same '
            'persisted image after constructor failures for cleanup. '
            'All managed VFS positions run through their first unhit successful operation; unchanged native '
            'separately retains every original allocator, heap-index and journal-mode transition assertion.')
    if path == 'test/indexfault.test':
        modern = checked_native_fault_source(path, original)
        changes = {
            '    testvfs shmfault -default true\n    shmfault filter $::custom_filter\n    shmfault script xCustom':
                '    # Actual managed resources have their own independent fault positions.',
            '    shmfault delete': '    # Closing both owners above releases the actual managed resources.',
            '    set ::custom_ifail $iFail\n    set ::custom_nfail 0': '    switch -- $::custom_filter {\n      xOpen {set family open-io}\n      {xOpen xWrite} {set family temp-write}\n      xRead {set family temp-read}\n      default {error {Unreviewed index resource filter}}\n    }\n    m19_fts_fault_start $family 0 $iFail',
            '    set ::custom_ifail -1\n    return $::custom_nfail': '    return [m19_fts_fault_stop]',
            'testvfs tvfs \ntvfs script xRead\ntvfs filter xRead':
                '# The native global-cache read-threshold measurement has no managed allocator counterpart.',
            '  sqlite3 db test.db -vfs tvfs': '  sqlite3 db test.db',
            'tvfs delete': '# The selected managed VFS keeps its ordinary lifetime.',
        }
        for before, after in changes.items():
            assert modern.count(before)==1, before
            modern=modern.replace(before,after)
        return modern, ('Retain all 256 single-column, 128 seven-column, 512 large-blob and 64 large-blob rows, '
            'every CREATE INDEX/fault block and the complete long WITHOUT ROWID name. Move all nine verdict/cleanup '
            'callbacks from -body to -test so the original helper actually checks results after injection stops; '
            'preserve the unchanged original native control and independently run the corrected native assertions. '
            'The public 20000-byte private-undo budget forces actual managed spill during index construction. Map custom xOpen to actual IOERR '
            'opens, third-native-tempfile writes to all managed temporary/private-undo writes, and allocator-release-driven '
            'reads to all actual temporary/private-undo reads. Managed index keys remain in memory; this is the actual storage-resource counterpart, not a claim that CREATE INDEX uses a temporary sorter. Enumerate each managed sequence through its first unhit successful '
            'position, without copying native file ordinals, first-200 limits or global malloc-release thresholds. '
            'The native baseline-read measurement remains in its separate original; its CREATE INDEX also executes '
            'in the retained source. Optional ENABLE_MEMORY_MANAGEMENT branches retain their real disabled guard.')
    if path == 'test/windowfault.test':
        modern = original
        changes = {
            'testvfs tvfs -default 1\ntvfs script vfs_callback\ntvfs filter xRead':
                '# Actual temporary-file reads are owned by the managed resource VFS.',
            '  set ::tmp_read_fail $iFail': '  m19_fts_fault_start temp-read 1 $iFail',
            '  set ret [expr $::tmp_read_fail<=0]\n  unset -nocomplain ::tmp_read_fail \n  return $ret':
                '  return [m19_fts_fault_stop]',
            'do_faultsim_test 9 -end 25 -faults tmpread': 'do_faultsim_test 9 -faults tmpread',
            'tvfs delete': '# The managed resource owner remains available for the following fault blocks.',
            'reset_db\nset big [string repeat x 900]':
                'set ::m19_open_page_size 512\nreset_db\nset big [string repeat x 900]',
        }
        for before, after in changes.items():
            assert modern.count(before) == 1, before
            modern = modern.replace(before, after)
        return modern, ('Retain every original window query, grouping, frame, separator and fault block, including all '
            '1900 rows of 900-byte text and the 1800-FOLLOWING window. The managed connection uses a real 1024-byte '
            'query budget and 512-byte pages for block 9; temporary B-tree/sorter reads fail at their actual VFS '
            'boundaries. The original 25-position native cursor-restoration search remains independent. Enumerate '
            'the managed temporary-read sequence from one through its first unhit successful iteration, without '
            'reusing native syscall ordinals or truncating the managed search at 25. Native OOM positions remain '
            'in the unchanged separate run; all managed allocation resources are counted independently.')
    if path == 'test/ioerr4.test':
        modern = original
        for before, after in {
            '  set ::enable_shared_cache [sqlite3_enable_shared_cache 1]\n} {0}':
                '  # Both owners use their independent retained WAL caches.\n} {}',
            '  sqlite3_enable_shared_cache 1': '  # No native global shared-cache setting is changed.',
            'sqlite3_enable_shared_cache $::enable_shared_cache': '# No global shared-cache setting needs restoring.',
        }.items():
            assert modern.count(before) == 1, before
            modern = modern.replace(before, after)
        return modern, ('Retain all six original setup/data/freelist assertions, both concurrently open owners, '
            '32 rows of 2000 bytes and every five-page incremental-vacuum I/O fault position through the first '
            'unhit successful iteration. Owners use independent WAL caches instead of a native shared pager. '
            'Select incremental auto-vacuum before WAL initializes the native header; all result goldens remain exact. '
            'The original native run separately retains its shared-cache configuration.')
    if path == 'test/temptrigfault.tes':
        helpers = '''
# Rollback-journal super-journals are outside the retained WAL contract.
# Observe each WAL's physical publication independently of SQL row contents.
proc m19_trigger_start {} {
  if {[info exists ::m19_backend] && $::m19_backend eq "puma"} {
    foreach schema {main aux} {
      set path [sqlite3_db_filename db $schema]-shm
      set ::m19_trigger_before($schema) [hexio_read $path 8 4]
    }
  }
}
proc m19_trigger_rows {pattern count} {
  set rows {}
  for {set i 0} {$i<$count} {incr i} {set rows [concat $rows $pattern]}
  return $rows
}
proc m19_trigger_end {rc} {
  set published {}
  foreach schema {main aux} {
    set committed [expr {$rc==0}]
    if {[info exists ::m19_backend] && $::m19_backend eq "puma"} {
      set path [sqlite3_db_filename db $schema]-shm
      if {[hexio_read $path 0 48] ne [hexio_read $path 48 48]} {error {Inconsistent WAL publication headers}}
      set committed [expr {[hexio_read $path 8 4] ne $::m19_trigger_before($schema)}]
    }
    lappend published $committed
    if {$committed} {incr ::m19_trigger_commits($schema)}
  }
  if {$rc==0 && $published ne {1 1}} {error {Successful cross-schema statement did not publish both WALs}}
  if {$published eq {0 1}} {error {Attached WAL published before the main WAL}}
  foreach schema {main aux} {
    set pattern $::m19_trigger_pattern($schema)
    set expected [m19_trigger_rows $pattern $::m19_trigger_commits($schema)]
    if {[db eval "SELECT * FROM $schema.t1 ORDER BY rowid"] ne $expected} {
      error "Rows in $schema do not match independently observed complete WAL publications"
    }
    if {[db eval "PRAGMA $schema.integrity_check"] ne "ok"} {error "Integrity failure in $schema"}
  }
  if {[info commands m19_emit] ne ""} {m19_emit storage-trigger-publications {} [list $rc $published]}
}
'''
        modern = original.replace('set testprefix temptrigfault\n', 'set testprefix temptrigfault\n' + helpers)
        for block, main_pattern, aux_pattern in (('2', 'x y', 'x y'), ('3', 'aaa2 bbb2', 'aaa bbb aaa2 bbb2')):
            before = f'do_faultsim_test {block} -faults oom* -prep {{\n}} -body {{'
            after = (f'set ::m19_trigger_commits(main) 0\nset ::m19_trigger_commits(aux) 0\n'
                f'set ::m19_trigger_pattern(main) {{{main_pattern}}}\nset ::m19_trigger_pattern(aux) {{{aux_pattern}}}\n'
                f'do_faultsim_test {block} -faults oom* -prep {{\n  m19_trigger_start\n}} -body {{')
            assert modern.count(before) == 1
            modern = modern.replace(before, after)
        for sql in ("INSERT INTO t1 VALUES('x', 'y');", "INSERT INTO aux.t1 VALUES('aaa', 'bbb');"):
            before = '    ' + sql + '\n  }\n} -test {\n  faultsim_test_result {0 {}}\n}'
            assert modern.count(before) == 1
            modern = modern.replace(before, before[:-1] + '  m19_trigger_end $testrc\n}')
        before = '} [db eval {SELECT * FROM aux.t1}]'
        assert modern.count(before) == 1
        modern = modern.replace(before, '} [m19_trigger_rows {x y} $::m19_trigger_commits(main)]')
        for pattern, schema in (('aaa2 bbb2', 'main'), ('aaa bbb aaa2 bbb2', 'aux')):
            before = f'[repeatlist {{{pattern}}} 5]'
            assert modern.count(before) == 1
            modern = modern.replace(before, f'[repeatlist {{{pattern}}} $::m19_trigger_commits({schema})]')
        return modern, ('Retain all five complete fault blocks, TEMP trigger creation, cross-schema nested insertion, '
            'delete/update, save/restore and final exact row assertions. Correct the allocator-dependent five-success '
            'golden by counting actual successful bodies in the native rollback-journal control. Preserve its unchanged '
            'two-failure receipt separately. In retained WAL, a failure during the second file commit can leave the first '
            'file published (vdbeaux.c vdbeCommit/pager.c pagerWalFrames; reproduced with native I/O faults). '
            'Before every block-2/3 fault, capture both physical WAL-index change counters. Afterward require matching '
            'header copies, correct commit order, exact complete rows per independently observed publication, and '
            'both native-compatible integrity checks. A successful body must publish both files. No cross-file '
            'WAL atomicity or native allocation-count equivalence is claimed; SQL row contents never select their own golden.')
    if path == 'test/sortfault.test':
        modern = original
        for before, after in {
            '  sqlite3_config $threadsmode': '  # Managed per-connection synchronization has no C mutex configuration.',
            '    sqlite3_config_lookaside 100 500': '    # Native lookaside arena has no CLR counterpart.',
            '    sqlite3_config_lookaside 0 0': '    # Managed allocation retains its ordinary ownership.',
            '  sqlite3_initialize': '  # The already open managed connection retains its lifecycle.',
            '  sorter_test_fakeheap $fakeheap': '  if {$fakeheap} {error {Unreviewed nonempty fake heap}}',
            'sqlite3_config $t($sqlite_options(threadsafe))': '# No native process-global mutex configuration was changed.',
            'sqlite3_config_lookaside 100 500': '# No native arena was installed in the managed profile.',
            '    sqlite3_memdebug_vfs_oom_test 0': '# Managed resource faults remain independent of the C VFS-allocator switch.',
            '    sqlite3_memdebug_vfs_oom_test 1': '# No native allocator switch needs restoring.',
        }.items():
            assert modern.count(before) == 1, before
            modern = modern.replace(before, after)
        return modern, ('Retain all four sorter configurations, every generated fault block, 200/100-row groupings, '
            'the full 300-row/10000-byte spill fixture, 257-row index creation and 500-byte ordered pair. '
            'Use the actual 10240-byte managed query budget corresponding to the native ten-page PMA threshold, '
            'and real native-endian UTF-16 byte collation callbacks. Native sorter mmap/arena/mutex configurations '
            'have no direct managed control; record that boundary without changing SQL, payload sizes or original result goldens.')
    if path == 'test/pagerfault2.test':
        before = 'PRAGMA journal_mode = DELETE;'
        assert original.count(before) == 1
        modern = original.replace(before, 'PRAGMA journal_mode = WAL;')
        before = '} [expr 1024 * 8268]'
        assert modern.count(before) == 1
        modern = modern.replace(before, '} [expr {1024 * ($::m19_backend eq "puma" ? 8259 : 8268)}]')
        for before in ('sqlite3_memdebug_vfs_oom_test 0', 'sqlite3_memdebug_vfs_oom_test 1'):
            assert modern.count(before) == 1
            modern = modern.replace(before, '# Managed owned-resource faults are independent of the native VFS-allocator switch.')
        before = '  sqlite3_db_config_lookaside db 0 256 4096'
        assert modern.count(before) == 2
        modern = modern.replace(before, '  # CLR allocation ownership has no replaceable native lookaside arena.')
        return modern, ('Retain the complete 8192-row/401+402-byte fixture, SELECT, nested savepoint and 501-row rollback mutation, '
            'plus the independent two-million/2.5-million-byte insert. Only rollback mode and native allocator arena switches '
            'change to WAL and real managed owned-resource faults. Native-original separately retains those allocation profiles; '
            'each managed fault block must reach its own terminal successful position. '
            'Exact managed initial size is 8259 pages versus 8268 native pages due to interior B-tree packing. '
            'Every first-block preparation independently verifies all 8192 original rows through a derived ordered digest; '
            'no row, update range or fault position is sampled.')
    if path == 'test/incrvacuum_ioerr.test':
        modern = original
        replacements = {
            '      PRAGMA locking_mode = exclusive;':
                '      PRAGMA locking_mode = normal;',
            '  set ::enable_shared_cache [sqlite3_enable_shared_cache 1]':
                '  # Retain both open owners with independent WAL caches.',
            '  sqlite3_enable_shared_cache $::enable_shared_cache':
                '  # No process-global shared-cache state was changed.',
            '  set ::rc 1\n  for {set iTest 1} {$::rc && $iTest<2000} {incr iTest} {':
                '''  m19_emit fts-fault-block-start incrvacuum-ioerr-4 {legacy-ioerr 0}
  set ::rc 1
  set ::m19_incr_hits 1
  for {set iTest 1} {$::m19_incr_hits && $iTest<2000} {incr iTest} {''',
            '    set ::sqlite_io_error_pending $iTest\n    set ::sqlite_io_error_persist 1':
                '    m19_fts_fault_start io 1 $iTest',
            '      set ::rc [catch {execsql {pragma incremental_vacuum(5)} db1} msg]':
                '''      set ::rc [catch {execsql {pragma incremental_vacuum(5)} db1} msg]
      set ::m19_incr_hits [m19_fts_fault_stop]''',
            '''    set ::sqlite_io_error_pending 0
    set ::sqlite_io_error_persist 0
    set ::sqlite_io_error_hit 0
    set ::sqlite_io_error_hardhit 0''':
                '    # The real managed resource injector was stopped before observing the result.',
            '  # Close the two database connections and restore the default':
                '''  if {$::m19_incr_hits} {error {Incremental-vacuum resource enumeration did not reach its terminal iteration}}
  m19_emit fts-fault-block-end incrvacuum-ioerr-4 0
  # Close the two database connections and restore the default''',
        }
        for before, after in replacements.items():
            assert modern.count(before) == 1, before
            modern = modern.replace(before, after)
        return modern, ('Retain all three legacy I/O/checksum blocks, every per-position reopen/integrity cleanup, '
            'the complete 25-row unique-index mutation fixture and the fourth two-owner/20-row five-page shrink schedule. '
            'The fourth block uses independent WAL caches and NORMAL locking instead of the native shared pager/exclusive lock; '
            'both owners remain open throughout, without an exclusive file lock that would correctly reject the other WAL owner. '
            'its error and page/freelist conservation assertions are unchanged. Enumerate persistent managed I/O positions '
            'through the first unhit successful operation, including benign reached operations; never use native syscall counts. '
            'The unchanged native source separately retains its shared-cache and rollback-journal behavior.')
    if path == 'test/collate1.test':
        modern = original.replace('sqlite3_db_config db SQLITE_DBCONFIG_DQS_DML 1',
            '# Use strict SQL spelling for the standalone three-quote string.')
        before = 'SELECT ' + '"' * 8 + ';'
        assert modern.count(before) == 1
        modern = modern.replace(before, "SELECT '" + '"' * 3 + "';")
        return modern, ('Retain all ordinary collation, callback, FK, nested-COLLATE and malformed-view assertions plus the complete 9.1 fault block. '
            'Only the standalone legacy DQS string in 6.1 uses a standard SQL string literal; quoted collation names remain unchanged.')
    if path == 'test/altermalloc3.test':
        before = 'sqlite3_db_config db SQLITE_DBCONFIG_DQS_DDL 1'
        assert original.count(before) == 1
        modern = original.replace(before, '# Use strict literal spelling for the five legacy DQS literals; quoted column names remain identifiers.')
        for literal in ('xyz', 'four', 'five', 'new', ''):
            before = '"'+literal+'"'
            assert modern.count(before) == 1
            modern = modern.replace(before, "'"+literal+"'")
        return modern, ('Spell the five legacy double-quoted string literals as strict SQL strings; keep quoted one/two column identifiers. '
            'Retain the complete WITHOUT ROWID, expression/partial-index, temporary-trigger, drop-column and complex rename fault schedules. '
            'The original native source independently executes its DQS-enabled form.')
    if path == 'test/btreefault.test':
        assert original.count('PRAGMA journal_mode = DELETE;') == 1
        return original.replace('PRAGMA journal_mode = DELETE;', 'PRAGMA journal_mode = WAL;'), (
            'Use retained WAL recovery instead of the rollback-journal selector. Preserve the complete incremental-vacuum fixture, '
            'held ordered cursor, all error/finalize/integrity boundaries and reentrant cross-join deletion schedule.')
    if path == 'test/walfault2.test':
        before = '  file_control_powersafe_overwrite db 0'
        assert original.count(before) == 1
        modern = original.replace(before, '  # Managed FULL always uses conservative sector padding; no powersafe-overwrite assumption is enabled.')
        before = '''  execsql {
    PRAGMA cache_size = 2;
    BEGIN;
    UPDATE t1 SET a=randomblob(400);
    UPDATE t1 SET b=randomblob(400);
    UPDATE t1 SET a=randomblob(400);
    UPDATE t1 SET b=randomblob(400);
    UPDATE t1 SET a=randomblob(400);
    UPDATE t1 SET b=randomblob(400);
    UPDATE t1 SET a=randomblob(400);
    UPDATE t1 SET b=randomblob(400);
  }'''
        after = '''  execsql {PRAGMA cache_size = 2; BEGIN;}
  foreach column {a b a b a b a b} {
    execsql "UPDATE t1 SET $column=randomblob(400);"
    sqlite3_db_cacheflush db
    if {[file size test.db-wal]<=32} {error {Preparation did not write real uncommitted WAL frames}}
  }'''
        assert modern.count(before) == 1
        return modern.replace(before, after), ('Retain all 30-row/400-byte populations, eight updates, truncation/commit fault loops and assertions. '
            'PumaDB always uses conservative FULL sector padding, so the native PSOW=0 setter has no managed switch. '
            'Explicitly flush after each original update because managed private undo does not automatically spill into WAL. '
            'Require actual uncommitted WAL frames; native checksum-rewrite allocation positions remain in the unchanged original run.')
    if path == malloc_storage_schedule.PATH: return malloc_storage_schedule.modern_source(original)
    if path in LEGACY_STORAGE:
        modern = original
        if path == 'test/mallocC.test':
            replacements = {
                '      set res [catchsql [string trim $::mallocopts(-sql)]]':
                    '''      set sql [string trim $::mallocopts(-sql)]
      if {![string match {*ROLLBACK;} $sql]} {error {Unexpected mallocC transaction boundary}}
      set failed [catch {
        execsql [string range $sql 0 end-9]
        # Private managed undo does not spill automatically. Expose the same
        # 32 new roots to actual resource faults before the original rollback.
        sqlite3_db_cacheflush db
        execsql {ROLLBACK;}
      } message]
      set res [list $failed $message]''',
                '  for {set ::n 1} {true} {incr ::n} {':
                    '  m19_emit fts-fault-block-start mallocC-$tn {legacy-mallocC}\n  for {set ::n 1} {true} {incr ::n} {',
                '    sqlite3_memdebug_fail $::n -repeat 1':
                    '    m19_fts_fault_start memory 0 $::n',
                '      set rc\n    } {1}':
                    '      set ::m19_malloc_c_hits [m19_fts_fault_stop]\n      set rc\n    } {1}',
                '    set nFail [sqlite3_memdebug_fail -1]':
                    '    set nFail $::m19_malloc_c_hits',
                '  unset ::mallocopts':
                    '  m19_emit fts-fault-block-end mallocC-$tn 0\n  unset ::mallocopts',
            }
            for before, after in replacements.items():
                assert modern.count(before) == 1
                modern = modern.replace(before, after)
            return modern, ('Retain all eight CREATE statements, their 32 roots, auto-vacuum setup, original error acceptance and '
                'each reached-fault rollback assertion. Flush the real private-undo pages immediately before the original ROLLBACK '
                'so the managed resource model reaches actual WAL allocation/I/O positions. Enumerate transient positions from one '
                'through terminal success. The unchanged native source separately covers its original parser/allocator failures; '
                'managed resource counts do not claim native heap-allocation equivalence.')
        if path == 'test/vtab_err.test':
            before = 'sqlite3_memdebug_fail -1'
            assert modern.count(before) == 1
            modern = modern.replace(before, '# The managed injector is stopped at the end of each complete legacy block.')
        if path == 'test/attachmalloc.test':
            before = '  set enable_shared_cache [sqlite3_enable_shared_cache 1]'
            assert modern.count(before) == 1
            modern = modern.replace(before, '  # Retain the open peer and ATTACH/DETACH fault workload using independent managed caches.')
            before = '  sqlite3_enable_shared_cache $enable_shared_cache'
            assert modern.count(before) == 1
            modern = modern.replace(before, '  # No process-global shared-cache switch was enabled.')
        if path == 'test/mallocD.test':
            before = 'sqlite3_simulate_device -char atomic\nsqlite3 db test.db -vfs devsym'
            assert modern.count(before) == 1
            modern = modern.replace(before, '# The legacy helper closes this unused initial handle and reopens the default VFS for every iteration.\nsqlite3 db test.db')
            before = 'sqlite3_simulate_device -char {}'
            assert modern.count(before) == 1
            modern = modern.replace(before, '# No device-characteristic override was installed in this managed schedule.')
        if path in {'test/'+name+'.test' for name in ('malloc6', 'malloc7', 'malloc8', 'malloc9', 'mallocA')}:
            assert modern.count('set sqlite_open_file_count') == 1
            modern = modern.replace('set sqlite_open_file_count', 'm19_storage_open_file_count')
        if path == 'test/malloc7.test':
            assert modern.count('$sqlite_open_file_count') == 1
            modern = modern.replace('$sqlite_open_file_count', '[m19_storage_open_file_count]')
        if path == 'test/malloc6.test':
            assert modern.count('set sqlite_os_trace 0') == 1
            modern = modern.replace('set sqlite_os_trace 0', '# Native diagnostic tracing remains disabled; no managed SQL or resource observation is omitted.')
        return modern, ('Keep the original SQL, preparation, cleanup and every assertion. Map the zero-leaked-file check to the actual '
            'managed fault VFS owner count, including failed-open cleanup; never read the observer connection native counter. '
            'Legacy do_malloc_test enumerates independent managed resources from one through terminal success for both persistence policies. '
            'Legacy do_ioerr_test retains preparation, arming, failure-result and requested reopen/checksum checks at every managed I/O position. '
            'Raw BLOB errors keep their symbolic IOERR spelling, checked against the actual primary result code. '
            'The unchanged native source retains its original allocator positions and disabled diagnostic tracing.')
    if path == 'test/wal4.test':
        wal_before = 'if { $testrc==0 && [file exists test.db-wal] } {'
        wal_after = 'if { $testrc==0 && [file exists test.db-wal] && [file size test.db-wal]!=0 } {'
        assert original.count(wal_before) == 1
        before = '''  if { [file size test.db]!=0 } { 
    error "Db file grew to [file size test.db] bytes"
  }'''
        after = '''  # PumaDB publishes one empty page at Open; SQLite defers this write.
  # The orphan's table/data must be absent; any new WAL must be empty.
  set expectedSize [db one {PRAGMA page_size}]
  if { [file size test.db]!=$expectedSize } {
    error "Empty managed database has [file size test.db] bytes, expected $expectedSize"
  }
  if { [db one {SELECT count(*) FROM sqlite_schema}]!=0 } {
    error "Orphan WAL imported schema into the empty database"
  }'''
        assert original.count(before) == 1
        return original.replace(before, after).replace(wal_before, wal_after), ('Keep every original setup, fault block and result. '
            'Assert the existing managed eager-Open contract: exactly one empty page, no schema and an absent or zero-byte newly opened WAL; '
            'the unchanged native original still asserts a zero-byte main file. No orphan frame is accepted.')
    return original, 'Unchanged original SQL, control flow and assertions; independent managed resource positions.'
