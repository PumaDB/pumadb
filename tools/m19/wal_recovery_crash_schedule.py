"""Every original walcrash round with complete committed-prefix recovery."""
from geometry_crash_schedule import prelude as geometry_prelude

PATH='test/walcrash.test'


def prelude():
    source=geometry_prelude()
    def replace(old,new):
        nonlocal source
        assert source.count(old)==1,old
        source=source.replace(old,new)
    first=source.index('proc m19_sector_image');last=source.index('proc m19_sector_restore',first)
    source=source[:first]+r'''proc m19_sector_image {name} {
  set schema [$name eval {SELECT type,name,tbl_name,rootpage,sql FROM sqlite_schema ORDER BY name}]
  set data {}
  if {[$name eval {SELECT count(*) FROM sqlite_schema WHERE name='t1'}]} {
    set columns {}
    foreach {cid column type null default pk} [$name eval {PRAGMA table_info(t1)}] {lappend columns "hex($column)"}
    set data [$name eval "SELECT count(*),md5sum([join $columns ,]) FROM t1"]
  }
  return [md5 [list $schema $data]]
}
''' + source[last:]
    replace('array set options {-delay 1 -blocksize 4096}', 'array set options {-delay 1 -blocksize 4096 -seed 0}')
    replace('{-blocksize -delay -file}', '{-blocksize -delay -file -seed}')
    first=source.index('  if {$case eq ""}');last=source.index('  set old ',first)
    source=source[:first]+r'''  if {![regexp {^walcrash-([124567])\.([0-9]+)\.([14])$} $case -> phase round stage]} {error {Unknown WAL recovery identity}}
  set pagesize [expr {$phase==7 ? [lindex {512 1024 2048 4096 8192 16384} [expr {$round%6}]] : 1024}]
  sqlite3 db test.db
  db eval "PRAGMA page_size=$pagesize;PRAGMA journal_mode=WAL;PRAGMA synchronous=$::env(M19_SCHEDULE_DURABILITY)"
''' +source[last:]
    replace('  if {$phase==3 && [db eval {SELECT count(*) FROM abc}]!=32000} {error {Original 32000-row geometry population changed}}\n','')
    first=source.index('  set commits ');last=source.index('  set first ',first)
    source=source[:first]+r'''  # These reviewed SQL payloads contain no quoted semicolons. Preserve
  # every statement and transaction, removing only explanatory SQL comments.
  regsub -all {/\*[^*]*\*/} $originalSql {} originalSql
  set statements {};set transaction 0;set commits {}
  foreach statement [split $originalSql {;}] {
    set statement [string trim $statement]
    if {$statement eq ""} continue
    if {[regexp -nocase {^BEGIN$} $statement]} {
      if {$transaction} {error {Nested WAL crash transaction}}
      set transaction 1;lappend statements [list sql $statement]
    } elseif {[regexp -nocase {^COMMIT$} $statement]} {
      if {!$transaction} {error {WAL crash COMMIT without BEGIN}}
      set transaction 0;lappend statements [list commit $statement];lappend commits 1
    } elseif {[regexp -nocase {^PRAGMA } $statement]} {
      lappend statements [list sql $statement]
    } elseif {[regexp -nocase {^(INSERT|CREATE) } $statement]} {
      if {!$transaction} {lappend statements [list sql BEGIN]}
      lappend statements [list sql $statement]
      if {!$transaction} {lappend statements [list commit COMMIT];lappend commits 1}
    } else {error "Unreviewed WAL crash statement: $statement"}
  }
  if {$transaction} {error {Unclosed original transaction}}
''' +source[last:]
    replace('set ::m19_sector_seed [expr {[incr ::m19_sector_serial]*1009}]',
        'incr ::m19_sector_serial\n    set ::m19_sector_seed $options(-seed)')
    first=source.index('    set offset 0');last=source.index('    append body "db close',first)
    source=source[:first]+r'''    foreach item $statements {
      lassign $item kind statement
      if {$kind eq "commit"} {
        append body {set f [open $expectedFile a]
puts $f [m19_sector_image db]
close $f
}
      }
      append body [list db eval $statement] "\n"
    }
    # Include actual deferred NORMAL WAL/main synchronization after the
    # original program. Original explicit checkpoint positions also remain.
    append body "db eval {PRAGMA wal_checkpoint(FULL)}\n"
''' +source[last:]
    replace('m19_sector_original_crashsql -blocksize', 'm19_sector_original_crashsql -seed $options(-seed) -blocksize')
    replace("'pageSize',CAST($pagesize AS INTEGER),'prefixes'", "'pageSize',CAST($pagesize AS INTEGER),'commitCount',CAST([llength $commits] AS INTEGER),'prefixes'")
    # Tcl bracket substitution does not occur inside the SQL brace; bind the
    # actual program count explicitly through the native JSON helper.
    replace('set pagesize [db eval {PRAGMA page_size}]', 'set pagesize [db eval {PRAGMA page_size}];set commitCount [llength $commits]')
    replace('CAST([llength $commits] AS INTEGER)', 'CAST($commitCount AS INTEGER)')
    return source


def modern_source(source):
    marker='source $testdir/tester.tcl\n'
    assert source.count(marker)==1
    source=source.replace(marker,marker+prelude())
    source=source.replace('} {1 {child process exited abnormally}}','} {1}')
    source=source.replace('SELECT count(*)==33 OR count(*)==34 FROM t1 WHERE x != 1',
        'SELECT count(*)==35 FROM t1 WHERE x != 1')
    return source, ('Review all 296 original lines. Retain all 99 seeds in each active group, both children '
        'in groups 1/2 (792 original child schedules), every full INSERT, primary-key/overflow payload, '
        '32-row 900-byte base, three 900-byte/four 9000-byte tail INSERTs, explicit checkpoints, '
        '512/4096-byte sectors and all six 512..16384-byte page geometries. Group 3 remains commented '
        'upstream and receives no execution credit. For each child enumerate actual matching syncs '
        'from one through terminal completion under both policies, retaining the original delay and '
        'seed. Every original transaction records its full prospective schema and complete typed-byte '
        'row signature before COMMIT; implicit single-statement transactions receive an explicit '
        'BEGIN/COMMIT solely for this observation. Independent cold native-copy and managed recovery '
        'must match an actually reached complete prefix or the old image. An added final FULL '
        'checkpoint exposes deferred NORMAL syncs. Preserve original sum/max, row, integrity and mode '
        'assertions; the group-5 final count is 35 after terminal completion, while every earlier cut '
        'has its stricter complete-prefix proof. Original native fixed-delay controls run unchanged.'),{}
