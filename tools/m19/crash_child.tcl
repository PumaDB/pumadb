# Execute the original generated crash.tcl control flow. Every database
# statement goes to an isolated PumaDB worker; native SQLite only encodes JSON.
lassign $argv worker root seed receipt child sourceName
rename sqlite3 m19_crash_native_sqlite3
m19_crash_native_sqlite3 __crash_json :memory:
set pipe [open [list | dotnet $worker tcl $root] r+]
fconfigure $pipe -encoding utf-8 -buffering line -translation {auto lf}
if {[gets $pipe] ne "ready"} {error {Crash worker did not start}}
proc crash_request {request} {
  puts $::pipe $request
  flush $::pipe
  while {[gets $::pipe response]>=0} {
    set kind [__crash_json one {SELECT json_extract($response,'$.kind')}]
    if {$kind eq "observed-row"} continue
    if {$kind ne "result"} {error "Unexpected crash worker message: $kind"}
    if {[__crash_json one {SELECT json_extract($response,'$.code')}]!=0} {
      error [__crash_json one {SELECT json_extract($response,'$.error')}]
    }
    return $response
  }
  set failed [catch {close $::pipe} message options]
  if {!$failed || [lindex [dict get $options -errorcode] 0] ne "CHILDSTATUS" ||
      [lindex [dict get $options -errorcode] 2]!=255 || ![file exists $::receipt]} {
    error "Crash worker terminated without an acknowledged power-loss cut: $message"
  }
  set f [open $::receipt]; set observed [read $f]; close $f
  if {[__crash_json one {SELECT json_extract($observed,'$.Seed')}]!=$::seed} {
    error {Crash receipt seed mismatch}
  }
  exit 255
}
proc sqlite3_crash_enable {enabled {default 0}} {
  if {!$enabled || $default ni {0 1}} {error {Unreviewed crash enable arguments}}
  set seed $::seed; set receipt $::receipt
  crash_request [__crash_json one {SELECT json_object('op','power-loss','db','','method','enable','seed',CAST($seed AS INTEGER),'receipt',$receipt)}]
}
proc sqlite3_crashparams {args} {
  set sectorSize 4096; set device 0
  foreach {key value} [lrange $args 0 end-2] {
    switch -- $key {
      -s - -sectorsize {set sectorSize $value}
      -c - -characteristics {
        foreach flag $value {
          switch $flag {
            atomic {set device [expr {$device|1}]}
            sequential {set device [expr {$device|2}]}
            safe_append {set device [expr {$device|4}]}
            default {error "Unreviewed power-loss characteristic $flag"}
          }
        }
      }
      default {error "Unreviewed crash configuration $key"}
    }
  }
  lassign [lrange $args end-1 end] delay file
  crash_request [__crash_json one {SELECT json_object('op','power-loss','db','','method','configure','sectorSize',CAST($sectorSize AS INTEGER),'device',CAST($device AS INTEGER),'delay',CAST($delay AS INTEGER),'file',$file)}]
}
proc sqlite3_crash_now {} {
  crash_request {{"op":"power-loss","db":"","method":"now"}}
  error {Crash-now unexpectedly returned}
}
proc sqlite3 {name path args} {
  if {$args ne {-vfs crash}} {error {Crash child requires the simulated VFS}}
  crash_request [__crash_json one {SELECT json_object('op','open','db',$name,'path',$path,'pageSize',1024,'powerLoss',json('true'))}]
  if {$::sourceName in {savepoint4.test crash2.test crash3.test crash6.test crash7.test walcrash.test pagerfault.test crash8.test crash.test}} {
    if {$::sourceName eq "crash3.test"} {
      set randomSeed [expr {($::seed ^ 0x9e3779b9) & 0xffffffff}]
      set registered [crash_request [__crash_json one {SELECT json_object('op','storage-randstr','db',$name,'seed',CAST($randomSeed AS INTEGER))}]]
      if {[__crash_json one {SELECT json_extract($registered,'$.seed')}]!=$randomSeed} {error {Crash random-stream seed mismatch}}
    } else {
      crash_request [__crash_json one {SELECT json_object('op','storage-randstr','db',$name)}]
    }
    crash_request [__crash_json one {SELECT json_object('op','test-md5sum','db',$name)}]
  }
  interp alias {} $name {} crash_database $name
}
proc crash_database {name method {sql {}}} {
  if {$method eq "close" && $sql eq ""} {
    crash_request [__crash_json one {SELECT json_object('op','close','db',$name)}]
    rename $name {}
    return
  }
  if {$method ne "eval"} {error "Unreviewed crash database method $method"}
  set response [crash_request [__crash_json one {SELECT json_object('op','sql','db',$name,'sql',$sql)}]]
  set result {}
  foreach {type value} [__crash_json eval {
    SELECT json_extract(cell.value,'$.Type'),json_extract(cell.value,'$.Value')
    FROM json_each($response,'$.sets') AS sets,
         json_each(sets.value,'$.Rows') AS rows, json_each(rows.value) AS cell
  }] {
    if {$type eq "text-utf8"} {set value [encoding convertfrom utf-8 [binary format H* $value]]}
    lappend result $value
  }
  return $result
}
proc btree_from_db {name} {return $name}
proc btree_set_cache_size {name pages} {$name eval "PRAGMA cache_size=$pages"}
proc sqlite3_test_control_pending_byte {value} {
  if {$value!=0x10000} {error {Unreviewed crash pending-byte location}}
  crash_request [__crash_json one {SELECT json_object('op','storage-pending-byte','db','','value',CAST($value AS INTEGER))}]
}
# These native initialization helpers do not execute workload SQL. The worker
# already owns its managed runtime; no test-only SQL function is used here.
proc sqlite3_initialize {} {}
proc sqlite3_shutdown {} {}
proc install_malloc_faultsim {value} {if {$value!=1} {error {Unreviewed allocator setup}}}
proc autoinstall_test_functions {} {}
if {[catch {source $child} message options]} {
  puts stderr [dict get $options -errorinfo]
  catch {close $pipe}
  exit 2
}
if {$sourceName in {savepoint4.test crash4.test crash2.test crash3.test crash6.test crash7.test walcrash.test pagerfault.test crash8.test crash.test}} {
  if {[info commands db] ne ""} {db close}
  crash_request {{"op":"power-loss","db":"","method":"complete"}}
}
close $pipe
