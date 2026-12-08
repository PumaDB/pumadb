# The original mutex allocator test shuts SQLite down and replaces its mutex
# implementation. No SQLite-backed observer connection may survive that swap.
# This recorder uses only Tcl strings/files, preserving the native assertions.
# lookaside also shuts down/reconfigures SQLite and needs the same isolation
# from SQLite-backed observer allocations and still-open connections.
# tableapi's allocation-failure loop must not count allocations performed by
# the SQL observer. The original get_table calls and every fault position run
# unchanged; only this allocation-free Tcl recorder observes their verdicts.
# memdb1 replaces native image buffers and validates malformed WAL images;
# this recorder leaves those actual handle/buffer lifetimes untouched.
# thread005 also requires the direct recorder: its child interpreters return
# real sqlite3 pointers to the parent, outside the SQL observer's handle map.
# The thread00* sources share connections across interpreters. Installing a
# parent-interpreter SQL trace on those handles calls Tcl on another thread;
# thread001's observed trace_event crash demonstrates that invalid observer.
# Record parent assertions only and leave all child SQLite calls untouched.
# Neither raw pointers nor assertions are replaced by managed shadow handles.
# The Win32 originals also retain their real mapping/file handles, optional
# native VFS choices and global log reconfiguration through this recorder.
set argv0 $m19_source
set argv {}
set testdir [file dirname $m19_source]
if {[file tail $m19_source] eq "walvfs.test" && [info exists ::env(M19_SCHEDULE_DURABILITY)]} {
  if {$::env(M19_SCHEDULE_DURABILITY) ni {Normal Full}} {error {Invalid WAL VFS policy}}
  set ::SETUP_SQL "PRAGMA journal_mode=WAL; PRAGMA synchronous=$::env(M19_SCHEDULE_DURABILITY)"
  rename sqlite3 m19_walvfs_native_open
  proc sqlite3 {args} {
    set result [uplevel 1 [linsert $args 0 m19_walvfs_native_open]]
    if {[llength $args]>=2} {
      set name [lindex $args 0]
      $name eval "PRAGMA synchronous=$::env(M19_SCHEDULE_DURABILITY)"
    }
    return $result
  }
}
source $testdir/tester.tcl
set m19_mutex_output [open $m19_output w]
fconfigure $m19_mutex_output -encoding utf-8 -translation lf
set m19_mutex_sequence 0
proc m19_mutex_quote {value} {
  set result "\""
  foreach ch [split $value ""] {
    scan $ch %c code
    if {$ch eq "\"" || $ch eq "\\"} {append result "\\" $ch
    } elseif {$code<32} {append result [format {\u%04x} $code]
    } else {append result $ch}
  }
  append result "\""
  return $result
}
proc m19_mutex_emit {kind name detail {status ""}} {
  puts $::m19_mutex_output "{\"sequence\":[incr ::m19_mutex_sequence],\"kind\":[m19_mutex_quote $kind],\"id\":[m19_mutex_quote $name],\"detail\":[m19_mutex_quote $detail],\"status\":[m19_mutex_quote $status]}"
  flush $::m19_mutex_output
}
proc m19_mutex_observe {name command} {
  set code [catch {uplevel 1 $command} result options]
  m19_mutex_emit observation $name "{\"returnCode\":$code,\"value\":[m19_mutex_quote $result]}"
  return -options $options $result
}
rename do_test m19_mutex_original_do_test
proc do_test {name command expected} {
  fix_testname name
  set line [dict get [info frame -1] line]
  set detail "{\"command\":[m19_mutex_quote $command],\"expected\":[m19_mutex_quote $expected],\"line\":$line}"
  set before [set_test_counter errors]
  m19_mutex_emit assertion-start $name $detail
  uplevel 1 [list m19_mutex_original_do_test $name [list m19_mutex_observe $name $command] $expected]
  m19_mutex_emit assertion-end $name $detail [expr {[set_test_counter errors]==$before?"passed":"failed"}]
}
proc finish_test {} {}
set m19_mutex_code [catch {source $m19_source} m19_mutex_result]
if {$m19_mutex_code} {m19_mutex_emit source-error {} $::errorInfo failed}
set m19_mutex_failures [set_test_counter errors]
m19_mutex_emit complete {} $m19_mutex_failures [expr {$m19_mutex_code || $m19_mutex_failures?"failed":"passed"}]
close $m19_mutex_output
exit [expr {$m19_mutex_code || $m19_mutex_failures?1:0}]
