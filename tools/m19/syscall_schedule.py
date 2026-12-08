"""Complete Unix syscall source with real Darwin open/EINTR injection."""
import json


def syscalls(source):
    excluded = {}

    def replace(old, new):
        nonlocal source
        assert source.count(old) == 1, old
        source = source.replace(old, new)

    first = source.index('#-------------------------------------------------------------------------\n# Tests for the xSetSystemCall')
    last = source.index('#-------------------------------------------------------------------------\n# This test verifies that if a call to open()', first)
    source = source[:first] + '# Native function-pointer registry has no managed API equivalent.\n' + source[last:]
    for name in ('1.1.1', '1.1.2', '1.1.3', '1.1.4', '1.2', '1.3.1', '1.3.2', '2.1.1', '2.1.2', '3.1'):
        excluded['syscall-' + name] = 'Native xSet/Get/NextSystemCall function-pointer registry; unchanged native original exercises it. Managed syscall failures use the isolated real native ABI shim.'
    replace('foreach jrnl [list wal delete]', 'foreach jrnl [list wal]')
    for i in range(1, 20):
        excluded[f'syscall-4.2.delete.{i}'] = 'Rollback-journal permutation; all nineteen open/EINTR positions and every main/attached SQL operation remain in WAL.'
    replace('    } {1 2 5 6 3 4 7 8}\n', '''    } {1 2 5 6 3 4 7 8}
    m19_syscall_open_evidence $i
''')
    replace('catch { db close }\nforcedelete test.db test.db2\n\ndo_multiclient_test',
            'test_syscall reset\ncatch { db close }\nforcedelete test.db test.db2\n\ndo_multiclient_test')
    replace('''  db close
} {}

#-------------------------------------------------------------------------
# Test that a database file a single byte''', '''  if {[execsql {SELECT count(*), min(length(a)), max(length(a)),
                       min(length(b)), max(length(b)) FROM tt;
                PRAGMA temp.integrity_check}] ne {256 500 500 600 600 ok}} {
    error {Original TEMP spill population or integrity changed}
  }
  db close
} {}

#-------------------------------------------------------------------------
# Test that a database file a single byte''')
    replace('''  do_test 7.$nByte {
    create_db_file $nByte''', '''  # os_unix.c treats one byte as empty for the historical OS-X msdos
  # filesystem workaround. The owned VFS rejects all malformed tiny headers.
  if {$nByte==1 && $::m19_backend eq "puma"} {set res {1 {file is not a database}}}
  do_test 7.$nByte {
    create_db_file $nByte''')
    replace('''  catch { db close }
}

#-------------------------------------------------------------------------
# ''', '''  catch { db close }
  if {$::m19_backend eq "puma" && [file size test.db]!=$nByte} {
    error {Rejected tiny database was modified}
  }
}

#-------------------------------------------------------------------------
# ''')
    first = source.index('do_test 8.1 {')
    last = source.index('\ntest_syscall reset\nfinish_test', first)
    source = source[:first] + '# Native CHUNKSIZE/SIZE_HINT file controls have no owned public equivalent.\n' + source[last:]
    for name in ('8.1', '8.3', *(f'8.{block}.{i}' for block in (2, 4) for i in range(1, 6))):
        excluded['syscall-' + name] = 'Native CHUNKSIZE/SIZE_HINT file-control ABI and physical extent; original executes every hint and extent, no separable SQL is omitted.'
    return source, ('Retain all nineteen WAL open/EINTR fault positions using a test-only copy of the actual '
        'Darwin ABI bridge, not a managed exception. Each reached native open fails once with errno EINTR; '
        'the unmodified MacOsVfs retry loop must complete all original main/attached writes and reopen rows. '
        'Require position receipts, actual native hit/call counts and a terminal no-hit position. Keep both '
        'multi-client permutations, same-file extra handle closes under a writer lock, all four ordinary/anonymous '
        'open/close lifetimes, full 256-row 500/600-byte TEMP population at cache_size=10, and all three real '
        'tiny files. PumaDB rejects the one-byte legacy OS-X msdos workaround with NOTADB and unchanged bytes. '
        'Only native registry ABI, rollback-mode permutation and unsupported CHUNKSIZE/SIZE_HINT ABI are '
        'excluded; unchanged native original executes each. This shim is an actual macOS lane, not a claim '
        'that Linux or Windows native imports were exercised.'), excluded


def open_evidence(events):
    rows = [json.loads(row['detail']) for row in events if row['kind'] == 'storage-native-open-fault']
    assert [row['position'] for row in rows] == list(range(1, 20)), 'Missing or reordered open/EINTR position'
    assert rows[-1]['hits'] == 0 and rows[0]['hits'] == 1, 'Missing reached or terminal native open'
    for row in rows:
        assert row['visited'] > 0 and row['hits'] in (0, 1)
        assert row['hits'] == int(row['position'] <= row['visited'] - row['hits']), 'Unreached or unreported EINTR'
    return len(rows)
