#!/usr/bin/env python3
"""Check complete optional-source reviews without giving them execution credit."""
import hashlib
import json
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
STATE = ROOT / 'tests/PumaDB.SqliteParityTests/UpstreamM19'


def check():
    review = json.loads((STATE / 'source-boundaries.json').read_text())
    corpus = json.loads((STATE / 'corpus.json').read_text())
    profiles = [dict(name=p['name'], binarySha256=p['binarySha256'], sourceId=p['sourceId'],
                     compileOptions=p['compileOptions']) for p in corpus['profiles']]
    assert review['profiles'] == profiles, 'Frozen profile drift reopens source review'
    product = [p for p in profiles if p['name'] in ('default', 'enabled')]
    assert len(product) == 2
    for profile in product:
        options = {row[0] for row in profile['compileOptions']}
        assert not {'ENABLE_CARRAY', 'ENABLE_STMTVTAB', 'ENABLE_NORMALIZE'} & options
    paths = set()
    for source in review['files']:
        path = source['path']
        assert path not in paths, 'Duplicate source review'
        paths.add(path)
        original = (ROOT / 'vendor/sqlite/source' / path).resolve()
        assert original.is_relative_to(ROOT / 'vendor/sqlite/source')
        data = original.read_bytes()
        digest = hashlib.sha256(data).hexdigest()
        assert source['sourceSha256'] == digest, 'Source drift reopens review: ' + path
        assert source['reviewedSpan'] == dict(startLine=1, endLine=len(data.splitlines()), sha256=digest)
        assert source['disposition'] == 'reviewed-scope-exclusion'
        assert source['dependency'] and source['reason'] and source['assertionScope']
        assert source['independentRetainedAssertions'] == [], 'Mixed sources require assertion-level owners'
        assert source['passingAssertionsAdded'] == source['excludedAssertionsAdded'] == 0
    assert review['summary'] == dict(reviewedSources=len(paths), passingAssertionsAdded=0, excludedAssertionsAdded=0)
    return review['summary']


if __name__ == '__main__':
    print(json.dumps(check(), indent=2))
