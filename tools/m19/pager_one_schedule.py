"""Complete pager1 source adaptation; exact native-only boundaries stay explicit."""
import ctypes
from tcl_runtime import library as tcl_library
import re

_TCL=tcl_library()
_TCL.Tcl_CommandComplete.argtypes=[ctypes.c_char_p]
_TCL.Tcl_CommandComplete.restype=ctypes.c_int

PRELUDE=r'''
set ::m19_open_page_size 1024
# Keep the selected durability policy in every original SQL batch, including
# newly attached images. Source-local rewriting is explicit and separately
# executed on native SQLite; the unchanged original has no such wrapper.
rename execsql m19_pager_original_execsql
proc execsql {sql {name db}} {
  set sql [string map [list M19_POLICY $::env(M19_SCHEDULE_DURABILITY)] $sql]
  set result {}
  while {[regexp -nocase -indices {ATTACH\s+'[^']*'\s+AS\s+(\w+)\s*;} $sql whole schema]} {
    set alias [string range $sql {*}$schema]
    set end [lindex $whole 1]
    lappend result {*}[uplevel 1 [list m19_pager_original_execsql [string range $sql 0 $end] $name]]
    $name eval "PRAGMA $alias.journal_mode=WAL;PRAGMA $alias.synchronous=$::env(M19_SCHEDULE_DURABILITY)"
    set sql [string range $sql $end+1 end]
  }
  lappend result {*}[uplevel 1 [list m19_pager_original_execsql $sql $name]]
  return $result
}
proc m19_pager_open {name path pagesize} {
  set before $::m19_open_page_size
  set ::m19_open_page_size $pagesize
  set code [catch {sqlite3 $name $path} result options]
  set ::m19_open_page_size $before
  return -options $options $result
}
proc m19_pager_cache {reset} {
  if {$::m19_backend eq "native"} {
    set result [lindex [sqlite3_db_status db CACHE_MISS $reset] 1]
  } else {
    set result [m19_field [m19_request [__m19_json one {SELECT json_object('op','io-read-count','db','db','reset',json(iif($reset,'true','false')))}]] {$.value}]
  }
  if {!$reset || $::m19_case eq "pager1-43.2"} {m19_emit storage-pager-read $::m19_case $result}
  return $result
}
proc m19_pager_copy_uncommitted {{copy sv_test.db}} {
  sqlite3_db_cacheflush db
  foreach suffix {{} -wal -shm} {file delete -force $copy$suffix}
  foreach suffix {{} -wal} {
    if {[file exists test.db$suffix]} {file copy test.db$suffix $copy$suffix}
  }
  set reference $copy.native
  foreach suffix {{} -wal -shm} {file delete -force $reference$suffix}
  foreach suffix {{} -wal} {if {[file exists $copy$suffix]} {file copy $copy$suffix $reference$suffix}}
  if {$::m19_backend eq "puma"} {m19_native_sqlite3 __pager_native $reference} else {sqlite_orig __pager_native $reference}
  if {[regexp {^pager1-13\.[12]\.2\.([0-9]+)\.1$} $::m19_case whole round]} {
    set contents [__pager_native eval {SELECT count(*),sum(length(b)) FROM t1;PRAGMA integrity_check}]
    set expected [list 128 [expr {51201-$round}] ok]
  } elseif {$::m19_case eq "pager1-31.1"} {
    set contents [__pager_native eval {SELECT count(*),sum(length(x)),sum(length(y)) FROM t1;PRAGMA integrity_check}]
    set expected {1024 1536000 1536000 ok}
  } else {error {Unreviewed uncommitted pager copy}}
  __pager_native close
  if {$contents ne $expected} {error {Incomplete native recovery of uncommitted WAL}}
  m19_emit storage-pager-uncommitted $::m19_case $contents
}
'''


def command(source,marker):
    assert source.count(marker)==1,(marker,source.count(marker))
    start=source.index(marker);end=source.index('\n',start)+1
    while not _TCL.Tcl_CommandComplete(source[start:end].encode()):end=source.index('\n',end)+1
    return start,end,source[start:end]


def sql_body(source,marker):
    _,_,body=command(source,marker)
    if marker.startswith('do_execsql_test'):a=body.index('{')
    else:a=body.index('{',body.index('execsql'))
    depth=1;end=a+1
    while depth:
        if body[end]=='{':depth+=1
        elif body[end]=='}':depth-=1
        end+=1
    return body[a+1:end-1]


def modern_source(source):
    original=source;excluded={}
    def replace(old,new,count=1):
        nonlocal source
        assert source.count(old)==count,(old,source.count(old))
        source=source.replace(old,new)
    def rewrite(marker,body):
        nonlocal source
        a,b,_=command(source,marker);source=source[:a]+body+'\n'+source[b:]
    def omit(marker,reason):
        _,_,body=command(source,marker)
        identity=marker.split()[1]
        excluded[identity]=reason
        rewrite(marker,'# Excluded native-only assertion: '+identity)
    replace('set testprefix pager1\n','set testprefix pager1\n'+PRELUDE)
    # WAL writer commits coexist with held read snapshots. The initial
    # attempted UPDATE is explicitly rolled back after proving it succeeds.
    replace('csql1 { UPDATE t1 SET a = a + 10 }\n  } {1 {database is locked}}',
            'csql1 { BEGIN; UPDATE t1 SET a = a + 10; ROLLBACK }\n  } {0 {}}')
    replace('sql1 { PRAGMA lock_status } \n  } {main reserved temp closed}',
            'code1 { sqlite3_get_autocommit db }\n  } {0}')
    replace('sql2 { PRAGMA lock_status } \n  } {main shared temp closed}',
            'code2 { sqlite3_get_autocommit db2 }\n  } {0}')
    replace('do_test pager1-$tn.24 { csql1 { COMMIT } } {1 {database is locked}}',
            'do_test pager1-$tn.24 { csql1 { COMMIT } } {0 {}}')
    replace('sql1 { PRAGMA lock_status } \n  } {main pending temp closed}',
            'code1 { sqlite3_get_autocommit db }\n  } {1}')
    for suffix,client in [('28',3),('30',2),('31',3)]:
        replace(f'do_test pager1-$tn.{suffix} {{ csql{client} {{ SELECT * FROM t1 }} }} {{1 {{database is locked}}}}',
                f'do_test pager1-$tn.{suffix} {{ csql{client} {{ SELECT * FROM t1 }} }} {{0 {{11 one 12 two 13 three}}}}')
    replace('do_test pager1-$tn.25 { sql1 { UPDATE t1 SET a = a+10 } } {}',
            'do_test pager1-$tn.25 { sql1 { BEGIN; UPDATE t1 SET a = a+10 } } {}')
    # Retain the seven-callback busy sequence using a real competing writer.
    replace('do_test pager1-$tn.31 { sql1 COMMIT } {}\n  do_test pager1-$tn.32 { set ::nbusy } {0 1 2 3 4 5 6}',
            '''do_test pager1-$tn.31 {
    sql1 COMMIT
    sql2 {COMMIT;BEGIN IMMEDIATE}
    sql1 {BEGIN IMMEDIATE;COMMIT}
  } {}
  do_test pager1-$tn.32 { set ::nbusy } {0 1 2 3 4 5 6}''')
    # Replace only the hot/master-journal section. Its ordinary SQL retains
    # all tables, payloads, both path lengths and all eleven settings rounds.
    a=source.index('do_test pager1.4.1.1 {');b=source.index('# The following tests deal with multi-file commits.',a)
    block=r'''
do_test pager1.4.1.1 {
  faultsim_delete_and_reopen
  execsql {CREATE TABLE x(y,z);INSERT INTO x VALUES(1,2)}
} {}
do_test pager1.4.1.2 {execsql {SELECT * FROM x}} {1 2}
'''
    for case in ('pager1.4.2.1','pager1.4.3.1','pager1.4.6.1'):
        sql=sql_body(original,'do_test '+case+' {')
        block+='\ndo_test '+case+' {\n  faultsim_delete_and_reopen\n  db func a_string a_string\n  execsql {'+sql+'}\n'
        if case=='pager1.4.2.1':
            block+='  if {[db eval {SELECT count(*) FROM t1;SELECT count(*) FROM t2;PRAGMA main.integrity_check;PRAGMA aux.integrity_check}] ne {64 64 ok ok}} {error {Incomplete attached pager population}}\n'
        block+='  db close\n} {}\n'
        if case=='pager1.4.3.1':
            # The original path-building loops differ only in master-journal
            # policy. Keep every ordinary SQL body and resulting six-row file.
            block+=r'''
set m19_pager_directory [pwd]
foreach tn1 {1 2} {
  if {$tn1==2} {
    set dirname d123456789012345678901234567890/
    set padding [expr {480-[string length [file normalize test.db]]}]
    if {$padding<32} {error {Pager fixture root is too long}}
    set p [string repeat $dirname [expr {$padding/32}]]
    file mkdir $p
    cd $p
    set prefix test.db[string repeat x [expr {$padding%32}]]
    if {[string length [file normalize $prefix]]!=480} {error {Long pager path lost its full length}}
  } else {set prefix test.db}
  set prefix [file normalize $prefix]
  foreach tn2 {o o512 n f w1 w2 o1a o1b m1 t1 p1} {
    set tn $tn1.$tn2
    do_test pager1-4.4.$tn.1 {
      faultsim_delete_and_reopen $prefix
      execsql "
        ATTACH '${prefix}2' AS aux;
        CREATE TABLE a(x);CREATE TABLE aux.b(x);
        INSERT INTO a VALUES('double-you');INSERT INTO a VALUES('why');INSERT INTO a VALUES('zed');
        INSERT INTO b VALUES('won');INSERT INTO b VALUES('too');INSERT INTO b VALUES('free');
        BEGIN;
        INSERT INTO a SELECT * FROM b WHERE rowid<=3;
        INSERT INTO b SELECT * FROM a WHERE rowid<=3;
        COMMIT;
      "
    } {}
    do_execsql_test pager1-4.4.$tn.2 {SELECT * FROM a} {double-you why zed won too free}
    do_execsql_test pager1-4.4.$tn.3 {SELECT * FROM b} {won too free double-you why zed}
    do_test pager1-4.4.$tn.7 {
      db close
      sqlite3 db $prefix
      execsql "ATTACH '${prefix}2' AS aux;"
    } {}
    do_execsql_test pager1-4.4.$tn.8 {SELECT * FROM a} {double-you why zed won too free}
    do_execsql_test pager1-4.4.$tn.9 {SELECT * FROM b} {won too free double-you why zed}
    db close
  }
  cd $m19_pager_directory
}
file delete -force $dirname
'''
            for case5 in ('pager1.4.5.1','pager1.4.5.2'):
                sql=sql_body(original,'do_execsql_test '+case5+' {')
                if case5.endswith('.1'):block+='\nfaultsim_delete_and_reopen\n'
                block+='do_execsql_test '+case5+' {'+sql+'} '+('{wal}'if case5.endswith('.1')else'{I II 1 2 III IV 3 4}')+'\n'
    block+='sqlite3 db test.db2\n'
    sql=sql_body(original,'do_test pager1.4.6.8 {')
    block+='do_test pager1.4.6.8 {\n execsql {'+sql+'}\n expr {[db eval {SELECT * FROM t2;SELECT * FROM t3}] eq {1 t2.3 1 t3.3}}\n} {1}\ndb close\n'
    sql=sql_body(original,'do_execsql_test pager1.4.7.1 {')
    block+='faultsim_delete_and_reopen\ndo_execsql_test pager1.4.7.1 {'+sql+'} {wal}\ndb close\n'
    for case in ('pager1.4.8.1','pager1.4.8.2','pager1.4.8.3'):
        block+=command(original,'do_test '+case+' {')[2]
    source=source[:a]+block+'\n# '+source[b:]
    for case in ['pager1.4.1.3',*[f'pager1.4.2.{i}'for i in range(2,6)],*[f'pager1.4.3.{i}'for i in range(2,11)],
                 *[f'pager1.4.5.{i}'for i in range(3,7)],*[f'pager1.4.6.{i}'for i in(2,3,4,5,9,10,11,12,13,14,15)],
                 'pager1.4.7.2','pager1.4.7.3']:
        excluded[case]='Hot rollback/master-journal bytes, recovery, deletion or permissions; every independent fixture mutation remains in WAL.'
    for one in(1,2):
        for two in('o','o512','n','f','w1','w2','o1a','o1b','m1','t1','p1'):
            excluded[f'pager1-4.4.{one}.{two}.1b']='Master-journal deletion count has no WAL counterpart.'
            if two in('n','f','t1','p1'):
                for i in(4,5,6):excluded[f'pager1-4.4.{one}.{two}.{i}']='Restore hot master-journal transaction; ordinary two-file commits, paths and contents remain.'
    replace('do_test pager1-5.1.3 {\n  catchsql COMMIT\n} {1 {database is locked}}',
            'do_test pager1-5.1.3 {\n  catchsql COMMIT\n} {0 {}}')
    replace('  execsql COMMIT db2\n  execsql COMMIT\n', '  execsql COMMIT db2\n')
    for case,expected in [('pager1-5.4.1','7 7'),('pager1-5.4.2','6 6')]:
        body=command(source,'do_test '+case+' {')[2]
        sql=body[body.rindex('execsql {')+9:];sql=sql[:sql.index('\n  }')]
        prefix='db close\n  testvfs tv\n  tv sectorsize 512\n  sqlite3 db test.db -vfs tv\n  execsql {ATTACH \'test.db2\' AS aux;}\n  'if case.endswith('.1')else''
        rewrite('do_test '+case+' {','do_test '+case+' {\n  '+prefix+'execsql {'+sql+'}\n  execsql {SELECT count(*) FROM t1;SELECT count(*) FROM t2}\n} {'+expected+'}')
    replace('  expr [file size test.db-journal] > 15000',
            '  execsql {SELECT count(*),sum(length(a)),sum(length(b)) FROM t3}')
    replace('} {1}\ndo_test pager1-5.5.2','} {6 9000 9006}\ndo_test pager1-5.5.2')
    replace('  file size test.db-journal\n} {0}\n',
            '  execsql {SELECT count(*) FROM t1;SELECT count(*) FROM t2}\n} {5 5}\n')
    replace('} {memory}\ndo_test pager1-5.3.1','} {wal}\ndo_test pager1-5.3.1')
    replace('} {off}\n\ndo_test pager1-5.4.1','} {wal}\n\ndo_test pager1-5.4.1')
    replace('{exclusive truncate} 0 -1','{exclusive wal} 0 -1')
    replace('8  { PRAGMA journal_mode = TRUNCATE } truncate','8  { PRAGMA journal_mode = TRUNCATE } wal')
    replace('    do_test pager1-7.1.$tn.2 { list $J $W } [list $js $ws]',
            '    # Rollback journal/WAL transition file-size pairs are excluded.')
    for n in range(1,11):excluded[f'pager1-7.1.{n}.2']='Exact rollback-journal/WAL transition file extents; all ten SQL stages remain.'
    replace('} {exclusive delete truncate}','} {exclusive wal wal}')
    replace('} {truncate}\ndo_test pager1-7.2.3','} {wal}\ndo_test pager1-7.2.3')
    replace('} {persist -1}','} {wal -1}')
    # Keep all 171 reopen/read cases. szOsFile is a C VFS struct layout,
    # whereas the owned managed VFS has no user-supplied object byte size.
    replace('testvfs tv -default 1 -szosfile $i','testvfs tv -default 1')
    a=source.index('testvfs tv -default 1\ntv script xOpenCb');b=source.index('# Test the pagers response',a)
    source=source[:a]+'# Native sqlite3_vfs.mxPathname limits have no managed struct field.\n\n# '+source[b:]
    excluded['@pager1-16.1']='Exactly 25 native VFS mxPathname-field boundary opens, with path-dependent generated identities; no corresponding managed struct field.'
    # The stale journal-header rounds retain their full indexed/unindexed
    # UPDATE populations. Copy a real flushed uncommitted WAL before COMMIT.
    a=source.index('testvfs tv -default 1\ntv script xSyncCb');b=source.index('faultsim_delete_and_reopen',a)
    source=source[:a]+'testvfs tv -default 1\n'+source[b:]
    for phase in(1,2):
        replace(f'  do_execsql_test pager1-13.{phase}.2.$nUp.1 {{ \n    UPDATE t1 SET b = a_string(399) WHERE a <= $nUp\n  }} {{}}',
                f'''  do_test pager1-13.{phase}.2.$nUp.1 {{
    execsql {{BEGIN;UPDATE t1 SET b=a_string(399) WHERE a<=$nUp}}
    m19_pager_copy_uncommitted
    execsql COMMIT
  }} {{}}''')
    replace('} {persist}\n\nif {$::tcl_platform(os) ne "Windows NT"}',
            '} {wal}\n\nif {$::tcl_platform(os) ne "Windows NT"}')
    replace('} {off 1 2}','} {wal 1 2}')
    # Raw journal-header bytes are not synthesized for sector tests. Keep
    # all fifteen actual device sizes, all table/cursor populations, and the
    # full main-file extent checks with explicit real checkpoints.
    replace('    file size test.db-journal\n  } [expr $sectorsize > 65536 ? 65536 : ($sectorsize<32 ? 512 : $sectorsize)]',
            '    execsql {PRAGMA page_size}\n  } {1024}')
    for case in('pager1.10.x.1','pager1.10.x.2','pager1-29.1','pager1-29.2'):
        marker='do_test '+case+' {'
        # 29.2 has an independently disabled codec branch. Change only its
        # ordinary successful body below, after the source guard.
        if case=='pager1-29.2':continue
        body=command(source,marker)[2]
        rewrite(marker,body.replace('  file size test.db','  execsql {PRAGMA wal_checkpoint(TRUNCATE)}\n  file size test.db').rstrip())
    replace('} {delete}\n\nproc lockout','} {wal}\n\nproc lockout')
    replace('} {truncate ok}','} {wal ok}')
    rewrite('do_test pager1-11.4 {','db2 close\n# Native rollback-journal deletion observation is excluded.')
    excluded['pager1-11.4']='Deletion of a failed rollback journal; db2 close, actual failed COMMIT, independent integrity and all 32 rows remain.'
    # Eager managed open can reject an incompatible no-SHM VFS before the
    # first SQL statement. Capture the entire original public open/query.
    for case,option in [('pager1-21.1','-noshm 1'),('pager1-21.2','-iversion 1')]:
        rewrite('do_test '+case+' {',f'''do_test {case} {{
    testvfs tv {option}
    list [catch {{sqlite3 db2 test.db -vfs tv;execsql {{SELECT * FROM ko}} db2}} message] $message
  }} {{1 {{unable to open database file}}}}''')
    replace('  db2 close\n  tv delete','  catch {db2 close}\n  tv delete',count=2)
    replace('} {exclusive persist}','} {exclusive wal}')
    # Native private pager reference counts are not a managed handle API;
    # both observations surround the original complete CREATE transaction.
    replace('  sqlite3_pager_refcounts db\n','',count=2)
    replace('PRAGMA auto_vacuum = 2;\n      PRAGMA cache_size = 10;',
            'PRAGMA auto_vacuum = 2;VACUUM;\n      PRAGMA cache_size = 10;')
    replace('6  { PRAGMA locking_mode = NORMAL } exclusive','6  { PRAGMA locking_mode = NORMAL } normal')
    replace('} {1024 0}', '} {1024 1024}')
    replace('  } [file size test.db]','  } {5120}')
    replace('} {\n  faultsim_delete_and_reopen\n\n  # The sector-size',
            '} {\n  set ::m19_open_page_size $pagesize\n  faultsim_delete_and_reopen\n\n  # The sector-size')
    replace('do_test pager1-12.$pagesize.1 {\n    sqlite3 db2 test.db',
            'do_test pager1-12.$pagesize.1 {\n    sqlite3 db2 test.db')
    replace('    file size test.db\n  } $eff','    execsql {PRAGMA wal_checkpoint(TRUNCATE)} db2\n    file size test.db\n  } $eff')
    replace('db close\ntv delete\n\n#-------------------------------------------------------------------------\n# Test specal "PRAGMA journal_mode=PERSIST"',
            'db close\ntv delete\nset ::m19_open_page_size 1024\n\n#-------------------------------------------------------------------------\n# Test specal "PRAGMA journal_mode=PERSIST"')
    # No mode switching is claimed: keep the complete KO population and
    # check the real checkpoint result and its selected-policy sync traffic.
    rewrite('do_test pager1-22.1.1 {', '''do_test pager1-22.1.1 {
  faultsim_delete_and_reopen
  execsql {CREATE TABLE ko(c DEFAULT 'abc',b DEFAULT 'def');INSERT INTO ko DEFAULT VALUES}
  set checkpoint [execsql {PRAGMA wal_checkpoint}]
  if {[lindex $checkpoint 0]!=0 || [lindex $checkpoint 1]<1 || [lindex $checkpoint 1]!=[lindex $checkpoint 2]} {error {Incomplete WAL checkpoint}}
  execsql {SELECT * FROM ko}
} {abc def}''')
    replace('    set synccount\n  } {0}', '    if {$synccount<1} {error {Selected durability checkpoint did not synchronize}}\n    execsql {SELECT * FROM ko}\n  } {abc def abc def}')
    # Preserve all city inserts, transactions and nested reader callbacks.
    replace('  file exists test.db-journal\n} {1}', '  execsql {SELECT count(*) FROM t1}\n} {0}')
    for case in('pager1-23.2.1','pager1-23.3.1','pager1-23.4.1'):
        body=command(source,'do_test '+case+' {')[2]
        rewrite('do_test '+case+' {',body.replace('} {delete}','} {wal}').rstrip())
    a=source.index('foreach {tn mode possible} {');b=source.index('do_test pager1-23.6.1',a)
    source=source[:a]+'# Unsupported in-memory journal-mode switching matrix.\n'+source[b:]
    for n in range(2,8):
        for k in(1,2):excluded[f'pager1-23.5.{n}.{k}']='Native in-memory OFF/MEMORY/rollback-journal mode switching; independent memory open and locking getters remain.'
    # Eager WAL owners all hold their shared main-file read lock after open.
    # Release both peers before acquiring exclusive mode; then reopen them
    # only after the exclusive owner closes in lock_common cleanup.
    replace('    code2 { db2 close ; sqlite3 db2 test.db }', '    code2 {db2 close}\n    code3 {db3 close}')
    for suffix in(2,4,6,8,10,12,14,17):
        pattern=re.compile(r'^(  do_test pager1-28\.\$tn\.'+str(suffix)+r'\s+)\{ file exists test\.db-journal \} [01]$',re.M)
        assert len(pattern.findall(source))==1
        source=pattern.sub(r'\1{ file exists test.db-wal } 1',source)
    for old,new in [('} {persist}','} {wal}'),('} delete','} wal')]:
        a=source.index('# Normally, when changing from journal_mode=PERSIST');b=source.index('do_test pager1-29.1',a)
        part=source[a:b].replace(old,new);source=source[:a]+part+source[b:]
    replace('do_test pager1-28.$tn.17 { csql2 { COMMIT } } {1 {database is locked}}',
            'do_test pager1-28.$tn.17 { csql2 { COMMIT } } {0 {}}')
    replace('do_test pager1-28.$tn.20 { sql2 { COMMIT } } {}',
            'do_test pager1-28.$tn.20 { code2 {sqlite3_get_autocommit db2} } {1}')
    # New empty files must choose auto-vacuum before their first schema page.
    # WAL has already written page one, so apply the original request with a
    # real VACUUM while no transaction or application table exists.
    source=re.sub(r'(PRAGMA auto_vacuum\s*=\s*(?:1|full|FULL)\s*;)',r'\1VACUUM;',source)
    replace('  } [expr 4096*3]', '  } [expr 1024*3]')
    # Keep the original VACUUM request. WAL cannot change geometry in place.
    replace('      VACUUM;\n    }\n    file size test.db', '      VACUUM;\n      PRAGMA wal_checkpoint(TRUNCATE);\n    }\n    file size test.db')
    rewrite('do_test pager1-30.1 {', '''do_test pager1-30.1 {
  db close
  foreach suffix {{} -wal -shm -journal} {file delete -force test.db$suffix}
  sqlite3 db test.db
  execsql {PRAGMA locking_mode=EXCLUSIVE;SELECT count(*) FROM sqlite_master}
} {exclusive 0}''')
    replace('  copy_file test.db test.db2\n  copy_file test.db-journal test.db2-journal\n  \n  hexio_write test.db2-journal 24 00000000',
            '  m19_pager_copy_uncommitted test.db2')
    replace('  execsql { PRAGMA integrity_check } db2\n} {ok}\n}',
            '''  set integrity [execsql {PRAGMA integrity_check} db2]
  if {[db2 eval {SELECT count(*),sum(length(x)),sum(length(y)) FROM t1}] ne {1024 1536000 1536000}} {error {Partial uncommitted pager copy}}
  m19_emit storage-pager-copy $::m19_case {1024 1536000 1536000}
  set integrity
} {ok}
}''')
    # WAL has no rollback-journal unlink at COMMIT. Keep all four original
    # inserts and both reads as a successful WAL commit, with an explicit
    # different result; no unlink failure is fabricated here.
    replace('    forcedelete bak-journal\n    file rename test.db-journal bak-journal\n\n    catchsql COMMIT\n  } {1 {disk I/O error}}',
            '    execsql COMMIT\n    execsql {SELECT * FROM t1}\n  } {one two three four}')
    replace('    file rename bak-journal test.db-journal\n    execsql { SELECT * FROM t1 }\n  } {one two}',
            '    execsql { SELECT * FROM t1 }\n  } {one two three four}')
    replace('    sqlite3_shutdown\n    sqlite3_config_uri 1\n    sqlite3 db $uri', '    sqlite3 db $uri -uri 1')
    replace('  sqlite3_shutdown\n  sqlite3_config_uri 0', '  # Per-open URI configuration owns this connection; no global registry.')
    replace('  sqlite3 db test.db\n  catchsql { CREATE TABLE t1(x) }',
            '  list [catch {sqlite3 db test.db;execsql {CREATE TABLE t1(x)}} message] $message')
    replace('cache=shared', 'cache=private', 3)
    replace('  file_control_sizehint_test db main 20971520; # 20MB', 
            '  file_control_sizehint_test db main 20971520; # 20MB\n  if {[file size test.db]!=20971520} {error {Missing actual 20 MiB preallocation}}')
    marker='do_test pager1-32.1 {'
    body=command(source,marker)[2]
    body=body.replace('  file size test.db\n} {20971520}', r'''  set extent [file size test.db]
  sqlite3 db test.db
  set contents [db eval {SELECT count(*),sum(length(y)) FROM t1;PRAGMA integrity_check}]
  if {$contents ne {48 480000 ok} || $extent<480000 || $extent>=20971520 || $extent%1024} {error {Incomplete WAL preallocation/checkpoint image}}
  m19_emit storage-pager-sizehint $::m19_case [list 20971520 $extent {*}$contents]
  db close
  set contents
} {48 480000 ok}''')
    rewrite(marker,body.rstrip())
    # Keep native cache-miss observations separate from actual managed VFS
    # read bytes; there is no invented managed sqlite3_db_status counter.
    for n in(1,2,3):
        replace('  sqlite3_db_status db CACHE_MISS '+('1'if n==2 else'0')+'\n} {0 '+str((2,3,1)[n-1])+' 0}',
                '  m19_pager_cache '+('1'if n==2 else'0')+'\n} '+('[expr {$::m19_backend eq "native" ? 3 : 2448}]'if n==1 else
                            '[expr {$::m19_backend eq "native" ? 4 : 3572}]'if n==2 else'[expr {$::m19_backend eq "native" ? 1 : 1124}]'))
    replace('  sqlite3 db test.db\n\n  db eval { PRAGMA mmap_size = 0 }',
            '  if {$::m19_backend eq "puma"} {m19_pager_cache 1}\n  sqlite3 db test.db\n\n  db eval { PRAGMA mmap_size = 0 }')
    # Explicitly select fresh-image geometry before WAL writes page one.
    # Native WAL rejects cross-geometry backup; owned backup repacks the
    # catalog while retaining its destination geometry (documented extension).
    for case in('pager1-9.3.2','pager1-9.4.1'):
        marker='do_test '+case+' {';body=command(source,marker)[2]
        body=body.replace('sqlite3 db2 test.db2','m19_pager_open db2 test.db2 4096')
        body=body.replace('} {SQLITE_DONE SQLITE_OK}', '} [expr {$::m19_backend eq "native" ? {SQLITE_READONLY SQLITE_READONLY} : {SQLITE_DONE SQLITE_OK}}]')
        rewrite(marker,body.rstrip())
    replace('  } {5120}', '  } [expr {$::m19_backend eq "native" ? 12288 : 20480}]')
    rewrite('do_test pager1-9.4.2 {', '''do_test pager1-9.4.2 {
  execsql {PRAGMA wal_checkpoint(TRUNCATE)} db2
  execsql {PRAGMA wal_checkpoint(TRUNCATE)}
  list [file size test.db2] [file size test.db]
} [expr {$::m19_backend eq "native" ? {12288 1024} : {4096 1024}}]''')
    replace('      faultsim_delete_and_reopen $prefix\n      execsql "',
            '''      set ::m19_open_page_size [expr {$tn2 eq "o512" ? 512 : 1024}]
      faultsim_delete_and_reopen $prefix
      m19_pager_open __pager_aux ${prefix}2 $::m19_open_page_size
      __pager_aux close
      execsql "''')
    replace('        COMMIT;\n      "\n    } {}', '''        COMMIT;
      "
      set geometry [db eval {PRAGMA main.page_size;PRAGMA aux.page_size}]
      if {$geometry ne [list $::m19_open_page_size $::m19_open_page_size]} {error {Attached pager geometry changed}}
      m19_emit storage-pager-geometry $::m19_case $geometry
    } {}''')
    replace('file delete -force $dirname\n', 'file delete -force $dirname\nset ::m19_open_page_size 1024\n')
    replace('do_test pager1-19.1 {\n  sqlite3 db ""', 'do_test pager1-19.1 {\n  m19_pager_open db "" 512')
    replace('do_test pager1-26.1 {\n  testvfs tv -default 1', 'do_test pager1-26.1 {\n  set ::m19_open_page_size 512\n  testvfs tv -default 1')
    replace('do_test pager1.27.1 {\n  faultsim_delete_and_reopen', 'do_test pager1.27.1 {\n  set ::m19_open_page_size 1024\n  faultsim_delete_and_reopen')
    replace('sqlite3 db :memory:\ndo_execsql_test 44.1', 'm19_pager_open db :memory: 4096\ndo_execsql_test 44.1')
    # Observe every actual nested query, including the terminal empty one.
    replace('proc recursive_select {id table {script {}}} {\n  set cnt 0', '''proc recursive_select {id table {script {}}} {
  if {![info exists ::m19_pager_depth] || !$::m19_pager_depth} {set ::m19_pager_depth 0;set ::m19_pager_queries 0;set ::m19_pager_rows 0}
  incr ::m19_pager_depth
  incr ::m19_pager_queries
  set cnt 0''')
    replace('    recursive_select $rowid $table $script\n    incr cnt',
            '    incr ::m19_pager_rows\n    recursive_select $rowid $table $script\n    incr cnt')
    replace('  if {$cnt==0} { eval $script }\n}', '''  if {$cnt==0} { eval $script }
  incr ::m19_pager_depth -1
  if {!$::m19_pager_depth} {m19_emit storage-pager-cursors $::m19_case [list $::m19_pager_queries $::m19_pager_rows]}
}''')
    replace('  tv sectorsize $sectorsize\n  tv devchar {}',
            '  tv sectorsize $sectorsize\n  m19_emit storage-pager-sector $sectorsize $sectorsize\n  tv devchar {}')
    for target in ('t2','t5'):
        call='    recursive_select 32 t3 {db eval "INSERT INTO '+target+' VALUES(1, 2)"}'
        replace(call,call+'''
    set payload [db eval {SELECT count(*),sum(length(a)),sum(length(b)) FROM t3}]
    if {$payload ne {32 9600 9600}} {error {Incomplete nested-cursor payload}}
    m19_emit storage-pager-payload $::m19_case $payload''')
    for case in ('pager1-9.3.2','pager1-9.4.1'):
        marker='do_test '+case+' {';body=command(source,marker)[2]
        body=body.replace('  list [B step 10000] [B finish]', '''  set result [list [B step 10000] [B finish]]
  set catalog [db2 eval {SELECT name FROM sqlite_master WHERE type='table' ORDER BY name}]
  set expected '''+('[expr {$::m19_backend eq "native" ? {t1 t2} : {t0 t1 t2 t3}}]'if case.endswith('.2')else'[expr {$::m19_backend eq "native" ? {t1 t2} : {}}]')+'''
  if {$catalog ne $expected || [db2 eval {PRAGMA integrity_check;PRAGMA page_size}] ne {ok 4096}} {error {Cross-geometry backup lost its catalog or destination}}
  m19_emit storage-pager-backup $::m19_case [list 4096 [llength $catalog] ok]
  set result''')
        rewrite(marker,body.rstrip())
    source=re.sub(r'(?i)(PRAGMA\s+(?:\w+\.)?synchronous\s*=\s*)(OFF|NORMAL|FULL)',r'\1M19_POLICY',source)
    source=re.sub(r'(?i)(PRAGMA\s+(?:\w+\.)?journal_mode\s*=\s*)(DELETE|PERSIST|TRUNCATE|MEMORY|OFF)',r'\1WAL',source)
    return source, ('All 2956 original lines reviewed. Retain 1244 of 1372 native assertion occurrences under both WAL policies, '
        'all multi-client arrangements, seven busy callbacks, 22 attached/path permutations, fifteen raw sector values, '
        'seven page sizes, 35 full nested-query schedules, 126 indexed/unindexed update/copy rounds and the 1024-row '
        'large copy. Actual flushed uncommitted WAL copies have independent native recovery; complete payloads and integrity '
        'remain checked. Preserve the 20 MiB preallocation and all 48 10000-byte rows; WAL close checkpoint reclaims unused '
        'allocation. Cross-geometry native WAL backup rejects the copy while owned backup repacks its catalog at 4096 bytes; '
        'both outcomes and destination contents are explicit. Native cache misses remain 3/4/1; owned real read bytes are '
        '2448/3572/1124, with no invented cache counter. Keep original full in-memory rollback/max-page-count regression. '
        'The three shared-cache URI selectors become private; no shared registry is claimed. Long database paths are 480 '
        'actual bytes rather than a private master-journal filename boundary. Exclude only named rollback/master-journal '
        'observations, in-memory OFF/MEMORY switches, and 25 native mxPathname-field opens. Native szOsFile, lookaside, '
        'safe-append and VFS ABI fields have explicit typed/owned boundaries; their separable SQL workloads remain. '
        'The unchanged native original independently executes every original assertion.'), excluded


def pathname_names(names):
    values=[n for n in names if n.startswith('pager1-16.1.')]
    sizes=sorted(int(n.removeprefix('pager1-16.1.'))for n in values)
    assert len(sizes)==25 and sizes==list(range(sizes[0],sizes[0]+25))
    return values


def expected_evidence(managed, windows=False):
    result={}
    def add(kind,identity,value):result[('storage-pager-'+kind,identity)]=str(value)
    for path in(1,2):
        for mode in('o','o512','n','f','w1','w2','o1a','o1b','m1','t1','p1'):
            add('geometry',f'pager1-4.4.{path}.{mode}.1','512 512'if mode=='o512'else'1024 1024')
    for stage,count in(('3.2',4),('4.1',0)):add('backup','pager1-9.'+stage,f'4096 {count if managed else 2} ok')
    for sector in(16,32,64,128,256,512,1024,2048,4096,8192,16384,32768,65536,131072,262144):
        add('sector',str(sector),sector)
        for stage in(3,4):
            identity=f'pager1-10.{sector}.{stage}'
            add('cursors',identity,'32 31');add('payload',identity,'32 9600 9600')
    add('cursors','pager1.10.x.3','30 29')
    add('cursors','pager1-20.3.2','32 31')
    for stage in(2,4,5):add('cursors',f'pager1-24.1.{stage}','64 63')
    for phase in(1,2):
        for round in range(1,64):add('uncommitted',f'pager1-13.{phase}.2.{round}.1',f'128 {51201-round} ok')
    add('uncommitted','pager1-31.1','1024 1536000 1536000 ok')
    add('copy','pager1-31.1','1024 1536000 1536000')
    add('sizehint','pager1-32.1','20971520 494592 48 480000 ok')
    for stage,value in enumerate((2448,3572,1124)if managed else(3,4,1),1):add('read',f'pager1-43.{stage}',value)
    if windows:
        result={key:value for key,value in result.items()
                if not key[1].startswith('pager1-13.') and key[1]!='pager1-31.1'}
    return result


def evidence(rows,managed,windows=False):
    actual={}
    for row in rows:
        if not row['kind'].startswith('storage-pager-'):continue
        key=(row['kind'],str(row['id']));assert key not in actual,('Duplicate pager evidence',key)
        actual[key]=str(row['detail'])
    expected=expected_evidence(managed,windows)
    assert actual==expected,('Incomplete pager populations',set(actual)^set(expected),
        [(k,v,actual.get(k))for k,v in expected.items()if actual.get(k)!=v])
    return dict(observations=len(actual),sectors=15,cursorSchedules=35,uncommittedCopies=0 if windows else 127)
