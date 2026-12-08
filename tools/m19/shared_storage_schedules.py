"""Original shared-cache schedules with explicit private-WAL counterparts."""
import re


def shared_six(source):
    def replace(old, new):
        nonlocal source
        assert source.count(old) == 1, old
        source = source.replace(old, new)

    replace('''do_test shared6-1.1.2 {
  set ::enable_shared_cache [sqlite3_enable_shared_cache 1]
  sqlite3_enable_shared_cache
} {1}''', '# Independent WAL caches: no process-global shared arena is enabled.')
    replace('sqlite3_enable_shared_cache $::enable_shared_cache', '# No global cache selector was changed.')
    source = source.replace(' -vfs unix-none', '').replace(' -vfs unix', '')
    replace('  execsql { PRAGMA read_uncommitted = 1 } db2',
            '  # Unsupported shared-cache dirty reads: retain the private committed snapshot.')
    # Preserve the newly successful writes. Their committed rows, including
    # duplicate values, intentionally remain in every later snapshot golden.
    rules = {
        '1.2.1': ('1 {database table is locked}', '0 {}'),
        '1.3.3': ('1 {database table is locked: t1}', '0 {}'),
        '1.3.4': ('1 {database table is locked}', '1 {database is locked}'),
        '1.4.2': ('1 {database table is locked}', '0 {1 2 5 6}'),
        '1.4.3': ('1 {database table is locked: t1}', '0 {}'),
        '2.2': ('1 {database table is locked: t1}', '0 {1 2 5 6 5 6 7 8}'),
        '2.4': ('1 2 5 6 9 10', '1 2 5 6 5 6 7 8 9 10'),
        '3.2': ('1 {database table is locked: t1}', '0 {}'),
        '3.3': ('', '1 {database is locked}'),
        '3.4': ('1 {database schema is locked: main}', '0 {1 2 5 6 5 6 7 8 9 10 11 12 1 2}'),
        '3.5': ('', '1 {cannot commit - no transaction is active}'),
        '3.6': ('1 {database table is locked}', '0 {}'),
        '3.8': ('1 {database table is locked: t1}', '0 {}'),
        '3.10': ('1 {database table is locked}', '0 {1 2 5 6 5 6 7 8 9 10 11 12 1 2}'),
    }
    for name, (old, new) in rules.items():
        pattern = r'(do_test shared6-' + re.escape(name) + r' \{.*?\n *\}) \{' + re.escape(old) + r'\}'
        source, count = re.subn(pattern, lambda m: m[1] + ' {' + new + '}', source, count=1, flags=re.S)
        assert count == 1, name
    replace('''  catchsql { INSERT INTO t1 VALUES(5, 6) } db2
} {1 {database table is locked: t1}}''', '''  catchsql { INSERT INTO t1 VALUES(5, 6) } db2
} {0 {}}''')
    replace('''    execsql { SELECT * FROM t1 } db3
  } {1 2 5 6}''', '''    execsql { SELECT * FROM t1 } db3
  } {1 2 5 6 5 6 7 8}''')
    replace('''    catchsql { SELECT * FROM t1 } db4
  } {1 {database table is locked: t1}}''', '''    catchsql { SELECT * FROM t1 } db4
  } {0 {1 2 5 6 5 6 7 8 9 10}}''')
    replace('''    execsql { BEGIN EXCLUSIVE } db1
  } {1 {database is locked}}''', '''    catchsql { BEGIN EXCLUSIVE } db1
  } {1 {database is locked}}''')
    replace('''  execsql COMMIT db1
} {1 {cannot commit - no transaction is active}}''', '''  catchsql COMMIT db1
} {1 {cannot commit - no transaction is active}}''')
    replace('do_test shared6-3.7 {', '''# WAL BEGIN EXCLUSIVE succeeded alongside db2's reader. End that newly
# successful transaction before the original pair of deferred BEGINs.
execsql COMMIT db1
do_test shared6-3.7 {''')
    return source, ('Retain every original SQL operation, all four connection owners, cached reads, '
        'active-cursor callbacks and statement prepare/finalize lifetimes. '
        'Private WAL caches retain committed snapshots and serialize writers; they do not expose native '
        'shared-cache dirty rows, table/schema LOCKED results or unix-none cache groups. All writes newly '
        'permitted alongside readers execute and persist, including duplicate (5,6) rows; subsequent '
        'goldens retain those exact rows. The active-reader BEGIN EXCLUSIVE after a peer commit reports '
        'BUSY instead of upgrading a stale snapshot, with no SQL transaction to COMMIT. The later BEGIN '
        'EXCLUSIVE succeeds beside a peer reader and is committed before the original next BEGIN. '
        'Omit the unsupported read_uncommitted setter within its otherwise intact SQL assertion. '
        'Only the process-global shared-cache selector assertion is excluded. Unchanged original '
        'separately executes all shared-cache and alternative-VFS behavior.'), {
            'shared6-1.1.2': 'Native process-global shared-cache selector; private WAL counterparts retain every separable SQL and ownership operation.'}
