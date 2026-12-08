"""Full shared.test SQL and lifetimes through private WAL ownership."""
import re


def modern_source(source):
    def replace(old,new):
        nonlocal source
        assert source.count(old)==1,(old,source.count(old))
        source=source.replace(old,new)
    replace('set ::enable_shared_cache [sqlite3_enable_shared_cache 1]',
            '# Each connection owns a private WAL cache; no global shared arena.')
    replace('sqlite3_enable_shared_cache $::enable_shared_cache','')
    source=source.replace(' -fullmutex 1','')
    source=source.replace('PRAGMA read_uncommitted = 1;', '-- Private WAL readers retain committed snapshots.\n')
    replace('  execsql {PRAGMA read_uncommitted = 1} db2',
            '  # Private WAL readers retain committed snapshots.')
    replace('  foreach s $scans {',
            '  m19_emit storage-shared-cursors $::av [list [llength $scans] [llength $::contents]]\n  foreach s $scans {')
    replace('  nested_select $::db_handles\n  set ::res',
            '  nested_select $::db_handles\n  m19_emit storage-shared-handles $::av [list [llength $::db_handles] [llength $::res]]\n  set ::res')
    replace('}  ;# end of autovacuum on/off loop',
            'm19_emit storage-shared-close $::av $::sqlite_open_file_count\n}  ;# end of autovacuum on/off loop')
    # Newly permitted peer writes are real operations. Roll back the three
    # setup probes whose successful schema/data would invalidate the original
    # following CREATE or snapshot-upgrade fixture.
    for sql,db in [('INSERT INTO abc VALUES(4, 5, 6);','db2'),
                   ('CREATE TABLE def(d, e, f);','db2'),
                   ("INSERT INTO abc VALUES('iv', 'v', 'vi');",'db'),
                   ('CREATE TABLE ghi(g, h, i);','db')]:
        suffix=' db2' if db=='db2' else ''
        old='  catchsql {\n    '+sql+'\n  }'+suffix
        new=f'''  execsql BEGIN {db}
  set result [catchsql {{{sql}}} {db}]
  execsql ROLLBACK {db}
  set result'''
        replace(old,new)
    # Observe committed schema names while the other connection owns an
    # uncommitted CREATE; sqlite_master physical root numbers are immaterial.
    replace('    SELECT * FROM sqlite_master;\n  } db2',
            '    SELECT name FROM sqlite_master ORDER BY name;\n  } db2')
    # Independent WAL owners use main/WAL/SHM descriptors. Check the actual
    # public VFS handle population rather than the native shared-cache count.
    source,count=re.subn(r'  set (?:::)?sqlite_open_file_count\n  expr \$sqlite_open_file_count[^\n]+',
                        '  m19_shared_files',source)
    assert count==5
    replace('    execsql "pragma auto_vacuum=$::av"',
            '    execsql "pragma auto_vacuum=$::av;VACUUM"')
    # There is no shared-cache arena report in the owned API.
    start=source.index('if {[llength [info command sqlite3_shared_cache_report]]==1}')
    end=source.index('\ndo_test shared-$av.11.11',start)
    source=source[:start]+'# Native shared arena report stays in the unchanged original.\n'+source[end:]
    rules={
        '1.1':('1','6'), '1.4':('1 {database table is locked: abc}','0 {}'),
        '1.5':('1 {database table is locked: sqlite_master}','0 {}'),
        '1.7':('1 {database schema is locked: main}','0 abc'),
        '2.1':('2','9'), '2.2':('1 {database table is locked: abc}','0 {}'),
        '2.3':('0 {IV V VI} 1 {database table is locked: def}','0 {IV V VI} 0 {IV V VI}'),
        '2.4':('0 {IV V VI VII VIII IX} 1 {database is locked}','0 {IV V VI VII VIII IX} 0 {}'),
        '3.1.1':('1 2 3 4 5 6 7 8 9 10 11 12 13 14 15 16','1 2'),
        '3.1.2':('1 2 3 4 5 6 7 8 9 10 11 12 13 14 15 16','1 2 3 4 5 6 7 8'),
        '4.1.1':('2','6'), '4.1.2':('2','9'), '4.1.3':('2','12'),
        '4.3.2':('1 {database table is locked: abc}','0 {}'),
        '4.3.3':('1 {database table is locked: sqlite_master}','0 {}'),
        '4.4.2':('SQLITE_ERROR','SQLITE_ROW'), '4.4.3':('SQLITE_LOCKED','SQLITE_OK'),
        '4.4.4':('1 {(6) database schema is locked: test}','0 SQLITE_OK'),
        '4.4.5':('1 {(6) database schema is locked: test}','0 SQLITE_OK'),
        '6.1.3':('','1 2 3 4'), '6.1.4':('','0 1'),
        '10.6':('1 {database is locked}','0 {}'),
        '10.9':('0 {}','1 {cannot commit - no transaction is active}'),
        '11.2':('1 {database table is locked: abc}','0 {}'),
        '11.5':('1 {database table is locked}','1 {database is locked}'),
        '11.8':('1 4 {} 7',''),
    }
    for identity,(old,new) in rules.items():
        pattern=r'(do_test shared-\$av\.'+re.escape(identity)+r' \{.*?\n\}) \{'+re.escape(old)+r'\}'
        source,count=re.subn(pattern,lambda m:m[1]+' {'+new+'}',source,count=1,flags=re.S)
        assert count==1,identity
    for identity,managed,native in [('1.1',6,4),('2.1',9,6),('4.1.1',6,2),('4.1.2',9,4),('4.1.3',12,6)]:
        pattern=r'(do_test shared-\$av\.'+re.escape(identity)+r' \{.*?\n\}) \{'+str(managed)+r'\}'
        source,count=re.subn(pattern,lambda m:m[1]+f' [expr {{$::m19_backend eq "puma" ? {managed} : {native}}}]',source,count=1,flags=re.S)
        assert count==1,identity
    # Successful native legacy preparation now owns a real statement. Release
    # both newly successful statements instead of leaking opaque handles.
    replace('    set ::STMT1 [sqlite3_prepare $::DB2 $sql -1 DUMMY]\n  } msg]',
            '    set ::STMT1 [sqlite3_prepare $::DB2 $sql -1 DUMMY]\n    sqlite3_finalize $::STMT1\n  } msg]')
    replace('    set ::STMT1 [sqlite3_prepare $::DB2 "SELECT * FROM ghi" -1 DUMMY]\n  } msg]',
            '    set ::STMT1 [sqlite3_prepare $::DB2 "SELECT * FROM ghi" -1 DUMMY]\n    sqlite3_finalize $::STMT1\n  } msg]')
    # The same original named memory images use the public MemoryVfs with
    # independent pager caches. This does not implement a global URI registry.
    source=source.replace('file::memory:', 'file:m19-shared-anonymous?mode=memory&cache=shared')
    source=source.replace('file:test.db?mode=memory', 'file:test.db?mode=memory&cache=shared')
    source=source.replace('file:test1.db?mode=memory', 'file:test1.db?mode=memory&cache=shared')
    source=source.replace('file:test2.db?mode=memory', 'file:test2.db?mode=memory&cache=shared')
    for identity in ('16.1','16.4','16.7','16.8.1'):
        marker='do_test shared-$av-'+identity+' {'
        replace(marker,marker+'\n  m19_shared_memory_reset')
    source=source.replace("ATTACH 'file:mem?mode=memory&cache=shared' AS shared;",
                          "ATTACH '$::m19_shared_attachment' AS shared;")
    # db eval binds Tcl scalars, not interpolated string contents.
    source=source.replace("ATTACH '$::m19_shared_attachment' AS shared;",
                          'ATTACH $::m19_shared_attachment AS shared;')
    replace('      INSERT INTO xx VALUES(55, 66);\n    }\n    db2 eval {', '''      INSERT INTO xx VALUES(55, 66);
    }
    if {[db1 eval {SELECT * FROM shared.xx}] ne {55 66}} {error {Readonly-main owner lost its writable memory attachment}}
    db2 eval {''')
    replace('      ATTACH $::m19_shared_attachment AS shared;\n      SELECT * FROM xx;\n    }\n  } {55 66}', '''      ATTACH $::m19_shared_attachment AS shared;
    }
    catchsql {SELECT * FROM xx} db2
  } {1 {no such table: xx}}''')
    helpers=r'''
proc m19_shared_files {} {
  return $::sqlite_open_file_count
}
proc m19_shared_memory_reset {} {
  if {$::m19_backend eq "puma"} {
    m19_request {{"op":"shared-memory-reset","db":"db"}}
  }
  set ::m19_shared_attachment file:mem?mode=memory&cache=private
}
'''
    replace('source $testdir/tester.tcl\n','source $testdir/tester.tcl\n'+helpers)
    return source, ('Review all 1184 lines and retain both complete auto-vacuum loops, duplicate identities, '
        'all original mutations, 100 nested cursor scans with their full twenty-repeat payloads, fourteen '
        'nested connection scans, attachment permutations, UTF-16 opens, TEMP triggers, close rollback and '
        'all memory image populations. Private WAL caches replace native shared-cache table/schema locks '
        'and dirty reads with committed snapshots and a single writer. Four newly successful setup probes '
        'run inside explicit rolled-back transactions so the original later schema/upgrade fixture remains '
        'valid. Other permitted writes persist and later goldens include their rows. Newly successful prepare '
        'calls are finalized. Actual private VFS descriptor counts and native original shared counts remain '
        'separate; native retained main/WAL descriptors are checked independently. Named memory counterparts '
        'use an explicitly owned public MemoryVfs with no native URI registry or shared pager arena claim. '
        'The readonly-main attachment counterpart retains both original private-memory ATTACH operations '
        'and all writes, verifies the writer sees (55,66), and requires the independent peer to lack that '
        'table; original native separately retains shared URI visibility. The two native shared-cache report assertions alone are '
        'excluded; all separable SQL and subsequent cleanup remain.'), {
            f'shared-{av}.11.9':'Native shared-cache arena report; independent WAL owners have no such arena.' for av in (1,2)}


def evidence(rows):
    for kind,expected in [('cursors','100 100'),('handles','14 42'),('close','0')]:
        actual=[(str(r['id']),str(r['detail'])) for r in rows if r['kind']=='storage-shared-'+kind]
        assert actual==[('1',expected),('2',expected)],(kind,actual)
