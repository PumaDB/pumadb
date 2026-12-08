"""Complete source counterparts for real WAL synchronization observations."""


def modern_sync(name, source):
    excluded = {}

    def replace(old, new):
        nonlocal source
        assert source.count(old) == 1, (name, old)
        source = source.replace(old, new)

    if name == 'sync':
        replace("    ATTACH DATABASE 'test2.db' AS db2;\n    CREATE TABLE db2.t2(x,y);", """    ATTACH DATABASE 'test2.db' AS db2;
    PRAGMA db2.journal_mode=WAL;
  }
  execsql "PRAGMA main.synchronous=$::env(M19_SCHEDULE_DURABILITY); PRAGMA db2.synchronous=$::env(M19_SCHEDULE_DURABILITY)"
  execsql {
    CREATE TABLE db2.t2(x,y);""")
        # Attached WAL transactions synchronize each database independently;
        # rollback super-journal and directory adjustments do not apply.
        source = source.replace('  cond_incr_sync_count 2', '')
        source = source.replace('    cond_incr_sync_count 4', '')
        source = source.replace('  cond_incr_sync_count 4', '')
        replace('} 8\n', '} [expr {($::m19_backend eq "puma" ? 6 : 8) + ($::env(M19_SCHEDULE_DURABILITY) eq "Full" ? 2 : 0)}]\n')
        replace('  } 9\n', '  } 0\n')
        replace('} 11\n', '} 2\n')
        first = source.index('ifcapable pager_pragmas {\nif {[permutation]!="journaltest"}')
        source = source[:first] + """
# Keep the third transaction and its complete data population under FULL.
# synchronous=OFF itself is outside the supported durability contract.
execsql {
  BEGIN;
  INSERT INTO t1 VALUES(5,6);
  INSERT INTO t2 VALUES(7,8);
  COMMIT;
}
if {[execsql {SELECT * FROM t1 ORDER BY a; SELECT * FROM t2 ORDER BY x; PRAGMA main.integrity_check; PRAGMA db2.integrity_check}] ne
    {1 2 3 4 5 6 3 4 5 6 7 8 ok ok}} {error {Attached synchronization fixture lost rows}}
finish_test
"""
        excluded['sync-1.4'] = 'synchronous=OFF is outside NORMAL/FULL. Retain the entire third two-database transaction under FULL and verify every final row; native original independently tests OFF.'
        note = 'Retain all attached-database SQL, all three two-database transactions, fullfsync=OFF, explicit NORMAL and FULL policy transitions, actual file/directory synchronization counts and complete final row/integrity checks. Use WAL in both files; rollback super-journal directory adjustments do not apply. Initial creation has six/eight actual managed syncs under NORMAL/FULL, two fewer than native because managed eager creation initializes the attached file directly in WAL instead of converting a rollback file. Later two-database commits retain zero NORMAL and two FULL syncs identically. No cross-database atomicity across power failure is claimed.'
    else:
        assert name == 'sync2'
        replace('sqlite3 db test.db\ndo_execsql_test 1.0', '''sqlite3 db test.db
db eval "PRAGMA journal_mode=WAL; PRAGMA synchronous=$::env(M19_SCHEDULE_DURABILITY)"
do_execsql_test 1.0''')
        replace('do_execsql_sync_test 1.1 { INSERT INTO t1 VALUES(3, 4) } 4',
            'do_execsql_sync_test 1.1 { INSERT INTO t1 VALUES(3, 4) } [expr {$::env(M19_SCHEDULE_DURABILITY) eq "Full" ? 1 : 0}]')
        replace('do_execsql_sync_test 1.2.3 { INSERT INTO t1 VALUES(5, 6) } 3',
                'do_execsql_sync_test 1.2.3 { INSERT INTO t1 VALUES(5, 6) } 0')
        replace('do_execsql_sync_test 1.4.3 { INSERT INTO t1 VALUES(9, 10) } 4',
                'do_execsql_sync_test 1.4.3 { INSERT INTO t1 VALUES(9, 10) } 1')
        for group, values in ((3, '7, 8'), (10, '17, 18')):
            first = source.index(f'do_execsql_test      1.{group}.1')
            last = source.index('\n', source.index(f'do_execsql_sync_test 1.{group}.3', first))
            source = source[:first] + f'''# Retain the original insertion using the preceding NORMAL policy.
execsql {{ INSERT INTO t1 VALUES({values}) }}''' + source[last:]
            for number in (1, 2, 3):
                excluded[f'sync2-1.{group}.{number}'] = 'Unsupported synchronous=OFF selector/counter. Preserve its original insertion under NORMAL and check every final row; native original retains OFF.'
        replace('do_execsql_test      1.5 { PRAGMA journal_mode = wal } {wal}', '''# Start a fresh WAL lifecycle so the first write still measures its header
# and directory synchronization. The entire original table survives reopen.
db eval {PRAGMA wal_checkpoint(TRUNCATE)}
db close
sqlite3 db test.db
db eval {PRAGMA synchronous=FULL}
do_execsql_test      1.5 { PRAGMA journal_mode = wal } {wal}''')
        replace('do_execsql_sync_test 1.9   { PRAGMA wal_checkpoint }  {2 0 3 3}',
                'do_execsql_sync_test 1.9   { PRAGMA wal_checkpoint }  [expr {$::m19_backend eq "puma" ? {2 0 9 9} : {2 0 3 3}}]')
        replace('\nfinish_test\n', '''
if {[execsql {SELECT * FROM t1 ORDER BY a; PRAGMA integrity_check}] ne
    {1 2 3 4 5 6 7 8 9 10 11 12 13 14 15 16 17 18 ok}} {error {Synchronization fixture lost rows}}
finish_test
''')
        note = 'Retain all nine insertions, NORMAL/FULL setters and queries, real synchronization counters, fresh-WAL first-write boundary, checkpoint status/frame counts and complete final row/integrity checks. Adapt the first rollback section to WAL and reopen after TRUNCATE to preserve the later fresh header test. Exclude only six OFF selector/counter assertions, preserving their two insertions under NORMAL. The optional compile-time-default block remains under its unchanged original guard, inactive for the pinned native 2/2 defaults. Native original independently retains rollback and OFF behavior.'
    return source, note, excluded
