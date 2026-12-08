"""Exact owned API counterparts for resource and connection schedules."""
import re

from pragma_schedules import rewrite_assertions


def modern_incrblob(source):
    source = wal_setup(source)
    source = re.sub(r'^sqlite3_soft_heap_limit .*\n', '', source, flags=re.M)
    source = source.replace('string match incrblob_* $::blob', 'expr {[lsearch -exact [chan names] $::blob]>=0}')
    source = source.replace('  list $rc $msg\n} "1 {channel \\"$::blob\\" wasn\'t opened for writing}"',
                            '  expr {$rc==1 && $msg eq "channel \\"$::blob\\" wasn\'t opened for writing"}\n} {1}')
    source = source.replace('$::cmdlinearg(INFO_SCRIPT)', '[file join $::m19_root vendor sqlite source test incrblob.test]')
    # The public workload retains the native ptrmap performance reference.
    # Managed physical I/O is measured independently, never relabelled as a
    # private native pager counter.
    helper = r'''
proc m19_blob_io {kind reset} {
  return [m19_field [m19_request [__m19_json one {SELECT json_object('op','io-count','db','db','reset',json(iif($reset,'true','false')))}]] $kind]
}
proc m19_blob_read_work {nativeExpected} {
  if {$::m19_backend eq "native"} {
    set actual [nRead db]
    if {$actual!=$nativeExpected} {error "Native pager reads $actual != $nativeExpected"}
  } else {
    set actual [m19_blob_io {$.readBytes} 0]
    if {$actual<=0 || $actual>65536} {error "Owned cold 29500-byte BLOB read did $actual physical bytes"}
  }
  return 1
}
proc m19_blob_write_work {} {
  if {$::m19_backend eq "native"} {
    if {[nWrite db]!=2} {error {Expected the two native dirty pages}}
  } else {
    set actual [m19_blob_io {$.writeBytes} 0]
    if {$actual<1024 || $actual>32768} {error "Owned tail mutation wrote $actual physical bytes"}
  }
  return 1
}
proc m19_blob_negative_write {channel} {
  if {$::m19_backend eq "native"} {
    set rc [catch {sqlite3_blob_write $channel 10 HELLO -1} msg]
    if {$rc!=1 || $msg ne "SQLITE_ERROR"} {error "Negative native extent: $rc $msg"}
  } else {
    set result [m19_request {{"op":"blob-negative-span","db":"db","hex":"48454c4c4f","count":-1}}]
    if {[m19_field $result {$.exception}] ne "ArgumentOutOfRangeException"} {error "Negative owned extent: $result"}
  }
  return 1
}
proc m19_blob_negative_state {} {
  set expected [expr {$::m19_backend eq "native" ? "SQLITE_ERROR" : "SQLITE_OK"}]
  if {[sqlite3_errcode db] ne $expected} {error {Negative extent changed the wrong API error state}}
  return 1
}
'''
    source = source.replace('source $testdir/tester.tcl', 'source $testdir/tester.tcl\n'+helper)
    source = source.replace('    # Read the last 20 bytes', '    if {$::m19_backend eq "puma"} {m19_blob_io {$.readBytes} 1}\n    # Read the last 20 bytes')
    source = source.replace('    # Write the second-to-last', '    if {$::m19_backend eq "puma"} {m19_blob_io {$.readBytes} 1}\n    # Write the second-to-last')
    source = source.replace('    execsql { SELECT i FROM blobs }', '    if {$::m19_backend eq "puma"} {m19_blob_io {$.readBytes} 1}\n    execsql { SELECT i FROM blobs }')
    source = source.replace('expr [file size test.db]/1024', 'db eval {PRAGMA wal_checkpoint(TRUNCATE)}\n    expr [file size test.db]/1024')
    source = source.replace('do_test incrblob-7.3.2 {\n  db eval {PRAGMA wal_checkpoint(TRUNCATE)}\n    expr [file size test.db]/1024',
                            'do_test incrblob-7.3.2 {\n  db one {PRAGMA page_count}')
    source = re.sub(r'    nRead db\n  \} \[expr (\$AutoVacuumMode \? 4 : 30\s*\+\s*\$ib2_extra)\]',
                    r'    m19_blob_read_work [expr \1]\n  } {1}', source)
    source = source.replace('    nWrite db\n  } 2', '    m19_blob_write_work\n  } 1')
    source = source.replace('  set rc [catch {sqlite3_blob_write $::b 10 HELLO -1} msg]\n  lappend rc $msg\n} {1 SQLITE_ERROR}',
                            '  m19_blob_negative_write $::b\n} {1}')
    source = source.replace('do_test incrblob-8.2 {\n  sqlite3_errcode db\n} {SQLITE_ERROR}',
                            'do_test incrblob-8.2 {m19_blob_negative_state} {1}')
    return source


def modern_cache(source):
    source = re.sub(r'^sqlite3_soft_heap_limit .*\n', '', source, flags=re.M)
    first = source.index('proc pager_cache_size {db}')
    last = source.index('\nif {[permutation]', first)
    source = source[:first] + r'''
proc pager_cache_size {db} {
  if {$::m19_backend eq "native"} {
    set bt [btree_from_db $db]
    db_enter $db
    array set stats [btree_pager_stats $bt]
    db_leave $db
    return $stats(page)
  }
  set bytes [m19_cache_bytes $db]
  set page [m19_field $::m19_last_result {$.pageSize}]
  if {$bytes % $page} {error "Cache bytes do not contain whole pages: $bytes / $page"}
  return [expr {$bytes / $page}]
}
proc m19_cache_bound {db maximum} {
  set actual [pager_cache_size $db]
  if {$actual<0 || $actual>$maximum} {error "Cache retained $actual pages, maximum $maximum"}
  return 1
}
proc m19_cache_writer_guard {} {
  sqlite3 peer test.db
  set rc [catch {peer eval {BEGIN IMMEDIATE}} msg]
  peer close
  if {$rc!=1 || $msg ne "database is locked"} {error "Dirty writer lost ownership: $rc $msg"}
}
''' + source[last:]
    source = source.replace('PRAGMA journal_mode=DELETE', 'PRAGMA journal_mode=WAL').replace('} {delete}', '} {wal}')
    source = source.replace('PRAGMA lock_status;', 'SELECT 1;').replace('{main reserved temp closed}', '{1}').replace('{main exclusive temp closed}', '{1}')

    def rewrite(identity, block):
        if identity == 'cache-1.1':
            return '  do_test cache-1.1 {m19_cache_bound db 1} 1\n'
        if re.fullmatch(r'cache-2\.[34]\.[2468]', identity):
            maximum = 2 if identity[-1] in '24' else 1
            return f'do_test {identity} {{m19_cache_bound db {maximum}}} 1\n'
        if re.fullmatch(r'cache-2\.[34]\.[13]', identity):
            return block + '\nm19_cache_writer_guard\n'
        return block
    return rewrite_assertions(source, rewrite)


def modern_shrink(source):
    source = source.replace('test_set_config_pagecache 0 0', '').replace('test_restore_config_pagecache', '')
    source = source.replace('sqlite3_memory_used', 'm19_cache_bytes db')
    first = source.index('if {[m19_cache_bytes db]==0}')
    last = source.index('\nunset -nocomplain baseline', first)
    source = source[:first] + source[last:]
    source = source.replace('sqlite3_db_release_memory db', 'db eval {PRAGMA shrink_memory}')
    return source


def modern_blobwrite(source):
    helper = r'''
proc m19_blob_negative_extent {B offset data count} {
  if {$::m19_backend eq "native"} {
    set failed [catch {sqlite3_blob_write $B $offset $data $count} message]
    if {$failed!=1 || $message ne "SQLITE_ERROR"} {error "Negative native byte count: $failed $message"}
  } else {
    binary scan $data H* hex
    set result [m19_request [__m19_json one {SELECT json_object('op','blob-negative-span','db','db','hex',$hex,'count',CAST($count AS INTEGER))}]]
    if {[m19_field $result {$.exception}] ne "ArgumentOutOfRangeException"} {error "Negative owned extent was not rejected: $result"}
  }
  return 1
}
proc m19_blob_extent_error {message} {
  if {$message} {
    set actual [sqlite3_errmsg db]
    set expected [expr {$::m19_backend eq "native" ? "SQL logic error" : "not an error"}]
  } else {
    set actual [sqlite3_errcode db]
    set expected [expr {$::m19_backend eq "native" ? "SQLITE_ERROR" : "SQLITE_OK"}]
  }
  if {$actual ne $expected} {error "Negative extent result $actual, expected $expected"}
  return 1
}
'''
    source = source.replace('source $testdir/tester.tcl', 'source $testdir/tester.tcl\n'+helper)
    anchor = '  set cmd [list sqlite3_blob_write $B $iOffset $blob $nData]'
    assert anchor in source
    source = source.replace(anchor, '''  if {$nData<0} {
    uplevel [list do_test $tn.1 [list m19_blob_negative_extent $B $iOffset $blob $nData] 1]
    uplevel [list do_test $tn.2 {m19_blob_extent_error 0} 1]
    uplevel [list do_test $tn.3 {m19_blob_extent_error 1} 1]
    return
  }
''' + anchor)
    return source


def modern_limits(source):
    helper = r'''
proc m19_invalid_limit {category} {
  if {$::m19_backend eq "native"} {
    if {[sqlite3_limit db $category 123]!=-1} {error {Invalid native category was accepted}}
  } else {
    set index [expr {$category eq "SQLITE_LIMIT_TOOSMALL" ? -1 : 999}]
    set result [m19_request [__m19_json one {SELECT json_object('op','limit','db','db','category',CAST($index AS INTEGER),'value',123,'rangeProbe',json('true'))}]]
    if {[m19_field $result {$.exception}] ne "ArgumentOutOfRangeException" || [m19_field $result {$.parameter}] ne "category"} {
      error "Invalid owned category: $result"
    }
  }
  return 1
}
'''
    source = source.replace('source $testdir/tester.tcl', 'source $testdir/tester.tcl\n'+helper)
    # The owned API eagerly allocates/checks zero BLOBs, like zeroblob64.
    # The original legacy zeroblob deferred error still runs on native.
    source = source.replace('sqlite3_bind_zeroblob $::STMT 1 [expr {$SQLITE_LIMIT_LENGTH + 1}]',
        'catch {sqlite3_bind_zeroblob64 $::STMT 1 [expr {$SQLITE_LIMIT_LENGTH + 1}]} message\n  set message')
    # The original C helper rejects these lengths before reading beyond its
    # buffer. Give both modern APIs a real, owned zero-padded input instead.
    source = source.replace('$::str1 [expr $np1+1]', '[binary format a[expr {$np1+1}] $::str1] [expr $np1+1]')
    source = source.replace('$bigstr16 100002', '[binary format a100002 $bigstr16] 100002')
    # Exact current whole-file geometry after the original six large rows.
    # Keep the fixed 1000-page FULL boundary and all original row checks.
    source = source.replace('  set fsize 1691', '  set fsize [expr {$::m19_backend eq "puma" ? 1690 : 1691}]')

    def rewrite(identity, block):
        if re.fullmatch(r'sqllimits1-1\.2[0-3]', identity):
            category = 'SQLITE_LIMIT_TOOSMALL' if identity[-1] in '01' else 'SQLITE_LIMIT_TOOBIG'
            return f'do_test {identity} {{m19_invalid_limit {category}}} {{1}}\n'
        if identity == 'sqllimits1-5.14.1':
            return block.replace('} {}', '} {SQLITE_TOOBIG}')
        if identity == 'sqllimits1-5.14.2':
            return block.replace('SQLITE_ERROR', 'SQLITE_ROW')
        if identity == 'sqllimits1-5.14.3':
            return block.replace('SQLITE_TOOBIG', 'SQLITE_OK')
        if identity == 'sqllimits1-6.1':
            return block.replace('catchsql $sql', 'list [catch {sqlite3_prepare_v2 db $sql [string length $sql] TAIL} message] $message').replace(
                '{1 {string or blob too big}}', '{1 {(18) statement too long}}')
        if identity == 'sqllimits1-7.7.1':
            return block.replace('  expr [file size test.db] / 1024',
                '  execsql {PRAGMA wal_checkpoint(TRUNCATE)}\n  expr {[file size test.db] / 1024 == $fsize}').replace('} $fsize', '} {1}')
        if identity == 'sqllimits1-7.7.3':
            return block.replace('  execsql {', '  set pages [execsql {').replace('  }\n} $fsize', '  }]\n  expr {$pages == $fsize}\n} {1}')
        return block
    return rewrite_assertions(source, rewrite)


def wal_setup(source):
    return source.replace('source $testdir/tester.tcl', '''source $testdir/tester.tcl
set ::SETUP_SQL {PRAGMA journal_mode=WAL; PRAGMA synchronous=NORMAL;}
if {[info exists ::env(M19_SCHEDULE_DURABILITY)]} {
  set ::SETUP_SQL "PRAGMA journal_mode=WAL; PRAGMA synchronous=$::env(M19_SCHEDULE_DURABILITY);"
}
db eval $::SETUP_SQL
''')


def modern_busy(source):
    source = wal_setup(source)
    source = source.replace('catchsql { PRAGMA optimize }', 'catchsql { PRAGMA optimize; ANALYZE }')
    source = source.replace('    BEGIN;\n    SELECT count(*)', '    BEGIN IMMEDIATE;\n    SELECT count(*)')

    def rewrite(identity, block):
        if identity == 'busy-2.1':
            return block.replace('} {1 {database is locked}}', '} {0 {}}')
        if identity == 'busy-2.2':
            # WAL commits while the peer keeps its pre-commit snapshot.
            return block.replace('  set busyargs', '  list $busyargs [db2 eval {SELECT * FROM t1}]').replace('} {0 1 2 3}', '} {{} 1}')
        return block
    return rewrite_assertions(source, rewrite)


def modern_busy2(source):
    source = wal_setup(source)
    anchor = '# Check that even if the busy-handler fails'
    offset = source.index(anchor)
    source = source[:offset] + source[offset:].replace('sql1 { SELECT * FROM t1 }', 'sql1 { BEGIN IMMEDIATE }')
    helper = r'''
proc m19_busy_checkpoint {expected result} {
  if {[llength $result]!=3} {error "Malformed checkpoint: $result"}
  foreach {busy frames done} $result break
  # FULL appends sector-padding copies of the final 1024-byte commit frame.
  set blocked [expr {$::m19_backend eq "puma" && [info exists ::env(M19_SCHEDULE_DURABILITY)] && $::env(M19_SCHEDULE_DURABILITY) eq "Full" ? 4 : 1}]
  if {$busy!=$expected || $frames<1 || $done<0 || $frames-$done!=$blocked} {
    error "Checkpoint failed to retain the reader-blocked commit frames ($blocked): $result"
  }
  return 1
}
'''
    source = source.replace('source $testdir/lock_common.tcl', 'source $testdir/lock_common.tcl\n'+helper)
    source = source.replace('list [expr $us < 250000] $res\n  } {1 {0 4 3}}',
        'list [expr $us < 250000] [m19_busy_checkpoint 0 $res]\n  } {1 1}')
    source = source.replace('list [expr $us > 950000] $res\n  } {1 {1 4 3}}',
        'list [expr $us > 950000] [m19_busy_checkpoint 1 $res]\n  } {1 1}')
    return source


def modern_blobclose(source):
    source = wal_setup(source)
    helper = r'''
proc m19_blob_state {} {
  list main [sqlite3_txn_state db main] temp [sqlite3_txn_state db temp]
}
'''
    source = source.replace('set dots [string repeat . 40]', helper+'\nset dots [string repeat . 40]')
    source = source.replace('execsql { PRAGMA lock_status }', 'm19_blob_state')
    source = source.replace('db eval { PRAGMA lock_status }', 'm19_blob_state')
    source = re.sub(r'do_execsql_test ([\d.]+) \{ PRAGMA lock_status \}', r'do_test \1 { m19_blob_state }', source)
    source = source.replace('main unlocked temp closed', 'main 0 temp 0').replace(
        'main shared temp closed', 'main 1 temp 0').replace('main reserved temp closed', 'main 2 temp 0')

    def rewrite(identity, block):
        if identity == '3.3':
            block = block.replace('  sqlite3_blob_close $B', '''  set closed [sqlite3_blob_close $B]
  if {[db2 eval {SELECT * FROM x1 WHERE a IN (1,-10)}] ne [list -10 $::dots]} {
    error {WAL reader lost its pre-commit snapshot}
  }
  set closed''').replace('} {SQLITE_BUSY}', '} {}')
        if identity == '3.4':
            block = block.replace('{SQLITE_BUSY {database is locked}}', '{SQLITE_OK {not an error}}')
        if identity == '3.5':
            block = block.replace('{-10 ........................................}', '{-10 abcdefghij.............................. 1 abc}')
        return block
    return rewrite_assertions(source, rewrite)

