"""Validate process-owned native values before hashing assertion metadata."""
import hashlib
import json
import re

from admission import ROOT, require


def tokenizer_pointer(events):
    """Keep the native execution intact; canonicalize only its owned pointer.

    The original Tcl interpolates sqlite3_tokenizer_module* into case 1.4.1.
    ASLR changes that assertion's command between processes. Both independent
    lookups and the executed registration must agree before its hash is stable.
    """
    source = ROOT / 'vendor/sqlite/source/test/fts3atoken2.test'
    require(hashlib.sha256(source.read_bytes()).hexdigest() ==
            'd12526feae88398a452f6bdbe390b3df048a96774c9cba32f4c856005282445b',
            'Native tokenizer source drift')
    calls = (5, 6, 13, 14, 15)
    quote_sql = 'SELECT quote( fts3_tokenizer($bound) )'
    blob_sql = 'SELECT fts3_tokenizer($bound) '
    parameters = [dict(Name='$bound', Value=dict(Type='text-utf8', Value='73696D706C65'))]
    starts, rows, ended, assertions, result = set(), set(), set(), [], []
    pointer = None
    target = 'fts3atoken2-1.4.1'

    def registration(value):
        return "\n    SELECT typeof( fts3_tokenizer('mytok2', " + value + ") );\n  "

    for event in events:
        kind, identity = event['kind'], event['id']
        if kind in ('sql-start', 'typed-row', 'sql-end'):
            detail = json.loads(event['detail'])
            call = detail['call']
            if call in calls:
                require(identity == (target if call == 15 else ''), 'Native tokenizer call identity drift')
                if kind == 'sql-start':
                    require(call not in starts and len(ended) == calls.index(call),
                            'Native tokenizer call order or duplicate drift')
                    wanted = (registration(pointer) if call == 15 else
                              quote_sql if call in (5, 13) else blob_sql)
                    require(detail['connection'] == 'db' and detail['sql'] == wanted and
                            bytes.fromhex(detail['sqlHex']).decode() == wanted and
                            detail['parameters'] == ([] if call == 15 else parameters),
                            'Native tokenizer SQL or binding drift')
                    starts.add(call)
                elif kind == 'typed-row':
                    require(call in starts and call not in rows and call not in ended and len(detail['row']) == 1,
                            'Native tokenizer row population drift')
                    cell = detail['row'][0]
                    if call in (5, 13):
                        require(detail['columns'] == ['quote( fts3_tokenizer($bound) )'] and
                                cell['Type'] == 'text-utf8', 'Native tokenizer quote type drift')
                        literal = bytes.fromhex(cell['Value']).decode()
                        require(re.fullmatch(r"X'[0-9A-F]{16}'", literal) and int(literal[2:-1], 16) != 0,
                                'Invalid native tokenizer pointer')
                        if pointer is None:
                            pointer = literal
                        require(literal == pointer, 'Native tokenizer pointer changed between lookups')
                    elif call in (6, 14):
                        require(detail['columns'] == ['fts3_tokenizer($bound)'] and
                                cell == dict(Type='blob', Value=pointer[2:-1]),
                                'Native tokenizer blob differs from quoted pointer')
                    else:
                        require(detail['columns'] == ["typeof( fts3_tokenizer('mytok2', " + pointer + ") )"] and
                                cell == dict(Type='text-utf8', Value='626C6F62'),
                                'Native tokenizer registration result drift')
                    rows.add(call)
                else:
                    require(call in rows and call not in ended and detail['tclCode'] == 0 and
                            int(detail['extended']) == 0 and not detail['error'],
                            'Native tokenizer lookup or registration failed')
                    ended.add(call)
        elif identity == target and kind in ('assertion-start', 'assertion-end'):
            detail = json.loads(event['detail'])
            require(kind == ('assertion-start' if not assertions else 'assertion-end') and len(assertions) < 2 and
                    ended == set(calls[:4] if kind == 'assertion-start' else calls) and
                    detail['command'] == 'execsql {' + registration(pointer) + '} db' and
                    detail['expected'] == 'blob' and detail['line'] == 95 and
                    event['status'] == ('' if kind == 'assertion-start' else 'passed'),
                    'Native tokenizer assertion does not own the observed pointer')
            assertions.append(kind)
            detail['command'] = 'execsql {' + registration("X'${NATIVE_FTS3_SIMPLE_POINTER}'") + '} db'
            event = event | dict(detail=json.dumps(detail))
        result.append(event)
    require(ended == set(calls) and len(assertions) == 2, 'Incomplete native tokenizer pointer proof')
    return result
