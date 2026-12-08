"""Complete early storage fault fixtures with independent real VFS positions."""
import re


SOURCES = ('test/diskfull.test', 'test/tkt2565.test', 'test/tkt-9d68c883.test')


def cleanup_positions(path, rows):
    count = 0
    active = None
    assertions = []
    positions = 0
    for row in rows:
        if row['kind'] == 'fts-fault-block-start':
            assert active is None
            active = row['id']; assertions = []; positions = 0
        elif row['kind'] == 'fts-fault-stop':
            assert active is not None
            positions += 1
        elif active and row['kind'] == 'assertion-end':
            assert row['status'] == 'passed'
            assertions.append(row['id'])
        elif row['kind'] == 'fts-fault-block-end':
            stages = ('.begin', '', '.reopen') if path == 'test/tkt2565.test' else ('', '.rollback') if path == 'test/tkt-9d68c883.test' else ('', '.integrity')
            assert positions and assertions == [f'{active}.{i}{stage}' for i in range(1, positions+1) for stage in stages], 'Missing original cleanup or transaction step'
            count += positions
            active = None
    assert active is None and count
    return count


def native_positions(path, names):
    """Validate every original position, including all per-position verdicts."""
    if path == 'test/tkt-9d68c883.test':
        positions = [name for name in names if name.startswith('tkt-9d68c88-2.')]
        assert positions == [f'tkt-9d68c88-2.{i}' for i in range(100)]
        return ['tkt-9d68c88-2'], set(positions)
    if path == 'test/tkt2565.test':
        positions = [name for name in names if re.fullmatch(r'tkt2565-1\.\d+\.[12]', name)]
        assert len(positions) >= 4 and len(positions) % 2 == 0
        assert positions == [f'tkt2565-1.{i}.{stage}' for i in range(1, len(positions)//2+1) for stage in (1, 2)]
        return ['tkt2565-1'], set(positions)
    assert path == 'test/diskfull.test'
    positions = [name for name in names if name.startswith('diskfull-2.')]
    assert len(positions) >= 4 and len(positions) % 2 == 0
    assert positions == [f'diskfull-2.{i}.{stage}' for i in range(2, len(positions)//2+2) for stage in (1, 2)]
    assert 'diskfull-1.3' in names and 'diskfull-1.5' in names
    return ['diskfull-1.3', 'diskfull-1.5', 'diskfull-2'], set(positions + ['diskfull-1.3', 'diskfull-1.5'])


def modern_source(path, source):
    if path == 'test/diskfull.test':
        first = source.index('set sqlite_diskfull_pending 0')
        source = source[:first]
        for variable in ('persist', 'hit', 'pending'):
            source = source.replace(f'set sqlite_io_error_{variable} 0\n', '')
        source += r'''
integrity_check diskfull-1.2
proc m19_diskfull {prefix sql} {
  faultsim_save_and_close
  m19_emit fts-fault-block-start $prefix [list original-diskfull $sql]
  for {set position 1} 1 {incr position} {
    faultsim_restore_and_reopen
    m19_fts_fault_start full 1 $position
    set result [catchsql $sql]
    set hits [m19_fts_fault_stop]
    set accepted [expr {$hits ? $result in {{1 {database or disk is full}} {1 {disk I/O error}}} : $result eq {0 {}}}]
    do_test $prefix.$position [list set {} $accepted] 1
    db close
    if {[m19_storage_open_file_count]!=0} {error {Disk-full operation leaked a VFS handle}}
    sqlite3 db test.db
    integrity_check $prefix.$position.integrity
    if {!$hits} break
  }
  m19_emit fts-fault-block-end $prefix 0
  # The added successful terminal must not change the next original fixture.
  faultsim_restore_and_reopen
}
m19_diskfull diskfull-1.3 {INSERT INTO t1 SELECT * FROM t1}
integrity_check diskfull-1.4
m19_diskfull diskfull-1.5 {DELETE FROM t1}
integrity_check diskfull-1.6
m19_diskfull diskfull-2 VACUUM
db close
if {[m19_storage_open_file_count]!=0} {error {Disk-full fixture leaked a VFS handle}}
finish_test
'''
        return source, ('All sixteen original randstr(1000,1000) rows (the upstream helper clamps to 999 bytes), '
            'both indexes and the full two-column copy remain. The INSERT, DELETE and VACUUM each enumerate '
            'real persistent VFS disk-full positions through their first successful no-hit operation, retaining '
            'the original FULL/IOERR verdict and reopening for integrity after every failure. The native '
            'single-position INSERT/DELETE and VACUUM loop beginning at position two run unchanged separately. '
            'The independent managed sequence begins at one and also checks every actual handle is released. '
            'The commented-out diskfull-3 code is not an active upstream schedule.')
    if path == 'test/tkt2565.test':
        first = source.index('# Use the alternative pcache')
        source = source[:first] + r'''
# Native alt-pcache allocator/stress selection has no owned managed API.
# Retain its 512-byte geometry, INCREMENTAL vacuum and 16-page cache.
set ::m19_open_page_size 512
proc reopen_database {} {
  catch {db close}
  sqlite3 db test.db
  db cache size 0
  execsql {PRAGMA page_size=512; PRAGMA auto_vacuum=2; PRAGMA cache_size=16}
}
do_test tkt2565-1.0 {
  reopen_database
  execsql {CREATE TABLE A(Id INTEGER, Name TEXT)}
} {}
m19_emit fts-fault-block-start tkt2565-1 {original-commit-ioerr persistent}
for {set position 1} 1 {incr position} {
  reopen_database
  execsql {PRAGMA locking_mode=exclusive}
  set before [db one {SELECT count(*) FROM a}]
  do_test tkt2565-1.$position.begin {
    execsql {BEGIN EXCLUSIVE; INSERT INTO a VALUES(1, 'ABCDEFGHIJKLMNOP')}
  } {}
  m19_fts_fault_start io 1 $position
  set result [catchsql COMMIT]
  set hits [m19_fts_fault_stop]
  set accepted [expr {$hits ? $result eq {1 {disk I/O error}} : $result eq {0 {}}}]
  do_test tkt2565-1.$position [list set {} $accepted] 1
  catch {execsql ROLLBACK}
  db close
  if {[m19_storage_open_file_count]!=0} {error {Faulted exclusive commit leaked a handle}}
  sqlite3 db test.db
  do_test tkt2565-1.$position.reopen {
    set after [db one {SELECT count(*) FROM a}]
    expr {$after in [list $before [expr {$before+1}]] &&
      [db one {SELECT count(*) FROM a WHERE Id!=1 OR Name!='ABCDEFGHIJKLMNOP'}]==0 &&
      [db eval {PRAGMA integrity_check}] eq {ok}}
  } 1
  if {!$hits} break
}
m19_emit fts-fault-block-end tkt2565-1 0
do_test tkt2565-1.X {db close; m19_storage_open_file_count} 0
finish_test
'''
        return source, ('Keep 512-byte pages, INCREMENTAL auto-vacuum, the sixteen-page cache, disabled statement '
            'cache, every exclusive BEGIN/INSERT/COMMIT and the original final zero-open-file check. The '
            'native alt-pcache stress allocator and rollback-journal headers remain native-only. Managed '
            'persistent I/O failures enumerate actual WAL commit operations until success, with a bounded '
            'process deadline instead of equating the original 199-syscall cap to managed positions. Every '
            'failure checks IOERR, ends the transaction, closes all resources, reopens and verifies atomic '
            'row count, all original payloads and integrity. Native-original runs its complete unchanged loop.')
    assert path == 'test/tkt-9d68c883.test'
    first = source.index('for {set i 0}')
    source = source[:first] + r'''
m19_emit fts-fault-block-start tkt-9d68c88-2 {original-drop-rollback resource-memory}
for {set position 1} 1 {incr position} {
  db close
  sqlite3_simulate_device -sectorsize 8192
  sqlite3 db test.db -vfs devsym
  execsql {BEGIN; DELETE FROM t5; INSERT INTO t8 VALUES('hello world')}
  m19_fts_fault_start memory 0 $position
  set result [catchsql {DROP TABLE t7}]
  if {$result eq {0 {}}} {set result [list [catch {sqlite3_db_cacheflush db} message] $message]}
  set hits [m19_fts_fault_stop]
  set accepted [expr {$hits ? ($result eq {1 {out of memory}} || $result eq {1 SQLITE_NOMEM}) : $result in {{0 {}} {0 SQLITE_OK}}}]
  catchsql ROLLBACK
  do_test tkt-9d68c88-2.$position [list set {} $accepted] 1
  do_test tkt-9d68c88-2.$position.rollback {
    execsql {PRAGMA integrity_check; SELECT length(x) FROM t5; SELECT count(*) FROM t7; SELECT count(*) FROM t8}
  } {ok 1500 0 0}
  if {!$hits} break
}
m19_emit fts-fault-block-end tkt-9d68c88-2 0
db close
if {[m19_storage_open_file_count]!=0} {error {DROP rollback leaked a VFS handle}}
finish_test
'''
    return source, ('Retain every table, 1024-byte INCREMENTAL geometry, the 1500-byte overflow BLOB, actual '
        '8192-byte device sectors and the complete DELETE/INSERT/DROP/ROLLBACK/integrity sequence. Native '
        'runs all one hundred original allocation positions unchanged. The independent managed memory '
        'resource model enumerates every actual VFS position; explicit cache flush after a successful DROP '
        'brings deferred uncommitted WAL publication under injection. Require the actual NOMEM diagnostic, '
        'all rollback row/length checks and zero leaked handles; no CLR allocator-count equivalence is claimed.')
