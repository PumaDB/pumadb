# This adapter is enabled only by an explicit owned-resource fault lane.
# Original native sqlite3_malloc schedules execute independently, unobserved.
# The managed lane enumerates every reached VFS/tokenizer resource boundary;
# its counts must never be compared to C allocation or syscall counts.
proc m19_fts_fault_start {family persistent position {native_error 0}} {
  set persistent [expr {!!$persistent}]
  m19_request [__m19_json one {SELECT json_object('op','fts-fault-control','db','','method','start',
    'family',$family,'position',CAST($position AS INTEGER),'nativeError',CAST($native_error AS INTEGER),'persistent',json(iif($persistent,'true','false')))}]
  m19_emit fts-fault-start $::m19_case [list $family $persistent $position]
}
proc m19_fts_fault_stop {} {
  set result [m19_request [__m19_json one {SELECT json_object('op','fts-fault-control','db','','method','stop')}]]
  set hits [m19_field $result {$.hits}]
  if {$::m19_storage_fault_model && [file tail $::m19_source] in {mallocB.test malloc.test} && [m19_field $result {$.auxDataOwners}]!=0} {
    error {Managed auxiliary-data owner leaked after the original faulted statement}
  }
  m19_emit fts-fault-stop $::m19_case [list $hits [m19_field $result {$.visited}]]
  return $hits
}
proc m19_fts_fault_uninstall {} {catch {db close}; catch {db2 close}}
proc m19_storage_open_file_count {} {
  if {!$::m19_storage_fault_model} {error {Managed storage resource counter outside its reviewed lane}}
  set result [m19_request {{"op":"fts-fault-control","db":"","method":"status"}}]
  if {[m19_field $result {$.active}]} {error {File leak check must run after fault injection stops}}
  return [m19_field $result {$.openFiles}]
}
if {$::m19_storage_fault_model && [file tail $::m19_source] eq "tempfault.test"} {
  proc sqlite3_memdebug_vfs_oom_test {enabled} {
    if {$enabled!=1 || $::m19_case ne ""} {error {Unreviewed native VFS OOM switch}}
    # This is the original script's final cleanup, not an allocation counter
    # or a managed simulation of the C test allocator's global switch.
    set status [m19_request {{"op":"fts-fault-control","db":"","method":"status"}}]
    if {[m19_field $status {$.active}]} {error {Fault injection still active at cleanup}}
    m19_emit adaptation {} {tempfault final native VFS OOM-switch reset verifies that the independent managed resource injector has stopped; native allocator state is not equated}
  }
}
proc m19_fts_fault_block_enter {command operation} {
  m19_emit fts-fault-block-start [lindex $command 1] [lrange $command 2 end]
}
proc m19_fts_fault_block_leave {command code result operation} {
  m19_emit fts-fault-block-end [lindex $command 1] $code
}

# tester.tcl's older I/O helper has three unconditional assertions at each
# position. Keep those identities and the optional reopen/checksum assertion;
# only the sequence of actual managed VFS operations replaces C syscall counts.
if {$::m19_storage_fault_model && [file tail $::m19_source] in {savepointfault.test vtab_err.test incrblob_err.test autovacuum_ioerr2.test ioerr3.test incrvacuum_ioerr.test ioerr4.test ioerr2.test ioerr.test vacuum3.test shared_err.test misc7.test}} {
  proc m19_storage_ioerr_prep {} {
    catch {db close}; catch {db2 close}
    forcedelete test.db test.db-journal test.db-wal test.db-shm test2.db test2.db-journal test2.db-wal test2.db-shm
    set ::DB [sqlite3 db test.db; sqlite3_connection_pointer db]
    sqlite3_extended_result_codes $::DB 0
    if {[info exists ::ioerropts(-tclprep)]} {uplevel #0 $::ioerropts(-tclprep)}
    if {[info exists ::ioerropts(-sqlprep)]} {execsql $::ioerropts(-sqlprep)}
    return 0
  }
  proc do_ioerr_test {testname args} {
    fix_testname testname
    array unset ::ioerropts
    array set ::ioerropts {-start 1 -cksum 0 -erc 0 -persist 1 -restoreprng 1}
    foreach {option value} $args {
      if {$option ni {-start -cksum -erc -persist -restoreprng -tclprep -sqlprep -tclbody -sqlbody -cleanup} &&
          !([file tail $::m19_source] eq "ioerr.test" && $option eq "-exclude")} {
        error "Unreviewed legacy I/O option: $option"
      }
      set ::ioerropts($option) $value
    }
    if {$::ioerropts(-start)!=1 || $::ioerropts(-erc)!=0} {error {Unreviewed legacy I/O position/error profile}}
    set body {}
    if {[info exists ::ioerropts(-tclbody)]} {append body "$::ioerropts(-tclbody)\n"}
    if {[info exists ::ioerropts(-sqlbody)]} {append body "db eval {$::ioerropts(-sqlbody)}"}
    save_prng_state
    if {$::ioerropts(-cksum)} {
      m19_storage_ioerr_prep
      uplevel #0 $body
      set good [cksum]
    }
    m19_emit fts-fault-block-start $testname [list legacy-ioerr [expr {!!$::ioerropts(-cksum)}] $args]
    for {set position 1} 1 {incr position} {
      set ::TN $position
      if {[file tail $::m19_source] in {incrvacuum_ioerr.test shared_err.test}} {set ::n $position}
      if {$::ioerropts(-restoreprng)} {restore_prng_state}
      do_test $testname.$position.1 {m19_storage_ioerr_prep} 0
      if {$::ioerropts(-cksum)} {set before [cksum]}
      do_test $testname.$position.2 [list m19_storage_ioerr_arm $::ioerropts(-persist) $position] $position
      set failed [catch {uplevel #0 $body} message]
      set bodycode 0
      if {$failed && [info exists ::m19_last_result]} {
        set bodycode [m19_field $::m19_last_result {$.code}]
      }
      set hits [m19_fts_fault_stop]
      set ::errseen $failed
      m19_emit storage-io-outcome $testname.$position [list $failed $bodycode [expr {$failed ? $message : ""}]]
      # test1.c's raw BLOB helpers return symbolic result codes; db eval
      # returns the error message. Require the real IOERR primary code
      # before accepting the symbolic spelling at that API boundary.
      set ioerror [expr {$message eq "disk I/O error" ||
        (($bodycode & 255)==10 && [regexp {^SQLITE_IOERR(\+[0-9]+)?$} $message])}]
      set accepted [expr {($hits==0 && !$failed) || ($hits>0 && $failed && $ioerror)}]
      do_test $testname.$position.3 [list set {} $accepted] 1
      if {$hits && $::ioerropts(-cksum)} {
        catch {db close}; catch {db2 close}
        set ::DB [sqlite3 db test.db; sqlite3_connection_pointer db]
        set current [cksum]
        do_test $testname.$position.6 [list set {} [expr {$current eq $before || $current eq $good}]] 1
      }
      if {[info exists ::ioerropts(-cleanup)]} {
        if {[file tail $::m19_source] in {incrvacuum_ioerr.test shared_err.test}} {
          uplevel #0 $::ioerropts(-cleanup)
        } else {catch {uplevel #0 $::ioerropts(-cleanup)}}
      }
      if {[file tail $::m19_source] eq "ioerr.test"} {
        do_test $testname.$position.4 {
          catch {db close}; catch {db2 close}
          set closed [m19_storage_open_file_count]
          sqlite3 db test.db
          set integrity [db eval {PRAGMA integrity_check}]
          db close
          list $closed $integrity [m19_storage_open_file_count]
        } {0 ok 0}
        do_test $testname.$position.5 {
          sqlite3 db test.db
          db eval {BEGIN IMMEDIATE; ROLLBACK}
          db close
          m19_storage_open_file_count
        } 0
      }
      if {!$hits} break
    }
    m19_emit fts-fault-block-end $testname 0
    if {[file tail $::m19_source] eq "ioerr.test"} {sqlite3 db test.db}
    unset ::ioerropts
  }
  proc m19_storage_ioerr_arm {persistent position} {
    m19_fts_fault_start io $persistent $position
    return $position
  }
}
proc m19_install_fts_fault_helpers {args} {
  if {[llength $args] && ([lindex $args 1]!=0 || [file tail [lindex [lindex $args 0] 1]] ne "malloc_common.tcl")} {return}
  if {![llength [info procs oom_injectstart]]} {return}
  if {![llength [trace info execution do_one_faultsim_test]]} {
    trace add execution do_one_faultsim_test enter m19_fts_fault_block_enter
    trace add execution do_one_faultsim_test leave m19_fts_fault_block_leave
  }
  proc oom_injectstart {repeat position} {m19_fts_fault_start memory $repeat $position}
  proc oom_injectstop {} {m19_fts_fault_stop}
  proc ioerr_injectstart {persistent position} {m19_fts_fault_start io $persistent $position}
  proc ioerr_injectstop {} {m19_fts_fault_stop}
  foreach family {shmerr cantopen fullerr} {
    proc ${family}_injectinstall {} {}
    proc ${family}_injectuninstall {} {m19_fts_fault_uninstall}
    proc ${family}_injectstop {} {m19_fts_fault_stop}
  }
  proc shmerr_injectstart {persistent position} {m19_fts_fault_start shm $persistent $position}
  proc cantopen_injectstart {persistent position} {m19_fts_fault_start open $persistent $position}
  proc fullerr_injectstart {position} {m19_fts_fault_start full 1 $position}
  proc interrupt_injectinstall {} {}
  proc interrupt_injectuninstall {} {}
  proc interrupt_injectstart {position} {m19_fts_fault_start interrupt 1 $position}
  proc interrupt_injectstop {} {m19_fts_fault_stop}
  if {[file tail $::m19_source] in {fts3malloc.test fts3cov.test fts3expr.test fts3defer.test fts3rnd.test fts3snippet.test e_fts3.test rtree3.test} ||
      ($::m19_storage_fault_model && [file tail $::m19_source] in {malloc.test malloc6.test malloc7.test malloc8.test malloc9.test mallocA.test mallocB.test mallocE.test mallocF.test mallocG.test mallocH.test wherefault.test mallocD.test mallocI.test mallocJ.test altermalloc.test attachmalloc.test vtab_err.test savepointfault.test fkey_malloc.test incrblob_err.test mallocK.test backup_malloc.test tableapi.test vacuum3.test shared_err.test})} {
    m19_install_legacy_fts_faults
  }
}

# The old helpers predate do_faultsim_test. Keep their original SQL, setup,
# expected results, restart policy and write checksum. Only failure positions
# belong to the managed resource model. Stop injection before observer work.
proc m19_install_legacy_fts_faults {} {
  proc doPassiveTest {isRestart name sql catchres} {
    if {![info exists ::DO_MALLOC_TEST]} {set ::DO_MALLOC_TEST 1}
    if {[info exists ::testprefix] && [string is integer [string range $name 0 0]]} {
      set name $::testprefix.$name
    }
    if {!$::DO_MALLOC_TEST} {
      do_test $name [list set {} [uplevel [list catchsql $sql]]] $catchres
      return
    }
    switch $::DO_MALLOC_TEST {
      1 {set suffix transient; set persistent 0}
      2 {set suffix persistent; set persistent 0}
      3 {set suffix ridiculous; set persistent 1}
      default {error "Unknown original passive fault mode"}
    }
    # malloc_common.tcl uses repeat=1 for BOTH modes 1 and 2. Preserve
    # that behavior despite its historical 'persistent' label. Repeated
    # native brute-force visits collapse to one exhaustive managed visit.
    set block $name.$suffix
    m19_emit fts-fault-block-start $block [list legacy-passive $sql $catchres $isRestart]
    set answers [list {1 {out of memory}} $catchres]
    for {set position 1} 1 {incr position} {
      if {$isRestart} {sqlite3 db test.db}
      m19_fts_fault_start memory $persistent $position
      set res [uplevel [list catchsql $sql]]
      set hits [m19_fts_fault_stop]
      set accepted [expr {[lsearch -exact $answers $res]>=0 && ($hits>0 || $res eq $catchres)}]
      do_test $block.$position [list set {} $accepted] 1
      if {!$hits} break
    }
    m19_emit fts-fault-block-end $block 0
  }

  proc do_write_test {name tbl sql} {
    if {![info exists ::DO_MALLOC_TEST]} {set ::DO_MALLOC_TEST 1}
    db eval "SELECT * FROM $tbl" V break
    set cksumsql "SELECT md5sum([join [concat rowid $V(*)] ,]) FROM $tbl"
    set before [db one $cksumsql]
    if {!$::DO_MALLOC_TEST} {
      do_test $name.nofail.1 [list set {} [uplevel [list catchsql $sql]]] {0 {}}
      return
    }
    set persistent [expr {$::DO_MALLOC_TEST==1}]
    set block $name.[expr {$persistent ? "persistent" : "transient"}]
    set answers [list {1 {out of memory}} {0 {}} \
      {1 {unable to open a temporary database file for storing temporary tables}}]
    m19_emit fts-fault-block-start $block [list legacy-write $sql $cksumsql $before]
    for {set position 1} 1 {incr position} {
      m19_fts_fault_start memory $persistent $position
      set res [uplevel [list catchsql $sql]]
      set hits [m19_fts_fault_stop]
      set accepted [expr {[lsearch -exact $answers $res]>=0 && ($hits>0 || $res eq {0 {}})}]
      do_test $block.$position [list set {} $accepted] 1
      if {!$hits} break
      set after [db one $cksumsql]
      if {$before ne $after} {
        # The original helper ends when a faulted write has committed or
        # rolled back its transaction. Repeating it would change the input
        # schedule. Record the actual two checksums, never invent no-fault.
        m19_emit fts-fault-write-effect $block [list $before $after]
        break
      }
    }
    m19_emit fts-fault-block-end $block 0
  }

  proc do_malloc_test {tn args} {
    array unset ::mallocopts
    array set ::mallocopts $args
    if {[string is integer $tn]} {
      set tn malloc-$tn
      if {[info exists ::testprefix]} {set tn $::testprefix-$tn}
    }
    save_prng_state
    foreach persistent {0 1} {
      set block $tn.[expr {$persistent ? "persistent" : "transient"}]
      m19_emit fts-fault-block-start $block [list legacy-malloc $args]
      for {set position 1} 1 {incr position} {
        set ::n $position
        if {[file tail $::m19_source] eq "malloc.test"} {set ::iRepeat $persistent}
        restore_prng_state
        foreach file [glob -nocomplain test.db-mj*] {forcedelete $file}
        catch {db close}; catch {db2 close}
        forcedelete test.db test.db-journal test.db-wal test2.db test2.db-journal test2.db-wal
        if {[info exists ::mallocopts(-testdb)]} {copy_file $::mallocopts(-testdb) test.db}
        sqlite3 db test.db
        sqlite3_extended_result_codes db 1
        sqlite3_db_config_lookaside db 0 0 0
        if {[info exists ::mallocopts(-tclprep)]} {uplevel #0 $::mallocopts(-tclprep)}
        if {[info exists ::mallocopts(-sqlprep)]} {execsql $::mallocopts(-sqlprep)}
        set body {}
        if {[info exists ::mallocopts(-tclbody)]} {append body "$::mallocopts(-tclbody)\n"}
        if {[info exists ::mallocopts(-sqlbody)]} {append body "db eval {$::mallocopts(-sqlbody)}"}
        m19_fts_fault_start memory $persistent $position
        set failed [catch {uplevel #0 $body} message]
        set hits [m19_fts_fault_stop]
        set accepted [expr {!$failed || ($hits && ($message eq "out of memory" || [info commands db] eq "" || [db errorcode]==7))}]
        if {[file tail $::m19_source] eq "fkey_malloc.test" && $tn eq "fkey_malloc-4" &&
            $failed && $message eq "1" && ([db errorcode] & 255)==19} {
          # catch_fk_error deliberately returns the Tcl error sentinel 1
          # for the canonical uppercase FK diagnostic. The native helper's
          # expected {1 1} accepts that same constraint result, even without
          # a reached allocation fault. No other error/body is accepted here.
          set accepted 1
        }
        if {[file tail $::m19_source] eq "shared_err.test" && $tn in {shared_err-10 shared_err-11} &&
            $failed && $message eq "1"} {
          # Both original bodies deliberately return the Tcl sentinel 1
          # after catching their catalog/error API calls, even without a hit.
          set accepted 1
        }
        do_test $block.$position [list set {} $accepted] 1
        if {[info exists ::mallocopts(-cleanup)]} {
          if {[file tail $::m19_source] in {shared_err.test malloc.test}} {
            uplevel #0 $::mallocopts(-cleanup)
          } else {catch {uplevel #0 $::mallocopts(-cleanup)}}
        }
        if {[file tail $::m19_source] eq "malloc.test"} {m19_malloc_after_position $block $position}
        if {!$hits} break
      }
      m19_emit fts-fault-block-end $block 0
    }
    unset ::mallocopts
  }
}
# fts5fault6 opens a connection through tester.tcl's unwrapped native name.
# Keep that open on the managed backend too, including its constructor test.
if {[file tail $::m19_source] eq "fts5fault6.test"} {
  rename sqlite_orig m19_fts_fault_original_open
  proc sqlite_orig {args} {
    if {$args eq {db test.db}} {return [uplevel 1 [list sqlite3 {*}$args]]}
    # Immutable compile capabilities and the observer's in-memory bookkeeping
    # still use the native command; they must not recursively open a worker.
    return [uplevel 1 [list m19_fts_fault_original_open {*}$args]]
  }
}
m19_install_fts_fault_helpers
trace add execution source leave m19_install_fts_fault_helpers
