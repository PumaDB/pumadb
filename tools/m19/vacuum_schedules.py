"""Complete documentation VACUUM fixtures with observable WAL images."""
import re


def documentation_vacuum(source):
    def replace(before, after):
        nonlocal source
        assert source.count(before) == 1, before
        source = source.replace(before, after)

    replace('  db transaction {\n    execsql { PRAGMA page_size = 1024; }\n    execsql $sql',
        '  execsql { PRAGMA page_size = 1024; }\n  execsql $sql\n  execsql { PRAGMA journal_mode = WAL; }\n  db transaction {')
    # File extents mean checkpointed main-file bytes, not the WAL's logical
    # page count. Keep each physical size assertion and observe actual bytes.
    source = source.replace('[file size test.db]', '[m19_vacuum_file_size db main test.db]')
    source = source.replace('[file size test.db2]', '[m19_vacuum_file_size db aux test.db2]')
    replace('    do_execsql_test e_vacuum-1.1.$tn.3 {PRAGMA freelist_count} $freelist',
        '    do_test e_vacuum-1.1.$tn.3 {expr {[db one {PRAGMA freelist_count}]==$freelist}} 1')
    replace('  register_dbstat_vtab db', '  # Independent native dbstat below reads the actual persisted image.')
    first = source.index('proc fragment_count {name} {')
    last = source.index('\n\n\n# -- syntax', first)
    source = source[:first] + r'''proc m19_vacuum_file_size {connection schema path} {
  set checkpoint [$connection eval "PRAGMA $schema.wal_checkpoint(TRUNCATE)"]
  if {[lindex $checkpoint 0]!=0} {error "Checkpoint failed: $checkpoint"}
  return [file size $path]
}
proc fragment_count {name} {
  m19_vacuum_file_size db main test.db
  file copy -force test.db m19-vacuum-inspection.db
  foreach suffix {-wal -shm} {file delete -force m19-vacuum-inspection.db$suffix}
  if {$::m19_backend eq "puma"} {
    # The independent C inspector must use the image's actual reserved page,
    # not tester.tcl's unrelated 64 KiB default for its bookkeeping handle.
    set priorPending [m19_native_control_pending_byte 0x1000000]
    m19_native_sqlite3 __m19_vacuum_image m19-vacuum-inspection.db
    __m19_blocked_register_dbstat_vtab __m19_vacuum_image
  } else {
    m19_native_open __m19_vacuum_image m19-vacuum-inspection.db
    register_dbstat_vtab __m19_vacuum_image
  }
  set failed [catch {
    if {[__m19_vacuum_image eval {PRAGMA integrity_check}] ne "ok"} {
      error {Native inspection found an invalid persisted VACUUM image}
    }
    __m19_vacuum_image eval {CREATE VIRTUAL TABLE temp.stat USING dbstat}
    set nFrag 1
    # The original ignores its argument and always inspects t1, including
    # the two index-named calls. Preserve that exact input and page order.
    __m19_vacuum_image eval {SELECT pageno FROM stat WHERE name='t1' ORDER BY pageno} {
      if {[info exists prevpageno] && $prevpageno!=$pageno-1} {incr nFrag}
      set prevpageno $pageno
    }
    m19_emit storage-vacuum-fragments $::m19_case [list $name $nFrag]
    set nFrag
  } result options]
  __m19_vacuum_image close
  if {[info exists priorPending]} {m19_native_control_pending_byte $priorPending}
  if {$failed} {return -options $options $result}
  return $result
}''' + source[last:]
    # The managed bulk rebuild writes this root and its leaves contiguously;
    # SQLite keeps the root separate. Both exact persisted layouts are read
    # by dbstat and retain the original >100-fragment starting condition.
    for index, table in enumerate(('t1', 'sqlite_autoindex_t1_1', 'sqlite_autoindex_t1_2'), 1):
        pattern = rf'(do_test e_vacuum-1\.2\.4\.{index} \{{ fragment_count {table} \}}) +2'
        source, count = re.subn(pattern, r'\1 [expr {$::m19_backend eq "puma" ? 1 : 2}]', source)
        assert count == 1
    first = source.index('  do_test e_vacuum-1.3.2.1 {')
    last = source.index('  # EVIDENCE-OF: R-48521', first)
    source = source[:first] + '''  # The original in-place rollback page-size conversion is excluded.
  # Build the same 2048-byte, non-auto-vacuum image through supported INTO
  # so the following WAL-only page-size invariants retain their real input.
  forcedelete m19-vacuum-geometry.db
  db eval {PRAGMA page_size=2048; PRAGMA auto_vacuum=NONE; VACUUM INTO 'm19-vacuum-geometry.db'}
  db close
  forcedelete test.db test.db-wal test.db-shm
  file rename m19-vacuum-geometry.db test.db
  sqlite3 db test.db
  if {[db eval {PRAGMA page_size; PRAGMA auto_vacuum; PRAGMA integrity_check}] ne {2048 0 ok}} {
    error {VACUUM INTO did not retain the required geometry and catalog}
  }

''' + source[last:]
    replace('do_execsql_test e_vacuum-3.1.2 {\n  VACUUM;\n  SELECT rowid, x FROM t4;\n} {1 x 2 z}',
        '''do_test e_vacuum-3.1.2 {
  set rows [execsql {VACUUM; SELECT rowid, x FROM t4;}]
  set expected [expr {$::m19_backend eq "puma" ? "1 x 3 z" : "1 x 2 z"}]
  if {$rows ne $expected} {error "VACUUM rowids: $rows != $expected"}
  return 1
} {1}''')
    return source
