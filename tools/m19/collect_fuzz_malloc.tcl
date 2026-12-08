# Capture all inputs accepted by the ORIGINAL deterministic native generator.
# The allocation campaign executes separately without observer allocations.
set root [file normalize [lindex $argv 0]]
set output [file normalize [lindex $argv 1]]
set testdir [file join $root vendor sqlite source test]
set argv0 [file join $testdir fuzz_malloc.test]
set argv {}
source $testdir/tester.tcl
rename finish_test original_finish_test
proc finish_test {} {}
set records [open $output w]
sqlite3 receipt :memory:
proc install_capture {command code result operation} {
  if {$code || [file tail [lindex $command 1]] ne "malloc_common.tcl"} return
  proc do_faultsim_test {name args} {
    set sql $::sql
    set prep $::prep
    set seed [expr {[uplevel 1 set jj]-1}]
    set expected $::fmtres
    puts $::records [receipt one {SELECT json_object('id',$name,'sqlHex',hex(CAST($sql AS BLOB)),'prepHex',hex(CAST($prep AS BLOB)),'seed',CAST($seed AS INTEGER),'expectedHex',hex(CAST($expected AS BLOB)))}]
  }
}
trace add execution source leave install_capture
source $testdir/fuzz_malloc.test
close $records
receipt close
catch {db close}
exit 0
