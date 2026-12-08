"""Retain journal-mode source SQL without claiming rollback-file semantics."""
import re
from pragma_schedules import rewrite_assertions


def journal_mode(source):
    excluded = {}
    first = source.index('do_test jrnlmode-1.0 {')
    last = source.index("ifcapable attach {\n  forcedelete test2.db", first)
    for identity in re.findall(r'do_test (jrnlmode-[\w.]+) ', source[first:last]):
        excluded[identity] = 'Rollback-mode selector, defensive OFF toggle, or its attached-memory setup/cleanup; no WAL API contract.'
    source = source[:first] + source[last:]
    # Preserve all original SQL mutations and populations. The unsupported
    # rollback selector is removed, not reported as a successful WAL setter.
    source = re.sub(r'PRAGMA (?:main\.|aux\.|aux2\.)?journal_mode\s*=\s*(?:persist|off|delete|truncate|memory)\s*;?', '', source, flags=re.I)
    drop = {'2.2', '2.4', '4.2', '5.10', '5.21', '6.2', '6.4', '6.8'}
    drop |= {'8.'+str(i) for i in (5,6,7,8,13,14,15,16,17,21,23,24,28,30)}
    content = {
        '2.1': ('    list [file exists', '    execsql {SELECT * FROM abc; SELECT * FROM def}\n', '1 2 3 4 5 6'),
        '5.11': ('    list \\\n', '    execsql {SELECT count(*) FROM t1; SELECT count(*) FROM t2; SELECT count(*) FROM t3}\n', '32 32 32'),
        '6.5': ('      file exists', '      execsql {SELECT * FROM t4}\n', '1 2 3 4'),
        '6.9': ('      file exists', '      execsql {SELECT * FROM t4}\n', '1 2 3 4 1 2'),
    }
    for number, table in ((12,'t1'),(13,'t1'),(14,'t2'),(15,'t2'),(16,'t3'),(17,'t3'),(18,'t1'),(19,'t1'),(22,'t1')):
        marker = ('    expr ' if number in (12,14) else
                  '    set journalsize ' if number in (16,18) else
                  '    set sz ' if number in (17,19) else
                  '    list ' if number == 22 else '    file size ')
        content['5.'+str(number)] = (marker,
            f'    execsql {{SELECT count(*) FROM {table} WHERE length(a)=1000 AND length(b)=1000 AND length(c)=1000}}\n', '32')

    def rewrite(identity, block):
        number = identity.removeprefix('jrnlmode-')
        if number in drop:
            excluded[identity] = 'Only rollback-journal file existence/extent or an unsupported rollback journal-mode transition; surrounding complete SQL remains.'
            return ''
        if number in content:
            marker, replacement, expected = content[number]
            assert block.count(marker) == 1, identity
            block = block[:block.index(marker)] + replacement + '} {' + expected + '}\n'
        if number in {'5.1','5.8','6.1','7.1','9.2'}:
            expected = {'5.1':'','5.8':'','6.1':'','7.1':'5','9.2':'exclusive'}[number]
            block = re.sub(r'\}\s*\{[^{}]*\}\s*$', '} {'+expected+'}\n', block)
        if number == '5.3': block = block.replace('} {persist -1}', '} {-1}')
        if number == '7.2': block = block.replace('file size test.db', 'db eval {PRAGMA wal_checkpoint(TRUNCATE)}; file size test.db')
        return block
    source = re.sub(r'(do_execsql_test jrnlmode-[\w.]+) +\{', r'\1 {', source)
    source = rewrite_assertions(source, rewrite)
    return source, ('Reviewed all 585 lines. Retain all independent ordinary SQL, attached-database transactions, '
        'cache-one auto-vacuum truncation, every 32-row three-by-1000-byte BLOB population in all three databases, '
        'all nine original update/commit sequences, supported journal_size_limit getters/setters, user_version, '
        'TEMP close and all exclusive/normal locking and transaction operations. Replace rollback-file-only '
        'observations in mixed workload assertions with complete original row/count/length checks; pure journal '
        'file observations and unsupported journal-mode selectors have explicit excluded identities. The '
        'original native run independently retains all journal modes and physical limits. The 1024-byte final '
        'main extent is observed after a real WAL checkpoint; no rollback-file existence/size is fabricated.'), excluded
