"""Complete format fixtures with real WAL publication and eager-open boundaries."""


def file_format(source):
    def replace(before, after):
        nonlocal source
        assert source.count(before) == 1, before
        source = source.replace(before, after)

    helper = r'''
proc m19_format_wal {} {
  db eval "PRAGMA journal_mode=WAL; PRAGMA synchronous=$::env(M19_SCHEDULE_DURABILITY)"
}
# Simulate the same pre-3.7 writer as tester.tcl, but publish its actual WAL
# before restoring the old header fields. The committed WAL must not mask the
# deliberately stale size/version-valid metadata in the main database.
proc m19_old_header_writer {sql} {
  db eval {PRAGMA wal_checkpoint(TRUNCATE)}
  set B [hexio_read test.db 92 8]
  set A [hexio_read test.db 28 4]
  sqlite3 db36231 test.db
  catch {db36231 func a_string a_string}
  execsql $sql db36231
  db36231 eval {PRAGMA wal_checkpoint(TRUNCATE)}
  db36231 close
  hexio_write test.db 28 $A
  hexio_write test.db 92 $B
  return ""
}
'''
    replace('source $testdir/tester.tcl\n', 'source $testdir/tester.tcl\n'+helper)
    source = source.replace('sql36231 {', 'm19_old_header_writer {')
    source = source.replace('db eval {CREATE TABLE t1(x)}',
                            'm19_format_wal\n  db eval {CREATE TABLE t1(x)}')
    source = source.replace('db eval {PRAGMA page_size=512; CREATE TABLE t1(x)}',
                            'db eval {PRAGMA page_size=512}\n    m19_format_wal\n    db eval {CREATE TABLE t1(x)}')
    for identity in ('2.1.1', '2.2.1'):
        before = 'do_execsql_test filefmt-'+identity+' {'
        replace(before, 'db eval {PRAGMA page_size=1024; PRAGMA auto_vacuum=0}\nm19_format_wal\n'+before)
    for identity in ('3.1', '4.1'):
        before = 'do_execsql_test filefmt-'+identity+' {'
        replace(before, 'db eval {PRAGMA auto_vacuum=1}\nm19_format_wal\n'+before)
    replace('  set x [catch {sqlite3 db test.db} err]\n  lappend x $err\n} {0 {}}',
        '''  set x [catch {sqlite3 db test.db; db eval {SELECT count(*) FROM sqlite_master}} err]
  catch {db close}
  lappend x $err
} {1 {file is not a database}}''')
    replace('''  catchsql {
    SELECT count(*) FROM sqlite_master
  }
} {1 {file is not a database}}''', '''  set rc [catch {
    sqlite3 db test.db
    db eval {SELECT count(*) FROM sqlite_master}
  } message]
  catch {db close}
  list $rc $message
} {1 {file is not a database}}''')
    replace('do_test filefmt-1.4 {\n  db close', 'do_test filefmt-1.4 {\n  catch {db close}')
    # These corrupt geometries have the same error at managed eager Open and
    # at native first SQL. No fake connection is published after failed Open.
    for number in ('1.6', '1.7', '1.8'):
        first = source.index('do_test filefmt-'+number+' {')
        last = source.index('} {1 {file is not a database}}', first)
        block = source[first:last]
        opening = block.rfind('sqlite3 db test.db')
        assert opening >= 0
        block = block[:opening] + block[opening:].replace('sqlite3 db test.db\n', '', 1)
        block = block.replace('  catchsql {', '  set rc [catch {\n    sqlite3 db test.db\n    db eval {')
        block += '  } message]\n  catch {db close}\n  list $rc $message\n'
        if number != '1.6':
            block = block.replace('db close\n', 'catch {db close}\n', 1)
        source = source[:first] + block + source[last:]
    source = source.replace('       file size test.db',
                            '       db eval {PRAGMA wal_checkpoint(TRUNCATE)}\n       file size test.db')
    # Both old-header fixtures observe the physical committed size.
    assert source.count('if {![nonzero_reserved_bytes]} {') == 2
    source = source.replace('if {![nonzero_reserved_bytes]} {',
                            'db eval {PRAGMA wal_checkpoint(TRUNCATE)}\nif {![nonzero_reserved_bytes]} {')
    replace('do_test         filefmt-2.1.6 { hexio_read test.db 28 4 }',
            '''do_test         filefmt-2.1.6 {
  db eval {PRAGMA wal_checkpoint(TRUNCATE)}
  if {[db eval {SELECT count(*),min(length(a)),max(length(a)) FROM t1;
      SELECT a FROM t2 ORDER BY a; PRAGMA page_count; PRAGMA integrity_check}] ne {2 3000 3000 1 2 16 ok}} {
    error {Stale header lost the complete peer write or its page extent}
  }
  if {[hexio_read test.db 24 4] ne [hexio_read test.db 92 4]} {
    error {The next writer did not repair the stale page count}
  }
  hexio_read test.db 28 4
}''')
    # Previous eager corruption probes deliberately left no live connection.
    replace('db close\nforcedelete test.db\n\nset a_string_counter',
            'catch {db close}\nforcedelete test.db\n\nset a_string_counter')
    return source, ('Retain the complete 16-byte header, all seven 512–32768-byte geometries, exact invalid 1025/256-byte '
        'page sizes and 479-byte usable-page input, all 3000-byte indexed strings and both stale-size writer fixtures, '
        'nested rollback, auto-vacuum DROP, complete 100-byte BLOB populations and backup integrity. '
        'Catch eager Open plus the original first SQL for invalid inputs without creating a pretend connection. '
        'Observe physical sizes only after a real TRUNCATE checkpoint. The original pre-3.7 writer helper already '
        'simulates an old writer by restoring bytes 28/92/96; its WAL counterpart checkpoints the same full peer '
        'transaction before restoring exactly those fields. Both engines must derive all 16 pages from the file while '
        'the change counter and version-valid field disagree, then repair the header on the next write transaction '
        'as btreeBeginTrans does. Independently check both full 3000-byte rows, t2 contents and integrity. '
        'It does not run or claim a historical SQLite binary.'), {}
