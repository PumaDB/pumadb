"""Complete crash7 VACUUM power-loss schedules at every actual sync."""
from sector_crash_schedule import PRELUDE

PATH = 'test/crash7.test'


def prelude():
    source = PRELUDE
    def replace(old, new):
        nonlocal source
        assert source.count(old) == 1, old
        source = source.replace(old, new)
    replace('SELECT type,name,tbl_name,rootpage,sql FROM sqlite_schema ORDER BY name',
        'SELECT type,name,tbl_name,sql FROM sqlite_schema ORDER BY name')
    replace('foreach {table columns} {abc {a,b,c} def {d,e,f} hij {h,i,j}}',
        'foreach {table columns} {abc {hex(a),hex(b),hex(c)} t1 {hex(a),hex(b)}}')
    replace('array set options {-delay 1 -blocksize 4096}',
        'array set options {-delay 1 -blocksize 4096 -seed -1}')
    replace('ne {-blocksize -delay -file}', 'ne {-blocksize -delay -file -seed}')
    replace(r'''  if {![regexp {^crash2-([123])\.([0-9]+)(?:\.([0-9]+))?$} $case -> phase round stage]} {error {Unknown sector crash identity}}''',
        r'''  if {![regexp {^crash7-([12])\.([0-9]+)\.(crash|1)$} $case -> phase round stage]} {error {Unknown VACUUM crash identity}}''')
    replace('if {$phase>1 && [db eval {SELECT count(*) FROM abc}]!=32032} {error {Original 32032-row sector population changed}}',
        '''set expectedRows [expr {$phase==2 ? 8192 : 16*(($round&16)!=0 ? 2 : 1)*(($round&32)!=0 ? 2 : 1)*(($round&8)!=0 ? 2 : 1)*(($round&4)!=0 ? 2 : 1)}]
  set table [expr {$phase==1 ? "abc" : "t1"}]
  if {[db eval "SELECT count(*) FROM $table"]!=$expectedRows} {error {Original VACUUM population changed}}
  set originalSize [db eval {PRAGMA page_size}]''')
    start = source.index('  set commit [string last')
    end = source.index('  for {set position', start)
    source = source[:start] + '  set first 1\n' + source[end:]
    replace('set ::m19_sector_seed [expr {[incr ::m19_sector_serial]*1009}]',
        'set serial [incr ::m19_sector_serial]\n    set ::m19_sector_seed [expr {$options(-seed)<0 ? $serial*1009 : $options(-seed)}]')
    start = source.index('    set prospective [file join')
    end = source.index('    set ret [m19_sector_original_crashsql', start)
    source = source[:start] + r'''    # VACUUM preserves the complete logical image, including every BLOB.
    # Root pages/rowids are physical rebuild choices and are not that image.
    set body [list db eval "PRAGMA synchronous=$::env(M19_SCHEDULE_DURABILITY);$originalSql"]
    append body "\ndb eval {PRAGMA wal_checkpoint(FULL)}\ndb close\n"
''' + source[end:]
    replace('-blocksize $options(-blocksize) -delay $position -file $options(-file) -tclbody',
        '-seed [expr {$options(-seed)<0 ? 0 : $options(-seed)}] -blocksize $options(-blocksize) -delay $position -file $options(-file) -tclbody')
    start = source.index('    set candidate {}')
    end = source.index('    foreach suffix {{} -wal -shm}', start)
    source = source[:start] + '    set candidate $old\n' + source[end:]
    replace('set file $options(-file);set sector $options(-blocksize);set seed $::m19_sector_seed;set originalDelay $options(-delay)',
        '''set file $options(-file);set sector $options(-blocksize);set seed $::m19_sector_seed;set originalDelay $options(-delay)
    set pagesize [db eval {PRAGMA page_size}]
    if {$pagesize!=$originalSize || [db eval "SELECT count(*) FROM $table"]!=$expectedRows} {error {VACUUM changed WAL geometry or population}}
    set requested [expr {$phase==1 ? 1024 << (($round>>2)&3) : $pagesize}]
    set originalSeed $options(-seed)''')
    replace("'seed',CAST($seed AS INTEGER),'cut'", "'pageSize',CAST($pagesize AS INTEGER),'requestedPageSize',CAST($requested AS INTEGER),'rows',CAST($expectedRows AS INTEGER),'originalSeed',CAST($originalSeed AS INTEGER),'seed',CAST($seed AS INTEGER),'cut'")
    source = source[:source.index('proc m19_sector_signature {} {')]
    return source


def modern_source(source):
    marker = 'source $testdir/tester.tcl\n'
    assert source.count(marker) == 1
    source = source.replace(marker, marker + prelude())
    source = source.replace('test.db-journal', 'test.db-wal')
    source = source.replace('      PRAGMA page_size = $from_size;',
        '      PRAGMA page_size = $from_size;\n      PRAGMA journal_mode = WAL;')
    source = source.replace('do_execsql_test 2.0 {', 'execsql {PRAGMA journal_mode=WAL}\ndo_execsql_test 2.0 {')
    assert source.count('} {1 {child process exited abnormally}}') == 2
    source = source.replace('} {1 {child process exited abnormally}}', '} {1}')
    return source, (
        'Review all 116 original lines. Keep both main/WAL targets, all 63 geometry/population rounds '
        'per target, four starting page sizes, every requested destination geometry, primary keys '
        'and the exact 25/45/100/200/1000/9456-byte BLOB populations. Keep the final 16384-row '
        'two-column UNIQUE fixture, deletion of odd rowids (8192 survivors), and all twenty original '
        'seeds. Original rollback VACUUM geometry conversions run unchanged. WAL VACUUM retains its '
        'starting page size; every requested conversion is still executed and explicitly recorded, '
        'without claiming unsupported in-place WAL geometry conversion. Enumerate actual syncs '
        'from one through terminal success for every original round, cold-closing all parent owners. '
        'After every cut, independent native recovery and managed recovery must preserve the entire '
        'schema and all BLOB bytes (hex-encoded before hashing), row counts, geometry and integrity. '
        'Exclude only physical root-page/implicit-rowid identities from the logical rebuild digest. '
        'No payload, index, target, round or seed is sampled.'), {}
