"""Complete crash6 page-size schedules, including every committed prefix."""
from sector_crash_schedule import PRELUDE

PATH = 'test/crash6.test'


def prelude():
    source = PRELUDE
    def replace(old, new):
        nonlocal source
        assert source.count(old) == 1, old
        source = source.replace(old, new)
    replace(r'''  if {![regexp {^crash2-([123])\.([0-9]+)(?:\.([0-9]+))?$} $case -> phase round stage]} {error {Unknown sector crash identity}}
  sqlite3 db test.db''', r'''  if {$case eq ""} {set case $::m19_geometry_group}
  if {![regexp {^crash6-([123])\.([0-9]+)\.(2|crash)$} $case -> phase round stage]} {error {Unknown geometry crash identity}}
  sqlite3 db test.db
  if {$phase==1} {db eval {PRAGMA page_size=4096;PRAGMA auto_vacuum=OFF}}''')
    replace('if {$phase>1 && [db eval {SELECT count(*) FROM abc}]!=32032} {error {Original 32032-row sector population changed}}',
        'if {$phase==3 && [db eval {SELECT count(*) FROM abc}]!=32000} {error {Original 32000-row geometry population changed}}')
    start = source.index('  set commit [string last')
    end = source.index('  for {set position', start)
    source = source[:start] + '''  set commits [regexp -indices -all -inline -nocase {\\mCOMMIT[ \\t\\r\\n]*;} $originalSql]
  if {$commits eq ""} {
    set originalSql "BEGIN; $originalSql; COMMIT;"
    set commits [regexp -indices -all -inline -nocase {\\mCOMMIT[ \\t\\r\\n]*;} $originalSql]
  }
  set first 1
''' + source[end:]
    start = source.index('    append body "\\n"')
    end = source.index('    set ret [m19_sector_original_crashsql', start)
    source = source[:start] + r'''    append body "\n" [list db eval "PRAGMA synchronous=$::env(M19_SCHEDULE_DURABILITY)"] "\n"
    append body [list set expectedFile $prospective] "\n"
    append body {set f [open $expectedFile {WRONLY CREAT EXCL}];close $f
}
    set offset 0
    foreach range $commits {
      lassign $range begin end
      append body [list db eval [string range $originalSql $offset $begin-1]] "\n"
      append body {set f [open $expectedFile a]
puts $f [m19_sector_image db]
close $f
}
      append body [list db eval [string range $originalSql $begin $end]] "\n"
      append body "db eval {PRAGMA wal_checkpoint(FULL)}\n"
      set offset [expr {$end+1}]
    }
    if {[string trim [string range $originalSql $offset end]] ne ""} {error {Unreviewed SQL after geometry COMMIT}}
    append body "db close\n"
''' + source[end:]
    replace('set candidate {}', 'set candidate {};set prefixes {}')
    replace('set f [open $prospective];set candidate [string trim [read $f]];close $f\n      if {![regexp {^[a-f0-9]{32}$} $candidate]} {error {Invalid prospective sector signature}}',
        '''set f [open $prospective];set contents [string trim [read $f]];close $f
      if {$contents ne ""} {set prefixes [split $contents "\\n"]}
      foreach digest $prefixes {if {![regexp {^[a-f0-9]{32}$} $digest]} {error {Invalid prospective geometry signature}}}
      if {[llength $prefixes]>[llength $commits]} {error {Extra geometry commit prefix}}
      set candidate [lindex $prefixes end]''')
    replace('($cut && $managed ne $old && $managed ne $candidate)',
        '($cut && $managed ne $old && $managed ni $prefixes)')
    replace('(!$cut && ($candidate eq "" || $managed ne $candidate))',
        '(!$cut && ([llength $prefixes]!=[llength $commits] || $managed ne $candidate))')
    replace('set file $options(-file);set sector $options(-blocksize);set seed $::m19_sector_seed;set originalDelay $options(-delay)',
        '''set file $options(-file);set sector $options(-blocksize);set seed $::m19_sector_seed;set originalDelay $options(-delay)
    set prefixJson [__m19_json one {SELECT json_array()}]
    foreach digest $prefixes {set prefixJson [__m19_json one {SELECT json_insert($prefixJson,'$[#]',$digest)}]}
    set pagesize [db eval {PRAGMA page_size}]''')
    replace("'seed',CAST($seed AS INTEGER),'cut'", "'pageSize',CAST($pagesize AS INTEGER),'prefixes',json($prefixJson),'seed',CAST($seed AS INTEGER),'cut'")
    replace('if {[db eval {SELECT count(*) FROM abc}]!=32032} {error {Sector population restore failed}}',
        'if {[db eval {SELECT count(*) FROM abc}]!=32000} {error {Geometry population restore failed}}')
    return source


def modern_source(source):
    marker = 'source $testdir/tester.tcl\n'
    assert source.count(marker) == 1
    source = source.replace(marker, marker + prelude())
    source = source.replace('test.db-journal', 'test.db-wal test.db-shm')
    source = source.replace('    PRAGMA page_size=2048;',
        '    PRAGMA page_size=2048;\n    PRAGMA journal_mode=WAL;')
    source = source.replace('    execsql BEGIN',
        '    execsql {PRAGMA journal_mode=WAL}\n    execsql BEGIN')
    source = source.replace('  crashsql -delay 2 -file test.db {',
        '  set ::m19_geometry_group crash6-1.$ii.crash\n  crashsql -delay 2 -file test.db {')
    source = source.replace('  crashsql -delay 1 -file test.db {',
        '  set ::m19_geometry_group crash6-2.$ii.crash\n  crashsql -delay 1 -file test.db {')
    assert source.count('    execsql COMMIT') == 1
    source = source.replace('    execsql COMMIT', '    execsql {COMMIT;PRAGMA wal_checkpoint(TRUNCATE)}')
    assert source.count('} {1 {child process exited abnormally}}') == 1
    source = source.replace('} {1 {child process exited abnormally}}', '} {1}')
    assert source.count('    signature\n  } $sig') == 1
    source = source.replace('    signature\n  } $sig', '    m19_sector_signature\n  } {1}')
    return source, (
        'Review the complete source and retain ten fresh 4096-byte-page/two-COMMIT rounds, ten '
        '2048-byte-page INSERT rounds, and all thirty 1024/2048/4096/8192-byte-page mutations. '
        'Every large round creates all original 32000 three-column rows and verifies the original '
        '>450 KiB main image after a real checkpoint. Preserve random-query consumption, ten-byte '
        'randstr INSERTs, DELETEs, requested crash delays and full native-original assertions. '
        'The WAL counterpart enumerates each actual main-file sync through terminal success, with '
        'a checkpoint after each original COMMIT under NORMAL/FULL. Record every complete prospective '
        'schema/row signature before its original COMMIT; independently recover a cold native copy '
        'and the managed image, accepting only the complete old image or an actually reached '
        'transaction prefix. Terminal completion requires all original COMMITs and the final prefix. '
        'Initial 4096-byte geometry is established before arming cuts, avoiding unsupported rollback '
        'header conversion. No geometry, population, SQL operation or original round is sampled.'), {}
