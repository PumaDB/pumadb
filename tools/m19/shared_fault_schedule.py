"""Full shared_err workload using independent private-WAL resource faults."""
import re

PATH = 'test/shared_err.test'
IO_BLOCKS = ('shared_ioerr-1', 'shared_ioerr-2', 'shared_ioerr-3', 'shared_ioerr-3rev')


def cleanup_identity(name):
    return re.fullmatch(r'shared_(?:ioerr-(1|2|3|3rev)|malloc-(4|8))\.(\d+)\.cleanup\.([123])', name)


def native_cleanup(names):
    selected = set()
    for i, name in enumerate(names):
        io = re.fullmatch(r'(shared_ioerr-(1|2|3|3rev))\.(\d+)\.3', name)
        allocation = re.fullmatch(r'shared_err-(4|8)\.(?:transient|persistent)\.(\d+)', name)
        if not (io or allocation): continue
        if io:
            prefix = f'{io[1]}.{io[3]}.cleanup.'
            expected = [1, 2] if io[2] == '1' else [1] if io[2] == '2' else [1, 2, 3]
        else:
            prefix = f'shared_malloc-{allocation[1]}.{allocation[2]}.cleanup.'
            expected = [1, 2] if allocation[1] == '8' else [1, 3]
            if allocation[1] == '4' and i+2 < len(names) and names[i+2] == prefix+'2': expected = [1, 2, 3]
        for offset, stage in enumerate(expected, 1):
            assert i+offset < len(names) and names[i+offset] == prefix+str(stage), 'Missing native shared-reader cleanup'
            selected.add(i+offset)
    assert selected and selected == {i for i,n in enumerate(names) if cleanup_identity(n)}, 'Unowned native cleanup'
    return selected


def cleanup_positions(rows):
    active = None
    position = 0
    cleanup = []
    count = 0
    def check():
        nonlocal count
        if active in IO_BLOCKS:
            stages = [1, 2] if active.endswith('-1') else [1] if active.endswith('-2') else [1, 2, 3]
            prefix = active
        elif active and active.startswith('shared_err-4.'):
            # The real private reader still advances after writer resource faults.
            stages = [1, 2, 3]
            prefix = 'shared_malloc-4'
        elif active and active.startswith('shared_err-8.'):
            stages = [1, 2]
            prefix = 'shared_malloc-8'
        else:
            assert not cleanup
            return
        assert cleanup == [f'{prefix}.{position}.cleanup.{n}' for n in stages], 'Missing shared-reader cleanup stage'
        count += 1
    for row in rows:
        kind = row['kind']
        if kind == 'fts-fault-block-start':
            assert active is None
            active = row['id']; position = 0; cleanup = []
        elif kind == 'fts-fault-start':
            if position: check()
            position += 1; cleanup = []
        elif kind == 'assertion-end' and cleanup_identity(row['id']):
            assert active and row['status'] == 'passed'
            cleanup.append(row['id'])
        elif kind == 'fts-fault-block-end':
            assert active and position
            check(); active = None
    assert active is None and count
    return count


def modern_source(source):
    source = source.replace('set ::enable_shared_cache [sqlite3_enable_shared_cache 1]',
                            '# Retain independent private WAL cache owners.')
    source = source.replace('sqlite3_enable_shared_cache $::enable_shared_cache', '')
    source = source.replace('    PRAGMA read_uncommitted = 1;',
                            '    -- Private WAL readers keep their committed snapshot.')
    source = source.replace('sqlite3_prepare $::DB2', 'sqlite3_prepare_v2 $::DB2')
    first = source.index('do_malloc_test shared_err-6 ')
    last = source.index('# As of 3.5.0', first)
    source = source[:first] + '# Native thread cleanup/global shared-cache toggle has no owned-resource API.\n' + source[last:]
    old = 'set success [expr {$idx==$::residx || $res=="1 {disk I/O error}"}]'
    assert source.count(old) == 1
    source = source.replace(old, '''# db2 pinned the original committed 1024-row snapshot before any
    # writer faults. A private cache never exposes the writer's partial view.
    set success [expr {$res eq {0 {1024 1 1024}}}]''')
    # The public owned error text is UTF-8; original native separately retains
    # its deprecated UTF-16 error-pointer allocation in this otherwise intact body.
    source = source.replace('catch {sqlite3_errmsg16 db}', 'catch {sqlite3_errmsg db}')
    return source, ('Review all 535 lines. Retain all four complete I/O blocks and every separable allocation '
        'block, both 200-row variable 2000-repeat BLOB/index populations and forward/reverse held cursors, '
        'the full 1024-row indexed mutation fixture, both five/two-row 2000-byte cursor fixtures, all '
        'page-size requests, two-owner opens, catalog/error calls and every original cleanup assertion. '
        'Private WAL readers keep their committed snapshot independently of the writer faults; the '
        '1024-row reader therefore retains its original max/min/count. Modern prepare_v2 and owned '
        'UTF-8 errors replace native legacy prepare/error pointers. Only block 6 faults global '
        'shared-cache/thread-cleanup configuration, which has no managed resource. Every actual '
        'managed I/O/memory-resource position must terminate successfully and retain all cleanup stages; '
        'the unchanged native original independently exercises its shared arena and allocation counts.')
