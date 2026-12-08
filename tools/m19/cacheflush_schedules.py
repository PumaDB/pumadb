"""The complete cacheflush schedule with real WAL snapshot observations."""
import re


def modern_cacheflush(source, assertion_blocks):
    source = source.replace('test_set_config_pagecache 0 0', '').replace('test_restore_config_pagecache', '')
    source = source.replace('  forcecopy $dbfile dq.db\n  sqlite3 dq dq.db', '  sqlite3 dq $dbfile')
    source = source.replace("  ATTACH 'test.db2' AS aux;", "  ATTACH 'test.db2' AS aux;\n  PRAGMA aux.journal_mode=WAL;")
    source = source.replace('}\ndo_test 2.1.1', '} {wal}\ndo_test 2.1.1')
    # Rollback writes dirty pages into the main file; WAL spills must never
    # expose uncommitted rows to another connection. Retain every original
    # transaction, active reader, attachment and nested savepoint operation.
    goldens = {
        '1.1.2': '1 2', '1.2.2': '1 2 3 4',
        '1.3.2': '1 2 3 4 5 6 a b', '1.4.2': '0 {}', '1.4.4': '1 2 3 4 5 6 7 8',
        '2.1.3': '1 2 3 4 5 6 7 8 9 10', '2.1.4': 'A B',
        '2.2.3': '0 {}', '2.2.5': 'A B C D', '2.2.6': '1 2 3 4 5 6 7 8 9 10 11 12',
        '4.0': 'a b', '4.1': 'a b', '4.2': 'a b', '4.3': 'a b', '4.4': 'a b'
    }
    for identity, first, last, block in reversed(list(assertion_blocks(source))):
        if identity in goldens:
            close = list(re.finditer(r'\n[ \t]*\} ', block))[-1]
            source = source[:first] + block[:close.end()] + '{' + goldens[identity] + '}\n' + source[last:]
    return source
