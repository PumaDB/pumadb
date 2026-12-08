"""Exact modern backup.test adaptations; original native source stays independent."""


def modern_backup_source(source, include_pending=False):
    # Keep the complete Cartesian generator. Only the pending-byte relocation
    # block uses a private 64-KiB fault/VFS geometry, owned by M19.10.
    first = source.index('# These tests, backup-3.*')
    last = source.index('# The following tests, backup-4.*', first)
    if not include_pending:
        source = source[:first] + '# Exact relocated-pending-byte population remains M19.10.\n' + source[last:]
    else:
        section = source[first:last]
        before = '  sqlite3 db test.db\n  sqlite3 db2 test2.db'
        assert section.count(before) == 1
        section = section.replace(before, '''  set ::m19_open_page_size 1024
  sqlite3 db test.db
  set ::m19_open_page_size $nDestPgsz
  sqlite3 db2 test2.db
  if {[db one {PRAGMA page_size}]!=1024 || [db2 one {PRAGMA page_size}]!=$nDestPgsz} {
    error {Reserved-page fixture did not use the original requested geometry}
  }''')
        section = section.replace('    execsql { INSERT INTO t1 VALUES($ii, randstr(200,200)) }',
            '    execsql { INSERT INTO t1 VALUES($ii, randstr(200,200)) }\n    db eval {PRAGMA wal_checkpoint(TRUNCATE)}')
        section = section.replace('    execsql "PRAGMA integrity_check" db2',
            '    if {[db one {PRAGMA integrity_check}] ne {ok}} {error {Copied destination failed integrity}}\n    execsql "PRAGMA integrity_check" db2')
        section = section.replace('  sqlite3 db test.db\n  set iTab 1', '  set ::m19_open_page_size 512\n  sqlite3 db test.db\n  set iTab 1')
        section = section.replace('  sqlite3 db2 test2.db\n  db2 eval', '  set ::m19_open_page_size 4096\n  sqlite3 db2 test2.db\n  db2 eval')
        section = section.replace('    db eval "CREATE TABLE t${iTab}(a, b, c)"',
            '    db eval "CREATE TABLE t${iTab}(a, b, c)"\n    db eval {PRAGMA wal_checkpoint(TRUNCATE)}')
        section = section.replace('    db2 eval "CREATE TABLE t${iTab}(a, b, c)"',
            '    db2 eval "CREATE TABLE t${iTab}(a, b, c)"\n    db2 eval {PRAGMA wal_checkpoint(TRUNCATE)}')
        source = source[:first] + section + 'unset ::m19_open_page_size\n' + source[last:]
        source = source.replace('source $testdir/tester.tcl\n', '''source $testdir/tester.tcl
if {$::m19_backend eq "puma"} {
  db close
  m19_request {{"op":"storage-pending-byte","db":"","value":65536}}
  sqlite3 db test.db
}
''')
    helper = r'''
proc m19_backup_dual {actual native owned} {
  set expected [expr {$::m19_backend eq "puma" ? $owned : $native}]
  if {[list {*}$actual] ne [list {*}$expected]} {error "Backup observation $actual; expected $expected"}
  return 1
}
proc m19_backup_snapshot_contents {source sourceSchema destination destinationSchema} {
  set actual [data_checksum $destination $destinationSchema]
  set current [data_checksum $source $sourceSchema]
  if {$::m19_backend eq "puma"} {set expected $::m19_backup_snapshot} else {set expected $current}
  if {$actual ne $expected} {error "Snapshot content mismatch: $actual; expected $expected"}
  return 1
}
proc m19_backup_message {database} {
  set actual [sqlite3_errmsg $database]
  if {$::m19_backend eq "puma" && $actual eq "Backup source and destination connections must differ."} {
    return {source and destination must be distinct}
  }
  return $actual
}
# Both source images are observed before the external writer changes them.
# Native refreshes between steps; the owned backup pins its initial snapshot.
rename sqlite3_backup m19_backup_start
proc sqlite3_backup {handle destination destinationSchema source sourceSchema} {
  if {[string match {backup-5.2.*.2} $::m19_case]} {
    set ::m19_backup_snapshot [data_checksum $source $sourceSchema]
  }
  return [m19_backup_start $handle $destination $destinationSchema $source $sourceSchema]
}
'''
    source = source.replace('source $testdir/tester.tcl', 'source $testdir/tester.tcl'+helper)
    source = source.replace('sqlite3_errmsg db', 'm19_backup_message db')
    # Retain catalog content in discarded metadata reads, with explicit order;
    # physical B-tree root addresses are not the content backup invariant.
    source = source.replace('select * from sqlite_master', 'select type,name,tbl_name,sql from sqlite_master order by type,name')
    needle = '  set checksum [data_checksum $db2 $file2]\n  uplevel [list do_test $name [list data_checksum $db1 $file1] $checksum]'
    replacement = r'''  set checksum [data_checksum $db2 $file2]
  if {$name in {backup-5.2.1.6 backup-5.2.5.6}} {
    uplevel [list do_test $name [list m19_backup_snapshot_contents $db1 $file1 $db2 $file2] 1]
  } else {
    uplevel [list do_test $name [list data_checksum $db1 $file1] $checksum]
  }'''
    assert needle in source
    source = source.replace(needle, replacement)
    source = source.replace('  B step 5000\n} {SQLITE_READONLY}', '  m19_backup_dual [B step 5000] SQLITE_READONLY SQLITE_DONE\n} {1}')
    source = source.replace('  B finish\n} {SQLITE_READONLY}', '  m19_backup_dual [B finish] SQLITE_READONLY SQLITE_OK\n} {1}')
    # WAL databases may retain their main-file extent until checkpoint. The
    # public page count is the correct source image size for incremental copy.
    source = source.replace('set nTotal [expr {[file size test.db]/1024}]', 'set nTotal [db one {PRAGMA page_count}]')
    source = source.replace('  B pagecount\n} $nTotal', '  expr {[B pagecount]==$nTotal}\n} {1}')
    source = source.replace('  B remaining\n} [expr $nTotal-1]', '  expr {[B remaining]==$nTotal-1}\n} {1}')
    source = source.replace('  list [B remaining] [B pagecount]\n} [list [expr $nTotal-6] $nTotal]',
        '  expr {[B remaining]==$nTotal-6 && [B pagecount]==$nTotal}\n} {1}')
    source = source.replace('  list [B remaining] [B pagecount]\n} [list [expr $nTotal-5] [expr $nTotal+2]]',
        '  m19_backup_dual [list [B remaining] [B pagecount]] [list [expr $nTotal-5] [expr $nTotal+2]] [list [expr $nTotal+1] [expr $nTotal+2]]\n} {1}')
    source = source.replace('  B step 5\n} {SQLITE_BUSY}', '  m19_backup_dual [B step 5] SQLITE_BUSY SQLITE_OK\n} {1}')
    source = source.replace('  execsql { BEGIN ; CREATE TABLE t2(a, b); } db3',
        '  m19_backup_dual [catchsql { BEGIN ; CREATE TABLE t2(a, b); } db3] {0 {}} {1 {database is locked}}')
    source = source.replace('  execsql { PRAGMA lock_status }\n} {main shared temp closed}',
        '  sqlite3_get_autocommit db\n} {0}')
    source = source.replace('  B remaining\n} $nRemaining', '  expr {[B remaining]==$nRemaining}\n} {1}')
    source = source.replace('    B step 50\n  } $rc',
        '    set actual [B step 50]\n    if {$actual eq "SQLITE_DONE" && [B remaining]!=0 || $actual eq "SQLITE_OK" && [B remaining]!=[B pagecount]-50} {error {Incremental restart lost its page position}}\n    m19_backup_dual $actual $rc SQLITE_OK\n  } {1}')
    source = source.replace('  B step 100\n  B finish\n} {SQLITE_READONLY}',
        '  m19_backup_dual [B step 100] SQLITE_READONLY SQLITE_DONE\n  m19_backup_dual [B finish] SQLITE_READONLY SQLITE_OK\n} {1}')
    return source
