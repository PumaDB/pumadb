"""Complete sysfault.test through real, isolated Darwin syscall imports."""
import json

PATH = 'test/sysfault.test'

HELPERS = r'''
# These imports belong exclusively to the owned engine assembly. Tcl and the
# native reference retain their ordinary system calls and allocator behavior.
rename m19_sql_end m19_system_original_sql_end
proc m19_sql_end {name code error {extended 0}} {
  set ::m19_system_code $extended
  m19_system_original_sql_end $name $code $error $extended
}
rename test_syscall m19_original_system_call
proc test_syscall {method args} {
  switch -- $method {
    reset - uninstall {
      if {[llength $args]} {error {Unexpected system-call reset}}
      m19_request {{"op":"storage-system-fault","db":"","method":"reset","mask":0}}
      return {}
    }
    install {
      if {[llength $args]!=1} {error {Unexpected system-call installation}}
      set mask 0
      foreach name [lindex $args 0] {
        switch -- $name {
          open {set bit 0}
          close {set bit 1}
          fstat {set bit 2}
          ftruncate {set bit 3}
          fcntl {set bit 4}
          read - pread - pread64 {set bit 5}
          write {set bit 6}
          mmap {set bit 7}
          getcwd - fallocate {continue}
          default {error "Unreviewed system call $name"}
        }
        set mask [expr {$mask | (1<<$bit)}]
      }
      set ::m19_system_mask $mask
      m19_request [__m19_json one {SELECT json_object('op','storage-system-fault','db','','method','reset','mask',CAST($mask AS INTEGER))}]
      m19_emit storage-system-install {} [list [lindex $args 0] $mask]
      return {}
    }
    errno {
      if {[llength $args]!=2} {error {Unexpected system-call errno}}
      foreach {name symbol} $args break
      set codes {EPERM 1 EIO 5 ENOMEM 12 EACCES 13 EAGAIN 35 ETIMEDOUT 60 EBUSY 16 EINTR 4 ENOLCK 77 EDEADLK 11 EOVERFLOW 84}
      if {![dict exists $codes $symbol]} {error "Unreviewed errno $symbol"}
      switch -- $name {
        open {set operation 0}
        close {set operation 1}
        fstat {set operation 2}
        ftruncate {set operation 3}
        fcntl {set operation 4}
        read - pread - pread64 {set operation 5}
        write {set operation 6}
        mmap {set operation 7}
        fallocate {return {}}
        default {error "Unreviewed system call $name"}
      }
      set error [dict get $codes $symbol]
      m19_request [__m19_json one {SELECT json_object('op','storage-system-fault','db','','method','errno','operation',CAST($operation AS INTEGER),'error',CAST($error AS INTEGER))}]
      m19_emit storage-system-errno $::m19_case [list $operation $error]
      return {}
    }
    fault {
      if {[llength $args]==2} {
        foreach {position persistent} $args break
        if {$persistent ni {0 1}} {error {Invalid system-call persistence}}
        set ::m19_system_code 0
        set ::m19_system_position $position
        set ::m19_system_persistent $persistent
        m19_request [__m19_json one {SELECT json_object('op','storage-system-fault','db','','method','start','position',CAST($position AS INTEGER),'persistent',json(iif($persistent,'true','false')))}]
        m19_emit fts-fault-start $::m19_case [list io $persistent $position]
        return {}
      }
      if {[llength $args]} {error {Unexpected system-call fault request}}
      if {$::m19_system_code==0} {set ::m19_system_code [m19_field $::m19_last_result {$.code}]}
      set result [m19_request {{"op":"storage-system-fault","db":"","method":"stop"}}]
      set hits [m19_field $result {$.hits}]
      set visited [m19_field $result {$.visited}]
      set mask $::m19_system_mask
      set position $::m19_system_position
      set persistent $::m19_system_persistent
      set proof [__m19_json one {SELECT json_set($result,'$.mask',CAST($mask AS INTEGER),'$.position',CAST($position AS INTEGER),'$.persistent',CAST($persistent AS INTEGER),'$.observedCode',CAST($::m19_system_code AS INTEGER))}]
      m19_emit storage-native-system-fault $::m19_case $proof
      m19_emit fts-fault-stop $::m19_case [list $hits $visited]
      return $hits
    }
    default {error "Unreviewed system call operation $method"}
  }
}
'''


def modern_source(source):
    marker='source $testdir/malloc_common.tcl\n'
    assert source.count(marker)==1
    source=source.replace(marker,marker+HELPERS)
    source=source.replace('proc vfsfault_injectstop    {}      { test_syscall fault }', r'''proc vfsfault_injectstop {} {
  set hits [test_syscall fault]
  set savedCode $::m19_system_code
  catch {db close}; catch {db2 close}
  if {[m19_storage_open_file_count]!=0} {error {Native syscall failure leaked a managed VFS owner}}
  set files {}
  foreach path {test.db test.db2} {
    if {![file exists $path]} {continue}
    m19_native_sqlite3 __m19_system_verify $path
    set native [__m19_system_verify eval {PRAGMA integrity_check}]
    __m19_system_verify close
    if {$native ne "ok"} {error "Native cold integrity failed for $path: $native"}
    sqlite3 db $path
    set managed [db eval {PRAGMA integrity_check;BEGIN IMMEDIATE;ROLLBACK}]
    db close
    if {$managed ne "ok" || [m19_storage_open_file_count]!=0} {error "Managed cold recovery/ownership failed for $path"}
    lappend files $path
  }
  set ::m19_system_code $savedCode
  set paths [expr {[llength $files]==2 ? {["test.db","test.db2"]} : {["test.db"]}}]
  if {$files ni {{test.db} {test.db test.db2}}} {error {Missing cold recovery image}}
  set position $::m19_system_position
  m19_emit storage-system-cleanup {} [__m19_json one {SELECT json_object('position',CAST($position AS INTEGER),'files',json($paths),'openFiles',0)}]
  return $hits
}''')
    source=source.replace('set open_and_write_body {\n  sqlite3 db test.db', 'set open_and_write_body {\n  sqlite3 db test.db\n  sqlite3_extended_result_codes db 1')
    source=source.replace('      set fd [open test.db-journal w]\n      puts $fd "hello world"\n      close $fd',
        '      # This nonempty rollback-journal marker is outside the WAL-only opener contract.')
    source=source.replace('      sqlite3 db test.db -vfs %VFS%', '''      sqlite3 db test.db
      if {"%VFS%" eq "unix-excl"} {db eval {PRAGMA locking_mode=EXCLUSIVE}}''')
    before='faultsim_save_and_close\n\ndo_faultsim_test 4'
    assert source.count(before)==1
    source=source.replace(before, 'execsql {PRAGMA wal_checkpoint(TRUNCATE)}\n'+before)
    # The unused native CHUNKSIZE/SIZE_HINT ABI and process C getcwd are not
    # managed APIs. Every SQL body and both attached-file workloads remain.
    source=source.replace('  file_control_chunksize_test db main 8192',
        '  # Native file-control allocation hint has no owned public equivalent.')
    source=source.replace('PRAGMA journal_mode = truncate;', 'PRAGMA journal_mode = WAL;')
    source=source.replace('abc def ghi truncate abc def ghi', 'abc def ghi wal abc def ghi')
    source=source.replace('    PRAGMA synchronous=OFF;', '    -- Retain the selected NORMAL/FULL durability.')
    before='  faultsim_test_result {0 {wal 1 2 3 4}}       \\\n    {1 {unable to open database file}}         \\\n    {1 {attempt to write a readonly database}}'
    assert source.count(before)==1
    source=source.replace(before, '  if {$testrc==1 && $testresult eq "disk I/O error" && $::m19_system_code==1290} {\n    # SQLite ignores a denied directory open; the owned durability contract fails it.\n    faultsim_test_result {1 {disk I/O error}}\n  } else {\n'+before+'\n  }')
    return source, (
        'Review all 278 original lines and test_syscall.c countdown, persistence, errno defaults, and close semantics. '
        'Run all open/fstat/locking, transient EINTR, attached-transaction, 10 KB/20 KB payload and mmap bodies. '
        'An isolated native shim intercepts only the engine assembly imports, including actual positional reads/writes, '
        'vector writes and nonblocking main-file fcntl; failures occur before the production retry loops. The original '
        'locking body uses rollback mode and injects main-file locks only; the WAL port preserves that boundary '
        'rather than adding SHM protocol-retry failures to its original result set. Close actually releases '
        'the descriptor before returning its injected error, like the original fixture. Keep all nine lock errnos in '
        'both ordinary and exclusive modes and both transient/persistent profiles; enumerate actual owned syscall '
        'positions to terminal success, with per-operation receipts. WAL replaces only the unsupported TRUNCATE '
        'selector; NORMAL/FULL replaces OFF. Native unix-excl maps to the public exclusive locking mode. '
        'Checkpoint the mapping fixture before saving it so its original two-column SELECT reads actual main-file '
        'pages and reaches mmap failure, instead of reading its still-uncheckpointed WAL copy. '
        'Native CHUNKSIZE/fallocate allocation hints and C getcwd have no owned equivalent; their original native '
        'positions remain in the unchanged control, with zero managed coverage claimed for those ABIs. '
        'Omit only the fake nonempty rollback-journal marker, which the owned opener deliberately rejects; '
        'all nine errno workloads and their rows remain. Directory-open denial is accepted only with the '
        'actual IOERR_DIR_FSYNC code, preserving the stricter owned durability contract. '
        'No syscall-count equivalence or other-platform execution is claimed.')


def evidence(rows):
    proofs=[]
    pending=cleanup=active=None
    for row in rows:
        kind=row['kind']
        if kind=='fts-fault-block-start': active=row['id']
        elif kind=='fts-fault-start':
            assert pending is None and cleanup is None
            family,persistent,position=row['detail'].split()
            assert family=='io'
            pending=(int(position),int(persistent))
        elif kind=='storage-native-system-fault':
            value=json.loads(row['detail'])
            assert pending==(value['position'],value['persistent']), 'Missing syscall position'
            block=active.split('-vfsfault-')[0]
            if block=='sysfault-1': mask=1; errors={0:13}
            elif block.startswith('sysfault-1.2.'): mask=4; errors={2:12 if block.endswith('.1') else 84}
            elif block.startswith('sysfault-1.3.'):
                mask=16; errors={4:[35,60,16,4,77,13,1,11,12][int(block.rsplit('.',1)[1])-1]}
            elif block=='sysfault-2.1': mask=107; errors={i:4 for i in (0,1,3,5,6)}
            elif block=='sysfault-2.2': mask=107; errors={0:13,1:0,3:5,5:0,6:0}
            elif block=='sysfault-3': mask=4; errors={2:5}
            elif block=='sysfault-4': mask=128; errors={7:13}
            else: raise AssertionError('Unreviewed syscall block')
            assert value['mask']==mask and len(value['errors'])==8, 'Unreviewed syscall selection'
            host = value.get('host', 'Darwin')
            assert host in ('Linux', 'Darwin'), 'Unknown syscall ABI'
            if host == 'Linux':
                actual = {35:11, 60:110, 77:37, 11:35, 84:75}
                errors = {operation:actual.get(error,error) for operation,error in errors.items()}
            assert all(value['errors'][i]==error for i,error in errors.items()), 'Incorrect syscall errno'
            assert len(value['calls'])==len(value['failures'])==8
            assert value['visited']==sum(value['calls']) and value['hits']==sum(value['failures'])
            for i,(calls,failures) in enumerate(zip(value['calls'],value['failures'])):
                assert 0<=failures<=calls and (value['mask']&(1<<i) or calls==0)
            expected=max(0,value['visited']-value['position']+1) if value['persistent'] else int(value['visited']>=value['position'])
            assert value['hits']==expected, 'Lost or extra syscall failure'
            proofs.append(value);pending=None
            cleanup=value['position']
        elif kind=='fts-fault-stop':
            assert pending is None and cleanup is not None and proofs
            assert list(map(int,row['detail'].split()))==[proofs[-1]['hits'],proofs[-1]['visited']]
        elif kind=='storage-system-cleanup':
            value=json.loads(row['detail'])
            assert cleanup==value['position'] and value['openFiles']==0, 'Missing/reordered syscall cleanup'
            assert value['files'] in (['test.db'],['test.db','test.db2'])
            if active.startswith(('sysfault-2.1-', 'sysfault-2.2-')):
                assert value['files']==['test.db','test.db2'], 'Attached cold recovery omitted'
            cleanup=None
        elif kind in ('fts-fault-block-end','assertion-end','complete'):
            assert pending is None and cleanup is None, 'Syscall position has no cold recovery'
    assert pending is None and cleanup is None and proofs
    return len(proofs)
