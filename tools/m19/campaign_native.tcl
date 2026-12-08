# Observe the original aggregate drivers without SQLite-backed allocations.
# Allocator faults must not be consumed by a JSON/SQL observer connection.
set campaign_root [file normalize [lindex $argv 0]]
set campaign_kind [lindex $argv 1]
set campaign_output [file normalize [lindex $argv 2]]
set campaign_timeout [lindex $argv 3]
if {$campaign_kind ni {soak mallocAll}} {error {Unknown original campaign}}
set campaign_source [file join $campaign_root vendor sqlite source test $campaign_kind.test]
set campaign_log [open $campaign_output w]
fconfigure $campaign_log -encoding utf-8 -translation lf
set campaign_sequence 0
# The public soak driver still spells this helper clock_seconds; current
# testfixture exports clock_second. Preserve its seconds/time-limit semantics.
if {![llength [info commands clock_seconds]]} {interp alias {} clock_seconds {} clock_second}
set campaign_started [clock_seconds]
set campaign_children 0
proc campaign_quote {text} {
  set result \"
  foreach ch [split $text ""] {
    scan $ch %c number
    if {$ch eq "\"" || $ch eq "\\"} {append result \\ $ch
    } elseif {$number<32} {append result [format {\u%04x} $number]
    } else {append result $ch}
  }
  append result \"
  return $result
}
proc campaign_emit {kind detail} {
  puts $::campaign_log "{\"sequence\":[incr ::campaign_sequence],\"elapsedMs\":[expr {1000*([clock_seconds]-$::campaign_started)}],\"kind\":[campaign_quote $kind],\"detail\":[campaign_quote $detail]}"
  flush $::campaign_log
}
rename source campaign_original_source
proc source {args} {
  set path [file normalize [lindex $args end]]
  set selected [expr {[file dirname $path] eq [file dirname $::campaign_source] &&
    ($::campaign_kind eq "soak" && [file tail $path] in {fuzz.test fuzz_malloc.test trans.test corruptC.test} ||
     $::campaign_kind eq "mallocAll" && $path ne $::campaign_source &&
       ([string match *malloc*.test [file tail $path]] || [file tail $path] eq "misuse.test"))}]
  if {!$selected} {return [uplevel 1 [list campaign_original_source {*}$args]]}
  campaign_emit child-start [list [incr ::campaign_children] [file tail $path]]
  if {[info exists ::env(M19_CAMPAIGN_DISPATCH)]} {
    # Retain the original parent loop, clock, selection and failure boundary.
    # A managed child owns a fresh worker; its receipt verifies every live
    # resource before process disposal. The independent native campaign above
    # also exercises the original shared Tcl interpreter and native allocator.
    catch {db close}
    set code [catch {exec {*}$::env(M19_CAMPAIGN_DISPATCH) [file tail $path] $::campaign_children} result options]
    if {$code} {
      campaign_emit child-end [list $::campaign_children [file tail $path] $code 1 -1 [set_test_counter count]]
      return -options $options $result
    }
    if {[llength $result]!=3 || [lindex $result 0] ne "passed" || [lindex $result 2]!=0} {
      error "Invalid managed campaign receipt: $result"
    }
    set_test_counter count [expr {[set_test_counter count]+[lindex $result 1]}]
    campaign_emit child-end [list $::campaign_children [file tail $path] 0 0 [lindex $result 2] [set_test_counter count]]
    return {}
  }
  # Modern tester.tcl returns immediately on repeated source. The historical
  # aggregate drivers relied on its former reset_db behavior between children.
  # Recreate that setup only after the preceding real zero-file check.
  if {![llength [info commands db]]} {
    campaign_emit adaptation {Restore the initial db after tester.tcl's once-only guard}
    reset_db
  }
  set code [catch {uplevel 1 [list campaign_original_source {*}$args]} result options]
  if {$::campaign_kind eq "mallocAll"} {
    # The old aggregate replaces finish_test with an empty proc. Current
    # sources rely on its documented precleanup (e.g. backup_malloc's db2).
    # Restore that exact helper, then inspect the actual VFS count below.
    finish_test_precleanup
  }
  # The driver closes db immediately after source. Observe the real linked
  # VFS counter before any original reset could conceal an outstanding file.
  catch {db close}
  set files $::sqlite_open_file_count
  set errors [set_test_counter errors]
  campaign_emit child-end [list $::campaign_children [file tail $path] $code $errors $files [set_test_counter count]]
  if {$code} {return -options $options $result}
  if {$files!=0 || $errors!=0} {error {Original campaign failed or leaked a file}}
  return $result
}
campaign_emit start [list $campaign_kind $campaign_timeout]
set argv0 $campaign_source
set argv [expr {$campaign_timeout eq "" ? {} : [list -timeout $campaign_timeout]}]
# finalize_testing calls exit, so the final record is emitted by this wrapper.
rename exit campaign_original_exit
proc exit {{status 0}} {
  campaign_emit complete [list $status $::campaign_children [set_test_counter errors] $::sqlite_open_file_count]
  close $::campaign_log
  campaign_original_exit $status
}
set code [catch {source $campaign_source} result options]
if {$code} {campaign_emit failure $::errorInfo; exit 1}
exit 0
