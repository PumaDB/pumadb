"""Complete crash3 atomic/sequential/safe-append schedules with real cuts."""
from sector_crash_schedule import PRELUDE

PATH='test/crash3.test'


def prelude():
    source=PRELUDE
    def replace(old,new):
        nonlocal source
        assert source.count(old)==1,old
        source=source.replace(old,new)
    replace('if {$::m19_backend eq "native"} {\n  rename exec', r'''if {$::m19_backend eq "native"} {
  set ::m19_device_helper [file join [file dirname $::m19_runner_path] testfixture-empty-crash-list]
  if {![file exists $::m19_device_helper]} {
    set ::m19_device_helper [file join $::m19_root artifacts native m19-crash-helper testfixture]
  }
  if {![file executable $::m19_device_helper]} {error {Missing reviewed empty-write-list crash helper}}
  set helper $::m19_device_helper;set digest [md5file $helper]
  m19_emit storage-device-helper {} [__m19_json one {SELECT json_object('path',$helper,'md5',$digest)}]
  rename exec''')
    replace('set failed [catch {uplevel 1 [list m19_sector_native_exec {*}$args]} message options]',
        'set failed [catch {uplevel 1 [list m19_sector_native_exec {*}[lreplace $args 0 0 $::m19_device_helper]]} message options]')
    replace('array set options {-delay 1 -blocksize 4096}', 'array set options {-delay 1 -blocksize 4096 -char {}}')
    replace('ne {-blocksize -delay -file}', 'ne {-blocksize -char -delay -file}')
    replace(r'''  if {![regexp {^crash2-([123])\.([0-9]+)(?:\.([0-9]+))?$} $case -> phase round stage]} {error {Unknown sector crash identity}}
  sqlite3 db test.db''', r'''  if {$case eq ""} {set case crash3-3.$::ii.crash}
  if {![regexp {^crash3-([123])\.([0-9]+)\.([0-9]+|crash)$} $case -> phase round stage]} {error {Unknown device crash identity}}
  # Preserve the full initial 64-row overflow population for every original
  # mutation round, restoring only after the previous result was validated.
  if {$phase==2 && $::m19_sector_last ne "" &&
      [string match crash3-2.* [__m19_json one {SELECT json_extract($::m19_sector_last,'$.case')}]]} {
    m19_sector_restore
  }
  sqlite3 db test.db''')
    replace('if {$phase>1 && [db eval {SELECT count(*) FROM abc}]!=32032} {error {Original 32032-row sector population changed}}',
        'if {$phase==2 && [db eval {SELECT count(*) FROM abc}]!=64} {error {Original 64-row device population changed}}')
    replace('set first [expr {$case eq "crash2-1.1" ? 500 : 1}]', 'set first 1')
    replace('-blocksize $options(-blocksize) -delay $position -file $options(-file) -tclbody',
        '-blocksize $options(-blocksize) -delay $position -file $options(-file) -characteristics $options(-char) -tclbody')
    replace('set file $options(-file);set sector $options(-blocksize);set seed $::m19_sector_seed;set originalDelay $options(-delay)',
        '''set file $options(-file);set sector $options(-blocksize);set seed $::m19_sector_seed;set originalDelay $options(-delay)
    set device 0
    foreach flag $options(-char) {
      switch $flag {atomic {set device [expr {$device|1}]} sequential {set device [expr {$device|2}]} safe_append {set device [expr {$device|4}]} default {error {Unreviewed device characteristic}}}
    }''')
    replace("'seed',CAST($seed AS INTEGER),'cut'", "'device',CAST($device AS INTEGER),'seed',CAST($seed AS INTEGER),'cut'")
    # crash3 has its own row assertion, with all original literal old/new
    # alternatives retained and a full image check for the overflow case.
    start=source.index('proc m19_sector_signature {} {')
    source=source[:start]+r'''
proc m19_device_rows {alternative} {
  set rows [execsql {SELECT * FROM abc}]
  if {$alternative ne "n/a" && $rows ne {1 2 3} && $rows ne $alternative} {error {Original atomic row alternatives changed}}
  set expected [__m19_json one {SELECT json_extract($::m19_sector_last,'$.managed')}]
  if {[m19_sector_image db] ne $expected} {error {Atomic rows or schema differ from the validated prospective image}}
  return 1
}
'''
    return source


def modern_source(source):
    marker='source $testdir/tester.tcl\n'
    assert source.count(marker)==1
    source=source.replace(marker,marker+prelude())
    source=source.replace('test.db-journal','test.db-wal test.db-shm')
    # Only deletion lists acquire the SHM sidecar; target rows retain exactly
    # the original eight target/delay/device combinations with WAL replacing
    # the unsupported rollback file.
    source=source.replace('  test.db-wal test.db-shm ', '  test.db-wal ')
    source=source.replace('append crashfile -journal', 'append crashfile -wal')
    source=source.replace('PRAGMA default_cache_size = 10;', 'PRAGMA cache_size = 10;')
    old='''    do_test2 crash3-1.$tn.3 {
      execsql { SELECT * FROM abc }
    } {1 2 3} $res2'''
    assert source.count(old)==1
    source=source.replace(old,'''    do_test crash3-1.$tn.3 {
      m19_device_rows $res2
    } 1''')
    return source, (
        'Review all 190 source lines. Keep all six atomic SQL bodies and ten repetitions each, '
        'including their exact literal row alternatives and 1000-byte randstr call (the native '
        'fixture clamps this to 999). Keep the full two-table/primary-key 64-row three-column '
        '10..1000-byte population, every one of the eight file/delay/sequential/safe_append '
        'profiles and all 100 mutation rounds, plus all ten combined sequential+atomic CREATE '
        'rounds. Native unchanged controls retain their original rollback protocol. WAL counterparts '
        'enumerate actual syncs through terminal success, preserve real device flags, cold-close '
        'every parent, and compare independent native recovery with whole old/prospective schema '
        'and row digests. Complete prospective signatures are recorded before COMMIT, including '
        'the overflow atomic case whose native literal alternative is the placeholder n/a. '
        'Retained random-mutation rounds each restore all 64 original rows only after validating '
        'the preceding committed/cut image; none degenerate into empty-workload repetitions. '
        'Managed child randstr uses the recorded crash seed XOR 0x9e3779b9 so its stream is '
        'independent of the parent fixture, matching the native separate-process PRNG contract. '
        'Only retained native children use the separately hashed test6.c one-line empty-write-list '
        'guard: selecting a random element from zero entries otherwise segfaults at FULL WAL syncs. '
        'The repaired helper still exits 255 at every real cut; native-original and SQLite engine '
        'source remain unchanged. The direct three-command reproducer and failed full run are retained. '
        'Legacy default_cache_size maps to cache_size=10 and rollback targets to WAL. '
        'All original assertions, loop counts, SQL operations and payload ranges remain.'), {}
