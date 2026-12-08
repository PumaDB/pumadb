#!/usr/bin/env python3
"""Report the fixed M17 FTS targets without replacing the original populations."""
import argparse
import hashlib
import json
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--prefix', required=True)
    parser.add_argument('--confirmation', help='Independent complete comparison; targets must pass both histories')
    args = parser.parse_args()
    source = ROOT / 'benchmarks/results' / (args.prefix + '-summary.json')
    summary = json.loads(source.read_text())
    ledger = json.loads((ROOT / 'benchmarks/results/m17-inventory-ledger.json').read_text())
    current = {(r['family'], r['scenario']): r for r in summary['measurements']}
    confirmation = None
    if args.confirmation:
        confirmation_path = ROOT / 'benchmarks/results' / (args.confirmation + '-summary.json')
        confirmation = json.loads(confirmation_path.read_text())
        assert confirmation['currentEngineSha256'] == summary['currentEngineSha256']
        confirm_rows = {(r['family'], r['scenario']): r for r in confirmation['measurements']}
    targets = [r for r in ledger['measurements'] if r['initialTarget']
               and r['primaryOwner'] in ('M17.6', 'M17.7', 'M17.8')]
    assert len(targets) == 57
    rows = []
    for target in targets:
        row = current.get((target['family'], target['scenario']))
        if row is not None:
            record = dict(owner=target['primaryOwner'], id=target['id'], **row)
            if confirmation is not None:
                record['confirmationSlowdown'] = confirm_rows[(target['family'], target['scenario'])]['slowdown']
            rows.append(record)
    text = ['# M17 FTS fixed targets: ' + args.prefix, '',
            'Slowdown is managed/native median elapsed time. Both unrounded ratios must be',
            'strictly below the threshold. Supplemental/default populations stay separate.', '',
            f"Measured {len(rows)} of 57 assigned original misses; full run population: {summary['scenarios']}.", '']
    result = dict(source=str(source.relative_to(ROOT)),
                  sourceSha256=hashlib.sha256(source.read_bytes()).hexdigest(),
                  engineSha256=summary['currentEngineSha256'],
                  originalScenarios=summary['scenarios'],
                  thresholds=summary['thresholdCounts'], owners={}, measurements=rows)
    if confirmation is not None:
        result['confirmation'] = dict(path=str(confirmation_path.relative_to(ROOT)),
                                      sha256=hashlib.sha256(confirmation_path.read_bytes()).hexdigest())
        text += ['Target closure also requires the independent ' + args.confirmation + ' history.', '']
    for owner in ('M17.6', 'M17.7', 'M17.8'):
        selected = [r for r in rows if r['owner'] == owner]
        passed = sum(max(r['slowdown'] + r.get('confirmationSlowdown', [])) < 2 for r in selected)
        result['owners'][owner] = dict(measured=len(selected), below2=passed,
                                      assigned=sum(t['primaryOwner'] == owner for t in targets))
        text += [f'## {owner}: {passed}/{len(selected)} measured targets below 2×', '',
                 '| Scenario | Before × | Current × | Managed change % | Allocation B/op before → current |' + (' Confirmation × |' if confirmation is not None else ''),
                 '| --- | ---: | ---: | ---: | ---: |' + (' ---: |' if confirmation is not None else '')]
        def pair(values, precision=3):
            return ' / '.join(f'{v:.{precision}f}' for v in values)
        for row in selected:
            text.append('| ' + row['family'] + ' / ' + row['scenario'].replace('|', '\\|')
                        + ' | ' + pair(row['baselineSlowdown']) + ' | ' + pair(row['slowdown'])
                        + ' | ' + pair(row['managedChangePercent'], 1) + ' | '
                        + pair(row['baselineAllocatedBytesPerOperation'], 0) + ' → '
                        + pair(row['allocatedBytesPerOperation'], 0) + ' |'
                        + (' ' + pair(row['confirmationSlowdown']) + ' |' if confirmation is not None else ''))
        text += ['']
    text += ['## Complete measured population', '', '| Threshold | Before | Current |',
             '| --- | ---: | ---: |']
    for threshold, count in summary['thresholdCounts'].items():
        text.append(f"| {threshold} | {summary['baselineThresholdCounts'][threshold]} | {count} |")
    text += ['', 'Repeated >10% managed-time or ratio flags: ' + str(len(summary['regressions'])) + '.',
             'These require attribution; a count alone does not waive a regression.', '',
             f"[Raw paired summary](../../{source.relative_to(ROOT)})", '']
    (ROOT / 'docs/performance' / ('performance-' + args.prefix + '-fts-targets.md')).write_text('\n'.join(text))
    (ROOT / 'benchmarks/results' / (args.prefix + '-fts-targets.json')).write_text(json.dumps(result, indent=2) + '\n')
    print(json.dumps(result['owners'], indent=2))


if __name__ == '__main__':
    main()
