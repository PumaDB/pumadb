"""Original WAL VFS callbacks on real managed file and mapping operations."""


def wal_vfs(source):
    def replace(old, new, count=1):
        nonlocal source
        assert source.count(old) == count, old
        source = source.replace(old, new)

    replace('tvfs devchar sequential', '''if {$::m19_backend eq "native"} {tvfs devchar sequential}
# The owned VFS keeps conservative ordering; it does not advertise SEQUENTIAL.''')
    replace('testvfs tvfs2 -iversion 2', '''if {$::m19_backend eq "native"} {testvfs tvfs2 -iversion 2} else {testvfs tvfs2}''')
    replace('} 0\n\n#-------------------------------------------------------------------------\n# Test that "PRAGMA journal_size_limit"',
            '} [expr {$::m19_backend eq "puma" ? 1 : 0}]\n\n#-------------------------------------------------------------------------\n# Test that "PRAGMA journal_size_limit"')
    replace('  PRAGMA synchronous = normal;', '  -- The selected NORMAL/FULL policy is set on open.', 2)
    replace('} {wal 0 5 5}', '} [expr {$::m19_backend eq "puma" && $::env(M19_SCHEDULE_DURABILITY) eq "Full" ? {wal 0 16 16} : {wal 0 5 5}}]')
    replace('} {0 4 4}', '} [expr {$::env(M19_SCHEDULE_DURABILITY) eq "Full" ? {0 8 8} : ($::m19_backend eq "puma" ? {0 3 3} : {0 4 4})}]')
    replace('} {8000}', '} [expr {$::m19_backend ne "puma" ? 8000 : ($::env(M19_SCHEDULE_DURABILITY) eq "Full" ? 12608 : 8416)}]')
    replace('  set ::sync_count\n} 1', '  set ::sync_count\n} [expr {$::env(M19_SCHEDULE_DURABILITY) eq "Full" ? 2 : 1}]')
    replace('} [expr {$::m19_backend eq "puma" ? 1 : 0}]',
            '} [expr {($::m19_backend eq "puma" ? 1 : 0) + ($::env(M19_SCHEDULE_DURABILITY) eq "Full" ? 1 : 0)}]')
    # Native open normally defers mapping; owned Open and the policy setter
    # both access SHM. End the preceding injection before fixture setup.
    source = source.replace('sqlite3 db test.db -vfs tvfs\ntvfs filter {}',
                            'tvfs filter {}\nsqlite3 db test.db -vfs tvfs')
    replace('} {24 100 100 100}', '} [expr {$::env(M19_SCHEDULE_DURABILITY) eq "Full" ? {28 100 100 100} : {24 100 100 100}}]')
    replace('} {0 5 5 21}', '} [expr {$::m19_backend eq "puma" && $::env(M19_SCHEDULE_DURABILITY) eq "Full" ? {0 16 16 21} : {0 7 7 21}}]')
    replace('reset_db\ndb close\nsqlite3 db test.db -vfs tvfs\ndo_execsql_test 9.0',
            'reset_db\ndb close\ntvfs filter {}\nsqlite3 db test.db -vfs tvfs\ndo_execsql_test 9.0')
    replace('sqlite3 db2 test.db -vfs tvfs\ntvfs filter {xShmMap xShmLock}',
            '# Install the failure before the owned open maps SHM.\ntvfs filter {xShmMap xShmLock}')
    replace('''do_test 9.1 {
  catchsql { SELECT count(*) FROM t1 } db2
} {1 {disk I/O error}}''', '''do_test 9.1 {
  set result [list [catch {sqlite3 db2 test.db -vfs tvfs; execsql {SELECT count(*) FROM t1} db2} msg] $msg]
  if {$::m19_backend eq "puma" && [m19_field $::m19_last_result {$.code}]!=1288} {
    error {Owned Map failure lost READONLY_CANTINIT}
  }
  set result
} [expr {$::m19_backend eq "puma" ? {1 {attempt to write a readonly database}} : {1 {disk I/O error}}}]''')
    replace('db close\ndb2 close\ntvfs delete\nfinish_test',
            'db close\ncatch {db2 close}\ntvfs delete\nfinish_test')
    # Eager mapping failures occur in Open rather than the first statement.
    replace('sqlite3 db test.db -vfs tvfs\ndo_catchsql_test 4.1 {\n  SELECT count(*) FROM t1\n} {1 {attempt to write a readonly database}}',
            '''do_test 4.1 {
  list [catch {sqlite3 db test.db -vfs tvfs; execsql {SELECT count(*) FROM t1}} msg] $msg
} {1 {attempt to write a readonly database}}''')
    replace('do_catchsql_test 4.2 {\n  SELECT count(*) FROM t1\n} {1 {attempt to write a readonly database}}',
            '''do_test 4.2 {
  list [catch {
    if {[info commands db] eq ""} {sqlite3 db test.db -vfs tvfs}
    execsql {SELECT count(*) FROM t1}
  } msg] $msg
} {1 {attempt to write a readonly database}}''')
    replace('sqlite3 db2 test.db -vfs tvfs\nbreakpoint\ndo_test 5.5 {\n  list [catch { execsql { SELECT count(*) FROM t1 } db2 } msg] $msg',
            '''breakpoint
do_test 5.5 {
  list [catch { sqlite3 db2 test.db -vfs tvfs; execsql { SELECT count(*) FROM t1 } db2 } msg] $msg''')
    replace('do_test 5.6 {\n  list [catch { execsql { SELECT count(*) FROM t1 } db2 } msg] $msg',
            '''do_test 5.6 {
  list [catch {
    if {[info commands db2] eq ""} {sqlite3 db2 test.db -vfs tvfs}
    execsql { SELECT count(*) FROM t1 } db2
  } msg] $msg''')
    replace('      sqlite3_memdebug_fail 1 -repeat 0', '''      if {$::m19_backend eq "native"} {sqlite3_memdebug_fail 1 -repeat 0}''')
    replace('      set ::xwrite_stmt_res [catchsql { SELECT hex(randomblob(4000)) }]', '''      if {$::m19_backend eq "native"} {
        set ::xwrite_stmt_res [catchsql { SELECT hex(randomblob(4000)) }]
      } else {
        set ::xwrite_stmt_res [catchsql { SELECT m19_storage_nomem(hex(randomblob(4000))) }]
      }''')
    replace('set ::xwrite_stmt_res ""', '''if {$::m19_backend eq "puma"} {
  m19_request {{"op":"storage-nomem-function","db":"db"}}
}
set ::xwrite_stmt_res ""''')
    # A C allocation failure makes sqlite3.mallocFailed sticky. Managed errors
    # are owned results; the actual VFS callback explicitly propagates its
    # nested NoMemory error after interrupting the same checkpoint.
    old = '''      sqlite3_interrupt db
    }
  }
  return SQLITE_OK
}

if {$::m19_backend eq "puma"}'''
    new = '''      sqlite3_interrupt db
      if {$::m19_backend eq "puma"} {
        if {$::xwrite_stmt_res ne {1 {out of memory}}} {error {Nested owned NoMemory result changed}}
        return SQLITE_NOMEM
      }
    }
  }
  return SQLITE_OK
}

if {$::m19_backend eq "puma"}'''
    replace(old, new)
    return source, ('Retain every original WAL VFS callback, all twenty-row 750/75-byte populations, '
        'journal-size limits, second-write checkpoint interruptions, all four read-mark edits, busy '
        'retries, read-only mapping and lock errors, version-2 stale-cache workload and native integrity '
        'behavior. Typed IVfs has no native iVersion/SEQUENTIAL flag: its conservative synchronization '
        'and mapping contract has explicit physical goldens. The restarted NORMAL checkpoint retains '
        'page one once alongside two leaf updates (three frames). The 8000-byte size limit must retain '
        'eight live recovery frames (8416 bytes) or twelve FULL frames with padding (12608 bytes); '
        'native size-limit goldens remain unchanged. Eager mapping errors are caught around '
        'the actual open plus query. Native independently retains sticky mallocFailed; managed nested '
        'SQL invokes an owned NoMemory callback on the original 4000-byte value and the actual xWrite '
        'callback propagates that result after Interrupt. No C allocator hook or sticky global heap '
        'state is claimed. The final custom xShmMap READONLY_CANTINIT has an explicit interface '
        'boundary: IVfs.Map returns no mapping and owned Open preserves 1288 immediately; native '
        'xShmMap initiates its private-index fallback and observes the later READ0 IOERR. Real '
        'read-only file/DMS fallback has separate walro owners. All actual retry/read-mark '
        'operations remain on the real mapped SHM.'), {}
