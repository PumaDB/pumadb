"""Full original public Tcl speed workloads, with paired correctness observations."""
import re

NAMES = ('speed1', 'speed1p', 'speed2', 'speed3', 'speed4', 'speed4p')

PRELUDE = r'''
# Native C allocator tuning has no CLR equivalent. Both paired workloads use
# their default allocators and keep every original SQL statement and loop.
# These Tcl/IPC timings are diagnostics, not additions to the 448 benchmarks.
proc sqlite3_exec_nr {database sql} {$database eval $sql; return {}}
set ::m19_speed_random 0
proc m19_speed_check {name population units} {
  set signatures {}
  foreach {ordinal schema filename} [db eval {PRAGMA database_list}] {
    if {$schema eq "temp"} continue
    set tables [db eval "SELECT name FROM $schema.sqlite_master WHERE type='table' AND name NOT LIKE 'sqlite_%' ORDER BY name"]
    foreach table $tables {
      set quoted \"[string map {\" \"\"} $table]\"
      set count [db one "SELECT count(*) FROM $schema.$quoted"]
      set columns {}
      db eval "PRAGMA $schema.table_info($quoted)" row {
        lappend columns \"[string map {\" \"\"} $row(name)]\"
      }
      set digest {}
      if {!$::m19_speed_random} {
        set digest [db one "SELECT md5sum([join $columns ,]) FROM (SELECT * FROM $schema.$quoted ORDER BY rowid)"]
      }
      lappend signatures $schema $table $count $digest
    }
    set integrity [db eval "PRAGMA $schema.integrity_check"]
    if {$integrity ne "ok"} {error "Speed workload integrity failed: $schema / $integrity"}
  }
  m19_emit speed-check $name [list $population $units $signatures]
}
rename speed_trial m19_original_speed_trial
proc speed_trial {name population units sql} {
  if {[regexp -nocase {random\(\)} $sql]} {set ::m19_speed_random 1}
  m19_emit speed-start $name [list $population $units]
  m19_original_speed_trial $name $population $units $sql
  m19_speed_check $name $population $units
}
rename speed_trial_tcl m19_original_speed_trial_tcl
proc speed_trial_tcl {name population units script} {
  m19_emit speed-start $name [list $population $units]
  m19_original_speed_trial_tcl $name $population $units $script
  m19_speed_check $name $population $units
}
'''


def modern_source(name, original):
    assert name in NAMES
    source = original
    if name in ('speed1', 'speed1p'):
        source, count = re.subn(r'(?m)^(?:sqlite3_shutdown|sqlite3_initialize|set old_lookaside .*|eval sqlite3_config_lookaside .*|sqlite3_memdebug_vfs_oom_test 0)\n', '', source)
        assert count == (5 if name == 'speed1' else 6)
        # This restores native auto-extensions after the removed global
        # shutdown/reinitialize pair, after the last database is closed.
        assert source.count('autoinstall_test_functions\n') == 1
        source = source.replace('autoinstall_test_functions\n', '')
    if name == 'speed3':
        first, last = source.index('proc io_log {db} {'), source.index('\nproc speed3_reset_db')
        source = source[:first] + '# Native pager read/write counters are diagnostic only; full contents/integrity are observed after every stage.\n' + source[last:]
        source = source.replace('\nio_log db\n', '\n')
        # WAL setup has already initialized each empty database header. Apply
        # the original requested pointer-map layouts before the measured work;
        # changing auto_vacuum alone cannot rebuild that initialized header.
        # Native nextAutovac is connection-wide: rebuild each schema directly
        # after setting its policy, before setting the other schema's policy.
        source = source.replace("PRAGMA main.auto_vacuum = 'incremental';", "PRAGMA main.auto_vacuum = 'incremental'; VACUUM main;")
        source = source.replace("PRAGMA aux.auto_vacuum = 'none';", "PRAGMA aux.auto_vacuum = 'none'; VACUUM aux;")
    marker = 'source $testdir/tester.tcl\n'
    assert source.count(marker) == 1
    source = source.replace(marker, marker+PRELUDE)
    return source
