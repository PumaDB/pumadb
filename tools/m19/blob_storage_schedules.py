"""Complete BLOB source counterparts, including independent WAL lifetimes."""
from port_builtins_api_schedules import modern_source as api_source
import re


def blob_three(original):
    source, _ = api_source('incrblob3', original)
    first = original.index('testvfs tvfs -default 1')
    last = original.index('tvfs delete', first) + len('tvfs delete')
    fault = original[first:last]
    fault = re.sub(r'^  sqlite3_db_config_lookaside .*\n', '', fault, flags=re.M)
    fault = 'db close\nset ::m19_cookie_accesses 0\n' + fault
    fault = fault.replace('proc access_method {args} {',
                          'proc access_method {args} {\n  incr ::m19_cookie_accesses')
    before = '''  list [catch {db incrblob blobs v 1} msg] $msg
} {1 {database schema has changed}}'''
    after = '''  set blob [db incrblob blobs v 1]
  set content [read $blob]
  close $blob
  set content
} {123456789012345678901234567890}'''
    assert fault.count(before) == 1
    fault = fault.replace(before, after)
    fault += '\nif {$::m19_cookie_accesses<1} {error {The actual header mutation was never reached}}\n'
    marker = '# Persistent schema-cookie fault injection remains M19.10.\n'
    assert source.count(marker) == 1
    source = source.replace(marker, fault)
    excluded = {'incrblob3-3.'+str(i): 'A NULL native blob receiver has no managed instance-call counterpart. The unchanged native source retains its MISUSE/zero/no-op results.' for i in range(1, 6)}
    excluded.update({key: 'Negative native buffer lengths cannot be represented by a managed Span. Adjacent actual negative-offset and overrun API probes remain.' for key in ('incrblob3-4.3', 'incrblob3-4.6')})
    return source, ('Retain every ordinary BLOB reopen, invalidation, bounds, view/index/FK rejection and attached-schema assertion, '
        'plus the persistent raw header mutation at offsets 24 and 40 on real xAccess callbacks. Close/checkpoint the WAL owner '
        'before arming the corruption so committed WAL frames cannot hide the main-file cookie edits. Require an actual callback '
        'hit. Both native and managed WAL opens stabilize their snapshot despite the xAccess mutation and return the exact '
        '30-byte value; the unchanged native rollback original independently retains its persistent SQLITE_SCHEMA result. '
        'No schema error is fabricated by the adapter. Use supported FTS4 for the virtual-column rejection. Only NULL native receivers and negative native buffer lengths '
        'are excluded; allocator-arena setup has no managed equivalent.'), excluded


def blob_two(original):
    source, note = api_source('incrblob2', original)
    first = original.index('ifcapable shared_cache {')
    last = original.index('# The following tests - incrblob2-6.', first)
    shared = original[first:last]
    shared = shared.replace('  set ::enable_shared_cache [sqlite3_enable_shared_cache 1]',
                            '  # Private WAL caches retain independent snapshots.')
    shared = shared.replace('  sqlite3_enable_shared_cache $::enable_shared_cache', '')
    shared = shared.replace('    execsql { PRAGMA read_uncommitted=1 }',
                            '    # Shared-cache dirty-read mode has no private WAL counterpart.')
    shared = shared.replace('    sqlite3 db2 test.db', '''    sqlite3 db2 test.db
    db eval "PRAGMA journal_mode=WAL; PRAGMA synchronous=$::env(M19_SCHEDULE_DURABILITY)"
    db2 eval "PRAGMA synchronous=$::env(M19_SCHEDULE_DURABILITY)"''')
    shared = shared.replace('} {1 {database table is locked}}', '} {1 {database is locked}}')
    before = '''    set rc [catch { db incrblob -readonly t1 data 1 } msg]
    list $rc $msg
  } {1 {database table is locked: t1}}'''
    after = '''    set snapshot [db incrblob -readonly t1 data 1]
    set value [read $snapshot]
    close $snapshot
    set value
  } {abcde}'''
    assert shared.count(before) == 1
    shared = shared.replace(before, after)
    before = '''    set blob [db incrblob -readonly t1 data 4]
    read $blob
  } {pqrst}'''
    after = '''    set rc [catch {db incrblob -readonly t1 data 4} message]
    if {[list $rc $message] ne {1 {no such rowid: 4}}} {
      error "Uncommitted BLOB became visible: $rc / $message"
    }
    set blob [db incrblob -readonly t1 data 1]
    read $blob
  } {abcde}'''
    assert shared.count(before) == 1
    shared = shared.replace(before, after)
    marker = '# Shared-cache table locks/read_uncommitted are outside the private-cache WAL profile.\n'
    assert source.count(marker) == 1
    source = source.replace(marker, shared)
    excluded = {'incrblob2-6.2b': 'The native helper allocates a 2147483647-byte C buffer before passing an equally large offset. A managed Span cannot describe such an allocation-free extent. Retain the native original and both real managed int.MaxValue offset probes with bounded spans; no 2-GiB managed allocation is claimed.'}
    note = 'Retain the full original shared-value BLOB schedule, including every 5000/10240-byte value, all 99 live handles and invalidations, the complete 10-MiB value and resource-bound checks, statement rollback, every offset and eight two-connection operations. Private WAL writable BLOB ownership returns BUSY to the competing writer; a read-only BLOB can read committed abcde during a peer transaction. read_uncommitted cannot expose uncommitted row 4: assert its actual missing-row error, then keep a real committed BLOB open across the peer INSERT. Native original independently retains shared-cache locks/dirty reads. Exclude only the unrepresentable 2-GiB native-buffer extent, retaining adjacent real overflow/negative-offset API checks.'
    return source, note, excluded
