"""Source-bound private-WAL counterparts of optional native locking fixtures."""


def ordinary_locks(source):
    old = '''  execsql { PRAGMA lock_status }
} [list main shared temp $temp_status]'''
    assert source.count(old) == 2
    source = source.replace(old, '''  # Observe actual writer availability while the original catalog cursor
  # stays live. No private SQLITE_DEBUG lock_status ABI is claimed.
  execsql {BEGIN IMMEDIATE; UPDATE t4 SET b=b WHERE 0; ROLLBACK} db2
  execsql {SELECT a FROM t4 ORDER BY a} db2
} {1 2 3}''')
    assert source.count('    PRAGMA journal_mode = truncate;') == 1
    source = source.replace('    PRAGMA journal_mode = truncate;',
                            '    -- Preserve the zero-page transaction in the supported WAL mode.')
    return source, ('Keep every connection pathname, catalog invalidation, nested reader/writer callback, '
        'busy-handler position, timeout, failed transaction, schema cursor lifetime and TEMP mutation. '
        'The final zero-page transaction runs in WAL instead of TRUNCATE. Its two native-private '
        'lock_status observations have actual peer BEGIN IMMEDIATE/no-op UPDATE/ROLLBACK counterparts '
        'while the original catalog cursor is still live, followed by all three committed primary keys. '
        'The unchanged native original separately retains the rollback selector and private lock state.'), {}


def exclusive_cache(source):
    def replace(before, after):
        nonlocal source
        assert source.count(before) == 1, before
        source = source.replace(before, after)

    replace('do_test exclusive2-1.0 {\n  readPagerChangeCounter test.db\n} {0}',
            'do_test exclusive2-1.0 {\n  readPagerChangeCounter test.db\n} {1}')
    replace('do_test exclusive2-1.6 {\n  readPagerChangeCounter test.db\n} {2}',
            'do_test exclusive2-1.6 {\n  readPagerChangeCounter test.db\n} {1}')
    replace('    expr {[t1sig] eq $::sig}\n  } {1}', '    expr {[t1sig] eq $::sig}\n  } {0}')
    replace('do_test exclusive2-2.2.1 {', '''# Publish the full image before changing its real main-file pages. WAL
# copies would otherwise hide the original ten-thousand-byte corruption.
if {[db eval {PRAGMA wal_checkpoint(TRUNCATE)}] ne {0 0 0}} {
  error {Exclusive-cache fixture did not checkpoint its complete image}
}
do_test exclusive2-2.2.1 {''')
    replace('do_test exclusive2-2.8 {', '''do_test exclusive2-2.8 {
  # WAL invalidates snapshots from SHM, not an externally edited main-header
  # counter. Reclaim the cached pages explicitly before the same corrupt read.
  execsql {PRAGMA shrink_memory}''')
    # The initial WAL header is not rewritten on each transaction. Keep every
    # original write and locking-mode switch, with its actual main-file field.
    first = source.index('do_test exclusive2-3.0 {')
    head, tail = source[:first], source[first:]
    for counter in (2, 3, 4, 5):
        tail = tail.replace(f'  readPagerChangeCounter test.db\n}} {{{counter}}}',
                            '  readPagerChangeCounter test.db\n} {1}')
    source = head + tail
    replace('sqlite3_soft_heap_limit $cmdlinearg(soft-heap-limit)', '''if {[db eval {SELECT count(*) FROM t1; PRAGMA integrity_check}] ne {8 ok}} {
  error {Exclusive-cache final insert workload lost rows or integrity}
}
sqlite3_soft_heap_limit $cmdlinearg(soft-heap-limit)''')
    return source, ('Retain all 64-row variable-length fixtures, full signatures, peer update, both raw main-header '
        'counter edits, actual 10000-byte page corruption, cache size 1000, locking-mode transitions and all eight '
        'final indexed rows. WAL sees peer commits through its shared index even when the main-header counter '
        'is restored. Checkpoint the second complete image before corrupting it so valid WAL copies cannot mask '
        'the damaged main pages; keep all cached reads, then explicitly reclaim the cache before the final '
        'corrupt read because WAL does not invalidate solely from an externally edited main-header counter. '
        'All reopened connections select WAL before SQL, including the final fresh file. Exact main-header '
        'counter observations have separate WAL goldens, with final row count and integrity checked additionally. '
        'The unchanged native original separately retains rollback-mode automatic cache invalidation and '
        'per-transaction counter increments.'), {}


def exclusive_locking(source):
    def replace(before, after, occurrences=1):
        nonlocal source
        assert source.count(before) == occurrences, before
        source = source.replace(before, after, 1)

    # Existing WAL readers defer exclusive acquisition until a write. The
    # peer can still commit; its successful original writes are kept below.
    replace('''    INSERT INTO abc VALUES(7, 8, 9);
  } db2
} {1 {database is locked}}''', '''    INSERT INTO abc VALUES(7, 8, 9);
  } db2
} {0 {}}''')
    replace('''    COMMIT
  } db2
} {1 {database is locked}}''', '''    COMMIT
  } db2
} {0 {}}''', 2)
    replace('''    COMMIT
  } db2
} {1 {database is locked}}''', '''    COMMIT
  } db2
} {1 {cannot commit - no transaction is active}}''')
    replace('''  execsql {
    ROLLBACK;
  } db2
} {}''', '''  set result [catchsql {ROLLBACK} db2]
  db2 close
  set result
} {1 {cannot rollback - no transaction is active}}''')
    replace('''  catchsql {
    SELECT * FROM abc;
  } db2
} {1 {database is locked}}''', '''  set rc [catch {sqlite3 db2 test.db; execsql {SELECT * FROM abc} db2} message]
  list $rc $message
} {1 {database is locked}}''', 2)
    replace('''  catchsql {
    SELECT * FROM abc;
  } db2
} {1 {database is locked}}''', '''  set rc [catch {
    if {[info commands db2] eq ""} {sqlite3 db2 test.db}
    execsql {SELECT * FROM abc} db2
  } message]
  list $rc $message
} {1 {database is locked}}''')
    replace('''  execsql {
    SELECT * FROM abc;
  } db2
} {1 2 3 4 5 6 7 8 9}''', '''  if {[info commands db2] eq ""} {sqlite3 db2 test.db}
  execsql {SELECT * FROM abc} db2
} {1 2 3 4 5 6 7 8 9 7 8 9 7 8 9}''')
    # The counterpart checks the real WAL file's retained header instead of
    # journal deletion/zeroing. Every surrounding mutation and rollback stays.
    source = source.replace('filestate test.db-journal', 'filestate test.db-wal')
    source = source.replace('  } {0 0}', '  } {1 1}').replace('  } {1 0}', '  } {1 1}')
    for number, old in ((1,2),(2,1),(3,2),(4,2),(5,2),(7,1)):
        first = source.index(f'do_test exclusive-5.{number} {{')
        last = source.index('\n}', first)
        assert source[last:last+6] == f'\n}} {{{old}}}'
        source = source[:last] + '\n} [expr {$::m19_backend eq "puma" ? 3 : 2}]' + source[last+6:]
    replace('''  forcedelete test2.db test2.db-journal
  copy_file test.db test2.db
  copy_file test.db-journal test2.db-journal''', '''  # Expose the original uncommitted rows before copying the full WAL.
  sqlite3_db_cacheflush db
  forcedelete test2.db test2.db-journal test2.db-wal test2.db-shm
  copy_file test.db test2.db
  copy_file test.db-wal test2.db-wal''')
    source = source.replace('  forcedelete test.db test.db-journal\n',
                            '  forcedelete test.db test.db-journal test.db-wal test.db-shm\n')
    replace('''  puts $fd x
  close $fd
  sqlite3 db test.db
} {}''', '''  puts $fd x
  close $fd
  if {$::m19_backend eq "puma"} {
    set result [list [catch {sqlite3 db test.db} message] $message]
    if {$result ne {1 {Native SQLite must recover or verify this rollback journal before opening.}} ||
        [m19_field $::m19_last_result {$.code}]!=776} {
      error "Nonempty rollback-journal admission changed: $result"
    }
    if {[file size test.db]!=0 || [hexio_read test.db-journal 0 2] ne {780A}} {
      error {Rejected journal admission modified the empty image or original bytes}
    }
    # The conservative owned API does not parse or recover any rollback
    # journal. Remove only this verified two-byte non-database test fixture
    # before the separate subsequent empty-catalog assertions.
    forcedelete test.db-journal
  }
  sqlite3 db test.db
} {}''')
    replace('      PRAGMA journal_mode = DELETE;\n', '      -- Rollback-mode transition is outside the owned WAL API.\n')
    replace('  } {exclusive wal normal 0 delete}', '  } {exclusive wal normal 0}')
    replace('\nfinish_test\n', '''
db close
if {$::m19_backend eq "puma" && $::sqlite_open_file_count!=0} {
  error {Exclusive fixture leaked an actual VFS owner}
}
finish_test
''')
    return source, ('Keep the complete locking-mode/default/attachment matrix, every reader/writer request, '
        'all original INSERT/COMMIT/ROLLBACK attempts, 32-row randomized rollback fixtures, indexed statement '
        'transactions, live file-handle counts, copied-image recovery and trailing user_version regression. '
        'An existing WAL reader defers exclusive acquisition until a write, so its peer '
        'can commit both original INSERTs. Preserve those rows, and check the subsequent no-transaction COMMIT '
        'and ROLLBACK errors instead of pretending the writes failed. Close the peer before exclusive acquisition '
        'and retry its real open/read at both lock-contention boundaries, accommodating managed eager Open. '
        'WAL retains a valid header across commits and normal locking, unlike rollback-journal zeroing/deletion. '
        'Native WAL counts two SQLite file owners; managed counts main, WAL and SHM (three), plus zero after close. '
        'Flush the complete uncommitted prime-minister rows and copy actual main/WAL bytes; recovery must retain '
        'only Eden. The nonempty two-byte rollback journal has an explicit owned rejection/unchanged-bytes '
        'check before removing that known-invalid fixture for the following empty-catalog assertions. '
        'Only the final DELETE journal-mode transition is omitted from its otherwise complete mixed '
        'assertion. The unchanged native original separately checks all rollback-specific behavior.'), {}


def external_superlock(source):
    def replace(before, after):
        nonlocal source
        assert source.count(before) == 1, before
        source = source.replace(before, after)

    replace('  PRAGMA journal_mode = DELETE;\n} {delete}', '  PRAGMA journal_mode = WAL;\n} {wal}')
    replace('do_test 2.2 { sqlite3demo_superlock', 'db eval {PRAGMA wal_checkpoint(TRUNCATE)}\ndo_test 2.2 { sqlite3demo_superlock')
    replace('do_execsql_test 4.1 { PRAGMA wal_checkpoint } {0 1 1}',
            'do_execsql_test 4.1 { PRAGMA wal_checkpoint } [expr {$::m19_backend eq "puma" ? ($::env(M19_SCHEDULE_DURABILITY) eq "Full" ? {0 4 4} : {0 2 2}) : {0 1 1}}]')
    # WAL keeps its page geometry during VACUUM. The native original separately
    # retains the DELETE/512-byte conversion; keep the complete data mutations.
    source = source.replace('    PRAGMA journal_mode = delete;\n', '')
    source = source.replace('    PRAGMA page_size = 512;\n', '')
    source = source.replace('  } {delete wal}', '  } {wal}')
    return source, ('Retain the complete original superlock schedule, including all three actual multi-client '
        'process/connection permutations, busy-handler release order, blocked read/write/checkpoint, copied '
        'database and WAL images, forced recovery, and final six-row contents. The original native C test helper '
        'is an external lock holder in the Tcl controller while all tested SQL runs in the managed worker. '
        'It acquires real OS and SHM locks and invalidates the shared index; it does not execute the managed '
        'fixture SQL or provide a managed superlock API. The first rollback lock case uses WAL, the zero-frame '
        'case explicitly checkpoints, and the final VACUUM retains WAL geometry. Native-original alone retains '
        'the rollback conversion and page-size change. The managed NORMAL commit retains two sector-recovery '
        'frames; FULL pads to four, while native retains one. Each exact count is observed by the original checkpoint.'), {}


def wal_without_shm(source):
    def replace(before, after):
        nonlocal source
        assert source.count(before) == 1, before
        source = source.replace(before, after)

    replace('testvfs tvfs -default 1 -iversion 1', 'testvfs tvfs -default 1 -fullshm 1')
    replace('  sqlite3 db2 test2.db\n  execsql { SELECT * FROM t2 } db3', '''  sqlite3 db2 test2.db
  # Native profile setup opens the WAL before the later locking-mode switch.
  # Establish that same real snapshot explicitly on the owned handle.
  db2 eval {SELECT count(*) FROM sqlite_master}
  execsql { SELECT * FROM t2 } db3''')
    replace('} {delete 1 2}', '} {wal 1 2}')
    replace('do_test 1.3 { file exists test.db-wal } {0}', 'do_test 1.3 { file exists test.db-wal } {1}')
    replace('} {exclusive}\ndo_execsql_test 1.8', '} {normal}\ndo_execsql_test 1.8')
    replace('  PRAGMA journal_mode = delete;\n  PRAGMA main.locking_mode;', '  PRAGMA main.locking_mode;')
    replace('} {delete exclusive}', '} {normal}')
    replace('do_test 1.11 { file exists test.db-wal } {0}', 'do_test 1.11 { file exists test.db-wal } {1}')
    replace('} {1 {unable to open database file}}\ndo_test 2.1.4', '} {0 {a b c d e f g h}}\ndo_test 2.1.4')
    replace('catchsql { PRAGMA journal_mode = delete } db2\n} {1 {unable to open database file}}',
            'catchsql { BEGIN IMMEDIATE; ROLLBACK } db2\n} {0 {}}')
    replace('    PRAGMA journal_mode = delete;\n    SELECT * FROM t2;', '    SELECT * FROM t2;')
    replace('} {exclusive delete a b c d e f g h}', '} {exclusive a b c d e f g h}')
    replace('catchsql { PRAGMA journal_mode = delete } db2', 'catchsql { BEGIN IMMEDIATE } db2')
    replace('catchsql { SELECT * FROM t2 } db2\n} {1 {database is locked}}',
            'catchsql { SELECT * FROM t2 } db2\n} {0 {a b c d e f g h}}')
    replace('catchsql { SELECT * FROM t1 } db2\n} {1 {database is locked}}',
            'catchsql { SELECT * FROM t1 } db2\n} {0 {1 2 3 4 5 6 7 8 9 10 11 12}}')
    return source, ('The complete native original retains the version-1 VFS, heap WAL index and sticky exclusive-lock '
        'contract. The managed API requires SHM support, so its explicit counterpart uses a real full-SHM VFS on '
        'both engines, with WAL selected before the first SQL on every handle. Keep every original ordinary '
        'table, row, close/reopen, copied main/WAL image, four live connection lifetimes and exclusive writer '
        'contention. Full-SHM readers can read a copied WAL and leave exclusive mode; retain those actual '
        'successful snapshots as distinct goldens. Replace the unsupported DELETE transition with writer '
        'acquisition/rollback and preserve the failed exclusive acquisition plus two independent reader probes '
        'that detect a leaked PENDING lock. No heap-index fallback or rollback conversion is claimed.'), {}


def unix_exclusive(source):
    assert source.count(' -vfs unix-excl') == 4
    source = source.replace(' -vfs unix-excl', '')
    source = source.replace('PRAGMA synchronous = FULL;', 'PRAGMA synchronous = $::env(M19_SCHEDULE_DURABILITY);')
    # execsql does not substitute Tcl inside SQL braces. The runner configures
    # every reopened connection with the selected policy before its first SQL.
    source = source.replace('      PRAGMA synchronous = $::env(M19_SCHEDULE_DURABILITY);',
                            '      -- The owned connection already has the selected WAL policy.')
    before = '''    } {1 {database is locked}}'''
    assert source.count(before) == 2
    source = source.replace(before, '''    } {0 {hello world}}''', 1)
    source = source.replace(before, '''    } {0 {1 2}}''', 1)
    source = source.replace('    } {0 5 5}',
        '    } [expr {$::env(M19_SCHEDULE_DURABILITY) eq "Full" ? {0 8 8} : $::m19_backend eq "puma" ? {0 3 3} : {0 4 4}}]')
    source = source.replace('    } {0 7 7}',
        '    } [expr {$::env(M19_SCHEDULE_DURABILITY) eq "Full" ? {0 12 12} : $::m19_backend eq "puma" ? {0 4 4} : {0 6 6}}]')
    return source, ('Retain all three complete multi-client schedules in actual separate OS processes and same-process connections, '
        'both readonly permutations, original hello/world and 1/2 then 3/4 rows, held reader, writer, both checkpoints, '
        'commit and post-commit visibility. The optional unix-excl VFS is absent from the managed API: private WAL '
        'peers can read committed contents in another process. Both original cross-process lock errors therefore '
        'have explicit successful-snapshot counterparts; the unchanged native original independently checks its '
        'process-wide exclusive lock. Every reopened connection selects the requested NORMAL/FULL policy. '
        'The psow=0 URI remains, without claiming support for the native configurable device characteristic. '
        'Exact physical checkpoint counts retain native NORMAL 4/6 frames and managed 3/4, reflecting their '
        'different header/catalog frame publication. FULL sector padding yields 8/12 frames on both engines; '
        'every count is read from the actual checkpoint and every complete row/snapshot golden is unchanged.'), {}
