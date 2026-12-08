"""Complete nolock SQL and immutable-file contracts under supported WAL APIs."""
import re


def immutable_storage(source):
    def replace(before, after):
        nonlocal source
        assert source.count(before) == 1, before
        source = source.replace(before, after)

    # nolock=1 is deliberately unsupported: never silently enable it. These
    # repeated SQL bodies exercise ordinary locked owners instead.
    source = source.replace('nolock=1', 'nolock=0')
    source = source.replace('  sqlite db ', '  sqlite3 db ')
    counters = r'  list xLock \$::tvfs_calls\(xLock\) xUnlock \$::tvfs_calls\(xUnlock\) \\\n       xCheckReservedLock \$::tvfs_calls\(xCheckReservedLock\)(?: \\\n       xAccess \$::tvfs_calls\(xAccess\))?'
    source, count = re.subn(counters, '  m19_lock_observation', source)
    assert count == 11, count
    source = re.sub(r'\} \{xLock [0-9]+ xUnlock [0-9]+ xCheckReservedLock [0-9]+(?: xAccess [0-9]+)?\}', '} {1}', source)
    marker = 'set testprefix nolock\n'
    replace(marker, marker + r'''
proc m19_lock_observation {} {
  set unlocked [expr {[regexp {^nolock-(2\.(22|32)|3\.(2|12))$} $::m19_case]}]
  set calls [array get ::tvfs_calls]
  m19_emit storage-immutable-locks $::m19_case [list immutable $unlocked calls $calls]
  if {$unlocked} {
    # An immutable reader never acquires main-file locks. Puma also checks
    # for a frozen committed WAL, so native's zero-xAccess ABI is not claimed.
    return [expr {$::tvfs_calls(xLock)==0 && $::tvfs_calls(xUnlock)==0 && $::tvfs_calls(xCheckReservedLock)==0}]
  }
  return [expr {$::tvfs_calls(xLock)>0}]
}
''')
    replace('''     SELECT * FROM t1, t2;
  }
} {hello world 12345 67890}''', '''     PRAGMA wal_checkpoint(TRUNCATE);
     SELECT * FROM t1, t2;
  }
  db eval {SELECT * FROM t1, t2}
} {hello world 12345 67890}''')
    replace('  tvfs devchar immutable', '  # The supported immutable URI replaces the optional device characteristic.')
    # Both device-characteristic SQL bodies remain with actual immutable files.
    begin = source.index('do_test nolock-3.1 {')
    end = source.index('\ndb2 close\ndb close', begin)
    source = source[:begin] + source[begin:end].replace('sqlite3 db2 test.db -vfs tvfs',
        'sqlite3 db2 file:test.db?immutable=1 -uri 1 -vfs tvfs') + source[end:]
    replace('} {delete youngling}', '} {wal youngling}')
    begin = source.index('  do_test nolock-4.3 {')
    end = source.index('\n}', begin)
    source = source[:begin] + '  db close\n' + source[end:]
    replace('  sqlite3_test_control_pending_byte 0x10000000',
            '  # Ordinary macOS locks do not prevent raw snapshot copies; no pending-byte relocation is needed.')
    replace('''    INSERT INTO t1 SELECT NULL, randomblob(100) FROM s;
    BEGIN;''', '''    INSERT INTO t1 SELECT NULL, randomblob(100) FROM s;
  }
  db eval {PRAGMA wal_checkpoint(TRUNCATE)}
  db eval {
    BEGIN;''')
    replace('  do_execsql_test 5.1 {', '  do_test 5.1 {\n    db eval {')
    replace('''      UPDATE t1 SET b=randomblob(100);
  }
''', '''      UPDATE t1 SET b=randomblob(100);
    }
  } {}
''')
    replace('''  db_save_and_close
  db_restore''', '''  if {$::m19_backend eq "puma"} {sqlite3_db_cacheflush db}
  # The full uncommitted indexed update must reach the WAL before capture.
  db_save_and_close
  db_restore''')
    replace('''    expr {[db one { PRAGMA integrity_check }]=="ok"}
  } {0}''', '''    list [db one {PRAGMA integrity_check}] [db one {SELECT count(*) FROM t1}]
  } {ok 1000}''')
    replace('''    expr {[db one { PRAGMA integrity_check }]=="ok"}
  } {1}''', '''    list [db one {PRAGMA integrity_check}] [db one {SELECT count(*) FROM t1}]
  } {ok 1000}''')
    return source, (
        'Review all 261 lines. Keep every ordinary setup/read/mutation and all 1000 random 100-byte UNIQUE '
        'rows with the complete uncommitted indexed update. Unsupported nolock=1 opens use explicit locked '
        'owners for their SQL counterparts; the optional device-immutable flag maps to the supported immutable '
        'URI. Real VFS observations require positive main-lock calls for ordinary readers and zero lock calls '
        'for immutable readers, while allowing managed frozen-WAL presence checks. Checkpoint the baseline '
        'before immutable access. Flush the uncommitted managed update before the original file snapshot. '
        'Both immutable and ordinary recovery must read all 1000 committed rows with integrity under WAL; '
        'the unchanged native original independently checks hot rollback-journal corruption. Exclude only the '
        'unsupported nolock-on-WAL failure assertion; no nolock or native device-characteristic API is claimed.'), {
        'nolock-4.3': 'Explicit nolock=1-on-WAL failure; the API deliberately rejects nolock. Retained SQL uses locked owners.'}
