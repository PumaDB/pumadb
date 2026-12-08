# Run the original SQLite Tcl control flow and assertions against an owned
# PumaDB worker. The native mode records the independent upstream execution.
set m19_root [file normalize [lindex $argv 0]]
set m19_source [file normalize [lindex $argv 1]]
set m19_backend [lindex $argv 2]
set m19_fts_fault_model 0
set m19_rtree_fault_model 0
set m19_storage_fault_model 0
if {[info exists ::env(M19_STORAGE_FAULT_MODEL)]} {
  if {$::env(M19_STORAGE_FAULT_MODEL) ne "owned-resource" || $m19_backend ne "puma" ||
      [file tail $m19_source] ni {aggfault.test checkfault.test existsfault.test exprfault2.test filterfault.test insertfault.test notnullfault.test schemafault.test valuesfault.test pragmafault.test mmapfault.test alterfault.test cffault.test exprfault.test incrblobfault.test returningfault.test rollbackfault.test rowvaluefault.test unionallfault.test upfromfault.test upsertfault.test zeroblobfault.test gcfault.test instrfault.test tempfault.test withM.test walrofault.test walseh1.test mallocL.test mallocM.test wal4.test altermalloc2.test altermalloc3.test btreefault.test walfault.test walfault2.test pagerfault.test misc7.test pagerfault2.test sortfault.test windowfault.test indexfault.test temptrigfault.tes malloc.test malloc3.test malloc6.test malloc7.test malloc8.test malloc9.test mallocA.test mallocB.test mallocE.test mallocF.test mallocG.test mallocH.test wherefault.test mallocD.test mallocI.test mallocJ.test altermalloc.test attachmalloc.test vtab_err.test savepointfault.test fkey_malloc.test incrblob_err.test mallocK.test backup_malloc.test backup_ioerr.test mallocC.test autovacuum_ioerr2.test ioerr3.test incrvacuum_ioerr.test ioerr4.test ioerr2.test vacuum3.test quota.test multiplex.test shared_err.test ioerr.test sysfault.test diskfull.test tkt2565.test tkt-9d68c883.test fuzz_malloc.test collate1.test tkt-313723c356.test tkt-9f2eb3abac.test tableapi.test}} {
    error {Unreviewed storage resource fault model/source}
  }
  set m19_storage_fault_model 1
  set m19_fts_fault_model 1
}
if {[info exists ::env(M19_RTREE_FAULT_MODEL)]} {
  if {$::env(M19_RTREE_FAULT_MODEL) ne "owned-resource" || $m19_backend ne "puma" || [file tail $m19_source] ne "rtree3.test"} {
    error {Unreviewed RTREE fault model/source}
  }
  set m19_rtree_fault_model 1
  # Reuse the resource injector and event protocol, with a separate source
  # owner and review ledger. No FTS tokenizer is installed in this lane.
  set m19_fts_fault_model 1
}
if {[info exists ::env(M19_FTS_FAULT_MODEL)]} {
  if {$::env(M19_FTS_FAULT_MODEL) ne "owned-resource" || $m19_backend ne "puma" ||
      (![regexp {^fts[345].*(fault|malloc).*\.test$} [file tail $m19_source]] &&
       [file tail $m19_source] ni {fts3tok_err.test fts4merge2.test fts3cov.test fts3expr.test fts3defer.test fts3rnd.test fts3snippet.test e_fts3.test fts5interrupt.test})} {
    error {Unreviewed FTS fault model/source}
  }
  set m19_fts_fault_model 1
}
set m19_output [file normalize [lindex $argv 3]]
set m19_worker [lindex $argv 4]
set m19_observer [lindex $argv 5]
set m19_until [lindex $argv 6]
if {$m19_until eq "-m19-full-source"} {set m19_until {}}
set m19_worker_root [lindex $argv 7]
if {[file tail $m19_source] eq "walvfs.test" && $m19_backend eq "native"} {
  source [file join [file dirname [info script]] native_mutex_original.tcl]
  error {Native allocation-free WAL recorder returned without completing}
}
if {[file tail $m19_source] in {pragma.test mutex1.test lookaside.test tableapi.test memdb1.test resetdb.test savepoint4.test malloc4.test capi3.test capi3c.test oserror.test syscall.test writecrash.test walsetlk.test walsetlk_recover.test sharedA.test thread001.test thread002.test thread003.test thread004.test thread005.test thread3.test walthread.test win32shm.test win32lock.test win32longpath.test win32nolock.test symlink2.test} && $m19_backend eq "native" &&
    [info exists ::env(M19_NATIVE_ORIGINAL)] && $::env(M19_NATIVE_ORIGINAL) eq "sqlite-default"} {
  source [file join [file dirname [info script]] native_mutex_original.tcl]
  error {Native direct recorder returned without completing}
}
if {$m19_worker_root ne "" && ([file tail $m19_source] ne "client.tcl" ||
    [file normalize $m19_worker_root] ne [file dirname [file dirname $m19_source]])} {
  error {Shared child worker root must be its fixture parent}
}
# Windows registers our observer with testfixture initialization. It is the
# same trusted transport as the later POSIX load, not an upstream test helper
# that must be disabled when the managed adapter takes over.
set m19_native_commands [lsearch -all -inline -not -glob [info commands] m19_*]
set argv0 $m19_source
set argv {}
set testdir [file dirname $m19_source]
if {[file dirname $m19_source] in [list [file join $m19_root vendor sqlite source ext fts5 test] [file join $m19_root vendor sqlite source ext rtree]]} {
  # Extension-local helpers use info script; tester.tcl and shared SQL
  # helpers belong to the main test tree for both FTS5 and RTREE.
  set testdir [file join $m19_root vendor sqlite source test]
}
set m19_runner_path [file normalize [info script]]
set ::SETUP_SQL {PRAGMA journal_mode=WAL; PRAGMA synchronous=NORMAL;}
if {[info exists ::env(M19_SCHEDULE_DURABILITY)]} {
  if {$::env(M19_SCHEDULE_DURABILITY) ni {Normal Full}} {error {Invalid schedule durability}}
  set ::SETUP_SQL "PRAGMA journal_mode=WAL; PRAGMA synchronous=$::env(M19_SCHEDULE_DURABILITY);"
}
if {[info exists ::env(M19_NATIVE_ORIGINAL)]} {
  if {$::env(M19_NATIVE_ORIGINAL) ne "sqlite-default" || $m19_backend ne "native" ||
      ([file tail $m19_source] ni {fts5restart.test fts5matchinfo.test fts5misc.test fts5corrupt7.test fts5integrity.test fts3misc.test fts3corrupt3.test fts4merge.test tkt-bdc6bbbb38.test} &&
       ![regexp {^(rtree([0-9A-J]|check|circ|connect|doc[23]?|fuzz001)|tkt3363)\.test$} [file tail $m19_source]] &&
       !([file tail $m19_source] eq "client.tcl" && $m19_worker_root ne "") &&
       ![regexp {^(wal|e_wal|pager|btree|cache|pcache|backup|vacuum|autovacuum|incrvacuum|mmap|integrity|corrupt|crash|ioerr|malloc|lock|mutex|thread|savepoint|pagesize|readonly|rdonly).*\.test$} [file tail $m19_source]] &&
       [file tail $m19_source] ni {altercorrupt.test incrcorrupt.test rollback.test rollback2.test tempdb2.test pragma6.test securedel2.test shortread1.test nockpt.test rdonly.test default.test descidx2.test reservebytes.test softheap1.test journal1.test journal3.test shmlock.test imposter1.test vacuummem.test symlink.test varint.test bigrow.test rowallock.test external_reader.test interrupt2.test tkt1512.test tkt2920.test tkt2409.test tkt3918.test tkt1667.test tkt2686.test tkt3093.test tkt-f7b4edec.test tkt-2d1a5c67d.test tkt-5d863f876e.test tkt4018.test tkt-f3e5abed55.test tkt2854.test tkt3793.test stmt.test e_vacuum.test multiplex2.test sharedlock.test shared2.test shared3.test tempdb.test shared9.test chunksize.test fallocate.test vtabK.test shared8.test sync.test sync2.test index5.test incrblob2.test vtab2.test vtab1.test unixexcl.test incrblob3.test pragma4.test filefmt.test zerodamage.test superlock.test avtrans.test trans.test tkt-fc62af4523.test avfs.test exclusive2.test exclusive.test shared6.test jrnlmode.test nolock.test io.test shared.test})} {
    error {Unreviewed native-original configuration}
  }
  set ::SETUP_SQL {}
}
if {[file tail $m19_source] in {wal5.test unixexcl.test zerodamage.test walnoshm.test superlock.test avtrans.test trans.test tkt-fc62af4523.test exclusive2.test exclusive.test walmode.test syscall.test shared6.test writecrash.test walsetlk.test backcompat.test nolock.test lock5.test crash2.test crash3.test crash8.test crash.test shared.test pager1.test} && ![info exists ::env(M19_NATIVE_ORIGINAL)]} {
  # Reopened secondary native handles must inherit the same WAL policy before
  # their first PRAGMA query, as the managed connection does on open.
  set ::m19_force_wal_profile 1
}
if {[file tail $m19_source] in {autovacuum.test softheap1.test avtrans.test} && ![info exists ::env(M19_NATIVE_ORIGINAL)]} {
  set ::SETUP_SQL "PRAGMA auto_vacuum=1; $::SETUP_SQL"
}
# This original explicitly measures cache bytes at a 4096-byte page size.
# WAL creates page one before its later PRAGMA can set that requested size.
if {[file tail $m19_source] eq "fts5origintext4.test"} {
  set ::SETUP_SQL "PRAGMA page_size=4096; $::SETUP_SQL"
}
# These RTREE originals choose their initial page geometry before creating
# any table. Select it before WAL creates page one, retaining their later
# original PRAGMA and node/split assertions. Native-original uses its own setup.
if {![info exists ::env(M19_NATIVE_ORIGINAL)]} {
  if {[file tail $m19_source] eq "tkt1667.test"} {
    set ::SETUP_SQL "PRAGMA auto_vacuum=FULL; $::SETUP_SQL"
  } elseif {[file tail $m19_source] in {corrupt8.test incrcorrupt.test incrvacuum2.test ioerr4.test}} {
    set ::SETUP_SQL "PRAGMA auto_vacuum=INCREMENTAL; $::SETUP_SQL"
  } elseif {[file tail $m19_source] in {rtree8.test rtreeE.test corruptG.test}} {
    set ::SETUP_SQL "PRAGMA page_size=512; $::SETUP_SQL"
  } elseif {[file tail $m19_source] eq "mmapcorrupt.test"} {
    set ::SETUP_SQL "PRAGMA page_size=16384; $::SETUP_SQL"
  } elseif {[file tail $m19_source] in {rtreeI.test rowallock.test}} {
    set ::SETUP_SQL "PRAGMA page_size=4096; $::SETUP_SQL"
  }
}
# Header-edit and journal-presence originals need their original native setup.
# PumaDB still opens in its supported WAL/NORMAL mode; those representations
# have individually reviewed equivalents, while all retained SQL still runs.
if {[file tail $m19_source] in {alter2.test alter3.test misc1.test misc7.test attach2.test descidx1.test descidx3.test savepoint.test nan.test format4.test capi2.test capi3b.test backup.test backup2.test backup4.test backup5.test pragma.test pragma2.test pragma3.test pragma4.test cache.test busy.test busy2.test cacheflush.test e_blobclose.test incrblob.test memdb.test memdb1.test tclsqlite.test dbstatus.test dbstatus2.test interrupt.test incrvacuum.test resetdb.test filefmt.test}} {set ::SETUP_SQL {}}
source $testdir/tester.tcl

# The macOS fixture links Tcl 8.5. Supply the exact valid-hex operation used
# by this Tcl 8.6 fixture; malformed inputs fail closed instead of truncating.
if {[file tail $m19_source] in {fts5contentless3.test fts3corrupt4.test} && [package vcompare [info patchlevel] 8.6]<0} {
  rename binary __m19_binary
  proc binary {args} {
    if {[llength $args]==3 && [lrange $args 0 1] eq {decode hex}} {
      set value [lindex $args 2]
      regsub -all {[ \t\r\n]} $value {} value
      if {[string length $value]%2 || ![regexp {^[0-9a-fA-F]*$} $value]} {error {Invalid hex fixture input}}
      return [__m19_binary format H* $value]
    }
    return [uplevel 1 [list __m19_binary {*}$args]]
  }
}

sqlite3 __m19_json :memory:
if {$m19_observer eq ""} {set m19_observer [file join $m19_root artifacts native m19-testfixture m19observer.dylib]}
if {![llength [info commands m19_sql_row]]} {
  load $m19_observer M19observer
}
# Private native instrumentation must observe the test connection only. The
# JSON transport otherwise consumes interrupt positions and raises max-BLOB
# counters, changing the very upstream assertions that it is recording.
if {$m19_backend eq "native" && [file tail $m19_source] in {zeroblob.test interrupt.test}} {
  rename __m19_json __m19_json_internal
  proc __m19_json args {
    set count $::sqlite_interrupt_count
    set maximum $::sqlite3_max_blobsize
    set ::sqlite_interrupt_count 0
    set code [catch {uplevel 1 [list __m19_json_internal {*}$args]} result options]
    set ::sqlite_interrupt_count $count
    set ::sqlite3_max_blobsize $maximum
    return -options $options $result
  }
}
proc m19_numeric_random {name seed} {
  if {[file tail $::m19_source] ni {fpconv1.test fptest01.test}} {error {Unreviewed numeric generator fixture}}
  if {$::m19_backend eq "native"} {
    m19_native_random_install $name $seed
  } else {
    m19_request [__m19_json one {SELECT json_object('op','numeric-random-fixture','db',$name,'seed',CAST($seed AS INTEGER))}]
  }
}
proc m19_storage_write_observer {script} {
  if {[file tail $::m19_source] ne "waliter.test"} {error {Unreviewed storage write observer}}
  if {$::m19_backend eq "native"} {
    if {$script eq ""} {tvfs delete} else {
      testvfs tvfs -default 1 -fullshm 1
      tvfs script $script
      tvfs filter xWrite
    }
  } else {
    m19_request [__m19_json one {SELECT json_object('op','storage-write-observer','db','','script',$script)}]
  }
}
proc m19_storage_checkpoint_observer {args} {
  if {[file tail $::m19_source] ne "walrestart.test" || [llength $args]>1} {error {Unreviewed checkpoint observer}}
  if {$::m19_backend eq "native"} {
    sqlite3_test_control_fault_install {*}$args
  } else {
    set script [lindex $args 0]
    m19_request [__m19_json one {SELECT json_object('op','storage-checkpoint-observer','db','','script',$script)}]
  }
}
proc m19_storage_autovacuum_hook {name args} {
  if {[file tail $::m19_source] ne "autovacuum2.test" || [llength $args]>1} {error {Unreviewed autovacuum callback}}
  if {$::m19_backend eq "native"} {
    sqlite3_autovacuum_pages $name {*}$args
  } else {
    set script [lindex $args 0]
    m19_request [__m19_json one {SELECT json_object('op','storage-autovacuum-hook','db',$name,'script',$script)}]
  }
}
proc m19_storage_layout {actual canonical normal full} {
  if {[file tail $::m19_source] ni {waliter.test walhook.test e_walauto.test wal6.test walckptnoop.test walslow.test vacuum-into.test walro.test walbak.test}} {error {Unreviewed storage layout assertion}}
  set expected $canonical
  if {$::m19_backend eq "puma"} {
    set expected $normal
    if {[info exists ::env(M19_SCHEDULE_DURABILITY)] && $::env(M19_SCHEDULE_DURABILITY) eq "Full"} {set expected $full}
  }
  if {[join $actual] ne [join $expected]} {error "Storage layout $actual, expected $expected"}
  m19_emit storage-layout $::m19_case [list actual $actual expected $expected]
  return $canonical
}
proc m19_fts4_test_tokenizer {name} {
  if {[file tail $::m19_source] ne "fts4langid.test"} {error {Unreviewed FTS4 tokenizer fixture}}
  if {$::m19_backend eq "native"} {
    m19_native_fts4_test_tokenizer $name
  } else {
    m19_request [__m19_json one {SELECT json_object('op','fts4-language-fixture','db',$name)}]
  }
  return
}
set m19_log [open $m19_output w]
fconfigure $m19_log -encoding utf-8 -buffering line
set m19_case ""
set m19_sequence 0
set m19_unsupported {}
set m19_sql_sequence 0
set m19_sql_stack {}
set m19_sql_text_stack {}
array set m19_shadows {}
array set m19_null {}
array set m19_transaction_depth {}
array set m19_occurrences {}
set m19_exclusions {}
set m19_execute_exclusions {}
set m19_body_errors {}
set m19_exclusion_file [file join [file dirname [info script]] exclusions.json]
if {[file exists $m19_exclusion_file]} {
  set channel [open $m19_exclusion_file]
  set reviews [read $channel]
  close $channel
  set source_name [string range $m19_source [string length [file join $m19_root vendor sqlite source]]+1 end]
  __m19_json eval {SELECT key,value FROM json_each($reviews,'$.sources')} review {
    if {$review(key) eq $source_name} {
      set entries $review(value)
      __m19_json eval {SELECT value FROM json_each($entries,'$.cases')} item {
        set rule $item(value)
        dict lappend m19_exclusions [__m19_json one {SELECT json_extract($rule,'$.id')}] \
          [__m19_json one {SELECT json_extract($rule,'$.occurrence')}]
        if {[__m19_json one {SELECT coalesce(json_extract($rule,'$.executeBody'),0)}]} {
          dict lappend m19_execute_exclusions [__m19_json one {SELECT json_extract($rule,'$.id')}] \
            [__m19_json one {SELECT json_extract($rule,'$.occurrence')}]
        }
        if {[__m19_json one {SELECT json_type($rule,'$.executeBodyError') IS NOT NULL}]} {
          dict set m19_body_errors [__m19_json one {SELECT json_extract($rule,'$.id')}] \
            [__m19_json one {SELECT json_extract($rule,'$.occurrence')}] \
            [__m19_json one {SELECT json_extract($rule,'$.executeBodyError')}]
        }
      }
    }
  }
}

# Use the pinned public header for symbolic error names. This is a pure
# constant conversion, never an observation of a native shadow connection.
set m19_header [open [file join $m19_root vendor sqlite amalgamation sqlite3.h]]
array set m19_error_values {}
array set m19_error_names {}
set m19_in_errors 0
while {[gets $m19_header m19_line]>=0} {
  if {[regexp {^#define SQLITE_OK\s+0} $m19_line]} {set m19_in_errors 1}
  if {[regexp {^#define SQLITE_OPEN_READONLY} $m19_line]} break
  if {!$m19_in_errors || ![regexp {^#define\s+(SQLITE_[A-Z0-9_]+)\s+([^/]+)} $m19_line -> key value]} continue
  set value [string trim $value]
  foreach symbol [lsort -unique [regexp -all -inline {SQLITE_[A-Z0-9_]+} $value]] {
    if {![info exists m19_error_values($symbol)]} {error "Unresolved error constant $symbol"}
    set value [string map [list $symbol $m19_error_values($symbol)] $value]
  }
  if {[catch {expr $value} number]} continue
  set m19_error_values($key) $number
  set m19_error_names($number) $key
}
close $m19_header
proc m19_error_name {number} {
  if {![info exists ::m19_error_names($number)]} {m19_not_supported "error constant $number"}
  return $::m19_error_names($number)
}

# Upstream generators share Tcl's PRNG. Each paired worker starts at the same
# reproducible seed; an explicit seed inside an original script still wins.
expr {srand(0)}
array set ::m19_retained_sql_details {}
set ::m19_retained_sql_detail_id 0

proc m19_emit {kind name detail {status ""}} {
  global m19_log m19_sequence
  incr m19_sequence
  if {$kind in {assertion-start assertion-end} &&
      (([file tail $::m19_source] eq "wal.test" && $name eq "wal-23.4") ||
       ([file tail $::m19_source] eq "symlink.test" && $name in {symlink-1.1 symlink-1.2.3}))} {
    # The original assertion compares the complete real path before returning.
    # Canonicalize only its recorded expected metadata so a later owned-root
    # replay has stable identity. The raw observation keeps the actual path.
    set expected [__m19_json one {SELECT json_extract($detail,'$.expected')}]
    set expected [string map [list [file nativename [pwd]] {@FIXTURE@}] $expected]
    set detail [__m19_json one {SELECT json_set($detail,'$.expected',$expected)}]
  }
  if {$kind in {assertion-start assertion-end observation sql-start sql-end typed-row}} {
    # Normalize the inner JSON before embedding it as a string in the outer
    # event. Escaping only the outer layer leaves binary goldens invalid after
    # the first JSON decode (Tcl 8.5 represents NUL as modified UTF-8).
    set detail [m19_json_ascii $detail]
  }
  if {[file tail $::m19_source] eq "shared_err.test" && $::m19_storage_fault_model &&
      $kind eq "sql-start" && [string length $detail]>1024} {
    # The 200-row fixtures repeat multi-kilobyte bindings at every fault
    # position. Retain each exact JSON payload once, then reference it without
    # dropping any SQL event, row, position, assertion or result.
    set call [__m19_json one {SELECT json_extract($detail,'$.call')}]
    set payload [__m19_json one {SELECT json_remove($detail,'$.call')}]
    set key [list $kind $payload]
    if {[info exists ::m19_retained_sql_details($key)]} {
      set identity $::m19_retained_sql_details($key)
      set detail [__m19_json one {SELECT json_object('call',CAST($call AS INTEGER),'retainedSqlDetailRef',CAST($identity AS INTEGER))}]
    } else {
      set identity [incr ::m19_retained_sql_detail_id]
      if {$identity>4096} {error {Unbounded SQL payload dictionary}}
      set ::m19_retained_sql_details($key) $identity
      set detail [__m19_json one {SELECT json_set($detail,'$.retainedSqlDetailId',CAST($identity AS INTEGER))}]
    }
  }
  # Tcl may cache a numeric representation of a test name. Prefix it before
  # binding so SQLite preserves its exact spelling, including leading zeros.
  set text_name "id:$name"
  set json [__m19_json one {
    SELECT json_object('sequence',$m19_sequence,'kind',$kind,'id',substr($text_name,4),
                       'detail',$detail,'status',$status)
  }]
  # Tcl 8.5 uses modified UTF-8 for embedded NUL. Normalize that representation
  # before the channel emits UTF-8, so original binary goldens stay valid JSON.
  puts $m19_log [m19_json_ascii $json]
}

proc m19_field {json path} {
  __m19_json one {SELECT json_extract($json,$path)}
}

if {[file tail $m19_source] in {alter2.test alter3.test}} {
  m19_emit adaptation {} {Legacy ALTER file-header oracle retains original native journal setup; managed connections use WAL and legacy header assertions require individual exclusions and modern SQL owners}
}

# Binding conversion follows Tcl's SQLite extension, including byte arrays and
# values that already have an integer/double internal representation. Do not
# guess numeric storage from the characters of an ordinary Tcl string.
proc m19_cell {value} {
  # Observing a bytearray must not give the caller's object a string
  # representation: tclsqlite deliberately binds that as TEXT instead of BLOB.
  set value [m19_copy_object $value]
  set type [__m19_json one {SELECT typeof($value)}]
  if {$type eq "blob"} {
    set value [__m19_json one {SELECT hex($value)}]
  } elseif {$type eq "text"} {
    # Tcl strings may retain malformed UTF-8 returned by SQLite. JSON text
    # would normalize those bytes; bind the same raw UTF-8 on both engines.
    set value [__m19_json one {SELECT hex(CAST($value AS BLOB))}]
    set type text-utf8
  } elseif {$type eq "real"} {
    binary scan [binary format d $value] w bits
    set value [format %016llx [expr {$bits & 0xffffffffffffffff}]]
  }
  __m19_json one {SELECT json_object('Type',$type,'Value',CAST($value AS TEXT))}
}

proc m19_value {cell {nullvalue ""}} {
  set type [m19_field $cell {$.Type}]
  set value [m19_field $cell {$.Value}]
  switch -- $type {
    null {return [m19_copy_string $nullvalue]}
    integer {return [expr {wide($value)}]}
    real {
      scan $value %llx bits
      binary scan [binary format w $bits] d number
      return $number
    }
    blob {return [binary format H* $value]}
    text {return $value}
    text-utf8 {return [m19_utf8_string [binary format H* $value]]}
    default {error "Unknown transported cell type: $type"}
  }
}

proc m19_send {request} {
  global m19_pipe
  puts $m19_pipe [string map [list "\x00" {\u0000}] $request]
  flush $m19_pipe
}

proc m19_transport_error {message} {
  m19_emit transport-error $::m19_case $message failed
  error "M19 transport: $message"
}

proc m19_index_constraints {response handle command args} {
  # Tcl_GetIndexFromObj accepts an unambiguous command prefix.
  set choices {constraints orderby mask distinct in rhs_value collation}
  if {$command ni $choices} {
    set matches [lsearch -all -inline -glob $choices $command*]
    if {[llength $matches]==1} {set command [lindex $matches 0]}
  }
  set result {}
  switch -- $command {
    mask {return [m19_field $response {$.mask}]}
    distinct {return [m19_field $response {$.distinct}]}
    orderby {
      foreach item [__m19_json eval {SELECT value FROM json_each($response,'$.orderby')}] {
        lappend result [list column [m19_field $item {$.column}] desc [m19_field $item {$.desc}]]
      }
      return $result
    }
    in - rhs_value - collation {
      set index [lindex $args 0]
      set item [m19_field $response "\$.constraints\[$index\]"]
      if {$command eq "in"} {
        set found [expr {$item ne "" && [m19_field $item {$.isIn}]}]
        if {$found} {dict set ::m19_index_in($handle) $index [expr {!![lindex $args 1]}]}
        return $found
      }
      if {$item eq ""} {error SQLITE_MISUSE}
      if {$command eq "collation"} {return [m19_field $item {$.collation}]}
      if {![m19_field $item {$.hasRhs}]} {return [lindex $args 1]}
      return [m19_field $item {$.rhs}]
    }
    constraints {if {[llength $args]} {m19_not_supported {index constraints arguments}}}
    default {m19_not_supported "Tcl index-info handle operation: $command"}
  }
  foreach item [__m19_json eval {SELECT value FROM json_each($response,'$.constraints')}] {
    lappend result [list op [m19_field $item {$.op}] column [m19_field $item {$.column}] usable [m19_field $item {$.usable}]]
  }
  return $result
}

proc m19_query_callback {response} {
  set callback [m19_field $response {$.callback}]
  set method [m19_field $response {$.method}]
  if {$method eq "xBestIndex"} {
    set handle ::m19_index_[incr ::m19_index_id]
    set ::m19_index_in($handle) {}
    interp alias {} $handle {} m19_index_constraints $response $handle
    set code [catch {uplevel #0 [list {*}$callback $method $handle]} result options]
    rename $handle {}
    if {!$code} {dict for {index enabled} $::m19_index_in($handle) {lappend result m19-in "$index $enabled"}}
    unset ::m19_index_in($handle)
    if {$code} {return -options $options $result}
  } elseif {$method eq "xFilter"} {
    set arguments {}
    foreach item [__m19_json eval {SELECT value FROM json_each($response,'$.arguments')}] {
      if {[m19_field $item {$.isIn}]} {
        lappend arguments [__m19_json eval {SELECT value FROM json_each($item,'$.values')}]
      } else {lappend arguments [m19_field $item {$.value}]}
    }
    set result [uplevel #0 [list {*}$callback $method [m19_field $response {$.indexNumber}] [m19_field $response {$.indexString}] $arguments]]
  } else {
    m19_not_supported "Tcl query callback: $method"
  }
  if {[llength $result]%2} {error {Tcl query callback returned an odd-length list}}
  set entries {[]}
  foreach {key value} $result {
    set entries [__m19_json one {SELECT json_insert($entries,'$[#]',json_array(CAST($key AS TEXT),CAST($value AS TEXT)))}]
  }
  return $entries
}
set ::m19_index_id 0
set ::m19_fts_function_sequence 0
set ::m19_fts_query_sequence 0

proc m19_fts_api {handle method args} {
  set arities {xColumnCount 0 xRowCount 0 xColumnTotalSize 1 xTokenize 2 xPhraseCount 0 xPhraseSize 1 xInstCount 0 xInst 1 xRowid 0 xColumnText 1 xColumnSize 1 xQueryPhrase 2 xSetAuxdata 1 xGetAuxdata 1 xSetAuxdataInt 1 xGetAuxdataInt 1 xPhraseForeach 4 xPhraseColumnForeach 3 xQueryToken 2 xInstToken 2 xColumnLocale 1}
  if {![dict exists $arities $method] || [llength $args]!=[dict get $arities $method]} {
    m19_not_supported "FTS extension arguments: $method"
  }
  set request [__m19_json one {SELECT json_object('op','fts-api','db','','handle',CAST($handle AS INTEGER),'method',$method)}]
  if {[llength $args] && $method ni {xSetAuxdata xSetAuxdataInt xTokenize}} {
    set index [lindex $args 0]
    if {$method in {xGetAuxdata xGetAuxdataInt}} {set index [expr {!!$index}]}
    if {![string is integer -strict $index]} {error "expected integer but got \"$index\""}
    set request [__m19_json one {SELECT json_insert($request,'$.index',CAST($index AS INTEGER))}]
  }
  if {$method in {xQueryToken xInstToken}} {
    set token [lindex $args 1]
    if {![string is integer -strict $token]} {error "expected integer but got \"$token\""}
    set request [__m19_json one {SELECT json_insert($request,'$.token',CAST($token AS INTEGER))}]
  }
  if {$method in {xSetAuxdata xSetAuxdataInt}} {
    set value [lindex $args 0]
    if {$method eq "xSetAuxdataInt"} {set value [expr {int($value)}]}
    set cell [m19_cell $value]
    set request [__m19_json one {SELECT json_insert($request,'$.value',json($cell))}]
  }
  if {$method in {xTokenize xQueryPhrase}} {
    set callback [lindex $args 1]
    set request [__m19_json one {SELECT json_insert($request,'$.callback',$callback)}]
    if {$method eq "xTokenize"} {
      set input [lindex $args 0]
      set request [__m19_json one {SELECT json_insert($request,'$.hex',hex(CAST($input AS BLOB)))}]
    }
  }
  set response [m19_request $request]
  if {$method eq "xInst"} {return [__m19_json eval {SELECT value FROM json_each($response,'$.list')}]}
  if {$method in {xPhraseForeach xPhraseColumnForeach}} {
    set lastColumn -1
    foreach hit [__m19_json eval {SELECT value FROM json_each($response,'$.instances')}] {
      set column [m19_field $hit {$[0]}]
      if {$method eq "xPhraseColumnForeach" && $column==$lastColumn} continue
      set lastColumn $column
      uplevel 1 [list set [lindex $args 1] $column]
      if {$method eq "xPhraseForeach"} {uplevel 1 [list set [lindex $args 2] [m19_field $hit {$[1]}]]}
      set code [catch {uplevel 1 [lindex $args end]} result options]
      if {$code==3} break
      if {$code ni {0 4}} {return -options $options $result}
    }
    return
  }
  set value [m19_field $response {$.value}]
  # Counted FTS tokens can contain embedded NUL, unlike column_text's C-string
  # convention in the generic Tcl SQL adapter.
  if {[m19_field $value {$.Type}] eq "text-utf8"} {
    return [m19_utf8_counted [binary format H* [m19_field $value {$.Value}]]]
  }
  return [m19_value $value]
}

proc m19_request {request {body ""} {arrayname ""} {db ""}} {
  global m19_pipe m19_null
  m19_send $request
  while {[gets $m19_pipe response]>=0} {
    set kind [m19_field $response {$.kind}]
    if {$kind eq "observed-row"} {
      m19_rows [m19_field $response {$.columns}] [m19_field $response {$.row}] [m19_field $response {$.explain}]
      continue
    }
    if {$kind in {rtree-geometry rtree-query}} {
      set command [m19_field $response {$.callback}]
      set parameters {}
      foreach value [__m19_json eval {SELECT value FROM json_each($response,'$.parameters')}] {lappend parameters [expr {double($value)}]}
      set coordinates {}
      foreach value [__m19_json eval {SELECT value FROM json_each($response,'$.coordinates')}] {lappend coordinates [expr {double($value)}]}
      if {$kind eq "rtree-geometry"} {
        lappend command box [m19_field $response {$.registration}] $parameters $coordinates [m19_field $response {$.handle}]
      } else {
        set fields [list aParam $parameters aCoord $coordinates anQueue [__m19_json eval {SELECT value FROM json_each($response,'$.queue')}]]
        foreach {key property} {iLevel level mxLevel maximumLevel iRowid rowid rParentScore parentScore} {
          lappend fields $key [m19_field $response $.$property]
        }
        lappend fields eParentWithin [lindex {not partly fully} [m19_field $response {$.parentWithin}]]
        lappend command $fields
      }
      set code [catch {uplevel #0 $command} result]
      if {$kind eq "rtree-query" && !$code} {
        set within [lsearch -exact {not partly fully} [lindex $result 0]]
        set score [lindex $result 1]
        if {[llength $result]!=2 || $within<0 || ![string is double -strict $score]} {set code 1;set result {Invalid RTREE query callback result}}
      }
      if {$code} {
        m19_send [__m19_json one {SELECT json_object('op','callback-result','error',$result)}]
      } elseif {$kind eq "rtree-query"} {
        m19_send [__m19_json one {SELECT json_object('op','callback-result','within',CAST($within AS INTEGER),'score',CAST($score AS REAL))}]
      } else {
        set action [lindex $result 0]
        set script [lrange $result 1 end]
        m19_send [__m19_json one {SELECT json_object('op','callback-result','action',CAST($action AS TEXT),'script',CAST($script AS TEXT))}]
      }
      continue
    }
    if {$kind eq "vtab-query"} {
      if {[catch {m19_query_callback $response} result]} {
        m19_send [__m19_json one {SELECT json_object('op','callback-result','error',$result)}]
      } else {
        m19_send [__m19_json one {SELECT json_object('op','callback-result','entries',json($result))}]
      }
      continue
    }
    if {$kind in {fts-function fts-query fts-token}} {
      set command [m19_field $response {$.callback}]
      set handle ""
      if {$kind ne "fts-token"} {
        set id [m19_field $response {$.handle}]
        # Match the independent sequential Tcl fixture names used by
        # xF5tFunction/xQueryPhraseCb, while the actual owned context uses id.
        if {$kind eq "fts-function"} {
          set handle f5t_$::m19_fts_function_sequence
          incr ::m19_fts_function_sequence
        } else {
          set handle f5t_2_$::m19_fts_query_sequence
          incr ::m19_fts_query_sequence
        }
        interp alias {} $handle {} m19_fts_api $id
        lappend command $handle
      }
      foreach cell [__m19_json eval {SELECT value FROM json_each($response,'$.args')}] {
        if {[m19_field $cell {$.Type}] eq "text-utf8"} {
          lappend command [m19_utf8_counted [binary format H* [m19_field $cell {$.Value}]]]
        } else {lappend command [m19_value $cell]}
      }
      set level [expr {$kind eq "fts-function" ? "#0" : "2"}]
      set code [catch {uplevel $level $command} result]
      if {$handle ne ""} {rename $handle {}}
      if {$code!=0} {
        m19_send [__m19_json one {SELECT json_object('op','callback-result','error',$result)}]
      } else {
        set value [m19_cell $result]
        m19_send [__m19_json one {SELECT json_object('op','callback-result','value',json($value))}]
      }
      continue
    }
    if {$kind eq "function"} {
      set command [m19_field $response {$.callback}]
      set nullvalue ""
      set database [m19_field $response {$.database}]
      if {[info exists ::m19_null($database)]} {set nullvalue $::m19_null($database)}
      foreach cell [__m19_json eval {SELECT value FROM json_each($response,'$.args')}] {
        if {[m19_field $cell {$.Type}] eq "text-utf8"} {
          lappend command [m19_utf8_counted [binary format H* [m19_field $cell {$.Value}]]]
        } else {lappend command [m19_value $cell $nullvalue]}
      }
      set code [catch {uplevel #0 $command} result]
      if {$code==3} {
        m19_send {{"op":"callback-result","value":{"Type":"null","Value":""}}}
      } elseif {$code ni {0 2}} {
        m19_send [__m19_json one {SELECT json_object('op','callback-result','error',$result)}]
      } else {
        set returntype [m19_field $response {$.returnType}]
        if {$returntype eq "integer" && [string is wideinteger -strict $result]} {
          set result [expr {wide($result)}]
        } elseif {$returntype in {integer real} && [string is double -strict $result]} {
          set result [expr {double($result)}]
        } elseif {$returntype in {integer real text}} {
          set result [m19_copy_string $result]
        } elseif {$returntype eq "blob"} {
          set result [binary format a* $result]
        }
        set value [m19_cell $result]
        m19_send [__m19_json one {SELECT json_object('op','callback-result','value',json($value))}]
      }
      continue
    }
    if {$kind eq "columns"} {
      set columns [__m19_json eval {SELECT value FROM json_each($response,'$.columns')}]
      if {$arrayname ne ""} {uplevel 1 [list set ${arrayname}(*) $columns]}
      m19_send {{"op":"callback-result","action":"continue"}}
      continue
    }
    if {$kind eq "row"} {
      m19_rows [m19_field $response {$.columns}] [m19_field $response {$.row}] [m19_field $response {$.explain}]
      set columns [__m19_json eval {SELECT value FROM json_each($response,'$.columns')}]
      set row [__m19_json eval {SELECT value FROM json_each($response,'$.row')}]
      foreach column $columns cell $row {
        set variable [expr {$arrayname eq "" ? $column : "${arrayname}($column)"}]
        uplevel 1 [list set $variable [m19_value $cell $m19_null($db)]]
      }
      set code [catch {uplevel 1 $body} result]
      set action [expr {$code==0 || $code==4 ? "continue" : "break"}]
      m19_send [__m19_json one {SELECT json_object('op','callback-result','action',$action)}]
      if {$code ni {0 3 4}} {
        gets $m19_pipe ::m19_last_result
        return -code $code $result
      }
      continue
    }
    if {$kind eq "transport-error"} {m19_transport_error [m19_field $response {$.error}]}
    if {$kind ne "result"} {m19_transport_error "Unknown worker response: $kind"}
    set ::m19_last_result $response
    if {[m19_field $response {$.code}] != 0} {
      return -code error [m19_field $response {$.error}]
    }
    return $response
  }
  m19_transport_error "PumaDB Tcl worker exited without a response"
}

proc m19_not_supported {detail args} {
  global m19_case m19_unsupported
  lappend m19_unsupported [list $m19_case $detail]
  m19_emit unsupported $m19_case $detail
  error "M19 adapter requires mapping: $detail"
}

proc m19_parameters {sql} {
  set params {}
  foreach parameter [lsort -unique [regexp -all -inline {[$:@](?:::)?[[:alnum:]_]+(?:::[[:alnum:]_]+)*(?:\([^)]*\))?} $sql]] {
    set variable [string range $parameter 1 end]
    if {![uplevel 2 [list info exists $variable]]} continue
    set input [uplevel 2 [list set $variable]]
    # tclsqlite.c treats @name as an explicit bytearray binding, even if
    # the Tcl variable previously had a string or integer representation.
    if {[string index $parameter 0] eq "@"} {set input [binary format a* $input]}
    if {[file tail $::m19_source] eq "fts5bigpl.test" && $parameter eq {$doc} && [string bytelength $input]==300000000} {
      # Keep the original 150-million-token document. Hex plus JSON would
      # multiply this input past the lane budget before either engine sees it.
      # Both traces record the same length/hash; the worker validates the file.
      if {$sql ne { INSERT INTO t1 VALUES($doc) }} {error {Unreviewed large FTS binding}}
      set filename m19-fts-bigpl-input.dat
      set channel [open $filename wb]
      puts -nonewline $channel $input
      close $channel
      set receipt "$filename:300000000:[md5 $input]"
      set value [__m19_json one {SELECT json_object('Type','fts-bigpl-text-file','Value',$receipt)}]
    } else {
      set value [m19_cell $input]
    }
    lappend params [__m19_json one {SELECT json_object('Name',$parameter,'Value',json($value))}]
  }
  return "\[[join $params ,]\]"
}
proc m19_sql_begin {name sql {parameters {[]}}} {
  global m19_sql_sequence m19_sql_stack m19_sql_text_stack
  incr m19_sql_sequence
  lappend m19_sql_stack $m19_sql_sequence
  lappend m19_sql_text_stack $sql
  set detail [__m19_json one {SELECT json_object('call',$m19_sql_sequence,'connection',$name,'sql',$sql,'sqlHex',hex(CAST($sql AS BLOB)),'parameters',json($parameters))}]
  m19_emit sql-start $::m19_case $detail
}
proc m19_sql_end {name code error {extended 0}} {
  global m19_sql_stack m19_sql_text_stack
  set call [lindex $m19_sql_stack end]
  unset -nocomplain ::m19_speed_public_state($call)
  if {[info exists ::m19_pager_prep_rows($call)]} {
    lassign $::m19_pager_prep_rows($call) count digest
    m19_emit storage-prep-row-digest $::m19_case [list $call $count $digest]
    unset ::m19_pager_prep_rows($call)
  }
  set m19_sql_stack [lrange $m19_sql_stack 0 end-1]
  set m19_sql_text_stack [lrange $m19_sql_text_stack 0 end-1]
  set changes [$name changes]
  set total [$name total_changes]
  set rowid [$name last_insert_rowid]
  set errorJson [m19_json_lossless_string $error]
  set detail [__m19_json one {SELECT json_object('call',$call,'connection',$name,'tclCode',$code,'error',json($errorJson),
    'extended',$extended,'changes',$changes,'totalChanges',$total,'lastInsertRowId',$rowid)}]
  m19_emit sql-end $::m19_case $detail
}
proc m19_rows {columns row {explain 0}} {
  # SQLITE_TRACE_ROW does not report EXPLAIN result rows. Exact VM/plan text
  # is architecture-specific; original assertions still execute unchanged.
  if {$explain} return
  set call [lindex $::m19_sql_stack end]
  if {$::m19_storage_fault_model && [file tail $::m19_source] eq "pagerfault2.test" &&
      $::m19_case eq "" && [string first {SELECT * FROM t1;} [lindex $::m19_sql_text_stack end]]>=0} {
    # The full 8192-row preparation still executes and reaches the Tcl API.
    # Record an ordered rolling digest instead of repeating megabytes of
    # identical-width row payloads at every independent fault position.
    if {[info exists ::m19_pager_prep_rows($call)]} {
      lassign $::m19_pager_prep_rows($call) count digest
    } else {set count 0; set digest [md5 $columns]}
    set ::m19_pager_prep_rows($call) [list [incr count] [md5 "$digest\n$row"]]
    return
  }
  set detail [__m19_json one {SELECT json_object('call',$call,'columns',json($columns),'row',json($row))}]
  m19_emit typed-row $::m19_case $detail
}
proc m19_native_row {name pointer} {
  # SQLite trace callbacks discard Tcl errors. Persist an explicit failure
  # before returning so a missing observer row cannot qualify as a pass.
  if {[catch {m19_native_row_impl $name $pointer} message]} {
    m19_emit transport-error $::m19_case $message failed
  }
}
# The speed companions contain batches of 100,000 small statements. Searching
# and parsing their entire prefix for every row makes observation quadratic.
# Retain one proven boundary and one result per active call, including nested
# calls. The full-prefix fallback keeps the original membership contract.
set m19_speed_public_enabled [expr {[file tail $m19_source] in {
  speed1.test speed1p.test speed2.test speed3.test speed4.test speed4p.test
}}]
proc m19_public_statement_at {statementSql batch boundary} {
  set scan $boundary
  while {[set at [string first $statementSql $batch $scan]]>=0} {
    set prefix [string range $batch $boundary [expr {$at-1}]]
    if {[string trim $prefix] eq "" || [__m19_json complete $prefix]} {return $at}
    set scan [expr {$at+1}]
  }
  return -1
}
proc m19_speed_public_statement {call statementSql batch} {
  set boundary 0
  if {[info exists ::m19_speed_public_state($call)]} {
    lassign $::m19_speed_public_state($call) prior public boundary
    if {$statementSql eq $prior} {return $public}
  }
  set at [m19_public_statement_at $statementSql $batch $boundary]
  if {$at<0 && $boundary>0} {set at [m19_public_statement_at $statementSql $batch 0]}
  set public [expr {$at>=0}]
  if {$at>=$boundary} {
    set boundary $at
    if {[__m19_json complete $statementSql]} {incr boundary [string length $statementSql]}
  }
  set ::m19_speed_public_state($call) [list $statementSql $public $boundary]
  return $public
}
proc m19_native_row_impl {name pointer} {
  set cells {}
  set columns {}
  set observed [m19_sql_row $pointer]
  if {![llength [lindex $observed 0]]} return
  # SQLite also traces private schema-reload SELECTs. Only statements prepared
  # from this Tcl API call's SQL are public result rows.
  set statementSql [lindex $observed 2]
  if {$statementSql eq ""} return
  set batch [lindex $::m19_sql_text_stack end]
  if {$::m19_speed_public_enabled} {
    set public [m19_speed_public_statement [lindex $::m19_sql_stack end] $statementSql $batch]
  } else {
    set public 0
    set start 0
    while {[set at [string first $statementSql $batch $start]]>=0} {
      set prefix [string range $batch 0 [expr {$at-1}]]
      # A SQL string literal can contain a nested test_eval statement. Only a
      # real statement boundary in the public batch qualifies; SQLite's own
      # completeness lexer handles quoted semicolons and trigger bodies.
      if {[string trim $prefix] eq "" || [__m19_json complete $prefix]} {set public 1;break}
      set start [expr {$at+1}]
    }
  }
  if {!$public} return
  foreach column [lindex $observed 0] pair [lindex $observed 1] {
    lassign $pair type value
    if {$type in {blob text-utf8}} {set value [__m19_json one {SELECT hex($value)}]}
    lappend cells [__m19_json one {SELECT json_object('Type',$type,'Value',CAST($value AS TEXT))}]
    lappend columns [__m19_json one {SELECT json_quote($column)}]
  }
  m19_rows [lindex $observed 3] "\[[join $cells ,]\]"
}
array set m19_native_trace {}
array set m19_native_trace_mask {}
array set m19_native_trace_kind {}
array set m19_native_profile {}
proc m19_trace_mask {parts} {
  set mask 0
  foreach part $parts {
    if {[string is wideinteger -strict $part]} {set mask [expr {$mask | $part}];continue}
    set matches {}
    foreach name {statement profile row close} bit {1 2 4 8} {
      if {[string match $part* $name]} {lappend matches $bit}
    }
    if {[llength $matches]!=1} {error "bad trace type \"$part\": must be statement, profile, row, or close"}
    set mask [expr {$mask | [lindex $matches 0]}]
  }
  return [expr {$mask & 15}]
}
proc m19_native_trace_refresh {name} {
  set mask 0
  if {[info exists ::m19_native_trace_mask($name)]} {set mask $::m19_native_trace_mask($name)}
  if {[info exists ::m19_native_profile($name)] && $::m19_native_profile($name) ne ""} {set mask [expr {$mask|2}]}
  m19_native_trace_install $name $mask
}
proc m19_native_trace_event {name kind pointer data sql} {
  if {[info exists ::m19_expression_allocator] && $::m19_expression_allocator} {return}
  if {$kind==4} {m19_native_row $name $pointer}
  if {[info exists ::m19_native_trace_mask($name)] && ($kind & $::m19_native_trace_mask($name))} {
    set values [list $pointer]
    if {$kind==1 || $kind==2} {lappend values $data}
    if {$::m19_native_trace_kind($name) eq "trace"} {
      if {![string match --* $data] || [string range $data 3 end] eq $sql} {set data [m19_expanded_sql $pointer]}
      set values [list $data]
    }
    catch {uplevel #0 [linsert $::m19_native_trace($name) end {*}$values]}
  }
  if {$kind==2 && [info exists ::m19_native_profile($name)] && $::m19_native_profile($name) ne ""} {
    catch {uplevel #0 [linsert $::m19_native_profile($name) end $sql $data]}
  }
  # TRACE_CLOSE also fires on a failed SQLITE_BUSY close. Keep the live
  # connection's registrations until its next successful owned open.
}
proc m19_native_sql_event {name command args} {
  if {[info exists ::m19_expression_allocator] && $::m19_expression_allocator} {return}
  set method [lindex $command 1]
  if {$method in {trace trace_v2 profile} && [lindex $args end] eq "leave" && [llength $command]>=3 && [lindex $args 0]==0} {
    set callback [lindex $command 2]
    if {$method eq "profile"} {
      set ::m19_native_profile($name) $callback
      if {[info exists ::m19_native_trace_kind($name)] && $::m19_native_trace_kind($name) eq "trace"} {set ::m19_native_trace_mask($name) 0}
    } else {
      set ::m19_native_trace($name) $callback
      set ::m19_native_trace_kind($name) $method
      set mask [expr {[llength $command]==4 ? [m19_trace_mask [lindex $command 3]] : 1}]
      set ::m19_native_trace_mask($name) [expr {$callback eq "" ? 0 : $mask}]
    }
    m19_native_trace_refresh $name
    return
  }
  if {$method ni {eval one onecolumn exists transaction}} return
  if {[lindex $args end] eq "enter"} {
    if {$method eq "transaction"} {m19_sql_begin $name {-- Tcl transaction}; return}
    set sql [lindex $command 2]
    m19_sql_begin $name $sql [m19_parameters $sql]
  } else {
    set code [lindex $args 0]
    set extended [expr {$code ? [m19_native_extended_code $name] : 0}]
    m19_sql_end $name $code [expr {$code ? [lindex $args 1] : ""}] $extended
  }
}

# fts4merge3's missing historical-binary guard has a separate empty receipt.
# Activate its complete schedule against a real current-native second handle;
# sql1 is still the selected engine and every sql2 call has typed observations.
proc m19_fts_interop_activate {} {
  if {[file tail $::m19_source] ne "fts4merge3.test"} {error {Unreviewed FTS interoperability fixture}}
  proc do_all_bc_test {body} {m19_fts_interop $body}
  return current-native
}
proc m19_fts_interop {body} {
  forcedelete test.db test.db-wal test.db-shm
  # tester.tcl relocates the native lock/allocation page to 64 KiB. Mixed
  # writers must agree with PumaDB's production offsets: otherwise a native
  # checkpoint writes a managed data page into its own Windows lock range.
  # The independent original native schedule retains its original geometry.
  if {$::m19_backend eq "puma" || [info exists ::env(M19_SCHEDULE_DURABILITY)]} {
    if {$::m19_backend eq "puma"} {
      m19_native_control_pending_byte 0x40000000
    } else {
      sqlite3_test_control_pending_byte 0x40000000
    }
    m19_emit adaptation {} {Mixed FTS writers use matching production lock and reserved-page offsets; the independent native original keeps the tester.tcl geometry}
  }
  set opener [expr {$::m19_backend eq "puma" ? "m19_native_sqlite3" : "m19_native_open"}]
  $opener db2 test.db
  # Materialize the original 512-byte header before the managed owner opens.
  db2 eval {PRAGMA page_size=512; VACUUM; PRAGMA journal_mode=WAL}
  set mode Normal
  if {[info exists ::env(M19_SCHEDULE_DURABILITY)]} {set mode $::env(M19_SCHEDULE_DURABILITY)}
  db2 eval "PRAGMA synchronous=$mode"
  trace add execution db2 enter [list m19_native_sql_event db2]
  m19_native_command_observer db2
  m19_native_trace_refresh db2
  sqlite3 db test.db
  proc sql1 {sql} {uplevel #0 [list db eval $sql]}
  proc sql2 {sql} {uplevel #0 [list db2 eval $sql]}
  uplevel 1 $body
  db close
  db2 close
}

proc m19_extended_code {name} {
  if {$::m19_backend eq "native"} {
    if {[info exists ::m19_raw_native($name)]} {set name $::m19_raw_native($name)}
    return [m19_native_extended_code $name]
  }
  return [$name extended_errorcode]
}
proc m19_cache_bytes {name} {
  if {$::m19_backend eq "native"} {return [lindex [sqlite3_db_status $name CACHE_USED 0] 1]}
  return [m19_field [m19_request [__m19_json one {SELECT json_object('op','cache-bytes','db',$name)}]] {$.value}]
}
proc m19_blob_channel {name handle method channel args} {
  switch -- $method {
    initialize {return {initialize finalize watch read write seek}}
    finalize {
      unset -nocomplain ::m19_blob_handles($channel)
      m19_request [__m19_json one {SELECT json_object('op','blob-close','db',$name,'handle',CAST($handle AS INTEGER))}]
    }
    watch {
      if {[lindex $args 0] ne ""} {m19_not_supported {asynchronous BLOB channel watch}}
    }
    read {
      set count [lindex $args 0]
      set response [m19_request [__m19_json one {SELECT json_object('op','blob-read','db',$name,'handle',CAST($handle AS INTEGER),'count',CAST($count AS INTEGER))}]]
      return [binary format H* [m19_field $response {$.hex}]]
    }
    write {
      binary scan [lindex $args 0] H* hex
      set response [m19_request [__m19_json one {SELECT json_object('op','blob-write','db',$name,'handle',CAST($handle AS INTEGER),'hex',$hex)}]]
      return [m19_field $response {$.count}]
    }
    seek {
      set offset [lindex $args 0]
      set origin [lindex $args 1]
      set response [m19_request [__m19_json one {SELECT json_object('op','blob-seek','db',$name,'handle',CAST($handle AS INTEGER),'offset',CAST($offset AS INTEGER),'origin',$origin)}]]
      return [m19_field $response {$.position}]
    }
    default {m19_not_supported "BLOB channel method $method"}
  }
}

# test_blob.c flushes and rewinds Tcl channels before calling the raw API.
proc m19_raw_blob {method channel args} {
  if {[info exists ::m19_api_blob_handles($channel)]} {
    lassign $::m19_api_blob_handles($channel) name handle
  } else {
    if {![info exists ::m19_blob_handles($channel)]} {m19_not_supported {raw NULL/unknown BLOB receiver}}
    lassign $::m19_blob_handles($channel) name handle writable
    if {$writable} {flush $channel}
    seek $channel 0
  }
  set request [__m19_json one {SELECT json_object('op','blob-api','db',$name,'handle',CAST($handle AS INTEGER),'method',$method)}]
  switch -- $method {
    bytes {}
    reopen {
      set rowid [lindex $args 0]
      set request [__m19_json one {SELECT json_set($request,'$.rowid',CAST($rowid AS INTEGER))}]
    }
    read {
      lassign $args offset count
      set request [__m19_json one {SELECT json_set($request,'$.offset',CAST($offset AS INTEGER),'$.count',CAST($count AS INTEGER))}]
    }
    write {
      lassign $args offset data count
      if {$count ne ""} {
        if {$count<0 || $count>[string length $data]} {m19_not_supported {raw BLOB write buffer extent}}
        set data [string range $data 0 [expr {$count-1}]]
      }
      binary scan $data H* hex
      set request [__m19_json one {SELECT json_set($request,'$.offset',CAST($offset AS INTEGER),'$.hex',$hex)}]
    }
    default {m19_not_supported "raw BLOB method $method"}
  }
  if {[catch {m19_request $request} result]} {
    return -code error [m19_error_name [m19_field $::m19_last_result {$.code}]]
  }
  if {$method eq "read"} {return [binary format H* [m19_field $result {$.hex}]]}
  if {$method eq "bytes"} {return [m19_field $result {$.count}]}
  return
}
if {$m19_backend eq "native" && $::tcl_platform(platform) eq "windows" &&
    ![info exists ::env(M19_NATIVE_ORIGINAL)] &&
    [file tail $::m19_source] in {savepoint4.test crash4.test crash2.test crash3.test crash6.test crash7.test walcrash.test pagerfault.test crash8.test crash.test}} {
  set ::m19_native_crash_serial 0
  set ::m19_native_crash_helper [file join [file dirname $::m19_runner_path] testfixture-empty-crash-list]
  if {![file exists $::m19_native_crash_helper]} {
    set ::m19_native_crash_helper [file join $::m19_root artifacts native m19-crash-helper testfixture]
  }
  if {![file isfile $::m19_native_crash_helper] || ![file executable $::m19_native_crash_helper.exe]} {
    error {Missing Windows native crash helper or executable alias}
  }
  set helper $::m19_native_crash_helper;set digest [md5file $helper]
  m19_emit storage-native-host-helper {} [__m19_json one {SELECT json_object('path',$helper,'md5',$digest)}]
  rename exec m19_windows_crash_exec
  proc exec {args} {
    if {([lindex $args 0] ne [info nameofexec] && [lindex $args 0] ne $::m19_native_crash_helper) || [lindex $args 1] ne "crash.tcl"} {
      return [uplevel 1 [list m19_windows_crash_exec {*}$args]]
    }
    set receipt [file join [pwd] m19-native-crash-[incr ::m19_native_crash_serial].json]
    set python [expr {[info exists ::env(M19_PYTHON)] ? $::env(M19_PYTHON) : "python"}]
    set launcher [file join [file dirname $::m19_runner_path] native_crash_child.py]
    set args [lreplace $args 0 0 $::m19_native_crash_helper.exe]
    set failed [catch {uplevel 1 [list m19_windows_crash_exec $python $launcher $receipt {*}$args]} message options]
    if {![file exists $receipt]} {error "Missing actual native child status: $message"}
    set f [open $receipt];set record [read $f];close $f
    lassign [__m19_json eval {SELECT json_extract($record,'$.pid'),json_extract($record,'$.exitCode'),json_extract($record,'$.normalizedExitCode')}] pid raw normalized
    if {$pid<=0 || $raw ni {0 4294967295} || $normalized!=($raw==0 ? 0 : 255) ||
        $failed!=($normalized!=0) || ($failed &&
          ([lindex [dict get $options -errorcode] 0] ne "CHILDSTATUS" || [lindex [dict get $options -errorcode] 2]!=255))} {
      error "Unexpected native crash child status: $record / $message"
    }
    m19_emit storage-native-host-process $::m19_case $record
    if {$failed} {dict set options -errorcode [list CHILDSTATUS $pid 255]}
    return -options $options $message
  }
}

if {$m19_backend eq "puma"} {
  array set m19_api_blob_handles {}
  rename sqlite3_blob_open m19_native_blob_open
  proc sqlite3_blob_open {database schema table column rowid flags variable} {
    if {$variable eq ""} {m19_not_supported {raw NULL BLOB output pointer}}
    set name [m19_statement_db $database]
    if {[catch {m19_request [__m19_json one {SELECT json_object('op','blob-open','db',$name,'schema',$schema,'table',$table,'column',$column,'rowid',CAST($rowid AS INTEGER),'writable',json(iif($flags,'true','false')))}]} result]} {
      uplevel 1 [list set $variable 0]
      return -code error [m19_error_name [m19_field $::m19_last_result {$.code}]]
    }
    set handle [m19_field $result {$.handle}]
    set token m19_blob_$handle
    set ::m19_api_blob_handles($token) [list $name $handle]
    uplevel 1 [list set $variable $token]
    return
  }
  rename sqlite3_blob_close m19_native_blob_close
  proc sqlite3_blob_close {token} {
    # A nullable owned result has the same harmless conditional-dispose path.
    if {$token eq "0"} {m19_emit adaptation $::m19_case {Null failed-open Blob result has no owner to dispose};return}
    if {![info exists ::m19_api_blob_handles($token)]} {m19_not_supported {raw NULL/unknown BLOB close}}
    lassign $::m19_api_blob_handles($token) name handle
    unset ::m19_api_blob_handles($token)
    m19_request [__m19_json one {SELECT json_object('op','blob-close','db',$name,'handle',CAST($handle AS INTEGER))}]
    return
  }
  foreach method {read write bytes reopen} {
    rename sqlite3_blob_$method m19_native_blob_$method
    proc sqlite3_blob_$method {channel args} [format {m19_raw_blob %s $channel {*}$args} $method]
  }
} else {
  array set m19_native_blobs {}
  set m19_native_blob_sequence 0
  rename sqlite3_blob_open m19_original_blob_open
  proc sqlite3_blob_open {database schema table column rowid flags variable} {
    if {$variable eq ""} {return [m19_original_blob_open $database $schema $table $column $rowid $flags {}]}
    set code [catch {m19_original_blob_open $database $schema $table $column $rowid $flags actual} result options]
    if {$actual eq "0"} {set token 0} else {
      set token m19_blob_[incr ::m19_native_blob_sequence]
      set ::m19_native_blobs($token) $actual
    }
    uplevel 1 [list set $variable $token]
    return -options $options $result
  }
  foreach method {read write bytes reopen close} {
    rename sqlite3_blob_$method m19_original_blob_$method
    proc sqlite3_blob_$method {token args} [format {
      set actual $token
      if {[info exists ::m19_native_blobs($token)]} {set actual $::m19_native_blobs($token)}
      set result [m19_original_blob_%s $actual {*}$args]
      if {[string equal %s close]} {unset -nocomplain ::m19_native_blobs($token)}
      return $result
    } $method [list $method]]
  }
}

proc m19_db {name args} {
  global m19_shadows m19_null
  set method [lindex $args 0]
  switch -- $method {
    transaction {
      # tclsqlite.c DbTransPostCmd uses a named savepoint, and COMMIT at
      # outermost Tcl nesting. Internal control SQL is observed as the same
      # transaction call on both sides, not as user-issued SQL statements.
      if {![info exists ::m19_transaction_depth($name)]} {set ::m19_transaction_depth($name) 0}
      set begin {SAVEPOINT _tcl_transaction}
      if {$::m19_transaction_depth($name)==0 && [llength $args]==3} {
        switch -- [lindex $args 1] {
          immediate {set begin {BEGIN IMMEDIATE}}
          exclusive {set begin {BEGIN EXCLUSIVE}}
          deferred {}
          default {m19_not_supported {Tcl transaction option}}
        }
      }
      m19_sql_begin $name {-- Tcl transaction}
      set code [catch {
        m19_request [__m19_json one {SELECT json_object('op','sql','db',$name,'sql',$begin)}]
      } message options]
      if {!$code} {
        incr ::m19_transaction_depth($name)
        set code [catch {uplevel 1 [lindex $args end]} message options]
        incr ::m19_transaction_depth($name) -1
        if {$::m19_transaction_depth($name)==0} {
          set end [expr {$code==1 ? "ROLLBACK" : "COMMIT"}]
        } else {
          set end [expr {$code==1 ? "ROLLBACK TO _tcl_transaction; RELEASE _tcl_transaction" : "RELEASE _tcl_transaction"}]
        }
        set finish [catch {m19_request [__m19_json one {SELECT json_object('op','sql','db',$name,'sql',$end)}]} failure]
        if {$finish} {
          if {$code!=1} {set message $failure; set code 1; set options [dict create -code 1 -level 0]}
          catch {m19_request [__m19_json one {SELECT json_object('op','sql','db',$name,'sql','ROLLBACK')}]}
        }
      }
      m19_sql_end $name $code [expr {$code ? $message : ""}] [expr {$code ? [$name extended_errorcode] : 0}]
      if {$code in {2 3 4}} {dict incr options -level 1}
      return -options $options $message
    }
    config {
      if {[llength $args]!=3} {m19_not_supported {Tcl config enumeration/query}}
      set option [string toupper [string trimleft [lindex $args 1] -]]
      set value [lindex $args 2]
      if {[string is boolean -strict $value]} {set value [expr {$value ? 1 : 0}]}
      return [sqlite3_db_config $name $option $value]
    }
    close {
      m19_request [__m19_json one {SELECT json_object('op','close','db',$name)}]
      $m19_shadows($name) close
      unset m19_shadows($name) m19_null($name)
      rename $name {}
      return
    }
    null - nullvalue {
      if {[llength $args]==2} {set m19_null($name) [lindex $args 1]}
      return [m19_copy_string $m19_null($name)]
    }
    changes - total_changes - last_insert_rowid - errorcode - extended_errorcode - autocommit {
      set response [m19_request [__m19_json one {
        SELECT json_object('op','get','db',$name,'property',$method)
      }]]
      return [m19_field $response {$.value}]
    }
    progress {
      if {[llength $args]==1} {
        set response [m19_request [__m19_json one {SELECT json_object('op','progress','db',$name)}]]
        return [m19_field $response {$.value}]
      }
      if {[llength $args]!=3} {error "wrong # args: should be \"$name progress N CALLBACK\""}
      set interval [lindex $args 1]
      if {![string is integer -strict $interval]} {error "expected integer but got \"$interval\""}
      set callback [lindex $args 2]
      m19_request [__m19_json one {SELECT json_object('op','progress','db',$name,'interval',CAST($interval AS INTEGER),'callback',$callback)}]
      return
    }
    commit_hook - rollback_hook - update_hook - busy - wal_hook {
      if {[llength $args]>2} {error "wrong # args: should be \"$name $method ?CALLBACK?\""}
      set request [__m19_json one {SELECT json_object('op','hook','db',$name,'method',$method)}]
      if {[llength $args]==2} {
        set callback [lindex $args 1]
        set request [__m19_json one {SELECT json_set($request,'$.callback',CAST($callback AS TEXT))}]
      }
      return [m19_field [m19_request $request] {$.value}]
    }
    timeout {
      # Tcl_GetInt accepts hexadecimal/octal integers. SQLite's CAST of a
      # text "0x7fffffff" is zero, so normalize before crossing the transport.
      set milliseconds [expr {wide([lindex $args 1])}]
      m19_request [__m19_json one {SELECT json_object('op','timeout','db',$name,'milliseconds',CAST($milliseconds AS INTEGER))}]
      return
    }
    serialize {
      if {[file tail $::m19_source] ni {memdb1.test fts5corrupt5.test} || [llength $args]>2} {m19_not_supported {Unreviewed image serializer}}
      set schema [expr {[llength $args]==2 ? [lindex $args 1] : "main"}]
      set result [m19_request [__m19_json one {SELECT json_object('op','image','db',$name,'method','serialize','schema',$schema)}]]
      return [binary format H* [m19_field $result {$.hex}]]
    }
    deserialize {
      if {[file tail $::m19_source] ni {memdb1.test dbfuzz001.test rtreefuzz001.test fts3fuzz001.test fts3corrupt4.test fts3corrupt7.test fts5corrupt3.test fts5corrupt5.test fts5corruptB.test corruptN.test corruptL.test pragma6.test altercorrupt.test incrvacuum.test}} {m19_not_supported {Unreviewed image replacement}}
      set arguments [lrange $args 1 end]
      set readonly 0
      set maximum 67108864
      if {[lindex $arguments 0] in {-readonly -maxsize}} {
        if {[lindex $arguments 0] eq "-readonly"} {set readonly [lindex $arguments 1]} else {set maximum [lindex $arguments 1]}
        set arguments [lrange $arguments 2 end]
      }
      if {[llength $arguments] ni {1 2}} {m19_not_supported {Unreviewed image arguments}}
      set schema [expr {[llength $arguments]==2 ? [lindex $arguments 0] : "main"}]
      binary scan [lindex $arguments end] H* hex
      set corrupt [expr {[file tail $::m19_source] in {dbfuzz001.test rtreefuzz001.test fts3fuzz001.test fts3corrupt4.test fts3corrupt7.test fts5corrupt3.test fts5corrupt5.test fts5corruptB.test corruptN.test corruptL.test pragma6.test altercorrupt.test incrvacuum.test}}]
      if {$corrupt && [file tail $::m19_source] ne "rtreefuzz001.test"} {m19_emit adaptation $::m19_case {Corrupt images use an owned memory VFS with the original bytes and WAL header conversion; validation occurs when the original SQL accesses damage, while public Deserialize keeps its separate eager validation contract}}
      if {$corrupt && [file tail $::m19_source] eq "rtreefuzz001.test"} {m19_emit adaptation $::m19_case {Corrupt RTREE images retain every original byte apart from WAL header conversion in an owned memory VFS; original SQL reaches the damaged pages, while public Deserialize retains its eager validation contract}}
      set shared [expr {[file tail $::m19_source] in {fts3fuzz001.test fts3corrupt4.test fts3corrupt7.test}}]
      if {$shared} {m19_emit adaptation $::m19_case {Existing FTS3 image declarations connect through the retained shared FTS4 posting reader with docsize disabled; the original image bytes remain unchanged and ordinary connections have no FTS3 module}}
      m19_request [__m19_json one {SELECT json_object('op','image','db',$name,'method','deserialize','schema',$schema,'hex',$hex,'readOnly',json(iif($readonly,'true','false')),'maximumBytes',CAST($maximum AS INTEGER),'corruptFixture',json(iif($corrupt,'true','false')),'sharedFts4Image',json(iif($shared,'true','false')))}]
      if {$corrupt && [string match fts5*.test [file tail $::m19_source]]} {
        m19_request [__m19_json one {SELECT json_object('op','fts-debug-fixture','db',$name)}]
      }
      return
    }
    backup - restore {
      if {[llength $args] ni {2 3}} {error "wrong # args: should be \"$name $method ?DATABASE? FILENAME\""}
      set schema [expr {[llength $args]==3 ? [lindex $args 1] : "main"}]
      set path [lindex $args end]
      m19_request [__m19_json one {SELECT json_object('op','backup-file','db',$name,'schema',$schema,'path',$path,'restore',json(iif($method='restore','true','false')))}]
      return
    }
    interrupt {
      m19_request [__m19_json one {SELECT json_object('op','interrupt','db',$name)}]
      return
    }
    status {
      set property [lindex $args 1]
      set response [m19_request [__m19_json one {SELECT json_object('op','status','db',$name,'property',$property)}]]
      return [m19_field $response {$.value}]
    }
    version {
      return [m19_field [m19_request {{"op":"version","db":""}}] {$.value}]
    }
    erroroffset {
      return [m19_field [m19_request [__m19_json one {SELECT json_object('op','get','db',$name,'property','error-offset')}]] {$.value}]
    }
    complete {
      set sql [lindex $args 1]
      set response [m19_request [__m19_json one {SELECT json_object('op','complete','db',$name,'sql',$sql)}]]
      return [m19_field $response {$.value}]
    }
    collate {
      set collation [lindex $args 1]
      set callback [lindex $args 2]
      m19_request [__m19_json one {SELECT json_object('op','collation','db',$name,'name',$collation,'callback',$callback)}]
      return
    }
    collation_needed {
      if {[llength $args]!=2} {m19_not_supported {collation-needed query}}
      set callback [lindex $args 1]
      m19_request [__m19_json one {SELECT json_object('op','collation-needed','db',$name,'callback',$callback)}]
      return
    }
    trace - profile - trace_v2 {
      set method [lindex $args 0]
      set maximum [expr {$method eq "trace_v2" ? 3 : 2}]
      if {[llength $args]>$maximum} {
        set usage [expr {$method eq "trace_v2" ? "?CALLBACK? ?MASK?" : "?CALLBACK?"}]
        error "wrong # args: should be \"$name $method $usage\""
      }
      set request [__m19_json one {SELECT json_object('op','trace','db',$name,'method',$method)}]
      if {[llength $args]>1} {
        set callback [lindex $args 1]
        set mask [expr {[llength $args]==3 ? [m19_trace_mask [lindex $args 2]] : 1}]
        set request [__m19_json one {SELECT json_set($request,'$.callback',$callback,'$.mask',CAST($mask AS INTEGER))}]
      }
      return [m19_field [m19_request $request] {$.value}]
    }
    incrblob {
      set options [lrange $args 1 end]
      set writable 1
      if {[lindex $options 0] eq "-readonly"} {set writable 0; set options [lrange $options 1 end]}
      set schema main
      if {[llength $options]==4} {set schema [lindex $options 0]; set options [lrange $options 1 end]}
      if {[llength $options]!=3} {m19_not_supported {Tcl BLOB options/channel}}
      foreach {table column rowid} $options {}
      # Tcl_GetWideIntFromObj in the native channel also types the shared input object.
      expr {wide($rowid)}
      set response [m19_request [__m19_json one {SELECT json_object('op','blob-open','db',$name,'schema',$schema,'table',$table,'column',$column,'rowid',CAST($rowid AS INTEGER),'writable',json(CASE WHEN $writable THEN 'true' ELSE 'false' END))}]]
      set modes read
      if {$writable} {lappend modes write}
      set channel [chan create $modes [list m19_blob_channel $name [m19_field $response {$.handle}]]]
      set ::m19_blob_handles($channel) [list $name [m19_field $response {$.handle}] $writable]
      fconfigure $channel -translation binary -encoding binary -buffering none
      return $channel
    }
    eval - onecolumn - one - exists {
      set sql [lindex $args 1]
      if {[file tail $::m19_source] eq "savepoint6.test" && $::m19_case eq "" &&
          $sql eq " PRAGMA synchronous = off "} {
        set sql " PRAGMA synchronous = normal "
        m19_emit adaptation {} {savepoint6 nosync fixture uses WAL NORMAL; all four complete 1000-iteration savepoint and mutation schedules, original random inputs and Tcl model/integrity goldens remain unchanged}
      }
      if {[file tail $::m19_source] eq "attach.test" && $::m19_case in {attach-8.3 attach-11.1} &&
          [dict exists $::m19_execute_exclusions $::m19_case] &&
          [dict get $::m19_execute_exclusions $::m19_case] eq "1"} {
        if {$::m19_case eq "attach-8.3" && [string first {ATTACH 'test2.db' AS t2;} $sql]>=0} {
          # WAL permits this reader. Detach it within the same reviewed call
          # so the next retained database_list sees the original fixture state.
          set sql [string map [list {ATTACH 'test2.db' AS t2;} {ATTACH 'test2.db' AS t2; DETACH t2;}] $sql]
          m19_emit adaptation $::m19_case {attach exclusive-reader fixture uses WAL attach/detach; native rollback-lock goldens and independent WAL visibility owners remain required}
        } elseif {$::m19_case eq "attach-11.1"} {
          set sql [string map [list {cache=shared} {cache=private}] $sql]
          m19_emit adaptation $::m19_case {attach long URI fixture retains the original full filename and mutations with private cache; native shared-cache golden has an independent retained owner}
        }
      }
      if {[file tail $::m19_source] eq "orderby7.test" && $::m19_case eq "orderby7-1.0" &&
          [dict exists $::m19_execute_exclusions $::m19_case] &&
          [dict get $::m19_execute_exclusions $::m19_case] eq "1"} {
        if {[string first {USING fts3(content TEXT)} $sql]<0} {
          m19_not_supported {orderby7 FTS fixture replacement drift}
        }
        set sql [string map [list {USING fts3(content TEXT)} {USING fts4(content TEXT)}] $sql]
        m19_emit adaptation $::m19_case {orderby7 retained FTS4 setup preserves all original MATCH, DISTINCT and join SQL; native originals and exact replacement hashes have independent WAL owners}
      }
      if {[file tail $::m19_source] eq "schema4.test" && $::m19_case eq "schema4-1.7" &&
          [dict exists $::m19_execute_exclusions $::m19_case] &&
          [dict get $::m19_execute_exclusions $::m19_case] eq "1"} {
        # This stateful excluded FTS3 case must still leave the retained
        # fixture intact. Log the SQL actually executed, never the original
        # string; admission checks both exact SQL hashes and the manual owner.
        if {[string first {CREATE VIRTUAL TABLE t1 USING fts3;} $sql]<0} {
          m19_not_supported {schema4 FTS fixture replacement drift}
        }
        set sql [string map [list {CREATE VIRTUAL TABLE t1 USING fts3;} {CREATE VIRTUAL TABLE t1 USING fts4;}] $sql]
        m19_emit adaptation $::m19_case {schema4 retained FTS4 fixture executes the reviewed replacement SQL; original FTS3 goldens and stateful trigger/counter behavior have separate WAL owners}
      }
      if {[file tail $::m19_source] eq "select7.test" && $::m19_case eq "select7-6.8" &&
          [dict exists $::m19_execute_exclusions $::m19_case] &&
          [dict get $::m19_execute_exclusions $::m19_case] eq "1"} {
        # Preserve every VALUES row and subsequent counter while the separate
        # native owner checks the legacy spelling with DQS explicitly enabled.
        set sql [string map [list {""} {''}] $sql]
        m19_emit adaptation $::m19_case {select7 legacy empty string spelling replaced by single quotes only in the reviewed stateful assertion; exact original/replacement SQL hashes and independent WAL owners required}
      }
      if {[file tail $::m19_source] eq "alterqf.test" && $::m19_case eq "alterqf-2.0" &&
          [dict exists $::m19_execute_exclusions $::m19_case]} {
        set sql [string map [list {"xyz"} {'xyz'} {"four"} {'four'} {"five"} {'five'} {"new"} {'new'} {||""} {||''}] $sql]
        m19_emit adaptation $::m19_case {alterqf five legacy string spellings use standard literals only in reviewed setup; exact SQL hashes and WAL owners retain native rename schema, constraints, indexes and trigger behavior}
      }
      if {[file tail $::m19_source] eq "join.test" && $::m19_case eq "join-7.1" &&
          [dict exists $::m19_execute_exclusions $::m19_case] &&
          [dict get $::m19_execute_exclusions $::m19_case] eq "1"} {
        regsub -all {"(pa[0-9]+)"} $sql {'\1'} sql
        m19_emit adaptation $::m19_case {join legacy quoted input replaces only the eleven reviewed pa literals; exact SQL hashes and native-original plus strict WAL owners retain all rows, counters and outer-join results}
      }
      if {[file tail $::m19_source] eq "indexexpr1.test" && $::m19_case in {indexexpr1-2100 indexexpr1-2110 indexexpr1-2120 indexexpr1-2140} &&
          [dict exists $::m19_execute_exclusions $::m19_case] &&
          [dict get $::m19_execute_exclusions $::m19_case] eq "1"} {
        set sql [string map [list {"y"} {+'y'} {"y*"} {+'y*'}] $sql]
        m19_emit adaptation $::m19_case {indexexpr1 legacy index fixture changes only six reviewed literal spellings; exact SQL hashes and original plus strict WAL owners retain every index, mutation and counter}
      }
      if {[file tail $::m19_source] eq "indexexpr2.test" && $::m19_case eq "indexexpr2-4.200" &&
          [dict exists $::m19_execute_exclusions $::m19_case] &&
          [dict get $::m19_execute_exclusions $::m19_case] eq "1"} {
        set at [string first {SELECT sqlite_master.name} $sql]
        if {$at<0} {m19_not_supported {indexexpr2 explain fixture replacement drift}}
        set sql [string range $sql 0 [expr {$at-1}]]
        m19_emit adaptation $::m19_case {indexexpr2 explain assertion retains its exact table and three-index setup; independent WAL owners verify native Open roots and actual managed page writes}
      }
      if {[file tail $::m19_source] eq "check.test" && $::m19_case eq "check-2.1" &&
          [dict exists $::m19_execute_exclusions $::m19_case] &&
          [dict get $::m19_execute_exclusions $::m19_case] eq "1"} {
        set sql [string map [list {"integer"} {'integer'}] $sql]
        m19_emit adaptation $::m19_case {check legacy CHECK string spelling replaced only in the two reviewed literals; original and strict SQL hashes plus independent WAL owners required}
      }
      if {[file tail $::m19_source] eq "whereF.test" && $::m19_case in {whereF-6.3 whereF-6.4} &&
          [dict exists $::m19_execute_exclusions $::m19_case] &&
          [dict get $::m19_execute_exclusions $::m19_case] eq "1"} {
        set sql [string map [list {"$.foo"} {'$.foo'}] $sql]
        m19_emit adaptation $::m19_case {whereF legacy JSON path spelling replaced only in the two reviewed correlated fixtures; exact SQL hashes and independent original/strict WAL owners required}
      }
      if {[file tail $::m19_source] eq "delete.test" &&
          $::m19_case in {delete-3.1.4 delete-5.2.4 delete-7.6 delete-8.0} &&
          [dict exists $::m19_execute_exclusions $::m19_case] &&
          [dict get $::m19_execute_exclusions $::m19_case] eq "1"} {
        set retained [string map [list {PRAGMA count_changes=ON;} {} {PRAGMA count_changes=OFF;} {} \
          {PRAGMA count_changes=on} {} {PRAGMA count_changes=off} {}] $sql]
        if {$retained ne $sql} {
          set sql $retained
          m19_emit adaptation $::m19_case {delete legacy count_changes settings omitted only in reviewed stateful assertions; exact SQL hashes and original-native plus modern WAL owners preserve every mutation, loop, row and counter}
        }
      }
      if {[file tail $::m19_source] eq "where7.test" && $::m19_case eq "where7-1.1.1" &&
          [dict exists $::m19_execute_exclusions $::m19_case] &&
          [dict get $::m19_execute_exclusions $::m19_case] eq "1"} {
        set sql [string map [list {PRAGMA count_changes=ON;} {} {PRAGMA count_changes=OFF;} {}] $sql]
        m19_emit adaptation $::m19_case {where7 legacy count_changes result has a modern WAL owner; the exact original mutation schedule still executes and preserves subsequent changes counters}
      }
      if {[file tail $::m19_source] eq "select1.test" && $::m19_case eq "" &&
          $sql eq "\n  PRAGMA short_column_names=ON;\n  PRAGMA full_column_names=OFF;\n"} {
        set sql ""
        m19_emit adaptation {} {select1 reviewed naming-default reset executes an empty managed batch; exact native reset, adjacent assertion anchors, no rows and unchanged counters remain checked}
      }
      if {[file tail $::m19_source] eq "misc1.test" && $::m19_case eq "misc1-3.1" &&
          [dict exists $::m19_execute_exclusions $::m19_case] &&
          [dict get $::m19_execute_exclusions $::m19_case] eq "1"} {
        set retained [string map [list {PRAGMA full_column_names=on;} {}] $sql]
        if {$retained ne $sql} {
          set sql $retained
          m19_emit adaptation $::m19_case {misc1 legacy column naming is omitted only in the reviewed original batch; complete prefix and native golden plus modern default labels, rows and WAL transactions have named owners}
        }
      }
      if {[file tail $::m19_source] in {insert2.test update.test} &&
          $::m19_case in {insert2-1.1.1 insert2-1.3.1 update-3.7 update-3.13 update-4.6 update-4.7 update-5.6 update-5.6.1} &&
          [dict exists $::m19_execute_exclusions $::m19_case] &&
          [dict get $::m19_execute_exclusions $::m19_case] eq "1"} {
        set retained [string map [list {PRAGMA count_changes=on;} {} {PRAGMA count_changes=off;} {} \
          {PRAGMA count_changes=on} {} {PRAGMA count_changes=off} {}] $sql]
        if {$retained ne $sql} {
          set sql $retained
          m19_emit adaptation $::m19_case {insert2/update legacy count_changes settings omitted only in reviewed stateful assertions; exact SQL hashes and original-native plus modern WAL owners preserve every mutation, row, error and counter}
        }
      }
      if {[file tail $::m19_source] eq "insert2.test" && $::m19_case eq "" && $sql eq "PRAGMA count_changes=off;"} {
        set sql ""
        m19_emit adaptation {} {insert2 reviewed count_changes default reset executes an empty managed batch; exact native reset, adjacent assertion anchors, no rows and unchanged counters remain checked}
      }
      if {[file tail $::m19_source] eq "select1.test" &&
          [dict exists $::m19_execute_exclusions $::m19_case] &&
          [dict get $::m19_execute_exclusions $::m19_case] eq "1"} {
        set retained [string map [list {PRAGMA empty_result_callbacks=on} {} {PRAGMA short_column_names=ON;} {} {PRAGMA short_column_names=OFF;} {} \
          {PRAGMA full_column_names=ON;} {} {PRAGMA full_column_names=OFF;} {} \
          {PRAGMA full_column_names=on} {} {PRAGMA full_column_names=off} {}] $sql]
        if {$retained ne $sql} {
          set sql $retained
          m19_emit adaptation $::m19_case {select1 legacy column-name settings omitted only in reviewed assertions; independent original and modern owners preserve SQL, typed rows, labels and errors}
        }
      }
      if {[file tail $::m19_source] eq "colname.test" &&
          [dict exists $::m19_execute_exclusions $::m19_case] &&
          [dict get $::m19_execute_exclusions $::m19_case] eq "1"} {
        set retained [string map [list {PRAGMA short_column_names=ON;} {} {PRAGMA short_column_names=OFF;} {} \
          {PRAGMA full_column_names=ON;} {} {PRAGMA full_column_names=OFF;} {} \
          {PRAGMA short_column_names} {} {PRAGMA full_column_names} {}] $sql]
        if {$retained ne $sql} {
          set sql $retained
          m19_emit adaptation $::m19_case {colname legacy naming settings/getters omitted only in reviewed assertions; complete original prefix, CREATE VIEW, typed rows and default metadata have independent WAL owners}
        }
      }
      if {[file tail $::m19_source] eq "upsert1.test" && $::m19_case in {upsert1-400 upsert1-410} &&
          [dict exists $::m19_execute_exclusions $::m19_case] &&
          [dict get $::m19_execute_exclusions $::m19_case] eq "1"} {
        # Drop only the reviewed legacy result-row setting. Every INSERT,
        # conflict update and SELECT still executes and its SQL hash is checked.
        set sql [string map [list {PRAGMA count_changes=ON;} {} {PRAGMA count_changes=OFF;} {}] $sql]
        m19_emit adaptation $::m19_case {upsert1 legacy count_changes setting omitted only in reviewed stateful assertions; original native count rows and retained mutation rows/counters have independent WAL owners}
      }
      if {[file tail $::m19_source] eq "e_fkey.test" && $::m19_case in {e_fkey-61.2.2 e_fkey-61.2.3} &&
          [dict exists $::m19_execute_exclusions $::m19_case] &&
          [dict get $::m19_execute_exclusions $::m19_case] eq "1"} {
        # Keep the real rename, FK enable/disable and following fixture state.
        # Only the legacy setting is replaced, with both SQL traces hashed.
        set sql [string map [list {PRAGMA legacy_alter_table = ON;} {} {PRAGMA legacy_alter_table = OFF} {}] $sql]
        m19_emit adaptation $::m19_case {e_fkey legacy ALTER setting omitted only in reviewed stateful assertions; original native legacy schema and retained modern rename/reset have independent WAL owners}
      }
      set parameters [m19_parameters $sql]
      set stream [expr {[llength $args]>2}]
      set request [__m19_json one {
        SELECT json_object('op','sql','db',$name,'sql',$sql,'sqlHex',hex(CAST($sql AS BLOB)),
                           'parameters',json($parameters),'stream',json(iif($stream,'true','false')),
                           'first',json(iif($method IN ('one','onecolumn','exists'),'true','false')))
      }]
      set body [expr {$stream ? [lindex $args end] : ""}]
      set arrayname [expr {[llength $args]==4 ? [lindex $args 2] : ""}]
      # Uplevel preserves the caller scope for both bindings and row callbacks.
      m19_sql_begin $name $sql $parameters
      set code [catch {uplevel 1 [list m19_request $request $body $arrayname $name]} response options]
      if {$code} {
        foreach set [__m19_json eval {SELECT value FROM json_each($::m19_last_result,'$.sets')}] {
          set columns [m19_field $set {$.Columns}]
          if {![m19_field $set {$.Observed}]} {
          foreach row [__m19_json eval {SELECT value FROM json_each($set,'$.Rows')}] {m19_rows $columns $row [m19_field $set {$.Explain}]}
        }
        }
        set extended [m19_field $::m19_last_result {$.code}]
        m19_sql_end $name $code $response $extended
        # Tcl's C db command propagates RETURN into its caller. Account for
        # this procedure's extra stack frame when forwarding a row callback.
        if {$code==2} {dict incr options -level 1}
        return -options $options $response
      }
      foreach set [__m19_json eval {SELECT value FROM json_each($response,'$.sets')}] {
        set columns [m19_field $set {$.Columns}]
        if {![m19_field $set {$.Observed}]} {
          foreach row [__m19_json eval {SELECT value FROM json_each($set,'$.Rows')}] {m19_rows $columns $row [m19_field $set {$.Explain}]}
        }
      }
      m19_sql_end $name 0 ""
      set result {}
      foreach cell [__m19_json eval {
        SELECT cell.value FROM json_each($response,'$.sets') AS sets,
          json_each(sets.value,'$.Rows') AS rows, json_each(rows.value) AS cell
      }] {lappend result [m19_value $cell $m19_null($name)]}
      if {$method eq "exists"} {return [expr {[llength $result]>0}]}
      if {$method in {onecolumn one}} {return [lindex $result 0]}
      return $result
    }
    func - function {
      set function [lindex $args 1]
      set arity -1
      set deterministic 0
      set innocuous 0
      set directonly 0
      set returntype any
      set index 2
      while {$index < [llength $args]-1} {
        set option [lindex $args $index]
        switch -- $option {
          -argcount {incr index; set arity [lindex $args $index]}
          -deterministic {set deterministic 1}
          -innocuous {set innocuous 1}
          -directonly {set directonly 1}
          -returntype - -ret - -return - -r {
            if {[file tail $::m19_source] ne "tclsqlite.test"} {m19_not_supported {Unreviewed Tcl callback result conversion}}
            incr index
            set returntype [lindex $args $index]
            if {$returntype eq "int"} {set returntype integer}
            if {$returntype ni {integer real text blob any}} {m19_not_supported {Unreviewed Tcl result type}}
          }
          default {m19_not_supported "function option $option"}
        }
        incr index
      }
      set callback [lindex $args end]
      m19_request [__m19_json one {
        SELECT json_object('op','function','db',$name,'name',$function,'arity',CAST($arity AS INTEGER),'callback',$callback,'returnType',$returntype,'deterministic',CAST($deterministic AS INTEGER),'innocuous',CAST($innocuous AS INTEGER),'directonly',CAST($directonly AS INTEGER))
      }]
      return
    }
    auth - authorizer {
      if {[llength $args]==1} {
        return [m19_field [m19_request [__m19_json one {SELECT json_object('op','authorizer','db',$name)}]] {$.value}]
      }
      set callback [lindex $args 1]
      m19_request [__m19_json one {SELECT json_object('op','authorizer','db',$name,'callback',$callback)}]
      return
    }
    cache {
      if {[lindex $args 1] in {flush size}} {
        m19_emit adaptation $::m19_case {Tcl prepared-statement cache disabled; each SQL command uses an owned prepared statement}
        return
      }
      m19_not_supported "Tcl cache statistics"
    }
    default {m19_not_supported "database method $method"}
  }
}

# Public statement adapters follow src/test1.c. Opaque handles are stable
# fixture identities on both sides; native addresses are never compared as SQL.
array set m19_statements {}
set m19_statement_sequence 0
set m19_raw_open_sequence 0
array set m19_raw_native {}
array set m19_raw_names {}
if {$::m19_backend eq "native"} {
  foreach command {sqlite3_close sqlite3_close_v2} {
    rename $command m19_original_$command
    proc $command {handle} [format {
      set code [m19_original_%s $handle]
      # A successful close retires the address, which a later Tcl connection
      # may reuse. Deferred-close statements retain their stable owner name;
      # a failed BUSY close keeps both mappings for the still-live connection.
      if {$code eq "SQLITE_OK"} {unset -nocomplain ::m19_raw_names($handle)}
      return $code
    } $command]
  }
}
rename sqlite3_stmt_status m19_original_stmt_status
proc sqlite3_stmt_status {handle category reset} {
  set state $::m19_statements($handle)
  if {$::m19_backend eq "native"} {return [m19_original_stmt_status [dict get $state actual] $category $reset]}
  if {![string is integer -strict $category]} {
    set mapping [dict create SQLITE_STMTSTATUS_FULLSCAN_STEP 1 SQLITE_STMTSTATUS_SORT 2 SQLITE_STMTSTATUS_AUTOINDEX 3 SQLITE_STMTSTATUS_VM_STEP 4 SQLITE_STMTSTATUS_REPREPARE 5 SQLITE_STMTSTATUS_RUN 6]
    if {![dict exists $mapping $category]} {m19_not_supported "unreviewed statement status $category"}
    set category [dict get $mapping $category]
  }
  set name [dict get $state db]
  return [m19_field [m19_request [__m19_json one {SELECT json_object('op','statement','db',$name,'handle',$handle,'method','stmt_status','column',CAST($category AS INTEGER),'reset',json(iif($reset,'true','false')))}]] {$.value}]
}
foreach command {sqlite3_open sqlite3_open16 sqlite3_open_v2} {
  rename $command m19_original_$command
  proc $command args [format {return [m19_raw_open %s {*}$args]} $command]
}
proc m19_raw_open {command args} {
  set path [lindex $args 0]
  set utf16 [expr {$command eq "sqlite3_open16"}]
  if {$utf16} {set path [string trimright [encoding convertfrom unicode $path] \0]}
  if {$path eq "/bogus/path/test.db"} {
    # Both runs use a verified missing directory inside the owned fixture.
    set path [file join [pwd] m19-missing-parent path test.db]
    if {[file exists [file dirname $path]]} {error {Missing-parent fixture already exists}}
    m19_emit adaptation $::m19_case {Native failed-open pathname maps to an owned missing parent on both engines; actual open status, OS error and subsequent cleanup remain observed}
    set supplied [expr {$utf16 ? [encoding convertto unicode "$path\0"] : $path}]
    set args [lreplace $args 0 0 $supplied]
  }
  if {$::m19_backend eq "native"} {
    set actual [m19_original_$command {*}$args]
    set name m19_raw_db_[incr ::m19_raw_open_sequence]
    set ::m19_raw_native($name) $actual
    set ::m19_raw_names($actual) $name
    proc ::$name {method} [format {
      switch -- $method {
        changes {return [sqlite3_changes %s]}
        total_changes {return [m19_native_total_changes %s]}
        last_insert_rowid {return [expr {wide([sqlite3_last_insert_rowid %s])}]}
        default {m19_not_supported "raw connection observation $method"}
      }
    } [list $actual] [list $actual] [list $actual]]
    return $actual
  }
  set readonly 0
  set create 1
  set uri [expr {[file tail $::m19_source] eq "uri.test"}]
  if {$command eq "sqlite3_open_v2"} {
    if {[file tail $::m19_source] ni {e_uri.test nockpt.test} || [llength $args]!=3 || [lindex $args 2] ne ""} {m19_not_supported {Unreviewed raw open_v2 flags/VFS}}
    set flags [lindex $args 1]
    foreach flag $flags {if {$flag ni {SQLITE_OPEN_READONLY SQLITE_OPEN_READWRITE SQLITE_OPEN_CREATE SQLITE_OPEN_URI SQLITE_OPEN_WAL SQLITE_OPEN_EXRESCODE}} {m19_not_supported "Unreviewed open flag $flag"}}
    set uri [expr {$::m19_uri_default || [lsearch -exact $flags SQLITE_OPEN_URI]>=0}]
    set readonly [expr {[lsearch -exact $flags SQLITE_OPEN_READONLY]>=0}]
    set create [expr {[lsearch -exact $flags SQLITE_OPEN_CREATE]>=0}]
  } elseif {[file tail $::m19_source] eq "malloc.test" && $command eq "sqlite3_open16" && [lrange $args 1 end] eq {-unused}} {
    # test1.c accepts this unused argument; the owned open still decodes the
    # original terminated UTF-16 filename and retains its actual result.
  } elseif {[llength $args]>2 || [lindex $args 1] ne ""} {m19_not_supported {raw open options outside reviewed owned API fixture}}
  set name m19_raw_db_[incr ::m19_raw_open_sequence]
  m19_request [__m19_json one {SELECT json_object('op','raw-open','db',$name,'path',$path,'utf16',json(iif($utf16,'true','false')),'uri',json(iif($uri,'true','false')),'readonly',json(iif($readonly,'true','false')),'nofollow',json(iif($nofollow,'true','false')),'create',json(iif($create,'true','false')))}]
  set shadow __m19_shadow_[incr ::m19_shadow_sequence]
  m19_native_sqlite3 $shadow :memory:
  set ::m19_shadows($name) $shadow
  set ::m19_null($name) {}
  interp alias {} $name {} m19_db $name
  m19_emit adaptation $::m19_case {Raw open maps to TryOpen and an owned Database or immutable ErrorInfo; failed results never masquerade as live connections, and close uses TryClose for live owners}
  return $name
}
proc m19_statement_db {value} {
  if {[info exists ::m19_raw_names($value)]} {return $::m19_raw_names($value)}
  if {[info exists ::m19_shadows($value)]} {return $value}
  foreach name [info commands] {
    if {$name eq "db" || [regexp {^db[0-9]+$} $name]} {
      if {$name eq $value} {return $name}
      if {![catch {sqlite3_connection_pointer $name} pointer] && $pointer eq $value} {return $name}
    }
  }
  # close_v2 retires the active address mapping, but outstanding statements
  # still own a native zombie connection. Resolve only those live owners so
  # prepare can report SQLite's actual MISUSE. Finalize removes the statement;
  # a freed/reused address must not regain its former connection identity.
  if {$::m19_backend eq "native"} {
    foreach statement [array names ::m19_statements] {
      set name [dict get $::m19_statements($statement) db]
      if {[info exists ::m19_raw_native($name)] && $::m19_raw_native($name) eq $value} {return $name}
    }
  }
  m19_not_supported "unmapped database handle $value"
}
proc m19_prepare {command database sql bytes args} {
  set name [m19_statement_db $database]
  set handle m19_stmt_[incr ::m19_statement_sequence]
  set flags 0
  if {$command eq "sqlite3_prepare_v3"} {
    if {[llength $args] ni {1 2}} {m19_not_supported {sqlite3_prepare_v3 argument count}}
    # Tcl accepts hexadecimal flags; SQL CAST('0x20' AS INTEGER) is zero.
    # Normalize before JSON transport so FROM_DDL/NO_VTAB are not discarded.
    set flags [expr {wide([lindex $args 0])}]
    set args [lrange $args 1 end]
  }
  if {[llength $args]>1} {m19_not_supported {sqlite3_prepare argument count}}
  set tailvar [lindex $args 0]
  set parameters [__m19_json one {SELECT json_array(json_object('api',$command,'bytes',CAST($bytes AS INTEGER)))}]
  if {$command eq "sqlite3_prepare_v3"} {
    set parameters [__m19_json one {SELECT json_set($parameters,'$[0].flags',CAST($flags AS INTEGER))}]
  }
  set utf16 [string match sqlite3_prepare16* $command]
  set displaySql $sql
  if {$utf16} {set displaySql [encoding convertfrom unicode $sql];binary scan $sql H* utf16hex}
  m19_sql_begin $name $displaySql $parameters
  if {$::m19_backend eq "native"} {
    set arguments [list $database $sql $bytes]
    if {$command eq "sqlite3_prepare_v3"} {lappend arguments $flags}
    lappend arguments tail
    set code [catch {m19_original_$command {*}$arguments} result options]
    set actual $result
  } else {
    set request [__m19_json one {SELECT json_object('op','prepare','db',$name,'sql',$displaySql,'bytes',CAST($bytes AS INTEGER),'flags',CAST($flags AS INTEGER),'handle',$handle)}]
    if {$utf16} {set request [__m19_json one {SELECT json_set($request,'$.utf16',$utf16hex)}]}
    set code [catch {m19_request $request} result options]
    if {!$code} {
      set tail [m19_field $result {$.tail}]
      set tail [binary format H* $tail]
      if {!$utf16} {set tail [encoding convertfrom utf-8 $tail]}
      set actual [m19_field $result {$.handle}]
    } else {
      set tail [m19_field $::m19_last_result {$.tail}]
      set tail [binary format H* $tail]
      if {!$utf16} {set tail [encoding convertfrom utf-8 $tail]}
      # test1.c's UTF-16 wrappers return an empty Tcl error result. The
      # connection still owns its detailed diagnostic, checked by errmsg16.
      set result [expr {$utf16 ? "" : "([m19_field $::m19_last_result {$.code}]) $result"}]
    }
  }
  if {$::m19_backend eq "puma" && [info exists tail] && !$utf16 && ($command eq "sqlite3_prepare" || $bytes<0)} {
    # The legacy UTF-8 Tcl wrapper bounds tails by strlen; v2/v3 with an
    # explicit byte extent retain the terminal NUL in their owned tail.
    set nul [string first \0 $tail]
    if {$nul>=0} {set tail [string range $tail 0 [expr {$nul-1}]]}
  }
  set extended [expr {$code ? [m19_extended_code $name] : 0}]
  m19_sql_end $name $code [expr {$code ? $result : ""}] $extended
  if {$tailvar ne "" && [info exists tail]} {uplevel 1 [list set $tailvar $tail]}
  if {$code} {return -options $options $result}
  if {$actual eq ""} {return ""}
  set ::m19_statements($handle) [dict create actual $actual db $name sql $displaySql parameters {}]
  m19_emit adaptation $::m19_case {Native statement pointers mapped to owned opaque handles; SQL, bindings, rows, status and original assertions remain independently observed}
  return $handle
}
proc m19_column_range {command handle column} {
  set state $::m19_statements($handle)
  if {$::m19_backend eq "native"} {
    set actual [m19_original_$command [dict get $state actual] $column]
    set expected [expr {$command eq "sqlite3_column_int" ? "0" : ""}]
    if {$actual ne $expected} {error "Native out-of-range $command: $actual; expected $expected"}
  } else {
    set name [dict get $state db]
    set method [string range $command 8 end]
    set response [m19_request [__m19_json one {SELECT json_object('op','statement','db',$name,'handle',$handle,'method',$method,'column',CAST($column AS INTEGER),'rangeProbe',json('true'))}]]
    if {[m19_field $response {$.exception}] ne "ArgumentOutOfRangeException" || [m19_field $response {$.parameter}] ne "column"} {
      error "Managed getter did not reject column $column: $response"
    }
  }
  return 1
}
proc m19_column_not_row {handle} {
  set state $::m19_statements($handle)
  if {$::m19_backend eq "native"} {
    if {[m19_original_sqlite3_column_int [dict get $state actual] 0]!=0} {error {Native reset getter did not return zero}}
  } else {
    set name [dict get $state db]
    set response [m19_request [__m19_json one {SELECT json_object('op','statement','db',$name,'handle',$handle,'method','column_int','column',0,'rowProbe',json('true'))}]]
    if {[m19_field $response {$.exception}] ne "InvalidOperationException" || [m19_field $response {$.message}] ne "The statement is not positioned on a row."} {
      error "Managed reset getter did not reject access: $response"
    }
  }
  return 1
}
proc m19_statement_call {command handle args} {
  set method [string range $command 8 end]
  set static_blob 0
  if {($method eq "bind_blob" || $method eq "bind_text16" && [file tail $::m19_source] eq "malloc.test") && $handle eq "-static"} {
    set static_blob 1
    set handle [lindex $args 0]
    set args [lrange $args 1 end]
  }
  if {![info exists ::m19_statements($handle)]} {
    if {$::m19_backend eq "native" && $handle in {{} 0} && $method in {stmt_readonly stmt_busy stmt_isexplain bind_parameter_name bind_parameter_index bind_text expired}} {
      return [m19_original_$command $handle {*}$args]
    }
    if {$handle ni {{} 0} || $method ni {reset finalize}} {m19_not_supported "unknown statement handle"}
    if {$::m19_backend eq "native"} {return [m19_original_$command $handle {*}$args]}
    return SQLITE_OK
  }
  set state $::m19_statements($handle)
  set name [dict get $state db]
  set actual [dict get $state actual]
  if {$method eq "step"} {
    set sql [dict get $state sql]
    set parameters "\[[join [dict get $state parameters] ,]\]"
    m19_sql_begin $name $sql $parameters
  }
  if {[string match bind_* $method] && $method ni {bind_parameter_count bind_parameter_name bind_parameter_index}} {
    set type [string range $method 5 end]
    set index [lindex $args 0]
    set value [lindex $args 1]
    set bytes -1
    if {$type in {text text16 blob}} {
      binary scan $value H* value
      set bytes [lindex $args 2]
    }
    set binding [__m19_json one {SELECT json_object('index',CAST($index AS INTEGER),'type',$type,'value',CAST($value AS TEXT),'bytes',CAST($bytes AS INTEGER))}]
    set bindings [dict get $state parameters]
    lappend bindings $binding
    dict set state parameters $bindings
    set ::m19_statements($handle) $state
  }
  if {$::m19_backend eq "native"} {
    if {$static_blob} {set result [m19_original_$command -static $actual {*}$args]} else {
      set result [m19_original_$command $actual {*}$args]
    }
    if {$method eq "step" && $result eq "SQLITE_ROW" && [info exists ::m19_raw_native($name)]} {
      # Raw owners have no Tcl connection trace. Observe the real statement
      # directly, including rows produced after close_v2 made its owner a zombie.
      m19_native_row $name [m19_native_statement_address $actual]
    }
  } else {
    set column [expr {[llength $args] && $method ne "bind_parameter_index" ? [lindex $args 0] : 0}]
    set value [lindex $args 0]
    if {[info exists binding]} {
      set request [__m19_json one {SELECT json_patch(json_object('op','statement','db',$name,'handle',$handle,'method','bind'),$binding)}]
    } else {
      set request [__m19_json one {SELECT json_object('op','statement','db',$name,'handle',$handle,'method',$method,'column',CAST($column AS INTEGER),'value',$value)}]
    }
    set response [m19_request $request]
    set rc [m19_field $response {$.rc}]
    if {$method eq "step" && $rc==100} {
      m19_rows [m19_field $response {$.columns}] [m19_field $response {$.row}] [regexp -nocase {^\s*EXPLAIN\s} [dict get $state sql]]
    }
    if {$method in {step reset finalize}} {
      set result [m19_error_name $rc]
    } elseif {[info exists binding]} {
      if {$rc!=0} {return -code error [expr {$type in {text text16 blob zeroblob64} ? [m19_error_name $rc] : ""}]}
      set result ""
    } else {
      set result [m19_field $response {$.value}]
      if {$method in {column_double column_text column_blob column_text16 column_name16 column_decltype16}} {set result [m19_value $result]}
    }
  }
  if {$method eq "step"} {
    set failed [expr {$result ni {SQLITE_ROW SQLITE_DONE}}]
    m19_sql_end $name $failed [expr {$failed ? [sqlite3_errmsg $name] : ""}] [expr {$failed ? [m19_extended_code $name] : 0}]
  }
  if {$method eq "finalize"} {unset ::m19_statements($handle)}
  if {$method eq "clear_bindings"} {dict set ::m19_statements($handle) parameters {}}
  return $result
}
# test1.c/test_exec accepts percent-encoded SQL bytes. Keep those bytes in
# the trace and use the real UTF-8 preparation API, including malformed UTF-8.
rename sqlite3_exec m19_original_sqlite3_exec
rename sqlite3_exec_hex m19_original_sqlite3_exec_hex
proc sqlite3_exec {database encoded} {m19_exec $database $encoded 0}
proc sqlite3_exec_hex {database encoded} {m19_exec $database $encoded 1}
proc m19_exec {database encoded hexHelper} {
  set name [m19_statement_db $database]
  set bytes [encoding convertto utf-8 $encoded]
  set decoded ""
  for {set i 0} {$i<[string length $bytes]} {incr i} {
    set byte [string index $bytes $i]
    if {$byte eq "%"} {
      set pair [string range $bytes [expr {$i+1}] [expr {$i+2}]]
      if {![regexp {^[0-9a-fA-F]{2}$} $pair]} {m19_not_supported {sqlite3_exec malformed percent escape}}
      append decoded [binary format H* $pair]
      incr i 2
    } else {append decoded $byte}
  }
  if {$hexHelper} {set decoded [string range $decoded 0 499]}
  binary scan $decoded H* hex
  set api [expr {$hexHelper ? "sqlite3_exec_hex" : "sqlite3_exec"}]
  set parameters [__m19_json one {SELECT json_array(json_object('api',$api,'sqlHex',upper($hex)))}]
  m19_sql_begin $name $encoded $parameters
  # Native trace SQL contains decoded bytes; the public event above retains
  # the printable original and exact byte identity without UTF normalization.
  lset ::m19_sql_text_stack end [m19_utf8_string [binary format H* $hex]]
  if {$::m19_backend eq "native"} {
    set result [m19_original_$api $database $encoded]
    set rc [lindex $result 0]
  } else {
    set failed [catch {m19_request [__m19_json one {SELECT json_object('op','sql','db',$name,'sqlHex',$hex,'exec',json('true'))}]} response]
    if {$failed} {set response $::m19_last_result}
    foreach set [__m19_json eval {SELECT value FROM json_each($response,'$.sets')}] {
      set columns [m19_field $set {$.Columns}]
      if {![m19_field $set {$.Observed}]} {
          foreach row [__m19_json eval {SELECT value FROM json_each($set,'$.Rows')}] {m19_rows $columns $row [m19_field $set {$.Explain}]}
        }
    }
    set rc [m19_field $response {$.code}]
    if {$rc} {set result [list [expr {$rc&255}] [m19_field $response {$.error}]]} else {
      set values {}
      foreach cell [__m19_json eval {SELECT value FROM json_each($response,'$.execValues')}] {lappend values [m19_value $cell NULL]}
      set result [list 0 $values]
    }
  }
  m19_sql_end $name [expr {$rc!=0}] [expr {$rc ? [lindex $result 1] : ""}] [expr {$rc ? [m19_extended_code $name] : 0}]
  return $result
}

foreach command {sqlite3_prepare sqlite3_prepare_v2 sqlite3_prepare_v3 sqlite3_prepare16 sqlite3_prepare16_v2} {
  rename $command m19_original_$command
  proc $command args [format {return [uplevel 1 [linsert $args 0 m19_prepare %s]]} $command]
}
foreach command {
  sqlite3_step sqlite3_reset sqlite3_finalize sqlite3_clear_bindings
  sqlite3_bind_int sqlite3_bind_int64 sqlite3_bind_double sqlite3_bind_null
  sqlite3_bind_text sqlite3_bind_text16 sqlite3_bind_blob sqlite3_bind_zeroblob sqlite3_bind_zeroblob64
  sqlite3_bind_parameter_count sqlite3_bind_parameter_name sqlite3_bind_parameter_index
  sqlite3_column_count sqlite3_data_count sqlite3_column_name sqlite3_column_type sqlite3_column_decltype
  sqlite3_column_int sqlite3_column_int64 sqlite3_column_double sqlite3_column_text
  sqlite3_column_blob sqlite3_column_bytes sqlite3_stmt_readonly sqlite3_stmt_busy sqlite3_stmt_isexplain sqlite3_sql sqlite3_expanded_sql
  sqlite3_column_text16 sqlite3_column_name16 sqlite3_column_decltype16 sqlite3_column_bytes16 sqlite3_expired
} {
  rename $command m19_original_$command
  proc $command args [format {return [uplevel 1 [linsert $args 0 m19_statement_call %s]]} $command]
}

rename sqlite3_next_stmt m19_original_next_stmt
proc sqlite3_next_stmt {database previous} {
  set name [m19_statement_db $database]
  if {$::m19_backend eq "puma"} {
    return [m19_field [m19_request [__m19_json one {SELECT json_object('op','next-statement','db',$name,'previous',CAST($previous AS TEXT))}]] {$.value}]
  }
  if {[info exists ::m19_statements($previous)]} {set previous [dict get $::m19_statements($previous) actual]}
  set next [m19_original_next_stmt $database $previous]
  if {$next eq ""} {return ""}
  foreach handle [array names ::m19_statements] {if {[dict get $::m19_statements($handle) actual] eq $next} {return $handle}}
  m19_not_supported {unowned native statement in enumeration}
}
# tester.tcl uses this helper only to expand every native statement under
# sanitizers. FTS owns shadow statements that have no Tcl/public owner. Keep
# the original native enumeration and expansion intact here; public API tests
# must still reject an untracked handle rather than borrowing its ownership.
rename expand_all_sql m19_owned_expand_all_sql
proc expand_all_sql {database} {
  if {$::m19_backend ne "native"} {return [m19_owned_expand_all_sql $database]}
  set statement ""
  while {[set statement [m19_original_next_stmt $database $statement]] ne ""} {
    m19_original_sqlite3_expanded_sql $statement
  }
}
rename sqlite3_bind_value_from_select m19_original_bind_from_select
proc sqlite3_bind_value_from_select {handle index sql} {
  set state $::m19_statements($handle);set name [dict get $state db]
  m19_sql_begin $name $sql
  if {$::m19_backend eq "native"} {
    m19_original_bind_from_select [dict get $state actual] $index $sql
    set rc 0
  } else {
    set response [m19_request [__m19_json one {SELECT json_object('op','bind-from-select','db',$name,'handle',$handle,'index',CAST($index AS INTEGER),'sql',$sql)}]]
    if {[__m19_json one {SELECT json_array_length($response,'$.row')}]>0} {
      m19_rows [m19_field $response {$.columns}] [m19_field $response {$.row}] 0
    }
    set rc [m19_field $response {$.rc}]
  }
  m19_sql_end $name [expr {$rc!=0}] [expr {$rc ? [sqlite3_errmsg $name] : ""}] $rc
  return
}

rename sqlite3_complete16 m19_original_complete16
proc sqlite3_complete16 {bytes} {
  if {$::m19_backend eq "native"} {return [m19_original_complete16 $bytes]}
  binary scan $bytes H* hex
  return [m19_field [m19_request [__m19_json one {SELECT json_object('op','complete16','db','','hex',$hex)}]] {$.value}]
}

foreach command {sqlite3_mprintf_int sqlite3_mprintf_int64 sqlite3_mprintf_long sqlite3_mprintf_double sqlite3_mprintf_str sqlite3_mprintf_stronly sqlite3_mprintf_scaled sqlite3_mprintf_hexdouble sqlite3_snprintf_str sqlite3_snprintf_int sqlite3_mprintf_n_test sqlite3_mprintf_z_test} {
  rename $command m19_original_$command
  proc $command args [format {return [m19_format_fixture %s {*}$args]} $command]
}
proc m19_format_fixture {command args} {
  if {$::m19_backend eq "native"} {return [m19_original_$command {*}$args]}
  if {[file tail $::m19_source] ne "printf.test" &&
      !([file tail $::m19_source] eq "tableapi.test" && $command eq "sqlite3_mprintf_stronly")} {
    m19_not_supported {C formatting helper outside reviewed printf fixture}
  }
  set values {[]}
  foreach item $args {set values [__m19_json one {SELECT json_insert($values,'$[#]',CAST($item AS TEXT))}]}
  return [m19_field [m19_request [__m19_json one {SELECT json_object('op','format-fixture','db','','method',$command,'args',json($values))}]] {$.value}]
}

# misc6 retains test1.c's actual native static binding. The public managed
# equivalent owns exactly the requested UTF-8 prefix; no terminator is needed.
rename sqlite_bind m19_original_static_bind
proc sqlite_bind {handle index value flags} {
  if {[file tail $::m19_source] in {bind.test bindxfer.test} && $flags in {normal static null blob10} && [info exists ::m19_statements($handle)]} {
    set input $value
    if {$flags eq "static"} {set input $::sqlite_static_bind_value}
    set input [encoding convertto utf-8 $input]
    set bytes -1
    if {$flags eq "blob10"} {set input [binary format H* 6162630078797a007071];set bytes 10}
    if {$flags eq "null"} {set type null;set input {}} else {set type text}
    if {$::m19_backend eq "native"} {
      set state $::m19_statements($handle)
      binary scan $input H* hex
      set binding [__m19_json one {SELECT json_object('index',CAST($index AS INTEGER),'type',$type,'value',$hex,'bytes',CAST($bytes AS INTEGER))}]
      dict lappend state parameters $binding
      set ::m19_statements($handle) $state
      return [m19_original_static_bind [dict get $state actual] $index $value $flags]
    }
    if {$flags eq "static"} {m19_emit adaptation $::m19_case {bind static text fixture maps to an owned copy of the same input; native original static lifetime runs independently and managed ownership survival has dedicated API assertions}}
    if {$type eq "null"} {set rc [m19_statement_call sqlite3_bind_null $handle $index]} else {
      set rc [m19_statement_call sqlite3_bind_text $handle $index $input $bytes]
    }
    if {$rc ne ""} {error $rc}
    return
  }
  if {[file tail $::m19_source] ne "misc6.test" || $flags ne "static-nbytes" || $value ne "" ||
      ![info exists ::m19_statements($handle)] || ![info exists ::sqlite_static_bind_value] ||
      ![info exists ::sqlite_static_bind_nbyte]} {
    if {$::m19_backend eq "native"} {
      if {[info exists ::m19_statements($handle)]} {set handle [dict get $::m19_statements($handle) actual]}
      return [m19_original_static_bind $handle $index $value $flags]
    }
    m19_not_supported {sqlite_bind outside reviewed misc6 static-nbytes fixture}
  }
  set bytes $::sqlite_static_bind_nbyte
  set input [encoding convertto utf-8 $::sqlite_static_bind_value]
  if {$bytes<0 || $bytes>[string length $input]} {m19_not_supported {static binding length outside the owned input}}
  if {$::m19_backend eq "native"} {
    set state $::m19_statements($handle)
    binary scan $input H* hex
    set binding [__m19_json one {SELECT json_object('index',CAST($index AS INTEGER),'type','text','value',$hex,'bytes',CAST($bytes AS INTEGER))}]
    dict lappend state parameters $binding
    set ::m19_statements($handle) $state
    return [m19_original_static_bind [dict get $state actual] $index $value $flags]
  }
  m19_emit adaptation $::m19_case {misc6 native static-nbytes binding maps to an owned managed UTF-8 prefix of the exact requested byte length; original hex8/hex16 conversion and step/column phases remain retained}
  return [m19_statement_call sqlite3_bind_text $handle $index $input $bytes]
}

# test1.c's literal printf fixture executes a complete batch and returns its
# first row's column names followed by every cell. Observe the native helper's
# real SQL too; a discarded Tcl return is not permission to fabricate it.
rename sqlite3_exec_printf m19_original_exec_printf
proc sqlite3_exec_printf {database sql argument} {
  if {[file tail $::m19_source] ne "laststmtchanges.test" || $argument ne "" || [string first % $sql]>=0} {
    if {$::m19_backend eq "native"} {return [m19_original_exec_printf $database $sql $argument]}
    m19_not_supported {exec_printf outside reviewed literal SQL fixture}
  }
  set name [m19_statement_db $database]
  if {$::m19_backend eq "native"} {
    m19_sql_begin $name $sql
    set code [catch {m19_original_exec_printf $database $sql $argument} result options]
    if {$code} {
      m19_sql_end $name $code $result [m19_extended_code $name]
      return -options $options $result
    }
    set status [lindex $result 0]
    m19_sql_end $name [expr {$status!=0}] [expr {$status ? [lindex $result 1] : ""}] [m19_extended_code $name]
    return $result
  }
  m19_emit adaptation $::m19_case {laststmtchanges literal exec_printf executes the complete batch and returns observed column names, cells, NULL spelling and SQL errors; format substitutions remain unmapped}
  set prior [$name nullvalue]
  $name nullvalue NULL
  set cells {}
  set code [catch {
    $name eval $sql row {
      if {[llength $cells]==0} {set cells $row(*)}
      foreach column $row(*) {lappend cells $row($column)}
    }
  } result]
  set status [$name errorcode]
  $name nullvalue $prior
  if {$code} {return [list $status $result]}
  return [list 0 $cells]
}

rename sorter_test_sort4_helper m19_original_sort4_helper
proc sorter_test_sort4_helper {name first steps second} {
  if {[file tail $::m19_source] ne "sort4.test" || $name ne "db" ||
      ![regexp {^sort4-2\.[2-8]$} $::m19_case] ||
      ![string is integer -strict $steps] || $steps<1 || $steps>100000 ||
      ![regexp {^SELECT a, (c[0-7](?:,c[0-7])*), b FROM t1 WHERE rowid<=([0-9]+) ORDER BY a$} $first -> columns count] ||
      $count ni {1000 10000 100000} ||
      $second ne "SELECT a FROM t1 WHERE rowid<=$count ORDER BY a LIMIT $steps"} {
    m19_not_supported {sort4 helper outside reviewed original bounded queries}
  }
  m19_emit adaptation $::m19_case {sort4 helper retains native original C validation and maps managed partial stepping, early finalization and LIMIT replay to owned public statements; every consumed typed row and both original SQL strings are observed}
  m19_sql_begin $name "$first;\n$second"
  if {$::m19_backend eq "native"} {
    set code [catch {m19_original_sort4_helper $name $first $steps $second} result options]
  } else {
    set code [catch {m19_request [__m19_json one {SELECT json_object('op','sort4-compare','db',$name,'first',$first,'steps',CAST($steps AS INTEGER),'second',$second)}]} result options]
    if {!$code} {set result ""}
  }
  m19_sql_end $name $code [expr {$code ? $result : ""}] [expr {$code ? [m19_extended_code $name] : 0}]
  if {$code} {return -options $options $result}
  return $result
}

if {$::tcl_platform(platform) eq "windows" && [file tail $::m19_source] eq "walbig.test"} {
  # test2.c rejects Windows before writing its marker. Port only that raw
  # fixture operation; every SQL call still runs through the selected engine.
  rename fake_big_file m19_original_fake_big_file
  proc fake_big_file {size path} {
    if {$size!=5000 || [file normalize $path] ne [file normalize test.db]} {
      error {Outside the original walbig sparse fixture}
    }
    set python [expr {[info exists ::env(M19_PYTHON)] ? $::env(M19_PYTHON) : "python"}]
    set helper [file join [file dirname $::m19_runner_path] sparse_fixture.py]
    set record [exec $python $helper $size $path]
    lassign [__m19_json eval {SELECT json_extract($record,'$.offset'),json_extract($record,'$.bytes'),json_extract($record,'$.markerHex'),json_extract($record,'$.method')}] offset extent marker method
    if {$offset!=5242880000 || $extent!=5242880014 || $marker ne "48656c6c6f2c20576f726c642100" ||
        $method ne "FSCTL_SET_SPARSE" || [file size $path]!=$extent} {error {Sparse fixture extent or original marker changed}}
    m19_emit storage-sparse-fixture {} $record
    return
  }
}

set tcl_commands {after append apply array binary break case catch cd chan clock close concat continue dict encoding eof error eval exec exit expr fblocked fconfigure fcopy file fileevent flush for foreach format gets glob global history if incr info interp join lappend lassign lindex linsert list llength load lrange lrepeat lreplace lreverse lsearch lset lsort namespace open package pid proc puts pwd read regexp regsub rename return scan seek set socket source split string subst switch tell time trace unload unset update uplevel upvar variable vwait while}

# test_func.c randstr is a fixture generator, not an engine function. These
# sources assert mutations/integrity of generated data, not SQLite's PRNG.
# Both workers use the same explicit seed, alphabet, length limits and full
# source populations so their independently executed SQL can be compared.
set m19_randstr_state 1
set m19_fixture_random_state 0
proc m19_fixture_random {} {
  set ::m19_fixture_random_state [expr {(6364136223846793005 * $::m19_fixture_random_state + 1442695040888963407) & 0xffffffffffffffff}]
  set value $::m19_fixture_random_state
  if {$value>9223372036854775807} {set value [expr {$value-18446744073709551616}]}
  return [expr {$value==-9223372036854775808 ? 0 : $value}]
}
set m19_fts_random_state 1
# Only source-owned damaged-image assertions use this equivalent. All raw SQL
# observations remain in the trace for independent typed-result validation.
set m19_corrupt_contract_file [file join [file dirname [info script]] fts-corruption-cases.json]
proc m19_fts_corrupt_case {command} {
  set source [file tail $::m19_source]
  switch -- $source {
    fts3corrupt4.test {set source test/$source}
    fts5corrupt3.test - fts5corrupt5.test {set source ext/fts5/test/$source}
    default {error {Unreviewed corruption equivalent source}}
  }
  if {![info exists ::m19_corrupt_contracts]} {
    set contract $::m19_corrupt_contract_file
    if {![file exists $contract]} {set contract [file join $::m19_root tests PumaDB.SqliteParityTests UpstreamM19 fts-corruption-cases.json]}
    set f [open $contract r]
    set ::m19_corrupt_contracts [read $f]
    close $f
  }
  set profile [__m19_json one {SELECT value FROM json_each($::m19_corrupt_contracts,'$.sources') WHERE key=$source}]
  set id $::m19_case
  set occurrence $::m19_occurrences($id)
  set rule [__m19_json one {SELECT value FROM json_each($profile,'$.cases') WHERE json_extract(value,'$.id')=$id AND json_extract(value,'$.occurrence')=$occurrence}]
  if {$rule eq "" || $command ne [m19_field $rule {$.command}]} {error {Corruption equivalent assertion/input drift}}
  foreach dependency [__m19_json eval {SELECT value FROM json_each($rule,'$.dependencies')}] {
    set key [list [m19_field $dependency {$[0]}] [m19_field $dependency {$[1]}]]
    if {![info exists ::m19_corrupt_completed($key)]} {error {Missing earlier corruption rejection owner}}
  }
  set backend $::m19_backend
  set valid 1
  if {[__m19_json one {SELECT json_type($rule,'$.batch') IS NOT NULL}]} {
    set parts [__m19_json eval {SELECT value FROM json_each($rule,'$.batch.parts')}]
    if {[join $parts ""] ne [m19_field $rule {$.batch.sql}]} {error {Corruption batch input drift}}
    set expected [__m19_json eval {SELECT value FROM json_each($rule,'$.batch.runtime.'||$backend)}]
    if {[llength $parts] != [llength $expected]} {error {Corruption batch population drift}}
    # Continue after a reviewed early rejection to exercise all original tail
    # statements. Preserve the actual transaction and rollback state.
    foreach part $parts outcome $expected {
      set code [catch {uplevel 1 [list execsql $part]} result]
      set extended [m19_extended_code db]
      if {$code != [m19_field $outcome {$.returnCode}] || $result ne [m19_field $outcome {$.value}] ||
          $extended != [m19_field $outcome {$.extended}]} {set valid 0}
    }
  } else {
    set code [catch {uplevel 1 $command} result]
    set expected [__m19_json one {SELECT json_extract($rule,'$.outcomes.'||$backend)}]
    if {[__m19_json one {SELECT json_array_length($expected)}] != 1} {error {Corruption outcome population drift}}
    set expected [m19_field $expected {$[0]}]
    if {$code != [m19_field $expected {$.returnCode}] || $result ne [m19_field $expected {$.value}]} {set valid 0}
  }
  if {$valid} {set ::m19_corrupt_completed([list $id $occurrence]) 1}
  return $valid
}

proc m19_fts4_bounded_corrupt_query {sql} {
  if {[file tail $::m19_source] ne "fts3corrupt7.test"} {error {Unreviewed bounded FTS corruption source}}
  switch -- $::m19_case {
    fts3corrupt7-1.1 {
      set original {\n  SELECT offsets(t1) FROM t1 WHERE t1 MATCH 'rtree NEAR rtree NEAR "json1 enable"';\n}
      set expected {0 {}}
    }
    fts3corrupt7-8.1 {
      set original {\n  SELECT count(*) FROM t WHERE t MATCH 'a NEAR/100 b';\n}
      set expected {0 1}
    }
    default {error {Unreviewed bounded FTS corruption assertion}}
  }
  if {$sql ne [subst -nocommands -novariables $original]} {error {Bounded FTS corruption input drift}}
  set result [catchsql $sql]
  # Native can stop before the malformed tail. The bounded managed decoder
  # may reject that tail first; unrelated SQL errors and changed rows fail.
  expr {$result eq $expected || ($result eq {1 {database disk image is malformed}} && [m19_extended_code db]==267)}
}

proc m19_fts5_reader_image {database table {phase ""}} {
  set source [file tail $::m19_source]
  set original [expr {$source eq "fts5corrupt2.test" && $table in {t1 x3 x4 x5} && $phase eq ""}]
  set later [expr {$source eq "fts5corruptA.test" && [list $table $phase] in {{t1 4} {t 5} {t 6}}}]
  set third [expr {$source eq "fts5corrupt3.test" && $table eq "t1" && $phase in {3.6 3.10 4.0}}]
  if {$database ne "db" || (!$original && !$later && !$third)} {
    error {Unreviewed native FTS reader image}
  }
  # Reader-corruption schedules require identical encoded pages. Build the
  # reference with the pinned native engine from every actual original row,
  # then install all four shadow tables on both engines before mutation.
  set schema [$database one {SELECT sql FROM sqlite_schema WHERE name=$table}]
  set opener [expr {$::m19_backend eq "native" ? "m19_native_open" : "m19_native_sqlite3"}]
  if {$third} {
    set hashes {3.6 b30a7b91c6627b48226c8d4c87344671 3.10 a531fd07ad8863bc9b3ee22f5e0d99d7 4.0 a3fe12d1d4a82dd91a0904379626626e}
    set fixture [file join $::m19_root tests PumaDB.SqliteParityTests UpstreamM19 fts-native-images fts5corrupt3-$phase.db]
    if {[md5file $fixture] ne [dict get $hashes $phase]} {error {Native FTS image fixture drift}}
    file copy -force $fixture m19-native-reader-image.db
    $opener __m19_fts_image m19-native-reader-image.db
  } else {
    $opener __m19_fts_image :memory:
  }
  set failed [catch {
    if {$third} {
      # Captured from the unchanged original transaction history. Rebuilding
      # live rows alone loses deleted segments and unfinished native merges.
      if {$schema ne [__m19_fts_image one {SELECT sql FROM sqlite_schema WHERE name='t1'}] ||
          [$database eval {SELECT rowid,x FROM t1 ORDER BY rowid}] ne
          [__m19_fts_image eval {SELECT rowid,x FROM t1 ORDER BY rowid}]} {
        error {Native FTS image original input drift}
      }
    } else {
    __m19_fts_image eval $schema
    set size [expr {$phase eq "6" ? 4050 : $phase eq "5" ? 64 : 32}]
    __m19_fts_image eval "INSERT INTO ${table}(${table},rank) VALUES('pgsz',$size)"
    __m19_fts_image eval BEGIN
    if {$phase eq "6"} {
      # Exact original contentless population is unavailable through SELECT.
      __m19_fts_image eval {INSERT INTO t(rowid,x) VALUES(1,'a b'),(2,'c d'),(3,'e f'),(4,'g h'),(5,'i j')}
    } else {
      set column [expr {$phase eq "4" ? "content" : $phase eq "5" || $table eq "t1" ? "x" : "tt"}]
      $database eval "SELECT rowid,$column AS document FROM $table ORDER BY rowid" input {
        set rid $input(rowid);set doc $input(document)
        __m19_fts_image eval "INSERT INTO ${table}(rowid,$column) VALUES(\$rid,\$doc)"
      }
    }
    if {$phase ne ""} {__m19_fts_image eval "INSERT INTO ${table}(${table}) VALUES('optimize')"}
    __m19_fts_image eval COMMIT
    }
    __m19_fts_image eval "INSERT INTO ${table}(${table}) VALUES('integrity-check')"
    if {$phase eq "6"} {__m19_fts_image eval {DELETE FROM t WHERE rowid=2}}
    $database eval BEGIN
    foreach suffix {data idx docsize config} {
      $database eval "DELETE FROM ${table}_${suffix}"
      __m19_fts_image eval "SELECT * FROM ${table}_${suffix}" entry {
        set parameters {}
        foreach col $entry(*) {
          set variable m19_image_[llength $parameters]
          set $variable $entry($col);lappend parameters \$$variable
        }
        $database eval "INSERT INTO ${table}_${suffix} VALUES([join $parameters ,])"
      }
    }
    if {$third} {
      $database eval COMMIT
      # Native structure cookies are not global image identities. Reopening
      # prevents a cached pre-replacement segment map surviving the copy.
      set synchronous [$database one {PRAGMA synchronous}]
      $database close
      sqlite3 $database test.db
      $database eval "PRAGMA synchronous=$synchronous"
      $database eval "INSERT INTO ${table}(${table}) VALUES('integrity-check')"
    } else {
      $database eval "COMMIT;INSERT INTO ${table}(${table}) VALUES('integrity-check')"
    }
  } message options]
  __m19_fts_image close
  if {$failed} {return -options $options $message}
  m19_emit adaptation {} {FTS5 corruption reader fixture installs complete pinned-native shadow tables built from every actual original document; both engines then mutate identical native pages and retain full original assertions}
  return {}
}
proc m19_fts4_alias {database alias} {
  if {[file tail $::m19_source] ni {fts3atoken.test fts3atoken2.test} ||
      $alias ni {blah blah2 mytok mytok2 mytok3}} {error {Unreviewed FTS4 tokenizer alias}}
  if {$::m19_backend eq "native"} {
    sqlite3_db_config $database SQLITE_DBCONFIG_ENABLE_FTS3_TOKENIZER 1
    # Native registration is this adapter's implementation of the owned API,
    # not an extra user SQL command or a pointer-valued result to compare.
    set result [m19_original_sqlite3_exec $database "SELECT fts3_tokenizer('$alias',fts3_tokenizer('simple'))"]
    if {[lindex $result 0]!=0} {error [lindex $result 1]}
  } else {
    m19_request [__m19_json one {SELECT json_object('op','fts4-tokenizer-alias','db',$database,'alias',$alias)}]
  }
  return {}
}
proc m19_fts_random_word {} {
  set x $::m19_fts_random_state
  set x [expr {$x ^ ($x >> 12)}]
  set x [expr {($x ^ ($x << 25)) & 0xffffffffffffffff}]
  set ::m19_fts_random_state [expr {$x ^ ($x >> 27)}]
  expr {($::m19_fts_random_state * 2685821657736338717) & 0xffffffffffffffff}
}
proc m19_fts_random {} {
  set x [m19_fts_random_word]
  set magnitude [expr {$x & 0x7fffffffffffffff}]
  expr {($x >> 63) ? -$magnitude : $magnitude}
}
proc m19_fts5_blob_inputs {name phase} {
  if {[file tail $::m19_source] ne "fts5corrupt3.test" || $name ne "db" || $phase ne "31.1"} {
    error {Unreviewed FTS blob input fixture}
  }
  set path [file join $::m19_root tests PumaDB.SqliteParityTests UpstreamM19 fts-native-images fts5corrupt3-31.1.blob]
  set stream [open $path rb]
  set ::m19_fts5_blob_bytes [read $stream]
  close $stream
  if {[string length $::m19_fts5_blob_bytes]!=233688 || [md5file $path] ne "e2d05c58d2064415d43569db0e7582b1"} {
    error {Native FTS blob input bytes changed}
  }
  set ::m19_fts5_blob_index 0
  set ::m19_fts5_blob_offset 0
  $name function randomblob -argcount 1 m19_fts5_original_blob
  m19_emit adaptation {} {Replay all 82 original SQLite blob inputs captured after fts5corrupt3-31.1; preserve 72 lengths of 2829 and ten of 3000, complete bytes, SQL and goldens}
}
proc m19_fts5_original_blob {n} {
  if {[file tail $::m19_source] ne "fts5corrupt3.test" || $::m19_case ne "fts5corrupt3-31.1" ||
      $::m19_fts5_blob_index>=82 || $n!=($::m19_fts5_blob_index<72 ? 2829 : 3000)} {
    error {Unreviewed FTS blob input request}
  }
  set offset $::m19_fts5_blob_offset
  incr ::m19_fts5_blob_offset $n
  incr ::m19_fts5_blob_index
  return [binary format a* [string range $::m19_fts5_blob_bytes $offset [expr {$offset+$n-1}]]]
}
proc m19_fts5_blob_inputs_done {} {
  if {[file tail $::m19_source] ne "fts5corrupt3.test" || $::m19_fts5_blob_index!=82 ||
      $::m19_fts5_blob_offset!=233688} {error {Incomplete native FTS blob input population}}
}
proc m19_fts_randomblob {n} {
  if {$n!=3} {error {Unreviewed FTS randomblob length}}
  binary format c* [list [expr {[m19_fts_random_word] & 255}] [expr {[m19_fts_random_word] & 255}] [expr {[m19_fts_random_word] & 255}]]
}
proc m19_randstr_word {} {
  set ::m19_randstr_state [expr {(1664525 * $::m19_randstr_state + 1013904223) & 0xffffffff}]
  return $::m19_randstr_state
}
proc m19_randstr {minimum maximum} {
  set minimum [expr {$minimum<0 ? 0 : $minimum>999 ? 999 : $minimum}]
  set maximum [expr {$maximum<$minimum ? $minimum : $maximum>999 ? 999 : $maximum}]
  set length $minimum
  if {$maximum>$minimum} {incr length [expr {([m19_randstr_word] & 0x7fffffff)%($maximum+1-$minimum)}]}
  set alphabet {abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789.-!,:*^+=_|?/<> }
  set result ""
  for {set i 0} {$i<$length} {incr i} {
    append result [string index $alphabet [expr {([m19_randstr_word] >> 24)%[string length $alphabet]}]]
  }
  return $result
}
proc m19_register_fixture_functions {name} {
  if {[file tail $::m19_source] in {fuzz3.test speed1.test speed1p.test speed2.test speed3.test speed4.test speed4p.test} && $::m19_backend eq "puma"} {
    m19_request [__m19_json one {SELECT json_object('op','test-md5sum','db',$name)}]
  }
  if {[file tail $::m19_source] in {fts5bigid.test fts5origintext5.test fts5secure3.test}} {
    $name function random -argcount 0 m19_fts_random
    if {[file tail $::m19_source] eq "fts5secure3.test"} {
      $name function randomblob -argcount 1 m19_fts_randomblob
    }
    m19_emit adaptation {} {FTS fixture uses seed-one xorshift64* for SQL random inputs on both engines; original document counts, full signed rowid range, mutation loops and independently computed goldens are retained}
  }
  if {[file tail $::m19_source] eq "tkt-3fe897352e.test" && $::m19_backend eq "puma"} {
    m19_request [__m19_json one {SELECT json_object('op','test-value-conversions','db',$name)}]
  }
  if {[file tail $::m19_source] eq "zeroblob.test" && $::m19_backend eq "puma"} {
    m19_request [__m19_json one {SELECT json_object('op','zeroblob-fixture','db',$name)}]
  }
  if {[file tail $::m19_source] in {func.test mallocB.test malloc.test} && $::m19_backend eq "puma"} {
    m19_request [__m19_json one {SELECT json_object('op','test-result-function','db',$name,'function','testfunc')}]
    m19_request [__m19_json one {SELECT json_object('op','test-md5sum','db',$name)}]
  }
  if {[file tail $::m19_source] eq "malloc.test" && $::m19_backend eq "puma"} {
    m19_request [__m19_json one {SELECT json_object('op','storage-error-aggregate','db',$name)}]
  }
  if {[file tail $::m19_source] eq "subtype1.test" && $::m19_backend eq "puma"} {
    m19_request [__m19_json one {SELECT json_object('op','test-subtypes','db',$name)}]
  }
  if {[file tail $::m19_source] eq "savepoint.test"} {
    $name function m19_txn_state -argcount 1 [list sqlite3_txn_state $name]
  }
  if {[file tail $::m19_source] eq "tempdb.test" && $::m19_backend eq "puma"} {
    m19_request [__m19_json one {SELECT json_object('op','test-error','db',$name)}]
  }
  if {[file tail $::m19_source] in {savepoint2.test trans.test avtrans.test memdb.test}} {
    $name function random -argcount 0 m19_fixture_random
    if {[file tail $::m19_source] eq "savepoint2.test"} {
      m19_emit adaptation {} {savepoint2 random fixture uses seed-zero signed LCG64 on both engines; all twenty nested rollback schedules, row predicates and complete hash/integrity checks remain unchanged}
    } elseif {[file tail $::m19_source] eq "memdb.test"} {
      m19_emit adaptation {} {memdb random fixture uses seed-zero signed LCG64 on both engines; all nine growth and rollback iterations, full signatures and 256 random-order deletions remain unchanged}
    } else {
      m19_emit adaptation {} {trans random fixture uses seed-zero signed LCG64 on both engines; all forty growth and rollback iterations, row predicates and logical hashes remain unchanged}
    }
  }
  if {([file tail $::m19_source] in {trans.test avtrans.test trans2.test savepoint2.test savepoint4.test crash.test crash2.test crash3.test crash6.test crash7.test walcrash.test vacuum3.test tkt-fc62af4523.test backcompat.test backup.test backup2.test backup_ioerr.test ioerr2.test pagerfault.test pager1.test exclusive2.test exclusive.test interrupt.test fts5determin.test fts5content.test fts5prefix.test mmap4.test walbak.test} ||
       ([file tail $::m19_source] eq "client.tcl" && $::m19_worker_root ne "")) && $::m19_backend eq "puma"} {
    m19_request [__m19_json one {SELECT json_object('op','test-md5sum','db',$name)}]
  }
  if {[file tail $::m19_source] eq "eval.test" && $::m19_backend eq "puma"} {
    m19_request [__m19_json one {SELECT json_object('op','test-eval','db',$name)}]
    m19_emit adaptation {} {eval test_eval fixture uses a connection-local managed callback, original first-statement/first-cell execution, finalization errors and nested-call guard}
  }
  if {[file tail $::m19_source] eq "corrupt.test" && [info exists ::env(M19_NATIVE_ORIGINAL)]} return
  if {[file tail $::m19_source] ni {insert3.test trigger9.test index5.test trans.test avtrans.test savepoint.test savepoint2.test savepoint4.test crash3.test crash8.test crash.test misc7.test backup.test backup2.test pragma.test interrupt.test incrblob.test memdb.test incrvacuum.test incrvacuum2.test pagesize.test wal64k.test malloc.test io.test vacuum.test journal1.test corrupt.test corrupt2.test tkt3918.test tkt1667.test tkt2686.test tkt3793.test autovacuum.test mallocD.test savepointfault.test backup_malloc.test backup_ioerr.test autovacuum_ioerr2.test incrvacuum_ioerr.test vacuum3.test diskfull.test ioerr2.test ioerr.test exclusive2.test exclusive.test}} return
  if {$::m19_backend eq "puma" && ([file tail $::m19_source] in {tkt2686.test savepoint4.test} ||
      ([file tail $::m19_source] in {malloc.test savepointfault.test backup_malloc.test backup_ioerr.test autovacuum_ioerr2.test incrvacuum_ioerr.test vacuum3.test diskfull.test ioerr2.test ioerr.test} &&
       [info exists ::env(M19_STORAGE_FAULT_MODEL)] && $::env(M19_STORAGE_FAULT_MODEL) eq "owned-resource"))} {
    m19_request [__m19_json one {SELECT json_object('op','storage-randstr','db',$name)}]
  } else {
    $name function randstr -argcount 2 m19_randstr
  }
  m19_emit adaptation $::m19_case {randstr fixture: seed=1 LCG32, test_func.c alphabet and 0..999 length bounds; original full populations retained on both engines}
}

proc m19_temp_is_memory {name} {
  if {[file tail $::m19_source] ne "pragma.test"} {error {Unreviewed TEMP storage observation}}
  if {$::m19_backend eq "native"} {return [btree_ismemdb [btree_from_db $name 1]]}
  return [m19_field [m19_request [__m19_json one {SELECT json_object('op','temp-storage-observation','db',$name)}]] {$.value}]
}
proc m19_conversion_fixture {name} {
  if {[file tail $::m19_source] ne "ptrchng.test"} {error {Unreviewed conversion fixture}}
  if {$::m19_backend eq "native"} {return [m19_native_conversion_install $name]}
  m19_request [__m19_json one {SELECT json_object('op','conversion-fixture','db',$name)}]
}

if {$m19_backend eq "puma"} {
  set worker $m19_worker
  if {$worker eq ""} {set worker [file join $m19_root tests PumaDB.SqliteParityTests Worker bin Release net10.0 PumaDB.SqliteParityWorker.dll]}
  set worker_root [expr {$m19_worker_root eq "" ? [pwd] : $m19_worker_root}]
  if {[file tail $::m19_source] eq "syscall.test"} {set ::env(M19_NATIVE_SYSCALL_FIXTURE) 1}
  if {[file tail $::m19_source] eq "sysfault.test"} {set ::env(M19_NATIVE_SYSCALL_FIXTURE) 2}
  set m19_pipe [open [list | dotnet $worker tcl $worker_root] r+]
  if {[file tail $::m19_source] in {syscall.test sysfault.test}} {unset ::env(M19_NATIVE_SYSCALL_FIXTURE)}
  fconfigure $m19_pipe -encoding utf-8 -buffering line -translation {auto lf}
  if {[gets $m19_pipe] ne "ready"} {error "PumaDB Tcl worker did not start"}
  if {[file tail $::m19_source] in {autovacuum.test corrupt.test corrupt2.test mmap1.test malloc.test malloc3.test io.test pagerfault.test pager1.test misc7.test}} {
    m19_request {{"op":"storage-pending-byte","db":"","value":65536}}
  }
  if {[file tail $::m19_source] in {walcrash3.test walcrash4.test}} {
    m19_request {{"op":"storage-pending-byte","db":"","value":65536}}
    set ::m19_crash_child_count 0
    rename exec m19_crash_original_exec
    proc exec {args} {
      if {[lindex $args 0] ne [info nameofexec] || [lindex $args 1] ne "crash.tcl"} {
        return [uplevel 1 [list m19_crash_original_exec {*}$args]]
      }
      incr ::m19_crash_child_count
      set seed [expr {[file tail $::m19_source] eq "walcrash3.test" ? $::i : $::nExtra*10+$::i+1}]
      set receipt [file join [pwd] m19-crash-$::m19_crash_child_count.json]
      if {[file exists $receipt]} {error {Power-loss receipts must not be overwritten}}
      set command [list [info nameofexec] [file join [file dirname $::m19_runner_path] crash_child.tcl] \
        $::worker [pwd] $seed $receipt [file join [pwd] crash.tcl]]
      set failed [catch {uplevel 1 [list m19_crash_original_exec {*}$command {*}[lrange $args 2 end]]} message options]
      if {!$failed} {return $message}
      if {[lindex [dict get $options -errorcode] 0] ne "CHILDSTATUS" ||
          [lindex [dict get $options -errorcode] 2]!=255 || ![file exists $receipt]} {
        error "Unexpected child failure outside a recorded power-loss cut: $message"
      }
      set file [open $receipt]; set record [read $file]; close $file
      # Native recovery must inspect a copy: opening the actual crash image
      # would checkpoint it before the managed recovery assertions run.
      foreach suffix {{} -wal -shm} {file delete -force m19-native-cut.db$suffix}
      foreach suffix {{} -wal} {
        if {[file exists test.db$suffix]} {file copy test.db$suffix m19-native-cut.db$suffix}
      }
      m19_native_sqlite3 __m19_crash_reference m19-native-cut.db
      set integrity [__m19_crash_reference eval {PRAGMA integrity_check}]
      __m19_crash_reference close
      if {$integrity ne "ok"} {error "Native crash-copy integrity failed: $integrity"}
      m19_emit storage-power-loss-native-integrity $::m19_case $integrity
      m19_emit storage-power-loss $::m19_case $record
      if {$::tcl_platform(platform) eq "windows" && [file tail $::m19_source] eq "walcrash4.test"} {
        # The original's Windows golden describes test6.c exit(-1). This is
        # reached only after verifying the worker's status and cut receipt.
        set message "child killed: unknown signal"
      }
      return -options $options $message
    }
  }
  if {[file tail $::m19_source] in {savepoint4.test crash4.test crash2.test crash3.test crash6.test crash7.test walcrash.test pagerfault.test crash8.test crash.test}} {
    m19_request {{"op":"storage-pending-byte","db":"","value":65536}}
    set ::m19_crash_child_count 0
    rename exec m19_savepoint_original_exec
    proc exec {args} {
      if {[lindex $args 0] ne [info nameofexec] || [lindex $args 1] ne "crash.tcl"} {
        return [uplevel 1 [list m19_savepoint_original_exec {*}$args]]
      }
      set serial [incr ::m19_crash_child_count]
      set sourceName [file tail $::m19_source]
      set seed [expr {$sourceName eq "savepoint4.test" ? $serial : $sourceName in {crash2.test crash3.test crash6.test crash7.test walcrash.test pagerfault.test crash8.test crash.test} ? $::m19_sector_seed : $::seed}]
      set receipt [file join [pwd] m19-savepoint-crash-$serial.json]
      if {[file exists $receipt]} {error {Savepoint process receipts must not be overwritten}}
      set command [list [info nameofexec] [file join [file dirname $::m19_runner_path] crash_child.tcl] \
        $::worker [pwd] $seed $receipt [file join [pwd] crash.tcl] $sourceName]
      set failed [catch {uplevel 1 [list m19_savepoint_original_exec {*}$command {*}[lrange $args 2 end]]} message options]
      if {![file exists $receipt] || ($failed &&
          ([lindex [dict get $options -errorcode] 0] ne "CHILDSTATUS" ||
           [lindex [dict get $options -errorcode] 2]!=255))} {
        error "Unexpected savepoint child failure outside an acknowledged cut: $message"
      }
      set f [open $receipt]; set record [read $f]; close $f
      set complete [__m19_json one {SELECT coalesce(json_extract($record,'$.Completed'),0)}]
      if {$complete != (1-$failed)} {error {Invalid savepoint completion receipt}}
      m19_emit [expr {$sourceName eq "savepoint4.test" ? "storage-savepoint-process" : "storage-crash-process"}] $::m19_case $record
      return -options $options $message
    }
  }
  rename sqlite3_backup m19_native_backup
  proc sqlite3_backup {handle destination destinationSchema source sourceSchema} {
    if {![string match {backup*.test} [file tail $::m19_source]] && [file tail $::m19_source] ni {subjournal.test temptable2.test walbak.test pagerfault.test pager1.test}} {m19_not_supported {unreviewed incremental backup fixture}}
    set source [m19_statement_db $source]
    set destination [m19_statement_db $destination]
    set response [m19_request [__m19_json one {SELECT json_object('op','backup-fixture','db','','method','init','handle',$handle,'source',$source,'sourceSchema',$sourceSchema,'destination',$destination,'destinationSchema',$destinationSchema)}]]
    if {![m19_field $response {$.success}]} {error {sqlite3_backup_init() failed}}
    proc ::$handle {method args} [format {return [m19_backup_call %s $method {*}$args]} [list $handle]]
    return $handle
  }
  proc m19_backup_call {handle method args} {
    if {$method ni {step finish remaining pagecount} || [llength $args]!=($method eq "step")} {m19_not_supported {unreviewed backup arguments}}
    set pages [expr {$method eq "step" ? [lindex $args 0] : 0}]
    set response [m19_request [__m19_json one {SELECT json_object('op','backup-fixture','db','','method',$method,'handle',$handle,'pages',CAST($pages AS INTEGER))}]]
    set value [m19_field $response {$.value}]
    if {$method eq "finish"} {rename ::$handle {}}
    if {$method in {step finish}} {return [m19_error_name $value]}
    return $value
  }
  rename sqlite3_wal_checkpoint m19_native_wal_checkpoint
  rename sqlite3_wal_checkpoint_v2 m19_native_wal_checkpoint_v2
  rename sqlite3_wal_autocheckpoint m19_native_wal_autocheckpoint
  rename file_control_persist_wal m19_native_persist_wal
  proc file_control_persist_wal {name value} {
    set response [m19_request [__m19_json one {SELECT json_object('op','persist-wal','db',$name,'value',CAST($value AS INTEGER))}]]
    return [list [m19_field $response {$.result}] [m19_field $response {$.value}]]
  }
  proc sqlite3_wal_checkpoint {name {schema ""}} {
    set response [m19_request [__m19_json one {SELECT json_object('op','wal-checkpoint','db',$name,'mode',0,'schema',$schema)}]]
    return [m19_error_name [m19_field $response {$.result}]]
  }
  proc sqlite3_wal_checkpoint_v2 {name mode {schema ""}} {
    if {![string is integer -strict $mode]} {
      set number [lsearch -exact {noop passive full restart truncate} $mode]
      if {$number<0} {error "bad mode: $mode"}
      set mode [expr {$number-1}]
    }
    set response [m19_request [__m19_json one {SELECT json_object('op','wal-checkpoint','db',$name,'mode',CAST($mode AS INTEGER),'schema',$schema)}]]
    set code [m19_field $response {$.result}]
    if {$code ni {0 5}} {error "[m19_error_name $code] - [m19_field $response {$.error}]"}
    return [list [expr {$code==5}] [m19_field $response {$.log}] [m19_field $response {$.checkpointed}]]
  }
  proc sqlite3_wal_autocheckpoint {name pages} {
    if {![string is integer -strict $pages]} {error "expected integer but got \"$pages\""}
    m19_request [__m19_json one {SELECT json_object('op','wal-autocheckpoint','db',$name,'pages',CAST($pages AS INTEGER))}]
    return
  }
  # The existing native handles serve only opaque Tcl harness bookkeeping.
  # Engine SQL and supported connection observations go through the worker.
  catch {db close}
  rename sqlite3 m19_native_sqlite3
  proc m19_fuzz_reopen {name method args} {
    set opening $::m19_fuzz_deferred($name)
    unset ::m19_fuzz_deferred($name)
    $::m19_shadows($name) close
    unset ::m19_shadows($name) ::m19_null($name)
    rename $name {}
    if {$method eq "close"} {return}
    # fuzz3 restores the original byte between purge_pcache and the next
    # SQL operation. SQLite defers header validation until that operation;
    # retain PumaDB's eager validation and defer only this fixture reopen.
    uplevel #0 [linsert $opening 0 sqlite3]
    return [uplevel 1 [linsert $args 0 $name $method]]
  }
  proc sqlite3 {args} {
    global m19_shadows m19_null
    if {[llength $args]<2} {return [uplevel 1 [linsert $args 0 m19_native_sqlite3]]}
    set name [lindex $args 0]
    set path [lindex $args 1]
    set uri [expr {[file tail $::m19_source] eq "uri.test"}]
    if {[file tail $::m19_source] in {e_uri.test walro.test walro2.test walrofault.test client.tcl pager2.test}} {set uri $::m19_uri_default}
    set readonly 0
    set nofollow 0
    set create 1
    set storage_vfs ""
    set opening_page_size 1024
    if {[info exists ::m19_open_page_size]} {
      if {[file tail $::m19_source] ni {wal.test walcrash3.test incrvacuum2.test windowfault.test walfault.test backup_ioerr.test backup.test mmap1.test tkt2565.test io.test pagerfault.test pager1.test}} {error {Unreviewed initial geometry}}
      set opening_page_size $::m19_open_page_size
    }
    if {[llength $args]>2} {
      if {[llength $args]!=4 && !([file tail $::m19_source] eq "nolock.test" && [llength $args] in {6 8}) &&
          !([file tail $::m19_source] eq "shared.test" && [lrange $args 2 end] eq {-uri 1 -readonly 1})} {
        m19_not_supported "sqlite3 open options [lrange $args 2 end]"
      }
      foreach {option value} [lrange $args 2 end] {
      if {$option ni {-uri -readonly -create -vfs -nofollow} || ($option ne "-vfs" && ![string is boolean -strict $value])} {
        m19_not_supported "sqlite3 open option $option $value"
      }
      switch -- $option {
        -uri {set uri [expr {!!$value}]}
        -readonly {set readonly [expr {!!$value}]}
        -nofollow {set nofollow [expr {!!$value}]}
        -create {set create [expr {!!$value}]}
        -vfs {
          set storage_vfs $value
          if {![info exists ::m19_storage_vfs_script($storage_vfs)] && !($storage_vfs eq "devsym" && [file tail $::m19_source] in {wal.test tkt-9d68c883.test ioerr.test io.test})} {m19_not_supported {Unreviewed named VFS}}
        }
      }
      }
    }
    catch {$name close}
    set shadow __m19_shadow_[incr ::m19_shadow_sequence]
    m19_native_sqlite3 $shadow :memory:
    set m19_shadows($name) $shadow
    set m19_null($name) ""
    set rowid_entropy [expr {[file tail $::m19_source] in {rowid.test fts5prefix.test walslow.test} || $::m19_fts_fault_model}]
    set observe_io [expr {([file tail $::m19_source] eq "pager1.test" && [string match pager1-43.* $::m19_case]) || [file tail $::m19_source] in {func.test pragma.test incrblob.test waliter.test wal64k.test wal2.test stmt.test tempdb.test sync.test sync2.test avtrans.test trans.test exclusive.test walmode.test io.test shared.test}}]
    set observe_mmap [expr {[file tail $::m19_source] eq "mmap1.test"}]
    set chunk_fixture [expr {[file tail $::m19_source] in {chunksize.test fallocate.test} || ([file tail $::m19_source] eq "pager1.test" && $::m19_case eq "pager1-32.1")}]
    set readonly_shm [expr {$uri && [file tail $::m19_source] in {walro.test walro2.test walrofault.test client.tcl pager2.test} && [regexp {[?&]readonly_shm=1(?:&|$)} $path]}]
    if {$uri && [file tail $::m19_source] in {walro.test walro2.test walrofault.test client.tcl pager2.test} && [regexp {[?&]vfs=([^&]+)} $path ignored named_vfs]} {
      if {![info exists ::m19_storage_vfs_script($named_vfs)]} {m19_not_supported {Unreviewed storage URI VFS}}
      set storage_vfs $named_vfs
      # The fixture VFS is passed as an IVfs instance, not registered globally.
      regsub {([?&])vfs=[^&]+&?} $path {\1} path
      set path [string trimright $path ?&]
    }
    set fts_fault $::m19_fts_fault_model
    # Both storage and RTREE use the same VFS resource injector without
    # replacing public FTS tokenizers. Keep their source ledgers independent.
    set rtree_fault [expr {$::m19_rtree_fault_model || $::m19_storage_fault_model}]
    set fts_five [string match fts5*.test [file tail $::m19_source]]
    set query_budget [expr {[file tail $::m19_source] eq "dbstatus2.test" ? 1048576 : 0}]
    if {[file tail $::m19_source] eq "windowfault.test"} {set query_budget 1024}
    set undo_budget [expr {[file tail $::m19_source] eq "indexfault.test" ? 20000 : -1}]
    if {[file tail $::m19_source] eq "cachespill.test"} {set undo_budget 102400}
    set shared_memory [expr {$uri && (([file tail $::m19_source] eq "shared.test" && [string match *mode=memory* $path]) || ([file tail $::m19_source] eq "pagerfault.test" && $path eq "file:one?mode=memory&cache=shared") || [file tail $::m19_source] eq "memdb2.test" || ([file tail $::m19_source] eq "pager2.test" && $path eq "file:test.db?mode=memory&cache=shared"))}]
    if {[catch {m19_request [__m19_json one {SELECT json_object('op','open','db',$name,'path',$path,'pageSize',CAST($opening_page_size AS INTEGER),'storageVfs',$storage_vfs,'readOnlyShm',json(iif($readonly_shm,'true','false')),'ftsFault',json(iif($fts_fault,'true','false')),'rtreeFault',json(iif($rtree_fault,'true','false')),'ftsFive',json(iif($fts_five,'true','false')),'queryMemoryBytes',CAST($query_budget AS INTEGER),'undoMemoryBytes',CAST($undo_budget AS INTEGER),'uri',json(iif($uri,'true','false')),'readonly',json(iif($readonly,'true','false')),'nofollow',json(iif($nofollow,'true','false')),'create',json(iif($create,'true','false')),'rowidEntropy',json(iif($rowid_entropy,'true','false')),'observeIo',json(iif($observe_io,'true','false')),'observeMmap',json(iif($observe_mmap,'true','false')),'chunkFixture',json(iif($chunk_fixture,'true','false')),'sharedMemory',json(iif($shared_memory,'true','false')))}]} failure options]} {
      if {[file tail $::m19_source] eq "fuzz3.test" && [info level -1] eq "purge_pcache" &&
          ($failure eq "file is not a database" || $failure eq "database disk image is malformed")} {
        set ::m19_fuzz_deferred($name) $args
        interp alias {} $name {} m19_fuzz_reopen $name
        m19_emit adaptation $::m19_case {Defer failed fixture reopen until the next database operation; original fuzz3 restores its damaged byte before that operation. No input or SQL is removed.}
        return
      }
      $shadow close
      unset m19_shadows($name) m19_null($name)
      return -options $options $failure
    }
    interp alias {} $name {} m19_db $name
    m19_register_fixture_functions $name
    if {[string match fts5*.test [file tail $::m19_source]]} {
      m19_request [__m19_json one {SELECT json_object('op','fts-debug-fixture','db',$name)}]
      m19_request [__m19_json one {SELECT json_object('op','test-subtypes','db',$name)}]
    }
    if {([regexp {^fts[34].*\.test$} [file tail $::m19_source]] && [file tail $::m19_source] ne "fts3varint.test") || [file tail $::m19_source] eq "e_fts3.test"} {
      m19_request [__m19_json one {SELECT json_object('op','fts-test-config','db',$name)}]
      m19_emit adaptation $::m19_case {Owned FTS4 fixture enables SQLITE_TEST nodesize control; the requested size governs actual leaf writing and merging, and remains unavailable on ordinary connections}
      if {[file tail $::m19_source] eq "fts4incr.test"} {
        m19_emit adaptation $::m19_case {FTS4 incremental-reader comparison switches the real managed selective/deferred reader to its full-index fallback; original Genesis, rowid bounds, all timing repetitions and descending 10000-row phrase controls are retained}
      }
    }
    if {[file tail $::m19_source] in {fts3expr.test fts3expr2.test fts3expr3.test fts3expr4.test fts3expr5.test}} {
      m19_request [__m19_json one {SELECT json_object('op','fts4-expression-fixture','db',$name)}]
    }
    if {[file tail $::m19_source] in {fts4unicode.test fts3atoken.test}} {
      m19_request [__m19_json one {SELECT json_object('op','fts4-tokenizer-test-fixture','db',$name)}]
    }
    return ""
  }
  rename sqlite3_connection_pointer m19_native_connection_pointer
  proc sqlite3_connection_pointer {name} {
    global m19_shadows
    return [m19_native_connection_pointer $m19_shadows($name)]
  }
  rename sqlite3_db_config m19_native_db_config
  foreach command {sqlite3_initialize sqlite3_shutdown} {
    rename $command m19_native_$command
  }
  proc m19_engine_lifecycle {action} {
    if {([file tail $::m19_source] ni {triggerE.test coveridxscan.test autoindex1.test sort.test sort2.test sort4.test uri.test e_uri.test rtreeG.test mmapcorrupt.test walro.test walro2.test walrofault.test walrestart.test existsfault.test wal.test pager2.test sortfault.test pragma4.test fuzz3.test} && !([file tail $::m19_source] eq "client.tcl" && $::m19_worker_root ne "")) || [array size ::m19_shadows]!=0} {
      m19_not_supported {engine lifecycle outside reviewed closed-connection fixture}
    }
    set response [m19_request [__m19_json one {SELECT json_object('op','engine-lifecycle','db','','action',$action)}]]
    return [m19_error_name [m19_field $response {$.value}]]
  }
  set ::m19_uri_default 0
  rename sqlite3_config_uri m19_native_config_uri
  proc sqlite3_config_uri {enabled} {
    if {[file tail $::m19_source] ni {e_uri.test walro.test walro2.test walrofault.test client.tcl pager2.test}} {m19_not_supported {Unreviewed URI default}}
    set ::m19_uri_default $enabled
    m19_emit adaptation {} {Native global URI configuration maps to an explicit test-owner default passed to every new DatabaseOptions.Uri; no process-global managed API is claimed}
    return SQLITE_OK
  }
  proc sqlite3_initialize {} {m19_engine_lifecycle initialize}
  proc sqlite3_shutdown {} {m19_engine_lifecycle shutdown}
  rename sqlite3_soft_heap_limit m19_native_soft_heap_limit
  proc sqlite3_soft_heap_limit {bytes} {
    if {([file tail $::m19_source] ni {ioerr3.test softheap1.test lock2.test indexfault.test avtrans.test trans.test exclusive2.test exclusive.test} && ([file tail $::m19_source] ni {attach2.test sort.test} || $::m19_case ne "")) ||
        ![string is wideinteger -strict $bytes] || $bytes < ([file tail $::m19_source] eq "softheap1.test" ? -1 : 0) || $bytes>67108864} {
      m19_not_supported {soft buffer limit outside reviewed bounded attachment prelude}
    }
    # This is the public managed pool limit, not SQLite malloc accounting.
    # The original fixture only saves/disables/restores its soft limit; it
    # never asserts memory totals or an allocator-specific spilling threshold.
    m19_emit adaptation {} {attachment/sort soft-limit prelude saves and restores the actual managed buffer limit; native malloc totals and spill thresholds are not equated}
    set response [m19_request [__m19_json one {SELECT json_object('op','soft-buffer-limit','db','','bytes',CAST($bytes AS INTEGER))}]]
    return [m19_field $response {$.value}]
  }
  rename atomic_batch_write m19_native_atomic_batch_write
  proc sqlite3_simulate_device {args} {
    if {[file tail $::m19_source] ni {wal.test tkt-9d68c883.test ioerr.test io.test} || [llength $args]!=2 || [lindex $args 0] ne "-sectorsize"} {
      m19_not_supported {Unreviewed device characteristic}
    }
    set size [lindex $args 1]
    m19_request [__m19_json one {SELECT json_object('op','storage-device','db','','sectorSize',CAST($size AS INTEGER),'resourceFaults',json(iif($::m19_storage_fault_model,'true','false')))}]
    m19_emit adaptation {} [list {Actual managed VFS sector size for subsequent devsym opens} $size]
  }
  rename sqlite3_config_pagecache m19_native_config_pagecache
  proc sqlite3_config_pagecache {size pages} {
    if {[file tail $::m19_source] ni {wal.test fuzz3.test} || $size!=0 || $pages!=0 || [array size ::m19_shadows]!=0} {
      m19_not_supported {Native page-cache arena outside reviewed disabled-arena storage prelude}
    }
    m19_emit adaptation {} {Managed page cache has no caller-provided native arena; retain the original disabled-arena profile and all connection resets without claiming native allocation counters}
    return {0 0}
  }
  rename sqlite3_config_pmasz m19_native_config_pmasz
  proc sqlite3_config_pmasz {pages} {
    if {[file tail $::m19_source] ni {sort.test sort2.test sort4.test sortfault.test} ||
        $::m19_case ne "" || [array size ::m19_shadows]!=0 || $pages!=10} {
      m19_not_supported {sort memory configuration outside reviewed closed fixture}
    }
    m19_request {{"op":"sort-fixture-budget","db":"","bytes":10240}}
    m19_emit adaptation {} {sort fixture uses an actual 10240-byte managed query budget for the native 10-page PMA prelude; representation-specific run sizes are not equated and all original workloads remain complete}
    return SQLITE_OK
  }
  rename sqlite3_config m19_native_config
  proc sqlite3_config {mode args} {
    if {[file tail $::m19_source] ne "sort.test" || $::m19_case ne "" ||
        [array size ::m19_shadows]!=0 || [llength $args]!=0 || $mode ni {singlethread multithread serialized}} {
      m19_not_supported {native mutex configuration outside reviewed sort prelude}
    }
    m19_emit adaptation {} {sort native global mutex permutations have no managed ABI equivalent; the managed engine retains its normal synchronization and every original SQL/thread-limit workload executes}
    return SQLITE_OK
  }
  rename sorter_test_fakeheap m19_native_sorter_fakeheap
  proc sorter_test_fakeheap {enabled} {
    if {[file tail $::m19_source] ni {sort.test sort4.test} || $::m19_case ne "" ||
        ![string is boolean -strict $enabled]} {
      m19_not_supported {native heap pointer outside reviewed sort prelude}
    }
    m19_emit adaptation {} {sort fake native heap pointer is excluded as allocator ABI; managed records keep their normal ownership and the complete repeated SQL workload still executes}
    return
  }
  proc atomic_batch_write {path} {
    if {[file tail $::m19_source] ni {misc1.test tempdb.test pager3.test journal1.test journal3.test lock4.test stmt.test sync.test sync2.test exclusive.test walmode.test jrnlmode.test ioerr.test malloc3.test pagerfault.test pager1.test misc7.test crash8.test crash.test} || $::m19_case ne "" ||
        $path ne "test.db" || (![info exists ::m19_shadows(db)] && [file tail $::m19_source] ne "misc7.test")} {
      m19_not_supported {batch-atomic capability outside reviewed cwd transaction schedule}
    }
    # This product implements WAL and exposes no batch-atomic write path.
    # Returning the actual unsupported capability retains the original
    # transaction schedule; it does not skip that schedule or invent I/O.
    m19_emit adaptation {} {misc1 batch-atomic guard is false for the WAL-only managed profile; the complete cwd transaction schedule remains enabled and journal-file observations have a named WAL equivalent}
    return 0
  }
  rename sqlite3_sleep m19_native_sleep
  proc sqlite3_sleep {milliseconds} {
    if {!(([file tail $::m19_source] eq "misc1.test" &&
        (($::m19_case eq "misc1-18.1" && $milliseconds==100) ||
          ($::m19_case eq "misc1-18.2" && $milliseconds== -100))) ||
        ([file tail $::m19_source] in {capi3.test capi3c.test} && $::m19_case in {capi3-13-5 capi3c-13-5} && $milliseconds==80))} {
      m19_not_supported {sleep outside reviewed bounded public API assertions}
    }
    set response [m19_request [__m19_json one {SELECT json_object('op','sleep','db','','milliseconds',$milliseconds)}]]
    return [m19_field $response {$.value}]
  }
  rename sqlite3_test_errstr m19_native_test_errstr
  proc sqlite3_test_errstr {code} {
    set number 200
    for {set i 0} {$i<200} {incr i} {
      if {[info exists ::m19_error_names($i)] && $::m19_error_names($i) eq $code} {set number $i;break}
    }
    return [m19_field [m19_request [__m19_json one {SELECT json_object('op','error-string','db','','number',CAST($number AS INTEGER))}]] {$.value}]
  }
  proc m19_storage_log_callback {script code message} {
    uplevel #0 [list {*}$script [m19_error_name $code] $message]
  }
  rename test_sqlite3_log m19_native_test_sqlite3_log
  proc test_sqlite3_log {args} {
    if {[file tail $::m19_source] in {rtreeG.test wal.test pragma4.test} && [array size ::m19_shadows]==0 && [llength $args]<=1} {
      set script [lindex $args 0]
      if {$script ne ""} {set script [list m19_storage_log_callback $script]}
      m19_request [__m19_json one {SELECT json_object('op','rtree-log','db','','script',$script)}]
      return
    }
    if {[file tail $::m19_source] ne "autoindex1.test" || $::m19_case ne "" ||
        [array size ::m19_shadows]!=0 || ![dict exists $::m19_exclusions autoindex1-113] ||
        ($args ne "" && $args ne "{lappend ::log}")} {
      m19_not_supported {global native log outside reviewed excluded autoindex assertion}
    }
    # The sole log assertion concerns SQLite's process-global warning ABI,
    # which has no managed counterpart. Do not create a synthetic warning or
    # inspect a shadow connection. Registration has no SQL-visible state.
    m19_emit adaptation {} {autoindex1 native global warning registration is omitted only around excluded assertion 113; no managed log value is fabricated and all SQL plus real automatic-index work remains retained}
    return
  }
  rename sqlite3_config_cis m19_native_config_cis
  proc sqlite3_config_cis {enabled} {
    if {[file tail $::m19_source] ne "coveridxscan.test" ||
        [array size ::m19_shadows]!=0 || $enabled ni {0 1}} {
      m19_not_supported {covering-scan configuration outside reviewed closed-connection fixture}
    }
    set response [m19_request [__m19_json one {
      SELECT json_object('op','covering-scan-default','db','','enabled',json(iif($enabled,'true','false')))
    }]]
    m19_emit adaptation {} {coveridxscan global setting applies the actual covering-scan disable mask to every reopened managed connection and cannot be overridden by a local enable}
    return [m19_error_name [m19_field $response {$.value}]]
  }
  rename sqlite3_config_lookaside m19_native_config_lookaside
  proc sqlite3_config_lookaside {size count} {
    if {[file tail $::m19_source] ni {triggerE.test mmapcorrupt.test existsfault.test} || $::m19_case ne "" ||
        [array size ::m19_shadows]!=0 || $size!=0 || $count!=0} {
      m19_not_supported {global lookaside outside reviewed disabled-arena prelude}
    }
    m19_emit adaptation {} {Native lookaside disabled in SQL-only prelude; managed allocations retain their normal lifetime and no arena counters are claimed}
    # test_malloc.c returns the previous native arena dimensions. This
    # reviewed prelude discards them; managed allocation dimensions have no
    # counterpart and must not be fabricated for an assertion.
    return
  }
  rename sqlite3_db_config_lookaside m19_native_db_config_lookaside
  proc sqlite3_db_config_lookaside {name buffer size count} {
    if {[file tail $::m19_source] eq "walcrash4.test" && $buffer==0 && $size==0 && $count==0} {
      m19_emit adaptation $::m19_case {Crash restore disables the optional native lookaside arena; managed allocations use normal ownership, with no allocator counters claimed}
      return 0
    }
    if {[file tail $::m19_source] in {wal.test wal2.test wal3.test pager2.test pager1.test journal3.test tkt-f3e5abed55.test} && $buffer==0 && $size==0 && $count==0 && [info exists ::m19_shadows($name)]} {
      m19_emit adaptation $::m19_case {Original reset disables only the optional native lookaside arena; managed allocation retains its actual ownership and all original storage assertions remain}
      return 0
    }
    if {$::m19_fts_fault_model && $buffer==0 && $size==0 && $count==0 && [info exists ::m19_shadows($name)]} {
      m19_emit adaptation $::m19_case {Managed FTS fault lane has no C lookaside arena; zero-sized native arena prelude retains ordinary managed ownership and every original workload}
      return 0
    }
    if {[file tail $::m19_source] eq "where8.test" && $::m19_case eq "where8-5.1" &&
        [info exists ::m19_occurrences($::m19_case)] && $::m19_occurrences($::m19_case)==1 &&
        $buffer==0 && $size==0 && $count==0 && [info exists ::m19_shadows($name)]} {
      m19_emit adaptation $::m19_case {where8-5.1 disables only the optional native lookaside arena; all original wide-column SQL and lifetime assertions execute with ordinary managed allocation}
      return 0
    }
    # These original SQL preludes only disable the optional native allocation
    # arena. PumaDB has no such arena. Never invent allocation/usage counters,
    # allow enabling it, or use this mapping for an allocator assertion.
    if {[file tail $::m19_source] ni {autoinc.test schema3.test exists.test savepoint.test printf.test busy2.test fts5multiclient.test rtreeD.test mmap1.test mmap4.test multiplex2.test shared2.test walslow.test wal5.test wal.test wal3.test walprotocol.test e_walckpt.test walro.test walro2.test rowallock.test external_reader.test tkt-5d863f876e.test unixexcl.test superlock.test walmode.test syscall.test walsetlk.test} || $::m19_case ne "" ||
        $buffer!=0 || $size!=0 || $count!=0 || ![info exists ::m19_shadows($name)]} {
      m19_not_supported {lookaside allocator contract outside reviewed disabled-arena prelude}
    }
    m19_emit adaptation {} {Native lookaside disabled in SQL-only prelude; managed allocations retain their normal lifetime and no arena counters are claimed}
    return 0
  }
  proc sqlite3_db_config {name option value} {
    if {[file tail $::m19_source] eq "fuzz-oss1.test" && $option in {SQLITE_DBCONFIG_DQS_DDL SQLITE_DBCONFIG_DQS_DML} && $value==1 &&
        $::m19_case eq "" && [dict exists $::m19_exclusions fuzz-oss1-gnomeshell]} {
      m19_emit adaptation {} {Original gnome-shell DQS/EXPLAIN assertion has a separate complete strict-SQL owner; adjacent skrooge and detach originals remain unchanged}
      return $value
    }
    if {[file tail $::m19_source] eq "alterqf.test" && $option in {SQLITE_DBCONFIG_DQS_DDL SQLITE_DBCONFIG_DQS_DML} && $value==1 &&
        $::m19_case eq "" && [dict exists $::m19_execute_exclusions alterqf-2.0]} {
      m19_emit adaptation {} {alterqf DQS controls apply only to excluded private quote-fix calls and the reviewed five-literal strict fixture; public SQL and original rename golden remain retained}
      return $value
    }
    if {[file tail $::m19_source] eq "alter3.test" && $option eq "LEGACY_FILE_FORMAT" && $value==1 &&
        $::m19_case in {alter3-1.1 alter3-4.1} && [dict exists $::m19_execute_exclusions $::m19_case]} {
      m19_emit adaptation $::m19_case {alter3 legacy format enable omitted only in reviewed assertions; all original SQL executes and separate WAL owners verify checkpointed modern format 4, rows, errors and counters}
      return $value
    }
    if {[file tail $::m19_source] eq "indexexpr1.test" && $option in {SQLITE_DBCONFIG_DQS_DDL SQLITE_DBCONFIG_DQS_DML DQS_DDL DQS_DML} && $value==1 && $::m19_case eq "" &&
        [dict exists $::m19_execute_exclusions indexexpr1-2100]} {
      m19_emit adaptation {} {indexexpr1 DQS enable is confined to the reviewed expression-index fixture; subsequent strict SQL and subtype cases remain retained}
      return $value
    }
    if {[file tail $::m19_source] eq "join.test" && $option eq "SQLITE_DBCONFIG_DQS_DML" && $value==1 &&
        $::m19_case eq "join-7.1" && [dict exists $::m19_execute_exclusions join-7.1]} {
      m19_emit adaptation $::m19_case {join DQS enable is confined to the reviewed eleven-literal fixture; adjacent strict SQL remains retained}
      return $value
    }
    if {[file tail $::m19_source] eq "check.test" && $option in {SQLITE_DBCONFIG_DQS_DDL SQLITE_DBCONFIG_DQS_DML} && $value==1 && $::m19_case eq "" &&
        [dict exists $::m19_execute_exclusions check-2.1]} {
      m19_emit adaptation {} {check DQS enable is confined to the reviewed two-literal CHECK fixture; every subsequent strict SQL assertion remains retained}
      return $value
    }
    if {[file tail $::m19_source] eq "select7.test" && $option eq "SQLITE_DBCONFIG_DQS_DML" && $value==1 && $::m19_case eq "" &&
        [dict exists $::m19_execute_exclusions select7-6.8]} {
      m19_emit adaptation {} {select7 DQS enable is confined to the reviewed legacy-spelling fixture; following strict SQL executes normally}
      return $value
    }
    if {[file tail $::m19_source] in {expr.test window6.test} && $option eq "SQLITE_DBCONFIG_DQS_DML" && $value==1} {
      m19_emit adaptation {} {DQS enable control: named read-only legacy assertions excluded; all adjacent strict SQL remains retained}
      return $value
    }
    if {[file tail $::m19_source] eq "altercol.test" && $option in {SQLITE_DBCONFIG_DQS_DDL SQLITE_DBCONFIG_DQS_DML} && $value==1} {
      m19_emit adaptation {} {DQS enable control: isolated legacy altercol-22.0 occurrence 2 excluded; following reset restores the native default profile}
      return $value
    }
    set result [m19_request [__m19_json one {SELECT json_object('op','config','db',$name,'option',$option,'value',CAST($value AS INTEGER))}]]
    return [m19_field $result {$.value}]
  }
  rename sqlite3_get_autocommit m19_native_get_autocommit
  proc sqlite3_get_autocommit {name} {return [[m19_statement_db $name] autocommit]}
  proc sqlite3_drop_modules {name args} {
    if {[file tail $::m19_source] ne "fts3dropmod.test"} {m19_not_supported {DropModules outside reviewed FTS module lifetime schedule}}
    set values {}
    foreach item $args {lappend values [__m19_json one {SELECT json_quote($item)}]}
    set keep \[[join $values ,]\]
    m19_request [__m19_json one {SELECT json_object('op','drop-modules','db',$name,'keep',json($keep))}]
    return
  }
  rename file_control_chunksize_test m19_native_chunksize_test
  proc file_control_chunksize_test {name schema size} {
    if {[file tail $::m19_source] ni {chunksize.test fallocate.test pager1.test}} {m19_not_supported {Unreviewed chunk fixture}}
    m19_request [__m19_json one {SELECT json_object('op','storage-chunksize','db',$name,'schema',$schema,'size',CAST($size AS INTEGER))}]
    m19_emit adaptation $::m19_case {Real per-connection main-file VFS allocation/truncation rounds to the original chunk size; no public FCNTL_CHUNK_SIZE API or native size-hint callback is claimed}
    return
  }
  rename sqlite3_test_control_pending_byte m19_native_control_pending_byte
  if {[file tail $::m19_source] eq "superlock.test"} {
    # tester.tcl moves native locks to 64 KiB. The external helper must
    # share the managed connection's production lock range: otherwise its
    # last close can checkpoint and rebuild the index behind that connection.
    m19_native_control_pending_byte 0x40000000
    m19_emit adaptation {} {The native superlock holder uses the managed production lock range; the independent native original retains tester.tcl geometry}
  }
  rename file_control_sizehint_test m19_native_sizehint_test
  proc file_control_sizehint_test {name schema size} {
    if {[file tail $::m19_source] ne "pager1.test" || $::m19_case ne "pager1-32.1"} {m19_not_supported {Unreviewed size-hint fixture}}
    m19_request [__m19_json one {SELECT json_object('op','storage-sizehint','db',$name,'schema',$schema,'size',CAST($size AS INTEGER))}]
    m19_emit adaptation $::m19_case {Actual owned main-file preallocation on its existing VFS handle; no public FCNTL_SIZE_HINT API is claimed}
    return
  }
  proc sqlite3_test_control_pending_byte {value} {
    if {[file tail $::m19_source] in {tkt1667.test wal.test incrvacuum2.test e_vacuum.test misc7.test pager1.test} && ($::m19_case eq "" || [file tail $::m19_source] eq "pager1.test")} {
      set value [expr {wide($value)}]
      set response [m19_request [__m19_json one {SELECT json_object('op','storage-pending-byte','db','','value',CAST($value AS INTEGER))}]]
      m19_emit adaptation {} {Reserved-page allocation follows the original pointer-map collision fixture; process lock offsets remain unchanged}
      return [m19_field $response {$.value}]
    }
    if {[file tail $::m19_source] ne "fts5corruptB.test" || $::m19_case ne ""} {
      m19_not_supported {Reserved-page relocation outside the owned FTS corruption-image setup}
    }
    set value [expr {wide($value)}]
    set response [m19_request [__m19_json one {SELECT json_object('op','fts-image-pending-byte','db','','value',CAST($value AS INTEGER))}]]
    m19_emit adaptation {} {The next owned FTS corruption image uses the requested reserved-page location; operating-system lock offsets and ordinary database options remain unchanged}
    return [m19_field $response {$.value}]
  }
  proc sqlite3_interrupt {name} {
    if {[file tail $::m19_source] ni {interrupt.test interrupt2.test fts5interrupt.test walvfs.test}} {m19_not_supported {Interrupt outside reviewed schedule}}
    set name [m19_statement_db $name]
    m19_request [__m19_json one {SELECT json_object('op','interrupt','db',$name)}]
    return
  }
  proc sqlite3_is_interrupted {name} {
    if {[file tail $::m19_source] ni {interrupt.test interrupt2.test fts5interrupt.test}} {m19_not_supported {IsInterrupted outside reviewed schedule}}
    set name [m19_statement_db $name]
    return [m19_field [m19_request [__m19_json one {SELECT json_object('op','is-interrupted','db',$name)}]] {$.value}]
  }
  rename sqlite3_close m19_native_close
  rename sqlite3_close_v2 m19_native_close_v2
  proc sqlite3_close_v2 {handle} {
    set name [m19_statement_db $handle]
    set response [m19_request [__m19_json one {SELECT json_object('op','deferred-close','db',$name)}]]
    return [m19_error_name [m19_field $response {$.value}]]
  }
  rename sqlite3_table_column_metadata m19_native_table_column_metadata
  proc sqlite3_table_column_metadata {handle schema table args} {
    if {[llength $args]>1} {error {wrong # args: sqlite3_table_column_metadata DB SCHEMA TABLE ?COLUMN?}}
    set name [m19_statement_db $handle]
    set column [lindex $args 0]
    set existsOnly [expr {[llength $args]==0}]
    set response [m19_request [__m19_json one {SELECT json_object('op','table-column-metadata','db',$name,'schema',$schema,'table',$table,'column',iif($existsOnly,NULL,$column))}]]
    return [list [m19_field $response {$.type}] [m19_field $response {$.collation}] [m19_field $response {$.notnull}] [m19_field $response {$.primarykey}] [m19_field $response {$.autoincrement}]]
  }
  proc sqlite3_close {handle} {
    set name [m19_statement_db $handle]
    set response [m19_request [__m19_json one {SELECT json_object('op','raw-close','db',$name)}]]
    set code [m19_field $response {$.value}]
    if {$code==0 && [string match m19_raw_db_* $name]} {
      rename $name {}
    }
    return [m19_error_name $code]
  }
  rename sqlite3_system_errno m19_native_system_errno
  rename sqlite3_db_cacheflush m19_native_db_cacheflush
  proc sqlite3_db_cacheflush {name} {
    if {[file tail $::m19_source] ni {cacheflush.test malloc.test wal64k.test walro.test walro2.test cffault.test walbak.test walfault2.test wal.test wal2.test wal3.test mallocC.test journal1.test tkt-9d68c883.test exclusive.test backcompat.test nolock.test lock5.test ioerr.test io.test pagerfault.test pager1.test crash8.test crash.test} &&
        !([file tail $::m19_source] eq "client.tcl" && $::m19_worker_root ne "")} {m19_not_supported {Unreviewed cacheflush fixture}}
    set name [m19_statement_db $name]
    m19_request [__m19_json one {SELECT json_object('op','flush-cache','db',$name)}]
    return
  }
  rename sqlite3_db_release_memory m19_native_db_release_memory
  proc sqlite3_db_release_memory {name} {
    if {[file tail $::m19_source] ni {cffault.test incrcorrupt.test rdonly.test}} {m19_not_supported {Unreviewed release-memory fixture}}
    m19_request [__m19_json one {SELECT json_object('op','release-memory','db',$name)}]
    return
  }
  rename sqlite3_release_memory m19_native_release_memory
  proc sqlite3_release_memory {bytes} {
    if {[file tail $::m19_source] ne "shortread1.test" || $bytes!=9216} {m19_not_supported {Unreviewed global release-memory fixture}}
    m19_request {{"op":"release-memory","db":"db"}}
    m19_emit adaptation $::m19_case {shortread1 releases the actual owning connection cache; the original global 9 KiB request has no byte-count assertion and is not treated as managed allocator accounting}
    return
  }
  rename sqlite3_libversion_number m19_native_libversion_number
  proc sqlite3_libversion_number {} {
    return [m19_field [m19_request {{"op":"version","db":""}}] {$.number}]
  }
  proc sqlite3_system_errno {handle} {
    set name [m19_statement_db $handle]
    return [m19_field [m19_request [__m19_json one {SELECT json_object('op','get','db',$name,'property','system-errno')}]] {$.value}]
  }
  rename sqlite3_key m19_native_key
  proc sqlite3_key {handle key} {
    if {[file tail $::m19_source] ni {capi3.test capi3c.test} || $key ne "xyzzy" || [sqlite3 -has-codec]} {
      m19_not_supported {key helper outside pinned non-codec API prelude}
    }
    set name [m19_statement_db $handle]
    m19_emit adaptation $::m19_case {Pinned non-codec sqlite3_key prelude has no encryption effect; the managed owner remains open and the complete following close-busy and statement schedule executes}
    return SQLITE_OK
  }
  foreach {command property} {sqlite3_changes changes sqlite3_changes64 changes sqlite3_total_changes total_changes sqlite3_total_changes64 total_changes sqlite3_last_insert_rowid last_insert_rowid} {
    if {[llength [info commands $command]]} {
      rename $command m19_native_$command
      proc $command {database} [format {return [[m19_statement_db $database] %s]} $property]
    }
  }
  rename sqlite_register_test_function m19_native_register_test_function
  rename abuse_create_function m19_native_abuse_create_function
  proc abuse_create_function {database} {
    if {[file tail $::m19_source] ne "func.test"} {m19_not_supported {function boundary fixture outside func.test}}
    set name [m19_statement_db $database]
    m19_request [__m19_json one {SELECT json_object('op','test-function-boundaries','db',$name)}]
    m19_emit adaptation $::m19_case {test_func registration boundaries use actual managed null-callback, arity and UTF-8 name checks; separate scalar/aggregate/window methods prevent the five invalid native callback combinations; the maximum-name/arity function is registered and queried unchanged}
    return
  }
  proc sqlite_register_test_function {database function} {
    if {[file tail $::m19_source] ni {func.test capi3.test capi3c.test}} {m19_not_supported {result fixture outside reviewed function/API schedules}}
    set name [m19_statement_db $database]
    m19_request [__m19_json one {SELECT json_object('op','test-result-function','db',$name,'function',$function)}]
  }
  rename sqlite3_txn_state m19_native_txn_state
  rename sqlite3_db_readonly m19_native_db_readonly
  proc sqlite3_db_readonly {name schema} {
    set name [m19_statement_db $name]
    set response [m19_request [__m19_json one {SELECT json_object('op','get','db',$name,'property','database-readonly','schema',$schema)}]]
    return [m19_field $response {$.value}]
  }
  proc sqlite3_txn_state {name args} {
    if {[llength $args]>1} {error {wrong # args: sqlite3_txn_state DB ?SCHEMA?}}
    set schema [lindex $args 0]
    set hasSchema [llength $args]
    set response [m19_request [__m19_json one {SELECT json_object('op','get','db',$name,'property','transaction-state','schema',iif($hasSchema,$schema,NULL))}]]
    return [m19_field $response {$.value}]
  }
  foreach helper {btree_open btree_begin_transaction btree_cursor btree_first btree_next btree_payload_size btree_close_cursor btree_close} {
    rename $helper m19_native_$helper
  }
  proc m19_btree_guard {} {
    if {[file tail $::m19_source] ne "types.test"} {m19_not_supported {raw B-tree helper outside reviewed record-size fixture}}
  }
  proc btree_open {path cache} {
    m19_btree_guard
    if {$cache!=10} {m19_not_supported {unreviewed raw B-tree cache setting}}
    set response [m19_request [__m19_json one {SELECT json_object('op','btree-open','db','','path',$path,'cache',CAST($cache AS INTEGER))}]]
    m19_emit adaptation {} {types record-size helpers traverse actual managed B-tree payloads through an independent pager and read cursor; original full integer, REAL, NULL and overflow-record goldens remain unchanged}
    return [m19_field $response {$.value}]
  }
  proc btree_begin_transaction {handle} {
    m19_btree_guard
    m19_request [__m19_json one {SELECT json_object('op','btree-begin','db',$handle)}]
    return
  }
  proc btree_cursor {handle root writable} {
    m19_btree_guard
    if {$writable!=0} {m19_not_supported {raw B-tree writable cursor}}
    set response [m19_request [__m19_json one {SELECT json_object('op','btree-cursor','db',$handle,'root',CAST($root AS INTEGER))}]]
    return [m19_field $response {$.value}]
  }
  proc m19_btree_call {operation handle} {
    m19_btree_guard
    set response [m19_request [__m19_json one {SELECT json_object('op',$operation,'db',$handle)}]]
    return [m19_field $response {$.value}]
  }
  proc btree_first {handle} {m19_btree_call btree-first $handle}
  proc btree_next {handle} {m19_btree_call btree-next $handle}
  proc btree_payload_size {handle} {m19_btree_call btree-payload $handle}
  proc btree_close_cursor {handle} {m19_btree_call btree-close-cursor $handle}
  proc btree_close {handle} {m19_btree_call btree-close $handle}
  rename sqlite3_rekey m19_native_rekey
  proc sqlite3_rekey {database key} {
    if {[file tail $::m19_source] ne "types.test" || $::m19_case ne "" || $key ne ""} {
      m19_not_supported {rekey outside reviewed already-unencrypted empty-key prelude}
    }
    set name [m19_statement_db $database]
    if {![info exists ::m19_shadows($name)]} {m19_not_supported {rekey without an open fixture connection}}
    m19_emit adaptation {} {types empty rekey prelude leaves the already-unencrypted database unchanged in both pinned non-codec engines; encryption and keyed calls remain unsupported}
    return
  }
  rename sqlite3_set_errmsg m19_native_set_errmsg
  proc sqlite3_set_errmsg {database code message} {
    if {[file tail $::m19_source] ne "misuse.test" || $database eq ""} {m19_not_supported {unreviewed error-state receiver}}
    set database [m19_statement_db $database]
    set response [m19_request [__m19_json one {SELECT json_object('op','set-error','db',$database,'errorCode',CAST($code AS INTEGER),'message',$message)}]]
    return [m19_error_name [m19_field $response {$.value}]]
  }
  rename sqlite3_create_aggregate m19_native_create_aggregate
  rename sqlite3_create_function m19_native_create_function
  rename sqlite3_create_function_v2 m19_native_create_function_v2
  proc sqlite3_create_function_v2 {database name arity encoding args} {
    if {[file tail $::m19_source] ne "func3.test" || $encoding ne "utf8"} {
      m19_not_supported {function-v2 fixture requires the reviewed UTF-8 managed registration contract}
    }
    set kind delete
    set destroy {}
    foreach {option value} $args {
      switch -- $option {
        -func {set kind scalar}
        -step - -final {set kind aggregate}
        -destroy {set destroy $value}
        default {m19_not_supported "function-v2 option $option"}
      }
    }
    set nameDb [m19_statement_db $database]
    set code [catch {m19_request [__m19_json one {SELECT json_object('op','function-v2-fixture','db',$nameDb,'name',$name,'arity',CAST($arity AS INTEGER),'kind',$kind,'destroy',$destroy)}]} message options]
    if {$code} {
      if {$message eq "invalid function name or argument count"} {error SQLITE_MISUSE}
      return -options $options $message
    }
    return
  }
  proc sqlite3_create_function {name} {
    if {[file tail $::m19_source] eq "tabfunc01.test"} {
      # remember's fixture registration supplies these actual owned callbacks.
      return SQLITE_OK
    }
    if {[file tail $::m19_source] eq "misc6.test"} {
      set name [m19_statement_db $name]
      set response [m19_request [__m19_json one {SELECT json_object('op','test-string-hex','db',$name)}]]
      m19_emit adaptation $::m19_case {misc6 hex8/hex16 fixtures retain test1.c byte caps, NUL termination and low-byte UTF-16 formatting through public managed value conversion}
      return [m19_error_name [m19_field $response {$.value}]]
    }
    if {[file tail $::m19_source] ni {types3.test whereL.test func5.test intreal.test bind.test fpconv1.test fptest01.test misuse.test tkt2213.test malloc.test}} {
      m19_not_supported {test1 value-conversion functions outside reviewed types3/whereL fixtures}
    }
    set name [m19_statement_db $name]
    set response [m19_request [__m19_json one {SELECT json_object('op','test-value-conversions','db',$name)}]]
    if {[file tail $::m19_source] eq "whereL.test"} {
      m19_emit adaptation {} {whereL does not invoke test1 registration functions; supported value callbacks are registered and all original builtins and constant-propagation SQL remain unchanged}
    } else {
    m19_emit adaptation {} {types3 value-conversion callbacks call public managed text/integer/real accessors and return the original immutable value; native Mem flags are not fabricated}
    }
    return [m19_error_name [m19_field $response {$.value}]]
  }
  proc sqlite3_create_aggregate {name} {
    set name [m19_statement_db $name]
    set response [m19_request [__m19_json one {SELECT json_object('op','test-count-aggregate','db',$name)}]]
    return [m19_error_name [m19_field $response {$.value}]]
  }
  rename sqlite3_create_window_function m19_native_create_window_function
  proc sqlite3_create_window_function {name function step final value inverse} {
    if {[file tail $::m19_source] ne "window5.test"} {
      m19_not_supported {window callbacks outside reviewed test_window fixture}
    }
    set name [m19_statement_db $name]
    m19_request [__m19_json one {SELECT json_object('op','window-function','db',$name,
      'name',$function,'step',$step,'final',$final,'value',$value,'inverse',$inverse)}]
    m19_emit adaptation {} {test_window callbacks use owned managed window registrations and original Tcl state, text arguments and text results; native pointer misuse remains excluded}
    return
  }
  rename test_create_sumint m19_native_create_sumint
  rename test_override_sum m19_native_override_sum
  proc m19_register_sumint {name window} {
    if {[file tail $::m19_source] ne "window5.test"} {
      m19_not_supported {sumint outside reviewed test_window fixture}
    }
    set name [m19_statement_db $name]
    m19_request [__m19_json one {SELECT json_object('op','test-sumint','db',$name,'window',json(iif($window,'true','false')))}]
    m19_emit adaptation {} {test_window sumint uses actual integer-only Step, Inverse, Value and Finish callbacks; aggregate-only sum replacement retains its window rejection}
    return
  }
  proc test_create_sumint {name} {m19_register_sumint $name 1}
  proc test_override_sum {name} {m19_register_sumint $name 0}
  rename sqlite3_db_status m19_native_db_status
  proc sqlite3_db_status {name property reset} {
    set name [m19_statement_db $name]
    if {$property eq "CACHE_USED" && [file tail $::m19_source] eq "fts5origintext4.test" && $reset==0} {
      return [list 0 [m19_cache_bytes $name] 0]
    }
    if {$property ne "DBSTATUS_DEFERRED_FKS"} {m19_not_supported "database status $property"}
    set response [m19_request [__m19_json one {SELECT json_object('op','db-status','db',$name,'property',$property,'reset',json(iif($reset,'true','false')))}]]
    return [list 0 [m19_field $response {$.current}] [m19_field $response {$.high}]]
  }
  rename sqlite3_db_filename m19_native_db_filename
  proc sqlite3_db_filename {name schema} {
    set name [m19_statement_db $name]
    set response [m19_request [__m19_json one {SELECT json_object('op','db-filename','db',$name,'schema',$schema)}]]
    return [m19_field $response {$.value}]
  }
  rename sqlite3_extended_errcode m19_native_extended_errcode
  proc sqlite3_extended_errcode {name} {return [m19_error_name [[m19_statement_db $name] extended_errorcode]]}
  rename sqlite3_extended_result_codes m19_native_extended_result_codes
  proc sqlite3_extended_result_codes {name enable} {
    set name [m19_statement_db $name]
    set enable [expr {!!$enable}]
    m19_request [__m19_json one {SELECT json_object('op','extended-result-codes','db',$name,'enable',json(iif($enable,'true','false')))}]
    return
  }
  rename sqlite3_errcode m19_native_errcode
  proc sqlite3_errcode {name} {return [m19_error_name [[m19_statement_db $name] errorcode]]}
  rename sqlite3_error_offset m19_native_error_offset
  proc sqlite3_error_offset {name} {
    set name [m19_statement_db $name]
    set response [m19_request [__m19_json one {SELECT json_object('op','get','db',$name,'property','error-offset')}]]
    return [m19_field $response {$.value}]
  }
  rename sqlite3_errmsg m19_native_errmsg
  proc sqlite3_errmsg {name} {
    set name [m19_statement_db $name]
    set response [m19_request [__m19_json one {SELECT json_object('op','get','db',$name,'property','errmsg')}]]
    return [m19_field $response {$.value}]
  }
  rename sqlite3_errmsg16 m19_native_errmsg16
  proc sqlite3_errmsg16 {name} {return [encoding convertto unicode [sqlite3_errmsg $name]]}
  rename sqlite3_limit m19_native_limit
  proc sqlite3_limit {name category value} {
    set name [m19_statement_db $name]
    if {![string is integer -strict $category]} {
      set names {SQLITE_LIMIT_LENGTH SQLITE_LIMIT_SQL_LENGTH SQLITE_LIMIT_COLUMN SQLITE_LIMIT_EXPR_DEPTH SQLITE_LIMIT_COMPOUND_SELECT SQLITE_LIMIT_VDBE_OP SQLITE_LIMIT_FUNCTION_ARG SQLITE_LIMIT_ATTACHED SQLITE_LIMIT_LIKE_PATTERN_LENGTH SQLITE_LIMIT_VARIABLE_NUMBER SQLITE_LIMIT_TRIGGER_DEPTH SQLITE_LIMIT_WORKER_THREADS SQLITE_LIMIT_PARSER_DEPTH SQLITE_LIMIT_SCHEMA SQLITE_LIMIT_TRIGGER_STEPS}
      set index [lsearch -exact $names $category]
      if {$index<0} {m19_not_supported "limit category $category"}
      set category $index
    }
    # Tcl accepts hexadecimal integer literals. SQLite CAST(text AS INTEGER)
    # does not, so normalize the actual integer before crossing the JSON bridge.
    set category [expr {wide($category)}]
    set value [expr {wide($value)}]
    set response [m19_request [__m19_json one {SELECT json_object('op','limit','db',$name,'category',CAST($category AS INTEGER),'value',CAST($value AS INTEGER))}]]
    return [m19_field $response {$.value}]
  }
  rename load_static_extension m19_native_load_static_extension
  rename sqlite_delete_function m19_native_delete_function
  rename sqlite_delete_collation m19_native_delete_collation
  proc m19_delete_registration {name registration type} {
    set name [m19_statement_db $name]
    set response [m19_request [__m19_json one {
      SELECT json_object('op','delete-registration','db',$name,'name',$registration,'type',$type)
    }]]
    return [m19_error_name [m19_field $response {$.value}]]
  }
  proc sqlite_delete_function {name function} {return [m19_delete_registration $name $function function]}
  proc sqlite_delete_collation {name collation} {return [m19_delete_registration $name $collation collation]}
  rename sqlite3_create_collation_v2 m19_native_create_collation_v2
  proc sqlite3_create_collation_v2 {name collation comparison destroy} {
    set name [m19_statement_db $name]
    m19_request [__m19_json one {SELECT json_object('op','collation','db',$name,'name',$collation,'callback',$comparison,'destroy',$destroy)}]
    return
  }
  rename add_test_utf16bin_collate m19_native_utf16bin_collate
  proc add_test_utf16bin_collate {name} {
    if {[file tail $::m19_source] ni {sortfault.test malloc.test} || $name ne "db" || ![info exists ::m19_shadows($name)]} {
      m19_not_supported {UTF16 binary collation outside reviewed sorter fault fixture}
    }
    m19_request [__m19_json one {SELECT json_object('op','utf16bin-fixture','db',$name)}]
    return
  }
  rename add_test_collate m19_native_add_test_collate
  rename test_translate m19_native_test_translate
  rename translate_selftest m19_native_translate_selftest
  proc translate_selftest {} {
    if {[file tail $::m19_source] ne "enc.test"} {m19_not_supported {UTF selftest outside reviewed source}}
    m19_request {{"op":"utf-selftest","db":""}}
    return
  }
  proc test_translate {value from to args} {
    if {[file tail $::m19_source] ne "enc.test" || [llength $args]>1} {m19_not_supported {UTF conversion fixture outside reviewed source}}
    if {[string toupper $from] eq "UTF8"} {set value [encoding convertto utf-8 $value]}
    binary scan $value H* hex
    return [binary format H* [m19_field [m19_request [__m19_json one {SELECT json_object('op','translate-fixture','db','','hex',$hex,'from',$from,'to',$to)}]] {$.value}]]
  }
  proc add_test_collate {name utf8 utf16le utf16be} {
    if {[file tail $::m19_source] eq "enc.test" && [list $utf8 $utf16le $utf16be] eq {0 0 1}} {
      set name [m19_statement_db $name]
      m19_request [__m19_json one {SELECT json_object('op','encoded-collation-fixture','db',$name,'encoding','UTF16BE')}]
      m19_emit adaptation {} {enc sole UTF16BE test comparator converts actual UTF8 callback bytes through public SQLite-compatible UTF16 utilities; no encoding-preference registry is simulated}
      return
    }
    if {[file tail $::m19_source] ni {schema.test schema2.test malloc.test} || $utf8 ni {0 1} || $utf8!=$utf16le || $utf8!=$utf16be} {
      m19_not_supported {encoding-specific test_collate requires a separate helper mapping}
    }
    set name [m19_statement_db $name]
    if {$utf8} {
      $name collate test_collate [list test_collate UTF-8]
    } else {
      set code [sqlite_delete_collation $name test_collate]
      if {$code ne "SQLITE_OK"} {error $code}
    }
    if {[file tail $::m19_source] eq "schema.test"} {
      m19_emit adaptation {} {schema test_collate registers/removes the public UTF-8 callback; original SQL tests invalidation and never invokes an encoding-specific comparison}
    } else {
      m19_emit adaptation {} {schema2 test_collate registers/removes the public UTF-8 callback; original SQL never invokes an encoding-specific comparison}
    }
  }
  proc load_static_extension {name args} {
    if {$args eq "prefixes" && [file tail $::m19_source] eq "prefixes.test"} {
      m19_request [__m19_json one {SELECT json_object('op','prefix-fixture','db',$name)}]
      return
    }
    if {$args eq "decimal" && [file tail $::m19_source] in {fpconv1.test nan.test}} {
      m19_request [__m19_json one {SELECT json_object('op','decimal-fixture','db',$name)}]
      return
    }
    if {$args eq "ieee754" && [file tail $::m19_source] in {atof2.test fpconv1.test fptest01.test nan.test}} {
      m19_request [__m19_json one {SELECT json_object('op','ieee-fixture','db',$name)}]
      return
    }
    if {$args eq "eval" && [file tail $::m19_source] in {misc8.test vtab1.test}} {
      m19_request [__m19_json one {SELECT json_object('op','extension-eval','db',$name)}]
      m19_emit adaptation {} {misc8 eval fixture executes all statements and cells with native separator, NULL, recursion-depth and direct-only contracts; original reentrant SQL and error goldens remain unchanged}
      return
    }
    if {$args eq "explain" && [file tail $::m19_source] eq "indexexpr2.test" &&
        [dict exists $::m19_execute_exclusions indexexpr2-4.200]} {
      m19_emit adaptation {} {indexexpr2 optional explain module is not installed; individually reviewed opcode assertions have native goldens and independent real-work owners}
      return
    }
    if {$args eq "wholenumber" && [file tail $::m19_source] in {index6.test index7.test analyze7.test percentile.test vtab1.test memdb.test tkt-2d1a5c67d.test}} {
      m19_request [__m19_json one {SELECT json_object('op','wholenumber-fixture','db',$name)}]
      if {[file tail $::m19_source] eq "analyze7.test"} {
        m19_emit adaptation {} {analyze7 wholenumber fixture retains all 256 original rows and index-specific ANALYZE statements with the tested native bounds and coercions}
      } else {
        m19_emit adaptation {} {index6/index7 wholenumber input uses a test-only managed virtual table with original native bounds, coercions, rowids and order consumption; full populations and SQL goldens remain unchanged}
      }
      return
    }
    if {$args eq "remember" && [file tail $::m19_source] eq "tabfunc01.test"} {
      m19_request [__m19_json one {SELECT json_object('op','array-fixture','action','install','db',$name)}]
      return
    }
    if {$args eq "series" && [file tail $::m19_source] in {with2.test join8.test merge1.test bestindexC.test tabfunc01.test}} {
      m19_request [__m19_json one {SELECT json_object('op','series-fixture','db',$name)}]
      if {[file tail $::m19_source] eq "with2.test"} {
        m19_emit adaptation {} {with2 series input uses a test-only managed virtual table with native hidden-bound and signed-step semantics; original CTE SQL and goldens remain unchanged}
      } elseif {[file tail $::m19_source] eq "join8.test"} {
        m19_emit adaptation {} {join8 series input uses the tested bounded managed virtual fixture; all eight 256-row populations and original outer-join assertions remain unchanged}
      } elseif {[file tail $::m19_source] eq "bestindexC.test"} {
        m19_emit adaptation {} {bestindexC series input uses the actual bounded managed virtual fixture; original IN-list constraints, joins, ranges and ordering remain unchanged}
      } elseif {[file tail $::m19_source] eq "tabfunc01.test"} {
        m19_emit adaptation {} {tabfunc01 uses owned series and typed-array input fixtures; all original constraints, bounds, mutations and SQL populations remain independently executed}
      } else {
        m19_emit adaptation {} {merge1 retains all six original bounded series streams and both complete 48-row merge permutations through the same managed virtual fixture}
      }
      return
    }
    if {$args eq "randomjson" && [file tail $::m19_source] in {json106.test json108.test}} {
      m19_request [__m19_json one {SELECT json_object('op','randomjson-fixture','db',$name)}]
      return
    }
    if {$args eq "qpvtab"} {
      m19_request [__m19_json one {SELECT json_object('op','query-plan-fixture','db',$name)}]
      return
    }
    if {$args eq "regexp" && [file tail $::m19_source] in {regexp1.test regexp2.test}} {
      m19_request [__m19_json one {SELECT json_object('op','regexp-fixture','db',$name)}]
      return
    }
    if {$args ne "strdup"} {m19_not_supported "static extension $args"}
    m19_request [__m19_json one {SELECT json_object('op','strdup','db',$name)}]
  }
  rename register_echo_module m19_native_register_echo_module
  proc m19_owned_array {type values} {
    if {[file tail $::m19_source] ne "tabfunc01.test"} {m19_not_supported {typed array outside reviewed table-function fixture}}
    set items {[]}
    foreach value $values {set items [__m19_json one {SELECT json_insert($items,'$[#]',CAST($value AS TEXT))}]}
    return [m19_field [m19_request [__m19_json one {SELECT json_object('op','array-fixture','action','allocate','db','db','type',$type,'values',json($items))}]] {$.value}]
  }
  foreach {type command} {int32 intarray_addr int64 int64array_addr double doublearray_addr char* textarray_addr} {
    rename $command m19_native_$command
    proc $command args [format {return [m19_owned_array %s $args]} $type]
  }
  rename register_tcl_module m19_native_register_tcl_module
  proc register_tcl_module {name {defaultCallback ""}} {
    if {[file tail $::m19_source] in {rowvalue5.test vtabL.test expert1.test fts4content.test returningfault.test} || [string match {bestindex*.test} [file tail $::m19_source]]} {
      m19_request [__m19_json one {SELECT json_object('op','tcl-query-module','db',$name,'defaultCallback',nullif($defaultCallback,''))}]
      m19_emit adaptation {} {rowvalue5 invokes original Tcl xConnect/xBestIndex/xFilter callbacks; index-info constraints and owned filter SQL use actual managed planning and cursor APIs}
      return
    }
    if {[file tail $::m19_source] ni {altertab.test alterlegacy.test}} {m19_not_supported {Tcl virtual module outside reviewed ALTER schema fixture}}
    set name [m19_statement_db $name]
    m19_request [__m19_json one {SELECT json_object('op','tcl-schema-module','db',$name)}]
    m19_emit adaptation {} {altertab Tcl module invokes the original xConnect callback and maps absent xRename to catalog-only rename; scan/update helpers remain unmapped}
    return SQLITE_OK
  }
  rename add_alignment_test_collations m19_native_alignment_collations
  proc add_alignment_test_collations {name} {
    if {[file tail $::m19_source] ne "mallocK.test"} {m19_not_supported {Unreviewed alignment fixture}}
    set name [m19_statement_db $name]
    m19_request [__m19_json one {SELECT json_object('op','alignment-collation-fixture','db',$name)}]
    return
  }
  proc file_control_data_version {name {schema main}} {
    set name [m19_statement_db $name]
    return [m19_field [m19_request [__m19_json one {SELECT json_object('op','file-data-version','db',$name,'schema',$schema)}]] {$.value}]
  }
  proc file_control_external_reader {name {schema main}} {
    if {[file tail $::m19_source] ne "external_reader.test"} {m19_not_supported {External reader observation outside reviewed source}}
    set name [m19_statement_db $name]
    set result [m19_request [__m19_json one {SELECT json_object('op','file-external-reader','db',$name,'schema',$schema)}]]
    return [m19_field $result {$.value}]
  }
  proc file_control_reservebytes {name value} {
    if {[file tail $::m19_source] ne "reservebytes.test"} {m19_not_supported {Reserve change outside reviewed source}}
    set name [m19_statement_db $name]
    set result [m19_request [__m19_json one {SELECT json_object('op','file-reserve-bytes','db',$name,'value',CAST($value AS INTEGER))}]]
    return [m19_error_name [m19_field $result {$.code}]]
  }
  proc register_echo_module {name} {
    if {[string match {vtab*.test} [file tail $::m19_source]] || [file tail $::m19_source] in {incrblob.test dbstatus.test misc7.test tkt3080.test tkt3121.test tkt3871.test fts4content.test altermalloc.test mallocK.test}} {
      set name [m19_statement_db $name]
      m19_request [__m19_json one {SELECT json_object('op','echo-complete-module','db',$name)}]
      return SQLITE_OK
    }
    if {[file tail $::m19_source] in {rowvaluevtab.test nulls1.test}} {
      set name [m19_statement_db $name]
      m19_request [__m19_json one {SELECT json_object('op','echo-query-module','db',$name)}]
      m19_emit adaptation {} {rowvaluevtab/nulls1 echo fixture uses actual leading-index constraints, owned bound backing statements and single-column ordering; native query text and SQL assertions remain retained}
      return SQLITE_OK
    }
    if {[file tail $::m19_source] ni {altercol.test altertab.test alterlegacy.test count.test fkey2.test without_rowid3.test}} {m19_not_supported {echo helper outside reviewed schema/count fixture}}
    set name [m19_statement_db $name]
    m19_request [__m19_json one {SELECT json_object('op','echo-module','db',$name)}]
    m19_emit adaptation {} {echo schema/count fixture: test8.c backing declaration, owned rowid scan and non-pattern rename; mutations and callback logs remain unmapped}
    return SQLITE_OK
  }
  rename register_fs_module m19_native_register_fs_module
  proc register_fs_module {name} {
    if {[file tail $::m19_source] ne "fts4content.test"} {m19_not_supported {file-content helper outside reviewed FTS4 source}}
    set name [m19_statement_db $name]
    m19_request [__m19_json one {SELECT json_object('op','fts-content-fs-module','db',$name)}]
    return SQLITE_OK
  }
  proc m19_echo_control {method args} {
    switch -- $method {
      log {
        # test8.c appends one element at a time; Tcl variable traces are
        # therefore invoked at the same callback boundaries.
        foreach value $args {lappend ::echo_module $value}
      }
      check {
        lassign $args callback table
        if {[info exists ::echo_module_fail($callback,$table)]} {
          error "echo-vtab-error: $::echo_module_fail($callback,$table)"
        }
      }
      transaction {
        lassign $args callback table
        set flag [expr {$callback eq "xBegin" ? "echo_module_begin_fail" : "echo_module_sync_fail"}]
        if {[info exists ::$flag] && [set ::$flag] eq $table} {
          # test8.c's Sync sentinel is -1, whose diagnostic is unknown error.
          # Managed callbacks use SQLITE_ERROR with the same owned message.
          if {$callback eq "xSync"} {error {unknown error}}
          error {SQL logic error}
        }
      }
      exists {return [info exists ::[lindex $args 0]]}
      get {return [set ::[lindex $args 0]]}
      command {return [expr {[llength [info commands [lindex $args 0]]]!=0}]}
      default {error "Unmapped echo helper control $method"}
    }
    return
  }
  rename register_tclvar_module m19_native_register_tclvar_module
  proc register_tclvar_module {name} {
    if {![string match {vtab*.test} [file tail $::m19_source]]} {m19_not_supported {unreviewed tclvar fixture source}}
    set name [m19_statement_db $name]
    m19_request [__m19_json one {SELECT json_object('op','tcl-variable-module','db',$name)}]
  }
  rename register_schema_module m19_native_register_schema_module
  proc register_schema_module {name} {
    if {[file tail $::m19_source] ne "vtab2.test"} {m19_not_supported {unreviewed schema fixture source}}
    set name [m19_statement_db $name]
    m19_request [__m19_json one {SELECT json_object('op','schema-fixture-module','db',$name)}]
  }
  # Same filtering and enumeration as test_tclvar.c. Values remain in Tcl
  # and xColumn reads them on demand; only the owned name list crosses IPC.
  proc m19_tclvar_filter_cmd {eq match glob regexp like} {
    set res {}
    set pattern $eq
    if {$pattern=={}} {set pattern $match}
    if {$pattern=={}} {set pattern *}
    foreach v [uplevel #0 info vars $pattern] {
      if {($glob=={} || [string match $glob [uplevel #0 set $v]])
       && ($like=={} || [string match [string map {% * _ ?} $like] [uplevel #0 set $v]])
       && ($regexp=={} || [regexp $regexp [uplevel #0 set $v]])} {lappend res $v}
    }
    return $res
  }
  proc m19_tclvar {method args} {
    switch -- $method {
      omit {return [expr {[info exists ::tclvar_set_omit] && $::tclvar_set_omit}]}
      get {
        set name [lindex $args 0]
        # The test module scans the Tcl interpreter, including its native
        # harness variables. These are opaque input cells, not measurements of
        # PumaDB. Keep their actual values; direct assertion reads stay guarded.
        set guarded {}
        foreach item [trace info variable ::$name] {
          if {[lindex [lindex $item 1] 0] in {m19_not_supported m19_xfer_counter m19_search_counter m19_fts3_grammar}} {
            lappend guarded $item
            trace remove variable ::$name [lindex $item 0] [lindex $item 1]
          }
        }
        set code [catch {uplevel #0 [list set $name]} result options]
        foreach item $guarded {trace add variable ::$name [lindex $item 0] [lindex $item 1]}
        return -options $options $result
      }
      set {return [uplevel #0 [list set {*}$args]]}
      unset {uplevel #0 [list unset -nocomplain [lindex $args 0]];return}
      filter {
        set options [dict create e {} m {} g {} r {} l {}]
        set index 1
        foreach kind [split [lindex $args 0] {}] {dict set options $kind [lindex $args $index];incr index}
        set rows {}
        foreach name [m19_tclvar_filter_cmd {*}[dict values $options]] {
          set elements [uplevel #0 [list array names $name]]
          if {[llength $elements]==0} {
            set element {}
            set empty [uplevel #0 [list array exists $name]]
            lappend rows [__m19_json one {SELECT json_array(CAST($name AS TEXT),CAST($element AS TEXT),CAST($name AS TEXT),CAST($empty AS TEXT))}]
          } else {
            foreach element $elements {
              set fullname ${name}($element)
              set empty [expr {$element eq ""}]
              lappend rows [__m19_json one {SELECT json_array(CAST($name AS TEXT),CAST($element AS TEXT),CAST($fullname AS TEXT),CAST($empty AS TEXT))}]
            }
          }
        }
        return \[[join $rows ,]\]
      }
      default {error "Unmapped tclvar fixture operation: $method"}
    }
  }
  rename sqlite3_test_control m19_native_test_control
  proc sqlite3_test_control {verb args} {
    if {$verb eq "SQLITE_TESTCTRL_LOCALTIME_FAULT" && [file tail $::m19_source] in {date.test tkt-bd484a090c.test} && [llength $args]==1 && [lindex $args 0] in {0 1 2}} {
      set mode [lindex $args 0]
      m19_request [__m19_json one {SELECT json_object('op','localtime-fixture','db','','mode',CAST($mode AS INTEGER))}]
      return
    }
    if {$verb eq "SQLITE_TESTCTRL_SORTER_MMAP" && [llength $args]==2 &&
        [lindex $args 0] eq "db" && [info exists ::m19_shadows(db)] &&
        (([file tail $::m19_source] eq "sortfault.test" && [lindex $args 1] in {0 100000 2000000}) ||
         ([file tail $::m19_source] eq "sort.test" && $::m19_case eq "" && [lindex $args 1] in {0 1000000}) ||
         ([file tail $::m19_source] eq "sort3.test" &&
          (($::m19_case eq "sort3-1.1" && [lindex $args 1] eq "0") ||
           ($::m19_case eq "sort3-1.2" && [lindex $args 1] eq "1000000") ||
           ($::m19_case eq "" && [lindex $args 1] in {5000000 0x7FFFFFFF}))))} {
      m19_emit adaptation {} {sort native sorter-only mmap threshold has no managed counterpart; managed bounded run files use their ordinary read path and every original SQL assertion remains retained}
      return
    }
    if {[file tail $::m19_source] in {expridx1.test intreal.test imposter1.test} && $verb eq "SQLITE_TESTCTRL_IMPOSTER" && [llength $args]==4 && [lrange $args 0 1] eq {db main}} {
      set enabled [lindex $args 2]
      set root [lindex $args 3]
      set reset [expr {[file tail $::m19_source] eq "imposter1.test" && $::m19_case eq "imposter-3.1" && $enabled==0 && $root==1}]
      if {$reset} {set root 0}
      if {($enabled==0 && $root!=0) || ($enabled==1 && $root<=0) || $enabled ni {0 1}} {m19_not_supported {unreviewed imposter fixture arguments}}
      m19_request [__m19_json one {SELECT json_object('op','imposter-root','db','db','root',CAST($root AS INTEGER),'reset',json(iif($reset,'true','false')))}]
      if {[file tail $::m19_source] eq "intreal.test"} {
        m19_emit adaptation {} {intreal imposter fixture aliases actual table/index roots with transient untyped metadata; original records, full boundary values and SQL remain unchanged}
      } else {
        m19_emit adaptation {} {expridx1 imposter fixture aliases an existing index root with transient parsed WITHOUT ROWID metadata; all original index mutations execute through ordinary SQL and storage}
      }
      return
    }
    if {[file tail $::m19_source] in {returning1.test subquery.test} && $verb eq "SQLITE_TESTCTRL_INTERNAL_FUNCTIONS" && $args eq "db"} {
      m19_request [__m19_json one {SELECT json_object('op','test-column-affinity','db','db')}]
      m19_emit adaptation {} {Internal affinity(column) fixture observes actual resolved managed column metadata; other internal functions and expression shapes remain unavailable}
      return
    }
    if {[file tail $::m19_source] in {alter.test altertab.test alterqf.test expr.test fkey2.test without_rowid3.test} && $verb eq "SQLITE_TESTCTRL_INTERNAL_FUNCTIONS" && $args eq "db"} {
      m19_emit adaptation {} {INTERNAL_FUNCTIONS control: named private helper assertions excluded; surrounding public SQL retained}
      return
    }
    if {[file tail $::m19_source] eq "altercol.test" && $verb eq "SQLITE_TESTCTRL_INTERNAL_FUNCTIONS" && $args eq "db"} {
      m19_emit adaptation {} {INTERNAL_FUNCTIONS control: private rename function assertion explicitly excluded; default public inaccessibility retained}
      return
    }
    m19_not_supported "test-control $verb"
  }
  rename optimization_control m19_native_optimization_control
  proc optimization_control {name optimization enabled} {
    if {[file tail $::m19_source] in {existsexpr.test merge1.test} && $optimization eq "all"} {
      if {$enabled} {
        m19_request [__m19_json one {SELECT json_object('op','optimizer-control','db',$name,'mask',0)}]
      } else {
        m19_request [__m19_json one {SELECT json_object('op','optimizer-supported-off','db',$name)}]
      }
      m19_emit adaptation {} {Reviewed modern plan schedule enables or disables the actual supported managed optimization set; no unmapped native mask is claimed}
      return
    }
    if {([file tail $::m19_source] in {join2.test window1.test unionall.test where3.test} && $optimization eq "all" && !$enabled) ||
        ([file tail $::m19_source] eq "selectB.test" && $optimization eq "query-flattener" && $enabled) ||
        ([file tail $::m19_source] eq "transitive1.test" && $optimization eq "transitive" && $enabled) ||
        ([file tail $::m19_source] in {tkt-18458b1a.test tkt-a7debbe0.test} && $optimization in {query-flattener push-down} && $enabled)} {
      # These SQL-only permutations do not assert the native all-bits mask.
      # Disable the actual managed counterpart set; a single enabled option
      # replaces that set, as test1.c does, rather than toggling prior state.
      set name [m19_statement_db $name]
      set response [m19_request [__m19_json one {SELECT json_object('op','optimizer-supported-off','db',$name)}]]
      set mask [m19_field $response {$.value}]
      if {$enabled} {
        set bit [expr {$optimization eq "query-flattener" ? 1 : $optimization eq "push-down" ? 4096 : 128}]
        set mask [expr {$mask & ~$bit}]
        m19_request [__m19_json one {SELECT json_object('op','optimizer-control','db',$name,'mask',CAST($mask AS INTEGER))}]
      }
      m19_emit adaptation {} {Reviewed SQL-only optimizer permutations replace the actual supported managed mask; all-off and single-on do not claim unmapped native bits or return a fabricated native mask}
      return $mask
    }
    if {[file tail $::m19_source] eq "autoindex4.test" && $name eq "db" &&
        $optimization eq "all" && $enabled eq "0" &&
        [dict exists $::m19_execute_exclusions $::m19_case] &&
        [regexp {^autoindex4-4\.(1|2|3|4|5\.[123]|6|7|8)\.3$} $::m19_case]} {
      # This original private-mask assertion is excluded individually. Keep
      # its SQL running with every supported managed control disabled; never
      # pretend this is the same native all-bits implementation contract.
      set name [m19_statement_db $name]
      set response [m19_request [__m19_json one {SELECT json_object('op','optimizer-supported-off','db',$name)}]]
      m19_emit adaptation $::m19_case {autoindex4 excluded native all-off control disables every supported managed rewrite; exact native mask and unchanged SQL goldens have separate WAL owners, not an invented mask equivalent}
      return [m19_field $response {$.value}]
    }
    if {[file tail $::m19_source] eq "with6.test" && $name eq "db" && $optimization eq "order-by-subquery" && $enabled eq "off"} {
      m19_request {{"op":"optimizer-control","db":"db","mask":268435456}}
      m19_emit adaptation {} {with6 order-by-subquery off disables actual managed derived-order reuse; the original SQL, output ordering and native optimizer control are retained}
      return 268435456
    }
    if {[file tail $::m19_source] in {selectB.test selectD.test transitive1.test unionall.test window1.test windowpushd.test coveridxscan.test orderby1.test orderby2.test skipscan1.test join2.test autoindex4.test where3.test eqp.test tkt-18458b1a.test tkt-a7debbe0.test}} {
      set on [expr {$enabled ? 1 : 0}]
      set mask 0
      if {$optimization eq "all" && $on} {
        # all/on replaces the native disable mask with zero.
      } elseif {!$on && $optimization ne "all"} {
        foreach option [split $optimization ,] {
          switch -- $option {
            none {}
            query-flattener {set mask [expr {$mask | 1}]}
            groupby-order {set mask [expr {$mask | 4}]}
            cover-idx-scan {set mask [expr {$mask | 32}]}
            order-by-idx-join {set mask [expr {$mask | 64}]}
            transitive {set mask [expr {$mask | 128}]}
            omit-noop-join {set mask [expr {$mask | 256}]}
            push-down {set mask [expr {$mask | 4096}]}
            skip-scan {set mask [expr {$mask | 16384}]}
            order-by-subquery {
              if {[file tail $::m19_source] ne "eqp.test"} {m19_not_supported "optimization-control $optimization $enabled"}
              set mask [expr {$mask | 268435456}]
            }
            default {m19_not_supported "optimization-control $optimization $enabled"}
          }
        }
      } else {
        # test1.c enables one option by disabling every other bit. Do not
        # pretend it is a cumulative toggle while other bits are unmapped.
        m19_not_supported "optimization-control $optimization $enabled"
      }
      set name [m19_statement_db $name]
      m19_request [__m19_json one {SELECT json_object('op','optimizer-control','db',$name,'mask',CAST($mask AS INTEGER))}]
      m19_emit adaptation {} {Connection-local optimizer disable mask controls real managed flattening, group-order, push-down, transitive, covering-scan and skip-scan paths; unmapped masks fail closed}
      return $mask
    }
    m19_not_supported "optimization-control $optimization $enabled"
  }
  rename save_prng_state m19_native_save_prng_state
  rename restore_prng_state m19_native_restore_prng_state
  proc save_prng_state {} {
    if {$::m19_fts_fault_model} {
      m19_request {{"op":"rowid-prng","db":"db","action":"save"}}
      return {}
    }
    if {[file tail $::m19_source] in {fts5prefix.test walslow.test} && $::m19_case eq ""} {
      m19_emit adaptation {} {FTS5 prefix declaration equivalence saves and restores the real test VFS entropy stream; every original document and within-engine shadow-content checksum remains unchanged}
      m19_request {{"op":"rowid-prng","db":"db","action":"save"}}
      return {}
    }
    if {[file tail $::m19_source] ne "rowid.test" || $::m19_case ne "rowid-12.2"} {
      m19_not_supported {PRNG save outside reviewed rowid collision fixture}
    }
    m19_emit adaptation {} {rowid PRNG controls save and restore an independent test-only VFS entropy stream; original inserts, every collision iteration and SQLITE_FULL golden execute unchanged}
    m19_request {{"op":"rowid-prng","db":"db","action":"save"}}
    return {}
  }
  proc restore_prng_state {} {
    if {$::m19_fts_fault_model} {
      m19_request {{"op":"rowid-prng","db":"db","action":"restore"}}
      return {}
    }
    if {[file tail $::m19_source] in {fts5prefix.test walslow.test} && $::m19_case eq ""} {
      m19_request {{"op":"rowid-prng","db":"db","action":"restore"}}
      return {}
    }
    if {[file tail $::m19_source] ne "rowid.test" ||
        ![regexp {^rowid-12\.(3\.([1-9]|[1-9][0-9])|4)$} $::m19_case]} {
      m19_not_supported {PRNG restore outside reviewed rowid collision fixture}
    }
    m19_request {{"op":"rowid-prng","db":"db","action":"restore"}}
    return {}
  }
  proc reset_prng_state {} {
    if {[file tail $::m19_source] ni {fts3corrupt4.test fts5vocab2.test} || $::m19_case ne ""} {
      m19_not_supported {PRNG reset outside the reviewed FTS input fixtures}
    }
    m19_request {{"op":"fts-corruption-prng","db":"db"}}
    m19_emit adaptation {} {FTS fixture random inputs use the pinned SQLite ChaCha20 zero-seed algorithm and exact short-request consumption order; all original lengths and endian-specific assertions remain}
    return
  }
  proc extra_schema_checks {enabled} {
    if {[file tail $::m19_source] ni {dbfuzz001.test fts3corrupt4.test fts3corrupt7.test corruptL.test} || $enabled ni {0 1}} {
      m19_not_supported {extra schema checks outside the owned FTS corruption sources}
    }
    m19_emit adaptation {} {FTS corruption fixtures map EXTRA_SCHEMA_CHECKS to an owned connection switch for early rootpage checks; the original damaged image and all subsequent reader checks remain intact}
    m19_request [__m19_json one {SELECT json_object('op','fts-extra-schema-checks','db','','enabled',json(CASE WHEN $enabled THEN 'true' ELSE 'false' END))}]
    return
  }
  if {[file tail $::m19_source] eq "wal64k.test"} {
  # The managed growth fixture works on every host. Windows has no native
  # Unix syscall command to rename; its native source keeps the original guard.
  if {[llength [info commands test_syscall]]} {rename test_syscall m19_native_test_syscall}
  proc test_syscall {operation bytes} {
    if {[file tail $::m19_source] ne "wal64k.test" || $operation ne "pagesize" || $bytes ni {65536 -1}} {
      m19_not_supported {native syscall override outside the owned WAL mapping-geometry fixture}
    }
    set quantum [expr {$bytes==-1 ? 0 : $bytes}]
    m19_request [__m19_json one {SELECT json_object('op','storage-map-quantum','db','','bytes',CAST($quantum AS INTEGER))}]
    m19_emit adaptation {} {wal64k overrides actual managed SHM file-growth geometry to 64 KiB; this is not a 64 KiB host result}
    return
  }
  }
  if {[file tail $::m19_source] eq "syscall.test"} {
    rename test_syscall m19_native_test_syscall
    proc test_syscall {operation args} {
      switch -- $operation {
        defaultvfs {return unix}
        reset {
          if {[llength $args]} {error {Unreviewed syscall reset}}
          m19_request {{"op":"storage-native-syscall","db":"","position":0}}
          return {}
        }
        install {
          if {$args ne "open"} {error {Unreviewed syscall installation}}
          return {}
        }
        errno {
          if {$args ne {open EINTR}} {error {Unreviewed syscall errno}}
          return {}
        }
        fault {
          if {[llength $args]!=2 || [lindex $args 1]!=0} {error {Unreviewed syscall fault}}
          set position [lindex $args 0]
          set result [m19_request [__m19_json one {SELECT json_object('op','storage-native-syscall','db','','position',CAST($position AS INTEGER))}]]
          return [m19_field $result {$.hits}]
        }
        default {m19_not_supported "Unreviewed syscall operation $operation"}
      }
    }
  }
  proc vfs_shmlock {name schema kind action slot count} {
    if {[file tail $::m19_source] ne "shmlock.test" || $schema ne "main" ||
        $kind ni {shared exclusive s e} || $action ni {lock unlock}} {m19_not_supported {Unreviewed raw SHM lock fixture}}
    set exclusive [expr {$kind in {exclusive e}}]
    set unlock [expr {$action eq "unlock"}]
    set result [m19_request [__m19_json one {SELECT json_object('op','storage-shm-lock','db',$name,
      'slot',CAST($slot AS INTEGER),'count',CAST($count AS INTEGER),'exclusive',json(iif($exclusive,'true','false')),'unlock',json(iif($unlock,'true','false')))}]]
    return [m19_error_name [m19_field $result {$.value}]]
  }
  array set ::m19_storage_vfs_script {}
  array set ::m19_storage_vfs_filter {}
  proc vfs_set_readmark {name schema slot args} {
    if {[file tail $::m19_source] ne "walvfs.test" || $name ne "db" || $schema ne "main" ||
        $slot ni {1 2 3 4} || [llength $args]>1} {m19_not_supported {Unreviewed read-mark edit}}
    set image [tvfs shm test.db]
    set offset [expr {100 + 4*$slot}]
    if {[llength $args]} {
      set value [lindex $args 0]
      if {$value ni {1 100}} {error {Unreviewed read-mark value}}
      set image [string replace $image $offset [expr {$offset+3}] [binary format i $value]]
      tvfs shm test.db $image
    }
    binary scan [string range $image $offset [expr {$offset+3}]] i value
    m19_emit storage-readmark $::m19_case [list $slot $args $value]
    return $value
  }
  rename testvfs m19_native_testvfs
  proc testvfs {name args} {
    if {[file tail $::m19_source] ni {vacuum-into.test vacuum5.test e_walckpt.test walro.test walro2.test walprotocol.test walprotocol2.test interrupt2.test wal2.test wal3.test walcrash3.test pager2.test index5.test incrblob3.test zerodamage.test walnoshm.test walsetlk.test walvfs.test nolock.test pagerfault.test pager1.test} &&
        !([file tail $::m19_source] eq "client.tcl" && $::m19_worker_root ne "")} {m19_not_supported {unreviewed managed storage VFS source}}
    # This wrapper always uses the underlying OS shared-memory implementation.
    if {$args ni {{} {-default 1} {-fullshm 1} {-default 1 -fullshm 1}} &&
        !([file tail $::m19_source] in {wal2.test pager1.test} && $args eq {-noshm 1}) && !([file tail $::m19_source] eq "pager1.test" && $args eq {-iversion 1})} {m19_not_supported "storage VFS options $args"}
    set default [expr {[lsearch -exact $args -default]>=0}]
    set no_shm [expr {[lsearch -exact $args -noshm]>=0 || ([file tail $::m19_source] eq "pager1.test" && $args eq {-iversion 1})}]
    set observe_locks [expr {[file tail $::m19_source] eq "nolock.test"}]
    set ::m19_storage_vfs_script($name) ""
    set ::m19_storage_vfs_filter($name) {}
    m19_request [__m19_json one {SELECT json_object('op','storage-vfs','db','','name',$name,'method','create','default',json(iif($default,'true','false')),'noShm',json(iif($no_shm,'true','false')),'observeMainLocks',json(iif($observe_locks,'true','false')),'resourceFaults',json(iif($::m19_storage_fault_model,'true','false')))}]
    interp alias {} $name {} m19_storage_vfs_command $name
    return $name
  }
  proc m19_storage_vfs_command {name method args} {
    if {$method eq "devchar" && [file tail $::m19_source] eq "pager1.test" && [llength $args]==1} {
      set value [lindex $args 0]
      if {$value ni {{} safe_append sequential}} {error {Unreviewed pager device characteristic}}
      set sequential [expr {$value eq "sequential"}]
      m19_request [__m19_json one {SELECT json_object('op','storage-vfs','db','','name',$name,'method','sequential','value',json(iif($sequential,'true','false')))}]
      m19_emit adaptation $::m19_case [list {Actual owned VFS SequentialWrites capability; native safe_append has no owned hint and retains conservative WAL synchronization} $value]
      return
    }
    if {$method eq "sectorsize" && [file tail $::m19_source] in {pager2.test zerodamage.test pagerfault.test pager1.test} && [llength $args]==1} {
      set value [lindex $args 0]
      if {$value ni {512 1024 2048 4096 8192} && !([file tail $::m19_source] eq "pager1.test" && $value in {16 32 64 128 256 16384 32768 65536 131072 262144})} {error {Unreviewed pager sector size}}
      m19_request [__m19_json one {SELECT json_object('op','storage-vfs','db','','name',$name,'method','sectorsize','value',CAST($value AS INTEGER))}]
      m19_emit adaptation $::m19_case "Actual managed VFS sector size is $value"
      return
    }
    if {$method eq "shm" && [file tail $::m19_source] in {wal2.test wal3.test walprotocol.test walvfs.test} && [llength $args] in {1 2}} {
      set path [lindex $args 0]
      set request [__m19_json one {SELECT json_object('op','storage-vfs','db','','name',$name,'method','shm','path',$path)}]
      if {[llength $args]==2} {
        binary scan [lindex $args 1] H* hex
        set request [__m19_json one {SELECT json_set($request,'$.hex',$hex)}]
      }
      set response [m19_request $request]
      return [binary format H* [m19_field $response {$.hex}]]
    }
    if {$method eq "delete" && $args eq {}} {
      m19_request [__m19_json one {SELECT json_object('op','storage-vfs','db','','name',$name,'method','delete')}]
      unset ::m19_storage_vfs_script($name) ::m19_storage_vfs_filter($name)
      rename $name {}
      return
    }
    if {$method eq "script" && [llength $args]<=1} {
      if {![llength $args]} {return $::m19_storage_vfs_script($name)}
      set value [lindex $args 0]
      set ::m19_storage_vfs_script($name) $value
      m19_request [__m19_json one {SELECT json_object('op','storage-vfs','db','','name',$name,'method','script','value',$value)}]
      return
    }
    if {$method eq "filter" && [llength $args]<=1} {
      if {![llength $args]} {return $::m19_storage_vfs_filter($name)}
      set value [lindex $args 0]
      set json {[]}
      foreach operation $value {
        if {$operation ni {xOpen xRead xWrite xTruncate xSync xClose xDelete xAccess xShmLock xShmMap xShmOpen xShmBarrier} &&
            !([file tail $::m19_source] eq "nolock.test" && $operation in {xLock xUnlock xCheckReservedLock})} {m19_not_supported "Unmapped storage VFS operation $operation"}
        set json [__m19_json one {SELECT json_insert($json,'$[#]',$operation)}]
      }
      set ::m19_storage_vfs_filter($name) $value
      m19_request [__m19_json one {SELECT json_object('op','storage-vfs','db','','name',$name,'method','filter','value',json($json))}]
      return
    }
    m19_not_supported "storage VFS command $method $args"
  }
  # A native helper must never inspect the bookkeeping-only shadow connection
  # and accidentally qualify a managed assertion. Unknown C adapters fail
  # closed and remain pending until they have an explicit managed mapping.
  # These commands operate on bytes/files or immutable platform metadata;
  # they never use the bookkeeping-only native connection as an oracle.
  # The two corruption markers only toggle native debug assertions through
  # TESTCTRL_NEVER_CORRUPT (test1.c). They do not query a connection or change
  # production corruption handling; managed SQL still performs all checks.
  proc m19_storage_thread {method name {argument ""}} {
    if {[file tail $::m19_source] ni {thread1.test thread2.test}} {m19_not_supported {Unreviewed dedicated thread fixture}}
    set response [m19_request [__m19_json one {SELECT json_object('op','storage-thread','db','',
      'method',$method,'thread',$name,'argument',CAST($argument AS TEXT))}]]
    m19_emit storage-thread-operation $::m19_case [__m19_json one {SELECT json_object('method',$method,'thread',$name,'result',json($response))}]
    set result [m19_field $response {$.value}]
    if {$method eq "result"} {return [m19_error_name $result]}
    return $result
  }
  proc thread_create {name path} {m19_storage_thread create $name $path}
  proc thread_halt {name} {m19_storage_thread halt $name}
  proc thread_wait {name} {m19_storage_thread wait $name}
  proc thread_compile {name sql} {m19_storage_thread compile $name $sql}
  proc thread_step {name} {m19_storage_thread step $name}
  proc thread_result {name} {m19_storage_thread result $name}
  proc thread_finalize {name} {m19_storage_thread finalize $name}
  proc thread_argc {name} {m19_storage_thread argc $name}
  proc thread_argv {name column} {m19_storage_thread argv $name $column}
  proc thread_colname {name column} {m19_storage_thread colname $name $column}
  proc thread_swap {first second} {m19_storage_thread swap $first $second}
  if {[file tail $::m19_source] in {existsfault.test wal.test fuzz3.test}} {
    rename autoinstall_test_functions m19_native_autoinstall_test_functions
    proc autoinstall_test_functions {} {
      m19_emit adaptation {} {Reviewed fixture registrations are installed on each managed open; fuzz3 uses the existing managed md5sum counterpart, while the other reviewed sources call none of these native helper functions}
    }
  }
  if {[file tail $::m19_source] eq "fuzz3.test"} {
    rename pcache_stats m19_native_pcache_stats
    proc pcache_stats {} {
      # The source only asserts that the cache is empty after closing and
      # reopening every connection. Observe managed pages, not the shadow DB.
      set response [m19_request {{"op":"fuzz-cache-pages","db":""}}]
      return [list current [m19_field $response {$.value}]]
    }
  }
  set pure_helpers {fpnum_compare md5 md5file md5-10x8 md5file-10x8 hexio_get_int hexio_render_int16 hexio_render_int32 hexio_read hexio_write decode_hexdb binarize working_64bit_int clang_sanitize_address filc_build breakpoint database_may_be_corrupt database_never_corrupt sqlite3_fts3_may_be_corrupt sqlite3_fts5_may_be_corrupt tcl_variable_type}
  # date4's independent expected values come from libc, not either engine's
  # SQL date implementation. Keep its entire 24,859-day input population.
  if {[file tail $::m19_source] eq "date4.test"} {lappend pure_helpers strftime}
  if {[file tail $::m19_source] eq "walbig.test"} {lappend pure_helpers fake_big_file}
  # These helpers only decode supplied bytes or generate deterministic token
  # inputs. They never inspect a native database. FTS varint engine round trips
  # have their separate managed owner in fts3varint.test.
  if {[regexp {^fts[345].*\.test$} [file tail $::m19_source]]} {
    lappend pure_helpers read_fts3varint make_fts3record
  }
  if {[file tail $::m19_source] eq "fts5hash.test"} {lappend pure_helpers sqlite3_fts5_token_hash}
  # fts3_test.c compares supplied Tcl token lists with its independent naive
  # NEAR model. It does not open or read a database or invoke FTS evaluation.
  if {[file tail $::m19_source] eq "fts3auto.test"} {lappend pure_helpers fts3_near_match}
  # superlock's native helper is a real external lock holder in this Tcl
  # process. Application SQL stays in the distinct managed worker process.
  set external_helpers {}
  if {[file tail $::m19_source] eq "superlock.test"} {lappend external_helpers sqlite3demo_superlock}
  foreach command $m19_native_commands {
    if {$command in $tcl_commands || $command in $pure_helpers || $command in $external_helpers || [llength [info procs $command]]} continue
    if {$command in {sqlite3 sqlite3_connection_pointer sqlite3_db_config sqlite3_memdebug_settitle}} continue
    rename $command __m19_blocked_$command
    interp alias {} $command {} m19_not_supported "native helper $command"
  }
  rename sqlite3_memdebug_settitle __m19_native_memdebug_settitle
  proc sqlite3_memdebug_settitle {title} {return}
  proc fts3_test_varint {value} {
    if {[file tail $::m19_source] ne "fts3varint.test"} {m19_not_supported {FTS varint helper outside reviewed source}}
    set value [expr {wide($value)}]
    m19_request [__m19_json one {SELECT json_object('op','fts-varint','db','','value',CAST($value AS INTEGER))}]
    return
  }
  proc btree_varint_test {start multiplier count increment} {
    if {[file tail $::m19_source] ne "varint.test"} {m19_not_supported {B-tree varint helper outside reviewed source}}
    foreach name {start multiplier count increment} {set $name [expr {wide([set $name]) & 0xffffffff}]}
    m19_request [__m19_json one {SELECT json_object('op','storage-varint','db','',
      'start',CAST($start AS INTEGER),'multiplier',CAST($multiplier AS INTEGER),
      'count',CAST($count AS INTEGER),'increment',CAST($increment AS INTEGER))}]
    return
  }
  proc m19_register_rtree {database fixture {script ""}} {
    if {[file tail $::m19_source] ni {rtree3.test rtree9.test rtreeE.test rtreedoc2.test rtreedoc3.test}} {m19_not_supported {RTREE helper outside reviewed source family}}
    set database [m19_statement_db $database]
    set code [catch {m19_request [__m19_json one {SELECT json_object('op','rtree-fixture','db',$database,'fixture',$fixture,'script',$script)}]} result options]
    if {$code} {
      if {$fixture eq "cube" && $result eq "out of memory"} {return SQLITE_NOMEM}
      return -options $options $result
    }
    if {$fixture eq "box"} {return [m19_field $result {$.registration}]}
    if {$fixture eq "qbox"} {return}
    return SQLITE_OK
  }
  proc register_cube_geom {database} {m19_register_rtree $database cube}
  proc register_circle_geom {database} {m19_register_rtree $database circle}
  proc register_box_geom {database script} {m19_register_rtree $database box $script}
  proc register_box_query {database script} {m19_register_rtree $database qbox $script}
  proc sqlite3_fts5_register_matchinfo {database} {
    if {![string match fts5*.test [file tail $::m19_source]]} {m19_not_supported {FTS matchinfo fixture outside reviewed FTS5 source family}}
    set database [m19_statement_db $database]
    m19_request [__m19_json one {SELECT json_object('op','fts-matchinfo-fixture','db',$database)}]
    return
  }
  proc install_fts3_rank_function {database} {
    if {[file tail $::m19_source] ne "fts3rank.test"} {m19_not_supported {FTS rank fixture outside reviewed source}}
    set database [m19_statement_db $database]
    m19_request [__m19_json one {SELECT json_object('op','fts-rank-fixture','db',$database)}]
    return
  }
  proc sqlite3_fts5_register_str {database} {
    if {[file tail $::m19_source] ne "fts5trigram.test"} {m19_not_supported {FTS counted-string fixture outside reviewed source}}
    set database [m19_statement_db $database]
    m19_request [__m19_json one {SELECT json_object('op','fts-string-fixture','db',$database)}]
    return
  }
  proc sqlite3_fts5_register_fts5tokenize {database} {
    if {[file tail $::m19_source] ni {fts5tok1.test fts5tok2.test}} {m19_not_supported {FTS tokenizer table outside reviewed sources}}
    set database [m19_statement_db $database]
    m19_request [__m19_json one {SELECT json_object('op','fts-tokenize-table','db',$database)}]
    return
  }

  proc sqlite3_fts5_drop_corrupt_table {database schema table} {
    if {[file tail $::m19_source] ne "fts5corrupt8.test"} {m19_not_supported {FTS corrupt-table drop outside reviewed source}}
    m19_emit adaptation $::m19_case {FTS corrupt-table drop executes the original data/config repair and DROP through the owned API, restoring DEFENSIVE even on failure}
    m19_request [__m19_json one {SELECT json_object('op','fts-drop-corrupt','db',$database,'schema',$schema,'table',$table)}]
    return
  }
  proc sqlite3_fts5_create_function {database name callback} {
    if {![string match fts5*.test [file tail $::m19_source]]} {
      m19_not_supported {FTS extension callback outside reviewed FTS5 source family}
    }
    set database [m19_statement_db $database]
    m19_request [__m19_json one {SELECT json_object('op','fts-function','db',$database,'name',$name,'callback',$callback)}]
    return
  }
  proc sqlite3_fts5_create_tokenizer {args} {
    if {![string match fts5*.test [file tail $::m19_source]]} {m19_not_supported {FTS tokenizer outside reviewed source family}}
    if {[llength $args]<3} {error {wrong # args: should be "sqlite3_fts5_create_tokenizer ?OPTIONS? DB NAME SCRIPT"}}
    set version2 0
    set version 2
    set parent ""
    set options [lrange $args 0 end-3]
    for {set i 0} {$i<[llength $options]} {incr i} {
      set option [lindex $options $i]
      set matches [lsearch -all -inline -glob {-v2 -parent -version} $option*]
      if {[llength $matches]!=1} {m19_not_supported "FTS tokenizer option $option"}
      set option [lindex $matches 0]
      if {$option eq "-v2"} {set version2 1;continue}
      incr i
      if {$i==[llength $options]} {error "option requires an argument: $option"}
      if {$option eq "-parent"} {set parent [lindex $options $i]} else {set version [lindex $options $i]}
    }
    foreach {database name callback} [lrange $args end-2 end] break
    set database [m19_statement_db $database]
    m19_request [__m19_json one {SELECT json_object('op','fts-tokenizer','db',$database,'name',$name,'callback',$callback,'parent',nullif($parent,''),'version2',json(iif($version2,'true','false')),'version',CAST($version AS INTEGER))}]
    return
  }
  proc sqlite3_fts5_token {args} {
    set flags 0
    if {[llength $args]==4 && [string length [lindex $args 0]]>=2 && [string match [lindex $args 0]* -colocated]} {
      set flags 1
      set args [lrange $args 1 end]
    }
    if {[llength $args]!=3} {error {wrong # args: should be "sqlite3_fts5_token ?-colocated? TEXT START END"}}
    foreach {token start end} $args break
    foreach value [list $start $end] {if {![string is integer -strict $value]} {error "expected integer but got \"$value\""}}
    m19_request [__m19_json one {SELECT json_object('op','fts-token','db','','hex',hex(CAST($token AS BLOB)),'start',CAST($start AS INTEGER),'end',CAST($end AS INTEGER),'flags',CAST($flags AS INTEGER))}]
    return SQLITE_OK
  }
  proc sqlite3_fts5_locale {} {
    return [m19_field [m19_request {{"op":"fts-locale","db":""}}] {$.value}]
  }
  proc sqlite3_fts5_register_origintext {database} {
    if {![string match fts5*.test [file tail $::m19_source]]} {
      m19_not_supported {origintext tokenizer outside reviewed FTS5 source family}
    }
    set database [m19_statement_db $database]
    m19_request [__m19_json one {SELECT json_object('op','fts-origintext-fixture','db',$database)}]
    return
  }
  proc sqlite3_fts5_tokenize {args} {
    set subst 0
    if {[llength $args]==4} {
      set option [lindex $args 0]
      if {$option ne "-subst"} {error "unrecognized option: $option"}
      set subst 1
      set args [lrange $args 1 end]
    }
    if {[llength $args]!=3} {error {wrong # args: should be "sqlite3_fts5_tokenize ?-subst? DB NAME TEXT"}}
    lassign $args database tokenizer text
    set database [m19_statement_db $database]
    set arguments {[]}
    foreach argument $tokenizer {
      set arguments [__m19_json one {SELECT json_insert($arguments,'$[#]',CAST($argument AS TEXT))}]
    }
    set text [m19_copy_string $text]
    set hex [__m19_json one {SELECT hex(CAST($text AS BLOB))}]
    set response [m19_request [__m19_json one {SELECT json_object('op','fts-tokenize','db',$database,'arguments',json($arguments),'hex',$hex)}]]
    set result {}
    foreach token [__m19_json eval {SELECT value FROM json_each($response,'$.tokens')}] {
      lappend result [m19_utf8_counted [binary format H* [m19_field $token {$.hex}]]]
      if {$subst} {
        lappend result [m19_utf8_counted [binary format H* [m19_field $token {$.original}]]]
      } else {
        lappend result [m19_field $token {$.start}] [m19_field $token {$.end}]
      }
    }
    return $result
  }
  proc uses_stmt_journal {stmt} {
    if {[file tail $::m19_source] eq "fkey8.test" &&
        $::m19_case in {fkey8-1.1 fkey8-1.2.1 fkey8-1.2.2 fkey8-1.2.3 fkey8-1.3 fkey8-1.4 fkey8-1.5.1 fkey8-1.5.2 fkey8-1.5.3 fkey8-1.6.1 fkey8-1.6.2 fkey8-1.6.3 fkey8-1.6.4} &&
        [dict exists $::m19_execute_exclusions $::m19_case] &&
        [info exists ::m19_occurrences($::m19_case)] &&
        $::m19_occurrences($::m19_case) in [dict get $::m19_execute_exclusions $::m19_case]} {
      # The exact original schema and preparation have already executed.
      # Dispose the real managed handle before the reviewed boundary error;
      # neither a shadow-connection flag nor a guessed value is returned.
      sqlite3_finalize $stmt
      error {SQLite private statement-journal flag has no managed equivalent; prepared statement finalized}
    }
    m19_not_supported {native helper uses_stmt_journal}
  }
  proc m19_sort_counter {name element operation} {
    if {$operation eq "write"} {
      set value $::sqlite_sort_count
      m19_request [__m19_json one {SELECT json_object('op','sort-count','db','db','value',CAST($value AS INTEGER))}]
    } else {
      set response [m19_request {{"op":"sort-count","db":"db"}}]
      set ::sqlite_sort_count [m19_field $response {$.value}]
    }
  }
  trace add variable ::sqlite_sort_count {read write} m19_sort_counter
  proc m19_clock {name element operation} {
    if {$operation eq "write"} {
      set value $::sqlite_current_time
      m19_request [__m19_json one {SELECT json_object('op','clock','db','db','value',CAST($value AS INTEGER))}]
    } else {
      set response [m19_request {{"op":"clock","db":"db"}}]
      set ::sqlite_current_time [m19_field $response {$.value}]
    }
  }
  trace add variable ::sqlite_current_time {read write} m19_clock
  proc m19_xfer_counter {name element operation} {
    if {[file tail $::m19_source] eq "with2.test"} {
      if {$operation eq "write" && $::sqlite3_xferopt_count==0 && [info level]>1 && [lindex [info level -1] 0] eq "do_xfer_test"} {
        m19_emit adaptation {} {with2 do_xfer_test resets native-only transfer instrumentation; managed SQL executes and named counter inspections have semantic/work equivalents}
        return
      }
      if {$operation eq "read" && $::m19_case in {with2-5.2 with2-5.3 with2-5.4 with2-5.5 with2-5.6 with2-5.7 with2-5.8} &&
          [dict exists $::m19_exclusions $::m19_case] && [info exists ::m19_occurrences($::m19_case)] &&
          $::m19_occurrences($::m19_case) in [dict get $::m19_exclusions $::m19_case]} {
        error {native transfer counter is unavailable in PumaDB}
      }
    }
    m19_not_supported {native-linked variable sqlite3_xferopt_count}
  }
  proc m19_search_counter {name element operation} {
    if {[file tail $::m19_source] eq "index.test" && $::m19_case eq "index-11.1" &&
        [dict exists $::m19_execute_exclusions $::m19_case]} {
      if {$operation eq "write" && $::sqlite_search_count==0} {
        m19_emit adaptation $::m19_case {index-11.1 reviewed private search-counter reset retains all 50 inserts and the original query; independent WAL owners check actual indexed access, reset and rollback}
        return
      }
      if {$operation eq "read"} {error {native search counter is unavailable in PumaDB}}
    }
    # minmax2 separates each SQL assertion from the following native-only
    # counter inspection. Resetting that instrumentation does not alter SQL;
    # the read assertions have separate real-work owners and remain excluded.
    if {[file tail $::m19_source] eq "minmax2.test" &&
        $::m19_case in {minmax2-1.1 minmax2-1.3 minmax2-1.5 minmax2-1.7 minmax2-1.9 minmax2-2.0 minmax2-2.2 minmax2-3.0 minmax2-3.2} &&
        [info exists ::m19_occurrences($::m19_case)] && $::m19_occurrences($::m19_case)==1 &&
        $operation eq "write" && $::sqlite_search_count==0} {
      m19_emit adaptation {} {minmax2 resets native-only search instrumentation before its retained SQL assertions; separate counter owners verify actual extrema and full-scan work without fabricating a native count}
      return
    }
    if {(([file tail $::m19_source] in {where.test whereD.test where8.test}) ||
        ([file tail $::m19_source] eq "select2.test" &&
        $::m19_case in {select2-3.2d select2-3.2e select2-3.3}) ||
        ([file tail $::m19_source] eq "rowid.test" && $::m19_case in {rowid-4.5 rowid-4.5.1}) ||
        ([file tail $::m19_source] eq "intpkey.test" &&
        $::m19_case in {intpkey-3.2 intpkey-3.3 intpkey-3.4 intpkey-3.6 intpkey-3.7 intpkey-3.8 intpkey-3.9 intpkey-4.1 intpkey-4.2 intpkey-4.3 intpkey-4.4 intpkey-4.5 intpkey-4.6 intpkey-4.7 intpkey-4.8 intpkey-4.9 intpkey-4.10 intpkey-4.11 intpkey-4.12 intpkey-5.1})) &&
        [dict exists $::m19_exclusions $::m19_case] &&
        [dict exists $::m19_execute_exclusions $::m19_case] &&
        [info exists ::m19_occurrences($::m19_case)] &&
        $::m19_occurrences($::m19_case) in [dict get $::m19_exclusions $::m19_case] &&
        $::m19_occurrences($::m19_case) in [dict get $::m19_execute_exclusions $::m19_case]} {
      if {$operation eq "write" && $::sqlite_search_count==0} {
        if {[file tail $::m19_source] eq "where8.test"} {
          m19_emit adaptation {} {where8 reviewed private counters reset instrumentation; original SQL executes and named WAL owners verify indexed joins, scan visits, sorts, typed rows and bounded growth}
        } elseif {[file tail $::m19_source] eq "whereD.test"} {
          m19_emit adaptation {} {whereD reviewed private counters reset instrumentation; original SQL executes and named WAL owners verify covering versus table access, typed rows, bounded work and rollback}
        } elseif {[file tail $::m19_source] eq "where.test"} {
          m19_emit adaptation {} {where reviewed search-counter assertions reset native-only instrumentation; every original SQL executes and named WAL owners check actual bounded access and full-scan work}
        } elseif {[file tail $::m19_source] eq "rowid.test"} {
          m19_emit adaptation {} {rowid reviewed search-counter assertions reset native-only instrumentation; all original SQL executes and named owners verify actual indexed-join work}
        } elseif {[file tail $::m19_source] eq "intpkey.test"} {
          m19_emit adaptation {} {intpkey reviewed search-counter assertions reset native-only instrumentation; every original SQL executes and named owners check actual managed access work}
        } else {
        m19_emit adaptation {} {select2 reviewed search-counter assertions reset native-only instrumentation; every original SQL executes and named owners check actual managed access work}
        }
        return
      }
      if {$operation eq "read"} {error {native search counter is unavailable in PumaDB}}
    }
    m19_not_supported {native-linked variable sqlite_search_count}
  }
  proc m19_fts3_grammar {name element operation} {
    # The retained product profile has the original basic FTS4 grammar.
    # This zero-valued test switch asserts that profile; enabling the
    # optional parenthesis grammar requires a separate reviewed scope.
    if {[file tail $::m19_source] ni {fts3auto.test fts3matchinfo.test fts3expr.test fts3expr2.test fts3expr3.test fts3expr4.test fts3expr5.test fts3offsets.test fts3snippet2.test fts3query.test fts3defer2.test fts3corrupt4.test fts3corrupt6.test fts3malloc.test fts3defer.test fts3rnd.test fts3snippet.test e_fts3.test tkt-bdc6bbbb38.test} ||
        $::sqlite_fts3_enable_parentheses != 0} {
      m19_not_supported {native-linked variable sqlite_fts3_enable_parentheses}
    }
    if {$operation eq "write"} {
      m19_emit adaptation {} {The original zero-valued FTS grammar switch matches PumaDB's fixed basic FTS4 profile; enhanced grammar is not silently enabled}
    }
  }
  proc m19_storage_sync_counter {variable element operation} {
    upvar #0 $variable value
    set full [expr {$variable eq "sqlite_fullsync_count"}]
    set request [__m19_json one {SELECT json_object('op','storage-sync-count','db','','full',json(iif($full,'true','false')))}]
    if {$operation eq "write"} {
      if {![string is integer -strict $value] || $value<0} {error {Invalid storage sync counter}}
      set request [__m19_json one {SELECT json_set($request,'$.value',CAST($value AS INTEGER))}]
    }
    set reply [m19_request $request]
    if {$operation eq "read"} {set value [m19_field $reply {$.count}]}
  }
  proc m19_crash_pending_byte {variable element operation} {
    upvar #0 $variable value
    if {$operation ne "read" || $value!=0x10000} {
      m19_not_supported {Power-loss child requires tester.tcl's original 64 KiB reserved-page location}
    }
  }
  proc m19_storage_file_count {variable element operation} {
    if {$operation ne "read"} {m19_not_supported {File-count fixture is read-only}}
    upvar #0 $variable value
    set reply [m19_request {{"op":"storage-open-file-count","db":""}}]
    set value [m19_field $reply {$.value}]
  }
  reset_db
  # test1.c/test2.c/test_mutex.c export linked C globals as well as commands.
  # Never let a managed assertion observe the bookkeeping SQLite connection's
  # counters or silently configure its clock/fault injection instead of PumaDB.
  # bitmask_size and compile-time SQLITE_* constants are immutable discovery
  # metadata; sqlite_sort_count has the actual managed mapping above.
  foreach variable {
    sqlite_search_count sqlite_found_count sqlite3_max_blobsize sqlite_like_count
    sqlite_interrupt_count sqlite_open_file_count sqlite_hostid_num
    sqlite3_xferopt_count sqlite3_pager_readdb_count sqlite3_pager_writedb_count
    sqlite3_pager_writej_count unaligned_string_counter sqlite_last_needed_collation
    sqlite3_win_test_unc_locking sqlite_query_plan sqlite_where_trace sqlite_os_trace
    sqlite_wal_trace sqlite_opentemp_count sqlite_static_bind_value sqlite_static_bind_nbyte
    sqlite_temp_directory sqlite_data_directory sqlite_sync_count sqlite_fullsync_count
    sqlite3_unsupported_treetrace sqlite_fts3_enable_parentheses sqlite_io_error_pending
    sqlite_io_error_persist sqlite_io_error_hit sqlite_io_error_hardhit sqlite_diskfull_pending
    sqlite_diskfull sqlite_pending_byte disable_mutex_init disable_mutex_try
  } {
    if {[info exists ::$variable]} {
      # These two globals are test-supplied binding inputs, not observations
      # of SQLite state. Only the reviewed misc6 helper consumes their values.
      if {[file tail $::m19_source] in {misc6.test bind.test bindxfer.test} && $variable in {sqlite_static_bind_value sqlite_static_bind_nbyte}} continue
      if {[file tail $::m19_source] in {stmt.test tempdb.test exclusive.test shared.test} && $variable eq "sqlite_open_file_count"} {
        trace add variable ::$variable {read write} m19_storage_file_count
      } elseif {[file tail $::m19_source] in {walcrash3.test walcrash4.test savepoint4.test crash4.test crash2.test crash3.test crash6.test crash7.test walcrash.test pagerfault.test crash8.test crash.test misc7.test autovacuum.test corrupt2.test backup_ioerr.test backup.test} && $variable eq "sqlite_pending_byte"} {
        trace add variable ::$variable {read write} m19_crash_pending_byte
      } elseif {[file tail $::m19_source] in {wal2.test sync.test sync2.test avtrans.test trans.test walmode.test io.test} && $variable in {sqlite_sync_count sqlite_fullsync_count}} {
        trace add variable ::$variable {read write} m19_storage_sync_counter
      } elseif {$variable eq "sqlite3_xferopt_count"} {
        trace add variable ::$variable {read write} m19_xfer_counter
      } elseif {$variable eq "sqlite_search_count"} {
        trace add variable ::$variable {read write} m19_search_counter
      } elseif {$variable eq "sqlite_fts3_enable_parentheses"} {
        trace add variable ::$variable {read write} m19_fts3_grammar
      } else {
        trace add variable ::$variable {read write} [list m19_not_supported "native-linked variable $variable"]
      }
    }
  }
} else {
  catch {db close}
  rename sqlite3 m19_native_open
  proc sqlite3 {args} {
    set newAutoVacuum [expr {[file tail $::m19_source] in {autovacuum.test avtrans.test} &&
        [info exists ::env(M19_SCHEDULE_DURABILITY)] && [lindex $args 1] in {test.db ./test.db} && ![file exists test.db]}]
    set result [uplevel 1 [linsert $args 0 m19_native_open]]
    if {[llength $args]>=2} {
      set name [lindex $args 0]
      if {$newAutoVacuum} {
        # Native WAL fixes page geometry on its first header write. Preserve
        # each original fresh-file auto-vacuum choice before that write.
        set auto [expr {$::m19_case eq "autovacuum-3.4" ? $::AUTOVACUUM : 1}]
        $name eval "PRAGMA auto_vacuum=$auto; PRAGMA journal_mode=WAL"
      }
      unset -nocomplain ::m19_native_trace($name) ::m19_native_trace_mask($name) ::m19_native_trace_kind($name) ::m19_native_profile($name)
      if {[info exists ::m19_open_page_size]} {
        if {[file tail $::m19_source] ni {wal.test walcrash3.test incrvacuum2.test windowfault.test backup.test mmap1.test io.test pager1.test}} {error {Unreviewed initial geometry}}
        $name eval "PRAGMA page_size=$::m19_open_page_size"
      }
      # Every reopened handle and child inherits the selected schedule mode.
      # Keep this setup outside user SQL observations, like managed OpenOptions.
      if {[info exists ::env(M19_SCHEDULE_DURABILITY)] && ![regexp {[?&]readonly_shm=1(?:&|$)} [lindex $args 1]] &&
          !([file tail $::m19_source] eq "wal3.test" && [string match wal3-5.* $::m19_case] && $name eq "db2") &&
          !([file tail $::m19_source] eq "wal2.test" && ($::m19_case eq "wal2-10.1.3" || [string match wal2-13.*.2 $::m19_case])) &&
          [file tail $::m19_source] ni {corrupt.test corrupt2.test corrupt4.test corrupt5.test corruptA.test corruptC.test corruptM.test corruptN.test corruptL.test altercorrupt.test incrcorrupt.test walprotocol.test}} {
        $name eval "PRAGMA synchronous=$::env(M19_SCHEDULE_DURABILITY)"
      }
      if {[info exists ::m19_force_wal_profile] && $::m19_force_wal_profile} {
        $name eval {PRAGMA journal_mode=WAL}
      }
      trace add execution $name enter [list m19_native_sql_event $name]
      m19_native_command_observer $name
      m19_native_trace_refresh $name
      m19_register_fixture_functions $name
    }
    return $result
  }
  reset_db
  # A retained native helper may accept a statement handle even before its
  # managed counterpart exists. Translate opaque fixture IDs back to the real
  # native pointer; never pass a synthetic address into a C test helper.
  proc m19_native_statement_helper {command args} {
    set actual {}
    foreach argument $args {
      if {[info exists ::m19_statements($argument)]} {set argument [dict get $::m19_statements($argument) actual]}
      lappend actual $argument
    }
    return [uplevel 1 [linsert $actual 0 $command]]
  }
  foreach command $m19_native_commands {
    if {$command in $tcl_commands || [llength [info procs $command]] || $command in {db sqlite3_connection_pointer}} continue
    if {![llength [info commands $command]]} continue
    rename $command m19_original_helper_$command
    proc $command args [format {return [uplevel 1 [linsert $args 0 m19_native_statement_helper m19_original_helper_%s]]} $command]
  }
}

# Tcl command renames preserve the connection object, including its encoding,
# statements and callbacks. Renaming db aside and opening a temporary db must
# not close the original managed connection (e_expr's UTF-16 fixture).
rename rename m19_original_rename
proc rename {old new} {
  set managed [info exists ::m19_shadows($old)]
  set native 0
  if {$::m19_backend eq "native" && [llength [info commands $old]]} {
    foreach entry [trace info execution $old] {
      if {[lindex [lindex $entry 1] 0] eq "m19_native_sql_event"} {set native 1}
    }
  }
  set result [m19_original_rename $old $new]
  if {$managed} {
    m19_request [__m19_json one {SELECT json_object('op','rename','db',$old,'name',$new)}]
    if {$new eq ""} {
      $::m19_shadows($old) close
    } else {
      set ::m19_shadows($new) $::m19_shadows($old)
      set ::m19_null($new) $::m19_null($old)
      interp alias {} $new {} m19_db $new
    }
    unset ::m19_shadows($old) ::m19_null($old)
  }
  if {$native && $new ne ""} {
    foreach entry [trace info execution $new] {
      if {[lindex [lindex $entry 1] 0] eq "m19_native_sql_event"} {
        trace remove execution $new [lindex $entry 0] [lindex $entry 1]
      }
    }
    trace add execution $new enter [list m19_native_sql_event $new]
    m19_native_command_observer $new
    foreach variable {m19_native_trace m19_native_trace_mask m19_native_trace_kind m19_native_profile} {
      if {[info exists ::${variable}($old)]} {set ::${variable}($new) [set ::${variable}($old)];unset ::${variable}($old)}
    }
    m19_native_trace_refresh $new
  }
  if {$managed || $native} {
    foreach handle [array names ::m19_statements] {
      if {[dict get $::m19_statements($handle) db] eq $old} {
        dict set ::m19_statements($handle) db $new
      }
    }
    if {[info exists ::m19_transaction_depth($old)]} {
      if {$new ne ""} {set ::m19_transaction_depth($new) $::m19_transaction_depth($old)}
      unset ::m19_transaction_depth($old)
    }
  }
  return $result
}

# These two original scripts intentionally delete a closed read-only database
# and create a new one. tester.tcl's DELETE-mode cleanup leaves a WAL -shm
# file behind; its old 0444 permissions can then break the new native fixture.
# Remove sidecars only at the reviewed explicit deletion boundary, never while
# a connection is open or while the original main database still exists.
if {[file tail $::m19_source] in {delete.test temptable.test}} {
  rename forcedelete m19_original_forcedelete
  proc forcedelete {args} {
    set main [expr {[lsearch -exact $args test.db]>=0}]
    if {$main && [llength [info commands db]]} {
      error {M19 closed-file WAL cleanup requires db to be closed}
    }
    set result [uplevel 1 [linsert $args 0 m19_original_forcedelete]]
    if {$main && ![file exists test.db]} {
      m19_original_forcedelete test.db-wal test.db-shm
      m19_emit adaptation $::m19_case {delete/temptable closed-file reset removes orphaned WAL sidecars only after explicit main-file deletion; original read-only permissions, SQL and goldens remain unchanged}
    }
    return $result
  }
}

rename do_test m19_original_do_test
# tester.tcl's exact-plan helper runs EXPLAIN before do_test and replaces a
# passing graph with "set {} ok". For reviewed graph exclusions, keep the
# actual SQL and original whitespace-insensitive golden in the assertion so
# admission can verify identical identities on both engines. The separate
# managed equivalent still owns the SQL semantics and real work checks.
rename do_eqp_test m19_original_do_eqp_test
rename do_eqp_execsql_test m19_original_do_eqp_execsql_test
proc do_eqp_execsql_test {name sql plan rows} {
  if {[file tail $::m19_source] eq "orderbyB.test" && $name in {1.1 1.2}} {
    # Keep both original observations. The exact graph is owned separately
    # with real block-sort work, while the typed SQL assertion remains direct.
    uplevel [list do_eqp_test ${name}a $sql $plan]
    uplevel [list do_execsql_test ${name}b $sql $rows]
  } else {
    uplevel [list m19_original_do_eqp_execsql_test $name $sql $plan $rows]
  }
}
proc m19_plan_words {sql} {return [list {*}[query_plan_graph $sql]]}
proc do_eqp_test {name sql expected} {
  set identity $name
  fix_testname identity
  if {$::m19_backend eq "puma" && [file tail $::m19_source] eq "indexexpr2.test" && $identity eq "indexexpr2-3.3.3"} {
    # The managed grouped-expression path now owns the stored cells. Retain
    # the exact search and group-sort graph, with its real covering qualifier.
    # Native still checks the unmodified original graph independently.
    if {[string first {SEARCH t3 USING INDEX i3 (<expr>=?)} $expected]<0} {
      m19_not_supported {indexexpr2 grouped covering plan golden drift}
    }
    set expected [string map {{SEARCH t3 USING INDEX i3 (<expr>=?)} {SEARCH t3 USING COVERING INDEX i3 (<expr>=?)}} $expected]
    m19_emit adaptation $identity {indexexpr2-3.3.3 retains exact indexed search and group-sort graph with the actual managed covering qualifier; native original graph and populated SQL/work controls remain independent}
  }
  set occurrence [expr {[info exists ::m19_occurrences($identity)] ? $::m19_occurrences($identity)+1 : 1}]
  if {[dict exists $::m19_exclusions $identity] && $occurrence in [dict get $::m19_exclusions $identity] && [regexp {^\s+QUERY PLAN\n} $expected]} {
    m19_emit adaptation $identity {Reviewed exact-plan exclusion retains original SQL and Tcl word-list golden inside its assertion}
    uplevel [list do_test $name [list m19_plan_words $sql] [list {*}$expected]]
  } else {
    uplevel [list m19_original_do_eqp_test $name $sql $expected]
  }
}
proc m19_observe_command {command} {
  set code [catch {uplevel #0 "$command;\n"} result options]
  # Tcl goldens compare string representations. Preserve SQL storage classes
  # in typed-row events instead of leaking Tcl's cached numeric object type.
  set resultJson [m19_json_lossless_string $result]
  set detail [__m19_json one {SELECT json_object('returnCode',$code,'value',json($resultJson))}]
  m19_emit observation $::m19_case $detail
  if {[file tail $::m19_source] eq "types3.test" && $::m19_case eq "types3-1.1" && $result eq "string text"} {
    m19_emit adaptation $::m19_case {types3-1.1 Tcl 8.5 format string internal tag normalized to the newer empty tag; raw tag and SQL TEXT result retained}
    set result text
  }
  if {[file tail $::m19_source] eq "json101.test" && $::m19_case in {json101-20.2 json101-20.3} && $result in {inf -inf}} {
    # Tcl 8.5 spells infinite doubles differently from newer upstream hosts.
    # Preserve both raw observations and IEEE bits; adapt only host spelling
    # for these two numeric goldens, identically in both independent workers.
    m19_emit adaptation $::m19_case {Tcl 8.5 infinity spelling normalized for json101-20.2/20.3; raw observations and IEEE bits retained}
    set result [string map {inf Inf} $result]
  }
  if {[file tail $::m19_source] eq "literal.test" &&
      [regexp {^literal-(2\.[34]|3\.4)\.[123]$} $::m19_case] && $result in {{real inf} {real -inf}}} {
    m19_emit adaptation $::m19_case {Tcl infinity spelling normalized for literal-2.3/2.4/3.4; raw observations and IEEE bits retained}
    set result [string map {inf Inf} $result]
  }
  if {([file tail $::m19_source] eq "json501.test" && $::m19_case in {json501-9.1 json501-9.2 json501-9.3}) ||
      ([file tail $::m19_source] eq "func.test" && ($::m19_case eq "func-38.100" || [regexp {^func-39\.1[2-9]0$} $::m19_case]))} {
    m19_emit adaptation $::m19_case {Tcl 8.5 infinity list spelling normalized for reviewed func/json501 numeric goldens; raw observations and IEEE bits retained}
    set result [string map {inf Inf} $result]
  }
  return -options $options $result
}
proc m19_source_command_offset {source command} {
  set offset [string first $command $source]
  if {$offset>=0} {
    if {[string first $command $source [expr {$offset+1}]]<0} {return $offset}
    return -1
  }
  # Tcl folds backslash-newline whitespace while parsing an ifcapable body.
  # Compare the full command after that exact folding, then map its position
  # back to the original source so physical line numbers remain unchanged.
  set folded [regsub -all {\\\n[ \t]*} $source { }]
  set command [regsub -all {\\\n[ \t]*} $command { }]
  set offset [string first $command $folded]
  if {$offset<0 || [string first $command $folded [expr {$offset+1}]]>=0} {return -1}
  return [m19_source_physical_offset $source $offset]
}
proc m19_source_physical_offset {source offset} {
  set physical 0
  set logical 0
  foreach match [regexp -all -inline -indices {\\\n[ \t]*} $source] {
    lassign $match start end
    set next [expr {$logical+$start-$physical}]
    if {$offset<=$next} {return [expr {$physical+$offset-$logical}]}
    set logical [expr {$next+1}]
    set physical [expr {$end+1}]
  }
  return [expr {$physical+$offset-$logical}]
}
proc m19_source_command_text {source offset command} {
  # Keep the physical spelling for the next nested frame. Replacing it with
  # Tcl's already-folded command would lose continuations inside loop bodies.
  set tail [string range $source $offset end]
  set folded [regsub -all {\\\n[ \t]*} $tail { }]
  set command [regsub -all {\\\n[ \t]*} $command { }]
  if {[string first $command $folded]!=0} {error {Source command no longer matches its original span}}
  set end [m19_source_physical_offset $tail [string length $command]]
  return [string range $tail 0 [expr {$end-1}]]
}
proc m19_source_braced_word {source index} {
  # Inspect literal list words without evaluating source substitutions. The
  # original ifcapable helper's uplevel frame identifies code versus elsecode.
  if {[catch {llength $source} count] || $index >= $count} {return {}}
  for {set open 0} {$open < [string length $source]} {incr open} {
    if {[string index $source $open] ne "\{" ||
        ($open > 0 && ![string is space [string index $source [expr {$open-1}]]])} {continue}
    if {[catch {llength [string range $source 0 [expr {$open-1}]]} before] || $before != $index} {continue}
    set depth 1
    for {set end [expr {$open+1}]} {$end < [string length $source]} {incr end} {
      set c [string index $source $end]
      if {$c eq "\\"} {incr end; continue}
      if {$c eq "\{"} {incr depth}
      if {$c eq "\}" && [incr depth -1] == 0} {
        return [list [expr {$open+1}] [string range $source [expr {$open+1}] [expr {$end-1}]]]
      }
    }
    return {}
  }
  return {}
}
proc do_test {name command expected} {
  global m19_case m19_source
  fix_testname name
  set previous $m19_case
  set m19_case $name
  set before [set_test_counter errors]
  set omitted [set_test_counter omit_list]
  set line 0
  set sourceCommand {}
  set literalHelper {}
  for {set frame 1} {$frame<[info frame]} {incr frame} {
    set info [info frame $frame]
    if {[dict exists $info file] && [file normalize [dict get $info file]] eq $m19_source} {
      set line [dict get $info line]
      set sourceCommand [dict get $info cmd]
      set literalHelper {}
    } elseif {$sourceCommand ne "" && [dict get $info type] eq "eval" &&
              [dict exists $info proc] && [dict get $info proc] in {::ifcapable ::do_multiclient_test} &&
              (([regexp {^[[:space:]]*(?:::)?(ifcapable|do_multiclient_test)[[:space:]]} $sourceCommand ignored sourceHelper] &&
                [dict get $info proc] eq "::$sourceHelper") ||
               ($literalHelper eq [dict get $info proc] &&
                [regexp {^[[:space:]]*(?:::)?(foreach|for|while|if)[[:space:]]} $sourceCommand]))} {
      # Tcl 8.6 reports these uplevel bodies relative to their helper, without a file.
      # Recover the exact nested command from its enclosing source frame;
      # do not substitute a ledger's expected line or search another source.
      # A transforming outer helper (such as foreach_detail_mode) retains
      # its own source location: a matching inner fragment is insufficient.
      set commandText [dict get $info cmd]
      set offset [m19_source_command_offset $sourceCommand $commandText]
      if {$offset < 0 && [regexp {^[[:space:]]*(?:::)?ifcapable[[:space:]]} $sourceCommand]} {
        # Identical commands can occur in both capability branches. Resolve
        # only the branch named by the actual helper frame, never a golden.
        set caller [info frame [expr {$frame-1}]]
        set word -1
        if {[dict exists $caller proc] && [dict get $caller proc] eq "::ifcapable"} {
          switch -- [dict get $caller cmd] {
            {uplevel 1 $code} {set word 2}
            {uplevel 1 $elsecode} {set word 4}
          }
        }
        if {$word >= 0} {
          set body [m19_source_braced_word $sourceCommand $word]
          if {[llength $body] == 2} {
            set within [m19_source_command_offset [lindex $body 1] $commandText]
            if {$within >= 0} {set offset [expr {[lindex $body 0]+$within}]}
          }
        }
      }
      if {$offset>=0} {
        incr line [regexp -all {\n} [string range $sourceCommand 0 [expr {$offset-1}]]]
        set sourceCommand [m19_source_command_text $sourceCommand $offset $commandText]
        # Literal control-flow bodies keep the same helper's source context.
        # A procedure that transforms its argument cannot extend this chain.
        set literalHelper [dict get $info proc]
      }
    }
  }
  set detail [__m19_json one {SELECT json_object('command',CAST($command AS TEXT),'expected',CAST($expected AS TEXT),'line',$line)}]
  m19_emit assertion-start $name $detail
  if {![info exists ::m19_occurrences($name)]} {set ::m19_occurrences($name) 0}
  set occurrence [incr ::m19_occurrences($name)]
  if {$::m19_backend eq "puma" && [dict exists $::m19_exclusions $name] && $occurrence in [dict get $::m19_exclusions $name]} {
    # This is a named scope exclusion, never an executed/passing assertion.
    # Admission independently verifies the source, expanded body and golden
    # hashes and requires the unchanged native branch to pass.
    # Only the native graph representation is excluded for this helper.
    # EXPLAIN INSERT/UPDATE/DELETE still has an observable changes() reset
    # at halt. Execute the real managed plan query and retain its raw trace.
    # A Tcl script is not necessarily a valid Tcl list (bracket commands may
    # follow a braced argument). Inspect only our generated helper's prefix.
    if {[regexp {^\s*m19_plan_words\s} $command] ||
        [dict exists $::m19_execute_exclusions $name] && $occurrence in [dict get $::m19_execute_exclusions $name]} {
      set code [catch {uplevel #0 $command} result options]
      if {[dict exists $::m19_body_errors $name $occurrence]} {
        if {$code != 1 || $result ne [dict get $::m19_body_errors $name $occurrence]} {
          error "Reviewed excluded body error changed: $result"
        }
        m19_emit adaptation $name "Reviewed excluded body error: $result"
      } elseif {$code} {return -options $options $result}
    }
    m19_emit assertion-end $name $detail excluded
    set m19_case $previous
    return
  }
  m19_original_do_test $name [list m19_observe_command $command] $expected
  if {[set_test_counter omit_list] ne $omitted} {m19_emit unsupported $name {Original assertion was omitted by its harness}}
  set status [expr {[set_test_counter errors]==$before ? "passed" : "failed"}]
  m19_emit assertion-end $name $detail $status
  set m19_case $previous
  if {$::m19_until ne "" && $name eq $::m19_until} {
    return -code error -errorcode M19_PREFIX_COMPLETE {Requested original-source prefix complete}
  }
}

proc finish_test {} {return}
proc m19_abort_transaction_script {path} {
  if {[file tail $::m19_source] ni {trans.test avtrans.test} || $path ne "test.tcl" ||
      ![info exists ::env(M19_SCHEDULE_DURABILITY)]} {error {Unreviewed transaction-abort fixture}}
  set file [open $path]; set program [read $file]; close $file
  if {![regexp {^\s*(sqlite3_test_control_pending_byte 0x0010000\s+)?sqlite3 db test\.db\s+db eval \{([^{}]+)\}\s+sqlite_abort\s*$} $program all reserved sql]} {
    error {The generated abort program changed}
  }
  set worker $::m19_worker
  if {$worker eq ""} {set worker [file join $::m19_root tests PumaDB.SqliteParityTests Worker bin Release net10.0 PumaDB.SqliteParityWorker.dll]}
  set channel [open [list | dotnet $worker actor [file join [pwd] test.db] $::m19_backend] r+]
  fconfigure $channel -encoding utf-8 -buffering line -translation {auto lf}
  set process [pid $channel]
  if {[llength $process]!=1 || [lindex $process 0]==[pid]} {error {Abort writer must be a distinct process}}
  set cut 0
  set code [catch {
    if {[gets $channel] ne "ready"} {error {Abort actor did not start}}
    set sql "PRAGMA synchronous=$::env(M19_SCHEDULE_DURABILITY); $sql; SELECT count(*) FROM t2; SELECT count(*) FROM t3;"
    puts $channel [__m19_json one {SELECT json_object('Sql',$sql,'FlushCache',json('true'))}]
    flush $channel
    if {[gets $channel response]<0} {error {Abort actor exited before flushing}}
    if {[__m19_json one {SELECT json_extract($response,'$.ErrorCode')}]!=0} {error "Abort writer failed: $response"}
    if {[__m19_json one {SELECT json_array_length($response,'$.Rows')}]!=2 ||
        [__m19_json one {SELECT json_extract($response,'$.Rows[0][0].Value')}] ne "0" ||
        [__m19_json one {SELECT json_extract($response,'$.Rows[1][0].Value')}] ne "1001"} {
      error "Incomplete abandoned transaction: $response"
    }
    set extent [file size test.db-wal]
    if {$extent<=32} {error {Abandoned pages never reached the WAL}}
    set page_size [hexio_get_int [hexio_read test.db 16 2]]
    if {$page_size==1} {set page_size 65536}
    if {($extent-32)%($page_size+24)!=0 ||
        [hexio_read test.db-wal [expr {$extent-$page_size-20}] 4] ne "00000000"} {
      error {Abort cut requires an actual uncommitted final WAL frame}
    }
    if {$::tcl_platform(platform) eq "windows"} {
      if {[m19_terminate_process [lindex $process 0]]!=137} {error {Unexpected TerminateProcess result}}
      set method TerminateProcess
    } else {
      exec kill -KILL [lindex $process 0]
      set method SIGKILL
    }
    set cut 1
    set failed [catch {close $channel} message options]
    set expected [expr {$method eq "TerminateProcess" ? {CHILDSTATUS 137} : {CHILDKILLED SIGKILL}}]
    if {!$failed || [list [lindex [dict get $options -errorcode] 0] [lindex [dict get $options -errorcode] 2]] ne $expected} {
      error "Unexpected abort exit: $message"
    }
    m19_emit storage-process-cut $::m19_case [list pid $process signal $method flushedWalBytes $extent rows $response sql $sql]
  } message options]
  if {!$cut} {
    if {$::tcl_platform(platform) eq "windows"} {catch {m19_terminate_process [lindex $process 0]}
    } else {catch {exec kill -KILL [lindex $process 0]}}
    catch {close $channel}
  }
  if {$code} {return -options $options $message}
  return
}
if {$::tcl_platform(platform) eq "windows" && [file tail $m19_source] eq "tkt-fc62af4523.test" &&
    ![info exists ::env(M19_NATIVE_ORIGINAL)]} {
  # Preserve the frozen schedule and its logical abrupt-cut golden. Replace
  # only the two pinned host helpers; the receipt names the actual Win32 cut.
  rename proc m19_ticket_original_proc
  m19_ticket_original_proc proc {name arguments body} {
    if {$name eq "m19_ticket_launch"} {
      if {[md5 $body] ne "9f6e99b0b05a2b2922db9879cd74480e"} {error {Ticket launch helper drift}}
      set body [string map {{-translation lf} {-translation {auto lf}}} $body]
    } elseif {$name eq "m19_ticket_kill"} {
      if {[md5 $body] ne "4ee53b593206e5d4b59a0b0932d449ec"} {error {Ticket cut helper drift}}
      set body {
        set processes [pid $channel]
        set receipt $::m19_ticket_receipt
        set expected [__m19_json one {SELECT json_extract($receipt,'$.pid')}]
        if {[llength $processes]!=1 || [lindex $processes 0]!=$expected || $expected==[pid]} {
          error {Ticket cut does not own the acknowledged writer}
        }
        if {[m19_terminate_process $expected]!=137} {error {Ticket writer did not terminate}}
        set failed [catch {close $channel} message options]
        if {!$failed || [lindex [dict get $options -errorcode] 0] ne "CHILDSTATUS" ||
            [lindex [dict get $options -errorcode] 2]!=137} {error "Unexpected ticket writer exit: $message"}
        set receipt [__m19_json one {SELECT json_set($receipt,'$.method','TerminateProcess','$.exitCode',137)}]
        m19_emit storage-ticket-cut $::m19_case $receipt
        return SIGKILL
      }
    }
    uplevel 1 [list m19_ticket_original_proc $name $arguments $body]
  }
}

if {$m19_backend eq "puma" && [file tail $m19_source] eq "alter2.test"} {
  # Keep the source procedure definitions and all SQL intact; replace only
  # their legacy main-file mechanics with real modern schema invalidation.
  proc m19_alter_set_format {newval} {
    if {$newval!=2 || $::m19_case ni {alter2-1.2 alter2-1.9 alter2-2.2 alter2-3.3 alter2-5.1 alter2-6.1 alter2-7.2 alter2-7.5 alter2-10.1}} {
      m19_not_supported {unreviewed ALTER file-format write}
    }
    m19_emit adaptation $::m19_case {alter2 raw legacy format writes retain modern format 4 and increment the actual schema cookie; original SQL and short-record/default/callback goldens remain unchanged}
    m19_request {{"op":"alter-file-fixture","db":"","action":"set-modern","file":"test.db"}}
    return {}
  }
  proc m19_alter_get_format {{fname test.db}} {
    if {$fname ni {test.db test2.db}} {m19_not_supported {unreviewed ALTER file-format read}}
    m19_emit adaptation $::m19_case {alter2 header reads inspect actual checkpointed WAL bytes; native original format goldens are retained and legacy-only boundaries have separate modern owners}
    set response [m19_request [__m19_json one {SELECT json_object('op','alter-file-fixture','db','','action','read','file',$fname)}]]
    return [m19_field $response {$.value}]
  }
  rename proc m19_alter_original_proc
  m19_alter_original_proc proc {name arguments body} {
    uplevel 1 [list m19_alter_original_proc $name $arguments $body]
    if {$name in {set_file_format get_file_format}} {
      rename $name m19_original_$name
      interp alias {} $name {} [expr {$name eq "set_file_format" ? "m19_alter_set_format" : "m19_alter_get_format"}]
    }
  }
}
proc m19_backcompat {reverse body} {
  if {[file tail $::m19_source] ne "backcompat.test" || $reverse ni {0 1}} {error {Unreviewed interoperability schedule}}
  catch {db close}
  forcedelete test.db test.db-wal test.db-shm
  # tester.tcl relocates the native lock page to 64 KiB. Both engines in
  # this mixed-process test must share production allocation AND lock offsets.
  if {$::m19_backend eq "puma"} {
    m19_native_control_pending_byte 0x40000000
  } else {
    sqlite3_test_control_pending_byte 0x40000000
  }
  set ::bc_chan2 [m19_launch_client {} native]
  testfixture $::bc_chan2 {sqlite3_test_control_pending_byte 0x40000000}
  if {$reverse} {
    proc code1 {script} {testfixture $::bc_chan2 $script}
    proc code2 {script} {uplevel #0 $script}
  } else {
    proc code1 {script} {uplevel #0 $script}
    proc code2 {script} {testfixture $::bc_chan2 $script}
  }
  proc sql1 {sql} {code1 [list db eval $sql]}
  proc sql2 {sql} {code2 [list db eval $sql]}
  code1 {sqlite3 db test.db}
  code2 {sqlite3 db test.db}
  foreach command {code1 code2} {
    $command {
      set v [split [db version] .]
      if {[llength $v]==3} {lappend v 0}
      set ::sqlite_libversion [format "%d%.2d%.2d%.2d" [lindex $v 0] [lindex $v 1] [lindex $v 2] [lindex $v 3]]
    }
  }
  set local $::m19_backend
  set process [lindex [pid $::bc_chan2] 0]
  m19_emit storage-interop-peers {} [__m19_json one {SELECT json_object('reverse',CAST($reverse AS INTEGER),'local',$local,'remote','native','pid',CAST($process AS INTEGER))}]
  set code [catch {uplevel 1 $body} result options]
  code1 {db close}
  code2 {db close}
  close $::bc_chan2
  return -options $options $result
}

proc m19_start_timed_writer {before after} {
  if {[file tail $::m19_source] ne "walsetlk.test" || [info exists ::env(M19_NATIVE_ORIGINAL)]} {
    error {Unreviewed timed writer}
  }
  set channel [launch_testfixture]
  testfixture $channel $before
  set process [lindex [pid $channel] 0]
  m19_emit storage-timed-writer-held {} [list pid $process before $before after $after holdMilliseconds 2000]
  puts $channel [list after 2000]
  puts $channel $after
  puts $channel OVER
  flush $channel
  return $channel
}
proc m19_finish_timed_writer {channel} {
  set result ""
  while {[gets $channel line]>=0 && $line ne "OVER"} {append result $line}
  if {$line ne "OVER" || $result ne {0 {}}} {error "Timed writer did not commit: $result"}
  m19_client_drain $channel
  m19_emit storage-timed-writer-joined {} [list pid [lindex [pid $channel] 0]]
  close $channel
}

proc m19_enable_writecrash {} {
  if {[file tail $::m19_source] ne "writecrash.test" || [info exists ::env(M19_NATIVE_ORIGINAL)]} {
    error {Unreviewed write-crash counterpart}
  }
  rename crash_on_write m19_original_crash_on_write
  proc crash_on_write {position sql} {
    # Fail the current assertion once, then stop the original loop if a child
    # fails outside a recorded cut. A transport error must not spin forever.
    set ::bGo 0
    if {$position<1 || $position>5000 || [string trim $sql] ne {UPDATE t1 SET b = randomblob(899) WHERE (a%3)==0}} {
      error {Original write-crash position or workload changed}
    }
    if {$::m19_backend eq "native"} {
      return [m19_original_crash_on_write $position "PRAGMA synchronous=$::env(M19_SCHEDULE_DURABILITY); $sql"]
    }
    set sqlpath [file join [pwd] m19-write-crash.sql]
    set file [open $sqlpath w]; puts $file $sql; close $file
    set receipt [file join [pwd] m19-write-crash-$position.json]
    if {[file exists $receipt]} {error {Write-crash receipt already exists}}
    set worker $::m19_worker
    if {$worker eq ""} {set worker [file join $::m19_root tests PumaDB.SqliteParityTests Worker bin Release net10.0 PumaDB.SqliteParityWorker.dll]}
    set code [catch {exec dotnet $worker write-crash [pwd] $position $::env(M19_SCHEDULE_DURABILITY) $sqlpath $receipt} message options]
    if {![file exists $receipt]} {error "Write child has no boundary receipt: $message"}
    set file [open $receipt]; set result [read $file]; close $file
    set cut [m19_field $result {$.cut}]
    if {[m19_field $result {$.position}]!=$position || [m19_field $result {$.pid}]==[pid] ||
        ($cut && (!$code || [lindex [dict get $options -errorcode] 0] ne "CHILDSTATUS" ||
          [lindex [dict get $options -errorcode] 2]!=255)) || (!$cut && $code)} {
      error "Unexpected write-crash child completion: $message / $result"
    }
    m19_emit storage-write-crash $::m19_case $result
    if {$cut} {return {1 {child killed: recorded write boundary}}}
    return {0 {}}
  }
}

proc m19_syscall_open_evidence {position} {
  if {[file tail $::m19_source] ne "syscall.test"} {error {Unreviewed syscall evidence}}
  if {$::m19_backend eq "puma"} {
    set result [m19_request {{"op":"storage-native-syscall","db":"","position":0}}]
    set result [__m19_json one {SELECT json_set($result,'$.position',CAST($position AS INTEGER))}]
    m19_emit storage-native-open-fault $::m19_case $result
  } else {
    set hits [test_syscall fault]
    m19_emit storage-native-open-control $::m19_case [list $position $hits]
  }
}

if {[file tail $m19_source] in {exists.test savepoint.test pragma3.test busy2.test fts5multiclient.test rtreeD.test mmap4.test walslow.test wal5.test wal.test wal3.test e_walckpt.test walro.test walro2.test rowallock.test external_reader.test lock2.test lock4.test tkt4018.test tkt-5d863f876e.test mmap1.test multiplex2.test shared2.test shared9.test unixexcl.test superlock.test syscall.test walsetlk.test backcompat.test pagerfault.test pager1.test}} {
  # lock_common.tcl's process permutation must use a separate instance of the
  # selected engine. Merge every child SQL/typed-row event into the parent's
  # current assertion; the in-process permutation stays the original helper.
  set ::m19_client_number 0
  array set ::m19_clients {}
  proc m19_client_drain {channel {finished 0}} {
    set code [catch {m19_client_drain_impl $channel $finished} result]
    if {$code} {m19_transport_error "Child observation failure: $result"}
  }
  proc m19_client_drain_impl {channel finished} {
    set state $::m19_clients($channel)
    set file [dict get $state file]
    set input [open $file r]
    fconfigure $input -encoding utf-8
    seek $input [dict get $state offset]
    set complete 0
    while {[gets $input line]>=0} {
      set sequence [m19_field $line {$.sequence}]
      if {$sequence != [dict get $state sequence]+1} {error {Missing child event}}
      dict set state sequence $sequence
      set kind [m19_field $line {$.kind}]
      set detail [m19_field $line {$.detail}]
      if {$kind eq "complete"} {
        if {!$finished || [m19_field $line {$.status}] ne "passed"} {error {Unexpected child completion}}
        set complete 1
      } elseif {$kind in {sql-start sql-end typed-row}} {
        if {$complete} {error {Child events after completion}}
        set prior [m19_field $detail {$.call}]
        if {$kind eq "sql-start"} {dict set state calls $prior [incr ::m19_sql_sequence]}
        set call [dict get $state calls $prior]
        set detail [__m19_json one {SELECT json_set($detail,'$.call',$call)}]
        if {$kind ne "typed-row"} {
          set connection "client[dict get $state number]:[m19_field $detail {$.connection}]"
          set detail [__m19_json one {SELECT json_set($detail,'$.connection',$connection)}]
        }
        m19_emit $kind $::m19_case $detail
        if {$kind eq "sql-end"} {dict unset state calls $prior}
      } elseif {$kind eq "adaptation"} {
        m19_emit adaptation $::m19_case $detail
      } else {error "Unexpected child event $kind"}
    }
    dict set state offset [tell $input]
    close $input
    if {[dict size [dict get $state calls]]!=0 || ($finished && !$complete)} {error {Incomplete child SQL/worker}}
    set ::m19_clients($channel) $state
  }
  proc m19_launch_client {{program ""} {selected_backend ""}} {
    if {$selected_backend ne "" && !($selected_backend eq "native" && [file tail $::m19_source] eq "backcompat.test")} {
      error {Unreviewed mixed-engine process}
    }
    if {$selected_backend eq ""} {set selected_backend $::m19_backend}
    if {$program ne ""} {m19_not_supported {custom multi-client executable}}
    set number [incr ::m19_client_number]
    set shared [pwd]
    set folder [file join $shared m19-client-$number]
    file mkdir $folder
    set tester [open [file join $folder tester.tcl] w]
    puts $tester [list set testdir [file join $::m19_root vendor sqlite source test]]
    puts $tester {source $testdir/tester.tcl}
    close $tester
    set source [file join $folder client.tcl]
    set file [file join $folder events.jsonl]
    set script [open $source w]
    puts $script [list set m19_shared_directory $shared]
    puts $script [list set ::SETUP_SQL $::SETUP_SQL]
    if {[file tail $::m19_source] eq "mmap1.test" && $::m19_backend eq "puma"} {
      puts $script {m19_request {{"op":"storage-pending-byte","db":"","value":65536}}}
    }
    if {[info exists ::m19_force_wal_profile]} {puts $script [list set ::m19_force_wal_profile $::m19_force_wal_profile]}
    puts $script {
      db close
      cd $m19_shared_directory
      rename sqlite3 m19_client_open
      proc sqlite3 {args} {
        if {[llength $args]<2} {return [uplevel 1 [list m19_client_open {*}$args]]}
        lassign $args name path
        set args [lrange $args 2 end]
        if {$path ne "" && $path ne ":memory:" && ![string match file:* $path]} {set path [file join $::m19_shared_directory $path]}
        return [uplevel 1 [list m19_client_open $name $path {*}$args]]
      }
      puts "READY [pid]"
      flush stdout
      set script ""
      while {[gets stdin line]>=0} {
        if {$line eq "OVER"} {
          set rc [catch {uplevel #0 $script} result]
          puts [list $rc $result]
          puts OVER
          flush stdout
          set script ""
        } else {append script $line \n}
      }
    }
    close $script
    set command [list | [info nameofexec] $::m19_runner_path $::m19_root $source $selected_backend $file $::m19_worker $::m19_observer -m19-full-source $shared]
    cd $folder
    set code [catch {open $command r+} channel options]
    cd $shared
    if {$code} {return -options $options $channel}
    fconfigure $channel -buffering line
    gets $channel ready
    if {[lindex $ready 0] ne "READY" || [lindex $ready 1]==[pid]} {error "Child engine did not start: $ready"}
    set ::m19_clients($channel) [dict create file $file number $number offset 0 sequence 0 calls {}]
    m19_client_drain $channel
    return $channel
  }
  proc m19_install_client_helpers {command args} {
    if {[file tail [lindex $command 1]] ne "lock_common.tcl"} return
    if {[file tail $::m19_source] eq "walro2.test"} {
      # The original non-default-page-size branch continues out of the body
      # before lock_common's cleanup, leaving both child processes alive.
      # Preserve that control flow, but always close the owned processes.
      set body [info body do_multiclient_test]
      set body [string map [list {    uplevel $script} {    set m19_code [catch {uplevel $script} m19_result m19_options]}] $body]
      set body [string map [list {    catch { db close }} {    catch { db close }
    if {$m19_code==4} continue
    if {$m19_code==3} break
    if {$m19_code!=0} {return -options $m19_options $m19_result}}] $body]
      proc do_multiclient_test {varname script} $body
    }
    rename launch_testfixture m19_original_launch_testfixture
    proc launch_testfixture {{program ""}} {return [m19_launch_client $program]}
    rename testfixture m19_original_testfixture
    proc testfixture {channel command args} {
      if {[llength $args]} {m19_not_supported {asynchronous child fixture}}
      set code [catch {m19_original_testfixture $channel $command} result options]
      m19_client_drain $channel
      return -options $options $result
    }
    rename close m19_client_original_close
    proc close {channel args} {
      set child [info exists ::m19_clients($channel)]
      set code [catch {m19_client_original_close $channel {*}$args} result options]
      if {$child} {m19_client_drain $channel 1; unset ::m19_clients($channel)}
      if {$child && $code} {m19_transport_error "Child exit failure: $result"}
      return -options $options $result
    }
    m19_emit adaptation {} {exists multi-client helper preserves separate OS-process and in-process permutations; every child executes the selected engine and all child SQL, typed rows, errors and counters are merged into the owning original assertion}
  }
  trace add execution source leave m19_install_client_helpers
}
proc m19_raw_record {name root rowid hex} {
  if {[file tail $::m19_source] ne "fordelete.test" || $::m19_case ni {fordelete-3.1 fordelete-3.2} ||
      $rowid ni {5 6} || $hex ne "00"} {m19_not_supported {unreviewed raw-record fixture}}
  if {$::m19_backend eq "native"} {
    set bt [btree_from_db $name]
    set cursor [btree_cursor $bt $root 1]
    btree_insert $cursor $rowid [binary format H* $hex]
    btree_close_cursor $cursor
  } else {
    m19_request [__m19_json one {SELECT json_object('op','test-short-record','db',$name,'root',CAST($root AS INTEGER),'rowid',CAST($rowid AS INTEGER))}]
  }
}
# The expression-only native fault block has no managed allocator counterpart.
# JSON/typed-row observers allocate through SQLite and must not consume its
# injected failures. Ordinary assertions and fault verdicts remain observed
# after injection stops; the original body and allocator helpers are unchanged.
if {$m19_backend eq "native" && [file tail $m19_source] eq "fts3expr3.test"} {
  set ::m19_expression_allocator 0
  proc m19_expression_fault_observers {args} {
    if {![llength [info procs do_one_faultsim_test]]} {return}
    if {![llength [trace info execution do_one_faultsim_test]]} {
      trace add execution do_one_faultsim_test enter {apply {{args} {set ::m19_expression_allocator 1}}}
      trace add execution do_one_faultsim_test leave {apply {{args} {set ::m19_expression_allocator 0}}}
    }
  }
  trace add execution source leave m19_expression_fault_observers
}
if {$m19_fts_fault_model} {
  source [file join [file dirname $::m19_runner_path] fts_faults.tcl]
  m19_emit adaptation {} {Owned-resource fault lane enumerates actual managed VFS and tokenizer failure positions; original native allocation faults are independently executed and their counts are not equated}
}
if {$m19_backend eq "puma" && [file tail $m19_source] eq "fuzz_malloc.test" && $m19_storage_fault_model} {
  proc sqlite3_memdebug_fail {position args} {
    if {$position != -1 || [llength $args]} {error {Unreviewed fuzz allocator control}}
    set result [m19_request {{"op":"fts-fault-control","db":"","method":"status"}}]
    if {[m19_field $result {$.active}]} {error {Fault injection remains active at fuzzy SQL generation}}
    m19_emit adaptation {} {Original fuzzy generator disables allocation failure before choosing input; managed resource injector is verified inactive}
    return 0
  }
}
if {[info exists ::env(M19_CAMPAIGN_CHILD)]} {
  if {$::env(M19_CAMPAIGN_CHILD) ni {soak mallocAll} || $m19_backend ne "puma"} {error {Invalid campaign child}}
  # Both original aggregate drivers set this flag. It selects their original
  # 20-repeat fuzzy/transaction populations, not the standalone 40/5000 runs.
  set ::G(isquick) 1
}
set source_code [catch {source $m19_source} source_result source_options]
if {$source_code && [dict get $source_options -errorcode] eq "M19_PREFIX_COMPLETE"} {set source_code 0}
if {$source_code} {m19_emit source-error "" $::errorInfo failed}
if {[info exists ::env(M19_CAMPAIGN_CHILD)]} {
  if {$::env(M19_CAMPAIGN_CHILD) eq "mallocAll"} {
    # The normal native precleanup also unregisters three native VFS globals.
    # Managed fixtures own their VFS instances; only the named connection
    # cleanup applies. Actual files are checked before worker disposal below.
    foreach handle {db1 db2 db3} {catch {$handle close}}
  }
  catch {db close}
  set cleanup [m19_request {{"op":"campaign-status","db":""}}]
  m19_emit campaign-cleanup {} $cleanup
  foreach field {files connections statements blobs backups btrees} {
    if {[m19_field $cleanup \$.$field]!=0} {
      m19_emit source-error {} "Campaign retained $field before worker disposal" failed
      set source_code 1
    }
  }
}
set failures [set_test_counter errors]
m19_emit complete "" $failures [expr {$source_code || $failures ? "failed" : "passed"}]
# tester.tcl normally tears down native channels. Our schedule collector owns
# finalization instead: close leftover BLOB channels while Tcl still supplies
# a live interpreter to incrblobClose's error path.
if {$m19_backend eq "native"} {
  foreach channel [chan names incrblob_*] {catch {close $channel}}
}
if {$m19_backend eq "native"} {m19_native_trace_shutdown}
foreach name [array names m19_shadows] {catch {$name close}}
if {[info exists m19_pipe]} {close $m19_pipe}
close $m19_log
exit [expr {$source_code || $failures ? 1 : 0}]
