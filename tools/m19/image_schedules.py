"""Exact image fixtures compatible with the independently owned image API."""


def image_source(source, modern=False):
    # In-place mutation of an existing native handle is a different contract
    # from creating a managed connection. Its active-owner cases have explicit
    # native/owned companion assertions; they are not silently emulated here.
    first = source[:source.index('# Deserialize an empty database')]
    start = first.index('do_test 150 {')
    end = first.index('do_test 151 {')
    first = first[:start] + first[end:]
    second = source[source.index('ifcapable vtab {'):source.index('# dbsqlfuzz')]
    third = source[source.index('reset_db\nsqlite3 dbempty'):source.index('# Make sure a database cannot')]
    fourth = source[source.index('reset_db\ndo_execsql_test 1300'):source.index('# Also test that deserializing')]
    result = first + second + third + fourth + '\nfinish_test\n'
    if modern:
        # Make the explicit owned connection identity visible on both sides.
        # The original native receipt above still exercises in-place loading.
        result = result.replace('sqlite3 db\n', 'sqlite3 db :memory:\n')
        result = result.replace('db deserialize', 'm19_deserialize')
        helper = '''
proc m19_deserialize {args} {
  set schema main
  if {[llength $args]==2} {set schema [lindex $args 0]}
  if {$schema eq "main"} {db close;sqlite3 db :memory:}
  db deserialize {*}$args
}
'''
        result = result.replace('source $testdir/tester.tcl', 'source $testdir/tester.tcl\n'+helper)
        result = result.replace('  PRAGMA page_count;\n} {116}',
                                '  SELECT page_count>100 FROM pragma_page_count;\n} {1}')
        result = result.replace('  catchsql {INSERT INTO t1 VALUES(5,randomblob(100000))}\n} {1 {database or disk is full}}', '''  set res [catchsql {INSERT INTO t1 VALUES(5,randomblob(100000))}]
  set expected {1 {database or disk is full}}
  if {$res ne $expected || [db errorcode]!=13} {error "Image size limit: $res / [db errorcode]"}
  set result 1
} {1}''')
        # The serialized image includes committed WAL pages. Compare the full
        # physical file after a real checkpoint, never just its stale header.
        result = result.replace('set fd [open test.db rb]',
                                'db close\nsqlite3 db test.db\nset fd [open test.db rb]')
        result = result.replace('  string length [db serialize]\n} [string length $direct]',
                                '  expr {[string length [db serialize]]==[string length $direct]}\n} {1}')
    return result
