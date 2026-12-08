# Evaluate the pinned public selectors without executing any selected tests.
set root [file normalize [lindex $argv 0]]
set output [file normalize [lindex $argv 1]]
set testdir [file join $root vendor sqlite source test]
set argv0 [info script]
source $testdir/testrunner_data.tcl
source $testdir/permutations.test
sqlite3 observer :memory:
set stream [open $output w]
fconfigure $stream -encoding utf-8 -translation lf
foreach name [lsort -dictionary [array names ::testspec]] {
  array set spec $::testspec($name)
  set options {}
  foreach key [lsort [array names spec]] {
    set value $spec($key)
    lappend options [observer one {SELECT json_object('key',$key,'value',$value)}]
  }
  set options \[[join $options ,]\]
  set members {}
  foreach file $spec(-files) {
    if {[file pathtype $file] eq "relative"} {set file [file join $testdir $file]}
    set file [file normalize $file]
    lappend members [observer one {SELECT json_quote($file)}]
  }
  set members \[[join $members ,]\]
  puts $stream [observer one {SELECT json_object('kind','suite','name',$name,'options',json($options),'members',json($members))}]
}
foreach group {build tcltest extra} {
  upvar #0 ::trd::$group items
  foreach name [lsort -dictionary [array names items]] {
    set value $items($name)
    puts $stream [observer one {SELECT json_object('kind',$group,'name',$name,'value',$value)}]
  }
  unset items
}
set value $::trd::all_configs
puts $stream [observer one {SELECT json_object('kind','all-configs','value',$value)}]
set value {}
foreach path [lsort -dictionary [glob $testdir/*malloc*.test]] {
  if {[file tail $path] eq "mallocAll.test"} continue
  lappend value [file tail $path]
}
lappend value misuse.test
puts $stream [observer one {SELECT json_object('kind','malloc-selection','value',$value)}]
close $stream
observer close
