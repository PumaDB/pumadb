"""Retain lock5 SQL, snapshots and complete spill populations using WAL locks."""
import re


def optional_locking(source):
    def replace(before, after):
        nonlocal source
        assert source.count(before) == 1, before
        source = source.replace(before, after)

    excluded = {}
    for vfs in ('unix-none', 'unix-dotfile', 'unix-flock'):
        source = source.replace(' -vfs ' + vfs, '')
    source = source.replace('file:test.db2?nolock=1', 'file:test.db2')
    for identity in ('dotfile.2', 'dotfile.6', 'dotfile.10', 'flock.2', 'flock.12', '2.dotfile.3'):
        pattern = r'(?m)^\s*do_test (?:lock5-)?' + re.escape(identity) + r' \{\n.*?^\s*\} (?:\{[^\n]*\}|0)\n'
        source, count = re.subn(pattern, '\n', source, count=1, flags=re.S)
        assert count == 1, identity
        excluded['lock5-' + identity] = 'Optional dotfile marker or rollback-journal presence/removal; surrounding SQL and full spills retain private WAL owners.'
    replace('''  execsql COMMIT
  file exists test.db.lock
} {0}''', '''  execsql COMMIT
  execsql {SELECT count(*) FROM t1}
} {0}''')
    replace('''  db close
  file exists test.db.lock
} {0}''', '''  db close
  sqlite3 db test.db
  set rows [db eval {SELECT * FROM t1}]
  db close
  set rows
} {a b}''')
    replace('''  catchsql { SELECT * FROM t1; }
} {1 {database is locked}}''', '''  catchsql { SELECT * FROM t1; }
} {0 {a b}}''')
    replace('''  catch { sqlite3 db2 test.db }
  catchsql { SELECT * FROM t1 } db2
} {1 {database is locked}}''', '''  catch { sqlite3 db2 test.db }
  catchsql { SELECT * FROM t1 } db2
} {0 {}}''')
    replace('''  execsql {SELECT * FROM t1}
  catchsql { SELECT * FROM t1 } db2
} {1 {database is locked}}''', '''  execsql {SELECT * FROM t1}
  catchsql { SELECT * FROM t1 } db2
} {0 {1 2}}''')
    replace('''  catchsql {
    SELECT * FROM t1
  } db2
} {1 {database is locked}}''', '''  catchsql {
    SELECT * FROM t1
  } db2
} {0 {1 2}}''')
    # Snapshot copies must contain the WAL even though the writer remains
    # alive; neither engine may substitute its private transaction state.
    source = source.replace('forcecopy test.db-journal test.db2-journal', 'forcecopy test.db-wal test.db2-wal')
    source = source.replace('    forcecopy test.db test.db2',
        '    if {$::m19_backend eq "puma"} {sqlite3_db_cacheflush db}\n    forcecopy test.db test.db2')
    replace('    file mkdir test.db2.lock', '    # Private WAL readers do not consult a dotfile marker.')
    replace('    file delete test.db2.lock', '    # Keep the independent copied-image integrity check.')
    replace('''      SELECT count(*) FROM t1;
    } db2
  } {1 {database is locked}}''', '''      SELECT count(*) FROM t1;
    } db2
  } {0 1000}''')
    replace('''      sqlite3_release_memory 1000000
      execsql {SELECT * FROM t1} db2
    } {1 2 3 4}''', '''      db2 eval {PRAGMA shrink_memory}
      execsql {SELECT * FROM t1} db2
    } {1 2}''')
    return source, (
        'Review all 319 lines, including optional-VFS guards and both large spill tails. Use ordinary private '
        'WAL locks for every unix-dotfile/flock/none SQL body; no optional locking-style ABI is claimed. '
        'Retain both simultaneous readers, writer commit, rollback/close, all 10000 recursive inserts with '
        'cache one, and all 1000 indexed rows containing 40/1000-character hex payloads with cache ten. '
        'Flush actual managed uncommitted WAL frames before each main+WAL copy. Independent readers and '
        'copies must see the complete committed image while the writer remains active. Shrinking a private '
        'reader cache preserves its old snapshot. Exclude only six pure optional dotfile/rollback-journal '
        'presence assertions; all mixed SQL bodies remain. The unchanged native original independently '
        'executes its compiled optional VFS contracts.'), excluded
