#!/usr/bin/env python3
"""Preserve primary and follow-up flags without replacing the final population."""
import argparse
import hashlib
import json
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
RESULTS = ROOT / 'benchmarks/results'


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def percent(before, current):
    return [100 * (a / b - 1) for b, a in zip(before, current)]


def flags(time, ratio):
    return {str(t): min(time) > t or min(ratio) > t for t in (5, 10, 30)}


def fmt(values):
    return ' / '.join(f'{v:+.2f}%' for v in values)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--host', choices=('macos', 'windows', 'linux'), required=True)
    args = parser.parse_args()
    prefix = 'm21-final-' + args.host + '-'
    inputs = {}

    def read(path, digest=None):
        path = ROOT / str(path).replace('\\', '/')
        actual = sha(path)
        if digest is not None:
            assert actual == digest, path
        inputs[path.relative_to(ROOT).as_posix()] = actual
        return json.loads(path.read_text())

    def runs(manifest):
        assert manifest.get('completedUtc') or manifest.get('complete')
        result = []
        for run in manifest['runs']:
            for item in run.get('reports', [run] if 'path' in run else []):
                result.append((run, read(item['path'], item['sha256'])))
        return result

    summaries, cold, providers, lookups, isolated = {}, {}, {}, {}, {}
    for path in sorted(RESULTS.glob(prefix + '*-summary.json')):
        data = read(path)
        manifest = read(data['manifest'], data['manifestSha256'])
        runs(manifest)
        if data.get('kind') == 'm17-first-execution':
            rows = []
            for row in data['measurements']:
                for phase, field in (('firstPrepare', 'FirstPrepare'), ('cold', 'Cold')):
                    before, current = row['baseline' + field], row['current' + field]
                    time = percent([r['managedMs'] for r in before], [r['managedMs'] for r in current])
                    ratio = percent([r['slowdown'] for r in before], [r['slowdown'] for r in current])
                    rows.append(dict(family=row['family'], scenario=row['workload'] + ' / ' + phase,
                        baseline=before, current=current, managedChangePercent=time,
                        slowdownChangePercent=ratio, flags=flags(time, ratio)))
            cold[path.stem] = rows
        else:
            for row in data['measurements']:
                row['flags'] = flags(row['managedChangePercent'], row['slowdownChangePercent'])
            summaries[path.stem] = data['measurements']
    for path in sorted(RESULTS.glob(prefix + '*provider*-manifest.json')):
        data = read(path)
        if not data.get('engineComparison'):
            continue
        runs(data)
        assert len(data['rows']) == 13
        providers[path.stem] = data['rows']
    for path in sorted(RESULTS.glob(prefix + '*-review.json')):
        if path.name == prefix + 'regression-review.json':
            continue
        data = read(path)
        if 'scenarioCount' not in data or 'rows' not in data:
            continue
        runs(read(data['manifest'], data['manifestSha256']))
        lookups[path.stem] = data['rows']
    for path in sorted(RESULTS.glob(prefix + 'isolated-*-manifest.json')):
        data = read(path)
        if data.get('kind') != 'm18-isolated-lifecycle':
            continue
        raw = runs(data)
        rows = []
        for phase, comparison in data['comparisons'].items():
            before, current = comparison['baseline'], comparison['current']
            time = percent([r['managedMs'] for r in before], [r['managedMs'] for r in current])
            ratio = percent([r['slowdown'] for r in before], [r['slowdown'] for r in current])
            rows.append(dict(phase=phase, baseline=before, current=current,
                managedChangePercent=time, slowdownChangePercent=ratio, flags=flags(time, ratio)))
        for phase in ('prepare', 'execute'):
            by_role = {role: [next(row for run, report in raw if run['role'] == role and run['repeat'] == repeat
                    for row in report['measurements'] if row['phase'] == phase)
                for repeat in (1, 2)] for role in ('baseline', 'current')}
            before, current = by_role['baseline'], by_role['current']
            time = percent([r['managed']['elapsedMs'] for r in before], [r['managed']['elapsedMs'] for r in current])
            ratio = percent([r['slowdown'] for r in before], [r['slowdown'] for r in current])
            rows.append(dict(phase='warm-' + phase, baseline=before, current=current,
                managedChangePercent=time, slowdownChangePercent=ratio, flags=flags(time, ratio)))
        isolated[path.stem] = dict(configuration=data['configuration'], rows=rows)
    primary_name = prefix + ('v2' if args.host == 'windows' else 'v1') + '-full-summary'
    primary = summaries[primary_name]
    assert len(primary) == (447 if args.host == 'windows' else 448)
    movements = {str(t): {direction: [r for r in primary if
        (max(r['slowdown']) < t <= max(r['baselineSlowdown']) if direction == 'gained' else
         max(r['baselineSlowdown']) < t <= max(r['slowdown']))]
        for direction in ('gained', 'lost')} for t in (1, 1.2, 1.6, 2, 5)}
    result = dict(host=args.host, rule='All flags and lost passes remain in primary observations. '
        'Follow-ups, isolated histories and diagnostic ablations cannot replace them or establish '
        'a production gain. Cold native denominators and default tier transitions require interpretation; '
        'no flag is automatically waived here.', primaryFlags=[r for r in primary if r['flags']['5']],
        thresholdMovements=movements, summarySets=summaries, coldSets=cold,
        providerSets=providers, lookupControls=lookups, isolatedLifecycle=isolated, inputs=inputs)
    destination = RESULTS / (prefix + 'regression-review.json')
    destination.write_text(json.dumps(result, indent=2) + '\n')
    lines = [f'# M21 final {args.host} regression evidence', '', result['rule'], '',
        'See the [final assessment](performance-m21-final.md) for source attribution and dispositions. '
        f'The [receipt](../../benchmarks/results/{destination.name}) retains every input hash, '
        'phase, absolute time, allocation and gained/lost threshold identity.', '',
        '## Primary 448 screening flags', '', '| Scenario | Managed-time change | Ratio change |',
        '| --- | ---: | ---: |']
    for row in result['primaryFlags']:
        label = (row['family'] + ' / ' + row['scenario']).replace('|', '\\|')
        lines.append(f"| {label} | {fmt(row['managedChangePercent'])} | {fmt(row['slowdownChangePercent'])} |")
    lines += ['', '## All throughput observations', '',
        '| Series | Cases | Repeated >5% | >10% | >30% |', '| --- | ---: | ---: | ---: | ---: |']
    for name, rows in summaries.items():
        numbers = [sum(r['flags'][str(t)] for r in rows) for t in (5, 10, 30)]
        lines.append(f"| {name} | {len(rows)} | " + ' | '.join(map(str, numbers)) + ' |')
    lines += ['', '## Follow-up and identical-binary flags', '',
        'Each unfavorable later observation is retained below, including flags introduced by '
        'a follow-up. Diagnostic build comparisons are labelled as such in their provenance.', '',
        '| Series / scenario | Managed-time change | Ratio change |', '| --- | ---: | ---: |']
    for name, rows in summaries.items():
        if name == primary_name:
            continue
        for row in rows:
            if row['flags']['5']:
                label = (name + ' / ' + row['scenario']).replace('|', '\\|')
                lines.append(f"| {label} | {fmt(row['managedChangePercent'])} | {fmt(row['slowdownChangePercent'])} |")
    for name, rows in providers.items():
        for row in rows:
            if row['repeated5PercentFlag']:
                lines.append(f"| {name} / {row['scenario']} | {fmt([100*v for v in row['timeChange']])} | {fmt([100*v for v in row['ratioChange']])} |")
    for name, rows in lookups.items():
        for row in rows:
            if row['repeated5PercentFlag']:
                lines.append(f"| {name} / {row['scenario']} | {fmt(row['timeChangePercent'])} | {fmt(row['ratioChangePercent'])} |")
    lines += ['', '## Isolated original SQL lifecycle', '',
        'Original work, result checks, warmups and samples are retained; one SQL per process '
        'removes earlier family history. All cold ratios remain in the receipt, including '
        'native-denominator flags when managed time is stable.', '',
        '| Runtime / SQL | First-prepare time change | First-complete time change | Warm-prepare time change | Warm-execute time change |',
        '| --- | ---: | ---: | ---: | ---: |']
    for data in isolated.values():
        config = data['configuration']
        rows = {r['phase']:r for r in data['rows']}
        lines.append(f"| {config['runtime']} / {config['case']} | " +
            ' | '.join(fmt(rows[p]['managedChangePercent']) for p in ('firstPrepare', 'cold', 'warm-prepare', 'warm-execute')) + ' |')
    (ROOT / 'docs/performance' / ('performance-' + prefix + 'regression-review.md')).write_text('\n'.join(lines) + '\n')
    print(json.dumps(dict(host=args.host, primaryFlags=len(result['primaryFlags']), summarySets=len(summaries),
        lookupControls=len(lookups), isolatedLifecycle=len(isolated)), indent=2))


if __name__ == '__main__':
    main()
