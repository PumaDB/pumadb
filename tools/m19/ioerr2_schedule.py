"""The full legacy rollback and reentrant I/O-error fixture."""
import re


ROLLBACK_BLOCKS = ('ioerr2-3.0', 'ioerr2-3.1', 'ioerr2-4.2', 'ioerr2-4.3')
EXCLUDED = {'ioerr2-6': 'Only the deprecated process-global temp_store_directory xAccess diagnostic is excluded. No SQL mutation or storage fixture occurs in this assertion.'}


def native_positions(names):
    selected = set()
    for block in ROLLBACK_BLOCKS:
        entries = [n for n in names if n.startswith(block + '.')]
        assert len(entries) >= 6 and len(entries) % 3 == 0
        assert entries == [f'{block}.{i}.{stage}' for i in range(1, len(entries)//3+1)
                           for stage in ('cksum', 'integrity', 'refcnt')], 'Missing rollback fault cleanup'
        selected.update(entries)
    assert 'ioerr2-5' in names
    selected.add('ioerr2-5')
    return list(ROLLBACK_BLOCKS) + ['ioerr2-5'], selected


def cleanup_positions(rows):
    active = None
    names = []
    positions = total = 0
    for row in rows:
        if row['kind'] == 'fts-fault-block-start':
            active = row['id'] if row['id'] in (*ROLLBACK_BLOCKS, 'ioerr2-5') else None
            names = []; positions = 0
        elif active and row['kind'] == 'fts-fault-stop':
            positions += 1
        elif active and row['kind'] == 'assertion-end':
            assert row['status'] == 'passed'
            names.append(row['id'])
        elif active and row['kind'] == 'fts-fault-block-end':
            stages = ('', '.cksum', '.integrity', '.refcnt')
            assert positions and names == [f'{active}.{i}{s}' for i in range(1, positions+1) for s in stages]
            total += positions
            active = None
    assert active is None and total > 0
    return total


def modern_source(original):
    source = original
    for line in ('  set ::sqlite_io_error_hit 0\n', '  set ::sqlite_io_error_persist 0\n',
                 '  set ::sqlite_io_error_pending 0\n'):
        source = source.replace(line, '')
    # A zero active-statement count plus autocommit observes the public owned
    # resource lifetime, without inventing a native pager-reference counter.
    source = source.replace('    lindex [sqlite3_pager_refcounts db] 0', '''    set active [m19_field [m19_request {{"op":"typed-status","db":"db","status":"ActiveStatements"}}] {$.current}]
    expr {$active + ![sqlite3_get_autocommit db]}''')
    first = source.index('foreach bPersist [list 0 1]')
    last = source.index('# When this test was written', first)
    source = source[:first] + r'''
foreach reopen {1 0} {
  foreach persistent {0 1} {
    set block [expr {$reopen ? "ioerr2-3.$persistent" : "ioerr2-4.[expr {$persistent+2}]"}]
    m19_emit fts-fault-block-start $block [list original-rollback $reopen $persistent]
    for {set position 1} 1 {incr position} {
      if {$reopen} {db close; sqlite3 db test.db}
      m19_fts_fault_start io $persistent $position
      set result [catchsql $sql]
      set hits [m19_fts_fault_stop]
      set accepted [expr {$hits ? $result in {{1 {disk I/O error}} {0 {}}} : $result eq {0 {}}}]
      do_test $block.$position [list set {} $accepted] 1
      check_db $block.$position
      if {!$hits} break
    }
    m19_emit fts-fault-block-end $block 0
  }
}

''' + source[last:]
    first = source.index('do_test ioerr2-5 {')
    last = source.index('do_ioerr_test ioerr2-7 ', first)
    source = source[:first] + r'''
execsql {CREATE TABLE t2 AS SELECT * FROM t1; PRAGMA temp_store=memory}
m19_emit fts-fault-block-start ioerr2-5 {original-reentrant-select-update}
for {set position 1} 1 {incr position} {
  set armed 0
  set nestedErrors {}
  set visitedRows {}
  set result [list [catch {
    db eval {SELECT rowid, a, b FROM t1 WHERE rowid IN (1, 5, 10, 15, 20)} row {
      lappend visitedRows $row(rowid)
      if {!$armed} {
        m19_fts_fault_start io 0 $position
        set armed 1
      }
      # One independent resource sequence covers every nested UPDATE and the
      # outer cursor's later reads. Native separately retains rearming at each
      # callback and the original starting position two / limit 199.
      lappend nestedErrors [catchsql {UPDATE t2 SET b=randstr(400,400)}]
    }
  } message] $message]
  if {!$armed} {error {Outer SELECT failed before reaching the original callback}}
  set hits [m19_fts_fault_stop]
  set accepted [expr {$result in {{0 {}} {1 {disk I/O error}}}}]
  foreach nested $nestedErrors {
    if {$nested ni {{0 {}} {1 {disk I/O error}}}} {set accepted 0}
  }
  if {!$hits && ($result ne {0 {}} || $visitedRows ne {1 5 10 15 20} ||
      $nestedErrors ne {{0 {}} {0 {}} {0 {}} {0 {}} {0 {}}})} {set accepted 0}
  do_test ioerr2-5.$position [list set {} $accepted] 1
  check_db ioerr2-5.$position
  if {!$hits} break
}
m19_emit fts-fault-block-end ioerr2-5 0
# ioerr2-6 only tests deprecated global temp_store_directory; see its explicit
# native-only boundary in this owner. The complete following write remains.

''' + source[last:]
    source = source.replace('finish_test\n', '''db close
if {[m19_storage_open_file_count]!=0} {error {I/O-error source leaked a VFS handle}}
finish_test
''')
    return source, ('Keep all 32 composite-key rows and both 400-byte fields, all DELETE/random-INSERT/random-UPDATE/ROLLBACK '
        'statements under both persistent policies and both fresh/reused connections, checksum/integrity/lifetime after '
        'every position, and the full two-table 128-row auto-vacuum commit fault workload. The reentrant owner keeps '
        'all five original row callbacks and their complete t2 updates, enumerating real transient resources from '
        'the first callback until the entire outer SELECT finishes. Native independently retains its per-callback '
        'rearming and 2..199 search for the final SELECT read error. Managed pinned snapshot reads need not perform '
        'the same native disk access, so all actual nested and outer errors are checked, and the no-hit terminal '
        'must visit all five callbacks successfully. Every loop extends to its first no-hit terminal, rather than '
        'stopping at a benign success. Public active-statement/autocommit and final zero-VFS-owner checks replace '
        'the private pager-reference counter. Only deprecated global temp_store_directory (ioerr2-6) is excluded.')
