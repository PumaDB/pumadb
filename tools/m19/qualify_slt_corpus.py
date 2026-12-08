#!/usr/bin/env python3
"""Independently reconcile every executed SLT record with immutable originals."""
import argparse
from concurrent.futures import ThreadPoolExecutor, as_completed
import gzip
import hashlib
from itertools import zip_longest
import json
from pathlib import Path

from slt_corpus import ROOT, SUITE, digest, records


def qualify(entry, corpus, output, modes):
    path = entry['path']
    data = (ROOT/corpus['root']/path).read_bytes()
    assert digest(data) == entry['sha256'], path
    originals = list(records(data))
    name = path[5:-5].replace('/', '__')
    results = []
    for mode in modes:
        folder = output/mode/name
        report = json.loads((folder/'summary.json').read_text())
        supervision = json.loads((folder/'supervision.json').read_text())
        assert report['sourceSha256'] == entry['sha256'] and report['mode'] == mode
        assert report['complete'] and report['clean'] and report['failed'] == 0 and report['fatal'] is None
        assert supervision['exitCode'] == 0 and supervision['stopped'] is None and supervision['minimumFreeFraction'] >= .20
        assert report['coverageSha256'] == entry['coverageSha256']
        assert report['processed'] == len(originals)
        for field, filename in [('engineSha256', 'PumaDB.dll'), ('workerSha256', 'PumaDB.SqliteParityWorker.dll')]:
            assert report[field] == digest((output/'bin'/filename).read_bytes()), field
        events = folder/'records.jsonl.gz'
        assert digest(events.read_bytes()) == report['eventsSha256']
        with gzip.open(events, 'rt') as stream:
            for ordinal, (source, line) in enumerate(zip_longest(originals, stream), 1):
                assert source is not None and line is not None, (path, ordinal, 'record count')
                event = json.loads(line)
                for key in ['start', 'end', 'kind', 'spanSha256']:
                    assert event[key] == source[key], (path, ordinal, key)
                assert event['ordinal'] == ordinal and event['Active'] == source['active']
                assert event['status'] == ('passed' if source['active'] else source['disposition'])
                assert event['failure'] is None
                if source['active'] and source['kind'] == 'query':
                    expected = source['expected']
                    if len(expected) == 1 and ' values hashing to ' in expected[0]:
                        count, expected_hash = expected[0].split(' values hashing to ')
                        assert event['values'] == int(count)
                    else:
                        assert event['values'] == len(expected)
                        expected_hash = hashlib.md5(''.join(v+'\n' for v in expected).encode('ascii')).hexdigest()
                    assert event['resultHash'] == expected_hash, (path, ordinal, 'original golden')
        results.append(dict(path=path, mode=mode, records=len(originals), sourceSha256=entry['sha256'],
                            eventsSha256=report['eventsSha256'], queries=report['queries'], statements=report['statements']))
    return results


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('output', type=Path)
    parser.add_argument('--mode', choices=['NORMAL', 'FULL', 'both'], default='both')
    parser.add_argument('--workers', type=int, default=4)
    args = parser.parse_args()
    corpus = json.loads((SUITE/'UpstreamM19/slt-corpus.json').read_text())
    modes = ['NORMAL', 'FULL'] if args.mode == 'both' else [args.mode]
    entries = []
    with ThreadPoolExecutor(max_workers=args.workers) as pool:
        jobs = [pool.submit(qualify, f, corpus, args.output, modes) for f in corpus['files']]
        for job in as_completed(jobs):
            entries.extend(job.result())
            if len(entries) % 100 == 0:
                print('Qualified file/mode runs:', len(entries), flush=True)
    proof = dict(schemaVersion=1, files=len(corpus['files']), modes=modes,
                 records=sum(r['records'] for r in entries), queries=sum(r['queries'] for r in entries),
                 statements=sum(r['statements'] for r in entries), complete=True,
                 inventorySha256=digest((SUITE/'UpstreamM19/slt-corpus.json').read_bytes()),
                 runs=sorted(entries, key=lambda r: (r['mode'], r['path'])))
    assert len(entries) == len(corpus['files']) * len(modes)
    (args.output/'qualification.json').write_text(json.dumps(proof, indent=2)+'\n')
    print(json.dumps({k: v for k, v in proof.items() if k != 'runs'}))


if __name__ == '__main__':
    main()
