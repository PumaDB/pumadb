"""Full misc7 storage tail, with real descriptor exhaustion in an owned child."""
import json
import re

PATH='test/misc7.test'
BLOCKS=('misc7-12','misc7-16')
EXCLUDED={
    'misc7-1-misuse':'Native freed-pointer ABI; existing M19MixedApiTests checks owned disposed-instance Prepare and null callback contracts.',
    'misc7-2':'Native realloc/free negative-size ABI has no managed allocation API; unchanged native control retains it.',
    'misc7-3':'Native integer encoding 456 and null function pointer ABI; owned callback validation is in M19MixedApiTests.',
    'misc7-8':'Null native database pointer UTF-16 error accessor; no managed instance equivalent.',
    'misc7-17.1':'Hot rollback-journal permission/recovery; retain the separable full DELETE/rollback and 32-row verification in WAL.',
    'misc7-17.2':'Restore hot-journal permissions; no rollback file in WAL. The full source continues into both malformed-root checks.',
    'misc7-19.1':'Invalid native process-global allocator status selector; no matching CLR global allocator ABI.',
    'misc7-19.2':'Invalid native process-global allocator status selector; no matching CLR global allocator ABI.',
    'misc7-20.1':'Deprecated sqlite3_global_recover no-op has no managed instance equivalent.',
    'misc7-22.3':'Nonempty rollback-journal marker on a readonly connection; supported readonly INSERT/SELECT remain.',
    'misc7-22.4':'READONLY_ROLLBACK extended error belongs only to the excluded hot-journal marker.'}

HELPERS=r'''
proc m19_misc7_fileopen {prefix sql} {
  catch {db close}
  binary scan [encoding convertto utf-8 $sql] H* sqlHex
  set proof [exec dotnet $::worker misc7-open-exhaustion [pwd] $::env(M19_SCHEDULE_DURABILITY) $sqlHex]
  if {[__m19_json one {SELECT json_extract($proof,'$.pid')}] == [pid]} {error {Descriptor workload did not run in an isolated child}}
  m19_emit storage-descriptor-exhaustion $prefix $proof
  set count [__m19_json one {SELECT json_array_length($proof,'$.attempts')}]
  for {set n 1} {$n<=$count} {incr n} {
    set index [expr {$n-1}]
    set position [__m19_json one {SELECT json_extract(value,'$.position') FROM json_each($proof,'$.attempts') WHERE key=$index}]
    set code [__m19_json one {SELECT json_extract(value,'$.code') FROM json_each($proof,'$.attempts') WHERE key=$index}]
    do_test $prefix.$n [list set {} [expr {$position==$n && ($n==$count ? $code==0 : $code in {14 1290})}]] 1
  }
}
proc m19_misc7_plan {name sql ignored} {
  do_test $name [list m19_misc7_plan_rows $sql] {}
}
proc m19_misc7_plan_rows {sql} {
  set rows [execsql $sql]
  if {[db status step]>4 || [db status sort]!=0} {error {Point/index plan work exceeds the original empty-table bound}}
  return $rows
}
'''


def modern_source(source):
    def replace(old,new):
        nonlocal source
        assert source.count(old)==1,(old,source.count(old))
        source=source.replace(old,new)
    replace('set testprefix misc7\n','set testprefix misc7\n'+HELPERS)
    start=source.index('if {[clang_sanitize_address]');end=source.index('# Try to open a directory:',start)
    source=source[:start]+'# Native pointer/allocator ABI controls retain their separate M19MixedApiTests owner.\n'+source[end:]
    start=source.index('proc use_up_files {}');end=source.index('execsql { CREATE TABLE abc',start)
    source=source[:start]+source[end:]
    source=source.replace('do_fileopen_test misc7-', 'm19_misc7_fileopen misc7-')
    replace('    sqlite3 db2 ./mydir\n    catchsql {\n      CREATE TABLE abc(a, b, c);\n    } db2', '''    set rc [catch {
      sqlite3 db2 ./mydir
      db2 eval {CREATE TABLE abc(a,b,c)}
    } message]
    list $rc $message''')
    replace('    list $rc $message\n  } {1 {unable to open database file}}',
            '    if {[m19_field $::m19_last_result {$.code}]!=2570} {error {WAL-directory failure did not report IOERR_DELETE}}\n    list $rc $message\n  } {1 {disk I/O error}}')
    source=source.replace('mydir-journal','mydir-wal')
    source=source.replace('  set sqlite_where_trace 0', '  # Native debug tracing does not change the managed virtual table workload.')
    replace('  db2 close\n}', '  catch {db2 close}\n}')
    # WAL readers coexist with writers; preserve the actual 2000ms timeout
    # and original elapsed bounds by contending for its single writer slot.
    replace('        SELECT * FROM sqlite_master;', '        BEGIN IMMEDIATE;')
    replace('sqlite3_busy_timeout [sqlite3_connection_pointer db] 2000','db timeout 2000')
    source=source.replace('PRAGMA omit_readlock = 1;', '-- The removed no-op selector does not affect this ATTACH workload.')
    start=source.index('ifcapable utf16 {');end=source.index('do_test misc7-9',start)
    source=source[:start]+'# Null native database error-pointer ABI remains native-only.\n'+source[end:]
    source=source.replace('  do_eqp_test ', '  m19_misc7_plan ')
    replace('  expr {[file size test.db]>10240}', '''  db eval {PRAGMA wal_checkpoint(TRUNCATE)}
  if {[db eval {SELECT count(*),sum(length(a)),sum(length(b)),sum(length(c)) FROM abc}] ne {256 25600 25600 25600}} {error {Full pager cache fixture changed}}
  expr {[file size test.db]>10240}''')
    replace('PRAGMA default_cache_size = 10;', '-- The same connection already selects cache_size=10.')
    start=source.index('    do_test misc7-17.1 {');end=source.index('    # sqlite3_test_control_pending_page',start)
    source=source[:start]+'''    # Hot-journal chmod is outside WAL. Preserve every separable row mutation
    # and its old committed contents before the malformed-root probes.
    execsql {BEGIN;DELETE FROM t3 WHERE (oid%3)==0;ROLLBACK}
    if {[db eval {SELECT count(*) FROM t3}]!=32} {error {Original 32-row constraint fixture changed}}
    m19_emit storage-misc7-rollback {} 32
'''+source[end:]
    replace('      sqlite3 db test.db\n      catchsql {\n        SELECT count(*) FROM t3;\n      }', '''      set rc [catch {
        sqlite3 db test.db
        db eval {SELECT count(*) FROM t3}
      } message]
      list $rc $message''')
    start=source.index('do_test misc7-19.1');end=source.index('# Try to open a really long file name.',start)
    source=source[:start]+'# Native global allocator/status/recovery ABI has no managed instance equivalent.\n'+source[end:]
    start=source.index('do_test misc7-22.3');end=source.index('catch { db close }',start)
    source=source[:start]+'# Rollback-journal marker recovery remains in the unchanged native control.\n'+source[end:]
    # Native WAL also fails the first read when its sidecars cannot be created.
    # Include eager managed Open in that boundary, then run the original read
    # after restoring permissions. Never fabricate a connection after failure.
    start=source.index('  sqlite3 db tst/test.db\n');end=source.index('\n}\n',start)
    source=source[:start]+'''  do_test 23.2 {
    set rc [catch {
      sqlite3 db tst/test.db
      db eval {SELECT * FROM t1;}
    } message]
    set ::m19_misc7_readcode [m19_field $::m19_last_result {$.code}]
    if {[m19_storage_open_file_count]!=0} {error {Directory failure leaked an owner}}
    list $rc $message
  } {1 {attempt to write a readonly database}}
  do_test 23.3 {
    set rc [catch {
      sqlite3 db tst/test.db
      db eval {INSERT INTO t1 VALUES(3, 4);}
    } message]
    set ::m19_misc7_writecode [m19_field $::m19_last_result {$.code}]
    if {[m19_storage_open_file_count]!=0} {error {Directory failure leaked an owner}}
    list $rc $message
  } {1 {attempt to write a readonly database}}
  do_test 23.4 {
    list $::m19_misc7_readcode $::m19_misc7_writecode
  } {1544 1544}
  do_test 23.5 {
    file attributes tst -permissions rwxr-xr-x
    sqlite3 db tst/test.db
    set contents [db eval {SELECT * FROM t1;}]
    set integrity [db eval {PRAGMA integrity_check}]
    db close
    m19_native_sqlite3 __m19_misc_verify tst/test.db
    set native [__m19_misc_verify eval {SELECT * FROM t1;PRAGMA integrity_check}]
    __m19_misc_verify close
    if {$contents ne {1 2} || $integrity ne "ok" || $native ne {1 2 ok}} {error {Directory recovery changed the original contents}}
    m19_emit storage-misc7-directory {} [list $::m19_misc7_readcode $::m19_misc7_writecode $contents $integrity $native [m19_storage_open_file_count]]
    forcedelete tst
  } {}
'''+source[end:]
    # Keep eager Open plus SELECT under the same corruption catch boundary.
    replace('  sqlite3 db test.db\n\n  do_catchsql_test 24.$tn.2 {\n    SELECT * FROM t1\n  }', '''  do_test 24.$tn.2 {
    set rc [catch {
      sqlite3 db test.db
      db eval {SELECT * FROM t1}
    } message]
    list $rc $message
  }''')
    return source, ('Review the complete 596-line source and test9.c. Retain both complete legacy I/O bodies '
        '(echo xBestIndex and the 32-row UNIQUE failure transaction), all ordinary SQL, both duplicate 7.3 '
        'identities, 256 three-column 100-byte cache rows, directory/long-name errors, 2000ms busy timeout '
        'with original 1500..4000ms bounds, readonly writes/reads, directory permissions, reserved and all '
        'four 45/2^32-1/2^32/2^32+1 malformed roots. WAL writer contention replaces rollback reader blocking. '
        'A dedicated managed child exhausts real Darwin descriptors under a recorded 256-file budget, then '
        'releases one descriptor per original full SQL retry through terminal success, verifying canonical '
        'CANTOPEN or the documented stricter directory-sync IOERR with actual EMFILE, no leaked owners, '
        'full four-row recovery and native-compatible integrity. '
        'The unchanged native source uses the same explicit descriptor budget; descriptor counts are independent. '
        'The three native text plans become complete empty-table row checks with bounded actual scan/sort work. '
        'Only native pointer/global allocator ABI and hot rollback-journal assertions are excluded; their '
        'separable mutations and existing M19MixedApiTests ownership are preserved. Corruption catches include '
        'eager managed Open and original first SQL, never a fabricated connection. Missing WAL sidecars in '
        'a nonwritable directory reject reads as well as writes with native WAL READONLY_DIRECTORY; restore '
        'permissions and execute the original read plus independent native/managed integrity and zero owners.')


def descriptor_name(name):
    return re.fullmatch(r'misc7-6\.([12])\.([1-9][0-9]*)',name)


def native_descriptor_names(names, windows=False):
    selected=[]
    for group in (1,2):
        matches=[n for n in names if (m:=descriptor_name(n)) and int(m[1])==group]
        if windows:
            assert not matches, 'The original misc7 descriptor branch excludes Windows'
            continue
        assert matches==[f'misc7-6.{group}.{n}' for n in range(1,len(matches)+1)] and len(matches)>=2
        selected+=matches
    return selected


def evidence(rows, windows=False):
    proofs=[r for r in rows if r['kind']=='storage-descriptor-exhaustion']
    if windows:
        assert not proofs and not any(r['kind'] in ('storage-misc7-rollback','storage-misc7-directory') for r in rows)
        return 0
    assert [r['id'] for r in proofs]==['misc7-6.1','misc7-6.2']
    pids=set();count=0
    for proof in proofs:
        value=json.loads(proof['detail']);pids.add(value['pid'])
        assert value['pid']>0 and value['limit']==256 and 0<value['held']<256 and value['exhaustedError']==24
        assert value['openFiles']==0 and value['contents']==[1,2,3,2,3,4,3,2,3,4,3,4] and value['integrity']=='ok'
        attempts=value['attempts'];assert len(attempts)>1
        for i,attempt in enumerate(attempts,1):
            assert attempt['position']==i and attempt['released']==i-1 and attempt['openFiles']==0
            assert attempt['code']==0 if i==len(attempts) else attempt['code'] in (14,1290)
            assert attempt['nativeError']==(0 if i==len(attempts) else 24)
            assert attempt['stage'] in ('open','sql')
            assert attempt['message']==(None if i==len(attempts) else 'disk I/O error' if attempt['code']==1290 else 'unable to open database file')
        assertions=[r for r in rows if r['kind']=='assertion-end' and r['id'].startswith(proof['id']+'.')]
        assert [r['id']for r in assertions]==[proof['id']+'.'+str(i)for i in range(1,len(attempts)+1)]
        assert all(r['status']=='passed' and r['sequence']>proof['sequence']for r in assertions)
        sql=bytes.fromhex(value['sqlHex']).decode()
        expected=('BEGIN; INSERT INTO abc VALUES(1, 2, 3); INSERT INTO abc VALUES(2, 3, 4); INSERT INTO abc SELECT a+2, b, c FROM abc; COMMIT;'
                  if proof['id'].endswith('.1') else 'PRAGMA temp.cache_size = 1000;')
        assert ' '.join(sql.split())==expected
        count+=len(attempts)
    assert len(pids)==2
    assert [int(r['detail']) for r in rows if r['kind']=='storage-misc7-rollback']==[32]
    assert [r['detail'] for r in rows if r['kind']=='storage-misc7-directory']==['1544 1544 {1 2} ok {1 2 ok} 0']
    return count
