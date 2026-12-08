#!/usr/bin/env python3
"""Validate mixed-source dispositions without granting execution credit.

Each source keeps an immutable whole-file hash and every recorded native
assertion identity. Owned entries must resolve to an actual named WAL owner.
Routed contracts remain pending in their specific later milestone.
"""
import collections
import hashlib
import json
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
STATE = ROOT / 'tests/PumaDB.SqliteParityTests/UpstreamM19'


def check():
    review = json.loads((STATE / 'mixed-source-reviews.json').read_text())
    manual = json.loads((STATE / 'manual-equivalents.json').read_text())
    owners = {}
    for source in manual['files']:
        for case in source['cases']:
            key = (source['path'], case['id'], case.get('occurrence', 1))
            owners.setdefault(key, []).append((source, case))
    paths = set()
    counts = collections.Counter()
    for source in review['files']:
        path = source['path']
        assert path not in paths, path
        paths.add(path)
        original = (ROOT / 'vendor/sqlite/source' / path).resolve()
        assert original.is_relative_to(ROOT / 'vendor/sqlite/source')
        body = original.read_bytes()
        assert hashlib.sha256(body).hexdigest() == source['sourceSha256'], path
        assert source['reviewedLines'] == len(body.splitlines()), path
        assert source['review'] and source['conditionalRemainders'], path
        identities = set()
        for case in source['assertions']:
            key = (path, case['id'], case['occurrence'])
            assert key not in identities, key
            identities.add(key)
            kind = case['disposition']
            assert kind in ('owned', 'counterpart', 'routed', 'scope-exclusion', 'fixture-only'), key
            assert case['reason'], key
            counts[kind] += 1
            if kind == 'owned':
                matches = owners.get(key, [])
                assert len(matches) == 1, (key, 'Missing/ambiguous owner')
                owner, item = matches[0]
                assert owner['owner'] == case['owner'], key
                assert item['commandSha256'] == case['commandSha256'], key
                assert item['originalExpected'] == case['originalExpected'], key
                assert {p['durability'] for p in item['parameters']} == {'Normal', 'Full'}, key
                assert case['managedTests'] == [p['managedTest'] for p in item['parameters']], key
            elif kind == 'routed':
                assert case['milestone'] in ('M19.5', 'M19.6', 'M19.7', 'M19.8', 'M19.9', 'M19.10', 'M19.12', 'M19.13', 'M19.14'), key
            elif kind == 'counterpart':
                # A named public-API counterpart is distinct from an original
                # renderer/ABI assertion. It does not invent original IDs.
                body = (ROOT / case['owner']).read_text()
                assert case['methods'] and case['originalAssertionCredit'] == 0, key
                assert case['remainingBoundary'], key
                for method in case['methods']:
                    assert method + '(' in body, (key, method)
        assert len(identities) == source['recordedAssertions'], path
    summary = dict(reviewedSources=len(paths), dispositions=dict(sorted(counts.items())),
                   passingAssertionsAdded=0, excludedAssertionsAdded=0)
    assert summary == review['summary']
    return summary


if __name__ == '__main__':
    print(json.dumps(check(), indent=2))
