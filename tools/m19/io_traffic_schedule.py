"""Original I/O workloads with real WAL traffic and cache-retention checks."""
PATH='test/io.test'
PRELUDE=r'''
set ::m19_io_page_size 1024
set ::m19_io_sector 512
rename sqlite3_simulate_device m19_io_native_device
proc sqlite3_simulate_device {args} {
  array set option {-char {} -sectorsize 512}
  array set option $args
  if {[lsort [array names option]] ne {-char -sectorsize}} {error {Unexpected I/O device selector}}
  set ::m19_io_sector [expr {$option(-sectorsize)<512 ? 512 : $option(-sectorsize)}]
  if {$::m19_backend eq "native"} {m19_io_native_device {*}$args} else {
    set sector $::m19_io_sector
    m19_request [__m19_json one {SELECT json_object('op','storage-device','db','','sectorSize',CAST($sector AS INTEGER),'observeIo',json('true'))}]
  }
  set chars $option(-char);set requested $option(-sectorsize);set sector $::m19_io_sector
  m19_emit storage-io-device {} [__m19_json one {SELECT json_object('characteristics',$chars,'requestedSector',CAST($requested AS INTEGER),'sector',CAST($sector AS INTEGER))}]
}
proc m19_io_open {name path args} {
  set ::m19_open_page_size $::m19_io_page_size
  sqlite3 $name $path {*}$args
  $name eval "PRAGMA page_size=$::m19_io_page_size;PRAGMA journal_mode=WAL;PRAGMA synchronous=$::env(M19_SCHEDULE_DURABILITY);PRAGMA wal_autocheckpoint=0"
  set ::nWrite 0
}
proc m19_io_checkpoint {} {
  if {[lindex [db eval {PRAGMA wal_checkpoint(TRUNCATE)}] 0]!=0} {error {I/O image checkpoint blocked}}
}
proc m19_io_cold_corruption {} {
  foreach suffix {{} -wal -shm} {file delete -force m19-io-cold.db$suffix}
  foreach suffix {{} -wal} {if {[file exists test.db$suffix]} {file copy test.db$suffix m19-io-cold.db$suffix}}
  if {$::m19_backend eq "puma"} {m19_native_sqlite3 __m19_io_cold m19-io-cold.db} else {sqlite_orig __m19_io_cold m19-io-cold.db}
  set failed [catch {__m19_io_cold eval {PRAGMA integrity_check}} check]
  __m19_io_cold close
  if {!$failed && $check eq "ok"} {error {Cache challenge is masked by an unchanged WAL page}}
  set id io-6.2.$::tn.3
  m19_emit storage-io-cold-corruption $id [__m19_json one {SELECT json_object('failed',CAST($failed AS INTEGER),'diagnostic',$check)}]
}
'''


def modern_source(source):
    excluded={}
    def replace(old,new):
        nonlocal source
        assert source.count(old)==1,(old,source.count(old))
        source=source.replace(old,new)
    replace('source $testdir/tester.tcl\n','source $testdir/tester.tcl\n'+PRELUDE)
    first=source.index('proc nWrite {db}');end=source.index('\nset ::nSync',first)
    source=source[:first]+r'''proc nWrite {db} {
  # Count actual published WAL frames, including conservative FULL padding.
  # This is not a fabricated native pager dirty-write counter.
  set count [lindex [sqlite3_wal_checkpoint_v2 $db noop] 1]
  if {$count<0} {set count 0}
  set res [expr {$count-$::nWrite}]
  set ::nWrite $count
  m19_emit storage-io-frames $::m19_case $res
  return $res
}
''' +source[end:]
    for before,after in (
        ('} {2}\n', '} [expr {$::env(M19_SCHEDULE_DURABILITY) eq "Full" ? 3 : 2}]\n'),
        ('} {2 2 2 2}', '} [expr {$::env(M19_SCHEDULE_DURABILITY) eq "Full" ? {2 2 2 2} : {1 1 1 1}}]'),
        ('} {4}\n', '} [expr {$::env(M19_SCHEDULE_DURABILITY) eq "Full" ? 5 : 4}]\n'),
        ('} {2 2 2}', '} [expr {$::env(M19_SCHEDULE_DURABILITY) eq "Full" ? {2 2 2} : {1 1 1}}]'),
        ('} {3}\n', '} [expr {$::env(M19_SCHEDULE_DURABILITY) eq "Full" ? 4 : 3}]\n')):
        # The first 2 belongs to CREATE, while the later 2 is the retained
        # explicit synchronous=FULL query. Restrict traffic changes to io-1.
        limit=source.index('ifcapable atomicwrite {')
        head=source[:limit];assert head.count(before)==1
        source=head.replace(before,after)+source[limit:]
    # atomicwrite is disabled in the pinned amalgamation build. Keep its whole
    # original capability guard and body; do not invent a passing managed run.
    source=source.replace('sqlite3 db test.db -vfs devsym','m19_io_open db test.db -vfs devsym')
    replace('  } {0}\n  do_test io-3.2', '  } {1}\n  do_test io-3.2')
    replace('list [expr [file size test.db]>20000] [nSync]',
        '''sqlite3_db_cacheflush db
    if {[db eval {SELECT count(*) FROM abc WHERE a='hello' AND b='world'}]!=2048} {error {Original spill population lost}}
    list [expr [file size test.db-wal]>20000] [nSync]''')
    replace('list [file size test.db] [nSync]', 'set syncs [nSync]\n    m19_io_checkpoint\n    list [file size test.db] $syncs')
    replace('} "[expr {[nonzero_reserved_bytes]?40960:39936}] 1"',
        '} [list 39936 [expr {$::env(M19_SCHEDULE_DURABILITY) eq "Full" ? 1 : 0}]]')
    replace('set expected_sync_count 2', 'set expected_sync_count [expr {$::env(M19_SCHEDULE_DURABILITY) eq "Full" ? 1 : 0}]')
    replace('if {$::tcl_platform(os) ne "Windows NT"} {\n  ifcapable dirsync {\n    incr expected_sync_count\n  }\n}',
        '# WAL commits do not create a rollback-journal directory entry.')
    # Only active post-atomicwrite branches change journal observations.
    marker=source.index('# Test cases io-4.*');prefix=source[:marker];tail=source[marker:]
    first=tail.index('if {$::tcl_platform(platform) eq "unix"} {');end=tail.index('do_test io-4.2.3',first)
    tail=tail[:first]+'# The rollback-journal nRec field has no WAL counterpart.\n'+tail[end:]
    excluded['io-4.2.2']='Rollback-journal header nRec field; the same transaction and commit remain in the WAL workload.'
    first=tail.index('if {$tcl_platform(platform) != "symbian"} {');end=tail.index('#----------------------------------------------------------------------',first)
    tail=tail[:first]+'''# Observe actual uncommitted WAL spill, then roll back the complete update.
sqlite3_db_cacheflush db
if {[db eval {SELECT count(*) FROM abc WHERE a='x'}]!=4096} {error {Original 4096-row update lost}}
db eval ROLLBACK
if {[db eval {SELECT count(*) FROM abc WHERE a IN ('a','c')}]!=4096} {error {Full update rollback lost rows}}
''' +tail[end:]
    excluded['io-4.3.4']='Rollback-journal multi-header byte formula; complete 4096-row update, actual WAL flush and rollback are retained.'
    tail=tail.replace('file exists test.db-journal','file exists test.db-wal')
    tail=tail.replace('  expr {[file size test.db]/1024}', '  m19_io_checkpoint\n  expr {[file size test.db]/1024}')
    tail=tail.replace('  sqlite3_simulate_device -char $char -sectorsize $sectorsize',
        '  set ::m19_io_page_size $pgsize\n  sqlite3_simulate_device -char $char -sectorsize $sectorsize')
    tail=tail.replace('    expr {[file size test.db]/2}', '    m19_io_checkpoint\n    expr {[file size test.db]/2}')
    tail=tail.replace('do_test io-6.1 {\n  db close', 'do_test io-6.1 {\n  db close\n  set ::m19_io_page_size 1024')
    tail=tail.replace('  db_save_and_close','  m19_io_checkpoint\n  if {[db eval {SELECT count(*),min(length(x)),max(length(x)) FROM t3}] ne {2048 100 100}} {error {Full indexed cache fixture lost}}\n  db_save_and_close')
    tail=tail.replace('  do_execsql_test 6.2.$tn.3', '  m19_io_cold_corruption\n  do_execsql_test 6.2.$tn.3')
    tail=tail.replace('unregister_devsim', 'if {$::m19_backend eq "native"} {unregister_devsim}')
    source=prefix+tail
    return source, ('Review all 645 original lines. Retain all nine 230-byte quick-append rows and actual '
        'published WAL-frame observations, every 2048-row hello/world spill, 4096-row update/rollback, '
        'all device/sector/page geometry iterations and both full 2048-row/100-byte indexed cache '
        'retention challenges. Native ATOMIC_WRITE is disabled in the pinned build; its unchanged '
        'capability guard receives no managed execution credit. Managed VFS sectors are real; optional '
        'atomic/sequential/safe-append write guarantees remain conservative, without a native device '
        'flag API claim. Original default geometry selection is an explicit requested geometry in WAL. '
        'Record actual NORMAL/FULL synchronizations and WAL frames; do not equate padded WAL publication '
        'to rollback dirty-write counters. Checkpoint before physical file-size checks and before '
        'saving the complete cache fixture; explicitly flush the small-cache transaction to expose '
        'uncommitted WAL spill. Each later main-file corruption must fail independent native cold '
        'integrity while the already warm connection still succeeds. Exclude only two rollback-header '
        'layout assertions, retaining their entire transactions and row populations.'),excluded


def evidence(rows, mode):
    import json
    assert mode in ('Normal','Full')
    devices=[json.loads(r['detail']) for r in rows if r['kind']=='storage-io-device']
    expected=[('',512),('sequential',0),('safe_append',512),('safe_append',512)]+[
        ('',512),('',1024),('',2048),('',8192),('',16384),('atomic',512),('atomic512',512),
        ('atomic2K',512),('atomic2K',4096),('atomic2K atomic',512),('atomic64K',512)]+[('atomic',512),('',0)]
    assert [(d['characteristics'],d['requestedSector']) for d in devices]==expected
    assert [d['sector'] for d in devices]==[max(512,s) for _,s in expected]
    frames=[r for r in rows if r['kind']=='storage-io-frames']
    assert [r['id'] for r in frames]==['io-1.1']+4*['io-1.2']+['io-1.3']+3*['io-1.4']+['io-1.5']
    normal=[2,1,1,1,1,4,1,1,1,3]
    assert [int(r['detail']) for r in frames]==[n+(mode=='Full') for n in normal]
    cold=[r for r in rows if r['kind']=='storage-io-cold-corruption']
    assert [r['id'] for r in cold]==['io-6.2.1.3','io-6.2.2.3']
    for row in cold:
        value=json.loads(row['detail'])
        assert value['failed'] in (0,1) and value['diagnostic'] and value['diagnostic']!='ok'
        following=next(r for r in rows if r['kind']=='assertion-end' and r['id']==row['id'])
        assert row['sequence']<following['sequence'] and following['status']=='passed'
    return dict(devices=len(devices),frameObservations=len(frames),coldCorruptionChecks=len(cold))
