"""Complete transaction workloads, including real abandoned writers and syncs."""


def abandoned_ticket(source):
    def replace(before, after):
        nonlocal source
        assert source.count(before) == 1, before
        source = source.replace(before, after)

    replace('    PRAGMA journal_mode = persist;', '    PRAGMA journal_mode = WAL;')
    replace('set ::chan [launch_testfixture]', '''set ::m19_before [db eval {SELECT md5sum(a,b) FROM t1}]
set ::chan [m19_ticket_launch]''')
    replace('proc buddy {code} { testfixture $::chan $code }', '')
    replace('  testfixture $::chan {', '  m19_ticket_write $::chan {')
    assert source.count('file exists test.db-journal') == 2
    source = source.replace('file exists test.db-journal', 'file exists test.db-wal')
    replace('PRAGMA journal_mode = DELETE } } {delete}', 'PRAGMA journal_mode = WAL } } {wal}')
    replace('  testfixture $::chan sqlite_abort\n} {ERROR: Child process hung up}',
            '  m19_ticket_kill $::chan\n} {SIGKILL}')
    replace('do_test tkt-fc62af4523.6 {\n  execsql {', '''do_test tkt-fc62af4523.6 {
  if {[db eval {SELECT md5sum(a,b) FROM t1}] ne $::m19_before} {
    error {Abandoned writer changed committed indexed BLOBs}
  }
  execsql {''')
    marker = 'source $testdir/malloc_common.tcl\n'
    assert source.count(marker) == 1
    source = source.replace(marker, marker + '''
proc m19_ticket_launch {} {
  set worker $::m19_worker
  if {$worker eq ""} {set worker [file join $::m19_root tests PumaDB.SqliteParityTests Worker bin Release net10.0 PumaDB.SqliteParityWorker.dll]}
  set channel [open [list | dotnet $worker actor [file join [pwd] test.db] $::m19_backend] r+]
  fconfigure $channel -encoding utf-8 -buffering line -translation lf
  set process [pid $channel]
  if {[llength $process]!=1 || [lindex $process 0]==[pid] || [gets $channel] ne "ready"} {
    error {Abandoned writer did not acknowledge a distinct child process}
  }
  return $channel
}
proc m19_ticket_write {channel program} {
  if {![regexp {^\\s*sqlite3 db test\\.db\\s+db eval \\{([^{}]+)\\}\\s*$} $program all sql]} {
    error {Original ticket child program changed}
  }
  set sql "PRAGMA synchronous=$::env(M19_SCHEDULE_DURABILITY); $sql; SELECT count(*),min(length(a)),max(length(a)),min(length(b)),max(length(b)) FROM t1"
  puts $channel [__m19_json one {SELECT json_object('Sql',$sql,'FlushCache',json('true'))}]
  flush $channel
  if {[gets $channel response]<0} {error {Writer exited before its uncommitted pages were flushed}}
  if {[__m19_json one {SELECT json_extract($response,'$.ErrorCode')}]!=0 ||
      [__m19_json one {SELECT json_array_length($response,'$.Rows')}]!=1 ||
      [__m19_json one {SELECT group_concat(json_extract(value,'$.Value'),' ') FROM json_each($response,'$.Rows[0]')}] ne {64 201 201 400 400}} {
    error "Incomplete ticket transaction: $response"
  }
  set extent [file size test.db-wal]
  set pageSize [hexio_get_int [hexio_read test.db 16 2]]
  if {$pageSize==1} {set pageSize 65536}
  if {$extent<=32 || ($extent-32)%($pageSize+24)!=0 ||
      [hexio_read test.db-wal [expr {$extent-$pageSize-20}] 4] ne "00000000"} {
    error {Ticket writer did not flush a complete uncommitted WAL frame}
  }
  set ::m19_ticket_receipt [__m19_json one {SELECT json_object('pid',CAST($process AS INTEGER))}]
}
proc m19_ticket_kill {channel} {
  set process [lindex [pid $channel] 0]
  exec kill -KILL $process
  set failed [catch {close $channel} message options]
  if {!$failed || [lindex [dict get $options -errorcode] 0] ne "CHILDKILLED" ||
      [lindex [dict get $options -errorcode] 2] ne "SIGKILL"} {error "Unexpected ticket writer exit: $message"}
  m19_emit storage-ticket-cut $::m19_case $::m19_ticket_receipt
  return SIGKILL
}
''')
    # Bind the receipt to the actual process and the already-verified frame.
    source = source.replace("  set ::m19_ticket_receipt [__m19_json one {SELECT json_object('pid',CAST($process AS INTEGER))}]",
        "  set process [lindex [pid $channel] 0]\n" +
        "  set ::m19_ticket_receipt [__m19_json one {SELECT json_object('pid',CAST($process AS INTEGER),'pageSize',CAST($pageSize AS INTEGER),'walBytes',CAST($extent AS INTEGER),'rows',json($response),'sql',$sql,'lastCommitPages',0)}]")
    return source, ('Retain all 64 indexed 200/300-byte random BLOB pairs and the ten-page cache. A distinct '
        'child executes both original uncommitted updates (400-byte b, 201-byte a), flushes its real cache, '
        'acknowledges all 64 row lengths and a complete final non-commit WAL frame, and is killed with SIGKILL '
        'only after the parent repeats the journal-mode request and verifies the live WAL still exists. '
        'Reopen through the original owner verifies integrity, row count and an added full committed-content '
        'digest. PERSIST/DELETE becomes an idempotent WAL request: native-original independently retains '
        'the rollback-journal deletion regression; the counterpart checks preservation and recovery of an '
        'active WAL without claiming a rollback-mode transition.'), {}


def transaction_schedule(name, source):
    assert name in ('trans', 'avtrans')
    before = 'SELECT md5sum(type,name,tbl_name,rootpage,sql) FROM sqlite_master'
    assert source.count(before) == (8 if name == 'trans' else 7)
    source = source.replace(before,
        'SELECT md5sum(type,name,tbl_name,sql) FROM (SELECT type,name,tbl_name,sql FROM sqlite_master ORDER BY type,name)')
    before = '  catch {exec [info nameofexec] test.tcl}'
    assert source.count(before) == (2 if name == 'trans' else 1)
    source = source.replace(before, '  m19_abort_transaction_script test.tcl')
    if name == 'trans':
        assert source.count('    PRAGMA journal_mode=persist;') == 1
        source = source.replace('    PRAGMA journal_mode=persist;',
                                '    -- Repeat the full abandoned writer using the selected WAL policy.')
    before = '  set ::pager_old_format 0'
    assert source.count(before) == 1
    source = source.replace(before, '# Legacy pager-format test flag has no modern WAL counterpart.')
    # NORMAL commits deliberately omit synchronization. Publish each growth
    # transaction through a real checkpoint before observing its sync counters.
    before = '    if {$tcl_platform(platform)' + ('==' if name == 'trans' else ' eq ')
    assert source.count(before) == 1
    source = source.replace(before, '    db eval {PRAGMA wal_checkpoint(TRUNCATE)}\n' + before)
    return source, ('Retain the complete forty-iteration growth/rollback workload, all generated rows, every '
        'transaction/schema/error/peer result, the abandoned writer and real synchronization assertions. '
        'Use shared explicit SQL/random-string seeds on both engines. Logical catalog signatures include '
        'all type/name/table/SQL fields in stable order; the native original separately includes physical '
        'root pages. The child executes every SQL statement from the original generated test.tcl, flushes '
        'real uncommitted pages, acknowledges its complete t2/t3 row counts and WAL extent, then is killed '
        'without disposal. Parent signatures and integrity must survive. The native helper reserved-page '
        'relocation in trans is a test-only geometry choice; the WAL counterpart uses its ordinary lock-page '
        'location. Both trans aborts retain their full workload under WAL; native-original alone selects '
        'PERSIST for the second cut. Sync assertions observe actual file/directory calls after explicit TRUNCATE checkpoints, '
        'so NORMAL publication is tested without pretending its commits synchronously flush. All alternating '
        'fullfsync settings remain active. Original rollback-journal recovery and sync counts remain separate.'), {}
