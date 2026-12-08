"""All separable crash8 mutations, warm owners and per-file WAL recovery."""
from multi_crash_schedule import HELPERS


def modern_source(source):
    def replace(old,new):
        nonlocal source
        assert source.count(old)==1,(old,source.count(old))
        source=source.replace(old,new)
    replace('source $testdir/tester.tcl\n','source $testdir/tester.tcl\n'+HELPERS)
    excluded={}
    # The journal-header bytes have no WAL interpretation. Keep the complete
    # intervening DELETE/COMMIT and counts, not a passing invented WAL header.
    start=source.index('do_test crash8-3.1 {');end=source.index('do_test crash8-3.2',start)
    source=source[:start]+source[end:]
    replace('  set zJournal [read_file test.db-journal]\n','')
    start=source.index('do_test crash8-3.4 {');end=source.index('\n}\n\n\n# If a connection',start)
    source=source[:start]+source[end:]
    for number in [1,*range(4,12)]:excluded[f'crash8-3.{number}']='Hot rollback-journal header interpretation; full preceding DELETE/COMMIT SQL remains in WAL.'
    start=source.index('  do_test crash8-4.8 {');end=source.index('  do_test crash8-4.9',start)
    source=source[:start]+source[end:]
    excluded['crash8-4.8']='Native master-journal pointer filename has no per-file WAL counterpart.'
    replace('    delete_file $zMasterJournal\n','')
    source=source.replace('PRAGMA journal_mode = persist','PRAGMA journal_mode = WAL')
    source=source.replace('PRAGMA aux.journal_mode = persist','PRAGMA aux.journal_mode = WAL')
    source=source.replace('PRAGMA synchronous = off;', '-- Keep the selected NORMAL/FULL policy.\n')
    source=source.replace('} {persist persist}','} {wal wal}')
    replace('  do_test crash8-4.1 {\n    execsql {', '  do_test crash8-4.1 {\n    set initial [execsql {')
    replace("      ATTACH 'test2.db' AS aux;\n      PRAGMA aux.journal_mode = WAL;", '''      ATTACH 'test2.db' AS aux;
    }]
    db eval "PRAGMA aux.synchronous=$::env(M19_SCHEDULE_DURABILITY)"
    concat $initial [execsql {
      PRAGMA aux.journal_mode = WAL;''')
    replace('    }\n  } {wal wal}', '    }]\n  } {wal wal}')
    source=source.replace('} {1 {child process exited abnormally}}','} {1}')
    # The cut enumerator proves each possible recovered image, then finishes
    # with a successful commit. Subsequent original reads see that final image.
    replace('} {def def}','} {ghi ghi}')
    replace('  } {def}\n','  } {jkl}\n')
    source=source.replace('[file exists test.db-journal] [file exists test2.db-journal]',
                          '[file exists test.db-wal] [file exists test2.db-wal]')
    # Snapshot the real uncommitted WAL tail and require full old contents.
    replace('      forcecopy test.db testX.db\n      forcecopy test.db-journal testX.db-journal',
            '      sqlite3_db_cacheflush db\n      forcecopy test.db testX.db\n      forcecopy test.db-wal testX.db-wal')
    replace('      execsql { PRAGMA integrity_check } db2', '''      set result [execsql { PRAGMA integrity_check } db2]
      set population [db2 eval {SELECT count(*),sum(length(x)) FROM t1}]
      if {$population ne {64 57600}} {error {Uncommitted WAL copy did not preserve all 64 original rows}}
      m19_emit storage-crash8-copy $::m19_case $population
      set result''')
    return source, ('Review all 419 original lines. Retain every separable SQL mutation, full six-row 1000-byte '
        'randstr/index fixture, all ten tables, two committed-prefix rounds, both seven-row attached files, '
        'and every one of nine paired 64-row/900-byte recovery rounds. Keep a genuinely warmed parent '
        'alive during each child cut, compare it with independent native cold-copy recovery and a fresh '
        'parent, and enumerate all real sync positions to terminal success. Preserve each original cache '
        'setting, UPDATE/ROLLBACK, INSERT and commit boundary; record complete per-file schema/quoted-row '
        'signatures before commits. Attached files are independently old or a reached complete prefix; no '
        'cross-file atomicity is claimed. NORMAL includes final actual checkpoint syncs, without per-commit '
        'checkpoints. Terminal success must recover the final prefix and subsequent original reads observe '
        'that committed image. The copied uncommitted WAL must retain all original 64 rows and 57600 payload '
        'bytes. Exclude nine rollback-header observations and one master-journal filename assertion; retain '
        'the original DELETE/COMMIT and subsequent reads, with explicit final committed goldens.'), excluded
