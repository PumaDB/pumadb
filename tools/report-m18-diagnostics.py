#!/usr/bin/env python3
"""Compare M18 build-only work counts and preserve inclusive phase observations."""
import argparse
import hashlib
import json
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]


def load(prefix):
    path = ROOT / 'benchmarks/results' / (prefix + '-manifest.json')
    proof = json.loads(path.read_text())
    assert proof['complete']
    for run in proof['runs']:
        for name, sha in run['reports'].items():
            assert hashlib.sha256((ROOT / name).read_bytes()).hexdigest() == sha, name
    return proof, dict(path=str(path.relative_to(ROOT)), sha256=hashlib.sha256(path.read_bytes()).hexdigest())


def report(prefix, case, suffix=''):
    return json.loads((ROOT / 'benchmarks/results' / (prefix + '-' + case + suffix + '.json')).read_text())


def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument('--baseline', required=True)
    p.add_argument('--current', required=True)
    p.add_argument('--prefix', required=True)
    a = p.parse_args()
    before, bp = load(a.baseline)
    after, ap = load(a.current)
    assert before['harnessSha256'] == after['harnessSha256']
    assert before['nativeFiles'] == after['nativeFiles']
    assert [r['case'] for r in before['runs']] == [r['case'] for r in after['runs']]
    observations = []
    for br, ar in zip(before['runs'], after['runs']):
        assert br['selection'] == ar['selection']
        case = br['case']
        b, c = [report(prefix, case) for prefix in (a.baseline, a.current)]
        assert len(b['measurements']) == len(c['measurements'])
        for x, y in zip(b['measurements'], c['measurements']):
            for key in ('workload', 'phase', 'sql', 'expectedHash', 'expectedRows', 'checksum', 'metadataHash', 'operationsPerRepeat'):
                assert x.get(key) == y.get(key), (case, key)
        bw, cw = [report(prefix, case, '-work')['counters'] for prefix in (a.baseline, a.current)]
        conserved = ('RecordDecodes', 'DecodedFields', 'CursorSeeks', 'JoinFrames', 'OwnedRows',
                     'AggregateSteps', 'AggregateInverses', 'CoveringRowMaps', 'VirtualArgumentCells')
        for key in conserved:
            assert bw[key] == cw[key], (case, key, bw[key], cw[key])
        phase = []
        prepared = [report(prefix, case, '-preparation')['measurements'] for prefix in (a.baseline, a.current)]
        maps = [{(r['Input'], r['Sql']):r for r in rows} for rows in prepared]
        assert maps[0].keys() == maps[1].keys()
        for key, bq in maps[0].items():
            cq = maps[1][key]
            assert bq['Preparations'] == cq['Preparations']
            phase.append(dict(input=key[0], sql=key[1], preparations=bq['Preparations'],
                counts={k: [bq['Counts'].get(k, 0), cq['Counts'].get(k, 0)] for k in sorted(bq['Counts'].keys() | cq['Counts'].keys())},
                baselineWarmPhases=bq['WarmPhaseTotals'], currentWarmPhases=cq['WarmPhaseTotals']))
        observations.append(dict(case=case, preservedInputCounters=list(conserved),
            counters={k:[bw[k], cw[k]] for k in bw}, preparation=phase,
            baselineInclusivePhases=report(a.baseline, case, '-detail'), currentInclusivePhases=report(a.current, case, '-detail')))
    result = dict(kind='m18-work-attribution', baseline=bp, current=ap,
        baselineCleanEngineSha256=before['cleanEngineSha256'], currentCleanEngineSha256=after['cleanEngineSha256'],
        caveat=before['scope'], cases=len(observations), observations=observations)
    target = ROOT / 'benchmarks/results' / (a.prefix + '-work-summary.json')
    target.write_text(json.dumps(result, indent=2) + '\n')
    print(len(observations), 'matched cases; all input/ownership/argument counter invariants preserved')


if __name__ == '__main__':
    main()
