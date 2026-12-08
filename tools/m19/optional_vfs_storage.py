"""Retain ordinary storage/fault tails of the optional quota/multiplex VFS tests."""
import re

SOURCES = ('test/quota.test', 'test/multiplex.test')
ORDINARY = {
    'test/quota.test': ('quota-5.3.prep', 'quota-5.4.1'),
    'test/multiplex.test': ('multiplex-5.3.prep', 'multiplex-5.4.1',
                          'multiplex-6.1.0', 'multiplex-6.3.0'),
}


def excluded_blocks(path, blocks):
    stem = path.split('/')[-1][:-5]
    return {block: 'Optional VFS registry initialization/configuration has no managed API or resource lifetime. '
            'The three actual open/delete fault bodies and ordinary SQL tails are retained separately.'
            for block in blocks if re.match(stem + r'-5\.[56]-', block)}


def regular_boundary(path, identity):
    if identity in ORDINARY[path]:
        return None
    stem = path.split('/')[-1][:-5]
    match = re.fullmatch(stem + r'-(\d+)\..+', identity)
    assert match, (path, identity)
    if int(match[1]) < 5:
        return ('Earlier complete ordinary-prefix owner in manual-equivalents retains every independent SQL '
                'assertion; native optional VFS registry, quota callback and chunk-layout observations '
                'remain explicit excluded contracts. This fault-tail owner adds no prefix execution credit.')
    assert path == 'test/multiplex.test' and identity in (
        'multiplex-6.0.0', 'multiplex-6.2.1', 'multiplex-6.2.2', 'multiplex-6.99'), identity
    return ('Optional multiplex initialization/shutdown or exact physical chunk extent; full original '
            '65536-byte payloads and VACUUM remain in the ordinary tail.')


def modern_source(path, original):
    stem = path.split('/')[-1][:-5]
    source = ('set testdir [file dirname $argv0]\nsource $testdir/tester.tcl\n'
              'source $testdir/malloc_common.tcl\n\n'
              '# The ordinary prefix has separate complete SQL owners. These are\n'
              '# actual default-VFS resources, not a simulated optional VFS registry.\n')
    first = original.index(f'do_faultsim_test {stem}-5.1 ')
    last = original.index(f'do_faultsim_test {stem}-5.5 ', first)
    tail = original[first:last]
    if stem == 'quota':
        tail = tail.replace('forcedelete test.db', 'forcedelete test.db test.db-wal test.db-shm')
    else:
        tail = tail.replace('multiplex_delete test.db', 'forcedelete test.db test.db-wal test.db-shm')
        tail = tail.replace('multiplex_delete test2.db', 'forcedelete test2.db test2.db-wal test2.db-shm')
    source += tail
    if stem == 'multiplex':
        first = original.index('do_test multiplex-6.1.0 ')
        last = original.index('do_test multiplex-6.2.1 ', first)
        source += '''
catch {db close}
forcedelete test.x test.x-wal test.x-shm
sqlite3 db test.x
# multiplex_set rounds its 4096-byte request to SQLITE_MAX_PAGE_SIZE.
set g_chunk_size 65536
'''
        source += original[first:last].replace('PRAGMA journal_mode=DELETE;', 'PRAGMA journal_mode=WAL;')
        first = original.index('do_test multiplex-6.3.0 ')
        last = original.index('do_test multiplex-6.99 ', first)
        source += original[first:last]
    source += '\ncatch {db close}\nforcedelete test.db\nfinish_test\n'
    return source, ('Full source reviewed. Earlier manual-equivalents owns the independently retained ordinary '
        'prefix. This supplement restores all three open/delete resource-fault blocks through terminal success, '
        'the original FULL-auto-vacuum 1200-byte BLOB fixture, directory-open error, and (for multiplex) both '
        '65536-byte payloads and VACUUM. Actual default-VFS failures replace optional quota/multiplex resources; '
        'their registry/configuration faults and exact quota/chunk observations remain excluded. Native original '
        'separately executes its complete optional-VFS population and allocation positions.')
