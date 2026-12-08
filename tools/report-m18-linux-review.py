#!/usr/bin/env python3
"""Retain Linux losses and smaller flags under its explicit 30% review rule."""
import hashlib
import json
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
PREFIX = 'm18-final-linux-'


def main():
    folder = ROOT / 'benchmarks/results'
    sources = {}

    def load(suffix):
        path = folder / (PREFIX + suffix + '.json')
        sources[path.relative_to(ROOT).as_posix()] = hashlib.sha256(path.read_bytes()).hexdigest()
        return json.loads(path.read_text())

    ledger = load('full-ledger')
    reviews = []
    for row in ledger['measurements']:
        lost = [t for t, state in row['thresholdStatus'].items() if state['baseline'] and not state['current']]
        if not lost and not row['reviewRepeated5Percent']:
            continue
        raw = min(row['managedChangePercent'])
        ratio = min(row['slowdownChangePercent'])
        assert max(raw, ratio) <= 30, 'A significant Linux flag needs investigation: ' + row['identity']
        if raw > 5:
            assessment = 'Smaller repeated managed increase remains a watchpoint; below the Linux 30% investigation threshold. No fix or causal claim is made.'
        elif ratio > 5:
            assessment = 'Repeated ratio increase without a repeated >5% managed increase; native timing contributes. Keep both raw times and the flag.'
        else:
            assessment = 'Lost threshold pass retained. Neither raw time nor ratio increases >5% in both observations.'
        reviews.append(dict(row, lost=lost, assessment=assessment))

    histories = {name: load(name + '-summary') for name in ('common-untiered', 'common-default')}
    for name, data in histories.items():
        for row in data['measurements']:
            assert min(row['managedChangePercent']) <= 30 and min(row['slowdownChangePercent']) <= 30, (name, row['scenario'])

    result = dict(kind='m18-linux-regression-review', sourceFiles=sources, originalReviews=reviews,
        histories=histories, rule='Linux investigation threshold is repeated >30% raw or native-relative slowdown. '
        'Smaller increases are published, not declared fixed. No follow-up replaces an original threshold result.')
    (folder / (PREFIX + 'qualification.json')).write_text(json.dumps(result, indent=2) + '\n')
    lines = ['# M18 Ubuntu regression review', '', '[Final report](performance-m18.md). '
        'Original counts remain **68 / 108 / 201 / 259 / 434**, with all 448 identities present.', '',
        result['rule'], '',
        'The full matrix has no repeated >30% raw-time or ratio flag. The following table retains every '
        'lost threshold and repeated >5% flag, including smaller storage, indexed-write and FTS increases. '
        'These are not waived by improvements elsewhere.', '',
        '| Identity | Lost thresholds | Managed change % | Native-ratio change % | Assessment |',
        '| --- | --- | ---: | ---: | --- |']
    pair = lambda values: ' / '.join(f'{v:+.2f}' for v in values)
    for row in reviews:
        lines.append('| ' + row['identity'] + ' | ' + (', '.join(row['lost']) or 'None; flag') + ' | ' +
            pair(row['managedChangePercent']) + ' | ' + pair(row['slowdownChangePercent']) + ' | ' + row['assessment'] + ' |')
    lines += ['', '## Separate common-operation histories', '',
        'Both complete 28-case watchlists have no repeated >30% flag. Their smaller repeated >5% flags follow; '
        'they are kept separate from the original 448 population.', '',
        '| Runtime | Identity | Managed change % | Native-ratio change % |', '| --- | --- | ---: | ---: |']
    for name, data in histories.items():
        for row in data['measurements']:
            if min(row['managedChangePercent']) > 5 or min(row['slowdownChangePercent']) > 5:
                lines.append('| ' + name + ' | ' + row['family'] + ' :: ' + row['scenario'] + ' | ' +
                    pair(row['managedChangePercent']) + ' | ' + pair(row['slowdownChangePercent']) + ' |')
    lines += ['', '[Every original absolute time and ratio](performance-m18-final-linux-full-scenarios.md), '
        '[all threshold movements](../../benchmarks/results/m18-final-linux-full-ledger.json), '
        '[WAL companion evidence](performance-m18-final-linux-wal.md), and '
        '[machine review](../../benchmarks/results/m18-final-linux-qualification.json).']
    (ROOT / 'docs/performance/performance-m18-final-linux-regressions.md').write_text('\n'.join(lines) + '\n')
    print(len(reviews), 'Linux identities reviewed')


if __name__ == '__main__':
    main()
