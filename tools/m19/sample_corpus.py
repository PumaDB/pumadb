#!/usr/bin/env python3
"""Inventory every acquired sample, original selftest and query companion."""
import hashlib
import json
from pathlib import Path
import re
import shutil
import sqlite3
import tempfile

ROOT = Path(__file__).resolve().parents[2]
SUITE = ROOT / 'tests/PumaDB.SqliteParityTests'


def inventory():
    acquired = json.loads((SUITE / 'UpstreamM19/test-dbs-sources.json').read_text())
    root = ROOT / 'artifacts/m19-implementation/corpora/test-dbs' / acquired['snapshot']
    files = []
    for source in acquired['files']:
        name = source['path']
        path = root / name
        assert hashlib.sha256(path.read_bytes()).hexdigest() == source['sha256'], name
        entry = dict(path=name, sha256=source['sha256'], bytes=source['bytes'])
        if name.startswith('rbu/'):
            entry.update(disposition='excluded', reason='Optional RBU extension and its update scripts; source databases remain included.')
        elif name.endswith('.db-wal'):
            entry.update(disposition='companion', owner=name[:-4], reason='Original WAL is copied alongside its database before either engine opens it.')
        elif name.endswith('.db'):
            entry.update(disposition='execute', cases=[])
            if 'corrupt/' in name:
                entry['cases'] = [dict(id='corrupt-schema', sql='SELECT * FROM sqlite_schema', expectedError=11),
                                  dict(id='corrupt-table', sql='SELECT * FROM t1', expectedError=11)]
                entry['review'] = 'Original malformed schema and leaf pages; dump/reverse salvage is a shell command, outside the library API.'
            else:
                with tempfile.TemporaryDirectory(prefix='pumadb-sample-') as temporary:
                    copy = Path(temporary) / path.name
                    shutil.copyfile(path, copy)
                    wal = path.with_name(path.name + '-wal')
                    if wal.exists():
                        shutil.copyfile(wal, copy.with_name(copy.name + '-wal'))
                        entry['walSha256'] = hashlib.sha256(wal.read_bytes()).hexdigest()
                    connection = sqlite3.connect(str(copy))
                    schema = connection.execute('SELECT type,name,tbl_name,sql FROM sqlite_schema ORDER BY name').fetchall()
                    entry['schema'] = schema
                    entry['pageSize'] = connection.execute('PRAGMA page_size').fetchone()[0]
                    entry['encoding'] = connection.execute('PRAGMA encoding').fetchone()[0]
                    if any(row[1] == 'selftest' for row in schema):
                        for tno, op, cmd, ans in connection.execute('SELECT tno,op,cmd,ans FROM selftest ORDER BY tno'):
                            entry['cases'].append(dict(id=f'selftest-{tno}', op=op, sql=cmd, expected=ans))
                    else:
                        entry['cases'].append(dict(id='integrity', sql='PRAGMA integrity_check', expected='ok'))
                        for kind, table, _, ddl in schema:
                            if kind == 'table' and not table.startswith('sqlite_'):
                                quoted = '"' + table.replace('"', '""') + '"'
                                entry['cases'].append(dict(id='scan-' + table, sql='SELECT * FROM ' + quoted + ' NOT INDEXED', digest=True))
                    connection.close()
                if name == 'ssb-small.db':
                    script = (root / 'ssb-queries.txt').read_text()
                    for number, sql in re.findall(r'/\* (Q[\d.]+) \*/\s*(.*?;)', script, re.S):
                        entry['cases'].append(dict(id=number, sql=sql, digest=True, companion='ssb-queries.txt'))
            for case in entry['cases']:
                case['sqlSha256'] = hashlib.sha256(case['sql'].encode()).hexdigest()
        else:
            entry.update(disposition='companion', reason={
                'selftest.txt': 'All eleven .open/.selftest targets execute their full embedded selftest tables; .quit is shell control.',
                'ssb-queries.txt': 'All thirteen original queries execute against ssb-small.db; .timer/.stat/.eqp are shell instrumentation.',
                'build-ssb.txt': 'Acquisition/generation recipe for the already pinned ssb-small.db, not SQL assertions.',
                'corrupt/corrupt001-readme.txt': 'Original corruption recipe and shell dump intent; the original corrupt image executes with corruption assertions.'}[name])
        files.append(entry)
    return dict(schemaVersion=1, root=str(root.relative_to(ROOT)), snapshot=acquired['snapshot'], files=files)


if __name__ == '__main__':
    output = SUITE / 'UpstreamM19/sample-corpus.json'
    result = inventory()
    output.write_text(json.dumps(result, indent=2) + '\n')
    print(json.dumps(dict(files=len(result['files']), cases=sum(len(f.get('cases', [])) for f in result['files']))))
