"""Complete WAL-mode lifecycle source, with rollback transitions separated."""
import re


def wal_mode(source):
    excluded = {}

    def replace(old, new):
        nonlocal source
        assert source.count(old) == 1, old
        source = source.replace(old, new)

    def omit(identity, text, reason):
        replace(text, '# Excluded rollback-only assertion ' + identity + '\n')
        excluded['walmode-' + identity] = reason

    reason = 'Explicit transition to/from unsupported rollback journal mode or its journal-file observation. Native original independently retains it; all separable SQL and connection lifetimes remain.'
    # Both counterpart engines have already initialized the file in WAL.
    # Observe the real no-write idempotent request and its actual sync count.
    replace('  set expected_sync_count 3\n', '  set expected_sync_count 0\n')
    replace('      incr expected_sync_count\n', '      # Existing WAL admission needs no directory synchronization.\n')
    for identity in ('1.4', '2.1'):
        pattern = r'(do_test walmode-' + re.escape(identity) + r' \{.*?\n\}) \{0\}'
        expected = '[expr {$::m19_backend eq "puma" ? 1 : 0}]' if identity == '1.4' else '{1}'
        source, count = re.subn(pattern, r'\1 ' + expected, source, count=1, flags=re.S)
        assert count == 1
    replace('  execsql { PRAGMA journal_mode = persist }\n} {persist}',
            '  execsql { PRAGMA journal_mode }\n} {wal}')
    for identity in ('4.2', '4.5'):
        omit(identity, f'''  do_test walmode-{identity} {{
    list [file exists test.db-journal] [file exists test.db-wal]
  }} {{1 0}}
''', reason)
    for identity, body, expected in (
        ('4.9', '  catchsql { PRAGMA journal_mode = delete } db\n', '{1 {database is locked}}'),
        ('4.11', '  db2 close\n  execsql { PRAGMA journal_mode = delete } db\n', '{delete}'),
        ('4.13', '  list [file exists test.db-journal] [file exists test.db-wal]\n', '{0 0}'),
        ('4.17', '  catchsql { PRAGMA main.journal_mode = wal } db\n', '{1 {database is locked}}')):
        before = f'do_test walmode-{identity} {{\n' + body + '} ' + expected + '\n'
        omit(identity, before, reason)
        if identity == '4.11':
            replace('# Excluded rollback-only assertion 4.11\n', 'db2 close\n# Excluded rollback-only assertion 4.11\n')
    # Keep every metadata query, including both repeated 4.17 identities in
    # native-original. Its second, transition-only occurrence is excluded.
    first = source.index('do_test walmode-4.6')
    last = source.index('# Test that it is not possible', first)
    source = source[:first] + source[first:last].replace('{delete}', '{wal}') + source[last:]

    marker = 'do_test walmode-5.1.1 {'
    replace(marker, '''# Private managed pagers use the WAL algorithm without public sidecars;
# native memory/TEMP pagers retain their own journal selector strings.
set m19_memory_mode [expr {$::m19_backend eq "puma" ? "wal" : "memory"}]
''' + marker)
    first = source.index('do_test walmode-5.1.1')
    last = source.index('if {$TEMP_STORE>=2}', first)
    block = source[first:last].replace('} {memory}', '} $m19_memory_mode')
    block = block.replace('} {1 2 memory}', '} [list 1 2 $m19_memory_mode]')
    block = block.replace('} {1 2 3 4 memory}', '} [list 1 2 3 4 $m19_memory_mode]')
    source = source[:first] + block + source[last:]
    replace('do_test walmode-5.2.1 {', '''if {$::m19_backend eq "puma"} {set tempJrnlMode wal}
do_test walmode-5.2.1 {''')

    first = source.index('foreach {tn mode} {\n  1 off')
    last = source.index('\ndb close', first)
    source = source[:first] + '# Explicit unsupported mode-conversion matrix stays native-only.\n' + source[last:]
    for number in range(1, 6): excluded[f'walmode-6.{number}'] = reason
    for number, line in ((3, '  3  "PRAGMA journal_mode = delete"       delete\n'),
                         (11, ' 11  "PRAGMA main.journal_mode = delete"  delete\n')):
        replace(line, '')
        excluded[f'walmode-7.{number}'] = reason
    for number in (4, 5, 12, 13):
        pattern = r'(^ *' + str(number) + r' +"PRAGMA (?:main\.)?journal_mode" +)delete$'
        source, count = re.subn(pattern, r'\1wal', source, flags=re.M)
        assert count == 1
    replace("  ATTACH 'test.db2' AS two;\n  CREATE TABLE two.t2(a, b);", """  ATTACH 'test.db2' AS two;
  PRAGMA two.journal_mode=WAL;
  CREATE TABLE two.t2(a, b);""")
    replace('} {wal}\ndo_execsql_test walmode-8.2', '} {wal wal}\ndo_execsql_test walmode-8.2')
    for identity, line in (
        ('8.4', 'do_execsql_test walmode-8.4 { PRAGMA two.journal_mode = DELETE } {delete}\n'),
        ('8.20', 'do_execsql_test walmode-8.20 { PRAGMA journal_mode = DELETE } {delete}\n')):
        omit(identity, line, reason)
    first = source.index('do_execsql_test walmode-8.2')
    source = source[:first] + source[first:].replace('{delete}', '{wal}')
    ending = source.rfind('\nfinish_test\n')
    assert ending > 0
    source = source[:ending] + '''
if {[execsql {SELECT count(*) FROM main.t1; SELECT count(*) FROM two.t2;
             PRAGMA main.integrity_check; PRAGMA two.integrity_check}] ne {1 2 ok ok}} {
  error {Attached WAL-mode lifecycle lost original rows or integrity}
}
db close
finish_test
'''
    return source, ('Retain all WAL startup/header/file lifetimes, no-write idempotent mode requests with actual '
        'sync counts, all INSERT/SELECT/transaction/close/reopen operations, private-memory/anonymous/TEMP '
        'fixtures, first-statement metadata and attachment/default-schema permutations. Counterpart connections '
        'start in WAL, so WAL-file admission and initial synchronization have explicit existing-WAL goldens. '
        'Both peer reads and all originally successful inserts remain. Exclude only explicit rollback-mode '
        'transitions and dependent journal-presence observations. Native original independently retains '
        'those changes and their lock failures. Managed private pagers report the supported WAL algorithm; '
        'native memory and anonymous/TEMP selector values have separate exact goldens, with all table and '
        'transaction work unchanged. Select attached WAL before its first write and assert the complete '
        'final main/attached row counts and integrity.'), excluded
