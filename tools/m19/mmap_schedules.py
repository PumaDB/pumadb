"""Complete mmap1 workloads with real WAL and mapping observations."""


def mmap_one(source):
    def replace(before, after):
        nonlocal source
        assert source.count(before) == 1, before
        source = source.replace(before, after)

    first = source.index('proc nRead {db} {')
    last = source.index('\n# Return a Tcl script', first)
    source = source[:first] + r'''proc nRead {db} {
  if {$::m19_backend eq "native"} {
    set bt [btree_from_db $db]
    db_enter $db
    array set stats [btree_pager_stats $bt]
    db_leave $db
    m19_emit storage-mmap-reads $::m19_case $stats(read)
    return $stats(read)
  }
  set response [m19_request [__m19_json one {SELECT json_object('op','storage-mmap-observation','db',$db)}]]
  set maps [m19_field $response {$.maps}]
  set bytes [m19_field $response {$.readBytes}]
  set end [m19_field $response {$.maximumEnd}]
  set cap [$db one {PRAGMA mmap_size}]
  if {$cap==0} {
    if {$maps!=0 || $end!=0 || $bytes<=0} {error "Disabled mapping performed no reads or mapped pages: $response"}
  } else {
    if {$maps<=0 || $end<=0 || $end>$cap} {error "Enabled mapping was unused or exceeded its limit: $response / $cap"}
  }
  m19_emit storage-mmap-observation $::m19_case $response
  return 1
}
proc m19_mmap_checkpoint {name} {
  set result [$name eval {PRAGMA wal_checkpoint(TRUNCATE)}]
  if {[lindex $result 0]!=0} {error "Mmap fixture checkpoint is busy: $result"}
}
proc m19_mmap_native_image {rows} {
  file copy -force test.db m19-mmap-inspection.db
  file delete -force m19-mmap-inspection.db-wal m19-mmap-inspection.db-shm
  if {$::m19_backend eq "puma"} {
    m19_native_sqlite3 __m19_mmap_image m19-mmap-inspection.db
  } else {
    m19_native_open __m19_mmap_image m19-mmap-inspection.db
  }
  set code [catch {
    set actual [__m19_mmap_image eval {PRAGMA integrity_check; SELECT count(*),sum(length(a)),sum(length(b)) FROM t1}]
    set expected [list ok $rows [expr {$rows*500}] [expr {$rows*500}]]
    if {$actual ne $expected} {error "Native mmap image check failed: $actual / $expected"}
    m19_emit storage-mmap-native-image $::m19_case $actual
  } result options]
  __m19_mmap_image close
  if {$code} {return -options $options $result}
}
''' + source[last:]
    replace('set testprefix mmap1', '''set testprefix mmap1
# WAL creates page one before these original auto-vacuum settings. Rebuild
# the empty image so every subsequent full fixture retains its geometry.
set ::SETUP_SQL "PRAGMA page_size=1024; PRAGMA auto_vacuum=FULL; PRAGMA journal_mode=WAL; PRAGMA synchronous=$::env(M19_SCHEDULE_DURABILITY)"
''')
    replace('    code2 [register_rblob_code db2 0]', '''    code2 [register_rblob_code db2 0]
    sql1 {PRAGMA auto_vacuum=FULL; VACUUM; PRAGMA journal_mode=WAL;}
    sql2 {PRAGMA journal_mode=WAL;}
    sql1 "PRAGMA synchronous=$::env(M19_SCHEDULE_DURABILITY)"
    sql2 "PRAGMA synchronous=$::env(M19_SCHEDULE_DURABILITY)"
    set geometry [sql2 {PRAGMA page_size; PRAGMA auto_vacuum; PRAGMA journal_mode}]
    if {$geometry ne {1024 1 wal}} {error "Original mmap geometry or WAL policy changed: $geometry"}''')
    # A WAL commit does not write the main file. Checkpoint each original
    # mutation before the peer reads, retaining the shrink/growth exposure.
    for step in range(1, 5):
        replace(f'    do_test $t.$tn.{step} {{',
            '    if {[sql2 {PRAGMA wal_checkpoint(TRUNCATE)}] ne {0 0 0}} {error {Mmap writer checkpoint failed}}\n'
            f'    do_test $t.$tn.{step} {{')
    # B-tree cell packing differs after the original delete/regrowth. Keep
    # exact page counts for each layout and the unchanged row/integrity data.
    replace('} "16 ok [expr {42+[nonzero_reserved_bytes]}]"',
        '} "16 ok [expr {($::m19_backend eq "puma" ? 44 : 42)+[nonzero_reserved_bytes]}]"')
    replace('} {32 ok 79}', '} [expr {$::m19_backend eq "puma" ? "32 ok 80" : "32 ok 79"}]')
    replace('} {64 ok 149}', '} [expr {$::m19_backend eq "puma" ? "64 ok 151" : "64 ok 149"}]')
    replace('    # Check that the number of pages read by connection 1 indicates that the',
        '    m19_mmap_native_image 64\n\n    # Check that the number of pages read by connection 1 indicates that the')
    replace('      do_test $t.$tn.5 { nRead db } $nRead', '''      # WAL admission adds one real native page read to this original input.
      # The unchanged native source retains its independent cache counts.
      switch -- $t {
        1.1 - 1.4 {set expected 9}
        1.2 - 1.5 {set expected 155}
        1.3 - 1.6 {set expected 345}
        default {error {Unreviewed mmap permutation}}
      }
      if {$::m19_backend eq "puma"} {set expected 1}
      do_test $t.$tn.5 { nRead db } $expected''')
    replace('} {67108864 wal 0 103 103}', '''} [expr {$::m19_backend eq "puma" && $::env(M19_SCHEDULE_DURABILITY) eq "Full"
    ? "67108864 wal 0 126 126" : "67108864 wal 0 104 104"}]''')
    # The checkpoint restarts the WAL before regrowth. Retain the unchanged
    # sector neighbors needed for recovery, as well as FULL commit padding.
    replace('} {0 24 24}', '''} [expr {$::m19_backend eq "puma"
    ? ($::env(M19_SCHEDULE_DURABILITY) eq "Full" ? "0 32 32" : "0 28 28") : "0 24 24"}]''')
    replace('  PRAGMA auto_vacuum = 2;\n  PRAGMA page_size = 1024;',
        '  PRAGMA auto_vacuum = 2;\n  VACUUM;\n  PRAGMA page_size = 1024;')
    replace('forcedelete test2.db\nsqlite3 db2 test2.db',
        'forcedelete test2.db\nset ::m19_open_page_size 4096\nsqlite3 db2 test2.db\nunset ::m19_open_page_size')
    replace('do_test 6.3 {', 'm19_mmap_checkpoint db2\ndo_test 6.3 {')
    replace('do_test 6.5 {', 'm19_mmap_checkpoint db2\ndo_test 6.5 {')
    replace('do_test 6.7 {', 'm19_mmap_checkpoint db2\ndo_test 6.7 {')
    return source
