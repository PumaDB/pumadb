#!/usr/bin/env python3
"""Verify retained benchmark evidence and render parity-feature scenario tables."""
import hashlib
import json
from pathlib import Path
import statistics

ROOT = Path(__file__).resolve().parents[1]
RESULTS = ROOT / 'benchmarks/results'
IDENTITY = ('module', 'workload', 'phase', 'durability', 'transactionProfile',
            'managedInput', 'materializesFullManagedSql')


def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def identity(row):
    return tuple(row.get(k) for k in IDENTITY)


def load_manifest(name):
    path = RESULTS / name
    manifest = json.loads(path.read_text())
    assert manifest.get('completedUtc'), path
    data = {}
    for run in manifest['runs']:
        report_path = ROOT / run['report']
        assert digest(report_path) == run['reportSha256'], report_path
        report = json.loads(report_path.read_text())
        if 'managedAssemblySha256' in report:
            assert report['managedAssemblySha256'] == run['engineSha256']
        assert all(r.get('status', 'measured') == 'measured' for r in report['measurements']), report_path
        rows = {identity(row): row for row in report['measurements']}
        assert len(rows) == len(report['measurements']), report_path
        data[run['family'], run['role'], run['repeat']] = (run, rows)
    return manifest, data


def allocation(row):
    managed = row['managed']
    for field in ('allocatedBytesPerOperation', 'allocatedBytesPerOutputRow'):
        if field in managed:
            return managed[field]
    if 'allocatedBytesPerRepeat' in managed:
        return statistics.median(managed['allocatedBytesPerRepeat']) / row.get('operationsPerRepeat', 1)
    return None


def comparisons(data, current='current'):
    results = []
    for family in dict.fromkeys(key[0] for key in data):
        _, baseline = data[family, 'baseline', 1]
        for key, original in baseline.items():
            row = {k: original[k] for k in IDENTITY if k in original}
            row.update(family=family, managedChangePercent=[], nativeChangePercent=[], slowdown=[],
                       managedMs=[], baselineMs=[], nativeMs=[], allocatedBytesPerOperation=[])
            for repeat in (1, 2):
                b_run, b_rows = data[family, 'baseline', repeat]
                c_run, c_rows = data[family, current, repeat]
                assert b_run['harnessSha256'] == c_run['harnessSha256']
                b, c = b_rows[key], c_rows[key]
                for check in ('checksum', 'stateChecksum', 'expectedHash', 'expectedRows', 'metadataHash', 'operationsPerRepeat'):
                    if check in b:
                        assert b[check] == c[check], (family, key, check)
                bm, cm = b['managed']['elapsedMs'], c['managed']['elapsedMs']
                bn, cn = b['native']['elapsedMs'], c['native']['elapsedMs']
                row['managedChangePercent'].append(100 * (cm / bm - 1))
                row['nativeChangePercent'].append(100 * (cn / bn - 1))
                row['slowdown'].append(cm / cn)
                row['managedMs'].append(cm)
                row['baselineMs'].append(bm)
                row['nativeMs'].append(cn)
                row['allocatedBytesPerOperation'].append(allocation(c))
            row['aboveTenPercentBothPairs'] = min(row['managedChangePercent']) > 10
            results.append(row)
    return results


def label(row):
    parts = [str(row[k]) for k in ('module', 'workload', 'phase', 'durability', 'transactionProfile', 'managedInput') if k in row]
    if row.get('materializesFullManagedSql'):
        parts.append('full SQL materialized')
    return ' / '.join(parts).replace('|', '\\|')


def pair(values, fmt):
    return ' / '.join(format(value, fmt) for value in values)


def table(lines, rows):
    lines.extend(['', '| Scenario | Native slowdown, two runs | Managed time change, two pairs | Managed bytes / operation |',
                  '| --- | ---: | ---: | ---: |'])
    for row in rows:
        values = row['allocatedBytesPerOperation']
        alloc = pair(values, ',.1f') if all(v is not None for v in values) else '—'
        lines.append(f"| {label(row)} | {pair(row['slowdown'], '.2f')}× | {pair(row['managedChangePercent'], '+.1f')}% | {alloc} |")


def main():
    names = ['parity-features-rechecked-controls-manifest.json', 'parity-features-rechecked-new-workloads-manifest.json',
             'parity-features-followups-manifest.json', 'parity-features-gc-manifest.json',
             'parity-features-final-controls-manifest.json', 'parity-features-allocation-fix-manifest.json']
    manifests, data = {}, {}
    for name in names:
        manifests[name], data[name] = load_manifest(name)
    controls = comparisons(data[names[0]])
    assert len(controls) == 219
    new_controls = comparisons(data[names[1]], 'final')
    followups = comparisons(data[names[2]], 'final')
    gc = comparisons(data[names[3]], 'final')
    previous = comparisons(data[names[4]])
    allocation_fix = comparisons(data[names[5]], 'rechecked')
    family_rows = []
    for family in dict.fromkeys(row['family'] for row in controls):
        rows = [row for row in controls if row['family'] == family]
        family_rows.append(dict(family=family, scenarios=len(rows),
            medianManagedChangePercent=[statistics.median(row['managedChangePercent'][i] for row in rows) for i in range(2)],
            slowdownRange=[min(min(row['slowdown']) for row in rows), max(max(row['slowdown']) for row in rows)]))
    new_features = []
    for (family, role, repeat), (_, rows) in data[names[1]].items():
        if role != 'final' or repeat != 1:
            continue
        for key, first in rows.items():
            second = data[names[1]][family, role, 2][1][key]
            new_features.append(dict(family=family, workload=first['workload'], phase=first.get('phase', 'execute'),
                slowdown=[r['slowdown'] for r in (first, second)], managedMs=[r['managed']['elapsedMs'] for r in (first, second)],
                nativeMs=[r['native']['elapsedMs'] for r in (first, second)],
                allocatedBytesPerOperation=[allocation(r) for r in (first, second)],
                operationsPerRepeat=first.get('operationsPerRepeat', 1)))
    summary = dict(schemaVersion=1, baselineCommit='eb413be6427405cbffccf9317bf1efb77c47f2e9',
        evidence=[dict(path='benchmarks/results/' + name, sha256=digest(RESULTS / name)) for name in names],
        scenarioCount=len(controls), newFeatureMeasurements=len(new_features),
        threshold='Investigate >10% managed elapsed-time increase in both primary pairs; retain flags and diagnostics.',
        families=family_rows, controls=controls, additionalControls=new_controls,
        newFeatures=new_features, previousControls=previous, followups=followups, gcDiagnostics=gc,
        allocationFix=allocation_fix)
    (RESULTS / 'parity-features-summary.json').write_text(json.dumps(summary, indent=2) + '\n')
    lines = ['# Parity-feature performance scenarios', '',
        'Generated by `python3 tools/report-parity-features.py` from hashed reports. See the',
        '[analysis and limitations](performance-parity-features.md). Each value retains both',
        'independent runs. Slowdown is managed median / native median; changes compare managed',
        'elapsed time with the pre-feature baseline. Positive change means slower.', '',
        'Preparation, execution, durability, input ownership and transaction profiles remain separate.']
    for family in dict.fromkeys(row['family'] for row in controls):
        lines.extend(['', '## ' + family])
        table(lines, [row for row in controls if row['family'] == family])
    lines.extend(['', '## Additional existing-feature controls'])
    table(lines, new_controls)
    lines.extend(['', '## New-feature measurements', '',
                  'Math, percentile and conversion cases have no supported pre-feature baseline.',
                  'Maintenance allocation is per complete backup, VACUUM or transfer; function allocation',
                  'is per statement prepare/execution, including all rows.', '',
                  '| Scenario / phase | Native slowdown, two runs | Managed ms / timed batch | Managed bytes / operation |',
                  '| --- | ---: | ---: | ---: |'])
    for row in new_features:
        lines.append(f"| {label(row)} | {pair(row['slowdown'], '.2f')}× | {pair(row['managedMs'], '.3f')} | {pair(row['allocatedBytesPerOperation'], ',.1f')} |")
    lines.extend(['', '## Earlier checkpoint: original-condition isolated follow-ups', '',
                  'These preceded removal of the redundant INSERT-command copy. The final control',
                  'tables above use the corrected engine. Earlier raw reports remain retained.'])
    table(lines, followups)
    lines.extend(['', '## GC diagnostics', '',
                  '`ordinary` adds per-sample collection counts. `forced` explicitly collects before',
                  'the timed operation and is a diagnostic, not a replacement for original-condition data.'])
    table(lines, gc)
    lines.extend(['', '## Allocation fix: original-condition FTS4 follow-up'])
    table(lines, allocation_fix)
    (ROOT / 'docs/performance/performance-parity-features-scenarios.md').write_text('\n'.join(lines) + '\n')
    print(json.dumps({'scenarios': len(controls), 'newFeatureMeasurements': len(new_features),
                     'primaryFlags': [label(r) for r in controls if r['aboveTenPercentBothPairs']],
                     'families': family_rows}, indent=2))


if __name__ == '__main__':
    main()
