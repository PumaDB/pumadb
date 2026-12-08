"""Exact-source plan ports: fixed native row goldens and actual execution work.

The discovery pass is native-only. Its values are frozen into source patches;
neither test backend computes its own expected result during verification.
"""

HELPER = r'''
set m19_work_goldens {}
set m19_work_occurrences {}
proc m19_work_select {sql bound sortbound} {
  set rows [execsql $sql]
  set scans [db status step]
  set sorts [db status sort]
  if {$scans>$bound || $sorts>$sortbound} {
    error "actual work exceeds bound: scans=$scans/$bound sorts=$sorts/$sortbound"
  }
  return $rows
}
proc m19_work_case {name sql} {
  fix_testname name
  set bound 128
  set sortbound 0
  if {[string match existsexpr-2.* $name]} {set bound 1100}
  if {[string match merge1-* $name]} {set bound 96; set sortbound 6}
  if {[string match tkt3442-* $name]} {set bound 0}
  if {[string match tkt-99378-* $name]} {set bound 6; set sortbound 1}
  if {[string match misc7-14.* $name]} {set bound 4}
  set command [list m19_work_select $sql $bound $sortbound]
  m19_fixed_work_case $name $command
}
proc m19_fixed_work_case {name command} {
  fix_testname name
  dict incr ::m19_work_occurrences $name
  set key [list $name [dict get $::m19_work_occurrences $name]]
  if {[dict exists $::m19_work_goldens $key]} {
    set expected [dict get $::m19_work_goldens $key]
  } elseif {$::m19_backend eq "native" && [info exists ::m19_discover_goldens]} {
    set expected [uplevel #0 $command]
  } else {
    error "Missing independently captured native golden: $key"
  }
  uplevel #0 [list do_test $name $command $expected]
}
rename do_execsql_test m19_work_original_execsql
proc do_execsql_test {args} {
  set name [lindex $args 0]
  set sql [lindex $args 1]
  if {[regsub -nocase {^[[:space:]]*EXPLAIN[[:space:]]+(QUERY[[:space:]]+PLAN[[:space:]]+)?} $sql {} query]} {
    uplevel 1 [list m19_work_case $name $query]
  } else {
    uplevel 1 [linsert $args 0 m19_work_original_execsql]
  }
}
rename do_eqp_test m19_work_original_eqp
proc do_eqp_test {name sql expected} {uplevel 1 [list m19_work_case $name $sql]}
'''


def install(source):
    anchor = 'source $testdir/tester.tcl'
    assert source.count(anchor) == 1
    return source.replace(anchor, anchor + '\n' + HELPER)


def freeze(source, assertions):
    entries = []
    for (name, occurrence), case in assertions.items():
        if case['command'].startswith('m19_work_'):
            key = f'{name} {occurrence}'.encode().hex()
            value = case['expected'].encode().hex()
            entries.append(f'dict set m19_work_goldens [encoding convertfrom utf-8 [binary format H* {key}]] '
                           f'[encoding convertfrom utf-8 [binary format H* {{{value}}}]]')
    assert entries, 'Plan port has no actual work/row owners'
    return source.replace('set m19_work_goldens {}', 'set m19_work_goldens {}\n'+'\n'.join(entries), 1)
