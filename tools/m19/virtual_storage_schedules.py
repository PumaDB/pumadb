"""Previously omitted malformed-catalog tails of the public module fixtures."""
from port_builtins_api_schedules import modern_source as api_source, assertion_blocks


def virtual_one(original):
    source, note = api_source('vtab1', original)
    marker = '# Raw standalone sqlite3_declare_vtab receiver or malformed-schema injection; see exact M19.10/profile review.\n'
    originals = [block for identity, _, _, block in assertion_blocks(original)
                 if identity == 'vtab1.10-2' or identity == 'vtab1-17.2' or
                 identity == 'vtab1-17.1' and '%s%s' in block]
    assert len(originals) == source.count(marker) == 3
    for block in originals:
        replacement = ('# Standalone raw declare_vtab misuse has no managed module receiver.\n'
                       if 'vtab1.10-2' in block else block)
        source = source.replace(marker, replacement, 1)
    excluded = {'vtab1.10-2': 'Standalone sqlite3_declare_vtab on a native connection outside xCreate/xConnect has no managed receiver. VirtualTable.Declaration belongs to an actual module instance; all real constructor/declaration paths remain.'}
    note += ' Restore both exact malformed-schema assertions: writable_schema inserts the original INSERT INTO "%s%s" VALUES(1) catalog SQL, the echo constructor must fail, and the later DELETE removes only that corrupt entry. The intervening full savepoint/echo_v2 schedule remains. No printf interpretation, accepted corrupt constructor or omitted cleanup is allowed.'
    return source, note, excluded
