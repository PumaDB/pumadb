# Regenerate SQL text only. The original generator seeds Tcl for each candidate;
# SQL RANDOM/RANDOMBLOB affects acceptance later, not this generated text.
set root [file normalize [lindex $argv 0]]
source [file join $root vendor sqlite source test fuzz_common.tcl]
sqlite3 receipt :memory:
for {set family 1} {$family <= 3} {incr family} {
  if {$family == 3} {
    set ::TableList {abc def ghi}
    set ::ColumnList {a b c}
  }
  set count [lindex $argv $family]
  if {![string is integer -strict $count] || $count < 1} {error {Invalid candidate count}}
  for {set seed 0} {$seed < $count} {incr seed} {
    expr srand($seed)
    if {$family == 1} {set sql [subst {Select [Expr]}]} else {set sql [subst {[Select]}]}
    puts [receipt one {SELECT json_object('family',CAST($family AS INTEGER),'seed',CAST($seed AS INTEGER),'sql',$sql)}]
  }
}
receipt close
exit 0
