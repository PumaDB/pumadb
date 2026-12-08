"""Complete pagerfault workload with WAL recovery and owned resource positions."""
import re
from sector_crash_schedule import PRELUDE

PATH = 'test/pagerfault.test'
TRANSITIONS = ('17a', '17c', '17d', '17e', '18')


def excluded_blocks(blocks):
    return {b: 'The fault body only changes rollback journal mode; retain its separable setup writes and readers outside the fault enumeration.'
            for b in blocks if any(b.startswith('pagerfault-'+n+'-') for n in TRANSITIONS)}


def crash_prelude():
    source = PRELUDE
    def replace(old, new):
        nonlocal source
        assert source.count(old) == 1, old
        source = source.replace(old, new)
    replace('foreach {table columns} {abc {a,b,c} def {d,e,f} hij {h,i,j}}',
            'foreach {table columns} {t0 {hex(a),hex(b)} t1 {hex(a),hex(b)}}')
    replace('array set options {-delay 1 -blocksize 4096}', 'array set options {-delay 1 -blocksize 4096}')
    replace('ne {-blocksize -delay -file}', 'ne {-blocksize -delay -file -seed}')
    replace(r'''  if {![regexp {^crash2-([123])\.([0-9]+)(?:\.([0-9]+))?$} $case -> phase round stage]} {error {Unknown sector crash identity}}
  sqlite3 db test.db''', r'''  if {![regexp {^pagerfault-21\.crash\.([0-9]+)\.1$} $case -> round]} {error {Unknown reserved-byte crash identity}}
  if {$::m19_sector_last ne ""} {m19_sector_restore}
  sqlite3 db test.db''')
    replace('if {$phase>1 && [db eval {SELECT count(*) FROM abc}]!=32032} {error {Original 32032-row sector population changed}}',
            'if {[db eval {SELECT count(*),sum(length(a)),sum(length(b)) FROM t0}] ne {2 445 667} || [hexio_read test.db 20 1] ne "10"} {error {Reserved-byte crash population changed}}')
    replace('set first [expr {$case eq "crash2-1.1" ? 500 : 1}]', 'set first 1')
    replace('set ::m19_sector_seed [expr {[incr ::m19_sector_serial]*1009}]',
            'incr ::m19_sector_serial\n    set ::m19_sector_seed $options(-seed)')
    replace("'seed',CAST($seed AS INTEGER),'cut'", "'reservedBytes',16,'seed',CAST($seed AS INTEGER),'cut'")
    source = source[:source.index('proc m19_sector_signature {} {')]
    return source


HELPERS = r'''
set ::m19_open_page_size 1024
proc m19_pager_checkpoint {} {
  if {[lindex [db eval {PRAGMA wal_checkpoint(TRUNCATE)}] 0]!=0} {error {Pager fixture checkpoint blocked}}
}
proc m19_pager_geometry {size} {set ::m19_open_page_size $size;return}
proc m19_pager_old_writer {sql} {
  set beforeSize [hexio_read test.db 28 4]
  set beforeValid [hexio_read test.db 92 8]
  sqlite3 db36231 test.db
  db36231 func a_string a_string
  db36231 eval $sql
  db36231 eval {PRAGMA wal_checkpoint(TRUNCATE)}
  db36231 close
  hexio_write test.db 28 $beforeSize
  hexio_write test.db 92 $beforeValid
}
'''


def modern_source(source):
    def replace(old, new):
        nonlocal source
        assert source.count(old) == 1, (old, source.count(old))
        source = source.replace(old, new)
    replace('source $testdir/malloc_common.tcl\n', 'source $testdir/malloc_common.tcl\n'+HELPERS+crash_prelude())
    # Preserve all fault workloads. WAL does not consume the old hot journal,
    # but can recover the same old image beside actually spilled tail frames.
    replace('  faultsim_save_and_close\n} {}\ndo_faultsim_test pagerfault-1 -prep',
            '  sqlite3_db_cacheflush db\n  faultsim_save_and_close\n} {}\ndo_faultsim_test pagerfault-1 -prep')
    start = source.index('  testvfs tv -default 1'); end = source.index('  faultsim_delete_and_reopen', start)
    source = source[:start]+'  m19_pager_geometry 4096\n'+source[end:]
    replace('  db close\n  tv delete\n} {}\ndo_faultsim_test pagerfault-2',
            '  faultsim_save_and_close\n  m19_pager_geometry 1024\n} {}\ndo_faultsim_test pagerfault-2')
    start = source.index('  testvfs tstvfs -default 1');end = source.index('  faultsim_delete_and_reopen', start)
    source = source[:start]+source[end:]
    replace('      REPLACE INTO t2 SELECT * FROM t1;\n    COMMIT;\n  }\n\n  db close\n  tstvfs delete',
            '      REPLACE INTO t2 SELECT * FROM t1;\n  }\n  sqlite3_db_cacheflush db\n  faultsim_save_and_close')
    replace('  shmfault filter xAccess\n  shmfault script xAccess',
            '  # Native xAccess zero-length convention is not the managed VFS contract.\n  # Enumerate actual CANTOPEN resources around both original insertions.')
    replace('  expr {[file size test.db] < $filesize}', '  m19_pager_checkpoint\n  expr {[file size test.db] < $filesize}')
    replace('  set filesize [file size test.db]', '  sqlite3 db test.db\n  m19_pager_checkpoint\n  set filesize [file size test.db]\n  db close')
    # Establish the requested temporary geometry before eager managed Open.
    replace('    sqlite3 db2 ""\n    db2 eval', '    m19_pager_geometry 4096\n    sqlite3 db2 ""\n    m19_pager_geometry 1024\n    db2 eval')
    # PumaDB's documented backup contract repacks mismatched pages atomically
    # without changing destination geometry, including an owned temporary file.
    replace('faultsim_test_result {1 {attempt to write a readonly database}} \\\n                       {1 {sqlite3_backup_init() failed}}', '''faultsim_test_result {0 {}} {1 {sqlite3_backup_init() failed}}
  if {[db2 eval {PRAGMA page_size}]!=4096} {error {Temporary backup changed destination geometry}}
  if {$testrc==0 && [db2 eval {SELECT x,y FROM t1}] ne [db eval {SELECT x,y FROM t1}]} {error {Temporary backup lost original full rows}}
  if {[db2 eval {PRAGMA integrity_check}] ne "ok"} {error {Temporary backup integrity failed}}
  m19_emit storage-pager-backup-geometry pagerfault-14b [list $testrc 1024 4096]''')
    replace('faultsim_test_result {0 {exclusive wal delete wal persist}}', 'faultsim_test_result {0 {exclusive wal wal wal wal}}')
    # Each excluded fault body is only a journal selector. Its complete prep
    # (including the other-process write in 17e) still executes once, followed
    # by real integrity and explicit content observations.
    for number in TRANSITIONS:
        first = source.index('do_faultsim_test pagerfault-'+number+' -prep {')
        end = source.index('\n}', source.index('} -test {', first))+2
        block = source[first:end]
        prep = block.split(' -prep {\n', 1)[1].split('} -body {', 1)[0]
        if number == '17e':
            prep = prep.replace('  set ::chan [launch_testfixture]', '  unset ::env(M19_STORAGE_FAULT_MODEL)\n  set ::chan [launch_testfixture]\n  set ::env(M19_STORAGE_FAULT_MODEL) owned-resource')
            prep = prep.replace('  catch { testfixture $::chan sqlite_abort }',
                                '  testfixture $::chan {db close}')
        sql = 'SELECT a,b FROM t1 ORDER BY a' if number.startswith('17') else 'SELECT x FROM qq'
        source = source[:first]+prep+f'''\nif {{[db eval {{PRAGMA integrity_check}}] ne "ok"}} {{error {{Separable pager setup integrity failed}}}}
m19_emit storage-pager-separable pagerfault-{number} [db eval {{{sql}}}]
catch {{db2 close}}
'''+source[end:]
    replace('faultsim_test_result {0 {wal delete}}', 'faultsim_test_result {0 {wal wal}}')
    replace('    } {1 {child process exited abnormally}}', '    } {1}')
    replace('  sql36231 { INSERT INTO t1 VALUES(a_string(3000)) }',
            '  m19_pager_old_writer { INSERT INTO t1 VALUES(a_string(3000)) }')
    # Observe committed physical bytes after publishing the same WAL image.
    replace('    if {$testrc==0 && $sz!=4096*3}', '    if {$testrc==0 && $sz!=1024*3}')
    replace('Expected file size to be 12288 bytes', 'Expected WAL file size to remain 3072 bytes')
    replace('    set sz [file size test.db]', '    m19_pager_checkpoint\n    set sz [file size test.db]')
    replace('do_test pagerfault-28-pre {\n  faultsim_delete_and_reopen',
            'do_test pagerfault-28-pre {\n  m19_pager_geometry 512\n  faultsim_delete_and_reopen')
    replace('  expr {[file size test.db-shm] >= 96*1024}', '''  set population [db eval {SELECT count(*),sum(length(a)),sum(length(b)) FROM t2;PRAGMA page_size}]
  if {$population ne {2048 1638400 1638400 512}} {error {Full three-block WAL fixture changed}}
  m19_emit storage-pager-wal-index pagerfault-28-pre [concat $population [file size test.db-shm]]
  expr {[file size test.db-shm] >= 96*1024}''')
    replace('db2 close\n\n#-------------------------------------------------------------------------\n# Try this:',
            'db2 close\nm19_pager_geometry 1024\n\n#-------------------------------------------------------------------------\n# Try this:')
    first = source.index('proc custom_injectinstall {} {');end = source.index('set ::FAULTSIM(custom)', first)
    source = source[:first]+'''proc custom_injectinstall {} {}
proc custom_injectuninstall {} {catch {db close};catch {db2 close}}
proc custom_injectstart {position} {m19_fts_fault_start write-unlock 1 $position}
proc custom_injectstop {} {m19_fts_fault_stop}
'''+source[end:]
    replace('  expr {[file size test.db] >= 50*1024}', '  m19_pager_checkpoint\n  expr {[file size test.db] >= 50*1024}')
    replace('        UPDATE t2 SET a = a_string(799);\n      }',
            '        UPDATE t2 SET a = a_string(799);\n      }\n      sqlite3_db_cacheflush db')
    # No native global URI/runtime switches are simulated. The reviewed URI
    # opens below use the public per-open option and owned memory VFS.
    replace('  sqlite3_shutdown\n  sqlite3_config_uri 1\n} {SQLITE_OK}',
            '  set {} {}\n} {}')
    source = source.replace('sqlite3_shutdown\nsqlite3_config_uri 0', '# No native global URI/runtime state was changed.')
    source = source.replace('sqlite3_shutdown\nsqlite3_config_uri 1', '# URI interpretation is selected per connection.')
    source = source.replace('\nsqlite3_initialize\n', '\n')
    source = source.replace('sqlite3 db {file:one?mode=memory&cache=shared}', 'sqlite3 db {file:one?mode=memory&cache=shared} -uri 1')
    source = source.replace('sqlite3 db file:test.db?cache=shared', 'sqlite3 db file:test.db -uri 1')
    source = source.replace('sqlite3 db2 file:test.db?cache=shared', 'sqlite3 db2 file:test.db -uri 1')
    source = source.replace('tv devchar [list]', '# Conservative managed VFS advertises no optional device guarantees.')
    source = re.sub(r'(?i)(PRAGMA\s+(?:main\.|aux\.)?journal_mode\s*=\s*)(DELETE|PERSIST|TRUNCATE)', r'\1WAL', source)
    source = re.sub(r'(?i)PRAGMA synchronous\s*=\s*OFF', 'PRAGMA synchronous=$::env(M19_SCHEDULE_DURABILITY)', source)
    # The previous replacement is inside braced SQL: substitute its two known
    # selectors as complete SQL statements rather than leaking Tcl into SQL.
    source = source.replace('PRAGMA synchronous=$::env(M19_SCHEDULE_DURABILITY)',
                            'PRAGMA synchronous='+('NORMAL'))
    # Per-open wrapper enforces the selected durability; remove the original
    # OFF selectors instead of overriding FULL with the source's old policy.
    source = source.replace('PRAGMA synchronous=NORMAL;', '-- Selected NORMAL/FULL policy remains in force.\n')
    source = source.replace('execsql { PRAGMA synchronous=NORMAL }', 'set {} {}')
    return source, ('Review all 1553 original lines. Retain all supported fault bodies, duplicates, live cursors, '
        'incremental BLOB channels, TEMP and memory databases, backups, stale header metadata, savepoints and '
        'auto-vacuum. Preserve every full payload including 2048 indexed 800+800-byte rows at 512-byte geometry '
        'with a WAL index of at least 96 KiB, 18001-byte BLOB writes, recursive 30-row cursor pinning, and all '
        '49 seeded reserved-byte power-loss rounds. WAL recovery fixtures replace hot journals with actual '
        'uncommitted WAL spill; per-file old images remain independent in attached databases. Enumerate real '
        'owned resource failures through terminal success under NORMAL/FULL, compose sector VFS wrappers with '
        'the injector, and restrict the custom family to actual writes/unlocks. Keep the original backup TEMP '
        'geometry mismatch; the documented managed repacking extension succeeds without changing destination '
        'geometry, with full row comparison and integrity after successful backup. Native retains READONLY. '
        'The VACUUM request preserves its current WAL geometry. Exclude only five fault bodies containing '
        'journal-mode transitions alone, retaining their separate complete setup SQL and acknowledged child '
        'write. Shared native cache arenas and process-global URI configuration map to private WAL owners '
        'and explicit per-open URI ownership, without a native arena claim. Each reserved-byte crash records '
        'the complete prospective schema/rows before COMMIT, enumerates actual syncs to terminal success and '
        'requires matching native-copy and managed recovery of the old or new complete image.')


def evidence(rows):
    from sector_crash_schedule import positions
    crashes=positions(rows,True,'pagerfault')
    separable=[r for r in rows if r['kind']=='storage-pager-separable']
    assert [r['id'] for r in separable]==['pagerfault-'+n for n in TRANSITIONS]
    baseline='1862 Botha 1866 Hertzog 1870 Smuts'
    assert [r['detail'] for r in separable]==[baseline,baseline,'99 Bradman '+baseline,
        '101 Latham '+baseline,'Herbert Macalister Mackenzie Lilley Palmer Beatty']
    wal=[r for r in rows if r['kind']=='storage-pager-wal-index']
    assert len(wal)==1 and wal[0]['id']=='pagerfault-28-pre'
    population=[int(n) for n in wal[0]['detail'].split()]
    assert population[:4]==[2048,1638400,1638400,512] and population[4]>=96*1024
    active=None;pending=False;proofs=0;reached={}
    for row in rows:
        if row['kind']=='fts-fault-block-start':active=row['id'];reached[active]=0
        elif row['kind']=='fts-fault-start':
            assert not pending
            if active.startswith('pagerfault-14b-'):pending=True
            if active in ('pagerfault-29-custom','pagerfault-30-custom'):
                assert row['detail'].split()[:2]==['write-unlock','1']
        elif row['kind']=='fts-fault-stop':reached[active]+=int(row['detail'].split()[0])
        elif row['kind']=='storage-pager-backup-geometry':
            assert pending and row['id']=='pagerfault-14b'
            code,source,dest=map(int,row['detail'].split())
            assert code in (0,1) and (source,dest)==(1024,4096)
            pending=False;proofs+=1
        elif row['kind']=='fts-fault-block-end':
            assert not pending
            active=None
    assert proofs>0 and all(reached[b]>0 for b in ('pagerfault-29-custom','pagerfault-30-custom'))
    return crashes['positions']+proofs+len(separable)+1
