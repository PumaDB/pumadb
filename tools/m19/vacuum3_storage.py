"""Full VACUUM geometry workloads and all six original fault blocks in WAL."""


def vacuum_three(source):
    def replace(old, new, count=1):
        nonlocal source
        assert source.count(old) == count, old
        source = source.replace(old, new)

    replace('source $testdir/tester.tcl\n', '''source $testdir/tester.tcl

# WAL keeps the existing database page size. Measure the actual committed
# extent after checkpoint; a WAL's main-file length alone is not its image size.
proc m19_vacuum3_size {} {
  db eval {PRAGMA wal_checkpoint(TRUNCATE)}
  file size test.db
}
''')
    # Leave the helper's real file-size call intact.
    head, body = source.split('#-------------------------------------------------------------------', 1)
    body = body.replace('file size test.db', 'm19_vacuum3_size')
    source = head + '#-------------------------------------------------------------------' + body
    for group, extent in ((1, 2048), (2, 3072)):
        old = f'''  do_test vacuum3-{group}.$I.1 {{'''
        replace(old, f'''  # The request still executes, including both invalid sizes.
  set actual 1024
  set database {extent}
{old}''')
    replace('  do_test vacuum3-3.$I.1 {', '''  set actual 1024
  do_test vacuum3-3.$I.1 {''')
    return source, ('Retain every original request, invalid-size request, VACUUM, '
        'row/BLOB/signature and integrity assertion; all three seven-request loops; '
        'the full 256-row three-BLOB fixture including all 9456-byte values; both '
        'live file owners and the in-memory owner. WAL preserves existing page '
        'geometry on both engines; materialized-size observations checkpoint real '
        'committed frames before reading the actual file extent. Preserve all four '
        'I/O and both allocation blocks, both complete 129-row three-table fixtures, '
        'UTF-16 setup, auto-vacuum transitions, every actual owned resource fault '
        'position and cleanup through terminal success. Unchanged native original '
        'independently retains rollback geometry changes and C allocation positions.')
