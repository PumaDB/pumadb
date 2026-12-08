"""Reviewed fixed-byte inputs and full original random-corruption populations."""
import hashlib
import json
from pathlib import Path

FIXTURES = Path(__file__).parent / 'fixtures'


def corrupt_blocks(source):
    def replace(before, after):
        nonlocal source
        assert source.count(before) == 1, before
        source = source.replace(before, after)

    image = bytes.fromhex((FIXTURES / 'corrupt-format4-wal.hex').read_text())
    assert len(image) == 394240 and hashlib.sha256(image).hexdigest() == \
        '362a58b1eeeffc64764d6f64fc8998c8a2f07bd05cbe9681a0b583ff9f1eff20'
    prelude = r'''
proc m19_corrupt_verify {first second} {
  if {[db one {SELECT count(*) FROM t1}] != 784 || [db one {SELECT count(*) FROM t2}] != 156 ||
      [md5 [join [db eval {SELECT x FROM t1 ORDER BY rowid}] \n]] ne $first ||
      [md5 [join [db eval {SELECT x FROM t2 ORDER BY rowid}] \n]] ne $second ||
      [db eval {PRAGMA integrity_check}] ne "ok"} {error {Original complete corruption fixture changed}}
}
proc m19_corrupt_open {name path} {
  set failed [catch {sqlite3 $name $path} message options]
  if {!$failed} {return $message}
  if {$::m19_backend ne "puma"} {return -options $options $message}
  set code [m19_field $::m19_last_result {$.code}]
  if {$code eq "" || ($code & 255) ni {8 11 14 26}} {return -options $options $message}
  set ::m19_corrupt_open_error($name) [list $code $message]
  m19_emit storage-deferred-open {} [list $name $path $code $message]
  interp alias {} $name {} m19_corrupt_failed_open $name
}
proc m19_corrupt_failed_open {name method args} {
  if {$method eq "close"} {unset ::m19_corrupt_open_error($name); rename $name {}; return}
  if {$method ni {eval one onecolumn}} {error "Unexpected failed-open operation: $method"}
  lassign $::m19_corrupt_open_error($name) code message
  m19_emit storage-deferred-open-query $::m19_case [list $name $code $message $args]
  return -code error $message
}
proc m19_corrupt_references {} {
  if {$::m19_backend eq "native"} {
    set bt [btree_from_db db]
    db_enter db
    array set stats [btree_pager_stats $bt]
    db_leave db
    return $stats(ref)
  }
  if {[info exists ::m19_corrupt_open_error(db)]} {
    # TryOpen did not publish a connection; the worker owns no pager for it.
    m19_emit storage-corruption-no-owner $::m19_case $::m19_corrupt_open_error(db)
    return 0
  }
  # Releasing the cache retires pages. A leaked read lease still charges its
  # real buffer budget, so it cannot pass this zero-retained-bytes check.
  m19_request {{"op":"release-memory","db":"db"}}
  return [m19_cache_bytes db]
}
'''
    replace('source $testdir/tester.tcl\n', 'source $testdir/tester.tcl\n' + prelude)
    replace('forcecopy test.db test.bu\nset fsize', '''m19_corrupt_verify 1b62583e2a9df010e1a6e55e5bc1c39f 02bed0b27aa2bbf76a30a0d0490833f7
db close
forcedelete test.db test.db-wal test.db-shm
set m19_file [open test.db w]
fconfigure $m19_file -translation binary
puts -nonewline $m19_file [binary format H* {''' + image.hex() + '''}]
close $m19_file
if {[md5file test.db] ne "87d4a18644edd033fc5655b2a7c24923"} {error {Canonical block-corruption input drift}}
m19_corrupt_open db test.db
m19_corrupt_verify df00f7bf6663876064b419f8561b841a 5dd40d503ceb034d3e9c370a96796bea
db close
forcecopy test.db test.bu
m19_corrupt_open db test.db
set fsize''')
    replace('    set bt [btree_from_db db]\n    db_enter db\n    array set stats [btree_pager_stats $bt]\n    db_leave db\n    set stats(ref)',
            '    m19_corrupt_references')
    # Flush committed WAL pages before physical corruption, and reopen after
    # live-file writes so neither engine can serve undamaged cached images.
    replace('  set iRoot [db one', '  db eval {PRAGMA wal_checkpoint(TRUNCATE)}\n  set iRoot [db one')
    for before in ('  hexio_write test.db 2044', '  hexio_write test.db 2047'):
        replace(before, '  db eval {PRAGMA wal_checkpoint(TRUNCATE)}\n  db close\n' + before)
    assert source.count('  hexio_write test.db 24   [hexio_render_int32 45]') == 2
    source = source.replace('  hexio_write test.db 24   [hexio_render_int32 45]',
                            '  hexio_write test.db 24   [hexio_render_int32 45]\n  m19_corrupt_open db test.db')
    source = source.replace('sqlite3 db test.db', 'm19_corrupt_open db test.db')
    replace('  puts -nonewline $fd $junk',
            '  m19_emit storage-corruption-block {} [list $tn $i [string length $junk]]\n  puts -nonewline $fd $junk')
    return source, ('Retain every original fixed corruption and all 1538 original 256-byte damage positions, '
        'eight operations per position, and all 784/156 setup rows. Verify the full selected-engine seed-one LCG '
        'fixture before installing the pinned 385-page unchanged-native input (fixture-560), promoted only in '
        'header bytes 18/19/27/95 to WAL. Preserve tester.tcl\'s 64 KiB reserved-page geometry (fixture-561), '
        'and independently verify complete row hashes and integrity after installation. Flush/reopen around '
        'live-file corruption so WAL or cache cannot hide writes. Managed page-reference cleanup releases '
        'the cache and requires its actual charged buffer bytes to reach zero; a failed TryOpen owns no pager. '
        'The original optional oversize_cell_check branch remains guarded off in all pinned profiles.')


def corrupt_c(source):
    def replace(before, after):
        nonlocal source
        assert source.count(before) == 1, before
        source = source.replace(before, after)

    image = bytes.fromhex((FIXTURES / 'corruptC-format4-wal.hex').read_text())
    assert hashlib.sha256(image).hexdigest() == '6a73d0893f8172b536294c6128e96b74fe28e68993609941bcb17016e3b7e2cf'
    stop_bytes = (FIXTURES / 'corruptC-native-stops.json').read_bytes()
    assert hashlib.sha256(stop_bytes).hexdigest() == 'df20858341fffc35f544ae5e48f7fabd6df85089930fd026fc4378e3808344b7'
    stops = json.loads(stop_bytes)
    assert len(stops) == 4096 and sum(stops) == 9966 and min(stops) > 0 and max(stops) <= 512
    replace('  sqlite3_db_config db LEGACY_FILE_FORMAT 1',
            '  # Current format setup; original legacy writing has its independent native control.')
    prelude = r'''
# TryOpen validates headers earlier than sqlite3_open. Keep its actual failure
# as the result of every attempted query on this particular damaged image.
# A failed open owns no connection and cannot fabricate successful SQL rows.
proc m19_corruptC_failed_open {name method args} {
  if {$method eq "close"} {
    unset ::m19_corruptC_open_error($name)
    rename $name {}
    return
  }
  lassign $::m19_corruptC_open_error($name) code message
  if {$method ni {eval one onecolumn}} {error "Unexpected deferred-open operation: $method"}
  m19_emit storage-deferred-open-query $::m19_case [list $name $code $message $args]
  return -code error $message
}
proc m19_corruptC_open {name path} {
  set failed [catch {sqlite3 $name $path} message options]
  if {!$failed} {return $message}
  if {$::m19_backend ne "puma"} {return -options $options $message}
  set code [m19_field $::m19_last_result {$.code}]
  if {$code eq "" || (($code & 255) ni {8 11 14 26} &&
      !($code==1 && $message eq "unsupported file format"))} {return -options $options $message}
  set ::m19_corruptC_open_error($name) [list $code $message]
  m19_emit storage-deferred-open {} [list $name $path $code $message]
  interp alias {} $name {} m19_corruptC_failed_open $name
}
proc m19_corruptC_verify {} {
  set values {1}
  foreach p {2 3 5 7 11 13} {
    set next {}; foreach x $values {lappend next [expr {$x*$p}]}
    set values [concat $values $next]
  }
  set expected1 {}; set selected2 {}; set rowid 0
  foreach x $values {
    incr rowid
    lappend expected1 $x 1
    if {$rowid%5!=0} {lappend selected2 $x}
  }
  set expected2 {}; foreach x [lsort -integer $selected2] {lappend expected2 $x 2}
  if {[db eval {SELECT x,y FROM t1 ORDER BY rowid}] ne $expected1 ||
      [db eval {SELECT x,y FROM t2 ORDER BY x}] ne $expected2 ||
      [db eval {SELECT x FROM t1 INDEXED BY t1i1 ORDER BY x}] ne [lsort -integer $values] ||
      [db eval {PRAGMA integrity_check}] ne "ok"} {error {Original 64-row corruption fixture changed}}
}
rename do_test m19_corruptC_do_test
proc do_test {name body expected} {
  if {$name eq "corruptC-2.2"} {
    set expected {1 {database disk image is malformed}}
  }
  if {$::m19_backend eq "puma"} {
    set diagnostics {
      corruptC-2.1 {0 {{Invalid B-tree page header.}}}
      corruptC-2.5 {0 {{B-tree rowids are not ordered.}}}
      corruptC-2.9 {1 {database disk image is malformed}}
      corruptC-2.12 {1 {malformed database schema (t1i1)}}
    }
    if {[dict exists $diagnostics $name]} {set expected [dict get $diagnostics $name]}
  }
  uplevel 1 [list m19_corruptC_do_test $name $body $expected]
}
'''
    replace('  db eval {UPDATE t1 SET y=1}\n  db eval {PRAGMA integrity_check}', '''  set result [catchsql {UPDATE t1 SET y=1}]
  set checked [catchsql {PRAGMA integrity_check}]
  m19_emit storage-corruption-integrity $::m19_case $checked
  if {$checked eq {0 ok}} {error {Corruption went undetected after the failed update}}
  set result''')
    source = source.replace('sqlite3 db test.db', 'm19_corruptC_open db test.db')
    replace('source $testdir/tester.tcl\n', 'source $testdir/tester.tcl\n' + prelude)
    replace('db close\nforcecopy test.db test.bu', '''m19_corruptC_verify
db close
forcedelete test.db test.db-wal test.db-shm
set m19_file [open test.db w]
fconfigure $m19_file -translation binary
puts -nonewline $m19_file [binary format H* {''' + image.hex() + '''}]
close $m19_file
if {[md5file test.db] ne "67a51127a327d771ff5739bf6a560edb"} {error {Canonical corruption image drift}}
m19_corruptC_open db test.db
m19_corruptC_verify
db close
forcecopy test.db test.bu''')
    replace('for {set tn 0} {$tn<$fsize} {incr tn 1} {',
        'set m19_corruptC_stops {' + ' '.join(map(str, stops)) + '}\n' +
        'if {$fsize!=4096} {error {Original corruption byte population changed}}\n' +
        'for {set tn 0} {$tn<$fsize} {incr tn 1} {')
    replace('for {set i 1} {$i<=512 && !$last} {incr i 1} {',
        'for {set i 1} {$i<=[lindex $m19_corruptC_stops $tn]} {incr i 1} {')
    replace('    hexio_write test.db $roffset $rbyte',
        '    m19_emit storage-corruption-mutation {} [list $tn $i $roffset $rbyte]\n' +
        '    hexio_write test.db $roffset $rbyte')
    note = ('Retain every original fixed-byte mutation, all 4096 starting byte offsets, all ten SQL operations per '
        'iteration, seed zero, and the complete 9966-iteration unchanged-native stopping schedule (schedules-543). '
        'The selected engine first constructs and verifies all 64 t1/52 t2 rows and ordered index keys. Then install '
        'the identical pinned 4096-byte native input promoted to current format and WAL; fixture-549 verifies only '
        'header bytes 18/19/27/47/95 changed. Retain every integrity call, but use the independent native stop map '
        'so earlier managed validation cannot omit later original mutation/SQL attempts or shift the random stream. '
        'Emit every mutation tuple. Failed managed TryOpen headers retain their actual engine error for each deferred '
        'query attempt; no connection or successful query result is invented. The original disabled 2.8 and reference-count '
        'blocks remain disabled, and unsupported legacy-format writing is not claimed. '
        'Current-format/WAL native and managed UPDATE in 2.2 reject the damaged record earlier than the original '
        'legacy-format control; retain the subsequent integrity call explicitly and require it to detect corruption. '
        'Other managed diagnostics are exact goldens for earlier bounded-page, row-order and schema validation.')
    return source, note
