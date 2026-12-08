#!/usr/bin/env python3
"""Inventory immutable SLT originals and reconcile the old projected owners.

No SQL or golden is generated here. Lines and byte-span hashes refer to the
acquired source, including SQLite-inactive records and control/setup records.
"""
from collections import Counter, defaultdict
import hashlib
import json
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
SUITE = ROOT / 'tests/PumaDB.SqliteParityTests'
PIN = 'db57eba95d7c412bb413da5480c8be24109a8faf'


def digest(data):
    return hashlib.sha256(data).hexdigest()


def records(data):
    lines = data.decode('utf-8').splitlines(keepends=True)
    i, threshold, halted = 0, 8, False
    while i < len(lines):
        if not lines[i].strip() or lines[i].startswith('#'):
            i += 1
            continue
        start = i
        block = []
        while i < len(lines) and lines[i].strip():
            if not lines[i].startswith('#'):
                block.append(lines[i].rstrip('\r\n'))
            i += 1
        guards, skip = [], False
        while block[0].split()[0] in ('skipif', 'onlyif'):
            guard = block.pop(0).split('#')[0].split()
            assert len(guard) == 2, (start, guard)
            guards.append(guard)
            match = guard[1].lower() == 'sqlite'
            skip |= match if guard[0] == 'skipif' else not match
        header = block[0].split('#')[0].split()
        kind, sql, expected = header[0], '', []
        active = not skip and not halted
        reason = 'after-halt' if halted else 'sqlite-conditional' if skip else 'active'
        if kind == 'hash-threshold':
            if active:
                threshold = int(header[1])
        elif kind == 'halt':
            if active:
                halted = True
        elif kind == 'statement':
            assert header[1] in ('ok', 'error')
            sql = '\n'.join(block[1:])
        elif kind == 'query':
            split = block.index('----') if '----' in block else len(block)
            sql, expected = '\n'.join(block[1:split]), block[split+1:]
        else:
            raise ValueError((start+1, header))
        yield dict(start=start+1, end=i, kind=kind, header=header,
                   active=active, disposition=reason, guards=guards,
                   threshold=threshold, sql=sql, expected=expected,
                   spanSha256=digest(''.join(lines[start:i]).encode()))


def signature(record):
    # Projected headers retain the original labels and SQL. Source line numbers
    # are not projection line numbers; identical records can legitimately recur.
    return digest(json.dumps([record['header'], record['sql'], record['expected']],
                             ensure_ascii=False, separators=(',', ':')).encode())


def inventory():
    pins = json.loads((SUITE/'UpstreamM19/slt-sources.json').read_text())
    imported = next(p for p in pins if p['revision'] == PIN)
    current = next(p for p in pins if p['label'] == 'current')
    tests = lambda p: {f['path']: f for f in p['files'] if f['path'].startswith('test/') and f['path'].endswith('.test')}
    originals, latest = tests(imported), tests(current)
    assert {p: f['sha256'] for p, f in originals.items()} == {p: f['sha256'] for p, f in latest.items()}
    selections = json.loads((SUITE/'Upstream/slt-selection.json').read_text())['files']
    by_source = defaultdict(list)
    for selection in selections:
        by_source[selection['path']].append(selection)
    files, reconciled, totals, max_hash = [], [], Counter(), 0
    for path, source in sorted(originals.items()):
        data = (ROOT/imported['root']/path).read_bytes()
        assert len(data) == source['bytes'] and digest(data) == source['sha256'], path
        rs = list(records(data))
        counts = Counter()
        lookup = defaultdict(list)
        setup = []
        for ordinal, r in enumerate(rs):
            counts['records'] += 1
            counts[r['kind']] += 1
            counts[r['disposition']] += 1
            if r['active'] and r['kind'] == 'statement':
                counts['activeStatements'] += 1
                counts['expectedErrors'] += r['header'][1] == 'error'
                setup.append(signature(r))
            if r['active'] and r['kind'] == 'query':
                counts['activeQueries'] += 1
                counts['labelledQueries'] += len(r['header']) == 4
                for value in r['expected']:
                    if ' values hashing to ' in value:
                        max_hash = max(max_hash, int(value.split()[0]))
            lookup[signature(r)].append((ordinal, r, digest('\n'.join(setup).encode())))
        owners, assigned = [], set()
        for selection in by_source[path]:
            projection = (SUITE/'Fixtures/SqlLogic'/selection['fixture']).read_bytes()
            assert digest(projection) == selection['sha256']
            projected = list(records(projection))
            selected = set(selection['lines'])
            prior = []
            for r in projected:
                if r['active'] and r['kind'] == 'statement':
                    prior.append(signature(r))
                if r['start'] not in selected:
                    continue
                matches = lookup[signature(r)]
                assert matches, (path, selection['fixture'], r['start'])
                setup_hash = digest('\n'.join(prior).encode())
                matching = [m for m in matches if m[2] == setup_hash]
                assert matching, ('setup differs', path, selection['fixture'], r['start'])
                available = [m for m in matching if m[1]['start'] not in assigned]
                assert available, ('duplicate source owner', path, selection['fixture'], r['start'])
                original = next((m for m in available if m[1]['start'] == r['start']), available[0])
                assigned.add(original[1]['start'])
                identity = path[5:-5].replace('/', '-') if path.startswith(('test/index/', 'test/random/')) else Path(path).stem
                owner = dict(owner=f'SQLiteLogic[slt:{identity}:{r["start"]}]', fixture=selection['fixture'],
                             fixtureLine=r['start'], source=path,
                             sourceLine=original[1]['start'], sourceSpanSha256=original[1]['spanSha256'],
                             sourceLines=[m[1]['start'] for m in matching],
                             sourceSpans=[m[1]['spanSha256'] for m in matching], setupSha256=setup_hash)
                owners.append(owner)
        reconciled.extend(owners)
        coverage = ''.join(f'{n+1}:{r["start"]}:{r["end"]}:{r["kind"]}:{int(r["active"])}\n' for n, r in enumerate(rs))
        files.append(dict(path=path, sha256=source['sha256'], bytes=source['bytes'],
                          counts=dict(counts), coverageSha256=digest(coverage.encode()), existingOwners=len(owners)))
        totals.update(counts)
    assert len(reconciled) == len({(r['source'], r['sourceLine']) for r in reconciled}) == 4031
    support = []
    for entry in imported['files']:
        if entry['path'] in originals:
            continue
        assert digest((ROOT/imported['root']/entry['path']).read_bytes()) == entry['sha256']
        support.append(entry)
    return dict(schemaVersion=1, revision=PIN, currentRevision=current['revision'],
                root=imported['root'], catalogAdditions=[], supportFiles=support, maximumHashedValues=max_hash,
                totals=dict(totals), files=files), reconciled


if __name__ == '__main__':
    manifest, owners = inventory()
    destination = SUITE/'UpstreamM19'
    (destination/'slt-corpus.json').write_text(json.dumps(manifest, indent=2)+'\n')
    (destination/'slt-existing-owners.json').write_text(json.dumps(owners, indent=2)+'\n')
    print(json.dumps(dict(files=len(manifest['files']), totals=manifest['totals'],
                          maximumHashedValues=manifest['maximumHashedValues'], existingOwners=len(owners))))
