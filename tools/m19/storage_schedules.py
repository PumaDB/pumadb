"""Exact, source-bound adaptations of retained SQLite storage schedules."""
import re
import hashlib
from pathlib import Path
from storage_corruption import corrupt_c, corrupt_blocks
from backup_schedules import modern_backup_source
from vacuum_schedules import documentation_vacuum
from mmap_schedules import mmap_one
from sync_schedules import modern_sync
from blob_storage_schedules import blob_two, blob_three
from virtual_storage_schedules import virtual_one
from locking_storage_schedules import unix_exclusive, wal_without_shm, external_superlock, exclusive_cache, exclusive_locking, ordinary_locks
from pragma_storage_schedules import pragma_four, pragma_one
from format_storage_schedules import file_format
from device_storage_schedules import zero_damage, append_vfs_counterpart
from transaction_storage_schedules import transaction_schedule, abandoned_ticket
from wal_mode_schedule import wal_mode
from syscall_schedule import syscalls
from shared_storage_schedules import shared_six
from timed_lock_schedules import wal_set_lock
from incremental_storage_schedule import incremental_vacuum
from incremental_vacuum_layout import instrument as incremental_layout
from wal_vfs_schedule import wal_vfs
from reset_storage_schedule import reset_storage
from savepoint_crash_schedule import modern_source as savepoint_crash_source, record as savepoint_crash_record
from journal_mode_storage import journal_mode
from sector_storage_goldens import sector_goldens
from immutable_storage_schedule import immutable_storage
from optional_locking_schedule import optional_locking
from prefix_crash_schedule import prefix_crash
from sector_crash_schedule import modern_source as sector_crash
from device_crash_schedule import modern_source as device_crash


def full_frame_goldens(source, rules):
    """Change only reviewed physical FULL counts; execute every original body."""
    entries = '\n'.join('    {' + pattern + '} {' + ' '.join('{' + x + '}' for x in pairs) + '}'
                        for pattern, pairs in rules)
    prelude = '''
# WalLog.Publish pads each FULL commit to the next 4 KiB sector boundary.
# Native's powersafe-overwrite VFS omits those duplicate commit frames.
# These exact physical counts leave row results, busy statuses, callback
# numbers, lock order and every original assertion body unchanged.
rename do_test m19_storage_original_do_test
proc do_test {name body expected} {
  if {$::m19_backend eq "puma" && $::env(M19_SCHEDULE_DURABILITY) eq "Full"} {
    set relative $name
    regsub {^wal5-(pragma|capi)-} $relative {} relative
    foreach {pattern values} {
''' + entries + '''
    } {
      if {![string match $pattern $relative]} continue
      if {![dict exists $values $expected]} {error "Unreviewed storage golden: $name / $expected"}
      set expected [dict get $values $expected]
      break
    }
  }
  uplevel 1 [list m19_storage_original_do_test $name $body $expected]
}
'''
    marker = 'source $testdir/tester.tcl\n'
    assert source.count(marker) == 1
    return source.replace(marker, marker + prelude)


def modern_source(name, original):
    source = original
    notes = []
    excluded = {}

    def replace(before, after):
        nonlocal source
        assert source.count(before) == 1, (name, before)
        source = source.replace(before, after)

    if name == 'syscall':
        source, note, excluded = syscalls(original)
        notes.append(note)

    if name == 'pragma':
        source, note, excluded = pragma_one(original)
        notes.append(note)

    if name == 'incrvacuum':
        source, note, excluded = incremental_vacuum(original)
        notes.append(note)

    if name == 'walvfs':
        source, note, excluded = wal_vfs(original)
        notes.append(note)

    if name == 'resetdb':
        source, note, excluded = reset_storage(original)
        notes.append(note)

    if name == 'savepoint4':
        source = savepoint_crash_source(original)
        notes.append(savepoint_crash_record()['adaptation'])

    if name == 'jrnlmode':
        source, note, excluded = journal_mode(original)
        notes.append(note)

    if name == 'nolock':
        source, note, excluded = immutable_storage(original)
        notes.append(note)

    if name == 'lock5':
        source, note, excluded = optional_locking(original)
        notes.append(note)

    if name == 'io':
        from io_traffic_schedule import modern_source
        return modern_source(source)

    if name == 'walcrash':
        from wal_recovery_crash_schedule import modern_source
        return modern_source(source)

    if name == 'crash7':
        from vacuum_crash_schedule import modern_source
        return modern_source(source)

    if name == 'pager1':
        from pager_one_schedule import modern_source as adapt
        return adapt(source)
    if name == 'crash':
        from crash_storage_schedule import modern_source as adapt
        return adapt(source)
    if name == 'crash8':
        from crash_eight_schedule import modern_source
        return modern_source(source)

    if name == 'crash6':
        from geometry_crash_schedule import modern_source
        return modern_source(source)

    if name == 'crash3':
        source, note, excluded = device_crash(original)
        notes.append(note)

    if name == 'crash2':
        source, note, excluded = sector_crash(original)
        notes.append(note)

    if name == 'crash4':
        source, note, excluded = prefix_crash(original)
        notes.append(note)

    if name == 'shared6':
        source, note, excluded = shared_six(original)
        notes.append(note)

    if name == 'shared':
        from shared_full_schedule import modern_source
        return modern_source(source)

    if name == 'walsetlk':
        source, note, excluded = wal_set_lock(original)
        notes.append(note)

    if name == 'walmode':
        source, note, excluded = wal_mode(original)
        notes.append(note)

    if name == 'lock':
        source, note, excluded = ordinary_locks(original)
        notes.append(note)

    if name == 'exclusive2':
        source, note, excluded = exclusive_cache(original)
        notes.append(note)

    if name == 'exclusive':
        source, note, excluded = exclusive_locking(original)
        notes.append(note)

    if name == 'unixexcl':
        source, note, excluded = unix_exclusive(original)
        notes.append(note)

    if name == 'walnoshm':
        source, note, excluded = wal_without_shm(original)
        notes.append(note)

    if name == 'superlock':
        source, note, excluded = external_superlock(original)
        notes.append(note)

    if name == 'pragma4':
        source, note, excluded = pragma_four(original)
        notes.append(note)

    if name == 'filefmt':
        source, note, excluded = file_format(original)
        notes.append(note)

    if name == 'zerodamage':
        source, note, excluded = zero_damage(original)
        notes.append(note)

    if name == 'avfs':
        source, note, excluded = append_vfs_counterpart(original)
        notes.append(note)

    if name in ('trans', 'avtrans'):
        source, note, excluded = transaction_schedule(name, original)
        notes.append(note)

    if name == 'tkt-fc62af4523':
        source, note, excluded = abandoned_ticket(original)
        notes.append(note)

    if name in ('sync', 'sync2'):
        source, note, excluded = modern_sync(name, source)
        notes.append(note)

    if name == 'incrblob2':
        source, note, excluded = blob_two(original)
        notes.append(note)

    if name == 'incrblob3':
        source, note, excluded = blob_three(original)
        notes.append(note)

    if name == 'vtab2':
        replace('CREATE VIRTUAL TABLE %C8 USING fts3', 'CREATE VIRTUAL TABLE %C8 USING fts4')
        replace('} {/1 {malformed database schema.* already exists}/}',
                '} [expr {$::m19_backend eq "puma" ? {1 {no such module: s}} : {/1 {malformed database schema.* already exists}/}}]')
        notes.append('Retain all eighteen original schema/Tcl-array/LEFT JOIN/rowid/group/nested UPDATE assertions and the full invalid-UTF schema tail. The two distinct raw bytes C8 and C9 still pass through sqlite3_exec_hex after selecting UTF-16. Native retains its malformed-schema collision golden. Owned catalog strings normalize the first invalid identifier before the storage round trip, so its catalog remains valid and the second raw name fails with the exact missing-module error. M19InvalidUtfSchemaTests independently checks unchanged catalog, successful insertion and native integrity/MATCH on the persisted managed image. Use supported FTS4 for that fixture; native original retains FTS3.')

    if name == 'vtab1':
        source, note, excluded = virtual_one(original)
        notes.append(note)

    if name == 'index5':
        replace('  execsql { CREATE INDEX i1 ON t1(x) }\n} {}', '''  execsql { CREATE INDEX i1 ON t1(x) }
  set checkpoint [db eval {PRAGMA wal_checkpoint(TRUNCATE)}]
  if {$checkpoint ne {0 0 0} || [llength $::write_list]<1000} {
    error "Missing full physical index publication: $checkpoint / [llength $::write_list] writes"
  }
  if {[db eval {SELECT count(*) FROM t1; PRAGMA integrity_check}] ne {100000 ok}} {
    error {Index publication lost rows or damaged the image}
  }
  set {} {}
} {}''')
        notes.append('Retain all 100000 original randstr(100,100) inserts, the initial create/drop index, 1024-byte pages, close/reopen and actual xWrite callback. WAL publishes the rebuilt index through an explicit TRUNCATE checkpoint before inspecting main-file page order. Require more than 1000 real writes, all 100000 rows and integrity, then preserve the original forward > 2*(backward+noncontiguous) threshold. Native original separately checks direct rollback publication.')

    if name == 'shared8':
        replace('set ::enable_shared_cache [sqlite3_enable_shared_cache 1]',
                '# Retained counterpart uses independent private WAL caches.')
        replace('do_test 0.0 { sqlite3_enable_shared_cache } {1}',
                '# Native shared-cache enable state has no managed counterpart.')
        replace('sqlite3_enable_shared_cache $::enable_shared_cache', '')
        excluded['shared8-0.0'] = 'Native process-global shared-cache selector. The complete original separately retains it; managed owners use private caches.'
        for handle in ('db1', 'db2', 'db3', 'db4'):
            old=f'  sqlite3 {handle} test.db'
            new=old+'\n  '+handle+' eval "PRAGMA journal_mode=WAL; PRAGMA synchronous=$::env(M19_SCHEDULE_DURABILITY)"'
            replace(old,new)
        for number in range(3,8):
            first=source.index(f'do_test 1.{number} {{')
            last=source.index('\n\n',first)
            block=source[first:last]
            assert block.count('execsql { SELECT * FROM v1 }')==1
            assert block.count('} {1 i 2 ii 3 iii 4 iv}')==1
            block=block.replace('execsql { SELECT * FROM v1 }', 'catchsql { SELECT * FROM v1 }')
            block=block.replace('} {1 i 2 ii 3 iii 4 iv}', '} {1 {no such table: v1}}')
            source=source[:first]+block+source[last:]
        notes.append('Retain all four rows, scalar callback, view, deliberate writable_schema catalog deletion without a schema-cookie change, every connection lifetime, and the original owner\'s cached view after corruption. Private native/managed WAL peers cannot inherit that erased catalog: all five db2/db3 reads return the actual no-such-table error, including after the other owner closes. db1 still reads all original rows and db4 still fails after every old owner closes. The complete native original separately retains shared-cache inheritance. Exclude only the global shared-cache selector assertion.')

    if name == 'chunksize':
        replace('  1 delete', '  1 wal')
        notes.append('Retain both complete fixture repetitions and all six assertions. The DELETE selector becomes WAL; both keep the actual 32768-byte file extent after checkpoint. A per-connection managed VFS rounds real main-file growth/truncation to the original chunk size, following os_unix.c unixTruncate/fcntlSizeHint. It does not add a public file-control API or change WAL/SHM allocation. Native original independently retains both modes.')

    if name == 'fallocate':
        replace('file_control_chunksize_test db main [expr 1024*1024]', '''db eval {PRAGMA auto_vacuum=FULL; VACUUM; PRAGMA journal_mode=WAL}
file_control_chunksize_test db main [expr 1024*1024]
proc m19_chunk_file_size {} {
  set result [db eval {PRAGMA wal_checkpoint(TRUNCATE)}]
  if {[lindex $result 0]!=0} {error "Chunk fixture checkpoint failed: $result"}
  return [file size test.db]
}''')
        first=source.index('do_test fallocate-1.7 {')
        last=source.index('do_test fallocate-1.8 { execsql',first)
        source=source[:first]+'''# Retain the original transaction and INSERT; the journal-header
# physical-size field has no WAL representation.
execsql { BEGIN; INSERT INTO t1 VALUES(1, 2); }
'''+source[last:]
        excluded['fallocate-1.7']='Rollback-journal header physical-size field. The unchanged BEGIN/INSERT remain before the following COMMIT; native original independently checks that header.'
        first=source.index('# The following tests - fallocate-2.*')
        head,tail=source[:first],source[first:]
        # Only the first (originally rollback) section needs explicit WAL
        # publication. The second section retains its checkpoint/stale-file
        # boundaries and held reader without extra checkpoints.
        head=head.replace('  file size test.db', '  m19_chunk_file_size')
        head=head.replace('[file size test.db] / 1024', '[m19_chunk_file_size] / 1024')
        source=head+tail
        replace('  } [expr 32*1024]\n  \n  do_test fallocate-2.2',
            '  } [expr {$::m19_backend eq "puma" ? 1024 : 32*1024}]\n  \n  do_test fallocate-2.2')
        notes.append('Retain both 900-KiB BLOBs, all insert/delete/autovacuum operations, duplicate 1.8 identity, max-page limit, the full 35-KiB/128-byte growth and held-reader VACUUM/checkpoint sequence. A real per-connection VFS rounds main-file write growth and truncation to 1-MiB/32-KiB chunks; native controls use actual file controls. Checkpoint the first formerly rollback section before measuring filesystem extents. Only the rollback-journal header assertion is excluded, preserving its transaction/INSERT for the later COMMIT. No public chunk-size API or native preallocation syscall is claimed.')
        notes.append('Before the second fixture\'s first checkpoint, managed WAL has not issued a main-file write/size hint, so its exact extent remains 1024 bytes versus native 32768. Every later 32768/65536-byte extent, including the held-reader delay, remains identical and is observed on disk.')

    if name == 'tempdb':
        replace('  sqlite3 db test.db\n} {}', '  sqlite3 db test.db\n  db eval {PRAGMA journal_mode=WAL}\n  set {} {}\n} {}')
        before = '  set sqlite_open_file_count\n} [expr 1 + (0==$jrnl_in_memory)]'
        assert source.count(before) == 2
        for second in (False, True):
            rows = '1 2 3 4 5 6' + ('' if second else ' 7 8 9')
            after = '''  if {[db eval {SELECT * FROM t1 ORDER BY a}] ne {1 2 3 4 5 6} ||
      [db eval {SELECT * FROM t2 ORDER BY a}] ne {''' + rows + '''}} {
    error {Statement rollback lost or partially inserted rows}
  }
  set sqlite_open_file_count
} [expr {$::m19_backend eq "puma" ? 3 : 2}]'''
            source = source.replace(before, after, 1)
        replace('\nfinish_test\n', '''
db close
if {$sqlite_open_file_count!=0} {error {TEMP rollback leaked a real VFS handle}}
finish_test
''')
        notes.append('Retain all five assertions, actual temporary database, code-11 callback error, complete uniqueness-failure/ROLLBACK/re-BEGIN schedules and both temp-store settings. Check all post-failure rows in addition to actual file handles: native WAL owns main and WAL descriptors (2), managed owns main/WAL/SHM handles (3). Require zero actual handles after close. Managed temporary storage is eagerly owned; no claim that its initial file remains unopened, or that rollback journals exist.')

    if name in ('shared2', 'shared3'):
        replace('set ::enable_shared_cache [sqlite3_enable_shared_cache 1]',
            '# Independent WAL caches retain connection-local budgets and snapshots.')
        replace('sqlite3_enable_shared_cache $::enable_shared_cache', '')
        if name == 'shared2':
            replace('do_test shared2-3.2 {\n  sqlite3_enable_shared_cache 1\n} {1}', '')
            excluded['shared2-3.2'] = 'Native process-global shared-cache switch; no managed global arena exists. The original native control retains it.'
            replace('  # Set up some data. Table "numbers" has 64 rows after this block',
                '  execsql {PRAGMA journal_mode=WAL} db1\n  # Set up some data. Table "numbers" has 64 rows after this block')
            assert source.count('} {32 64}') == 2
            source = source.replace('} {32 64}', '} {64 64}')
            replace('    pragma read_uncommitted = 1;',
                '    -- Shared-cache dirty reads are excluded; retain the private WAL snapshot.')
            replace('do_multiclient_test {tn} {\n  sql1',
                'do_multiclient_test {tn} {\n  sql1 {PRAGMA journal_mode=WAL}\n  sql1')
            replace('sqlite3 db test.db\ndo_test shared2-4.1',
                'sqlite3 db test.db\nexecsql {PRAGMA journal_mode=WAL}\ndo_test shared2-4.1')
            notes.append('Retain the full 64-row table and index scans, deletion at row 32 during each active cursor, rollback between scans, DDL lifetimes and both actual child-process/in-process schedules. WAL readers retain their full 64-row snapshot despite read_uncommitted, rather than sharing the native dirty cache and stopping at row 32. Exclude only the global shared-cache enable assertion; unchanged native runs independently preserve that mechanism.')
        else:
            replace('    PRAGMA encoding=UTF16;\n    CREATE TABLE',
                '    PRAGMA encoding=UTF16;\n    PRAGMA journal_mode=WAL;\n    CREATE TABLE')
            # journal_mode returns a row; the setup call discards it.
            replace('do_test shared3-2.4 {\n  execsql { PRAGMA main.cache_size } db2\n} {10}',
                'do_test shared3-2.4 {\n  execsql { PRAGMA main.cache_size } db2\n} {-2000}')
            replace('} {1 {database is locked}}', '} {0 1}')
            replace('sqlite3 db2 test.db\ndo_execsql_test 3.1',
                'sqlite3 db2 test.db\nexecsql {PRAGMA auto_vacuum=2; PRAGMA journal_mode=WAL}\ndo_execsql_test 3.1')
            replace('do_test 3.4 {\n  execsql', '''do_test 3.4 {
  if {[db2 eval {SELECT count(*),sum(length(x)),sum(length(y)) FROM t1}] ne {128 64000 64000}} {
    error {Uncommitted incremental vacuum changed the peer snapshot}
  }
  execsql''')
            replace('do_test 3.5 {\n  execsql { COMMIT }\n} {}', '''do_test 3.5 {
  execsql { COMMIT }
  if {[db2 eval {SELECT count(*) FROM t1; PRAGMA integrity_check}] ne {0 ok}} {
    error {Peer did not observe complete committed incremental vacuum}
  }
} {}''')
            notes.append('Retain all UTF-16 reopen/peer reads, every ten-page cache-size query, both 5000/10000-byte dirty payloads, all private URI readers and the full 128-row double-500-byte incremental-vacuum fixture. Independent caches keep the peer at its own -2000 default; WAL readers remain available across dirty spill. Additionally require all 128 committed rows during the delete/vacuum transaction and zero rows with integrity after commit. Native original separately asserts shared budgets and rollback cache-spill locks.')

    if name == 'shared9':
        replace('set enable_shared_cache [sqlite3_enable_shared_cache 1]',
            'set ::m19_force_wal_profile 1\n# Each opened main database uses a private WAL cache.')
        replace('sqlite3_enable_shared_cache $::enable_shared_cache', '')
        replace('  db1 eval {\n    ATTACH \'test.db2\' AS \'fred\';\n    CREATE TABLE', '''  db1 eval {ATTACH 'test.db2' AS 'fred'}
  db1 eval "PRAGMA fred.journal_mode=WAL; PRAGMA fred.synchronous=$::env(M19_SCHEDULE_DURABILITY)"
  db1 eval {
    CREATE TABLE''')
        replace('do_test 1.2 { db2 eval "ATTACH \'test.db2\' AS \'jones\'" } {}', '''do_test 1.2 {
  db2 eval "ATTACH 'test.db2' AS 'jones'"
  db2 eval "PRAGMA jones.synchronous=$::env(M19_SCHEDULE_DURABILITY)"
} {}''')
        replace('proc busyhandler {handle args} {', 'set ::busyhandler_invoked_for {}\nproc busyhandler {handle args} {')
        replace('} {1 {database is locked}}', '} {0 {}}')
        replace('} {db1}', '} {}')
        replace('  close $::tf\n  db1 eval COMMIT', '''  if {[testfixture $::tf {db eval {SELECT * FROM t1}}] ne {1 2}} {
    error {Committed writer changed the held child snapshot}
  }
  close $::tf
  if {[db1 eval {SELECT * FROM t1}] ne {1 2 3 4}} {error {Writer commit lost rows}}
  catchsql COMMIT db1''')
        replace('  catchsql COMMIT db1\n} {}', '  catchsql COMMIT db1\n} {1 {cannot commit - no transaction is active}}')
        notes.append('Retain every attached view/trigger/FTS4 and callback-lifetime assertion plus the previously missing six-case live child reader schedule. Private WAL commits succeed alongside the held child snapshot, invoking neither connection\'s busy callback. Verify that the child still sees the two old cells and the writer sees all four committed cells, then retain the second COMMIT as the actual no-active-transaction error. Both main and attached schemas use the selected NORMAL/FULL policy. The unchanged native source separately retains shared-cache busy-handler routing.')

    if name == 'sharedlock':
        replace('set ::enable_shared_cache [sqlite3_enable_shared_cache 1]',
            '# The retained WAL counterpart uses independent connection caches.')
        replace('sqlite3_enable_shared_cache $::enable_shared_cache', '')
        replace('sqlite3 db2 test.db', '''sqlite3 db2 test.db
if {[db eval {PRAGMA journal_mode=WAL}] ne "wal"} {error {WAL writer setup failed}}
db eval "PRAGMA synchronous=$::env(M19_SCHEDULE_DURABILITY)"
db2 eval "PRAGMA synchronous=$::env(M19_SCHEDULE_DURABILITY)"''')
        replace('} {1 {database table is locked: t2}}', '} {0 {1 2 3 4}}')
        notes.append('Retain every same-connection cursor callback and both DELETE-WHERE and OP_Clear contention sequences, including their repeated original identities. Private WAL readers see the committed two-row snapshot during the writer transaction instead of the original shared-cache table-lock error. Native original separately retains shared-cache locking. Do not conflate either observation with global cache ownership.')

    if name == 'multiplex2':
        for connection, handle in (('code1', 'db'), ('code2', 'db2')):
            replace(f'  {connection} {{ catch {{ sqlite3_multiplex_initialize "" 0 }} }}', '')
            replace(f'  {connection} {{ sqlite3 {handle} test.db -vfs multiplex }}',
                f'  {connection} {{ sqlite3 {handle} test.db }}')
            replace(f'  {connection} {{ sqlite3_multiplex_control {handle} main chunk_size [expr 1024*1024] }}', '')
        replace('catch { sqlite3_multiplex_shutdown }', '')
        replace('  sql1 {\n    CREATE TABLE t1(a, b);', '''  if {[sql1 {PRAGMA journal_mode=WAL}] ne "wal"} {error {Writer did not enter WAL}}
  sql1 "PRAGMA synchronous=$::env(M19_SCHEDULE_DURABILITY)"
  sql2 "PRAGMA synchronous=$::env(M19_SCHEDULE_DURABILITY)"
  sql1 {
    CREATE TABLE t1(a, b);''')
        replace('  do_test multiplex-1.$tn.4 { sql2 { SELECT count(*) FROM t1 } } 512', '''  do_test multiplex-1.$tn.4 { sql2 { SELECT count(*) FROM t1 } } 512
  if {[sql1 {SELECT count(*),sum(length(a)),sum(length(b)) FROM t1; PRAGMA integrity_check}] ne {512 5120 2048000 ok}} {
    error {Full multiplex-independent row payload changed}
  }
  if {[sql2 {SELECT count(*),sum(length(a)),sum(length(b)) FROM t1; PRAGMA integrity_check}] ne {512 5120 2048000 ok}} {
    error {Reader lost the full regrowth population}
  }''')
        notes.append('Retain both actual child-process and in-process schedules, every 512-row 10-byte/4000-byte growth, peer deletion/VACUUM, count assertions and regrowth. Ordinary files replace only the optional multiplex VFS initialization, 1 MiB chunks and shutdown. Explicitly enforce each WAL policy and additionally verify full payload lengths and both connections\' integrity. The unchanged native original separately exercises actual multiplex chunks.')

    if name == 'mmap1':
        source = mmap_one(source)
        notes.append('Retain all six mmap limits, both real process and in-process arrangements, original full row/blob/index populations, shrink/regrowth, active prepared and incremental-blob cursors, root relocation and million-byte VACUUM truncation. Checkpoint WAL before main-file mapping and physical-size assertions. Native private read counts remain independent; managed assertions observe actual per-connection VFS read bytes, mapping calls and the maximum mapped extent, requiring enabled mappings and respecting the configured cap. No native cache counter is synthesized.')

    if name == 'e_vacuum':
        source = documentation_vacuum(source)
        excluded['e_vacuum-1.3.2.1'] = 'In-place page-size conversion requires rollback journaling; the unchanged native control retains it. A checked VACUUM INTO image supplies the original 2048-byte geometry to the following WAL assertions.'
        notes.append('Retain every 128-row/400-byte table and unique index, all delete/insert/update fragmentation inputs, three auto-vacuum modes, actual checkpointed main/attached file extents, native integrity and native dbstat inspection of the persisted engine-written image. The inspector uses the original 16 MiB reserved-page position. Preserve the original fragment helper\'s t1-only query for all three calls: both start above 100 fragments; native rebuilds to exactly two fragments, managed to exactly one contiguous root/leaf extent. All rowid, INTO, transaction, savepoint and active-reader assertions remain. Managed VACUUM preserves unindexed rowids as its existing public contract specifies. Only the rollback in-place geometry assertion is excluded; a verified INTO copy preserves the later WAL fixture geometry.')

    if name == 'backup':
        source = modern_backup_source(source, include_pending=True)
        notes.append('Retain every original backup assertion, including all forty reserved-page geometry/population '
            'combinations and the final 512-to-4096-byte catalog transfer. Set the actual 64 KiB pending-byte '
            'location before managed Open, assert requested initial page sizes, and checkpoint before physical '
            'file-size growth predicates. Preserve all rows, ten-page steps and checksums, and additionally check '
            'the actual destination integrity (the original checks its source). Earlier public API adaptations '
            'remain: pinned external snapshots, eager destination ownership, source-mutation restart and atomic '
            'page-size repacking. The native geometry control retains rollback because native WAL cannot repack '
            'different page sizes; managed NORMAL/FULL both retain WAL. No rollback journal support is claimed.')

    if name in ('tkt2854', 'tkt3793'):
        replace('set ::enable_shared_cache [sqlite3_enable_shared_cache 1]',
                '# Both retained engines use independent WAL caches.')
        replace('sqlite3_enable_shared_cache $::enable_shared_cache',
                '# No global shared-cache state was changed.')
        replace('ifcapable !shared_cache' + ('||!attach' if name == 'tkt3793' else '') + ' {',
                'ifcapable !attach {')
        if name == 'tkt3793':
            replace('file:test.db?cache=shared', 'file:test.db?cache=private')
            replace('proc busyhandler {db args} { set ::busyconnection $db ; return 1 }',
                'set ::m19_busy_calls 0\nproc busyhandler {db args} { incr ::m19_busy_calls; set ::busyconnection $db ; return 1 }')
            replace('    db2 eval { SELECT count(*) FROM t2 }',
                '    if {[db2 eval { SELECT count(*) FROM t2 }] ne {1024}} {error {Nested reader lost rows}}')
            replace('do_test tkt3793-3 {\n  db1 close', '''do_test tkt3793-3 {
  if {$x!=40 || $::m19_busy_calls!=0} {error {WAL nested readers unexpectedly blocked or omitted an iteration}}
  if {[db1 eval {SELECT count(*) FROM t1; SELECT count(*) FROM t2; PRAGMA integrity_check}] ne {1024 1024 ok}} {
    error {Complete cache-pressure population changed}
  }
  db1 close''')
            notes.append('Keep all three independent connections, both full 1024-row/50-byte populations, the 10-page writer cache, held reader and all twenty nested SELECT callbacks. WAL readers do not require a writer lock upgrade: record actual busy-handler invocations and require zero; require all forty original callback assertions and all 1024 nested rows. The unchanged original independently retains its shared-cache busy-handler routing assertions.')
        else:
            replace('} {1 {database table is locked}}\ndo_test tkt2854-1.4', '} {0 {}}\ndo_test tkt2854-1.4')
            replace('do_test tkt2854-1.7 {', '''do_test tkt2854-1.7 {
  # WAL allowed 1.3's writer alongside db2's snapshot; release it before
  # beginning the original second exclusive-writer schedule.
  execsql { COMMIT } db''')
            before = '} {1 {database schema is locked: main}}'
            assert source.count(before) == 3
            source = source.replace(before, '} {1 {database is locked}}', 2)
            replace('  catchsql { BEGIN } db2\n} {1 {database schema is locked: main}}',
                '  set result [catchsql { BEGIN } db2]\n  execsql { COMMIT } db2\n  set result\n} {0 {}}')
            replace('} {SQLITE_ERROR SQLITE_LOCKED}\ndo_test tkt2854-1.12',
                '} {SQLITE_DONE SQLITE_OK}\ndo_test tkt2854-1.12')
            assert source.count('{SQLITE_ERROR SQLITE_LOCKED}') == 2
            source = source.replace('{SQLITE_ERROR SQLITE_LOCKED}', '{SQLITE_BUSY SQLITE_BUSY}')
            replace('  catchsql { SELECT * FROM abc } db3\n} {1 {database is locked}}',
                '  catchsql { SELECT * FROM abc } db3\n} {0 {}}')
            replace('} {1 {database table is locked}}', '} {1 {database is locked}}')
            notes.append('Keep all four connections, attached-writer conflict, five independently prepared statement lifetimes and every original SQL operation. Independent WAL readers remain visible alongside BEGIN EXCLUSIVE; competing writers return BUSY rather than the shared-cache LOCKED/schema result. Close the newly successful first writer and deferred reader before the next original BEGIN. Preserve every contention check, finalize result, release and subsequent read. The unchanged original independently retains shared-cache locks.')

    if name == 'corruptC':
        source, note = corrupt_c(source)
        notes.append(note)

    if name == 'corrupt':
        source, note = corrupt_blocks(source)
        notes.append(note)

    if name == 'pcache2':
        replace('test_set_config_pagecache 0 0', '')
        for pages in (10,50):
            replace(f'PRAGMA cache_size={pages}; SELECT 1', f'PRAGMA journal_mode=WAL; PRAGMA cache_size={pages}; SELECT 1')
        first = source.index('do_test pcache2-1.1 {')
        last = source.index('\n# Open up two database', first)
        source = source[:first] + '''db close
proc m19_pcache_bytes {name} {
  if {$::m19_backend eq "puma"} {return [m19_cache_bytes $name]}
  set bt [btree_from_db $name]
  db_enter $name
  array set stats [btree_pager_stats $bt]
  db_leave $name
  return [expr {$stats(page)*[$name one {PRAGMA page_size}]}]
}
proc m19_pcache_bound {name pages} {
  set bytes [m19_pcache_bytes $name]
  if {$bytes<0 || $bytes>$pages*1024} {error "Connection cache exceeds its budget: $name / $bytes"}
  return 1
}
''' + source[last:]
        replace('  lindex [sqlite3_status SQLITE_STATUS_PAGECACHE_USED 0] 1\n} {2}',
                '  m19_pcache_bound db 10\n} {1}')
        replace('  lindex [sqlite3_status SQLITE_STATUS_PAGECACHE_USED 0] 1\n} {4}',
                '  set ::m19_peer_cache [m19_pcache_bytes db2]\n  m19_pcache_bound db2 50\n} {1}')
        replace('  sqlite3_status SQLITE_STATUS_PAGECACHE_USED 0\n} {0 13 13}', '''  m19_pcache_bound db 10
  if {[m19_pcache_bytes db2]!=$::m19_peer_cache} {error {First connection consumed the peer cache}}
  if {[db eval {SELECT count(*),sum(length(b)) FROM t1; SELECT count(*),sum(length(y)) FROM t2; PRAGMA integrity_check}] ne {68 54400 42 33600 ok}} {
    error {Complete cache pressure fixture changed}
  }
  set {} 1
} {1}''')
        first = source.index('do_test pcache2-2.1 {')
        last = source.index('\nreset_db', first)
        source = source[:first] + 'catch {db2 close}\ndb close\n' + source[last:]
        first = source.index('sqlite3_reset_auto_extension', source.index('do_execsql_test pcache2-2.2'))
        last = source.index('finish_test', first)
        source = source[:first] + source[last:]
        replace('reset_db\ndo_execsql_test pcache2-2.2',
            'set ::SETUP_SQL "PRAGMA page_size=4096; PRAGMA journal_mode=WAL; PRAGMA synchronous=$::env(M19_SCHEDULE_DURABILITY)"\nreset_db\ndo_execsql_test pcache2-2.2')
        replace('\n}\n\ndb close\ncatch {db2 close}',
                '\n}\nif {[db one {PRAGMA page_size}]!=4096} {error {Original final page geometry changed}}\n\ndb close\ncatch {db2 close}')
        excluded = {f'pcache2-{i}.1': 'Native global page-pool allocation, shutdown/threading configuration and private allocator counters; no equivalent C allocator arena is exposed by the managed API.' for i in (1,2)}
        notes.append('Retain every two-connection SQL operation, both independent cache budgets, all 68/42 original '
            '800-byte rows and the final 4096-byte page fixture. Observe actual per-connection retained cache bytes '
            'and require the untouched peer cache to remain unchanged after all ten original inserts. Add full row '
            'counts, payload lengths and integrity. Exclude only two native global allocator/configuration assertions; '
            'the unchanged original separately checks its exact pool counters.')

    if name == 'walprotocol':
        prelude = r'''
proc m19_protocol_recovery_input {} {
  if {$::m19_backend ne "puma"} return
  set image [T shm test.db]
  if {[string length $image]<96} {error {Missing real WAL index}}
  # SQLite's testvfs owns a new, empty index per VFS. The managed wrapper
  # uses the OS index. Invalidate both real header copies after opening the
  # owners to reach recovery during the original SELECT, not eager Open.
  set damaged [string replace $image 0 95 [string repeat \x00 96]]
  T shm test.db $damaged
  if {[T shm test.db] ne $damaged} {error {WAL-index mutation changed bytes outside the headers}}
  T filter xShmLock
}
rename do_test m19_protocol_do_test
proc do_test {name body expected} {
  if {$::m19_backend eq "puma" && $name in {1.1 1.2 walprotocol-1.1 walprotocol-1.2}} {
    set body [string map {{lrange $::locks 0 11} {lrange $::locks 0 13}} $body]
    set expected {{0 1 lock exclusive} {1 1 lock exclusive} {2 1 lock exclusive}
      {4 1 lock exclusive} {4 1 unlock exclusive} {5 1 lock exclusive} {5 1 unlock exclusive}
      {6 1 lock exclusive} {6 1 unlock exclusive} {7 1 lock exclusive} {7 1 unlock exclusive}
      {2 1 unlock exclusive} {1 1 unlock exclusive} {0 1 unlock exclusive}}
    set expected [list {*}$expected]
  }
  uplevel 1 [list m19_protocol_do_test $name $body $expected]
}
'''
        replace('set testprefix walprotocol', 'set testprefix walprotocol\n' + prelude)
        replace('if {$lock == "1 2 lock exclusive"}',
                'if {$lock == [expr {$::m19_backend eq "puma" ? "1 1 lock exclusive" : "1 2 lock exclusive"}]}')
        # The three failure/success probes must start on the same SQL boundary.
        before = '  set ::locks [list]\n  sqlite3 db test.db -vfs T\n  catchsql { SELECT * FROM x }'
        assert source.count(before) == 3
        source = source.replace(before, '''  set ::locks [list]
  if {$::m19_backend eq "puma"} {T filter {}}
  sqlite3 db test.db -vfs T
  m19_protocol_recovery_input
  catchsql { SELECT * FROM x }''')
        before = 'if {$spec == "1 2 unlock exclusive"}'
        assert source.count(before) == 2
        source = source.replace(before, 'if {$spec == [expr {$::m19_backend eq "puma" ? "1 1 unlock exclusive" : "1 2 unlock exclusive"}]}')
        replace('sqlite3 db test.db\nsqlite3 db2 test.db\nputs "# Warning: Another slow test!"',
            '''if {$::m19_backend eq "puma"} {T filter {}}
sqlite3 db test.db
sqlite3 db2 test.db
m19_protocol_recovery_input
puts "# Warning: Another slow test!"''')
        replace('unset ::r\nputs "# Warning: Last one!"',
                'unset ::r\nm19_protocol_recovery_input\nputs "# Warning: Last one!"')
        source = full_frame_goldens(source, [('2.1', ['wal 0 5 5', 'wal 0 16 16'])])
        notes.append('Preserve every lock failure, retry-to-PROTOCOL, recursive peer read and row assertion. '
            'Managed recovery locks CHECKPOINT and RECOVER individually; assert its complete fourteen-call '
            'lock sequence against the native twelve-call sequence and inject failure at the actual CHECKPOINT '
            'call. Native testvfs supplies a fresh private index; the managed VFS uses real OS shared memory. '
            'After both owners open, invalidate both actual index headers to trigger recovery in the original '
            'SELECT and reentrant callback boundary. No callbacks, lock results or peer rows are synthesized. '
            'FULL separately checks actual sector-padded frame counts.')

    if name == 'cachespill':
        prelude = r'''
proc m19_spilled_bytes {} {
  if {$::m19_backend eq "native"} {
    if {![file exists test.db-wal]} {return 0}
    set length [file size test.db-wal]
    return [expr {$length>32 ? $length-32 : 0}]
  }
  set files [glob -nocomplain test.db-puma-undo-*]
  if {[llength $files]>1} {error {Unexpected extra private undo owners}}
  set bytes 0
  foreach path $files {incr bytes [file size $path]}
  return $bytes
}
proc m19_spill_population {} {
  if {[db eval {SELECT count(*),sum(length(a)) FROM t1}] ne {200 180000}} {
    error {Original 200-row spill population changed}
  }
  sqlite3 peer test.db
  set rows [peer eval {SELECT count(*) FROM t1}]
  peer close
  if {$rows!=0} {error {Uncommitted spill became visible}}
}
'''
        replace('set testprefix cachespill', 'set testprefix cachespill\n' + prelude)
        replace('do_test 1.2 {\n  file size test.db',
                'do_test 1.2 {\n  db eval {PRAGMA wal_checkpoint(TRUNCATE)}\n  file size test.db')
        before = '  expr {[file size test.db] > 50000}'
        assert source.count(before) == 2
        source = source.replace(before, '  m19_spill_population\n  expr {[m19_spilled_bytes] > 50000}')
        replace('  execsql ROLLBACK\n  file size test.db', '''  execsql ROLLBACK
  db eval {PRAGMA wal_checkpoint(TRUNCATE)}
  if {[m19_spilled_bytes]!=0} {error {Spill survived rollback and checkpoint}}
  file size test.db''')
        before = '  file size test.db\n} {2048}\n\ndo_test 1.5 {\n  execsql {\n    ROLLBACK;'
        replace(before, '''  m19_spill_population
  if {[m19_spilled_bytes]!=0} {error {cache_spill=OFF still wrote private or WAL spill pages}}
  file size test.db
} {2048}

do_test 1.5 {
  execsql {
    ROLLBACK;''')
        replace('do_execsql_test 1.6 { ROLLBACK }', '''do_execsql_test 1.6 { ROLLBACK }
db eval {PRAGMA wal_checkpoint(TRUNCATE)}
if {[m19_spilled_bytes]!=0 || [db eval {SELECT count(*) FROM t1; PRAGMA integrity_check}] ne {0 ok}} {
  error {Final rollback did not clean up spill state}
}''')
        notes.append('Keep all three 200-row/900-byte insert populations, both occurrences of 1.5, spill disable '
            'and re-enable, and every rollback. The managed fixture sets its actual private-undo budget to the '
            'same 100 KiB as the original cache pressure. Observe real private-undo file lengths versus native '
            'uncommitted WAL lengths; require >50000 bytes when enabled and zero when disabled. Checkpoint the '
            'initial empty table and rollback boundaries before measuring physical files. Independently check '
            'all 200 payloads by count/length, peer snapshot isolation, final emptiness, integrity and spill cleanup.')

    if name in ('thread1', 'thread2'):
        prelude = r'''
if {$::m19_backend eq "native"} {
  rename thread_create m19_native_thread_create
  proc thread_create {name path} {
    m19_native_thread_create $name $path
    thread_compile $name "PRAGMA synchronous=$::env(M19_SCHEDULE_DURABILITY)"
    if {[thread_result $name] ne "SQLITE_OK"} {error {Thread mode preparation failed}}
    thread_step $name
    if {[thread_result $name] ne "SQLITE_DONE"} {error {Thread mode execution failed}}
    thread_finalize $name
    if {[thread_result $name] ne "SQLITE_OK"} {error {Thread mode finalization failed}}
  }
}
'''
        replace('source $testdir/tester.tcl\n', 'source $testdir/tester.tcl\n' + prelude)
        if name == 'thread1':
            assert source.count('} SQLITE_BUSY') == 2
            source = source.replace('} SQLITE_BUSY', '} SQLITE_OK')
            for test, values in [('2.4','98 99'), ('2.7','98 99 98 99'), ('2.11','98 99 98 99 98 99')]:
                start = source.index('do_test thread1-' + test + ' {')
                end = source.index('\n}', start)
                expected = '{}' if test != '2.11' else '{98 99}'
                before = source[start:end] + '\n} ' + expected
                replace(before, source[start:end] + '\n} {' + values + '}')
        notes.append('Retain the complete original eight-row fixture, dedicated OS threads, acknowledged prepare/step/'
            'result/finalize ordering and live cursor ownership. Managed queues replace native spinning; SQL runs on '
            'the owning thread through the public API. Thread2 transfers the actual idle connections between threads '
            'twice, preserving both original swap rounds. Native retained threads explicitly select their WAL policy. '
            'Thread1 WAL readers permit all three original writes, so exact intermediate/final rows include each '
            'successful insert; the unchanged native control separately retains its rollback-mode BUSY outcomes.')

    if name == 'stmt':
        # WAL keeps the log open between transactions. PumaDB's IVfs also
        # owns the shared-memory handle, which native's counter omits.
        source = source.replace('} {1}', '} $::m19_stmt_files').replace('} {2}', '} $::m19_stmt_files')
        source = re.sub(r'(filecount stmt-[^\n]+\} )2$', r'\1$::m19_stmt_files', source, flags=re.MULTILINE)
        source = source.replace('} 2\n', '} $::m19_stmt_files\n')
        replace('source $testdir/tester.tcl\n', 'source $testdir/tester.tcl\nset ::m19_stmt_files [expr {$::m19_backend eq "puma" ? 3 : 2}]\n')
        # There are two guarded early returns. Only the final completion owns
        # the full rollback/cleanup check.
        at = source.rindex('finish_test')
        source = source[:at] + '''if {[db eval {SELECT * FROM t1 ORDER BY a; PRAGMA integrity_check}] ne {1 1 2 2 3 3 4 4 5 5 6 6 7 7 8 8 ok}} {
  error {Statement rollback changed the original eight committed rows}
}
db close
if {$sqlite_open_file_count!=0} {error {Statement fixture leaked a VFS file}}
''' + source[at:]
        notes.append('Retain every original statement and INSERT/REPLACE/SELECT transaction, all eight committed '
            'rows and every rollback. Observe actual live IVfs handles: native WAL keeps two handles and managed '
            'WAL keeps three including its owned shared-memory handle. Small statement undo remains in memory; '
            'no pretend native subjournal count is returned. Verify complete final rows/integrity and zero '
            'handles after closing. Original native separately checks rollback-journal file lifetimes.')

    if name == 'mutex1':
        first = source.index('sqlite3_reset_auto_extension')
        source = source[:first] + '''# Native global mutex configurations have no managed ABI counterpart.
# Keep all three original SQL populations and reentrant connection checks.
foreach mode {singlethread multithread serialized} {
  do_test mutex1.2.$mode.2 {
    catch {db close}
    sqlite3 db test.db
    catchsql {CREATE TABLE abc(a, b, c)}
    db eval {INSERT INTO abc VALUES(1, 2, 3)}
  } {}
}
do_test mutex1.3.1 {
  db close
  sqlite3 db test.db
  execsql {SELECT * FROM abc}
} {1 2 3 1 2 3 1 2 3}
proc m19_mutex_reentry {} {db one {SELECT 1}}
foreach mode {1 3} {
  do_test mutex1.4.$mode {
    db close
    sqlite3 db test.db
    db function m19_mutex_reentry m19_mutex_reentry
    db eval {SELECT m19_mutex_reentry(), 2, 3}
  } {1 2 3}
  do_test mutex1.4.[expr {$mode+1}] {
    db eval {SELECT 1, 2, 3}
  } {1 2 3}
}
finish_test
'''
        for number in range(10): excluded[f'mutex1-1.{number}'] = 'Native process-global mutex allocator install/init/shutdown contract.'
        for mode in ('singlethread','multithread','serialized'):
            for number in ((1,4) if mode == 'singlethread' else (1,3,4)):
                excluded[f'mutex1.2.{mode}.{number}'] = 'Native global mutex configuration or private static-mutex counters; managed connection synchronization is always enabled.'
        excluded['mutex1.3.2'] = 'Private native recursive-mutex acquisition counter; reentrant SQL has a retained real callback owner.'
        excluded['mutex1-X'] = 'Native process-global mutex instrumentation cleanup.'
        notes.append('Reviewed all 230 lines. Retain each of the three one-row insert populations, all nine final '
            'values and all four connection-reentrancy assertions. The managed API has no raw mutex handle or '
            'global single-thread switch: actual recursive SQL scalar callbacks exercise its connection gate, '
            'with ordinary SQL again after each callback. Native original independently retains all configuration '
            'and mutex-counter assertions. No native global allocation count is equated with managed locking.')

    if name == 'tkt4018':
        replace('source $testdir/tester.tcl\n', 'source $testdir/tester.tcl\nsource $testdir/lock_common.tcl\n')
        start = source.index('proc testsql {sql} {')
        end = source.index('\ndo_test tkt4018-1.1', start)
        source = source[:start] + '''proc testsql {sql} {
  set child [launch_testfixture]
  set result [testfixture $child [list apply {{sql} {
    sqlite3 db test.db
    set rc [catch {db eval $sql} result]
    db close
    list $rc $result
  }} $sql]]
  close $child
  return $result
}
''' + source[end:]
        replace('} {1 {database is locked}}', '} {0 {}}')
        replace('} {1 2 3 4}', '} {1 2 3 4 3 4}')
        notes.append('Retain every one of the 10000 open/close iterations, live parent snapshot, both independent '
            'child-process inserts, and the read-only descriptor-reuse rejection. WAL permits the first child '
            'insert while the reader is held; exact later rows retain both writes. The selected engine runs in '
            'each acknowledged child and exports its SQL observations. Original native retains rollback BUSY.')

    if name == 'lock4':
        replace('source $testdir/tester.tcl\n', 'source $testdir/tester.tcl\nsource $testdir/lock_common.tcl\n')
        replace('  db2 close\n  list [file size test.db]',
            '  db eval {PRAGMA wal_checkpoint=TRUNCATE}\n  db2 eval {PRAGMA wal_checkpoint=TRUNCATE}\n  db2 close\n  list [file size test.db]')
        replace('  db2 eval {\n     PRAGMA auto_vacuum=OFF;',
            '  db2 eval {\n     PRAGMA journal_mode=WAL;\n     PRAGMA auto_vacuum=OFF;')
        first = source.index('  # Create a script for the second process to run.')
        last = source.index('  # Try to write to test2.db.', first)
        source = source[:first] + '''  db eval {BEGIN EXCLUSIVE; INSERT INTO t1 VALUES(1)}
  set ::m19_lock4_child [launch_testfixture]
  testfixture $::m19_lock4_child {
    sqlite3 db2 test2.db
    db2 eval {BEGIN; INSERT INTO t2 VALUES(2)}
    sqlite3 db test.db
    db timeout 10000
  }
  # The first acknowledgement proves the other process owns test2's writer.
  # Its next batch blocks on the parent's test.db writer until assertion 1.3.
  puts $::m19_lock4_child {db eval {INSERT INTO t1 VALUES(2)}; db close; db2 eval COMMIT; db2 close}
  puts $::m19_lock4_child OVER
  flush $::m19_lock4_child

''' + source[last:]
        first = source.index('  while {[file exists test2.db-journal]}')
        last = source.index('  db2 eval {', first)
        source = source[:first] + '''  set response ""
  while {1} {
    if {[gets $::m19_lock4_child line]<0} {error {Lock child exited before acknowledging commit}}
    if {$line eq "OVER"} break
    append response $line
  }
  if {[lindex $response 0]!=0} {error [lindex $response 1]}
  m19_client_drain $::m19_lock4_child
  close $::m19_lock4_child
  if {[db eval {SELECT * FROM t1 ORDER BY x}] ne {1 2}} {error {Child's blocked write was lost}}
''' + source[last:]
        notes.append('Retain both databases, the actual separate process, all competing writes and the exact BUSY '
            'result. Pipe acknowledgements replace rollback-journal-file polling: the child first confirms its '
            'test2 writer, then waits up to ten seconds on the parent test.db writer. Releasing the parent writer '
            'allows both child commits, whose rows are independently verified. Checkpoints expose the original '
            '2048-byte file sizes under WAL; original native still executes its journal-driven process schedule.')

    if name == 'tkt-f3e5abed55':
        source = source.replace('} {1 {database is locked}}', '} {0 {}}')
        replace('  execsql COMMIT db2\n  execsql COMMIT',
            '  execsql COMMIT db2\n  if {[catchsql COMMIT] ne {1 {cannot commit - no transaction is active}}} {error {First WAL commit was not complete}}')
        first = source.index('  testvfs tvfs -default 1')
        last = source.index('  sqlite3 db  test.db', first)
        source = source[:first] + '''  # Each attached WAL has already committed before the reader releases its
  # snapshot. Capture the complete on-disk state at that successful boundary.
''' + source[last:]
        replace('    catchsql COMMIT\n  } {0 {}}', '    set result [catchsql COMMIT]\n    faultsim_save\n    set result\n  } {0 {}}')
        replace('      COMMIT;\n      SELECT * FROM t1;', '      SELECT * FROM t1;')
        notes.append('Retain all eleven assertions, attached databases, live reader snapshots, both complete '
            'write populations and restoration of the physical saved image. WAL commits succeed with the reader '
            'held; remove only the now-invalid second COMMIT and check its actual no-active-transaction error. '
            'Capture after the successful multi-WAL commit instead of a nonexistent super-journal deletion. '
            'This tests each committed database and does not claim cross-database atomic power-loss guarantees.')

    if name == 'lock2':
        replace('sqlite3 db test.db -key xyzzy', 'sqlite3 db test.db')
        replace('  execsql {pragma lock_status}\n} {main unlocked temp closed}',
            '  sqlite3_txn_state db main\n} {0}')
        replace('  catchsql {\n    COMMIT;\n  }\n} {1 {database is locked}}', '  catchsql {\n    COMMIT;\n  }\n} {0 {}}')
        replace('} {database is locked}\ndo_test lock2-1.8', '} "table abc abc [expr $AUTOVACUUM?3:2] {CREATE TABLE abc(a, b, c)}"\ndo_test lock2-1.8')
        replace('  catchsql {\n    COMMIT;\n  }\n} {0 {}}\ndo_test lock2-1.9', '  catchsql {\n    COMMIT;\n  }\n} {1 {cannot commit - no transaction is active}}\ndo_test lock2-1.9')
        notes.append('Retain the actual second OS process, every acknowledged transaction and competing writer, '
            'the held reader snapshot and final complete schema rows. WAL permits the first commit while the '
            'second process retains its old empty snapshot; its next read sees the newly committed table. '
            'The original retry COMMIT now correctly returns no-active-transaction. Observe public transaction '
            'state instead of native debug rollback lock_status. Remove only the unused codec key option; '
            'soft-limit controls retain their actual managed buffer-pool counterpart.')

    if name == 'journal1':
        source = source.replace('test.db-journal', 'test.db-wal')
        replace('  forcecopy test.db-wal test.db-wal-bu',
            '  sqlite3_db_cacheflush db\n  forcecopy test.db-wal test.db-wal-bu')
        notes.append('Retain all eight original randstr rows, transaction/delete/rollback, copied sidecar, '
            'main-file deletion and reopen with exact empty catalog. The retained sidecar is an actual WAL '
            'instead of a rollback journal. Flush the uncommitted delete through the public cache-flush API '
            'before copying it so the abandoned image contains real pending frames; do not change or repair '
            'the saved bytes. The unchanged native original separately preserves its rollback-journal result.')

    if name == 'imposter1':
        notes.append('Retain every original root-alias mutation, trigger log, NULL/nonunique/missing-index integrity '
            'assertion and final repair. The test-only imposter control aliases each actual allocated B-tree root '
            'in transient managed metadata, without substituting SQL results. Its reset reloads persisted catalog '
            'metadata to remove the transient aliases. Native private pointer/representation details are not exposed '
            'as a product API. Preserve all row goldens and corruption categories, including the original '
            'row-ordinal missing-index diagnostic patterns.')

    if name == 'symlink':
        replace('  execsql { CREATE TABLE t1(x) }',
            '  execsql { PRAGMA journal_mode=WAL; CREATE TABLE t1(x) }')
        source = source.replace('test.db-journal', 'test.db-wal')
        replace('    file exists test.db-wal\n  } 0', '    file exists test.db-wal\n  } 1')
        replace('  } [expr [atomic_batch_write test.db]==0]', '  } 1')
        replace('    PRAGMA journal_mode = delete;\n  } delete', '    PRAGMA journal_mode = WAL;\n  } wal')
        notes.append('Retain all file/directory/relative/absolute symbolic-link chains, broken-link creation, '
            'cycle/long-path errors, canonical filenames, no-follow opens and inherited ATTACH rejection. '
            'The two complete transaction loops observe actual WAL files instead of rollback journals; a WAL '
            'already exists after the setup CREATE, so its pre-write presence is exactly one. Retain all rows, '
            'commits, reopen and sidecar-path assertions. NOFOLLOW uses the real native Unix file-open policy; '
            'this is actual macOS execution, not a simulated Windows result.')

    if name == 'vacuummem':
        replace('set ans "#/[memory_used]/"', '# Native process-global malloc totals have no CLR counterpart.')
        for identity in ('1.1', '1.3', '1.5'):
            replace('do_test ' + identity + ' { memory_used } $ans',
                '# The standalone C allocator-total assertion is outside managed accounting.')
            excluded['vacuummem-' + identity] = 'Standalone sqlite3_status(MEMORY_USED) total for the native C allocator; no managed allocator-count equivalence.'
        notes.append('Retain the complete 100000-row/three-100-byte-blob fixture, all three indexes, full VACUUM and '
            'the exact 100000-row check. Exclude only the three standalone native process-global malloc-total '
            'assertions. SQL setup, cache budget, VACUUM and row populations are unchanged.')

    if name == 'pager2':
        assert source.count('PRAGMA journal_mode = memory') == 2
        source = source.replace('PRAGMA journal_mode = memory', 'PRAGMA journal_mode = WAL')
        replace('PRAGMA locking_mode = exclusive;', 'PRAGMA locking_mode = normal;')
        replace('  set sql { PRAGMA synchronous = off }',
            '  set sql "PRAGMA synchronous = $::env(M19_SCHEDULE_DURABILITY)"')
        replace('  tv devchar safe_append', '  # Keep conservative device guarantees in the retained WAL matrix.')
        replace('  tv devchar {}', '  # No optimistic native device characteristic is enabled.')
        replace('  tv sectorsize $s', '''  tv sectorsize $s
  set auto [expr {$otn==7 ? 1 : 0}]
  set ::SETUP_SQL "PRAGMA page_size=1024; PRAGMA auto_vacuum=$auto; PRAGMA journal_mode=WAL; PRAGMA synchronous=$::env(M19_SCHEDULE_DURABILITY)"''')
        replace('    faultsim_delete_and_reopen\n    execsql $sql',
            '    faultsim_delete_and_reopen\n    execsql $::SETUP_SQL\n    execsql $sql')
        start = source.index('do_test pager2-2.1 {')
        end = source.index('ifcapable shared_cache {', start)
        source = source[:start] + '# The two journal_mode=OFF-only assertions are outside the WAL contract.\n\n' + source[end:]
        replace('  db close\n  do_test pager2-3.1 {', '  catch {db close}\n  do_test pager2-3.1 {')
        excluded.update({f'pager2-2.{i}': 'The complete assertion tests journal_mode=OFF rollback/truncation; WAL-only product scope excludes that mode.' for i in (1, 2)})
        notes.append('Retain all eight full savepoint/rollback populations and their exact 1500-byte rows, held transaction '
            'boundaries, max-rowid and integrity assertions. MEMORY/exclusive and synchronous=OFF selectors become '
            'the owning WAL/NORMAL or WAL/FULL profile with independent cache owners; safe-append is left conservative. '
            'All actual sector sizes 512/1024/2048/4096/8192 are passed through the managed VFS. The seventh fixture '
            'chooses auto-vacuum before native WAL fixes its header. Exclude only the two standalone journal_mode=OFF '
            'assertions. Retain all three connections of the named shared-memory URI versus disk isolation test, '
            'mapping URI configuration to explicit DatabaseOptions.Uri and actual shared MemoryVfs storage.')

    if name == 'journal3':
        source = source.replace('test.db-journal', 'test.db-wal')
        replace('  faultsim_delete_and_reopen\n', '  faultsim_delete_and_reopen\n  execsql {PRAGMA journal_mode=WAL}\n')
        notes.append('Retain all four actual POSIX mode bits, raw filesystem observations, inserts and rollback. '
            'Observe the -wal file instead of the excluded rollback journal, preserving creation with the main database permissions. '
            'The original native source separately verifies -journal permissions; this is an actual macOS POSIX run, not a Windows result.')

    if name == 'softheap1':
        notes.append('Retain every original soft-limit query/set/negative-query assertion and auto-vacuum transaction rollback. '
            'The public managed limit controls owned buffer retention, not C malloc totals; this source asserts no native heap counts. '
            'Choose auto-vacuum before native WAL initializes page one.')

    if name == 'shmlock':
        notes.append('Retain all raw VFS lock/unlock assertions, repeated identities and all 100000 random iterations '
            'on each of two live owners. Map vfs_shmlock to independent actual OS-backed SHM handles at wal-index '
            'lock bytes 120..127, released when each database owner closes. Native-original preserves its own VFS. '
            'The unix-excl-only 255-reader native limit is inactive in the default profile; genuine Windows range '
            'restrictions remain a later platform branch, not a simulated host result.')

    if name == 'reservebytes':
        for identity in ('1.3.2', '1.4.2'):
            before = f'do_execsql_test {identity} {{ VACUUM }}'
            replace(before, before + '\ndb eval {PRAGMA wal_checkpoint(TRUNCATE)}')
        notes.append('Retain all original assertions, the complete 1000-row indexed fixture and live second connection. '
            'Use the public typed reserve-byte file control, retaining its deferred application until VACUUM. '
            'Checkpoint each completed VACUUM before the original raw main-file header read because the retained mode is WAL. '
            'The native original independently retains its rollback profile. Reserved bytes change real B-tree payload geometry, '
            'not just the observed header value.')

    if name == 'autovacuum':
        replace('  return [expr [file size test.db] / 1024]', '  return [db one {PRAGMA page_count}]')
        before = '  expr {[file size test.db] / 1024}'
        assert source.count(before) == 3
        source = source.replace(before, '  db eval {PRAGMA wal_checkpoint(TRUNCATE)}\n' + before)
        before = '  file size test.db'
        assert source.count(before) == 3
        source = source.replace(before, '  db eval {PRAGMA wal_checkpoint(TRUNCATE)}\n' + before)
        replace('  } {1 {database is locked}}', '  } {0 1}')
        replace('} [expr 561 + (($i >= $pending_byte_page)?1:0)]',
            '} [expr {$::m19_backend eq "puma" ? 559 : 561 + (($i >= $pending_byte_page)?1:0)}]')
        for old, new in ((73, 74), (354, 358), (286, 289)):
            replace('} {' + str(old) + '}', '} [expr {$::m19_backend eq "puma" ? ' + str(new) + ' : ' + str(old) + '}]')
        notes.append('Retain all six complete 20-row overflow deletion orders, 528-table root relocation, '
            'statement rollback, in-memory cases and reserved-page growth/shrink boundaries. '
            'file_pages reads the actual WAL snapshot page count, including the original open-transaction observations; '
            'raw filesystem assertions checkpoint committed WAL pages first. Preserve tester.tcl reserved byte 65536 '
            'in the managed pager so the original pointer-map and lock-page populations remain real. '
            'BEGIN EXCLUSIVE retains WAL reader access, so the original peer auto-vacuum query returns 1 successfully. '
            'The independent original retains its rollback busy result and physical file observations.')
        notes.append('Native fresh files choose the original auto-vacuum mode before WAL creates page one. '
            'Four exact managed page-count goldens reflect schema and index packing: 559 pages for all 528 roots, '
            'and 74/358/289 pages for the complete 32-row collision populations. Root identities, row results, '
            'all deletion orders and integrity checks remain unchanged; no physical assertion is replaced by a broad bound.')

    if name == 'tkt2686':
        before = '  PRAGMA auto_vacuum=1;\n  CREATE TABLE filler (fill);'
        replace(before, '  PRAGMA auto_vacuum=1;\n  PRAGMA journal_mode=WAL;\n  CREATE TABLE filler (fill);')
        notes.append('Retain all 1999 non-auto-vacuum and 2000 auto-vacuum iterations, each with the original '
            '50-page cap, fill-until-FULL, DELETE, integrity and transaction cleanup. Re-enable WAL on the '
            'new second database after selecting auto-vacuum, before creating its table. The compiled managed randstr '
            'fixture preserves the reviewed seed-one LCG, alphabet and original test_func.c 999-byte clamp.')

    if name == 'incrvacuum2':
        before = '  file size test.db\n'
        assert source.count(before) == 4
        source = source.replace(before, '  db eval {PRAGMA wal_checkpoint(TRUNCATE)}\n' + before)
        before = '    list [file size test.db] [file size test2.db]'
        assert source.count(before) == 6
        source = source.replace(before, '    db eval {PRAGMA wal_checkpoint(TRUNCATE)}\n' + before)
        replace('  sqlite3 db test.db\n\n  do_execsql_test 4.1 {',
            '  set ::m19_open_page_size 512\n  sqlite3 db test.db\n  db eval {PRAGMA auto_vacuum=2; PRAGMA journal_mode=WAL}\n\n  do_execsql_test 4.1 {')
        replace('  do_test 4.2 {', '  db eval {PRAGMA wal_checkpoint(TRUNCATE)}\n  do_test 4.2 {')
        replace('reset_db\nif {[wal_is_capable]} {',
            'set ::m19_open_page_size 4096\nset ::SETUP_SQL "PRAGMA page_size=4096; PRAGMA auto_vacuum=2; PRAGMA journal_mode=WAL; PRAGMA synchronous=$::env(M19_SCHEDULE_DURABILITY)"\nreset_db\nif {[wal_is_capable]} {')
        for identity, size, auto in (('5.4', 1024, 0), ('5.9', 65536, 2)):
            replace('  reset_db\n  do_execsql_test ' + identity + ' {',
                f'  set ::m19_open_page_size {size}\n  set ::SETUP_SQL "PRAGMA page_size={size}; PRAGMA auto_vacuum={auto}; PRAGMA journal_mode=WAL; PRAGMA synchronous=$::env(M19_SCHEDULE_DURABILITY)"\n  reset_db\n  do_execsql_test ' + identity + ' {')
        replace('} {0 40 40}', '} {0 41 41}')
        replace('} {0 12 12}', '} {0 13 13}')
        source = full_frame_goldens(source, [
            ('incrvacuum2-5.3', ('0 41 41', '0 43 43')),
            ('incrvacuum2-5.7', ('/0 196. 196./', '0 1970 1970')),
            ('incrvacuum2-5.12', ('0 13 13', '0 15 15')),
        ])
        source = incremental_layout(source)
        notes.append('Retain every original assertion, attached-schema shrink, full 4096-row/400-byte freelist population, '
            'one-page vacuum loop, 37-root transaction, two-million-byte insert/delete and 64 KiB-page ten-root transaction. '
            'Choose each original geometry before eager WAL initialization and checkpoint before raw main-file size observations. '
            'Checkpoint the prepared 4096-row image before measuring new one-page vacuum WAL frames, matching the original '
            'rollback-to-WAL measurement boundary. Use the actual 16 MiB reserved-page position in the final stage.')
        notes.append('Retained WAL initialization contributes one metadata frame to the 37-root and ten-root totals '
            '(41/13 on both native policies and managed NORMAL). Exact managed FULL goldens include conservative sector '
            'padding: 43/1970/15 frames at the three final checkpoints. The 512-byte one-page shrink WALs '
            'retain unchanged 4096-byte sector neighbors: exact first/maximum extents are 8608/12896 bytes '
            'in NORMAL and 12360/16648 in FULL, versus native 1104/1640. At every original shrink position, '
            'verify WAL header/frame checksums with the pinned upstream helper and compare each latest page '
            'to the actual prior checkpointed main image. Require only one to three changed pages, '
            'unchanged neighbors in those same sectors, exact one-free-page progress through pointer-map '
            'and pending-byte boundaries, and the final three-page/no-op image. Extra recovery/padding '
            'frames do not grant permission to rewrite the freelist.')

    if name == 'walcrash4':
        replace('      faultsim_restore_and_reopen\n', '      faultsim_restore_and_reopen\n      db close\n')
        replace('    do_execsql_test 1.nExtra=$nExtra.i=$i.2 {', '    sqlite3 db test.db\n    do_execsql_test 1.nExtra=$nExtra.i=$i.2 {')
        notes.append('Retain all 100 child processes, ten root-count geometries, original 170000-byte blobs, explicit FULL commits, '
            'abrupt crash and count/integrity assertions. Close the restored observer before launching the child and reopen it '
            'before recovery: native Open is originally lazy, whereas the WAL-profile setup and managed Open touch its WAL index. '
            'Managed children execute the unchanged generated Tcl/SQL through the test6.c write-list translation and require '
            'exit 255 plus a per-cut receipt. Both parent profiles retain the original child FULL contract; this source does not '
            'claim NORMAL committed-transaction durability. The unchanged original independently runs all 201 native assertions.')

    if name == 'walcrash3':
        replace('proc tvfs_callback {method file arglist} {', 'proc tvfs_callback {method file args} {')
        replace('do_test 2.1 {\n  sqlite3 db test.db', 'set ::m19_open_page_size 512\ndo_test 2.1 {\n  sqlite3 db test.db')
        notes.append('Retain all 998 truncation-race inserts and every observed copy/recovery assertion, then the full 1501-row '
            '512-byte baseline and all 9998 seeded power-loss children. Select the original second-stage geometry before eager '
            'WAL initialization. The parent policy varies NORMAL/FULL in the truncation section; the original child explicitly '
            'requires FULL and is never relabelled as a NORMAL committed-durability test. Managed children execute the generated '
            'Tcl/SQL using the actual buffered write-list crash VFS, with exit/seed/action receipts and independent native integrity '
            'on a copied crash image before managed recovery. Physical packing can change the iterations at which truncation '
            'occurs; every actual truncation copy must keep both original assertions. The pinned original callback accepts three '
            'arguments, but test_vfs.c xWrite supplies five; native test_vfs ignores that Tcl callback error and never executes '
            'its copy branch. Accept the original unused trailing arguments on both retained engines, so actual truncate/write '
            'callbacks are observable. In this complete capture no same-commit post-truncate xWrite occurs: SQLite and the fixed ' +
            'managed WAL limit size only after publication. The conditional copy assertions therefore receive no execution ' +
            'credit; separate M19WalSizeLimitTests exercise real before/after truncation cuts. Keep the unchanged native run ' +
            'as evidence of this upstream test-helper gap, not '
            'as proof that its unexecuted conditional assertions passed.')

    if name == 'pager3':
        for line in ('  1 "PRAGMA journal_mode = DELETE"  delete        0\n',):
            replace(line, '')
        replace('  do_test         pager3-1.$tn.2 { file exists test.db-journal } $j\n', '')
        excluded['pager3-1.1.1'] = 'Rollback-journal mode control, outside the retained WAL contract.'
        for number in range(1, 7):
            excluded[f'pager3-1.{number}.2'] = 'Rollback-journal creation/persistence observation; all separable CREATE, INSERT and SELECT assertions remain.'
        notes.append('Retain all three ordinary SQL assertions and both supported exclusive/normal locking-mode controls. Exclude only the explicit rollback-mode control and six rollback-journal presence observations; the unchanged native original independently executes all twelve assertions.')

    if name == 'pager4':
        replace('file rename test.db test-xyz.db\ndo_catchsql_test pager4-1.2',
                'db eval {PRAGMA wal_checkpoint(TRUNCATE)}\nfile rename test.db test-xyz.db\ndo_catchsql_test pager4-1.2')
        replace('sqlite3 db2 test.db\ndb2 eval {CREATE TABLE t2(x,y,z)}',
                'sqlite3 db2 replacement.db\ndb2 eval {CREATE TABLE t2(x,y,z); PRAGMA wal_checkpoint(TRUNCATE)}\nfile rename replacement.db test.db')
        start = source.index('# We can write to a renamed database if journal_mode=OFF or')
        end = source.index('finish_test', start)
        source = source[:start] + '# OFF/MEMORY writes and rollback-mode selectors are outside the retained WAL contract.\n\n' + source[end:]
        before = '} {1 {attempt to write a readonly database}}'
        assert source.count(before) == 2
        source = source.replace(before, '} [expr {$::m19_backend eq "native" ? {0 {}} : {1 {attempt to write a readonly database}}}]')
        replace('do_catchsql_test pager4-1.5 {\n  SELECT * FROM t1;\n} {0 {673 stone philips}}',
                'do_catchsql_test pager4-1.5 {\n  SELECT * FROM t1;\n} [expr {$::m19_backend eq "native" ? {0 {948 stone philips}} : {0 {673 stone philips}}}]')
        for number in range(7, 12):
            excluded[f'pager4-1.{number}'] = 'Explicit OFF/MEMORY or rollback-journal behavior after renaming; retained 1.1–1.6 cover live reads, both moved/replaced write failures and writes after restoring the same inode.'
        notes.append('Retain the original live connection throughout rename, replacement and restoration, with all six result assertions. '
            'Checkpoint its initial WAL before moving the main file. Build/checkpoint the replacement under a separate pathname and '
            'rename its main file into place, so its creation cannot consume the still-live original inode WAL sidecars. '
            'Keep the replacement connection open until the original close point. Native pager.c skips databaseIsUnmoved in its WAL '
            'writer branch, so those two native WAL writes succeed and the later value is 948; the managed safety contract rejects '
            'both and retains 673. Assert each exact result explicitly; retain the original error code and canonical SQL message '
            'on the managed boundary. The original native rollback source remains unchanged.')

    if name == 'wal':
        replace('source $testdir/wal_common.tcl\n', 'source $testdir/wal_common.tcl\n' + r'''
# Keep the complete source SQL while selecting the retained policy in its
# explicit OFF/NORMAL/FULL statements. Original/native runs remain unchanged.
rename execsql m19_wal_execsql
proc execsql {sql args} {
  regsub -all -nocase {PRAGMA ((main|aux)\.)?synchronous\s*=\s*(off|normal|full)} $sql "PRAGMA \\1synchronous=$::env(M19_SCHEDULE_DURABILITY)" sql
  uplevel 1 [list m19_wal_execsql $sql {*}$args]
}
''')
        replace('  [lindex $args 0] eval { PRAGMA synchronous = normal }',
                '  [lindex $args 0] eval "PRAGMA synchronous=$::env(M19_SCHEDULE_DURABILITY)"')
        replace('      sqlite3 db test.db\n      set rc [catch { db one {PRAGMA integrity_check} } msg]', '      set rc [catch { sqlite3 db test.db; db one {PRAGMA integrity_check} } msg]')
        replace('    db close\n  }\n}\n\n#-------------------------------------------------------------------------\n# The following test - wal-19.*', '    catch {db close}\n  }\n}\n\n#-------------------------------------------------------------------------\n# The following test - wal-19.*')
        replace('foreach mode {OFF MEMORY PERSIST DELETE TRUNCATE WAL}', 'foreach mode {WAL}')
        for mode in ('OFF', 'MEMORY', 'PERSIST', 'DELETE', 'TRUNCATE'):
            excluded[f'wal-25.{mode}'] = 'Explicit transition from an unsupported rollback/OFF/MEMORY journal mode into WAL; the original WAL-to-WAL attached-schema permutation remains.'
        replace('foreach pgsz {512 1024 2048 4096 8192 16384 32768 65536} {',
                'foreach pgsz {512 1024 2048 4096 8192 16384 32768 65536} {\n  set ::SETUP_SQL "PRAGMA page_size=$pgsz; PRAGMA journal_mode=WAL; PRAGMA synchronous=$::env(M19_SCHEDULE_DURABILITY);"')
        replace('  set ::SETUP_SQL "PRAGMA page_size=$pgsz; PRAGMA journal_mode=WAL; PRAGMA synchronous=$::env(M19_SCHEDULE_DURABILITY);"',
                '  set ::m19_open_page_size $pgsz')
        replace('incr ::do_not_use_codec -1', 'incr ::do_not_use_codec -1\nunset ::m19_open_page_size')
        replace('    file exists test.db-wal\n  } 0', '    expr {[file exists test.db-wal] && [file size test.db-wal]>0}\n  } 0')
        replace('    CREATE TABLE t1(a, b);\n    PRAGMA journal_mode = WAL;\n    INSERT INTO t1 VALUES(1, 2);', '    CREATE TABLE t1(a, b);\n    PRAGMA journal_mode = WAL;\n    PRAGMA wal_checkpoint(TRUNCATE);\n    INSERT INTO t1 VALUES(1, 2);')
        assert source.count('  execsql { ROLLBACK TO tr }') == 2
        source = source.replace('  execsql { ROLLBACK TO tr }',
            '  if {$::m19_backend eq "puma"} {sqlite3_db_cacheflush db}\n  execsql { ROLLBACK TO tr }')
        for identity in ('wal-11.4', 'wal-11.10'):
            begin = source.index('do_test '+identity+' {')
            end = source.index('  list [expr [file size test.db]/1024] [file size test.db-wal]', begin)
            source = source[:end]+'  if {$::m19_backend eq "puma"} {sqlite3_db_cacheflush db}\n'+source[end:]
        replace('hexio_write test.db-wal [expr 24 + $nFrame*(24+1024) + 20] 00000000', '''set damagedFrame $nFrame
    if {$::m19_backend eq "puma"} {
      if {$::env(M19_SCHEDULE_DURABILITY) eq "Full"} {
        set damagedFrame [expr {($nFrame/2)*4 + ($nFrame%2)}]
      } elseif {$nFrame>=2} {
        # The first two-page transaction also protects unchanged page 1.
        incr damagedFrame
      }
    }
    hexio_write test.db-wal [expr 24 + $damagedFrame*(24+1024) + 20] 00000000''')
        prelude = r'''
rename do_test m19_wal_do_test
proc do_test {name body expected} {
  if {![string match wal-* $name]} {set name "wal-$name"}
  if {[string match wal-17.*.1 $name] && $::env(M19_SCHEDULE_DURABILITY) eq "Normal"} {set expected 91688}
  if {$::m19_backend eq "puma"} {
    foreach {pattern original adapted} {
      wal-4.4.4 {1} {0}
      wal-4.5.4 {1} {0}
      wal-8.2 {69632} {68608}
      wal-11.4 {3 33568} {3 41952}
      wal-11.6 {3 41952} {3 80728}
      wal-11.8 {37 41952} {38 80728}
      wal-11.10 {37 35664} {38 39856}
      wal-11.12 {37 35664} {38 32}
      wal-11.14 {37 35664} {38 5272}
      wal-11.9 {37 1} {38 1}
      wal-16.9.4 {0 -1 -1} {0 0 0}
      wal-24.3 {86016} {84992}
    } {
      if {[string match $pattern $name]} {
        if {$expected ne $original} {error "Unreviewed WAL physical golden: $name / $expected"}
        set expected $adapted
        break
      }
    }
    if {$::env(M19_SCHEDULE_DURABILITY) eq "Full"} {
      foreach {pattern original adapted} {
        wal-1.2 {2128} {4224}
        wal-7.1 {1024 3176} {1024 8416}
        wal-7.2 {2048 3176} {2048 8416}
        wal-10.*.12 {0 {0 7 7}} {0 {0 24 24}}
        wal-10.*.14 {0 {0 8 7}} {0 {0 28 24}}
        wal-10.*.16 {0 {0 8 8}} {0 {0 28 28}}
        wal-10.*.17 {0 8 8} {0 28 28}
        wal-10.*.23 {0 9 9} {0 32 32}
        wal-10.*.25 {0 9 9} {0 32 32}
        wal-10.*.29 {0 {0 3 0}} {0 {0 12 0}}
        wal-10.*.30 {0 3 0} {0 12 0}
        wal-10.*.36 {0 {0 8 8}} {0 {0 32 32}}
        wal-10.*.36 {a b c d} {a b c d}
        wal-10.*.37 {0 9 9} {0 36 36}
        wal-11.1 {1 3} {1 4}
        wal-11.2 {3 3176} {3 4224}
        wal-11.3 {3 4224} {3 8416}
        wal-11.4 {3 41952} {3 46144}
        wal-11.6 {3 80728} {3 87016}
        wal-11.8 {38 80728} {38 87016}
        wal-11.14 {38 5272} {38 16800}
        wal-12.1 {1 5272} {1 12608}
        wal-12.2 {3 1} {3 4}
        wal-12.3 {3 2} {3 8}
        wal-16.*.2 {1024 10512} {1024 12608}
        wal-16.*.3 {1024 13656} {1024 20992}
        wal-16.*.5 {7168 10512} {7168 12608}
        wal-16.*.5 {1024 10512} {1024 12608}
        wal-16.*.6 {7168 13656} {7168 20992}
        wal-16.*.6 {1024 13656} {1024 20992}
        wal-16.*.4 {0 10 10} {0 12 12}
        wal-16.*.4 {0 13 13} {0 20 20}
        wal-18.0 {3072 6320} {3072 12608}
        wal-24.5 {1080} {4224}
      } {
        if {[string match $pattern $name] && $expected eq $original} {set expected $adapted; break}
      }
      if {$name eq "wal-23.4"} {set expected [string map {{recovered 2 frames} {recovered 8 frames}} $expected]}
    } elseif {$name eq "wal-23.4"} {
      set expected [string map {{recovered 2 frames} {recovered 3 frames}} $expected]
    }
  }
  uplevel 1 [list m19_wal_do_test $name $body $expected]
}
'''
        replace('source $testdir/wal_common.tcl\n', 'source $testdir/wal_common.tcl\n'+prelude)
        notes.append('Explicit FlushCache exposes private undo as real uncommitted WAL frames at the original rollback/spill boundaries. Keep the complete recovery/row/integrity checks; record physical truncation and page-packing differences separately. Managed commit appends authoritative private pages again after an explicit spill, so the 38-page fixture retains all 77 NORMAL / 83 FULL frames; no physical write is elided to match a native count. FULL checksum damage selects the same transaction boundary with padded frames included. Checkpoint the log-notice baseline table before its two inserts, as the original rollback-created baseline did. An eagerly opened empty WAL is accepted at 24.2 only when its actual length is zero.')
        notes.append('Retain all SQL, generators, page sizes, multi-client/process schedules and physical WAL observations. Explicit synchronous selectors follow the owner-selected NORMAL/FULL policy. Move only the corruption catch boundary around eager Open plus integrity_check and allow cleanup after rejected Open. Select each original multi-client page size before WAL initialization. The native disabled external-pagecache arena maps to the managed allocator without claiming native arena statistics. Simulated device sector sizes are supplied by the actual managed IVfs file.')

    if name == 'wal2':
        replace('  testvfs tvfs -noshm 1\n  sqlite3 db test.db -vfs tvfs\n  catchsql { SELECT * FROM data }',
                '  testvfs tvfs -noshm 1\n  list [catch {sqlite3 db test.db -vfs tvfs; execsql { SELECT * FROM data }} message] $message')
        replace('do_test wal2-4.3 {\n  db close', 'do_test wal2-4.3 {\n  catch {db close}')
        # Exclusive locking is implemented. Preserve those controls and all
        # ordinary SQL; only SQLite's private lock_status diagnostic is absent.
        begin = source.index('do_test wal2-6.1.1')
        end = source.index('# Test a theory about the checksum algorithm.')
        section = source[begin:end]
        section = re.sub(r'(?i)pragma\s+lock_status\s*;?', '', section)
        source = source[:begin] + section + source[end:]
        for identity, body, expected in (
            ('6.1.2', '  execsql {  }', 'main unlocked temp closed'),
            ('6.3.2', '  execsql { PRAGMA journal_mode = DELETE }\n  file exists test.db-wal', '0'),
            ('6.3.3', '  execsql {  }', 'main exclusive temp closed'),
            ('6.3.5', '  execsql {  }', 'main exclusive temp closed'),
            ('6.3.7', '  execsql {  }', 'main exclusive temp closed'),
        ):
            source, count = re.subn(r'^do_test wal2-'+re.escape(identity)+r' \{\n.*?^\} \{'+re.escape(expected)+r'\}\n', '', source, flags=re.M | re.S)
            assert count == 1, identity
            excluded['wal2-'+identity] = 'Private lock_status diagnostic or rollback-journal transition; exclusive-mode controls and all separable ordinary SQL remain.'
        for identity in ('6.3.4.1', '6.3.6.1'):
            replace('  do_test wal2-'+identity+' {\n    list [file exists test.db-wal] [file exists test.db-journal]\n  } {0 1}', '')
            excluded['wal2-'+identity] = 'Rollback-journal presence after an excluded journal-mode transition; retain the surrounding transaction and inserts.'
        source = source.replace('if {[atomic_batch_write test.db]==0} {\n\n}', '')
        replace('  T filter xShmLock\n  execsql { INSERT INTO t2 VALUES(\'VII\', \'VIII\') }',
                '  # Managed exclusive mode retains SHM locks and exits immediately;\n  # there is no native elided-lock reacquisition to fault here.\n  execsql { INSERT INTO t2 VALUES(\'VII\', \'VIII\') }')
        begin = source.index('do_test wal2-6.6.3 {')
        end = source.index('do_test wal2-6.6.2 {', begin)
        source = source[:begin] + 'sqlite3 db2 test.db -vfs T\n' + source[end:]
        excluded['wal2-6.6.3'] = 'Peer BUSY depends on remaining in exclusive mode after a failed exclusive-mode exit; retain all original rows and the final independent peer read.'
        for number, settings in ((1, '0 0'), (4, '0 1'), (7, '1 0'), (10, '1 1')):
            pattern = rf'^  {number}\s+\{{{settings} off\}}[^\n]*\n'
            source, count = re.subn(pattern, '', source, flags=re.M)
            assert count == 1
            for suffix in range(1, 6):
                excluded[f'wal2-15.{number}.{suffix}'] = 'Explicit synchronous=OFF sync-event permutation; all eight NORMAL/FULL and fullfsync/checkpoint_fullfsync combinations remain.'
        replace('      INSERT INTO t3 SELECT randomblob(900) FROM t3;\n    ROLLBACK;',
                '      INSERT INTO t3 SELECT randomblob(900) FROM t3;\n  }\n  if {$::m19_backend eq "puma"} {sqlite3_db_cacheflush db}\n  execsql {\n    ROLLBACK;')
        replace('  wal_set_walhdr test.db-wal $hdr\n  catchsql { SELECT * FROM t1 }',
                '  wal_set_walhdr test.db-wal $hdr\n  if {[file exists test.db-shm]} {hexio_write test.db-shm 0 [string repeat 00 96]}\n  catchsql { SELECT * FROM t1 }')
        replace('    INSERT INTO t1 VALUES(zeroblob(8188*1020));\n    CREATE TABLE t2(y);',
                '    INSERT INTO t1 VALUES(zeroblob(8188*1020));\n  }\n  if {$::m19_backend eq "puma"} {execsql {CREATE TABLE m19_root_alignment(x)}}\n  execsql {\n    CREATE TABLE t2(y);')
        replace('  } $r($can_open)\n', '  } $r([expr {$can_open && ($::m19_backend ne "puma" || $can_read)}])\n')
        replace('        catchsql { SELECT * FROM t1 }\n      } $a($can_read)',
                '        list [catch {if {![llength [info commands db]]} {sqlite3 db test.db}; execsql {SELECT * FROM t1}} message] $message\n      } $a($can_read)')
        replace('        catchsql { INSERT INTO t1 DEFAULT VALUES }\n      } $b($can_read,$can_write)',
                '        list [catch {if {![llength [info commands db]]} {sqlite3 db test.db}; execsql {INSERT INTO t1 DEFAULT VALUES}} message] $message\n      } $b($can_read,$can_write)')
        replace('  do_test 15.$tn.2 {',
                '  # The original table was created in rollback mode. Persist the\n  # identical base before observing the first WAL restart sync.\n  execsql {PRAGMA wal_checkpoint(TRUNCATE)}\n  do_test 15.$tn.2 {')
        prelude = r'''
rename do_test m19_wal2_do_test
proc do_test {name body expected} {
  if {![string match wal2-* $name]} {set name "wal2-$name"}
  foreach {pattern prior retained} {
    wal2-6.1.3 {main exclusive temp closed} {}
    wal2-6.1.4 {normal main exclusive temp closed} {normal}
    wal2-6.1.5 {1 2 main shared temp closed} {1 2}
    wal2-6.1.6 {main shared temp closed} {}
    wal2-6.2.1 {exclusive wal main exclusive temp closed} {exclusive wal}
    wal2-6.2.2 {main exclusive temp closed} {}
    wal2-6.2.4 {1 2 main shared temp closed} {1 2}
    wal2-6.2.5 {main exclusive temp closed} {}
    wal2-6.2.6 {normal main exclusive temp closed} {normal}
    wal2-6.2.7 {main shared temp closed} {}
    wal2-6.2.8 {1 2 3 4 main shared temp closed} {1 2 3 4}
    wal2-6.2.9 {1 2 3 4 5 6 main shared temp closed} {1 2 3 4 5 6}
  } {
    if {[string match $pattern $name]} {
      if {$expected ne $prior} {error "Unreviewed exclusive-mode result: $name / $expected"}
      set expected $retained
      break
    }
  }
  if {$::m19_backend eq "puma"} {
    if {[string match wal2-1.*.2 $name]} {
      set individual {}
      foreach lock $expected {
        if {$lock eq "1 2 lock exclusive"} {
          lappend individual {1 1 lock exclusive} {2 1 lock exclusive}
        } elseif {$lock eq "1 2 unlock exclusive"} {
          lappend individual {2 1 unlock exclusive} {1 1 unlock exclusive}
        } else {lappend individual $lock}
      }
      set expected $individual
    }
    if {$name eq "wal2-6.4.2.2"} {
      set expected {{3 1 lock shared} {3 1 unlock shared} {3 1 lock shared} {0 1 lock exclusive} {3 1 unlock shared} {4 1 lock exclusive} {4 1 unlock exclusive} {4 1 lock shared} {0 1 unlock exclusive} {4 1 unlock shared} {3 1 lock shared} {3 1 unlock shared} {3 1 lock shared} {0 1 lock exclusive} {3 1 unlock shared} {4 1 lock shared} {0 1 unlock exclusive} {4 1 unlock shared}}
    }
    if {$name in {wal2-6.4.6.2 wal2-6.4.7.2}} {
      set expected {{4 1 lock shared} {0 1 lock exclusive} {0 1 unlock exclusive} {4 1 unlock shared} {4 1 lock exclusive} {4 1 unlock exclusive} {4 1 lock shared} {4 1 unlock shared}}
    }
    if {$::env(M19_SCHEDULE_DURABILITY) eq "Full"} {
      if {$name eq "wal2-4.1"} {set expected {wal 0 8 8}}
      if {$name eq "wal2-6.5.1"} {set expected {wal exclusive 0 4 4 wal}}
      if {$name eq "wal2-6.5.3"} {set expected {0 8 8}}
    } else {
      if {$name eq "wal2-6.5.1"} {set expected {wal exclusive 0 3 3 wal}}
      if {$name eq "wal2-6.5.3"} {set expected {0 4 4}}
    }
    if {[string match wal2-14.*.2 $name]} {set expected {10 0 5 5 0 2 2}}
    if {[string match wal2-14.*.5 $name]} {lset expected 0 7}
  }
  uplevel 1 [list m19_wal2_do_test $name $body $expected]
}
'''
        replace('source $testdir/wal_common.tcl\n', 'source $testdir/wal_common.tcl\n'+prelude)
        notes.append('Retain all original WAL-index header/checksum/hash mutations, all 8 MiB overflow data and rollback rows, POSIX permission combinations, supported exclusive-mode selectors and actual lock/sync observations. Managed recovery acquires CKPT/RECOVER separately and SQL preparation may take an additional reader snapshot. Exclusive mode retains SHM locking and exits immediately, so native lock-elision/reacquisition is not claimed. Exclude only its dependent peer-BUSY assertion, four private lock_status-only assertions, three rollback-transition/file-presence assertions, and twenty OFF sync assertions. All separable SQL and final peer rows remain.')
        notes.append('Managed denser overflow storage places t2 at 8191; insert one empty alignment-table root after the entire original 8188*1020-byte payload to retain the required >=8192 hash/page boundary. Flush the full uncommitted workload before rollback. Invalidate both existing SHM header copies after the original future-WAL-version mutation so eager recovery cannot mask it. Eager-open permission failures are asserted at Open, and the retained read/write checks each retry the real failed Open. Managed sync counters count real file/directory calls, including the extra directory sync after close-time unlink. Persist the rollback-created base table before the section-15 restart-sync matrix; all eight explicit NORMAL/FULL/fullfsync combinations retain their original sync goldens. FULL physical frame counts include conservative sector padding.')

    if name == 'wal3':
        replace('do_test wal3-1.0 {\n  execsql {',
                'do_test wal3-1.0 {\n  execsql [string map [list %POLICY% $::env(M19_SCHEDULE_DURABILITY)] {')
        replace('    PRAGMA synchronous = normal;', '    PRAGMA synchronous = %POLICY%;')
        replace('    PRAGMA cache_size = 10;\n  }\n  set x', '    PRAGMA cache_size = 10;\n  }]\n  set x')
        replace('} 4056', '} [expr {$::m19_backend eq "puma" ? ($::env(M19_SCHEDULE_DURABILITY) eq "Full" ? 4053 : 4052) : 4056}]')
        replace('      BEGIN;\n        INSERT INTO t1 SELECT a_string(800) FROM t1 LIMIT 100;\n      ROLLBACK;\n      PRAGMA integrity_check;', '      BEGIN;\n        INSERT INTO t1 SELECT a_string(800) FROM t1 LIMIT 100;\n    }\n    if {$::m19_backend eq "puma"} {\n      set before [wal_frame_count test.db-wal 1024]\n      sqlite3_db_cacheflush db\n      if {[wal_frame_count test.db-wal 1024]<=$before} {error {No uncommitted WAL frames reached the hash-cleanup boundary}}\n    }\n    execsql {\n      ROLLBACK;\n      PRAGMA integrity_check;')
        replace('  1 off     \n    {}\n', '')
        excluded['wal3-3.1'] = 'Explicit synchronous=OFF xSync assertion; retain the original NORMAL and FULL sync-event assertions.'
        replace('if {$::barrier_count == 2}',
                'if {$::barrier_count == ($::m19_backend eq "puma" ? 1 : 2)}')
        replace('      sqlite3 db2 test.db\n      if { $::wal3_do_lockfailure } { T filter xShmLock }\n      set ::testrc [ catch { db2 eval "SELECT * FROM t1" } ::testmsg ]\n      T filter {}\n      db2 close', '      if { $::wal3_do_lockfailure } { T filter xShmLock }\n      set ::testrc [ catch { sqlite3 db2 test.db; db2 eval "SELECT * FROM t1" } ::testmsg ]\n      T filter {}\n      catch {db2 close}')
        source = full_frame_goldens(source, [('wal3-6.1.3', ('0 4 4', '0 12 12')), ('wal3-6.2.2', ('0 4 4', '0 12 12'))])
        notes.append('The managed barrier fixture invokes the actual recovery-header partial-publication observer while WRITE/CHECKPOINT/RECOVER locks remain held. It records that one semantic boundary instead of claiming all native barrier invocations; native keeps its original second-barrier trigger. Catch eager Open plus the original SELECT for the competing reader, and arm the lock fault before Open. FULL checkpoint goldens include every padded frame.')
        notes.append('Retain all 4018 large rows, all 49 hash-cleanup rounds, external/copied-image integrity checks, 50 simultaneous reader snapshots and both 8192-row multi-process index builds. Initial mutation workload follows the selected policy; the explicit NORMAL/FULL sync-event assertions keep their own requested policy. Managed initial page packing has 4052 pages, with one extra FULL padding frame. Flush private undo at every original uncommitted rollback boundary and require actual additional WAL frames before cleanup. Only the OFF durability assertion is excluded.')

    if name == 'savepoint6':
        replace('  sql { PRAGMA synchronous = off }',
                '  sql "PRAGMA synchronous=$::env(M19_SCHEDULE_DURABILITY)"')
        notes.append('Keep all four original 1000-iteration savepoint/mutation schedules, TEMP and small-cache variants, original random stream and complete independent Tcl model/integrity assertions. The original nosync variant uses the retained owner-selected NORMAL/FULL policy; the independent unchanged native source still runs OFF.')

    if name == 'varint':
        notes.append('Keep all 160 source assertions, 5000 values per assertion and twenty decoder reads per write from test3.c:btree_varint_test. The managed API has one bounded decoder; the original 32-bit branch checks narrowing its actual result to uint.')
    if name == 'rowallock':
        notes.append('Choose the original 4096-byte page size before native WAL initialization. Retain both original same-process and child-process client permutations, read-only mmap reads, rejected writes and WAL-presence observations.')
    if name == 'external_reader':
        notes.append('Retain both same-process and child-process permutations. The managed ExternalReader file control queries the real POSIX WAL reader byte range without consulting local lock owners or releasing locks. Preserve the original Windows guard; this receipt records only the host Unix branch.')
    if name == 'tkt3093':
        replace('  catch {sqlite3_enable_shared_cache 0}', '  # Both retained engines use independent caches; no shared-cache setting is changed.')
        notes.append('Omit only the explicit shared-cache disable, already the retained profile. Keep both live connections, the reentrant COMMIT in the first busy callback and both final row checks.')
    if name in ('walshared', 'tkt-f7b4edec'):
        replace('set ::enable_shared_cache [sqlite3_enable_shared_cache 1]', '# Use independent WAL connections in the managed API.')
        replace('sqlite3_enable_shared_cache $::enable_shared_cache', '# No process-global shared-cache toggle was enabled.')
        notes.append('Retain all SQL, callback and connection schedules with independent WAL caches; the unchanged native original separately exercises shared-cache behavior.')
    if name == 'walshared':
        replace('''  catchsql { PRAGMA wal_checkpoint } db2
} {1 {database table is locked}}''', '''  set result [catchsql { PRAGMA wal_checkpoint } db2]
  if {[lindex $result 0]!=0 || [llength [lindex $result 1]]!=3} {error "Peer checkpoint failed: $result"}
  lassign [lindex $result 1] busy frames backfill
  if {$busy!=0 || $frames<=0 || $backfill!=$frames} {error "Incomplete peer backfill: $result"}
  list 0 0
} {0 0}''')
        notes.append('The writer still cannot checkpoint its own transaction. An independent peer may PASSIVE-checkpoint the committed prefix; require success, positive frame count and complete backfill of that prefix while the writer is held. Preserve the 16-row random-blob workload and post-commit integrity check.')
    if name == 'tkt1667':
        notes.append('Retain both 500-row workloads and every individual delete/integrity assertion. Apply the original 210944-byte reserved-page location to managed B-tree allocation and pointer-map geometry; operating-system lock bytes remain at the production offset because this source has no peer process. Select FULL auto-vacuum before WAL initialization.')

    if name in ('tkt1512', 'tkt2920'):
        assert source.count('  file size test.db') == (3 if name == 'tkt1512' else 1)
        source = source.replace('  file size test.db', '  execsql {PRAGMA wal_checkpoint(TRUNCATE)}\n  file size test.db')
        notes.append('Checkpoint the retained WAL at each original physical file-size observation. Keep every original page limit, allocation, failure, auto-rollback, VACUUM and integrity assertion.')

    if name == 'tkt-5d863f876e':
        assert source.count('      PRAGMA journal_mode = DELETE;') == 2
        assert source.count('} {wal delete}') == 2
        source = source.replace('      PRAGMA journal_mode = DELETE;', '')
        source = source.replace('} {wal delete}', '} {wal}')
        notes.append('Omit only the two rollback-mode selectors; preserve both original VACUUM workloads, every process/client permutation, peer visibility and integrity assertions in WAL.')

    if name == 'tkt2409':
        replace('''    COMMIT;
  }
} {1 {database is locked}}''', '''    COMMIT;
  }
} {0 {}}''')
        replace('''    COMMIT;
  }
} {0 {}}


do_test tkt2409-3.1''', '''    COMMIT;
  }
} {1 {cannot commit - no transaction is active}}


do_test tkt2409-3.1''')
        notes.append('In WAL the held peer reader does not block COMMIT; require success, then the canonical no-active-transaction error on the original second COMMIT. Retain all cache sizes, held statements, 15000-byte values, 5000 unique inserts and integrity/rollback controls.')

    if name == 'descidx2':
        cut = source.index('do_test descidx2-2.0 {')
        excluded.update({identity: 'Requires the explicitly written legacy schema format 3, which intentionally ignores descending-index declarations. Modern schema format 4 controls remain retained.'
                         for identity in re.findall(r'^do_test (descidx2-[23]\.\d+) ', source[cut:], re.M)})
        source = source[:cut] + '\nfinish_test\n'
        replace('''proc get_file_format {{fname test.db}} {
  return''', '''proc get_file_format {{fname test.db}} {
  execsql {PRAGMA wal_checkpoint(TRUNCATE)}
  return''')
        notes.append('Retain both initial format-4 ascending/descending creation assertions and checkpoint before raw header reads. The remaining source explicitly switches to unsupported legacy format 3; every dependent original identity is separately excluded, including sort-counter controls.')

    if name == 'rdonly':
        replace('} 1\ndo_test rdonly-1.3', '} 2\ndo_test rdonly-1.3')
        replace('hexio_write test.db 18 01', 'hexio_write test.db 18 02')
        replace('set ro_version 02', '''execsql {PRAGMA wal_checkpoint(TRUNCATE)}
sqlite3_db_release_memory db
set ro_version 02''')
        notes.append('Keep every future write-version mutation, read-only query, rejected write and restoration. Use the retained WAL version 2 in the two original rollback-version 1 controls. Checkpoint and release cached pages before the live external header/change-counter mutation, retaining the same connection and loaded catalog.')

    if name == 'lock3':
        replace('''  execsql {BEGIN EXCLUSIVE TRANSACTION}
  catchsql {SELECT * FROM t1} db2
} {1 {database is locked}}''', '''  execsql {BEGIN EXCLUSIVE TRANSACTION}
  catchsql {SELECT * FROM t1} db2
} {0 {1 2}}''')
        notes.append('Retain all original DEFERRED/IMMEDIATE/EXCLUSIVE transactions, competing writes and the full path-normalization input. In WAL, EXCLUSIVE and IMMEDIATE both allow the other reader; assert the complete original rows while the competing writer still returns BUSY.')

    if name == 'lock7':
        replace('} {main reserved temp closed}', '} {main shared temp closed}')
        # Native WAL owners retain a main-file shared lock even when they
        # have no B-tree read or writer. The public transaction state captures
        # the original lazy-BEGIN distinction without inventing OS lock data.
        source = source.replace('execsql { PRAGMA lock_status } db1', 'list [sqlite3_txn_state db1 main]')
        source = source.replace('execsql { PRAGMA lock_status } db2', 'list [sqlite3_txn_state db2 main]')
        source = source.replace('} {main unlocked temp closed}', '} {0}')
        source = source.replace('} {main shared temp closed}', '} {2}')
        notes.append('Keep all eight original SQL/busy/commit assertions. Observe the public main-schema transaction state at the four original lock boundaries: NONE before a first read, WRITE after the successful first write, NONE after the failed peer write. Native WAL main-file locks are shared for the connection lifetime and cannot represent rollback RESERVED/unlocked states.')

    if name == 'corruptL':
        diagnostics = {
            'corruptL-2.1': '1 {database disk image is malformed}',
            'corruptL-2.2': '1 {database disk image is malformed}',
            'corruptL-3.1': '0 {}',
            'corruptL-5.3': '0 {}',
            'corruptL-11.1': '1 {malformed database schema (t2cd) - invalid rootpage}',
            'corruptL-15.2': '{Invalid B-tree cell offset.}',
            'corruptL-17.2': '1 {WAL database growth exceeds the available page images.}',
            'corruptL-19.4': '0 {{row 1 missing from index i1}}',
        }
        goldens = '\n'.join('      {' + key + '} {' + value + '}' for key, value in diagnostics.items())
        prelude = '''
rename do_test m19_corruptL_do_test
proc do_test {name body expected} {
  if {$::m19_backend eq "puma"} {
    set diagnostics {
''' + goldens + '''
    }
    if {[dict exists $diagnostics $name]} {set expected [dict get $diagnostics $name]}
    if {$name eq "corruptL-2.1"} {set body [linsert [lrange $body 1 end] 0 catchsql]}
    if {$name eq "corruptL-18.1" && [string first json_group_array $body]>=0} {
      set expected {1 {malformed database schema (t1)}}
    }
    if {$name eq "corruptL-3.1"} {
      set body "set m19_result \\[uplevel 0 [list $body]\\]\\n"
      append body {
        if {[execsql {SELECT * FROM t1 ORDER BY d}] ne {1 2 3 100 4 5 6 101 1 100 3 1000 4 101 6 1001}} {
          error {Ordinary row transfer lost or changed rows}
        }
        if {[execsql {PRAGMA integrity_check(t1)}] ne {ok}} {error {Row transfer damaged destination}}
        set m19_result
      }
    }
    if {$name eq "corruptL-5.3"} {
      set body "set m19_result \\[uplevel 0 [list $body]\\]\\n"
      append body {
        if {[execsql {SELECT length(b) FROM t1 WHERE a=191}] ne {40000}} {
          error {The retained insert did not preserve its complete payload}
        }
        if {[catchsql {INSERT INTO t1(b) VALUES(zeroblob(400000))}] ne {1 {database disk image is malformed}}} {
          error {Allocation accepted the owned page still listed on the freelist}
        }
        set m19_result
      }
    }
  }
  uplevel 1 [list m19_corruptL_do_test $name $body $expected]
}
'''
        replace('set testprefix corruptL', 'set testprefix corruptL\n' + prelude)
        replace('optimization_control db one-pass off',
            'if {$::m19_backend eq "native"} {optimization_control db one-pass off}\n# The managed non-rowid BETWEEN update already uses a collected candidate queue.')
        replace('  do_execsql_test 17.0 {', '  do_test 17.0 {\n    execsql {')
        replace('    PRAGMA journal_mode = wal;\n    INSERT INTO t1 VALUES(-1, \'b\');\n  } {wal}',
            '    }\n    execsql {PRAGMA wal_checkpoint(TRUNCATE)}\n    execsql {\n    PRAGMA journal_mode = wal;\n    INSERT INTO t1 VALUES(-1, \'b\');\n    }\n  } {wal}')
        notes.append('Preserve every embedded malformed image, complete SQL batch, duplicate identity and setup mutation. '
            'Install damaged inputs in the owned MemoryVfs before their original SQL, retaining the managed public '
            'Deserialize API\'s separate eager-validation contract. Only the supported WAL header representation changes. '
            'EXTRA_SCHEMA_CHECKS selects the existing test-only early-root check. The non-rowid BETWEEN update already '
            'uses PumaDB\'s collected candidate queue, so it has no native one-pass optimization switch to disable. '
            'Checkpoint the complete original 512-row setup before its final WAL insert and physical main-file '
            'truncation, matching the original rollback-to-WAL boundary; a WAL containing the whole setup would '
            'instead legitimately recover the truncated main file.')
        notes.append('Managed goldens name the earlier bounded-record/schema failures and exact integrity diagnostics. '
            'The 2.1 insert is caught because managed validation rejects its already damaged record before SQLite\'s '
            'later 2.2 oversized allocation; do not emulate an out-of-memory allocation from corrupt sizes. '
            'The 3.1 original SQL executes through PumaDB\'s ordinary row transfer, which rebuilds the destination '
            'index rather than copying the corrupt source index. Require all four exact destination rows and native-compatible '
            'table integrity. The independent native probe-532 control proves that disabling raw transfer with WHERE 1 '
            'also succeeds and leaves the destination intact; the unchanged native original still must reject raw transfer. '
            'Both duplicate 18.1 identities remain distinct, and only the JSON-window occurrence has the earlier schema diagnostic.')
        notes.append('The 5.1 original 40000-byte allocation now rejects the live table page falsely present on '
            'the freelist. After DROP INDEX releases additional pages, the managed LIFO allocator can satisfy '
            'the retained 5.3 40000-byte insert without reaching that damaged entry, unlike SQLite\'s nearby-page '
            'selection. Require the exact new 40000-byte payload, then a separate 400000-byte allocation which '
            'exhausts those newly freed pages and must return CORRUPT. Neither original insert nor DROP is omitted.')

    if name == 'corrupt2':
        diagnostics = {
            'corrupt2-1.4': '0 {{Invalid B-tree freeblock chain.}}',
            'corrupt2-1.5': '0 {{Invalid B-tree freeblock chain.}}',
            'corrupt2-2.1': '1 {malformed database schema (a3) - duplicate index schema}',
            'corrupt2-5.1': '{Cyclic or multiply owned B-tree page.}',
            'corrupt2-10.1': '1 {database disk image is malformed}',
            'corrupt2-14.3': '{Freelist page count mismatch.}',
            'corrupt2-14.5': '{Freelist page count mismatch.}',
        }
        goldens = '\n'.join('    ' + key + ' {' + value + '}' for key, value in diagnostics.items())
        prelude = '\nrename do_test m19_corrupt2_do_test\nproc do_test {name body expected} {\n  if {$::m19_backend eq "puma"} {\n    set diagnostics {\n' + goldens + '\n    }\n    if {[dict exists $diagnostics $name]} {set expected [dict get $diagnostics $name]}\n  }\n  uplevel 1 [list m19_corrupt2_do_test $name $body $expected]\n}\n'
        replace('source $testdir/tester.tcl\n', 'source $testdir/tester.tcl\n' + prelude)
        replace('} {}\n\ndo_test corrupt2-1.2 {',
            '} {}\n\nexecsql {PRAGMA wal_checkpoint(TRUNCATE)}\n\ndo_test corrupt2-1.2 {')
        # Open validates the fixed header in PumaDB. Include it in the error
        # assertion without replacing either the damaged bytes or the query.
        for identity, next_identity in (('1.2', '1.3'), ('1.3', '1.4')):
            start = source.index('do_test corrupt2-' + identity + ' {')
            end = source.index('do_test corrupt2-' + next_identity + ' {', start)
            block = source[start:end]
            block = block.replace('  db2 close', '  catch {db2 close}')
            block = block.replace('  sqlite3 db2 corrupt.db\n  catchsql "',
                '  set rc [catch {\n  sqlite3 db2 corrupt.db\n  execsql "')
            block = block.replace('  " db2\n} {1 {file is not a database}}',
                '  " db2\n  } message]\n  list $rc $message\n} {1 {file is not a database}}')
            source = source[:start] + block + source[end:]
        replace('do_test corrupt2-1.4 {\n  db2 close', 'do_test corrupt2-1.4 {\n  catch {db2 close}')
        notes.append('Keep every original header/cell/pointer-map mutation and every generated corruption fixture. '
            'Checkpoint the initial committed WAL before copying its main image. Include eager header validation '
            'in the original two NOTADB assertions, and permit cleanup when that open returned no handle. '
            'Native profile setup does not load a damaged catalog before the original assertion. '
            'The managed freeblock, shared-page and schema diagnostics have exact separate goldens. '
            'Use the original 64-KiB reserved-page location in managed B-tree allocation, without changing OS lock ranges.')

    if name == 'corruptE':
        replace('  sqlite3_db_config db LEGACY_FILE_FORMAT 1',
            '  # Retained setup writes current format; legacy-format writing is excluded.')
        diagnostics = {
            '2.1': 'B-tree rowids are not ordered.', '2.2': 'Truncated SQLite varint.',
            '2.3': 'B-tree cells or freeblocks overlap.', '2.4': 'B-tree rowid violates its parent bounds.',
            **{f'3.{i}': 'B-tree rowid violates its parent bounds.' for i in (1, 3, 4, 5, 6, 7, 8, 9, 10)},
            '3.2': 'B-tree rowids are not ordered.',
            **{f'3.{i}': 'B-tree cells or freeblocks overlap.' for i in (11, 12, 13)},
            '3.14': 'B-tree fragment count mismatch.',
        }
        goldens = '\n'.join('    corruptE-' + key + ' {' + value + '}' for key, value in diagnostics.items())
        prelude = '\nrename do_test m19_corruptE_do_test\nproc do_test {name body expected} {\n  if {$::m19_backend eq "puma"} {\n    set diagnostics {\n' + goldens + '\n    }\n    if {[dict exists $diagnostics $name]} {set expected [list 0 [list [dict get $diagnostics $name]]]}\n  }\n  uplevel 1 [list m19_corruptE_do_test $name $body $expected]\n}\n'
        replace('source $testdir/tester.tcl\n', 'source $testdir/tester.tcl\n' + prelude)
        fixture = bytes.fromhex((Path(__file__).parent/'fixtures/corruptE-format4-wal.hex').read_text())
        assert hashlib.sha256(fixture).hexdigest() == '0fa24533766a937bbe3ef43e46643b478e470586974dcaa5575390153ddad477'
        verify = '\nproc m19_corruptE_verify {} {\n  set values {1}\n  foreach p {2 3 5 7 11 13 17 19} {\n    set next {}; foreach x $values {lappend next [expr {$x*$p}]}\n    set values [concat $values $next]\n  }\n  set expected1 {}; set expected2 {}; set rowid 0\n  foreach x $values {\n    incr rowid\n    lappend expected1 $x 1\n    if {$rowid%5!=0} {lappend expected2 $x 2}\n  }\n  if {[db eval {SELECT x,y FROM t1 ORDER BY rowid}] ne $expected1 ||\n      [db eval {SELECT x,y FROM t2 ORDER BY rowid}] ne $expected2 ||\n      [db eval {SELECT x FROM t1 INDEXED BY t1i1 ORDER BY x}] ne [lsort -integer $values] ||\n      [db eval {PRAGMA integrity_check}] ne "ok"} {error {Original row-order corruption fixture changed}}\n}\nm19_corruptE_verify\ndb close\nforcedelete test.db test.db-wal test.db-shm\nset m19_file [open test.db w]\nfconfigure $m19_file -translation binary\nputs -nonewline $m19_file [binary format H* {' + fixture.hex() + '}]\nclose $m19_file\nif {[md5file test.db] ne "522040a702c8c691855c4d6e9e003bc8"} {error {Canonical corruption image drift}}\nsqlite3 db test.db\nm19_corruptE_verify\ndb close\nforcecopy test.db test.bu'
        replace('db close\nforcecopy test.db test.bu', verify)
        notes.append('Execute the complete 256-row indexed setup and all 205 dependent t2 rows on the selected engine, '
            'checking every logical row and ordered index key against an independently generated subset-product list. '
            'The hard-coded offsets belong to the original legacy-format-1 byte fixture. After selected-engine setup, '
            'load that pinned native input, converted to WAL by native SQLite and promoted to schema format 4 before damage; only header bytes 18/19/27/47/95 '
            'changed; verify its hash, all logical rows, index and integrity before applying the original mutations. '
            'This tests read compatibility and corruption handling on identical bytes, not legacy-format writing. '
            'Keep every original mutation value and offset, all eighteen corruption inputs and every integrity query. '
            'The canonical image is embedded in the hashed retained source; no native SQL substitutes for managed assertions. ' +
            'Each managed corruption has an exact diagnostic golden: bounded cell/varint/freeblock validation may reject ' +
            'the same damaged input before native row-order checks; no generic error or unchanged-image result is accepted.')

    if name == 'corruptK':
        # The pinned byte mutations refer to these two exact table-leaf cells.
        # Verify their payload/rowid/header before accepting earlier rejection.
        replace('  hexio_write test.db [expr 1024 + 0x360] 21',
            '  if {[hexio_read test.db [expr 1024+0x360] 4] ne "1D030242"} {error {Unexpected row-3 cell layout}}\n  hexio_write test.db [expr 1024 + 0x360] 21')
        replace('  hexio_write test.db [expr 1024 + 0x388] 53',
            '  if {[hexio_read test.db [expr 1024+0x388] 4] ne "16050234"} {error {Unexpected row-5 cell layout}}\n  hexio_write test.db [expr 1024 + 0x388] 53')
        for identity, next_marker in (('1.2', 'do_execsql_test 1.3'), ('2.2', 'do_catchsql_test 2.3')):
            start = source.index('do_test ' + identity + ' {')
            end = source.index(next_marker, start)
            block = source[start:end]
            before = '  set fd [db incrblob t1 x ' + ('3' if identity == '1.2' else '5') + ']'
            assert block.count(before)==1
            block = block.replace(before, '  set rc [catch {\n' + before)
            closing = '} {}\n'
            assert block.count(closing)==1
            block = block.replace(closing, '  } message]\n  list $rc $message\n} [expr {$::m19_backend eq "puma" ? {1 {database disk image is malformed}} : {0 {}}}]\n')
            source = source[:start] + block + source[end:]
        replace('do_execsql_test 1.3 {\n  INSERT INTO t1 VALUES(randomblob(20));\n}',
            'do_catchsql_test 1.3 {\n  INSERT INTO t1 VALUES(randomblob(20));\n} [expr {$::m19_backend eq "puma" ? {1 {database disk image is malformed}} : {0 {}}}]')
        start = source.index('  do_execsql_test 3.2 {')
        end = source.index('  do_catchsql_test 3.3 {', start)
        old = source[start:end]
        a = old.index("hex2blob('") + len("hex2blob('")
        b = old.index("') WHERE pgno=1", a)
        payload = old[a:b]
        source = source[:start] + '  do_test 3.2 {\n    db close\n    binary scan [hex2blob {' + payload + '}] H* bytes\n    hexio_write test.db 0 $bytes\n    set {} {}\n  } {}\n\n' + source[end:]
        replace('  do_catchsql_test 3.3 {\n    PRAGMA integrity_check;\n  } {1 {database disk image is malformed}}', '  do_test 3.3 {\n    set rc [catch {sqlite3 db test.db -readonly 1; execsql {PRAGMA integrity_check}} message]\n    list $rc $message\n  } {1 {database disk image is malformed}}')
        notes.append('Retain both exact overlapping-record/free-block corruptions, verifying the original four-byte '
            'cell prefix before each mutation. Managed bounded record decoding rejects the oversized BLOB during '
            'OpenBlob; native performs the original offset write. Keep that precise earlier CORRUPT golden and '
            'the subsequent INSERT rejection; do not repair damaged bytes. Replace only optional sqlite_dbpage '
            'delivery of the final 1024-byte page image with the identical raw bytes after close/checkpoint. '
            'Use read-only Open plus integrity for the unchanged rollback-format damaged input, preserving eager header validation. Every original input and active assertion remains.')

    if name == 'corruptI':
        replace('''  catchsql { SELECT * FROM t1 WHERE a = 10 }
} {0 {}}''', '''  catchsql { SELECT * FROM t1 WHERE a = 10 }
} [expr {$::m19_backend eq "puma" ? {1 {database disk image is malformed}} : {0 {}}}]''')
        for section, size, vacuum in (('3.1', 512, 0), ('4.0', 65536, 0), ('5.0', 512, 2), ('6.0', 512, 0), ('7.0', 1024, 0), ('8.0', 1024, 0)):
            marker = ('  reset_db\n  do_execsql_test ' if section == '3.1' else 'reset_db\n' + ('do_test ' if section == '5.0' else 'do_execsql_test ')) + section + ' {'
            indent = '  ' if section == '3.1' else ''
            configured = indent + f'set ::SETUP_SQL "PRAGMA page_size={size}; PRAGMA auto_vacuum={vacuum}; PRAGMA journal_mode=WAL; PRAGMA synchronous=$::env(M19_SCHEDULE_DURABILITY);"\n' + marker
            replace(marker, configured)
        replace('''     hexio_write test.db [expr 512+3] 0054
     db close''', '''     db close
     hexio_write test.db [expr 512+3] 0054''')
        replace('''     execsql { INSERT INTO t1 VALUES(5, 'klmnopqrst') }
     execsql { INSERT INTO t1 VALUES(7, 'klmnopqrst') }
   } {}''', '''     catchsql { INSERT INTO t1 VALUES(5, 'klmnopqrst'); INSERT INTO t1 VALUES(7, 'klmnopqrst') }
   } [expr {$::m19_backend eq "puma" ? {1 {database disk image is malformed}} : {0 {}}}]''')
        replace('''  execsql { DELETE FROM t1 WHERE rowid=2 }
} {}''', '''  catchsql { DELETE FROM t1 WHERE rowid=2 }
} [expr {$::m19_backend eq "puma" ? {1 {database disk image is malformed}} : {0 {}}}]''')
        replace('} {/.*in database main.*/}', '} [expr {$::m19_backend eq "puma" ? {{B-tree rowid violates its parent bounds.}} : {/.*in database main.*/}}]')
        notes.append('Select each original 512/1024/65536-byte and auto-vacuum geometry before native WAL initialization. Close before the exact 0054 cell-count mutation so checkpointing cannot overwrite it. Preserve every mutation, row population and later statement. Managed bounded record/page validation rejects the overlarge index header, cell count and near-2^32 payload earlier than native; assert those exact CORRUPT outcomes and retain native original behavior. The final integrity query asserts the exact managed parent-bound diagnostic.')

    if name == 'nockpt':
        replace('do_execsql_test 1.14 { PRAGMA main.journal_mode = delete } {delete}\ndo_test 1.15 { file exists test.db-wal } {0}', '')
        excluded.update({'nockpt-1.14': 'Only occurrence 2: transition from WAL to rollback DELETE is outside the WAL-only contract; occurrence 1 still sets and verifies NO_CKPT_ON_CLOSE.',
                         'nockpt-1.15': 'WAL removal caused by the excluded transition to rollback DELETE.'})
        source = full_frame_goldens(source, [
            ('1.2', ('3176', '8416')), ('1.8', ('2128', '8416')),
            ('1.11', ('2128', '8416')),
            ('nockpt-2.3', ('0 11 10', '0 20 16')),
        ])
        notes.append('Retain the NO_CKPT_ON_CLOSE controls, every reopen and all POSIX close_v2/unlink/replacement-file operations. Exclude only the DELETE transition and its WAL-removal assertion; the duplicated 1.14 configuration assertion remains. FULL frame sizes assert the actual 4 KiB padded commits.')

    if name in ('corrupt4', 'corrupt6', 'corrupt7'):
        replace('  file size test.db\n', '  execsql {PRAGMA wal_checkpoint(TRUNCATE)}\n  file size test.db\n')
        notes.append('Checkpoint before the original file-size and byte-offset observations. Keep the complete input population, original corruption bytes and subsequent statements.')
    if name == 'corrupt4':
        replace('  hexio_write test.db [expr {$::baseaddr+4}] [hexio_render_int32 -100000000]\n  db close',
                '  db close\n  hexio_write test.db [expr {$::baseaddr+4}] [hexio_render_int32 -100000000]')
        notes.append('Close before the external freelist mutation, so a later close checkpoint cannot overwrite the damaged bytes.')
    if name == 'corrupt7':
        for offset in (65457, 1201):
            before = '{{*** in database main ***\nTree 2 page 2 cell 15: Offset '+str(offset)+' out of range 945..1020}}'
            replace(before, '[expr {$::m19_backend eq "puma" ? {{Invalid B-tree cell offset.}} : '+before+'}]')
        notes.append('The exact managed integrity diagnostic is Invalid B-tree cell offset for each unchanged malformed cell pointer; native retains its detailed page/cell bounds diagnostic.')
    if name in ('corrupt8', 'corrupt9'):
        marker = '  expr {[file size test.db]>1024*'+('12' if name == 'corrupt8' else '24')+'}'
        replace(marker, '  execsql {PRAGMA wal_checkpoint(TRUNCATE)}\n'+marker)
        notes.append('Persist the full 512-row fixture before inspecting its physical extent and free/pointer-map pages. Keep every original corruption loop and expected result.')
    if name == 'incrcorrupt':
        assert source.count('  db_save\n') == 2
        source = source.replace('  db_save\n', '''  execsql {PRAGMA wal_checkpoint(TRUNCATE)}
  db close
  sqlite3 db test.db
  db eval "PRAGMA synchronous=$::env(M19_SCHEDULE_DURABILITY)"
  db eval {SELECT name FROM sqlite_schema}
  sqlite3_db_release_memory db
  db_save
''')
        notes.append('Select incremental auto-vacuum before native WAL initialization, retaining the original later FULL/INCREMENTAL selections. Checkpoint, close/reopen and load the unchanged catalog before each external mutation, then release the page cache. This starts an empty recovered WAL index, whose nPage cannot mask the later base-file truncation. Keep that live connection and catalog for every original prepare/step/finalize/error-state assertion. No header bytes are repaired.')

    if name == 'corruptA':
        replace('  expr {[file size test.db]>=1024}', '  execsql {PRAGMA wal_checkpoint(TRUNCATE)}\n  expr {[file size test.db]>=1024}')
        # Keep the same damaged bytes, SQL and expected error, moving only
        # the catch boundary to include PumaDB's eager database validation.
        assert source.count('  sqlite3 db test.db\n  catchsql {SELECT * FROM t1}') == 4
        source = source.replace('  sqlite3 db test.db\n  catchsql {SELECT * FROM t1}', '''  set rc [catch {sqlite3 db test.db; execsql {SELECT * FROM t1}} message]
  list $rc $message''')
        source = source.replace('  db close\n', '  catch {db close}\n')
        notes.append('Persist the original two-page fixture before its raw extent assertion. Keep every header mutation and expected NOTADB message; catch Open plus SELECT because PumaDB validates at Open whereas SQLite defers to first SQL. Cleanup tolerates the absent handle after a rejected open.')

    if name == 'corruptG':
        replace('''     PRAGMA integrity_check
  }
} {1 {database disk image is malformed}}''', '''     PRAGMA integrity_check
  }
} [expr {$::m19_backend eq "puma" ? {0 {{t1abc: Invalid record header length.}}} : {1 {database disk image is malformed}}}]''')
        notes.append('Select the original 512-byte page size before WAL initialization. Keep every exact index-record mutation, root-relative offset, scan and seek; both corruption payloads remain unchanged. The streaming managed integrity checker reports the exact malformed-record diagnostic as a result row, while the independent original and modern native checks retain their CORRUPT error. Ordinary managed scans/seeks still reject both damaged records; no ok result or arbitrary diagnostic is accepted.')

    if name == 'corruptB':
        replace('  expr {[file size test.db] > (1024*9)}', '  execsql {PRAGMA wal_checkpoint(TRUNCATE)}\n  expr {[file size test.db] > (1024*9)}')
        assert source.count('forcecopy test.db bak.db') == 2
        source = source.replace('forcecopy test.db bak.db', 'execsql {PRAGMA wal_checkpoint(TRUNCATE)}\nforcecopy test.db bak.db')
        replace('  set ::offset [expr {($::root-1)*1024}]', '  set ::offset [expr {($::root-1)*1024}]\n  db close')
        replace('  set iRecord [hexio_get_int [hexio_read test.db $iCellarray 2]]', '  execsql {PRAGMA wal_checkpoint(TRUNCATE)}\n  set iRecord [hexio_get_int [hexio_read test.db $iCellarray 2]]')
        notes.append('Checkpoint each original raw-file extent, backup and cell-offset observation and close the connection before the first external mutation. Keep the 32-row and 4096-row randomblob populations, all right/left child cycles, huge page pointer and malformed record-header mutations unchanged.')

    if name == 'corruptJ':
        replace('''  hexio_read test.db [expr {9*1024+391}] 8
} {00000008814D0401}''', '''  set root 2
  if {[hexio_read test.db 1024 1] ne "02"} {error {Expected index interior root}}
  set cell [hexio_get_int [hexio_read test.db 1036 2]]
  set child [hexio_get_int [hexio_read test.db [expr {1024+$cell}] 4]]
  set base [expr {($child-1)*1024}]
  if {$child==$root || [hexio_read test.db $base 1] ne "02"} {error {Expected three-level WITHOUT ROWID tree}}
  set offset [hexio_get_int [hexio_read test.db [expr {$base+12}] 2]]
  set ::m19_cycle_offset [expr {$base+$offset}]
  set bytes [hexio_read test.db $::m19_cycle_offset 8]
  set leaf [hexio_get_int [string range $bytes 0 7]]
  m19_emit storage-layout $::m19_case [list root $root interior $child cell $offset bytes $bytes]
  expr {[hexio_read test.db [expr {($leaf-1)*1024}] 1] in {02 0A} && [string range $bytes 8 end] eq "814D0401"}
} {1}''')
        replace('hexio_write test.db [expr {9*1024+391}] 00000002', 'hexio_write test.db $::m19_cycle_offset 00000002')
        notes.append('Keep both original populations and cyclic-child DROP statements. For the WITHOUT ROWID case resolve an actual intermediate leftmost cell and verify the root/interior/child index types plus exact 814D0401 record prefix before replacing its child pointer with root 2. Both trees are at least three levels deep (managed packing adds a level); record the physical bytes instead of assuming SQLite\'s page-10 offset 391.')

    if name == 'corruptD':
        replace('  forcecopy test.db test.bu', '  execsql {PRAGMA wal_checkpoint(TRUNCATE)}\n  forcecopy test.db test.bu')
        source = source.replace('  incr_change_counter\n', '  db close\n  incr_change_counter\n')
        replace('  catchsql { PRAGMA quick_check }', '  sqlite3 db test.db\n  catchsql { PRAGMA quick_check }')
        replace('  catchsql { SELECT * FROM t1 ORDER BY rowid }', '  sqlite3 db test.db\n  catchsql { SELECT * FROM t1 ORDER BY rowid }')
        replace('''} {0 {{*** in database main ***
Tree 2 page 2: free space corruption} {wrong # of entries in index i1}}}''', '''} [expr {$::m19_backend eq "puma" ? {0 {{Invalid B-tree freeblock chain.}}} : {0 {{*** in database main ***
Tree 2 page 2: free space corruption} {wrong # of entries in index i1}}}}]''')
        notes.append('Checkpoint before the raw backup and close/reopen around both exact free-block mutations so WAL page-cache state cannot hide external file damage. Keep all original rows, deletes, mutation offsets, restore and result checks.')
        notes.append('quick_check returns the exact managed freeblock-chain diagnostic instead of SQLite\'s multi-row tree/index diagnostic. The subsequent ordinary scan still must return CORRUPT; no malformed image is accepted.')

    if name == 'altercorrupt':
        replace('''  ALTER TABLE t1 DROP COLUMN a;
} {1 {database disk image is malformed}}''', '''  ALTER TABLE t1 DROP COLUMN a;
} [expr {$::m19_backend eq "puma" ? {1 {malformed database schema (sqlite_autoindex_t1_1)}} : {1 {database disk image is malformed}}}]''')
        notes.append('Retain both complete original hex images and all ALTER statements. The second image has a damaged autoindex parent name: PumaDB rejects it at schema identity validation with the exact named CORRUPT diagnostic, before SQLite\'s later generic B-tree corruption error. No bytes are repaired.')

    if name == 'corruptN':
        replace('''    REPLACE INTO x1 VALUES(5, 2, 3);
  } {0 {}}''', '''    REPLACE INTO x1 VALUES(5, 2, 3);
  } [expr {$::m19_backend eq "puma" ? {1 {database disk image is malformed}} : {0 {}}}]
  if {$::m19_backend eq "puma"} {
    set rows [db eval {SELECT * FROM x1 NOT INDEXED ORDER BY a}]
    set state [list [db changes] [db total_changes] [sqlite3_get_autocommit db]]
    if {$rows ne {1 1 2 2 2 3 3 3 4 4 5 6} || $state ne {0 0 1}} {
      error {Rejected overlapping-index write changed the original rows or transaction state}
    }
    m19_emit storage-corruption-protected-write corruptN-4.2 [list $rows $state]
  }''')
        notes.append('Retain the exact overlapping automatic-index roots and REPLACE statement in section 4. SQLite permits this particular mutation of the corrupt schema. PumaDB retains its existing preparation-time rejection of ambiguous write roots and requires the exact CORRUPT diagnostic, all four original table rows unchanged, zero changes/total_changes and autocommit. This is an explicit stricter managed corruption contract, not a claim of identical native behavior.')
        replace('do_execsql_test 6.2 {', '''# Resolve the original leftmost interior-child relationship from the real
# checkpointed image instead of assuming SQLite's page allocation number 137.
proc m19_storage_left_child {root size} {
  set offset [expr {($root-1)*$size}]
  if {[hexio_read test.db $offset 1] ne "05"} {error {Expected table interior root}}
  set cell [hexio_get_int [hexio_read test.db [expr {$offset+12}] 2]]
  set child [hexio_get_int [hexio_read test.db [expr {$offset+$cell}] 4]]
  if {$child<2 || [hexio_read test.db [expr {($child-1)*$size}] 1] ne "05"} {
    error {Expected original three-level table population}
  }
  return $child
}
db function m19_storage_left_child m19_storage_left_child
do_test 6.2 {
  execsql {''')
        # Execute checkpoint separately so its three status columns do not
        # become part of the original empty-result setup assertion.
        replace('''  UPDATE sqlite_schema SET rootpage = 137 WHERE name='t2';''', '''  }
  execsql {PRAGMA wal_checkpoint(TRUNCATE)}
  execsql {
  UPDATE sqlite_schema SET rootpage = m19_storage_left_child(
    (SELECT rootpage FROM sqlite_schema WHERE name='t1'), 1024
  ) WHERE name='t2';''')
        replace('''  PRAGMA writable_schema = RESET;
}
  
do_catchsql_test 6.3''', '''  PRAGMA writable_schema = RESET;
  }
} {}
  
do_catchsql_test 6.3''')
        replace('''} {0 x {} 0 {} 1}''', '''} [expr {$::m19_backend eq "puma" ? {} : {0 x {} 0 {} 1}}]''')
        replace('''  SELECT * FROM p1;
} {1 {database disk image is malformed}}''', '''  SELECT * FROM p1;
} [expr {$::m19_backend eq "puma" ? {1 {no such table: p1}} : {1 {database disk image is malformed}}}]''')
        replace('''  PRAGMA integrity_check
} {1 {database disk image is malformed}}''', '''  PRAGMA integrity_check
} [expr {$::m19_backend eq "puma" ? {0 ok} : {1 {database disk image is malformed}}}]''')
        notes.append('Keep all 500 original 300-byte rows and require a three-level table. Resolve its actual leftmost interior child from the checkpointed image before assigning that child as t2\'s root; retain the original destructive trigger and CORRUPT expectation. The native retained profile also uses this structural lookup, independently of the original hardcoded page 137.')
        notes.append('Retain all schema-cookie-zero/RESET/ROLLBACK statements. PumaDB fully invalidates the rolled-back catalog: table_info is empty, SELECT reports no such table, and integrity_check is ok. Native retains the original stale p1 metadata and CORRUPT results. Assert each exact outcome rather than deliberately retaining stale managed schema state.')

    if name == 'rollback':
        first = source.index('if {$tcl_platform(platform) == "unix"')
        last = source.index('\nfinish_test', first)
        source = source[:first] + source[last:]
        for assertion in range(1, 5):
            excluded[f'rollback-2.{assertion}'] = 'Hot rollback-journal and missing super-journal recovery; the complete ON CONFLICT ROLLBACK and active statement schedule is retained.'
        notes.append('Retain every ON CONFLICT ROLLBACK, live SELECT, reset, re-step and finalize assertion. Exclude only the hot rollback/super-journal recovery section.')

    if name == 'walbak':
        replace('    PRAGMA synchronous = NORMAL;', '    -- Retain the owner-selected NORMAL/FULL policy.')
        first = source.index('\n  3 {\n    sqlite3 db  test.db')
        last = source.index('\n} {\n  if {$tn==4', first)
        source = source[:first] + source[last:]
        for permutation in (3, 4):
            for step in range(1, 9):
                excluded[f'walbak-3.{permutation}.{step}'] = 'Rollback-mode destination and page-size conversion; retain the complete memory and temporary destination schedules.'
        replace('''  1   delete    delete    delete
  2   delete    wal       wal
  3   wal       delete    wal
  4   wal       wal       wal''', '  4   wal       wal       wal')
        for permutation in (1, 2, 3):
            for step in range(1, 8):
                excluded[f'walbak-4.{permutation}.{step}'] = 'Rollback-source or rollback-destination mode transition; the complete WAL-to-WAL permutation remains.'
        assert source.count('  expr [file size test.db-wal] > 10*1024') == 2
        source = source.replace('  expr [file size test.db-wal] > 10*1024', '  if {$::m19_backend eq "puma"} {sqlite3_db_cacheflush db}\n  expr [file size test.db-wal] > 10*1024')
        # The original post-VACUUM physical extents reflect native page-write
        # choices. Keep exact counts for both algorithms and FULL padding.
        before = '  list [file size test.db] [file size test.db-wal]'
        values = [(1024, 6320, 6320, 8416), (3072, 6320, 6320, 8416),
                  (3072, 6320, 7368, 16800), (3072, 8416, 9464, 20992),
                  (2048, 8416, 9464, 20992)]
        assert source.count(before) == len(values)
        for size, native, normal, full in values:
            source = source.replace(before, f'  m19_storage_layout [list [file size test.db] [file size test.db-wal]] {{{size} {native}}} {{{size} {normal}}} {{{size} {full}}}', 1)
        notes.append('Retain all WAL backup/VACUUM/checkpoint, 64-row random-blob source mutation/restart, commit/rollback, signature/integrity, memory/temp round trips and WAL-to-WAL destination-client assertions. Exclude only the explicit rollback-mode permutations. Flush the unchanged two uncommitted updates to expose private undo in WAL without committing them.')
        notes.append('Assert separate exact post-VACUUM WAL extents, including protected co-resident pages after restart: native six/eight frames, managed NORMAL six/seven/nine, and FULL eight/sixteen/twenty. Database sizes and header bytes remain exact; no durability operation is removed.')

    if name == 'e_wal':
        first = source.index('\ndb close\nforcedelete test.db-shm')
        last = source.index('# EVIDENCE-OF: R-57239-11845', first)
        source = source[:first] + '''
# Preserve the original committed input for the retained real-SHM schedule.
execsql {CREATE TABLE t1(x,y); INSERT INTO t1 VALUES(1,2),(3,4);}
db close
''' + source[last:]
        for group, steps in (('1.1', 4), ('1.2', 3), ('1.3', 3), ('2.1', 2), ('2.2', 2), ('2.3', 4)):
            for step in range(1, steps + 1):
                excluded[f'e_wal-{group}.{step}'] = 'Native version-1 VFS and heap-only WAL-index/exclusive-mode transition contract. IVfs uses real shared memory; the complete real-SHM NORMAL/EXCLUSIVE schedule remains.'
        first = source.index('# EVIDENCE-OF: R-46197-42811')
        last = source.index('# EVIDENCE-OF: R-45540-25505', first)
        source = source[:first] + 'db close\n\n' + source[last:]
        for step in (1, 2):
            excluded[f'e_wal-3.4.{step}'] = 'Version-1 native VFS ABI without shared-memory methods, including fallback to rollback mode.'
        for identity, line in (
            ('4.1.2', 'do_test 4.1.2 { hexio_read test.db 18 2 } {0101}'),
            ('4.2.3', 'do_execsql_test 4.2.3 { PRAGMA journal_mode = delete } {delete}'),
            ('4.2.4', 'do_test 4.2.4 { file exists test.db-wal } {0}'),
            ('4.3', 'do_test 4.3 { hexio_read test.db 18 2 } {0101}')):
            replace(line, '# Excluded rollback-only assertion ' + identity)
            excluded['e_wal-' + identity] = 'Rollback-mode header or transition/file-removal assertion; all subsequent WAL header and write assertions remain.'
        replace('''  sqlite3 db2 test.db
  catchsql { SELECT * FROM t1 } db2''', '''  set rc [catch {sqlite3 db2 test.db; execsql {SELECT * FROM t1} db2} message]
  list $rc $message''')
        replace('''  catchsql { SELECT * FROM t1 } db2
} {0 {1 2 3 4 5 6}}''', '''  if {[info commands db2] eq ""} {sqlite3 db2 test.db}
  catchsql { SELECT * FROM t1 } db2
} {0 {1 2 3 4 5 6}}''')
        notes.append('Keep every actual shared-memory NORMAL/EXCLUSIVE lock transition, conflicting reader/writer, committed row set and WAL header assertion. Exclude only native VFS version-1/heap-index contracts and rollback transitions. Preserve their committed t1 input explicitly. Catch the same lock failure at eager managed Open and reopen that rejected handle after releasing exclusive mode.')

    if name == 'tempdb2':
        replace('  PRAGMA lock_status;\n} [list main $unlocked temp closed]', '''  SELECT count(*) FROM t1;
  SELECT count(*) FROM t2;
} {3 100}''')
        notes.append('Replace only the SQLITE_DEBUG lock_status row with exact committed 3/100 row populations. Preserve the complete large/small temporary transactions, dirty-leaf deletion, forced growth, rollback and original text comparisons. This does not claim the native debug lock-state API.')

    if name == 'securedel2':
        replace('proc detect_blob_prepare {zFile} {\n', 'proc detect_blob_prepare {zFile} {\n  execsql {PRAGMA wal_checkpoint(TRUNCATE)}\n')
        notes.append('Checkpoint before each raw-file deleted-payload search, preserving all 1000 original eight-byte random patterns, 500-fold blob payloads, secure-delete on/off cases, deletes and all 4900 randomblob growth inserts. Old WAL frames are removed before asserting erasure in the database image.')

    if name == 'incrvacuum3':
        replace('  1 delete\n  2 wal', '  2 wal')
        for step in range(1, 9):
            for assertion in range(1, 4):
                excluded[f'incrvacuum3-1.1.{step}.{assertion}'] = 'Rollback-journal permutation; the complete corresponding WAL workload is retained.'
        for assertion in (1, 2):
            excluded[f'incrvacuum3-1.1.x.{assertion}'] = 'Rollback-journal permutation; the complete corresponding WAL workload is retained.'
        # This is the file-format reserved-byte offset, not a simulated native
        # runtime counter. The unchanged copier skips its 512-byte lock region.
        replace('set testprefix incrvacuum3', 'set testprefix incrvacuum3\nset ::m19_storage_pending_byte 1073741824')
        source = source.replace('$::sqlite_pending_byte', '$::m19_storage_pending_byte')
        notes.append('Retain the full WAL permutation: 256 original random 400-byte blobs, all eight savepoint/rollback/vacuum workloads, every raw database/WAL copy, integrity check and final 128-row population. Exclude only the corresponding DELETE permutation. Use the fixed file-format pending-byte offset in the unchanged raw-image copier; this does not simulate a native runtime counter.')

    if name == 'vacuum':
        replace('source $testdir/tester.tcl\n', 'source $testdir/tester.tcl\nset ::m19_force_wal_profile 1\n')
        source = source.replace('  set ::size1 [file size test.db]', '  execsql {PRAGMA wal_checkpoint(TRUNCATE)}\n  set ::size1 [file size test.db]')
        source = source.replace('    expr {[file size test.db]<$::size1}', '    execsql {PRAGMA wal_checkpoint(TRUNCATE)}\n    expr {[file size test.db]<$::size1}')
        replace('    PRAGMA empty_result_callbacks=on;', '    -- Deprecated native empty-result callback mode is outside the managed API.')
        replace('    PRAGMA count_changes = 1;', '    -- Deprecated native count_changes result rows are outside the managed API.')
        replace('} {2048}\nsqlite3_db_config db ATTACH_CREATE 1', '} {1024}\nsqlite3_db_config db ATTACH_CREATE 1')
        replace('} {4096}\n\nfinish_test', '} {1024}\n\nfinish_test')
        notes.append('Checkpoint before capturing and comparing physical database extents. Keep every original table, index, trigger, live connection, blob, quoted filename, AUTOINCREMENT and API prepare/finalize assertion. The two deprecated callback/count_changes settings are omitted while their complete VACUUM workloads remain; this does not claim those legacy modes. WAL cannot change page size through VACUUM, so both native and managed retain 1024 after the ATTACH_CREATE/WRITE-disabled workloads instead of the rollback original 2048/4096.')

    if name == 'walro2':
        replace('            puts "$msg xRead $args"', '            # Omit only a debug print referencing undefined $msg.')
        replace('      set sz [file size test.db-wal]', '''      if {$::m19_backend eq "puma"} {sqlite3_db_cacheflush db}
      set sz [file size test.db-wal]''')
        replace('do_test $TN.4.2.2.(sz=$sz) {\n        expr {$sz>400000}', '''do_test $TN.4.2.2.(sz=461152) {
        m19_emit storage-layout $::m19_case $sz
        set minimum [expr {$::m19_backend eq "puma" ? 250000 : 400000}]
        expr {$sz>$minimum}''')
        notes.append('Retain all 16 page-size/zero-SHM permutations and every original process, checkpoint/read callback, copied-image and 500-row uncommitted workload. Flush the managed private undo pages explicitly before the original >400000-byte spill assertion. readonly_shm denies an actual writable IVfs.Open while preserving the main database access; every process executes its selected engine.')
        notes.append('The spill test retains all 500 original 500-byte blobs. Managed private undo flushes each latest dirty page once, so require more than the complete 250000-byte payload; native automatic eviction writes repeated intermediate images and retains its original >400000 bound. Record the actual extent separately, keeping the original assertion name (native 461152-byte suffix) stable across physical layouts. Close acknowledged child processes even when the original page-size loop continues early.')
        source = full_frame_goldens(source, [(f'*-1024.3.3.{suffix}', ['4224 32768', '16800 32768']) for suffix in (0, 2)])
        notes.append('Omit only the callback debug print containing an undefined msg variable, which native testvfs reports as a background Tcl error. Preserve the actual nested reader and its exact result. FULL validates sixteen padded frames (16800 bytes) in both wrap/recovery size checks instead of native/NORMAL four (4224).')

    if name == 'walro':
        replace('''    code1 { sqlite3 db file:test.db?readonly_shm=1 }
    csql1 { SELECT * FROM sqlite_master }''', '''    if {$::m19_backend eq "puma"} {
      list [catch {code1 {sqlite3 db file:test.db?readonly_shm=1}} message] $message
    } else {
      code1 { sqlite3 db file:test.db?readonly_shm=1 }
      csql1 { SELECT * FROM sqlite_master }
    }''')
        replace('''  do_test 1.3.2.3 {
    code1 { db close }''', '''  do_test 1.3.2.3 {
    if {$::m19_backend eq "puma"} {catch {code1 {db close}}} else {code1 {db close}}''')
        replace('''  do_test 1.4.2 {
    code1 { sqlite3 db file:test.db?readonly_shm=1 }
    code2 { sqlite3 db2 test.db }''', '''  do_test 1.4.2 {
    if {$::m19_backend eq "puma"} {
      code2 {sqlite3 db2 test.db}
      code1 {sqlite3 db file:test.db?readonly_shm=1}
    } else {
      code1 {sqlite3 db file:test.db?readonly_shm=1}
      code2 {sqlite3 db2 test.db}
    }''')
        replace('''    file size test.db-wal
  } [expr {[nonzero_reserved_bytes]?148848:147800}]''', '''    if {$::m19_backend eq "puma"} {code2 {sqlite3_db_cacheflush db2}}
    m19_storage_layout [file size test.db-wal] 147800 157232 157232
  } [expr {[nonzero_reserved_bytes]?148848:147800}]''')
        source = full_frame_goldens(source, [('1.4.2', ['0 {0 3 3}', '0 {0 12 12}']), ('2.1.4', ['0 {0 2 2}', '0 {0 4 4}'])])
        notes.append('Keep the complete filesystem-permission and process schedules. PumaDB validates storage at Open while sqlite3_open defers SHM access to first SQL: assert the same missing-SHM open failure at the managed eager boundary, then open the writer before the replacement reader so SHM exists. readonly_shm uses a real denied writable open. Flush the unchanged uncommitted 512-row workload to expose managed private undo in WAL. FULL retains the exact twelve padded checkpoint frames versus native/NORMAL three.')
        notes.append('The flushed uncommitted workload has exactly 150 managed frames (157232 bytes) versus 141 native evicted frames (147800 bytes). Verify both exact extents without changing the 512 rows or private visibility; uncommitted frames have no FULL commit padding. The final FULL checkpoint contains four frames versus two.')

    if name == 'autovacuum2':
        source = source.replace('sqlite3_autovacuum_pages', 'm19_storage_autovacuum_hook')
        notes.append('Map the public auto-vacuum callback to SetAutoVacuumHandler and disposal of its registration. Preserve every actual callback argument, requested half-freelist deletion, disable/zero callback and exact page-count result.')
    if name == 'vacuum2':
        first=source.index('do_test vacuum2-2.1 {')
        last=source.index('############################################################################',first)
        source=source[:first]+"execsql {CREATE TABLE t1(x);CREATE TABLE t2(y);INSERT INTO t1 VALUES(1);VACUUM;}\n\n"+source[last:]
        for suffix in ('1','2'):
            excluded['vacuum2-2.'+suffix]='Per-transaction rollback-mode database-header change counter. The setup writes and VACUUM remain, and WAL snapshots/change detection have separate retained owners.'
        source=source.replace('  expr {[file size test.db]/$pageSize}', '  execsql {PRAGMA wal_checkpoint(TRUNCATE)}\n  expr {[file size test.db]/$pageSize}')
        notes.append('Checkpoint before all three physical-size observations. Exclude only the two rollback-specific change-counter assertions, retaining their entire SQL setup. Preserve every autovacuum conversion, live-reader failure and changed custom-collation WITHOUT ROWID ordering assertion.')
    if name == 'walcksum':
        source = source.replace('PRAGMA synchronous = NORMAL;', '-- Use the owner-selected NORMAL/FULL policy.')
        replace("      INSERT INTO t1 VALUES(5,  'five');", "      INSERT INTO t1 VALUES(5,  'five');\n      PRAGMA wal_checkpoint(TRUNCATE);")
        marker = 'foreach endian {big little} {'
        prelude = r'''# The first managed transaction also protects unchanged page 1.
# FULL pads each two-page transaction to four frames at this geometry.
proc m19_checksum_prefix {count} {
  if {$::m19_backend ne "puma" || $count==0} {return $count}
  if {$::env(M19_SCHEDULE_DURABILITY) eq "Full"} {return [expr {$count*2}]}
  return [expr {$count+1}]
}
rename log_checksum_verify m19_physical_checksum_verify
proc log_checksum_verify {filename frame endian} {
  for {set f [expr {[m19_checksum_prefix [expr {$frame-1}]]+1}]} {$f<=[m19_checksum_prefix $frame]} {incr f} {
    if {![m19_physical_checksum_verify $filename $f $endian]} {return 0}
  }
  return 1
}
rename log_checksum_write m19_physical_checksum_write
proc log_checksum_write {filename frame endian} {
  for {set f [expr {[m19_checksum_prefix [expr {$frame-1}]]+1}]} {$f<=[m19_checksum_prefix $frame]} {incr f} {
    m19_physical_checksum_write $filename $f $endian
  }
}
'''
        replace(marker, prelude + marker)
        for frames in (6, 8, 10):
            replace(f'[wal_file_size {frames} 1024]]', f'[wal_file_size [m19_checksum_prefix {frames}] 1024]]')
        source = full_frame_goldens(source, [(f'walcksum-{n}.0', ['wal 0 2 2', 'wal 0 4 4']) for n in (3,4)] + [('walcksum-5.0', ['wal 0 14 14', 'wal 0 28 28'])])
        notes.append('Persist the original four-row base with TRUNCATE before WAL inserts. Keep both endian checksum rewrites, all original checksum assertions, both recoverer/non-recoverer appends and every savepoint/copy recovery workload. Map every original checksum position to its complete physical range: native has six initial frames, managed NORMAL seven including the unchanged co-resident header page, and FULL twelve including padding. Rewrite and verify every physical checksum; no protected page or padding copy escapes the endian conversion. Keep the selected durability throughout.')
    if name == 'walrestart':
        source = source.replace('sqlite3_test_control_fault_install', 'm19_storage_checkpoint_observer')
        replace('} {wal 0 49 49}', '} [expr {$::m19_backend eq "puma" && $::env(M19_SCHEDULE_DURABILITY) eq "Full" ? {wal 0 55 55} : {wal 0 49 49}}]')
        replace('do_execsql_test 1.1 {\n  UPDATE t1 SET b=randomblob(600);\n  PRAGMA wal_checkpoint;\n} {0 45 45}', 'do_test 1.1 {\n  set result [execsql {UPDATE t1 SET b=randomblob(600); PRAGMA wal_checkpoint;}]\n  if {$::m19_backend eq "puma"} {\n    set ::m19_race_frames [lindex $result 1]\n    if {$result ne [list 0 $::m19_race_frames $::m19_race_frames] || $::m19_race_frames<45 || $::m19_race_frames>($::env(M19_SCHEDULE_DURABILITY) eq "Full" ? 52 : 49)} {\n      error "Unexpected managed update extent: $result"\n    }\n    set result {0 45 45}\n  }\n  set result\n} {0 45 45}')
        replace('do_execsql_test 1.2 {\n  PRAGMA wal_checkpoint;\n} {0 45 0}', 'do_test 1.2 {\n  set result [execsql {PRAGMA wal_checkpoint}]\n  if {$::m19_backend eq "puma"} {\n    if {$result ne [list 0 $::m19_race_frames 0]} {error "Restart race failed: $result"}\n    set result {0 45 0}\n  }\n  set result\n} {0 45 0}')
        replace('do_execsql_test -db db2 1.3 {', '''set m19_raced_prefix 0
if {$::m19_backend eq "puma"} {
  # Reading the header directly avoids invoking the checkpoint race again.
  binary scan [binary format H* [hexio_read test.db-shm 16 4]] i m19_raced_prefix
}
do_execsql_test -db db2 1.3 {''')
        replace('do_execsql_test 1.4 {\n  PRAGMA wal_checkpoint;\n} {/0 5. 5./}', '''do_test 1.4 {
  set result [execsql {PRAGMA wal_checkpoint}]
  if {$::m19_backend eq "puma"} {
    set frames [lindex $result 1]
    set pages [db one {PRAGMA page_count}]
    set padding [expr {$::env(M19_SCHEDULE_DURABILITY) eq "Full" ? 3 : 0}]
    # The racing small update now protects its otherwise unchanged sector
    # neighbors. The subsequent full update still writes at most one image
    # per database page plus the independently bounded FULL padding.
    set added [expr {$frames-$::m19_raced_prefix}]
    if {$result ne [list 0 $frames $frames] || $::m19_raced_prefix<=0 ||
        $::m19_raced_prefix>$pages+$padding || $added<40 || $added>$pages+$padding} {
      error "Incomplete or amplified raced checkpoint: $result / $::m19_raced_prefix / $pages"
    }
    m19_emit storage-layout $::m19_case [list result $result prior $::m19_raced_prefix added $added pages $pages]
    set result {0 55 55}
  }
  set result
} {/0 5. 5./}''')
        notes.append('Keep native frame goldens unchanged. Random B-tree packing varies the managed first update between 45 and 49 data frames; FULL adds at most three 1048-byte padding frames. Require the racing checkpoint to return exactly that same captured frame count with zero backfill. Capture the actual new-generation prefix after the racing small update, then require complete final backfill and at least forty new frames, bounded by one image per database page plus at most three FULL padding frames. This prevents repeated rewrites while allowing the small update to protect its unchanged sector neighbors. FULL initial padding uses exactly 55 rather than 49 frames.')
        notes.append('Map native faultsim 660 to the actual managed checkpoint-header-read observer. Retain the second writer reset between header read and backfill read, all twenty 600-byte rows, subsequent large update and integrity verification.')
    if name == 'waliter':
        replace('testvfs tvfs -default 1 -fullshm 1\ntvfs script vfs_callback\ntvfs filter xWrite',
                'm19_storage_write_observer vfs_callback')
        replace('tvfs delete', 'm19_storage_write_observer {}')
        replace('do_execsql_test 1.3 {\n  PRAGMA wal_checkpoint\n} {0 10000 10000}',
                'do_test 1.3 {\n  m19_storage_layout [execsql {PRAGMA wal_checkpoint}] {0 10000 10000} {0 10010 10010} {0 10037 10037}\n} {0 10000 10000}')
        notes.append('The native testvfs xWrite observer maps to an actual managed IVfs write observer. Keep all 1000 original 900-byte blobs, ten full-table updates, the exact three-block shared-memory extent and 10000-frame checkpoint, and all 3999 indexed updates with held readers and repeated integrity checks.')
        notes.append('Require exactly 10010 managed NORMAL frames and 10037 FULL frames, fully checkpointed. The first update retains ten unchanged sector-neighbor pages once; all 1000 leaf pages still have exactly ten update images. FULL additionally has 27 commit-padding copies. Native original and both native WAL owners retain 10000. These are the existing PreserveSectorNeighbors and WalLog.Publish contracts versus wal.c walFrames with powersafe overwrite; no sync, protection or padding is disabled.')
    if name == 'walhook':
        replace('    PRAGMA synchronous = normal;', '    -- Durability is selected by the NORMAL/FULL test owner.')
        replace('  execsql { PRAGMA synchronous = NORMAL }', '  # Reopened connections retain the owner\'s NORMAL/FULL policy.')
        replace('  set ::wal_hook\n} {main 3}', '  m19_storage_layout $::wal_hook {main 3} {main 3} {main 4}\n} {main 3}')
        replace('  set ::wal_hook\n} {main 5}', '  m19_storage_layout $::wal_hook {main 5} {main 5} {main 8}\n} {main 5}')
        replace('    list [file size test.db] [file size test.db-wal]', '''    set canonical [list [expr $dbpages*1024] [wal_file_size $logpages 1024]]
    set normal [dict get {4 {6144 8416} 5 {8192 10512} 6 {8192 10512} 7 {8192 10512} 8 {8192 10512} 9 {8192 10512}} $tn]
    set padded {8192 12608}
    m19_storage_layout [list [file size test.db] [file size test.db-wal]] $canonical $normal $padded''')
        notes.append('Execute every original hook and automatic-checkpoint assertion through the real managed APIs. Select NORMAL or FULL on every connection instead of allowing the original explicit NORMAL statements to override the FULL owner.')
        notes.append('Keep native hook and extent counts unchanged, and the existing managed initial hook counts NORMAL 3/5 and FULL 4/8. After reopening, CREATE protects all eight pages in the affected sectors: NORMAL first checkpoints after the following two-page INSERT reaches ten frames; FULL pads the CREATE to twelve frames and checkpoints immediately. Later generations retain pages five through eight before further two-page INSERTs. Check every exact six-step database/WAL extent (NORMAL 6144/8416 then 8192/10512; FULL 8192/12608 throughout). Raw checked layouts remain separate; the SQL and ten-frame automatic-checkpoint threshold are unchanged.')
    if name == 'wal7':
        replace('  set sz [file size test.db-wal]\n  expr {$sz>0 && $sz<13700}',
                '  set sz [file size test.db-wal]\n  m19_emit storage-layout $::m19_case [list bytes $sz pages [db one {PRAGMA page_count}] frames [db eval {PRAGMA wal_checkpoint(NOOP)}]]\n  expr {$sz>0 && $sz<13700}')
        replace('  expr {$sz>0 && $sz<13700}', '''  if {$::m19_backend eq "puma" && $::env(M19_SCHEDULE_DURABILITY) eq "Full"} {
    # Protected data and sector-padded commits leave exactly 24 live frames.
    # A size limit cannot truncate live recovery data.
    if {[db eval {PRAGMA wal_checkpoint(NOOP)}] ne {0 24 0}} {error {Unexpected live WAL extent}}
    expr {$sz==32+24*1048}
  } else {
    expr {$sz>0 && $sz<13700}
  }''')
        source = full_frame_goldens(source, [('wal7-2.0', ['25000','25184']), ('wal7-4.0', ['25000','25184'])])
        notes.append('Keep the complete four journal-size-limit workloads, including the full 200000-byte BLOB. Native and NORMAL keep their original bounds. Managed FULL retains exactly 24 live 1048-byte frames (25184 bytes) after the protected three-commit sequence; zero and 25000-byte limits cannot truncate those required recovery frames. The zero-limit check also requires exactly 24 unbackfilled live frames. No checkpoint, sync or recovery data is omitted to force a smaller file.')
    if name == 'waloverwrite':
        replace('    execsql $xtra\n', '    execsql $xtra\n    set prior [wal_frame_count test.db-wal 1024]\n')
        replace('    set nPg [wal_frame_count test.db-wal 1024]\n    expr $nPg>40 && $nPg<60', '''    set nPg [wal_frame_count test.db-wal 1024]
    if {$::m19_backend eq "puma"} {
      set pages [db one {PRAGMA page_count}]
      set added [expr {$nPg-$prior}]
      set padding [expr {$::env(M19_SCHEDULE_DURABILITY) eq "Full" ? 3 : 0}]
      m19_emit storage-layout $::m19_case [list frames $nPg prior $prior added $added pages $pages]
      expr {$added>40 && $added<=$pages+$padding && $prior<=$pages+$padding && ($tn!=1 || $prior==0)}
    } else {
      expr $nPg>40 && $nPg<60
    }''')
        notes.append('Keep all twenty 800-byte rows, five complete update passes, cache five, both existing-WAL permutations, every savepoint rollback and independent copied-image recovery. For the five-pass transaction require over forty new frames but at most one image per database page plus three FULL padding frames. Account separately for the preceding single-row transaction, whose unchanged sector neighbors must survive a torn checkpoint. The original native bounds and every SQL/integrity result remain unchanged; the bound still rejects repeated five-pass page rewrites.')
    if name == 'e_walauto':
        replace('  uplevel [list do_test $tn "expr $nBackfillNew > $nBackfillSaved" 1]',
                '  set ::m19_backfill_before $nBackfillSaved\n  set ::m19_backfill_after $nBackfillNew\n  uplevel [list do_test $tn {expr {$::m19_backfill_after > $::m19_backfill_before}} 1]')
        replace('    read_nbackfill\n  } {2}', '    m19_storage_layout [read_nbackfill] 2 2 16\n  } {2}')
        replace('    read_nbackfill\n  } {1559}', '    m19_storage_layout [read_nbackfill] 1559 1520 4030\n  } {1559}')
        notes.append('Keep both API/PRAGMA permutations and all four 10000-row growth loops, threshold loops and reader blocking. Verify exact native final backfill 1559, managed NORMAL 1520 and padded FULL 4030; blocked reader boundaries are exactly 2/2/16. Managed frames include unchanged sector neighbors retained after WAL restart for torn-checkpoint recovery, in addition to B-tree packing and FULL commit padding. No rows, failure checks or busy-callback assertions are removed.')
    if name == 'e_walhook':
        replace('''do_test 1.1.1 {
  db wal_hook my_wal_hook
  execsql {
    CREATE TABLE t1(x);
    INSERT INTO t1 VALUES(1);
  }
  set ::wal_hook_count
} 0''', '''# The original no-hook-in-rollback assertion is outside the WAL profile.
execsql {CREATE TABLE t1(x); INSERT INTO t1 VALUES(1);}
db wal_hook my_wal_hook''')
        excluded['e_walhook-1.1.1'] = 'No WAL hook in rollback-journal mode; keep the complete setup and every following WAL hook assertion.'
        notes.append('Register the hook after the original rollback-only setup in the WAL fixture. Keep every WAL callback argument, reentrancy, committed-error, replacement and autocheckpoint assertion.')
    if name == 'wal6':
        first = source.index('set all_journal_modes')
        last = source.index('# Test that SQLITE_BUSY_SNAPSHOT')
        source = source[:first] + '# Rollback-to-WAL transition permutations are outside the supported profile.\n' + source[last:]
        excluded = {f'wal6-1.{step}.{mode}': 'Rollback-journal-to-WAL mode transition. All WAL snapshot, failed-writer cleanup and partially checkpointed corruption schedules remain.'
                    for step in range(4) for mode in ('delete','persist','truncate','memory','off')}
        replace('  file size test.db-wal\n} [wal_file_size 1 1024]',
                '  m19_storage_layout [file size test.db-wal] 1080 3176 4224\n} [wal_file_size 1 1024]')
        replace('  execsql { PRAGMA wal_checkpoint = passive } db2\n} {0 1 1}',
                '  m19_storage_layout [execsql {PRAGMA wal_checkpoint = passive} db2] {0 1 1} {0 3 3} {0 4 4}\n} {0 1 1}')
        replace('  hexio_write test.db-wal 0 [string repeat 00 2000]', '''  set damage 2000
  if {$::m19_backend eq "puma"} {set damage [file size test.db-wal]}
  hexio_write test.db-wal 0 [string repeat 00 $damage]''')
        notes.append('Keep every BUSY_SNAPSHOT, nested callback, failed BEGIN IMMEDIATE and read-visible corruption assertion. The conservative managed device protects all three co-resident pages after WAL reset: NORMAL writes three frames (3176 bytes), FULL pads to four. Damage all managed WAL frames so the uncheckpointed t2 image and every padding copy are actually hit; retain native\'s original 2000-byte overwrite. The previously checkpointed t1 must remain readable from the database. Existing protected t1 frames are reused, not appended above the backfill boundary; the original success/error goldens remain unchanged.')
    if name == 'walpersist':
        first = source.index('# 2023-05-07')
        source = source[:first] + '\nfinish_test\n'
        excluded['walpersist-4.1'] = 'Final transition loop uses TRUNCATE/MEMORY/PERSIST rollback modes; every persistent WAL open, close, size-limit and integrity assertion remains.'
        notes.append('Use the actual PersistentWal file control, adapting the managed previous-value return to Tcl\'s in/out flag contract by reading the actual new setting. Exclude only the final rollback-mode transition loop.')
    if name == 'btree02':
        replace('load_static_extension db eval', '# The eval extension is never called by this cursor schedule.')
        notes.append('Remove only the unused eval extension registration. Retain every cursor mutation, alternating insert/delete, all commits inside row callbacks and the original final row count.')
    if name == 'mmap3':
        replace('  load_static_extension db wholenumber', '  # Materialize the identical finite integer input with core SQL.')
        replace('    CREATE VIRTUAL TABLE nums USING wholenumber;', '''    CREATE TABLE nums(value INTEGER PRIMARY KEY);
    WITH RECURSIVE n(value) AS (VALUES(1) UNION ALL SELECT value+1 FROM n WHERE value<1000)
    INSERT INTO nums SELECT value FROM n;''')
        notes.append('Replace only the optional wholenumber input generator with all 1000 original integer inputs. Keep every blob length, mmap limit, active-cursor callback and schema/integrity assertion.')
        replace('} {ok 250000}\ndo_test mmap3-1.5', '} {ok 150000}\ndo_test mmap3-1.5')
        replace('} {ok 250000}\ndo_test mmap3-1.6', '} {ok 0}\ndo_test mmap3-1.6')
        replace('} {250000 ok 250000}', '} {0 ok 0}')
        notes.append('Both WAL owners read the freshly written pages from the WAL, so no database mapping is pinned and the original active-cursor changes take effect immediately (150000, then 0). The independent rollback native original retains its pinned-map 250000 goldens. The companion owned-map fault matrix exercises actual checkpointed database mappings.')
    if name == 'mmapcorrupt':
        replace('''do_execsql_test 2.2 {
  INSERT INTO t0 SELECT * FROM t1;
}''', '''set expected {0 {}}
if {$::m19_backend eq "puma"} {set expected {1 {database disk image is malformed}}}
do_catchsql_test 2.2 {
  INSERT INTO t0 SELECT * FROM t1;
} $expected''')
        notes.append('Keep the original 16384-byte page geometry, exact last-three-byte corruption and complete mmap/read/copy assertions. Native copies the malformed record opaquely; managed bounded record decoding rejects the truncated serial-type header as CORRUPT. Preserve this stricter validation rather than accepting malformed records. The native original still executes the successful raw-copy contract independently.')
    if name == 'walckptnoop':
        for number, mode, backfill in [('1.1','noop',False),('1.2','noop',False),('1.3','passive',True),('1.4','noop',True),('1.5','noop',False)]:
            replace(f'''do_execsql_test {number} {{
  PRAGMA wal_checkpoint = {mode};
}} {{0 298 {298 if backfill else 0}}}''', f'''do_test {number} {{
  m19_storage_layout [execsql {{PRAGMA wal_checkpoint = {mode}}}] {{0 303 {303 if backfill else 0}}} {{0 443 {443 if backfill else 0}}} {{0 454 {454 if backfill else 0}}}
}} {{0 303 {303 if backfill else 0}}}''')
        replace('''do_catchsql_test 1.8 {
  COMMIT;
  PRAGMA wal_checkpoint = noop;
} {0 {0 5 0}}''', '''do_test 1.8 {
  execsql COMMIT
  m19_storage_layout [execsql {PRAGMA wal_checkpoint = noop}] {0 5 0} {0 12 0} {0 16 0}
} {0 5 0}''')
        replace('  sqlite3_wal_checkpoint_v2 db noop\n} {0 5 0}',
                '  m19_storage_layout [sqlite3_wal_checkpoint_v2 db noop] {0 5 0} {0 12 0} {0 16 0}\n} {0 5 0}')
        replace('''do_execsql_test 1.10 {
  PRAGMA journal_mode = delete;
  PRAGMA wal_checkpoint = noop;
} {delete 0 -1 -1}''', '# Rollback-journal NOOP is outside the WAL profile.')
        excluded['walckptnoop-1.10'] = 'NOOP result after switching to rollback-journal DELETE; all WAL modes, blocking, recovery and backfill observations remain.'
        notes.append('Retain all 1000 deterministic blobs and exact NOOP/PASSIVE before/after/recovery results. WAL setup adds five native frames (303 versus original 298); managed B-tree packing writes 443 frames in NORMAL and 454 with FULL padding. Verify exact counts and unchanged backfill on every NOOP. The delete retains twelve sector-recovery frames in NORMAL and sixteen with FULL padding, versus five native frames. Do not weaken checkpoint/sync behavior to match a different physical layout.')
    if name == 'walslow':
        replace('    PRAGMA synchronous = NORMAL;', '    -- The owner selects NORMAL or FULL for every connection.')
        replace('''    INSERT INTO t1 VALUES(2, randomblob(300));
    PRAGMA journal_mode = WAL;''', '''    INSERT INTO t1 VALUES(2, randomblob(300));
  }
  # Persist the original two-row base without entering rollback-journal mode.
  execsql {PRAGMA wal_checkpoint = TRUNCATE}
  execsql {
    PRAGMA journal_mode = WAL;''')
        replace('  file size test.db-wal\n} [wal_file_size 1 1024]',
                '  m19_storage_layout [file size test.db-wal] 1080 2128 4224\n} [wal_file_size 1 1024]')
        notes.append('Keep all nine seeds, 99 mutation/checkpoint/copy iterations per seed, all 1080 single-byte positions for each of 18 increments, the sparse 200 MiB invalid WAL, all 65536 large rows, and both complete 32768-row client schedules. Persist the two-row checksum base with TRUNCATE checkpoint instead of a rollback-to-WAL transition. FULL verifies its exact four-frame commit extent; damaging any byte in the original first frame still invalidates its checksum chain and every padded successor.')
    if name == 'walbig':
        notes.append('Retain the complete sparse 5000 MiB fixture and all indexed inserts and ordered reads above 4 GiB. fake_big_file is only the original raw-file fixture writer (14 bytes at the requested offset), like hexio_write; all database allocation, SQL and reopening are performed by the selected engine. A guard return after failed sparse creation is never admitted as the four-assertion source population.')
    if name == 'wal64k':
        replace('sqlite3 db test.db -vfs unix-excl', 'sqlite3 db test.db\ndb eval {PRAGMA locking_mode=EXCLUSIVE}')
        replace('    execsql { INSERT INTO t1 VALUES( randstr(900,1100) ) }', '''    execsql { INSERT INTO t1 VALUES( randstr(900,1100) ) }
    # Native spills cache pages into the uncommitted WAL automatically.
    # Managed undo is private; explicitly flush those same dirty pages.
    if {$::m19_backend eq "puma"} {sqlite3_db_cacheflush db}''')
        notes.append('Map the native test_syscall pagesize override to actual 64 KiB growth of the managed shared-memory backing file, while retaining its 32 KiB windows. This is an allocation-geometry fixture, not a claim of execution on a 64 KiB host. Keep the complete growth-until-131072 loop, exact 65536/131072 extents, integrity checks and all 8200 rows at 512-byte SQL pages. Use the supported exclusive locking policy for the unix-excl permutation.')
        notes.append('The managed private undo store does not automatically spill into WAL on cache pressure. FlushCache after each original insert creates real uncommitted WAL frames so the original extent-driven loop terminates. Do not substitute a fixed small row count or disable the second shared-memory block.')
    if name == 'wal5':
        replace('''        CREATE TABLE t1(x, y);
        PRAGMA journal_mode = WAL;''', '''        CREATE TABLE t1(x, y);
        PRAGMA wal_checkpoint=TRUNCATE;
        PRAGMA journal_mode = WAL;''')
        source = source.replace('PRAGMA synchronous = NORMAL', '-- The owner selects NORMAL or FULL')
        source = source.replace('PRAGMA synchronous = normal;', '-- The owner selects NORMAL or FULL')
        source = full_frame_goldens(source, [
            ('1.*.3', ['5 9','5 12']), ('1.*.4', ['5 12 0','5 16 0']),
            ('1.*.5', ['6 12 6','6 16 6']), ('1.*.6', ['6 12 0','6 16 0']),
            ('1.*.9', ['7 5 0','7 12 0']), ('1.*.11', ['10 5 8','10 12 8']),
            ('2.2.*.2', ['1 3 1 3','1 8 1 8','1 3 1 4','1 8 1 12']),
            ('2.1.*.3', ['0 3 3','0 8 8']), ('2.1.*.4', ['2 3 2 3','2 8 2 8']),
            ('2.2.*.4', ['1 3 3','1 8 8']), ('2.2.*.5', ['2 3 2 4','2 8 2 12']),
            ('2.3.*.2', ['1 3 1 3','1 8 1 8']), ('2.3.*.6', ['1 4 1 4','1 12 1 12']),
            ('2.3.*.7', ['1 4 3','1 12 8']), ('2.3.*.8', ['1 4 2 4','1 12 2 12']),
            ('2.4.*.*.2', ['0 3 3','0 8 8','0 4 4','0 12 12','1 3 3','1 8 8',
                          '1 4 3','1 12 8','1 4 4','1 12 12','0 0 0','0 0 0']),
            ('3.*.[234]', ['0 2 2','0 4 4']),
            ('4.*.1', ['8416','16800']), ('4.*.5', ['2128','4224']),
            ('5.*.1', ['10512','20992']), ('5.*.3', ['0 10 10','0 20 20']),
            ('5.*.5', ['0 10 10','0 20 20']), ('5.*.6', ['1 10 10','1 20 20']),
            ('5.*.8', ['0 10 10','0 20 20']), ('5.*.9', ['1 10 10','1 20 20']),
            ('5.*.10', ['10512','20992']), ('5.*.15', ['1 4 4','1 8 8']),
            ('5.*.16', ['4224','8416']), ('5.*.17', ['1 4 4','1 8 8']),
            ('5.*.18', ['0 4 4','0 8 8']), ('5.*.19', ['4224','8416'])])
        notes.append('Keep every API/PRAGMA, in-process/independent-process, checkpoint-policy and busy-handler permutation. Persist the initial empty table with TRUNCATE before the original WAL inserts, replacing the original rollback-created base image. Every connection retains its selected NORMAL/FULL policy, including reopened secondary native handles.')
        notes.append('FULL asserts exact padded frame counts and file extents for every checkpoint boundary. Only physical counts change; checkpoint status, row populations, callback attempt numbers and attachment state keep their original goldens. The complete original and both native policies independently retain every original unpadded count.')
    if name == 'e_walckpt':
        replace('''    do_execsql_test $tp.0 {
      CREATE TABLE t1(a, b);
      CREATE TABLE t2(a, b);
      PRAGMA journal_mode = wal;''', '''    do_test $tp.0 {
      execsql {CREATE TABLE t1(a,b);CREATE TABLE t2(a,b);}
      execsql {PRAGMA wal_checkpoint=TRUNCATE}
      execsql {
      PRAGMA journal_mode = wal;''')
        replace('''      INSERT INTO t1 VALUES(5, 6);
    } {wal}''', '''      INSERT INTO t1 VALUES(5, 6);
      }
    } {wal}''')
        replace('''if {0==[regexp "database is locked" $msg] && $msg!="1 -1 -1"}''', '''if {0==[regexp "database is locked" $msg] && $msg!="1 -1 -1" && !($::m19_backend eq "puma" && $msg=="1 0 0")}''')
        # This branch specifically asserts a rollback-journal database result.
        start = source.index('  if {$tn==3} {\n    # With sqlite3_wal_checkpoint()')
        end = source.index('  # EVIDENCE-OF: R-62028-47212', start)
        source = source[:start] + source[end:]
        excluded = {f'e_walckpt-{i}.2.2.{"a" if i==3 else "b"}': 'Checkpoint of the explicitly rollback-only attached database; retain all WAL attached schemas, error handling and busy/error continuation schedules.' for i in range(1,4)}
        source = source.replace('{0 {0 -1 -1}}', '{0 {0 0 0}}')
        source = full_frame_goldens(source, [
            ('*.3.2.1',['5272','16800']), ('6.1',['3176','8416']),
            ('6.2',['4224','12608']), ('6.4',['4 3','12 8'])])
        notes.append('Preserve all API/PRAGMA and old-API permutations, real observed checkpoint locks/writes/syncs, all busy-handler schedules, copied snapshots and attached-schema error ordering. Persist the original rollback-created empty tables with a TRUNCATE checkpoint before WAL inserts. Retain the unsigned managed no-progress sentinel 0/0 versus native -1/-1 for an unacquired checkpoint lock; never fabricate native negative counters. Empty WAL mode validation expects actual zero frames. Exclude only the explicitly rollback-only attached-schema assertions.')
    if name == 'vacuum5':
        # The first physical-size baseline must include every WAL page.
        source = source.replace('set size1 [file size test.db]', 'execsql {PRAGMA main.wal_checkpoint=TRUNCATE}\nset size1 [file size test.db]')
        source = source.replace('set size2 [file size test2.db]', 'execsql {PRAGMA x2.wal_checkpoint=TRUNCATE}\nset size2 [file size test2.db]')
        source = source.replace('set size3 [file size test3.db]', 'execsql {PRAGMA x3.wal_checkpoint=TRUNCATE}\nset size3 [file size test3.db]')
        for identity, schema in [('1.2.1','main'),('1.3.1','x2'),('1.4.1','x3')]:
            replace(f'''do_execsql_test vacuum5-{identity} {{
  VACUUM {schema};
}} {{}}''', f'''do_test vacuum5-{identity} {{
  execsql {{VACUUM {schema}}}
  execsql {{PRAGMA {schema}.wal_checkpoint=TRUNCATE}}
  set {{}} {{}}
}} {{}}''')
        replace('''  if {[atomic_batch_write test.db]==0} {
    do_test 3.2 {
      lrange $::openfiles 0 4
    } {test.db test.db-journal test.db-journal {} test.db-journal}
  }''', '# The rollback-journal-specific open sequence is outside this WAL profile.')
        notes.append('Retain all 1000 original large rows, three attached-file compactions, exact unchanged siblings, TEMP no-op, errors and temporary-file workload. Checkpoint each measured WAL image before inspecting physical file length. Exclude only the exact rollback-journal xOpen sequence; no native temporary-file ordering is claimed for the managed rebuild workspace.')
        excluded['vacuum5-3.2'] = 'Exact rollback-journal xOpen ordering; retained 3.0/3.1 still execute the complete cache-constrained VACUUM input with actual VFS observations.'
    if name == 'vacuum-into':
        replace('''if {[wal_is_capable]} {
  forcedelete test.db''', '''if {[wal_is_capable]} {
  forcedelete test.db test.db-wal test.db-shm''')
        replace('''  730 {
    PRAGMA synchronous = off
  } {}
  740 {
    PRAGMA synchronous = extra;
  } {normal 3}
''', '')
        for number in (730,740):
            for suffix in (1,2):
                excluded[f'vacuum-into-{number}.{suffix}'] = 'Explicit OFF/EXTRA synchronous policy, outside the supported NORMAL/FULL contract.'
        replace('''    array get ::sync
  } $res''', '''    set actual [array get ::sync]
    set managed [dict get {710 {normal 4} 720 {normal 5} 750 {full 5}} $tn]
    m19_storage_layout $actual $res $managed $managed
  } $res''')
        notes.append('Retain all output-expression, preexisting-file, read-only-source, page-size and real sync observations. Clear stale WAL sidecars at the explicit fresh-file reset. Exclude only the unsupported OFF/EXTRA sync permutations. The managed output is built through WAL and then checkpointed: assert all four NORMAL or five FULL actual file syncs, including fullfsync on every FULL sync, against the independent native direct-output sequence.')
    source, sector_note = sector_goldens(name, source)
    if sector_note:
        notes.append(sector_note)
    if not notes:
        notes.append('Retain the complete original setup, generators, assertion bodies and goldens; run independently with native defaults and with both engines under WAL/NORMAL and WAL/FULL.')
    return source, ' '.join(notes), excluded
