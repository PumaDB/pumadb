#!/usr/bin/env python3
"""Reconcile M19.10 selection independently of its implemented test owners."""
import argparse
import hashlib
import json
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
STATE = ROOT / 'tests/PumaDB.SqliteParityTests/UpstreamM19'
FAMILIES = ('wal', 'e_wal', 'checkpoint', 'pager', 'btree', 'cache', 'pcache',
            'backup', 'vacuum', 'autovacuum', 'incrvacuum', 'mmap', 'integrity',
            'corrupt', 'crash', 'ioerr', 'malloc', 'lock', 'mutex', 'thread',
            'tt3_', 'savepoint')
REVIEWS = ('scope-reviews', 'query-schema-reviews', 'builtins-api-reviews',
           'mixed-source-reviews', 'manual-equivalents')
# A corrected earlier review must not shrink the independently selected
# milestone population once its storage tail has been implemented.
RETAINED_REVIEW_SELECTION = ('ext/expert/expert1.test',)


def read(name):
    return json.loads((STATE / (name + '.json')).read_text())


def records(document):
    return document.get('files', document.get('records', []))


def selection():
    inventory = json.loads((STATE.parent / 'UpstreamAudit/inventory.json').read_text())
    selected = {}

    def add(path, reason):
        selected.setdefault(path, set()).add(reason)

    for record in inventory['sqliteScripts']:
        if record.get('reviewTask') == 'M19.10':
            add(record['path'], 'original-inventory-route')
        if Path(record['path']).stem.startswith(FAMILIES):
            add(record['path'], 'storage-family')
    for name in REVIEWS:
        for row in records(read(name)):
            if 'M19.10' in json.dumps(row):
                add(row['path'], name + ':explicit-retained-tail')
    for row in inventory['sqliteSupportingFiles']:
        path = row['path']
        if row.get('reviewTask') == 'M19.10':
            add(path, 'original-supporting-file-route')
    for path in RETAINED_REVIEW_SELECTION:
        add(path, 'historical-storage-review-route')
    # Independent enumeration includes schedules buried in C drivers as well
    # as helper-only files. File presence never establishes execution coverage.
    for pattern in ('mptest/*', 'test/threadtest*.c', 'test/tt3_*.c', 'test/c/*'):
        for path in (ROOT / 'vendor/sqlite/source').glob(pattern):
            if path.is_file():
                add(path.relative_to(ROOT / 'vendor/sqlite/source').as_posix(), 'process-driver-enumeration')
    return selected


def audit():
    owners = {}
    for name in ('admission', 'manual-equivalents', 'source-boundaries', 'source-guards'):
        for row in records(read(name)):
            owners.setdefault(row['path'], []).append(dict(ledger=name,
                owner=row.get('owner'), until=row.get('until'),
                cases=len(row.get('cases', []))))
    files = []
    for path, reasons in sorted(selection().items()):
        data = (ROOT / 'vendor/sqlite/source' / path).read_bytes()
        files.append(dict(path=path, sourceSha256=hashlib.sha256(data).hexdigest(),
            lines=len(data.splitlines()), selectedBy=sorted(reasons),
            previousRecords=owners.get(path, [])))
    return dict(schemaVersion=1, milestone='M19.10', files=files,
        boundary='Selection is independent of implemented owners. Existing records may own only a prefix or omit a retained storage tail. Selection and previous-record presence are not completion credit.')


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--check', action='store_true')
    args = parser.parse_args()
    content = json.dumps(audit(), indent=2) + '\n'
    path = STATE / 'storage-selection.json'
    if args.check:
        if path.read_text() != content:
            raise ValueError('Storage source selection or prior ownership changed')
    else:
        path.write_text(content)
    print(f"Storage selection verified: {len(selection())} scripts, drivers and supporting files")


if __name__ == '__main__':
    main()
