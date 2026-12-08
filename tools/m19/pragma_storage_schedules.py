"""Restore complete corrupt-catalog schedules around supported PRAGMA APIs."""
from pragma_schedules import modern_pragma4, modern_pragma, rewrite_assertions


def pragma_one(original):
    source = modern_pragma(original, include_storage=True)
    # The index-page edit must affect the committed image instead of being
    # hidden by a still-current WAL frame. All original bytes remain exact.
    old = '      hexio_write test.db $offset 0a00000000040000000000'
    assert source.count(old) == 1
    source = source.replace(old, '      db eval {PRAGMA wal_checkpoint(TRUNCATE)}\n' + old)
    marker = '  do_test 22.2 {'
    assert source.count(marker) == 1
    source = source.replace(marker, '''  if {$::m19_backend eq "puma"} {
    set mainerr {{B-tree cells or freeblocks overlap.}}
    set auxerr $mainerr
  }
''' + marker)

    def rewrite(identity, block):
        if identity == '24.2':
            before = '  do_catchsql_test 24.2 {\n    PRAGMA integrity_check;\n  } {0 {{database disk image is malformed}}}'
            after = ('  do_test 24.2 {\n    m19_pragma_dual [catchsql { PRAGMA integrity_check }] '
                '{0 {{database disk image is malformed}}} {0 {{t1: Truncated record payload.}}}\n  } {1}')
            assert before in block
            block = block.replace(before, after)
        return block
    source = rewrite_assertions(source, rewrite)
    excluded = {'pragma-9.' + str(i): 'Process-global deprecated temp_store_directory setting and validation; caller-owned temporary paths remain the supported API.' for i in range(4, 11)}
    excluded.update({'pragma-19.' + str(i): 'Optional native VFS FCNTL_PRAGMA test callback, with raw native filename/error ownership; no managed callback ABI.' for i in range(1, 6)})
    return source, ('Restore every corrupt-index, duplicate/NULL constraint, swapped-index '
        'byte identity, negative header cache-size and malformed-cell assertion around '
        'the already retained complete public PRAGMA schedule. Preserve original '
        'mutations, all six appended pages, both attached aliases and every integrity '
        'limit. Checkpoint before the original live main-file index edit so the bytes '
        'belong to the actual committed WAL image. Global temporary/data-directory '
        'settings and the optional native FCNTL_PRAGMA interception ABI remain '
        'excluded; all neighboring public SQL and late generated-column tests remain. '
        'Retain all 1024 indexed rows and the exact 100-byte edit at offset 15000 in '
        '21.1/22.*, with all attached/main clean and damaged checks. Managed overlap '
        'and truncated-record diagnostic goldens remain explicit alongside SQLite '
        'byte-offset/generic diagnostics; no corruption assertion is dropped.'), excluded


def pragma_four(original):
    source = modern_pragma4(original)
    first = original.index('  # With a corrupt VIEW')
    last = original.index('\n}', first)
    block = original[first:last]
    block = block.replace('  test_sqlite3_log [list lappend ::log]',
                          '  db close\n  test_sqlite3_log [list lappend ::log]\n  sqlite3 db test.db')
    assert block.endswith('  test_sqlite3_log')
    block = block.removesuffix('  test_sqlite3_log') + '  db close\n  test_sqlite3_log\n  sqlite3 db test.db\n'
    block = block.replace('  db close\n  test_sqlite3_log',
        '  db close\n  if {$::m19_backend eq "puma" && [sqlite3_shutdown] ne "SQLITE_OK"} {error {Log registration leaked a connection}}\n  test_sqlite3_log')
    marker = '  # Exact corrupt-VIEW/logging assertions 6.1–6.3 remain M19.10.\n'
    assert source.count(marker) == 1
    source = source.replace(marker, block)
    excluded = {'pragma4-1.'+str(i)+'.'+str(j):
        'Legacy count_changes, empty_result_callbacks, full/short_column_names or shared-cache read_uncommitted selector; native original independently retains it.'
        for i in (8, 11, 14, 21, 25) for j in (1, 2)}
    excluded.update({'pragma4-1.'+str(i)+'.1':
        'Only the second occurrence: the deprecated case_sensitive_like selector. The first occurrence of this identity is retained.' for i in (3, 4, 5)})
    return source, ('Retain every supported metadata getter/setter, all 10000 rows of 300-byte payload, real EXPLAIN integrity '
        'operation and complete integrity result, attached schema/index/foreign-key invalidation, defaults, lateral and RIGHT joins. '
        'Restore the exact writable_schema replacement of abs(a) by nosuchfunc(a), RESET reload, all table_list fields and empty '
        'error log. Close/reopen only around global log registration/unregistration because managed engine configuration requires '
        'no live owners. The same persisted catalog and exact corruption remain; all errors come from the real engine log callback. '
        'The unchanged native original separately retains its live global-log ABI and exact private IntegrityCk operand golden. '
        'Exclude only the thirteen explicit legacy/shared-cache setting occurrences.'), excluded
