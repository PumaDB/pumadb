#!/usr/bin/env python3
"""Register complete original counter schedules and bounded public-work equivalents."""
import collections
import ctypes
from tcl_runtime import library as tcl_library
import hashlib
import json
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
STATE = ROOT / 'tests/PumaDB.SqliteParityTests/UpstreamM19'
OWNER = 'tests/PumaDB.SqliteParityTests/Cases/M19CounterScheduleTests.cs'
PROBES = ROOT / 'artifacts/m19-query-schema-verification-20261024'
SOURCES = {'where4': 'missing-source-probes', 'minmax3': 'missing-source-probes',
           'collate4': 'query-schema-probes'}
sha = lambda text: hashlib.sha256(text.encode()).hexdigest()


def main():
    tcl = tcl_library()
    tcl.Tcl_CommandComplete.argtypes = [ctypes.c_char_p]
    tcl.Tcl_CommandComplete.restype = ctypes.c_int
    ledger = json.loads((STATE / 'manual-equivalents.json').read_text())
    ledger['files'] = [s for s in ledger['files'] if s['owner'] != OWNER]
    for name, folder in SOURCES.items():
        path = f'test/{name}.test'
        script = (ROOT / 'vendor/sqlite/source' / path).read_text()
        lines = script.split('\n')
        events = [json.loads(line) for line in (PROBES / folder / path / 'native/events.jsonl').read_text().splitlines()]
        assert events[-1]['kind'] == 'complete' and events[-1]['status'] == 'passed'
        assertions = [e for e in events if e['kind'] == 'assertion-end']
        assert all(e['status'] == 'passed' for e in assertions)
        counters = {}
        for e in assertions:
            body = json.loads(e['detail'])
            if 'count ' in body['command']:
                count = int(body['expected'].split()[-1])
                # The private MoveTo/Next count is not a public FullScanSteps
                # value. Use the source's intended indexed/full-scan boundary.
                if name == 'where4': bound = 7 if e['id'] == 'where4-1.2' else 0
                elif name == 'minmax3':
                    bound = 6 if e['id'] in {'minmax3-1.1.1', 'minmax3-1.2.1', 'minmax3-1.3.1', 'minmax3-1.4.1'} else (
                        1 if e['id'] in {'minmax3-1.3.2', 'minmax3-1.3.3', 'minmax3-1.4.2', 'minmax3-1.4.3'} else 0)
                else:
                    # Managed scan work counts the first visited row too:
                    # 2 + 2*10 for the unindexed cross join; 10+2 for IN;
                    # 8 + 8*8 for the deliberately unindexed natural join.
                    bound = {'collate4-2.1.1':22, 'collate4-2.1.3':22, 'collate4-2.1.4':22,
                             'collate4-2.1.6':12, 'collate4-2.2.1':72,
                             'collate4-4.3':1, 'collate4-4.4':1}.get(e['id'], count+1)
                counters[e['id']] = bound
        old = ['proc count sql {', '  set ::sqlite_search_count 0',
               '  return [concat [execsql $sql] $::sqlite_search_count]', '}']
        first = lines.index(old[0])
        assert lines[first:first + len(old)] == old
        replacement = ['set m19_counter_bounds {' + ' '.join(f'{k} {v}' for k, v in counters.items()) + '}',
            'rename do_test m19_counter_original_test',
            'proc do_test {name command expected} {',
            '  if {[dict exists $::m19_counter_bounds $name]} {set expected [lrange $expected 0 end-1]}',
            '  uplevel 1 [list m19_counter_original_test $name $command $expected]', '}',
            'proc count sql {',
            '  set data [execsql $sql]',
            '  set actual [db status step]',
            '  set bound [dict get $::m19_counter_bounds $::m19_case]',
            '  if {$actual>$bound} {error "full-scan work $actual exceeds original access bound $bound"}',
            '  return $data', '}']
        modern = '\n'.join(lines[:first] + replacement + lines[first + len(old):])
        def span(start, end):
            return dict(startLine=start, endLine=end, sha256=sha('\n'.join(lines[start-1:end])+'\n'))
        cases = []
        occurrences = collections.Counter()
        for e in assertions:
            detail = json.loads(e['detail']); identity = e['id']; occurrences[identity] += 1
            start = end = detail['line']
            while not tcl.Tcl_CommandComplete(('\n'.join(lines[start-1:end])+'\n').encode()): end += 1
            expected = detail['expected']
            if identity in counters: expected = expected.rsplit(' ', 1)[0] if ' ' in expected else ''
            cases.append(dict(id=identity, occurrence=occurrences[identity], span=span(start, end),
                commandSha256=sha(detail['command']), modernCommandSha256=sha(detail['command']),
                originalExpected=detail['expected'], modernExpected=expected,
                parameters=[dict(durability=mode, managedTest=f'M19Equivalent[{name}/{identity}/{occurrences[identity]}:{mode}]')
                            for mode in ('Normal', 'Full')]))
        ledger['files'].append(dict(path=path, sourceSha256=sha(script), owner=OWNER,
            setup=[span(1, len(script.splitlines()))], helpers=[span(first+1, first+len(old))],
            originalCount=len(cases), retainedCount=len(cases),
            guard='Complete pinned original source and every expanded assertion, including repeated IDs; WAL/NORMAL and WAL/FULL.',
            adaptation='Original native execution retains every private MoveTo/Next golden. The exact helper patch keeps all SQL, bindings, rows and fixtures and checks real public FullScanSteps bounds. Only the private count suffix is removed from modern expected rows; it is never fabricated or equated to managed work. All assertions have individual named owners.',
            patches=[dict(startLine=first+1, old=old, replacement=replacement)],
            modernSourceSha256=sha(modern), cases=cases))
    (STATE / 'manual-equivalents.json').write_text(json.dumps(ledger, indent=2)+'\n')


if __name__ == '__main__': main()
