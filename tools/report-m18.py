#!/usr/bin/env python3
"""Audit M18 threshold movement without replacing the fixed 448 identities."""
import argparse
import hashlib
import json
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
THRESHOLDS = (1.0, 1.2, 1.6, 2.0, 5.0)


def read(path):
    data = json.loads(path.read_text())
    if 'manifest' in data:
        manifest = ROOT / data['manifest']
        assert hashlib.sha256(manifest.read_bytes()).hexdigest() == data['manifestSha256']
    return data


def identity(row):
    return row['family'] + ' :: ' + row['scenario']


def counts(rows, field):
    return {f'below{t:.1f}x': sum(max(r[field]) < t for r in rows) for t in THRESHOLDS}


def movement(rows, before, after):
    result = {}
    for t in THRESHOLDS:
        gained = [r['identity'] for r in rows if max(r[before]) >= t > max(r[after])]
        lost = [r['identity'] for r in rows if max(r[before]) < t <= max(r[after])]
        result[f'below{t:.1f}x'] = dict(gained=gained, lost=lost, net=len(gained)-len(lost))
    return result


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--prefix', required=True, help='Validated report-m15-foundations paired summary prefix.')
    args = parser.parse_args()
    source = ROOT / 'benchmarks/results' / (args.prefix + '-summary.json')
    paired = read(source)
    runtime = read(ROOT / paired['manifest'])['configuration'].get('runtime', 'untiered')
    inventory = read(ROOT / 'benchmarks/results/m18-planning-inventory.json')
    starting = {identity(r): r for r in inventory['measurements']}
    assert len(starting) == 448
    rows = []
    for r in paired['measurements']:
        key = identity(r)
        original = starting[key]
        row = dict(r, identity=key, group=original['group'], planningSlowdown=original['slowdown'],
                   protectedFasterThanNative=max(original['slowdown']) < 1,
                   reviewRepeated5Percent=min(r['managedChangePercent']) > 5 or min(r['slowdownChangePercent']) > 5,
                   thresholdStatus={f'below{t:.1f}x': dict(planning=max(original['slowdown']) < t,
                       baseline=max(r['baselineSlowdown']) < t, current=max(r['slowdown']) < t) for t in THRESHOLDS})
        rows.append(row)
    assert len({r['identity'] for r in rows}) == len(rows)
    unavailable = paired.get('unavailable', [])
    missing = set(starting) - {r['identity'] for r in rows}
    if unavailable:
        assert unavailable == ['m2-vfs/canonical_path_has_moved: SQLite win32 lacks SQLITE_FCNTL_HAS_MOVED']
        assert missing == {'m2-vfs :: canonical_path_has_moved'}
    complete = len(rows) + len(unavailable) == 448
    if complete:
        assert {r['identity'] for r in rows} | missing == starting.keys()
        assert sum(r['protectedFasterThanNative'] for r in rows) == sum(max(r['slowdown']) < 1 for key,r in starting.items() if key not in missing)
    bucket_names = ('<1x', '1–<1.2x', '1.2–<1.6x', '1.6–<2x', '2–<5x', '>=5x')
    buckets = {name: 0 for name in bucket_names}
    for row in rows:
        index = next((i for i, t in enumerate(THRESHOLDS) if max(row['slowdown']) < t), 5)
        buckets[bucket_names[index]] += 1
    result = dict(kind='m18-threshold-ledger', source=str(source.relative_to(ROOT)),
        sourceSha256=hashlib.sha256(source.read_bytes()).hexdigest(), scenarios=len(rows), complete448=complete,
        populationCount=len(rows)+len(unavailable), unavailable=unavailable,
        runtimePolicy=runtime, countsQualifyOriginalGate=complete and runtime == 'untiered',
        planningComparisonCaveat='Planning is the retained untiered M14 history; changes versus it are threshold distances, not causal implementation effects. Only matched baseline/current observations measure a candidate, and supplemental/default histories never replace the original gate.',
        rule='Both unrounded ratios strictly below each threshold. Counts are cumulative; disjoint counts use the worse ratio. Supplemental histories never enter 448. Every lost pass remains reviewable.',
        baselineEngineSha256=paired['baselineEngineSha256'], currentEngineSha256=paired['currentEngineSha256'],
        planningCounts=counts(rows, 'planningSlowdown'), baselineCounts=counts(rows, 'baselineSlowdown'),
        currentCounts=counts(rows, 'slowdown'), disjointCounts=buckets,
        pairedMovement=movement(rows, 'baselineSlowdown', 'slowdown'),
        planningMovement=movement(rows, 'planningSlowdown', 'slowdown'),
        inheritedFlags=['M17 rejected result-array reuse, separate bound join loop, sparse general virtual-column loop and blanket JIT pilots remain rejected.',
            'M14 identical-engine SQL point-read ratio flag and its AB/BA timing-drift control remain in performance-m14-async-optimization.md; do not attribute them to M18.'],
        reviewRepeated5Percent=[r['identity'] for r in rows if r['reviewRepeated5Percent']],
        measurements=rows)
    target = ROOT / 'benchmarks/results' / (args.prefix + '-ledger.json')
    target.write_text(json.dumps(result, indent=2) + '\n')
    print(json.dumps({k: result[k] for k in ('scenarios', 'complete448', 'baselineCounts', 'currentCounts', 'disjointCounts')}, indent=2))
    for t, change in result['pairedMovement'].items():
        print(t, 'gained', len(change['gained']), 'lost', len(change['lost']), 'net', change['net'])


if __name__ == '__main__':
    main()
